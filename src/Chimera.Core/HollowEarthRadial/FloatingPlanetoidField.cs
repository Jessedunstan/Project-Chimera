using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Unmanaged descriptor for a destructible spherical planetoid suspended inside the Hollow Earth cavity.
/// Pure C# (<see cref="System.Numerics"/> only); zero heap references.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct FloatingPlanetoidEntry : IEquatable<FloatingPlanetoidEntry>
{
    public readonly PlanetoidConfig Config;
    public readonly Vector3 Center;
    public readonly float GravityInfluenceRadius;
    public readonly float TransitionBandWidth;
    public readonly float SurfaceGravityAccel;

    public float Radius => Config.Radius;
    public float EffectiveOuterRadius => Config.EffectiveOuterRadius;
    public float FullGravityRadius => MathF.Max(Config.Radius, GravityInfluenceRadius - TransitionBandWidth);

    public FloatingPlanetoidEntry(
        in PlanetoidConfig config,
        Vector3 center,
        float gravityInfluenceRadius,
        float transitionBandWidth = 18.0f,
        float surfaceGravityAccel = RadialGravityCollider.DefaultGravityAccel)
    {
        Config = config.SphereCenter.Equals(center) ? config : config.WithCenter(center);
        Center = center;

        float minInfluence = Config.EffectiveOuterRadius + 8.0f;
        GravityInfluenceRadius = float.IsFinite(gravityInfluenceRadius)
            ? MathF.Max(minInfluence, gravityInfluenceRadius)
            : Config.EffectiveOuterRadius + 36.0f;

        float maxBand = MathF.Max(1.0f, GravityInfluenceRadius - Config.Radius - 2.0f);
        TransitionBandWidth = float.IsFinite(transitionBandWidth)
            ? Math.Clamp(transitionBandWidth, 1.0f, maxBand)
            : MathF.Min(18.0f, maxBand);

        SurfaceGravityAccel = (float.IsFinite(surfaceGravityAccel) && surfaceGravityAccel > 0.0f)
            ? surfaceGravityAccel
            : RadialGravityCollider.DefaultGravityAccel;
    }

    public bool Equals(FloatingPlanetoidEntry other) =>
        Config.Equals(other.Config) &&
        Center.Equals(other.Center) &&
        GravityInfluenceRadius.Equals(other.GravityInfluenceRadius) &&
        TransitionBandWidth.Equals(other.TransitionBandWidth) &&
        SurfaceGravityAccel.Equals(other.SurfaceGravityAccel);

    public override bool Equals(object? obj) => obj is FloatingPlanetoidEntry other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Config, Center, GravityInfluenceRadius, TransitionBandWidth, SurfaceGravityAccel);
}

/// <summary>
/// Unmanaged summary receipt returned by <see cref="FloatingPlanetoidField.CarveChunkWithPlanetoids"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct CompositeChunkCarveReceipt
{
    public readonly ChunkCoord Coord;
    public readonly long HollowSolidVoxelCount;
    public readonly long PlanetoidSolidVoxelCount;
    public readonly long AirCavityVoxelCount;
    public readonly long ManaSeaVoxelCount;
    public readonly int IntersectingPlanetoidCount;

    public long TotalSolidVoxelCount => HollowSolidVoxelCount + PlanetoidSolidVoxelCount;

    public CompositeChunkCarveReceipt(
        ChunkCoord coord,
        long hollowSolidVoxelCount,
        long planetoidSolidVoxelCount,
        long airCavityVoxelCount,
        long manaSeaVoxelCount,
        int intersectingPlanetoidCount)
    {
        Coord = coord;
        HollowSolidVoxelCount = hollowSolidVoxelCount;
        PlanetoidSolidVoxelCount = planetoidSolidVoxelCount;
        AirCavityVoxelCount = airCavityVoxelCount;
        ManaSeaVoxelCount = manaSeaVoxelCount;
        IntersectingPlanetoidCount = intersectingPlanetoidCount;
    }
}

