using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Settlements;

public enum HumanCastleActivity : byte
{
    Idle = 0,
    /// <summary>Sleep in the ward. Restores the rest need of the <see cref="PawnNeedTracker"/>.</summary>
    Rest = 1,
    /// <summary>Eat at the cistern.</summary>
    Eat = 2,
    WalkToQuarry = 3,
    /// <summary>Cut one voxel at a time out of the quarry face.</summary>
    Quarry = 4,
    /// <summary>Carry stone (or timber) to the next voxel of the course.</summary>
    Haul = 5,
    /// <summary>Lay the carried block into its planned cell.</summary>
    Lay = 6,
    /// <summary>No work can go on now; <see cref="HumanCastleSettlementEngine.WaitReason"/> says why.</summary>
    Wait = 7,
    /// <summary>Forage wild flora or hunt game outside the gate when the castle larder is empty.</summary>
    Forage = 8
}

/// <summary>Why the build does not go on.</summary>
public enum HumanCastleWaitReason : byte
{
    None = 0,
    NoWorkers = 1,
    NoReachableStone = 2,
    ChunksNotLoaded = 3,
    Done = 4
}

/// <summary>Blittable render state of one human for a future presenter (copy it through a double buffer).</summary>
public readonly record struct HumanCastleRenderState(int Id, Vector3 Position, HumanCastleActivity Activity, MaterialId CarriedMaterial, byte CarriedUnits);

/// <summary>Blittable summary for a HUD or chat line.</summary>
public readonly record struct HumanCastleTelemetry(
    int Population,
    int JobsDone,
    int JobsTotal,
    int OpsDone,
    int OpsTotal,
    int StoneQuarried,
    int StonePlaced,
    int StoneInHands,
    int SpoilRemoved,
    int BlockedOps,
    HumanCastleWaitReason WaitReason,
    int Resting,
    int Eating,
    int Quarrying,
    int Hauling,
    int Laying,
    int Waiting);

/// <summary>
/// Fixed-tick (60 Hz) simulation of the humans who build one castle. They quarry stone from a real quarry face (a
/// voxel query of the world), carry it, and lay the plan course by course. Build speed comes from the number of
/// workers, the carry distance and the mason time per voxel; there is no build timer. Needs reuse the repository's
/// <see cref="PawnNeedTracker"/> (species <see cref="SubterraneanSpeciesKind.Human"/>), as the colonists do, so that
/// the castle has no parallel needs model. Stone is conserved: voxels cut = units carried = voxels laid.
/// All state is pre-allocated; <see cref="StepMicroTick"/> and <see cref="ProjectRenderStates"/> allocate nothing.
/// </summary>
public sealed class HumanCastleSettlementEngine
{
    /// <summary>Buffer capacity. The live count comes from the <c>HumanCastlePopulation</c> slider.</summary>
    public const int MaxHumans = 64;

    private const int QuarryDepthLimit = 24;          // deepest cut of one quarry column (scan bound)
    private const int QuarryScanRingWidth = 8;        // width of the band that the quarry scan searches (scan bound)
    private const float ArriveDistance = 1.5f;        // a worker reaches a cell when it is this near (reach of an arm and a tool)

    /// <summary>Buffer capacity of the record of quarry cuts (for the restamp after a chunk reload).</summary>
    public const int MaxCutCells = 65536;

    private struct Human
    {
        public PawnNeedTracker Needs;
        public Vector3 Position;
        public Vector3 Target;
        public HumanCastleActivity Activity;
        public HumanCastleActivity NextActivity;
        public MaterialId CarriedMaterial;
        public int Carried;
        public int ClaimedOp;
        public int ClaimedBedSlot;
        public float Work;
    }

    private readonly HumanCastlePlan _plan;
    private readonly HumanCastleSettings _settings;
    private readonly Human[] _humans = new Human[MaxHumans];
    private readonly bool[] _bedSlotClaimed = new bool[MaxHumans];
    private readonly int[] _jobLaid;
    private readonly int _population;
    private readonly float _stepPerTick;
    public ConstructionMaterialStockpile? ColonyStockpile { get; set; }
    public int FoodStoreUnits { get; private set; }
    public int BedCount { get; set; }
    public int ClaimedBedCount { get; private set; }
    private int _discoveredWardBeds;

    private float _daylight01 = 1.0f;
    private bool _hasExternalDaylightOverride;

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
    public int TotalFoodConsumed { get; private set; }
    public int TotalForagedUnits { get; private set; }

    /// <summary>Total real food units available across the attached <see cref="ColonyStockpile"/> and local castle larder.</summary>
    public int AvailableFoodUnits => FoodStoreUnits + GetStockpileFoodUnits();

    public void RestockFood(int units)
    {
        if (units > 0) FoodStoreUnits += units;
    }

