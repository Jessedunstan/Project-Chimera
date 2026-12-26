using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Kinematics;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.AI;

/// <summary>What one builder does in the current micro tick.</summary>
public enum BuilderActivity : byte
{
    Idle = 0,
    ReturningToStockpile = 1,
    Loading = 2,
    HaulingToSite = 3,
    Placing = 4,
    WaitingForLayer = 5,
    Quarrying = 6,
    Dismantling = 7
}

/// <summary>Commander [V] follower directive for the Dwarven builder/miner/hauler crew.</summary>
public enum DwarvenCrewDirective : byte
{
    None = 0,
    Build = 1,
    Mine = 2,
    Haul = 3,
    Hold = 4
}

/// <summary>Outcome of evaluating structural support for a blueprint placement step.</summary>
public enum StructuralSupportStatus : byte
{
    Supported = 0,
    NeedsNeighborWait = 1,
    CantileverFlagged = 2,
    Braced = 3
}

/// <summary>Record of an unsupported cantilever flagged (and optionally braced) by <see cref="DfStructuralIntegrityScanner"/>.</summary>
public readonly record struct StructuralValidationFlag(
    int X,
    int Y,
    int Z,
    MaterialId Material,
    int DistanceToPillar,
    float MaxAllowedSpan,
    bool Braced,
    ulong Tick);

/// <summary>Render data for the block that a builder carries. <see cref="CarriedUnits"/> is 0 for empty hands.</summary>
public readonly record struct BuilderCarryRenderState(
    ulong EntityId,
    Vector3 Position,
    float YawRad,
    MaterialId Material,
    int CarriedUnits,
    BuilderActivity Activity);

/// <summary>
/// The builder crew of the colony (Commander Building Mode part 2, Law IX: embodied agency).
/// Each builder reserves the next steps of a <see cref="BlueprintConstructionSite"/>, withdraws the materials
/// from the <see cref="ConstructionMaterialStockpile"/>, walks to the site (A* path + gravity grounding) and
/// places the claimed voxels one at a time. Builders work in the lowest incomplete layer only.
///
/// A builder works from a cell on the ring around the footprint, and only on voxels in its reach (part 3: scaffolds
/// and the quarry supply loop are in BlueprintBuilderCrew.Supply.cs).
/// <see cref="StepMicroTick"/> does not allocate.
/// </summary>
public sealed partial class BlueprintBuilderCrew
{
    /// <summary>Buffer capacity: the 7 pledged companions of the design goals.</summary>
    public const int MaxBuilders = 7;

    /// <summary>Buffer capacity: the largest number of steps that one builder can reserve for one trip.</summary>
    public const int MaxClaimsPerTrip = 16;

    // Same arm-swing rate as PawnJobDriver3D uses for work at a goal (radians per micro tick).
    private const float WorkSwingRadPerTick = 0.35f;
    private const float WorkSwingAmplitudeRad = 0.85f;

    /// <summary>Micro ticks for one work action (one load or one placement): one full arm-swing cycle.</summary>
    public static readonly int WorkCycleTicks = (int)MathF.Round(MathF.Tau / WorkSwingRadPerTick);

    // Same goal distance as the default interaction distance of PawnJobDriver3D.StepJobMicroTick.
    private const float ArrivalDistanceMeters = 1.20f;

    // One voxel step of the pathfinder plus half a voxel: a larger change of level on landing is a fall.
    private const float MaxPathLevelChangeMeters = 1.5f;

    // Half a voxel: two feet positions on different voxel floors differ by 1 m or more.
    private const float SameFloorToleranceMeters = 0.5f;

    // A trip is abandoned after this number of failed path requests or stalls in sequence. The materials go back to stock.
    private const int MaxPathFailuresPerTrip = 6;

    // A walk that gets no nearer to its target (by one arrival distance) in this number of work cycles is a stall.
    private const int StallWorkCycles = 10;

    private sealed class Builder
    {
        public int Index;
        public ulong EntityId;
        public Vector3 Position;
        public Vector3 Velocity;
        public float VerticalVelocity;
        public float Heading;
        public float LegSwing;
        public float ArmSwing;
        public BuilderActivity Activity;
        public ulong ActivityTick;
        public ulong NextPathTick;
        public ulong NextClaimTick;
        public float BestDistanceSq;
        public ulong BestDistanceTick;
        public Vector3 WalkTarget;
        public int PathFailures;
        public BlueprintConstructionSite? Site;
        public readonly int[] Claims = new int[MaxClaimsPerTrip];
        public int ClaimCount;
        public int NextClaim;
        public int UnitsToLoad;
        public int CarriedUnits;
        public Vector3 MusterPosition;
        public Vector3 StandPosition;
        public bool Enabled = true;
        public bool Airborne;
        public float TakeOffY;
        public CrewTripKind Kind;
        public int QuarryX;
        public int QuarryY;
        public int QuarryZ;
        public MaterialId QuarryMaterial;
        public float QuarryDamage;
        public int QuarryStrikes;
        public MaterialId ReturnMaterial;
        public int ReturnUnits;
        public bool ReturnIsScaffold;
        public DwarvenCrewDirective Directive;
        public ulong DirectiveExpiryTick;
        public bool HasDesignationOrder;
        public ColonyDesignationEntry DesignationOrder;
        public PawnHealthSet Health = PawnHealthSet.CreateFresh();
        public readonly UnifiedHumanoidLocomotionEngine Locomotion = new();
    }

    /// <summary>
    /// Buffer capacity of the crew path search (A* nodes). The colonist pathfinder (1,024 nodes) is too small for
    /// a walk across open ground from the stockpile to a site some tens of metres away.
    /// </summary>
    public const int PathSearchNodeBudget = 8192;

    // Work cells that a builder could not get to. The crew does not select them again until the entry expires
    // (the ground can change: a new block, a mined block).
    private const int MaxBlockedStands = 32; // buffer capacity
    private const int BlockedStandWorkCycles = 200;
    private readonly Vector3[] _blockedStands = new Vector3[MaxBlockedStands];
    private readonly ulong[] _blockedStandExpiryTicks = new ulong[MaxBlockedStands];
    private int _blockedStandCursor;

    private const int InteriorReachCacheSize = 64;
    private readonly int[] _interiorCacheX = new int[InteriorReachCacheSize];
    private readonly int[] _interiorCacheY = new int[InteriorReachCacheSize];
    private readonly int[] _interiorCacheZ = new int[InteriorReachCacheSize];
    private readonly bool[] _interiorCacheResult = new bool[InteriorReachCacheSize];
    private readonly ulong[] _interiorCacheSiteId = new ulong[InteriorReachCacheSize];
    private int _interiorCacheCount;
    private ulong _interiorCacheGeneration = 1;

    private void InvalidateInteriorReachCache()
    {
        _interiorCacheCount = 0;
        _interiorCacheGeneration++;
    }

    private readonly VoxelPathfinder _pathfinder = new(PathSearchNodeBudget);
    private readonly Builder[] _builders;
    private readonly float _carryCapacityKg;
    private readonly Vector3 _tunicColorRgb;
    private MaterialId _missingMaterialThisRound;
    private ulong _lastClaimRoundTick = ulong.MaxValue;
    private ulong _crewDirectiveExpiryTick;

    public const int MaxStructuralFlags = 64;
    private readonly StructuralValidationFlag[] _structuralFlags = new StructuralValidationFlag[MaxStructuralFlags];
    private int _structuralFlagHead;
    private int _structuralFlagCount;

    /// <summary>Optional ColonyDesignationRegistry wired for unified Commander [V] multi-settlement routing.</summary>
    public ColonyDesignationRegistry? DesignationRegistry { get; set; }

    /// <summary>When true (default), <see cref="DfStructuralIntegrityScanner"/> validates support/cantilever limits before placing solid blueprint voxels.</summary>
    public bool EnforceStructuralIntegrity { get; set; } = true;

    /// <summary>When true (default), unsupported cantilevers are automatically braced down to solid ground when material is available.</summary>
    public bool AutoBraceCantilevers { get; set; } = true;

    /// <summary>Current settlement-wide Commander [V] directive for the builder crew.</summary>
    public DwarvenCrewDirective ActiveCrewDirective { get; private set; }

    /// <summary>Unsupported cantilevers flagged during construction since creation.</summary>
    public int FlaggedCantileverCount { get; private set; }

    /// <summary>Grounding brace voxels placed automatically beneath unsupported cantilevers.</summary>
    public int BracesPlaced { get; private set; }

    /// <summary>Unified Commander [V] designation orders completed by the crew.</summary>
    public int DesignationOrdersCompleted { get; private set; }

    public int BuilderCount => _builders.Length;

    /// <summary>Block units placed by the crew since creation.</summary>
    public int UnitsPlaced { get; private set; }

    /// <summary>Complete stockpile-to-site trips since creation.</summary>
    public int TripsCompleted { get; private set; }

    /// <summary>Trips abandoned because no path was found.</summary>
    public int TripsAbandoned { get; private set; }

    /// <summary>
    /// A material that a site needs and the stockpile does not have, or <see cref="MaterialId.None"/>.
    /// The value is from the last round in which a builder looked for work.
    /// </summary>
    public MaterialId MissingMaterial { get; private set; }

    /// <param name="builderCount">Number of builders (1 to <see cref="MaxBuilders"/>).</param>
    /// <param name="firstEntityId">Entity id of builder 0. The other builders use the ids that follow.</param>
    /// <param name="carryCapacityKg">Mass that one builder carries in one trip. One unit is always permitted.</param>
    /// <param name="tunicColorRgb">Base colour of the builder rigs.</param>
    public BlueprintBuilderCrew(int builderCount, ulong firstEntityId, float carryCapacityKg, Vector3 tunicColorRgb)
    {
        if (builderCount < 1 || builderCount > MaxBuilders)
        {
            throw new ArgumentOutOfRangeException(nameof(builderCount), builderCount, $"Use 1 to {MaxBuilders} builders.");
        }
        if (!(carryCapacityKg > 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(carryCapacityKg), carryCapacityKg, "The carry capacity must be more than 0 kg.");
        }

        _carryCapacityKg = carryCapacityKg;
        _tunicColorRgb = tunicColorRgb;
        _builders = new Builder[builderCount];
        for (int i = 0; i < builderCount; i++)
        {
            _builders[i] = new Builder { Index = i, EntityId = firstEntityId + (ulong)i };
        }
    }

