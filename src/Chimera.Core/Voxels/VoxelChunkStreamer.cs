using System;
using System.Collections.Generic;

namespace Chimera.Core.Voxels;

/// <summary>
/// High-performance chunk streaming manager for infinite Minecraft-scale landscapes.
/// Dynamically calculates chunk loading rings and retirement culling around the player's 3D coordinates.
/// Operates with priority ordering (nearest chunks first) and zero steady-state heap allocations.
/// </summary>
public sealed class VoxelChunkStreamer
{
    private readonly struct RelativeChunkOffset
    {
        public readonly int Dx;
        public readonly int Dy;
        public readonly int Dz;
        public readonly int DistanceMetric;

        public RelativeChunkOffset(int dx, int dy, int dz, int distanceMetric)
        {
            Dx = dx;
            Dy = dy;
            Dz = dz;
            DistanceMetric = distanceMetric;
        }
    }

    private readonly WorldConfig _config;
    private readonly RelativeChunkOffset[] _sortedOffsets;
    private readonly HashSet<ChunkCoord> _loadedChunks;
    private readonly Queue<ChunkCoord> _unloadQueue;
    private readonly List<ChunkCoord> _pendingLoadList;
    private int _pendingLoadIndex;

    public ChunkCoord CurrentCenter { get; private set; }
    public int LoadedCount => _loadedChunks.Count;
    public int PendingLoadCount => Math.Max(0, _pendingLoadList.Count - _pendingLoadIndex);
    public int PendingUnloadCount => _unloadQueue.Count;

    public VoxelChunkStreamer(WorldConfig config)
    {
        _config = config;
        CurrentCenter = new ChunkCoord(int.MinValue, int.MinValue, int.MinValue);

        int r = _config.RenderDistanceChunks;
        int rSq = r * r;

        // Precompute all relative (dx, dy, dz) offsets within render distance using ellipsoidal vertical falloff
        // Center chunks: full depth caverns and surface sky are active (dy = -6 to +6).
        // Perimeter chunks: vertical range narrows to surface terrain (dy = -2 to +2), preventing 3,700+ chunk bloat.
        var offsetsList = new List<RelativeChunkOffset>();
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                int horizDistSq = (dx * dx) + (dz * dz);
                if (horizDistSq <= rSq)
                {
                    int maxDy = Math.Max(2, (int)MathF.Round(MathF.Sqrt(Math.Max(0, rSq - horizDistSq)) * 0.75f));
                    for (int dy = -maxDy; dy <= maxDy; dy++)
                    {
                        int metric = horizDistSq + (Math.Abs(dy) * 4);
                        offsetsList.Add(new RelativeChunkOffset(dx, dy, dz, metric));
                    }
                }
            }
        }

        offsetsList.Sort((a, b) => a.DistanceMetric.CompareTo(b.DistanceMetric));
        _sortedOffsets = offsetsList.ToArray();

        // Pre-allocate collections with sufficient capacity to eliminate steady-state GC allocations
        int maxEstimate = _sortedOffsets.Length * 2;
        _loadedChunks = new HashSet<ChunkCoord>(maxEstimate);
        _unloadQueue = new Queue<ChunkCoord>(maxEstimate);
        _pendingLoadList = new List<ChunkCoord>(_sortedOffsets.Length);
    }

    /// <summary>
    /// Evaluates player/camera position in chunk coordinates.
    /// Re-evaluates loading rings whenever the center chunk changes with zero GC allocations.
    /// </summary>
    public void UpdateCenter(int playerChunkX, int playerChunkZ, int minChunkY = -4, int maxChunkY = 4)
    {
        var newCenter = new ChunkCoord(playerChunkX, 0, playerChunkZ);
        if (newCenter.X == CurrentCenter.X && newCenter.Z == CurrentCenter.Z)
        {
            return;
        }

        CurrentCenter = newCenter;
        RebuildQueues(minChunkY, maxChunkY);
    }

    /// <summary>
    /// Rebuilds load and unload queues centered around <see cref="CurrentCenter"/> with zero GC allocations.
    /// </summary>
    private void RebuildQueues(int minChunkY, int maxChunkY)
    {
        int unloadR = _config.UnloadDistanceChunks;
        int unloadRSq = unloadR * unloadR;

        // 1. Identify chunks to unload (distance > UnloadDistance)
        _unloadQueue.Clear();
        foreach (var coord in _loadedChunks)
        {
            int dx = coord.X - CurrentCenter.X;
            int dz = coord.Z - CurrentCenter.Z;
            int distSq = (dx * dx) + (dz * dz);
            if (distSq > unloadRSq)
            {
                _unloadQueue.Enqueue(coord);
            }
        }

        // 2. Populate pending load list in pre-sorted distance order (nearest first)
        _pendingLoadList.Clear();
        _pendingLoadIndex = 0;

        for (int i = 0; i < _sortedOffsets.Length; i++)
        {
            var offset = _sortedOffsets[i];
            if (offset.Dy < minChunkY || offset.Dy > maxChunkY)
            {
                continue;
            }

            var coord = new ChunkCoord(CurrentCenter.X + offset.Dx, offset.Dy, CurrentCenter.Z + offset.Dz);
            if (!_loadedChunks.Contains(coord))
            {
                _pendingLoadList.Add(coord);
            }
        }
    }

    /// <summary>
    /// Gets the next chunk coordinate to generate and mesh. Returns false if all chunks in render distance are loaded.
    /// </summary>
    public bool TryGetNextChunkToLoad(out ChunkCoord nextChunk)
    {
        while (_pendingLoadIndex < _pendingLoadList.Count)
        {
            nextChunk = _pendingLoadList[_pendingLoadIndex++];
            if (!_loadedChunks.Contains(nextChunk))
            {
                return true;
            }
        }

        nextChunk = default;
        return false;
    }

    /// <summary>
    /// Gets the next chunk coordinate to retire/unload. Returns false if no chunks exceed unload distance.
    /// </summary>
    public bool TryGetNextChunkToUnload(out ChunkCoord unloadChunk)
    {
        if (_unloadQueue.Count > 0)
        {
            unloadChunk = _unloadQueue.Dequeue();
            return true;
        }

        unloadChunk = default;
        return false;
    }

    /// <summary>
    /// Marks a chunk as successfully generated and loaded into memory.
    /// </summary>
    public void MarkChunkLoaded(ChunkCoord coord)
    {
        _loadedChunks.Add(coord);
    }

    /// <summary>
    /// Marks a chunk as unloaded/retired from memory.
    /// </summary>
    public void MarkChunkUnloaded(ChunkCoord coord)
    {
        _loadedChunks.Remove(coord);
    }

    /// <summary>
    /// Checks whether a given chunk coordinate is currently loaded.
    /// </summary>
    public bool IsChunkLoaded(ChunkCoord coord) => _loadedChunks.Contains(coord);
}
