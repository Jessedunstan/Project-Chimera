using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Ecology;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Kinematics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.AI;

public enum PawnJobKind : byte
{
    Idle = 0,
    SeekFood = 1,
    SeekBed = 2,
    SeekRecreation = 3,
    ExecuteBreakDirective = 4,
    FleeHazard = 5,
    MineVoxel = 6,
    ClearSilt = 7,
    FellFlora = 8,
    SmoothRock = 9,
    ConstructStructure = 10,
    HarvestCrop = 11,
    HaulToStockpile = 12,
    ForageFood = 13
}

/// <summary>Why a haul or harvest delivery did not start.</summary>
/// <summary>Kind of a job trace entry (see <see cref="PawnJobDriver3D.GetTraceEntry"/>).</summary>
public enum JobTraceKind : byte { PathFound = 0, PathFailed = 1, JobStarted = 2, OrderDropped = 3, JobEnded = 4 }

/// <summary>Why a path request failed.</summary>
public enum PathFailReason : byte { None = 0, StartNotStandable = 1, GoalNotStandable = 2, NoPathInSearchBudget = 3 }

/// <summary>One job or path event of the driver, for the log (From and To are foot cells for path events).</summary>
public readonly record struct JobTraceEntry(JobTraceKind Kind, PawnJobKind Job, Vector3 From, Vector3 To, PathFailReason Reason, ulong Tick);

public enum HaulRefusal : byte
{
    None = 0,
    /// <summary>The order cell has no loose solid block (of the order material).</summary>
    NoItem = 1,
    /// <summary>The colony has no stockpile yet.</summary>
    NoStockpile = 2,
    /// <summary>The pawn has no path to the stockpile.</summary>
    NoPathToStockpile = 3
}

/// <summary>
/// 3D Voxel Job Driver connecting RimWorld psychological needs, mental break directives,
/// and Dwarf Fortress / RimWorld Commander Mode Architect Designations (`MineVoxel`, `ClearSilt`, `FellFlora`, `SmoothRock`, `ConstructStructure`)
/// to active spatial navigation and world interaction.
/// 60Hz discrete tick determinism with zero steady-state heap allocations.
/// </summary>
public sealed class PawnJobDriver3D
{
    public const int MaxQueuedOrders = 64;
    public const float DefaultArchitectWorkReachMeters = 2.65f;

    public PawnJobKind CurrentJob { get; private set; } = PawnJobKind.Idle;
    public Vector3 CurrentGoalPosition { get; private set; }
    public bool IsInteractingAtGoal { get; private set; } = false;
    public ulong JobStartTick { get; private set; } = 0;

    /// <summary>Currently executing Architect designation order when <see cref="IsArchitectWorkJob"/> is true.</summary>
    public ArchitectDesignationOrder ActiveOrder { get; private set; }

    /// <summary>Cumulative damage or progress for multi-strike voxel mining at the active designation.</summary>
    public float ActiveJobAccumulatedDamage { get; private set; } = 0.0f;

    /// <summary>True when <see cref="CurrentJob"/> is an Architect designation order.</summary>
    public bool IsArchitectWorkJob => IsArchitectJobKind(CurrentJob);

    /// <summary>Number of pending Architect designations waiting in the ring buffer.</summary>
    public int QueuedDesignationCount => _orderCount;

    public readonly UnifiedHumanoidLocomotionEngine Locomotion = new();

    /// <summary>
    /// Crop records for <see cref="PawnJobKind.HarvestCrop"/>. The engine removes the crop record and the crop voxel together.
    /// When null, a HarvestCrop job ends without a harvest.
    /// </summary>
    public CavernFloraSimEngine? FloraEngine { get; set; }

    /// <summary>
    /// Colony stockpile for <see cref="PawnJobKind.HaulToStockpile"/>. The pawn walks to its <see cref="ConstructionMaterialStockpile.Position"/>.
    /// When null, a HaulToStockpile job ends without a pick-up.
    /// </summary>
    public ConstructionMaterialStockpile? Stockpile { get; set; }

    /// <summary>
    /// Optional physical item container (such as the shelter storage crate) holding real food items
    /// consumed when the stockpile lacks edible crops.
    /// </summary>
    public SimItemContainer? FoodContainer { get; set; }

    /// <summary>
    /// Optional lock-free bed reservation pool shared with settlement colonists so sleeping claims an exclusive bed slot.
    /// </summary>
    public StockpileReservationPool? BedPool { get; set; }

    /// <summary>
    /// Explicit bed slot capacity cap when <see cref="BedPool"/> is attached; combined with world bed discovery.
    /// </summary>
    public int BedCount { get; set; }

    /// <summary>Currently claimed bed slot index in <see cref="BedPool"/>, or -1 if none is claimed.</summary>
    public int ClaimedBedSlot { get; private set; } = -1;

    /// <summary>Material of the load that the pawn carries to the stockpile (a hauled block or a harvested crop), or <see cref="MaterialId.None"/>.</summary>
    public MaterialId CarriedMaterial { get; private set; } = MaterialId.None;

    /// <summary>Number of units in the carried load (1 for a block; the crop yield for a harvest).</summary>
    public int CarriedUnits { get; private set; }

    /// <summary>Number of units that this pawn put into the stockpile.</summary>
    public int TotalUnitsHauled { get; private set; }

    /// <summary>Number of loads that this pawn put down as a voxel because the delivery stopped (no path, or the order was cancelled).</summary>
    public int TotalLoadsPutDown { get; private set; }

    /// <summary>Why the last haul or harvest delivery did not start, or <see cref="HaulRefusal.None"/>.</summary>
    public HaulRefusal LastHaulRefusal { get; private set; }

    // The carried voxel (a hauled block keeps its data; it goes back into the world as the same voxel).
    private Voxel _carriedVoxel;

    // Pathfinder of the active job: the haul job needs it for the second path (item cell to stockpile).
    private VoxelPathfinder? _jobPathfinder;

    // Horizontal position of the last path request after a path stop (NaN: none yet for this job).
    private Vector2 _lastReplanPosition = new(float.NaN);
    // Path requests after a path stop without horizontal movement; the job ends at MaxReplansInOnePlace.
    private int _replansInOnePlace;
    private const int MaxReplansInOnePlace = 8; // capacity: retries in one place before the job ends (no endless requests)

    private const float MealFoodValue = 0.85f; // food saturation of one meal (the value of the SeekFood job)
    private bool _eatsFromStockpile; // the current SeekFood job eats a real food item from the stockpile
    private bool _eatsFromContainer; // the current SeekFood job eats a real food item from FoodContainer
    private bool _hasForageTarget;
    private int _forageTargetX;
    private int _forageTargetY;
    private int _forageTargetZ;
    private MaterialId _forageTargetMaterial;

    private float _daylight01 = 1.0f;
    private bool _hasExternalDaylightOverride;

    /// <summary>Normalized surface daylight [0, 1] used to weight circadian sleep drive and rest recovery.</summary>
    public float Daylight01
    {
        get => _daylight01;
        set
        {
            _daylight01 = Math.Clamp(value, 0.0f, 1.0f);
            _hasExternalDaylightOverride = true;
        }
    }

    public void ClearDaylightOverride() => _hasExternalDaylightOverride = false;

    /// <summary>Total real food units consumed from colony stockpiles or wild foraging.</summary>
    public int TotalFoodConsumed { get; private set; }

    /// <summary>Total wild flora/forage food units harvested while foraging.</summary>
    public int TotalForagedUnits { get; private set; }

    // Need and stroll jobs (not orders): no new path request of the same job before this tick (rest or back-off).
    private ulong _jobRequestPauseUntilTick;
    private PawnJobKind _pausedJob = PawnJobKind.Idle;

    /// <summary>
    /// Ticks that a pawn rests after it reaches a stroll or need goal, and waits after a failed path request of a
    /// stroll or need job, before it asks for a path for the same job again (slider ColonistIdleRestSeconds).
    /// </summary>
    public ulong IdleRestTicks { get; set; }

    // Job and path trace for the log: fixed ring buffer (zero allocation). The reader keeps its own count.
    private const int TraceCapacity = 32; // capacity: entries kept between two reads (one read each tick)
    private readonly JobTraceEntry[] _trace = new JobTraceEntry[TraceCapacity];
    private PathFailReason _lastPathFailReason;

