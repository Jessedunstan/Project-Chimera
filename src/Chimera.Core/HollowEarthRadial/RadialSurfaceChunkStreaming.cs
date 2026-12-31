using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Unmanaged configuration for tangential surface-spread chunk streaming on the 360-degree Hollow Earth sphere.
/// Prioritizes a wide tangential surface disc along <see cref="HollowSphereConfig.InnerRadius"/> with a thin
/// radial crust depth band when on or flying above the surface, expanding depth locally only when underground.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RadialSurfaceStreamConfig : IEquatable<RadialSurfaceStreamConfig>
{
    public readonly int TangentialRadiusChunks;
    public readonly int SurfaceDepthChunks;
    public readonly int UndergroundDepthExpandChunks;
    public readonly float UndergroundEntryDepthMeters;
    public readonly int MaxChunks;

    public static RadialSurfaceStreamConfig Default => new(
        tangentialRadiusChunks: 6,
        surfaceDepthChunks: 4,
        undergroundDepthExpandChunks: 3,
        undergroundEntryDepthMeters: 4.0f,
        maxChunks: 512);

    public RadialSurfaceStreamConfig(
        int tangentialRadiusChunks = 6,
        int surfaceDepthChunks = 4,
        int undergroundDepthExpandChunks = 3,
        float undergroundEntryDepthMeters = 4.0f,
        int maxChunks = 512)
    {
        TangentialRadiusChunks = Math.Clamp(tangentialRadiusChunks, 2, 12);
        SurfaceDepthChunks = Math.Clamp(surfaceDepthChunks, 1, 6);
        UndergroundDepthExpandChunks = Math.Clamp(undergroundDepthExpandChunks, 1, 6);
        UndergroundEntryDepthMeters = Math.Clamp(undergroundEntryDepthMeters, 1.0f, 32.0f);
        MaxChunks = Math.Clamp(maxChunks, 16, 2048);
    }

    public bool Equals(RadialSurfaceStreamConfig other) =>
        TangentialRadiusChunks == other.TangentialRadiusChunks &&
        SurfaceDepthChunks == other.SurfaceDepthChunks &&
        UndergroundDepthExpandChunks == other.UndergroundDepthExpandChunks &&
        UndergroundEntryDepthMeters.Equals(other.UndergroundEntryDepthMeters) &&
        MaxChunks == other.MaxChunks;

    public override bool Equals(object? obj) => obj is RadialSurfaceStreamConfig other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(
        TangentialRadiusChunks,
        SurfaceDepthChunks,
        UndergroundDepthExpandChunks,
        UndergroundEntryDepthMeters,
        MaxChunks);
}

/// <summary>
/// Pure C# zero-steady-state-GC tangential surface-shell chunk priority planner for Hollow Earth.
/// Projects any player/camera position (including high-altitude flight near Dragon Sun) onto the
/// spherical interior surface and enumerates chunks in priority order across a wide tangential surface disc
/// with a thin radial crust depth band, expanding depth locally only when descending underground.
/// Supports velocity-predictive forward tangent cone biasing during high-speed flight.
/// </summary>
public sealed class RadialSurfaceChunkPlanner
{
    private const float ChunkSizeMeters = VoxelChunk.SizeX;
    private const float TangentialSampleStepMeters = 6.0f;
    private const float RadialSampleStepMeters = 4.0f;
    private const float LookaheadMinSpeedMs = 8.0f;
    private const float LookaheadFullSpeedMs = RadialFlyingMount.DefaultFlightSpeed;

    private readonly ChunkCoord[] _seenKeys;
    private readonly int[] _seenGen;
    private readonly int _seenMask;
    private readonly int _seenMaxEntries;
    private readonly int _seenRejectedLimit;
    private int _seenGeneration;
    private int _seenCount;

    private readonly ChunkCoord[] _candidates;
    private readonly float[] _priorities;

