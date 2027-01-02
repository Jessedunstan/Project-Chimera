using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Atmospheric precipitation &amp; phase state produced by planetoid sun-shadow cooling.
/// </summary>
public enum CryoPrecipitationPhase : byte
{
    Clear = 0,
    Mist = 1,
    Rain = 2,
    Snow = 3,
    SleetMix = 4
}

/// <summary>
/// Unmanaged configuration for <see cref="PlanetoidShadowAndCryoEngine"/>:
/// mist-to-rain (sunlit) vs mist/rain-to-snow (planetoid shade), slope-shear avalanches,
/// deep snowpack ice compression, and shaded river freezing.
/// Pure C# (<see cref="System.Numerics"/> only); zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct PlanetoidCryoConfig : IEquatable<PlanetoidCryoConfig>
{
    public readonly ulong Seed;
    public readonly Vector3 SunCenter;
    public readonly float SunRadius;
    public readonly float AmbientMistDensity01;
    public readonly float AmbientRainIntensity01;
    public readonly float RainCondensationRateMetersPerSec;
    public readonly float SnowAccumulationRateMetersPerSec;
    public readonly float SolarMeltRateMetersPerSec;
    public readonly float ShadowPrecipitationThreshold01;
    public readonly float SnowCompressionDepthThresholdMeters;
    public readonly float SnowCompressionRatePerSec;
    public readonly float SnowToIceCompressionRatio;
    public readonly float AvalancheSlopeThresholdSin;
    public readonly float AvalancheSnowShearThresholdMeters;
    public readonly float AvalancheBaseSlideSpeedMs;
    public readonly float RiverFreezeShadowThreshold01;
    public readonly float RiverFreezeRateMetersPerSec;
    public readonly float RiverFrozenMinCrustMeters;
    public readonly float RiverMaxIceCrustMeters;
    public readonly float ShadowCellSizeMeters;

    public static PlanetoidCryoConfig Default => new(
        seed: HollowEarthSeedMirror.CanonicalTestSeed,
        sunCenter: Vector3.Zero,
        sunRadius: 28.0f);

    /// <summary>
    /// Creates a cryo &amp; shadow configuration scaled cleanly to a Hollow Earth configuration.
    /// </summary>
    public static PlanetoidCryoConfig CreateForHollowScale(in HollowSphereConfig hollowConfig)
    {
        float sunR = hollowConfig.InnerRadius >= 1500.0f ? 1000.0f : 28.0f;
        float cellSize = hollowConfig.InnerRadius >= 1500.0f ? 16.0f : 8.0f;
        return new PlanetoidCryoConfig(
            seed: hollowConfig.Seed,
            sunCenter: hollowConfig.SphereCenter,
            sunRadius: sunR,
            shadowCellSizeMeters: cellSize);
    }

    public PlanetoidCryoConfig(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 sunCenter = default,
        float sunRadius = 28.0f,
        float ambientMistDensity01 = 0.72f,
        float ambientRainIntensity01 = 0.28f,
        float rainCondensationRateMetersPerSec = 0.14f,
        float snowAccumulationRateMetersPerSec = 0.26f,
        float solarMeltRateMetersPerSec = 0.08f,
        float shadowPrecipitationThreshold01 = 0.35f,
        float snowCompressionDepthThresholdMeters = 1.25f,
        float snowCompressionRatePerSec = 0.42f,
        float snowToIceCompressionRatio = 0.55f,
        float avalancheSlopeThresholdSin = 0.48f,
        float avalancheSnowShearThresholdMeters = 0.85f,
        float avalancheBaseSlideSpeedMs = 11.5f,
        float riverFreezeShadowThreshold01 = 0.45f,
        float riverFreezeRateMetersPerSec = 0.18f,
        float riverFrozenMinCrustMeters = 0.04f,
        float riverMaxIceCrustMeters = 1.60f,
        float shadowCellSizeMeters = 8.0f)
    {
        Seed = seed;
        SunCenter = sunCenter;
        SunRadius = float.IsFinite(sunRadius) && sunRadius > 0.0f ? sunRadius : 28.0f;
        AmbientMistDensity01 = float.IsFinite(ambientMistDensity01) ? Math.Clamp(ambientMistDensity01, 0.0f, 1.0f) : 0.72f;
        AmbientRainIntensity01 = float.IsFinite(ambientRainIntensity01) ? Math.Clamp(ambientRainIntensity01, 0.0f, 1.0f) : 0.28f;
        RainCondensationRateMetersPerSec = float.IsFinite(rainCondensationRateMetersPerSec) ? MathF.Max(0.01f, rainCondensationRateMetersPerSec) : 0.14f;
        SnowAccumulationRateMetersPerSec = float.IsFinite(snowAccumulationRateMetersPerSec) ? MathF.Max(0.01f, snowAccumulationRateMetersPerSec) : 0.26f;
        SolarMeltRateMetersPerSec = float.IsFinite(solarMeltRateMetersPerSec) ? MathF.Max(0.0f, solarMeltRateMetersPerSec) : 0.08f;
        ShadowPrecipitationThreshold01 = float.IsFinite(shadowPrecipitationThreshold01) ? Math.Clamp(shadowPrecipitationThreshold01, 0.05f, 0.90f) : 0.35f;
        SnowCompressionDepthThresholdMeters = float.IsFinite(snowCompressionDepthThresholdMeters) ? MathF.Max(0.15f, snowCompressionDepthThresholdMeters) : 1.25f;
        SnowCompressionRatePerSec = float.IsFinite(snowCompressionRatePerSec) ? MathF.Max(0.01f, snowCompressionRatePerSec) : 0.42f;
        SnowToIceCompressionRatio = float.IsFinite(snowToIceCompressionRatio) ? Math.Clamp(snowToIceCompressionRatio, 0.15f, 0.95f) : 0.55f;
        AvalancheSlopeThresholdSin = float.IsFinite(avalancheSlopeThresholdSin) ? Math.Clamp(avalancheSlopeThresholdSin, 0.15f, 0.95f) : 0.48f;
        AvalancheSnowShearThresholdMeters = float.IsFinite(avalancheSnowShearThresholdMeters) ? MathF.Max(0.10f, avalancheSnowShearThresholdMeters) : 0.85f;
        AvalancheBaseSlideSpeedMs = float.IsFinite(avalancheBaseSlideSpeedMs) ? MathF.Max(1.0f, avalancheBaseSlideSpeedMs) : 11.5f;
        RiverFreezeShadowThreshold01 = float.IsFinite(riverFreezeShadowThreshold01) ? Math.Clamp(riverFreezeShadowThreshold01, 0.10f, 0.95f) : 0.45f;
        RiverFreezeRateMetersPerSec = float.IsFinite(riverFreezeRateMetersPerSec) ? MathF.Max(0.01f, riverFreezeRateMetersPerSec) : 0.18f;
        RiverFrozenMinCrustMeters = float.IsFinite(riverFrozenMinCrustMeters) ? MathF.Max(0.005f, riverFrozenMinCrustMeters) : 0.04f;
        RiverMaxIceCrustMeters = float.IsFinite(riverMaxIceCrustMeters) ? MathF.Max(0.10f, riverMaxIceCrustMeters) : 1.60f;
        ShadowCellSizeMeters = float.IsFinite(shadowCellSizeMeters) ? MathF.Max(2.0f, shadowCellSizeMeters) : 8.0f;
    }

    public bool Equals(PlanetoidCryoConfig other) =>
        Seed == other.Seed &&
        SunCenter.Equals(other.SunCenter) &&
        SunRadius.Equals(other.SunRadius) &&
        AmbientMistDensity01.Equals(other.AmbientMistDensity01) &&
        AmbientRainIntensity01.Equals(other.AmbientRainIntensity01) &&
        SnowAccumulationRateMetersPerSec.Equals(other.SnowAccumulationRateMetersPerSec) &&
        SnowCompressionDepthThresholdMeters.Equals(other.SnowCompressionDepthThresholdMeters) &&
        AvalancheSlopeThresholdSin.Equals(other.AvalancheSlopeThresholdSin) &&
        AvalancheSnowShearThresholdMeters.Equals(other.AvalancheSnowShearThresholdMeters) &&
        RiverFreezeShadowThreshold01.Equals(other.RiverFreezeShadowThreshold01);

    public override bool Equals(object? obj) => obj is PlanetoidCryoConfig other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Seed, SunCenter, SunRadius, SnowCompressionDepthThresholdMeters);
}

