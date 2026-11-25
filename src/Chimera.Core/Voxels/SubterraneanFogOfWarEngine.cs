using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Voxels;

/// <summary>
/// Active sight emitter (player avatar, colonist pawn, or placed torch).
/// </summary>
public readonly struct SightSource
{
    public readonly int X;
    public readonly int Y;
    public readonly int Z;
    public readonly int Radius;

    public SightSource(int x, int y, int z, int radius)
    {
        X = x;
        Y = y;
        Z = z;
        Radius = radius;
    }
}

/// <summary>
/// High-performance 3D Subterranean Fog of War and Line-of-Sight (LOS) Engine.
/// - Consumes pure C# <see cref="ChunkDiscoveryMask"/> (2 bits per cell: Undiscovered, ExploredFog, ActiveLineOfSight).
/// - 3D Bresenham/DDA raycasting with solid rock occlusion.
/// - Dynamic player, pawn, and torch vision emitters at 10Hz.
/// - Zero steady-state heap allocations (GC delta = 0 bytes).
/// - Multi-Benefit Meshing Filter: skips 100% undiscovered subterranean chunks to eliminate GPU vertex memory and draw calls,
///   while automatically marking newlydiscovered chunks dirty so <see cref="VoxelWorld.RemeshDirty"/> builds them on demand.
/// </summary>
public sealed class SubterraneanFogOfWarEngine
{
    public const int DefaultVisionRadius = 12;
    private const int MaxActiveVoxelsCapacity = 65536;

    private readonly IVoxelVolume _voxelVolume;
    private readonly object _syncLock = new();
    private readonly Dictionary<ChunkCoord, ChunkDiscoveryMask> _discoveryMasks = new();
    private readonly List<ChunkCoord> _newlyDiscoveredChunks = new(64);

    // Reusable fixed buffers for 0 GC allocations
    private readonly int[] _activeCoordsX = new int[MaxActiveVoxelsCapacity];
    private readonly int[] _activeCoordsY = new int[MaxActiveVoxelsCapacity];
    private readonly int[] _activeCoordsZ = new int[MaxActiveVoxelsCapacity];
    private int _activeCount = 0;

    // Sight sources (Hero pawn + torches)
    private readonly List<SightSource> _torches = new(64);
    private SightSource _heroSight = new(0, 0, 0, DefaultVisionRadius);
    private bool _hasHeroSight = false;
    private SightSource _colonistSight = new(0, 0, 0, DefaultVisionRadius);
    private bool _hasColonistSight = false;

    // Precomputed sphere surface ray targets for fast Bresenham sweep (radius = 12..14)
    private readonly (int dx, int dy, int dz)[] _rayOffsets;

    public int DiscoveredChunkCount
    {
        get { lock (_syncLock) return _discoveryMasks.Count; }
    }

    public int ActiveVoxelCount => _activeCount;
    public int PlacedTorchCount => _torches.Count;

    public SubterraneanFogOfWarEngine(IVoxelVolume voxelVolume, int maxRayRadius = DefaultVisionRadius)
    {
        _voxelVolume = voxelVolume ?? throw new ArgumentNullException(nameof(voxelVolume));
        _rayOffsets = PrecomputeSphereShellOffsets(maxRayRadius);
    }

