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
/// Lifecycle phase of an aetheric solar flare prominence erupting from the Dragon Sun.
/// </summary>
public enum AethericSolarFlarePhase : byte
{
    Dormant = 0,
    Swelling = 1,
    Warping = 2,
    Detaching = 3,
    DriftingWisp = 4
}

/// <summary>
/// Unmanaged sunspot sample representing a rotating/drifting dark umbra and penumbra region
/// on the Dragon Sun surface. Pure C# (<see cref="System.Numerics"/> only); 0-byte steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct SunspotSample : IEquatable<SunspotSample>
{
    public readonly int SpotId;
    public readonly Vector3 UnitDirection;
    public readonly Vector3 SurfaceWorldPos;
    public readonly float LatitudeRad;
    public readonly float LongitudeRad;
    public readonly float UmbraAngularRadiusRad;
    public readonly float PenumbraAngularRadiusRad;
    public readonly float DarknessIntensity01;
    public readonly byte Active;
    private readonly byte _pad0;
    private readonly ushort _pad1;

    public bool IsActive => Active != 0 && DarknessIntensity01 > 0.0f;

    public SunspotSample(
        int spotId,
        Vector3 unitDirection,
        Vector3 surfaceWorldPos,
        float latitudeRad,
        float longitudeRad,
        float umbraAngularRadiusRad,
        float penumbraAngularRadiusRad,
        float darknessIntensity01,
        byte active)
    {
        SpotId = spotId;
        UnitDirection = unitDirection;
        SurfaceWorldPos = surfaceWorldPos;
        LatitudeRad = latitudeRad;
        LongitudeRad = longitudeRad;
        UmbraAngularRadiusRad = umbraAngularRadiusRad;
        PenumbraAngularRadiusRad = penumbraAngularRadiusRad;
        DarknessIntensity01 = darknessIntensity01;
        Active = active;
        _pad0 = 0;
        _pad1 = 0;
    }

    /// <summary>
    /// Evaluates sunspot umbra/penumbra darkening in <c>[0.0, 1.0]</c> along a unit/non-unit direction
    /// pointing outward from the Dragon Sun center. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float EvaluateDarkeningAtDirection(Vector3 dirFromSunCenter)
    {
        if (!IsActive)
        {
            return 0.0f;
        }

        float lenSq = dirFromSunCenter.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq < 1e-8f)
        {
            return 0.0f;
        }

        Vector3 unitDir = dirFromSunCenter / MathF.Sqrt(lenSq);
        float cosAngle = Math.Clamp(Vector3.Dot(unitDir, UnitDirection), -1.0f, 1.0f);
        float angleRad = MathF.Acos(cosAngle);

        if (angleRad >= PenumbraAngularRadiusRad || PenumbraAngularRadiusRad <= 1e-5f)
        {
            return 0.0f;
        }

        if (angleRad <= UmbraAngularRadiusRad)
        {
            float umbraCore = UmbraAngularRadiusRad > 1e-5f
                ? 1.0f - (0.18f * (angleRad / UmbraAngularRadiusRad))
                : 1.0f;
            return Math.Clamp(umbraCore * DarknessIntensity01, 0.0f, 1.0f);
        }

        float penumbraT = (angleRad - UmbraAngularRadiusRad) / MathF.Max(1e-5f, PenumbraAngularRadiusRad - UmbraAngularRadiusRad);
        float penumbraFalloff = 1.0f - (penumbraT * penumbraT * (3.0f - (2.0f * penumbraT)));
        return Math.Clamp(0.45f * penumbraFalloff * DarknessIntensity01, 0.0f, 1.0f);
    }

    public bool Equals(SunspotSample other) =>
        SpotId == other.SpotId &&
        UnitDirection.Equals(other.UnitDirection) &&
        SurfaceWorldPos.Equals(other.SurfaceWorldPos) &&
        LatitudeRad.Equals(other.LatitudeRad) &&
        LongitudeRad.Equals(other.LongitudeRad) &&
        UmbraAngularRadiusRad.Equals(other.UmbraAngularRadiusRad) &&
        PenumbraAngularRadiusRad.Equals(other.PenumbraAngularRadiusRad) &&
        DarknessIntensity01.Equals(other.DarknessIntensity01) &&
        Active == other.Active;

    public override bool Equals(object? obj) => obj is SunspotSample other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(SpotId, UnitDirection, DarknessIntensity01, Active);
}

