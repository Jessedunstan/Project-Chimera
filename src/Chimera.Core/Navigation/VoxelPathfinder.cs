using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Navigation;

/// <summary>
/// Result returned by <see cref="VoxelPathfinder"/>.
/// Provides zero-allocation access to waypoints via <see cref="Waypoints"/>.
/// </summary>
public readonly struct PathResult
{
    private readonly Vector3[]? _waypoints;

    /// <summary>
    /// Gets whether a valid path to the target was found.
    /// </summary>
    public bool Success { get; }

    /// <summary>
    /// Gets the number of waypoints along the calculated path.
    /// </summary>
    public int WaypointCount { get; }

    /// <summary>
    /// Gets the slice of waypoints from start to target.
    /// </summary>
    public ReadOnlySpan<Vector3> Waypoints =>
        _waypoints != null && WaypointCount > 0
            ? _waypoints.AsSpan(0, WaypointCount)
            : ReadOnlySpan<Vector3>.Empty;

    /// <summary>
    /// Gets the waypoint at the specified index.
    /// </summary>
    public Vector3 this[int index]
    {
        get
        {
            if ((uint)index >= (uint)WaypointCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return _waypoints![index];
        }
    }

    public PathResult(bool success, Vector3[]? waypoints, int waypointCount)
    {
        Success = success;
        _waypoints = waypoints;
        WaypointCount = waypointCount;
    }

    /// <summary>
    /// Represents a failed pathfinding query.
    /// </summary>
    public static PathResult Failure => new(false, null, 0);

    /// <summary>
    /// Copies the waypoints into a newly allocated array. Useful for persistent storage or tests.
    /// </summary>
    public Vector3[] ToArray() => Waypoints.ToArray();
}

/// <summary>
/// Fast 3D voxel grid pathfinder operating over <see cref="IVoxelVolume"/>.
/// <para>
/// Implements A* search with Euclidean heuristic, pre-allocated open/closed sets,
/// and discrete step-up / step-down locomotion transitions with zero steady-state heap allocations.
/// </para>
/// </summary>
public sealed class VoxelPathfinder
{
    public const int DefaultMaxNodes = 1024;
    public const int DefaultMaxSteps = 1024;

    private static readonly (int dx, int dz)[] CardinalOffsets =
    [
        (1, 0),   // +X
        (-1, 0),  // -X
        (0, 1),   // +Z
        (0, -1)   // -Z
    ];

    private struct SearchNode
    {
        public int X;
        public int Y;
        public int Z;
        public float GCost;
        public float HCost;
        public float FCost;
        public int ParentIndex;
        public int HeapIndex;
        public bool IsClosed;
    }

    private readonly int _maxNodes;
    private readonly int _hashTableMask;
    private readonly int[] _hashTable;
    private readonly SearchNode[] _nodes;
    private readonly int[] _heap;
    private readonly Vector3[] _waypointBuffer;

    private int _nodeCount;
    private int _heapSize;

    /// <summary>
    /// Initializes a new instance of <see cref="VoxelPathfinder"/> with pre-allocated node buffers.
    /// </summary>
    /// <param name="maxNodes">Maximum search nodes tracked during A* exploration (default 1024).</param>
    public VoxelPathfinder(int maxNodes = DefaultMaxNodes)
    {
        if (maxNodes < 16)
        {
            throw new ArgumentOutOfRangeException(nameof(maxNodes), "Max nodes must be at least 16.");
        }

        _maxNodes = maxNodes;
        int hashCapacity = NextPowerOfTwo(maxNodes * 2);
        _hashTableMask = hashCapacity - 1;
        _hashTable = new int[hashCapacity];
        _nodes = new SearchNode[maxNodes];
        _heap = new int[maxNodes];
        _waypointBuffer = new Vector3[maxNodes];
    }

    /// <summary>
    /// Checks whether voxel coordinate (x, y, z) is a valid stand or buoyant swim position:
    /// Solid or fluid footing at (x, y, z) and non-solid headroom at (x, y+1, z) and (x, y+2, z).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsValidStandPosition(IVoxelVolume volume, int x, int y, int z)
    {
        ArgumentNullException.ThrowIfNull(volume);
        var foot = volume.GetVoxel(x, y, z);
        var body = volume.GetVoxel(x, y + 1, z);
        var head = volume.GetVoxel(x, y + 2, z);

        // Solid ground or buoyant fluid support with non-solid headroom
        return (foot.IsSolid || foot.IsFluid) &&
               !body.IsSolid &&
               !head.IsSolid;
    }

    /// <summary>
    /// Checks whether the floor-rounded coordinate of <paramref name="position"/> is a valid stand position.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsValidStandPosition(IVoxelVolume volume, Vector3 position)
    {
        return IsValidStandPosition(
            volume,
            (int)MathF.Floor(position.X),
            (int)MathF.Floor(position.Y),
            (int)MathF.Floor(position.Z));
    }

    /// <summary>
    /// Finds a 3D path from <paramref name="start"/> to <paramref name="target"/> over <paramref name="volume"/>.
    /// Coordinates are interpreted as foot block integer coordinates.
    /// </summary>
    /// <remarks>
    /// The returned <see cref="PathResult.Waypoints"/> span is backed by an internal pre-allocated buffer
    /// owned by this <see cref="VoxelPathfinder"/> instance. To preserve waypoints across subsequent path queries,
    /// copy them or call <see cref="PathResult.ToArray"/>.
    /// </remarks>
    public PathResult FindPath(IVoxelVolume volume, Vector3 start, Vector3 target, int maxSteps = DefaultMaxSteps)
    {
        return FindPath(
            volume,
            (int)MathF.Floor(start.X),
            (int)MathF.Floor(start.Y),
            (int)MathF.Floor(start.Z),
            (int)MathF.Floor(target.X),
            (int)MathF.Floor(target.Y),
            (int)MathF.Floor(target.Z),
            maxSteps);
    }

    /// <summary>
    /// Finds a 3D path with subjective tile cost weighting informed by pawn associative memory.
    /// Aversive memories (pain/exhaustion in deep mud) increase path costs; positive memories lower costs.
    /// </summary>
    public PathResult FindPath(
        IVoxelVolume volume,
        Vector3 start,
        Vector3 target,
        in Chimera.Core.Micro.Mental.DwarfAssociativeMemory memory,
        int maxSteps = DefaultMaxSteps)
    {
        return FindPath(
            volume,
            (int)MathF.Floor(start.X),
            (int)MathF.Floor(start.Y),
            (int)MathF.Floor(start.Z),
            (int)MathF.Floor(target.X),
            (int)MathF.Floor(target.Y),
            (int)MathF.Floor(target.Z),
            memory,
            maxSteps);
    }

    /// <summary>
    /// Finds a 3D path from foot block coordinate (startX, startY, startZ) to (targetX, targetY, targetZ).
    /// </summary>
    public PathResult FindPath(
        IVoxelVolume volume,
        int startX, int startY, int startZ,
        int targetX, int targetY, int targetZ,
        int maxSteps = DefaultMaxSteps)
    {
        var neutralMemory = Chimera.Core.Micro.Mental.DwarfAssociativeMemory.CreateNeutral();
        return FindPath(volume, startX, startY, startZ, targetX, targetY, targetZ, neutralMemory, maxSteps);
    }

    /// <summary>
    /// Finds a 3D path from foot block coordinate (startX, startY, startZ) to (targetX, targetY, targetZ),
    /// dynamically weighting step costs through learned somatic associations.
    /// </summary>
    public PathResult FindPath(
        IVoxelVolume volume,
        int startX, int startY, int startZ,
        int targetX, int targetY, int targetZ,
        in Chimera.Core.Micro.Mental.DwarfAssociativeMemory memory,
        int maxSteps = DefaultMaxSteps)
    {
        ArgumentNullException.ThrowIfNull(volume);

        if (maxSteps <= 0)
        {
            return PathResult.Failure;
        }

        // Validate start clearance
        if (!IsValidStandPosition(volume, startX, startY, startZ))
        {
            return PathResult.Failure;
        }

        // Validate target clearance
        if (!IsValidStandPosition(volume, targetX, targetY, targetZ))
        {
            return PathResult.Failure;
        }

        // Trivial case: already at target
        if (startX == targetX && startY == targetY && startZ == targetZ)
        {
            _waypointBuffer[0] = new Vector3(startX, startY, startZ);
            return new PathResult(true, _waypointBuffer, 1);
        }

        // Reset scratch state without managed heap allocations
        _nodeCount = 0;
        _heapSize = 0;
        Array.Fill(_hashTable, -1);

        // Seed start node
        int startIdx = GetOrAddNode(startX, startY, startZ, out _);
        _nodes[startIdx].GCost = 0f;
        float startH = ComputeHeuristic(startX, startY, startZ, targetX, targetY, targetZ);
        _nodes[startIdx].HCost = startH;
        _nodes[startIdx].FCost = startH;
        _nodes[startIdx].ParentIndex = -1;
        HeapPush(startIdx);

        int stepBudget = Math.Min(maxSteps, _maxNodes);
        int steps = 0;

        while (_heapSize > 0 && steps < stepBudget)
        {
            steps++;
            int currentIdx = HeapPopMin();
            _nodes[currentIdx].IsClosed = true;

            int cx = _nodes[currentIdx].X;
            int cy = _nodes[currentIdx].Y;
            int cz = _nodes[currentIdx].Z;

            if (cx == targetX && cy == targetY && cz == targetZ)
            {
                return BuildPath(currentIdx);
            }

            float currentG = _nodes[currentIdx].GCost;

            for (int d = 0; d < 4; d++)
            {
                (int dx, int dz) = CardinalOffsets[d];
                if (!TryGetTransition(volume, cx, cy, cz, dx, dz, out int nx, out int ny, out int nz))
                {
                    continue;
                }

                int neighborIdx = GetOrAddNode(nx, ny, nz, out bool isNew);
                if (neighborIdx == -1)
                {
                    // Node pool capacity exhausted; skip further expansion of this branch
                    continue;
                }

                if (_nodes[neighborIdx].IsClosed)
                {
                    continue;
                }

                float stepCost = ComputeStepCost(volume, cx, cy, cz, nx, ny, nz, in memory);
                float tentativeG = currentG + stepCost;

                if (isNew || tentativeG < _nodes[neighborIdx].GCost)
                {
                    _nodes[neighborIdx].ParentIndex = currentIdx;
                    _nodes[neighborIdx].GCost = tentativeG;
                    float h = ComputeHeuristic(nx, ny, nz, targetX, targetY, targetZ);
                    _nodes[neighborIdx].HCost = h;
                    _nodes[neighborIdx].FCost = tentativeG + h;

                    if (isNew)
                    {
                        HeapPush(neighborIdx);
                    }
                    else
                    {
                        HeapUpdate(neighborIdx);
                    }
                }
            }
        }

        return PathResult.Failure;
    }

    /// <summary>
    /// Evaluates movement transitions from (x, y, z) along cardinal offset (dx, dz):
    /// 1. 1-block step up: destination foot at (x', y+1, z'), non-solid clearance at (x', y+2, z'), (x', y+3, z'), and (x, y+3, z).
    /// 2. Horizontal walk or buoyant swim: destination foot at (x', y, z'), non-solid clearance at (x', y+1, z'), (x', y+2, z').
    /// 3. Step down 1 to 3 blocks: stepping off edge onto solid floor or fluid surface at (x', y-1..3, z').
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryGetTransition(
        IVoxelVolume world,
        int x, int y, int z,
        int dx, int dz,
        out int destX, out int destY, out int destZ)
    {
        destX = x + dx;
        destZ = z + dz;
        destY = y;

        // 1. Check 1-block step up:
        // Destination foot is at (x', y+1, z') [Solid or Fluid], with non-solid clearance at (x', y+2, z'), (x', y+3, z'),
        // and physical ceiling clearance above current position at (x, y+3, z) during ascent.
        var stepUpFoot = world.GetVoxel(destX, y + 1, destZ);
        if (stepUpFoot.IsSolid || stepUpFoot.IsFluid)
        {
            if (!world.GetVoxel(destX, y + 2, destZ).IsSolid &&
                !world.GetVoxel(destX, y + 3, destZ).IsSolid &&
                !world.GetVoxel(x, y + 3, z).IsSolid)
            {
                destY = y + 1;
                return true;
            }

            if (stepUpFoot.IsSolid)
            {
                return false;
            }
        }

        // 2. Check horizontal walk or buoyant swim:
        // Destination foot is at (x', y, z') [Solid or Fluid], with non-solid clearance at (x', y+1, z') and (x', y+2, z').
        var horizFoot = world.GetVoxel(destX, y, destZ);
        if (horizFoot.IsSolid || horizFoot.IsFluid)
        {
            if (!world.GetVoxel(destX, y + 1, destZ).IsSolid &&
                !world.GetVoxel(destX, y + 2, destZ).IsSolid)
            {
                destY = y;
                return true;
            }

            return false;
        }

        // 3. Check step down 1 to 3 blocks:
        // Stepping off edge onto solid floor or fluid surface at (x', y-1, z'), (x', y-2, z'), or (x', y-3, z').
        // Stepping off the edge requires (x', y, z'), (x', y+1, z'), and (x', y+2, z') to be non-solid.
        if (!world.GetVoxel(destX, y, destZ).IsSolid &&
            !world.GetVoxel(destX, y + 1, destZ).IsSolid &&
            !world.GetVoxel(destX, y + 2, destZ).IsSolid)
        {
            // Drop 1 block: solid floor or fluid at (x', y-1, z')
            var drop1 = world.GetVoxel(destX, y - 1, destZ);
            if (drop1.IsSolid || drop1.IsFluid)
            {
                destY = y - 1;
                return true;
            }

            // Drop 2 blocks: non-solid at (x', y-1, z'), solid floor or fluid at (x', y-2, z').
            var drop2 = world.GetVoxel(destX, y - 2, destZ);
            if (!world.GetVoxel(destX, y - 1, destZ).IsSolid &&
                (drop2.IsSolid || drop2.IsFluid))
            {
                destY = y - 2;
                return true;
            }

            // Drop 3 blocks: non-solid at (x', y-1, z') and (x', y-2, z'), solid floor or fluid at (x', y-3, z').
            var drop3 = world.GetVoxel(destX, y - 3, destZ);
            if (!world.GetVoxel(destX, y - 1, destZ).IsSolid &&
                !world.GetVoxel(destX, y - 2, destZ).IsSolid &&
                (drop3.IsSolid || drop3.IsFluid))
            {
                destY = y - 3;
                return true;
            }
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeHeuristic(int x, int y, int z, int tx, int ty, int tz)
    {
        float dx = tx - x;
        float dy = ty - y;
        float dz = tz - z;
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeStepCost(
        IVoxelVolume world,
        int x, int y, int z,
        int nx, int ny, int nz,
        in Chimera.Core.Micro.Mental.DwarfAssociativeMemory memory = default)
    {
        float dx = nx - x;
        float dy = ny - y;
        float dz = nz - z;
        float cost = MathF.Sqrt(dx * dx + dy * dy + dz * dz);

        // Ground substrate and fluid drag cost scaling (Law V & Law IX)
        // In VoxelPathfinder, (nx, ny, nz) is the solid/fluid foot block supporting the pawn.
        var footVoxel = world.GetVoxel(nx, ny, nz);
        var subVoxel = world.GetVoxel(nx, ny - 1, nz);

        float moistureCost = Math.Max(footVoxel.Sliders.MoistureSlider, subVoxel.Sliders.MoistureSlider) * 2.0f;
        float siltCost = Math.Max(footVoxel.Sliders.MudSiltLevel, subVoxel.Sliders.MudSiltLevel) * 3.5f;
        float fluidCost = footVoxel.FluidSlider * 4.0f;

        float terrainMultiplier = 1.0f + moistureCost + siltCost + fluidCost;

        if (footVoxel.IsFluid && footVoxel.Material == MaterialId.LiquidMagma)
        {
            terrainMultiplier += 50.0f;
        }

        // Apply learned associative memory bias (e.g. aversion to mud, love of gold)
        if (memory.AssociationCount > 0)
        {
            terrainMultiplier *= memory.GetPerceivedTileCostModifier((uint)footVoxel.Material);
        }

        return cost * terrainMultiplier;
    }

    private PathResult BuildPath(int targetNodeIdx)
    {
        int count = 0;
        int curr = targetNodeIdx;
        while (curr != -1)
        {
            count++;
            curr = _nodes[curr].ParentIndex;
        }

        if (count > _waypointBuffer.Length)
        {
            return PathResult.Failure;
        }

        curr = targetNodeIdx;
        for (int i = count - 1; i >= 0; i--)
        {
            _waypointBuffer[i] = new Vector3(_nodes[curr].X, _nodes[curr].Y, _nodes[curr].Z);
            curr = _nodes[curr].ParentIndex;
        }

        return new PathResult(true, _waypointBuffer, count);
    }

    private int GetOrAddNode(int x, int y, int z, out bool isNew)
    {
        int slot = HashCoords(x, y, z, _hashTableMask);
        while (true)
        {
            int nodeIdx = _hashTable[slot];
            if (nodeIdx == -1)
            {
                if (_nodeCount >= _maxNodes)
                {
                    isNew = false;
                    return -1;
                }

                int newIdx = _nodeCount++;
                _nodes[newIdx] = new SearchNode
                {
                    X = x,
                    Y = y,
                    Z = z,
                    GCost = float.PositiveInfinity,
                    HCost = 0f,
                    FCost = float.PositiveInfinity,
                    ParentIndex = -1,
                    HeapIndex = -1,
                    IsClosed = false
                };
                _hashTable[slot] = newIdx;
                isNew = true;
                return newIdx;
            }

            if (_nodes[nodeIdx].X == x && _nodes[nodeIdx].Y == y && _nodes[nodeIdx].Z == z)
            {
                isNew = false;
                return nodeIdx;
            }

            slot = (slot + 1) & _hashTableMask;
        }
    }

    private void HeapPush(int nodeIdx)
    {
        int i = _heapSize++;
        _heap[i] = nodeIdx;
        _nodes[nodeIdx].HeapIndex = i;
        HeapSiftUp(i);
    }

    private int HeapPopMin()
    {
        int minNode = _heap[0];
        _heapSize--;
        if (_heapSize > 0)
        {
            int lastNode = _heap[_heapSize];
            _heap[0] = lastNode;
            _nodes[lastNode].HeapIndex = 0;
            HeapSiftDown(0);
        }

        _nodes[minNode].HeapIndex = -1;
        return minNode;
    }

    private void HeapUpdate(int nodeIdx)
    {
        int i = _nodes[nodeIdx].HeapIndex;
        if (i >= 0)
        {
            HeapSiftUp(i);
        }
    }

    private void HeapSiftUp(int index)
    {
        int nodeIdx = _heap[index];
        while (index > 0)
        {
            int parent = (index - 1) >> 1;
            int parentNode = _heap[parent];
            if (CompareNodes(nodeIdx, parentNode) >= 0)
            {
                break;
            }

            _heap[index] = parentNode;
            _nodes[parentNode].HeapIndex = index;
            index = parent;
        }

        _heap[index] = nodeIdx;
        _nodes[nodeIdx].HeapIndex = index;
    }

    private void HeapSiftDown(int index)
    {
        int nodeIdx = _heap[index];
        int half = _heapSize >> 1;
        while (index < half)
        {
            int left = (index << 1) + 1;
            int right = left + 1;
            int bestChild = left;

            if (right < _heapSize && CompareNodes(_heap[right], _heap[left]) < 0)
            {
                bestChild = right;
            }

            if (CompareNodes(nodeIdx, _heap[bestChild]) <= 0)
            {
                break;
            }

            _heap[index] = _heap[bestChild];
            _nodes[_heap[bestChild]].HeapIndex = index;
            index = bestChild;
        }

        _heap[index] = nodeIdx;
        _nodes[nodeIdx].HeapIndex = index;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int CompareNodes(int a, int b)
    {
        float fa = _nodes[a].FCost;
        float fb = _nodes[b].FCost;
        if (fa < fb) return -1;
        if (fa > fb) return 1;

        // Deterministic tie-break 1: prefer lower H (closer to goal)
        float ha = _nodes[a].HCost;
        float hb = _nodes[b].HCost;
        if (ha < hb) return -1;
        if (ha > hb) return 1;

        // Deterministic tie-break 2: FIFO order by index
        return a.CompareTo(b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int HashCoords(int x, int y, int z, int mask)
    {
        unchecked
        {
            uint h = 2166136261u;
            h = (h ^ (uint)x) * 16777619u;
            h = (h ^ (uint)y) * 16777619u;
            h = (h ^ (uint)z) * 16777619u;
            return (int)(h & (uint)mask);
        }
    }

    private static int NextPowerOfTwo(int value)
    {
        int power = 1;
        while (power < value)
        {
            power <<= 1;
        }

        return power;
    }
}
