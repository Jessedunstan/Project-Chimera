using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Core.Ecology;

/// <summary>
/// Botanical growth and seasonal phenology archetype supported by <see cref="TreeGrowthAndPhenologyEngine"/>.
/// </summary>
public enum TreePhenologyKind : byte
{
    NzPalm = 0,
    Deciduous = 1,
    Conifer = 2
}

/// <summary>
/// Deterministic fallen-frond drop event emitted when a palm's oldest basal frond turns brown and abscises.
/// Pure C# unmanaged struct for 0-byte steady-state GC presentation handoff (Law I).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FallenFrondDropEvent : IEquatable<FallenFrondDropEvent>
{
    public uint TreeId;
    public int TreeIndex;
    public Vector3 PositionOffset;
    public float YawRadians;
    public float LengthMeters;
    public ulong MicroTickIndex;
    public int RingIndex;

    public readonly bool Equals(FallenFrondDropEvent other) =>
        TreeId == other.TreeId &&
        TreeIndex == other.TreeIndex &&
        PositionOffset.Equals(other.PositionOffset) &&
        YawRadians.Equals(other.YawRadians) &&
        LengthMeters.Equals(other.LengthMeters) &&
        MicroTickIndex == other.MicroTickIndex &&
        RingIndex == other.RingIndex;

    public override readonly bool Equals(object? obj) => obj is FallenFrondDropEvent other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(TreeId, TreeIndex, PositionOffset, YawRadians, LengthMeters, MicroTickIndex, RingIndex);
}