/// <summary>
/// Unmanaged aetheric solar flare prominence arc / detached drifting wisp sample.
/// Swells outward from active sunspot footprints, warps helically, and detaches into drifting flare wisps
/// whose intensity grows as <c>playerDistToSun</c> decreases. 0-byte steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct SolarFlareArc : IEquatable<SolarFlareArc>
{
    public readonly int FlareId;
    public readonly int SourceSunspotId;
    public readonly AethericSolarFlarePhase Phase;
    public readonly byte Active;
    public readonly byte IsDetachedWisp;
    private readonly byte _pad0;
    public readonly Vector3 AnchorFootprintA;
    public readonly Vector3 AnchorFootprintB;
    public readonly Vector3 ApexWorldPos;
    public readonly Vector3 WispVelocity;
    public readonly Vector3 TangentTwistAxis;
    public readonly float PhaseProgress01;
    public readonly float LifecycleProgress01;
    public readonly float ArchHeightMeters;
    public readonly float WarpDisplacementMeters;
    public readonly float AethericIntensity;
    public readonly float ProximityBoostFactor;
    public readonly float DetachFraction01;

    public bool IsActive => Active != 0 && AethericIntensity > 0.0f;

    public SolarFlareArc(
        int flareId,
        int sourceSunspotId,
        AethericSolarFlarePhase phase,
        byte active,
        byte isDetachedWisp,
        Vector3 anchorFootprintA,
        Vector3 anchorFootprintB,
        Vector3 apexWorldPos,
        Vector3 wispVelocity,
        Vector3 tangentTwistAxis,
        float phaseProgress01,
        float lifecycleProgress01,
        float archHeightMeters,
        float warpDisplacementMeters,
        float aethericIntensity,
        float proximityBoostFactor,
        float detachFraction01)
    {
        FlareId = flareId;
        SourceSunspotId = sourceSunspotId;
        Phase = phase;
        Active = active;
        IsDetachedWisp = isDetachedWisp;
        _pad0 = 0;
        AnchorFootprintA = anchorFootprintA;
        AnchorFootprintB = anchorFootprintB;
        ApexWorldPos = apexWorldPos;
        WispVelocity = wispVelocity;
        TangentTwistAxis = tangentTwistAxis;
        PhaseProgress01 = phaseProgress01;
        LifecycleProgress01 = lifecycleProgress01;
        ArchHeightMeters = archHeightMeters;
        WarpDisplacementMeters = warpDisplacementMeters;
        AethericIntensity = aethericIntensity;
        ProximityBoostFactor = proximityBoostFactor;
        DetachFraction01 = detachFraction01;
    }

    /// <summary>
    /// Evaluates a world-space point along the flare prominence arc or detached wisp filament for <paramref name="u01"/> in <c>[0, 1]</c>.
    /// Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 EvaluateArcPoint(float u01)
    {
        float u = Math.Clamp(u01, 0.0f, 1.0f);
        float invU = 1.0f - u;

        if (IsDetachedWisp != 0 || DetachFraction01 >= 0.999f)
        {
            // Detached drifting wisp filament curling around ApexWorldPos.
            float centered = (u - 0.5f) * 2.0f;
            float spanMeters = MathF.Max(1.0f, Vector3.Distance(AnchorFootprintA, AnchorFootprintB) * 0.65f);
            Vector3 lateral = TangentTwistAxis * (centered * spanMeters);
            float curl = MathF.Sin((u * MathF.PI * 2.0f) + (LifecycleProgress01 * MathF.PI * 4.0f));
            Vector3 driftDir = WispVelocity.LengthSquared() > 1e-6f ? Vector3.Normalize(WispVelocity) : Vector3.UnitY;
            return ApexWorldPos + lateral + (driftDir * (curl * WarpDisplacementMeters * 0.45f));
        }

        // Quadratic Bezier prominence arch lifted above midpoint with helical twist, pinching away as DetachFraction01 -> 1.
        Vector3 midBase = (AnchorFootprintA + AnchorFootprintB) * 0.5f;
        Vector3 controlApex = (2.0f * ApexWorldPos) - midBase;
        Vector3 anchoredPoint = (invU * invU * AnchorFootprintA) + (2.0f * invU * u * controlApex) + (u * u * AnchorFootprintB);
        float twistWave = MathF.Sin(u * MathF.PI) * MathF.Sin((u * MathF.PI * 2.0f) + (PhaseProgress01 * MathF.PI * 2.0f));
        Vector3 warpedPoint = anchoredPoint + (TangentTwistAxis * (twistWave * WarpDisplacementMeters));

        if (DetachFraction01 > 0.0f)
        {
            float centered = (u - 0.5f) * 2.0f;
            float spanMeters = MathF.Max(1.0f, Vector3.Distance(AnchorFootprintA, AnchorFootprintB) * 0.65f);
            Vector3 detachedPoint = ApexWorldPos + (TangentTwistAxis * (centered * spanMeters * 0.7f));
            return Vector3.Lerp(warpedPoint, detachedPoint, DetachFraction01);
        }

        return warpedPoint;
    }

    public bool Equals(SolarFlareArc other) =>
        FlareId == other.FlareId &&
        SourceSunspotId == other.SourceSunspotId &&
        Phase == other.Phase &&
        Active == other.Active &&
        IsDetachedWisp == other.IsDetachedWisp &&
        AnchorFootprintA.Equals(other.AnchorFootprintA) &&
        AnchorFootprintB.Equals(other.AnchorFootprintB) &&
        ApexWorldPos.Equals(other.ApexWorldPos) &&
        WispVelocity.Equals(other.WispVelocity) &&
        TangentTwistAxis.Equals(other.TangentTwistAxis) &&
        PhaseProgress01.Equals(other.PhaseProgress01) &&
        LifecycleProgress01.Equals(other.LifecycleProgress01) &&
        ArchHeightMeters.Equals(other.ArchHeightMeters) &&
        WarpDisplacementMeters.Equals(other.WarpDisplacementMeters) &&
        AethericIntensity.Equals(other.AethericIntensity) &&
        ProximityBoostFactor.Equals(other.ProximityBoostFactor) &&
        DetachFraction01.Equals(other.DetachFraction01);

    public override bool Equals(object? obj) => obj is SolarFlareArc other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(FlareId, Phase, ApexWorldPos, AethericIntensity);
}

