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
    private readonly Dictionary<ChunkCoord, LandmarkChunkEntry> _landmarkLookup;
    private readonly List<ChunkCoord> _prewarmList;
    private readonly Comparison<ChunkCoord> _loadDistanceComparison;
    private int _pendingLoadIndex;
    private int _prewarmIndex;

    public ChunkCoord CurrentCenter { get; private set; }
    public int LoadedCount => _loadedChunks.Count;
    public int PendingLoadCount => Math.Max(0, _pendingLoadList.Count - _pendingLoadIndex);
    public int PendingUnloadCount => _unloadQueue.Count;
    public int LandmarkCount => _landmarkLookup.Count;
    public int PendingPrewarmCount => Math.Max(0, _prewarmList.Count - _prewarmIndex);

    public VoxelChunkStreamer(WorldConfig config)
    {
        _config = config;
        CurrentCenter = new ChunkCoord(int.MinValue, int.MinValue, int.MinValue);

        int r = _config.RenderDistanceChunks;
        int rSq = r * r;
        int cavernRadius = Math.Max(3, (int)(r * 0.65f));
        int cavernRadiusSq = cavernRadius * cavernRadius;
        int skyRadius = Math.Max(3, (int)(r * 0.70f));
        int skyRadiusSq = skyRadius * skyRadius;

        // Precompute all relative (dx, dy, dz) offsets within render distance.
        // Surface bedrock, deep valleys, subterranean mantle, mountain peaks, and Pandora sky islands (cy = -6 to 14)
        // are all streamed together column-by-column out to full render distance.
        // Column-first ordering (horizDistSq * 100) ensures entire vertical columns load consecutively
        // from bedrock to sky, guaranteeing zero missing terrain foundations, no floating mountain slabs,
        // no severed peaks, and continuous vista horizons.
        var offsetsList = new List<RelativeChunkOffset>();
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                int horizDistSq = (dx * dx) + (dz * dz);
                if (horizDistSq <= rSq)
                {
                    for (int cy = -6; cy <= 14; cy++)
                    {
                        int metric = (horizDistSq * 100) + Math.Abs(cy - 4);
                        offsetsList.Add(new RelativeChunkOffset(dx, cy, dz, metric));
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
        _landmarkLookup = new Dictionary<ChunkCoord, LandmarkChunkEntry>(64);
        _prewarmList = new List<ChunkCoord>(64);

        _loadDistanceComparison = (a, b) =>
        {
            int dxa = a.X - CurrentCenter.X;
            int dza = a.Z - CurrentCenter.Z;
            int dya = a.Y - CurrentCenter.Y;
            int da = (dxa * dxa) + (dza * dza) + (dya * dya * 3);

            int dxb = b.X - CurrentCenter.X;
            int dzb = b.Z - CurrentCenter.Z;
            int dyb = b.Y - CurrentCenter.Y;
            int db = (dxb * dxb) + (dzb * dzb) + (dyb * dyb * 3);

            return da.CompareTo(db);
        };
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

        // 2. Populate pending load list in distance order (nearest to player 3D eye-level first)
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

        _pendingLoadList.Sort(_loadDistanceComparison);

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
