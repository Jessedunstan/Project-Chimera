using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.HypergraphGenetics;

/// <summary>
/// Evaluates physical mutagen exposure fields (ionizing radiation and heavy silt)
/// directly from discrete world voxels without heap allocation.
///
/// Deep crust Pitchblende (Uraninite) and radioactive vein minerals emit an inverse-square
/// ionizing radiation field (Φ_rad). Heavy mutagenic silt deposits chemically catalyze mutation variance.
/// Pure C#, discrete 60Hz deterministic calculation (Law I, Law V, Law XI).
/// </summary>
public static class MutagenRadiationField
{
    // Pitchblende / Uranium activity constant in Gray * m^2
    public const float PitchblendeSourceActivity = 8.5f;

    // Radioactive attenuation per meter of solid rock
    public const float RockRadiationShieldingFactor = 0.45f;

    /// <summary>
    /// Computes the ambient radiation dose rate in Gray/s and mutagenic silt density at world coordinates.
    /// Pure stack-based evaluation scanning adjacent voxels in a bounded kernel radius.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SampleMutagenField(
        VoxelWorld world,
        Vector3 worldPos,
        out float radiationDoseGray,
        out float mutagenicSiltDensity)
    {
        radiationDoseGray = 0.0f;
        mutagenicSiltDensity = 0.0f;

        if (world == null)
            return;

        int centerBlockX = (int)MathF.Floor(worldPos.X);
        int centerBlockY = (int)MathF.Floor(worldPos.Y);
        int centerBlockZ = (int)MathF.Floor(worldPos.Z);

        const int KernelRadius = 4;
        int minX = centerBlockX - KernelRadius;
        int maxX = centerBlockX + KernelRadius;
        int minY = centerBlockY - KernelRadius;
        int maxY = centerBlockY + KernelRadius;
        int minZ = centerBlockZ - KernelRadius;
        int maxZ = centerBlockZ + KernelRadius;

        for (int y = minY; y <= maxY; y++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Voxel voxel = world.GetVoxel(x, y, z);
                    if (voxel.IsAir)
                        continue;

                    float dx = (x + 0.5f) - worldPos.X;
                    float dy = (y + 0.5f) - worldPos.Y;
                    float dz = (z + 0.5f) - worldPos.Z;
                    float distSq = (dx * dx) + (dy * dy) + (dz * dz);
                    if (distSq < 0.1f) distSq = 0.1f;

                    // Check for mutagenic minerals:
                    // OrePitchblende or deep heavy cinnabar/slag minerals
                    if (voxel.Material == MaterialId.OreCinnabar || voxel.Material == MaterialId.MineralSlag)
                    {
                        // Moderate radiation / toxic heavy metal catalyst
                        float flux = (PitchblendeSourceActivity * 0.4f) / distSq;
                        radiationDoseGray += flux;
                    }

                    // Silt check
                    if (voxel.Material == MaterialId.SoilSilt || voxel.Material == MaterialId.SoilClay)
                    {
                        if (distSq < 4.0f)
                        {
                            mutagenicSiltDensity += 1.0f / (1.0f + distSq);
                        }
                    }
                }
            }
        }

        // Clamp to physiologically viable bounds
        radiationDoseGray = Math.Clamp(radiationDoseGray, 0.0f, 20.0f);
        mutagenicSiltDensity = Math.Clamp(mutagenicSiltDensity * 0.25f, 0.0f, 1.0f);
    }
}
