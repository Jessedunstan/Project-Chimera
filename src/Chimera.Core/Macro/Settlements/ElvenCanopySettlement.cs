using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Races;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Settlements;

public enum ElvenGrowthJobKind : byte
{
    /// <summary>Exterior ring platform (flet) under a canopy tier, with its hanging lanterns.</summary>
    Talan = 0,

    /// <summary>Interior floor in the hollow trunk: chamber, lane clearing and, at talan levels, the doorway.</summary>
    Landing = 1,

    /// <summary>Sagging bridge between the lowest talans of two trees.</summary>
    Bridge = 2,

    /// <summary>Spiral stair of living wood around the heart tree, from the ground to its lowest talan.</summary>
    Stair = 3
}

public enum ElvenNavNodeKind : byte
{
    Landing = 0,
    Talan = 1,
    BridgeEnd = 2,

    /// <summary>The forest floor at the foot of the stair.</summary>
    Ground = 3
}

public enum ElvenNavEdgeKind : byte
{
    Walk = 0,
    Climb = 1,
    Bridge = 2,

    /// <summary>The stair cells, from the ground node (NodeA) up to a heart talan ring node (NodeB).</summary>
    Stair = 3
}

/// <summary>One planned voxel write. Material 0 means "open this cell" (carve living wood or leaf to air).</summary>
public readonly record struct ElvenVoxelOp(int X, int Y, int Z, ushort Material, byte Bioluminescence)
{
    public bool IsCarve => Material == 0;
}

/// <summary>One voxel that the settlement changed in the world. Material 0 means the cell is now air.</summary>
public readonly record struct ElvenVoxelChange(int X, int Y, int Z, ushort Material);

/// <summary>A unit of song-shaping work: an ordered run of voxel writes that elves grow one voxel at a time.</summary>
public struct ElvenGrowthJob
{
    public ElvenGrowthJobKind Kind;
    public short TreeA;
    public short TreeB;
    public short Tier;
    public int OpStart;
    public int OpCount;
    public int OpCursor;

    /// <summary>Nav node where singers stand. The job is available when this node is open.</summary>
    public int AnchorNode;

    /// <summary>Song work not yet spent, in voxels.</summary>
    public float Progress;

    public bool IsFoundation;
    public bool IsDone;
}

public struct ElvenNavNode
{
    /// <summary>Feet position: the centre of the top face of the support voxel.</summary>
    public Vector3 Position;
    public short Tree;
    public short Tier;
    public ElvenNavNodeKind Kind;

    /// <summary>Growth job that makes this node standable. The node opens when the job completes.</summary>
    public int SupportJob;

    /// <summary>For landing nodes: radius of the carved chamber (0 = no chamber, the node is in the climbing lane).</summary>
    public byte ChamberRadius;
    public bool IsOpen;
}

public struct ElvenNavEdge
{
    public int NodeA;
    public int NodeB;
    public ElvenNavEdgeKind Kind;
    public short Tree;
    public float Length;
    public float SagDepth;
    public bool IsOpen;
}

/// <summary>
/// Canopy settlement of the elves in a grove of giant redwoods.
/// The constructor plans every feature deterministically from the world seed and the <c>Elven*</c> sliders as a
/// queue of voxel growth jobs. Nothing is stamped complete except the foundation dwelling on the heart tree.
/// Elves advance the jobs by song-shaping (<see cref="AdvanceJob"/>), one real voxel at a time, only into air.
/// A walkable nav graph covers the plan. A node or edge opens only when the job that grows its voxels completes.
/// All state lives in arrays allocated by the constructor. The tick-time methods allocate nothing.
/// </summary>
public sealed class ElvenCanopySettlement
{
    // Buffer capacities.
    public const int MaxTrees = 16;
    public const int RingNodeCount = 8;
    public const int MaxJobs = 512;
    public const int MaxVoxelOps = 32768;
    public const int MaxNodes = 1024;
    public const int MaxEdges = 2048;
    public const int ModifiedVoxelCapacity = 1024;
    public const int MaxStairSteps = 512;
    private const int MaxLandingsPerTree = 64;
    private const int MaxFreeSkipsPerAdvance = 32;
    private const int CardinalCount = 4;

    private static readonly int[] CardinalX = { 1, 0, -1, 0 };
    private static readonly int[] CardinalZ = { 0, 1, 0, -1 };

    // Lowest and highest leaf layer of a canopy tier, relative to the tier layer (from the generator's leaf balls).
    private static readonly int LeafBottomOffset = Math.Min(
        GiantRedwoodLocator.ArmLeafClusterRise - GiantRedwoodLocator.ArmLeafClusterRadius,
        GiantRedwoodLocator.CrownLeafClusterRise - GiantRedwoodLocator.CrownLeafClusterRadius);

    private static readonly int LeafTopOffset = Math.Max(
        GiantRedwoodLocator.ArmLeafClusterRise + GiantRedwoodLocator.ArmLeafClusterRadius,
        GiantRedwoodLocator.CrownLeafClusterRise + GiantRedwoodLocator.CrownLeafClusterRadius);

    private readonly GiantRedwoodSite[] _sites = new GiantRedwoodSite[MaxTrees];
    private readonly Func<int, int, int>? _surfaceElevation; // world Y of the first air above the terrain at (x, z)
    private readonly int[] _doorDir = new int[MaxTrees];
    private readonly bool[] _treeConnected = new bool[MaxTrees];
    private readonly bool[] _treeWasLoaded = new bool[MaxTrees];
    private readonly int[] _talanRelY = new int[MaxTrees * GiantRedwoodLocator.CanopyTierCount];
    private readonly int[] _talanFirstNode = new int[MaxTrees * GiantRedwoodLocator.CanopyTierCount];
    private readonly int[] _talanJob = new int[MaxTrees * GiantRedwoodLocator.CanopyTierCount];
    private readonly bool[] _bridged = new bool[MaxTrees * MaxTrees];

    private readonly ElvenVoxelOp[] _ops = new ElvenVoxelOp[MaxVoxelOps];
    private readonly ElvenGrowthJob[] _jobs = new ElvenGrowthJob[MaxJobs];
    private readonly ElvenNavNode[] _nodes = new ElvenNavNode[MaxNodes];
    private readonly ElvenNavEdge[] _edges = new ElvenNavEdge[MaxEdges];
    private readonly int[] _adjStart = new int[MaxNodes + 1];
    private readonly int[] _adjEdges = new int[MaxEdges * 2];

    private readonly int[] _bfsQueue = new int[MaxNodes];
    private readonly int[] _bfsStamp = new int[MaxNodes];
    private int _bfsSerial;

    private readonly ElvenVoxelChange[] _modified = new ElvenVoxelChange[ModifiedVoxelCapacity];
    private int _modifiedHead;
    private int _modifiedCount;

    // Plan scratch (constructor only).
    private readonly int[] _landingRelY = new int[MaxLandingsPerTree];
    private readonly int[] _landingTier = new int[MaxLandingsPerTree];
    private readonly int[] _landingNode = new int[MaxLandingsPerTree];
    private readonly int[] _treeQueue = new int[MaxTrees];

    // Stair cells of the heart tree, from the ground (index 0) to the talan.
    private readonly int[] _stairX = new int[MaxStairSteps];
    private readonly int[] _stairY = new int[MaxStairSteps];
    private readonly int[] _stairZ = new int[MaxStairSteps];
    private readonly float[] _stairCum = new float[MaxStairSteps + 1]; // path length from the ground to each cell, then to the talan node
    private int _stairTopNode = -1; // heart talan ring node next to the top stair cell
    private int _stairCount;

    private int _treeCount;
    private int _opCount;
    private int _jobCount;
    private int _nodeCount;
    private int _edgeCount;
    private int _verifyJob;
    private int _verifyOp;

    // Slider-derived plan parameters.
    private readonly int _talanWidth;
    private readonly int _headroom;
    private readonly int _floorInterval;
    private readonly float _bridgeSpanLimit;
    private readonly float _bridgeSagRatio;
    private readonly int _lanternsPerTalan;
    private readonly byte _lanternGlow;
    private readonly int _stairTread;
    private readonly int _stairClearance;

    public ulong WorldSeed { get; }
    public int TreeCount => _treeCount;

    /// <summary>The tallest tree of the grove. Its lowest talan and chamber are the foundation dwelling.</summary>
    public int HeartTreeIndex { get; private set; }

    public int JobCount => _jobCount;
    public int NodeCount => _nodeCount;
    public int EdgeCount => _edgeCount;
    public int VoxelOpCount => _opCount;
    public int JobsDone { get; private set; }
    public int BridgesTotal { get; private set; }
    public int BridgesDone { get; private set; }

    /// <summary>Voxels the settlement wrote or opened so far (foundation included).</summary>
    public int VoxelsGrown { get; private set; }

    /// <summary>Total count of world voxel changes since construction. Compare with an earlier value to detect change.</summary>
    public ulong ModificationCount { get; private set; }

    /// <summary>Changes that were dropped because the ring buffer was full before a drain.</summary>
    public int ModifiedVoxelsDropped { get; private set; }

    /// <summary>Count of jobs that completed since construction. Rises again when a damaged job is regrown.</summary>
    public int CompletionSerial { get; private set; }

    public bool IsFoundationGrown { get; private set; }

    /// <summary>True when a buffer capacity cut the plan short.</summary>
    public bool IsPlanTruncated { get; private set; }