    /// <summary>Withdraws up to <paramref name="maxUnits"/> real food units from the castle larder/stockpile.</summary>
    public int WithdrawFoodUnits(int maxUnits)
    {
        if (maxUnits <= 0) return 0;
        int withdrawn = 0;
        if (ColonyStockpile != null && !ColonyStockpile.IsUnlimited)
        {
            withdrawn += ColonyStockpile.Withdraw(MaterialId.FloraPlumpHelmet, maxUnits - withdrawn);
            if (withdrawn < maxUnits) withdrawn += ColonyStockpile.Withdraw(MaterialId.FloraCaveWheat, maxUnits - withdrawn);
            if (withdrawn < maxUnits) withdrawn += ColonyStockpile.Withdraw(MaterialId.FloraSporeCap, maxUnits - withdrawn);
        }
        if (withdrawn < maxUnits && FoodStoreUnits > 0)
        {
            int localTake = Math.Min(FoodStoreUnits, maxUnits - withdrawn);
            FoodStoreUnits -= localTake;
            withdrawn += localTake;
        }
        return withdrawn;
    }

    private int GetStockpileFoodUnits()
    {
        if (ColonyStockpile == null || ColonyStockpile.IsUnlimited) return 0;
        return ColonyStockpile.GetUnits(MaterialId.FloraPlumpHelmet)
             + ColonyStockpile.GetUnits(MaterialId.FloraCaveWheat)
             + ColonyStockpile.GetUnits(MaterialId.FloraSporeCap);
    }

    private bool TryConsumeOneFoodUnit()
    {
        if (WithdrawFoodUnits(1) == 1)
        {
            TotalFoodConsumed++;
            return true;
        }
        return false;
    }

    private readonly float _workPerTick;
    private readonly int[] _activityCounts = new int[9];
    private readonly bool[] _opLaid;
    private readonly int[] _cutCells = new int[MaxCutCells * 3];
    private int _cutCount;

    /// <summary>Tracked chunks that the reload check visits each tick (round robin; it bounds the lock traffic).</summary>
    public const int ChunksCheckedPerTick = 4;

    // Every chunk that holds a planned voxel or a quarry cut, and what the engine saw there at its last visit.
    // The table is sized from the plan and the quarry band, so no planned voxel or cut falls outside it.
    private readonly ChunkCoord[] _trackedChunks;
    private readonly VoxelChunk?[] _seenChunk;
    private int _trackedCount;
    private int _checkCursor;
    private readonly int[] _opChunk;
    private readonly int[] _cutChunk = new int[MaxCutCells];

    private int _currentJob;
    private int _claimCursor;
    private int _quarryX;
    private int _quarryZ;
    private bool _hasQuarry;
    private int _stoneOpsRemaining;

    public HumanCastlePlan Plan => _plan;
    public int Population => _population;
    public int JobsDone => _currentJob;
    public int OpsDone { get; private set; }
    public int StoneQuarried { get; private set; }
    public int StonePlaced { get; private set; }
    public int SpoilRemoved { get; private set; }
    public int BlockedOps { get; private set; }
    public HumanCastleWaitReason WaitReason { get; private set; }
    public bool WorldModifiedThisTick { get; private set; }
    public bool IsComplete => _currentJob >= _plan.JobCount;
    public (int X, int Z) QuarryColumn => (_quarryX, _quarryZ);
    public bool HasQuarry => _hasQuarry;

    /// <summary>Voxels written again after the streamer reloaded (regenerated) the castle site.</summary>
    public int RestampedVoxels { get; private set; }

