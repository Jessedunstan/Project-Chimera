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
    private readonly struct RelativeColumnOffset
    {
        public readonly short Dx;
        public readonly short Dz;
        public readonly int HorizDistSq;
        public readonly int ColIndex;

        public RelativeColumnOffset(short dx, short dz, int horizDistSq, int colIndex)
        {
            Dx = dx;
            Dz = dz;
            HorizDistSq = horizDistSq;
            ColIndex = colIndex;
        }
    }

    private readonly WorldConfig _config;
    private readonly RelativeColumnOffset[] _sortedColumns;
    private readonly HashSet<ChunkCoord> _loadedChunks;
    private readonly Queue<ChunkCoord> _unloadQueue;
    private readonly ChunkCoord[] _pendingLoadCoords;
    private readonly int[] _pendingLoadPriorities;
    private readonly Dictionary<ChunkCoord, LandmarkChunkEntry> _landmarkLookup;
    private readonly List<ChunkCoord> _prewarmList;
    private readonly int[] _columnSurfaceChunkY;   // surface chunk Y of each column in the load disc plus one ring
    private readonly int[] _columnSurfaceBandMin;  // lowest surface chunk Y of the column and its 8 neighbor columns
    private readonly int[] _columnSurfaceBandMax;  // highest surface chunk Y of the column and its 8 neighbor columns
    private readonly int _columnSpan;
    private Func<int, int, int>? _surfaceChunkSampler;
    private int _surfaceBandMarginChunks;
    private int _offBandVerticalWeight = 3;
    private bool _hasColumnSurface;
    private bool _hasSampledSurfaceCache;
    private ChunkCoord _sampledCenter = new(int.MinValue, int.MinValue, int.MinValue);
    private int _pendingLoadCount;
    private int _pendingLoadIndex;
    private int _prewarmIndex;
    private int _minChunkY = int.MinValue;
    private int _maxChunkY = int.MaxValue;

    public ChunkCoord CurrentCenter { get; private set; }
    public int LoadedCount => _loadedChunks.Count;
    public int PendingLoadCount => Math.Max(0, _pendingLoadCount - _pendingLoadIndex);
    public int PendingUnloadCount => _unloadQueue.Count;
    public int LandmarkCount => _landmarkLookup.Count;
    public int PendingPrewarmCount => Math.Max(0, _prewarmList.Count - _prewarmIndex);

    public VoxelChunkStreamer(WorldConfig config)
    {
        _config = config;
        CurrentCenter = new ChunkCoord(int.MinValue, int.MinValue, int.MinValue);

        int r = Math.Max(_config.RenderDistanceChunks, _config.SurfaceSpreadRadiusChunks);
        int rSq = r * r;
        _columnSpan = (2 * r) + 3; // the load disc plus one ring of neighbor columns
        int half = (_columnSpan - 1) / 2;

        // Precompute all horizontal (dx, dz) columns within the maximum streaming disc sorted nearest-first.
        // Surface-spread mode expands horizontally across SurfaceSpreadRadiusChunks within [surfaceY-2..surfaceY+3]
        // when above ground, while underground mode keeps RenderDistanceChunks around the player's cavern depth.
        var columnsList = new List<RelativeColumnOffset>((2 * r + 1) * (2 * r + 1));
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                int horizDistSq = (dx * dx) + (dz * dz);
                if (horizDistSq <= rSq)
                {
                    int colIdx = ((dx + half) * _columnSpan) + dz + half;
                    columnsList.Add(new RelativeColumnOffset((short)dx, (short)dz, horizDistSq, colIdx));
                }
            }
        }

        columnsList.Sort((a, b) => a.HorizDistSq.CompareTo(b.HorizDistSq));
        _sortedColumns = columnsList.ToArray();

        // Pre-allocate collections with sufficient capacity to eliminate steady-state GC allocations
        const int verticalSpan = 53; // [-12..40]
        int maxLoadCapacity = _sortedColumns.Length * verticalSpan;
        int maxEstimate = maxLoadCapacity * 2;
        _loadedChunks = new HashSet<ChunkCoord>(maxEstimate);
        _unloadQueue = new Queue<ChunkCoord>(maxEstimate);
        _pendingLoadCoords = new ChunkCoord[maxLoadCapacity];
        _pendingLoadPriorities = new int[maxLoadCapacity];
        _landmarkLookup = new Dictionary<ChunkCoord, LandmarkChunkEntry>(64);
        _prewarmList = new List<ChunkCoord>(64);
        _columnSurfaceChunkY = new int[_columnSpan * _columnSpan];
        _columnSurfaceBandMin = new int[_columnSpan * _columnSpan];
        _columnSurfaceBandMax = new int[_columnSpan * _columnSpan];
    }

    /// <summary>
    /// Sets the function that gives the surface chunk Y of a chunk column (chunk X, chunk Z). With it, the load order puts
    /// the chunks at the terrain surface first (by horizontal distance), also when the player is far above or below
    /// the surface (a teleport onto a tree or a cliff). Without it, the order uses only the distance to the player.
    /// </summary>
    /// <param name="surfaceChunkSampler">Surface chunk Y of a column, or null for the order by player distance only.</param>
    /// <param name="bandMarginChunks">Chunks above and below the surface band that load with the band.</param>
    /// <param name="offBandVerticalWeight">Priority cost for each squared chunk of vertical distance outside the band.</param>
    public void SetSurfaceChunkSampler(Func<int, int, int>? surfaceChunkSampler, int bandMarginChunks = 0, int offBandVerticalWeight = 3)
    {
        _surfaceChunkSampler = surfaceChunkSampler;
        _surfaceBandMarginChunks = Math.Max(0, bandMarginChunks);
        _offBandVerticalWeight = Math.Max(1, offBandVerticalWeight);
        _hasSampledSurfaceCache = false;
        _sampledCenter = new ChunkCoord(int.MinValue, int.MinValue, int.MinValue);
    }

    private int ColumnIndex(int dx, int dz)
    {
        int half = (_columnSpan - 1) / 2;
        return ((dx + half) * _columnSpan) + dz + half;
    }

    /// <summary>
    /// True when the streamer holds this chunk and will unload it (it is outside the unload distance or the vertical band).
    /// A mesh of such a chunk is wasted work.
    /// </summary>
    public bool IsRetiring(ChunkCoord coord)
    {
        return _minChunkY != int.MinValue && _loadedChunks.Contains(coord) && !IsInsideKeepRange(coord);
    }

    /// <summary>True when the chunk is in the current load disc and band but is not loaded yet.</summary>
    public bool IsAwaitingLoad(ChunkCoord coord)
    {
        if (_minChunkY == int.MinValue) return false; // no center yet
        if (coord.Y < _minChunkY || coord.Y > _maxChunkY) return false;
        int dx = coord.X - CurrentCenter.X;
        int dz = coord.Z - CurrentCenter.Z;
        int r = _hasColumnSurface ? _config.SurfaceSpreadRadiusChunks : _config.RenderDistanceChunks;
        if ((dx * dx) + (dz * dz) > r * r || _loadedChunks.Contains(coord)) return false;
        if (_hasColumnSurface)
        {
            int centerIdx = ColumnIndex(0, 0);
            int belowChunks = CurrentCenter.Y > _columnSurfaceBandMax[centerIdx] + 1
                ? _config.SurfaceBandBelowChunks
                : Math.Max(_config.SurfaceBandBelowChunks, 3);
            int colIdx = ColumnIndex(dx, dz);
            bool farAboveSurface = coord.Y > _columnSurfaceBandMax[colIdx] + _config.SurfaceBandAboveChunks;
            bool farBelowSurface = coord.Y < _columnSurfaceBandMin[colIdx] - belowChunks;
            if (farAboveSurface || farBelowSurface) return false;
        }
        return true;
    }

    /// <summary>
    /// True when <paramref name="neighbor"/> is awaiting load at the same or higher priority band for meshing
    /// <paramref name="center"/>. Surface-band chunks do not stall waiting for deep off-band mantle/sky neighbors
    /// that load after the entire horizontal surface disc.
    /// </summary>
    public bool IsAwaitingLoadForMesh(ChunkCoord center, ChunkCoord neighbor)
    {
        if (!IsAwaitingLoad(neighbor)) return false;
        if (!_hasColumnSurface) return true;

        int cdx = center.X - CurrentCenter.X;
        int cdz = center.Z - CurrentCenter.Z;
        int r = _config.SurfaceSpreadRadiusChunks;
        if ((cdx * cdx) + (cdz * cdz) > r * r) return true;

        int cColIdx = ColumnIndex(cdx, cdz);
        int cMin = _columnSurfaceBandMin[cColIdx] - _surfaceBandMarginChunks;
        int cMax = _columnSurfaceBandMax[cColIdx] + _surfaceBandMarginChunks;
        if (center.Y < cMin || center.Y > cMax) return true; // off-band center waits normally

        int ndx = neighbor.X - CurrentCenter.X;
        int ndz = neighbor.Z - CurrentCenter.Z;
        int nColIdx = ColumnIndex(ndx, ndz);
        int nMin = _columnSurfaceBandMin[nColIdx] - _surfaceBandMarginChunks;
        int nMax = _columnSurfaceBandMax[nColIdx] + _surfaceBandMarginChunks;
        return neighbor.Y >= nMin && neighbor.Y <= nMax;
    }

    private bool IsInsideKeepRange(ChunkCoord coord)
    {
        if (coord.Y < _minChunkY || coord.Y > _maxChunkY) return false;
        int dx = coord.X - CurrentCenter.X;
        int dz = coord.Z - CurrentCenter.Z;
        int unloadR = _config.UnloadDistanceChunks;
        return (dx * dx) + (dz * dz) <= unloadR * unloadR;
    }

    /// <summary>
    /// Evaluates player/camera position in 3D chunk coordinates.
    /// Re-evaluates loading rings whenever the center chunk changes with zero GC allocations.
    /// Prioritizes surface/eye-level chunks around playerChunkY for zero void-hole terrain continuity.
    /// </summary>
    public void UpdateCenter(int playerChunkX, int playerChunkY, int playerChunkZ, int minChunkY = -6, int maxChunkY = 14)
    {
        var newCenter = new ChunkCoord(playerChunkX, playerChunkY, playerChunkZ);
        if (newCenter.X == CurrentCenter.X && newCenter.Y == CurrentCenter.Y && newCenter.Z == CurrentCenter.Z)
        {
            return;
        }

        CurrentCenter = newCenter;
        RebuildQueues(minChunkY, maxChunkY);
    }

    /// <summary>
    /// Evaluates player/camera position in chunk coordinates.
    /// Re-evaluates loading rings whenever the center chunk changes with zero GC allocations.
    /// Defaults vertical eye-level focus to standard surface elevation (chunk Y = 3).
    /// </summary>
    public void UpdateCenter(int playerChunkX, int playerChunkZ, int minChunkY = -4, int maxChunkY = 4)
    {
        UpdateCenter(playerChunkX, 3, playerChunkZ, minChunkY, maxChunkY);
    }

    /// <summary>
    /// Rebuilds load and unload queues centered around <see cref="CurrentCenter"/> with zero GC allocations.
    /// </summary>
    private void RebuildQueues(int minChunkY, int maxChunkY)
    {
        _minChunkY = minChunkY;
        _maxChunkY = maxChunkY;
        SampleColumnSurfaces();
        int unloadR = _config.UnloadDistanceChunks;
        int unloadRSq = unloadR * unloadR;

        // 1. Identify chunks to unload (distance > UnloadDistance OR outside vertical focus band)
        _unloadQueue.Clear();
        foreach (var coord in _loadedChunks)
        {
            int dx = coord.X - CurrentCenter.X;
            int dz = coord.Z - CurrentCenter.Z;
            int distSq = (dx * dx) + (dz * dz);
            if (distSq > unloadRSq || coord.Y < minChunkY || coord.Y > maxChunkY)
            {
                _unloadQueue.Enqueue(coord);
            }
        }

        // 2. Populate pending load buffer in distance order (surface-spread horizontally when above ground;
        //    cavern-centric around player depth when underground) using primitive key sorting (0 delegate calls, 0 GC).
        _pendingLoadCount = 0;
        _pendingLoadIndex = 0;

        int minY = Math.Max(-12, minChunkY);
        int maxY = Math.Min(40, maxChunkY);
        if (minY <= maxY)
        {
            int baseRSq = _config.RenderDistanceChunks * _config.RenderDistanceChunks;
            int spreadR = _config.SurfaceSpreadRadiusChunks;
            int effectiveWeight = Math.Max(_offBandVerticalWeight, (spreadR * spreadR) + 1);
            int centerX = CurrentCenter.X;
            int centerY = CurrentCenter.Y;
            int centerZ = CurrentCenter.Z;

            int belowChunks = 0;
            int aboveChunks = _config.SurfaceBandAboveChunks;
            if (_hasColumnSurface)
            {
                int centerIdx = ColumnIndex(0, 0);
                belowChunks = centerY > _columnSurfaceBandMax[centerIdx] + 1
                    ? _config.SurfaceBandBelowChunks
                    : Math.Max(_config.SurfaceBandBelowChunks, 3);
            }

            bool alreadySorted = true;
            int prevPriority = int.MinValue;
            int loadCount = 0;

            for (int cIdx = 0; cIdx < _sortedColumns.Length; cIdx++)
            {
                ref readonly RelativeColumnOffset col = ref _sortedColumns[cIdx];
                if (!_hasColumnSurface && col.HorizDistSq > baseRSq)
                {
                    break;
                }

                int cx = centerX + col.Dx;
                int cz = centerZ + col.Dz;

                if (_hasColumnSurface)
                {
                    int colMin = _columnSurfaceBandMin[col.ColIndex];
                    int colMax = _columnSurfaceBandMax[col.ColIndex];
                    int yStart = Math.Max(minY, colMin - belowChunks);
                    int yEnd = Math.Min(maxY, colMax + aboveChunks);
                    if (yStart > yEnd)
                    {
                        continue;
                    }

                    int bandMin = colMin - _surfaceBandMarginChunks;
                    int bandMax = colMax + _surfaceBandMarginChunks;
                    for (int cy = yStart; cy <= yEnd; cy++)
                    {
                        var coord = new ChunkCoord(cx, cy, cz);
                        if (_loadedChunks.Contains(coord))
                        {
                            continue;
                        }

                        int ds = cy < bandMin ? bandMin - cy : (cy > bandMax ? cy - bandMax : 0);
                        int priority = ds == 0 ? col.HorizDistSq : col.HorizDistSq + (ds * ds * effectiveWeight);
                        if (priority < prevPriority) alreadySorted = false;
                        prevPriority = priority;
                        _pendingLoadCoords[loadCount] = coord;
                        _pendingLoadPriorities[loadCount] = priority;
                        loadCount++;
                    }
                }
                else
                {
                    for (int cy = minY; cy <= maxY; cy++)
                    {
                        var coord = new ChunkCoord(cx, cy, cz);
                        if (_loadedChunks.Contains(coord))
                        {
                            continue;
                        }

                        int dy = cy - centerY;
                        int priority = col.HorizDistSq + (dy * dy * 3);
                        if (priority < prevPriority) alreadySorted = false;
                        prevPriority = priority;
                        _pendingLoadCoords[loadCount] = coord;
                        _pendingLoadPriorities[loadCount] = priority;
                        loadCount++;
                    }
                }
            }

            _pendingLoadCount = loadCount;
            if (loadCount > 1 && !alreadySorted)
            {
                Array.Sort(_pendingLoadPriorities, _pendingLoadCoords, 0, loadCount);
            }
        }

        // 3. Populate predictive pre-warm list for high-relief landmarks within anticipatory distance
        _prewarmList.Clear();
        _prewarmIndex = 0;

        if (_landmarkLookup.Count > 0)
        {
            int prewarmR = _config.RenderDistanceChunks + 4;
            int prewarmRSq = prewarmR * prewarmR;

            foreach (var pair in _landmarkLookup)
            {
                var coord = pair.Key;
                if (_loadedChunks.Contains(coord))
                {
                    continue;
                }

                int dx = coord.X - CurrentCenter.X;
                int dz = coord.Z - CurrentCenter.Z;
                int distSq = (dx * dx) + (dz * dz);

                if (distSq <= prewarmRSq)
                {
                    _prewarmList.Add(coord);
                }
            }

            // Zero-allocation insertion sort by distance to CurrentCenter (nearest first)
            for (int i = 1; i < _prewarmList.Count; i++)
            {
                var cur = _prewarmList[i];
                int curDist = ((cur.X - CurrentCenter.X) * (cur.X - CurrentCenter.X)) + ((cur.Z - CurrentCenter.Z) * (cur.Z - CurrentCenter.Z));
                int j = i - 1;
                while (j >= 0)
                {
                    var prev = _prewarmList[j];
                    int prevDist = ((prev.X - CurrentCenter.X) * (prev.X - CurrentCenter.X)) + ((prev.Z - CurrentCenter.Z) * (prev.Z - CurrentCenter.Z));
                    if (prevDist > curDist)
                    {
                        _prewarmList[j + 1] = prev;
                        j--;
                    }
                    else
                    {
                        break;
                    }
                }
                _prewarmList[j + 1] = cur;
            }
        }
    }

    /// <summary>Samples the surface chunk Y of each column in the load disc around <see cref="CurrentCenter"/> (no heap allocation).</summary>
    private void SampleColumnSurfaces()
    {
        _hasColumnSurface = false;
        if (_surfaceChunkSampler == null) return;

        int r = Math.Max(_config.RenderDistanceChunks, _config.SurfaceSpreadRadiusChunks);
        if (!_hasSampledSurfaceCache || _sampledCenter.X != CurrentCenter.X || _sampledCenter.Z != CurrentCenter.Z)
        {
            SampleColumnSurfaceBands(r);
            _sampledCenter = CurrentCenter;
        }

        // The surface order applies when the player is at or above the surface band. Underground, the caverns
        // around the player load first.
        _hasColumnSurface = CurrentCenter.Y >= _columnSurfaceBandMin[ColumnIndex(0, 0)] - _surfaceBandMarginChunks;
    }

    private void SampleAllSurfaceColumns(Func<int, int, int> sampler, int sampleR)
    {
        int span = _columnSpan;
        for (int dx = -sampleR; dx <= sampleR; dx++)
        {
            int rowBase = (dx + sampleR) * span;
            int worldX = CurrentCenter.X + dx;
            for (int dz = -sampleR; dz <= sampleR; dz++)
            {
                _columnSurfaceChunkY[rowBase + dz + sampleR] = sampler(worldX, CurrentCenter.Z + dz);
            }
        }
    }

    /// <summary>Samples the surface chunk Y of each column and the surface band (3 by 3 columns) of each column in the load disc.</summary>
    private void SampleColumnSurfaceBands(int r)
    {
        Func<int, int, int> sampler = _surfaceChunkSampler!;
        int sampleR = r + 1;
        int span = _columnSpan;

        if (_hasSampledSurfaceCache)
        {
            int shiftX = CurrentCenter.X - _sampledCenter.X;
            int shiftZ = CurrentCenter.Z - _sampledCenter.Z;

            if (Math.Abs(shiftX) < span && Math.Abs(shiftZ) < span)
            {
                int ixStart = shiftX >= 0 ? 0 : span - 1;
                int ixEnd = shiftX >= 0 ? span : -1;
                int ixStep = shiftX >= 0 ? 1 : -1;

                int izStart = shiftZ >= 0 ? 0 : span - 1;
                int izEnd = shiftZ >= 0 ? span : -1;
                int izStep = shiftZ >= 0 ? 1 : -1;

                for (int ix = ixStart; ix != ixEnd; ix += ixStep)
                {
                    int srcIx = ix + shiftX;
                    int dstRow = ix * span;
                    bool validX = (uint)srcIx < (uint)span;
                    int srcRow = srcIx * span;
                    int worldX = CurrentCenter.X + ix - sampleR;

                    for (int iz = izStart; iz != izEnd; iz += izStep)
                    {
                        int srcIz = iz + shiftZ;
                        if (validX && (uint)srcIz < (uint)span)
                        {
                            _columnSurfaceChunkY[dstRow + iz] = _columnSurfaceChunkY[srcRow + srcIz];
                        }
                        else
                        {
                            _columnSurfaceChunkY[dstRow + iz] = sampler(worldX, CurrentCenter.Z + iz - sampleR);
                        }
                    }
                }
            }
            else
            {
                SampleAllSurfaceColumns(sampler, sampleR);
            }
        }
        else
        {
            SampleAllSurfaceColumns(sampler, sampleR);
        }

        _hasSampledSurfaceCache = true;

        int rSq = r * r;
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                if ((dx * dx) + (dz * dz) > rSq) continue;
                int min = int.MaxValue;
                int max = int.MinValue;
                int row0 = (dx - 1 + sampleR) * span + dz + sampleR;
                int row1 = row0 + span;
                int row2 = row1 + span;

                for (int k = -1; k <= 1; k++)
                {
                    int s0 = _columnSurfaceChunkY[row0 + k];
                    int s1 = _columnSurfaceChunkY[row1 + k];
                    int s2 = _columnSurfaceChunkY[row2 + k];
                    int lo = Math.Min(s0, Math.Min(s1, s2));
                    int hi = Math.Max(s0, Math.Max(s1, s2));
                    if (lo < min) min = lo;
                    if (hi > max) max = hi;
                }

                int colIdx = ((dx + sampleR) * span) + dz + sampleR;
                _columnSurfaceBandMin[colIdx] = min;
                _columnSurfaceBandMax[colIdx] = max;
            }
        }
    }

    /// <summary>
    /// Gets the next chunk coordinate to generate and mesh. Returns false if all chunks in render distance are loaded.
    /// </summary>
    public bool TryGetNextChunkToLoad(out ChunkCoord nextChunk)
    {
        while (_pendingLoadIndex < _pendingLoadCount)
        {
            nextChunk = _pendingLoadCoords[_pendingLoadIndex++];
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

    /// <summary>
    /// Gets the next predictive landmark chunk to pre-warm in background threads.
    /// Returns false if no un-loaded landmarks are within pre-warm distance.
    /// </summary>
    public bool TryGetNextPrewarmChunkToLoad(out ChunkCoord prewarmChunk)
    {
        while (_prewarmIndex < _prewarmList.Count)
        {
            prewarmChunk = _prewarmList[_prewarmIndex++];
            if (!_loadedChunks.Contains(prewarmChunk))
            {
                return true;
            }
        }

        prewarmChunk = default;
        return false;
    }

    /// <summary>
    /// Registers a batch of pre-scanned landmark chunks (e.g. from Chimera Seed Cartographer manifest).
    /// Enables predictive pre-caching and Far-LOD horizon silhouette construction.
    /// </summary>
    public void RegisterLandmarks(ReadOnlySpan<LandmarkChunkEntry> landmarks)
    {
        for (int i = 0; i < landmarks.Length; i++)
        {
            RegisterLandmark(in landmarks[i]);
        }
    }

    /// <summary>
    /// Registers a single landmark chunk into the predictive pre-cache index.
    /// </summary>
    public void RegisterLandmark(in LandmarkChunkEntry landmark)
    {
        var coord = landmark.ToChunkCoord();
        _landmarkLookup[coord] = landmark;
    }

    /// <summary>
    /// Attempts to retrieve registered landmark metadata for a given chunk coordinate.
    /// </summary>
    public bool TryGetLandmark(ChunkCoord coord, out LandmarkChunkEntry landmark) =>
        _landmarkLookup.TryGetValue(coord, out landmark);

    /// <summary>
    /// Checks whether a given chunk coordinate contains a registered geological landmark formation.
    /// </summary>
    public bool IsLandmarkChunk(ChunkCoord coord) => _landmarkLookup.ContainsKey(coord);

    /// <summary>
    /// Clears all registered landmarks from the streamer.
    /// </summary>
    public void ClearLandmarks()
    {
        _landmarkLookup.Clear();
        _prewarmList.Clear();
        _prewarmIndex = 0;
    }

    /// <summary>
    /// Recipe 7 (Wave 2 Emergent Unification): Evaluates the continuous blue-noise repulsive potential
    /// Phi_landmark(x) = sum_j(R_j^2 / (||x - x_j||^2 + eps)) + gamma * ||grad h(x)||^2
    /// in chunk coordinates with zero heap allocations.
    /// </summary>
    public static float EvaluateBlueNoiseLandmarkPotential(
        float candidateChunkX,
        float candidateChunkZ,
        ReadOnlySpan<LandmarkChunkEntry> existingLandmarks,
        float exclusionRadiusChunks = 3.0f,
        float slopeGradientSq = 0.0f,
        float slopePenaltyGamma = 0.35f)
    {
        const float eps = 1e-4f;
        float rSq = exclusionRadiusChunks * exclusionRadiusChunks;
        float phi = slopePenaltyGamma * MathF.Max(0.0f, slopeGradientSq);

        for (int i = 0; i < existingLandmarks.Length; i++)
        {
            float dx = candidateChunkX - existingLandmarks[i].ChunkX;
            float dz = candidateChunkZ - existingLandmarks[i].ChunkZ;
            float distSq = (dx * dx) + (dz * dz);
            phi += rSq / (distSq + eps);
        }

        return phi;
    }

    /// <summary>
    /// Recipe 7: Evaluates the continuous blue-noise repulsive potential against all landmarks
    /// currently registered in this streamer (0-byte steady-state GC).
    /// </summary>
    public float EvaluateRegisteredLandmarkPotential(
        float candidateChunkX,
        float candidateChunkZ,
        float exclusionRadiusChunks = 3.0f,
        float slopeGradientSq = 0.0f,
        float slopePenaltyGamma = 0.35f)
    {
        const float eps = 1e-4f;
        float rSq = exclusionRadiusChunks * exclusionRadiusChunks;
        float phi = slopePenaltyGamma * MathF.Max(0.0f, slopeGradientSq);

        foreach (var pair in _landmarkLookup)
        {
            var lm = pair.Value;
            float dx = candidateChunkX - lm.ChunkX;
            float dz = candidateChunkZ - lm.ChunkZ;
            float distSq = (dx * dx) + (dz * dz);
            phi += rSq / (distSq + eps);
        }

        return phi;
    }

    /// <summary>
    /// Recipe 7: Registers <paramref name="candidate"/> only if its continuous blue-noise repulsive
    /// potential stays below <paramref name="maxPotentialThreshold"/>, eliminating ridge/gorge landmark
    /// clustering without ad-hoc grid exclusion tables (0-byte steady-state GC).
    /// </summary>
    public bool TryRegisterDeClusteredLandmark(
        in LandmarkChunkEntry candidate,
        float exclusionRadiusChunks = 3.0f,
        float maxPotentialThreshold = 1.25f,
        float slopeGradientSq = 0.0f,
        float slopePenaltyGamma = 0.35f)
    {
        float phi = EvaluateRegisteredLandmarkPotential(
            candidate.ChunkX,
            candidate.ChunkZ,
            exclusionRadiusChunks,
            slopeGradientSq,
            slopePenaltyGamma);

        if (phi > maxPotentialThreshold)
            return false;

        RegisterLandmark(in candidate);
        return true;
    }

    /// <summary>
    /// Recipe 7: Deterministically de-clusters a batch of candidate landmarks into <paramref name="outputBuffer"/>
    /// using SplitMix64 tie-breaking and continuous blue-noise repulsive potential relaxation (0-byte GC).
    /// </summary>
    public static int ResolveBlueNoiseDeClusteredCandidates(
        ReadOnlySpan<LandmarkChunkEntry> rawCandidates,
        Span<LandmarkChunkEntry> outputBuffer,
        ulong seed,
        float exclusionRadiusChunks = 3.0f,
        float maxPotentialThreshold = 1.25f)
    {
        int accepted = 0;
        int n = rawCandidates.Length;
        if (n == 0 || outputBuffer.Length == 0)
            return 0;

        // Deterministic SplitMix64 stride so traversal order is seed-derived without allocating an index array
        ulong mixed = SplitMix64(seed ^ (ulong)n);
        int startIdx = (int)(mixed % (ulong)n);
        int stride = n <= 1 ? 1 : FindCoprimeStride(n, (int)((mixed >> 32) % (ulong)n));

        for (int step = 0; step < n && accepted < outputBuffer.Length; step++)
        {
            int idx = (startIdx + (step * stride)) % n;
            ref readonly var cand = ref rawCandidates[idx];

            float phi = EvaluateBlueNoiseLandmarkPotential(
                cand.ChunkX,
                cand.ChunkZ,
                outputBuffer.Slice(0, accepted),
                exclusionRadiusChunks);

            if (phi <= maxPotentialThreshold)
            {
                outputBuffer[accepted++] = cand;
            }
        }

        return accepted;
    }

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    private static int FindCoprimeStride(int n, int candidate)
    {
        int s = Math.Max(1, candidate | 1);
        while (Gcd(s, n) != 1)
            s++;
        return s;
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0)
        {
            int t = a % b;
            a = b;
            b = t;
        }
        return a;
    }
}