    /// <summary>Ring node on the heart tree's lowest talan in front of the door. Elves gather here.</summary>
    public int HeartTalanNode { get; private set; } = -1;

    /// <summary>Chamber node of the foundation dwelling on the heart tree.</summary>
    public int HeartDwellingNode { get; private set; } = -1;

    public ReadOnlySpan<ElvenGrowthJob> Jobs => _jobs.AsSpan(0, _jobCount);
    public ReadOnlySpan<ElvenNavNode> Nodes => _nodes.AsSpan(0, _nodeCount);
    public ReadOnlySpan<ElvenNavEdge> Edges => _edges.AsSpan(0, _edgeCount);
    public ReadOnlySpan<ElvenVoxelOp> VoxelOps => _ops.AsSpan(0, _opCount);

    /// <summary>Whole voxels of free height the plan keeps above every floor (ceiling of the stature slider).</summary>
    public int HeadroomVoxels => _headroom;

    /// <summary>Count of stair cells of the heart tree (0 when the heart tree has no lowest talan).</summary>
    public int StairStepCount => _stairCount;

    /// <summary>Growth job of the stair, or -1.</summary>
    public int StairJob { get; private set; } = -1;

    /// <summary>Nav node on the forest floor at the stair foot, or -1. It opens when the stair is grown.</summary>
    public int StairGroundNode { get; private set; } = -1;

    /// <summary>Nav edge of the stair (ground node to the heart talan ring node at the stair top), or -1.</summary>
    public int StairEdge { get; private set; } = -1;

    /// <summary>Planned fill steps in the head room of the stair (0 in a good plan: the stair takes a free side).</summary>
    public int StairConflicts { get; private set; }

    /// <summary>Air cells the plan keeps above each stair cell: the headroom plus the rise of one step.</summary>
    public int StairClearanceVoxels => _stairClearance;

    /// <summary>World cell of stair step <paramref name="index"/>: 0 is the top terrain voxel of its column (the foot), the last is level with the talan floor.</summary>
    public (int X, int Y, int Z) GetStairStep(int index) => (_stairX[index], _stairY[index], _stairZ[index]);

    /// <param name="surfaceElevation">
    /// World Y of the first air above the terrain at (x, z), the same query that gives <see cref="GiantRedwoodSite.SurfaceY"/>.
    /// The stair foot stands on it. Null means flat ground at the tree base.
    /// </param>
    public ElvenCanopySettlement(ulong worldSeed, ReadOnlySpan<GiantRedwoodSite> grove, ContinuousParameterBank bank,
        Func<int, int, int>? surfaceElevation = null)
    {
        ArgumentNullException.ThrowIfNull(bank);
        _surfaceElevation = surfaceElevation;
        if (grove.Length == 0)
        {
            throw new ArgumentException("A settlement needs at least one giant redwood. Use GiantRedwoodLocator.FindNearestGrove to get the grove.", nameof(grove));
        }

        WorldSeed = worldSeed;
        _talanWidth = Math.Max(2, (int)MathF.Round(bank.GetSliderValue(SliderId.ElvenTalanWidth)));
        _headroom = Math.Max(1, (int)MathF.Ceiling(bank.GetSliderValue(SliderId.ElvenStature)));
        _floorInterval = Math.Max(_headroom + 2, (int)MathF.Round(bank.GetSliderValue(SliderId.ElvenDwellingSpacing)));
        _bridgeSpanLimit = bank.GetSliderValue(SliderId.ElvenBridgeSpanLimit);
        _bridgeSagRatio = bank.GetSliderValue(SliderId.ElvenBridgeSagRatio);
        _lanternsPerTalan = Math.Clamp((int)MathF.Round(bank.GetSliderValue(SliderId.ElvenLanternsPerTalan)), 0, RingNodeCount);
        _lanternGlow = (byte)Math.Clamp((int)MathF.Round(bank.GetSliderValue(SliderId.ElvenLanternGlow) * byte.MaxValue), 0, byte.MaxValue);
        _stairTread = Math.Max(1, (int)MathF.Round(bank.GetSliderValue(SliderId.ElvenStairTreadLength)));

        // A walker on a step must rise one step height with its head still clear.
        _stairClearance = _headroom + (int)MathF.Ceiling(AabbVoxelCollider.StepHeight);

        _treeCount = Math.Min(grove.Length, MaxTrees);
        IsPlanTruncated = grove.Length > MaxTrees;
        Array.Fill(_talanFirstNode, -1);
        Array.Fill(_talanJob, -1);
        Array.Fill(_talanRelY, -1);

        int heart = 0;
        for (int i = 0; i < _treeCount; i++)
        {
            _sites[i] = grove[i];
            if (grove[i].Height > grove[heart].Height)
            {
                heart = i;
            }

            ulong treeKey = ((ulong)(uint)grove[i].OriginX << 32) | (uint)grove[i].OriginZ;
            _doorDir[i] = (int)(ElvenGenome.Mix(worldSeed, treeKey) % CardinalCount);
            ComputeTalanLevels(i);
        }
        HeartTreeIndex = heart;

        BuildPlan();
        BuildAdjacency();
    }

    /// <summary>
    /// Finds the grove nearest to (<paramref name="fromX"/>, <paramref name="fromZ"/>) and plans a settlement in it.
    /// Returns null when no giant redwood lies within <paramref name="maxRadiusChunks"/>.
    /// </summary>
    public static ElvenCanopySettlement? CreateForNearestGrove(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        ContinuousParameterBank bank,
        int fromX,
        int fromZ,
        int maxRadiusChunks)
    {
        Span<GiantRedwoodSite> grove = stackalloc GiantRedwoodSite[MaxTrees];
        int count = GiantRedwoodLocator.FindNearestGrove(worldSeed, stratigraphy, fromX, fromZ, maxRadiusChunks, grove);
        return count == 0 ? null : BindMajorColonyErdtree(new ElvenCanopySettlement(worldSeed, grove[..count], bank, stratigraphy.GetSurfaceElevation), stratigraphy);
    }

    /// <summary>
    /// As <see cref="CreateForNearestGrove"/>, but among the groves that are equally near (see
    /// <see cref="GiantRedwoodLocator.FindLargestGroveAmongNearest"/>) the elves take the one with the most trees.
    /// </summary>
    public static ElvenCanopySettlement? CreateForLargestGroveAmongNearest(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        ContinuousParameterBank bank,
        int fromX,
        int fromZ,
        int maxRadiusChunks)
    {
        Span<GiantRedwoodSite> grove = stackalloc GiantRedwoodSite[MaxTrees];
        int count = GiantRedwoodLocator.FindLargestGroveAmongNearest(worldSeed, stratigraphy, fromX, fromZ, maxRadiusChunks, grove);
        return count == 0 ? null : BindMajorColonyErdtree(new ElvenCanopySettlement(worldSeed, grove[..count], bank, stratigraphy.GetSurfaceElevation), stratigraphy);
    }

    /// <summary>
    /// Reach (voxels) from any grove tree within which an Erdtree belongs to the grove: the Erdtree takes a grove
    /// candidate cell, so it sits at most a few candidate cells from its neighbour redwoods.
    /// </summary>
    public const int MajorColonyErdtreeReach = GiantRedwoodLocator.CandidateCellSpacingVoxels * 3;

    /// <summary>
    /// The rare Elden Ring-scale mega-tree this colony inhabits, when an <see cref="Structures.ErdtreeLandmarkLocator"/>
    /// site lies within <see cref="MajorColonyErdtreeReach"/> of a grove tree. Such a grove is a major Elven colony.
    /// </summary>
    public Structures.ErdtreeLandmarkDescriptor? MajorColonyErdtree { get; private set; }

    /// <summary>True when this settlement is a major colony that inhabits an Erdtree.</summary>
    public bool IsMajorColony => MajorColonyErdtree.HasValue;

    private static ElvenCanopySettlement BindMajorColonyErdtree(ElvenCanopySettlement settlement, GeologicalStratigraphyGenerator stratigraphy)
    {
        float best = float.MaxValue;
        for (int i = 0; i < settlement.TreeCount; i++)
        {
            GiantRedwoodSite s = settlement._sites[i];
            if (Structures.ErdtreeLandmarkLocator.TryFindNearestErdtree(settlement.WorldSeed, stratigraphy, s.OriginX, s.OriginZ, MajorColonyErdtreeReach, out Structures.ErdtreeLandmarkDescriptor d))
            {
                float dx = d.OriginX - s.OriginX;
                float dz = d.OriginZ - s.OriginZ;
                float dSq = (dx * dx) + (dz * dz);
                if (dSq < best)
                {
                    best = dSq;
                    settlement.MajorColonyErdtree = d;
                }
            }
        }

        return settlement;
    }

    public GiantRedwoodSite GetTree(int treeIndex) => _sites[treeIndex];

    /// <summary>True when the plan joins this tree to the heart tree (it is the heart tree or a bridge chain reaches it).</summary>
    public bool IsTreeConnected(int treeIndex) => _treeConnected[treeIndex];

    /// <summary>Unit step (dx, dz) from the trunk axis to the climbing lane and the doorways of this tree.</summary>
    public (int Dx, int Dz) GetDoorDirection(int treeIndex) => (CardinalX[_doorDir[treeIndex]], CardinalZ[_doorDir[treeIndex]]);

