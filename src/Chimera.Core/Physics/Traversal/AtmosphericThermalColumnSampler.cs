using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics.Traversal;

/// <summary>
/// Lazy per-glider vertical thermal column &amp; atmospheric wind sampler (Pillar 7A.R2).
/// Samples a narrow column below the glider for heat sources (magma/lava/fire/hearth)
/// and combines with <see cref="EnvironmentalRenderState.WindVelocity"/> in &lt;0.05ms with 0-byte GC.
/// </summary>
public static class AtmosphericThermalColumnSampler
{
    public const int DefaultMaxScanDepthM = 28;

    public static Vector3 SampleWindAndThermalVelocity(
        VoxelWorld? world,
        in EnvironmentalRenderState environment,
        Vector3 gliderPosition,
        int maxScanDepthM = DefaultMaxScanDepthM)
    {
        float updraftY = environment.ThermalUpdraftVelocityY;
        if (world == null)
        {
            return new Vector3(environment.WindVelocityX, updraftY, environment.WindVelocityZ);
        }

        int gx = (int)MathF.Floor(gliderPosition.X);
        int gy = (int)MathF.Floor(gliderPosition.Y);
        int gz = (int)MathF.Floor(gliderPosition.Z);
        int minY = Math.Max(1, gy - Math.Clamp(maxScanDepthM, 4, 48));

        float thermalHeatScore = 0.0f;
        for (int y = gy; y >= minY; y--)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Voxel v = world.GetVoxel(gx + dx, y, gz + dz);
                    if (v.Material == MaterialId.LiquidMagma || v.TemperatureK >= 600)
                    {
                        float distM = MathF.Max(1.0f, gy - y);
                        float heatFactor = v.Material == MaterialId.LiquidMagma ? 1.25f : Math.Clamp((v.TemperatureK - 500) / 800.0f, 0.25f, 1.0f);
                        thermalHeatScore += heatFactor * (1.0f - (distM / (maxScanDepthM + 2.0f)));
                    }
                }
            }

            if (thermalHeatScore >= 3.0f)
            {
                break;
            }
        }

        float buoyancyUpdraft = Math.Clamp(thermalHeatScore * 2.6f, 0.0f, 11.5f);
        return new Vector3(environment.WindVelocityX, updraftY + buoyancyUpdraft, environment.WindVelocityZ);
    }
}
