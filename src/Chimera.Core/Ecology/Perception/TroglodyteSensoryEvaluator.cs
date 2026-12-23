using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Perception;

/// <summary>
/// Dynamic environmental sensory evaluator for subterranean troglodyte wildlife.
/// Evaluates arboreal climbing structures, water bodies, banks, and environmental hazard gradients.
/// Pure stack execution with zero steady-state heap allocations.
/// </summary>
public static class TroglodyteSensoryEvaluator
{
    public const int DefaultStemScanRadius = 14;
    public const int DefaultWaterScanRadius = 12;
    public const float DefaultTroglodyteBodyHeight = 1.30f;

    /// <summary>
    /// Scans for the nearest Tower Cap woody stem (<see cref="MaterialId.WoodTowerCap"/>) within <paramref name="radius"/>.
    /// Returns true if a valid climbing stem was found.
    /// </summary>
    public static bool FindNearestTowerCapStem(
        in Vector3 pos,
        IVoxelVolume? world,
        int radius,
        out Vector3 trunkBase,
        out float canopyTopY)
    {
        trunkBase = Vector3.Zero;
        canopyTopY = 0f;

        if (world == null) return false;

        int originX = (int)MathF.Floor(pos.X);
        int originY = (int)MathF.Floor(pos.Y);
        int originZ = (int)MathF.Floor(pos.Z);

        float bestDistSq = float.MaxValue;
        bool found = false;

        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                float distSq = dx * dx + dz * dz;
                if (distSq >= bestDistSq) continue;

                int sampleX = originX + dx;
                int sampleZ = originZ + dz;

                // Check vertical column for WoodTowerCap
                for (int dy = -4; dy <= 6; dy++)
                {
                    int sampleY = originY + dy;
                    Voxel vox = world.GetVoxel(sampleX, sampleY, sampleZ);

                    if (vox.Material == MaterialId.WoodTowerCap)
                    {
                        // Found a trunk stem! Scan upward to measure canopy elevation
                        int topY = sampleY;
                        while (topY < sampleY + 12)
                        {
                            Voxel above = world.GetVoxel(sampleX, topY + 1, sampleZ);
                            if (above.Material == MaterialId.WoodTowerCap || above.Material == MaterialId.FloraSporeCap)
                            {
                                topY++;
                            }
                            else
                            {
                                break;
                            }
                        }

                        // Scan downward to find base on ground
                        int baseY = sampleY;
                        while (baseY > sampleY - 8)
                        {
                            Voxel below = world.GetVoxel(sampleX, baseY - 1, sampleZ);
                            if (below.Material == MaterialId.WoodTowerCap)
                            {
                                baseY--;
                            }
                            else
                            {
                                break;
                            }
                        }

                        bestDistSq = distSq;
                        trunkBase = new Vector3(sampleX + 0.5f, baseY, sampleZ + 0.5f);
                        canopyTopY = topY + 0.5f;
                        found = true;
                        break;
                    }
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Checks if a troglodyte at <paramref name="pos"/> is adjacent to a Tower Cap trunk.
    /// </summary>
    public static bool IsAdjacentToTowerCapStem(in Vector3 pos, IVoxelVolume? world, out Vector3 stemCenter)
    {
        stemCenter = Vector3.Zero;
        if (world == null) return false;

        int px = (int)MathF.Floor(pos.X);
        int py = (int)MathF.Floor(pos.Y);
        int pz = (int)MathF.Floor(pos.Z);

        for (int dy = 0; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    int sx = px + dx;
                    int sy = py + dy;
                    int sz = pz + dz;

                    Voxel vox = world.GetVoxel(sx, sy, sz);
                    if (vox.Material == MaterialId.WoodTowerCap)
                    {
                        stemCenter = new Vector3(sx + 0.5f, sy, sz + 0.5f);
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Checks if a troglodyte is at canopy height resting on/under a Spore Cap.
    /// </summary>
    public static bool IsInFloraSporeCapCanopy(in Vector3 pos, IVoxelVolume? world)
    {
        if (world == null) return false;

        int px = (int)MathF.Floor(pos.X);
        int py = (int)MathF.Floor(pos.Y);
        int pz = (int)MathF.Floor(pos.Z);

        // Check if troglodyte feet or legs are inside or directly resting on a Spore Cap / Fungus shelf
        for (int dy = -1; dy <= 0; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    Voxel vox = world.GetVoxel(px + dx, py + dy, pz + dz);
                    if (vox.Material == MaterialId.FloraSporeCap || vox.Material == MaterialId.FloraBioluminescentFungus)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Detects water submersion depth and surface elevation at a given position using default troglodyte body height.
    /// </summary>
    public static void SampleSubterraneanWater(
        in Vector3 pos,
        IVoxelVolume? world,
        float floodLevelY,
        out float submersionFraction,
        out float waterSurfaceY,
        out bool inWater)
    {
        SampleSubterraneanWater(
            in pos,
            world,
            floodLevelY,
            DefaultTroglodyteBodyHeight,
            out submersionFraction,
            out waterSurfaceY,
            out inWater);
    }

    /// <summary>
    /// Detects water submersion depth and surface elevation at a given position with explicit body height.
    /// </summary>
    public static void SampleSubterraneanWater(
        in Vector3 pos,
        IVoxelVolume? world,
        float floodLevelY,
        float bodyHeight,
        out float submersionFraction,
        out float waterSurfaceY,
        out bool inWater)
    {
        submersionFraction = 0f;
        waterSurfaceY = 0f;
        inWater = false;

        float safeHeight = MathF.Max(0.1f, bodyHeight);
        int px = (int)MathF.Floor(pos.X);
        int py = (int)MathF.Floor(pos.Y);
        int pz = (int)MathF.Floor(pos.Z);

        // Check if there is dynamic flood water
        if (floodLevelY > pos.Y)
        {
            waterSurfaceY = floodLevelY;
            float depth = floodLevelY - pos.Y;
            submersionFraction = Math.Clamp(depth / safeHeight, 0f, 1f);
            inWater = true;
            return;
        }

        if (world == null) return;

        // Check voxel grid for fluid water
        for (int dy = 2; dy >= -1; dy--)
        {
            Voxel vox = world.GetVoxel(px, py + dy, pz);
            if (vox.IsFluid && vox.Material == MaterialId.LiquidWater)
            {
                waterSurfaceY = py + dy + 1.0f;
                float depth = waterSurfaceY - pos.Y;
                if (depth > 0f)
                {
                    submersionFraction = Math.Clamp(depth / safeHeight, 0f, 1f);
                    inWater = true;
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Scans for the nearest solid dry ground bank adjacent to water to climb onto.
    /// </summary>
    public static bool FindNearestSolidBank(
        in Vector3 pos,
        IVoxelVolume? world,
        int radius,
        out Vector3 bankPos)
    {
        bankPos = Vector3.Zero;
        if (world == null) return false;

        int px = (int)MathF.Floor(pos.X);
        int py = (int)MathF.Floor(pos.Y);
        int pz = (int)MathF.Floor(pos.Z);

        float bestDistSq = float.MaxValue;
        bool found = false;

        for (int dx = -radius; dx <= radius; dx++)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                float distSq = dx * dx + dz * dz;
                if (distSq >= bestDistSq) continue;

                int sx = px + dx;
                int sz = pz + dz;

                for (int dy = -1; dy <= 2; dy++)
                {
                    int sy = py + dy;
                    Voxel solid = world.GetVoxel(sx, sy, sz);
                    Voxel airHead = world.GetVoxel(sx, sy + 1, sz);
                    Voxel airChest = world.GetVoxel(sx, sy + 2, sz);

                    if (solid.IsSolid && airHead.IsAir && airChest.IsAir)
                    {
                        bestDistSq = distSq;
                        bankPos = new Vector3(sx + 0.5f, sy + 1.0f, sz + 0.5f);
                        found = true;
                        break;
                    }
                }
            }
        }

        return found;
    }
}