    /// <summary>World Y of the talan floor voxels of a canopy tier, or -1 when the tier carries no talan.</summary>
    public int GetTalanFloorY(int treeIndex, int tier)
    {
        int relY = _talanRelY[(treeIndex * GiantRedwoodLocator.CanopyTierCount) + tier];
        return relY < 0 ? -1 : _sites[treeIndex].SurfaceY + relY;
    }

    /// <summary>First of the eight ring nodes of a talan, or -1.</summary>
    public int GetTalanFirstNode(int treeIndex, int tier) => _talanFirstNode[(treeIndex * GiantRedwoodLocator.CanopyTierCount) + tier];

    // ---------------------------------------------------------------------------------------------------------
    // Plan construction (constructor only)
    // ---------------------------------------------------------------------------------------------------------

    private void ComputeTalanLevels(int tree)
    {
        int height = _sites[tree].Height;
        int previousTierRelY = -1;
        for (int tier = 0; tier < GiantRedwoodLocator.CanopyTierCount; tier++)
        {
            int tierRelY = GiantRedwoodLocator.GetCanopyTierRelY(tier, height);

            // The floor sits so that a standing elf's head stays below the lowest leaf layer of the tier.
            int relY = tierRelY + LeafBottomOffset - 1 - _headroom;
            bool clearOfLowerTier = previousTierRelY < 0 || relY > previousTierRelY + LeafTopOffset;
            bool aboveGround = relY > _headroom + 1;
            if (clearOfLowerTier && aboveGround)
            {
                _talanRelY[(tree * GiantRedwoodLocator.CanopyTierCount) + tier] = relY;
            }

            previousTierRelY = tierRelY;
        }
    }

    private void BuildPlan()
    {
        int heart = HeartTreeIndex;
        int queueHead = 0;
        int queueCount = 0;
        _treeQueue[queueCount++] = heart;
        _treeConnected[heart] = true;
        PlanTree(heart, entryAnchorNode: -1, isHeart: true);

        while (queueHead < queueCount)
        {
            int a = _treeQueue[queueHead++];
            for (int b = 0; b < _treeCount; b++)
            {
                if (b == a || _treeConnected[b] || !CanBridge(a, b))
                {
                    continue;
                }

                int endNode = PlanBridge(a, b);
                if (endNode < 0)
                {
                    continue;
                }

                _treeConnected[b] = true;
                PlanTree(b, entryAnchorNode: endNode, isHeart: false);
                ConnectBridgeEnd(endNode, b, a);
                _treeQueue[queueCount++] = b;
            }
        }

        // Extra bridges between connected trees that are in span but not yet joined.
        for (int a = 0; a < _treeCount; a++)
        {
            for (int b = a + 1; b < _treeCount; b++)
            {
                if (!_treeConnected[a] || !_treeConnected[b] || _bridged[(a * MaxTrees) + b] || !CanBridge(a, b))
                {
                    continue;
                }

                int endNode = PlanBridge(a, b);
                if (endNode >= 0)
                {
                    ConnectBridgeEnd(endNode, b, a);
                }
            }
        }

        PlanStair(heart);
    }

    private void PlanTree(int tree, int entryAnchorNode, bool isHeart)
    {
        const int baseTier = 0;
        int tierSlot = tree * GiantRedwoodLocator.CanopyTierCount;
        if (_talanRelY[tierSlot + baseTier] < 0)
        {
            return;
        }

        int landingCount = CollectLandingLevels(tree);
        int baseIndex = -1;
        for (int i = 0; i < landingCount; i++)
        {
            if (_landingTier[i] == baseTier)
            {
                baseIndex = i;
                break;
            }
        }

        // 1. Lowest talan, reached from the bridge (or grown as the foundation on the heart tree).
        PlanTalan(tree, baseTier, entryAnchorNode, isHeart, entryAnchorNode);
        int baseRing = _talanFirstNode[tierSlot + baseTier];
        if (baseRing < 0 || baseIndex < 0)
        {
            return;
        }

        int doorRingNode = baseRing + (_doorDir[tree] * 2);

        // 2. Its chamber and doorway, sung from the talan in front of the door.
        _landingNode[baseIndex] = PlanLanding(tree, _landingRelY[baseIndex], baseTier, anchorNode: isHeart ? -1 : doorRingNode,
            anchorRelY: _landingRelY[baseIndex], isFoundation: isHeart, isTop: baseIndex == landingCount - 1);
        if (_landingNode[baseIndex] < 0)
        {
            return;
        }

        AddEdge(_landingNode[baseIndex], doorRingNode, ElvenNavEdgeKind.Walk, tree, 0.0f);
        if (isHeart)
        {
            HeartTalanNode = doorRingNode;
            HeartDwellingNode = _landingNode[baseIndex];

            // The foundation is grown at once. If it is damaged later, elves regrow it from the talan by the door.
            _jobs[_talanJob[tierSlot + baseTier]].AnchorNode = doorRingNode;
            _jobs[_nodes[HeartDwellingNode].SupportJob].AnchorNode = doorRingNode;
        }

        // 3. Landings above, each sung from the landing below. Upper talans are sung from their landing.
        for (int i = baseIndex + 1; i < landingCount; i++)
        {
            int below = _landingNode[i - 1];
            if (below < 0)
            {
                break;
            }

            _landingNode[i] = PlanLanding(tree, _landingRelY[i], _landingTier[i], below, _landingRelY[i - 1], isFoundation: false, isTop: i == landingCount - 1);
            if (_landingNode[i] < 0)
            {
                break;
            }

            AddEdge(below, _landingNode[i], ElvenNavEdgeKind.Climb, tree, 0.0f);
            if (_landingTier[i] >= 0)
            {
                PlanTalan(tree, _landingTier[i], _landingNode[i], isFoundation: false, growFromNode: _landingNode[i]);
                int ring = _talanFirstNode[tierSlot + _landingTier[i]];
                if (ring >= 0)
                {
                    AddEdge(_landingNode[i], ring + (_doorDir[tree] * 2), ElvenNavEdgeKind.Walk, tree, 0.0f);
                }
            }
        }

        // 4. Landings below, each sung from the landing above.
        for (int i = baseIndex - 1; i >= 0; i--)
        {
            int above = _landingNode[i + 1];
            if (above < 0)
            {
                break;
            }

            _landingNode[i] = PlanLanding(tree, _landingRelY[i], _landingTier[i], above, _landingRelY[i + 1], isFoundation: false, isTop: false);
            if (_landingNode[i] < 0)
            {
                break;
            }

            AddEdge(above, _landingNode[i], ElvenNavEdgeKind.Climb, tree, 0.0f);
        }
    }

    /// <summary>Fills the landing scratch arrays with the floor levels of a tree, sorted from low to high.</summary>
    private int CollectLandingLevels(int tree)
    {
        int height = _sites[tree].Height;
        int tierSlot = tree * GiantRedwoodLocator.CanopyTierCount;
        int count = 0;
        int topTalanRelY = -1;

        for (int tier = 0; tier < GiantRedwoodLocator.CanopyTierCount; tier++)
        {
            int relY = _talanRelY[tierSlot + tier];
            if (relY >= 0 && count < MaxLandingsPerTree)
            {
                _landingRelY[count] = relY;
                _landingTier[count] = tier;
                count++;
                topTalanRelY = Math.Max(topTalanRelY, relY);
            }
        }

        int talanLevelCount = count;
        for (int relY = _floorInterval; relY < topTalanRelY && count < MaxLandingsPerTree; relY += _floorInterval)
        {
            if (GetChamberRadius(relY, height) == 0)
            {
                continue;
            }

            bool blocked = false;
            for (int i = 0; i < talanLevelCount && !blocked; i++)
            {
                // Two floors need a ceiling layer and full headroom between them.
                blocked = Math.Abs(relY - _landingRelY[i]) < _headroom + 2;
            }

            for (int tier = 0; tier < GiantRedwoodLocator.CanopyTierCount && !blocked; tier++)
            {
                // Keep chambers out of the leaf and branch layers of a canopy tier.
                int tierRelY = GiantRedwoodLocator.GetCanopyTierRelY(tier, height);
                blocked = relY <= tierRelY + LeafTopOffset && relY + _headroom + 1 >= tierRelY + LeafBottomOffset;
            }

            if (!blocked)
            {
                _landingRelY[count] = relY;
                _landingTier[count] = -1;
                count++;
            }
        }

        // Insertion sort by height.
        for (int i = 1; i < count; i++)
        {
            int relY = _landingRelY[i];
            int tier = _landingTier[i];
            int j = i - 1;
            while (j >= 0 && _landingRelY[j] > relY)
            {
                _landingRelY[j + 1] = _landingRelY[j];
                _landingTier[j + 1] = _landingTier[j];
                j--;
            }
            _landingRelY[j + 1] = relY;
            _landingTier[j + 1] = tier;
        }

        for (int i = 0; i < count; i++)
        {
            _landingNode[i] = -1;
        }

        return count;
    }

    /// <summary>
    /// Radius of the chamber that can be opened at a floor level: one voxel of trunk wall always stays.
    /// Returns 0 when the trunk is too thin for a chamber.
    /// </summary>
    private int GetChamberRadius(int relY, int height)
    {
        int minOuter = int.MaxValue;
        int maxInner = 0;
        for (int row = relY; row <= relY + _headroom + 1; row++)
        {
            minOuter = Math.Min(minOuter, GiantRedwoodLocator.GetTrunkOuterRadius(row, height));
            maxInner = Math.Max(maxInner, GiantRedwoodLocator.GetTrunkInnerRadius(row, height));
        }

        int chamber = minOuter - 1;
        return chamber > maxInner ? chamber : 0;
    }

