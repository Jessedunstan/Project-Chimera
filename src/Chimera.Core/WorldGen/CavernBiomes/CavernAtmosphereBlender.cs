using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.WorldGen.CavernBiomes;

/// <summary>
/// Unmanaged 64-byte continuous subterranean atmosphere and lighting descriptor.
/// Eliminates harsh binary surface/underground light snaps via C1 smoothstep depth blending
/// across all 4 Gaussian cavern biomes (0-byte steady-state GC, Law I &amp; Law V).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CavernAtmosphereDescriptor
{
    public readonly float UndergroundFactor01;   // 0 = full surface sky, 1 = deep cavern interior
    public readonly float SunVisibility01;       // 1 - UndergroundFactor01
    public readonly Vector3 AmbientRgb;          // Continuous biome-blended ambient light color
    public readonly float AmbientEnergy;         // Continuous ambient light energy
    public readonly Vector3 FogRgb;              // Continuous biome-blended cavern fog color
    public readonly float FogDensity;            // Continuous spore/steam-weighted fog density
    public readonly Vector3 LanternRgb;          // Hero subterranean lantern / bioluminescent fill tint
    public readonly float LanternEnergy;         // Scales smoothly with UndergroundFactor01 (0 on surface)
    public readonly float LanternRangeMeters;    // Continuous illumination radius underground

    public bool IsSubterraneanDominant => UndergroundFactor01 >= 0.5f;

    public CavernAtmosphereDescriptor(
        float undergroundFactor01,
        float sunVisibility01,
        in Vector3 ambientRgb,
        float ambientEnergy,
        in Vector3 fogRgb,
        float fogDensity,
        in Vector3 lanternRgb,
        float lanternEnergy,
        float lanternRangeMeters)
    {
        UndergroundFactor01 = undergroundFactor01;
        SunVisibility01 = sunVisibility01;
        AmbientRgb = ambientRgb;
        AmbientEnergy = ambientEnergy;
        FogRgb = fogRgb;
        FogDensity = fogDensity;
        LanternRgb = lanternRgb;
        LanternEnergy = lanternEnergy;
        LanternRangeMeters = lanternRangeMeters;
    }
}

/// <summary>
/// Unmanaged 24-byte continuous celestial ephemeris state for deterministic 60Hz day/night cycles (0B GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CelestialDayNightState
{
    public readonly float Daylight01;         // [0, 1]: 0 = midnight, 1 = high solar noon
    public readonly float SunElevationRad;    // Solar altitude angle in radians (negative below horizon)
    public readonly float SunAzimuthRad;      // Solar azimuth angle in radians [0, 2*PI)
    public readonly float NocturnalFactor01;  // 1 - Daylight01
    public readonly float TwilightWarmth01;   // Smooth horizon-crossing dawn/dusk warmth bell [0, 1]
    public readonly float TimeOfDay01;        // Normalized cycle progress [0, 1)

    public CelestialDayNightState(
        float daylight01,
        float sunElevationRad,
        float sunAzimuthRad,
        float nocturnalFactor01,
        float twilightWarmth01,
        float timeOfDay01)
    {
        Daylight01 = daylight01;
        SunElevationRad = sunElevationRad;
        SunAzimuthRad = sunAzimuthRad;
        NocturnalFactor01 = nocturnalFactor01;
        TwilightWarmth01 = twilightWarmth01;
        TimeOfDay01 = timeOfDay01;
    }
}

/// <summary>
/// Phase 14.1: Pure C# Continuous Subterranean Atmosphere &amp; Bioluminescence Blender.
/// Evaluates smooth depth immersion and Gaussian biome-weighted lighting/fog/lantern parameters
/// with zero heap allocations.
/// </summary>
public static class CavernAtmosphereBlender
{
    public const ulong DefaultDayLengthTicks = 72000UL; // 20 real-time minutes at 60Hz

    private static readonly Vector3 SiltAmbientRgb    = new(0.16f, 0.14f, 0.12f);
    private static readonly Vector3 FungiAmbientRgb   = new(0.08f, 0.28f, 0.30f);
    private static readonly Vector3 GeodeAmbientRgb   = new(0.14f, 0.18f, 0.38f);
    private static readonly Vector3 MagmaAmbientRgb   = new(0.45f, 0.14f, 0.05f);

    private static readonly Vector3 SiltLanternRgb    = new(1.00f, 0.84f, 0.62f);
    private static readonly Vector3 FungiLanternRgb   = new(0.42f, 0.96f, 0.82f);
    private static readonly Vector3 GeodeLanternRgb   = new(0.66f, 0.80f, 1.00f);
    private static readonly Vector3 MagmaLanternRgb   = new(1.00f, 0.58f, 0.24f);

