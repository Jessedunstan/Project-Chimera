using Chimera.Core.Macro.Atmosphere;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Writes the Core surface climate (<see cref="AlpineSurfaceClimate"/>) and the cloud deck state into a terrain
/// shader material. voxel_terrain.gdshader and horizon_terrain_skirt.gdshader use the same uniform names, so that
/// near terrain and far terrain show the same snow line, grass dryness and cloud shadows.
/// </summary>
public static class SurfaceClimateShaderUniforms
{
    public static void ApplyClimate(ShaderMaterial material, in AlpineClimateSettings settings)
    {
        material.SetShaderParameter("u_frost_freeze_index", AlpineSurfaceClimate.FreezeFrostIndex(in settings));
        material.SetShaderParameter("u_snow_hold_cos", settings.SnowHoldSlopeCos);
        material.SetShaderParameter("u_snow_shed_cos", settings.SnowShedSlopeCos);
    }

    /// <summary>Art values of bare rock, exposed ore and near-field grass (sliders 680 - 691, 695 - 696, 698 - 699) for the near and far terrain shaders.</summary>
    public static void ApplyTerrainLook(ShaderMaterial material, in SurfaceLookSettings look)
    {
        material.SetShaderParameter("u_rock_patina_color", new Vector3(look.RockPatinaColor.X, look.RockPatinaColor.Y, look.RockPatinaColor.Z));
        material.SetShaderParameter("u_rock_patina_coverage", look.RockPatinaCoverage);
        material.SetShaderParameter("u_rock_brightness", look.RockBrightness);
        material.SetShaderParameter("u_rock_strata_contrast", look.RockStrataContrast);
        material.SetShaderParameter("u_rock_crevice_shade", look.RockCreviceShade);
        material.SetShaderParameter("u_rock_relief_strength", look.RockReliefStrength);
        material.SetShaderParameter("u_ore_surface_weathering", look.OreSurfaceWeathering);
        material.SetShaderParameter("u_grass_detail_strength", look.GrassDetailStrength);
        material.SetShaderParameter("u_grass_detail_range", look.GrassDetailRangeM);
        material.SetShaderParameter("u_grass_blade_frequency", look.GrassBladeFrequency);
        material.SetShaderParameter("u_surface_tone_variation", look.SurfaceToneVariation);
        material.SetShaderParameter("u_damp_patch_shade", look.DampPatchShade);
        material.SetShaderParameter("u_haze_max", look.AerialHazeMax);
        material.SetShaderParameter("u_haze_density", look.AerialHazeDensity);
    }

    /// <summary>Fresnel sky reflection of voxel_fluid.gdshader: strength (slider 694) and the sky colours of the environment.</summary>
    public static void ApplyWaterLook(ShaderMaterial material, in SurfaceLookSettings look, Color skyTop, Color skyHorizon)
    {
        material.SetShaderParameter("u_sky_reflection_strength", look.WaterSkyReflection);
        material.SetShaderParameter("u_sky_top_color", skyTop);
        material.SetShaderParameter("u_sky_horizon_color", skyHorizon);
    }

    public static void ApplyAtmosphere(ShaderMaterial material, float steppeAridity01, Vector3 cloudWindOffset, float cloudCoverage, float cloudAltitude, float cloudThickness, Vector3 sunDirection)
    {
        material.SetShaderParameter("u_steppe_aridity", steppeAridity01);
        material.SetShaderParameter("u_cloud_wind_offset", cloudWindOffset);
        material.SetShaderParameter("u_cloud_coverage", cloudCoverage);
        material.SetShaderParameter("u_cloud_altitude", cloudAltitude);
        material.SetShaderParameter("u_cloud_thickness", cloudThickness);
        material.SetShaderParameter("u_sun_direction", sunDirection);
    }
}
