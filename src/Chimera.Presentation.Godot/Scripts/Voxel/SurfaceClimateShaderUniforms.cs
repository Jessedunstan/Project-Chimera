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