    public RadialSurfaceChunkPlanner(int capacity = 2048)
    {
        int cap = Math.Max(64, capacity);
        int minTable = Math.Max(cap * 16, 16384);
        int tableSize = (int)BitOperations.RoundUpToPowerOf2((uint)minTable);

        _seenKeys = new ChunkCoord[tableSize];
        _seenGen = new int[tableSize];
        _seenMask = tableSize - 1;
        _seenMaxEntries = (tableSize * 3) / 4;
        _seenRejectedLimit = _seenMaxEntries - cap;
        _seenGeneration = 1;
        _seenCount = 0;

        _candidates = new ChunkCoord[cap];
        _priorities = new float[cap];
    }

    /// <summary>
    /// Collects and sorts surface-spread chunk coordinates into <paramref name="destination"/>
    /// with 0-byte steady-state heap allocations. When <paramref name="hasActivePlanetoid"/> is true,
    /// chunks intersecting the active Floating Planetoid retention sphere are always retained and prioritized
    /// so planetoid terrain never unloads underneath floating flora or the player.
    /// When <paramref name="velocity"/> exceeds <see cref="LookaheadMinSpeedMs"/>, priority is biased toward
    /// the forward tangent flight cone so chunks ahead load before the camera arrives.
    /// </summary>
    public int CollectPrioritizedSurfaceChunks(
        in HollowSphereConfig config,
        Vector3 playerPosition,
        Span<ChunkCoord> destination,
        in RadialSurfaceStreamConfig streamConfig = default,
        bool hasActivePlanetoid = false,
        Vector3 planetoidCenter = default,
        float planetoidRetentionRadius = 0.0f,
        Vector3 velocity = default)
    {
        if (destination.IsEmpty)
        {
            return 0;
        }

        RadialSurfaceStreamConfig cfg = streamConfig.TangentialRadiusChunks > 0
            ? streamConfig
            : RadialSurfaceStreamConfig.Default;

        Vector3 offset = playerPosition - config.SphereCenter;
        float playerR = offset.Length();
        Vector3 radialDir = playerR > 1e-4f ? offset / playerR : -Vector3.UnitY;
        float playerSurfaceR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, radialDir);
        float playerDepthIntoCrust = playerR - playerSurfaceR;
        bool isUnderground = playerDepthIntoCrust > cfg.UndergroundEntryDepthMeters;

        int tangRadiusChunks = isUnderground
            ? Math.Min(cfg.TangentialRadiusChunks, 4)
            : cfg.TangentialRadiusChunks;

        float minDepthM;
        float maxDepthM;
        if (!isUnderground)
        {
            // Surface & high-altitude flight mode: radial band hugging the inner crust surface,
            // guaranteed >= 60m deep so 52m-deep cave entrance arch throats (portalVoidSdf) mesh cleanly.
            minDepthM = -4.0f;
            maxDepthM = MathF.Max(60.0f, (cfg.SurfaceDepthChunks * ChunkSizeMeters) - 2.0f);
        }
        else
        {
            // Underground mining/cavern mode: expand radial band locally around player's depth.
            float expandM = cfg.UndergroundDepthExpandChunks * ChunkSizeMeters;
            minDepthM = MathF.Max(-4.0f, playerDepthIntoCrust - expandM);
            maxDepthM = MathF.Min(config.OuterRadius - playerSurfaceR + 2.0f, playerDepthIntoCrust + expandM);
        }

        BuildPoleSafeTangentBasis(radialDir, out Vector3 tanU, out Vector3 tanV);
        ComputeLookaheadBasis(radialDir, velocity, out Vector3 forwardTanDir, out float lookaheadStrength);

        ClearSeen();
        int count = 0;