    public BuilderActivity GetActivity(int builderIndex) => _builders[builderIndex].Activity;

    /// <summary>
    /// Enables or disables one builder (a companion that breaks its oath or goes to rest). A disabled builder takes no
    /// new work. It puts back the units of its trip (they go to the stock: no unit is lost), carries a quarried block or
    /// removed scaffold units to the stockpile, and then stands idle where it is. Default: all builders are enabled.
    /// </summary>
    public void SetBuilderEnabled(int builderIndex, bool enabled) => _builders[builderIndex].Enabled = enabled;

    public bool IsBuilderEnabled(int builderIndex) => _builders[builderIndex].Enabled;

    /// <summary>
    /// Puts one builder at a place and drops its path (a body that the player controlled walks back into the crew there).
    /// </summary>
    public void PlaceBuilder(int builderIndex, Vector3 position)
    {
        var b = _builders[builderIndex];
        b.Position = position;
        b.Velocity = Vector3.Zero;
        b.VerticalVelocity = 0.0f;
        b.Locomotion.CancelPath();
    }
    public Vector3 GetPosition(int builderIndex) => _builders[builderIndex].Position;
    public int GetCarriedUnits(int builderIndex) => _builders[builderIndex].CarriedUnits;
    public DwarvenCrewDirective GetBuilderDirective(int builderIndex) => _builders[builderIndex].Directive;

    /// <summary>Issues a unified Commander [V] directive to all Dwarven crew builders.</summary>
    public void IssueCrewDirective(DwarvenCrewDirective directive, ulong currentTick, ulong durationTicks = 1800)
    {
        ActiveCrewDirective = directive;
        _crewDirectiveExpiryTick = durationTicks == 0 ? 0 : currentTick + durationTicks;
        for (int i = 0; i < _builders.Length; i++)
        {
            _builders[i].Directive = directive;
            _builders[i].DirectiveExpiryTick = _crewDirectiveExpiryTick;
        }
    }

    /// <summary>Issues a Commander [V] directive to a single builder slot.</summary>
    public bool IssueBuilderDirective(int builderIndex, DwarvenCrewDirective directive, ulong currentTick, ulong durationTicks = 1800)
    {
        if ((uint)builderIndex >= (uint)_builders.Length) return false;
        _builders[builderIndex].Directive = directive;
        _builders[builderIndex].DirectiveExpiryTick = durationTicks == 0 ? 0 : currentTick + durationTicks;
        return true;
    }

    /// <summary>
    /// Routes a <see cref="UnifiedCommanderOrderKind"/> from Commander [V] to the Dwarven crew.
    /// Returns the number of enabled builders instructed.
    /// </summary>
    public int IssueUnifiedDirective(UnifiedCommanderOrderKind orderKind, ulong currentTick, ulong durationTicks = 1800)
    {
        DwarvenCrewDirective mapped = orderKind switch
        {
            UnifiedCommanderOrderKind.Build => DwarvenCrewDirective.Build,
            UnifiedCommanderOrderKind.Dig or UnifiedCommanderOrderKind.ClearSilt or UnifiedCommanderOrderKind.FellFlora => DwarvenCrewDirective.Mine,
            UnifiedCommanderOrderKind.Haul or UnifiedCommanderOrderKind.Harvest => DwarvenCrewDirective.Haul,
            _ => DwarvenCrewDirective.None
        };
        IssueCrewDirective(mapped, currentTick, durationTicks);
        return CountEnabledBuilders();
    }

    /// <summary>Drains flagged cantilever validation records (oldest first) with zero allocations.</summary>
    public int DrainStructuralFlags(Span<StructuralValidationFlag> destination)
    {
        int n = Math.Min(destination.Length, _structuralFlagCount);
        for (int i = 0; i < n; i++)
        {
            destination[i] = _structuralFlags[_structuralFlagHead];
            _structuralFlagHead = (_structuralFlagHead + 1) % MaxStructuralFlags;
        }
        _structuralFlagCount -= n;
        return n;
    }

    /// <summary>
    /// Validates a blueprint layout placement using both foundation plinth checks and
    /// <see cref="DfStructuralIntegrityScanner"/> cantilever beam span limits.
    /// </summary>
    public static BlueprintPlacementReport ValidateSiteStructuralIntegrity(
        VoxelWorld world,
        BlueprintLayout layout,
        int originX,
        int originY,
        int originZ,
        out int unsupportedCantileverCount)
    {
        var report = BlueprintConstructionSite.EvaluatePlacement(world, layout, originX, originY, originZ);
        unsupportedCantileverCount = 0;

        var cells = layout.Cells;
        var foundation = layout.FoundationCells;
        int minRelY = foundation.Length > 0 ? foundation[0].RelY : 0;

        for (int i = 0; i < cells.Length; i++)
        {
            ref readonly var cell = ref cells[i];
            if (cell.Action != BlueprintBuildAction.PlaceSolid || cell.RelY <= minRelY) continue;

            // Check if cell has a direct solid column below it within the layout or world.
            bool hasUnderSupport = false;
            for (int j = 0; j < i; j++)
            {
                if (cells[j].Action == BlueprintBuildAction.PlaceSolid &&
                    cells[j].RelX == cell.RelX &&
                    cells[j].RelZ == cell.RelZ &&
                    cells[j].RelY == cell.RelY - 1)
                {
                    hasUnderSupport = true;
                    break;
                }
            }
            if (hasUnderSupport) continue;

            // Estimate horizontal Manhattan distance to nearest foundation column in layout.
            int minHorizDist = int.MaxValue;
            for (int f = 0; f < foundation.Length; f++)
            {
                int dist = Math.Abs(cell.RelX - foundation[f].RelX) + Math.Abs(cell.RelZ - foundation[f].RelZ);
                if (dist < minHorizDist) minHorizDist = dist;
            }

            float maxSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(cell.Material);
            if (minHorizDist == int.MaxValue || (float)minHorizDist > maxSpan)
            {
                unsupportedCantileverCount++;
            }
        }

        return report;
    }

    public int CountActivity(BuilderActivity activity)
    {
        int count = 0;
        for (int i = 0; i < _builders.Length; i++)
        {
            if (_builders[i].Activity == activity) count++;
        }
        return count;
    }

    /// <summary>
    /// Puts the builders on a ring of ground cells around the stockpile. Each builder loads at its own cell,
    /// so that the builders do not stand in one another.
    /// </summary>
    public void Muster(IVoxelVolume world, Vector3 stockpilePosition)
    {
        ArgumentNullException.ThrowIfNull(world);

        // Ring radius: an arc of 1.5 m for each builder, and not less than 2 m.
        float radius = MathF.Max(2.0f, _builders.Length * 1.5f / MathF.Tau);
        for (int i = 0; i < _builders.Length; i++)
        {
            float angle = i * (MathF.Tau / _builders.Length);
            int cx = (int)MathF.Floor(stockpilePosition.X + MathF.Cos(angle) * radius);
            int cz = (int)MathF.Floor(stockpilePosition.Z + MathF.Sin(angle) * radius);
            int cy = (int)MathF.Floor(stockpilePosition.Y);

            var b = _builders[i];
            b.MusterPosition = TryResolveStandCell(world, cx, cy, cz, verticalSearch: 6, out var stand)
                ? stand
                : stockpilePosition;
            b.Position = b.MusterPosition;
            b.Velocity = Vector3.Zero;
            b.VerticalVelocity = 0f;
            b.Activity = BuilderActivity.Idle;
            b.Locomotion.CancelPath();
        }
    }