    /// <summary>Number of trace entries written since the driver was made.</summary>
    public long TraceCount { get; private set; }

    /// <summary>The trace entry with the given number (only the last 32 are kept).</summary>
    public JobTraceEntry GetTraceEntry(long index) => _trace[index % TraceCapacity];

    private void Trace(JobTraceKind kind, Vector3 from, Vector3 to, PathFailReason reason, ulong tick)
    {
        _trace[TraceCount % TraceCapacity] = new JobTraceEntry(kind, CurrentJob, from, to, reason, tick);
        TraceCount++;
    }

    /// <summary>
    /// Requests a job path with the full node budget of the pathfinder, and writes the trace entry.
    /// On a failure, the reason says if the start or the goal has no stand cell, or if the search budget ran out.
    /// </summary>
    private bool RequestJobPath(VoxelPathfinder pathfinder, IVoxelVolume volume, Vector3 from, Vector3 to, ulong tick)
    {
        bool found = Locomotion.RequestPath(pathfinder, volume, from, to, tick, VoxelPathfinder.DefaultMaxSteps);
        Vector3 fromFoot = ZeroAllocPathfinderSteering.ResolveFootBlock(volume, from);
        Vector3 toFoot = ZeroAllocPathfinderSteering.ResolveFootBlock(volume, to);
        _lastPathFailReason = found ? PathFailReason.None
            : !VoxelPathfinder.IsValidStandPosition(volume, fromFoot) ? PathFailReason.StartNotStandable
            : !VoxelPathfinder.IsValidStandPosition(volume, toFoot) ? PathFailReason.GoalNotStandable
            : PathFailReason.NoPathInSearchBudget;
        Trace(found ? JobTraceKind.PathFound : JobTraceKind.PathFailed, fromFoot, toFoot, _lastPathFailReason, tick);
        return found;
    }

    // Pre-allocated fixed-capacity ring buffer for Architect designations (zero heap allocation)
    private readonly ArchitectDesignationOrder[] _orderBuffer = new ArchitectDesignationOrder[MaxQueuedOrders];
    private int _orderHead = 0;
    private int _orderTail = 0;
    private int _orderCount = 0;

    // Candidate stand offsets around a target voxel (ordered by proximity: cardinal adjacent first, then diagonal/vertical)
    private static readonly (int dx, int dy, int dz)[] StandSearchOffsets =
    [
        (1, -1, 0), (-1, -1, 0), (0, -1, 1), (0, -1, -1),
        (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1),
        (1, -2, 0), (-1, -2, 0), (0, -2, 1), (0, -2, -1),
        (1, 1, 0), (-1, 1, 0), (0, 1, 1), (0, 1, -1),
        (1, -1, 1), (1, -1, -1), (-1, -1, 1), (-1, -1, -1),
        (1, 0, 1), (1, 0, -1), (-1, 0, 1), (-1, 0, -1),
        (0, 0, 0), (0, -1, 0), (0, 1, 0),
        (2, -1, 0), (-2, -1, 0), (0, -1, 2), (0, -1, -2),
        (2, 0, 0), (-2, 0, 0), (0, 0, 2), (0, 0, -2)
    ];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsArchitectJobKind(PawnJobKind kind) =>
        kind is PawnJobKind.MineVoxel
            or PawnJobKind.ClearSilt
            or PawnJobKind.FellFlora
            or PawnJobKind.SmoothRock
            or PawnJobKind.ConstructStructure
            or PawnJobKind.HarvestCrop
            or PawnJobKind.HaulToStockpile;

    /// <summary>
    /// Enqueues a 3D Architect designation order into the zero-allocation ring buffer.
    /// Rejects duplicate orders already present in the queue or currently executing.
    /// </summary>
    public bool EnqueueDesignation(in ArchitectDesignationOrder order)
    {
        if (!IsArchitectJobKind(order.JobKind))
        {
            return false;
        }

        if (IsArchitectWorkJob && ActiveOrder == order)
        {
            return false;
        }

        for (int i = 0; i < _orderCount; i++)
        {
            int idx = (_orderHead + i) % MaxQueuedOrders;
            if (_orderBuffer[idx] == order)
            {
                return false;
            }
        }

        if (_orderCount >= MaxQueuedOrders)
        {
            return false;
        }

        _orderBuffer[_orderTail] = order;
        _orderTail = (_orderTail + 1) % MaxQueuedOrders;
        _orderCount++;
        return true;
    }

    /// <summary>
    /// Peeks the next pending Architect designation order without removing it.
    /// </summary>
    public bool TryPeekDesignation(out ArchitectDesignationOrder order)
    {
        if (_orderCount <= 0)
        {
            order = default;
            return false;
        }

        order = _orderBuffer[_orderHead];
        return true;
    }

    /// <summary>
    /// Dequeues the next pending Architect designation order from the ring buffer.
    /// </summary>
    public bool TryDequeueDesignation(out ArchitectDesignationOrder order)
    {
        if (_orderCount <= 0)
        {
            order = default;
            return false;
        }

        order = _orderBuffer[_orderHead];
        _orderHead = (_orderHead + 1) % MaxQueuedOrders;
        _orderCount--;
        return true;
    }

    /// <summary>
    /// Clears all queued Architect designations and resets any active Architect job back to Idle.
    /// </summary>
    public void ClearDesignations()
    {
        _orderHead = 0;
        _orderTail = 0;
        _orderCount = 0;
        if (IsArchitectWorkJob)
        {
            Locomotion.CancelPath();
            CurrentJob = PawnJobKind.Idle;
            IsInteractingAtGoal = false;
            ActiveOrder = default;
            ActiveJobAccumulatedDamage = 0.0f;
        }
    }

    /// <summary>
    /// Cancels all queued Architect designations within the specified 3D bounding box (inclusive).
    /// If the active order falls within the box, cancels the active job and returns to Idle.
    /// Returns the number of cancelled designations. Zero steady-state heap allocations.
    /// </summary>
    public int CancelDesignationsInBox(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        int cancelled = 0;

        // Check active order
        if (IsArchitectWorkJob &&
            ActiveOrder.TargetX >= minX && ActiveOrder.TargetX <= maxX &&
            ActiveOrder.TargetY >= minY && ActiveOrder.TargetY <= maxY &&
            ActiveOrder.TargetZ >= minZ && ActiveOrder.TargetZ <= maxZ)
        {
            CurrentJob = PawnJobKind.Idle;
            ActiveOrder = default;
            IsInteractingAtGoal = false;
            Locomotion.CancelPath();
            cancelled++;
        }

        // Compact ring buffer
        if (_orderCount > 0)
        {
            int validCount = 0;
            Span<ArchitectDesignationOrder> temp = stackalloc ArchitectDesignationOrder[_orderCount];
            for (int i = 0; i < _orderCount; i++)
            {
                int idx = (_orderHead + i) % MaxQueuedOrders;
                var ord = _orderBuffer[idx];
                if (ord.TargetX >= minX && ord.TargetX <= maxX &&
                    ord.TargetY >= minY && ord.TargetY <= maxY &&
                    ord.TargetZ >= minZ && ord.TargetZ <= maxZ)
                {
                    cancelled++;
                }
                else
                {
                    temp[validCount++] = ord;
                }
            }

            _orderHead = 0;
            _orderTail = validCount % MaxQueuedOrders;
            _orderCount = validCount;
            for (int i = 0; i < validCount; i++)
            {
                _orderBuffer[i] = temp[i];
            }
        }

        return cancelled;
    }

    /// <summary>
    /// Evaluates need urgencies, mental state, and queued Architect designations to determine the highest priority job.
    /// </summary>
    public PawnJobKind EvaluateHighestPriorityJob(
        PawnNeedTracker needTracker,
        AdvancedMentalBreakSystem breakSystem,
        out float highestUtility)
        => EvaluateHighestPriorityJob(needTracker, breakSystem, Daylight01, out highestUtility);