    private int PlanLanding(int tree, int relY, int tier, int anchorNode, int anchorRelY, bool isFoundation, bool isTop)
    {
        if (_jobCount >= MaxJobs || _nodeCount >= MaxNodes)
        {
            IsPlanTruncated = true;
            return -1;
        }

        GiantRedwoodSite site = _sites[tree];
        int height = site.Height;
        int door = _doorDir[tree];
        int dirX = CardinalX[door];
        int dirZ = CardinalZ[door];
        int floorY = site.SurfaceY + relY;
        int chamberRadius = GetChamberRadius(relY, height);
        int innerRadius = GiantRedwoodLocator.GetTrunkInnerRadius(relY, height);

        int jobIndex = BeginJob(ElvenGrowthJobKind.Landing, tree, -1, tier, anchorNode, isFoundation);

        // a. Clear the climbing lane between the anchor landing and this landing (leaf and branch plugs at canopy tiers).
        int laneLow = Math.Min(relY, anchorRelY);
        int laneHigh = Math.Max(relY, anchorRelY) + _headroom;
        for (int row = laneLow; row <= laneHigh; row++)
        {
            if (isTop && row == relY)
            {
                continue; // The top landing closes the lane with a floor voxel.
            }

            AddOp(site.OriginX + dirX, site.SurfaceY + row, site.OriginZ + dirZ, MaterialId.None);
        }

        // b. Floor: fill the hollow cells beside the vine, except the lane (the top landing fills the lane too).
        for (int c = 0; c < CardinalCount; c++)
        {
            bool isLane = c == door;
            if ((chamberRadius > 0 && !isLane) || (isTop && isLane))
            {
                AddOp(site.OriginX + CardinalX[c], floorY, site.OriginZ + CardinalZ[c], MaterialId.WoodRedwood);
            }
        }

        // c. Chamber: open the heartwood around the hollow up to one voxel from the bark.
        if (chamberRadius > 0)
        {
            for (int row = 1; row <= _headroom; row++)
            {
                for (int dz = -chamberRadius; dz <= chamberRadius; dz++)
                {
                    for (int dx = -chamberRadius; dx <= chamberRadius; dx++)
                    {
                        int distSq = (dx * dx) + (dz * dz);
                        if (distSq <= chamberRadius * chamberRadius && distSq > innerRadius * innerRadius)
                        {
                            AddOp(site.OriginX + dx, floorY + row, site.OriginZ + dz, MaterialId.None);
                        }
                    }
                }
            }
        }

        // d. Doorway through the remaining wall to the talan.
        if (tier >= 0)
        {
            int maxOuter = 0;
            for (int row = 1; row <= _headroom; row++)
            {
                maxOuter = Math.Max(maxOuter, GiantRedwoodLocator.GetTrunkOuterRadius(relY + row, height));
            }

            int firstWall = (chamberRadius > 0 ? chamberRadius : innerRadius) + 1;
            for (int row = 1; row <= _headroom; row++)
            {
                for (int r = firstWall; r <= maxOuter; r++)
                {
                    AddOp(site.OriginX + (dirX * r), floorY + row, site.OriginZ + (dirZ * r), MaterialId.None);
                }
            }
        }

        EndJob(jobIndex);

        // In a chamber the elf stands at the chamber wall by the door. Without a chamber it stands in the lane.
        int standRadius = chamberRadius > 0 ? chamberRadius : 1;
        var position = new Vector3(
            site.OriginX + (dirX * standRadius) + 0.5f,
            floorY + 1,
            site.OriginZ + (dirZ * standRadius) + 0.5f);
        return AddNode(position, tree, tier, ElvenNavNodeKind.Landing, jobIndex, (byte)chamberRadius);
    }

    private void PlanTalan(int tree, int tier, int anchorNode, bool isFoundation, int growFromNode)
    {
        if (_jobCount >= MaxJobs || _nodeCount + RingNodeCount > MaxNodes)
        {
            IsPlanTruncated = true;
            return;
        }

        int slot = (tree * GiantRedwoodLocator.CanopyTierCount) + tier;
        GiantRedwoodSite site = _sites[tree];
        int relY = _talanRelY[slot];
        int floorY = site.SurfaceY + relY;
        int trunkRadius = GiantRedwoodLocator.GetTrunkOuterRadius(relY, site.Height);
        int rimRadius = trunkRadius + _talanWidth;

        int jobIndex = BeginJob(ElvenGrowthJobKind.Talan, tree, -1, tier, anchorNode, isFoundation);
        int firstOp = _opCount;
        for (int dz = -rimRadius; dz <= rimRadius; dz++)
        {
            for (int dx = -rimRadius; dx <= rimRadius; dx++)
            {
                int distSq = (dx * dx) + (dz * dz);
                if (distSq > trunkRadius * trunkRadius && distSq <= rimRadius * rimRadius)
                {
                    AddOp(site.OriginX + dx, floorY, site.OriginZ + dz, MaterialId.WoodRedwood);
                }
            }
        }

        // Grow outward from where the singers stand (the door for upper talans, the bridge end for the lowest).
        int door = _doorDir[tree];
        float fromX = site.OriginX + (CardinalX[door] * trunkRadius);
        float fromZ = site.OriginZ + (CardinalZ[door] * trunkRadius);
        if (growFromNode >= 0)
        {
            fromX = MathF.Floor(_nodes[growFromNode].Position.X);
            fromZ = MathF.Floor(_nodes[growFromNode].Position.Z);
        }
        SortOpsByDistance(firstOp, _opCount - firstOp, fromX, fromZ);

        // Lanterns hang under the rim, spread evenly around the eight ring directions.
        int diagonalRim = (int)MathF.Floor(rimRadius * MathF.Sqrt(0.5f));
        int lanternOffset = (int)(ElvenGenome.Mix(WorldSeed, (ulong)(uint)jobIndex) % RingNodeCount);
        for (int i = 0; i < _lanternsPerTalan; i++)
        {
            int k = (((i * RingNodeCount) / _lanternsPerTalan) + lanternOffset) % RingNodeCount;
            GetRingOffset(k, rimRadius, diagonalRim, out int lx, out int lz);
            AddOp(site.OriginX + lx, floorY - 1, site.OriginZ + lz, MaterialId.FloraBioluminescentFungus, _lanternGlow);
        }

        EndJob(jobIndex);
        _talanJob[slot] = jobIndex;

        // Eight ring nodes on the middle of the platform.
        int ringRadius = trunkRadius + ((_talanWidth + 1) / 2);
        int diagonal = (int)MathF.Round(ringRadius * MathF.Sqrt(0.5f));
        while (diagonal > 1 && 2 * diagonal * diagonal > rimRadius * rimRadius)
        {
            diagonal--;
        }
        while (2 * diagonal * diagonal <= trunkRadius * trunkRadius)
        {
            diagonal++;
        }

        int firstNode = _nodeCount;
        for (int k = 0; k < RingNodeCount; k++)
        {
            GetRingOffset(k, ringRadius, diagonal, out int nx, out int nz);
            AddNode(new Vector3(site.OriginX + nx + 0.5f, floorY + 1, site.OriginZ + nz + 0.5f), tree, tier, ElvenNavNodeKind.Talan, jobIndex, 0);
        }
        _talanFirstNode[slot] = firstNode;

        for (int k = 0; k < RingNodeCount; k++)
        {
            AddEdge(firstNode + k, firstNode + ((k + 1) % RingNodeCount), ElvenNavEdgeKind.Walk, tree, 0.0f);
        }
    }

    /// <summary>
    /// Plans the cells of a square spiral stair around a tree: one cell wide, in the first ring of air outside the rim
    /// of the lowest talan (so the stair never runs under the talan). The stair rises one voxel (the step height of a
    /// walker) every <c>ElvenStairTreadLength</c> cells, from the real terrain surface at the foot column to the talan floor
    /// level. The top cell is beside the rim on the side <paramref name="topSide"/> (0 to 3, the cardinal directions).
    /// </summary>
    private void PlanStairCells(int tree, int topSide)
    {
        const int baseTier = 0;
        int talanRelY = _talanRelY[(tree * GiantRedwoodLocator.CanopyTierCount) + baseTier];
        _stairCount = 0;
        if (talanRelY < 0)
        {
            return;
        }

        GiantRedwoodSite site = _sites[tree];
        int rim = GiantRedwoodLocator.GetTrunkOuterRadius(talanRelY, site.Height) + _talanWidth;
        int radius = Math.Max(GiantRedwoodLocator.GetTrunkOuterRadius(0, site.Height), rim) + 1;
        int perimeter = 8 * radius;

        // One turn must rise more than the clearance, so that the turn above does not touch the head room below.
        int tread = Math.Min(_stairTread, perimeter / (_stairClearance + 1));
        int floorY = site.SurfaceY + talanRelY;
        int top = (2 * radius * topSide) + radius - 1;

        // From the talan down, one voxel lower for each tread, until a cell reaches the real terrain of its column (rising
        // ground cuts the stair, falling ground makes it longer). That cell is the foot: it is the top terrain voxel.
        int count = 0;
        bool reachedGround = false;
        for (int k = 0; k < MaxStairSteps && !reachedGround; k++)
        {
            int p = (((top - k) % perimeter) + perimeter) % perimeter;
            GetSquareRingCell(p, radius, out int dx, out int dz);
            int x = site.OriginX + dx;
            int z = site.OriginZ + dz;
            int y = floorY - (k / tread);
            int groundTop = (_surfaceElevation?.Invoke(x, z) ?? site.SurfaceY) - 1;
            reachedGround = y <= groundTop;
            _stairX[count] = x;
            _stairY[count] = reachedGround ? groundTop : y;
            _stairZ[count] = z;
            count++;
        }

        IsPlanTruncated |= !reachedGround;
        Array.Reverse(_stairX, 0, count);
        Array.Reverse(_stairY, 0, count);
        Array.Reverse(_stairZ, 0, count);
        _stairCount = count;
    }

