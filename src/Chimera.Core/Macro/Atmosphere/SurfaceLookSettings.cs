using System;
using System.Numerics;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Atmosphere;

/// <summary>
/// Art values of the surface look (P1-I pass 2): bare rock, exposed ore, near-field grass, the cloud horizon fade
/// and the water sky reflection. The terrain, cloud and water shaders get these values as uniforms.
/// Read once from a <see cref="ContinuousParameterBank"/> (sliders 680 - 699).
/// </summary>
public readonly struct SurfaceLookSettings
{
    /// <summary>Linear albedo of the weathered oxide and lichen patina on bare rock.</summary>
    public readonly Vector3 RockPatinaColor;

    /// <summary>Fraction of the rock albedo that the patina replaces [0..1]. The rest is the material colour.</summary>
    public readonly float RockPatinaCoverage;

    /// <summary>Multiplier of the bare rock albedo.</summary>
    public readonly float RockBrightness;

    /// <summary>Strength of the bedding (strata) bands in the rock colour and relief [0..1].</summary>
    public readonly float RockStrataContrast;

    /// <summary>Darkening in rock fractures [0..1].</summary>
    public readonly float RockCreviceShade;

    /// <summary>Strength of the rock micro-relief normal [0..1].</summary>
    public readonly float RockReliefStrength;

    /// <summary>Fraction of an exposed surface ore colour that weathers to the host rock patina [0..1].</summary>
    public readonly float OreSurfaceWeathering;

    /// <summary>Strength of the near-field grass blade and tuft detail.</summary>
    public readonly float GrassDetailStrength;

    /// <summary>Distance where the grass detail has faded out (m).</summary>
    public readonly float GrassDetailRangeM;

    /// <summary>Grass blade frequency (blades for each metre).</summary>
    public readonly float GrassBladeFrequency;

    /// <summary>Sine of the view elevation where the clouds are fully faded (horizon side).</summary>
    public readonly float CloudFadeLowSin;

    /// <summary>Sine of the view elevation where the clouds have full opacity.</summary>
    public readonly float CloudFadeHighSin;

    /// <summary>Multiplier of the Fresnel sky reflection on the water surface.</summary>
    public readonly float WaterSkyReflection;

    /// <summary>Strength of the tone variation of bare ground and rock across a slope [0..1].</summary>
    public readonly float SurfaceToneVariation;

    /// <summary>Darkening at the centre of a damp patch on bare ground and rock [0..1].</summary>
    public readonly float DampPatchShade;

    /// <summary>
    /// Part of the surface ambient light that comes from the sky radiance [0..1]. The rest is the pale sky irradiance
    /// colour (horizon sky and ground bounce), so faces in shadow are not lit only by the saturated zenith blue.
    /// </summary>
    public readonly float ShadeSkyLightShare;

    /// <summary>Largest share of the aerial haze colour in the far terrain colour [0..1].</summary>
    public readonly float AerialHazeMax;

    /// <summary>Growth of the aerial haze with distance beyond the clear radius (1/m).</summary>
    public readonly float AerialHazeDensity;

    public SurfaceLookSettings(
        Vector3 rockPatinaColor,
        float rockPatinaCoverage,
        float rockBrightness,
        float rockStrataContrast,
        float rockCreviceShade,
        float rockReliefStrength,
        float oreSurfaceWeathering,
        float grassDetailStrength,
        float grassDetailRangeM,
        float grassBladeFrequency,
        float cloudFadeLowDeg,
        float cloudFadeHighDeg,
        float waterSkyReflection,
        float surfaceToneVariation,
        float dampPatchShade,
        float shadeSkyLightShare,
        float aerialHazeMax,
        float aerialHazeDensity)
    {
        RockPatinaColor = rockPatinaColor;
        RockPatinaCoverage = rockPatinaCoverage;
        RockBrightness = rockBrightness;
        RockStrataContrast = rockStrataContrast;
        RockCreviceShade = rockCreviceShade;
        RockReliefStrength = rockReliefStrength;
        OreSurfaceWeathering = oreSurfaceWeathering;
        GrassDetailStrength = grassDetailStrength;
        GrassDetailRangeM = grassDetailRangeM;
        GrassBladeFrequency = grassBladeFrequency;
        float lowDeg = MathF.Min(cloudFadeLowDeg, cloudFadeHighDeg);
        float highDeg = MathF.Max(cloudFadeLowDeg, cloudFadeHighDeg);
        CloudFadeLowSin = MathF.Sin(lowDeg * (MathF.PI / 180f));
        // The shader needs a fade band of non-zero width (smoothstep with equal edges is undefined).
        CloudFadeHighSin = MathF.Max(MathF.Sin(highDeg * (MathF.PI / 180f)), CloudFadeLowSin + 0.001f);
        WaterSkyReflection = waterSkyReflection;
        SurfaceToneVariation = surfaceToneVariation;
        DampPatchShade = dampPatchShade;
        ShadeSkyLightShare = shadeSkyLightShare;
        AerialHazeMax = aerialHazeMax;
        AerialHazeDensity = aerialHazeDensity;
    }

    public static SurfaceLookSettings FromBank(ContinuousParameterBank bank) => new(
        new Vector3(
            bank.GetSliderValue(SliderId.TerrainRockPatinaRed),
            bank.GetSliderValue(SliderId.TerrainRockPatinaGreen),
            bank.GetSliderValue(SliderId.TerrainRockPatinaBlue)),
        bank.GetSliderValue(SliderId.TerrainRockPatinaCoverage),
        bank.GetSliderValue(SliderId.TerrainRockBrightness),
        bank.GetSliderValue(SliderId.TerrainRockStrataContrast),
        bank.GetSliderValue(SliderId.TerrainRockCreviceShade),
        bank.GetSliderValue(SliderId.TerrainRockReliefStrength),
        bank.GetSliderValue(SliderId.TerrainOreSurfaceWeathering),
        bank.GetSliderValue(SliderId.TerrainGrassDetailStrength),
        bank.GetSliderValue(SliderId.TerrainGrassDetailRange),
        bank.GetSliderValue(SliderId.TerrainGrassBladeFrequency),
        bank.GetSliderValue(SliderId.CloudHorizonFadeLowElevation),
        bank.GetSliderValue(SliderId.CloudHorizonFadeHighElevation),
        bank.GetSliderValue(SliderId.WaterSkyReflectionStrength),
        bank.GetSliderValue(SliderId.TerrainSurfaceToneVariation),
        bank.GetSliderValue(SliderId.TerrainDampPatchShade),
        bank.GetSliderValue(SliderId.SurfaceShadeSkyLightShare),
        bank.GetSliderValue(SliderId.TerrainAerialHazeMax),
        bank.GetSliderValue(SliderId.TerrainAerialHazeDensity));

    /// <summary>The settings from the registered slider defaults.</summary>
    public static SurfaceLookSettings Default { get; } = FromBank(new ContinuousParameterBank());
}