    /// <summary>
    /// Evaluates need urgencies, mental state, circadian <paramref name="daylight01"/>, and queued Architect designations
    /// to determine the highest priority job.
    /// </summary>
    public PawnJobKind EvaluateHighestPriorityJob(
        PawnNeedTracker needTracker,
        AdvancedMentalBreakSystem breakSystem,
        float daylight01,
        out float highestUtility)
    {
        highestUtility = 0.0f;
        PawnJobKind bestJob = PawnJobKind.Idle;
        float clampedDaylight = Math.Clamp(daylight01, 0.0f, 1.0f);

        // 1. Mental break overrides all normal jobs
        if (breakSystem.IsInMentalBreak)
        {
            highestUtility = 1.0f;
            return PawnJobKind.ExecuteBreakDirective;
        }

        // 2. Severe hunger (saturation < 30%)
        if (needTracker.FoodSaturation < 0.30f)
        {
            float hungerUrgency = (0.30f - needTracker.FoodSaturation) / 0.30f;
            float utility = 0.60f + (hungerUrgency * 0.35f); // 0.60 to 0.95
            if (utility > highestUtility)
            {
                highestUtility = utility;
                bestJob = HasAnyFoodSource()
                    ? PawnJobKind.SeekFood
                    : PawnJobKind.ForageFood;
            }
        }

        // 3. Exhaustion / circadian sleep pressure (threshold scales from 28% at noon to 65% at midnight)
        float circadianRestThreshold = 0.28f + ((1.0f - clampedDaylight) * 0.37f);
        if (needTracker.RestEnergy < circadianRestThreshold)
        {
            float restUrgency = (circadianRestThreshold - needTracker.RestEnergy) / MathF.Max(0.01f, circadianRestThreshold);
            float circadianBoost = (1.0f - clampedDaylight) * 0.22f;
            float utility = Math.Clamp(0.55f + (restUrgency * 0.35f) + circadianBoost, 0.0f, 0.95f);
            if (utility > highestUtility)
            {
                highestUtility = utility;
                bestJob = PawnJobKind.SeekBed;
            }
        }

        // 4. Queued Commander Architect Designations (utility = 0.78, preempts recreation & idle strolling, yields only to critical starvation/exhaustion/breaks)
        if (_orderCount > 0)
        {
            const float architectUtility = 0.78f;
            if (architectUtility > highestUtility)
            {
                highestUtility = architectUtility;
                bestJob = _orderBuffer[_orderHead].JobKind;
            }
        }

        // 5. Recreation deprivation (joy < 35%)
        if (needTracker.JoyLevel < 0.35f)
        {
            float joyUrgency = (0.35f - needTracker.JoyLevel) / 0.35f;
            float utility = 0.40f + (joyUrgency * 0.30f); // 0.40 to 0.70
            if (utility > highestUtility)
            {
                highestUtility = utility;
                bestJob = PawnJobKind.SeekRecreation;
            }
        }

        return bestJob;
    }

    /// <summary>
    /// Resolves the best valid standing position adjacent to a target voxel (targetX, targetY, targetZ)
    /// so a humanoid pawn can pathfind to a walkable surface next to a solid wall or construction site.
    /// Returns the standing surface position (footX + 0.5, footY + 1.0, footZ + 0.5).
    /// </summary>
    public static bool TryResolveAdjacentStandPosition(
        IVoxelVolume volume,
        int targetX,
        int targetY,
        int targetZ,
        Vector3 pawnCurrentPosition,
        out Vector3 standPosition)
    {
        ArgumentNullException.ThrowIfNull(volume);

        float bestScore = float.PositiveInfinity;
        Vector3 bestStand = new(targetX + 0.5f, targetY, targetZ + 0.5f);
        bool found = false;

        for (int i = 0; i < StandSearchOffsets.Length; i++)
        {
            var (dx, dy, dz) = StandSearchOffsets[i];
            int fx = targetX + dx;
            int fy = targetY + dy;
            int fz = targetZ + dz;

            // For ConstructStructure, do not stand inside the cell being constructed!
            // If pawn stands at foot (fx, fy, fz), pawn body occupies (fx, fy+1, fz) and (fx, fy+2, fz).
            if (fx == targetX && fz == targetZ && (targetY == fy + 1 || targetY == fy + 2))
            {
                continue;
            }

            if (VoxelPathfinder.IsValidStandPosition(volume, fx, fy, fz))
            {
                Vector3 candidatePos = new(fx + 0.5f, fy + 1.0f, fz + 0.5f);
                float distToTarget = Vector3.DistanceSquared(candidatePos, new Vector3(targetX + 0.5f, targetY + 0.5f, targetZ + 0.5f));
                float distToPawn = Vector3.DistanceSquared(candidatePos, pawnCurrentPosition);
                float score = (distToTarget * 4.0f) + (distToPawn * 0.25f);

                if (score < bestScore)
                {
                    bestScore = score;
                    bestStand = candidatePos;
                    found = true;
                }
            }
        }

        standPosition = bestStand;
        if (found)
        {
            return true;
        }

        // Autonomous Scaffolding Fallback: if block is elevated out of reach, find an adjacent position to place temporary scaffolding
        return TryResolveScaffoldPlacement(volume, targetX, targetY, targetZ, pawnCurrentPosition, out _, out standPosition);
    }