/// <summary>
/// Unmanaged per-column cryo &amp; snowpack simulation cell inside <see cref="PlanetoidShadowAndCryoEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CryoColumnState
{
    public Vector3 WorldPos;
    public Vector3 SurfaceNormal;
    public Vector3 DownhillDir;
    public Vector3 AvalancheVelocity;
    public Vector3 SlideDirection;
    public float SlopeSin01;
    public float Shadow01;
    public float RimMistFactor01;
    public float GodRayFactor01;
    public float EffectiveMist01;
    public float RainRate01;
    public float SnowRate01;
    public float SnowThicknessMeters;
    public float CompressedIceMeters;
    public float IceCrustThicknessMeters;
    public float ShadowDurationSeconds;
    public uint AvalancheCooldownTicks;
    public byte IsRiverWaterway;
    public byte IsRiverFrozen;
    public byte AvalancheActive;
    public byte Active;
}

/// <summary>
/// Unmanaged sliding snow avalanche mass packet spawned when snowpack on a steep slope exceeds shear threshold.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CryoAvalanchePacket
{
    public Vector3 Origin;
    public Vector3 CurrentPosition;
    public Vector3 SlideDirection;
    public float SpeedMs;
    public float RemainingMassMeters;
    public float WidthMeters;
    public float AgeSeconds;
    public float MaxAgeSeconds;
    public int SourceColumnIndex;
    public byte Active;
    private byte _pad0;
    private ushort _pad1;
}

/// <summary>
/// Unmanaged fixed-capacity inline buffer of <see cref="CryoColumnState"/> entries (0-byte steady-state GC).
/// </summary>
[InlineArray(PlanetoidShadowAndCryoEngine.MaxCryoColumns)]
public struct CryoColumnBuffer
{
    private CryoColumnState _element0;
}

/// <summary>
/// Unmanaged fixed-capacity inline buffer of <see cref="CryoAvalanchePacket"/> entries (0-byte steady-state GC).
/// </summary>
[InlineArray(PlanetoidShadowAndCryoEngine.MaxAvalanchePackets)]
public struct CryoAvalancheBuffer
{
    private CryoAvalanchePacket _element0;
}

/// <summary>
/// Unmanaged cryo &amp; planetoid sun-shadow evaluation sample returned by
/// <see cref="PlanetoidShadowAndCryoEngine.EvaluateCryoColumn"/> and
/// <see cref="PlanetoidShadowAndCryoEngine.EvaluateRegion"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CryoColumnSample
{
    public readonly Vector3 WorldPos;
    public readonly float Shadow01;
    public readonly float RimMistFactor01;
    public readonly float GodRayFactor01;
    public readonly float EffectiveMist01;
    public readonly float RainRate01;
    public readonly float SnowRate01;
    public readonly float SnowThicknessMeters;
    public readonly float CompressedIceMeters;
    public readonly float SlopeSin01;
    public readonly Vector3 AvalancheVelocity;
    public readonly Vector3 SlideDirection;
    public readonly float IceCrustThicknessMeters;
    public readonly CryoPrecipitationPhase PrecipitationPhase;
    public readonly bool AvalancheActive;
    public readonly bool IsRiverWaterway;
    public readonly bool IsRiverFrozen;

    public CryoColumnSample(
        Vector3 worldPos,
        float shadow01,
        float rimMistFactor01,
        float godRayFactor01,
        float effectiveMist01,
        float rainRate01,
        float snowRate01,
        float snowThicknessMeters,
        float compressedIceMeters,
        float slopeSin01,
        bool avalancheActive,
        Vector3 avalancheVelocity,
        Vector3 slideDirection,
        bool isRiverWaterway,
        bool isRiverFrozen,
        float iceCrustThicknessMeters,
        CryoPrecipitationPhase precipitationPhase)
    {
        WorldPos = worldPos;
        Shadow01 = shadow01;
        RimMistFactor01 = rimMistFactor01;
        GodRayFactor01 = godRayFactor01;
        EffectiveMist01 = effectiveMist01;
        RainRate01 = rainRate01;
        SnowRate01 = snowRate01;
        SnowThicknessMeters = snowThicknessMeters;
        CompressedIceMeters = compressedIceMeters;
        SlopeSin01 = slopeSin01;
        AvalancheActive = avalancheActive;
        AvalancheVelocity = avalancheVelocity;
        SlideDirection = slideDirection;
        IsRiverWaterway = isRiverWaterway;
        IsRiverFrozen = isRiverFrozen;
        IceCrustThicknessMeters = iceCrustThicknessMeters;
        PrecipitationPhase = precipitationPhase;
    }
}