    /// <summary>
    /// Count of planned fill steps (bridge decks, talans, lanterns) that come within the clearance of a stair cell in the
    /// same column: above it they block the stair, below it the stair blocks their walkers.
    /// </summary>
    private int CountStairConflicts()
    {
        int conflicts = 0;
        for (int i = 0; i < _opCount; i++)
        {
            ref readonly ElvenVoxelOp op = ref _ops[i];
            if (op.IsCarve)
            {
                continue;
            }

            for (int s = 0; s < _stairCount; s++)
            {
                if (_stairX[s] == op.X && _stairZ[s] == op.Z && Math.Abs(op.Y - _stairY[s]) <= _stairClearance)
                {
                    conflicts++;
                }
            }
        }
        return conflicts;
    }

    /// <summary>
    /// Cell <paramref name="p"/> (0 to 8r - 1) of the square ring with Chebyshev radius <paramref name="r"/>.
    /// Cells p and p + 1 are always side by side (4-connected). Cell r - 1 is on the +X axis.
    /// </summary>
    private static void GetSquareRingCell(int p, int r, out int dx, out int dz)
    {
        int side = p / (2 * r);
        int o = p % (2 * r);
        switch (side)
        {
            case 0: dx = r; dz = -r + 1 + o; break;
            case 1: dx = r - 1 - o; dz = r; break;
            case 2: dx = -r; dz = r - 1 - o; break;
            default: dx = -r + 1 + o; dz = -r; break;
        }
    }

