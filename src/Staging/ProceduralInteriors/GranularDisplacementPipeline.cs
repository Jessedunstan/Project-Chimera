using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.ProceduralInteriors;

public sealed class GranularDisplacementPipeline
{
    public const float SiltCohesionKPa = 4.0f;
    public const float SandCohesionKPa = 1.0f;
    public const float ClayCohesionKPa = 15.0f;

    /// <summary>
    /// Computes the contact pressure under a footfall patch in kPa.
    /// P = F_n / A_contact = (massKg * (gravity + accelY)) / (pi * radius^2 * 1000)
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeContactPressureKPa(float actorMassKg, float verticalAccelMs2, float contactRadiusMeters)
    {
        if (contactRadiusMeters <= 0.01f || actorMassKg <= 0f)
            return 0f;

        float normalForceN = actorMassKg * MathF.Max(0f, 9.81f + verticalAccelMs2);
        float areaM2 = MathF.PI * contactRadiusMeters * contactRadiusMeters;
        return (normalForceN / areaM2) / 1000.0f; // Pa to kPa
    }

    /// <summary>
    /// Evaluates dynamic granular displacement on a discrete 2D heightfield (or surface layer).
    /// Enforces strict mass conservation: Total volume depressed == total volume raised on rims.
    /// Allocates ZERO heap memory.
    /// </summary>
    public static bool ApplyFootstepDisplacement(
        ref GranularFootprintRecord footprint,
        float[] heightmap,
        int gridWidth,
        int gridDepth,
        float voxelSizeMeters,
        float soilYieldStrengthKPa,
        float actorMassKg,
        float verticalAccelMs2)
    {
        if (heightmap == null || gridWidth <= 0 || gridDepth <= 0 || voxelSizeMeters <= 0f)
            return false;

        float pressureKPa = ComputeContactPressureKPa(actorMassKg, verticalAccelMs2, footprint.ContactRadius);
        if (pressureKPa <= soilYieldStrengthKPa)
        {
            footprint.DepressionDepth = 0f;
            footprint.RimHeight = 0f;
            footprint.DisplacedVoxelCount = 0;
            return false; // Soil does not yield
        }

        // Depth scales with pressure excess above yield
        float excessRatio = (pressureKPa - soilYieldStrengthKPa) / MathF.Max(1.0f, soilYieldStrengthKPa);
        float targetDepression = MathF.Min(0.25f, 0.04f * MathF.Sqrt(excessRatio)); // Clamped to 25cm
        footprint.DepressionDepth = targetDepression;

        int centerGridX = (int)MathF.Round(footprint.CenterX / voxelSizeMeters);
        int centerGridZ = (int)MathF.Round(footprint.CenterZ / voxelSizeMeters);

        int radiusCells = Math.Max(1, (int)MathF.Ceiling(footprint.ContactRadius / voxelSizeMeters));
        int rimThicknessCells = 1;
        int outerRadiusCells = radiusCells + rimThicknessCells;

        float totalDepressedVolumeM3 = 0f;
        int depressedCellCount = 0;

        // Pass 1: Apply depression inside contact patch
        for (int dz = -radiusCells; dz <= radiusCells; dz++)
        {
            int gz = centerGridZ + dz;
            if (gz < 0 || gz >= gridDepth) continue;

            for (int dx = -radiusCells; dx <= radiusCells; dx++)
            {
                int gx = centerGridX + dx;
                if (gx < 0 || gx >= gridWidth) continue;

                float distM = MathF.Sqrt((dx * dx + dz * dz)) * voxelSizeMeters;
                if (distM <= footprint.ContactRadius)
                {
                    // Parabolic footprint depression profile
                    float factor = 1.0f - (distM / footprint.ContactRadius);
                    float deltaH = targetDepression * factor;

                    int idx = gz * gridWidth + gx;
                    heightmap[idx] -= deltaH;

                    totalDepressedVolumeM3 += deltaH * (voxelSizeMeters * voxelSizeMeters);
                    depressedCellCount++;
                }
            }
        }

        if (depressedCellCount == 0 || totalDepressedVolumeM3 <= 0f)
        {
            footprint.DisplacedVoxelCount = 0;
            return false;
        }

        // Pass 2: Distribute displaced volume into annular rim (Mass Conservation)
        int rimCellCount = 0;
        for (int dz = -outerRadiusCells; dz <= outerRadiusCells; dz++)
        {
            int gz = centerGridZ + dz;
            if (gz < 0 || gz >= gridDepth) continue;

            for (int dx = -outerRadiusCells; dx <= outerRadiusCells; dx++)
            {
                int gx = centerGridX + dx;
                if (gx < 0 || gx >= gridWidth) continue;

                float distM = MathF.Sqrt((dx * dx + dz * dz)) * voxelSizeMeters;
                if (distM > footprint.ContactRadius && distM <= footprint.ContactRadius + (rimThicknessCells * voxelSizeMeters))
                {
                    rimCellCount++;
                }
            }
        }

        if (rimCellCount > 0)
        {
            float rimCellAreaM2 = voxelSizeMeters * voxelSizeMeters;
            float heightAdditionPerCell = totalDepressedVolumeM3 / (rimCellCount * rimCellAreaM2);
            footprint.RimHeight = heightAdditionPerCell;

            for (int dz = -outerRadiusCells; dz <= outerRadiusCells; dz++)
            {
                int gz = centerGridZ + dz;
                if (gz < 0 || gz >= gridDepth) continue;

                for (int dx = -outerRadiusCells; dx <= outerRadiusCells; dx++)
                {
                    int gx = centerGridX + dx;
                    if (gx < 0 || gx >= gridWidth) continue;

                    float distM = MathF.Sqrt((dx * dx + dz * dz)) * voxelSizeMeters;
                    if (distM > footprint.ContactRadius && distM <= footprint.ContactRadius + (rimThicknessCells * voxelSizeMeters))
                    {
                        int idx = gz * gridWidth + gx;
                        heightmap[idx] += heightAdditionPerCell;
                    }
                }
            }
        }

        footprint.DisplacedVoxelCount = (ushort)(depressedCellCount + rimCellCount);
        return true;
    }
}