        if (hasActivePlanetoid && float.IsFinite(planetoidRetentionRadius) && planetoidRetentionRadius > 0.0f)
        {
            float safePlanetR = Math.Clamp(planetoidRetentionRadius, 8.0f, 256.0f);
            float safePlanetRSq = safePlanetR * safePlanetR;
            bool playerOnPlanetoid = Vector3.DistanceSquared(playerPosition, planetoidCenter) <=
                                     (safePlanetR + 96.0f) * (safePlanetR + 96.0f);

            int minCx = (int)MathF.Floor((planetoidCenter.X - safePlanetR) / ChunkSizeMeters);
            int maxCx = (int)MathF.Floor((planetoidCenter.X + safePlanetR) / ChunkSizeMeters);
            int minCy = (int)MathF.Floor((planetoidCenter.Y - safePlanetR) / ChunkSizeMeters);
            int maxCy = (int)MathF.Floor((planetoidCenter.Y + safePlanetR) / ChunkSizeMeters);
            int minCz = (int)MathF.Floor((planetoidCenter.Z - safePlanetR) / ChunkSizeMeters);
            int maxCz = (int)MathF.Floor((planetoidCenter.Z + safePlanetR) / ChunkSizeMeters);

            for (int cz = minCz; cz <= maxCz && count < _candidates.Length; cz++)
            {
                float z0 = cz * ChunkSizeMeters;
                float z1 = z0 + ChunkSizeMeters;
                for (int cy = minCy; cy <= maxCy && count < _candidates.Length; cy++)
                {
                    float y0 = cy * ChunkSizeMeters;
                    float y1 = y0 + ChunkSizeMeters;
                    for (int cx = minCx; cx <= maxCx && count < _candidates.Length; cx++)
                    {
                        float x0 = cx * ChunkSizeMeters;
                        float x1 = x0 + ChunkSizeMeters;
                        Vector3 closest = new(
                            Math.Clamp(planetoidCenter.X, x0, x1),
                            Math.Clamp(planetoidCenter.Y, y0, y1),
                            Math.Clamp(planetoidCenter.Z, z0, z1));
                        float distSqToCenter = Vector3.DistanceSquared(closest, planetoidCenter);
                        if (distSqToCenter > safePlanetRSq)
                        {
                            continue;
                        }

                        var coord = new ChunkCoord(cx, cy, cz);
                        if (!TryMarkSeen(coord))
                        {
                            continue;
                        }

                        Vector3 chunkCenter = new(x0 + (ChunkSizeMeters * 0.5f), y0 + (ChunkSizeMeters * 0.5f), z0 + (ChunkSizeMeters * 0.5f));
                        float playerChunkDistSq = Vector3.DistanceSquared(chunkCenter, playerPosition) / (ChunkSizeMeters * ChunkSizeMeters);
                        float planetPriority = playerOnPlanetoid
                            ? -10000.0f + playerChunkDistSq
                            : -100.0f + (distSqToCenter / (ChunkSizeMeters * ChunkSizeMeters));

                        _candidates[count] = coord;
                        _priorities[count] = planetPriority;
                        count++;
                    }
                }
            }
        }

        float maxTangMeters = tangRadiusChunks * ChunkSizeMeters;
        float maxTangMetersSq = maxTangMeters * maxTangMeters;
        int tangSteps = (int)MathF.Ceiling(maxTangMeters / TangentialSampleStepMeters);
        float projRefR = MathF.Max(16.0f, playerSurfaceR);
        float playerSurfaceRChunks = projRefR / ChunkSizeMeters;
        int surfaceStart = count;