    /// <summary>
    /// The dry ground cell for the colony stockpile nearest to the landmark column (<paramref name="x"/>, <paramref name="z"/>),
    /// in squares of growing half size up to <paramref name="searchRadius"/>: the ground cell of the column
    /// (<paramref name="surfaceElevation"/>) must be solid with 2 cells above it that are not solid and not fluid.
    /// Returns the feet position. Returns false if all columns in range are under water: the caller keeps the landmark
    /// and says so. Called once when the crew musters (the delegate is not in the tick loop).
    /// </summary>
    public static bool TryFindDryStockpileFeet(IVoxelVolume world, int x, int z, int searchRadius, Func<int, int, int> surfaceElevation, out Vector3 feetPosition)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(surfaceElevation);
        for (int r = 0; r <= searchRadius; r++)
        {
            int bestDistanceSq = int.MaxValue;
            feetPosition = default;
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue; // the square ring of half size r only
                    int distanceSq = (dx * dx) + (dz * dz);
                    if (distanceSq >= bestDistanceSq) continue;
                    if (!TryResolveStandCell(world, x + dx, surfaceElevation(x + dx, z + dz), z + dz, verticalSearch: 0, out var feet)) continue;
                    bestDistanceSq = distanceSq;
                    feetPosition = feet;
                }
            }
            if (bestDistanceSq != int.MaxValue) return true;
        }

        feetPosition = default;
        return false;
    }

    /// <summary>
    /// One 60 Hz step for all builders. Writes the steps that changed a voxel into <paramref name="modified"/>
    /// (as many as fit) and returns their number. Complete sites are retired from <paramref name="ledger"/>.
    /// </summary>
    public int StepMicroTick(
        ulong microTick,
        VoxelWorld world,
        ColonyConstructionLedger ledger,
        ConstructionMaterialStockpile stockpile,
        Span<BlueprintBuildStep> modified)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(stockpile);

        int modifiedCount = 0;
        for (int i = 0; i < _builders.Length; i++)
        {
            StepBuilder(_builders[i], microTick, world, ledger, stockpile, modified, ref modifiedCount);
        }
        if (modifiedCount > 0) InvalidateInteriorReachCache();

        if (CountEnabledBuilders() == 0)
        {
            // No builder looks for work, so no claim round sets the reason.
            WaitingReason = ledger.ActiveSiteCount > 0 ? BuildWaitReason.NoBuilderFree : BuildWaitReason.None;
            WaitingMaterial = MaterialId.None;
        }

        ledger.RetireCompletedSites();
        return modifiedCount;
    }

    private void StepBuilder(
        Builder b,
        ulong tick,
        VoxelWorld world,
        ColonyConstructionLedger ledger,
        ConstructionMaterialStockpile stockpile,
        Span<BlueprintBuildStep> modified,
        ref int modifiedCount)
    {
        if (!b.Enabled)
        {
            StepDisabled(b, tick, world, stockpile);
            return;
        }

        switch (b.Activity)
        {
            case BuilderActivity.Idle:
            case BuilderActivity.ReturningToStockpile:
                // A builder looks for work at the stockpile only. A builder that cannot get back (a pit, no path)
                // then reserves no steps, and the other builders do the work.
                if (!AdvanceTo(b, b.MusterPosition, tick, world))
                {
                    b.Activity = BuilderActivity.ReturningToStockpile;
                    if (b.PathFailures >= MaxPathFailuresPerTrip) b.PathFailures = 0;
                    break;
                }

                b.Activity = BuilderActivity.Idle;
                if (b.ReturnUnits > 0)
                {
                    // A quarried block or removed scaffold units go into the stock at the stockpile.
                    if (b.ReturnIsScaffold) ScaffoldUnitsReturned += b.ReturnUnits;
                    stockpile.Deposit(b.ReturnMaterial, b.ReturnUnits);
                    b.ReturnUnits = 0;
                    b.ReturnMaterial = MaterialId.None;
                    b.ReturnIsScaffold = false;
                }
                if (tick >= b.NextClaimTick && (tick + (ulong)b.Index) % (ulong)WorkCycleTicks == 0)
                {
                    DwarvenCrewDirective directive = ResolveEffectiveDirective(b, tick);
                    if (directive == DwarvenCrewDirective.Hold)
                    {
                        break;
                    }

                    bool claimed = false;
                    if (directive == DwarvenCrewDirective.Mine)
                    {
                        claimed = TryClaimDesignationOrder(b, tick, world, stockpile, UnifiedCommanderOrderKind.Dig)
                                  || TryBeginQuarry(b, tick, world, ledger, stockpile)
                                  || TryClaimTrip(b, tick, world, ledger, stockpile);
                    }
                    else if (directive == DwarvenCrewDirective.Haul)
                    {
                        claimed = TryClaimDesignationOrder(b, tick, world, stockpile, UnifiedCommanderOrderKind.Haul)
                                  || TryClaimScaffoldWork(b, stockpile)
                                  || TryClaimTrip(b, tick, world, ledger, stockpile);
                    }
                    else
                    {
                        claimed = TryClaimTrip(b, tick, world, ledger, stockpile)
                                  || TryClaimScaffoldWork(b, stockpile)
                                  || TryClaimDesignationOrder(b, tick, world, stockpile, UnifiedCommanderOrderKind.None);
                        if (!claimed)
                        {
                            TryBeginQuarry(b, tick, world, ledger, stockpile);
                        }
                    }

                    if (claimed && !b.HasDesignationOrder && b.Kind != CrewTripKind.Quarry)
                    {
                        if (b.UnitsToLoad > 0)
                        {
                            SetActivity(b, BuilderActivity.Loading, tick);
                        }
                        else if (!BeginHaul(b, tick, world))
                        {
                            AbandonTrip(b, tick, stockpile);
                        }
                    }
                }
                break;

            case BuilderActivity.Loading:
                Ground(b, world);
                FaceToward(b, stockpile.Position);
                b.ArmSwing = WorkSwing(tick);
                if (tick - b.ActivityTick >= (ulong)WorkCycleTicks)
                {
                    b.CarriedUnits++;
                    b.ActivityTick = tick;
                    if (b.HasDesignationOrder)
                    {
                        if (b.CarriedUnits >= b.UnitsToLoad)
                        {
                            SetActivity(b, BuilderActivity.HaulingToSite, tick);
                        }
                    }
                    else if (b.CarriedUnits >= b.UnitsToLoad && !BeginHaul(b, tick, world))
                    {
                        AbandonTrip(b, tick, stockpile);
                    }
                }
                break;

            case BuilderActivity.HaulingToSite:
                if (AdvanceTo(b, b.StandPosition, tick, world))
                {
                    SetActivity(b, b.Kind == CrewTripKind.Quarry ? BuilderActivity.Quarrying : BuilderActivity.Placing, tick);
                }
                else if (b.PathFailures >= MaxPathFailuresPerTrip)
                {
                    // No builder selects this work cell for some time: this builder could not get to it.
                    BlockStand(b.StandPosition, tick);
                    AbandonTrip(b, tick, stockpile);
                }
                break;

            case BuilderActivity.Placing:
            case BuilderActivity.WaitingForLayer:
            case BuilderActivity.Dismantling:
                if (b.HasDesignationOrder)
                {
                    StepDesignationOrder(b, tick, world, stockpile, modified, ref modifiedCount);
                }
                else if (b.Kind == CrewTripKind.Blueprint)
                {
                    StepPlacing(b, tick, world, stockpile, modified, ref modifiedCount);
                }
                else
                {
                    StepScaffoldWork(b, tick, world, stockpile, modified, ref modifiedCount);
                }
                break;

            case BuilderActivity.Quarrying:
                StepQuarrying(b, tick, world, modified, ref modifiedCount);
                break;
        }
    }

    private void StepPlacing(
        Builder b,
        ulong tick,
        VoxelWorld world,
        ConstructionMaterialStockpile stockpile,
        Span<BlueprintBuildStep> modified,
        ref int modifiedCount)
    {
        Ground(b, world);
        var site = b.Site!;

        // Skip claims that are done (for example a cell that another event filled).
        while (b.NextClaim < b.ClaimCount && site.IsStepDone(b.Claims[b.NextClaim]))
        {
            ref readonly BlueprintBuildStep doneStep = ref site.Steps[b.Claims[b.NextClaim]];
            if (doneStep.Action != BlueprintBuildAction.ClearToAir)
            {
                stockpile.Deposit(doneStep.Material, 1);
                b.CarriedUnits = Math.Max(0, b.CarriedUnits - 1);
            }
            b.NextClaim++;
        }

        if (b.NextClaim >= b.ClaimCount)
        {
            FinishTrip(b, tick, stockpile);
            return;
        }

        int index = b.Claims[b.NextClaim];
        ref readonly BlueprintBuildStep step = ref site.Steps[index];
        FaceToward(b, new Vector3(step.X + 0.5f, b.Position.Y, step.Z + 0.5f));

        if (!site.IsStepPlaceable(index))
        {
            if (b.Activity != BuilderActivity.WaitingForLayer) SetActivity(b, BuilderActivity.WaitingForLayer, tick);
            b.ArmSwing = 0f;
            return;
        }

        if (!IsInPlacementReach(b.Position, step.X, step.Y, step.Z))
        {
            if (EnsureWithinStepReach(b, site, step.X, step.Y, step.Z, excludeX: int.MinValue, excludeZ: int.MinValue, avoidScaffoldWork: false, tick, world))
            {
                b.ArmSwing = 0f;
                return;
            }

            AbandonTrip(b, tick, stockpile);
            return;
        }

        if (b.Activity != BuilderActivity.Placing) SetActivity(b, BuilderActivity.Placing, tick);
        b.ArmSwing = WorkSwing(tick);
        if (tick - b.ActivityTick < (ulong)WorkCycleTicks) return;

        if (EnforceStructuralIntegrity && step.Action == BlueprintBuildAction.PlaceSolid)
        {
            if (!EvaluateStepStructuralSupport(world, in step, out int distToPillar, out float maxAllowedSpan))
            {
                // If an adjacent step in this layer is still pending, wait or yield instead of bracing prematurely.
                if (HasPendingSupportNeighborInLayer(site, in step))
                {
                    if (b.Activity != BuilderActivity.WaitingForLayer) SetActivity(b, BuilderActivity.WaitingForLayer, tick);
                    b.ArmSwing = 0f;
                    return;
                }

                bool braced = AutoBraceCantilevers && TryBraceCantilever(world, stockpile, site, in step, modified, ref modifiedCount);
                EnqueueStructuralFlag(new StructuralValidationFlag(step.X, step.Y, step.Z, step.Material, distToPillar, maxAllowedSpan, braced, tick));
                FlaggedCantileverCount++;

                if (!braced)
                {
                    // Never create floating blocks: abandon this unbraceable cantilever step.
                    NoteReason(BuildWaitReason.NoRoomForScaffold, step.Material);
                    AbandonTrip(b, tick, stockpile);
                    return;
                }
            }
        }

        Voxel before = world.GetVoxel(step.X, step.Y, step.Z);
        site.ExecuteStep(world, index, out bool voxelChanged);
        if (voxelChanged)
        {
            if (modifiedCount < modified.Length) modified[modifiedCount] = step;
            modifiedCount++;

            // Mass conservation: solid ground that the step removed goes into the stock.
            if (before.IsSolid && before.Material != step.Material)
            {
                stockpile.Deposit(before.Material, 1);
            }
        }

        if (step.Action != BlueprintBuildAction.ClearToAir)
        {
            b.CarriedUnits = Math.Max(0, b.CarriedUnits - 1);
            UnitsPlaced++;
            int feetCell = (int)MathF.Floor(b.Position.Y + 0.01f);
            if (FindScaffoldCell((int)MathF.Floor(b.Position.X), feetCell - 1, (int)MathF.Floor(b.Position.Z)) >= 0) UnitsPlacedFromScaffold++;
        }

        b.NextClaim++;
        b.ActivityTick = tick;
        if (b.NextClaim >= b.ClaimCount)
        {
            FinishTrip(b, tick, stockpile);
        }
    }

    /// <summary>
    /// Reserves the next free steps of the lowest incomplete layer of one site, up to the carry capacity,
    /// and takes their materials out of the stock. Steps that need no work (the cell has the correct voxel)
    /// are completed immediately.
    /// </summary>
    private bool TryClaimTrip(Builder b, ulong tick, VoxelWorld world, ColonyConstructionLedger ledger, ConstructionMaterialStockpile stockpile)
    {
        // One "missing material" report (and one wait reason) for each round of work searches.
        if (_lastClaimRoundTick == ulong.MaxValue || tick - _lastClaimRoundTick >= (ulong)WorkCycleTicks)
        {
            BeginClaimRound();
            _lastClaimRoundTick = tick;
        }

        for (int s = 0; s < ledger.ActiveSiteCount; s++)
        {
            var site = ledger.GetActiveSite(s)!;
            if (site.IsComplete) continue;

            int layerY = site.ActiveLayerY;
            int lowestOutOfReachY = int.MaxValue;
            var steps = site.Steps;
            float loadKg = 0f;
            int claims = 0;
            int units = 0;
            bool hasAnchorStand = false;
            Vector3 anchorStand = default;
            bool hasAnySupportedPendingInLayer = false;

            for (int pass = 0; pass < 2 && claims == 0; pass++)
            {
                bool requireStructuralSupport = EnforceStructuralIntegrity && pass == 0;
                if (pass == 1 && hasAnySupportedPendingInLayer) break;

                for (int i = site.NextStepIndex; i < steps.Length && claims < MaxClaimsPerTrip; i++)
                {
                    if (site.IsStepDone(i) || site.GetClaimOwner(i) != BlueprintConstructionSite.NoClaim) continue;

                    ref readonly BlueprintBuildStep step = ref steps[i];
                    if (step.Y > layerY) continue;

                    // A cell of a scaffold (of another site) waits until that scaffold is removed: a blueprint voxel never
                    // replaces a scaffold voxel, and a scaffold voxel never counts as a blueprint voxel.
                    if (FindScaffoldCell(step.X, step.Y, step.Z) >= 0) continue;

                    Voxel current = world.GetVoxel(step.X, step.Y, step.Z);
                    bool needsNoWork = step.Action == BlueprintBuildAction.ClearToAir
                        ? current.IsAir
                        : current.Material == step.Material && (step.Action == BlueprintBuildAction.PlaceFluid ? current.IsFluid : current.IsSolid);
                    if (needsNoWork)
                    {
                        site.ExecuteStep(world, i, out _);
                        continue;
                    }

                    if (requireStructuralSupport && step.Action == BlueprintBuildAction.PlaceSolid)
                    {
                        bool supportedNow = EvaluateStepStructuralSupport(world, in step, out _, out _)
                            || WouldBeSupportedByClaimedSteps(site, b.Claims, claims, in step);
                        if (!supportedNow) continue;
                        hasAnySupportedPendingInLayer = true;
                    }

                    if (claims > 0 && hasAnchorStand && !CanStandCellReach(anchorStand, step.X, step.Y, step.Z))
                    {
                        continue;
                    }

                    if (!HasReachableStandCell(world, site, step.X, step.Y, step.Z, tick))
                    {
                        lowestOutOfReachY = Math.Min(lowestOutOfReachY, step.Y);
                        continue;
                    }

                    if (step.Action != BlueprintBuildAction.ClearToAir)
                    {
                        float unitKg = ConstructionMaterialStockpile.GetUnitMassKg(step.Material);
                        if (units > 0 && loadKg + unitKg > _carryCapacityKg) break;

                        if (stockpile.Withdraw(step.Material, 1) == 0)
                        {
                            _missingMaterialThisRound = step.Material;
                            NoteReason(BuildWaitReason.MissingMaterial, step.Material);
                            continue;
                        }

                        loadKg += unitKg;
                        units++;
                    }

                    if (!hasAnchorStand)
                    {
                        hasAnchorStand = TryResolveSiteStandPosition(world, site, step.X, step.Z, step.Y, int.MinValue, int.MinValue, avoidScaffoldWork: false, allowOuterScaffoldRing: false, b, tick, out anchorStand);
                    }

                    site.TryClaimStep(i, b.Index);
                    b.Claims[claims++] = i;
                }
            }

            if (claims == 0 && lowestOutOfReachY != int.MaxValue)
            {
                // The next voxels are out of reach: plan (or raise) the scaffold stair of the site.
                if (!Settings.ScaffoldsEnabled)
                {
                    NoteReason(BuildWaitReason.ScaffoldsOff, MaterialId.None);
                }
                else if (!TryPlanScaffold(world, ledger, stockpile, site, lowestOutOfReachY - Settings.ReachAboveFeetVoxels, tick))
                {
                    NoteReason(BuildWaitReason.NoRoomForScaffold, MaterialId.None);
                }
            }

            if (claims > 0)
            {
                b.Kind = CrewTripKind.Blueprint;
                b.Site = site;
                b.ClaimCount = claims;
                b.NextClaim = 0;
                b.UnitsToLoad = units;
                b.CarriedUnits = 0;
                b.PathFailures = 0;
                return true;
            }
        }

        return false;
    }

    private bool BeginHaul(Builder b, ulong tick, VoxelWorld world)
    {
        bool resolved;
        if (b.Kind == CrewTripKind.Blueprint)
        {
            var site = b.Site!;
            ref readonly BlueprintBuildStep first = ref site.Steps[b.Claims[b.NextClaim]];
            resolved = TryResolveSiteStandPosition(world, site, first.X, first.Z, first.Y, int.MinValue, int.MinValue, avoidScaffoldWork: false, allowOuterScaffoldRing: false, b, tick, out b.StandPosition);
        }
        else
        {
            resolved = BeginScaffoldHaul(b, tick, world);
        }

        if (!resolved)
        {
            return false;
        }

        b.PathFailures = 0;
        SetActivity(b, BuilderActivity.HaulingToSite, tick);
        return true;
    }

    private void FinishTrip(Builder b, ulong tick, ConstructionMaterialStockpile stockpile)
    {
        // Units that were not used (a claimed cell was complete before the builder got there) go back to stock.
        ReturnUnusedMaterials(b, stockpile);
        TripsCompleted++;
        ClearTrip(b, tick);
    }

    private void AbandonTrip(Builder b, ulong tick, ConstructionMaterialStockpile stockpile)
    {
        ReturnUnusedMaterials(b, stockpile);
        TripsAbandoned++;
        ClearTrip(b, tick);

        // Wait some work cycles before the next search, so that a site with no path does not cause a search each tick.
        b.NextClaimTick = tick + (ulong)(WorkCycleTicks * MaxPathFailuresPerTrip);
    }

    private void ReturnUnusedMaterials(Builder b, ConstructionMaterialStockpile stockpile)
    {
        if (b.HasDesignationOrder)
        {
            if (b.CarriedUnits > 0 && b.DesignationOrder.Order.BuildMaterial != MaterialId.None)
            {
                stockpile.Deposit(b.DesignationOrder.Order.BuildMaterial, b.CarriedUnits);
            }
            DesignationRegistry?.ReleaseClaim(in b.DesignationOrder.Order);
            b.HasDesignationOrder = false;
            b.DesignationOrder = default;
            return;
        }

        if (b.Kind == CrewTripKind.ScaffoldBuild || b.Kind == CrewTripKind.ScaffoldStrip)
        {
            ReturnUnusedScaffoldClaims(b, stockpile);
            return;
        }

        var site = b.Site;
        if (site == null) return;

        for (int c = b.NextClaim; c < b.ClaimCount; c++)
        {
            int index = b.Claims[c];
            ref readonly BlueprintBuildStep step = ref site.Steps[index];
            if (step.Action != BlueprintBuildAction.ClearToAir)
            {
                stockpile.Deposit(step.Material, 1);
            }
            if (!site.IsStepDone(index) && site.GetClaimOwner(index) == b.Index)
            {
                site.ReleaseClaim(index);
            }
        }
    }

    private static void ClearTrip(Builder b, ulong tick)
    {
        b.Kind = CrewTripKind.Blueprint;
        b.Site = null;
        b.HasDesignationOrder = false;
        b.DesignationOrder = default;
        b.ClaimCount = 0;
        b.NextClaim = 0;
        b.UnitsToLoad = 0;
        b.CarriedUnits = 0;
        b.PathFailures = 0;
        b.ArmSwing = 0f;
        b.Locomotion.CancelPath();
        SetActivity(b, BuilderActivity.Idle, tick);
    }

    private DwarvenCrewDirective ResolveEffectiveDirective(Builder b, ulong tick)
    {
        if (b.Directive != DwarvenCrewDirective.None && (b.DirectiveExpiryTick == 0 || tick < b.DirectiveExpiryTick))
        {
            return b.Directive;
        }

        if (b.Directive != DwarvenCrewDirective.None && b.DirectiveExpiryTick != 0 && tick >= b.DirectiveExpiryTick)
        {
            b.Directive = DwarvenCrewDirective.None;
        }

        if (ActiveCrewDirective != DwarvenCrewDirective.None && _crewDirectiveExpiryTick != 0 && tick >= _crewDirectiveExpiryTick)
        {
            ActiveCrewDirective = DwarvenCrewDirective.None;
        }

        return ActiveCrewDirective;
    }

    private void EnqueueStructuralFlag(in StructuralValidationFlag flag)
    {
        if (_structuralFlagCount == MaxStructuralFlags)
        {
            _structuralFlagHead = (_structuralFlagHead + 1) % MaxStructuralFlags;
            _structuralFlagCount--;
        }
        _structuralFlags[(_structuralFlagHead + _structuralFlagCount) % MaxStructuralFlags] = flag;
        _structuralFlagCount++;
    }

    private static bool EvaluateStepStructuralSupport(
        VoxelWorld world,
        in BlueprintBuildStep step,
        out int distanceToPillar,
        out float maxAllowedSpan)
    {
        maxAllowedSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(step.Material);

        if (world.GetVoxel(step.X, step.Y - 1, step.Z).IsSolid ||
            DfStructuralIntegrityScanner.IsColumnGrounded(world, step.X, step.Y - 1, step.Z))
        {
            distanceToPillar = 0;
            return true;
        }

        int bestDist = int.MaxValue;
        for (int dir = 0; dir < 6; dir++)
        {
            int nx = step.X + (dir == 0 ? 1 : dir == 1 ? -1 : 0);
            int ny = step.Y + (dir == 2 ? 1 : dir == 3 ? -1 : 0);
            int nz = step.Z + (dir == 4 ? 1 : dir == 5 ? -1 : 0);

            if (world.GetVoxel(nx, ny, nz).IsAir) continue;
            if (DfStructuralIntegrityScanner.CheckStructuralIntegrity(world, nx, ny, nz, out int neighborDist, out _))
            {
                int cand = (dir == 3 && neighborDist == 0) ? 0 : neighborDist + 1;
                if (cand < bestDist) bestDist = cand;
            }
            else if (dir != 2 && dir != 3 && world.GetVoxel(nx, ny - 1, nz).IsSolid)
            {
                if (1 < bestDist) bestDist = 1;
            }
        }

        if (bestDist == int.MaxValue)
        {
            int maxSpanInt = Math.Clamp((int)MathF.Ceiling(maxAllowedSpan), 1, 8);
            Span<int> qx = stackalloc int[64];
            Span<int> qz = stackalloc int[64];
            Span<int> qd = stackalloc int[64];
            int head = 0, tail = 0;
            for (int d = 0; d < 4; d++)
            {
                int nx = step.X + (d == 0 ? 1 : d == 1 ? -1 : 0);
                int nz = step.Z + (d == 2 ? 1 : d == 3 ? -1 : 0);
                if (!world.GetVoxel(nx, step.Y, nz).IsSolid) continue;
                qx[tail] = nx;
                qz[tail] = nz;
                qd[tail] = 1;
                tail++;
            }
            while (head < tail)
            {
                int cx = qx[head], cz = qz[head], cd = qd[head];
                head++;
                if (world.GetVoxel(cx, step.Y - 1, cz).IsSolid)
                {
                    bestDist = cd;
                    break;
                }
                if (cd >= maxSpanInt) continue;
                for (int d = 0; d < 4 && tail < 64; d++)
                {
                    int nx = cx + (d == 0 ? 1 : d == 1 ? -1 : 0);
                    int nz = cz + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (!world.GetVoxel(nx, step.Y, nz).IsSolid) continue;
                    bool seen = (nx == step.X && nz == step.Z);
                    for (int k = 0; k < tail && !seen; k++)
                    {
                        if (qx[k] == nx && qz[k] == nz) seen = true;
                    }
                    if (!seen)
                    {
                        qx[tail] = nx;
                        qz[tail] = nz;
                        qd[tail] = cd + 1;
                        tail++;
                    }
                }
            }
        }

        distanceToPillar = bestDist;
        return bestDist != int.MaxValue && (float)bestDist <= maxAllowedSpan;
    }

    private static bool WouldBeSupportedByClaimedSteps(
        BlueprintConstructionSite site,
        int[] claims,
        int claimCount,
        in BlueprintBuildStep step)
    {
        for (int c = 0; c < claimCount; c++)
        {
            ref readonly var prev = ref site.Steps[claims[c]];
            if (prev.Action != BlueprintBuildAction.PlaceSolid) continue;
            int manhattan = Math.Abs(prev.X - step.X) + Math.Abs(prev.Y - step.Y) + Math.Abs(prev.Z - step.Z);
            if (manhattan == 1) return true;
        }
        return false;
    }

    private static bool HasPendingSupportNeighborInLayer(BlueprintConstructionSite site, in BlueprintBuildStep step)
    {
        var steps = site.Steps;
        for (int i = site.NextStepIndex; i < steps.Length; i++)
        {
            if (site.IsStepDone(i)) continue;
            ref readonly var other = ref steps[i];
            if (other.Y > step.Y) break;
            if (other.Action != BlueprintBuildAction.PlaceSolid) continue;
            int manhattan = Math.Abs(other.X - step.X) + Math.Abs(other.Y - step.Y) + Math.Abs(other.Z - step.Z);
            if (manhattan == 1 && (other.Y < step.Y || other.X != step.X || other.Z != step.Z))
            {
                if (other.X == step.X && other.Z == step.Z && other.Y == step.Y - 1) return true;
                if (other.Y == step.Y && site.GetClaimOwner(i) != BlueprintConstructionSite.NoClaim) return true;
            }
        }
        return false;
    }

    private bool TryBraceCantilever(
        VoxelWorld world,
        ConstructionMaterialStockpile stockpile,
        BlueprintConstructionSite site,
        in BlueprintBuildStep step,
        Span<BlueprintBuildStep> modified,
        ref int modifiedCount) =>
        TryBraceCantileverCore(world, stockpile, Math.Max(16, BlueprintConstructionSite.MaxPlinthDepth(site.Layout) + 8), in step, modified, ref modifiedCount);

    private bool TryBraceCantileverCore(
        VoxelWorld world,
        ConstructionMaterialStockpile stockpile,
        int maxDepth,
        in BlueprintBuildStep step,
        Span<BlueprintBuildStep> modified,
        ref int modifiedCount)
    {
        int groundY = int.MinValue;
        for (int d = 1; d <= maxDepth; d++)
        {
            int cy = step.Y - d;
            if (cy <= 0)
            {
                groundY = 0;
                break;
            }

            if (world.GetVoxel(step.X, cy, step.Z).IsSolid &&
                DfStructuralIntegrityScanner.IsColumnGrounded(world, step.X, cy, step.Z))
            {
                groundY = cy;
                break;
            }
        }

        if (groundY == int.MinValue) return false;

        int braceNeeded = (step.Y - 1) - groundY;
        if (braceNeeded <= 0) return true;

        MaterialId braceMat = MaterialId.None;
        if (stockpile.IsUnlimited || stockpile.GetUnits(ScaffoldMaterial) >= braceNeeded)
        {
            braceMat = ScaffoldMaterial;
        }
        else if (stockpile.GetUnits(MaterialId.WoodOak) >= braceNeeded)
        {
            braceMat = MaterialId.WoodOak;
        }
        else if (stockpile.GetUnits(step.Material) >= braceNeeded)
        {
            braceMat = step.Material;
        }

        if (braceMat == MaterialId.None) return false;
        if (stockpile.Withdraw(braceMat, braceNeeded) < braceNeeded) return false;

        for (int y = groundY + 1; y < step.Y; y++)
        {
            var braceStep = new BlueprintBuildStep(step.X, y, step.Z, braceMat, BlueprintBuildAction.PlaceSolid, isFoundationPlinth: true);
            if (BlueprintConstructionSite.ApplyStep(world, in braceStep, playerBuilt: true))
            {
                BracesPlaced++;
                if (modifiedCount < modified.Length) modified[modifiedCount] = braceStep;
                modifiedCount++;
            }
        }

        return true;
    }

    private bool TryClaimDesignationOrder(
        Builder b,
        ulong tick,
        VoxelWorld world,
        ConstructionMaterialStockpile stockpile,
        UnifiedCommanderOrderKind filter)
    {
        if (DesignationRegistry == null) return false;

        ColonyDesignationEntry entry;
        if (!DesignationRegistry.TryClaimNearestUnifiedOrder(b.Position, (byte)b.Index, 64f, SettlementDomain.DwarvenFortress, filter, out entry) &&
            !DesignationRegistry.TryClaimNearestUnifiedOrder(b.Position, (byte)b.Index, 64f, SettlementDomain.SkyIsland, filter, out entry))
        {
            return false;
        }

        int tx = entry.Order.TargetX;
        int ty = entry.Order.TargetY;
        int tz = entry.Order.TargetZ;
        if (!TryFindStandNearCell(world, tx, ty, tz, out Vector3 stand))
        {
            DesignationRegistry.ReleaseClaim(in entry.Order);
            return false;
        }

        int unitsNeeded = 0;
        if (entry.Order.JobKind == PawnJobKind.ConstructStructure && entry.Order.BuildMaterial != MaterialId.None)
        {
            if (stockpile.Withdraw(entry.Order.BuildMaterial, 1) == 0)
            {
                _missingMaterialThisRound = entry.Order.BuildMaterial;
                NoteReason(BuildWaitReason.MissingMaterial, entry.Order.BuildMaterial);
                DesignationRegistry.ReleaseClaim(in entry.Order);
                return false;
            }
            unitsNeeded = 1;
        }

        b.HasDesignationOrder = true;
        b.DesignationOrder = entry;
        b.StandPosition = stand;
        b.UnitsToLoad = unitsNeeded;
        b.CarriedUnits = 0;
        b.PathFailures = 0;
        if (unitsNeeded > 0)
        {
            SetActivity(b, BuilderActivity.Loading, tick);
        }
        else
        {
            SetActivity(b, BuilderActivity.HaulingToSite, tick);
        }
        return true;
    }

    private void StepDesignationOrder(
        Builder b,
        ulong tick,
        VoxelWorld world,
        ConstructionMaterialStockpile stockpile,
        Span<BlueprintBuildStep> modified,
        ref int modifiedCount)
    {
        Ground(b, world);
        ref readonly var order = ref b.DesignationOrder.Order;
        FaceToward(b, order.TargetCenter);
        if (b.Activity != BuilderActivity.Placing) SetActivity(b, BuilderActivity.Placing, tick);
        b.ArmSwing = WorkSwing(tick);
        if (tick - b.ActivityTick < (ulong)WorkCycleTicks) return;

        bool valid = true;
        if (order.JobKind == PawnJobKind.ConstructStructure)
        {
            var buildStep = new BlueprintBuildStep(order.TargetX, order.TargetY, order.TargetZ, order.BuildMaterial, BlueprintBuildAction.PlaceSolid);
            if (EnforceStructuralIntegrity && !EvaluateStepStructuralSupport(world, in buildStep, out int dist, out float maxSpan))
            {
                bool braced = AutoBraceCantilevers && TryBraceCantileverCore(world, stockpile, 16, in buildStep, modified, ref modifiedCount);
                EnqueueStructuralFlag(new StructuralValidationFlag(order.TargetX, order.TargetY, order.TargetZ, order.BuildMaterial, dist, maxSpan, braced, tick));
                FlaggedCantileverCount++;
                valid = braced;
            }

            if (valid)
            {
                if (BlueprintConstructionSite.ApplyStep(world, in buildStep, playerBuilt: true))
                {
                    if (modifiedCount < modified.Length) modified[modifiedCount] = buildStep;
                    modifiedCount++;
                    UnitsPlaced++;
                }
                b.CarriedUnits = Math.Max(0, b.CarriedUnits - 1);
            }
        }
        else if (order.JobKind == PawnJobKind.MineVoxel || order.JobKind == PawnJobKind.ClearSilt || order.JobKind == PawnJobKind.FellFlora)
        {
            Voxel current = world.GetVoxel(order.TargetX, order.TargetY, order.TargetZ);
            if (!current.IsAir)
            {
                world.SetVoxel(order.TargetX, order.TargetY, order.TargetZ, Voxel.Air);
                if (current.IsSolid) stockpile.Deposit(current.Material, 1);
                var clearStep = new BlueprintBuildStep(order.TargetX, order.TargetY, order.TargetZ, MaterialId.None, BlueprintBuildAction.ClearToAir);
                if (modifiedCount < modified.Length) modified[modifiedCount] = clearStep;
                modifiedCount++;
            }
        }

        if (valid)
        {
            DesignationRegistry?.RemoveDesignation(order.TargetX, order.TargetY, order.TargetZ, out _);
            DesignationOrdersCompleted++;
            TripsCompleted++;
            ClearTrip(b, tick);
        }
        else
        {
            AbandonTrip(b, tick, stockpile);
        }
    }

    private static bool TryFindStandNearCell(VoxelWorld world, int tx, int ty, int tz, out Vector3 stand)
    {
        for (int r = 1; r <= 2; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    if (TryResolveStandCell(world, tx + dx, ty, tz + dz, verticalSearch: 2, out stand))
                    {
                        return true;
                    }
                }
            }
        }
        stand = default;
        return false;
    }

    private static void SetActivity(Builder b, BuilderActivity activity, ulong tick)
    {
        b.Activity = activity;
        b.ActivityTick = tick;
    }

    /// <summary>Walks the builder to <paramref name="target"/> (feet position). Returns true when the builder is there.</summary>
    private bool AdvanceTo(Builder b, Vector3 target, ulong tick, VoxelWorld world, float arrivalRadius = ArrivalDistanceMeters)
    {
        float dx = target.X - b.Position.X;
        float dz = target.Z - b.Position.Z;
        // The builder must also be on the floor of the target (a work cell on a scaffold is above the ground beside it).
        bool sameFloor = MathF.Abs(target.Y - b.Position.Y) < SameFloorToleranceMeters;
        if (!sameFloor && (dx * dx) + (dz * dz) <= arrivalRadius * arrivalRadius && b.Position.Y > target.Y && b.Kind == CrewTripKind.Blueprint && b.Site != null)
        {
            // If another builder placed a floor block on this interior stand cell while we walked here, step onto the raised floor.
            if (TryResolveStandCell(world, (int)MathF.Floor(target.X), (int)MathF.Floor(target.Y), (int)MathF.Floor(target.Z), 2, out var refreshed)
                && MathF.Abs(refreshed.Y - b.Position.Y) < SameFloorToleranceMeters)
            {
                ref readonly BlueprintBuildStep curStep = ref b.Site.Steps[b.Claims[b.NextClaim]];
                if (CanStandCellReach(refreshed, curStep.X, curStep.Y, curStep.Z))
                {
                    b.StandPosition = refreshed;
                    sameFloor = true;
                }
            }
        }
        if ((dx * dx) + (dz * dz) <= arrivalRadius * arrivalRadius && sameFloor)
        {
            b.Locomotion.CancelPath();
            b.Velocity = Vector3.Zero;
            b.LegSwing = 0f;
            b.ArmSwing = 0f;
            b.PathFailures = 0;
            Ground(b, world);
            return true;
        }

        // Stall watchdog: a path can exist and the builder can still make no progress (a pit, a ledge, a blocked cell).
        float distanceSq = (dx * dx) + (dz * dz);
        float nearerBy = ArrivalDistanceMeters;
        if (b.WalkTarget != target)
        {
            b.WalkTarget = target;
            b.BestDistanceSq = distanceSq;
            b.BestDistanceTick = tick;
        }
        else if (MathF.Sqrt(distanceSq) <= MathF.Sqrt(b.BestDistanceSq) - nearerBy)
        {
            b.BestDistanceSq = distanceSq;
            b.BestDistanceTick = tick;
        }
        else if (tick - b.BestDistanceTick >= (ulong)(WorkCycleTicks * StallWorkCycles))
        {
            b.PathFailures++;
            b.BestDistanceSq = distanceSq;
            b.BestDistanceTick = tick;
            b.Locomotion.CancelPath();
        }

        if (!b.Locomotion.HasActivePath && tick >= b.NextPathTick)
        {
            b.NextPathTick = tick + (ulong)WorkCycleTicks;
            PathRequests++;
            if (!b.Locomotion.RequestPath(_pathfinder, world, b.Position, target, tick, PathSearchNodeBudget))
            {
                b.PathFailures++;
            }
        }

        if (b.Locomotion.HasActivePath)
        {
            b.Locomotion.StepMicroTick(tick, world, in b.Health, ref b.Position, ref b.Velocity, out b.LegSwing, out b.ArmSwing);
            if ((b.Velocity.X * b.Velocity.X) + (b.Velocity.Z * b.Velocity.Z) > 1e-4f)
            {
                b.Heading = MathF.Atan2(b.Velocity.X, b.Velocity.Z);
            }
        }
        else
        {
            b.Velocity = Vector3.Zero;
            b.LegSwing = 0f;
            b.ArmSwing = 0f;
        }

        // Gravity. A path step goes up or down 1 voxel at most (stairs, scaffolds). Only a landing at a level that
        // differs more from the take-off level (a fall) makes the waypoints not valid: then get a new path.
        float beforeY = b.Position.Y;
        bool grounded = AgentGravityGrounding.Step(world, ref b.Position, ref b.VerticalVelocity);
        if (!grounded)
        {
            if (!b.Airborne)
            {
                b.Airborne = true;
                b.TakeOffY = beforeY;
            }
        }
        else
        {
            float startY = b.Airborne ? b.TakeOffY : beforeY;
            b.Airborne = false;
            if (MathF.Abs(b.Position.Y - startY) > MaxPathLevelChangeMeters)
            {
                b.Locomotion.CancelPath();
            }
        }

        return false;
    }

    private static void Ground(Builder b, VoxelWorld world)
    {
        AgentGravityGrounding.Step(world, ref b.Position, ref b.VerticalVelocity);
    }

    private static void FaceToward(Builder b, Vector3 target)
    {
        float dx = target.X - b.Position.X;
        float dz = target.Z - b.Position.Z;
        if ((dx * dx) + (dz * dz) > 1e-4f)
        {
            b.Heading = MathF.Atan2(dx, dz);
        }
    }

    private static float WorkSwing(ulong tick) => MathF.Sin(tick * WorkSwingRadPerTick) * WorkSwingAmplitudeRad;

    /// <summary>
    /// Finds the free ground cell on the ring outside the site footprint that is nearest to the step.
    /// A cell that another builder uses gets a penalty, so that the builders spread along the ring.
    /// </summary>
    private bool IsBlockedStand(Vector3 candidate, ulong tick)
    {
        for (int i = 0; i < MaxBlockedStands; i++)
        {
            if (_blockedStandExpiryTicks[i] > tick && Vector3.DistanceSquared(_blockedStands[i], candidate) < 0.25f)
            {
                return true;
            }
        }
        return false;
    }

    private void BlockStand(Vector3 stand, ulong tick)
    {
        _blockedStands[_blockedStandCursor] = stand;
        _blockedStandExpiryTicks[_blockedStandCursor] = tick + (ulong)(WorkCycleTicks * BlockedStandWorkCycles);
        _blockedStandCursor = (_blockedStandCursor + 1) % MaxBlockedStands;
    }

    private bool IsInPlacementReach(Vector3 builderPosition, int targetX, int targetY, int targetZ)
    {
        int footY = (int)MathF.Floor(builderPosition.Y + 0.01f);
        if (targetY > footY + Settings.ReachAboveFeetVoxels) return false;
        float dx = builderPosition.X - (targetX + 0.5f);
        float dz = builderPosition.Z - (targetZ + 0.5f);
        return (dx * dx) + (dz * dz) <= Settings.ReachHorizontalMeters * Settings.ReachHorizontalMeters;
    }

    private bool CanStandCellReach(Vector3 standPosition, int targetX, int targetY, int targetZ)
    {
        int footY = (int)MathF.Floor(standPosition.Y);
        if (targetY > footY + Settings.ReachAboveFeetVoxels) return false;

        int sx = (int)MathF.Floor(standPosition.X);
        int sz = (int)MathF.Floor(standPosition.Z);
        if (sx == targetX && sz == targetZ && targetY >= footY && targetY <= footY + 1) return false;

        float maxStandHoriz = Settings.ReachHorizontalMeters;
        float dx = standPosition.X - (targetX + 0.5f);
        float dz = standPosition.Z - (targetZ + 0.5f);
        return (dx * dx) + (dz * dz) <= maxStandHoriz * maxStandHoriz;
    }

    private bool HasReachableStandCell(VoxelWorld world, BlueprintConstructionSite site, int targetX, int targetY, int targetZ, ulong tick)
    {
        int siteMinX = site.OriginX - 1;
        int siteMaxX = site.OriginX + site.Layout.DimX;
        int siteMinZ = site.OriginZ - 1;
        int siteMaxZ = site.OriginZ + site.Layout.DimZ;
        int horizCells = (int)MathF.Ceiling(Settings.ReachHorizontalMeters);
        int minX = Math.Max(siteMinX, targetX - horizCells);
        int maxX = Math.Min(siteMaxX, targetX + horizCells);
        int minZ = Math.Max(siteMinZ, targetZ - horizCells);
        int maxZ = Math.Min(siteMaxZ, targetZ + horizCells);
        int verticalSearch = site.Layout.DimY;

        for (int pass = 0; pass < 2; pass++)
        {
            bool wantRing = pass == 0;
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    bool onRing = x == siteMinX || x == siteMaxX || z == siteMinZ || z == siteMaxZ;
                    if (onRing != wantRing) continue;
                    if (TryResolveSiteStandCellInColumn(world, site, x, z, site.OriginY, verticalSearch, targetX, targetY, targetZ, onRing, checkBlocked: true, tick, out _))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Ensures the builder moves into horizontal + vertical reach of (<paramref name="targetX"/>, <paramref name="targetY"/>, <paramref name="targetZ"/>).
    /// Returns true if the builder is moving into reach (caller should wait); returns false if no valid stand cell exists.
    /// </summary>
    private bool EnsureWithinStepReach(
        Builder b,
        BlueprintConstructionSite site,
        int targetX,
        int targetY,
        int targetZ,
        int excludeX,
        int excludeZ,
        bool avoidScaffoldWork,
        ulong tick,
        VoxelWorld world)
    {
        bool standCanReach = CanStandCellReach(b.StandPosition, targetX, targetY, targetZ)
            && !(excludeX == (int)MathF.Floor(b.StandPosition.X) && excludeZ == (int)MathF.Floor(b.StandPosition.Z))
            && MathF.Abs(b.StandPosition.Y - b.Position.Y) < SameFloorToleranceMeters;

        if (standCanReach)
        {
            float dx = b.StandPosition.X - b.Position.X;
            float dz = b.StandPosition.Z - b.Position.Z;
            if ((dx * dx) + (dz * dz) > 0.05f * 0.05f)
            {
                // Walk directly closer to the centre of the stand cell so even tight horizontal reach is met,
                // only when staying on valid standable cells (never clipping into an adjacent wall).
                float dist = MathF.Sqrt((dx * dx) + (dz * dz));
                float stepDist = MathF.Min(dist, 4.0f * SimulationConstants.FixedMicroDeltaTime);
                if (dist > 1e-4f)
                {
                    float nextX = b.Position.X + (dx / dist) * stepDist;
                    float nextZ = b.Position.Z + (dz / dist) * stepDist;
                    int curFootY = (int)MathF.Floor(b.Position.Y + 0.01f) - 1;
                    if (VoxelPathfinder.IsValidStandPosition(world, (int)MathF.Floor(nextX), curFootY, (int)MathF.Floor(nextZ)))
                    {
                        b.Position = new Vector3(nextX, b.Position.Y, nextZ);
                        b.Heading = MathF.Atan2(dx, dz);
                        Ground(b, world);
                        return true;
                    }
                }
            }
        }

        if (TryResolveSiteStandPosition(world, site, targetX, targetZ, targetY, excludeX, excludeZ, avoidScaffoldWork, allowOuterScaffoldRing: b.Kind != CrewTripKind.Blueprint, b, tick, out var nextStand))
        {
            // Only sidestep directly without A* when nextStand is an unobstructed neighbor cell on the same floor
            // (so builders never cut across solid walls or drops).
            float ndx = nextStand.X - b.Position.X;
            float ndz = nextStand.Z - b.Position.Z;
            float nHorizSq = (ndx * ndx) + (ndz * ndz);
            int curX = (int)MathF.Floor(b.Position.X);
            int curZ = (int)MathF.Floor(b.Position.Z);
            int curFoot = (int)MathF.Floor(b.Position.Y + 0.01f) - 1;
            int nx = (int)MathF.Floor(nextStand.X);
            int ny = (int)MathF.Floor(nextStand.Y + 0.01f) - 1;
            int nz = (int)MathF.Floor(nextStand.Z);
            bool sameOrOpenAdj = Math.Abs(nx - curX) <= 1 && Math.Abs(nz - curZ) <= 1
                && VoxelPathfinder.IsValidStandPosition(world, nx, ny, nz)
                && VoxelPathfinder.IsValidStandPosition(world, nx, curFoot, curZ)
                && VoxelPathfinder.IsValidStandPosition(world, curX, curFoot, nz);
            if (MathF.Abs(nextStand.Y - b.Position.Y) <= 0.25f && nHorizSq <= 1.25f * 1.25f && nHorizSq > 1e-4f && sameOrOpenAdj)
            {
                float dist = MathF.Sqrt(nHorizSq);
                float stepDist = MathF.Min(dist, 4.0f * SimulationConstants.FixedMicroDeltaTime);
                float nextX = b.Position.X + (ndx / dist) * stepDist;
                float nextZ = b.Position.Z + (ndz / dist) * stepDist;
                if (VoxelPathfinder.IsValidStandPosition(world, (int)MathF.Floor(nextX), curFoot, (int)MathF.Floor(nextZ)))
                {
                    b.Position = new Vector3(nextX, b.Position.Y, nextZ);
                    b.Heading = MathF.Atan2(ndx, ndz);
                    b.StandPosition = nextStand;
                    Ground(b, world);
                    return true;
                }
            }

            b.StandPosition = nextStand;
            b.PathFailures = 0;
            SetActivity(b, BuilderActivity.HaulingToSite, tick);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Finds the work cell on the ring or inside the site footprint nearest to the target column, from which the builder
    /// reaches <paramref name="maxTargetY"/> vertically and (<paramref name="targetX"/>, <paramref name="targetZ"/>) horizontally.
    /// The column (<paramref name="excludeX"/>, <paramref name="excludeZ"/>) is not used, and with <paramref name="avoidScaffoldWork"/>
    /// no column with scaffold cells still to place is used.
    /// </summary>
    private bool TryResolveSiteStandPosition(VoxelWorld world, BlueprintConstructionSite site, int targetX, int targetZ, int maxTargetY, int excludeX, int excludeZ, bool avoidScaffoldWork, bool allowOuterScaffoldRing, Builder self, ulong tick, out Vector3 standPosition)
    {
        int siteMinX = site.OriginX - 1;
        int siteMaxX = site.OriginX + site.Layout.DimX;
        int siteMinZ = site.OriginZ - 1;
        int siteMaxZ = site.OriginZ + site.Layout.DimZ;
        int boundMinX = allowOuterScaffoldRing ? siteMinX - 1 : siteMinX;
        int boundMaxX = allowOuterScaffoldRing ? siteMaxX + 1 : siteMaxX;
        int boundMinZ = allowOuterScaffoldRing ? siteMinZ - 1 : siteMinZ;
        int boundMaxZ = allowOuterScaffoldRing ? siteMaxZ + 1 : siteMaxZ;
        int horizCells = (int)MathF.Ceiling(Settings.ReachHorizontalMeters);
        int minX = Math.Max(boundMinX, targetX - horizCells);
        int maxX = Math.Min(boundMaxX, targetX + horizCells);
        int minZ = Math.Max(boundMinZ, targetZ - horizCells);
        int maxZ = Math.Min(boundMaxZ, targetZ + horizCells);
        int verticalSearch = site.Layout.DimY;

        float bestScore = float.MaxValue;
        standPosition = default;

        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                bool outsideRing = x < siteMinX || x > siteMaxX || z < siteMinZ || z > siteMaxZ;
                bool onRing = outsideRing || x == siteMinX || x == siteMaxX || z == siteMinZ || z == siteMaxZ;
                if (x == excludeX && z == excludeZ) continue;
                if (avoidScaffoldWork && IsColumnUnderScaffoldWork(x, z)) continue;
                if (!TryResolveSiteStandCellInColumn(world, site, x, z, site.OriginY, verticalSearch, targetX, maxTargetY, targetZ, onRing, checkBlocked: true, tick, out var candidate)) continue;

                float dx = (x + 0.5f) - (targetX + 0.5f);
                float dz = (z + 0.5f) - (targetZ + 0.5f);
                float score = (dx * dx) + (dz * dz) + (outsideRing ? 10f : (onRing ? 0f : 100f));

                for (int o = 0; o < _builders.Length; o++)
                {
                    var other = _builders[o];
                    if (other == self || other.Site != site || other.Activity < BuilderActivity.HaulingToSite) continue;
                    if (Vector3.DistanceSquared(other.StandPosition, candidate) < 0.25f)
                    {
                        // Penalty: the squared footprint diagonal, more than any distance inside the ring.
                        score += (site.Layout.DimX * site.Layout.DimX) + (site.Layout.DimZ * site.Layout.DimZ);
                    }
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    standPosition = candidate;
                }
            }
        }

        return bestScore != float.MaxValue;
    }

    private bool TryResolveSiteStandCellInColumn(
        VoxelWorld world,
        BlueprintConstructionSite site,
        int x,
        int z,
        int originY,
        int verticalSearch,
        int targetX,
        int maxTargetY,
        int targetZ,
        bool onRing,
        bool checkBlocked,
        ulong tick,
        out Vector3 candidate)
    {
        int minFoot = Math.Max(originY - verticalSearch - 1, maxTargetY - Settings.ReachAboveFeetVoxels - 1);
        int maxFoot = originY + verticalSearch;

        if (!onRing)
        {
            // For interior cells, allow ground, floors, scaffolds, or walkable upper decks/walls that have a path out to the ring.
            int cap = Math.Min(maxFoot, maxTargetY);
            for (int footY = Math.Max(minFoot, originY - 1); footY <= cap; footY++)
            {
                if (!TryValidStandCandidate(world, site, x, footY, z, targetX, maxTargetY, targetZ, onRing: false, checkBlocked, tick, out var c)) continue;
                candidate = c;
                return true;
            }
            for (int footY = Math.Min(maxFoot, originY - 2); footY >= minFoot; footY--)
            {
                if (TryValidStandCandidate(world, site, x, footY, z, targetX, maxTargetY, targetZ, onRing: false, checkBlocked, tick, out candidate)) return true;
            }
            candidate = default;
            return false;
        }

        for (int footY = maxFoot; footY >= minFoot; footY--)
        {
            if (TryValidStandCandidate(world, site, x, footY, z, targetX, maxTargetY, targetZ, onRing: true, checkBlocked, tick, out candidate)) return true;
        }

        candidate = default;
        return false;
    }

    private bool TryValidStandCandidate(
        VoxelWorld world,
        BlueprintConstructionSite site,
        int x,
        int footY,
        int z,
        int targetX,
        int maxTargetY,
        int targetZ,
        bool onRing,
        bool checkBlocked,
        ulong tick,
        out Vector3 candidate)
    {
        if (!VoxelPathfinder.IsValidStandPosition(world, x, footY, z) || !world.GetVoxel(x, footY, z).IsSolid
            || world.GetVoxel(x, footY + 1, z).IsFluid || world.GetVoxel(x, footY + 2, z).IsFluid)
        {
            candidate = default;
            return false;
        }

        candidate = new Vector3(x + 0.5f, footY + 1.0f, z + 0.5f);
        if (!CanStandCellReach(candidate, targetX, maxTargetY, targetZ)
            || (checkBlocked && IsBlockedStand(candidate, tick))
            || (!onRing && !CanInteriorCellReachRingCached(world, site, x, footY, z)))
        {
            candidate = default;
            return false;
        }
        return true;
    }

    private bool CanInteriorCellReachRingCached(VoxelWorld world, BlueprintConstructionSite site, int x, int footY, int z)
    {
        ulong siteGen = _interiorCacheGeneration ^ ((ulong)(uint)site.OriginX << 32) ^ ((ulong)(uint)site.OriginZ << 48);
        for (int i = 0; i < _interiorCacheCount; i++)
        {
            if (_interiorCacheSiteId[i] == siteGen && _interiorCacheX[i] == x && _interiorCacheY[i] == footY && _interiorCacheZ[i] == z)
            {
                return _interiorCacheResult[i];
            }
        }

        bool result = CanInteriorCellReachRing(world, site, x, footY, z);
        if (_interiorCacheCount < InteriorReachCacheSize)
        {
            int idx = _interiorCacheCount++;
            _interiorCacheSiteId[idx] = siteGen;
            _interiorCacheX[idx] = x;
            _interiorCacheY[idx] = footY;
            _interiorCacheZ[idx] = z;
            _interiorCacheResult[idx] = result;
        }
        return result;
    }

    private static bool CanInteriorCellReachRing(VoxelWorld world, BlueprintConstructionSite site, int x, int footY, int z)
    {
        int minX = site.OriginX;
        int maxX = site.OriginX + site.Layout.DimX - 1;
        int minZ = site.OriginZ;
        int maxZ = site.OriginZ + site.Layout.DimZ - 1;
        if (x < minX || x > maxX || z < minZ || z > maxZ) return true;

        // Require a two-way walkable path between (x, footY, z) and the outer ring so builders neither
        // claim unreachable upper ledges nor drop into one-way walled pits/attics they cannot climb out of.
        return CanInteriorCellTraverseToRing(world, minX, maxX, minZ, maxZ, x, footY, z, reverseFromRing: true)
            && CanInteriorCellTraverseToRing(world, minX, maxX, minZ, maxZ, x, footY, z, reverseFromRing: false);
    }

    private static bool CanInteriorCellTraverseToRing(VoxelWorld world, int minX, int maxX, int minZ, int maxZ, int x, int footY, int z, bool reverseFromRing)
    {
        const int MaxVisited = 96;
        Span<int> qx = stackalloc int[MaxVisited];
        Span<int> qy = stackalloc int[MaxVisited];
        Span<int> qz = stackalloc int[MaxVisited];
        qx[0] = x;
        qy[0] = footY;
        qz[0] = z;
        int count = 1;

        for (int head = 0; head < count; head++)
        {
            int cx = qx[head], cy = qy[head], cz = qz[head];
            for (int d = 0; d < 4; d++)
            {
                int dx = d == 0 ? 1 : d == 1 ? -1 : 0;
                int dz = d == 2 ? 1 : d == 3 ? -1 : 0;
                if (reverseFromRing)
                {
                    int nx = cx + dx, nz = cz + dz;
                    for (int ny = cy - 1; ny <= cy + 3; ny++)
                    {
                        if (!world.GetVoxel(nx, ny, nz).IsSolid) continue;
                        if (world.GetVoxel(nx, ny + 1, nz).IsFluid || world.GetVoxel(nx, ny + 2, nz).IsFluid) continue;
                        if (!VoxelPathfinder.TryGetTransition(world, nx, ny, nz, -dx, -dz, out int bx, out int by, out int bz) || bx != cx || by != cy || bz != cz) continue;
                        if (nx < minX || nx > maxX || nz < minZ || nz > maxZ) return true;
                        EnqueueIfNew(qx, qy, qz, ref count, MaxVisited, nx, ny, nz);
                    }
                }
                else
                {
                    if (!VoxelPathfinder.TryGetTransition(world, cx, cy, cz, dx, dz, out int nx, out int ny, out int nz)) continue;
                    if (!world.GetVoxel(nx, ny, nz).IsSolid || world.GetVoxel(nx, ny + 1, nz).IsFluid || world.GetVoxel(nx, ny + 2, nz).IsFluid) continue;
                    if (nx < minX || nx > maxX || nz < minZ || nz > maxZ) return true;
                    EnqueueIfNew(qx, qy, qz, ref count, MaxVisited, nx, ny, nz);
                }
            }
        }

        return false;
    }

    private static void EnqueueIfNew(Span<int> qx, Span<int> qy, Span<int> qz, ref int count, int maxVisited, int nx, int ny, int nz)
    {
        if (count >= maxVisited) return;
        for (int v = 0; v < count; v++)
        {
            if (qx[v] == nx && qy[v] == ny && qz[v] == nz) return;
        }
        qx[count] = nx;
        qy[count] = ny;
        qz[count] = nz;
        count++;
    }

    /// <summary>
    /// Finds a valid stand cell in the column (x, z), from <paramref name="nominalY"/> + search down to
    /// <paramref name="nominalY"/> - search. Returns the feet position at the cell centre. A cell under water is not a
    /// stand cell: the pathfinder walks on the top of a fluid, so it never finds a path to the bottom of a pond.
    /// </summary>
    private static bool TryResolveStandCell(IVoxelVolume world, int x, int nominalY, int z, int verticalSearch, out Vector3 feetPosition)
    {
        for (int footY = nominalY + verticalSearch; footY >= nominalY - verticalSearch - 1; footY--)
        {
            if (VoxelPathfinder.IsValidStandPosition(world, x, footY, z) && world.GetVoxel(x, footY, z).IsSolid
                && !world.GetVoxel(x, footY + 1, z).IsFluid && !world.GetVoxel(x, footY + 2, z).IsFluid)
            {
                feetPosition = new Vector3(x + 0.5f, footY + 1.0f, z + 0.5f);
                return true;
            }
        }

        feetPosition = default;
        return false;
    }

    /// <summary>Writes one humanoid pawn render state for each builder, from <paramref name="startIndex"/>.</summary>
    public void ProjectRenderStates(Span<PawnRenderState> output, int startIndex, out int written)
    {
        int count = 0;
        int idx = Math.Max(0, startIndex);
        for (int i = 0; i < _builders.Length && idx < output.Length; i++, idx++, count++)
        {
            var b = _builders[i];
            output[idx] = new PawnRenderState(
                EntityId: b.EntityId,
                Position: b.Position,
                RotationEuler: new Vector3(0f, b.Heading, 0f),
                Scale: Vector3.One,
                BaseColor: new Vector4(_tunicColorRgb, 1f),
                BioluminescenceIntensity: 0f,
                StressLevel: 0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: b.LegSwing,
                ArmSwingAngleRad: b.ArmSwing,
                IsHumanoid: true,
                SpeciesId: (byte)CreatureSpeciesId.Dwarf);
        }

        written = count;
    }

    /// <summary>Writes the carried-block state of each builder. Returns the number of states written.</summary>
    public int ProjectCarryStates(Span<BuilderCarryRenderState> output)
    {
        int count = Math.Min(output.Length, _builders.Length);
        for (int i = 0; i < count; i++)
        {
            var b = _builders[i];
            MaterialId material = MaterialId.None;
            if (b.ReturnUnits > 0)
            {
                output[i] = new BuilderCarryRenderState(b.EntityId, b.Position, b.Heading, b.ReturnMaterial, b.ReturnUnits, b.Activity);
                continue;
            }
            if (b.Kind == CrewTripKind.ScaffoldBuild && b.CarriedUnits > 0)
            {
                material = CellMaterial(b.Claims[b.NextClaim]);
            }
            else if (b.Site != null && b.CarriedUnits > 0)
            {
                for (int c = b.NextClaim; c < b.ClaimCount; c++)
                {
                    ref readonly BlueprintBuildStep step = ref b.Site.Steps[b.Claims[c]];
                    if (step.Action != BlueprintBuildAction.ClearToAir)
                    {
                        material = step.Material;
                        break;
                    }
                }
            }

            output[i] = new BuilderCarryRenderState(b.EntityId, b.Position, b.Heading, material, material == MaterialId.None ? 0 : b.CarriedUnits, b.Activity);
        }

        return count;
    }
}