    /// <summary>
    /// The stair job: sung from the heart talan, from the top down. Each cell gets a living-wood step and open
    /// head room (carve steps open only living wood and leaves, for example a root buttress; never stone or soil).
    /// </summary>
    private void PlanStair(int tree)
    {
        if (HeartTalanNode < 0 || _jobCount >= MaxJobs)
        {
            return;
        }

        // Start on the side of the door. Turn to the next side while a bridge or a lantern stands in the head room.
        int bestSide = _doorDir[tree];
        int bestConflicts = int.MaxValue;
        for (int n = 0; n < CardinalCount && bestConflicts > 0; n++)
        {
            int side = (_doorDir[tree] + n) % CardinalCount;
            PlanStairCells(tree, side);
            int conflicts = CountStairConflicts();
            if (conflicts < bestConflicts)
            {
                bestConflicts = conflicts;
                bestSide = side;
            }
        }

        PlanStairCells(tree, bestSide);
        StairConflicts = bestConflicts;
        if (_stairCount == 0)
        {
            return;
        }

        if (bestConflicts > 0)
        {
            // Every side meets a deck, a talan or a lantern in the head room. The head-room carve would cut that wood,
            // and the two jobs would regrow and cut it for ever. No stair: the plan says so.
            _stairCount = 0;
            IsPlanTruncated = true;
            return;
        }

        const int baseTier = 0;
        int jobIndex = BeginJob(ElvenGrowthJobKind.Stair, tree, -1, baseTier, HeartTalanNode, isFoundation: false);
        // From the ground up: a half-grown stair is a short stair that a walker can climb, not steps that end in the air.
        for (int i = 0; i < _stairCount; i++)
        {
            AddOp(_stairX[i], _stairY[i], _stairZ[i], MaterialId.WoodRedwood);
            for (int h = 1; h <= _stairClearance; h++)
            {
                AddOp(_stairX[i], _stairY[i] + h, _stairZ[i], MaterialId.None);
            }
        }

        EndJob(jobIndex);
        StairJob = jobIndex;

        // Nav: the forest floor node stands on the lowest stair cell. The stair edge follows the cells.
        var foot = new Vector3(_stairX[0] + 0.5f, _stairY[0] + 1, _stairZ[0] + 0.5f);
        int ground = AddNode(foot, tree, -1, ElvenNavNodeKind.Ground, jobIndex, 0);
        // The top end is the heart talan ring node nearest to the top cell, so the last step stays on the talan floor.
        int ring = _talanFirstNode[tree * GiantRedwoodLocator.CanopyTierCount];
        var top = new Vector3(_stairX[_stairCount - 1] + 0.5f, _stairY[_stairCount - 1] + 1, _stairZ[_stairCount - 1] + 0.5f);
        _stairTopNode = HeartTalanNode;
        for (int k = 0; ring >= 0 && k < RingNodeCount; k++)
        {
            if (Vector3.DistanceSquared(_nodes[ring + k].Position, top) < Vector3.DistanceSquared(_nodes[_stairTopNode].Position, top))
            {
                _stairTopNode = ring + k;
            }
        }

        if (ground >= 0 && _edgeCount < MaxEdges)
        {
            StairGroundNode = ground;
            StairEdge = _edgeCount;
            AddEdge(ground, _stairTopNode, ElvenNavEdgeKind.Stair, tree, 0.0f);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector3 StairWalkPoint(int i) =>
        i < _stairCount
            ? new Vector3(_stairX[i] + 0.5f, _stairY[i] + 1, _stairZ[i] + 0.5f)
            : _nodes[_stairTopNode].Position;

    /// <summary>Fills the path lengths along the stair cells and returns the full length to the heart talan node.</summary>
    private float MeasureStairPath()
    {
        _stairCum[0] = 0.0f;
        for (int i = 1; i <= _stairCount; i++)
        {
            _stairCum[i] = _stairCum[i - 1] + Vector3.Distance(StairWalkPoint(i - 1), StairWalkPoint(i));
        }
        return _stairCum[_stairCount];
    }

    /// <summary>Stair cell under a walker that covered <paramref name="distanceFromGround"/> metres of the stair edge.</summary>
    public int GetStairCellAt(float distanceFromGround)
    {
        int i = 0;
        while (i < _stairCount - 1 && _stairCum[i + 1] <= distanceFromGround)
        {
            i++;
        }
        return i;
    }

    /// <summary>
    /// Steering for a walker that climbs the stair from step <paramref name="nextStep"/> (0 = ground): the unit
    /// horizontal direction (X = world X, Y = world Z) to the centre of that step. The step counts as reached when
    /// the walker is within <paramref name="arriveRadius"/> of its centre; then the next step is the target.
    /// Returns zero when the walker stands on the top step. The walker itself moves by real physics.
    /// </summary>
    public Vector2 SteerAlongStair(Vector3 feet, ref int nextStep, float arriveRadius)
    {
        while (nextStep < _stairCount)
        {
            float dx = _stairX[nextStep] + 0.5f - feet.X;
            float dz = _stairZ[nextStep] + 0.5f - feet.Z;
            float distance = MathF.Sqrt((dx * dx) + (dz * dz));
            if (distance > arriveRadius)
            {
                return new Vector2(dx / distance, dz / distance);
            }

            if (nextStep == _stairCount - 1)
            {
                return Vector2.Zero;
            }

            nextStep++;
        }

        return Vector2.Zero;
    }

    internal static void GetRingOffset(int k, int cardinalRadius, int diagonalOffset, out int dx, out int dz)
    {
        int a = (k / 2) % CardinalCount;
        if ((k & 1) == 0)
        {
            dx = CardinalX[a] * cardinalRadius;
            dz = CardinalZ[a] * cardinalRadius;
            return;
        }

        int b = (a + 1) % CardinalCount;
        dx = (CardinalX[a] + CardinalX[b]) * diagonalOffset;
        dz = (CardinalZ[a] + CardinalZ[b]) * diagonalOffset;
    }

    private bool GetBridgeGeometry(
        int a,
        int b,
        out int startX, out int startY, out int startZ,
        out int endX, out int endY, out int endZ,
        out float span,
        out float sagDepth)
    {
        startX = startY = startZ = endX = endY = endZ = 0;
        span = 0.0f;
        sagDepth = 0.0f;

        const int baseTier = 0;
        int relA = _talanRelY[(a * GiantRedwoodLocator.CanopyTierCount) + baseTier];
        int relB = _talanRelY[(b * GiantRedwoodLocator.CanopyTierCount) + baseTier];
        if (relA < 0 || relB < 0)
        {
            return false;
        }

        GiantRedwoodSite siteA = _sites[a];
        GiantRedwoodSite siteB = _sites[b];
        int rimA = GiantRedwoodLocator.GetTrunkOuterRadius(relA, siteA.Height) + _talanWidth;
        int rimB = GiantRedwoodLocator.GetTrunkOuterRadius(relB, siteB.Height) + _talanWidth;

        float dx = siteB.OriginX - siteA.OriginX;
        float dz = siteB.OriginZ - siteA.OriginZ;
        float distance = MathF.Sqrt((dx * dx) + (dz * dz));
        float gap = distance - rimA - rimB;
        if (gap <= 0.0f || gap > _bridgeSpanLimit)
        {
            return false;
        }

        float ux = dx / distance;
        float uz = dz / distance;

        // Both ends sit one voxel inside the rim so that they rest on talan voxels for every direction.
        startX = siteA.OriginX + (int)MathF.Round(ux * (rimA - 1));
        startZ = siteA.OriginZ + (int)MathF.Round(uz * (rimA - 1));
        startY = siteA.SurfaceY + relA;
        endX = siteB.OriginX - (int)MathF.Round(ux * (rimB - 1));
        endZ = siteB.OriginZ - (int)MathF.Round(uz * (rimB - 1));
        endY = siteB.SurfaceY + relB;

        float sx = endX - startX;
        float sz = endZ - startZ;
        span = MathF.Sqrt((sx * sx) + (sz * sz));
        sagDepth = _bridgeSagRatio * span;

        // A walker climbs at most one voxel for each voxel forward. The steepest point of the curve is at an end.
        float steepest = (Math.Abs(endY - startY) + (4.0f * sagDepth)) / span;
        return steepest <= 1.0f;
    }

    private bool CanBridge(int a, int b) =>
        GetBridgeGeometry(a, b, out _, out _, out _, out _, out _, out _, out _, out _);

    /// <summary>Plans the bridge from tree <paramref name="a"/> to tree <paramref name="b"/>. Returns the far end node.</summary>
    private int PlanBridge(int a, int b)
    {
        if (!GetBridgeGeometry(a, b, out int startX, out int startY, out int startZ, out int endX, out int endY, out int endZ, out float span, out float sagDepth))
        {
            return -1;
        }

        const int baseTier = 0;
        int ringA = _talanFirstNode[(a * GiantRedwoodLocator.CanopyTierCount) + baseTier];
        int talanJobA = _talanJob[(a * GiantRedwoodLocator.CanopyTierCount) + baseTier];
        if (ringA < 0 || talanJobA < 0)
        {
            return -1;
        }

        if (_jobCount >= MaxJobs || _nodeCount + 2 > MaxNodes)
        {
            IsPlanTruncated = true;
            return -1;
        }

        int startNode = AddNode(new Vector3(startX + 0.5f, startY + 1, startZ + 0.5f), a, baseTier, ElvenNavNodeKind.BridgeEnd, talanJobA, 0);
        AddEdge(ringA + GetRingIndexToward(a, b), startNode, ElvenNavEdgeKind.Walk, a, 0.0f);

        int jobIndex = BeginJob(ElvenGrowthJobKind.Bridge, a, b, baseTier, startNode, isFoundation: false);
        int firstOp = _opCount;

        // Pass 1: deck of living wood along the sagging curve. An exact grid walk (DDA) from the centre of the
        // start cell to the centre of the end cell visits every cell that the line crosses, so the deck is
        // 4-connected and a walker on the line always has a deck voxel under it.
        int stepsX = Math.Abs(endX - startX);
        int stepsZ = Math.Abs(endZ - startZ);
        int stepX = Math.Sign(endX - startX);
        int stepZ = Math.Sign(endZ - startZ);
        float tDeltaX = stepsX > 0 ? 1.0f / stepsX : float.PositiveInfinity;
        float tDeltaZ = stepsZ > 0 ? 1.0f / stepsZ : float.PositiveInfinity;
        float tMaxX = stepsX > 0 ? 0.5f / stepsX : float.PositiveInfinity;
        float tMaxZ = stepsZ > 0 ? 0.5f / stepsZ : float.PositiveInfinity;
        float tEnter = 0.0f;
        int cellX = startX;
        int cellZ = startZ;
        for (int guard = 0; guard <= stepsX + stepsZ; guard++)
        {
            float tExit = MathF.Min(1.0f, MathF.Min(tMaxX, tMaxZ));
            float t = (tEnter + tExit) * 0.5f;
            int y = (int)MathF.Round(startY + ((endY - startY) * t) - (sagDepth * 4.0f * t * (1.0f - t)));
            AddOp(cellX, y, cellZ, MaterialId.WoodRedwood);
            if (cellX == endX && cellZ == endZ)
            {
                break;
            }

            if (tMaxX < tMaxZ)
            {
                cellX += stepX;
                tEnter = tMaxX;
                tMaxX += tDeltaX;
            }
            else
            {
                cellZ += stepZ;
                tEnter = tMaxZ;
                tMaxZ += tDeltaZ;
            }
        }

        // Pass 2: vine edges on both sides of the deck, at deck level. Never above or below a deck voxel.
        int deckCount = _opCount - firstOp;
        float dirX = (endX - startX) / span;
        float dirZ = (endZ - startZ) / span;
        int sideX = (int)MathF.Round(-dirZ);
        int sideZ = (int)MathF.Round(dirX);
        for (int i = 0; i < deckCount; i++)
        {
            ElvenVoxelOp deck = _ops[firstOp + i];
            for (int side = -1; side <= 1; side += 2)
            {
                int vx = deck.X + (sideX * side);
                int vz = deck.Z + (sideZ * side);
                bool overDeck = false;
                for (int j = 0; j < deckCount; j++)
                {
                    if (_ops[firstOp + j].X == vx && _ops[firstOp + j].Z == vz)
                    {
                        overDeck = true;
                        break;
                    }
                }

                if (!overDeck)
                {
                    AddOp(vx, deck.Y, vz, MaterialId.FloraVine);
                }
            }
        }

        EndJob(jobIndex);
        BridgesTotal++;
        _bridged[(a * MaxTrees) + b] = true;
        _bridged[(b * MaxTrees) + a] = true;

        int endNode = AddNode(new Vector3(endX + 0.5f, endY + 1, endZ + 0.5f), b, baseTier, ElvenNavNodeKind.BridgeEnd, jobIndex, 0);
        AddEdge(startNode, endNode, ElvenNavEdgeKind.Bridge, a, sagDepth);
        return endNode;
    }

    private void ConnectBridgeEnd(int endNode, int tree, int fromTree)
    {
        const int baseTier = 0;
        int ring = _talanFirstNode[(tree * GiantRedwoodLocator.CanopyTierCount) + baseTier];
        if (ring >= 0 && endNode >= 0)
        {
            AddEdge(endNode, ring + GetRingIndexToward(tree, fromTree), ElvenNavEdgeKind.Walk, tree, 0.0f);
        }
    }

    /// <summary>Index 0..7 of the ring node of <paramref name="tree"/> that faces <paramref name="otherTree"/>.</summary>
    private int GetRingIndexToward(int tree, int otherTree)
    {
        float dx = _sites[otherTree].OriginX - _sites[tree].OriginX;
        float dz = _sites[otherTree].OriginZ - _sites[tree].OriginZ;
        int k = (int)MathF.Round(MathF.Atan2(dz, dx) / (MathF.PI / CardinalCount));
        return ((k % RingNodeCount) + RingNodeCount) % RingNodeCount;
    }

    private int BeginJob(ElvenGrowthJobKind kind, int treeA, int treeB, int tier, int anchorNode, bool isFoundation)
    {
        int index = _jobCount++;
        _jobs[index] = new ElvenGrowthJob
        {
            Kind = kind,
            TreeA = (short)treeA,
            TreeB = (short)treeB,
            Tier = (short)tier,
            OpStart = _opCount,
            OpCount = 0,
            OpCursor = 0,
            AnchorNode = anchorNode,
            Progress = 0.0f,
            IsFoundation = isFoundation,
            IsDone = false
        };
        return index;
    }

    private void EndJob(int jobIndex) => _jobs[jobIndex].OpCount = _opCount - _jobs[jobIndex].OpStart;

    private void AddOp(int x, int y, int z, MaterialId material, byte bioluminescence = 0)
    {
        if (_opCount >= MaxVoxelOps)
        {
            IsPlanTruncated = true;
            return;
        }

        _ops[_opCount++] = new ElvenVoxelOp(x, y, z, (ushort)material, bioluminescence);
    }

    private void SortOpsByDistance(int start, int count, float fromX, float fromZ)
    {
        for (int i = 1; i < count; i++)
        {
            ElvenVoxelOp item = _ops[start + i];
            float key = OpDistanceSq(in item, fromX, fromZ);
            int j = i - 1;
            while (j >= 0 && OpDistanceSq(in _ops[start + j], fromX, fromZ) > key)
            {
                _ops[start + j + 1] = _ops[start + j];
                j--;
            }
            _ops[start + j + 1] = item;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float OpDistanceSq(in ElvenVoxelOp op, float fromX, float fromZ)
    {
        float dx = op.X - fromX;
        float dz = op.Z - fromZ;
        return (dx * dx) + (dz * dz);
    }

    private int AddNode(Vector3 position, int tree, int tier, ElvenNavNodeKind kind, int supportJob, byte chamberRadius)
    {
        if (_nodeCount >= MaxNodes)
        {
            IsPlanTruncated = true;
            return -1;
        }

        int index = _nodeCount++;
        _nodes[index] = new ElvenNavNode
        {
            Position = position,
            Tree = (short)tree,
            Tier = (short)tier,
            Kind = kind,
            SupportJob = supportJob,
            ChamberRadius = chamberRadius,
            IsOpen = false
        };
        return index;
    }

    private void AddEdge(int nodeA, int nodeB, ElvenNavEdgeKind kind, int tree, float sagDepth)
    {
        if (nodeA < 0 || nodeB < 0)
        {
            return;
        }

        if (_edgeCount >= MaxEdges)
        {
            IsPlanTruncated = true;
            return;
        }

        Vector3 a = _nodes[nodeA].Position;
        Vector3 b = _nodes[nodeB].Position;
        float length;
        if (kind == ElvenNavEdgeKind.Stair)
        {
            length = MeasureStairPath();
        }
        else if (kind == ElvenNavEdgeKind.Climb)
        {
            GetLanePoint(tree, a.Y, out Vector3 laneA);
            GetLanePoint(tree, b.Y, out Vector3 laneB);
            length = Vector3.Distance(a, laneA) + MathF.Abs(b.Y - a.Y) + Vector3.Distance(laneB, b);
        }
        else
        {
            length = Vector3.Distance(a, b);
            if (kind == ElvenNavEdgeKind.Bridge && length > 0.0f)
            {
                // Arc length of a shallow parabola: L + 8 d^2 / (3 L).
                length += (8.0f * sagDepth * sagDepth) / (3.0f * length);
            }
        }

        _edges[_edgeCount++] = new ElvenNavEdge
        {
            NodeA = nodeA,
            NodeB = nodeB,
            Kind = kind,
            Tree = (short)tree,
            Length = MathF.Max(length, float.Epsilon),
            SagDepth = sagDepth,
            IsOpen = false
        };
    }

    private void GetLanePoint(int tree, float y, out Vector3 point)
    {
        GiantRedwoodSite site = _sites[tree];
        int door = _doorDir[tree];
        point = new Vector3(site.OriginX + CardinalX[door] + 0.5f, y, site.OriginZ + CardinalZ[door] + 0.5f);
    }

    private void BuildAdjacency()
    {
        Array.Clear(_adjStart);
        for (int e = 0; e < _edgeCount; e++)
        {
            _adjStart[_edges[e].NodeA + 1]++;
            _adjStart[_edges[e].NodeB + 1]++;
        }

        for (int n = 0; n < _nodeCount; n++)
        {
            _adjStart[n + 1] += _adjStart[n];
        }

        Span<int> fill = _nodeCount <= 0 ? Span<int>.Empty : new int[_nodeCount];
        for (int e = 0; e < _edgeCount; e++)
        {
            int a = _edges[e].NodeA;
            int b = _edges[e].NodeB;
            _adjEdges[_adjStart[a] + fill[a]++] = e;
            _adjEdges[_adjStart[b] + fill[b]++] = e;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // World coupling (tick time, zero allocation)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// True when the chunk that holds the trunk base of the tree is resident in the world and its terrain is generated
    /// (a stamp-only chunk, <see cref="VoxelChunk.IsAwaitingTerrain"/>, does not count).
    /// </summary>
    public bool IsTreeLoaded(VoxelWorld world, int treeIndex)
    {
        GiantRedwoodSite site = _sites[treeIndex];
        ChunkCoord coord = VoxelWorld.WorldToChunk(site.OriginX, site.SurfaceY + 1, site.OriginZ, out _, out _, out _);
        return world.TryGetChunk(coord, out VoxelChunk? chunk) && !chunk.IsAwaitingTerrain;
    }

    /// <summary>
    /// Grows the foundation dwelling (lowest talan, chamber and doorway of the heart tree) at once, so that the
    /// elves have a home at tick 0. Returns false while the heart tree is not loaded.
    /// </summary>
    public bool GrowFoundation(VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (IsFoundationGrown)
        {
            return true;
        }

        if (!IsTreeLoaded(world, HeartTreeIndex))
        {
            return false;
        }

        for (int j = 0; j < _jobCount; j++)
        {
            if (!_jobs[j].IsFoundation)
            {
                continue;
            }

            ref ElvenGrowthJob job = ref _jobs[j];
            for (; job.OpCursor < job.OpCount; job.OpCursor++)
            {
                ApplyOpIfNeeded(world, in _ops[job.OpStart + job.OpCursor]);
            }

            CompleteJob(j);
        }

        for (int t = 0; t < _treeCount; t++)
        {
            _treeWasLoaded[t] = IsTreeLoaded(world, t);
        }

        IsFoundationGrown = true;
        return true;
    }

    /// <summary>A job is available when it is not done, its anchor node is open, and its trees are loaded.</summary>
    public bool IsJobAvailable(int jobIndex, VoxelWorld world)
    {
        ref readonly ElvenGrowthJob job = ref _jobs[jobIndex];
        if (job.IsDone || job.AnchorNode < 0 || !_nodes[job.AnchorNode].IsOpen)
        {
            return false;
        }

        return IsTreeLoaded(world, job.TreeA) && (job.TreeB < 0 || IsTreeLoaded(world, job.TreeB));
    }

    /// <summary>
    /// Adds <paramref name="voxelUnits"/> of song work to a job and writes as many voxels as the work pays for.
    /// Writes only into air (or opens living wood for "carve" steps). Cells that already hold the wanted state
    /// cost nothing. Returns the count of voxels changed.
    /// </summary>
    public int AdvanceJob(int jobIndex, float voxelUnits, VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!IsJobAvailable(jobIndex, world))
        {
            return 0;
        }

        ref ElvenGrowthJob job = ref _jobs[jobIndex];
        job.Progress += MathF.Max(0.0f, voxelUnits);
        int written = 0;
        int skips = 0;
        while (job.OpCursor < job.OpCount)
        {
            ref readonly ElvenVoxelOp op = ref _ops[job.OpStart + job.OpCursor];
            if (IsOpSatisfied(world.GetVoxel(op.X, op.Y, op.Z), in op))
            {
                job.OpCursor++;
                if (++skips >= MaxFreeSkipsPerAdvance)
                {
                    break;
                }
                continue;
            }

            if (job.Progress < 1.0f)
            {
                break;
            }

            job.Progress -= 1.0f;
            ApplyOp(world, in op);
            job.OpCursor++;
            written++;
        }

        if (job.OpCursor >= job.OpCount)
        {
            CompleteJob(jobIndex);
        }

        return written;
    }

    /// <summary>
    /// Writes again every voxel that the settlement already grew and that is missing now. Call it after the world
    /// streamer reloads (regenerates) the chunks of the grove. The step runs by itself when a tree's base chunk
    /// comes back. Returns the count of voxels written.
    /// </summary>
    public int RestampGrownVoxels(VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        int written = 0;
        for (int t = 0; t < _treeCount; t++)
        {
            if (IsTreeLoaded(world, t))
            {
                written += RestampTree(world, t);
            }
        }
        return written;
    }

    private int RestampTree(VoxelWorld world, int tree)
    {
        int written = 0;
        for (int j = 0; j < _jobCount; j++)
        {
            ref readonly ElvenGrowthJob job = ref _jobs[j];
            if (job.TreeA != tree && job.TreeB != tree)
            {
                continue;
            }

            for (int i = 0; i < job.OpCursor; i++)
            {
                if (ApplyOpIfNeeded(world, in _ops[job.OpStart + i]))
                {
                    written++;
                }
            }
        }
        return written;
    }

    /// <summary>
    /// Housekeeping for one tick: restamps the voxels of a tree whose base chunk was reloaded, and checks
    /// <paramref name="verifyBudget"/> grown voxels against the world. A job with a missing voxel reopens, so the
    /// elves sing it whole again. Nodes and edges stay open once opened.
    /// </summary>
    public void MaintainGrownVoxels(VoxelWorld world, int verifyBudget)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!IsFoundationGrown)
        {
            return;
        }

        for (int t = 0; t < _treeCount; t++)
        {
            bool loaded = IsTreeLoaded(world, t);
            if (loaded && !_treeWasLoaded[t])
            {
                RestampTree(world, t);
            }
            _treeWasLoaded[t] = loaded;
        }

        for (int n = 0; n < verifyBudget && _jobCount > 0; n++)
        {
            if (_verifyJob >= _jobCount)
            {
                _verifyJob = 0;
                _verifyOp = 0;
            }

            ref ElvenGrowthJob job = ref _jobs[_verifyJob];
            if (!job.IsDone || _verifyOp >= job.OpCount)
            {
                _verifyJob++;
                _verifyOp = 0;
                continue;
            }

            ref readonly ElvenVoxelOp op = ref _ops[job.OpStart + _verifyOp];
            if (!op.IsCarve)
            {
                ChunkCoord coord = VoxelWorld.WorldToChunk(op.X, op.Y, op.Z, out int lx, out int ly, out int lz);
                if (world.TryGetChunk(coord, out VoxelChunk? chunk) && !chunk.IsAwaitingTerrain && chunk.GetVoxel(lx, ly, lz).IsAir)
                {
                    job.IsDone = false;
                    job.OpCursor = _verifyOp;
                    job.Progress = 0.0f;
                    JobsDone--;
                    if (job.Kind == ElvenGrowthJobKind.Bridge)
                    {
                        BridgesDone--;
                    }

                    _verifyJob++;
                    _verifyOp = 0;
                    continue;
                }
            }

            _verifyOp++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsOpSatisfied(in Voxel current, in ElvenVoxelOp op) =>
        op.IsCarve
            ? current.IsAir || !ElvenArborealComfort.IsLivingMaterial(current.Material)
            : !current.IsAir;

    private bool ApplyOpIfNeeded(VoxelWorld world, in ElvenVoxelOp op)
    {
        if (IsOpSatisfied(world.GetVoxel(op.X, op.Y, op.Z), in op))
        {
            return false;
        }

        ApplyOp(world, in op);
        return true;
    }

    private void ApplyOp(VoxelWorld world, in ElvenVoxelOp op)
    {
        bool changed;
        if (op.IsCarve)
        {
            changed = world.SetVoxel(op.X, op.Y, op.Z, Voxel.Air);
        }
        else if (op.Bioluminescence > 0 || op.Material == (ushort)MaterialId.FloraBioluminescentFungus)
        {
            changed = world.SetVoxel(op.X, op.Y, op.Z, Voxel.CreateSolid((MaterialId)op.Material, bioluminescence: op.Bioluminescence));
        }
        else
        {
            changed = world.PlaceVoxel(op.X, op.Y, op.Z, (MaterialId)op.Material);
        }

        if (changed)
        {
            VoxelsGrown++;
            RecordModification(op.X, op.Y, op.Z, op.Material);
        }
    }

    /// <summary>Notes a world voxel change for the presentation layer (remesh trigger).</summary>
    internal void RecordModification(int x, int y, int z, ushort material)
    {
        ModificationCount++;
        int slot = (_modifiedHead + _modifiedCount) % ModifiedVoxelCapacity;
        if (_modifiedCount == ModifiedVoxelCapacity)
        {
            _modifiedHead = (_modifiedHead + 1) % ModifiedVoxelCapacity;
            ModifiedVoxelsDropped++;
        }
        else
        {
            _modifiedCount++;
        }

        _modified[slot] = new ElvenVoxelChange(x, y, z, material);
    }

    /// <summary>
    /// Moves the queued voxel changes into <paramref name="dest"/>, oldest first, and returns the count.
    /// Changes that do not fit stay queued for the next call. Zero heap allocations.
    /// </summary>
    public int DrainModifiedVoxels(Span<ElvenVoxelChange> dest)
    {
        int n = Math.Min(_modifiedCount, dest.Length);
        for (int i = 0; i < n; i++)
        {
            dest[i] = _modified[(_modifiedHead + i) % ModifiedVoxelCapacity];
        }

        _modifiedHead = (_modifiedHead + n) % ModifiedVoxelCapacity;
        _modifiedCount -= n;
        return n;
    }

    /// <summary>Count of voxel changes that wait in the queue.</summary>
    public int PendingModifiedVoxels => _modifiedCount;

    private void CompleteJob(int jobIndex)
    {
        ref ElvenGrowthJob job = ref _jobs[jobIndex];
        if (job.IsDone)
        {
            return;
        }

        job.IsDone = true;
        job.Progress = 0.0f;
        JobsDone++;
        CompletionSerial++;
        if (job.Kind == ElvenGrowthJobKind.Bridge)
        {
            BridgesDone++;
        }

        for (int n = 0; n < _nodeCount; n++)
        {
            if (_nodes[n].SupportJob == jobIndex)
            {
                _nodes[n].IsOpen = true;
            }
        }

        for (int e = 0; e < _edgeCount; e++)
        {
            ref ElvenNavEdge edge = ref _edges[e];
            if (!edge.IsOpen && _nodes[edge.NodeA].IsOpen && _nodes[edge.NodeB].IsOpen)
            {
                edge.IsOpen = true;
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Navigation (tick time, zero allocation)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Returns the open edge to take from <paramref name="fromNode"/> on a shortest (fewest edges) open path to
    /// <paramref name="toNode"/>. Returns -1 when the nodes are equal or no open path exists.
    /// </summary>
    public int FindNextHop(int fromNode, int toNode)
    {
        if (fromNode == toNode || fromNode < 0 || toNode < 0 || !_nodes[fromNode].IsOpen || !_nodes[toNode].IsOpen)
        {
            return -1;
        }

        int serial = ++_bfsSerial;
        int head = 0;
        int tail = 0;
        _bfsQueue[tail++] = toNode;
        _bfsStamp[toNode] = serial;
        while (head < tail)
        {
            int node = _bfsQueue[head++];
            for (int i = _adjStart[node]; i < _adjStart[node + 1]; i++)
            {
                int edgeIndex = _adjEdges[i];
                ref readonly ElvenNavEdge edge = ref _edges[edgeIndex];
                if (!edge.IsOpen)
                {
                    continue;
                }

                int other = edge.NodeA == node ? edge.NodeB : edge.NodeA;
                if (_bfsStamp[other] == serial)
                {
                    continue;
                }

                _bfsStamp[other] = serial;
                if (other == fromNode)
                {
                    return edgeIndex;
                }

                _bfsQueue[tail++] = other;
            }
        }

        return -1;
    }

    /// <summary>The node at the other end of an edge.</summary>
    public int GetOtherNode(int edgeIndex, int node) =>
        _edges[edgeIndex].NodeA == node ? _edges[edgeIndex].NodeB : _edges[edgeIndex].NodeA;

    /// <summary>
    /// Feet position of a walker that left <paramref name="fromNode"/> along an edge and covered
    /// <paramref name="distance"/> metres. Bridges follow the same sagging curve as their deck voxels.
    /// Climb edges go from the landing to the climbing lane, up or down the lane beside the vine, and to the landing.
    /// </summary>
    public Vector3 EvaluateEdgePosition(int edgeIndex, int fromNode, float distance)
    {
        ref readonly ElvenNavEdge edge = ref _edges[edgeIndex];
        float s = Math.Clamp(distance, 0.0f, edge.Length);
        if (fromNode != edge.NodeA)
        {
            s = edge.Length - s;
        }

        Vector3 a = _nodes[edge.NodeA].Position;
        Vector3 b = _nodes[edge.NodeB].Position;
        float t = s / edge.Length;
        switch (edge.Kind)
        {
            case ElvenNavEdgeKind.Bridge:
            {
                Vector3 p = Vector3.Lerp(a, b, t);
                p.Y -= edge.SagDepth * 4.0f * t * (1.0f - t);
                return p;
            }

            case ElvenNavEdgeKind.Stair:
            {
                int i = GetStairCellAt(s);
                float segment = _stairCum[i + 1] - _stairCum[i];
                float f = segment > 0.0f ? Math.Clamp((s - _stairCum[i]) / segment, 0.0f, 1.0f) : 0.0f;
                return Vector3.Lerp(StairWalkPoint(i), StairWalkPoint(i + 1), f);
            }

            case ElvenNavEdgeKind.Climb:
            {
                GetLanePoint(edge.Tree, a.Y, out Vector3 laneA);
                GetLanePoint(edge.Tree, b.Y, out Vector3 laneB);
                float first = Vector3.Distance(a, laneA);
                float vertical = MathF.Abs(b.Y - a.Y);
                if (s < first)
                {
                    return Vector3.Lerp(a, laneA, s / first);
                }

                if (s < first + vertical)
                {
                    return Vector3.Lerp(laneA, laneB, (s - first) / vertical);
                }

                float last = Vector3.Distance(laneB, b);
                return last > 0.0f ? Vector3.Lerp(laneB, b, (s - first - vertical) / last) : b;
            }

            default:
                return Vector3.Lerp(a, b, t);
        }
    }

    /// <summary>
    /// Deterministic fingerprint of the content of the plan (trees, voxel steps, jobs, nodes, edges).
    /// Same seed and same sliders give the same value. The seed itself is not mixed in: two seeds give
    /// different values only because their plans differ.
    /// </summary>
    public ulong ComputePlanHash()
    {
        ulong hash = 0UL;
        for (int t = 0; t < _treeCount; t++)
        {
            hash = ElvenGenome.Mix(hash, (ulong)(uint)_sites[t].OriginX);
            hash = ElvenGenome.Mix(hash, (ulong)(uint)_sites[t].SurfaceY);
            hash = ElvenGenome.Mix(hash, (ulong)(uint)_sites[t].OriginZ);
            hash = ElvenGenome.Mix(hash, (ulong)(uint)_sites[t].Height);
        }

        for (int i = 0; i < _opCount; i++)
        {
            ref readonly ElvenVoxelOp op = ref _ops[i];
            hash = ElvenGenome.Mix(hash, ((ulong)(uint)op.X << 32) | (uint)op.Z);
            hash = ElvenGenome.Mix(hash, ((ulong)(uint)op.Y << 32) | ((ulong)op.Material << 8) | op.Bioluminescence);
        }

        for (int j = 0; j < _jobCount; j++)
        {
            ref readonly ElvenGrowthJob job = ref _jobs[j];
            hash = ElvenGenome.Mix(hash, ((ulong)(uint)job.OpStart << 32) | (uint)job.OpCount);
            hash = ElvenGenome.Mix(hash, ((ulong)(uint)job.AnchorNode << 32) | ((ulong)(byte)job.Kind << 8) | (job.IsFoundation ? 1UL : 0UL));
        }

        for (int n = 0; n < _nodeCount; n++)
        {
            ref readonly ElvenNavNode node = ref _nodes[n];
            hash = ElvenGenome.Mix(hash, BitConverter.SingleToUInt32Bits(node.Position.X));
            hash = ElvenGenome.Mix(hash, BitConverter.SingleToUInt32Bits(node.Position.Y));
            hash = ElvenGenome.Mix(hash, BitConverter.SingleToUInt32Bits(node.Position.Z));
            hash = ElvenGenome.Mix(hash, (ulong)(uint)node.SupportJob);
        }

        for (int e = 0; e < _edgeCount; e++)
        {
            ref readonly ElvenNavEdge edge = ref _edges[e];
            hash = ElvenGenome.Mix(hash, ((ulong)(uint)edge.NodeA << 32) | (uint)edge.NodeB);
            hash = ElvenGenome.Mix(hash, BitConverter.SingleToUInt32Bits(edge.Length));
        }

        return hash;
    }
}