    /// <summary>
    /// Evaluates deterministic continuous celestial ephemeris from 60Hz <paramref name="microTickIndex"/>
    /// over a configurable <paramref name="dayLengthTicks"/> cycle using continuous trigonometry (0B GC).
    /// Cycle phase 0.0 starts at solar noon (<see cref="CelestialDayNightState.Daylight01"/> = 1.0).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CelestialDayNightState EvaluateDayNight(
        ulong microTickIndex,
        ulong dayLengthTicks = DefaultDayLengthTicks)
    {
        ulong cycleTicks = dayLengthTicks == 0UL ? DefaultDayLengthTicks : dayLengthTicks;
        float timeOfDay01 = (float)(microTickIndex % cycleTicks) / (float)cycleTicks;
        float solarAngleRad = timeOfDay01 * MathF.Tau;
        float solarHeightSin = MathF.Cos(solarAngleRad);

        float sunElevationRad = MathF.Asin(Math.Clamp(solarHeightSin * 0.90f, -1.0f, 1.0f));
        float sunAzimuthRad = (solarAngleRad + (MathF.PI * 0.5f)) % MathF.Tau;
        float daylight01 = SmoothStep(-0.18f, 0.28f, solarHeightSin);
        float nocturnalFactor01 = 1.0f - daylight01;

        float twilightDelta = solarHeightSin - 0.04f;
        float twilightWarmth01 = MathF.Exp(-(twilightDelta * twilightDelta) / (2.0f * 0.16f * 0.16f))
            * SmoothStep(-0.35f, -0.05f, solarHeightSin);

        return new CelestialDayNightState(
            daylight01,
            sunElevationRad,
            sunAzimuthRad,
            nocturnalFactor01,
            twilightWarmth01,
            timeOfDay01);
    }

    /// <summary>
    /// Evaluates continuous subterranean lighting, fog, and hero lantern fill from continuous depth
    /// below the surface manifold and the Gaussian <see cref="CavernBiomeBlendSample"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CavernAtmosphereDescriptor Evaluate(
        float heroY,
        float continuousSurfaceY,
        in CavernBiomeBlendSample biomeSample)
        => Evaluate(heroY, continuousSurfaceY, in biomeSample, daylight01: 1.0f);

    /// <summary>
    /// Evaluates continuous subterranean and diurnal lighting, fog, and hero lantern fill from continuous depth,
    /// Gaussian <see cref="CavernBiomeBlendSample"/>, and 60Hz celestial <paramref name="microTickIndex"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CavernAtmosphereDescriptor Evaluate(
        float heroY,
        float continuousSurfaceY,
        in CavernBiomeBlendSample biomeSample,
        ulong microTickIndex,
        ulong dayLengthTicks = DefaultDayLengthTicks)
        => Evaluate(heroY, continuousSurfaceY, in biomeSample, EvaluateDayNight(microTickIndex, dayLengthTicks).Daylight01);

    /// <summary>
    /// Evaluates continuous subterranean and diurnal lighting, fog, and hero lantern fill from continuous depth,
    /// Gaussian <see cref="CavernBiomeBlendSample"/>, and surface <paramref name="daylight01"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CavernAtmosphereDescriptor Evaluate(
        float heroY,
        float continuousSurfaceY,
        in CavernBiomeBlendSample biomeSample,
        float daylight01)
    {
        float clampedDaylight = Math.Clamp(daylight01, 0.0f, 1.0f);
        float depthBelowSurface = MathF.Max(0.0f, continuousSurfaceY - heroY);
        float underground01 = SmoothStep(2.0f, 10.0f, depthBelowSurface);
        float sunVis01 = (1.0f - underground01) * clampedDaylight;

        var w = biomeSample.Weights;

        Vector3 ambientRgb =
            SiltAmbientRgb * w.UpperSilt +
            FungiAmbientRgb * w.AbyssalFungi +
            GeodeAmbientRgb * w.CrystallineGeode +
            MagmaAmbientRgb * w.HydrothermalMagma;

        Vector3 fogRgb = ambientRgb * 0.72f;

        float surfaceDiurnalScale = underground01 + ((1.0f - underground01) * (0.20f + (0.80f * clampedDaylight)));
        float ambientEnergy = (0.42f + (w.HydrothermalMagma * 0.28f) + (w.AbyssalFungi * 0.12f) + (w.CrystallineGeode * 0.10f))
            * surfaceDiurnalScale;
        float fogDensity = 0.011f + (biomeSample.SporeDensity01 * 0.009f) + (biomeSample.HydrothermalSteamFlux * 0.006f);

        Vector3 lanternRgb =
            SiltLanternRgb * w.UpperSilt +
            FungiLanternRgb * w.AbyssalFungi +
            GeodeLanternRgb * w.CrystallineGeode +
            MagmaLanternRgb * w.HydrothermalMagma;

        float surfaceNightFill01 = (1.0f - underground01) * (1.0f - clampedDaylight) * 0.65f;
        float lanternActivation01 = MathF.Max(underground01, surfaceNightFill01);
        float lanternEnergy = lanternActivation01 * (2.6f + w.CrystallineGeode * 0.5f + w.AbyssalFungi * 0.4f);
        float lanternRange = 14.0f + lanternActivation01 * (10.0f + w.CrystallineGeode * 4.0f);

        return new CavernAtmosphereDescriptor(
            underground01,
            sunVis01,
            in ambientRgb,
            ambientEnergy,
            in fogRgb,
            fogDensity,
            in lanternRgb,
            lanternEnergy,
            lanternRange);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / MathF.Max(1e-5f, edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - 2.0f * t);
    }
}
