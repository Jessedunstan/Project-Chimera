using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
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
        BranchRegrowthProgress01.Equals(other.BranchRegrowthProgress01);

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
    public int TotalFallenFronds;
    public int PendingDropEventCount;
    public float MeanLeafDensity01;
    public float MeanHeightMeters;

    public readonly bool Equals(TreePhenologySnapshotFrame other) =>
        MicroTickIndex == other.MicroTickIndex &&
        Season01.Equals(other.Season01) &&
        ActiveTreeCount == other.ActiveTreeCount &&
        PalmCount == other.PalmCount &&
        NormalTreeCount == other.NormalTreeCount &&
        TotalFallenFronds == other.TotalFallenFronds &&
        PendingDropEventCount == other.PendingDropEventCount &&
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
        hash.Add(TotalFallenFronds);
        hash.Add(PendingDropEventCount);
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
/// Pure C# 60 Hz deterministic tree growth and seasonal phenology engine.
/// Models:
/// (1) <see cref="TreePhenologyKind.NzPalm"/>: single-frond sequential emergence (<c>EmergingFrondProgress01</c> 0 -> 1),
///     per-frond trunk height, trunk radius, and sheath ring increments, basal frond browning, and deterministic
///     <see cref="FallenFrondDropEvent"/> emission upon frond abscission.
/// (2) <see cref="TreePhenologyKind.Deciduous"/> / <see cref="TreePhenologyKind.Conifer"/>: continuous allometric growth,
///     smooth seasonal leaf shedding and spring flush driven by <c>Season01</c> and modulated continuously by
///     <c>EvergreenRetention01</c> (zero rigid if/else ladders), and compensatory branch regrowth triggered via
///     <see cref="BreakBranches"/> when accumulated breakage crosses the tree's breakage threshold.
/// Zero Godot references. Strictly 0-byte steady-state heap allocations (Law I).
/// </summary>
public sealed class TreeGrowthAndPhenologyEngine
{
    public const int MaxTrees = 512;
    public const int MaxDropEvents = 256;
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
    private readonly ContiguousBuffer<FallenFrondDropEvent> _lastTickDropEvents = new(MaxDropEvents);
    private readonly FallenFrondDropEvent[] _pendingDropRing = GC.AllocateArray<FallenFrondDropEvent>(MaxDropEvents, pinned: true);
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
    private int _snapshotBufferIdx;
    private uint _nextTreeId = 1u;
    private ulong _lastMicroTick;
    private TreePhenologySnapshotFrame _latestSnapshot;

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
    public ReadOnlySpan<TreePhenologyState> Trees => _trees.AsReadOnlySpan();
    public ReadOnlySpan<FallenFrondDropEvent> LastTickDropEvents => _lastTickDropEvents.AsReadOnlySpan();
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
        float breakageThreshold = 3.0f)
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
            BranchRegrowthProgress01 = 0.0f
        };

        int index = _trees.Count;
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
        return true;
    }

    /// <summary>
    /// Breaks <paramref name="brokenCount"/> branches from tree <paramref name="treeIndex"/>.
    /// Accumulates <see cref="TreePhenologyState.BrokenBranchCount"/>; once it crosses
    /// <see cref="TreePhenologyState.BreakageThreshold"/>, compensatory branch regrowth activates.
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
    /// Advances all active trees by one discrete 60 Hz micro-tick.
    /// Strictly 0-byte steady-state heap allocation.
    /// </summary>
    public void Tick(ulong microTickIndex)
    {
        _lastMicroTick = microTickIndex;
        _lastTickDropEvents.Clear();

        float season01 = _seasonOverride01 ?? ComputeSeasonFromTick(microTickIndex);
        _currentSeason01 = season01;

        float yearDurationSec = _ticksPerYear * FixedDt;
        float foliageRatePerSec = MathF.Max(MinFoliageResponseRatePerSec, 12.0f / MathF.Max(1.0f, yearDurationSec));
        float foliageAlpha = 1.0f - MathF.Exp(-foliageRatePerSec * FixedDt);

        Span<TreePhenologyState> trees = _trees.AsSpan();
        int activeCount = 0;
        int palmCount = 0;
        int normalCount = 0;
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

            // Continuous seasonal foliage response modulated by EvergreenRetention01 (zero rigid if/else ladders)
            float targetLeafDensity01 = ComputeTargetLeafDensity(season01, tree.EvergreenRetention01);
            tree.LeafDensity01 = Math.Clamp(
                tree.LeafDensity01 + ((targetLeafDensity01 - tree.LeafDensity01) * foliageAlpha),
                0.0f,
                1.0f);

            if (tree.Kind == TreePhenologyKind.NzPalm)
            {
                StepPalmPhenology(ref tree, i, microTickIndex);
                palmCount++;
            }
            else
            {
                StepSecondaryTreeGrowth(ref tree);
                normalCount++;
            }

            activeCount++;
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
            TotalFallenFronds = totalFallenFronds,
            PendingDropEventCount = _pendingDropCount,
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
