using System;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Possession;

/// <summary>
/// A breadth-first search over the voxel cells that a creature body can stand in. A cell is open when the body's box,
/// centred on the cell (its footprint and height in whole cells), has no solid voxel and a cell below the footprint is
/// solid ground or water (the body swims on it). A wide body (the Red Lizard) needs a wider way than a small one.
/// One move goes to a side neighbour: up by a step-up (to the floor) or a jump (over the voxel top), or down any height
/// (no fall damage for creatures). The rise is measured from floor height to floor height: a voxel top, or the smooth
/// natural surface that the collider glides on (the feet stand inside the top voxel there, so a block beside the
/// smooth ground is higher than one cell). The <see cref="Chimera.Core.Navigation.VoxelPathfinder"/> needs two free cells (the
/// Hero), so it finds no path for a lizard under a low cave roof; this search uses the creature's own size.
/// The search stops at the first cell that is in reach of a target (the nearest by path) or after the node budget.
/// All buffers are made in the constructor: <see cref="Search"/> allocates nothing. One owner thread.
/// </summary>
public sealed class SmallBodyPathSearch
{
    /// <summary>Buffer capacity: the waypoints kept from the start of a path.</summary>
    public const int MaxPathCells = 256;

    /// <summary>The most cells that the start cell is lifted out of the ground (the feet sink under the smooth surface).</summary>
    private const int MaxStartLiftCells = 3;

    /// <summary>Buffer capacity: the route edges that the body failed to do (the oldest is replaced).</summary>
    public const int MaxFailedEdges = 128;

    private static readonly (int X, int Z)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    private readonly int _radius;
    private readonly int _height;
    private readonly int _sizeX, _sizeY, _sizeZ;
    private readonly int[] _stamp;    // visited marker per box cell (no clear between searches)
    private readonly int[] _parent;   // box index of the cell this cell was reached from
    private readonly int[] _queue;    // box indices in breadth-first order
    private readonly float[] _floor;  // floor height (m) of each visited cell
    private readonly Vector3[] _path = new Vector3[MaxPathCells];
    private readonly float[] _pathFloor = new float[MaxPathCells]; // the floor height (m) under each path node
    private int _currentStamp;
    private int _pathCells;
    private int _fx0, _fx1, _fz0, _fz1; // the body footprint: cell offsets from the centre cell (0..0 for a small body)
    private readonly (int X, int Y, int Z, int Nx, int Ny, int Nz)[] _failed = new (int, int, int, int, int, int)[MaxFailedEdges];
    private int _failedCount, _failedNext;

    /// <param name="radiusCells">Horizontal half-size of the search box around the start, in cells.</param>
    /// <param name="heightCells">Vertical half-size of the search box, in cells.</param>
    /// <param name="maxNodes">Buffer capacity: the most cells one search visits.</param>
    public SmallBodyPathSearch(int radiusCells, int heightCells, int maxNodes)
    {
        _radius = Math.Max(1, radiusCells);
        _height = Math.Max(1, heightCells);
        _sizeX = (2 * _radius) + 1;
        _sizeY = (2 * _height) + 1;
        _sizeZ = _sizeX;
        _stamp = new int[_sizeX * _sizeY * _sizeZ];
        _parent = new int[_stamp.Length];
        _queue = new int[Math.Max(1, maxNodes)];
        _floor = new float[_stamp.Length];
    }

    /// <summary>
    /// The nodes of the last path found, from the start cell: the body cell centre in x and z, and the body cell y (the
    /// voxel top under it; on the smooth surface the feet stand up to one cell lower).
    /// </summary>
    public ReadOnlySpan<Vector3> Path => _path.AsSpan(0, Math.Min(_pathCells, MaxPathCells));

    /// <summary>
    /// The floor height (m) under each node of <see cref="Path"/>: the smooth natural surface where the collider walks
    /// on it, the water cell bottom for a swimmer, else the voxel top.
    /// </summary>
    public ReadOnlySpan<float> PathFloor => _pathFloor.AsSpan(0, Math.Min(_pathCells, MaxPathCells));

    /// <summary>The length of the last path found, in cells (moves + 1).</summary>
    public int PathCells => _pathCells;

