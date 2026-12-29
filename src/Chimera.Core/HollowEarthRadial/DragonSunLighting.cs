using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// 360-degree radial surface illumination and slope/grass eligibility classification
/// relative to the central Dragon Sun (zero +Y axis bias).
/// </summary>
public enum RadialSurfaceClassification : byte
{
    /// <summary>Facing away from the Dragon Sun (sunDot &lt;= 0) or degenerate geometry.</summary>
    Shadowed = 0,

    /// <summary>Facing toward the Dragon Sun at a steep cliff/grazing angle (0 &lt; sunDot &lt; GrassThreshold).</summary>
    GrazingCliff = 1,

    /// <summary>Facing sufficiently toward the Dragon Sun (sunDot &gt;= GrassThreshold) to support radial grass/flora growth.</summary>
    SunlitSlope = 2
}

/// <summary>
/// Unmanaged configuration for the central Dragon Sun radial light source.
/// Pure C# (<see cref="System.Numerics"/> only); zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DragonSunConfig : IEquatable<DragonSunConfig>
{
    public readonly ulong Seed;
    public readonly Vector3 SphereCenter;
    public readonly float ReferenceRadius;
    public readonly float BaseIrradiance;
    public readonly float PulseAmplitude;
    public readonly float PulseFrequencyHz;
    public readonly float GrassThreshold;

    public static DragonSunConfig Default => new(
        seed: HollowEarthSeedMirror.CanonicalTestSeed,
        sphereCenter: Vector3.Zero,
        referenceRadius: 28.0f,
        baseIrradiance: 1.0f,
        pulseAmplitude: 0.18f,
        pulseFrequencyHz: 0.25f,
        grassThreshold: 0.55f);

    /// <summary>
    /// Creates a Dragon Sun configuration scaled for the Hollow Earth interior:
    /// 1000m radius (2000m / 2 km diameter) on 10km/20km Hollow Earth (<paramref name="innerRadius"/> &gt;= 1500m),
    /// and 28m on smaller spheres.
    /// </summary>
    public static DragonSunConfig CreateForHollowScale(float innerRadius) =>
        CreateForHollowScale(innerRadius, HollowEarthSeedMirror.CanonicalTestSeed, Vector3.Zero);

    /// <summary>
    /// Creates a Dragon Sun configuration scaled for the Hollow Earth interior with explicit seed and center.
    /// </summary>
    public static DragonSunConfig CreateForHollowScale(
        float innerRadius,
        ulong seed,
        Vector3 sphereCenter = default) => new(
        seed: seed,
        sphereCenter: sphereCenter,
        referenceRadius: innerRadius >= 1500.0f ? 1000.0f : 28.0f,
        baseIrradiance: 1.0f,
        pulseAmplitude: 0.18f,
        pulseFrequencyHz: 0.25f,
        grassThreshold: 0.55f);

    public DragonSunConfig(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default,
        float referenceRadius = 28.0f,
        float baseIrradiance = 1.0f,
        float pulseAmplitude = 0.18f,
        float pulseFrequencyHz = 0.25f,
        float grassThreshold = 0.55f)
    {
        Seed = seed;
        SphereCenter = sphereCenter;
        ReferenceRadius = MathF.Max(1.0f, referenceRadius);
        BaseIrradiance = MathF.Max(0.0f, baseIrradiance);
        PulseAmplitude = Math.Clamp(pulseAmplitude, 0.0f, 0.75f);
        PulseFrequencyHz = MathF.Max(0.0f, pulseFrequencyHz);
        GrassThreshold = Math.Clamp(grassThreshold, 0.05f, 0.98f);
    }

    public bool Equals(DragonSunConfig other) =>
        Seed == other.Seed &&
        SphereCenter.Equals(other.SphereCenter) &&
        ReferenceRadius.Equals(other.ReferenceRadius) &&
        BaseIrradiance.Equals(other.BaseIrradiance) &&
        PulseAmplitude.Equals(other.PulseAmplitude) &&
        PulseFrequencyHz.Equals(other.PulseFrequencyHz) &&
        GrassThreshold.Equals(other.GrassThreshold);

    public override bool Equals(object? obj) => obj is DragonSunConfig other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Seed, SphereCenter, ReferenceRadius, GrassThreshold);
}