    /// <summary>
    /// Checks whether an elevated target block can be reached via temporary scaffolding,
    /// returning the scaffolding placement coordinate (scaffoldCoord) and the stand position on top.
    /// </summary>
    public static bool TryResolveScaffoldPlacement(
        IVoxelVolume volume,
        int targetX,
        int targetY,
        int targetZ,
        Vector3 pawnCurrentPosition,
        out Vector3 scaffoldCoord,
        out Vector3 standPosition)
    {
        ArgumentNullException.ThrowIfNull(volume);
        scaffoldCoord = Vector3.Zero;
        standPosition = Vector3.Zero;

        // Search adjacent cardinal offsets for a floor block below target
        (int dx, int dz)[] cardinals = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        for (int i = 0; i < cardinals.Length; i++)
        {
            var (dx, dz) = cardinals[i];
            int fx = targetX + dx;
            int fz = targetZ + dz;

            // Check if there is solid ground 2 to 4 blocks below target
            for (int dy = 2; dy <= 4; dy++)
            {
                int groundY = targetY - dy;
                if (volume.GetVoxel(fx, groundY, fz).IsSolid)
                {
                    bool clear = true;
                    for (int y = groundY + 1; y <= targetY + 1; y++)
                    {
                        if (volume.GetVoxel(fx, y, fz).IsSolid)
                        {
                            clear = false;
                            break;
                        }
                    }

                    if (clear)
                    {
                        int scafY = targetY - 1;
                        scaffoldCoord = new Vector3(fx, scafY, fz);
                        standPosition = new Vector3(fx + 0.5f, scafY + 1.0f, fz + 0.5f);
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Starts an Architect designation job, resolving a walkable adjacent stand position and computing a 3D A* path.
    /// </summary>
    public bool StartArchitectJob(
        in ArchitectDesignationOrder order,
        VoxelPathfinder pathfinder,
        IVoxelVolume volume,
        Vector3 currentPosition,
        ulong currentTick)
    {
        ArgumentNullException.ThrowIfNull(pathfinder);
        ArgumentNullException.ThrowIfNull(volume);
        if (!TryPutDownOldLoad(volume, currentPosition))
        {
            return false; // no free cell for the old load here: the pawn keeps it and starts no new job
        }

        ReleaseClaimedBed();
        ActiveOrder = order;
        ActiveJobAccumulatedDamage = 0.0f;
        CurrentJob = order.JobKind;
        IsInteractingAtGoal = false;
        JobStartTick = currentTick;
        _jobPathfinder = pathfinder;
        _lastReplanPosition = new Vector2(float.NaN);
        _replansInOnePlace = 0;
        LastHaulRefusal = HaulRefusal.None;

        if (!TryResolveAdjacentStandPosition(volume, order.TargetX, order.TargetY, order.TargetZ, currentPosition, out Vector3 standPos))
        {
            standPos = order.TargetCenter;
        }

        CurrentGoalPosition = standPos;
        Trace(JobTraceKind.JobStarted, currentPosition, new Vector3(order.TargetX, order.TargetY, order.TargetZ), PathFailReason.None, currentTick);

        // If already within work reach of target or standing spot (and not standing inside a block to be constructed), succeed immediately
        if (HasReachedArchitectWorkRange(currentPosition, 1.25f))
        {
            Locomotion.CancelPath();
            return true;
        }

        if (RequestJobPath(pathfinder, volume, currentPosition, standPos, currentTick))
        {
            return true;
        }

        // Target is unreachable; reset to Idle so colonist does not freeze (the trace says why: OrderDropped)
        Trace(JobTraceKind.OrderDropped, currentPosition, standPos, _lastPathFailReason, currentTick);
        CurrentJob = PawnJobKind.Idle;
        ActiveOrder = default;
        IsInteractingAtGoal = false;
        return false;
    }

    private static bool IsPawnOverlappingTargetCell(Vector3 pawnPosition, in ArchitectDesignationOrder order)
    {
        int px = (int)MathF.Floor(pawnPosition.X);
        int py = (int)MathF.Floor(pawnPosition.Y);
        int pz = (int)MathF.Floor(pawnPosition.Z);
        return px == order.TargetX && pz == order.TargetZ && (order.TargetY == py || order.TargetY == py + 1);
    }

    /// <summary>
    /// The path stopped before the goal: MainWorld cancels it when the pawn steps up, steps down or falls.
    /// The job stays: ask for a new path from the current position. A failed request is tried again on the next
    /// tick. Only <see cref="MaxReplansInOnePlace"/> requests in one place (no horizontal movement) end the job,
    /// so a pawn that cannot move does not ask for paths for ever.
    /// </summary>
    private bool TryReplanActiveJob(IVoxelVolume volume, Vector3 currentPosition, ulong currentTick)
    {
        if (CurrentJob == PawnJobKind.Idle || _jobPathfinder == null) return false;

        var horizontal = new Vector2(currentPosition.X, currentPosition.Z);
        _replansInOnePlace = horizontal == _lastReplanPosition ? _replansInOnePlace + 1 : 0;
        _lastReplanPosition = horizontal;
        if (_replansInOnePlace >= MaxReplansInOnePlace)
        {
            Trace(JobTraceKind.JobEnded, currentPosition, CurrentGoalPosition, _lastPathFailReason, currentTick);
            return false;
        }

        // A failed request keeps the job: the next tick asks again (the count above ends it).
        RequestJobPath(_jobPathfinder, volume, currentPosition, CurrentGoalPosition, currentTick);
        return true;
    }

    private bool IsDeliveringHaul =>
        CarriedMaterial != MaterialId.None && CurrentJob is PawnJobKind.HaulToStockpile or PawnJobKind.HarvestCrop;

    private bool HasReachedArchitectWorkRange(Vector3 currentPosition, float interactionDistance)
    {
        if (IsDeliveringHaul)
        {
            // Delivery leg: the goal is the stockpile, not the item cell.
            return Vector3.Distance(currentPosition, CurrentGoalPosition) <= interactionDistance;
        }

        ArchitectDesignationOrder activeOrder = ActiveOrder;
        if (CurrentJob == PawnJobKind.ConstructStructure && IsPawnOverlappingTargetCell(currentPosition, in activeOrder))
        {
            return false;
        }

        float distToStand = Vector3.Distance(currentPosition, CurrentGoalPosition);
        float distToTarget = Vector3.Distance(currentPosition, activeOrder.TargetCenter);
        return distToStand <= interactionDistance || distToTarget <= DefaultArchitectWorkReachMeters;
    }

    /// <summary>
    /// Dequeues the next pending Architect designation order and starts the 3D job.
    /// Unreachable designations are skipped so the colonist never stalls.
    /// </summary>
    public bool TryStartNextQueuedDesignation(
        VoxelPathfinder pathfinder,
        IVoxelVolume volume,
        Vector3 currentPosition,
        ulong currentTick,
        out ArchitectDesignationOrder startedOrder)
    {
        if (!TryPutDownOldLoad(volume, currentPosition))
        {
            startedOrder = default;
            return false; // the orders stay queued until the old load is down
        }

        while (TryDequeueDesignation(out var nextOrder))
        {
            if (StartArchitectJob(in nextOrder, pathfinder, volume, currentPosition, currentTick))
            {
                startedOrder = nextOrder;
                return true;
            }
        }

        startedOrder = default;
        return false;
    }

    /// <summary>
    /// Assigns a new 3D job and computes a path to the goal block.
    /// </summary>
    public bool StartJob(
        PawnJobKind job,
        Vector3 goalPosition,
        VoxelPathfinder pathfinder,
        IVoxelVolume volume,
        Vector3 currentPosition,
        ulong currentTick)
    {
        if (job == _pausedJob && currentTick < _jobRequestPauseUntilTick)
        {
            return false; // the pawn rests (goal reached) or backs off (failed path): no path request
        }

        if (!TryPutDownOldLoad(volume, currentPosition))
        {
            return false; // no free cell for the old load here: the pawn keeps it and starts no new job
        }

        ReleaseClaimedBed();
        CurrentJob = job;
        CurrentGoalPosition = goalPosition;
        IsInteractingAtGoal = false;
        JobStartTick = currentTick;
        ActiveJobAccumulatedDamage = 0.0f;
        _hasForageTarget = false;
        _forageTargetMaterial = MaterialId.None;

        // A hungry pawn consumes a real food item from the attached stockpile or food container;
        // when neither holds edible items, transition directly to real wild foraging instead of restoring hunger for free.
        if (job == PawnJobKind.SeekFood)
        {
            if (Stockpile != null && HasStockpileFood(Stockpile))
            {
                _eatsFromStockpile = true;
                _eatsFromContainer = false;
                CurrentGoalPosition = volume is VoxelWorld vw
                    ? ResolveStockpileStandPosition(vw, Stockpile.Position)
                    : Stockpile.Position;
            }
            else if (FoodContainer != null && HasContainerFood(FoodContainer))
            {
                _eatsFromStockpile = false;
                _eatsFromContainer = true;
                if (FoodContainer.IsInWorld && volume is VoxelWorld vwContainer)
                {
                    CurrentGoalPosition = ResolveStockpileStandPosition(
                        vwContainer,
                        new Vector3(FoodContainer.VoxelX + 0.5f, FoodContainer.VoxelY, FoodContainer.VoxelZ + 0.5f));
                }
            }
            else
            {
                _eatsFromStockpile = false;
                _eatsFromContainer = false;
                CurrentJob = PawnJobKind.ForageFood;
                ConfigureForageGoal(volume, currentPosition, goalPosition);
            }
        }
        else if (job == PawnJobKind.ForageFood)
        {
            _eatsFromStockpile = false;
            _eatsFromContainer = false;
            ConfigureForageGoal(volume, currentPosition, goalPosition);
        }
        else if (job == PawnJobKind.SeekBed)
        {
            _eatsFromStockpile = false;
            _eatsFromContainer = false;
            if (BedPool != null)
            {
                int discoveredBeds = ColonistLogisticsEngine.CountPreparedBeds(volume, CurrentGoalPosition, BedPool.Capacity);
                int maxCount = Math.Min(BedPool.Capacity, Math.Max(BedCount, discoveredBeds));
                ushort slot = maxCount > 0 ? BedPool.TryReserveAnyFreeBin(maxCount) : ushort.MaxValue;
                ClaimedBedSlot = slot != ushort.MaxValue ? slot : -1;
            }
        }
        else
        {
            _eatsFromStockpile = false;
            _eatsFromContainer = false;
        }
        _jobPathfinder = pathfinder;
        _lastReplanPosition = new Vector2(float.NaN);
        _replansInOnePlace = 0;
        LastHaulRefusal = HaulRefusal.None;

        if (IsArchitectJobKind(job) && ActiveOrder.JobKind != job)
        {
            int tx = (int)MathF.Floor(goalPosition.X);
            int ty = (int)MathF.Floor(goalPosition.Y);
            int tz = (int)MathF.Floor(goalPosition.Z);
            ActiveOrder = new ArchitectDesignationOrder(job, tx, ty, tz, MaterialId.RockGranite);
            if (TryResolveAdjacentStandPosition(volume, tx, ty, tz, currentPosition, out Vector3 standPos))
            {
                CurrentGoalPosition = standPos;
            }
        }

        // Pathfind to goal
        Trace(JobTraceKind.JobStarted, currentPosition, CurrentGoalPosition, PathFailReason.None, currentTick);
        bool found = RequestJobPath(pathfinder, volume, currentPosition, CurrentGoalPosition, currentTick);
        if (!found && !IsArchitectJobKind(job))
        {
            PauseJobRequests(job, currentTick); // back off: the same request fails again on the next tick
        }
        return found;
    }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick update for the active job using explicit <paramref name="daylight01"/> circadian weighting.
    /// </summary>
    public void StepJobMicroTick(
        ulong microTickIndex,
        IVoxelVolume volume,
        in PawnHealthSet health,
        PawnNeedTracker needTracker,
        ref Vector3 currentPosition,
        ref Vector3 velocity,
        out float legSwingAngleRad,
        out float armSwingAngleRad,
        float daylight01,
        float interactionDistance = 1.20f)
    {
        Daylight01 = Math.Clamp(daylight01, 0.0f, 1.0f);
        StepJobMicroTick(microTickIndex, volume, in health, needTracker, ref currentPosition, ref velocity, out legSwingAngleRad, out armSwingAngleRad, interactionDistance);
    }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick update for the active job.
    /// Advances locomotion towards target and interacts with the voxel destination upon arrival.
    /// </summary>
    public void StepJobMicroTick(
        ulong microTickIndex,
        IVoxelVolume volume,
        in PawnHealthSet health,
        PawnNeedTracker needTracker,
        ref Vector3 currentPosition,
        ref Vector3 velocity,
        out float legSwingAngleRad,
        out float armSwingAngleRad,
        float interactionDistance = 1.20f)
    {
        if (!_hasExternalDaylightOverride)
        {
            _daylight01 = WorldDaylightCycle.ComputeDaylight01(microTickIndex);
        }
        legSwingAngleRad = 0.0f;
        armSwingAngleRad = 0.0f;

        // The order was cancelled or the path to the stockpile failed: the load goes down as a voxel, it is never lost.
        if (CarriedMaterial != MaterialId.None && !IsDeliveringHaul && volume is VoxelWorld loadWorld)
        {
            PutDownLoad(loadWorld, currentPosition);
        }

        bool reachedGoal = IsArchitectWorkJob
            ? HasReachedArchitectWorkRange(currentPosition, interactionDistance)
            : Vector3.Distance(currentPosition, CurrentGoalPosition) <= interactionDistance;

        if (reachedGoal)
        {
            IsInteractingAtGoal = true;
            velocity = Vector3.Zero;
            Locomotion.CancelPath();

            // Perform interaction
            if (IsArchitectWorkJob && volume is VoxelWorld voxelWorld)
            {
                // Procedural work arm swing cadence
                armSwingAngleRad = MathF.Sin(microTickIndex * 0.35f) * 0.85f;
                ExecuteArchitectGoalInteraction(microTickIndex, voxelWorld, currentPosition, in health, needTracker, out _);
            }
            else
            {
                PawnJobKind finishedJob = CurrentJob;
                ExecuteGoalInteraction(needTracker, volume, currentPosition, microTickIndex, out _);
                if (CurrentJob == PawnJobKind.Idle)
                {
                    PauseJobRequests(finishedJob, microTickIndex); // rest at the goal before the next stroll of this kind
                }
            }
            return;
        }

        if (!Locomotion.HasActivePath)
        {
            ArchitectDesignationOrder activeOrder = ActiveOrder;
            if (CurrentJob == PawnJobKind.ConstructStructure &&
                IsPawnOverlappingTargetCell(currentPosition, in activeOrder) &&
                Vector3.Distance(currentPosition, CurrentGoalPosition) <= 1.25f)
            {
                currentPosition = CurrentGoalPosition;
                velocity = Vector3.Zero;
                return;
            }

            if (TryReplanActiveJob(volume, currentPosition, microTickIndex))
            {
                return;
            }

            ReleaseClaimedBed();
            CurrentJob = PawnJobKind.Idle;
            IsInteractingAtGoal = false;
            velocity = Vector3.Zero;
            return;
        }

        // Step locomotion along path
        Locomotion.StepMicroTick(
            microTickIndex,
            volume,
            in health,
            ref currentPosition,
            ref velocity,
            out legSwingAngleRad,
            out armSwingAngleRad);
    }

    /// <summary>
    /// Overload specifically accepting <see cref="VoxelWorld"/> and explicit <paramref name="daylight01"/> circadian weighting.
    /// </summary>
    public void StepJobMicroTick(
        ulong microTickIndex,
        VoxelWorld voxelWorld,
        in PawnHealthSet health,
        PawnNeedTracker needTracker,
        ref Vector3 currentPosition,
        ref Vector3 velocity,
        out float legSwingAngleRad,
        out float armSwingAngleRad,
        out bool worldModified,
        float daylight01,
        float interactionDistance = 1.20f)
    {
        Daylight01 = Math.Clamp(daylight01, 0.0f, 1.0f);
        StepJobMicroTick(microTickIndex, voxelWorld, in health, needTracker, ref currentPosition, ref velocity, out legSwingAngleRad, out armSwingAngleRad, out worldModified, interactionDistance);
    }

    /// <summary>
    /// Overload specifically accepting <see cref="VoxelWorld"/> and outputting whether the world voxel geometry
    /// was modified on this tick so presentation can trigger chunk remeshing and hydrology coupling.
    /// </summary>
    public void StepJobMicroTick(
        ulong microTickIndex,
        VoxelWorld voxelWorld,
        in PawnHealthSet health,
        PawnNeedTracker needTracker,
        ref Vector3 currentPosition,
        ref Vector3 velocity,
        out float legSwingAngleRad,
        out float armSwingAngleRad,
        out bool worldModified,
        float interactionDistance = 1.20f)
    {
        if (!_hasExternalDaylightOverride)
        {
            _daylight01 = WorldDaylightCycle.ComputeDaylight01(microTickIndex);
        }
        worldModified = false;
        legSwingAngleRad = 0.0f;
        armSwingAngleRad = 0.0f;

        // The order was cancelled or the path to the stockpile failed: the load goes down as a voxel, it is never lost.
        if (CarriedMaterial != MaterialId.None && !IsDeliveringHaul)
        {
            PutDownLoad(voxelWorld, currentPosition);
        }

        bool reachedGoal = IsArchitectWorkJob
            ? HasReachedArchitectWorkRange(currentPosition, interactionDistance)
            : Vector3.Distance(currentPosition, CurrentGoalPosition) <= interactionDistance;

        if (reachedGoal)
        {
            IsInteractingAtGoal = true;
            velocity = Vector3.Zero;
            Locomotion.CancelPath();

            if (IsArchitectWorkJob)
            {
                armSwingAngleRad = MathF.Sin(microTickIndex * 0.35f) * 0.85f;
                ExecuteArchitectGoalInteraction(microTickIndex, voxelWorld, currentPosition, in health, needTracker, out worldModified);
            }
            else
            {
                PawnJobKind finishedJob = CurrentJob;
                ExecuteGoalInteraction(needTracker, voxelWorld, currentPosition, microTickIndex, out worldModified);
                if (CurrentJob == PawnJobKind.Idle)
                {
                    PauseJobRequests(finishedJob, microTickIndex); // rest at the goal before the next stroll of this kind
                }
            }
            return;
        }

        if (!Locomotion.HasActivePath)
        {
            ArchitectDesignationOrder activeOrder = ActiveOrder;
            if (CurrentJob == PawnJobKind.ConstructStructure &&
                IsPawnOverlappingTargetCell(currentPosition, in activeOrder) &&
                Vector3.Distance(currentPosition, CurrentGoalPosition) <= 1.25f)
            {
                currentPosition = CurrentGoalPosition;
                velocity = Vector3.Zero;
                return;
            }

            if (TryReplanActiveJob(voxelWorld, currentPosition, microTickIndex))
            {
                return;
            }

            ReleaseClaimedBed();
            CurrentJob = PawnJobKind.Idle;
            IsInteractingAtGoal = false;
            velocity = Vector3.Zero;
            return;
        }

        Locomotion.StepMicroTick(
            microTickIndex,
            voxelWorld,
            in health,
            ref currentPosition,
            ref velocity,
            out legSwingAngleRad,
            out armSwingAngleRad);
    }

    private void ExecuteArchitectGoalInteraction(
        ulong microTickIndex,
        VoxelWorld voxelWorld,
        Vector3 currentPosition,
        in PawnHealthSet health,
        PawnNeedTracker needTracker,
        out bool worldModified)
    {
        worldModified = false;
        int tx = ActiveOrder.TargetX;
        int ty = ActiveOrder.TargetY;
        int tz = ActiveOrder.TargetZ;

        health.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(manip, cons);
        needTracker.PhysicalExertion = 0.65f;

        switch (CurrentJob)
        {
            case PawnJobKind.MineVoxel:
            {
                Voxel current = voxelWorld.GetVoxel(tx, ty, tz);
                if (current.IsAir)
                {
                    CompleteCurrentJob(needTracker);
                    break;
                }

                // Strike with colonist pickaxe scaled by workSpeed
                var striker = StrikerGeometry.CreatePickaxe(velocityMs: 16.0f * MathF.Max(0.4f, workSpeed), sharpnessRatio: 1.15f);
                if (voxelWorld.MineVoxelWithStriker(tx, ty, tz, in striker, out _, out var outcome, ActiveJobAccumulatedDamage))
                {
                    worldModified = true;
                    CompleteCurrentJob(needTracker);
                }
                else
                {
                    // Guaranteed monotonic excavation progress per strike for colonist mining orders
                    float minChip = MaterialRegistry.GetProperties(current.Material).ShearFracture * 0.35f;
                    ActiveJobAccumulatedDamage += MathF.Max(outcome.DamageDealt, minChip);
                    if (ActiveJobAccumulatedDamage >= MaterialRegistry.GetProperties(current.Material).ShearFracture)
                    {
                        voxelWorld.SetVoxel(tx, ty, tz, Voxel.Air);
                        worldModified = true;
                        CompleteCurrentJob(needTracker);
                    }
                }
                break;
            }

            case PawnJobKind.ClearSilt:
            {
                // Clear mud silt on target voxel or floor directly below
                Voxel current = voxelWorld.GetVoxel(tx, ty, tz);
                if (!current.IsAir && current.CustomData.MudSiltLevel > 0)
                {
                    worldModified = voxelWorld.SetVoxelMudSilt(tx, ty, tz, MudSiltDepth.CleanBedrock);
                }
                else
                {
                    Voxel floor = voxelWorld.GetVoxel(tx, ty - 1, tz);
                    if (!floor.IsAir && floor.CustomData.MudSiltLevel > 0)
                    {
                        worldModified = voxelWorld.SetVoxelMudSilt(tx, ty - 1, tz, MudSiltDepth.CleanBedrock);
                    }
                }
                CompleteCurrentJob(needTracker);
                break;
            }

            case PawnJobKind.FellFlora:
            {
                Voxel current = voxelWorld.GetVoxel(tx, ty, tz);
                if (!current.IsAir)
                {
                    var cat = MaterialRegistry.GetProperties(current.Material).Category;
                    if (cat == MaterialCategory.Organic || current.Material is MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.FloraPlumpHelmet)
                    {
                        var axe = StrikerGeometry.CreateBattleaxe(velocityMs: 16.0f * MathF.Max(0.5f, workSpeed));
                        if (!voxelWorld.MineVoxelWithStriker(tx, ty, tz, in axe, out _, out _))
                        {
                            voxelWorld.SetVoxel(tx, ty, tz, Voxel.Air);
                        }
                        worldModified = true;
                    }
                }
                CompleteCurrentJob(needTracker);
                break;
            }

            case PawnJobKind.SmoothRock:
            {
                // Smooth and dress rough stone surface: clear micro-fissure strain to 0, clear surface silt,
                // and dress rough rock into dressed/polished stone (or preserve high-grade stone with pristine 0 strain).
                Voxel current = voxelWorld.GetVoxel(tx, ty, tz);
                if (current.IsSolid)
                {
                    MaterialId smoothedMat = current.Material switch
                    {
                        MaterialId.RockLimestone or MaterialId.RockChalk or MaterialId.RockDolomite => MaterialId.RockMarble,
                        _ => current.Material
                    };
                    Voxel smoothed = new Voxel(
                        smoothedMat,
                        current.TemperatureK,
                        current.Bioluminescence,
                        current.Flags,
                        current.LightLevel,
                        VoxelCustomData.Empty);
                    worldModified = voxelWorld.SetVoxel(tx, ty, tz, in smoothed);
                }
                CompleteCurrentJob(needTracker);
                break;
            }

            case PawnJobKind.ConstructStructure:
            {
                MaterialId mat = ActiveOrder.BuildMaterial != MaterialId.None
                    ? ActiveOrder.BuildMaterial
                    : MaterialId.RockGranite;

                if (voxelWorld.PlaceOrSealVoxel(tx, ty, tz, mat, out _, playerBuilt: true))
                {
                    worldModified = true;
                }
                CompleteCurrentJob(needTracker);
                break;
            }

            case PawnJobKind.HarvestCrop:
            case PawnJobKind.HaulToStockpile:
            {
                if (CarriedMaterial != MaterialId.None)
                {
                    // Delivery leg: the pawn stands at the stockpile and puts the carried load into it.
                    Stockpile!.Deposit(CarriedMaterial, CarriedUnits);
                    TotalUnitsHauled += CarriedUnits;
                    LastDelivery = (CarriedMaterial, CarriedUnits);
                    CompleteCurrentJob(needTracker);
                    break;
                }

                // The yield or the item is a real load: the pawn carries it to the colony stockpile.
                // Ask for the path to the stockpile first: without a path the crop or the item stays in place.
                if (!TryRequestStockpilePath(voxelWorld, currentPosition, microTickIndex))
                {
                    CompleteCurrentJob(needTracker);
                    break;
                }

                if (CurrentJob == PawnJobKind.HarvestCrop)
                {
                    // The flora engine removes the crop voxel and its crop record. An immature crop stays: the job ends.
                    if (FloraEngine == null || !FloraEngine.HarvestCrop(tx, ty, tz, voxelWorld, out HarvestYield yield) || yield.PlumpHelmets == 0)
                    {
                        Locomotion.CancelPath();
                        CompleteCurrentJob(needTracker);
                        break;
                    }

                    worldModified = true;
                    BeginCarry(Voxel.CreateSolid(MaterialId.FloraPlumpHelmet), (int)yield.PlumpHelmets);
                    break;
                }

                // Haul pick-up leg: the item is the loose solid block at the order cell (of the order material, if the order names one).
                // Loose = air above and on the 4 sides: a haul never digs into terrain (excavation needs a strike, Law IX).
                Voxel item = voxelWorld.GetVoxel(tx, ty, tz);
                bool isLoose = voxelWorld.GetVoxel(tx, ty + 1, tz).IsAir &&
                               voxelWorld.GetVoxel(tx + 1, ty, tz).IsAir && voxelWorld.GetVoxel(tx - 1, ty, tz).IsAir &&
                               voxelWorld.GetVoxel(tx, ty, tz + 1).IsAir && voxelWorld.GetVoxel(tx, ty, tz - 1).IsAir;
                bool isItem = item.IsSolid && isLoose && (ActiveOrder.BuildMaterial == MaterialId.None || item.Material == ActiveOrder.BuildMaterial);
                if (!isItem)
                {
                    LastHaulRefusal = HaulRefusal.NoItem;
                    Locomotion.CancelPath();
                    CompleteCurrentJob(needTracker);
                    break;
                }

                voxelWorld.SetVoxel(tx, ty, tz, Voxel.Air);
                worldModified = true;
                BeginCarry(item, units: 1);
                break;
            }
        }
    }

    /// <summary>
    /// Requests the path to the stockpile for the delivery leg. Returns false (and sets <see cref="LastHaulRefusal"/>)
    /// when there is no stockpile or no path to it.
    /// </summary>
    private bool TryRequestStockpilePath(VoxelWorld voxelWorld, Vector3 currentPosition, ulong currentTick)
    {
        if (Stockpile == null || _jobPathfinder == null)
        {
            LastHaulRefusal = HaulRefusal.NoStockpile;
            return false;
        }

        _deliveryGoal = ResolveStockpileStandPosition(voxelWorld, Stockpile.Position);
        if (!RequestJobPath(_jobPathfinder, voxelWorld, currentPosition, _deliveryGoal, currentTick))
        {
            LastHaulRefusal = HaulRefusal.NoPathToStockpile;
            return false;
        }

        return true;
    }

    private Vector3 _deliveryGoal;

    /// <summary>
    /// The delivery goal: the stockpile feet position if a pawn can stand there, else the nearest stand cell
    /// within 3 cells (the stockpile cell can hold blocks or a structure).
    /// </summary>
    private static Vector3 ResolveStockpileStandPosition(VoxelWorld world, Vector3 stockpilePosition)
    {
        Vector3 foot = ZeroAllocPathfinderSteering.ResolveFootBlock(world, stockpilePosition);
        if (VoxelPathfinder.IsValidStandPosition(world, foot)) return new Vector3(foot.X + 0.5f, foot.Y + 1.0f, foot.Z + 0.5f);

        const int searchRadius = 3; // cells around the stockpile (UI bound of the stockpile area)
        int fx = (int)foot.X, fy = (int)foot.Y, fz = (int)foot.Z;
        for (int r = 1; r <= searchRadius; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue; // ring r only: nearest first
                    for (int dy = -searchRadius; dy <= searchRadius; dy++)
                        if (VoxelPathfinder.IsValidStandPosition(world, fx + dx, fy + dy, fz + dz))
                            return new Vector3(fx + dx + 0.5f, fy + dy + 1.0f, fz + dz + 0.5f);
                }

        return stockpilePosition;
    }

    /// <summary>Starts the delivery leg: the pawn carries <paramref name="load"/> to the stockpile on the requested path.</summary>
    private void BeginCarry(in Voxel load, int units)
    {
        _carriedVoxel = load;
        CarriedMaterial = load.Material;
        CarriedUnits = units;
        CurrentGoalPosition = _deliveryGoal;
        IsInteractingAtGoal = false;
        _lastReplanPosition = new Vector2(float.NaN);
        _replansInOnePlace = 0;
    }

    // Cells next to the feet where a load can go down, nearest first.
    private static readonly (int dx, int dz)[] PutDownOffsets =
    [
        (1, 0), (-1, 0), (0, 1), (0, -1),
        (1, 1), (1, -1), (-1, 1), (-1, -1)
    ];

    /// <summary>
    /// Puts the carried load down as a real voxel: on the first free cell next to the feet that has solid ground
    /// below. If no such cell exists, the load goes into the cell of the feet (the pawn then steps up onto it).
    /// </summary>
    /// <summary>True when the pawn carries nothing, or when it put its old load down (a new job never loses it).</summary>
    private bool TryPutDownOldLoad(IVoxelVolume volume, Vector3 feet) =>
        CarriedMaterial == MaterialId.None || (volume is VoxelWorld world && PutDownLoad(world, feet));

    /// <summary>
    /// Puts the carried load down as a voxel: in the first cell next to the feet column (nearest first) that is air
    /// with solid ground below, searched from the feet level down. The feet column is never used (the pawn stands
    /// there), and a cell that is not air (solid, fluid, a placed voxel) is never written: mass is kept.
    /// If no cell is free, the pawn keeps the load and tries again on the next tick.
    /// </summary>
    private bool PutDownLoad(VoxelWorld voxelWorld, Vector3 feet)
    {
        const int maxDropCells = 3; // a load can drop to the ground at most 3 cells below the feet (the pathfinder drop limit)
        int fx = (int)MathF.Floor(feet.X);
        int fy = (int)MathF.Floor(feet.Y + 1e-3f); // same foot-cell rule as AgentGravityGrounding
        int fz = (int)MathF.Floor(feet.Z);
        foreach (var (dx, dz) in PutDownOffsets)
        {
            int cx = fx + dx, cz = fz + dz;
            for (int cy = fy; cy >= fy - maxDropCells; cy--)
            {
                if (!voxelWorld.GetVoxel(cx, cy, cz).IsAir) break; // the drop stops at the first cell that is not air
                if (!voxelWorld.GetVoxel(cx, cy - 1, cz).IsSolid) continue;

                voxelWorld.SetVoxel(cx, cy, cz, in _carriedVoxel);
                LastPutDownCell = (cx, cy, cz);
                LastPutDownMaterial = CarriedMaterial;
                TotalLoadsPutDown++;
                CarriedMaterial = MaterialId.None;
                CarriedUnits = 0;
                return true;
            }
        }

        return false;
    }

    /// <summary>Cell of the last load that the pawn put down (see <see cref="TotalLoadsPutDown"/>). The caller remeshes it.</summary>
    public (int X, int Y, int Z) LastPutDownCell { get; private set; }

    /// <summary>Material of the last load that the pawn put down.</summary>
    public MaterialId LastPutDownMaterial { get; private set; }

    /// <summary>Material and units of the last delivery into the stockpile (see <see cref="TotalUnitsHauled"/>).</summary>
    public (MaterialId Material, int Units) LastDelivery { get; private set; }

    private void CompleteCurrentJob(PawnNeedTracker needTracker)
    {
        Trace(JobTraceKind.JobEnded, CurrentGoalPosition, CurrentGoalPosition, PathFailReason.None, 0);
        needTracker.PhysicalExertion = 0.0f;
        CarriedMaterial = MaterialId.None;
        CarriedUnits = 0;
        CurrentJob = PawnJobKind.Idle;
        IsInteractingAtGoal = false;
        ActiveOrder = default;
        ActiveJobAccumulatedDamage = 0.0f;
    }

    private void PauseJobRequests(PawnJobKind job, ulong tick)
    {
        _pausedJob = job;
        _jobRequestPauseUntilTick = tick + IdleRestTicks;
    }

    private void ExecuteGoalInteraction(
        PawnNeedTracker needTracker,
        IVoxelVolume volume,
        Vector3 currentPosition,
        ulong microTickIndex,
        out bool worldModified)
    {
        worldModified = false;
        switch (CurrentJob)
        {
            case PawnJobKind.SeekFood:
                bool consumedRealFood =
                    (_eatsFromStockpile && Stockpile != null && TryWithdrawStockpileFood(Stockpile, 1) == 1) ||
                    (_eatsFromContainer && FoodContainer != null && TryConsumeContainerFood(FoodContainer));
                if (consumedRealFood)
                {
                    needTracker.IngestFood(MealFoodValue);
                    TotalFoodConsumed++;
                    _eatsFromStockpile = false;
                    _eatsFromContainer = false;
                    CurrentJob = PawnJobKind.Idle;
                    IsInteractingAtGoal = false;
                }
                else
                {
                    // Stockpile/container is empty or unavailable: transition to foraging instead of magically restoring hunger
                    _eatsFromStockpile = false;
                    _eatsFromContainer = false;
                    CurrentJob = PawnJobKind.ForageFood;
                    ConfigureForageGoal(volume, currentPosition, CurrentGoalPosition);
                    if (_hasForageTarget && _jobPathfinder != null)
                    {
                        IsInteractingAtGoal = false;
                        if (!RequestJobPath(_jobPathfinder, volume, currentPosition, CurrentGoalPosition, microTickIndex))
                        {
                            CurrentJob = PawnJobKind.Idle;
                        }
                    }
                    else
                    {
                        CurrentJob = PawnJobKind.Idle;
                        IsInteractingAtGoal = false;
                    }
                }
                break;

            case PawnJobKind.ForageFood:
                if (volume is VoxelWorld vw && TryHarvestWildForage(vw, currentPosition, out int harvestedUnits))
                {
                    worldModified = true;
                    TotalForagedUnits += harvestedUnits;
                    TotalFoodConsumed++;
                    needTracker.IngestFood(MealFoodValue);
                    if (harvestedUnits > 1 && Stockpile != null && !Stockpile.IsUnlimited)
                    {
                        Stockpile.Deposit(MaterialId.FloraPlumpHelmet, harvestedUnits - 1);
                    }
                }
                CurrentJob = PawnJobKind.Idle;
                IsInteractingAtGoal = false;
                break;

            case PawnJobKind.SeekBed:
                bool hasShelter = HasOverheadShelter(volume, CurrentGoalPosition);
                bool hasClaimedBed = BedPool != null && ClaimedBedSlot >= 0;
                bool hasBed = hasClaimedBed && HasBedOrPreparedFloor(volume, CurrentGoalPosition);
                needTracker.IsIndoors = hasShelter;
                needTracker.BedQualityComfort = hasBed
                    ? (hasShelter ? 0.88f : 0.68f)
                    : (hasShelter ? 0.35f : 0.15f);
                needTracker.IsSleeping = true;

                float circadianWeight = 0.70f + ((1.0f - Math.Clamp(_daylight01, 0.0f, 1.0f)) * 0.65f);
                float shelterWeight = hasShelter ? 1.0f : 0.65f;
                float bedWeight = (0.50f + (needTracker.BedQualityComfort * 0.70f)) * (hasBed ? 1.0f : 0.45f);
                float maxSleepRest = hasBed ? 0.95f : 0.55f;
                float restGain = (NeedConstants.BaseRestGainPerTick * 4.0f) * bedWeight * circadianWeight * shelterWeight;
                needTracker.RestEnergy = MathF.Min(maxSleepRest, needTracker.RestEnergy + restGain);

                if (needTracker.RestEnergy >= maxSleepRest)
                {
                    needTracker.IsSleeping = false;
                    ReleaseClaimedBed();
                    CurrentJob = PawnJobKind.Idle;
                    IsInteractingAtGoal = false;
                }
                break;

            case PawnJobKind.SeekRecreation:
                // Gain joy and complete job
                needTracker.GainRecreation(RecreationKind.Social, 0.40f);
                CurrentJob = PawnJobKind.Idle;
                IsInteractingAtGoal = false;
                break;

            case PawnJobKind.ExecuteBreakDirective:
                // Continue break execution until broken state resolves
                break;
        }
    }

    private void ReleaseClaimedBed()
    {
        if (ClaimedBedSlot >= 0)
        {
            BedPool?.ReleaseBin(ClaimedBedSlot);
            ClaimedBedSlot = -1;
        }
    }

    private bool HasAnyFoodSource() =>
        (Stockpile != null && HasStockpileFood(Stockpile)) ||
        (FoodContainer != null && HasContainerFood(FoodContainer));

    private static bool IsEdibleArchetype(SimItemArchetypeId id) => id is
        SimItemArchetypeId.HardtackDwarfBread or
        SimItemArchetypeId.CaveMushroomStew or
        SimItemArchetypeId.PlumpHelmetMushroom or
        SimItemArchetypeId.CaveWheatSheaf or
        SimItemArchetypeId.SweetPodBulb or
        SimItemArchetypeId.DriedSeaFish or
        SimItemArchetypeId.RawFleshMorsel;

    private static bool HasContainerFood(SimItemContainer container)
    {
        for (int i = 0; i < container.Capacity; i++)
        {
            if (container.IsSlotOccupied(i) && IsEdibleArchetype(container.GetSlot(i).Archetype))
            {
                return true;
            }
        }
        return false;
    }

    private static bool TryConsumeContainerFood(SimItemContainer container)
    {
        for (int i = 0; i < container.Capacity; i++)
        {
            if (container.IsSlotOccupied(i) && IsEdibleArchetype(container.GetSlot(i).Archetype))
            {
                return container.TryExtractItem(i, out _);
            }
        }
        return false;
    }

    private static bool HasStockpileFood(ConstructionMaterialStockpile stockpile)
    {
        if (stockpile.IsUnlimited) return false;
        return stockpile.GetUnits(MaterialId.FloraPlumpHelmet) > 0
            || stockpile.GetUnits(MaterialId.FloraCaveWheat) > 0
            || stockpile.GetUnits(MaterialId.FloraSporeCap) > 0;
    }

    private static int TryWithdrawStockpileFood(ConstructionMaterialStockpile stockpile, int maxUnits)
    {
        if (stockpile.IsUnlimited || maxUnits <= 0) return 0;
        int taken = stockpile.Withdraw(MaterialId.FloraPlumpHelmet, maxUnits);
        if (taken < maxUnits) taken += stockpile.Withdraw(MaterialId.FloraCaveWheat, maxUnits - taken);
        if (taken < maxUnits) taken += stockpile.Withdraw(MaterialId.FloraSporeCap, maxUnits - taken);
        return taken;
    }

    private void ConfigureForageGoal(IVoxelVolume volume, Vector3 currentPosition, Vector3 fallbackGoal)
    {
        _hasForageTarget = false;
        _forageTargetMaterial = MaterialId.None;

        if (FloraEngine != null)
        {
            var crops = FloraEngine.Crops;
            float bestDistSq = float.PositiveInfinity;
            int bestIdx = -1;
            for (int i = 0; i < crops.Length; i++)
            {
                ref readonly var crop = ref crops[i];
                if (!crop.Active || crop.Stage != FungalGrowthStage.Mature) continue;
                float dSq = Vector3.DistanceSquared(currentPosition, new Vector3(crop.WorldX + 0.5f, crop.WorldY, crop.WorldZ + 0.5f));
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
            {
                ref readonly var chosen = ref crops[bestIdx];
                _hasForageTarget = true;
                _forageTargetX = chosen.WorldX;
                _forageTargetY = chosen.WorldY;
                _forageTargetZ = chosen.WorldZ;
                _forageTargetMaterial = MaterialId.FloraPlumpHelmet;
                if (TryResolveAdjacentStandPosition(volume, _forageTargetX, _forageTargetY, _forageTargetZ, currentPosition, out Vector3 standPos))
                {
                    CurrentGoalPosition = standPos;
                    return;
                }
            }
        }

        // Scan nearby loaded voxels for wild edible flora (Plump Helmet, Spore Cap, Cave Wheat)
        int cx = (int)MathF.Floor(currentPosition.X);
        int cy = (int)MathF.Floor(currentPosition.Y);
        int cz = (int)MathF.Floor(currentPosition.Z);
        for (int r = 1; r <= 12; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    for (int dy = -2; dy <= 3; dy++)
                    {
                        int x = cx + dx, y = cy + dy, z = cz + dz;
                        MaterialId mat = volume.GetVoxel(x, y, z).Material;
                        if (mat is MaterialId.FloraPlumpHelmet or MaterialId.FloraSporeCap or MaterialId.FloraCaveWheat)
                        {
                            _hasForageTarget = true;
                            _forageTargetX = x;
                            _forageTargetY = y;
                            _forageTargetZ = z;
                            _forageTargetMaterial = mat;
                            if (TryResolveAdjacentStandPosition(volume, x, y, z, currentPosition, out Vector3 standPos))
                            {
                                CurrentGoalPosition = standPos;
                                return;
                            }
                        }
                    }
                }
            }
        }

        CurrentGoalPosition = fallbackGoal;
    }

    private bool TryHarvestWildForage(VoxelWorld vw, Vector3 currentPosition, out int harvestedUnits)
    {
        harvestedUnits = 0;
        if (_hasForageTarget && TryHarvestFloraCell(vw, _forageTargetX, _forageTargetY, _forageTargetZ, out harvestedUnits))
        {
            return true;
        }

        int cx = (int)MathF.Floor(currentPosition.X);
        int cy = (int)MathF.Floor(currentPosition.Y);
        int cz = (int)MathF.Floor(currentPosition.Z);
        for (int r = 0; r <= 2; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    for (int dy = -1; dy <= 2; dy++)
                    {
                        if (TryHarvestFloraCell(vw, cx + dx, cy + dy, cz + dz, out harvestedUnits))
                        {
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }

    private bool TryHarvestFloraCell(VoxelWorld vw, int x, int y, int z, out int harvestedUnits)
    {
        harvestedUnits = 0;
        MaterialId mat = vw.GetVoxel(x, y, z).Material;
        if (mat == MaterialId.FloraPlumpHelmet)
        {
            if (FloraEngine != null && FloraEngine.HarvestCrop(x, y, z, vw, out var yield) && yield.PlumpHelmets > 0)
            {
                harvestedUnits = (int)yield.PlumpHelmets;
                return true;
            }
            vw.SetVoxel(x, y, z, Voxel.Air);
            harvestedUnits = 1;
            return true;
        }
        if (mat is MaterialId.FloraSporeCap or MaterialId.FloraCaveWheat)
        {
            if (FloraEngine != null && mat == MaterialId.FloraSporeCap && FloraEngine.HarvestCanopy(x, y, z, vw, out var canopy) && canopy.ForagedCaps > 0)
            {
                harvestedUnits = (int)canopy.ForagedCaps;
                return true;
            }
            vw.SetVoxel(x, y, z, Voxel.Air);
            harvestedUnits = 1;
            return true;
        }
        return false;
    }

    private static bool HasOverheadShelter(IVoxelVolume volume, Vector3 pos)
    {
        int ix = (int)MathF.Floor(pos.X);
        int iy = (int)MathF.Floor(pos.Y);
        int iz = (int)MathF.Floor(pos.Z);
        for (int dy = 2; dy <= 10; dy++)
        {
            if (volume.GetVoxel(ix, iy + dy, iz).IsSolid)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasBedOrPreparedFloor(IVoxelVolume volume, Vector3 pos) =>
        ColonistLogisticsEngine.HasBedOrPreparedFloor(volume, pos);
}