/// <summary>
/// Unmanaged aggregate statistics produced by <see cref="PlanetoidShadowAndCryoEngine.EvaluateRegion"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CryoRegionSummary
{
    public readonly int EvaluatedCount;
    public readonly float AverageShadow01;
    public readonly float AverageSnowThicknessMeters;
    public readonly float MaxSnowThicknessMeters;
    public readonly float TotalCompressedIceMeters;
    public readonly int ActiveAvalancheCount;
    public readonly int FrozenRiverSampleCount;
    public readonly int RainSampleCount;
    public readonly int SnowSampleCount;

    public CryoRegionSummary(
        int evaluatedCount,
        float averageShadow01,
        float averageSnowThicknessMeters,
        float maxSnowThicknessMeters,
        float totalCompressedIceMeters,
        int activeAvalancheCount,
        int frozenRiverSampleCount,
        int rainSampleCount,
        int snowSampleCount)
    {
        EvaluatedCount = evaluatedCount;
        AverageShadow01 = averageShadow01;
        AverageSnowThicknessMeters = averageSnowThicknessMeters;
        MaxSnowThicknessMeters = maxSnowThicknessMeters;
        TotalCompressedIceMeters = totalCompressedIceMeters;
        ActiveAvalancheCount = activeAvalancheCount;
        FrozenRiverSampleCount = frozenRiverSampleCount;
        RainSampleCount = rainSampleCount;
        SnowSampleCount = snowSampleCount;
    }
}