/// <summary>
/// Unmanaged evaluation sample produced by <see cref="DragonSunLighting.EvaluateSurface"/>.
/// Blittable, zero heap references, 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct DragonSunSample : IEquatable<DragonSunSample>
{
    public readonly Vector3 DirectionToSun;
    public readonly float DistanceToSun;
    public readonly float SunDot;
    public readonly float SolarPulse01;
    public readonly float Irradiance;
    public readonly float GrassGrowthWeight;
    public readonly RadialSurfaceClassification Classification;

    public bool IsSunlit => SunDot > 0.0f && Irradiance > 0.0f;
    public bool IsGrassEligible => Classification == RadialSurfaceClassification.SunlitSlope;

    public DragonSunSample(
        Vector3 directionToSun,
        float distanceToSun,
        float sunDot,
        float solarPulse01,
        float irradiance,
        float grassGrowthWeight,
        RadialSurfaceClassification classification)
    {
        DirectionToSun = directionToSun;
        DistanceToSun = distanceToSun;
        SunDot = sunDot;
        SolarPulse01 = solarPulse01;
        Irradiance = irradiance;
        GrassGrowthWeight = grassGrowthWeight;
        Classification = classification;
    }

    public bool Equals(DragonSunSample other) =>
        DirectionToSun.Equals(other.DirectionToSun) &&
        DistanceToSun.Equals(other.DistanceToSun) &&
        SunDot.Equals(other.SunDot) &&
        SolarPulse01.Equals(other.SolarPulse01) &&
        Irradiance.Equals(other.Irradiance) &&
        GrassGrowthWeight.Equals(other.GrassGrowthWeight) &&
        Classification == other.Classification;

    public override bool Equals(object? obj) => obj is DragonSunSample other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(DirectionToSun, SunDot, Irradiance, Classification);
}

/// <summary>
/// Central Dragon Sun radial lighting and 360-degree slope/grass classifier.
/// Computes <c>dirToSun = normalize(SphereCenter - worldPos)</c> and <c>sunDot = dot(normalize(surfaceNormal), dirToSun)</c>
/// with zero <c>+Y</c> up-axis assumptions so floor, equatorial walls, and ceiling receive identical radial physics.
/// Fixed 60Hz deterministic solar pulse from <c>ulong microTickIndex</c> and seed; 0-byte steady-state GC.
/// </summary>
public sealed class DragonSunLighting
{
    private const double TwoPi = Math.PI * 2.0;

    private readonly ulong _sunSeed;
    private readonly double _phaseOffsetRad;
    private readonly double _harmonicRatio;

    public DragonSunConfig Config { get; }
    public Vector3 SphereCenter => Config.SphereCenter;
    public float GrassThreshold => Config.GrassThreshold;

    public DragonSunLighting(in DragonSunConfig config)
    {
        Config = config;
        _sunSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "dragon_sun"u8);