/// <summary>
/// Deterministic wood-fiber tensile snap event emitted when a tree cross-section's remaining
/// tensile/shear capacity drops below the applied upper mass + wind torque load.
/// Pure C# unmanaged struct for 0-byte steady-state GC presentation handoff (Law I).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TreeTensileSnapEvent : IEquatable<TreeTensileSnapEvent>
{
    public uint TreeId;
    public int TreeIndex;
    public int SegmentIndex;
    public float SnapHeightNorm;
    public float SnapHeightMeters;
    public MaterialId WoodMaterial;
    public float RemainingTensileCapacityN;
    public float AppliedLoadN;
    public ulong MicroTickIndex;

    public readonly bool Equals(TreeTensileSnapEvent other) =>
        TreeId == other.TreeId &&
        TreeIndex == other.TreeIndex &&
        SegmentIndex == other.SegmentIndex &&
        SnapHeightNorm.Equals(other.SnapHeightNorm) &&
        SnapHeightMeters.Equals(other.SnapHeightMeters) &&
        WoodMaterial == other.WoodMaterial &&
        RemainingTensileCapacityN.Equals(other.RemainingTensileCapacityN) &&
        AppliedLoadN.Equals(other.AppliedLoadN) &&
        MicroTickIndex == other.MicroTickIndex;

    public override readonly bool Equals(object? obj) => obj is TreeTensileSnapEvent other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(TreeId);
        hash.Add(TreeIndex);
        hash.Add(SegmentIndex);
        hash.Add(SnapHeightNorm);
        hash.Add(SnapHeightMeters);
        hash.Add(WoodMaterial);
        hash.Add(RemainingTensileCapacityN);
        hash.Add(AppliedLoadN);
        hash.Add(MicroTickIndex);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Unmanaged cross-section structural segment tracked along a tree's height ([0, 1]).
/// Tracks remaining micro-voxels, material tensile/shear capacity from <see cref="MaterialRegistry"/>,
/// and live applied load from upper tree weight + wind bending torque.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TreeTrunkSegmentState : IEquatable<TreeTrunkSegmentState>
{
    public float HeightNorm;
    public float RadiusMeters;
    public int InitialMicroVoxels;
    public int RemainingMicroVoxels;
    public int CarvedMicroVoxels;
    public MaterialId WoodMaterial;
    public float RemainingAreaM2;
    public float TensileCapacityN;
    public float ShearCapacityN;
    public float AppliedLoadN;
    public float SafetyFactor;

    public readonly bool Equals(TreeTrunkSegmentState other) =>
        HeightNorm.Equals(other.HeightNorm) &&
        RadiusMeters.Equals(other.RadiusMeters) &&
        InitialMicroVoxels == other.InitialMicroVoxels &&
        RemainingMicroVoxels == other.RemainingMicroVoxels &&
        CarvedMicroVoxels == other.CarvedMicroVoxels &&
        WoodMaterial == other.WoodMaterial &&
        RemainingAreaM2.Equals(other.RemainingAreaM2) &&
        TensileCapacityN.Equals(other.TensileCapacityN) &&
        ShearCapacityN.Equals(other.ShearCapacityN) &&
        AppliedLoadN.Equals(other.AppliedLoadN) &&
        SafetyFactor.Equals(other.SafetyFactor);

    public override readonly bool Equals(object? obj) => obj is TreeTrunkSegmentState other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(HeightNorm);
        hash.Add(RadiusMeters);
        hash.Add(InitialMicroVoxels);
        hash.Add(RemainingMicroVoxels);
        hash.Add(CarvedMicroVoxels);
        hash.Add(WoodMaterial);
        hash.Add(RemainingAreaM2);
        hash.Add(TensileCapacityN);
        hash.Add(ShearCapacityN);
        hash.Add(AppliedLoadN);
        hash.Add(SafetyFactor);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Unmanaged state record for a single tree tracked by <see cref="TreeGrowthAndPhenologyEngine"/>.
/// Pack = 4, pure C# (<see cref="System.Numerics"/> only, zero Godot references, 0-byte steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TreePhenologyState : IEquatable<TreePhenologyState>
{
    public uint TreeId;
    public Vector3 RootPosition;
    public TreePhenologyKind Kind;
    public byte IsActive;

    public float InitialHeightMeters;
    public float InitialTrunkRadiusMeters;
    public float HeightMeters;
    public float TrunkRadiusMeters;
    public float CanopyScale;

    public float GrowthRateMultiplier;
    public float EvergreenRetention01;
    public float LeafDensity01;

    // Palm single-frond emergence, ring scarring, and basal frond senescence/drop state
    public float EmergingFrondProgress01;
    public int ActiveFrondCount;
    public int RingCount;
    public int BrowningFrondCount;
    public float BottomFrondBrown01;
    public int FallenFrondCount;
    public float CrownAzimuthRad;

    // Secondary-growth branching & compensatory regrowth state
    public int BaselineBranchCount;
    public int ActiveBranchCount;
    public int BrokenBranchCount;
    public float BreakageThreshold;
    public float BranchRegrowthProgress01;

    // Multi-segment wood-fiber tensile snapping & idle physics sleep state
    public MaterialId WoodMaterial;
    public byte IsPhysicsSleeping;
    public byte HasSnapped;
    public int SegmentCount;
    public uint IdleTicks;
    public uint PhysicsStepCount;
    public int WeakestSegmentIndex;
    public int SnapSegmentIndex;
    public float SnapHeightNorm;
    public float SnapHeightMeters;
    public float MinSafetyFactor;
    public float WeakestTensileCapacityN;
    public float WeakestAppliedLoadN;

    public readonly bool Equals(TreePhenologyState other) =>
        TreeId == other.TreeId &&
        RootPosition.Equals(other.RootPosition) &&
        Kind == other.Kind &&
        IsActive == other.IsActive &&
        InitialHeightMeters.Equals(other.InitialHeightMeters) &&
        InitialTrunkRadiusMeters.Equals(other.InitialTrunkRadiusMeters) &&
        HeightMeters.Equals(other.HeightMeters) &&
        TrunkRadiusMeters.Equals(other.TrunkRadiusMeters) &&
        CanopyScale.Equals(other.CanopyScale) &&
        GrowthRateMultiplier.Equals(other.GrowthRateMultiplier) &&
        EvergreenRetention01.Equals(other.EvergreenRetention01) &&
        LeafDensity01.Equals(other.LeafDensity01) &&
        EmergingFrondProgress01.Equals(other.EmergingFrondProgress01) &&
        ActiveFrondCount == other.ActiveFrondCount &&
        RingCount == other.RingCount &&
        BrowningFrondCount == other.BrowningFrondCount &&
        BottomFrondBrown01.Equals(other.BottomFrondBrown01) &&
        FallenFrondCount == other.FallenFrondCount &&
        CrownAzimuthRad.Equals(other.CrownAzimuthRad) &&
        BaselineBranchCount == other.BaselineBranchCount &&
        ActiveBranchCount == other.ActiveBranchCount &&
        BrokenBranchCount == other.BrokenBranchCount &&
        BreakageThreshold.Equals(other.BreakageThreshold) &&
        BranchRegrowthProgress01.Equals(other.BranchRegrowthProgress01) &&
        WoodMaterial == other.WoodMaterial &&
        IsPhysicsSleeping == other.IsPhysicsSleeping &&
        HasSnapped == other.HasSnapped &&
        SegmentCount == other.SegmentCount &&
        IdleTicks == other.IdleTicks &&
        PhysicsStepCount == other.PhysicsStepCount &&
        WeakestSegmentIndex == other.WeakestSegmentIndex &&
        SnapSegmentIndex == other.SnapSegmentIndex &&
        SnapHeightNorm.Equals(other.SnapHeightNorm) &&
        SnapHeightMeters.Equals(other.SnapHeightMeters) &&
        MinSafetyFactor.Equals(other.MinSafetyFactor) &&
        WeakestTensileCapacityN.Equals(other.WeakestTensileCapacityN) &&
        WeakestAppliedLoadN.Equals(other.WeakestAppliedLoadN);

    public override readonly bool Equals(object? obj) => obj is TreePhenologyState other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(TreeId);
        hash.Add(RootPosition);
        hash.Add(Kind);
        hash.Add(IsActive);
        hash.Add(HeightMeters);
        hash.Add(TrunkRadiusMeters);
        hash.Add(CanopyScale);
        hash.Add(EvergreenRetention01);
        hash.Add(LeafDensity01);
        hash.Add(EmergingFrondProgress01);
        hash.Add(ActiveFrondCount);
        hash.Add(RingCount);
        hash.Add(BrowningFrondCount);
        hash.Add(BottomFrondBrown01);
        hash.Add(FallenFrondCount);
        hash.Add(BaselineBranchCount);
        hash.Add(ActiveBranchCount);
        hash.Add(BrokenBranchCount);
        hash.Add(WoodMaterial);
        hash.Add(IsPhysicsSleeping);
        hash.Add(HasSnapped);
        hash.Add(SegmentCount);
        hash.Add(IdleTicks);
        hash.Add(PhysicsStepCount);
        hash.Add(WeakestSegmentIndex);
        hash.Add(SnapSegmentIndex);
        hash.Add(SnapHeightNorm);
        hash.Add(MinSafetyFactor);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Unmanaged telemetry summary frame published by <see cref="TreeGrowthAndPhenologyEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TreePhenologySnapshotFrame : IEquatable<TreePhenologySnapshotFrame>
{
    public ulong MicroTickIndex;
    public float Season01;
    public int ActiveTreeCount;
    public int PalmCount;
    public int NormalTreeCount;
    public int SleepingTreeCount;
    public int SnappedTreeCount;
    public int TotalFallenFronds;
    public int PendingDropEventCount;
    public int PendingSnapEventCount;
    public float MeanLeafDensity01;
    public float MeanHeightMeters;

    public readonly bool Equals(TreePhenologySnapshotFrame other) =>
        MicroTickIndex == other.MicroTickIndex &&
        Season01.Equals(other.Season01) &&
        ActiveTreeCount == other.ActiveTreeCount &&
        PalmCount == other.PalmCount &&
        NormalTreeCount == other.NormalTreeCount &&
        SleepingTreeCount == other.SleepingTreeCount &&
        SnappedTreeCount == other.SnappedTreeCount &&
        TotalFallenFronds == other.TotalFallenFronds &&
        PendingDropEventCount == other.PendingDropEventCount &&
        PendingSnapEventCount == other.PendingSnapEventCount &&
        MeanLeafDensity01.Equals(other.MeanLeafDensity01) &&
        MeanHeightMeters.Equals(other.MeanHeightMeters);

    public override readonly bool Equals(object? obj) => obj is TreePhenologySnapshotFrame other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(MicroTickIndex);
        hash.Add(Season01);
        hash.Add(ActiveTreeCount);
        hash.Add(PalmCount);
        hash.Add(NormalTreeCount);
        hash.Add(SleepingTreeCount);
        hash.Add(SnappedTreeCount);
        hash.Add(TotalFallenFronds);
        hash.Add(PendingDropEventCount);
        hash.Add(PendingSnapEventCount);
        hash.Add(MeanLeafDensity01);
        hash.Add(MeanHeightMeters);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Double-buffered snapshot container published by <see cref="TreeGrowthAndPhenologyEngine"/>
/// for lock-free Presentation consumption with 0-byte steady-state GC.
/// </summary>
public sealed class TreePhenologySnapshotBuffer
{
    public TreePhenologySnapshotFrame Summary;
    public readonly TreePhenologyState[] Trees = new TreePhenologyState[TreeGrowthAndPhenologyEngine.MaxTrees];
    public int TreeCount;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic tree growth, cross-section tensile snapping, and seasonal phenology engine.
/// Models:
/// (1) <see cref="TreePhenologyKind.NzPalm"/>: single-frond sequential emergence (<c>EmergingFrondProgress01</c> 0 -> 1),
///     per-frond trunk height, trunk radius, and sheath ring increments, basal frond browning, and deterministic
///     <see cref="FallenFrondDropEvent"/> emission upon frond abscission.
/// (2) <see cref="TreePhenologyKind.Deciduous"/> / <see cref="TreePhenologyKind.Conifer"/>: continuous allometric growth,
///     smooth seasonal leaf shedding and spring flush driven by <c>Season01</c> and modulated continuously by
///     <c>EvergreenRetention01</c> (zero rigid if/else ladders), and compensatory branch regrowth triggered via
///     <see cref="BreakBranches"/> when accumulated breakage crosses the tree's breakage threshold.
/// (3) Multi-segment wood-fiber tensile &amp; shear cross-section failure at any carved height <c>h</c> driven by
///     <see cref="MaterialRegistry"/> (<c>TensileYield</c>, <c>ShearYield</c>, <c>SolidDensity</c>) vs supported
///     upper mass + wind torque, emitting <see cref="TreeTensileSnapEvent"/> autonomously when capacity drops below load.
/// (4) Idle physics &amp; material-property sleep (<c>IsPhysicsSleeping</c>, <c>IdleTicks</c>) with instant wake on
///     strike/carve, wind gust above threshold, or player proximity/view line.
/// Zero Godot references. Strictly 0-byte steady-state heap allocations (Law I).
/// </summary>
public sealed class TreeGrowthAndPhenologyEngine
{
    public const int MaxTrees = 512;
    public const int MaxDropEvents = 256;
    public const int MaxSnapEvents = 256;
    public const int DefaultSegmentCount = 12;
    public const int MaxSegmentsPerTree = 16;
    public const float FiberMicroVoxelSizeMeters = 0.0625f;
    public const float FiberMicroVoxelAreaM2 = FiberMicroVoxelSizeMeters * FiberMicroVoxelSizeMeters;
    public const float GravityMs2 = 9.81f;
    public const float AirDensityKgM3 = 1.225f;
    public const float TrunkTaperFactor = 0.60f;

    public const uint DefaultSleepTimeoutTicks = 180u;
    public const float DefaultImmediatePlayerRadiusMeters = 32.0f;
    public const float DefaultViewWakeDistanceMeters = 96.0f;
    public const float DefaultViewConeCosThreshold = 0.50f;
    public const float DefaultWindWakeThresholdMs = 2.5f;

    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;
    public const ulong DefaultTicksPerYear = 14400UL;
    public const float GoldenAngleRadians = 2.39996323f;

    // Palm phenology constants
    public const float DefaultPalmFrondEmergenceRatePerSec = 0.125f;
    public const int DefaultPalmInitialFronds = 10;
    public const int DefaultPalmInitialRings = 8;
    public const int MinPalmCrownFrondsBeforeShed = 8;
    public const int TargetPalmCrownFronds = 12;
    public const float PalmHeightPerFrondMeters = 0.18f;
    public const float PalmRadiusPerFrondMeters = 0.008f;
    public const float MaxPalmHeightMeters = 24.0f;
    public const float MaxPalmRadiusMeters = 0.65f;

    // Secondary-growth tree constants
    public const float BaseTreeHeightGrowthMps = 0.065f;
    public const float BaseTreeRadiusGrowthMps = 0.0038f;
    public const float MaxTreeHeightMeters = 42.0f;
    public const float MaxTreeRadiusMeters = 2.40f;
    public const float MinFoliageResponseRatePerSec = 0.90f;
    public const float BaseBranchRegrowthPerSec = 0.75f;
    public const float CompensatoryRegrowthMultiplier = 2.40f;

    private readonly ContiguousBuffer<TreePhenologyState> _trees = new(MaxTrees);
    private readonly TreeTrunkSegmentState[] _segments = GC.AllocateArray<TreeTrunkSegmentState>(MaxTrees * MaxSegmentsPerTree, pinned: true);
    private readonly ContiguousBuffer<FallenFrondDropEvent> _lastTickDropEvents = new(MaxDropEvents);
    private readonly FallenFrondDropEvent[] _pendingDropRing = GC.AllocateArray<FallenFrondDropEvent>(MaxDropEvents, pinned: true);
    private readonly ContiguousBuffer<TreeTensileSnapEvent> _lastTickSnapEvents = new(MaxSnapEvents);
    private readonly TreeTensileSnapEvent[] _pendingSnapRing = GC.AllocateArray<TreeTensileSnapEvent>(MaxSnapEvents, pinned: true);
    private readonly TreePhenologySnapshotBuffer[] _snapshotBuffers =
    {
        new TreePhenologySnapshotBuffer(),
        new TreePhenologySnapshotBuffer()
    };
    private readonly DoubleBufferedSnapshot<TreePhenologySnapshotBuffer> _snapshotBuffer;

    private readonly ulong _ticksPerYear;
    private readonly float _startSeason01;
    private float _currentSeason01;
    private float? _seasonOverride01;
    private int _pendingDropHead;
    private int _pendingDropCount;
    private int _pendingSnapHead;
    private int _pendingSnapCount;
    private int _snapshotBufferIdx;
    private uint _nextTreeId = 1u;
    private ulong _lastMicroTick;
    private TreePhenologySnapshotFrame _latestSnapshot;

    // Idle physics & material-property sleep policy and observer/wind state
    private uint _sleepTimeoutTicks = DefaultSleepTimeoutTicks;
    private float _immediatePlayerRadiusMeters = DefaultImmediatePlayerRadiusMeters;
    private float _viewWakeDistanceMeters = DefaultViewWakeDistanceMeters;
    private float _viewConeCosThreshold = DefaultViewConeCosThreshold;
    private float _windWakeThresholdMs = DefaultWindWakeThresholdMs;
    private bool _hasPlayerObserver;
    private Vector3 _playerPosition;
    private Vector3 _playerViewDir;
    private bool _hasViewDir;
    private Vector3 _windVelocityMs;

    public TreeGrowthAndPhenologyEngine(
        ulong ticksPerYear = DefaultTicksPerYear,
        float startSeason01 = 0.25f)
    {
        _ticksPerYear = ticksPerYear == 0UL ? DefaultTicksPerYear : ticksPerYear;
        _startSeason01 = Wrap01(float.IsFinite(startSeason01) ? startSeason01 : 0.25f);
        _currentSeason01 = _startSeason01;
        _snapshotBuffer = new DoubleBufferedSnapshot<TreePhenologySnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int TreeCount => _trees.Count;
    public ulong TicksPerYear => _ticksPerYear;
    public float CurrentSeason01 => _currentSeason01;
    public ulong LastMicroTick => _lastMicroTick;
    public int PendingDropEventCount => _pendingDropCount;
    public int PendingSnapEventCount => _pendingSnapCount;
    public Vector3 WindVelocityMs => _windVelocityMs;
    public uint SleepTimeoutTicks => _sleepTimeoutTicks;
    public ReadOnlySpan<TreePhenologyState> Trees => _trees.AsReadOnlySpan();
    public ReadOnlySpan<FallenFrondDropEvent> LastTickDropEvents => _lastTickDropEvents.AsReadOnlySpan();
    public ReadOnlySpan<TreeTensileSnapEvent> LastTickSnapEvents => _lastTickSnapEvents.AsReadOnlySpan();
    public DoubleBufferedSnapshot<TreePhenologySnapshotBuffer> SnapshotBuffer => _snapshotBuffer;

    /// <summary>
    /// Overrides the world <c>Season01</c> ([0, 1) where 0=Spring, 0.25=Summer, 0.50..0.99=Autumn/Winter),
    /// or clears the override when <see langword="null"/> is passed.
    /// </summary>
    public void SetSeasonOverride(float? season01)
    {
        if (season01.HasValue)
        {
            float s = season01.Value;
            _seasonOverride01 = float.IsFinite(s) ? Wrap01(s) : 0.25f;
            _currentSeason01 = _seasonOverride01.Value;
        }
        else
        {
            _seasonOverride01 = null;
        }
    }

    /// <summary>
    /// Configures idle physics &amp; material-property sleep parameters.
    /// </summary>
    public void SetSleepPolicy(
        uint sleepTimeoutTicks = DefaultSleepTimeoutTicks,
        float immediatePlayerRadiusMeters = DefaultImmediatePlayerRadiusMeters,
        float viewWakeDistanceMeters = DefaultViewWakeDistanceMeters,
        float viewConeCosThreshold = DefaultViewConeCosThreshold,
        float windWakeThresholdMs = DefaultWindWakeThresholdMs)
    {
        _sleepTimeoutTicks = Math.Max(1u, sleepTimeoutTicks);
        _immediatePlayerRadiusMeters = float.IsFinite(immediatePlayerRadiusMeters) && immediatePlayerRadiusMeters >= 0.0f
            ? immediatePlayerRadiusMeters
            : DefaultImmediatePlayerRadiusMeters;
        _viewWakeDistanceMeters = float.IsFinite(viewWakeDistanceMeters) && viewWakeDistanceMeters >= 0.0f
            ? viewWakeDistanceMeters
            : DefaultViewWakeDistanceMeters;
        _viewConeCosThreshold = float.IsFinite(viewConeCosThreshold)
            ? Math.Clamp(viewConeCosThreshold, -1.0f, 1.0f)
            : DefaultViewConeCosThreshold;
        _windWakeThresholdMs = float.IsFinite(windWakeThresholdMs) && windWakeThresholdMs >= 0.0f
            ? windWakeThresholdMs
            : DefaultWindWakeThresholdMs;
    }

    /// <summary>
    /// Updates the player observer position and view direction used for idle physics sleep gating.
    /// </summary>
    public void SetPlayerObserver(Vector3 playerPosition, Vector3 playerViewDirection)
    {
        if (!IsFiniteVector(playerPosition) || !IsFiniteVector(playerViewDirection))
        {
            return;
        }

        _hasPlayerObserver = true;
        _playerPosition = playerPosition;
        float viewLenSq = playerViewDirection.LengthSquared();
        if (viewLenSq > 1e-8f)
        {
            _playerViewDir = playerViewDirection / MathF.Sqrt(viewLenSq);
            _hasViewDir = true;
        }
        else
        {
            _playerViewDir = Vector3.Zero;
            _hasViewDir = false;
        }
    }

    /// <summary>
    /// Disables spatial player-observer sleep culling so all active trees remain awake every tick.
    /// </summary>
    public void ClearPlayerObserver()
    {
        _hasPlayerObserver = false;
        _hasViewDir = false;
    }

    /// <summary>
    /// Sets the ambient wind velocity vector (m/s) used for aerodynamic bending torque and gust wake-ups.
    /// </summary>
    public void SetWindVector(Vector3 windVelocityMs)
    {
        if (!IsFiniteVector(windVelocityMs))
        {
            return;
        }

        _windVelocityMs = windVelocityMs;
    }

    /// <summary>
    /// Immediately wakes tree <paramref name="treeIndex"/> from idle physics sleep.
    /// </summary>
    public bool WakeTree(int treeIndex)
    {
        if ((uint)treeIndex >= (uint)_trees.Count)
        {
            return false;
        }

        ref TreePhenologyState tree = ref _trees[treeIndex];
        if (tree.IsActive == 0)
        {
            return false;
        }

        tree.IsPhysicsSleeping = 0;
        tree.IdleTicks = 0;
        return true;
    }

    /// <summary>
    /// Registers a new tree in the phenology simulation and returns its zero-based tree index,
    /// or <c>-1</c> if capacity (<see cref="MaxTrees"/>) is reached or root coordinates are non-finite.
    /// </summary>
    public int RegisterTree(
        Vector3 rootPosition,
        TreePhenologyKind kind,
        float initialHeightMeters = 0.0f,
        float initialTrunkRadiusMeters = 0.0f,
        float growthRateMultiplier = 1.0f,
        float evergreenRetention01 = -1.0f,
        int baselineBranchCount = 8,
        float breakageThreshold = 3.0f,
        MaterialId woodMaterial = MaterialId.None,
        int segmentCount = DefaultSegmentCount)
    {
        if (!IsFiniteVector(rootPosition) || _trees.Count >= MaxTrees)
        {
            return -1;
        }

        float height = float.IsFinite(initialHeightMeters) && initialHeightMeters > 0.0f
            ? initialHeightMeters
            : DefaultHeightFor(kind);

        float radius = float.IsFinite(initialTrunkRadiusMeters) && initialTrunkRadiusMeters > 0.0f
            ? initialTrunkRadiusMeters
            : DefaultRadiusFor(kind);

        float growthRate = float.IsFinite(growthRateMultiplier) && growthRateMultiplier >= 0.0f
            ? growthRateMultiplier
            : 1.0f;

        float retention = float.IsFinite(evergreenRetention01) && evergreenRetention01 >= 0.0f
            ? Math.Clamp(evergreenRetention01, 0.0f, 1.0f)
            : DefaultEvergreenRetentionFor(kind);

        int branches = baselineBranchCount > 0 ? baselineBranchCount : 8;
        float threshold = float.IsFinite(breakageThreshold) && breakageThreshold > 0.0f
            ? breakageThreshold
            : 3.0f;

        MaterialId resolvedWoodMat = MaterialRegistry.HasValidMechanicalTensors(woodMaterial) &&
                                     MaterialRegistry.IsStructuralSolid(woodMaterial)
            ? woodMaterial
            : DefaultWoodMaterialFor(kind);

        int clampedSegments = Math.Clamp(segmentCount, 4, MaxSegmentsPerTree);

        uint treeId = _nextTreeId++;
        if (treeId == 0u)
        {
            treeId = _nextTreeId++;
        }

        bool isPalm = kind == TreePhenologyKind.NzPalm;
        float initialLeafDensity = ComputeTargetLeafDensity(_currentSeason01, retention);

        var state = new TreePhenologyState
        {
            TreeId = treeId,
            RootPosition = rootPosition,
            Kind = kind,
            IsActive = 1,
            InitialHeightMeters = height,
            InitialTrunkRadiusMeters = radius,
            HeightMeters = height,
            TrunkRadiusMeters = radius,
            CanopyScale = isPalm
                ? MathF.Max(0.5f, 0.75f + (height * 0.11f))
                : 0.65f + (height * 0.14f) + (radius * 0.90f),
            GrowthRateMultiplier = growthRate,
            EvergreenRetention01 = retention,
            LeafDensity01 = initialLeafDensity,
            EmergingFrondProgress01 = 0.0f,
            ActiveFrondCount = isPalm ? DefaultPalmInitialFronds : 0,
            RingCount = isPalm ? DefaultPalmInitialRings : 0,
            BrowningFrondCount = 0,
            BottomFrondBrown01 = 0.0f,
            FallenFrondCount = 0,
            CrownAzimuthRad = WrapRadians(treeId * GoldenAngleRadians),
            BaselineBranchCount = isPalm ? 0 : branches,
            ActiveBranchCount = isPalm ? 0 : branches,
            BrokenBranchCount = 0,
            BreakageThreshold = threshold,
            BranchRegrowthProgress01 = 0.0f,
            WoodMaterial = resolvedWoodMat,
            IsPhysicsSleeping = 0,
            HasSnapped = 0,
            SegmentCount = clampedSegments,
            IdleTicks = 0,
            PhysicsStepCount = 0,
            WeakestSegmentIndex = 0,
            SnapSegmentIndex = -1,
            SnapHeightNorm = -1.0f,
            SnapHeightMeters = 0.0f,
            MinSafetyFactor = float.MaxValue,
            WeakestTensileCapacityN = 0.0f,
            WeakestAppliedLoadN = 0.0f
        };

        int index = _trees.Count;
        int segBase = index * MaxSegmentsPerTree;
        for (int s = 0; s < clampedSegments; s++)
        {
            float hNorm = (s + 0.5f) / clampedSegments;
            float segRadius = ComputeTaperedRadiusMeters(radius, hNorm);
            int initVoxels = ComputeCrossSectionVoxelCount(segRadius);
            _segments[segBase + s] = new TreeTrunkSegmentState
            {
                HeightNorm = hNorm,
                RadiusMeters = segRadius,
                InitialMicroVoxels = initVoxels,
                RemainingMicroVoxels = initVoxels,
                CarvedMicroVoxels = 0,
                WoodMaterial = resolvedWoodMat,
                RemainingAreaM2 = MathF.PI * segRadius * segRadius,
                TensileCapacityN = 0.0f,
                ShearCapacityN = 0.0f,
                AppliedLoadN = 0.0f,
                SafetyFactor = float.MaxValue
            };
        }

        EvaluateTreeStructuralSegments(ref state, index, _lastMicroTick, allowSnap: false);
        _trees.Add(in state);
        return index;
    }

    public bool TryGetTree(int treeIndex, out TreePhenologyState state)
    {
        if ((uint)treeIndex >= (uint)_trees.Count)
        {
            state = default;
            return false;
        }

        state = _trees[treeIndex];
        return state.IsActive != 0;
    }

    public ReadOnlySpan<TreeTrunkSegmentState> GetTreeSegments(int treeIndex)
    {
        if ((uint)treeIndex >= (uint)_trees.Count)
        {
            return ReadOnlySpan<TreeTrunkSegmentState>.Empty;
        }

        ref readonly TreePhenologyState tree = ref _trees[treeIndex];
        if (tree.IsActive == 0 || tree.SegmentCount <= 0)
        {
            return ReadOnlySpan<TreeTrunkSegmentState>.Empty;
        }

        return new ReadOnlySpan<TreeTrunkSegmentState>(_segments, treeIndex * MaxSegmentsPerTree, tree.SegmentCount);
    }

    public bool TryGetSegment(int treeIndex, int segmentIndex, out TreeTrunkSegmentState segment)
    {
        if ((uint)treeIndex >= (uint)_trees.Count)
        {
            segment = default;
            return false;
        }

        ref readonly TreePhenologyState tree = ref _trees[treeIndex];
        if (tree.IsActive == 0 || (uint)segmentIndex >= (uint)tree.SegmentCount)
        {
            segment = default;
            return false;
        }

        segment = _segments[(treeIndex * MaxSegmentsPerTree) + segmentIndex];
        return true;
    }

    public bool SetSpeciesEvergreenRetention(int treeIndex, float evergreenRetention01)
    {
        if ((uint)treeIndex >= (uint)_trees.Count || !float.IsFinite(evergreenRetention01))
        {
            return false;
        }

        ref TreePhenologyState tree = ref _trees[treeIndex];
        if (tree.IsActive == 0)
        {
            return false;
        }

        tree.EvergreenRetention01 = Math.Clamp(evergreenRetention01, 0.0f, 1.0f);
        tree.IsPhysicsSleeping = 0;
        tree.IdleTicks = 0;
        return true;
    }

    public bool SetGrowthRateMultiplier(int treeIndex, float growthRateMultiplier)
    {
        if ((uint)treeIndex >= (uint)_trees.Count || !float.IsFinite(growthRateMultiplier) || growthRateMultiplier < 0.0f)
        {
            return false;
        }

        ref TreePhenologyState tree = ref _trees[treeIndex];
        if (tree.IsActive == 0)
        {
            return false;
        }

        tree.GrowthRateMultiplier = growthRateMultiplier;
        tree.IsPhysicsSleeping = 0;
        tree.IdleTicks = 0;
        return true;
    }

    /// <summary>
    /// Carves <paramref name="voxelsRemoved"/> micro-voxels out of tree <paramref name="treeIndex"/> at normalized
    /// height <paramref name="heightNorm"/> ([0, 1]) using authoritative properties from
    /// <see cref="MaterialRegistry.GetProperties(MaterialId)"/>.
    /// Wakes the tree from idle sleep and evaluates remaining cross-section tensile/shear capacity vs supported
    /// upper mass + wind torque; if capacity drops below applied load, the tree snaps autonomously at the exact
    /// weakest carved height.
    /// </summary>
    public bool CarveTreeVoxelsAtHeight(int treeIndex, float heightNorm, int voxelsRemoved, MaterialId woodMat)
    {
        if ((uint)treeIndex >= (uint)_trees.Count ||
            !float.IsFinite(heightNorm) ||
            voxelsRemoved <= 0 ||
            !MaterialRegistry.TryGetProperties(woodMat, out RawMaterialProperties matProps) ||
            matProps.SolidDensity <= 0.0f ||
            matProps.TensileYield <= 0.0f ||
            matProps.ShearYield <= 0.0f)
        {
            return false;
        }

        ref TreePhenologyState tree = ref _trees[treeIndex];
        if (tree.IsActive == 0 || tree.SegmentCount <= 0)
        {
            return false;
        }

        float clampedH = Math.Clamp(heightNorm, 0.0f, 1.0f);
        int segIdx = Math.Clamp((int)MathF.Floor(clampedH * tree.SegmentCount), 0, tree.SegmentCount - 1);

        int segBase = treeIndex * MaxSegmentsPerTree;
        ref TreeTrunkSegmentState seg = ref _segments[segBase + segIdx];
        seg.HeightNorm = clampedH;
        seg.WoodMaterial = woodMat;
        seg.CarvedMicroVoxels = Math.Min(seg.InitialMicroVoxels, seg.CarvedMicroVoxels + voxelsRemoved);
        seg.RemainingMicroVoxels = Math.Max(0, seg.InitialMicroVoxels - seg.CarvedMicroVoxels);

        // Wake immediately on carve/strike interaction
        tree.IsPhysicsSleeping = 0;
        tree.IdleTicks = 0;

        EvaluateTreeStructuralSegments(ref tree, treeIndex, _lastMicroTick, allowSnap: true);
        return true;
    }

    /// <summary>
    /// Breaks <paramref name="brokenCount"/> branches from tree <paramref name="treeIndex"/>.
    /// Accumulates <see cref="TreePhenologyState.BrokenBranchCount"/>; once it crosses
    /// <see cref="TreePhenologyState.BreakageThreshold"/>, compensatory branch regrowth activates.
    /// Also wakes the tree immediately from idle physics sleep.
    /// </summary>
    public bool BreakBranches(int treeIndex, int brokenCount)
    {
        if ((uint)treeIndex >= (uint)_trees.Count || brokenCount <= 0)
        {
            return false;
        }

        ref TreePhenologyState tree = ref _trees[treeIndex];
        if (tree.IsActive == 0)
        {
            return false;
        }

        tree.BrokenBranchCount += brokenCount;
        tree.IsPhysicsSleeping = 0;
        tree.IdleTicks = 0;

        if (tree.Kind == TreePhenologyKind.NzPalm)
        {
            tree.ActiveFrondCount = Math.Max(1, tree.ActiveFrondCount - brokenCount);
        }
        else
        {
            tree.ActiveBranchCount = Math.Max(0, tree.ActiveBranchCount - brokenCount);
        }

        return true;
    }

    /// <summary>
    /// Updates player observer and wind vector, then advances all active trees by one 60 Hz micro-tick.
    /// Strictly 0-byte steady-state heap allocation.
    /// </summary>
    public void Tick(ulong microTickIndex, Vector3 playerPosition, Vector3 playerViewDirection, Vector3 windVelocityMs)
    {
        SetPlayerObserver(playerPosition, playerViewDirection);
        SetWindVector(windVelocityMs);
        Tick(microTickIndex);
    }

    /// <summary>
    /// Advances all active trees by one discrete 60 Hz micro-tick.
    /// Sleeping trees skip per-tick physics and material calculations until woken by strike, wind gust,
    /// or player proximity/view. Strictly 0-byte steady-state heap allocation.
    /// </summary>
    public void Tick(ulong microTickIndex)
    {
        _lastMicroTick = microTickIndex;
        _lastTickDropEvents.Clear();
        _lastTickSnapEvents.Clear();

        float season01 = _seasonOverride01 ?? ComputeSeasonFromTick(microTickIndex);
        _currentSeason01 = season01;

        float yearDurationSec = _ticksPerYear * FixedDt;
        float foliageRatePerSec = MathF.Max(MinFoliageResponseRatePerSec, 12.0f / MathF.Max(1.0f, yearDurationSec));
        float foliageAlpha = 1.0f - MathF.Exp(-foliageRatePerSec * FixedDt);

        float windThresholdSq = _windWakeThresholdMs * _windWakeThresholdMs;
        bool windAboveThreshold = _windVelocityMs.LengthSquared() > windThresholdSq;
        float immediateRadiusSq = _immediatePlayerRadiusMeters * _immediatePlayerRadiusMeters;
        float viewDistSq = _viewWakeDistanceMeters * _viewWakeDistanceMeters;

        Span<TreePhenologyState> trees = _trees.AsSpan();
        int activeCount = 0;
        int palmCount = 0;
        int normalCount = 0;
        int sleepingCount = 0;
        int snappedCount = 0;
        int totalFallenFronds = 0;
        float sumLeafDensity = 0.0f;
        float sumHeight = 0.0f;

        for (int i = 0; i < trees.Length; i++)
        {
            ref TreePhenologyState tree = ref trees[i];
            if (tree.IsActive == 0)
            {
                continue;
            }

            activeCount++;
            if (tree.Kind == TreePhenologyKind.NzPalm)
            {
                palmCount++;
            }
            else
            {
                normalCount++;
            }

            bool hasActiveStimulus = windAboveThreshold || IsWithinPlayerAreaOrView(tree.RootPosition, immediateRadiusSq, viewDistSq);

            if (tree.IsPhysicsSleeping != 0)
            {
                if (hasActiveStimulus)
                {
                    tree.IsPhysicsSleeping = 0;
                    tree.IdleTicks = 0;
                }
                else
                {
                    sleepingCount++;
                    if (tree.HasSnapped != 0)
                    {
                        snappedCount++;
                    }
                    totalFallenFronds += tree.FallenFrondCount;
                    sumLeafDensity += tree.LeafDensity01;
                    sumHeight += tree.HeightMeters;
                    continue;
                }
            }
            else if (_hasPlayerObserver)
            {
                if (!hasActiveStimulus)
                {
                    tree.IdleTicks++;
                    if (tree.IdleTicks >= _sleepTimeoutTicks)
                    {
                        tree.IsPhysicsSleeping = 1;
                        sleepingCount++;
                        if (tree.HasSnapped != 0)
                        {
                            snappedCount++;
                        }
                        totalFallenFronds += tree.FallenFrondCount;
                        sumLeafDensity += tree.LeafDensity01;
                        sumHeight += tree.HeightMeters;
                        continue;
                    }
                }
                else
                {
                    tree.IdleTicks = 0;
                }
            }

            tree.PhysicsStepCount++;

            if (tree.HasSnapped == 0)
            {
                // Continuous seasonal foliage response modulated by EvergreenRetention01 (zero rigid if/else ladders)
                float targetLeafDensity01 = ComputeTargetLeafDensity(season01, tree.EvergreenRetention01);
                tree.LeafDensity01 = Math.Clamp(
                    tree.LeafDensity01 + ((targetLeafDensity01 - tree.LeafDensity01) * foliageAlpha),
                    0.0f,
                    1.0f);

                if (tree.Kind == TreePhenologyKind.NzPalm)
                {
                    StepPalmPhenology(ref tree, i, microTickIndex);
                }
                else
                {
                    StepSecondaryTreeGrowth(ref tree);
                }

                SyncSegmentRadiiAfterGrowth(ref tree, i);
                EvaluateTreeStructuralSegments(ref tree, i, microTickIndex, allowSnap: true);
            }

            if (tree.HasSnapped != 0)
            {
                snappedCount++;
            }

            totalFallenFronds += tree.FallenFrondCount;
            sumLeafDensity += tree.LeafDensity01;
            sumHeight += tree.HeightMeters;
        }

        _latestSnapshot = new TreePhenologySnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            Season01 = season01,
            ActiveTreeCount = activeCount,
            PalmCount = palmCount,
            NormalTreeCount = normalCount,
            SleepingTreeCount = sleepingCount,
            SnappedTreeCount = snappedCount,
            TotalFallenFronds = totalFallenFronds,
            PendingDropEventCount = _pendingDropCount,
            PendingSnapEventCount = _pendingSnapCount,
            MeanLeafDensity01 = activeCount > 0 ? sumLeafDensity / activeCount : 0.0f,
            MeanHeightMeters = activeCount > 0 ? sumHeight / activeCount : 0.0f
        };

        PublishSnapshot(trees);
    }

    /// <summary>
    /// Drains queued <see cref="FallenFrondDropEvent"/>s into <paramref name="destination"/> with 0-byte GC.
    /// Returns the number of events written.
    /// </summary>
    public int DrainDropEvents(Span<FallenFrondDropEvent> destination)
    {
        int toCopy = Math.Min(destination.Length, _pendingDropCount);
        for (int i = 0; i < toCopy; i++)
        {
            int idx = (_pendingDropHead + i) % MaxDropEvents;
            destination[i] = _pendingDropRing[idx];
        }

        _pendingDropHead = (_pendingDropHead + toCopy) % MaxDropEvents;
        _pendingDropCount -= toCopy;
        return toCopy;
    }

    /// <summary>
    /// Drains queued <see cref="TreeTensileSnapEvent"/>s into <paramref name="destination"/> with 0-byte GC.
    /// Returns the number of events written.
    /// </summary>
    public int DrainSnapEvents(Span<TreeTensileSnapEvent> destination)
    {
        int toCopy = Math.Min(destination.Length, _pendingSnapCount);
        for (int i = 0; i < toCopy; i++)
        {
            int idx = (_pendingSnapHead + i) % MaxSnapEvents;
            destination[i] = _pendingSnapRing[idx];
        }

        _pendingSnapHead = (_pendingSnapHead + toCopy) % MaxSnapEvents;
        _pendingSnapCount -= toCopy;
        return toCopy;
    }

    /// <summary>
    /// Copies active tree states into <paramref name="destination"/> with 0-byte GC.
    /// </summary>
    public int CopyTreesTo(Span<TreePhenologyState> destination)
    {
        ReadOnlySpan<TreePhenologyState> src = _trees.AsReadOnlySpan();
        int count = Math.Min(src.Length, destination.Length);
        src.Slice(0, count).CopyTo(destination);
        return count;
    }

    public TreePhenologySnapshotFrame GetSnapshot() => _latestSnapshot;

    private bool IsWithinPlayerAreaOrView(Vector3 rootPosition, float immediateRadiusSq, float viewDistSq)
    {
        if (!_hasPlayerObserver)
        {
            return true;
        }

        Vector3 toTree = rootPosition - _playerPosition;
        float distSq = toTree.LengthSquared();
        if (distSq <= immediateRadiusSq)
        {
            return true;
        }

        if (_hasViewDir && distSq <= viewDistSq && distSq > 1e-6f)
        {
            float invDist = 1.0f / MathF.Sqrt(distSq);
            float dot = Vector3.Dot(toTree * invDist, _playerViewDir);
            if (dot >= _viewConeCosThreshold)
            {
                return true;
            }
        }

        return false;
    }

    private void SyncSegmentRadiiAfterGrowth(ref TreePhenologyState tree, int treeIndex)
    {
        int segBase = treeIndex * MaxSegmentsPerTree;
        int segCount = tree.SegmentCount;
        for (int s = 0; s < segCount; s++)
        {
            ref TreeTrunkSegmentState seg = ref _segments[segBase + s];
            float newRadius = ComputeTaperedRadiusMeters(tree.TrunkRadiusMeters, seg.HeightNorm);
            seg.RadiusMeters = newRadius;
            int targetInitial = ComputeCrossSectionVoxelCount(newRadius);
            if (targetInitial > seg.InitialMicroVoxels)
            {
                seg.InitialMicroVoxels = targetInitial;
                seg.RemainingMicroVoxels = Math.Max(0, seg.InitialMicroVoxels - seg.CarvedMicroVoxels);
            }
        }
    }

    private void EvaluateTreeStructuralSegments(ref TreePhenologyState tree, int treeIndex, ulong microTickIndex, bool allowSnap)
    {
        int segCount = tree.SegmentCount;
        if (segCount <= 0)
        {
            return;
        }

        int segBase = treeIndex * MaxSegmentsPerTree;

        RawMaterialProperties trunkMatProps = MaterialRegistry.GetProperties(tree.WoodMaterial);
        float trunkDensity = trunkMatProps.SolidDensity > 0.0f ? trunkMatProps.SolidDensity : 500.0f;

        MaterialId leafMatId = tree.Kind == TreePhenologyKind.Conifer
            ? MaterialId.FloraNeedleLeaves
            : MaterialId.FloraLeaves;
        float leafDensity = MaterialRegistry.GetProperties(leafMatId).SolidDensity;

        float baseRadius = MathF.Max(0.05f, tree.TrunkRadiusMeters);
        float height = MathF.Max(0.5f, tree.HeightMeters);
        float totalTrunkVolumeM3 = MathF.PI * baseRadius * baseRadius * height * 0.49f;
        float totalTrunkMassKg = totalTrunkVolumeM3 * trunkDensity;
        float totalCanopyMassKg = 0.85f * tree.CanopyScale * tree.CanopyScale * (0.25f + (0.75f * tree.LeafDensity01)) * leafDensity;

        float windSpeed = _windVelocityMs.Length();
        float dynamicPressurePa = 0.5f * AirDensityKgM3 * windSpeed * windSpeed;

        int weakestIdx = 0;
        float minSafety = float.MaxValue;
        float weakestTensileCap = 0.0f;
        float weakestAppliedLoad = 0.0f;

        for (int s = 0; s < segCount; s++)
        {
            ref TreeTrunkSegmentState seg = ref _segments[segBase + s];
            float h = Math.Clamp(seg.HeightNorm, 0.0f, 1.0f);

            MaterialId segMatId = seg.WoodMaterial != MaterialId.None ? seg.WoodMaterial : tree.WoodMaterial;
            RawMaterialProperties segProps = MaterialRegistry.GetProperties(segMatId);

            float fullRadius = MathF.Max(0.02f, ComputeTaperedRadiusMeters(baseRadius, h));
            seg.RadiusMeters = fullRadius;
            float fullArea = MathF.PI * fullRadius * fullRadius;
            float remFrac01 = seg.InitialMicroVoxels > 0
                ? Math.Clamp(seg.RemainingMicroVoxels / (float)seg.InitialMicroVoxels, 0.0f, 1.0f)
                : 0.0f;
            float remArea = fullArea * remFrac01;

            float tensileYieldPa = segProps.TensileYield * 1000.0f;
            float shearYieldPa = segProps.ShearYield * 1000.0f;
            float tensileCapN = remArea * tensileYieldPa;
            float shearCapN = remArea * shearYieldPa;

            float trunkAboveFrac = MathF.Pow(MathF.Max(0.0f, 1.0f - h), 1.65f);
            float canopyAboveFrac = Math.Clamp(1.0f - (MathF.Max(0.0f, h - 0.55f) / 0.45f), 0.12f, 1.0f);
            float upperMassKg = (totalTrunkMassKg * trunkAboveFrac) + (totalCanopyMassKg * canopyAboveFrac);
            float upperWeightN = upperMassKg * GravityMs2;

            float trunkSailArea = 2.0f * fullRadius * height * MathF.Max(0.0f, 1.0f - h);
            float canopySailArea = (tree.CanopyScale * tree.CanopyScale * 1.4f) * (0.25f + (0.75f * tree.LeafDensity01)) * canopyAboveFrac;
            float windForceN = dynamicPressurePa * 1.1f * (trunkSailArea + canopySailArea);
            float windArmM = MathF.Max(0.25f, height * MathF.Max(0.0f, 1.0f - h) * 0.62f);
            float windMomentNm = windForceN * windArmM;

            float leanArmM = 0.06f * height * MathF.Max(0.0f, 1.0f - h);
            float notchEccentricityM = fullRadius * (1.0f - remFrac01);
            float gravityMomentNm = upperWeightN * (leanArmM + notchEccentricityM);
            float totalMomentNm = gravityMomentNm + windMomentNm;

            float safetyFactor;
            float appliedLoadN;

            if (seg.RemainingMicroVoxels <= 0 || remFrac01 <= 0.0f)
            {
                remArea = 0.0f;
                tensileCapN = 0.0f;
                shearCapN = 0.0f;
                appliedLoadN = MathF.Max(1.0f, upperWeightN + windForceN);
                safetyFactor = 0.0f;
            }
            else
            {
                float sectionModulus0 = 0.25f * MathF.PI * fullRadius * fullRadius * fullRadius;
                float effectiveSectionModulus = MathF.Max(1e-9f, sectionModulus0 * MathF.Pow(remFrac01, 2.5f));
                float stressConcentrationKt = 1.0f + (3.0f * (1.0f - remFrac01));
                float extremeFiberStressPa = (totalMomentNm / effectiveSectionModulus) * stressConcentrationKt;
                float eqTensileLoadN = MathF.Max(0.1f, extremeFiberStressPa * remArea);
                float shearLoadN = MathF.Max(0.1f, windForceN + (0.15f * upperWeightN));

                float tensileSafety = tensileCapN / eqTensileLoadN;
                float shearSafety = shearCapN / shearLoadN;

                if (tensileSafety <= shearSafety)
                {
                    safetyFactor = tensileSafety;
                    appliedLoadN = eqTensileLoadN;
                }
                else
                {
                    safetyFactor = shearSafety;
                    appliedLoadN = shearLoadN * (tensileCapN / MathF.Max(1.0f, shearCapN));
                }
            }

            seg.RemainingAreaM2 = remArea;
            seg.TensileCapacityN = tensileCapN;
            seg.ShearCapacityN = shearCapN;
            seg.AppliedLoadN = appliedLoadN;
            seg.SafetyFactor = safetyFactor;

            if (safetyFactor < minSafety)
            {
                minSafety = safetyFactor;
                weakestIdx = s;
                weakestTensileCap = tensileCapN;
                weakestAppliedLoad = appliedLoadN;
            }
        }

        tree.WeakestSegmentIndex = weakestIdx;
        tree.MinSafetyFactor = minSafety;
        tree.WeakestTensileCapacityN = weakestTensileCap;
        tree.WeakestAppliedLoadN = weakestAppliedLoad;

        if (allowSnap && tree.HasSnapped == 0 && minSafety < 1.0f)
        {
            ref readonly TreeTrunkSegmentState weakest = ref _segments[segBase + weakestIdx];
            tree.HasSnapped = 1;
            tree.SnapSegmentIndex = weakestIdx;
            tree.SnapHeightNorm = weakest.HeightNorm;
            tree.SnapHeightMeters = weakest.HeightNorm * tree.HeightMeters;

            var snapEvt = new TreeTensileSnapEvent
            {
                TreeId = tree.TreeId,
                TreeIndex = treeIndex,
                SegmentIndex = weakestIdx,
                SnapHeightNorm = tree.SnapHeightNorm,
                SnapHeightMeters = tree.SnapHeightMeters,
                WoodMaterial = weakest.WoodMaterial != MaterialId.None ? weakest.WoodMaterial : tree.WoodMaterial,
                RemainingTensileCapacityN = weakest.TensileCapacityN,
                AppliedLoadN = weakest.AppliedLoadN,
                MicroTickIndex = microTickIndex
            };

            EnqueueSnapEvent(in snapEvt);
        }
    }

    private void StepPalmPhenology(ref TreePhenologyState tree, int treeIndex, ulong microTickIndex)
    {
        float frondStep = DefaultPalmFrondEmergenceRatePerSec * tree.GrowthRateMultiplier * FixedDt;
        tree.EmergingFrondProgress01 += frondStep;

        if (tree.ActiveFrondCount >= MinPalmCrownFrondsBeforeShed)
        {
            float crownExcess01 = Math.Clamp(
                (tree.ActiveFrondCount - MinPalmCrownFrondsBeforeShed) / 4.0f,
                0.0f,
                1.0f);
            float senescenceRateScale = 0.65f + (0.45f * crownExcess01);
            tree.BottomFrondBrown01 += frondStep * senescenceRateScale;
        }

        // One frond completes at a time, adding trunk height, radius, and a sheath ring
        while (tree.EmergingFrondProgress01 >= 1.0f)
        {
            tree.EmergingFrondProgress01 -= 1.0f;
            tree.ActiveFrondCount += 1;
            tree.RingCount += 1;

            float heightHeadroom = MathF.Max(0.15f, 1.0f - (tree.HeightMeters / MaxPalmHeightMeters));
            float radiusHeadroom = MathF.Max(0.15f, 1.0f - (tree.TrunkRadiusMeters / MaxPalmRadiusMeters));
            tree.HeightMeters += PalmHeightPerFrondMeters * heightHeadroom;
            tree.TrunkRadiusMeters += PalmRadiusPerFrondMeters * radiusHeadroom;
            tree.CanopyScale = MathF.Max(0.5f, 0.75f + (tree.HeightMeters * 0.11f));
            tree.CrownAzimuthRad = WrapRadians(tree.CrownAzimuthRad + GoldenAngleRadians);
        }

        // Drop oldest fully-browned basal frond and emit deterministic FallenFrondDropEvent
        while (tree.BottomFrondBrown01 >= 1.0f && tree.ActiveFrondCount > 1)
        {
            tree.BottomFrondBrown01 -= 1.0f;
            tree.ActiveFrondCount -= 1;
            tree.FallenFrondCount += 1;

            float yaw = WrapRadians(tree.CrownAzimuthRad + (tree.FallenFrondCount * GoldenAngleRadians));
            float frondLength = Math.Clamp(1.35f + (tree.HeightMeters * 0.22f), 1.20f, 5.50f);
            float radialDropDist = MathF.Max(tree.TrunkRadiusMeters + 0.45f, frondLength * 0.55f);

            var dropEvt = new FallenFrondDropEvent
            {
                TreeId = tree.TreeId,
                TreeIndex = treeIndex,
                PositionOffset = new Vector3(
                    MathF.Cos(yaw) * radialDropDist,
                    0.0f,
                    MathF.Sin(yaw) * radialDropDist),
                YawRadians = yaw,
                LengthMeters = frondLength,
                MicroTickIndex = microTickIndex,
                RingIndex = tree.RingCount
            };

            EnqueueDropEvent(in dropEvt);
        }

        // Update visible browning frond count from senescence progress & crown fullness
        if (tree.ActiveFrondCount >= MinPalmCrownFrondsBeforeShed && tree.BottomFrondBrown01 >= 0.15f)
        {
            int extraBrowning = tree.ActiveFrondCount > TargetPalmCrownFronds ? 1 : 0;
            tree.BrowningFrondCount = 1 + extraBrowning;
        }
        else
        {
            tree.BrowningFrondCount = 0;
        }
    }

    private static void StepSecondaryTreeGrowth(ref TreePhenologyState tree)
    {
        float canopyVigor = 0.35f + (0.65f * tree.LeafDensity01);
        float heightRoom = MathF.Max(0.05f, 1.0f - (tree.HeightMeters / MaxTreeHeightMeters));
        float radiusRoom = MathF.Max(0.05f, 1.0f - (tree.TrunkRadiusMeters / MaxTreeRadiusMeters));

        tree.HeightMeters += BaseTreeHeightGrowthMps * tree.GrowthRateMultiplier * canopyVigor * heightRoom * FixedDt;
        tree.TrunkRadiusMeters += BaseTreeRadiusGrowthMps * tree.GrowthRateMultiplier * canopyVigor * radiusRoom * FixedDt;
        tree.CanopyScale = 0.65f + (tree.HeightMeters * 0.14f) + (tree.TrunkRadiusMeters * 0.90f);

        float sizeGrowthDelta = MathF.Max(
            0.0f,
            ((tree.HeightMeters - tree.InitialHeightMeters) * 0.75f) +
            ((tree.TrunkRadiusMeters - tree.InitialTrunkRadiusMeters) * 10.0f));
        int sizeBranchBonus = (int)MathF.Floor(sizeGrowthDelta);

        bool compensatoryTriggered = tree.BrokenBranchCount >= tree.BreakageThreshold;
        int compensatoryBonus = compensatoryTriggered
            ? Math.Max(2, (int)MathF.Ceiling(tree.BrokenBranchCount * 0.5f))
            : 0;

        int targetBranches = tree.BaselineBranchCount + sizeBranchBonus + compensatoryBonus;

        if (tree.ActiveBranchCount < targetBranches)
        {
            float surgeMultiplier = compensatoryTriggered ? CompensatoryRegrowthMultiplier : 1.0f;
            tree.BranchRegrowthProgress01 += BaseBranchRegrowthPerSec * tree.GrowthRateMultiplier * surgeMultiplier * FixedDt;

            while (tree.BranchRegrowthProgress01 >= 1.0f && tree.ActiveBranchCount < targetBranches)
            {
                tree.BranchRegrowthProgress01 -= 1.0f;
                tree.ActiveBranchCount += 1;
            }
        }
    }

    private void EnqueueDropEvent(in FallenFrondDropEvent dropEvent)
    {
        if (_lastTickDropEvents.Count < MaxDropEvents)
        {
            _lastTickDropEvents.Add(in dropEvent);
        }

        if (_pendingDropCount == MaxDropEvents)
        {
            // Overwrite oldest entry cleanly without allocating or throwing
            _pendingDropRing[_pendingDropHead] = dropEvent;
            _pendingDropHead = (_pendingDropHead + 1) % MaxDropEvents;
        }
        else
        {
            int tail = (_pendingDropHead + _pendingDropCount) % MaxDropEvents;
            _pendingDropRing[tail] = dropEvent;
            _pendingDropCount++;
        }
    }

    private void EnqueueSnapEvent(in TreeTensileSnapEvent snapEvent)
    {
        if (_lastTickSnapEvents.Count < MaxSnapEvents)
        {
            _lastTickSnapEvents.Add(in snapEvent);
        }

        if (_pendingSnapCount == MaxSnapEvents)
        {
            _pendingSnapRing[_pendingSnapHead] = snapEvent;
            _pendingSnapHead = (_pendingSnapHead + 1) % MaxSnapEvents;
        }
        else
        {
            int tail = (_pendingSnapHead + _pendingSnapCount) % MaxSnapEvents;
            _pendingSnapRing[tail] = snapEvent;
            _pendingSnapCount++;
        }
    }

    private void PublishSnapshot(ReadOnlySpan<TreePhenologyState> trees)
    {
        _snapshotBufferIdx ^= 1;
        TreePhenologySnapshotBuffer buf = _snapshotBuffers[_snapshotBufferIdx];
        buf.Summary = _latestSnapshot;
        int count = Math.Min(trees.Length, MaxTrees);
        trees.Slice(0, count).CopyTo(buf.Trees);
        buf.TreeCount = count;
        buf.Initialized = true;
        _snapshotBuffer.Publish(buf);
    }

    private float ComputeSeasonFromTick(ulong microTickIndex)
    {
        float yearFrac = (microTickIndex % _ticksPerYear) / (float)_ticksPerYear;
        return Wrap01(_startSeason01 + yearFrac);
    }

    /// <summary>
    /// Continuous seasonal leaf-density target in [0, 1].
    /// Out-of-season (Spring/Summer: <c>Season01</c> in [0.0, 0.5]) yields exact <c>1.0</c>;
    /// Autumn/Winter (<c>Season01</c> in (0.5, 1.0)) drives shedding smoothly via <c>-sin(2*pi*Season01)</c>,
    /// modulated continuously by <paramref name="evergreenRetention01"/> without rigid if/else ladders.
    /// </summary>
    public static float ComputeTargetLeafDensity(float season01, float evergreenRetention01)
    {
        float wrapped = Wrap01(season01);
        float winterShedDrive01 = MathF.Max(0.0f, -MathF.Sin(wrapped * MathF.Tau));
        float retention01 = Math.Clamp(evergreenRetention01, 0.0f, 1.0f);
        return Math.Clamp(1.0f - (winterShedDrive01 * (1.0f - retention01)), 0.0f, 1.0f);
    }

    public static float ComputeTaperedRadiusMeters(float baseRadiusMeters, float heightNorm) =>
        MathF.Max(0.02f, baseRadiusMeters * (1.0f - (TrunkTaperFactor * Math.Clamp(heightNorm, 0.0f, 1.0f))));

    public static int ComputeCrossSectionVoxelCount(float radiusMeters)
    {
        float areaM2 = MathF.PI * radiusMeters * radiusMeters;
        return Math.Max(4, (int)MathF.Round(areaM2 / FiberMicroVoxelAreaM2));
    }

    private static MaterialId DefaultWoodMaterialFor(TreePhenologyKind kind) => kind switch
    {
        TreePhenologyKind.Conifer => MaterialId.WoodPine,
        TreePhenologyKind.Deciduous => MaterialId.WoodOak,
        TreePhenologyKind.NzPalm => MaterialId.WoodOak,
        _ => MaterialId.WoodOak
    };

    private static float DefaultHeightFor(TreePhenologyKind kind) => kind switch
    {
        TreePhenologyKind.NzPalm => 2.5f,
        TreePhenologyKind.Deciduous => 4.0f,
        TreePhenologyKind.Conifer => 5.0f,
        _ => 3.5f
    };

    private static float DefaultRadiusFor(TreePhenologyKind kind) => kind switch
    {
        TreePhenologyKind.NzPalm => 0.16f,
        TreePhenologyKind.Deciduous => 0.22f,
        TreePhenologyKind.Conifer => 0.25f,
        _ => 0.20f
    };

    private static float DefaultEvergreenRetentionFor(TreePhenologyKind kind) => kind switch
    {
        TreePhenologyKind.NzPalm => 1.0f,
        TreePhenologyKind.Deciduous => 0.05f,
        TreePhenologyKind.Conifer => 0.88f,
        _ => 0.50f
    };

    private static float Wrap01(float value)
    {
        float r = value % 1.0f;
        return r < 0.0f ? r + 1.0f : r;
    }

    private static float WrapRadians(float rad)
    {
        float r = rad % MathF.Tau;
        return r < 0.0f ? r + MathF.Tau : r;
    }

    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