    /// <summary>
    /// Searches from the body's feet to the nearest cell (by path) that is within <paramref name="reach"/> of one of the
    /// <paramref name="targets"/>. Returns the index of that target, or -1 (no target reachable inside the box and the
    /// node budget).
    /// </summary>
    public int Search(IVoxelVolume world, Vector3 feet, Vector3 halfExtents, float stepMeters, float jumpMeters, ReadOnlySpan<Vector3> targets, float reach, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        _pathCells = 0;
        if (targets.IsEmpty) return -1;
        int bodyCells = Math.Max(1, (int)MathF.Ceiling((2.0f * halfExtents.Y) - 0.05f));
        stepMeters = MathF.Max(0.0f, stepMeters);
        jumpMeters = MathF.Max(0.0f, jumpMeters);
        float climbMeters = MathF.Max(stepMeters, jumpMeters);
        _fx0 = (int)MathF.Floor(0.5f - halfExtents.X);
        _fx1 = (int)MathF.Floor(0.5f + halfExtents.X - 0.001f);
        _fz0 = (int)MathF.Floor(0.5f - halfExtents.Z);
        _fz1 = (int)MathF.Floor(0.5f + halfExtents.Z - 0.001f);
        int climbCells = (int)MathF.Ceiling(climbMeters) + 1; // candidates; the rise in metres decides

        int ox = (int)MathF.Floor(feet.X), oy = (int)MathF.Floor(feet.Y + 0.05f), oz = (int)MathF.Floor(feet.Z);
        // The feet sink into the voxels under the smooth surface (up to the collider step): the start cell is the first
        // free cell above them.
        for (int lift = 0; lift < MaxStartLiftCells && !IsFree(world, ox, oy, oz, bodyCells); lift++) oy++;
        oy = FloatToSurface(world, ox, oy, oz, oy + _height);                                           // a swimmer is at the water surface

        unchecked { _currentStamp++; }
        if (_currentStamp == 0) { Array.Clear(_stamp); _currentStamp = 1; }

        int start = Index(_radius, _height, _radius);
        _stamp[start] = _currentStamp;
        _parent[start] = start;
        _floor[start] = feet.Y;
        _queue[0] = start;
        int head = 0, tail = 1;
        float reachSq = reach * reach;

        while (head < tail)
        {
            int cell = _queue[head++];
            Decode(cell, out int bx, out int by, out int bz);
            int x = ox + bx - _radius, y = oy + by - _height, z = oz + bz - _radius;
            var here = new Vector3(x + 0.5f, y, z + 0.5f);
            for (int t = 0; t < targets.Length; t++)
            {
                if (Vector3.DistanceSquared(here, targets[t]) <= reachSq)
                {
                    BuildPath(cell, ox, oy, oz);
                    return t;
                }
            }

            foreach (var (dx, dz) in Sides)
            {
                int nbx = bx + dx, nbz = bz + dz;
                if (nbx < 0 || nbx >= _sizeX || nbz < 0 || nbz >= _sizeZ) continue;
                int nx = x + dx, nz = z + dz;
                for (int up = 0; up <= climbCells; up++)
                {
                    int ny = y + up;
                    if (by + up >= _sizeY) break;
                    if (up > 0 && !LayerIsClear(world, x, y + bodyCells + up - 1, z)) break;    // no room to rise here
                    if (!IsFree(world, nx, ny, nz, bodyCells)) continue;                        // a wall: try one cell higher
                    // The body fits in the next column: it falls to the first floor (ground or water).
                    int fy = ny;
                    while (!IsSupport(world, nx, fy - 1, nz) && fy - 1 - (oy - _height) > 0) fy--;
                    fy = FloatToSurface(world, nx, fy, nz, oy + _height); // in water the body floats up to the surface
                    if (IsSupport(world, nx, fy - 1, nz) && IsFree(world, nx, fy, nz, bodyCells))
                    {
                        float floor = FloorHeight(world, stratigraphy, nx, fy, nz, halfExtents);
                        // A step-up glides onto the floor (the smooth surface counts); a jump must clear the voxel top,
                        // because the collider meets the side of the block as a wall in the air.
                        bool stepUp = floor - _floor[cell] <= stepMeters + 0.01f;
                        bool jumpUp = fy - _floor[cell] <= jumpMeters + 0.01f;
                        if ((stepUp || jumpUp) && !IsFailed(x, y, z, nx, fy, nz)) Enqueue(nbx, fy - (oy - _height), nbz, cell, floor, ref tail);
                    }
                    break;
                }
                if (tail >= _queue.Length) return -1; // node budget spent
            }
        }
        return -1;
    }

    /// <summary>
    /// The body could not do this route edge (between two nodes of <see cref="Path"/>): later searches leave it out
    /// until <see cref="ClearFailedEdges"/>. The cell model and the collider differ there, for example where the smooth
    /// natural surface meets a voxel ledge.
    /// </summary>
    public void FailEdge(Vector3 fromNode, Vector3 toNode)
    {
        int x = (int)MathF.Floor(fromNode.X), y = (int)MathF.Round(fromNode.Y), z = (int)MathF.Floor(fromNode.Z);
        int nx = (int)MathF.Floor(toNode.X), ny = (int)MathF.Round(toNode.Y), nz = (int)MathF.Floor(toNode.Z);
        if (IsFailed(x, y, z, nx, ny, nz)) return;
        _failed[_failedNext] = (x, y, z, nx, ny, nz);
        _failedNext = (_failedNext + 1) % MaxFailedEdges;
        _failedCount = Math.Min(_failedCount + 1, MaxFailedEdges);
    }