/// <summary>
/// Pure C# 60Hz deterministic engine coupling static planetoid Dragon Sun shadows with Hollow Earth
/// atmospheric phase conversion (mist -&gt; rain in sun, mist/rain -&gt; snow in shade), unstable steep-slope
/// snow avalanches with downhill mass transfer, deep snowpack compaction into glacial ice, and freezing of
/// waterways inside persistent sun-shadows.
/// Unmanaged value-type state; zero Godot references; 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PlanetoidShadowAndCryoEngine
{
    public const int MaxCryoColumns = 64;
    public const int MaxAvalanchePackets = 24;
    private const float FixedDtSeconds = 1.0f / HollowEarthSeedMirror.FixedTickRateHz;

    public PlanetoidCryoConfig Config;
    public CryoColumnBuffer Columns;
    public CryoAvalancheBuffer Avalanches;
    public ulong LastSteppedTick;
    public float SimulatedElapsedSeconds;
    public int ActiveColumnCount;
    public int ActiveAvalancheCount;
    public int TotalAvalanchesTriggered;
    public int TotalFrozenRiverColumns;
    public int NextAvalancheCursor;
    public byte Initialized;
    private byte _pad0;
    private ushort _pad1;

    public static PlanetoidShadowAndCryoEngine Create(in PlanetoidCryoConfig config)
    {
        return new PlanetoidShadowAndCryoEngine
        {
            Config = config,
            LastSteppedTick = 0UL,
            SimulatedElapsedSeconds = 0.0f,
            ActiveColumnCount = 0,
            ActiveAvalancheCount = 0,
            TotalAvalanchesTriggered = 0,
            TotalFrozenRiverColumns = 0,
            NextAvalancheCursor = 0,
            Initialized = 1
        };
    }

    public static PlanetoidShadowAndCryoEngine CreateDefault() => Create(PlanetoidCryoConfig.Default);

    public static PlanetoidShadowAndCryoEngine CreateForHollowEarth(in HollowSphereConfig hollowConfig) =>
        Create(PlanetoidCryoConfig.CreateForHollowScale(in hollowConfig));

    /// <summary>
    /// Evaluates static planetoid sun-shadows directly at <paramref name="worldPos"/>. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluatePlanetoidSunShadow01(
        in FloatingPlanetoidField planetoids,
        Vector3 worldPos,
        Vector3 sunCenter,
        out float rimMistFactor01,
        out float godRayFactor01) =>
        planetoids.EvaluatePlanetoidSunShadow01(worldPos, sunCenter, out rimMistFactor01, out godRayFactor01);

    /// <summary>
    /// Evaluates static planetoid sun-shadows directly at <paramref name="worldPos"/> using configured Dragon Sun
    /// center and radius. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float EvaluatePlanetoidSunShadow01(
        in FloatingPlanetoidField planetoids,
        Vector3 worldPos,
        out float rimMistFactor01,
        out float godRayFactor01) =>
        planetoids.EvaluatePlanetoidSunShadow01(worldPos, Config.SunCenter, Config.SunRadius, out rimMistFactor01, out godRayFactor01);

    /// <summary>
    /// Registers an explicit tracked cryo column (returns column index, or -1 if full). Allocates 0 bytes.
    /// </summary>
    public int RegisterColumn(
        Vector3 worldPos,
        Vector3 surfaceNormal,
        float slopeSin01,
        Vector3 downhillDir,
        bool isRiverWaterway = false,
        float initialSnowMeters = 0.0f,
        float initialCompressedIceMeters = 0.0f)
    {
        if (ActiveColumnCount >= MaxCryoColumns)
        {
            return -1;
        }

        if (!IsFinite(worldPos))
        {
            return -1;
        }

        Vector3 normal = NormalizeOrFallback(surfaceNormal, Vector3.UnitY);
        Vector3 tangentDown = downhillDir - (normal * Vector3.Dot(downhillDir, normal));
        tangentDown = NormalizeOrFallback(tangentDown, ComputePoleSafeTangent(normal));

        int idx = ActiveColumnCount++;
        Columns[idx] = new CryoColumnState
        {
            WorldPos = worldPos,
            SurfaceNormal = normal,
            DownhillDir = tangentDown,
            AvalancheVelocity = Vector3.Zero,
            SlideDirection = tangentDown,
            SlopeSin01 = Math.Clamp(float.IsFinite(slopeSin01) ? slopeSin01 : 0.0f, 0.0f, 1.0f),
            Shadow01 = 0.0f,
            RimMistFactor01 = 0.0f,
            GodRayFactor01 = 0.0f,
            EffectiveMist01 = 0.0f,
            RainRate01 = 0.0f,
            SnowRate01 = 0.0f,
            SnowThicknessMeters = MathF.Max(0.0f, float.IsFinite(initialSnowMeters) ? initialSnowMeters : 0.0f),
            CompressedIceMeters = MathF.Max(0.0f, float.IsFinite(initialCompressedIceMeters) ? initialCompressedIceMeters : 0.0f),
            IceCrustThicknessMeters = 0.0f,
            ShadowDurationSeconds = 0.0f,
            AvalancheCooldownTicks = 0u,
            IsRiverWaterway = isRiverWaterway ? (byte)1 : (byte)0,
            IsRiverFrozen = 0,
            AvalancheActive = 0,
            Active = 1
        };
        return idx;
    }

    /// <summary>
    /// Deterministically seeds tracked cryo columns on the Hollow Earth shell around <paramref name="focusWorldPos"/>
    /// and directly under every floating planetoid's sun-shadow footprint. Allocates 0 bytes.
    /// </summary>
    public int SeedPlanetoidShadowColumns(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        Vector3 focusWorldPos,
        IVoxelVolume? world = null)
    {
        ActiveColumnCount = 0;

        // 1. Seed a 5x5 local tangent patch centered at focusWorldPos projected onto the shell.
        Vector3 safeFocus = IsFinite(focusWorldPos) && Vector3.DistanceSquared(focusWorldPos, hollowConfig.SphereCenter) > 1.0f
            ? focusWorldPos
            : hollowConfig.SphereCenter + new Vector3(0.0f, -hollowConfig.InnerRadius, 0.0f);

        Vector3 focusDir = Vector3.Normalize(safeFocus - hollowConfig.SphereCenter);
        Vector3 focusUp = -focusDir;
        RadialGravityCollider.UpdateTangentFrame(focusUp, focusUp, Vector3.Zero, out Vector3 fwd, out Vector3 right);
        float stepM = Config.ShadowCellSizeMeters;

        for (int gz = -2; gz <= 2 && ActiveColumnCount < MaxCryoColumns; gz++)
        {
            for (int gx = -2; gx <= 2 && ActiveColumnCount < MaxCryoColumns; gx++)
            {
                Vector3 probeDir = Vector3.Normalize(
                    (focusDir * hollowConfig.InnerRadius) +
                    (right * (gx * stepM)) +
                    (fwd * (gz * stepM)));

                RegisterShellColumnForDirection(in hollowConfig, probeDir, world);
            }
        }

        // 2. Seed one umbra-center column directly beneath each floating planetoid.
        for (int i = 0; i < planetoids.Count && ActiveColumnCount < MaxCryoColumns; i++)
        {
            FloatingPlanetoidEntry planet = planetoids.GetEntry(i);
            Vector3 toPlanet = planet.Center - Config.SunCenter;
            if (toPlanet.LengthSquared() <= 1e-4f)
            {
                continue;
            }

            Vector3 rayDir = Vector3.Normalize(toPlanet);
            RegisterShellColumnForDirection(in hollowConfig, rayDir, world);
        }

        return ActiveColumnCount;
    }

    /// <summary>
    /// Advances all tracked cryo columns and avalanche mass packets by one fixed 60Hz tick (<c>1/60s</c>).
    /// Allocates 0 bytes.
    /// </summary>
    public void Step(
        ulong microTickIndex,
        in FloatingPlanetoidField planetoids,
        float ambientMist01 = -1.0f,
        float ambientRain01 = -1.0f)
    {
        if (Initialized == 0)
        {
            Config = PlanetoidCryoConfig.Default;
            Initialized = 1;
        }

        LastSteppedTick = microTickIndex;
        SimulatedElapsedSeconds += FixedDtSeconds;

        float baseMist = ambientMist01 >= 0.0f
            ? Math.Clamp(ambientMist01, 0.0f, 1.0f)
            : Config.AmbientMistDensity01;
        float baseRain = ambientRain01 >= 0.0f
            ? Math.Clamp(ambientRain01, 0.0f, 1.0f)
            : Config.AmbientRainIntensity01;

        int frozenCount = 0;

        for (int i = 0; i < ActiveColumnCount; i++)
        {
            ref CryoColumnState col = ref Columns[i];
            if (col.Active == 0)
            {
                continue;
            }

            if (col.AvalancheCooldownTicks > 0u)
            {
                col.AvalancheCooldownTicks--;
            }

            float shadow01 = planetoids.EvaluatePlanetoidSunShadow01(
                col.WorldPos,
                Config.SunCenter,
                Config.SunRadius,
                out float rimMist01,
                out float godRay01);

            col.Shadow01 = shadow01;
            col.RimMistFactor01 = rimMist01;
            col.GodRayFactor01 = godRay01;

            ComputePrecipitation(
                in Config,
                shadow01,
                rimMist01,
                baseMist,
                baseRain,
                out float effectiveMist,
                out float rainRate,
                out float snowRate,
                out _);

            col.EffectiveMist01 = effectiveMist;
            col.RainRate01 = rainRate;
            col.SnowRate01 = snowRate;

            // Snow accumulation in shade vs solar melt in sun.
            if (snowRate > 0.0f)
            {
                col.SnowThicknessMeters += snowRate * Config.SnowAccumulationRateMetersPerSec * FixedDtSeconds;
            }
            else if (col.SnowThicknessMeters > 0.0f)
            {
                float sunExposure = MathF.Max(0.0f, 1.0f - shadow01);
                float melt = Config.SolarMeltRateMetersPerSec * sunExposure * FixedDtSeconds;
                col.SnowThicknessMeters = MathF.Max(0.0f, col.SnowThicknessMeters - melt);
            }

            // Deep snowpack -> glacial ice compression.
            if (col.SnowThicknessMeters > Config.SnowCompressionDepthThresholdMeters)
            {
                float excess = col.SnowThicknessMeters - Config.SnowCompressionDepthThresholdMeters;
                float compactFraction = 1.0f - MathF.Exp(-Config.SnowCompressionRatePerSec * FixedDtSeconds);
                float compactedSnow = MathF.Min(excess, excess * compactFraction);
                col.SnowThicknessMeters -= compactedSnow;
                col.CompressedIceMeters += compactedSnow * Config.SnowToIceCompressionRatio;
            }

            // Unstable steep-slope snow avalanche shear trigger.
            col.AvalancheActive = 0;
            col.AvalancheVelocity = Vector3.Zero;
            if (col.SlopeSin01 >= Config.AvalancheSlopeThresholdSin &&
                col.SnowThicknessMeters >= Config.AvalancheSnowShearThresholdMeters &&
                col.AvalancheCooldownTicks == 0u)
            {
                float releasedMass = col.SnowThicknessMeters * 0.72f;
                col.SnowThicknessMeters -= releasedMass;
                col.AvalancheCooldownTicks = 45u;

                Vector3 slideDir = NormalizeOrFallback(col.DownhillDir, ComputePoleSafeTangent(col.SurfaceNormal));
                float slideSpeed = Config.AvalancheBaseSlideSpeedMs * (0.65f + (0.70f * col.SlopeSin01));
                col.SlideDirection = slideDir;
                col.AvalancheVelocity = slideDir * slideSpeed;
                col.AvalancheActive = 1;

                SpawnAvalanchePacket(i, col.WorldPos, slideDir, slideSpeed, releasedMass);
            }

            // Shaded river freezing vs sunlit thawing.
            if (col.IsRiverWaterway != 0)
            {
                if (shadow01 >= Config.RiverFreezeShadowThreshold01)
                {
                    col.ShadowDurationSeconds += FixedDtSeconds;
                    float freezeGain = Config.RiverFreezeRateMetersPerSec * shadow01 * FixedDtSeconds;
                    col.IceCrustThicknessMeters = MathF.Min(
                        Config.RiverMaxIceCrustMeters,
                        col.IceCrustThicknessMeters + freezeGain);
                }
                else
                {
                    col.ShadowDurationSeconds = MathF.Max(0.0f, col.ShadowDurationSeconds - (FixedDtSeconds * 0.5f));
                    float thawLoss = Config.SolarMeltRateMetersPerSec * (1.0f - shadow01) * FixedDtSeconds;
                    col.IceCrustThicknessMeters = MathF.Max(0.0f, col.IceCrustThicknessMeters - thawLoss);
                }

                col.IsRiverFrozen = col.IceCrustThicknessMeters >= Config.RiverFrozenMinCrustMeters
                    ? (byte)1
                    : (byte)0;
                if (col.IsRiverFrozen != 0)
                {
                    frozenCount++;
                }
            }
            else
            {
                col.IsRiverFrozen = 0;
            }
        }

        StepAvalanchePackets(in planetoids);
        TotalFrozenRiverColumns = frozenCount;
    }

    /// <summary>
    /// Advances the cryo engine by one fixed 60Hz tick (<c>1/60s</c>), auto-seeding shell &amp; planetoid-shadow
    /// columns on first tick if none have been registered yet. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Step(
        ulong microTickIndex,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        Vector3 focusWorldPos,
        float ambientMist01 = -1.0f,
        float ambientRain01 = -1.0f) =>
        Step(microTickIndex, in hollowConfig, in planetoids, world: null, focusWorldPos, ambientMist01, ambientRain01);

    /// <summary>
    /// Advances the cryo engine by one fixed 60Hz tick (<c>1/60s</c>) with optional <see cref="IVoxelVolume"/>
    /// river/fluid inspection, auto-seeding shell &amp; planetoid-shadow columns on first tick if empty.
    /// Allocates 0 bytes.
    /// </summary>
    public void Step(
        ulong microTickIndex,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        IVoxelVolume? world,
        Vector3 focusWorldPos,
        float ambientMist01 = -1.0f,
        float ambientRain01 = -1.0f)
    {
        if (Initialized == 0)
        {
            Config = PlanetoidCryoConfig.CreateForHollowScale(in hollowConfig);
            Initialized = 1;
        }

        if (ActiveColumnCount == 0)
        {
            SeedPlanetoidShadowColumns(in hollowConfig, in planetoids, focusWorldPos, world);
        }

        Step(microTickIndex, in planetoids, ambientMist01, ambientRain01);
    }

    /// <summary>
    /// Evaluates cryo state at <paramref name="worldPos"/> using tracked columns and active avalanche packets,
    /// falling back to analytical time-integrated Hollow Earth shell physics for arbitrary unseeded coordinates.
    /// Allocates 0 bytes.
    /// </summary>
    public readonly CryoColumnSample EvaluateCryoColumn(
        Vector3 worldPos,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        IVoxelVolume? world = null,
        float ambientMist01 = -1.0f,
        float ambientRain01 = -1.0f)
    {
        ResolveHollowShellGeometry(in hollowConfig, worldPos, world, out Vector3 surfaceNormal, out float slopeSin01, out Vector3 downhillDir, out bool isRiver);
        return EvaluateCryoColumnInternal(
            worldPos,
            in planetoids,
            surfaceNormal,
            slopeSin01,
            downhillDir,
            isRiver,
            ambientMist01,
            ambientRain01);
    }

    /// <summary>
    /// Evaluates cryo state at <paramref name="worldPos"/> using explicit terrain slope/river parameters
    /// and tracked columns/avalanche packets. Allocates 0 bytes.
    /// </summary>
    public readonly CryoColumnSample EvaluateCryoColumn(
        Vector3 worldPos,
        in FloatingPlanetoidField planetoids,
        float slopeSin01 = 0.0f,
        Vector3 downhillDir = default,
        bool isRiverWaterway = false,
        float ambientMist01 = -1.0f,
        float ambientRain01 = -1.0f)
    {
        Vector3 rel = worldPos - Config.SunCenter;
        Vector3 normal = NormalizeOrFallback(-rel, Vector3.UnitY);
        Vector3 tangentDown = downhillDir - (normal * Vector3.Dot(downhillDir, normal));
        tangentDown = NormalizeOrFallback(tangentDown, ComputePoleSafeTangent(normal));
        return EvaluateCryoColumnInternal(
            worldPos,
            in planetoids,
            normal,
            Math.Clamp(float.IsFinite(slopeSin01) ? slopeSin01 : 0.0f, 0.0f, 1.0f),
            tangentDown,
            isRiverWaterway,
            ambientMist01,
            ambientRain01);
    }

    /// <summary>
    /// Evaluates a batch of world positions against Hollow Earth + planetoid shadows into
    /// <paramref name="samplesOut"/> with 0-byte steady-state GC allocation.
    /// </summary>
    public readonly CryoRegionSummary EvaluateRegion(
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        ReadOnlySpan<Vector3> worldPositions,
        Span<CryoColumnSample> samplesOut,
        IVoxelVolume? world = null,
        float ambientMist01 = -1.0f,
        float ambientRain01 = -1.0f)
    {
        int n = Math.Min(worldPositions.Length, samplesOut.Length);
        if (n <= 0)
        {
            return default;
        }

        float sumShadow = 0.0f;
        float sumSnow = 0.0f;
        float maxSnow = 0.0f;
        float sumIce = 0.0f;
        int avalancheCount = 0;
        int frozenRiverCount = 0;
        int rainCount = 0;
        int snowCount = 0;

        for (int i = 0; i < n; i++)
        {
            CryoColumnSample sample = EvaluateCryoColumn(
                worldPositions[i],
                in hollowConfig,
                in planetoids,
                world,
                ambientMist01,
                ambientRain01);
            samplesOut[i] = sample;

            AccumulateSummary(
                in sample,
                ref sumShadow,
                ref sumSnow,
                ref maxSnow,
                ref sumIce,
                ref avalancheCount,
                ref frozenRiverCount,
                ref rainCount,
                ref snowCount);
        }

        return new CryoRegionSummary(
            evaluatedCount: n,
            averageShadow01: sumShadow / n,
            averageSnowThicknessMeters: sumSnow / n,
            maxSnowThicknessMeters: maxSnow,
            totalCompressedIceMeters: sumIce,
            activeAvalancheCount: avalancheCount,
            frozenRiverSampleCount: frozenRiverCount,
            rainSampleCount: rainCount,
            snowSampleCount: snowCount);
    }

    /// <summary>
    /// Evaluates a batch of world positions directly against <see cref="FloatingPlanetoidField"/>
    /// into <paramref name="samplesOut"/> with 0-byte steady-state GC allocation.
    /// </summary>
    public readonly CryoRegionSummary EvaluateRegion(
        in FloatingPlanetoidField planetoids,
        ReadOnlySpan<Vector3> worldPositions,
        Span<CryoColumnSample> samplesOut,
        float slopeSin01 = 0.0f,
        Vector3 downhillDir = default,
        bool isRiverWaterway = false,
        float ambientMist01 = -1.0f,
        float ambientRain01 = -1.0f)
    {
        int n = Math.Min(worldPositions.Length, samplesOut.Length);
        if (n <= 0)
        {
            return default;
        }

        float sumShadow = 0.0f;
        float sumSnow = 0.0f;
        float maxSnow = 0.0f;
        float sumIce = 0.0f;
        int avalancheCount = 0;
        int frozenRiverCount = 0;
        int rainCount = 0;
        int snowCount = 0;

        for (int i = 0; i < n; i++)
        {
            CryoColumnSample sample = EvaluateCryoColumn(
                worldPositions[i],
                in planetoids,
                slopeSin01,
                downhillDir,
                isRiverWaterway,
                ambientMist01,
                ambientRain01);
            samplesOut[i] = sample;

            AccumulateSummary(
                in sample,
                ref sumShadow,
                ref sumSnow,
                ref maxSnow,
                ref sumIce,
                ref avalancheCount,
                ref frozenRiverCount,
                ref rainCount,
                ref snowCount);
        }

        return new CryoRegionSummary(
            evaluatedCount: n,
            averageShadow01: sumShadow / n,
            averageSnowThicknessMeters: sumSnow / n,
            maxSnowThicknessMeters: maxSnow,
            totalCompressedIceMeters: sumIce,
            activeAvalancheCount: avalancheCount,
            frozenRiverSampleCount: frozenRiverCount,
            rainSampleCount: rainCount,
            snowSampleCount: snowCount);
    }

    private readonly CryoColumnSample EvaluateCryoColumnInternal(
        Vector3 worldPos,
        in FloatingPlanetoidField planetoids,
        Vector3 surfaceNormal,
        float slopeSin01,
        Vector3 downhillDir,
        bool isRiverWaterway,
        float ambientMist01,
        float ambientRain01)
    {
        if (!IsFinite(worldPos))
        {
            return default;
        }

        // Check nearest tracked column within cell radius first for stateful PDE accuracy.
        float matchRadiusSq = Config.ShadowCellSizeMeters * Config.ShadowCellSizeMeters * 0.55f;
        int matchedIdx = -1;
        float bestDistSq = matchRadiusSq;

        for (int i = 0; i < ActiveColumnCount; i++)
        {
            CryoColumnState col = Columns[i];
            if (col.Active == 0)
            {
                continue;
            }

            float dSq = Vector3.DistanceSquared(worldPos, col.WorldPos);
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                matchedIdx = i;
            }
        }

        float shadow01 = planetoids.EvaluatePlanetoidSunShadow01(
            worldPos,
            Config.SunCenter,
            Config.SunRadius,
            out float rimMist01,
            out float godRay01);

        float baseMist = ambientMist01 >= 0.0f
            ? Math.Clamp(ambientMist01, 0.0f, 1.0f)
            : Config.AmbientMistDensity01;
        float baseRain = ambientRain01 >= 0.0f
            ? Math.Clamp(ambientRain01, 0.0f, 1.0f)
            : Config.AmbientRainIntensity01;

        ComputePrecipitation(
            in Config,
            shadow01,
            rimMist01,
            baseMist,
            baseRain,
            out float effectiveMist,
            out float rainRate,
            out float snowRate,
            out CryoPrecipitationPhase phase);

        // Check any active sliding avalanche packet passing through worldPos.
        bool packetAvalanche = false;
        Vector3 packetVel = Vector3.Zero;
        Vector3 packetSlideDir = downhillDir;
        float packetSnowOverlay = 0.0f;

        for (int p = 0; p < MaxAvalanchePackets; p++)
        {
            CryoAvalanchePacket pkt = Avalanches[p];
            if (pkt.Active == 0)
            {
                continue;
            }

            float w = MathF.Max(2.0f, pkt.WidthMeters);
            if (Vector3.DistanceSquared(worldPos, pkt.CurrentPosition) <= w * w)
            {
                packetAvalanche = true;
                packetVel = pkt.SlideDirection * pkt.SpeedMs;
                packetSlideDir = pkt.SlideDirection;
                packetSnowOverlay += pkt.RemainingMassMeters * 0.25f;
            }
        }

        if (matchedIdx >= 0)
        {
            CryoColumnState col = Columns[matchedIdx];
            bool avActive = col.AvalancheActive != 0 || packetAvalanche;
            Vector3 avVel = col.AvalancheActive != 0 ? col.AvalancheVelocity : packetVel;
            Vector3 slideDir = col.AvalancheActive != 0 ? col.SlideDirection : packetSlideDir;

            return new CryoColumnSample(
                worldPos,
                shadow01,
                rimMist01,
                godRay01,
                effectiveMist,
                rainRate,
                snowRate,
                col.SnowThicknessMeters + packetSnowOverlay,
                col.CompressedIceMeters,
                col.SlopeSin01,
                avActive,
                avVel,
                slideDir,
                col.IsRiverWaterway != 0,
                col.IsRiverFrozen != 0,
                col.IceCrustThicknessMeters,
                phase);
        }

        // Analytical time-integrated fallback for arbitrary unseeded Hollow Earth coordinates.
        float elapsed = MathF.Max(0.0f, SimulatedElapsedSeconds);
        float rawSnow = snowRate > 0.0f
            ? snowRate * Config.SnowAccumulationRateMetersPerSec * elapsed
            : 0.0f;

        float snowDepth = rawSnow;
        float compressedIce = 0.0f;
        if (snowDepth > Config.SnowCompressionDepthThresholdMeters)
        {
            float excess = snowDepth - Config.SnowCompressionDepthThresholdMeters;
            float compacted = excess * (1.0f - MathF.Exp(-Config.SnowCompressionRatePerSec * elapsed * 0.35f));
            snowDepth -= compacted;
            compressedIce = compacted * Config.SnowToIceCompressionRatio;
        }

        bool analyticalAvalanche = packetAvalanche ||
            (slopeSin01 >= Config.AvalancheSlopeThresholdSin && snowDepth >= Config.AvalancheSnowShearThresholdMeters);
        Vector3 analyticalSlideDir = packetAvalanche
            ? packetSlideDir
            : NormalizeOrFallback(downhillDir, ComputePoleSafeTangent(surfaceNormal));
        float analyticalSpeed = Config.AvalancheBaseSlideSpeedMs * (0.65f + (0.70f * slopeSin01));
        Vector3 analyticalVel = analyticalAvalanche
            ? (packetAvalanche ? packetVel : analyticalSlideDir * analyticalSpeed)
            : Vector3.Zero;

        float riverCrust = 0.0f;
        bool riverFrozen = false;
        if (isRiverWaterway && shadow01 >= Config.RiverFreezeShadowThreshold01)
        {
            riverCrust = MathF.Min(
                Config.RiverMaxIceCrustMeters,
                Config.RiverFreezeRateMetersPerSec * shadow01 * elapsed);
            riverFrozen = riverCrust >= Config.RiverFrozenMinCrustMeters;
        }

        return new CryoColumnSample(
            worldPos,
            shadow01,
            rimMist01,
            godRay01,
            effectiveMist,
            rainRate,
            snowRate,
            snowDepth + packetSnowOverlay,
            compressedIce,
            slopeSin01,
            analyticalAvalanche,
            analyticalVel,
            analyticalSlideDir,
            isRiverWaterway,
            riverFrozen,
            riverCrust,
            phase);
    }

    private void RegisterShellColumnForDirection(
        in HollowSphereConfig hollowConfig,
        Vector3 radialDir,
        IVoxelVolume? world)
    {
        float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, radialDir);
        Vector3 surfacePos = hollowConfig.SphereCenter + (radialDir * localInnerR);
        ResolveHollowShellGeometry(
            in hollowConfig,
            surfacePos,
            world,
            out Vector3 surfaceNormal,
            out float slopeSin01,
            out Vector3 downhillDir,
            out bool isRiver);

        RegisterColumn(surfacePos, surfaceNormal, slopeSin01, downhillDir, isRiver);
    }

    private static void ResolveHollowShellGeometry(
        in HollowSphereConfig hollowConfig,
        Vector3 worldPos,
        IVoxelVolume? world,
        out Vector3 surfaceNormal,
        out float slopeSin01,
        out Vector3 downhillDir,
        out bool isRiverWaterway)
    {
        Vector3 rel = worldPos - hollowConfig.SphereCenter;
        float distSq = rel.LengthSquared();
        Vector3 radialOutDir = distSq > 1e-8f ? rel / MathF.Sqrt(distSq) : -Vector3.UnitY;
        Vector3 radialUp = -radialOutDir;

        surfaceNormal = HollowSphereGenerator.EvaluateSdfNormal(worldPos, in hollowConfig);
        if (!IsFinite(surfaceNormal) || surfaceNormal.LengthSquared() < 1e-6f)
        {
            surfaceNormal = radialUp;
        }
        else
        {
            surfaceNormal = Vector3.Normalize(surfaceNormal);
        }

        float cosSlope = Math.Clamp(Vector3.Dot(surfaceNormal, radialUp), -1.0f, 1.0f);
        float sinFromNormal = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (cosSlope * cosSlope)));

        HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in hollowConfig, radialOutDir);
        slopeSin01 = Math.Clamp(MathF.Max(sinFromNormal, micro.Slope01 * 0.85f), 0.0f, 1.0f);

        // Downhill direction along the terrain tangent is the projection of radial gravity (+radialOutDir) onto the surface plane.
        Vector3 gravityDir = radialOutDir;
        Vector3 downSlope = gravityDir - (surfaceNormal * Vector3.Dot(gravityDir, surfaceNormal));
        downhillDir = NormalizeOrFallback(downSlope, ComputePoleSafeTangent(radialUp));

        isRiverWaterway = micro.Moisture01 >= 0.76f && micro.Slope01 <= 0.22f;

        int wx = (int)MathF.Floor(worldPos.X);
        int wy = (int)MathF.Floor(worldPos.Y);
        int wz = (int)MathF.Floor(worldPos.Z);

        if (!isRiverWaterway && world != null)
        {
            if (world.GetVoxel(wx, wy, wz).IsFluid)
            {
                isRiverWaterway = true;
            }
            else
            {
                Vector3 innerProbe = worldPos + (radialOutDir * 1.0f);
                if (world.GetVoxel((int)MathF.Floor(innerProbe.X), (int)MathF.Floor(innerProbe.Y), (int)MathF.Floor(innerProbe.Z)).IsFluid)
                {
                    isRiverWaterway = true;
                }
            }
        }

        if (!isRiverWaterway)
        {
            if (HollowSphereGenerator.SampleHollowSphereVoxel(in hollowConfig, wx, wy, wz, out _, out _).IsFluid)
            {
                isRiverWaterway = true;
            }
            else
            {
                Vector3 innerProbe = worldPos + (radialOutDir * 1.0f);
                if (HollowSphereGenerator.SampleHollowSphereVoxel(
                    in hollowConfig,
                    (int)MathF.Floor(innerProbe.X),
                    (int)MathF.Floor(innerProbe.Y),
                    (int)MathF.Floor(innerProbe.Z),
                    out _,
                    out _).IsFluid)
                {
                    isRiverWaterway = true;
                }
            }
        }
    }

    private void SpawnAvalanchePacket(
        int sourceColumnIdx,
        Vector3 origin,
        Vector3 slideDir,
        float slideSpeed,
        float releasedMassMeters)
    {
        int slot = -1;
        for (int i = 0; i < MaxAvalanchePackets; i++)
        {
            if (Avalanches[i].Active == 0)
            {
                slot = i;
                break;
            }
        }

        if (slot < 0)
        {
            slot = NextAvalancheCursor % MaxAvalanchePackets;
            NextAvalancheCursor = (NextAvalancheCursor + 1) % MaxAvalanchePackets;
        }

        Avalanches[slot] = new CryoAvalanchePacket
        {
            Origin = origin,
            CurrentPosition = origin,
            SlideDirection = slideDir,
            SpeedMs = slideSpeed,
            RemainingMassMeters = releasedMassMeters,
            WidthMeters = MathF.Max(4.0f, Config.ShadowCellSizeMeters * 0.75f),
            AgeSeconds = 0.0f,
            MaxAgeSeconds = 6.5f,
            SourceColumnIndex = sourceColumnIdx,
            Active = 1
        };
        TotalAvalanchesTriggered++;
    }

    private void StepAvalanchePackets(in FloatingPlanetoidField planetoids)
    {
        int activeCount = 0;

        for (int p = 0; p < MaxAvalanchePackets; p++)
        {
            ref CryoAvalanchePacket pkt = ref Avalanches[p];
            if (pkt.Active == 0)
            {
                continue;
            }

            pkt.AgeSeconds += FixedDtSeconds;
            if (pkt.AgeSeconds >= pkt.MaxAgeSeconds || pkt.RemainingMassMeters <= 0.02f)
            {
                pkt.Active = 0;
                continue;
            }

            pkt.CurrentPosition += pkt.SlideDirection * (pkt.SpeedMs * FixedDtSeconds);

            // Deposit avalanche snow mass onto any downhill column encountered along the runout path.
            float hitRadiusSq = pkt.WidthMeters * pkt.WidthMeters;
            bool depositedOnGentleSlope = false;

            for (int c = 0; c < ActiveColumnCount; c++)
            {
                if (c == pkt.SourceColumnIndex)
                {
                    continue;
                }

                ref CryoColumnState col = ref Columns[c];
                if (col.Active == 0)
                {
                    continue;
                }

                if (Vector3.DistanceSquared(pkt.CurrentPosition, col.WorldPos) <= hitRadiusSq)
                {
                    col.AvalancheActive = 1;
                    col.SlideDirection = pkt.SlideDirection;
                    col.AvalancheVelocity = pkt.SlideDirection * pkt.SpeedMs;

                    if (col.SlopeSin01 < Config.AvalancheSlopeThresholdSin)
                    {
                        float deposit = MathF.Min(pkt.RemainingMassMeters, pkt.RemainingMassMeters * 0.45f + 0.08f);
                        col.SnowThicknessMeters += deposit;
                        pkt.RemainingMassMeters -= deposit;
                        depositedOnGentleSlope = true;
                    }
                    else
                    {
                        float partialDrop = MathF.Min(pkt.RemainingMassMeters, 0.04f);
                        col.SnowThicknessMeters += partialDrop;
                        pkt.RemainingMassMeters -= partialDrop;
                    }
                }
            }

            // Decelerate on runout or sunlit terrain.
            float shadow = planetoids.EvaluatePlanetoidSunShadow01(
                pkt.CurrentPosition,
                Config.SunCenter,
                Config.SunRadius,
                out _,
                out _);
            float friction = depositedOnGentleSlope ? 3.8f : (shadow < 0.25f ? 2.6f : 1.1f);
            pkt.SpeedMs = MathF.Max(0.0f, pkt.SpeedMs - (friction * FixedDtSeconds));

            if (pkt.SpeedMs <= 0.35f || pkt.RemainingMassMeters <= 0.02f)
            {
                pkt.Active = 0;
                continue;
            }

            activeCount++;
        }

        ActiveAvalancheCount = activeCount;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ComputePrecipitation(
        in PlanetoidCryoConfig cfg,
        float shadow01,
        float rimMist01,
        float baseMist,
        float baseRain,
        out float effectiveMist01,
        out float rainRate01,
        out float snowRate01,
        out CryoPrecipitationPhase phase)
    {
        effectiveMist01 = Math.Clamp(baseMist + (rimMist01 * 0.45f), 0.0f, 1.0f);

        float totalMoisture = Math.Clamp((effectiveMist01 * 0.72f) + (baseRain * 0.85f), 0.0f, 1.0f);
        if (totalMoisture <= 0.02f)
        {
            rainRate01 = 0.0f;
            snowRate01 = 0.0f;
            phase = CryoPrecipitationPhase.Clear;
            return;
        }

        float thresh = cfg.ShadowPrecipitationThreshold01;
        if (shadow01 <= thresh * 0.65f)
        {
            // Full sunlight: mist condenses into warm liquid rain, incoming rain remains rain.
            rainRate01 = Math.Clamp((effectiveMist01 * 0.65f) + baseRain, 0.0f, 1.0f);
            snowRate01 = 0.0f;
            phase = rainRate01 > 0.05f ? CryoPrecipitationPhase.Rain : CryoPrecipitationPhase.Mist;
        }
        else if (shadow01 >= thresh)
        {
            // Planetoid shade: both mist and incoming rain freeze/precipitate into snow.
            float shadeIntensity = Math.Clamp((shadow01 - thresh) / MathF.Max(0.05f, 1.0f - thresh), 0.25f, 1.0f);
            snowRate01 = Math.Clamp(((effectiveMist01 * 0.70f) + baseRain) * (0.55f + (0.45f * shadeIntensity)), 0.0f, 1.0f);
            rainRate01 = 0.0f;
            phase = CryoPrecipitationPhase.Snow;
        }
        else
        {
            // Penumbra twilight transition band: sleet mix of rain + snow.
            float t = (shadow01 - (thresh * 0.65f)) / MathF.Max(0.02f, thresh * 0.35f);
            float mix = Math.Clamp(t, 0.0f, 1.0f);
            float precip = Math.Clamp((effectiveMist01 * 0.65f) + baseRain, 0.0f, 1.0f);
            rainRate01 = precip * (1.0f - mix);
            snowRate01 = precip * mix;
            phase = CryoPrecipitationPhase.SleetMix;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AccumulateSummary(
        in CryoColumnSample sample,
        ref float sumShadow,
        ref float sumSnow,
        ref float maxSnow,
        ref float sumIce,
        ref int avalancheCount,
        ref int frozenRiverCount,
        ref int rainCount,
        ref int snowCount)
    {
        sumShadow += sample.Shadow01;
        sumSnow += sample.SnowThicknessMeters;
        if (sample.SnowThicknessMeters > maxSnow)
        {
            maxSnow = sample.SnowThicknessMeters;
        }
        sumIce += sample.CompressedIceMeters;
        if (sample.AvalancheActive) avalancheCount++;
        if (sample.IsRiverFrozen) frozenRiverCount++;
        if (sample.RainRate01 > 0.01f) rainCount++;
        if (sample.SnowRate01 > 0.01f) snowCount++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 ComputePoleSafeTangent(Vector3 normal)
    {
        float ax = MathF.Abs(normal.X);
        float ay = MathF.Abs(normal.Y);
        float az = MathF.Abs(normal.Z);
        Vector3 seed = (ax <= ay && ax <= az)
            ? Vector3.UnitX
            : (ay <= az ? Vector3.UnitY : Vector3.UnitZ);
        Vector3 proj = seed - (normal * Vector3.Dot(seed, normal));
        return NormalizeOrFallback(proj, Vector3.UnitZ);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 NormalizeOrFallback(Vector3 v, Vector3 fallback)
    {
        float lenSq = v.LengthSquared();
        return float.IsFinite(lenSq) && lenSq > 1e-8f
            ? v / MathF.Sqrt(lenSq)
            : fallback;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
