using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

public enum ElementalInjectionKind : byte
{
    Fire = 0,
    Cryo = 1,
    Lightning = 2,
    Earth = 3,
}

/// <summary>
/// Lattice Elemental Injection coupler (Pillar 7A.R3):
/// Injects thermal and phase-change deltas into <see cref="VoxelWorld"/> upon projectile/strike impact
/// (e.g., cryo-bolts freezing water cells into walkable ice bridges; fire-bolts melting ice).
/// Zero steady-state GC allocations.
/// </summary>
public static class BallisticElementalCoupler
{
    public static int InjectElementalImpact(
        VoxelWorld world,
        int centerX,
        int centerY,
        int centerZ,
        ElementalInjectionKind element,
        int radiusVoxels = 1,
        ushort thermalDeltaK = 120)
    {
        ArgumentNullException.ThrowIfNull(world);

        int r = Math.Clamp(radiusVoxels, 0, 4);
        int mutatedCount = 0;

        for (int dz = -r; dz <= r; dz++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if ((dx * dx + dy * dy + dz * dz) > (r * r + 1))
                    {
                        continue;
                    }

                    int x = centerX + dx;
                    int y = centerY + dy;
                    int z = centerZ + dz;
                    Voxel v = world.GetVoxel(x, y, z);
                    if (v.IsAir)
                    {
                        continue;
                    }

                    if (element == ElementalInjectionKind.Cryo)
                    {
                        if (v.Material == MaterialId.LiquidWater || v.IsFluid)
                        {
                            world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SolidIce, temperatureK: 263));
                            mutatedCount++;
                        }
                        else
                        {
                            ushort cooled = (ushort)Math.Max(150, v.TemperatureK - thermalDeltaK);
                            world.SetVoxel(x, y, z, new Voxel(v.Material, cooled, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders));
                            mutatedCount++;
                        }
                    }
                    else if (element == ElementalInjectionKind.Fire)
                    {
                        if (v.Material == MaterialId.SolidIce)
                        {
                            world.SetVoxel(x, y, z, Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255, temperatureK: 295));
                            mutatedCount++;
                        }
                        else
                        {
                            ushort heated = (ushort)Math.Min(4000, v.TemperatureK + thermalDeltaK);
                            world.SetVoxel(x, y, z, new Voxel(v.Material, heated, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders));
                            mutatedCount++;
                        }
                    }
                    else if (element == ElementalInjectionKind.Lightning && v.Material == MaterialId.LiquidWater)
                    {
                        ushort shockedTemp = (ushort)Math.Min(373, v.TemperatureK + 35);
                        world.SetVoxel(x, y, z, new Voxel(v.Material, shockedTemp, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders));
                        mutatedCount++;
                    }
                }
            }
        }

        return mutatedCount;
    }
}