    /// <summary>Forgets the failed edges (a new body, or a meal in a new place).</summary>
    public void ClearFailedEdges()
    {
        _failedCount = 0;
        _failedNext = 0;
    }

    private bool IsFailed(int x, int y, int z, int nx, int ny, int nz)
    {
        for (int i = 0; i < _failedCount; i++)
        {
            if (_failed[i] == (x, y, z, nx, ny, nz)) return true;
        }
        return false;
    }

    private void Enqueue(int bx, int by, int bz, int parent, float floor, ref int tail)
    {
        if (by < 0 || by >= _sizeY || tail >= _queue.Length) return;
        int i = Index(bx, by, bz);
        if (_stamp[i] == _currentStamp) return;
        _stamp[i] = _currentStamp;
        _parent[i] = parent;
        _floor[i] = floor;
        _queue[tail++] = i;
    }

    /// <summary>
    /// The floor height of a body cell: in water the bottom of the top water cell (a swimmer floats low, so a bank is
    /// higher than one cell for it); on the smooth natural surface the surface height; else the voxel top.
    /// </summary>
    private static float FloorHeight(IVoxelVolume world, GeologicalStratigraphyGenerator? stratigraphy, int x, int y, int z, Vector3 halfExtents)
    {
        if (world.GetVoxel(x, y - 1, z).IsFluid) return y - 1.0f; // water: the swimming body floats low in the top water cell
        if (stratigraphy != null &&
            AabbVoxelCollider.TryGetNaturalSurfaceHeight(world, stratigraphy, x + 0.5f, z + 0.5f, halfExtents, out float surface) &&
            surface >= y - 1.0f && surface <= y + 1.0f)
        {
            return surface;
        }
        return y;
    }

    private void BuildPath(int end, int ox, int oy, int oz)
    {
        int length = 1;
        for (int c = end; _parent[c] != c; c = _parent[c]) length++;
        _pathCells = length;
        int k = length - 1;
        for (int c = end; ; c = _parent[c], k--)
        {
            if (k < MaxPathCells)
            {
                Decode(c, out int bx, out int by, out int bz);
                _path[k] = new Vector3(ox + bx - _radius + 0.5f, oy + by - _height, oz + bz - _radius + 0.5f);
                _pathFloor[k] = _floor[c];
            }
            if (_parent[c] == c) break;
        }
    }

    /// <summary>
    /// One water body cell for a swimmer: the cell above the top water voxel (support = water). A cell inside the water
    /// (on the pond bottom) is not a second way across the same pond.
    /// </summary>
    private static int FloatToSurface(IVoxelVolume world, int x, int y, int z, int maxY)
    {
        while (y < maxY && world.GetVoxel(x, y, z).IsFluid) y++;
        return y;
    }

    private int Index(int bx, int by, int bz) => (((by * _sizeZ) + bz) * _sizeX) + bx;

    private void Decode(int i, out int bx, out int by, out int bz)
    {
        bx = i % _sizeX;
        int rest = i / _sizeX;
        bz = rest % _sizeZ;
        by = rest / _sizeZ;
    }

    private bool IsFree(IVoxelVolume world, int x, int y, int z, int bodyCells)
    {
        for (int k = 0; k < bodyCells; k++)
        {
            if (!LayerIsClear(world, x, y + k, z)) return false;
        }
        return true;
    }

    /// <summary>No solid voxel in the body footprint at height <paramref name="y"/>.</summary>
    private bool LayerIsClear(IVoxelVolume world, int x, int y, int z)
    {
        for (int i = _fx0; i <= _fx1; i++)
        for (int k = _fz0; k <= _fz1; k++)
        {
            if (world.GetVoxel(x + i, y, z + k).IsSolid) return false;
        }
        return true;
    }

    /// <summary>A cell of the footprint at height <paramref name="y"/> carries the body: solid ground or water.</summary>
    private bool IsSupport(IVoxelVolume world, int x, int y, int z)
    {
        for (int i = _fx0; i <= _fx1; i++)
        for (int k = _fz0; k <= _fz1; k++)
        {
            Voxel v = world.GetVoxel(x + i, y, z + k);
            if (v.IsSolid || v.IsFluid) return true;
        }
        return false;
    }
}
