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
/// Phase 14.1: Pure C# Continuous Subterranean Atmosphere &amp; Bioluminescence Blender.
/// Evaluates smooth depth immersion and Gaussian biome-weighted lighting/fog/lantern parameters
/// with zero heap allocations.
/// </summary>
public static class CavernAtmosphereBlender
{
    private static readonly Vector3 SiltAmbientRgb    = new(0.16f, 0.14f, 0.12f);
    private static readonly Vector3 FungiAmbientRgb   = new(0.08f, 0.28f, 0.30f);
    private static readonly Vector3 GeodeAmbientRgb   = new(0.14f, 0.18f, 0.38f);
    private static readonly Vector3 MagmaAmbientRgb   = new(0.45f, 0.14f, 0.05f);

    private static readonly Vector3 SiltLanternRgb    = new(1.00f, 0.84f, 0.62f);
    private static readonly Vector3 FungiLanternRgb   = new(0.42f, 0.96f, 0.82f);
    private static readonly Vector3 GeodeLanternRgb   = new(0.66f, 0.80f, 1.00f);
    private static readonly Vector3 MagmaLanternRgb   = new(1.00f, 0.58f, 0.24f);

    /// <summary>
    /// Evaluates continuous subterranean lighting, fog, and hero lantern fill from continuous depth
    /// below the surface manifold and the Gaussian <see cref="CavernBiomeBlendSample"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CavernAtmosphereDescriptor Evaluate(
        float heroY,
        float continuousSurfaceY,
        in CavernBiomeBlendSample biomeSample)
    {
        float depthBelowSurface = MathF.Max(0.0f, continuousSurfaceY - heroY);
        float underground01 = SmoothStep(2.0f, 10.0f, depthBelowSurface);
        float sunVis01 = 1.0f - underground01;

        var w = biomeSample.Weights;

        Vector3 ambientRgb =
            SiltAmbientRgb * w.UpperSilt +
            FungiAmbientRgb * w.AbyssalFungi +
            GeodeAmbientRgb * w.CrystallineGeode +
            MagmaAmbientRgb * w.HydrothermalMagma;

        Vector3 fogRgb = ambientRgb * 0.72f;

        float ambientEnergy = 0.42f + (w.HydrothermalMagma * 0.28f) + (w.AbyssalFungi * 0.12f) + (w.CrystallineGeode * 0.10f);
        float fogDensity = 0.011f + (biomeSample.SporeDensity01 * 0.009f) + (biomeSample.HydrothermalSteamFlux * 0.006f);

        Vector3 lanternRgb =
            SiltLanternRgb * w.UpperSilt +
            FungiLanternRgb * w.AbyssalFungi +
            GeodeLanternRgb * w.CrystallineGeode +
            MagmaLanternRgb * w.HydrothermalMagma;

        float lanternEnergy = underground01 * (2.6f + w.CrystallineGeode * 0.5f + w.AbyssalFungi * 0.4f);
        float lanternRange = 14.0f + underground01 * (10.0f + w.CrystallineGeode * 4.0f);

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
