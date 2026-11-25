using System;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// Constructs physical, fully simulated voxel architectural structures directly in <see cref="IVoxelVolume"/>.
/// Guarantees that every building is composed of real discrete voxel blocks with physical materials
/// (e.g., granite, limestone, oak wood), eliminating floating cosmetic Godot mesh mockups.
/// </summary>
public static class VoxelShelterBuilder
{
    public const int ShelterWidth = 5;
    public const int ShelterLength = 5;
    public const int ShelterHeight = 4;

    /// <summary>
    /// Builds an authentic 5x5 shelter bunker directly in the voxel world.
    /// Features:
    /// - Solid limestone foundation floor
    /// - 3-block-high granite perimeter walls with a 2-block-high open entrance doorway
    /// - Wooden beam roof slab (Oak)
    /// - 3x3x3 hollow interior offering rain and hazard shelter
    /// </summary>
    public static void ConstructShelter(VoxelWorld world, int originX, int originY, int originZ)
    {
        ArgumentNullException.ThrowIfNull(world);

        // 1. Foundation Floor (5x5 Limestone)
        for (int dz = 0; dz < ShelterLength; dz++)
        {
            for (int dx = 0; dx < ShelterWidth; dx++)
            {
                world.SetVoxel(originX + dx, originY, originZ + dz, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        // 2. Perimeter Granite Walls (Height 1 to 3 above floor)
        for (int dy = 1; dy <= 3; dy++)
        {
            for (int dz = 0; dz < ShelterLength; dz++)
            {
                for (int dx = 0; dx < ShelterWidth; dx++)
                {
                    bool isPerimeter = dx == 0 || dx == ShelterWidth - 1 || dz == 0 || dz == ShelterLength - 1;
                    if (!isPerimeter)
                    {
                        // Interior space is hollow Air
                        world.SetVoxel(originX + dx, originY + dy, originZ + dz, Voxel.Air);
                        continue;
                    }

                    // Entrance doorway: center of south face (dx == 2, dz == ShelterLength - 1) for dy == 1 and 2
                    bool isDoorway = dx == 2 && dz == ShelterLength - 1 && dy <= 2;
                    if (isDoorway)
                    {
                        world.SetVoxel(originX + dx, originY + dy, originZ + dz, Voxel.Air);
                    }
                    else
                    {
                        world.SetVoxel(originX + dx, originY + dy, originZ + dz, Voxel.CreateSolid(MaterialId.RockGranite));
                    }
                }
            }
        }

        // 3. Wooden Roof (5x5 Oak Wood beams at dy == 4)
        for (int dz = 0; dz < ShelterLength; dz++)
        {
            for (int dx = 0; dx < ShelterWidth; dx++)
            {
                world.SetVoxel(originX + dx, originY + 4, originZ + dz, Voxel.CreateSolid(MaterialId.WoodOak));
            }
        }

        // 4. Physical In-World Crafting Stations & Storage Containers (Law IV, VIII, IX & Tactile Parity)
        // Northwest corner: Iron Anvil for tool reforging and blade metallurgy
        world.SetVoxel(originX + 1, originY + 1, originZ + 1, Voxel.CreateSolid(MaterialId.MetalIron));
        // Northeast corner: Sandstone Grindstone for edge honing and sharpening
        world.SetVoxel(originX + 3, originY + 1, originZ + 1, Voxel.CreateSolid(MaterialId.RockSandstone));
        // Southwest corner: Physical Bronze Runic Alembic Workstation (Priority H)
        world.SetVoxel(originX + 1, originY + 1, originZ + 3, Voxel.CreateSolid(MaterialId.MetalBronze));
        // Southeast corner: Basalt Forge Hearth with glowing coals for metal heating
        world.SetVoxel(originX + 3, originY + 1, originZ + 3, Voxel.CreateSolid(MaterialId.RockBasalt));
        // East wall center: Heavy Bronze Quench Trough for martensitic water hardening
        world.SetVoxel(originX + 3, originY + 1, originZ + 2, Voxel.CreateSolid(MaterialId.MetalBronze));
        // West wall center: Sand Ingot Casting Mold Bed for liquid metal tapping
        world.SetVoxel(originX + 1, originY + 1, originZ + 2, Voxel.CreateSolid(MaterialId.SoilSand));
        // North wall center: Obsidian Blast Furnace Crucible stack and high-temperature smelting chimney
        world.SetVoxel(originX + 2, originY + 1, originZ + 0, Voxel.CreateSolid(MaterialId.RockObsidian));
        world.SetVoxel(originX + 2, originY + 2, originZ + 0, Voxel.CreateSolid(MaterialId.RockObsidian));

        // 5. Subterranean Brewery & Flora Wing (Attached West Wing, Law IV, VIII, IX, X & XI)
        // Floor at originY (Limestone with arable mud silt beds)
        for (int dz = 0; dz < ShelterLength; dz++)
        {
            for (int dx = -4; dx < 0; dx++)
            {
                bool isSiltBed = (dx == -2 || dx == -1) && (dz == 2 || dz == 3);
                var floorVoxel = isSiltBed
                    ? Voxel.CreateSolid(MaterialId.SoilSilt, 293).WithMudSilt(MudSiltDepth.ArableSporeSoil)
                    : Voxel.CreateSolid(MaterialId.RockLimestone);
                world.SetVoxel(originX + dx, originY, originZ + dz, floorVoxel);
            }
        }

        // Walls at originY + 1 to originY + 3
        for (int dy = 1; dy <= 3; dy++)
        {
            for (int dz = 0; dz < ShelterLength; dz++)
            {
                for (int dx = -4; dx < 0; dx++)
                {
                    bool isPerimeter = dx == -4 || dz == 0 || dz == ShelterLength - 1;
                    if (!isPerimeter)
                    {
                        world.SetVoxel(originX + dx, originY + dy, originZ + dz, Voxel.Air);
                        continue;
                    }

                    // South exterior doorway into Brewery Wing
                    bool isDoorway = dx == -2 && dz == ShelterLength - 1 && dy <= 2;
                    if (isDoorway)
                    {
                        world.SetVoxel(originX + dx, originY + dy, originZ + dz, Voxel.Air);
                    }
                    else
                    {
                        world.SetVoxel(originX + dx, originY + dy, originZ + dz, Voxel.CreateSolid(MaterialId.RockGranite));
                    }
                }
            }
        }

        // Roof at originY + 4 (Oak Wood beams)
        for (int dz = 0; dz < ShelterLength; dz++)
        {
            for (int dx = -4; dx < 0; dx++)
            {
                world.SetVoxel(originX + dx, originY + 4, originZ + dz, Voxel.CreateSolid(MaterialId.WoodOak));
            }
        }

        // Physical Runic Alembic Station Blocks
        // Copper Alembic Boiler Retort
        world.SetVoxel(originX - 3, originY + 1, originZ + 1, Voxel.CreateSolid(MaterialId.MetalCopper));
        // Granite Condenser Coil & Chilling Basin
        world.SetVoxel(originX - 2, originY + 1, originZ + 1, Voxel.CreateSolid(MaterialId.RockGranite));
        // Oak Fermentation Aging Cask
        world.SetVoxel(originX - 1, originY + 1, originZ + 1, Voxel.CreateSolid(MaterialId.WoodOak));
        // Obsidian Runic Heat Hearth
        world.SetVoxel(originX - 3, originY + 1, originZ + 2, Voxel.CreateSolid(MaterialId.RockObsidian));

        // Subterranean Flora Agricultural Beds (Plump Helmets & Cave Wheat)
        world.SetVoxel(originX - 2, originY + 1, originZ + 2, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 70));
        world.SetVoxel(originX - 1, originY + 1, originZ + 2, Voxel.CreateSolid(MaterialId.FloraCaveWheat, 293, bioluminescence: 25));
        world.SetVoxel(originX - 2, originY + 1, originZ + 3, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 70));
        world.SetVoxel(originX - 1, originY + 1, originZ + 3, Voxel.CreateSolid(MaterialId.FloraCaveWheat, 293, bioluminescence: 25));

        // 6. Physical Surface Dwarven Trade Depot Station (East Platform, Law IV, VIII, IX & Tactile Parity)
        // Timber/limestone foundation platform at originX + 5 to originX + 8, originZ + 0 to originZ + 4
        for (int dz = 0; dz < ShelterLength; dz++)
        {
            for (int dx = 5; dx <= 8; dx++)
            {
                world.SetVoxel(originX + dx, originY, originZ + dz, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        // Trade Counter Table at (originX + 6, originY + 1, originZ + 2) (Oak Wood)
        world.SetVoxel(originX + 6, originY + 1, originZ + 2, Voxel.CreateSolid(MaterialId.WoodOak));
        // Bronze Appraisal Scales & Balances at (originX + 6, originY + 1, originZ + 1)
        world.SetVoxel(originX + 6, originY + 1, originZ + 1, Voxel.CreateSolid(MaterialId.MetalBronze));
        // Cargo Trade Crates for Depot Goods Storage at (originX + 7, originY + 1, originZ + 1) and (originX + 7, originY + 1, originZ + 3)
        world.SetVoxel(originX + 7, originY + 1, originZ + 1, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(originX + 7, originY + 1, originZ + 3, Voxel.CreateSolid(MaterialId.WoodOak));
        // Merchant Signal Bell Post at (originX + 6, originY + 2, originZ + 3)
        world.SetVoxel(originX + 6, originY + 1, originZ + 3, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(originX + 6, originY + 2, originZ + 3, Voxel.CreateSolid(MaterialId.MetalBronze));

        // 7. Physical Subterranean Aquifer Sluice Gate & Inverted Siphon Spillway (West Drainage Flume, Law IV, VIII, IX & XI)
        // Granite Sump Basin & Trench at (originX - 4, originY, originZ + 3..5)
        world.SetVoxel(originX - 4, originY, originZ + 3, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(originX - 4, originY, originZ + 4, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(originX - 4, originY, originZ + 5, Voxel.CreateSolid(MaterialId.RockGranite));

        // Bronze Sluice Gate Frame & Blade at (originX - 4, originY + 1, originZ + 4)
        world.SetVoxel(originX - 4, originY + 1, originZ + 4, Voxel.CreateSolid(MaterialId.MetalBronze));
        // Sluice Gate Crank Lever at (originX - 4, originY + 2, originZ + 3)
        world.SetVoxel(originX - 4, originY + 1, originZ + 3, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(originX - 4, originY + 2, originZ + 3, Voxel.CreateSolid(MaterialId.MetalBronze));

        // Inverted U-Bend Siphon Air-Trap Hood (Solid unvented roof creating hydrostatic diving bell)
        world.SetVoxel(originX - 4, originY + 2, originZ + 4, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(originX - 4, originY + 3, originZ + 4, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(originX - 4, originY + 2, originZ + 5, Voxel.CreateSolid(MaterialId.RockGranite));

        // 8. Structural Timber Framing & Stone Arch Masonry Colonnade (Law IV & V)
        // Timber Post Colonnade at (originX - 3, originY + 1..3, originZ - 2) (Oak)
        world.SetVoxel(originX - 3, originY + 1, originZ - 2, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(originX - 3, originY + 2, originZ - 2, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(originX - 3, originY + 3, originZ - 2, Voxel.CreateSolid(MaterialId.WoodOak));

        // Cantilever Timber Cross-Beam spanning eastward (originX - 2..0, originY + 3, originZ - 2)
        world.SetVoxel(originX - 2, originY + 3, originZ - 2, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(originX - 1, originY + 3, originZ - 2, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(originX,     originY + 3, originZ - 2, Voxel.CreateSolid(MaterialId.WoodOak));

        // Diagonal Timber Knee Brace at (originX - 2, originY + 2, originZ - 2)
        world.SetVoxel(originX - 2, originY + 2, originZ - 2, Voxel.CreateSolid(MaterialId.WoodOak));

        // Granite Voussoir Arch & Keystone Portico at (originX - 3, originY + 1..4, originZ - 3..-1)
        // West Abutment Pier
        world.SetVoxel(originX - 3, originY + 1, originZ - 3, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(originX - 3, originY + 2, originZ - 3, Voxel.CreateSolid(MaterialId.RockGranite));
        // East Abutment Pier
        world.SetVoxel(originX - 3, originY + 1, originZ - 1, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(originX - 3, originY + 2, originZ - 1, Voxel.CreateSolid(MaterialId.RockGranite));
        // Springing stones & Voussoirs
        world.SetVoxel(originX - 3, originY + 3, originZ - 3, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(originX - 3, originY + 3, originZ - 1, Voxel.CreateSolid(MaterialId.RockGranite));
        // Central Keystone Voussoir (transfers vertical thrust into parabolic abutment lines)
        world.SetVoxel(originX - 3, originY + 4, originZ - 2, Voxel.CreateSolid(MaterialId.RockGranite));

        // 9. Dwarven Runic Mechanical Networks & Perimeter Defense (Law IV, VIII, IX & Anti-Redstone Invariant)
        // Granite Pressure Plate at entrance portal (originX + 2, originY, originZ + 5)
        world.SetVoxel(originX + 2, originY, originZ + 5, Voxel.CreateSolid(MaterialId.RockGranite));

        // Sprung Steel Spike Trap adjacent in perimeter defense flume (originX + 2, originY, originZ + 6)
        world.SetVoxel(originX + 2, originY, originZ + 6, Voxel.CreateSolid(MaterialId.MetalSteel));

        // Bronze Mechanical Linkage Lever on wall pier (originX + 3, originY + 1, originZ + 5)
        world.SetVoxel(originX + 3, originY + 1, originZ + 5, Voxel.CreateSolid(MaterialId.MetalBronze));

        // 10. Multi-Level Vertical Mine Shaft & Headframe Cable Hoist (Scenario 33 & Karst Navigation)
        ConstructVerticalMineShaftAndHoist(world, originX + 2, originY, originZ - 3, bottomY: Math.Max(18, originY - 46));

        // 11. Geothermal Steam Vent Fissure & Impulse Turbine (Scenario 40, Law IV & V)
        ConstructGeothermalSteamVent(world, originX + 5, originY, originZ - 4);
    }

    /// <summary>
    /// Excavates an authentic discrete voxel vertical mine shaft connecting surface to Cavern Layer 1,
    /// complete with masonry collar, oak timber guide beams, and timber headframe cable sheave tower.
    /// </summary>
    public static void ConstructVerticalMineShaftAndHoist(VoxelWorld world, int shaftCenterX, int surfaceY, int shaftCenterZ, int bottomY)
    {
        ArgumentNullException.ThrowIfNull(world);

        // 1. Excavate central vertical shaft column and line collar masonry
        for (int y = surfaceY; y >= bottomY; y--)
        {
            // Center open air vertical shaft
            world.SetVoxel(shaftCenterX, y, shaftCenterZ, Voxel.Air);

            // West guide timber / ladder beam
            world.SetVoxel(shaftCenterX - 1, y, shaftCenterZ, Voxel.CreateSolid(MaterialId.WoodOak));

            // North, South, East Granite collar casing
            world.SetVoxel(shaftCenterX, y, shaftCenterZ - 1, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(shaftCenterX, y, shaftCenterZ + 1, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(shaftCenterX + 1, y, shaftCenterZ, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        // 2. Timber Headframe Winch Tower above ground (surfaceY + 1 to surfaceY + 4)
        for (int dy = 1; dy <= 3; dy++)
        {
            // 4 Corner Oak upright stanchions
            world.SetVoxel(shaftCenterX - 1, surfaceY + dy, shaftCenterZ - 1, Voxel.CreateSolid(MaterialId.WoodOak));
            world.SetVoxel(shaftCenterX + 1, surfaceY + dy, shaftCenterZ - 1, Voxel.CreateSolid(MaterialId.WoodOak));
            world.SetVoxel(shaftCenterX - 1, surfaceY + dy, shaftCenterZ + 1, Voxel.CreateSolid(MaterialId.WoodOak));
            world.SetVoxel(shaftCenterX + 1, surfaceY + dy, shaftCenterZ + 1, Voxel.CreateSolid(MaterialId.WoodOak));
        }

        // Cross-beams at headframe crown (dy == 3)
        world.SetVoxel(shaftCenterX, surfaceY + 3, shaftCenterZ - 1, Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(shaftCenterX, surfaceY + 3, shaftCenterZ + 1, Voxel.CreateSolid(MaterialId.WoodOak));

        // Top Sheave Pulley Wheel at crown (dy == 4)
        world.SetVoxel(shaftCenterX, surfaceY + 4, shaftCenterZ, Voxel.CreateSolid(MaterialId.MetalIron));

        // Surface Winch Spool & Safety Brake Dogs at ground level
        world.SetVoxel(shaftCenterX - 1, surfaceY + 1, shaftCenterZ, Voxel.CreateSolid(MaterialId.MetalBronze));
    }

    /// <summary>
    /// Constructs a physical volcanic basalt steam vent crater with thermal magma bed
    /// and bronze impulse turbine generator housing directly in the voxel world.
    /// </summary>
    public static void ConstructGeothermalSteamVent(VoxelWorld world, int ventCenterX, int surfaceY, int ventCenterZ)
    {
        ArgumentNullException.ThrowIfNull(world);

        // Subterranean high-enthalpy magma thermal bedrock at surfaceY - 1
        world.SetVoxel(ventCenterX, surfaceY - 1, ventCenterZ, Voxel.CreateFluid(MaterialId.LiquidMagma, 1350, 7));

        // Basalt crater collar rim around sonic vent nozzle
        world.SetVoxel(ventCenterX - 1, surfaceY, ventCenterZ, Voxel.CreateSolid(MaterialId.RockBasalt));
        world.SetVoxel(ventCenterX + 1, surfaceY, ventCenterZ, Voxel.CreateSolid(MaterialId.RockBasalt));
        world.SetVoxel(ventCenterX, surfaceY, ventCenterZ - 1, Voxel.CreateSolid(MaterialId.RockBasalt));
        world.SetVoxel(ventCenterX, surfaceY, ventCenterZ + 1, Voxel.CreateSolid(MaterialId.RockBasalt));

        // Open vent throat for choked sonic steam jet
        world.SetVoxel(ventCenterX, surfaceY, ventCenterZ, Voxel.Air);

        // Bronze impulse turbine generator housing on rim
        world.SetVoxel(ventCenterX + 1, surfaceY + 1, ventCenterZ, Voxel.CreateSolid(MaterialId.MetalBronze));

        // Spring-loaded steel safety relief valve bonnet
        world.SetVoxel(ventCenterX, surfaceY + 1, ventCenterZ - 1, Voxel.CreateSolid(MaterialId.MetalSteel));
    }
}
