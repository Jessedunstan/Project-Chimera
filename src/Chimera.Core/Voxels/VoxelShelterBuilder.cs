using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Geology;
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

    /// <summary>The Z row (from the origin) of the inside doorway between the main room and the brewery wing: the row inside the south wall.</summary>
    public const int InsideDoorwayRow = ShelterLength - 2;

    /// <summary>
    /// The feet position of a body that stands on the main room floor centre: the centre of cell (originX + 2, originZ + 2),
    /// on the top face of the floor, with the 3 free cells of the room above it. Respawn and the shelter teleports use it.
    /// </summary>
    public static System.Numerics.Vector3 FloorCentreFeet(int originX, int originY, int originZ) =>
        new(originX + (ShelterWidth / 2) + 0.5f, originY + 1.0f, originZ + (ShelterLength / 2) + 0.5f);

    /// <summary>The default shelter site: this many cells to +X and to +Z of the start column.</summary>
    public const int ShelterOffsetFromStart = 6;

    /// <summary>The bound of the shelter site search, in cells from the default site (a bound on the search, like a buffer capacity).</summary>
    public const int ShelterSiteSearchRadius = 24;

    /// <summary>The step between two candidate shelter sites, in cells.</summary>
    public const int ShelterSiteSearchStep = 4;

    /// <summary>
    /// Chooses the shelter origin for the start column (<paramref name="startX"/>, <paramref name="startZ"/>): the default site,
    /// or, if its main door stays closed, the nearest site on square rings around it whose main door opens. Each candidate is
    /// built in a scratch world of the generated terrain, so the choice uses the real door rule (<see cref="DigDoorApproach"/>).
    /// The search does not go north (-Z) of the default site: every shelter structure is at most 5 cells north of the origin,
    /// so the start column stays outside the shelter. If no site opens, returns the default site.
    /// </summary>
    public static (int X, int Y, int Z) ChooseShelterOrigin(GeologicalStratigraphyGenerator stratigraphy, int startX, int startZ)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        int baseX = startX + ShelterOffsetFromStart;
        int baseZ = startZ + ShelterOffsetFromStart;
        for (int r = 0; r <= ShelterSiteSearchRadius; r += ShelterSiteSearchStep)
        {
            for (int dz = 0; dz <= r; dz += ShelterSiteSearchStep)
            {
                for (int dx = -r; dx <= r; dx += ShelterSiteSearchStep)
                {
                    if (Math.Max(Math.Abs(dx), dz) != r) continue; // ring cells only
                    int x = baseX + dx, z = baseZ + dz;
                    int y = stratigraphy.GetSurfaceElevation(x, z);
                    if (MainDoorOpensOnTerrain(stratigraphy, x, y, z)) return (x, y, z);
                }
            }
        }
        return (baseX, stratigraphy.GetSurfaceElevation(baseX, baseZ), baseZ);
    }

    /// <summary>Builds the shelter in a scratch world of the terrain around it and returns whether the main door opens.</summary>
    private static bool MainDoorOpensOnTerrain(GeologicalStratigraphyGenerator stratigraphy, int originX, int originY, int originZ)
    {
        var scratch = new VoxelWorld();
        // The shelter structures (x - 12 .. x + 9, z - 6 ..) and the main door approach (up to DoorApproachMaxCells south, rising one cell each).
        var min = VoxelWorld.WorldToChunk(originX - 12, originY - 2, originZ - 6, out _, out _, out _);
        var max = VoxelWorld.WorldToChunk(originX + 9, originY + DoorApproachMaxCells + 3, originZ + ShelterLength + DoorApproachMaxCells + 1, out _, out _, out _);
        scratch.GenerateRegion(stratigraphy, min, max);
        return ConstructShelter(scratch, originX, originY, originZ).Main.Open;
    }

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
        TerrainGroundingUtility.GroundFoundationColumn(world, x, floorY, z, pierMaterial, isArchitectural: true, maxDepth: maxDepth);
    }

    /// <summary>
    /// Builds an authentic 5x5 shelter bunker directly in the voxel world.
    /// Features:
    /// - Solid limestone foundation floor
    /// - 3-block-high granite perimeter walls with a 2-block-high open entrance doorway
    /// - Wooden beam roof slab (Oak)
    /// - 3x3x3 hollow interior offering rain and hazard shelter
    /// </summary>
    public static ShelterDoorReport ConstructShelter(VoxelWorld world, int originX, int originY, int originZ)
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

        // Inside doorway from the main room into the wing, through the shared wall (originX), in the row next to the main doorway. The dam
        // reservoir fills the wing's south wall row, so the south doorway often cannot be reached from outside. The doorway is
        // the full wall height: a walker steps up onto the 1-block beds on each side, and a step up needs a third free cell above.
        for (int dy = 1; dy <= 3; dy++)
        {
            world.SetVoxel(originX, originY + dy, originZ + InsideDoorwayRow, Voxel.Air);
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
        GroundFoundationColumn(world, originX - 3, originY + 1, originZ - 2, MaterialId.RockGranite);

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
        GroundFoundationColumn(world, originX - 3, originY + 1, originZ - 3, MaterialId.RockGranite);
        // East Abutment Pier
        world.SetVoxel(originX - 3, originY + 1, originZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(originX - 3, originY + 2, originZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        GroundFoundationColumn(world, originX - 3, originY + 1, originZ - 1, MaterialId.RockGranite);
        // Springing stones & Voussoirs
        world.SetVoxel(originX - 3, originY + 3, originZ - 3, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(originX - 3, originY + 3, originZ - 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        // Central Keystone Voussoir (transfers vertical thrust into parabolic abutment lines)
        world.SetVoxel(originX - 3, originY + 4, originZ - 2, Voxel.CreateArchitectural(MaterialId.RockGranite));

        // 9. Dwarven Runic Mechanical Networks & Perimeter Defense (Law IV, VIII, IX & Anti-Redstone Invariant)
        // Granite Pressure Plate at entrance portal (originX + 2, originY, originZ + 5)
        world.SetVoxel(originX + 2, originY, originZ + 5, Voxel.CreateArchitectural(MaterialId.RockGranite));
        GroundFoundationColumn(world, originX + 2, originY, originZ + 5, MaterialId.RockGranite);

        // Sprung Steel Spike Trap adjacent in perimeter defense flume (originX + 2, originY, originZ + 6)
        world.SetVoxel(originX + 2, originY, originZ + 6, Voxel.CreateArchitectural(MaterialId.MetalSteel));
        GroundFoundationColumn(world, originX + 2, originY, originZ + 6, MaterialId.RockGranite);

        // Bronze Mechanical Linkage Lever on wall pier (originX + 3, originY + 1, originZ + 5)
        world.SetVoxel(originX + 3, originY + 1, originZ + 5, Voxel.CreateArchitectural(MaterialId.MetalBronze));
        GroundFoundationColumn(world, originX + 3, originY + 1, originZ + 5, MaterialId.RockGranite);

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

        // 15. Walkable approaches outside the two south doorways. shelterY is the surface height of one column, so a slope
        // that rises to the south buries the doors: dig a stair cut up the slope (removed terrain, like the interior volume).
        DoorApproach main = DigDoorApproach(world, originX + 2, originY, originZ + ShelterLength - 1, waterworks);
        DoorApproach brewery = DigDoorApproach(world, originX - 2, originY, originZ + ShelterLength - 1, waterworks);
        return new ShelterDoorReport(main, brewery);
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
        GroundFoundationColumn(world, shaftCenterX - 1, surfaceY + 1, shaftCenterZ - 1, MaterialId.RockGranite);
        GroundFoundationColumn(world, shaftCenterX + 1, surfaceY + 1, shaftCenterZ - 1, MaterialId.RockGranite);
        GroundFoundationColumn(world, shaftCenterX - 1, surfaceY + 1, shaftCenterZ + 1, MaterialId.RockGranite);
        GroundFoundationColumn(world, shaftCenterX + 1, surfaceY + 1, shaftCenterZ + 1, MaterialId.RockGranite);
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
        GroundFoundationColumn(world, ventCenterX, surfaceY - 1, ventCenterZ, MaterialId.RockBasalt);

        // Basalt crater collar rim around sonic vent nozzle
        world.SetVoxel(ventCenterX - 1, surfaceY, ventCenterZ, Voxel.CreateArchitectural(MaterialId.RockBasalt));
        world.SetVoxel(ventCenterX + 1, surfaceY, ventCenterZ, Voxel.CreateArchitectural(MaterialId.RockBasalt));
        world.SetVoxel(ventCenterX, surfaceY, ventCenterZ - 1, Voxel.CreateArchitectural(MaterialId.RockBasalt));
        world.SetVoxel(ventCenterX, surfaceY, ventCenterZ + 1, Voxel.CreateArchitectural(MaterialId.RockBasalt));
        GroundFoundationColumn(world, ventCenterX - 1, surfaceY, ventCenterZ, MaterialId.RockBasalt);
        GroundFoundationColumn(world, ventCenterX + 1, surfaceY, ventCenterZ, MaterialId.RockBasalt);
        GroundFoundationColumn(world, ventCenterX, surfaceY, ventCenterZ - 1, MaterialId.RockBasalt);
        GroundFoundationColumn(world, ventCenterX, surfaceY, ventCenterZ + 1, MaterialId.RockBasalt);

        // Open vent throat for choked sonic steam jet
        world.SetVoxel(ventCenterX, surfaceY, ventCenterZ, Voxel.Air);

        // Bronze impulse turbine generator housing on rim
        world.SetVoxel(ventCenterX + 1, surfaceY + 1, ventCenterZ, Voxel.CreateArchitectural(MaterialId.MetalBronze));

        // Spring-loaded steel safety relief valve bonnet
        world.SetVoxel(ventCenterX, surfaceY + 1, ventCenterZ - 1, Voxel.CreateArchitectural(MaterialId.MetalSteel));
    }

    /// <summary>The half size of each waterworks structure along Z (rows from its centre row to its edge row).</summary>
    /// <summary>The longest stair cut outside a doorway, in cells (a bound on the dig, like a buffer capacity).</summary>
    public const int DoorApproachMaxCells = 12;

    /// <summary>The result of one doorway approach: open or not, why not, and the cells that the dig cleared.</summary>
    public readonly record struct DoorApproach(bool Open, string Reason, IReadOnlyList<(int X, int Y, int Z)> DugCells, (int X, int Y, int Z) OutsideFoot);

    /// <summary>The two south doorways of the shelter: the main room and the brewery wing.</summary>
    public readonly record struct ShelterDoorReport(DoorApproach Main, DoorApproach Brewery);

    /// <summary>
    /// Digs a walkable approach outside a south doorway, outward (+Z) from the door cell (doorX, floorY, doorZ).
    /// Each tread is a solid floor cell with 2 free cells above it; where the ground is higher, the cut rises one step per
    /// cell (and clears the third cell above the tread before it, the head room of the step up). Where the ground drops
    /// more than 1 cell, it builds a 1-3 step stone stair/ramp (<see cref="MaterialId.RockLimestone"/>) down to solid ground.
    /// It stops at the first cell with free walking space (a water surface counts: the path swims), or returns Open = false
    /// (and mutates nothing) when the approach would reach water, a cell next to water, a built voxel, a waterworks or farm
    /// footprint, an unbridged drop, or more than <see cref="DoorApproachMaxCells"/> cells.
    /// </summary>
    public static DoorApproach DigDoorApproach(VoxelWorld world, int doorX, int floorY, int doorZ, ShelterWaterworksLayout waterworks)
    {
        ArgumentNullException.ThrowIfNull(world);
        var cells = new List<(int X, int Y, int Z)>();
        int tread = floorY;
        for (int k = 1; k <= DoorApproachMaxCells; k++)
        {
            int z = doorZ + k;
            // The doorway has a wall above its head room, so the first cell outside stays level with the floor.
            if (k > 1 && world.GetVoxel(doorX, tread + 1, z).IsSolid && !IsPlannedAir(cells, doorX, tread + 1, z))
            {
                cells.Add((doorX, tread + 3, z - 1)); // head room of the step up
                tread++;
            }
            if (world.GetVoxel(doorX, tread, z).IsFluid || world.GetVoxel(doorX, tread + 1, z).IsFluid)
            {
                return Closed($"water at the doorstep ({doorX}, {tread}, {z}): the cut does not go into water");
            }
            if (!world.GetVoxel(doorX, tread, z).IsSolid)
            {
                // Lower ground: one cell down is a step both ways; a deeper drop gets a 1-3 step stone ramp if grounded.
                if (world.GetVoxel(doorX, tread - 1, z).IsSolid) return Finish(world, cells, waterworks, (doorX, tread - 1, z), "lower ground: one step down");
                return TryBuildDoorRamp(world, doorX, tread, z, waterworks, cells);
            }
            bool free = !world.GetVoxel(doorX, tread + 1, z).IsSolid && !world.GetVoxel(doorX, tread + 2, z).IsSolid;
            if (free)
            {
                return Finish(world, cells, waterworks, (doorX, tread, z), "open walking space");
            }
            cells.Add((doorX, tread + 1, z));
            cells.Add((doorX, tread + 2, z));
        }
        return new DoorApproach(false, $"the cut would be longer than {DoorApproachMaxCells} cells", Array.Empty<(int, int, int)>(), default);
    }

    private const int DoorRampMaxSteps = 3;
    private const int DoorRampMaxSupportDepth = 4;

    private static DoorApproach TryBuildDoorRamp(
        VoxelWorld world,
        int doorX,
        int tread,
        int startZ,
        ShelterWaterworksLayout waterworks,
        List<(int X, int Y, int Z)> digCells)
    {
        var rampBlocks = new List<(int X, int Y, int Z)>();
        int stepsPlaced = 0;
        (int X, int Y, int Z) outsideFoot = default;
        bool landed = false;

        for (int step = 1; step <= DoorRampMaxSteps; step++)
        {
            int stepY = tread - step;
            int stepZ = startZ + (step - 1);

            if (step >= 2)
            {
                // Check if the terrain at stepZ already provides walkable ground at stepY + 1 or stepY.
                if (CanStepOntoGround(world, doorX, stepY + 1, stepZ))
                {
                    outsideFoot = (doorX, stepY + 1, stepZ);
                    landed = true;
                    break;
                }
                if (CanStepOntoGround(world, doorX, stepY, stepZ) &&
                    !world.GetVoxel(doorX, stepY + 3, stepZ).IsSolid)
                {
                    outsideFoot = (doorX, stepY, stepZ);
                    landed = true;
                    break;
                }
            }

            if (InWaterworks(waterworks, doorX, stepZ))
            {
                return Closed($"the waterworks or farm footprint at ({doorX}, {stepZ})");
            }

            Voxel stepCell = world.GetVoxel(doorX, stepY, stepZ);
            if (stepCell.IsFluid) return Closed($"water at ({doorX}, {stepY}, {stepZ})");
            if (stepCell.IsArchitectural) return Closed($"a built voxel at ({doorX}, {stepY}, {stepZ})");
            if (NextToWater(world, doorX, stepY, stepZ)) return Closed($"water next to ({doorX}, {stepY}, {stepZ})");

            // Ensure 2-block standing headroom plus y+3 ascent clearance above the step.
            for (int hy = 1; hy <= 3; hy++)
            {
                Voxel head = world.GetVoxel(doorX, stepY + hy, stepZ);
                if (head.IsFluid) return Closed($"water at ({doorX}, {stepY + hy}, {stepZ})");
                if (head.IsSolid)
                {
                    if (head.IsArchitectural) return Closed($"a built voxel at ({doorX}, {stepY + hy}, {stepZ})");
                    if (NextToWater(world, doorX, stepY + hy, stepZ)) return Closed($"water next to ({doorX}, {stepY + hy}, {stepZ})");
                    digCells.Add((doorX, stepY + hy, stepZ));
                }
            }

            rampBlocks.Add((doorX, stepY, stepZ));

            // Ground the step down to existing solid terrain so the stair has zero floating blocks.
            bool grounded = false;
            for (int d = 1; d <= DoorRampMaxSupportDepth; d++)
            {
                int py = stepY - d;
                Voxel support = world.GetVoxel(doorX, py, stepZ);
                if (support.IsFluid) return Closed($"water at ({doorX}, {py}, {stepZ})");
                if (support.IsSolid)
                {
                    grounded = true;
                    break;
                }
                if (NextToWater(world, doorX, py, stepZ)) return Closed($"water next to ({doorX}, {py}, {stepZ})");
                rampBlocks.Add((doorX, py, stepZ));
            }

            if (!grounded)
            {
                return Closed($"a drop of more than 1 cell at ({doorX}, {startZ}): a walker cannot step back up");
            }

            stepsPlaced++;
        }

        if (!landed)
        {
            int landingZ = startZ + stepsPlaced;
            int lastStepY = tread - stepsPlaced;
            if (CanStepOntoGround(world, doorX, lastStepY, landingZ))
            {
                outsideFoot = (doorX, lastStepY, landingZ);
                landed = true;
            }
            else if (CanStepOntoGround(world, doorX, lastStepY - 1, landingZ) &&
                     !world.GetVoxel(doorX, lastStepY + 2, landingZ).IsSolid)
            {
                outsideFoot = (doorX, lastStepY - 1, landingZ);
                landed = true;
            }
        }

        if (!landed)
        {
            return Closed($"a drop of more than 1 cell at ({doorX}, {startZ}): a walker cannot step back up");
        }

        if (!TryValidateDigCells(world, digCells, waterworks, out List<(int X, int Y, int Z)> dig, out string failReason))
        {
            return Closed(failReason);
        }

        foreach (var c in dig)
        {
            world.SetVoxel(c.X, c.Y, c.Z, Voxel.Air);
        }
        foreach (var b in rampBlocks)
        {
            world.SetVoxel(b.X, b.Y, b.Z, Voxel.CreateArchitectural(MaterialId.RockLimestone));
        }

        return new DoorApproach(true, $"stone stair ramp ({stepsPlaced} steps)", dig, outsideFoot);
    }

    private static bool CanStepOntoGround(VoxelWorld world, int x, int y, int z) =>
        world.GetVoxel(x, y, z).IsSolid &&
        !world.GetVoxel(x, y + 1, z).IsSolid &&
        !world.GetVoxel(x, y + 1, z).IsFluid &&
        !world.GetVoxel(x, y + 2, z).IsSolid &&
        !world.GetVoxel(x, y + 2, z).IsFluid;

    private static bool IsPlannedAir(List<(int X, int Y, int Z)> cells, int x, int y, int z) => cells.Contains((x, y, z));

    private static DoorApproach Finish(VoxelWorld world, List<(int X, int Y, int Z)> cells, ShelterWaterworksLayout w, (int X, int Y, int Z) foot, string reason)
    {
        if (!TryValidateDigCells(world, cells, w, out List<(int X, int Y, int Z)> dig, out string failReason))
        {
            return Closed(failReason);
        }
        foreach (var c in dig) world.SetVoxel(c.X, c.Y, c.Z, Voxel.Air);
        return new DoorApproach(true, reason, dig, foot);
    }

    private static bool TryValidateDigCells(
        VoxelWorld world,
        List<(int X, int Y, int Z)> cells,
        ShelterWaterworksLayout w,
        out List<(int X, int Y, int Z)> dig,
        out string failReason)
    {
        dig = new List<(int X, int Y, int Z)>();
        foreach (var c in cells)
        {
            Voxel v = world.GetVoxel(c.X, c.Y, c.Z);
            if (v.IsFluid) { failReason = $"water at ({c.X}, {c.Y}, {c.Z})"; return false; }
            if (!v.IsSolid) continue;
            if (v.IsArchitectural) { failReason = $"a built voxel at ({c.X}, {c.Y}, {c.Z})"; return false; }
            if (InWaterworks(w, c.X, c.Z)) { failReason = $"the waterworks or farm footprint at ({c.X}, {c.Z})"; return false; }
            if (NextToWater(world, c.X, c.Y, c.Z)) { failReason = $"water next to ({c.X}, {c.Y}, {c.Z})"; return false; }
            dig.Add(c);
        }
        failReason = string.Empty;
        return true;
    }

    private static DoorApproach Closed(string reason) => new(false, reason, Array.Empty<(int, int, int)>(), default);

    private static bool NextToWater(VoxelWorld world, int x, int y, int z) =>
        world.GetVoxel(x + 1, y, z).IsFluid || world.GetVoxel(x - 1, y, z).IsFluid || world.GetVoxel(x, y + 1, z).IsFluid ||
        world.GetVoxel(x, y - 1, z).IsFluid || world.GetVoxel(x, y, z + 1).IsFluid || world.GetVoxel(x, y, z - 1).IsFluid;

    /// <summary>True inside the column footprint of the sluice gate, the dam, the farm or the waterwheel.</summary>
    public static bool InWaterworks(ShelterWaterworksLayout w, int x, int z) =>
        (x >= w.SluiceGateX - 2 && x <= w.SluiceGateX + 2 && z >= w.SluiceGateZ - 3 && z <= w.SluiceGateZ + 3) ||
        (x >= w.DamX && x <= w.DamX + 4 && z >= w.DamZ - 2 && z <= w.DamZ + 2) ||
        (x >= w.FarmX - 3 && x <= w.FarmX + 1 && z >= w.FarmZ - 2 && z <= w.FarmZ + 2) ||
        (x >= w.WaterwheelX - 2 && x <= w.WaterwheelX + 2 && z >= w.WaterwheelZ - 6 && z <= w.WaterwheelZ + 2);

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
        GroundFoundationColumn(world, gateX, surfaceY, gateZ - 1, MaterialId.RockGranite);
        GroundFoundationColumn(world, gateX, surfaceY, gateZ, MaterialId.RockGranite);
        GroundFoundationColumn(world, gateX, surfaceY, gateZ + 1, MaterialId.RockGranite);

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
        GroundFoundationColumn(world, damX, surfaceY, damZ - 1, MaterialId.RockGranite);
        GroundFoundationColumn(world, damX, surfaceY, damZ + 1, MaterialId.RockGranite);

        // 2. Sluice Gate Throat: Bed sill at surfaceY, Bronze gate blade at surfaceY + 1
        world.SetVoxel(damX, surfaceY, damZ, Voxel.CreateArchitectural(MaterialId.RockGranite));
        GroundFoundationColumn(world, damX, surfaceY, damZ, MaterialId.RockGranite);
        world.SetVoxel(damX, surfaceY + 1, damZ, Voxel.CreateArchitectural(MaterialId.MetalBronze));

        // 3. Actuator Bridge & Steel Lift Wheel atop dam crown (surfaceY + 2)
        world.SetVoxel(damX, surfaceY + 2, damZ, Voxel.CreateArchitectural(MaterialId.MetalSteel));

        // 4. Upstream Hydrostatic Reservoir (damX + 1 to damX + 3)
        for (int dx = 1; dx <= 3; dx++)
        {
            world.SetVoxel(damX + dx, surfaceY, damZ, Voxel.CreateArchitectural(MaterialId.RockLimestone));
            GroundFoundationColumn(world, damX + dx, surfaceY, damZ, MaterialId.RockLimestone);
            world.SetVoxel(damX + dx, surfaceY + 1, damZ, Voxel.CreateFluid(MaterialId.LiquidWater, 293, fluidDepth: 7));
        }

        // 5. Downstream Oak Timber Flume Chute (damX - 1 to damX - 3)
        for (int dx = 1; dx <= 3; dx++)
        {
            world.SetVoxel(damX - dx, surfaceY, damZ, Voxel.CreateArchitectural(MaterialId.WoodOak));
            GroundFoundationColumn(world, damX - dx, surfaceY, damZ, MaterialId.RockGranite);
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
                GroundFoundationColumn(world, x, surfaceY, z, MaterialId.RockLimestone);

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
        GroundFoundationColumn(world, wheelCenterX, surfaceY, wheelCenterZ - 1, MaterialId.RockGranite);
        world.SetVoxel(wheelCenterX, surfaceY + 1, wheelCenterZ - 1, Voxel.CreateArchitectural(MaterialId.MetalIron)); // Iron pillow block bearing

        world.SetVoxel(wheelCenterX, surfaceY, wheelCenterZ + 1, Voxel.CreateArchitectural(MaterialId.RockGranite));
        GroundFoundationColumn(world, wheelCenterX, surfaceY, wheelCenterZ + 1, MaterialId.RockGranite);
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
            GroundFoundationColumn(world, wheelCenterX, surfaceY, az, MaterialId.RockGranite);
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
        GroundFoundationColumn(world, wheelCenterX, surfaceY, wheelCenterZ - 5, MaterialId.RockGranite);
        world.SetVoxel(wheelCenterX, surfaceY + 1, wheelCenterZ - 5, Voxel.CreateArchitectural(MaterialId.RockGranite)); // Lower bedstone
        world.SetVoxel(wheelCenterX, surfaceY + 2, wheelCenterZ - 5, Voxel.CreateArchitectural(MaterialId.RockGranite)); // Rotating runner stone with grain eye
    }
}
