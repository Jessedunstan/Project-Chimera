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
    /// Auto-grounds an architectural floor/pier column straight down to natural solid terrain (up to maxDepth meters)
    /// so buildings, trade depots, and railway platforms never hover over sloped hillsides (Hook Request #1).
    /// </summary>
    public static void GroundFoundationColumn(
        VoxelWorld world,
        int x,
        int floorY,
        int z,
        MaterialId pierMaterial = MaterialId.RockLimestone,
        int maxDepth = 14)
    {
        for (int dy = 1; dy <= maxDepth; dy++)
        {
            int py = floorY - dy;
            if (py < 2) break;
            Voxel below = world.GetVoxel(x, py, z);
            if (below.IsSolid && !below.IsArchitectural)
            {
                break;
            }
            if (!below.IsSolid)
            {
                world.SetVoxel(x, py, z, Voxel.CreateArchitectural(pierMaterial));
            }
        }
    }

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

        // 1. Foundation Floor (5x5 Limestone) + Auto-Grounded Stone Plinths down to sloped terrain
        for (int dz = 0; dz < ShelterLength; dz++)
        {
            for (int dx = 0; dx < ShelterWidth; dx++)
            {
                world.SetVoxel(originX + dx, originY, originZ + dz, Voxel.CreateArchitectural(MaterialId.RockLimestone));
                GroundFoundationColumn(world, originX + dx, originY, originZ + dz, MaterialId.RockLimestone);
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
                        world.SetVoxel(originX + dx, originY + dy, originZ + dz, Voxel.CreateArchitectural(MaterialId.RockGranite));
                    }
                }
            }
        }

        // 3. Wooden Roof (5x5 Oak Wood beams at dy == 4)
        for (int dz = 0; dz < ShelterLength; dz++)
        {
            for (int dx = 0; dx < ShelterWidth; dx++)
            {
                world.SetVoxel(originX + dx, originY + 4, originZ + dz, Voxel.CreateArchitectural(MaterialId.WoodOak));
            }
        }

        // 4. Physical In-World Crafting Stations & Storage Containers (Law IV, VIII, IX & Tactile Parity)
        // Northwest corner: Iron Anvil for tool reforging and blade metallurgy
        world.SetVoxel(originX + 1, originY + 1, originZ + 1, Voxel.CreateArchitectural(MaterialId.MetalIron));
        // Northeast corner: Sandstone Grindstone for edge honing and sharpening
        world.SetVoxel(originX + 3, originY + 1, originZ + 1, Voxel.CreateArchitectural(MaterialId.RockSandstone));
        // Southwest corner: Physical Bronze Runic Alembic Workstation (Priority H)
        world.SetVoxel(originX + 1, originY + 1, originZ + 3, Voxel.CreateArchitectural(MaterialId.MetalBronze));
        // Southeast corner: Basalt Forge Hearth with glowing coals for metal heating
        world.SetVoxel(originX + 3, originY + 1, originZ + 3, Voxel.CreateArchitectural(MaterialId.RockBasalt));
        // East wall center: Heavy Bronze Quench Trough for martensitic water hardening
        world.SetVoxel(originX + 3, originY + 1, originZ + 2, Voxel.CreateArchitectural(MaterialId.MetalBronze));
        // West wall center: Sand Ingot Casting Mold Bed for liquid metal tapping
        world.SetVoxel(originX + 1, originY + 1, originZ + 2, Voxel.CreateSolid(MaterialId.SoilSand));
        // North wall center: Obsidian Blast Furnace Crucible stack and high-temperature smelting chimney
        world.SetVoxel(originX + 2, originY + 1, originZ + 0, Voxel.CreateArchitectural(MaterialId.RockObsidian));
        world.SetVoxel(originX + 2, originY + 2, originZ + 0, Voxel.CreateArchitectural(MaterialId.RockObsidian));

        // 5. Subterranean Brewery & Flora Wing (Attached West Wing, Law IV, VIII, IX, X & XI)
        // Floor at originY (Limestone with arable mud silt beds)
        for (int dz = 0; dz < ShelterLength; dz++)
        {
            for (int dx = -4; dx < 0; dx++)
            {
                bool isSiltBed = (dx == -2 || dx == -1) && (dz == 2 || dz == 3);
                var floorVoxel = isSiltBed
                    ? Voxel.CreateSolid(MaterialId.SoilSilt, 293).WithMudSilt(MudSiltDepth.ArableSporeSoil)
                    : Voxel.CreateArchitectural(MaterialId.RockLimestone);
                world.SetVoxel(originX + dx, originY, originZ + dz, floorVoxel);
                GroundFoundationColumn(world, originX + dx, originY, originZ + dz, MaterialId.RockLimestone);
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
                        world.SetVoxel(originX + dx, originY + dy, originZ + dz, Voxel.CreateArchitectural(MaterialId.RockGranite));
                    }
                }
            }
        }

        // Roof at originY + 4 (Oak Wood beams)
        for (int dz = 0; dz < ShelterLength; dz++)
        {
            for (int dx = -4; dx < 0; dx++)
            {
                world.SetVoxel(originX + dx, originY + 4, originZ + dz, Voxel.CreateArchitectural(MaterialId.WoodOak));
            }
        }

        // Physical Runic Alembic Station Blocks
        // Copper Alembic Boiler Retort
        world.SetVoxel(originX - 3, originY + 1, originZ + 1, Voxel.CreateArchitectural(MaterialId.MetalCopper));
        // Granite Condenser Coil & Chilling Basin
        world.SetVoxel(originX - 2, originY + 1, originZ + 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        // Oak Fermentation Aging Cask
        world.SetVoxel(originX - 1, originY + 1, originZ + 1, Voxel.CreateArchitectural(MaterialId.WoodOak));
        // Obsidian Runic Heat Hearth
        world.SetVoxel(originX - 3, originY + 1, originZ + 2, Voxel.CreateArchitectural(MaterialId.RockObsidian));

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
                world.SetVoxel(originX + dx, originY, originZ + dz, Voxel.CreateArchitectural(MaterialId.RockLimestone));
                GroundFoundationColumn(world, originX + dx, originY, originZ + dz, MaterialId.RockLimestone);
            }
        }

        // Trade Counter Table at (originX + 6, originY + 1, originZ + 2) (Oak Wood)
        world.SetVoxel(originX + 6, originY + 1, originZ + 2, Voxel.CreateArchitectural(MaterialId.WoodOak));
        // Bronze Appraisal Scales & Balances at (originX + 6, originY + 1, originZ + 1)
        world.SetVoxel(originX + 6, originY + 1, originZ + 1, Voxel.CreateArchitectural(MaterialId.MetalBronze));
        // Cargo Trade Crates for Depot Goods Storage at (originX + 7, originY + 1, originZ + 1) and (originX + 7, originY + 1, originZ + 3)
        world.SetVoxel(originX + 7, originY + 1, originZ + 1, Voxel.CreateArchitectural(MaterialId.WoodOak));
        world.SetVoxel(originX + 7, originY + 1, originZ + 3, Voxel.CreateArchitectural(MaterialId.WoodOak));
        // Merchant Signal Bell Post at (originX + 6, originY + 2, originZ + 3)
        world.SetVoxel(originX + 6, originY + 1, originZ + 3, Voxel.CreateArchitectural(MaterialId.WoodOak));
        world.SetVoxel(originX + 6, originY + 2, originZ + 3, Voxel.CreateArchitectural(MaterialId.MetalBronze));

        // 7. Physical Subterranean Aquifer Sluice Gate & Inverted Siphon Spillway (West Drainage Flume, Law IV, VIII, IX & XI)
        ShelterWaterworksLayout waterworks = ComputeWaterworksLayout(originX, originY, originZ);
        ConstructAquiferSluiceGate(world, waterworks.SluiceGateX, originY, waterworks.SluiceGateZ);

        // 8. Structural Timber Framing & Stone Arch Masonry Colonnade (Law IV & V)
        // Timber Post Colonnade at (originX - 3, originY + 1..3, originZ - 2) (Oak)
        world.SetVoxel(originX - 3, originY + 1, originZ - 2, Voxel.CreateArchitectural(MaterialId.WoodOak));
        world.SetVoxel(originX - 3, originY + 2, originZ - 2, Voxel.CreateArchitectural(MaterialId.WoodOak));
        world.SetVoxel(originX - 3, originY + 3, originZ - 2, Voxel.CreateArchitectural(MaterialId.WoodOak));

        // Cantilever Timber Cross-Beam spanning eastward (originX - 2..0, originY + 3, originZ - 2)
        world.SetVoxel(originX - 2, originY + 3, originZ - 2, Voxel.CreateArchitectural(MaterialId.WoodOak));
        world.SetVoxel(originX - 1, originY + 3, originZ - 2, Voxel.CreateArchitectural(MaterialId.WoodOak));
        world.SetVoxel(originX,     originY + 3, originZ - 2, Voxel.CreateArchitectural(MaterialId.WoodOak));

        // Diagonal Timber Knee Brace at (originX - 2, originY + 2, originZ - 2)
        world.SetVoxel(originX - 2, originY + 2, originZ - 2, Voxel.CreateArchitectural(MaterialId.WoodOak));

        // Granite Voussoir Arch & Keystone Portico at (originX - 3, originY + 1..4, originZ - 3..-1)
        // West Abutment Pier
        world.SetVoxel(originX - 3, originY + 1, originZ - 3, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(originX - 3, originY + 2, originZ - 3, Voxel.CreateArchitectural(MaterialId.RockGranite));
        // East Abutment Pier
        world.SetVoxel(originX - 3, originY + 1, originZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(originX - 3, originY + 2, originZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        // Springing stones & Voussoirs
        world.SetVoxel(originX - 3, originY + 3, originZ - 3, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(originX - 3, originY + 3, originZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        // Central Keystone Voussoir (transfers vertical thrust into parabolic abutment lines)
        world.SetVoxel(originX - 3, originY + 4, originZ - 2, Voxel.CreateArchitectural(MaterialId.RockGranite));

        // 9. Dwarven Runic Mechanical Networks & Perimeter Defense (Law IV, VIII, IX & Anti-Redstone Invariant)
        // Granite Pressure Plate at entrance portal (originX + 2, originY, originZ + 5)
        world.SetVoxel(originX + 2, originY, originZ + 5, Voxel.CreateArchitectural(MaterialId.RockGranite));

        // Sprung Steel Spike Trap adjacent in perimeter defense flume (originX + 2, originY, originZ + 6)
        world.SetVoxel(originX + 2, originY, originZ + 6, Voxel.CreateArchitectural(MaterialId.MetalSteel));

        // Bronze Mechanical Linkage Lever on wall pier (originX + 3, originY + 1, originZ + 5)
        world.SetVoxel(originX + 3, originY + 1, originZ + 5, Voxel.CreateArchitectural(MaterialId.MetalBronze));

        // 10. Multi-Level Vertical Mine Shaft & Headframe Cable Hoist (Scenario 33 & Karst Navigation)
        ConstructVerticalMineShaftAndHoist(world, originX + 2, originY, originZ - 3, bottomY: Math.Max(18, originY - 46));

        // 11. Geothermal Steam Vent Fissure & Impulse Turbine (Scenario 40, Law IV & V)
        ConstructGeothermalSteamVent(world, originX + 5, originY, originZ - 4);

        // 12. Hydrostatic Sluice Dam & Pressure Flume (Scenario 01, Law IV, VIII, IX)
        ConstructHydrostaticSluiceDamGate(world, waterworks.DamX, originY, waterworks.DamZ);

        // 13. Alluvial Silt Floodplain Agriculture & Riparian Terrace (Scenario 35, Law IV, V & XI)
        ConstructAlluvialFloodplainFarm(world, waterworks.FarmX, originY, waterworks.FarmZ);

        // 14. Physical Overshot Timber Waterwheel & Transverse Workshop Axle Line (Scenario 39, Law IV, VIII & IX)
        ConstructOvershotWaterwheelAndAxleLine(world, waterworks.WaterwheelX, originY, waterworks.WaterwheelZ);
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
            world.SetVoxel(shaftCenterX - 1, y, shaftCenterZ, Voxel.CreateArchitectural(MaterialId.WoodOak));

            // North, South, East Granite collar casing
            world.SetVoxel(shaftCenterX, y, shaftCenterZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
            world.SetVoxel(shaftCenterX, y, shaftCenterZ + 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
            world.SetVoxel(shaftCenterX + 1, y, shaftCenterZ, Voxel.CreateArchitectural(MaterialId.RockGranite));
        }

        // 2. Timber Headframe Winch Tower above ground (surfaceY + 1 to surfaceY + 4)
        for (int dy = 1; dy <= 3; dy++)
        {
            // 4 Corner Oak upright stanchions
            world.SetVoxel(shaftCenterX - 1, surfaceY + dy, shaftCenterZ - 1, Voxel.CreateArchitectural(MaterialId.WoodOak));
            world.SetVoxel(shaftCenterX + 1, surfaceY + dy, shaftCenterZ - 1, Voxel.CreateArchitectural(MaterialId.WoodOak));
            world.SetVoxel(shaftCenterX - 1, surfaceY + dy, shaftCenterZ + 1, Voxel.CreateArchitectural(MaterialId.WoodOak));
            world.SetVoxel(shaftCenterX + 1, surfaceY + dy, shaftCenterZ + 1, Voxel.CreateArchitectural(MaterialId.WoodOak));
        }

        // Cross-beams at headframe crown (dy == 3)
        world.SetVoxel(shaftCenterX, surfaceY + 3, shaftCenterZ - 1, Voxel.CreateArchitectural(MaterialId.WoodOak));
        world.SetVoxel(shaftCenterX, surfaceY + 3, shaftCenterZ + 1, Voxel.CreateArchitectural(MaterialId.WoodOak));

        // Top Sheave Pulley Wheel at crown (dy == 4)
        world.SetVoxel(shaftCenterX, surfaceY + 4, shaftCenterZ, Voxel.CreateArchitectural(MaterialId.MetalIron));

        // Surface Winch Spool & Safety Brake Dogs at ground level
        world.SetVoxel(shaftCenterX - 1, surfaceY + 1, shaftCenterZ, Voxel.CreateArchitectural(MaterialId.MetalBronze));
    }

    /// <summary>
    /// Constructs a physical volcanic basalt steam vent crater with thermal magma bed
    /// and bronze impulse turbine generator housing directly in the voxel world.
    /// </summary>
    public static void ConstructGeothermalSteamVent(VoxelWorld world, int ventCenterX, int surfaceY, int ventCenterZ)
    {
        ArgumentNullException.ThrowIfNull(world);

        // Subterranean high-enthalpy magma thermal bedrock at surfaceY - 1
        world.SetVoxel(ventCenterX, surfaceY - 1, ventCenterZ, Voxel.CreateFluid(MaterialId.LiquidMagma, temperatureK: 1350, fluidDepth: 7));

        // Basalt crater collar rim around sonic vent nozzle
        world.SetVoxel(ventCenterX - 1, surfaceY, ventCenterZ, Voxel.CreateArchitectural(MaterialId.RockBasalt));
        world.SetVoxel(ventCenterX + 1, surfaceY, ventCenterZ, Voxel.CreateArchitectural(MaterialId.RockBasalt));
        world.SetVoxel(ventCenterX, surfaceY, ventCenterZ - 1, Voxel.CreateArchitectural(MaterialId.RockBasalt));
        world.SetVoxel(ventCenterX, surfaceY, ventCenterZ + 1, Voxel.CreateArchitectural(MaterialId.RockBasalt));

        // Open vent throat for choked sonic steam jet
        world.SetVoxel(ventCenterX, surfaceY, ventCenterZ, Voxel.Air);

        // Bronze impulse turbine generator housing on rim
        world.SetVoxel(ventCenterX + 1, surfaceY + 1, ventCenterZ, Voxel.CreateArchitectural(MaterialId.MetalBronze));

        // Spring-loaded steel safety relief valve bonnet
        world.SetVoxel(ventCenterX, surfaceY + 1, ventCenterZ - 1, Voxel.CreateArchitectural(MaterialId.MetalSteel));
    }

    /// <summary>The half size of each waterworks structure along Z (rows from its centre row to its edge row).</summary>
    public const int SluiceGateHalfDepth = 1; // sump trench and siphon hood: centre row +/- 1
    public const int DamHalfDepth = 1;        // abutment piers: centre row +/- 1

    /// <summary>Free rows between two structures that must not touch.</summary>
    public const int WaterworksMarginRows = 1;

    /// <summary>
    /// The cells of the waterworks west of the shelter. All readers (the builder, MainWorld, proofs, tests) take the
    /// positions from here, so there is one copy of the layout arithmetic.
    /// The dam, the flume chute, the waterwheel over the chute and the farm at the chute end are one water chain: they share
    /// the chute row on purpose. The Scenario 31 aquifer sluice gate is not part of the chain. It is packed outside the dam
    /// rows (dam edge row + margin + gate half depth), so the dam reservoir cannot overwrite it.
    /// </summary>
    public readonly record struct ShelterWaterworksLayout(
        int SurfaceY,
        int SluiceGateX, int SluiceGateZ,
        int DamX, int DamZ,
        int FarmX, int FarmZ,
        int WaterwheelX, int WaterwheelZ)
    {
        /// <summary>Z rows of the sluice gate: centre row +/- <see cref="SluiceGateHalfDepth"/>.</summary>
        public (int MinZ, int MaxZ) SluiceGateRows => (SluiceGateZ - SluiceGateHalfDepth, SluiceGateZ + SluiceGateHalfDepth);

        /// <summary>Z rows of the dam: centre row +/- <see cref="DamHalfDepth"/>.</summary>
        public (int MinZ, int MaxZ) DamRows => (DamZ - DamHalfDepth, DamZ + DamHalfDepth);
    }

    /// <summary>Computes the waterworks cells for a shelter at the given origin.</summary>
    public static ShelterWaterworksLayout ComputeWaterworksLayout(int originX, int originY, int originZ)
    {
        int damX = originX - 5;
        int damZ = originZ + 4;
        int gateMinZ = damZ + DamHalfDepth + WaterworksMarginRows + 1;
        return new ShelterWaterworksLayout(
            SurfaceY: originY,
            SluiceGateX: damX + 1,
            SluiceGateZ: gateMinZ + SluiceGateHalfDepth,
            DamX: damX,
            DamZ: damZ,
            FarmX: damX - 3,
            FarmZ: damZ,
            WaterwheelX: damX - 2,
            WaterwheelZ: damZ);
    }

    /// <summary>
    /// The Scenario 31 aquifer sluice gate: a granite sump trench, a bronze gate blade, a crank lever, and an unvented
    /// granite hood above the blade (an inverted U-bend air trap, Law XI).
    /// </summary>
    public static void ConstructAquiferSluiceGate(VoxelWorld world, int gateX, int surfaceY, int gateZ)
    {
        ArgumentNullException.ThrowIfNull(world);

        // Granite sump basin and trench
        world.SetVoxel(gateX, surfaceY, gateZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(gateX, surfaceY, gateZ, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(gateX, surfaceY, gateZ + 1, Voxel.CreateArchitectural(MaterialId.RockGranite));

        // Bronze sluice gate blade on the sump, and a bronze crank lever on a granite post
        world.SetVoxel(gateX, surfaceY + 1, gateZ, Voxel.CreateArchitectural(MaterialId.MetalBronze));
        world.SetVoxel(gateX, surfaceY + 1, gateZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(gateX, surfaceY + 2, gateZ - 1, Voxel.CreateArchitectural(MaterialId.MetalBronze));

        // Inverted U-bend siphon air-trap hood (solid unvented roof creating a hydrostatic diving bell)
        world.SetVoxel(gateX, surfaceY + 2, gateZ, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(gateX, surfaceY + 3, gateZ, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(gateX, surfaceY + 2, gateZ + 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
    }

    /// <summary>
    /// Constructs a physical Dwarf Fortress 0-7 hydrostatic sluice dam with granite abutments,
    /// vertical bronze gate blade, oak flume chute, and steel rack-and-pinion lift valve.
    /// </summary>
    public static void ConstructHydrostaticSluiceDamGate(VoxelWorld world, int damX, int surfaceY, int damZ)
    {
        ArgumentNullException.ThrowIfNull(world);

        // 1. Granite Dam Abutment Piers (North & South flanks)
        for (int dy = 0; dy <= 2; dy++)
        {
            world.SetVoxel(damX, surfaceY + dy, damZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
            world.SetVoxel(damX, surfaceY + dy, damZ + 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        }

        // 2. Sluice Gate Throat: Bed sill at surfaceY, Bronze gate blade at surfaceY + 1
        world.SetVoxel(damX, surfaceY, damZ, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(damX, surfaceY + 1, damZ, Voxel.CreateArchitectural(MaterialId.MetalBronze));

        // 3. Actuator Bridge & Steel Lift Wheel atop dam crown (surfaceY + 2)
        world.SetVoxel(damX, surfaceY + 2, damZ, Voxel.CreateArchitectural(MaterialId.MetalSteel));

        // 4. Upstream Hydrostatic Reservoir (damX + 1 to damX + 3)
        for (int dx = 1; dx <= 3; dx++)
        {
            world.SetVoxel(damX + dx, surfaceY, damZ, Voxel.CreateArchitectural(MaterialId.RockLimestone));
            world.SetVoxel(damX + dx, surfaceY + 1, damZ, Voxel.CreateFluid(MaterialId.LiquidWater, 293, fluidDepth: 7));
        }

        // 5. Downstream Oak Timber Flume Chute (damX - 1 to damX - 3)
        for (int dx = 1; dx <= 3; dx++)
        {
            world.SetVoxel(damX - dx, surfaceY, damZ, Voxel.CreateArchitectural(MaterialId.WoodOak));
            world.SetVoxel(damX - dx, surfaceY + 1, damZ, Voxel.Air);
        }
    }

    /// <summary>
    /// Constructs an alluvial sediment fan terrace and riparian agriculture beds
    /// nourished by river flume silt deposition, boosting Plump Helmet and Cave Wheat crop yields.
    /// </summary>
    public static void ConstructAlluvialFloodplainFarm(VoxelWorld world, int farmX, int surfaceY, int farmZ)
    {
        ArgumentNullException.ThrowIfNull(world);

        // 1. Alluvial Silt Deposition Terrace (3x3 grid)
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -2; dx <= 0; dx++)
            {
                int x = farmX + dx;
                int z = farmZ + dz;

                // Bedrock foundation with thick mineral silt (MudSiltDepth.ArableSporeSoil)
                var siltBed = Voxel.CreateSolid(MaterialId.SoilSilt, 293).WithMudSilt(MudSiltDepth.ArableSporeSoil);
                world.SetVoxel(x, surfaceY, z, siltBed);

                // Open headroom for crop growth
                world.SetVoxel(x, surfaceY + 1, z, Voxel.Air);
                world.SetVoxel(x, surfaceY + 2, z, Voxel.Air);
            }
        }

        // 2. Plant Alluvial Riparian Crops on fertile silt
        world.SetVoxel(farmX - 1, surfaceY + 1, farmZ - 1, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 80));
        world.SetVoxel(farmX - 2, surfaceY + 1, farmZ - 1, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 110));
        world.SetVoxel(farmX - 1, surfaceY + 1, farmZ + 1, Voxel.CreateSolid(MaterialId.FloraCaveWheat, 293));
        world.SetVoxel(farmX - 2, surfaceY + 1, farmZ + 1, Voxel.CreateSolid(MaterialId.FloraCaveWheat, 293));

        // 3. Central Irrigation Canal Feeder (carries river water through center row dz = 0)
        world.SetVoxel(farmX, surfaceY + 1, farmZ, Voxel.CreateFluid(MaterialId.LiquidWater, 293, fluidDepth: 4));
        world.SetVoxel(farmX - 1, surfaceY + 1, farmZ, Voxel.CreateFluid(MaterialId.LiquidWater, 293, fluidDepth: 3));
        world.SetVoxel(farmX - 2, surfaceY + 1, farmZ, Voxel.CreateFluid(MaterialId.LiquidWater, 293, fluidDepth: 2));
    }

    /// <summary>
    /// Constructs a physical Dwarf Fortress mechanical overshot waterwheel over the oak flume chute,
    /// complete with stanchion bearing piers, paddle rotor, transverse transmission axle line,
    /// gear assembly box, and workshop mechanical millstone (Scenario 39, Law IV, VIII & IX).
    /// </summary>
    public static void ConstructOvershotWaterwheelAndAxleLine(VoxelWorld world, int wheelCenterX, int surfaceY, int wheelCenterZ)
    {
        ArgumentNullException.ThrowIfNull(world);

        // 1. Granite Bearing Stanchion Piers (North and South flanks of the flume chute)
        world.SetVoxel(wheelCenterX, surfaceY, wheelCenterZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(wheelCenterX, surfaceY + 1, wheelCenterZ - 1, Voxel.CreateArchitectural(MaterialId.MetalIron)); // Iron pillow block bearing

        world.SetVoxel(wheelCenterX, surfaceY, wheelCenterZ + 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(wheelCenterX, surfaceY + 1, wheelCenterZ + 1, Voxel.CreateArchitectural(MaterialId.MetalIron)); // Iron pillow block bearing

        // 2. Waterwheel Hub & Axle Spanning Flume Chute
        world.SetVoxel(wheelCenterX, surfaceY + 2, wheelCenterZ - 1, Voxel.CreateArchitectural(MaterialId.WoodOak));
        world.SetVoxel(wheelCenterX, surfaceY + 2, wheelCenterZ,     Voxel.CreateArchitectural(MaterialId.MetalBronze)); // Central Bronze Axle Hub
        world.SetVoxel(wheelCenterX, surfaceY + 2, wheelCenterZ + 1, Voxel.CreateArchitectural(MaterialId.WoodOak));

        // 3. Radial Oak Paddle Blades & Bucket Rim around Hub (dy + 2)
        world.SetVoxel(wheelCenterX,     surfaceY + 3, wheelCenterZ, Voxel.CreateArchitectural(MaterialId.WoodOak)); // Top crown paddle
        world.SetVoxel(wheelCenterX + 1, surfaceY + 2, wheelCenterZ, Voxel.CreateArchitectural(MaterialId.WoodOak)); // Upstream paddle
        world.SetVoxel(wheelCenterX - 1, surfaceY + 2, wheelCenterZ, Voxel.CreateArchitectural(MaterialId.WoodOak)); // Downstream paddle

        // 4. Transverse Transmission Axle Line Spanning Southward into Workshop (dz = -2 to -4)
        for (int dz = -2; dz >= -4; dz--)
        {
            int az = wheelCenterZ + dz;
            // Granite support pier foundation
            world.SetVoxel(wheelCenterX, surfaceY,     az, Voxel.CreateArchitectural(MaterialId.RockGranite));
            // Granite pier post
            world.SetVoxel(wheelCenterX, surfaceY + 1, az, Voxel.CreateArchitectural(MaterialId.RockGranite));
            // Horizontal oak drive shaft axle
            world.SetVoxel(wheelCenterX, surfaceY + 2, az, Voxel.CreateArchitectural(MaterialId.WoodOak));
        }

        // 5. Workshop Mechanical Gearbox Assembly & Clutch at wheelCenterZ - 4
        world.SetVoxel(wheelCenterX, surfaceY + 2, wheelCenterZ - 4, Voxel.CreateArchitectural(MaterialId.MetalBronze)); // Bronze Gearbox housing
        world.SetVoxel(wheelCenterX, surfaceY + 1, wheelCenterZ - 4, Voxel.CreateArchitectural(MaterialId.MetalIron));   // Clutch lever dog

        // 6. Workshop Mechanical Millstone at wheelCenterZ - 5
        world.SetVoxel(wheelCenterX, surfaceY,     wheelCenterZ - 5, Voxel.CreateArchitectural(MaterialId.RockGranite)); // Millstone foundation bed
        world.SetVoxel(wheelCenterX, surfaceY + 1, wheelCenterZ - 5, Voxel.CreateArchitectural(MaterialId.RockGranite)); // Lower bedstone
        world.SetVoxel(wheelCenterX, surfaceY + 2, wheelCenterZ - 5, Voxel.CreateArchitectural(MaterialId.RockGranite)); // Rotating runner stone with grain eye
    }
}