/// <summary>
/// Aggregate unmanaged summary of Dragon Sun surface spots and aetheric flare prominences at a 60Hz tick.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DragonSunPhenomenaSummary : IEquatable<DragonSunPhenomenaSummary>
{
    public readonly ulong MicroTickIndex;
    public readonly float PlayerDistToSun;
    public readonly float ProximityBoostFactor;
    public readonly int ActiveSunspotCount;
    public readonly int ActiveFlareCount;
    public readonly int DetachedWispCount;
    public readonly float PeakFlareIntensity;
    public readonly float MeanSunspotDarkening01;

    public DragonSunPhenomenaSummary(
        ulong microTickIndex,
        float playerDistToSun,
        float proximityBoostFactor,
        int activeSunspotCount,
        int activeFlareCount,
        int detachedWispCount,
        float peakFlareIntensity,
        float meanSunspotDarkening01)
    {
        MicroTickIndex = microTickIndex;
        PlayerDistToSun = playerDistToSun;
        ProximityBoostFactor = proximityBoostFactor;
        ActiveSunspotCount = activeSunspotCount;
        ActiveFlareCount = activeFlareCount;
        DetachedWispCount = detachedWispCount;
        PeakFlareIntensity = peakFlareIntensity;
        MeanSunspotDarkening01 = meanSunspotDarkening01;
    }

    public bool Equals(DragonSunPhenomenaSummary other) =>
        MicroTickIndex == other.MicroTickIndex &&
        PlayerDistToSun.Equals(other.PlayerDistToSun) &&
        ProximityBoostFactor.Equals(other.ProximityBoostFactor) &&
        ActiveSunspotCount == other.ActiveSunspotCount &&
        ActiveFlareCount == other.ActiveFlareCount &&
        DetachedWispCount == other.DetachedWispCount &&
        PeakFlareIntensity.Equals(other.PeakFlareIntensity) &&
        MeanSunspotDarkening01.Equals(other.MeanSunspotDarkening01);

    public override bool Equals(object? obj) => obj is DragonSunPhenomenaSummary other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(MicroTickIndex, ActiveSunspotCount, ActiveFlareCount, DetachedWispCount);
}

/// <summary>
/// Central Dragon Sun radial lighting and 360-degree slope/grass classifier.
/// Computes <c>dirToSun = normalize(SphereCenter - worldPos)</c> and <c>sunDot = dot(normalize(surfaceNormal), dirToSun)</c>
/// with zero <c>+Y</c> up-axis assumptions so floor, equatorial walls, and ceiling receive identical radial physics.
/// Fixed 60Hz deterministic solar pulse, moving sunspots, and detaching aetheric solar flares from <c>ulong microTickIndex</c> and seed; 0-byte steady-state GC.
/// </summary>
public sealed class DragonSunLighting
{
    public const int MaxSunspots = 6;
    public const int MaxSolarFlares = 6;