/// <summary>
/// Fixed-capacity unmanaged multi-well gravity &amp; composite SDF field for up to 24 destructible floating
/// planetoids suspended inside the Hollow Earth interior cavity.
/// Zero heap allocations; 0-byte steady-state GC in gravity, SDF, and chunk streaming queries.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FloatingPlanetoidField
{
    public const int MaxPlanetoids = 24;

    public Vector3 HollowCenter;
    private int _count;

    private FloatingPlanetoidEntry _e0;
    private FloatingPlanetoidEntry _e1;
    private FloatingPlanetoidEntry _e2;
    private FloatingPlanetoidEntry _e3;
    private FloatingPlanetoidEntry _e4;
    private FloatingPlanetoidEntry _e5;
    private FloatingPlanetoidEntry _e6;
    private FloatingPlanetoidEntry _e7;
    private FloatingPlanetoidEntry _e8;
    private FloatingPlanetoidEntry _e9;
    private FloatingPlanetoidEntry _e10;
    private FloatingPlanetoidEntry _e11;
    private FloatingPlanetoidEntry _e12;
    private FloatingPlanetoidEntry _e13;
    private FloatingPlanetoidEntry _e14;
    private FloatingPlanetoidEntry _e15;
    private FloatingPlanetoidEntry _e16;
    private FloatingPlanetoidEntry _e17;
    private FloatingPlanetoidEntry _e18;
    private FloatingPlanetoidEntry _e19;
    private FloatingPlanetoidEntry _e20;
    private FloatingPlanetoidEntry _e21;
    private FloatingPlanetoidEntry _e22;
    private FloatingPlanetoidEntry _e23;

    public readonly int Count => _count;

    public FloatingPlanetoidField(Vector3 hollowCenter)
    {
        HollowCenter = hollowCenter;
        _count = 0;
        _e0 = default;
        _e1 = default;
        _e2 = default;
        _e3 = default;
        _e4 = default;
        _e5 = default;
        _e6 = default;
        _e7 = default;
        _e8 = default;
        _e9 = default;
        _e10 = default;
        _e11 = default;
        _e12 = default;
        _e13 = default;
        _e14 = default;
        _e15 = default;
        _e16 = default;
        _e17 = default;
        _e18 = default;
        _e19 = default;
        _e20 = default;
        _e21 = default;
        _e22 = default;
        _e23 = default;
    }

    public FloatingPlanetoidField(Vector3 hollowCenter, ReadOnlySpan<FloatingPlanetoidEntry> entries)
        : this(hollowCenter)
    {
        int n = Math.Min(entries.Length, MaxPlanetoids);
        for (int i = 0; i < n; i++)
        {
            TryAdd(in entries[i]);
        }
    }

    public bool TryAdd(in FloatingPlanetoidEntry entry)
    {
        if (_count >= MaxPlanetoids)
        {
            return false;
        }

        switch (_count)
        {
            case 0: _e0 = entry; break;
            case 1: _e1 = entry; break;
            case 2: _e2 = entry; break;
            case 3: _e3 = entry; break;
            case 4: _e4 = entry; break;
            case 5: _e5 = entry; break;
            case 6: _e6 = entry; break;
            case 7: _e7 = entry; break;
            case 8: _e8 = entry; break;
            case 9: _e9 = entry; break;
            case 10: _e10 = entry; break;
            case 11: _e11 = entry; break;
            case 12: _e12 = entry; break;
            case 13: _e13 = entry; break;
            case 14: _e14 = entry; break;
            case 15: _e15 = entry; break;
            case 16: _e16 = entry; break;
            case 17: _e17 = entry; break;
            case 18: _e18 = entry; break;
            case 19: _e19 = entry; break;
            case 20: _e20 = entry; break;
            case 21: _e21 = entry; break;
            case 22: _e22 = entry; break;
            case 23: _e23 = entry; break;
            default: return false;
        }

        _count++;
        return true;
    }

    public readonly FloatingPlanetoidEntry GetEntry(int index)
    {
        if ((uint)index >= (uint)_count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return index switch
        {
            0 => _e0,
            1 => _e1,
            2 => _e2,
            3 => _e3,
            4 => _e4,
            5 => _e5,
            6 => _e6,
            7 => _e7,
            8 => _e8,
            9 => _e9,
            10 => _e10,
            11 => _e11,
            12 => _e12,
            13 => _e13,
            14 => _e14,
            15 => _e15,
            16 => _e16,
            17 => _e17,
            18 => _e18,
            19 => _e19,
            20 => _e20,
            21 => _e21,
            22 => _e22,
            23 => _e23,
            _ => default
        };
    }

    /// <summary>
    /// Creates the deterministic 4-planetoid cluster suspended inside the 420m Hollow Earth cavity
    /// at 170m–250m from the central Dragon Sun with radii 26m–42m, well clear of the 420m shell and each other.
    /// </summary>
    public static FloatingPlanetoidField CreateDefaultHollowEarthCluster(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 hollowCenter = default)
    {
        var field = new FloatingPlanetoidField(hollowCenter);
        ulong clusterSeed = HollowEarthSeedMirror.DeriveSubSeed(seed, "hollow_floating_planetoids"u8);

        // Tetrahedral directions guarantee >109 degrees angular separation in 3D space.
        ReadOnlySpan<Vector3> baseDirs =
        [
            Vector3.Normalize(new Vector3( 1.0f,  0.85f,  0.90f)),
            Vector3.Normalize(new Vector3( 0.95f, -0.90f, -0.85f)),
            Vector3.Normalize(new Vector3(-0.90f,  0.95f, -0.85f)),
            Vector3.Normalize(new Vector3(-0.95f, -0.80f,  0.95f))
        ];

        for (int i = 0; i < baseDirs.Length; i++)
        {
            clusterSeed = HollowEarthSeedMirror.SplitMix64(clusterSeed);
            ulong r0 = clusterSeed;
            clusterSeed = HollowEarthSeedMirror.SplitMix64(clusterSeed);
            ulong r1 = clusterSeed;

            float jx = (((r0 & 0xFFFFUL) / 65535.0f) * 2.0f - 1.0f) * 0.16f;
            float jy = ((((r0 >> 16) & 0xFFFFUL) / 65535.0f) * 2.0f - 1.0f) * 0.16f;
            float jz = ((((r0 >> 32) & 0xFFFFUL) / 65535.0f) * 2.0f - 1.0f) * 0.16f;
            Vector3 dir = Vector3.Normalize(baseDirs[i] + new Vector3(jx, jy, jz));

            float orbitDist = 172.0f + (((r1 & 0xFFFFUL) / 65535.0f) * 76.0f); // [172m, 248m]
            float radius = 26.0f + ((((r1 >> 16) & 0xFFFFUL) / 65535.0f) * 16.0f); // [26m, 42m]
            float influenceRadius = radius + 34.0f + ((((r1 >> 32) & 0xFFFFUL) / 65535.0f) * 8.0f); // [60m, 84m]
            float transitionBand = 18.0f;
            float gravAccel = RadialGravityCollider.DefaultGravityAccel * (0.90f + (0.20f * ((radius - 26.0f) / 16.0f)));

            Vector3 center = hollowCenter + (dir * orbitDist);
            ulong planetSeed = HollowEarthSeedMirror.DeriveSubSeed(seed ^ (ulong)(i + 1) * 0x9E3779B97F4A7C15UL, "planetoid"u8);

            var cfg = PlanetoidConfig.CreateFloating(
                seed: planetSeed,
                sphereCenter: center,
                radius: radius,
                reliefAmplitude: 2.25f,
                reliefFrequency: 2.8f,
                soilLayerThickness: 2.6f,
                cavernThreshold: 0.08f,
                hasSolidCore: false);

            var entry = new FloatingPlanetoidEntry(
                in cfg,
                center,
                gravityInfluenceRadius: influenceRadius,
                transitionBandWidth: transitionBand,
                surfaceGravityAccel: gravAccel);

            field.TryAdd(in entry);
        }

        return field;
    }

    /// <summary>
    /// Creates an 18-planetoid cluster distributed across the 360-degree interior of large-scale
    /// Hollow Earth worlds (<c>orbitDist</c> from <c>1350m</c> to <c>innerRadius * 0.72f</c>, radii <c>55m..190m</c>)
    /// so floating worlds are visible throughout the sky and horizon.
    /// </summary>
    public static FloatingPlanetoidField CreateLargeScaleHollowEarthCluster(
        ulong seed,
        float innerRadius,
        Vector3 sphereCenter = default)
    {
        var field = new FloatingPlanetoidField(sphereCenter);
        ulong clusterSeed = HollowEarthSeedMirror.DeriveSubSeed(seed, "hollow_large_planetoids"u8);

        const int PlanetoidCount = 18;
        const float GoldenAngle = 2.39996323f;

        float maxOrbit = MathF.Max(400.0f, innerRadius * 0.72f);
        float minOrbit = MathF.Min(1350.0f, maxOrbit * 0.55f);
        float orbitSpan = MathF.Max(1.0f, maxOrbit - minOrbit);

        for (int i = 0; i < PlanetoidCount; i++)
        {
            clusterSeed = HollowEarthSeedMirror.SplitMix64(clusterSeed);
            ulong r0 = clusterSeed;
            clusterSeed = HollowEarthSeedMirror.SplitMix64(clusterSeed);
            ulong r1 = clusterSeed;

            // Quasi-uniform 360-degree Fibonacci sphere distribution with deterministic angular jitter.
            float t = (i + 0.5f) / PlanetoidCount;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = (i * GoldenAngle) + (((r0 & 0xFFFFUL) / 65535.0f) * 0.35f);
            float jy = ((((r0 >> 16) & 0xFFFFUL) / 65535.0f) * 2.0f - 1.0f) * 0.10f;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y + jy, MathF.Sin(phi) * xz));

            float orbitFrac = (r1 & 0xFFFFUL) / 65535.0f;
            float orbitDist = minOrbit + (orbitFrac * orbitSpan);
            float radiusFrac = ((r1 >> 16) & 0xFFFFUL) / 65535.0f;
            float radius = 55.0f + (radiusFrac * 135.0f); // [55m, 190m]

            float reliefAmp = 4.0f + ((radius - 55.0f) * 0.08f);
            float reliefFreq = 2.8f + (radiusFrac * 1.4f);
            float soilThick = 3.0f + (radiusFrac * 1.5f);
            float influenceRadius = radius + 48.0f + (radius * 0.45f);
            float transitionBand = 24.0f;
            float gravAccel = RadialGravityCollider.DefaultGravityAccel * (0.85f + (0.35f * radiusFrac));

            Vector3 center = sphereCenter + (dir * orbitDist);
            ulong planetSeed = HollowEarthSeedMirror.DeriveSubSeed(
                seed ^ ((ulong)(i + 101) * 0x9E3779B97F4A7C15UL),
                "large_planetoid"u8);

            var cfg = PlanetoidConfig.CreateFloating(
                seed: planetSeed,
                sphereCenter: center,
                radius: radius,
                reliefAmplitude: reliefAmp,
                reliefFrequency: reliefFreq,
                soilLayerThickness: soilThick,
                cavernThreshold: 0.08f,
                hasSolidCore: false);

            var entry = new FloatingPlanetoidEntry(
                in cfg,
                center,
                gravityInfluenceRadius: influenceRadius,
                transitionBandWidth: transitionBand,
                surfaceGravityAccel: gravAccel);

            field.TryAdd(in entry);
        }

        return field;
    }

    /// <summary>
    /// Evaluates proximity gravity takeover at <paramref name="pos"/>:
    /// defaults to Hollow Earth outward gravity (<c>+normalize(pos - HollowCenter)</c>),
    /// and smoothsteps cleanly to planetoid inward gravity (<c>-normalize(pos - planet.Center)</c>)
    /// inside <see cref="FloatingPlanetoidEntry.GravityInfluenceRadius"/> with 0-byte GC.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void EvaluateGravity(
        Vector3 pos,
        out Vector3 gDir,
        out float accel,
        out int dominantPlanetoidIndex) =>
        EvaluateGravity(pos, out gDir, out accel, out dominantPlanetoidIndex, RadialGravityCollider.DefaultGravityAccel);

    /// <summary>
    /// Evaluates proximity gravity takeover at <paramref name="pos"/> with explicit base Hollow Earth acceleration.
    /// Allocates 0 bytes.
    /// </summary>
    public readonly void EvaluateGravity(
        Vector3 pos,
        out Vector3 gDir,
        out float accel,
        out int dominantPlanetoidIndex,
        float hollowGravityAccel)
    {
        Vector3 hollowOffset = pos - HollowCenter;
        float hollowDistSq = hollowOffset.LengthSquared();
        Vector3 hollowGDir = (float.IsFinite(hollowDistSq) && hollowDistSq > 1e-8f)
            ? hollowOffset / MathF.Sqrt(hollowDistSq)
            : Vector3.UnitX;

        float baseHollowAccel = (float.IsFinite(hollowGravityAccel) && hollowGravityAccel > 0.0f)
            ? hollowGravityAccel
            : RadialGravityCollider.DefaultGravityAccel;

        if (_count <= 0)
        {
            gDir = hollowGDir;
            accel = baseHollowAccel;
            dominantPlanetoidIndex = -1;
            return;
        }

        int bestIdx = -1;
        float bestWeight = 0.0f;
        Vector3 bestPlanetGDir = Vector3.Zero;
        float bestPlanetAccel = baseHollowAccel;

        for (int i = 0; i < _count; i++)
        {
            FloatingPlanetoidEntry planet = GetEntry(i);
            Vector3 pOffset = pos - planet.Center;
            float distSq = pOffset.LengthSquared();
            float inflR = planet.GravityInfluenceRadius;

            if (!float.IsFinite(distSq) || distSq > inflR * inflR)
            {
                continue;
            }

            float dist = MathF.Sqrt(distSq);
            Vector3 planetGDir = dist > 1e-4f ? -(pOffset / dist) : -hollowGDir;

            float innerFullR = planet.Radius + (planet.GravityInfluenceRadius - planet.Radius - planet.TransitionBandWidth);
            float w;
            if (dist <= innerFullR)
            {
                w = 1.0f;
            }
            else if (planet.TransitionBandWidth > 1e-4f)
            {
                float t = Math.Clamp((planet.GravityInfluenceRadius - dist) / planet.TransitionBandWidth, 0.0f, 1.0f);
                w = t * t * (3.0f - (2.0f * t));
            }
            else
            {
                w = 1.0f;
            }

            if (w > bestWeight)
            {
                bestWeight = w;
                bestIdx = i;
                bestPlanetGDir = planetGDir;
                bestPlanetAccel = planet.SurfaceGravityAccel;
            }
        }

        if (bestWeight <= 0.0f || bestIdx < 0)
        {
            gDir = hollowGDir;
            accel = baseHollowAccel;
            dominantPlanetoidIndex = -1;
            return;
        }

        if (bestWeight >= 0.9999f)
        {
            gDir = bestPlanetGDir;
            accel = bestPlanetAccel;
            dominantPlanetoidIndex = bestIdx;
            return;
        }

        Vector3 weightedG = (hollowGDir * ((1.0f - bestWeight) * baseHollowAccel)) +
                            (bestPlanetGDir * (bestWeight * bestPlanetAccel));
        float weightedLenSq = weightedG.LengthSquared();

        if (float.IsFinite(weightedLenSq) && weightedLenSq > 1e-6f)
        {
            float weightedLen = MathF.Sqrt(weightedLenSq);
            gDir = weightedG / weightedLen;
            accel = weightedLen;
        }
        else
        {
            // Collinear Lagrange cancellation point: keep finite unit direction without NaN.
            gDir = bestWeight >= 0.5f ? bestPlanetGDir : hollowGDir;
            accel = 0.0f;
        }

        dominantPlanetoidIndex = bestWeight >= 0.5f ? bestIdx : -1;
    }

    /// <summary>
    /// Evaluates the composite SDF combining <see cref="HollowSphereGenerator.EvaluateSdf"/> and
    /// all floating planetoids via <c>MathF.Min</c>. Convention: <c>&lt; 0</c> solid, <c>&gt; 0</c> air/cavity.
    /// Allocates 0 bytes.
    /// </summary>
    public readonly float EvaluateCompositeSdf(Vector3 pos, in HollowSphereConfig hollowConfig)
    {
        float minSdf = HollowSphereGenerator.EvaluateSdf(pos, in hollowConfig);

        for (int i = 0; i < _count; i++)
        {
            FloatingPlanetoidEntry planet = GetEntry(i);
            float distToCenter = Vector3.Distance(pos, planet.Center);
            if (distToCenter - planet.EffectiveOuterRadius > minSdf)
            {
                continue;
            }

            Vector3 queryPos = ResolvePlanetoidQueryPos(pos, in planet);
            float planetSdf = PlanetoidGenerator.EvaluateSdf(queryPos, in planet.Config);
            minSdf = MathF.Min(minSdf, planetSdf);
        }

        return minSdf;
    }

    /// <summary>
    /// Computes the smooth unit surface normal <c>normalize(grad(EvaluateCompositeSdf))</c> pointing from solid
    /// toward open air. Allocates 0 bytes.
    /// </summary>
    public readonly Vector3 EvaluateCompositeNormal(Vector3 pos, in HollowSphereConfig hollowConfig, float eps = 0.05f)
    {
        float step = MathF.Max(1e-3f, eps);
        float gx = EvaluateCompositeSdf(pos + new Vector3(step, 0.0f, 0.0f), in hollowConfig) -
                   EvaluateCompositeSdf(pos - new Vector3(step, 0.0f, 0.0f), in hollowConfig);
        float gy = EvaluateCompositeSdf(pos + new Vector3(0.0f, step, 0.0f), in hollowConfig) -
                   EvaluateCompositeSdf(pos - new Vector3(0.0f, step, 0.0f), in hollowConfig);
        float gz = EvaluateCompositeSdf(pos + new Vector3(0.0f, 0.0f, step), in hollowConfig) -
                   EvaluateCompositeSdf(pos - new Vector3(0.0f, 0.0f, step), in hollowConfig);

        Vector3 grad = new(gx, gy, gz);
        float lenSq = grad.LengthSquared();
        if (float.IsFinite(lenSq) && lenSq > 1e-12f)
        {
            return grad / MathF.Sqrt(lenSq);
        }

        EvaluateGravity(pos, out Vector3 gDir, out _, out _);
        return -gDir;
    }

    /// <summary>
    /// Fast deterministic voxel solidity check at integer world coordinates across all floating planetoids
    /// in this field (independent of whether <see cref="VoxelWorld"/> chunks are loaded). Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool IsSolidPlanetoidVoxel(int wx, int wy, int wz) =>
        IsSolidPlanetoidVoxel(wx, wy, wz, out _);

    /// <summary>
    /// Fast deterministic voxel solidity check at integer world coordinates across all floating planetoids,
    /// returning the hit planetoid index (<c>-1</c> if air). Allocates 0 bytes.
    /// </summary>
    public readonly bool IsSolidPlanetoidVoxel(int wx, int wy, int wz, out int hitPlanetoidIndex)
    {
        if (_count <= 0)
        {
            hitPlanetoidIndex = -1;
            return false;
        }

        float px = wx + 0.5f;
        float py = wy + 0.5f;
        float pz = wz + 0.5f;

        for (int i = 0; i < _count; i++)
        {
            FloatingPlanetoidEntry planet = GetEntry(i);
            float maxR = planet.EffectiveOuterRadius + 0.5f;
            float dx = px - planet.Center.X;
            float dy = py - planet.Center.Y;
            float dz = pz - planet.Center.Z;
            if ((dx * dx) + (dy * dy) + (dz * dz) > maxR * maxR)
            {
                continue;
            }

            Vector3 corr = planet.Config.SphereCenter - planet.Center;
            int qx = wx + (int)MathF.Round(corr.X);
            int qy = wy + (int)MathF.Round(corr.Y);
            int qz = wz + (int)MathF.Round(corr.Z);
            if (PlanetoidGenerator.EvaluateVoxelIsSolid(in planet.Config, qx, qy, qz))
            {
                hitPlanetoidIndex = i;
                return true;
            }
        }

        hitPlanetoidIndex = -1;
        return false;
    }

    /// <summary>
    /// Alias for <see cref="IsSolidPlanetoidVoxel(int, int, int)"/>. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool EvaluatePlanetoidSolid(int wx, int wy, int wz) =>
        IsSolidPlanetoidVoxel(wx, wy, wz, out _);

    /// <summary>
    /// Evaluates the pure floating-planetoid SDF (<c>&lt; 0</c> solid, <c>&gt; 0</c> air) across all planetoids
    /// without requiring a <see cref="HollowSphereConfig"/>. Allocates 0 bytes.
    /// </summary>
    public readonly float EvaluatePlanetoidSdf(Vector3 pos, out int nearestPlanetoidIndex)
    {
        if (_count <= 0)
        {
            nearestPlanetoidIndex = -1;
            return float.MaxValue;
        }

        float minSdf = float.MaxValue;
        int bestIdx = -1;

        for (int i = 0; i < _count; i++)
        {
            FloatingPlanetoidEntry planet = GetEntry(i);
            float distToCenter = Vector3.Distance(pos, planet.Center);
            float boundLower = distToCenter - planet.EffectiveOuterRadius;
            if (bestIdx >= 0 && boundLower > minSdf)
            {
                continue;
            }

            Vector3 queryPos = ResolvePlanetoidQueryPos(pos, in planet);
            float planetSdf = PlanetoidGenerator.EvaluateSdf(queryPos, in planet.Config);
            if (planetSdf < minSdf)
            {
                minSdf = planetSdf;
                bestIdx = i;
            }
        }

        nearestPlanetoidIndex = bestIdx;
        return minSdf;
    }

    /// <summary>
    /// Computes the unit outward normal (<c>normalize(grad(EvaluatePlanetoidSdf))</c>) across all floating
    /// planetoids. Allocates 0 bytes.
    /// </summary>
    public readonly Vector3 EvaluatePlanetoidNormal(Vector3 pos, float eps = 0.05f)
    {
        float step = MathF.Max(1e-3f, eps);
        float gx = EvaluatePlanetoidSdf(pos + new Vector3(step, 0.0f, 0.0f), out _) -
                   EvaluatePlanetoidSdf(pos - new Vector3(step, 0.0f, 0.0f), out _);
        float gy = EvaluatePlanetoidSdf(pos + new Vector3(0.0f, step, 0.0f), out _) -
                   EvaluatePlanetoidSdf(pos - new Vector3(0.0f, step, 0.0f), out _);
        float gz = EvaluatePlanetoidSdf(pos + new Vector3(0.0f, 0.0f, step), out _) -
                   EvaluatePlanetoidSdf(pos - new Vector3(0.0f, 0.0f, step), out _);

        Vector3 grad = new(gx, gy, gz);
        float lenSq = grad.LengthSquared();
        if (float.IsFinite(lenSq) && lenSq > 1e-12f)
        {
            return grad / MathF.Sqrt(lenSq);
        }

        EvaluateGravity(pos, out Vector3 gDir, out _, out _);
        return -gDir;
    }

    /// <summary>
    /// Evaluates continuous SDF solidity, normal, and hit planetoid index at <paramref name="worldPos"/>.
    /// Returns <see langword="true"/> when <paramref name="sdf"/> &lt;= 0 (inside solid planetoid terrain).
    /// Allocates 0 bytes.
    /// </summary>
    public readonly bool EvaluatePlanetoidSolid(
        Vector3 worldPos,
        out float sdf,
        out Vector3 normal,
        out int hitPlanetoidIndex)
    {
        sdf = EvaluatePlanetoidSdf(worldPos, out hitPlanetoidIndex);
        if (hitPlanetoidIndex < 0)
        {
            normal = Vector3.UnitY;
            return false;
        }

        normal = EvaluatePlanetoidNormal(worldPos);
        return sdf <= 0.0f;
    }

    /// <summary>
    /// Casts a deterministic solar cone/ray from <paramref name="sunCenter"/> through all suspended planetoids
    /// onto <paramref name="worldPos"/>, returning combined umbra/penumbra shadow <c>[0..1]</c>,
    /// shadow-edge thermal rim-mist intensity (<paramref name="rimMistFactor01"/>), and crepuscular god-ray
    /// shaft intensity (<paramref name="godRayFactor01"/>). Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float EvaluatePlanetoidSunShadow01(
        Vector3 worldPos,
        Vector3 sunCenter,
        out float rimMistFactor01,
        out float godRayFactor01) =>
        EvaluatePlanetoidSunShadow01(worldPos, sunCenter, sunRadius: 0.0f, out rimMistFactor01, out godRayFactor01);

    /// <summary>
    /// Casts a deterministic solar cone/ray from a Dragon Sun centered at <paramref name="sunCenter"/> with radius
    /// <paramref name="sunRadius"/> through all suspended planetoids onto <paramref name="worldPos"/>, returning
    /// combined umbra/penumbra shadow <c>[0..1]</c>, rim-mist intensity, and god-ray shaft intensity.
    /// Allocates 0 bytes.
    /// </summary>
    public readonly float EvaluatePlanetoidSunShadow01(
        Vector3 worldPos,
        Vector3 sunCenter,
        float sunRadius,
        out float rimMistFactor01,
        out float godRayFactor01)
    {
        rimMistFactor01 = 0.0f;
        godRayFactor01 = 0.0f;

        if (_count <= 0 ||
            !float.IsFinite(worldPos.X) || !float.IsFinite(worldPos.Y) || !float.IsFinite(worldPos.Z) ||
            !float.IsFinite(sunCenter.X) || !float.IsFinite(sunCenter.Y) || !float.IsFinite(sunCenter.Z))
        {
            return 0.0f;
        }

        Vector3 ray = worldPos - sunCenter;
        float distSq = ray.LengthSquared();
        if (!float.IsFinite(distSq) || distSq <= 1e-6f)
        {
            return 0.0f;
        }

        float distToPoint = MathF.Sqrt(distSq);
        Vector3 rayDir = ray / distToPoint;

        float sunlitTransmission = 1.0f;
        float maxRimMist = 0.0f;
        float maxGodRay = 0.0f;

        for (int i = 0; i < _count; i++)
        {
            FloatingPlanetoidEntry planet = GetEntry(i);
            Vector3 toPlanet = planet.Center - sunCenter;
            float tAlong = Vector3.Dot(toPlanet, rayDir);

            // Planetoid must lie strictly forward along the sun->worldPos ray.
            if (tAlong <= 1e-3f || tAlong >= distToPoint)
            {
                continue;
            }

            // Avoid self-shadowing the sunward hemisphere of the planetoid itself.
            Vector3 fromPlanet = worldPos - planet.Center;
            float distFromPlanetSq = fromPlanet.LengthSquared();
            float effR = MathF.Max(1.0f, planet.EffectiveOuterRadius);
            if (distFromPlanetSq <= (effR + 0.5f) * (effR + 0.5f) &&
                Vector3.Dot(fromPlanet, rayDir) < 0.15f * effR)
            {
                continue;
            }

            Vector3 closestOnRay = sunCenter + (rayDir * tAlong);
            Vector3 perpVec = closestOnRay - planet.Center;
            float perpDist = perpVec.Length();

            float shadowRadius = MathF.Max(1.0f, planet.Radius);
            float u = perpDist / shadowRadius;
            if (u > 1.65f)
            {
                continue;
            }

            float effectiveSunR = (float.IsFinite(sunRadius) && sunRadius > 0.0f)
                ? sunRadius
                : Math.Clamp(tAlong * 0.085f, 12.0f, 1000.0f);

            float distBehindRatio = (distToPoint - tAlong) / MathF.Max(1.0f, tAlong);
            float solarAngularFactor = Math.Clamp(effectiveSunR / MathF.Max(shadowRadius, tAlong), 0.03f, 0.22f);
            float penumbraHalf = Math.Clamp(
                0.14f + (0.20f * MathF.Min(1.5f, distBehindRatio)) + (solarAngularFactor * 0.55f),
                0.14f,
                0.38f);

            float uUmbra = MathF.Max(0.55f, 0.96f - penumbraHalf);
            float uPenumbra = 1.04f + penumbraHalf;

            float shadowI;
            if (u <= uUmbra)
            {
                shadowI = 1.0f;
            }
            else if (u < uPenumbra)
            {
                float t = (u - uUmbra) / (uPenumbra - uUmbra);
                float smooth = t * t * (3.0f - (2.0f * t));
                shadowI = 1.0f - smooth;
            }
            else
            {
                shadowI = 0.0f;
            }

            sunlitTransmission *= 1.0f - shadowI;

            float rimCenter = 0.5f * (uUmbra + uPenumbra);
            float rimHalfW = MathF.Max(0.20f, (0.58f * (uPenumbra - uUmbra)) + 0.14f);
            float rimNorm = MathF.Abs(u - rimCenter) / rimHalfW;
            if (rimNorm < 1.0f)
            {
                float rimBell = 1.0f - (rimNorm * rimNorm);
                rimBell *= rimBell;
                float rimMistI = rimBell * Math.Clamp(0.25f + (distBehindRatio * 1.5f), 0.25f, 1.0f);
                if (rimMistI > maxRimMist)
                {
                    maxRimMist = rimMistI;
                }
            }

            float rayOuter = uPenumbra + 0.28f;
            if (u > uUmbra + 0.02f && u < rayOuter)
            {
                float rayCenter = 0.98f + (0.28f * (uPenumbra - 1.0f));
                float rayHalfW = MathF.Max(0.18f, (rayOuter - uUmbra) * 0.5f);
                float rayDist = MathF.Abs(u - rayCenter) / rayHalfW;
                if (rayDist < 1.0f)
                {
                    float rayEnv = 1.0f - (rayDist * rayDist);
                    rayEnv *= rayEnv;

                    Vector3 perpDir = perpDist > 1e-5f ? (perpVec / perpDist) : Vector3.UnitX;
                    float nA = DeterministicNoise3D.Noise3D(
                        planet.Config.Seed ^ 0x517CC1B727220A95UL,
                        perpDir.X * 5.5f,
                        perpDir.Y * 5.5f,
                        perpDir.Z * 5.5f);
                    float nB = DeterministicNoise3D.Noise3D(
                        planet.Config.Seed ^ 0x9E3779B97F4A7C15UL,
                        perpDir.X * 11.0f,
                        perpDir.Y * 11.0f,
                        perpDir.Z * 11.0f);
                    float shaftPattern = Math.Clamp(0.55f + (0.35f * nA) + (0.20f * nB), 0.15f, 1.0f);
                    float godRayI = rayEnv * shaftPattern;
                    if (godRayI > maxGodRay)
                    {
                        maxGodRay = godRayI;
                    }
                }
            }
        }

        float combinedShadow01 = Math.Clamp(1.0f - sunlitTransmission, 0.0f, 1.0f);
        rimMistFactor01 = Math.Clamp(maxRimMist * (1.0f - (combinedShadow01 * 0.35f)), 0.0f, 1.0f);
        godRayFactor01 = Math.Clamp(maxGodRay * (1.0f - (combinedShadow01 * 0.65f)), 0.0f, 1.0f);
        return combinedShadow01;
    }

    /// <summary>
    /// Fast procedural solidity check at integer voxel coordinates across the Hollow Earth shell and all floating planetoids.
    /// Allocates 0 bytes.
    /// </summary>
    public readonly bool EvaluateCompositeVoxelIsSolid(in HollowSphereConfig hollowConfig, int wx, int wy, int wz)
    {
        if (HollowSphereGenerator.EvaluateVoxelIsSolid(in hollowConfig, wx, wy, wz))
        {
            return true;
        }

        return IsSolidPlanetoidVoxel(wx, wy, wz, out _);
    }

    /// <summary>
    /// Returns true if the 16x16x16 chunk at <paramref name="coord"/> intersects either the Hollow Earth
    /// shell/Mana Sea OR any floating planetoid in this field. Allocates 0 bytes.
    /// </summary>
    public readonly bool ChunkIntersectsAnyGeometry(in HollowSphereConfig hollowConfig, ChunkCoord coord)
    {
        float minX = coord.X * VoxelChunk.SizeX;
        float minY = coord.Y * VoxelChunk.SizeY;
        float minZ = coord.Z * VoxelChunk.SizeZ;
        Vector3 boxMin = new(minX, minY, minZ);
        Vector3 boxMax = new(minX + VoxelChunk.SizeX, minY + VoxelChunk.SizeY, minZ + VoxelChunk.SizeZ);

        // Check Hollow Earth shell / Mana Sea spherical shell intersection.
        Vector3 closestHollow = Vector3.Clamp(hollowConfig.SphereCenter, boxMin, boxMax);
        float minDistSq = (closestHollow - hollowConfig.SphereCenter).LengthSquared();
        float maxOuter = hollowConfig.EffectiveOuterRadius + 1.0f;
        if (minDistSq <= maxOuter * maxOuter)
        {
            // Also find farthest corner of the chunk from hollowCenter to skip pure interior air chunks.
            float fx = MathF.Max(MathF.Abs(minX - hollowConfig.SphereCenter.X), MathF.Abs(boxMax.X - hollowConfig.SphereCenter.X));
            float fy = MathF.Max(MathF.Abs(minY - hollowConfig.SphereCenter.Y), MathF.Abs(boxMax.Y - hollowConfig.SphereCenter.Y));
            float fz = MathF.Max(MathF.Abs(minZ - hollowConfig.SphereCenter.Z), MathF.Abs(boxMax.Z - hollowConfig.SphereCenter.Z));
            float maxDistSq = (fx * fx) + (fy * fy) + (fz * fz);
            float minInner = MathF.Max(0.0f, hollowConfig.InnerRadius - hollowConfig.ReliefAmplitude - 1.0f);
            if (maxDistSq >= minInner * minInner)
            {
                return true;
            }
        }

        // Check floating planetoid bounding spheres.
        for (int i = 0; i < _count; i++)
        {
            FloatingPlanetoidEntry planet = GetEntry(i);
            if (ChunkOverlapsSphere(boxMin, boxMax, planet.Center, planet.EffectiveOuterRadius + 1.0f))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Lazily carves a single 16x16x16 chunk at <paramref name="coord"/> into <paramref name="world"/>
    /// combining the Hollow Earth shell/Mana Sea and any overlapping floating planetoids.
    /// </summary>
    public readonly CompositeChunkCarveReceipt CarveChunkWithPlanetoids(
        VoxelWorld world,
        in HollowSphereConfig hollowConfig,
        ChunkCoord coord)
    {
        ArgumentNullException.ThrowIfNull(world);
        VoxelChunk chunk = world.GetOrCreateChunk(coord);
        return CarveDetachedChunkWithPlanetoids(chunk, in hollowConfig);
    }

    /// <summary>
    /// Pure per-chunk carve into a detached <see cref="VoxelChunk"/> combining the Hollow Earth shell/Mana Sea
    /// and any overlapping floating planetoids (thread-safe, zero world lock).
    /// </summary>
    public readonly CompositeChunkCarveReceipt CarveDetachedChunkWithPlanetoids(
        VoxelChunk chunk,
        in HollowSphereConfig hollowConfig)
    {
        ArgumentNullException.ThrowIfNull(chunk);

        ChunkCoord coord = chunk.Coord;
        HollowSphereCarveReceipt hollowReceipt = HollowSphereGenerator.CarveDetachedChunk(chunk, in hollowConfig);

        int baseX = coord.X * VoxelChunk.SizeX;
        int baseY = coord.Y * VoxelChunk.SizeY;
        int baseZ = coord.Z * VoxelChunk.SizeZ;
        Vector3 boxMin = new(baseX, baseY, baseZ);
        Vector3 boxMax = new(baseX + VoxelChunk.SizeX, baseY + VoxelChunk.SizeY, baseZ + VoxelChunk.SizeZ);

        long planetoidSolid = 0;
        int overlappingCount = 0;

        for (int i = 0; i < _count; i++)
        {
            FloatingPlanetoidEntry planet = GetEntry(i);
            if (!ChunkOverlapsSphere(boxMin, boxMax, planet.Center, planet.EffectiveOuterRadius + 1.0f))
            {
                continue;
            }

            overlappingCount++;
            Vector3 corr = planet.Config.SphereCenter - planet.Center;

            PlanetoidGenerator.OverlayPlanetoidIntoChunk(
                chunk,
                in planet.Config,
                corr,
                baseX,
                baseY,
                baseZ,
                out long pSolid,
                out _,
                out _);

            planetoidSolid += pSolid;
        }

        return new CompositeChunkCarveReceipt(
            coord,
            hollowReceipt.SolidVoxelCount,
            planetoidSolid,
            hollowReceipt.AirCavityVoxelCount,
            hollowReceipt.ManaSeaVoxelCount,
            overlappingCount);
    }

    /// <summary>
    /// Streams and carves all 16x16x16 chunks intersecting the floating planetoid at <paramref name="planetoidIndex"/>.
    /// Returns the number of chunks carved.
    /// </summary>
    public readonly int CarvePlanetoidChunks(
        VoxelWorld world,
        in HollowSphereConfig hollowConfig,
        int planetoidIndex)
    {
        ArgumentNullException.ThrowIfNull(world);
        FloatingPlanetoidEntry planet = GetEntry(planetoidIndex);
        float r = planet.EffectiveOuterRadius + 2.0f;

        ChunkCoord minChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(planet.Center.X - r),
            (int)MathF.Floor(planet.Center.Y - r),
            (int)MathF.Floor(planet.Center.Z - r),
            out _, out _, out _);
        ChunkCoord maxChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Ceiling(planet.Center.X + r),
            (int)MathF.Ceiling(planet.Center.Y + r),
            (int)MathF.Ceiling(planet.Center.Z + r),
            out _, out _, out _);

        int count = 0;
        for (int cz = minChunk.Z; cz <= maxChunk.Z; cz++)
        {
            for (int cy = minChunk.Y; cy <= maxChunk.Y; cy++)
            {
                for (int cx = minChunk.X; cx <= maxChunk.X; cx++)
                {
                    CarveChunkWithPlanetoids(world, in hollowConfig, new ChunkCoord(cx, cy, cz));
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// Finds the exact SDF surface radius (<see cref="PlanetoidGenerator.EvaluateSdf"/>) on floating planetoid
    /// <paramref name="planetoidIndex"/> near <paramref name="preferredDirFromPlanetCenter"/>, verifies solid footing
    /// and 2-block outward (<c>+normalize(pos - planet.Center)</c>) headroom clearance, and returns the spawn
    /// position and outward <paramref name="localUp"/>. Allocates 0 bytes.
    /// </summary>
    public readonly bool ComputePlanetoidSpawnPoint(
        IVoxelVolume world,
        int planetoidIndex,
        Vector3 preferredDirFromPlanetCenter,
        out Vector3 spawnPos,
        out Vector3 localUp)
    {
        ArgumentNullException.ThrowIfNull(world);
        FloatingPlanetoidEntry planet = GetEntry(planetoidIndex);

        Vector3 baseDir;
        if (float.IsFinite(preferredDirFromPlanetCenter.X) &&
            float.IsFinite(preferredDirFromPlanetCenter.Y) &&
            float.IsFinite(preferredDirFromPlanetCenter.Z) &&
            preferredDirFromPlanetCenter.LengthSquared() > 1e-8f)
        {
            baseDir = Vector3.Normalize(preferredDirFromPlanetCenter);
        }
        else
        {
            Vector3 toSun = HollowCenter - planet.Center;
            float toSunSq = toSun.LengthSquared();
            baseDir = (float.IsFinite(toSunSq) && toSunSq > 1e-8f)
                ? toSun / MathF.Sqrt(toSunSq)
                : Vector3.UnitX;
        }

        // Pole-safe tangent basis around baseDir (zero +Y bias).
        float ax = MathF.Abs(baseDir.X);
        float ay = MathF.Abs(baseDir.Y);
        float az = MathF.Abs(baseDir.Z);
        Vector3 seedAxis = (ax <= ay && ax <= az)
            ? Vector3.UnitX
            : (ay <= az ? Vector3.UnitY : Vector3.UnitZ);
        Vector3 tangentU = Vector3.Normalize(Vector3.Cross(seedAxis, baseDir));
        Vector3 tangentV = Vector3.Normalize(Vector3.Cross(baseDir, tangentU));

        const int CandidateCount = 48;
        const float GoldenAngle = 2.39996323f;

        for (int pass = 0; pass < 2; pass++)
        {
            float firstProbeH = pass == 0 ? 0.55f : 0.90f;

            for (int c = 0; c < CandidateCount; c++)
            {
                Vector3 candDir;
                if (c == 0)
                {
                    candDir = baseDir;
                }
                else
                {
                    float frac = c / (float)CandidateCount;
                    float cosTheta = 1.0f - (2.0f * frac);
                    float sinTheta = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (cosTheta * cosTheta)));
                    float phi = c * GoldenAngle;
                    candDir = Vector3.Normalize(
                        (baseDir * cosTheta) +
                        (((tangentU * MathF.Cos(phi)) + (tangentV * MathF.Sin(phi))) * sinTheta));
                }

                if (TryEvaluateSpawnCandidate(world, in planet, candDir, firstProbeH, out spawnPos))
                {
                    localUp = candDir;
                    return true;
                }
            }
        }

        float fallbackR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in planet.Config, baseDir);
        localUp = baseDir;
        spawnPos = planet.Center + (baseDir * fallbackR);
        return false;
    }

    /// <summary>
    /// Computes a grounded <see cref="RadialBodyState"/> (<c>GravitySign = -1f</c> inward toward the planetoid)
    /// on floating planetoid <paramref name="planetoidIndex"/> with verified 2-block outward headroom clearance.
    /// Allocates 0 bytes.
    /// </summary>
    public readonly bool ComputePlanetoidSpawnPoint(
        IVoxelVolume world,
        int planetoidIndex,
        Vector3 preferredDirFromPlanetCenter,
        out Vector3 spawnPos,
        out Vector3 localUp,
        out RadialBodyState groundedBody)
    {
        bool found = ComputePlanetoidSpawnPoint(world, planetoidIndex, preferredDirFromPlanetCenter, out spawnPos, out localUp);
        FloatingPlanetoidEntry planet = GetEntry(planetoidIndex);
        groundedBody = new RadialBodyState(spawnPos, planet.Center, gravitySign: -1.0f);
        if (found)
        {
            groundedBody.Flags |= RadialCollisionFlags.Grounded;
        }
        return found;
    }

    private static bool TryEvaluateSpawnCandidate(
        IVoxelVolume world,
        in FloatingPlanetoidEntry planet,
        Vector3 candDir,
        float firstProbeH,
        out Vector3 spawnPos)
    {
        float localSurfaceR = PlanetoidGenerator.EvaluateLocalSurfaceRadius(in planet.Config, candDir);
        float lo = MathF.Max(1.0f, localSurfaceR - 1.0f);
        float hi = localSurfaceR + 1.0f;

        Vector3 loQuery = ResolvePlanetoidQueryPos(planet.Center + (candDir * lo), in planet);
        Vector3 hiQuery = ResolvePlanetoidQueryPos(planet.Center + (candDir * hi), in planet);
        float sdfLo = PlanetoidGenerator.EvaluateSdf(loQuery, in planet.Config);
        float sdfHi = PlanetoidGenerator.EvaluateSdf(hiQuery, in planet.Config);

        // Require solid below (sdfLo < 0) and open air above (sdfHi > 0).
        if (sdfLo >= -0.05f || sdfHi <= 0.05f)
        {
            spawnPos = default;
            return false;
        }

        // Bisection refinement to exact EvaluateSdf == 0 surface radius.
        for (int iter = 0; iter < 10; iter++)
        {
            float mid = 0.5f * (lo + hi);
            Vector3 midQuery = ResolvePlanetoidQueryPos(planet.Center + (candDir * mid), in planet);
            float sdfMid = PlanetoidGenerator.EvaluateSdf(midQuery, in planet.Config);
            if (sdfMid <= 0.0f)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        float exactSurfaceR = 0.5f * (lo + hi);
        Vector3 candidate = planet.Center + (candDir * exactSurfaceR);

        // Verify solid footing directly beneath spawn point.
        Vector3 footQuery = ResolvePlanetoidQueryPos(candidate - (candDir * 0.35f), in planet);
        if (PlanetoidGenerator.EvaluateSdf(footQuery, in planet.Config) >= -0.05f)
        {
            spawnPos = default;
            return false;
        }

        // Verify 2-block outward headroom clearance (+candDir) in both SDF and voxel volume.
        Span<float> probeHeights = [firstProbeH, 1.0f, 1.5f, 2.0f, 2.25f];
        for (int i = 0; i < probeHeights.Length; i++)
        {
            float h = probeHeights[i];
            Vector3 probePos = candidate + (candDir * h);
            Vector3 probeQuery = ResolvePlanetoidQueryPos(probePos, in planet);
            float probeSdf = PlanetoidGenerator.EvaluateSdf(probeQuery, in planet.Config);
            if (probeSdf < MathF.Min(0.35f, h * 0.7f))
            {
                spawnPos = default;
                return false;
            }

            if (h <= 2.05f && IsPlanetoidVoxelSolid(world, in planet, probePos))
            {
                spawnPos = default;
                return false;
            }
        }

        spawnPos = candidate;
        return true;
    }

    private static bool IsPlanetoidVoxelSolid(
        IVoxelVolume world,
        in FloatingPlanetoidEntry planet,
        Vector3 worldPos)
    {
        int vx = (int)MathF.Floor(worldPos.X);
        int vy = (int)MathF.Floor(worldPos.Y);
        int vz = (int)MathF.Floor(worldPos.Z);

        if (world is VoxelWorld vw)
        {
            ChunkCoord cc = VoxelWorld.WorldToChunk(vx, vy, vz, out int lx, out int ly, out int lz);
            if (vw.TryGetChunk(cc, out VoxelChunk? chunk))
            {
                Voxel v = chunk.GetVoxel(lx, ly, lz);
                if (v.IsSolid)
                {
                    return true;
                }
                if (!chunk.IsAwaitingTerrain)
                {
                    return false;
                }
            }

            Vector3 corr = planet.Config.SphereCenter - planet.Center;
            int qx = vx + (int)MathF.Round(corr.X);
            int qy = vy + (int)MathF.Round(corr.Y);
            int qz = vz + (int)MathF.Round(corr.Z);
            return PlanetoidGenerator.EvaluateVoxelIsSolid(in planet.Config, qx, qy, qz);
        }

        return world.GetVoxel(vx, vy, vz).IsSolid;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 ResolvePlanetoidQueryPos(Vector3 worldPos, in FloatingPlanetoidEntry planet) =>
        planet.Config.SphereCenter.Equals(planet.Center)
            ? worldPos
            : (worldPos - planet.Center) + planet.Config.SphereCenter;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ChunkOverlapsSphere(Vector3 boxMin, Vector3 boxMax, Vector3 center, float radius)
    {
        Vector3 closest = Vector3.Clamp(center, boxMin, boxMax);
        return (closest - center).LengthSquared() <= radius * radius;
    }
}