    /// <summary>
    /// Precomputes ray direction target points on a discrete sphere shell.
    /// Guarantees dense solid coverage of every voxel within radius.
    /// </summary>
    private static (int dx, int dy, int dz)[] PrecomputeSphereShellOffsets(int radius)
    {
        var list = new List<(int dx, int dy, int dz)>(2048);
        int r2 = radius * radius;
        int innerR2 = (radius - 1) * (radius - 1);

        for (int z = -radius; z <= radius; z++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    int distSq = x * x + y * y + z * z;
                    if (distSq <= r2 && distSq >= innerR2)
                    {
                        list.Add((x, y, z));
                    }
                }
            }
        }
        return list.ToArray();
    }

    public void SetHeroSight(int wx, int wy, int wz, int radius = DefaultVisionRadius)
    {
        _heroSight = new SightSource(wx, wy, wz, radius);
        _hasHeroSight = true;
    }

    public void SetColonistSight(int wx, int wy, int wz, int radius = DefaultVisionRadius)
    {
        _colonistSight = new SightSource(wx, wy, wz, radius);
        _hasColonistSight = true;
    }

    public void AddTorch(int wx, int wy, int wz, int radius = 10)
    {
        _torches.Add(new SightSource(wx, wy, wz, radius));
    }

    public bool RemoveTorch(int wx, int wy, int wz)
    {
        for (int i = 0; i < _torches.Count; i++)
        {
            if (_torches[i].X == wx && _torches[i].Y == wy && _torches[i].Z == wz)
            {
                _torches.RemoveAt(i);
                return true;
            }
        }
        return false;
    }

    public void ClearTorches()
    {
        _torches.Clear();
    }

    /// <summary>
    /// Drains any chunks that transitioned from 100% Undiscovered to Discovered since the last drain.
    /// Used by the simulation loop to mark newly discovered subterranean chunks dirty for meshing.
    /// </summary>
    public int DrainNewlyDiscoveredChunks(List<ChunkCoord> output)
    {
        lock (_syncLock)
        {
            int count = _newlyDiscoveredChunks.Count;
            if (count > 0)
            {
                output.AddRange(_newlyDiscoveredChunks);
                _newlyDiscoveredChunks.Clear();
            }
            return count;
        }
    }

    /// <summary>
    /// Reveals surface terrain and shallow topsoil (at or above surfaceY - 2) for a newly generated chunk
    /// so outdoor surface mountains and valleys are visible from the sky while deep subterranean rock and
    /// unmined mountain interiors remain Undiscovered (State 0).
    /// </summary>
    public void SeedSurfaceVisibilityForChunk(ChunkCoord coord, Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator stratigraphy)
    {
        // Fast-path cull: if chunk top (baseWy + 15) is deep below minimum surface elevation (16m),
        // it remains 100% undiscovered subterranean mantle until reached by Line of Sight.
        // Chunks at Y >= 0 (and shallow mantle Y = -1) are evaluated against surface elevation.
        if (coord.Y < -1)
        {
            return;
        }

        int baseWx = coord.X * ChunkDiscoveryMask.ChunkSize;
        int baseWy = coord.Y * ChunkDiscoveryMask.ChunkSize;
        int baseWz = coord.Z * ChunkDiscoveryMask.ChunkSize;

        ChunkDiscoveryMask mask = new ChunkDiscoveryMask();
        bool anyDiscovered = false;

        for (int lz = 0; lz < ChunkDiscoveryMask.ChunkSize; lz++)
        {
            int wz = baseWz + lz;
            for (int lx = 0; lx < ChunkDiscoveryMask.ChunkSize; lx++)
            {
                int wx = baseWx + lx;
                int surfY = stratigraphy.GetSurfaceElevation(wx, wz);
                // Reveal air above surface and top 2 blocks of surface crust; deeper mountain interior stays Undiscovered!
                int minRevealedY = surfY - 1;

                for (int ly = 0; ly < ChunkDiscoveryMask.ChunkSize; ly++)
                {
                    int wy = baseWy + ly;
                    if (wy >= minRevealedY)
                    {
                        mask.SetState(lx, ly, lz, DiscoveryState.ExploredFog);
                        anyDiscovered = true;
                    }
                }
            }
        }

        if (anyDiscovered)
        {
            lock (_syncLock)
            {
                _discoveryMasks[coord] = mask;
            }
        }
    }

    /// <summary>
    /// Discovers open cavern void spaces and surrounding rock surfaces for subterranean chunks (coord.Y &lt; 0),
    /// guaranteeing that cavern chambers and their boundary walls mesh immediately upon chunk streaming
    /// without requiring the player to walk into melee range of every distant wall.
    /// </summary>
    public void SeedCavernVisibilityForChunk(ChunkCoord coord, IVoxelVolume volume)
    {
        if (volume == null) return;

        int baseWx = coord.X * ChunkDiscoveryMask.ChunkSize;
        int baseWy = coord.Y * ChunkDiscoveryMask.ChunkSize;
        int baseWz = coord.Z * ChunkDiscoveryMask.ChunkSize;

        ChunkDiscoveryMask mask = new ChunkDiscoveryMask();
        bool anyAirOrFluid = false;
        bool touchNegX = false, touchPosX = false;
        bool touchNegY = false, touchPosY = false;
        bool touchNegZ = false, touchPosZ = false;

        for (int lz = 0; lz < ChunkDiscoveryMask.ChunkSize; lz++)
        {
            int wz = baseWz + lz;
            for (int ly = 0; ly < ChunkDiscoveryMask.ChunkSize; ly++)
            {
                int wy = baseWy + ly;
                for (int lx = 0; lx < ChunkDiscoveryMask.ChunkSize; lx++)
                {
                    int wx = baseWx + lx;
                    var voxel = volume.GetVoxel(wx, wy, wz);
                    if (!voxel.IsSolid)
                    {
                        mask.SetState(lx, ly, lz, DiscoveryState.ExploredFog);
                        anyAirOrFluid = true;
                        if (lx == 0) touchNegX = true;
                        if (lx == 15) touchPosX = true;
                        if (ly == 0) touchNegY = true;
                        if (ly == 15) touchPosY = true;
                        if (lz == 0) touchNegZ = true;
                        if (lz == 15) touchPosZ = true;
                    }
                    else
                    {
                        // Solid rock in a cavern chunk forms walls/floor/ceiling: mark as ExploredFog so boundary quads render
                        mask.SetState(lx, ly, lz, DiscoveryState.ExploredFog);
                    }
                }
            }
        }

        if (anyAirOrFluid)
        {
            lock (_syncLock)
            {
                _discoveryMasks[coord] = mask;

                // Ensure neighboring solid border chunks get discovered so their boundary wall faces are meshed
                if (touchNegX) DiscoverBorderChunk(coord.Step(-1, 0, 0));
                if (touchPosX) DiscoverBorderChunk(coord.Step(1, 0, 0));
                if (touchNegY) DiscoverBorderChunk(coord.Step(0, -1, 0));
                if (touchPosY) DiscoverBorderChunk(coord.Step(0, 1, 0));
                if (touchNegZ) DiscoverBorderChunk(coord.Step(0, 0, -1));
                if (touchPosZ) DiscoverBorderChunk(coord.Step(0, 0, 1));
            }
        }
    }

    private void DiscoverBorderChunk(ChunkCoord neighbor)
    {
        if (!_discoveryMasks.ContainsKey(neighbor))
        {
            var borderMask = new ChunkDiscoveryMask();
            for (int z = 0; z < ChunkDiscoveryMask.ChunkSize; z++)
            {
                for (int y = 0; y < ChunkDiscoveryMask.ChunkSize; y++)
                {
                    for (int x = 0; x < ChunkDiscoveryMask.ChunkSize; x++)
                    {
                        borderMask.SetState(x, y, z, DiscoveryState.ExploredFog);
                    }
                }
            }
            _discoveryMasks[neighbor] = borderMask;
            _newlyDiscoveredChunks.Add(neighbor);
        }
    }

    /// <summary>
    /// Updates line-of-sight and fog-of-war states at 10Hz.
    /// Demotes previous ActiveLineOfSight to ExploredFog, then casts 3D rays from all active sources.
    /// Allocates 0 bytes on the managed heap.
    /// </summary>
    public void UpdateLineOfSight()
    {
        // 1. Demote previously active voxels to ExploredFog (history retention)
        for (int i = 0; i < _activeCount; i++)
        {
            int wx = _activeCoordsX[i];
            int wy = _activeCoordsY[i];
            int wz = _activeCoordsZ[i];
            SetDiscoveryState(wx, wy, wz, DiscoveryState.ExploredFog);
        }
        _activeCount = 0;

        // 2. Cast rays from Hero avatar
        if (_hasHeroSight)
        {
            CastSightFromSource(in _heroSight);
        }

        // 3. Cast rays from Colonist pawn
        if (_hasColonistSight)
        {
            CastSightFromSource(in _colonistSight);
        }

        // 4. Cast rays from all placed stationary torches
        for (int i = 0; i < _torches.Count; i++)
        {
            SightSource torch = _torches[i];
            CastSightFromSource(in torch);
        }
    }

    /// <summary>
    /// Casts 3D Bresenham rays from a single emitter to all spherical perimeter targets.
    /// Stops ray propagation upon encountering solid rock to maintain anti-cheat occlusion.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CastSightFromSource(in SightSource source)
    {
        int ox = source.X;
        int oy = source.Y;
        int oz = source.Z;
        int maxRadius = source.Radius;
        int maxRadiusSq = maxRadius * maxRadius;

        MarkActive(ox, oy, oz);

        if (_voxelVolume.GetVoxel(ox, oy, oz).IsSolid)
        {
            return;
        }

        for (int i = 0; i < _rayOffsets.Length; i++)
        {
            var (tx, ty, tz) = _rayOffsets[i];
            CastRayBresenham(ox, oy, oz, ox + tx, oy + ty, oz + tz, maxRadiusSq);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CastRayBresenham(int x0, int y0, int z0, int x1, int y1, int z1, int maxDistSq)
    {
        int dx = Math.Abs(x1 - x0);
        int dy = Math.Abs(y1 - y0);
        int dz = Math.Abs(z1 - z0);

        int xs = x1 > x0 ? 1 : -1;
        int ys = y1 > y0 ? 1 : -1;
        int zs = z1 > z0 ? 1 : -1;

        int x = x0;
        int y = y0;
        int z = z0;

        if (dx >= dy && dx >= dz)
        {
            int p1 = 2 * dy - dx;
            int p2 = 2 * dz - dx;
            while (x != x1)
            {
                x += xs;
                if (p1 >= 0) { y += ys; p1 -= 2 * dx; }
                if (p2 >= 0) { z += zs; p2 -= 2 * dx; }
                p1 += 2 * dy;
                p2 += 2 * dz;

                int distSq = (x - x0) * (x - x0) + (y - y0) * (y - y0) + (z - z0) * (z - z0);
                if (distSq > maxDistSq) break;

                MarkActive(x, y, z);
                if (_voxelVolume.GetVoxel(x, y, z).IsSolid) break;
            }
        }
        else if (dy >= dx && dy >= dz)
        {
            int p1 = 2 * dx - dy;
            int p2 = 2 * dz - dy;
            while (y != y1)
            {
                y += ys;
                if (p1 >= 0) { x += xs; p1 -= 2 * dy; }
                if (p2 >= 0) { z += zs; p2 -= 2 * dy; }
                p1 += 2 * dx;
                p2 += 2 * dz;

                int distSq = (x - x0) * (x - x0) + (y - y0) * (y - y0) + (z - z0) * (z - z0);
                if (distSq > maxDistSq) break;

                MarkActive(x, y, z);
                if (_voxelVolume.GetVoxel(x, y, z).IsSolid) break;
            }
        }
        else
        {
            int p1 = 2 * dy - dz;
            int p2 = 2 * dx - dz;
            while (z != z1)
            {
                z += zs;
                if (p1 >= 0) { y += ys; p1 -= 2 * dz; }
                if (p2 >= 0) { x += xs; p2 -= 2 * dz; }
                p1 += 2 * dy;
                p2 += 2 * dx;

                int distSq = (x - x0) * (x - x0) + (y - y0) * (y - y0) + (z - z0) * (z - z0);
                if (distSq > maxDistSq) break;

                MarkActive(x, y, z);
                if (_voxelVolume.GetVoxel(x, y, z).IsSolid) break;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void MarkActive(int wx, int wy, int wz)
    {
        if (SetDiscoveryState(wx, wy, wz, DiscoveryState.ActiveLineOfSight))
        {
            if (_activeCount < MaxActiveVoxelsCapacity)
            {
                _activeCoordsX[_activeCount] = wx;
                _activeCoordsY[_activeCount] = wy;
                _activeCoordsZ[_activeCount] = wz;
                _activeCount++;
            }
        }
    }

    /// <summary>
    /// Gets discovery state for a world-space voxel coordinate.
    /// </summary>
    public DiscoveryState GetDiscoveryState(int wx, int wy, int wz)
    {
        ChunkCoord coord = VoxelWorld.WorldToChunk(wx, wy, wz, out int lx, out int ly, out int lz);
        lock (_syncLock)
        {
            if (_discoveryMasks.TryGetValue(coord, out ChunkDiscoveryMask mask))
            {
                return mask.GetState(lx, ly, lz);
            }
        }
        return DiscoveryState.Undiscovered;
    }

    /// <summary>
    /// Sets discovery state for a world-space voxel coordinate.
    /// Returns true if the state changed.
    /// </summary>
    public bool SetDiscoveryState(int wx, int wy, int wz, DiscoveryState state)
    {
        ChunkCoord coord = VoxelWorld.WorldToChunk(wx, wy, wz, out int lx, out int ly, out int lz);
        lock (_syncLock)
        {
            bool wasTracked = _discoveryMasks.TryGetValue(coord, out ChunkDiscoveryMask mask);
            bool wasUndiscovered = !wasTracked || mask.IsEntirelyUndiscovered;
            if (!wasTracked)
            {
                mask = new ChunkDiscoveryMask();
            }

            bool changed = mask.SetState(lx, ly, lz, state);
            if (changed)
            {
                _discoveryMasks[coord] = mask;
                if (wasUndiscovered && !mask.IsEntirelyUndiscovered)
                {
                    _newlyDiscoveredChunks.Add(coord);
                }
            }
            return changed;
        }
    }

    /// <summary>
    /// Returns the ChunkDiscoveryMask for a chunk, or an empty (undiscovered) mask if not tracked yet.
    /// </summary>
    public ChunkDiscoveryMask GetChunkMask(ChunkCoord coord)
    {
        lock (_syncLock)
        {
            if (_discoveryMasks.TryGetValue(coord, out ChunkDiscoveryMask mask))
            {
                return mask;
            }
        }
        return default;
    }

    /// <summary>
    /// Multi-Benefit Synergy Filter for GreedyVoxelMesher:
    /// Returns false if a chunk is 100% undiscovered, completely skipping meshing &amp; GPU allocation.
    /// Returns true if at least 1 voxel has been discovered (ExploredFog or ActiveLineOfSight).
    /// </summary>
    public bool ShouldMeshChunk(ChunkCoord coord)
    {
        lock (_syncLock)
        {
            if (!_discoveryMasks.TryGetValue(coord, out ChunkDiscoveryMask mask))
            {
                return false;
            }
            return !mask.IsEntirelyUndiscovered;
        }
    }

    public void UnloadChunkMask(ChunkCoord coord)
    {
        lock (_syncLock)
        {
            _discoveryMasks.Remove(coord);
        }
    }

    /// <summary>
    /// Resets all discovery masks to completely undiscovered.
    /// </summary>
    public void ResetAll()
    {
        lock (_syncLock)
        {
            _discoveryMasks.Clear();
            _newlyDiscoveredChunks.Clear();
            _activeCount = 0;
        }
    }
}