    private const double TwoPi = Math.PI * 2.0;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct SunspotSeedParams
    {
        public float BaseLatitudeRad;
        public float BaseLongitudeRad;
        public float EquatorAngularSpeedRadSec;
        public float LatDriftAmpRad;
        public float LatDriftFreqHz;
        public float UmbraRad;
        public float PenumbraRad;
        public float PhaseOffsetRad;
        public float WaxFreqHz;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct SolarFlareSeedParams
    {
        public float CycleDurationSec;
        public float PhaseOffset01;
        public float FootpointHalfAngleRad;
        public float FootpointAzimuthRad;
        public float BaseHeightRatio;
        public float WarpRatio;
        public float TwistFreqHz;
        public float WispDriftSpeedRatio;
    }

    [InlineArray(MaxSunspots)]
    private struct SunspotSeedBuffer
    {
        private SunspotSeedParams _element0;
    }

    [InlineArray(MaxSolarFlares)]
    private struct SolarFlareSeedBuffer
    {
        private SolarFlareSeedParams _element0;
    }

    private readonly ulong _sunSeed;
    private readonly double _phaseOffsetRad;
    private readonly double _harmonicRatio;
    private readonly Vector3 _spinAxis;
    private readonly Vector3 _spinBasisX;
    private readonly Vector3 _spinBasisZ;
    private readonly SunspotSeedBuffer _sunspotSeeds;
    private readonly SolarFlareSeedBuffer _flareSeeds;

    public DragonSunConfig Config { get; }
    public Vector3 SphereCenter => Config.SphereCenter;
    public float GrassThreshold => Config.GrassThreshold;

    public DragonSunLighting(in DragonSunConfig config)
    {
        Config = config;
        _sunSeed = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "dragon_sun"u8);

        // Derive deterministic phase, secondary harmonic, and Dragon Sun spin basis purely from seed.
        ulong h0 = HollowEarthSeedMirror.SplitMix64(_sunSeed);
        ulong h1 = HollowEarthSeedMirror.SplitMix64(h0);
        ulong h2 = HollowEarthSeedMirror.SplitMix64(h1);
        _phaseOffsetRad = (h0 / (double)ulong.MaxValue) * TwoPi;
        _harmonicRatio = 1.61803398875 + ((h1 & 0xFFFFUL) / 65535.0) * 0.75;

        float tiltX = (NextUnit01(ref h2) - 0.5f) * 0.48f;
        float tiltZ = (NextUnit01(ref h2) - 0.5f) * 0.48f;
        _spinAxis = Vector3.Normalize(new Vector3(tiltX, 1.0f, tiltZ));
        Vector3 refVec = MathF.Abs(Vector3.Dot(_spinAxis, Vector3.UnitX)) < 0.9f ? Vector3.UnitX : Vector3.UnitZ;
        _spinBasisZ = Vector3.Normalize(Vector3.Cross(_spinAxis, refVec));
        _spinBasisX = Vector3.Normalize(Vector3.Cross(_spinBasisZ, _spinAxis));

        for (int i = 0; i < MaxSunspots; i++)
        {
            ulong s = HollowEarthSeedMirror.SplitMix64(_sunSeed ^ ((ulong)(i + 1) * 0x9E3779B97F4A7C15UL));
            float baseLon = (i * (MathF.PI * 2.0f / MaxSunspots)) + ((NextUnit01(ref s) - 0.5f) * 0.55f);
            float baseLat = (NextUnit01(ref s) - 0.5f) * 1.45f; // +/- ~41 deg active belt
            float umbra = 0.08f + (NextUnit01(ref s) * 0.07f);
            float penumbra = umbra * (1.75f + (NextUnit01(ref s) * 0.55f));
            _sunspotSeeds[i] = new SunspotSeedParams
            {
                BaseLatitudeRad = baseLat,
                BaseLongitudeRad = baseLon,
                EquatorAngularSpeedRadSec = 0.045f + (NextUnit01(ref s) * 0.035f),
                LatDriftAmpRad = 0.06f + (NextUnit01(ref s) * 0.08f),
                LatDriftFreqHz = 0.03f + (NextUnit01(ref s) * 0.04f),
                UmbraRad = umbra,
                PenumbraRad = penumbra,
                PhaseOffsetRad = NextUnit01(ref s) * (MathF.PI * 2.0f),
                WaxFreqHz = 0.025f + (NextUnit01(ref s) * 0.035f)
            };
        }

        for (int i = 0; i < MaxSolarFlares; i++)
        {
            ulong f = HollowEarthSeedMirror.SplitMix64(_sunSeed ^ ((ulong)(i + 37) * 0xBF58476D1CE4E5B9UL));
            _flareSeeds[i] = new SolarFlareSeedParams
            {
                CycleDurationSec = 10.0f + (NextUnit01(ref f) * 7.5f),
                PhaseOffset01 = (i / (float)MaxSolarFlares) + (NextUnit01(ref f) * 0.09f),
                FootpointHalfAngleRad = 0.11f + (NextUnit01(ref f) * 0.09f),
                FootpointAzimuthRad = NextUnit01(ref f) * (MathF.PI * 2.0f),
                BaseHeightRatio = 0.28f + (NextUnit01(ref f) * 0.22f),
                WarpRatio = 0.08f + (NextUnit01(ref f) * 0.09f),
                TwistFreqHz = 0.45f + (NextUnit01(ref f) * 0.45f),
                WispDriftSpeedRatio = 0.18f + (NextUnit01(ref f) * 0.14f)
            };
        }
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

    /// <summary>
    /// Computes the deterministic flare intensification multiplier as <paramref name="playerDistToSun"/> decreases
    /// toward the Dragon Sun surface (<see cref="DragonSunConfig.ReferenceRadius"/>). Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float EvaluateProximityFlareBoost(float playerDistToSun)
    {
        if (!float.IsFinite(playerDistToSun))
        {
            return 1.0f;
        }

        float safeDist = MathF.Max(Config.ReferenceRadius, playerDistToSun);
        float distRatio = safeDist / Config.ReferenceRadius;
        float closeWeight = 1.0f - SmoothStep(1.1f, 8.5f, distRatio);
        return 1.0f + (2.5f * closeWeight);
    }

    /// <summary>
    /// Evaluates a single rotating/drifting Dragon Sun sunspot at 60Hz <paramref name="microTickIndex"/>.
    /// Allocates 0 bytes.
    /// </summary>
    public SunspotSample EvaluateSunspot(int spotIndex, ulong microTickIndex)
    {
        int idx = Math.Clamp(spotIndex, 0, MaxSunspots - 1);
        SunspotSeedParams p = _sunspotSeeds[idx];
        double timeSec = microTickIndex / (double)HollowEarthSeedMirror.FixedTickRateHz;

        // Differential rotation: equatorial latitudes spin faster than higher latitudes.
        float lat = Math.Clamp(
            p.BaseLatitudeRad + (p.LatDriftAmpRad * MathF.Sin((float)((timeSec * p.LatDriftFreqHz * TwoPi) + p.PhaseOffsetRad))),
            -1.25f,
            1.25f);
        float cosLat = MathF.Cos(lat);
        float diffOmega = p.EquatorAngularSpeedRadSec * (0.72f + (0.28f * cosLat * cosLat));
        float lon = WrapRadians((float)(p.BaseLongitudeRad + (diffOmega * timeSec)));

        Vector3 unitDir = SpinCoordsToUnitDirection(lat, lon);
        Vector3 surfacePos = Config.SphereCenter + (unitDir * Config.ReferenceRadius);

        float waxWave = 0.5f + (0.5f * MathF.Sin((float)((timeSec * p.WaxFreqHz * TwoPi) + p.PhaseOffsetRad)));
        float darkness = 0.25f + (0.75f * waxWave);
        byte active = darkness > 0.02f ? (byte)1 : (byte)0;

        return new SunspotSample(
            spotId: idx,
            unitDirection: unitDir,
            surfaceWorldPos: surfacePos,
            latitudeRad: lat,
            longitudeRad: lon,
            umbraAngularRadiusRad: p.UmbraRad * (0.75f + (0.35f * waxWave)),
            penumbraAngularRadiusRad: p.PenumbraRad * (0.80f + (0.30f * waxWave)),
            darknessIntensity01: darkness,
            active: active);
    }

    /// <summary>
    /// Evaluates all Dragon Sun moving sunspots into <paramref name="destination"/> with 0-byte steady-state GC.
    /// </summary>
    public int EvaluateSunspots(ulong microTickIndex, Span<SunspotSample> destination)
    {
        int count = Math.Min(MaxSunspots, destination.Length);
        for (int i = 0; i < count; i++)
        {
            destination[i] = EvaluateSunspot(i, microTickIndex);
        }

        return count;
    }

    /// <summary>
    /// Evaluates combined sunspot umbra/penumbra darkening in <c>[0.0, 1.0]</c> along <paramref name="dirFromSunCenter"/>.
    /// Allocates 0 bytes.
    /// </summary>
    public float EvaluateSunspotDarkeningAtDirection(Vector3 dirFromSunCenter, ulong microTickIndex)
    {
        float lenSq = dirFromSunCenter.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq < 1e-8f)
        {
            return 0.0f;
        }

        Vector3 unitDir = dirFromSunCenter / MathF.Sqrt(lenSq);
        float brightSurvival = 1.0f;
        for (int i = 0; i < MaxSunspots; i++)
        {
            SunspotSample spot = EvaluateSunspot(i, microTickIndex);
            float d = spot.EvaluateDarkeningAtDirection(unitDir);
            brightSurvival *= (1.0f - d);
        }

        return Math.Clamp(1.0f - brightSurvival, 0.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates a single detaching aetheric solar flare prominence arc / drifting wisp at 60Hz <paramref name="microTickIndex"/>,
    /// intensifying as <paramref name="playerDistToSun"/> decreases. Allocates 0 bytes.
    /// </summary>
    public SolarFlareArc EvaluateSolarFlare(int flareIndex, ulong microTickIndex, float playerDistToSun)
    {
        int idx = Math.Clamp(flareIndex, 0, MaxSolarFlares - 1);
        SolarFlareSeedParams fp = _flareSeeds[idx];
        SunspotSample spot = EvaluateSunspot(idx % MaxSunspots, microTickIndex);

        double timeSec = microTickIndex / (double)HollowEarthSeedMirror.FixedTickRateHz;
        double cycleCycles = (timeSec / fp.CycleDurationSec) + fp.PhaseOffset01;
        float u = (float)(cycleCycles - Math.Floor(cycleCycles));

        float proximityBoost = EvaluateProximityFlareBoost(playerDistToSun);
        float sunRadius = Config.ReferenceRadius;

        // Tangent frame around sunspot normal for paired magnetic footprints and helical twist axis.
        Vector3 radialOut = spot.UnitDirection;
        Vector3 helper = MathF.Abs(Vector3.Dot(radialOut, _spinAxis)) < 0.9f ? _spinAxis : _spinBasisX;
        Vector3 tangentA = Vector3.Normalize(Vector3.Cross(radialOut, helper));
        Vector3 tangentB = Vector3.Normalize(Vector3.Cross(radialOut, tangentA));

        float dynamicAzimuth = fp.FootpointAzimuthRad + (float)(timeSec * 0.14);
        Vector3 footSepDir = (tangentA * MathF.Cos(dynamicAzimuth)) + (tangentB * MathF.Sin(dynamicAzimuth));
        Vector3 twistDir = Vector3.Normalize(Vector3.Cross(radialOut, footSepDir));

        Vector3 dirA = Vector3.Normalize((radialOut * MathF.Cos(fp.FootpointHalfAngleRad)) + (footSepDir * MathF.Sin(fp.FootpointHalfAngleRad)));
        Vector3 dirB = Vector3.Normalize((radialOut * MathF.Cos(fp.FootpointHalfAngleRad)) - (footSepDir * MathF.Sin(fp.FootpointHalfAngleRad)));
        Vector3 footA = Config.SphereCenter + (dirA * sunRadius);
        Vector3 footB = Config.SphereCenter + (dirB * sunRadius);

        AethericSolarFlarePhase phase;
        float phaseProgress01;
        float archHeightRatio;
        float warpAmount;
        float detachFraction01;
        float radialLiftMultiplier;
        float baseIntensity;
        byte isDetachedWisp = 0;
        byte active = 1;

        if (u < 0.12f)
        {
            phase = AethericSolarFlarePhase.Dormant;
            phaseProgress01 = u / 0.12f;
            archHeightRatio = 0.0f;
            warpAmount = 0.0f;
            detachFraction01 = 0.0f;
            radialLiftMultiplier = 0.0f;
            baseIntensity = 0.0f;
            active = 0;
        }
        else if (u < 0.42f)
        {
            phase = AethericSolarFlarePhase.Swelling;
            phaseProgress01 = (u - 0.12f) / 0.30f;
            float swellCurve = SmoothStep(0.0f, 1.0f, phaseProgress01);
            archHeightRatio = fp.BaseHeightRatio * swellCurve;
            warpAmount = fp.WarpRatio * sunRadius * 0.25f * swellCurve;
            detachFraction01 = 0.0f;
            radialLiftMultiplier = archHeightRatio;
            baseIntensity = 0.35f + (0.45f * swellCurve);
        }
        else if (u < 0.70f)
        {
            phase = AethericSolarFlarePhase.Warping;
            phaseProgress01 = (u - 0.42f) / 0.28f;
            float warpEnvelope = MathF.Sin(phaseProgress01 * MathF.PI);
            archHeightRatio = fp.BaseHeightRatio * (1.0f + (0.28f * phaseProgress01));
            warpAmount = fp.WarpRatio * sunRadius * (0.4f + (0.9f * warpEnvelope));
            detachFraction01 = 0.0f;
            radialLiftMultiplier = archHeightRatio;
            baseIntensity = 0.80f + (0.35f * warpEnvelope);
        }
        else if (u < 0.85f)
        {
            phase = AethericSolarFlarePhase.Detaching;
            phaseProgress01 = (u - 0.70f) / 0.15f;
            detachFraction01 = SmoothStep(0.0f, 1.0f, phaseProgress01);
            archHeightRatio = fp.BaseHeightRatio * (1.28f + (0.55f * detachFraction01));
            warpAmount = fp.WarpRatio * sunRadius * (0.75f + (0.45f * detachFraction01));
            radialLiftMultiplier = archHeightRatio;
            baseIntensity = 1.05f - (0.15f * detachFraction01);
        }
        else
        {
            phase = AethericSolarFlarePhase.DriftingWisp;
            phaseProgress01 = (u - 0.85f) / 0.15f;
            isDetachedWisp = 1;
            detachFraction01 = 1.0f;
            archHeightRatio = fp.BaseHeightRatio * (1.83f + (1.45f * phaseProgress01));
            warpAmount = fp.WarpRatio * sunRadius * (1.0f + (0.35f * MathF.Sin(phaseProgress01 * MathF.PI)));
            radialLiftMultiplier = archHeightRatio;
            baseIntensity = 0.90f * (1.0f - SmoothStep(0.15f, 1.0f, phaseProgress01));
        }

        float proximityHeightScale = 1.0f + (0.35f * (proximityBoost - 1.0f));
        float archHeightMeters = sunRadius * radialLiftMultiplier * proximityHeightScale;
        float twistAngle = (float)(timeSec * fp.TwistFreqHz * TwoPi) + (idx * 1.1f);
        Vector3 lateralWarp = (twistDir * MathF.Sin(twistAngle)) + (footSepDir * (0.35f * MathF.Cos(twistAngle * 0.7f)));
        float scaledWarpMeters = warpAmount * (1.0f + (0.25f * (proximityBoost - 1.0f)));

        Vector3 wispVelocity = active != 0
            ? ((radialOut * (sunRadius * fp.WispDriftSpeedRatio)) + (twistDir * (sunRadius * fp.WispDriftSpeedRatio * 0.35f))) * (0.65f + (0.35f * detachFraction01))
            : Vector3.Zero;

        Vector3 apexPos = Config.SphereCenter + (radialOut * (sunRadius + archHeightMeters)) + (lateralWarp * (scaledWarpMeters * 0.55f));
        float intensity = active != 0 ? MathF.Max(0.0f, baseIntensity * Config.BaseIrradiance * proximityBoost) : 0.0f;

        return new SolarFlareArc(
            flareId: idx,
            sourceSunspotId: spot.SpotId,
            phase: phase,
            active: active,
            isDetachedWisp: isDetachedWisp,
            anchorFootprintA: footA,
            anchorFootprintB: footB,
            apexWorldPos: apexPos,
            wispVelocity: wispVelocity,
            tangentTwistAxis: twistDir,
            phaseProgress01: phaseProgress01,
            lifecycleProgress01: u,
            archHeightMeters: archHeightMeters,
            warpDisplacementMeters: scaledWarpMeters,
            aethericIntensity: intensity,
            proximityBoostFactor: proximityBoost,
            detachFraction01: detachFraction01);
    }

    /// <summary>
    /// Evaluates all Dragon Sun aetheric solar flares into <paramref name="destination"/> with 0-byte steady-state GC.
    /// </summary>
    public int EvaluateSolarFlares(ulong microTickIndex, float playerDistToSun, Span<SolarFlareArc> destination)
    {
        int count = Math.Min(MaxSolarFlares, destination.Length);
        for (int i = 0; i < count; i++)
        {
            destination[i] = EvaluateSolarFlare(i, microTickIndex, playerDistToSun);
        }

        return count;
    }

    /// <summary>
    /// Evaluates combined additive radiance contributed by active flares and detached wisps near <paramref name="worldPos"/>.
    /// Allocates 0 bytes.
    /// </summary>
    public float EvaluateSolarFlareRadianceAtPoint(Vector3 worldPos, ulong microTickIndex, float playerDistToSun)
    {
        if (!float.IsFinite(worldPos.X) || !float.IsFinite(worldPos.Y) || !float.IsFinite(worldPos.Z))
        {
            return 0.0f;
        }

        float falloffRadius = MathF.Max(4.0f, Config.ReferenceRadius * 1.35f);
        float invTwoRadiusSq = 1.0f / (2.0f * falloffRadius * falloffRadius);
        float totalRadiance = 0.0f;

        for (int i = 0; i < MaxSolarFlares; i++)
        {
            SolarFlareArc flare = EvaluateSolarFlare(i, microTickIndex, playerDistToSun);
            if (!flare.IsActive)
            {
                continue;
            }

            // Sample 3 key points along the flare/wisp (foot/tail, apex, foot/head) with 0 heap allocs.
            float minDistSq = Vector3.DistanceSquared(worldPos, flare.ApexWorldPos);
            Vector3 pA = flare.EvaluateArcPoint(0.2f);
            Vector3 pB = flare.EvaluateArcPoint(0.8f);
            minDistSq = MathF.Min(minDistSq, Vector3.DistanceSquared(worldPos, pA));
            minDistSq = MathF.Min(minDistSq, Vector3.DistanceSquared(worldPos, pB));

            totalRadiance += flare.AethericIntensity * MathF.Exp(-minDistSq * invTwoRadiusSq);
        }

        return totalRadiance;
    }

    /// <summary>
    /// Evaluates moving sunspots, detaching aetheric solar flares, and aggregate solar summary in a single 0-byte GC pass.
    /// </summary>
    public DragonSunPhenomenaSummary EvaluateSolarPhenomena(
        ulong microTickIndex,
        float playerDistToSun,
        Span<SunspotSample> sunspotsOut,
        Span<SolarFlareArc> flaresOut,
        out int sunspotCount,
        out int flareCount)
    {
        sunspotCount = EvaluateSunspots(microTickIndex, sunspotsOut);
        flareCount = EvaluateSolarFlares(microTickIndex, playerDistToSun, flaresOut);

        int activeSpots = 0;
        float darknessSum = 0.0f;
        for (int i = 0; i < sunspotCount; i++)
        {
            if (sunspotsOut[i].IsActive)
            {
                activeSpots++;
                darknessSum += sunspotsOut[i].DarknessIntensity01;
            }
        }

        int activeFlares = 0;
        int detachedWisps = 0;
        float peakIntensity = 0.0f;
        for (int i = 0; i < flareCount; i++)
        {
            if (flaresOut[i].IsActive)
            {
                activeFlares++;
                if (flaresOut[i].IsDetachedWisp != 0)
                {
                    detachedWisps++;
                }

                if (flaresOut[i].AethericIntensity > peakIntensity)
                {
                    peakIntensity = flaresOut[i].AethericIntensity;
                }
            }
        }

        float meanDarkening = activeSpots > 0 ? darknessSum / activeSpots : 0.0f;
        float safePlayerDist = float.IsFinite(playerDistToSun) ? MathF.Max(0.0f, playerDistToSun) : Config.ReferenceRadius * 8.0f;

        return new DragonSunPhenomenaSummary(
            microTickIndex: microTickIndex,
            playerDistToSun: safePlayerDist,
            proximityBoostFactor: EvaluateProximityFlareBoost(playerDistToSun),
            activeSunspotCount: activeSpots,
            activeFlareCount: activeFlares,
            detachedWispCount: detachedWisps,
            peakFlareIntensity: peakIntensity,
            meanSunspotDarkening01: meanDarkening);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector3 SpinCoordsToUnitDirection(float latitudeRad, float longitudeRad)
    {
        float cosLat = MathF.Cos(latitudeRad);
        float sinLat = MathF.Sin(latitudeRad);
        float cosLon = MathF.Cos(longitudeRad);
        float sinLon = MathF.Sin(longitudeRad);
        Vector3 dir = (_spinAxis * sinLat) + (_spinBasisX * (cosLat * cosLon)) + (_spinBasisZ * (cosLat * sinLon));
        float lenSq = dir.LengthSquared();
        return lenSq > 1e-8f ? dir / MathF.Sqrt(lenSq) : _spinAxis;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float WrapRadians(float angle)
    {
        const float twoPi = MathF.PI * 2.0f;
        float wrapped = angle % twoPi;
        return wrapped < 0.0f ? wrapped + twoPi : wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float NextUnit01(ref ulong state)
    {
        state = HollowEarthSeedMirror.SplitMix64(state);
        return (state & 0x00FFFFFFUL) / 16777215.0f;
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