    public int StoneInHands
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _population; i++) n += _humans[i].CarriedMaterial == _plan.Stone ? _humans[i].Carried : 0;
            return n;
        }
    }

    public HumanCastleSettlementEngine(HumanCastlePlan plan, in HumanCastleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(plan);
        _plan = plan;
        _settings = settings;
        _population = Math.Clamp(settings.Population, 0, MaxHumans);
        _stepPerTick = settings.WalkSpeed / SimulationConstants.MicroTicksPerSecond;
        _workPerTick = 1.0f / MathF.Max(1.0f, settings.MasonSecondsPerVoxel * SimulationConstants.MicroTicksPerSecond);
        _jobLaid = new int[plan.JobCount];
        _opLaid = new bool[plan.OpCount];
        _opChunk = new int[plan.OpCount];
        var planChunks = new System.Collections.Generic.HashSet<ChunkCoord>();
        foreach (ref readonly HumanCastleVoxelOp op in plan.Ops)
        {
            planChunks.Add(VoxelWorld.WorldToChunk(op.X, op.Y, op.Z, out _, out _, out _));
        }
        int bandChunks = ((2 * (plan.Reach + 3 + QuarryScanRingWidth)) / VoxelChunk.SizeX) + 2;
        int quarryLayers = (QuarryDepthLimit / VoxelChunk.SizeY) + 2;
        _trackedChunks = new ChunkCoord[planChunks.Count + (bandChunks * bandChunks * quarryLayers)];
        _seenChunk = new VoxelChunk?[_trackedChunks.Length];
        for (int i = 0; i < plan.OpCount; i++)
        {
            ref readonly HumanCastleVoxelOp op = ref plan.Ops[i];
            _opChunk[i] = TrackChunk(VoxelWorld.WorldToChunk(op.X, op.Y, op.Z, out _, out _, out _));
        }
        foreach (ref readonly HumanCastleVoxelOp op in plan.Ops)
        {
            _stoneOpsRemaining += op.Material == plan.Stone ? 1 : 0;
        }

        // The builders camp at the gate, outside the wall.
        (int gx, int gz) = plan.GateOutside;
        for (int i = 0; i < _population; i++)
        {
            int x = gx + (i % 4) - 2, z = gz + (i / 4 % 4) - 2;
            _humans[i] = new Human
            {
                Needs = new PawnNeedTracker((ulong)(i + 1), SubterraneanSpeciesKind.Human),
                Position = new Vector3(x + 0.5f, plan.G(x, z) + 1, z + 0.5f),
                ClaimedOp = -1,
                ClaimedBedSlot = -1,
                Activity = HumanCastleActivity.Idle
            };
        }
    }

    public int GetActivityCount(HumanCastleActivity activity) => _activityCounts[(int)activity];

    /// <summary>Advances the builders by one 60 Hz tick using explicit <paramref name="daylight01"/> circadian rhythm.</summary>
    public void StepMicroTick(ulong microTick, VoxelWorld world, float daylight01)
    {
        Daylight01 = Math.Clamp(daylight01, 0.0f, 1.0f);
        StepMicroTick(microTick, world);
    }

    /// <summary>Advances the builders by one 60 Hz tick. Writes laid and cut voxels into <paramref name="world"/>.</summary>
    public void StepMicroTick(ulong microTick, VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        WorldModifiedThisTick = false;
        Array.Clear(_activityCounts);
        AdvanceFinishedJobs();

        // The streamer generates a chunk from the seed each time it loads it again. Write back what that chunk lost.
        RestampReloadedChunks(world);

        if (IsComplete)
        {
            WaitReason = HumanCastleWaitReason.Done;
        }
        else if (_population == 0)
        {
            WaitReason = HumanCastleWaitReason.NoWorkers;
        }
        else if (!IsLoaded(world, _plan.Site.CenterX, _plan.Site.SurfaceY, _plan.Site.CenterZ))
        {
            WaitReason = HumanCastleWaitReason.ChunksNotLoaded;
            return;
        }
        else
        {
            WaitReason = HumanCastleWaitReason.None;
            // Look for a quarry face once a second while there is none (the scan reads many voxels).
            if (!_hasQuarry && microTick % SimulationConstants.MicroTicksPerSecond == 0)
            {
                FindQuarry(world);
            }
        }

        if (!_hasExternalDaylightOverride)
        {
            _daylight01 = WorldDaylightCycle.ComputeDaylight01(microTick);
        }

        if ((microTick % 60UL) == 0UL)
        {
            _discoveredWardBeds = CountPreparedWardBeds(world);
        }

        int effectiveBedCount = Math.Min(MaxHumans, Math.Max(BedCount, _discoveredWardBeds));
        float clampedDaylight = Math.Clamp(_daylight01, 0.0f, 1.0f);
        float circadianMultiplier = 0.70f + ((1.0f - clampedDaylight) * 0.65f);

        for (int i = 0; i < _population; i++)
        {
            ref Human h = ref _humans[i];
            h.Needs.PhysicalExertion = h.Activity is HumanCastleActivity.Quarry or HumanCastleActivity.Haul or HumanCastleActivity.Lay or HumanCastleActivity.Forage ? 1.0f : 0.0f;
            bool sheltered = HasOverheadShelter(world, h.Position);
            bool hasPreparedFloor = HasBedOrPreparedFloor(world, h.Position);
            bool hasBed = h.ClaimedBedSlot >= 0 && hasPreparedFloor;
            h.Needs.IsIndoors = sheltered;
            h.Needs.BedQualityComfort = hasBed
                ? (sheltered ? 0.88f : 0.65f)
                : (sheltered ? 0.35f : 0.15f);
            h.Needs.StepSimulationTicks(microTick);
            if (h.Needs.IsSleeping)
            {
                float bedMultiplier = hasBed ? 1.0f : 0.40f;
                float shelterMultiplier = sheltered ? 1.0f : 0.65f;
                float baseGain = NeedConstants.BaseRestGainPerTick * (0.5f + h.Needs.BedQualityComfort * 0.7f);
                float circadianDelta = baseGain * ((circadianMultiplier * shelterMultiplier * bedMultiplier) - 1.0f);
                float maxRest = hasBed ? 1.0f : 0.55f;
                h.Needs.RestEnergy = Math.Clamp(h.Needs.RestEnergy + circadianDelta, 0.0f, maxRest);
            }
            StepHuman(i, ref h, world, clampedDaylight, hasBed, effectiveBedCount);
            _activityCounts[(int)h.Activity]++;
        }
    }

    private void StepHuman(int workerIndex, ref Human h, VoxelWorld world, float clampedDaylight, bool hasBed, int effectiveBedCount)
    {
        // Needs first, but never in the middle of a claimed block: the block is laid before the worker leaves.
        if (h.ClaimedOp < 0 && h.Activity is not (HumanCastleActivity.Rest or HumanCastleActivity.Eat or HumanCastleActivity.Forage))
        {
            float circadianRestThreshold = 0.28f + ((1.0f - clampedDaylight) * 0.37f);
            if (ContinuousNeedCurves.GetRestStage(h.Needs.RestEnergy) >= RestStage.Tired || h.Needs.RestEnergy < circadianRestThreshold)
            {
                h.Activity = HumanCastleActivity.Rest;
                h.Target = TryClaimBedSlot(workerIndex, effectiveBedCount, ref h, out Vector3 bunkTarget)
                    ? bunkTarget
                    : CellCentre(_plan.WellX - 1 + ((workerIndex % 3) - 1), _plan.WellZ + (((workerIndex / 3) % 3) - 1));
                h.Needs.IsSleeping = false;
            }
            else if (ContinuousNeedCurves.GetHungerStage(h.Needs.FoodSaturation) >= HungerStage.Hungry)
            {
                if (AvailableFoodUnits > 0)
                {
                    h.Activity = HumanCastleActivity.Eat;
                    h.Target = CellCentre(_plan.WellX + 1, _plan.WellZ);
                }
                else
                {
                    BeginForage(workerIndex, ref h);
                }
            }
        }

        switch (h.Activity)
        {
            case HumanCastleActivity.Rest:
                if (!h.Needs.IsSleeping)
                {
                    if (MoveTowards(ref h, world))
                    {
                        if (h.ClaimedBedSlot < 0 && effectiveBedCount > 0)
                        {
                            TryClaimBedSlot(workerIndex, effectiveBedCount, ref h, out _);
                        }
                        h.Needs.IsSleeping = true;
                    }
                    return;
                }
                float wakeTarget = hasBed ? 0.90f : 0.55f;
                if (h.Needs.RestEnergy >= wakeTarget)
                {
                    h.Needs.IsSleeping = false;
                    ReleaseBedSlot(ref h);
                    h.Activity = HumanCastleActivity.Idle;
                }
                return;

            case HumanCastleActivity.Eat:
                if (MoveTowards(ref h, world))
                {
                    if (TryConsumeOneFoodUnit())
                    {
                        h.Needs.IngestFood(0.85f);
                        h.Activity = HumanCastleActivity.Idle;
                    }
                    else
                    {
                        // Stockpile ran empty while walking: transition to real wild foraging instead of free food
                        BeginForage(workerIndex, ref h);
                    }
                }
                return;

            case HumanCastleActivity.Forage:
                if (MoveTowards(ref h, world))
                {
                    StepForage(ref h, world);
                }
                return;

            case HumanCastleActivity.WalkToQuarry:
                if (MoveTowards(ref h, world)) h.Activity = HumanCastleActivity.Quarry;
                return;

            case HumanCastleActivity.Quarry:
                StepQuarry(ref h, world);
                return;

            case HumanCastleActivity.Haul:
                if (MoveTowards(ref h, world)) h.Activity = HumanCastleActivity.Lay;
                return;

            case HumanCastleActivity.Lay:
                h.Work += _workPerTick;
                if (h.Work >= 1.0f && LayClaimedOp(ref h, world))
                {
                    h.Work = 0.0f;
                    h.Activity = HumanCastleActivity.Idle;
                }
                return;

            default:
                ChooseWork(ref h);
                return;
        }
    }

    private void ChooseWork(ref Human h)
    {
        if (IsComplete)
        {
            h.Activity = HumanCastleActivity.Wait;
            return;
        }

        int op = PeekClaimableOp();
        if (op < 0)
        {
            h.Activity = HumanCastleActivity.Wait; // the course below is still in work
            return;
        }

        bool needsStone = _plan.Ops[op].Material == _plan.Stone;
        if (needsStone && (h.Carried == 0 || h.CarriedMaterial != _plan.Stone))
        {
            // Cut only the stone that the plan still needs, less the stone that is in hands.
            if (!_hasQuarry || _stoneOpsRemaining - StoneInHands <= 0)
            {
                if (!_hasQuarry) WaitReason = HumanCastleWaitReason.NoReachableStone;
                h.Activity = HumanCastleActivity.Wait;
                return;
            }
            h.Target = CellCentre(_quarryX, _quarryZ);
            h.Activity = HumanCastleActivity.WalkToQuarry;
            return;
        }

        _claimCursor++;
        h.ClaimedOp = op;
        ref readonly HumanCastleVoxelOp target = ref _plan.Ops[op];
        if (!needsStone && h.Carried == 0)
        {
            h.CarriedMaterial = target.Material;
        }
        h.Target = new Vector3(target.X + 0.5f, target.Y, target.Z + 0.5f);
        h.Activity = HumanCastleActivity.Haul;
    }

    private void StepQuarry(ref Human h, VoxelWorld world)
    {
        if (!_hasQuarry || _quarryX != (int)MathF.Floor(h.Target.X) || _quarryZ != (int)MathF.Floor(h.Target.Z))
        {
            h.Activity = HumanCastleActivity.Idle; // another worker exhausted this face: choose again
            return;
        }

        int columnTop = _plan.G(_quarryX, _quarryZ) + 1;
        if (!IsLoaded(world, _quarryX, columnTop, _quarryZ) || !IsLoaded(world, _quarryX, columnTop - QuarryDepthLimit, _quarryZ))
        {
            return; // the streamer does not hold the quarry now: wait, do not count the face as cut out
        }

        h.Work += _workPerTick;
        if (h.Work < 1.0f)
        {
            return;
        }
        h.Work = 0.0f;

        // Cut the top voxel of the quarry column. Soil is spoil; building stone is a block to carry.
        int top = _plan.G(_quarryX, _quarryZ) + 1;
        int bottom = top - QuarryDepthLimit;
        for (int y = top; y > bottom; y--)
        {
            Voxel v = world.GetVoxel(_quarryX, y, _quarryZ);
            if (!v.IsSolid)
            {
                continue;
            }
            if (v.IsArchitectural)
            {
                break; // a built block (a wall, a floor): never quarry it; this face is closed
            }
            if (!world.SetVoxel(_quarryX, y, _quarryZ, Voxel.Air))
            {
                break;
            }
            WorldModifiedThisTick = true;
            if (_cutCount < MaxCutCells)
            {
                _cutCells[_cutCount * 3] = _quarryX;
                _cutCells[(_cutCount * 3) + 1] = y;
                _cutCells[(_cutCount * 3) + 2] = _quarryZ;
                _cutChunk[_cutCount] = TrackChunk(VoxelWorld.WorldToChunk(_quarryX, y, _quarryZ, out _, out _, out _));
                _cutCount++;
            }
            if (HumanCastleSiteLocator.IsBuildingStone(v.Material))
            {
                StoneQuarried++;
                h.Carried++;
                h.CarriedMaterial = _plan.Stone;
            }
            else
            {
                SpoilRemoved++;
            }
            if (h.Carried >= _settings.CarryCapacity || _stoneOpsRemaining - StoneInHands <= 0)
            {
                h.Activity = HumanCastleActivity.Idle;
            }
            return;
        }

        // The column is cut out to the depth limit: find a new face.
        _hasQuarry = false;
        FindQuarry(world);
        h.Activity = HumanCastleActivity.Idle;
    }

    private bool LayClaimedOp(ref Human h, VoxelWorld world)
    {
        int index = h.ClaimedOp;
        ref readonly HumanCastleVoxelOp op = ref _plan.Ops[index];
        if (!IsLoaded(world, op.X, op.Y, op.Z))
        {
            WaitReason = HumanCastleWaitReason.ChunksNotLoaded;
            return false; // keep the claim; the worker waits at the cell until the streamer loads it
        }
        h.ClaimedOp = -1;
        bool stone = op.Material == _plan.Stone;
        bool changed = WriteOp(world, in op, out bool blocked);
        _opLaid[index] = !blocked;

        WorldModifiedThisTick |= changed;
        if (blocked)
        {
            BlockedOps++; // something that is not terrain fills the cell (a tree, a dwarf wall): the block stays in hand
        }
        else if (stone)
        {
            h.Carried--;
            StonePlaced++;
        }
        if (stone)
        {
            _stoneOpsRemaining--;
        }
        if (h.Carried <= 0)
        {
            h.Carried = 0;
            h.CarriedMaterial = MaterialId.None;
        }

        // Claims never run ahead of the current job, so the op is in the current job.
        _jobLaid[_currentJob]++;
        OpsDone++;
        return true;
    }

    /// <summary>Writes one planned voxel. Only foundation and cistern ops replace terrain; other ops fill air only.</summary>
    private static bool WriteOp(VoxelWorld world, in HumanCastleVoxelOp op, out bool blocked)
    {
        Voxel current = world.GetVoxel(op.X, op.Y, op.Z);
        if (op.ReplacesTerrain)
        {
            // Footings and the cistern replace terrain only; a built block (a dwarf wall) in the cell blocks the op.
            blocked = current.IsArchitectural && current.Material != op.Material;
            if (blocked) return false;
            if (op.IsDig) return world.SetVoxel(op.X, op.Y, op.Z, Voxel.Air);
            if (op.Material == MaterialId.LiquidWater) return world.SetVoxel(op.X, op.Y, op.Z, Voxel.CreateFluid(MaterialId.LiquidWater));
            return world.SetVoxel(op.X, op.Y, op.Z, Voxel.CreateArchitectural(op.Material));
        }

        blocked = !current.IsAir && current.Material != op.Material;
        return !blocked && world.PlaceVoxel(op.X, op.Y, op.Z, op.Material);
    }

    /// <summary>Chunks that hold a planned voxel or a quarry cut (for tests and diagnostics).</summary>
    public ReadOnlySpan<ChunkCoord> TrackedChunks => _trackedChunks.AsSpan(0, _trackedCount);

    /// <summary>True when the builders laid this op into the world (not blocked).</summary>
    public bool IsOpLaid(int opIndex) => _opLaid[opIndex];

    /// <summary>Index of the chunk in the tracked list; adds it when it is new. -1 when the list is full.</summary>
    private int TrackChunk(ChunkCoord coord)
    {
        for (int i = 0; i < _trackedCount; i++)
        {
            if (_trackedChunks[i] == coord) return i;
        }
        if (_trackedCount >= _trackedChunks.Length) return -1; // cannot occur: the table holds the plan and the quarry band
        _trackedChunks[_trackedCount] = coord;
        return _trackedCount++;
    }

    /// <summary>
    /// The elven pattern (restamp when a tree's chunk comes back), for each chunk: a chunk that was absent last tick
    /// or that is a different chunk object now was generated again, so the engine writes back the laid voxels and the
    /// quarry cuts of that chunk only. It runs once per reload, not each tick, so a block that the Hero breaks stays
    /// broken. It runs on the simulation worker and does not depend on the thread that generated the chunk.
    /// A restamp is not laying: the stone counters do not change.
    /// </summary>
    private void RestampReloadedChunks(VoxelWorld world)
    {
        int visits = Math.Min(ChunksCheckedPerTick, _trackedCount);
        for (int v = 0; v < visits; v++)
        {
            int c = _checkCursor;
            _checkCursor = (_checkCursor + 1) % _trackedCount;
            world.TryGetChunk(_trackedChunks[c], out VoxelChunk? chunk);
            VoxelChunk? seen = _seenChunk[c];
            _seenChunk[c] = chunk;
            if (chunk != null && !ReferenceEquals(chunk, seen) && (OpsDone > 0 || _cutCount > 0))
            {
                RestampChunk(world, c);
            }
        }
    }

    private void RestampChunk(VoxelWorld world, int chunkIndex)
    {
        int written = 0;
        for (int i = 0; i < _opLaid.Length; i++)
        {
            if (!_opLaid[i] || _opChunk[i] != chunkIndex) continue;
            ref readonly HumanCastleVoxelOp op = ref _plan.Ops[i];
            Voxel current = world.GetVoxel(op.X, op.Y, op.Z);
            bool matches = op.IsDig ? current.IsAir : current.Material == op.Material;
            if (matches) continue;
            if (!op.IsDig && !op.ReplacesTerrain && !current.IsAir)
            {
                world.SetVoxel(op.X, op.Y, op.Z, Voxel.Air); // regenerated terrain or flora in a laid cell
            }
            written += WriteOp(world, in op, out _) ? 1 : 0;
        }
        for (int c = 0; c < _cutCount; c++)
        {
            if (_cutChunk[c] != chunkIndex) continue;
            int x = _cutCells[c * 3], y = _cutCells[(c * 3) + 1], z = _cutCells[(c * 3) + 2];
            if (!world.GetVoxel(x, y, z).IsAir)
            {
                written += world.SetVoxel(x, y, z, Voxel.Air) ? 1 : 0;
            }
        }
        RestampedVoxels += written;
        WorldModifiedThisTick |= written > 0;
    }

    private void AdvanceFinishedJobs()
    {
        while (_currentJob < _plan.JobCount && _jobLaid[_currentJob] >= _plan.Jobs[_currentJob].OpCount)
        {
            _currentJob++;
        }
    }

    /// <summary>The next op of the current job that no worker has claimed, or -1 (job barrier: a course rests on the one below).</summary>
    private int PeekClaimableOp()
    {
        if (_currentJob >= _plan.JobCount) return -1;
        ref readonly HumanCastleJob job = ref _plan.Jobs[_currentJob];
        if (_claimCursor < job.OpStart) _claimCursor = job.OpStart;
        return _claimCursor < job.OpStart + job.OpCount ? _claimCursor : -1;
    }

    private bool MoveTowards(ref Human h, IVoxelVolume? world)
    {
        Vector3 to = h.Target - h.Position;
        to.Y = 0.0f;
        float d = to.Length();
        if (d <= ArriveDistance)
        {
            return true;
        }
        float step = MathF.Min(_stepPerTick, d);
        h.Position += to / d * step;
        int x = (int)MathF.Floor(h.Position.X), z = (int)MathF.Floor(h.Position.Z);
        h.Position.Y = ResolveColumnSurfaceY(world, x, z, h.Position.Y);
        return false;
    }

    private float ResolveColumnSurfaceY(IVoxelVolume? world, int x, int z, float currentY)
    {
        int fallbackSurfaceY = _plan.G(x, z);
        if (world == null)
        {
            return fallbackSurfaceY + 1;
        }

        VoxelWorld? vw = world as VoxelWorld;
        int maxPlanY = Math.Max(_plan.TowerTopY, _plan.KeepTopFloorY) + 4;
        int maxY = Math.Max(fallbackSurfaceY + 32, maxPlanY);
        int minY = fallbackSurfaceY - QuarryDepthLimit - 8;

        int lastChunkY = int.MinValue;
        bool lastChunkLoaded = false;
        bool found = false;
        float bestY = fallbackSurfaceY + 1;
        float bestDist = float.MaxValue;

        for (int y = maxY; y >= minY; y--)
        {
            if (vw != null)
            {
                int chunkY = y >= 0 ? (y / VoxelChunk.SizeY) : ((y - VoxelChunk.SizeY + 1) / VoxelChunk.SizeY);
                if (chunkY != lastChunkY)
                {
                    lastChunkY = chunkY;
                    lastChunkLoaded = IsLoaded(vw, x, y, z);
                }
                if (!lastChunkLoaded)
                {
                    continue;
                }
            }

            if (!world.GetVoxel(x, y, z).IsSolid)
            {
                continue;
            }

            if (world.GetVoxel(x, y + 1, z).IsSolid || world.GetVoxel(x, y + 2, z).IsSolid)
            {
                continue;
            }

            float candidateY = y + 1.0f;
            float dist = MathF.Abs(candidateY - currentY);
            if (!found || dist < bestDist)
            {
                found = true;
                bestDist = dist;
                bestY = candidateY;
            }
        }

        return found ? bestY : fallbackSurfaceY + 1;
    }

    private Vector3 CellCentre(int x, int z) => new(x + 0.5f, _plan.G(x, z) + 1, z + 0.5f);

    private void BeginForage(int workerIndex, ref Human h)
    {
        (int gx, int gz) = _plan.GateOutside;
        int outX = gx - _plan.Site.CenterX;
        int outZ = gz - _plan.Site.CenterZ;
        int stepX = outX == 0 ? 0 : Math.Sign(outX);
        int stepZ = outZ == 0 ? 0 : Math.Sign(outZ);
        int latX = ((workerIndex % 5) - 2) * 3;
        int latZ = (((workerIndex / 5) % 3) - 1) * 3;
        int fx = gx + (stepX * 6) + latX;
        int fz = gz + (stepZ * 6) + latZ;
        h.Target = CellCentre(fx, fz);
        h.Work = 0.0f;
        h.Activity = HumanCastleActivity.Forage;
    }

    private void StepForage(ref Human h, VoxelWorld world)
    {
        int cx = (int)MathF.Floor(h.Target.X);
        int cy = (int)MathF.Floor(h.Target.Y);
        int cz = (int)MathF.Floor(h.Target.Z);

        // Harvest nearby wild edible flora if present on loaded terrain (never conjure food out of thin air)
        if (IsLoaded(world, cx, cy, cz))
        {
            for (int r = 0; r <= 6; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                        for (int dy = -2; dy <= 2; dy++)
                        {
                            int fx = cx + dx, fy = cy + dy, fz = cz + dz;
                            if (!IsLoaded(world, fx, fy, fz)) continue;
                            Voxel v = world.GetVoxel(fx, fy, fz);
                            if (!v.IsArchitectural && v.Material is MaterialId.FloraPlumpHelmet or MaterialId.FloraSporeCap or MaterialId.FloraCaveWheat)
                            {
                                if (r > 2)
                                {
                                    h.Target = CellCentre(fx, fz);
                                    return;
                                }
                                world.SetVoxel(fx, fy, fz, Voxel.Air);
                                WorldModifiedThisTick = true;
                                TotalForagedUnits += 1;
                                TotalFoodConsumed++;
                                h.Needs.IngestFood(0.85f);
                                h.Work = 0.0f;
                                h.Activity = HumanCastleActivity.Idle;
                                return;
                            }
                        }
                    }
                }
            }
        }

        h.Work += _workPerTick * 0.35f;
        if (h.Work >= 1.0f)
        {
            // No wild flora found in reach: return idle without magically restoring hunger
            h.Work = 0.0f;
            h.Activity = HumanCastleActivity.Idle;
        }
    }

    private bool TryClaimBedSlot(int workerIndex, int effectiveBedCount, ref Human h, out Vector3 bunkTarget)
    {
        if (h.ClaimedBedSlot >= 0)
        {
            int sx = _plan.WellX - 1 + ((h.ClaimedBedSlot % 5) - 2);
            int sz = _plan.WellZ + (((h.ClaimedBedSlot / 5) % 5) - 2);
            bunkTarget = CellCentre(sx, sz);
            return true;
        }

        for (int s = 0; s < effectiveBedCount && s < MaxHumans; s++)
        {
            if (!_bedSlotClaimed[s])
            {
                _bedSlotClaimed[s] = true;
                h.ClaimedBedSlot = s;
                ClaimedBedCount++;
                int sx = _plan.WellX - 1 + ((s % 5) - 2);
                int sz = _plan.WellZ + (((s / 5) % 5) - 2);
                bunkTarget = CellCentre(sx, sz);
                return true;
            }
        }

        bunkTarget = CellCentre(_plan.WellX - 1 + ((workerIndex % 3) - 1), _plan.WellZ + (((workerIndex / 3) % 3) - 1));
        return false;
    }

    private void ReleaseBedSlot(ref Human h)
    {
        int slot = h.ClaimedBedSlot;
        if ((uint)slot < MaxHumans && _bedSlotClaimed[slot])
        {
            _bedSlotClaimed[slot] = false;
            if (ClaimedBedCount > 0) ClaimedBedCount--;
        }
        h.ClaimedBedSlot = -1;
    }

    private int CountPreparedWardBeds(VoxelWorld world)
    {
        int cx = _plan.WellX - 1;
        int cz = _plan.WellZ;
        int count = 0;
        for (int dx = -3; dx <= 3 && count < MaxHumans; dx++)
        {
            for (int dz = -3; dz <= 3 && count < MaxHumans; dz++)
            {
                int x = cx + dx;
                int z = cz + dz;
                int y = _plan.G(x, z) + 1;
                if (!IsLoaded(world, x, y, z)) continue;
                Voxel floor = world.GetVoxel(x, y - 1, z);
                Voxel body = world.GetVoxel(x, y, z);
                if (floor.IsPlayerBuilt || floor.IsArchitectural || body.IsPlayerBuilt ||
                    floor.Material is MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.WoodTowerCap ||
                    body.Material is MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.WoodTowerCap)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static bool HasBedOrPreparedFloor(VoxelWorld world, Vector3 pos)
    {
        int ix = (int)MathF.Floor(pos.X);
        int iy = (int)MathF.Floor(pos.Y);
        int iz = (int)MathF.Floor(pos.Z);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                Voxel floor = world.GetVoxel(ix + dx, iy - 1, iz + dz);
                Voxel body = world.GetVoxel(ix + dx, iy, iz + dz);
                if (floor.IsPlayerBuilt || floor.IsArchitectural || body.IsPlayerBuilt ||
                    floor.Material is MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.WoodTowerCap ||
                    body.Material is MaterialId.WoodOak or MaterialId.WoodPine or MaterialId.WoodTowerCap)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool HasOverheadShelter(VoxelWorld world, Vector3 pos)
    {
        int ix = (int)MathF.Floor(pos.X);
        int iy = (int)MathF.Floor(pos.Y);
        int iz = (int)MathF.Floor(pos.Z);
        for (int dy = 2; dy <= 10; dy++)
        {
            if (world.GetVoxel(ix, iy + dy, iz).IsSolid)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsLoaded(VoxelWorld world, int x, int y, int z) =>
        world.TryGetChunk(VoxelWorld.WorldToChunk(x, y, z, out _, out _, out _), out _);

    /// <summary>
    /// Chooses the quarry face: on a band just outside the castle footprint, the column whose first building stone
    /// (a real voxel query of the world) lies under the least soil. Returns false when no stone is in reach.
    /// </summary>
    public bool FindQuarry(VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        int cx = _plan.Site.CenterX, cz = _plan.Site.CenterZ;
        int best = int.MaxValue;
        _hasQuarry = false;
        for (int r = _plan.Reach + 3; r < _plan.Reach + 3 + QuarryScanRingWidth; r++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    int x = cx + dx, z = cz + dz;
                    if (_plan.IsInGateApproach(x, z))
                    {
                        continue; // keep the road to the gate whole
                    }
                    int top = _plan.G(x, z) + 1;
                    if (!IsLoaded(world, x, top, z)) continue;
                    for (int y = top, depth = 0; depth < QuarryDepthLimit; y--, depth++)
                    {
                        Voxel probe = world.GetVoxel(x, y, z);
                        if (probe.IsArchitectural) break;
                        MaterialId m = probe.Material;
                        if (HumanCastleSiteLocator.IsBuildingStone(m))
                        {
                            if (depth < best)
                            {
                                best = depth;
                                _quarryX = x;
                                _quarryZ = z;
                                _hasQuarry = true;
                            }
                            break;
                        }
                    }
                }
            }
        }
        return _hasQuarry;
    }

    /// <summary>Copies the render state of each human into <paramref name="dest"/>. Returns the count. Zero allocation.</summary>
    public int ProjectRenderStates(Span<HumanCastleRenderState> dest)
    {
        int n = Math.Min(dest.Length, _population);
        for (int i = 0; i < n; i++)
        {
            ref readonly Human h = ref _humans[i];
            dest[i] = new HumanCastleRenderState(i, h.Position, h.Activity, h.CarriedMaterial, (byte)Math.Min(h.Carried, byte.MaxValue));
        }
        return n;
    }

    public HumanCastleTelemetry GetTelemetry() => new(
        _population,
        _currentJob,
        _plan.JobCount,
        OpsDone,
        _plan.OpCount,
        StoneQuarried,
        StonePlaced,
        StoneInHands,
        SpoilRemoved,
        BlockedOps,
        WaitReason,
        _activityCounts[(int)HumanCastleActivity.Rest],
        _activityCounts[(int)HumanCastleActivity.Eat],
        _activityCounts[(int)HumanCastleActivity.Quarry] + _activityCounts[(int)HumanCastleActivity.WalkToQuarry],
        _activityCounts[(int)HumanCastleActivity.Haul],
        _activityCounts[(int)HumanCastleActivity.Lay],
        _activityCounts[(int)HumanCastleActivity.Wait]);
}
