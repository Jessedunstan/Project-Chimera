using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// Pure C#, zero-allocation terrain grounding and footprint elevation utility for structures,
/// shelters, piers, and flora roots. Ensures discrete foundations never hover above sloped
/// terrain or the smooth Dual Contouring SDF surface (<see cref="SmoothVoxelSdfEvaluator"/>).
/// </summary>
public static class TerrainGroundingUtility
{
    private const float DiagonalUnit = 0.70710678f;

    /// <summary>
    /// Walks straight down from <paramref name="floorY"/> - 1 up to <paramref name="maxDepth"/> meters,
    /// filling air/fluid gaps with <paramref name="foundationMaterial"/> until seated in natural solid
    /// terrain at or below the smooth SDF isosurface (<see cref="SmoothVoxelSdfEvaluator.IsoLevel"/>).
    /// Never overwrites <see cref="MaterialId.RockSlade"/> or existing architectural blocks.
    /// Zero heap allocations.
    /// </summary>
    public static void GroundFoundationColumn(
        VoxelWorld world,
        int x,
        int floorY,
        int z,
        MaterialId foundationMaterial,
        bool isArchitectural = true,
        int maxDepth = 16,
        GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (maxDepth <= 0 || foundationMaterial == MaterialId.None)
        {
            return;
        }

        GeologicalStratigraphyGenerator? resolvedStratigraphy = stratigraphy ?? world.Stratigraphy;
        int minY = Math.Max(2, floorY - maxDepth);
        int anchorY = -1;

        // Pass 1: Locate a solid natural terrain anchor at or below the smooth SDF isosurface.
        for (int py = floorY - 1; py >= minY; py--)
        {
            Voxel below = world.GetVoxel(x, py, z);
            if (below.Material == MaterialId.RockSlade)
            {
                anchorY = py;
                break;
            }

            if (below.IsSolid && !below.IsArchitectural)
            {
                float density = SmoothVoxelSdfEvaluator.SampleDensity(
                    world,
                    resolvedStratigraphy,
                    x + 0.5f,
                    py + 0.5f,
                    z + 0.5f);

                if (density >= SmoothVoxelSdfEvaluator.IsoLevel)
                {
                    anchorY = py;
                    break;
                }
            }
        }

        // No solid anchor within maxDepth (e.g., sky void, deep chasm, or empty test world): avoid dangling stalactites.
        if (anchorY < 0)
        {
            return;
        }

        // Pass 2: Seat the column from floorY - 1 down to anchorY + 1 without overwriting solids, architecture, or slade.
        Voxel fillVoxel = isArchitectural
            ? Voxel.CreateArchitectural(foundationMaterial)
            : Voxel.CreateSolid(foundationMaterial);

        for (int py = floorY - 1; py >= anchorY + 1; py--)
        {
            Voxel existing = world.GetVoxel(x, py, z);
            if (!existing.IsSolid && !existing.IsArchitectural && existing.Material != MaterialId.RockSlade)
            {
                world.SetVoxel(x, py, z, in fillVoxel);
            }
        }
    }

    /// <summary>
    /// Samples the minimum continuous surface elevation across a 9-point footprint
    /// (center + 8 cardinal/diagonal perimeter points at <paramref name="radius"/>).
    /// Zero heap allocations.
    /// </summary>
    public static float SampleMinFootprintElevation(
        GeologicalStratigraphyGenerator stratigraphy,
        float centerX,
        float centerZ,
        float radius)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);

        float minElev = stratigraphy.GetContinuousSurfaceElevation(centerX, centerZ);
        if (radius <= 0.0f)
        {
            return minElev;
        }

        float diag = radius * DiagonalUnit;
        minElev = MathF.Min(minElev, stratigraphy.GetContinuousSurfaceElevation(centerX, centerZ - radius));
        minElev = MathF.Min(minElev, stratigraphy.GetContinuousSurfaceElevation(centerX, centerZ + radius));
        minElev = MathF.Min(minElev, stratigraphy.GetContinuousSurfaceElevation(centerX - radius, centerZ));
        minElev = MathF.Min(minElev, stratigraphy.GetContinuousSurfaceElevation(centerX + radius, centerZ));
        minElev = MathF.Min(minElev, stratigraphy.GetContinuousSurfaceElevation(centerX + diag, centerZ - diag));
        minElev = MathF.Min(minElev, stratigraphy.GetContinuousSurfaceElevation(centerX - diag, centerZ - diag));
        minElev = MathF.Min(minElev, stratigraphy.GetContinuousSurfaceElevation(centerX + diag, centerZ + diag));
        minElev = MathF.Min(minElev, stratigraphy.GetContinuousSurfaceElevation(centerX - diag, centerZ + diag));
        return minElev;
    }
}