        // Derive deterministic phase and secondary corona harmonic purely from seed.
        ulong h0 = HollowEarthSeedMirror.SplitMix64(_sunSeed);
        ulong h1 = HollowEarthSeedMirror.SplitMix64(h0);
        _phaseOffsetRad = (h0 / (double)ulong.MaxValue) * TwoPi;
        _harmonicRatio = 1.61803398875 + ((h1 & 0xFFFFUL) / 65535.0) * 0.75;
    }

    public DragonSunLighting(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sphereCenter = default,
        float referenceRadius = 28.0f,
        float grassThreshold = 0.55f)
        : this(new DragonSunConfig(
            seed: seed,
            sphereCenter: sphereCenter,
            referenceRadius: referenceRadius,
            grassThreshold: grassThreshold))
    {
    }

    /// <summary>
    /// Computes the deterministic Dragon Sun solar pulse in <c>[0.0, 1.0]</c> for the given 60Hz <paramref name="microTickIndex"/>.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float EvaluateSolarPulse01(ulong microTickIndex)
    {
        double timeSec = microTickIndex / (double)HollowEarthSeedMirror.FixedTickRateHz;
        double basePhase = (timeSec * Config.PulseFrequencyHz * TwoPi) + _phaseOffsetRad;
        double primary = Math.Sin(basePhase);
        double secondary = Math.Sin((basePhase * _harmonicRatio) + 0.5 * _phaseOffsetRad);
        double combined = (primary * 0.72) + (secondary * 0.28);
        return (float)Math.Clamp(0.5 + (0.5 * combined), 0.0, 1.0);
    }

    /// <summary>
    /// Evaluates radial Dragon Sun illumination, <c>dot(surfaceNormal, dirToSun)</c>, and grass/slope classification
    /// at <paramref name="worldPos"/> with <paramref name="surfaceNormal"/> across all 360 degrees.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public DragonSunSample EvaluateSurface(Vector3 worldPos, Vector3 surfaceNormal, ulong microTickIndex)
    {
        float solarPulse01 = EvaluateSolarPulse01(microTickIndex);

        Vector3 toSun = Config.SphereCenter - worldPos;
        float distSq = toSun.LengthSquared();
        float normalLenSq = surfaceNormal.LengthSquared();

        if (!float.IsFinite(distSq) || !float.IsFinite(normalLenSq) || distSq < 1e-8f || normalLenSq < 1e-8f)
        {
            return new DragonSunSample(
                Vector3.Zero,
                distSq > 0.0f && float.IsFinite(distSq) ? MathF.Sqrt(distSq) : 0.0f,
                0.0f,
                solarPulse01,
                0.0f,
                0.0f,
                RadialSurfaceClassification.Shadowed);
        }

        float dist = MathF.Sqrt(distSq);
        Vector3 dirToSun = toSun / dist;
        Vector3 unitNormal = surfaceNormal / MathF.Sqrt(normalLenSq);

        float sunDot = Math.Clamp(Vector3.Dot(unitNormal, dirToSun), -1.0f, 1.0f);

        if (sunDot <= 0.0f)
        {
            return new DragonSunSample(
                dirToSun,
                dist,
                sunDot,
                solarPulse01,
                0.0f,
                0.0f,
                RadialSurfaceClassification.Shadowed);
        }

        float pulseMultiplier = 1.0f + ((solarPulse01 - 0.5f) * 2.0f * Config.PulseAmplitude);
        float distRatio = dist / Config.ReferenceRadius;
        float radialAttenuation = 1.0f / (0.25f + (0.75f * distRatio * distRatio));
        float irradiance = MathF.Max(0.0f, Config.BaseIrradiance * pulseMultiplier * radialAttenuation * sunDot);

        if (sunDot >= Config.GrassThreshold)
        {
            float fullGrassDot = MathF.Min(1.0f, Config.GrassThreshold + 0.25f);
            float grassWeight = SmoothStep(Config.GrassThreshold, fullGrassDot, sunDot);
            return new DragonSunSample(
                dirToSun,
                dist,
                sunDot,
                solarPulse01,
                irradiance,
                grassWeight,
                RadialSurfaceClassification.SunlitSlope);
        }

        return new DragonSunSample(
            dirToSun,
            dist,
            sunDot,
            solarPulse01,
            irradiance,
            0.0f,
            RadialSurfaceClassification.GrazingCliff);
    }

    /// <summary>
    /// Evaluates a span of world surface positions and normals into <paramref name="results"/> with 0-byte GC.
    /// </summary>
    public void EvaluateBatch(
        ReadOnlySpan<Vector3> worldPositions,
        ReadOnlySpan<Vector3> surfaceNormals,
        ulong microTickIndex,
        Span<DragonSunSample> results)
    {
        int count = Math.Min(worldPositions.Length, Math.Min(surfaceNormals.Length, results.Length));
        for (int i = 0; i < count; i++)
        {
            results[i] = EvaluateSurface(worldPositions[i], surfaceNormals[i], microTickIndex);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothStep(float edge0, float edge1, float x)
    {
        if (edge1 <= edge0)
        {
            return x >= edge0 ? 1.0f : 0.0f;
        }
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }
}