        for (int dv = -tangSteps; dv <= tangSteps && count < _candidates.Length; dv++)
        {
            float mv = dv * TangentialSampleStepMeters;
            for (int du = -tangSteps; du <= tangSteps && count < _candidates.Length; du++)
            {
                float mu = du * TangentialSampleStepMeters;
                if ((mu * mu) + (mv * mv) > maxTangMetersSq)
                {
                    continue;
                }

                Vector3 projectedPos = (radialDir * projRefR) + (tanU * mu) + (tanV * mv);
                float projLenSq = projectedPos.LengthSquared();
                Vector3 sampleDir = projLenSq > 1e-8f ? projectedPos / MathF.Sqrt(projLenSq) : radialDir;

                float rawSurfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, sampleDir);
                float localSurfR = config.InnerRadius >= 100.0f
                    ? MathF.Min(rawSurfR, config.InnerRadius + 0.35f)
                    : rawSurfR;
                for (float d = minDepthM; d <= maxDepthM + 0.01f && count < _candidates.Length; d += RadialSampleStepMeters)
                {
                    float clampedD = MathF.Min(d, maxDepthM);
                    float sampleR = MathF.Max(2.0f, localSurfR + clampedD);
                    Vector3 worldPos = config.SphereCenter + (sampleDir * sampleR);
                    ChunkCoord coord = VoxelWorld.WorldToChunk(
                        (int)MathF.Floor(worldPos.X),
                        (int)MathF.Floor(worldPos.Y),
                        (int)MathF.Floor(worldPos.Z),
                        out _, out _, out _);

                    if (IsSeen(coord))
                    {
                        continue;
                    }

                    if (!IsChunkInSurfaceSpreadRange(
                            in config,
                            playerPosition,
                            coord,
                            in cfg,
                            hasActivePlanetoid,
                            planetoidCenter,
                            planetoidRetentionRadius))
                    {
                        if (_seenCount < _seenRejectedLimit)
                        {
                            TryMarkSeen(coord);
                        }
                        continue;
                    }

                    if (!TryMarkSeen(coord))
                    {
                        continue;
                    }

                    float priority = ComputeChunkPriority(
                        in config,
                        coord,
                        radialDir,
                        playerSurfaceRChunks,
                        playerR,
                        isUnderground,
                        forwardTanDir,
                        lookaheadStrength);
                    _candidates[count] = coord;
                    _priorities[count] = priority;
                    count++;
                }
            }
        }

        // Expand 3x3x3 neighbors around primary surface samples so steep cliffs and valleys are never skipped.
        int primaryCount = count;
        for (int i = surfaceStart; i < primaryCount && count < _candidates.Length; i++)
        {
            ChunkCoord baseCoord = _candidates[i];
            for (int dz = -1; dz <= 1 && count < _candidates.Length; dz++)
            {
                for (int dy = -1; dy <= 1 && count < _candidates.Length; dy++)
                {
                    for (int dx = -1; dx <= 1 && count < _candidates.Length; dx++)
                    {
                        if (dx == 0 && dy == 0 && dz == 0)
                        {
                            continue;
                        }

                        ChunkCoord neighbor = baseCoord.Step(dx, dy, dz);
                        if (IsSeen(neighbor))
                        {
                            continue;
                        }

                        if (!IsChunkInSurfaceSpreadRange(
                                in config,
                                playerPosition,
                                neighbor,
                                in cfg,
                                hasActivePlanetoid,
                                planetoidCenter,
                                planetoidRetentionRadius))
                        {
                            if (_seenCount < _seenRejectedLimit)
                            {
                                TryMarkSeen(neighbor);
                            }
                            continue;
                        }

                        if (!isUnderground)
                        {
                            Vector3 nCenter = new(
                                (neighbor.X * ChunkSizeMeters) + (ChunkSizeMeters * 0.5f),
                                (neighbor.Y * ChunkSizeMeters) + (ChunkSizeMeters * 0.5f),
                                (neighbor.Z * ChunkSizeMeters) + (ChunkSizeMeters * 0.5f));
                            Vector3 nOff = nCenter - config.SphereCenter;
                            float nR = nOff.Length();
                            Vector3 nDir = nR > 1e-4f ? nOff / nR : radialDir;
                            float nSurfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, nDir);
                            float nDepthChunks = (nR - nSurfR) / ChunkSizeMeters;
                            float maxDepthChunks = MathF.Max(4.0f, cfg.SurfaceDepthChunks + 0.45f);
                            if (nDepthChunks < -1.0f || nDepthChunks > maxDepthChunks)
                            {
                                if (_seenCount < _seenRejectedLimit)
                                {
                                    TryMarkSeen(neighbor);
                                }
                                continue;
                            }
                        }

                        if (!TryMarkSeen(neighbor))
                        {
                            continue;
                        }

                        _candidates[count] = neighbor;
                        _priorities[count] = ComputeChunkPriority(
                            in config,
                            neighbor,
                            radialDir,
                            playerSurfaceRChunks,
                            playerR,
                            isUnderground,
                            forwardTanDir,
                            lookaheadStrength);
                        count++;
                    }
                }
            }
        }

        if (count > 1)
        {
            QuickSortCandidates(0, count - 1);
        }

        int limit = Math.Min(count, Math.Min(destination.Length, cfg.MaxChunks));
        for (int i = 0; i < limit; i++)
        {
            destination[i] = _candidates[i];
        }

        return limit;
    }

    /// <summary>
    /// Returns true if <paramref name="coord"/> falls inside the active tangential surface-spread shell
    /// (or expanded local cavern band when underground), or intersects the active Floating Planetoid retention sphere.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsChunkInSurfaceSpreadRange(
        in HollowSphereConfig config,
        Vector3 playerPosition,
        ChunkCoord coord,
        in RadialSurfaceStreamConfig streamConfig = default,
        bool hasActivePlanetoid = false,
        Vector3 planetoidCenter = default,
        float planetoidRetentionRadius = 0.0f)
    {
        if (hasActivePlanetoid && float.IsFinite(planetoidRetentionRadius) && planetoidRetentionRadius > 0.0f)
        {
            float safePlanetR = Math.Clamp(planetoidRetentionRadius, 8.0f, 256.0f);
            float x0 = coord.X * ChunkSizeMeters;
            float y0 = coord.Y * ChunkSizeMeters;
            float z0 = coord.Z * ChunkSizeMeters;
            Vector3 closest = new(
                Math.Clamp(planetoidCenter.X, x0, x0 + ChunkSizeMeters),
                Math.Clamp(planetoidCenter.Y, y0, y0 + ChunkSizeMeters),
                Math.Clamp(planetoidCenter.Z, z0, z0 + ChunkSizeMeters));
            if (Vector3.DistanceSquared(closest, planetoidCenter) <= safePlanetR * safePlanetR)
            {
                return true;
            }
        }

        RadialSurfaceStreamConfig cfg = streamConfig.TangentialRadiusChunks > 0
            ? streamConfig
            : RadialSurfaceStreamConfig.Default;

        Vector3 playerOffset = playerPosition - config.SphereCenter;
        float playerR = playerOffset.Length();
        Vector3 playerDir = playerR > 1e-4f ? playerOffset / playerR : -Vector3.UnitY;
        float playerSurfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, playerDir);
        bool isUnderground = (playerR - playerSurfR) > cfg.UndergroundEntryDepthMeters;

        Vector3 chunkCenter = new(
            (coord.X * ChunkSizeMeters) + (ChunkSizeMeters * 0.5f),
            (coord.Y * ChunkSizeMeters) + (ChunkSizeMeters * 0.5f),
            (coord.Z * ChunkSizeMeters) + (ChunkSizeMeters * 0.5f));
        Vector3 chunkOffset = chunkCenter - config.SphereCenter;
        float chunkR = chunkOffset.Length();
        Vector3 chunkDir = chunkR > 1e-4f ? chunkOffset / chunkR : playerDir;

        float tangRadiusChunks = isUnderground ? Math.Min(cfg.TangentialRadiusChunks, 4) : cfg.TangentialRadiusChunks;
        float tangDistChunks = ((chunkDir - playerDir) * (playerSurfR / ChunkSizeMeters)).Length();
        if (tangDistChunks > tangRadiusChunks + 1.0f)
        {
            return false;
        }

        float rawChunkSurfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, chunkDir);
        float chunkSurfR = config.InnerRadius >= 100.0f
            ? MathF.Min(rawChunkSurfR, config.InnerRadius + 0.35f)
            : rawChunkSurfR;
        if (!isUnderground)
        {
            float depthChunks = (chunkR - chunkSurfR) / ChunkSizeMeters;
            float maxDepthChunks = MathF.Max(4.0f, cfg.SurfaceDepthChunks + 0.75f);
            return depthChunks >= -1.0f && depthChunks <= maxDepthChunks;
        }

        float distFromPlayerDepthChunks = MathF.Abs(chunkR - playerR) / ChunkSizeMeters;
        return distFromPlayerDepthChunks <= cfg.UndergroundDepthExpandChunks + 1.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ClearSeen()
    {
        _seenCount = 0;
        if (_seenGeneration == int.MaxValue)
        {
            Array.Clear(_seenGen);
            _seenGeneration = 1;
        }
        else
        {
            _seenGeneration++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint HashCoord(ChunkCoord c)
    {
        unchecked
        {
            uint h = (uint)c.X * 73856093u;
            h ^= (uint)c.Y * 19349663u;
            h ^= (uint)c.Z * 83492791u;
            h ^= h >> 16;
            h *= 0x85ebca6bu;
            h ^= h >> 13;
            return h;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSeen(ChunkCoord coord)
    {
        uint idx = HashCoord(coord) & (uint)_seenMask;
        int gen = _seenGeneration;
        while (_seenGen[idx] == gen)
        {
            if (_seenKeys[idx].Equals(coord))
            {
                return true;
            }
            idx = (idx + 1u) & (uint)_seenMask;
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryMarkSeen(ChunkCoord coord)
    {
        uint idx = HashCoord(coord) & (uint)_seenMask;
        int gen = _seenGeneration;
        while (_seenGen[idx] == gen)
        {
            if (_seenKeys[idx].Equals(coord))
            {
                return false;
            }
            idx = (idx + 1u) & (uint)_seenMask;
        }

        if (_seenCount >= _seenMaxEntries)
        {
            return false;
        }

        _seenGen[idx] = gen;
        _seenKeys[idx] = coord;
        _seenCount++;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ComputeLookaheadBasis(
        Vector3 radialDir,
        Vector3 velocity,
        out Vector3 forwardTanDir,
        out float lookaheadStrength)
    {
        if (!float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y) || !float.IsFinite(velocity.Z))
        {
            forwardTanDir = Vector3.Zero;
            lookaheadStrength = 0.0f;
            return;
        }

        Vector3 tanVel = velocity - (radialDir * Vector3.Dot(velocity, radialDir));
        float tanSpeedSq = tanVel.LengthSquared();
        if (tanSpeedSq <= LookaheadMinSpeedMs * LookaheadMinSpeedMs)
        {
            forwardTanDir = Vector3.Zero;
            lookaheadStrength = 0.0f;
            return;
        }

        float tanSpeed = MathF.Sqrt(tanSpeedSq);
        forwardTanDir = tanVel / tanSpeed;
        lookaheadStrength = Math.Clamp(
            (tanSpeed - LookaheadMinSpeedMs) / (LookaheadFullSpeedMs - LookaheadMinSpeedMs),
            0.0f,
            1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeChunkPriority(
        in HollowSphereConfig config,
        ChunkCoord coord,
        Vector3 playerDir,
        float playerSurfaceRChunks,
        float playerR,
        bool isUnderground,
        Vector3 forwardTanDir,
        float lookaheadStrength)
    {
        Vector3 chunkCenter = new(
            (coord.X * ChunkSizeMeters) + (ChunkSizeMeters * 0.5f),
            (coord.Y * ChunkSizeMeters) + (ChunkSizeMeters * 0.5f),
            (coord.Z * ChunkSizeMeters) + (ChunkSizeMeters * 0.5f));
        Vector3 cOff = chunkCenter - config.SphereCenter;
        float cR = cOff.Length();
        Vector3 cDir = cR > 1e-4f ? cOff / cR : playerDir;

        Vector3 tangDeltaChunks = (cDir - playerDir) * playerSurfaceRChunks;
        float tangDistSq = tangDeltaChunks.LengthSquared();
        if (lookaheadStrength > 0.0f && tangDistSq > 1e-4f)
        {
            float tangDist = MathF.Sqrt(tangDistSq);
            float forwardAlign = Math.Clamp(Vector3.Dot(tangDeltaChunks, forwardTanDir) / tangDist, -1.0f, 1.0f);
            float forwardCone = Math.Clamp((forwardAlign - 0.15f) / 0.85f, 0.0f, 1.0f);
            float rearCone = Math.Clamp(-forwardAlign, 0.0f, 1.0f);
            float scale = 1.0f - (0.55f * lookaheadStrength * forwardCone) + (0.50f * lookaheadStrength * rearCone);
            float weightedDist = tangDist * scale;
            tangDistSq = weightedDist * weightedDist;
        }

        if (!isUnderground)
        {
            float localSurfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, cDir);
            float depthChunks = MathF.Max(0.0f, (cR - localSurfR) / ChunkSizeMeters);
            float inwardAirChunks = MathF.Max(0.0f, (localSurfR - cR) / ChunkSizeMeters);
            // Prioritize the 1-chunk surface skin across the entire tangential disc before deeper layers.
            float radialPenalty = depthChunks <= 1.15f
                ? (depthChunks * 0.25f) + (inwardAirChunks * 0.5f)
                : (depthChunks * 120.0f);
            return tangDistSq + radialPenalty;
        }

        float depthDeltaChunks = MathF.Abs(cR - playerR) / ChunkSizeMeters;
        return tangDistSq + (depthDeltaChunks * depthDeltaChunks * 2.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void BuildPoleSafeTangentBasis(Vector3 normal, out Vector3 tangentU, out Vector3 tangentV)
    {
        float ax = MathF.Abs(normal.X);
        float ay = MathF.Abs(normal.Y);
        float az = MathF.Abs(normal.Z);

        Vector3 seedAxis = (ax <= ay && ax <= az)
            ? Vector3.UnitX
            : (ay <= az ? Vector3.UnitY : Vector3.UnitZ);

        tangentU = Vector3.Normalize(Vector3.Cross(seedAxis, normal));
        tangentV = Vector3.Normalize(Vector3.Cross(normal, tangentU));
    }

    private void QuickSortCandidates(int left, int right)
    {
        while (left < right)
        {
            if (right - left <= 16)
            {
                for (int i = left + 1; i <= right; i++)
                {
                    ChunkCoord keyCoord = _candidates[i];
                    float keyPrio = _priorities[i];
                    int j = i - 1;
                    while (j >= left && _priorities[j] > keyPrio)
                    {
                        _candidates[j + 1] = _candidates[j];
                        _priorities[j + 1] = _priorities[j];
                        j--;
                    }
                    _candidates[j + 1] = keyCoord;
                    _priorities[j + 1] = keyPrio;
                }
                return;
            }

            int mid = left + ((right - left) >> 1);
            float pivot = _priorities[mid];
            int iPtr = left;
            int jPtr = right;

            while (iPtr <= jPtr)
            {
                while (_priorities[iPtr] < pivot) iPtr++;
                while (_priorities[jPtr] > pivot) jPtr--;
                if (iPtr <= jPtr)
                {
                    (_candidates[iPtr], _candidates[jPtr]) = (_candidates[jPtr], _candidates[iPtr]);
                    (_priorities[iPtr], _priorities[jPtr]) = (_priorities[jPtr], _priorities[iPtr]);
                    iPtr++;
                    jPtr--;
                }
            }

            if (jPtr - left < right - iPtr)
            {
                if (left < jPtr) QuickSortCandidates(left, jPtr);
                left = iPtr;
            }
            else
            {
                if (iPtr < right) QuickSortCandidates(iPtr, right);
                right = jPtr;
            }
        }
    }
}
