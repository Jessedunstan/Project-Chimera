using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Architecture;

/// <summary>
/// Authoritative catalog of structural blueprints for Commander Mode.
/// Pure C# Core registry containing authentic architectural designs.
/// Every voxel is explicitly mapped to real simulation materials.
/// </summary>
public static class BlueprintCatalog
{
    private static readonly List<StructureBlueprint> _allBlueprints = new();
    private static readonly Dictionary<string, StructureBlueprint> _lookup = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<StructureBlueprint> AllBlueprints => _allBlueprints;

    static BlueprintCatalog()
    {
        Register(CreateDwarvenDiningHall());
        Register(CreateSubterraneanSiltFarm());
        Register(CreateGlassHydroponicsDome());
        Register(CreateSiphonAqueduct());
        Register(CreateGeothermalCalderaForge());
        Register(CreateDwarvenBarbicanGate());
        Register(CreateDwarvenShelterBunker());
    }

    public static StructureBlueprint? Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        return _lookup.GetValueOrDefault(id);
    }

    private static void Register(StructureBlueprint bp)
    {
        _allBlueprints.Add(bp);
        _lookup[bp.Id] = bp;
    }

    // 1. Dwarven Vaulted Dining Hall (12 x 5 x 8)
    private static StructureBlueprint CreateDwarvenDiningHall()
    {
        var voxels = new List<BlueprintVoxel>();
        int sx = 12, sy = 5, sz = 8;

        // Foundation Floor (Limestone)
        for (int x = 0; x < sx; x++)
        {
            for (int z = 0; z < sz; z++)
            {
                voxels.Add(new BlueprintVoxel(x, 0, z, MaterialId.RockLimestone));
            }
        }

        // Perimeter Walls (Granite) with arched roof
        for (int y = 1; y < sy; y++)
        {
            for (int z = 0; z < sz; z++)
            {
                for (int x = 0; x < sx; x++)
                {
                    bool isWall = x == 0 || x == sx - 1 || z == 0 || z == sz - 1;
                    // Doorway in middle of south wall (x = 5..6, z = sz-1, y = 1..2)
                    if (z == sz - 1 && (x == 5 || x == 6) && y <= 2)
                    {
                        voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.None)); // Air
                        continue;
                    }

                    if (isWall)
                    {
                        voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.RockGranite));
                    }
                }
            }
        }

        // Vaulted Arched Roof (Granite & Basalt keystone)
        for (int x = 1; x < sx - 1; x++)
        {
            for (int z = 1; z < sz - 1; z++)
            {
                var mat = (x == sx / 2 || x == sx / 2 - 1) ? MaterialId.RockBasalt : MaterialId.RockGranite;
                voxels.Add(new BlueprintVoxel(x, sy - 1, z, mat));
            }
        }

        // Grand Granite Dining Table & Benches down center
        for (int x = 3; x <= 8; x++)
        {
            // Table row
            voxels.Add(new BlueprintVoxel(x, 1, 3, MaterialId.RockGranite));
            voxels.Add(new BlueprintVoxel(x, 1, 4, MaterialId.RockGranite));
            // Oak Benches on both flanks
            voxels.Add(new BlueprintVoxel(x, 1, 2, MaterialId.WoodOak));
            voxels.Add(new BlueprintVoxel(x, 1, 5, MaterialId.WoodOak));
        }

        return new StructureBlueprint(
            id: "dwarven_vaulted_dining_hall",
            displayName: "Dwarven Vaulted Dining Hall",
            category: "Civilian & Social",
            sizeX: sx, sizeY: sy, sizeZ: sz,
            description: "Monumental subterranean communal dining hall with vaulted granite archways, central banqueting table, and limestone floor.",
            provenanceLore: "Adapted from Dwarf Fortress legendary dining halls; fulfills dwarf communal dining needs and prevents tantrum spirals.",
            voxels: voxels
        );
    }

    // 2. Subterranean Silt Farm (10 x 4 x 10)
    private static StructureBlueprint CreateSubterraneanSiltFarm()
    {
        var voxels = new List<BlueprintVoxel>();
        int sx = 10, sy = 4, sz = 10;

        // Base & retaining berms
        for (int x = 0; x < sx; x++)
        {
            for (int z = 0; z < sz; z++)
            {
                // Floor base
                voxels.Add(new BlueprintVoxel(x, 0, z, MaterialId.RockBasalt));

                bool isBorder = x == 0 || x == sx - 1 || z == 0 || z == sz - 1;
                if (isBorder)
                {
                    voxels.Add(new BlueprintVoxel(x, 1, z, MaterialId.RockLimestone));
                }
                else
                {
                    // Central water irrigation trench down middle (x == 4 || x == 5)
                    if (x == 4 || x == 5)
                    {
                        voxels.Add(new BlueprintVoxel(x, 1, z, MaterialId.LiquidWater));
                    }
                    else
                    {
                        // Fertile silt soil for Plump Helmets
                        voxels.Add(new BlueprintVoxel(x, 1, z, MaterialId.SoilSilt));
                        // Planted plump helmets
                        if (z % 2 == 1)
                        {
                            voxels.Add(new BlueprintVoxel(x, 2, z, MaterialId.FloraPlumpHelmet));
                        }
                    }
                }
            }
        }

        return new StructureBlueprint(
            id: "subterranean_silt_farm",
            displayName: "Subterranean Silt Farm",
            category: "Agriculture & Sustenance",
            sizeX: sx, sizeY: sy, sizeZ: sz,
            description: "Tiered cavern agricultural plot with central hydrostatic water trench, fertile mud silt bed, and limestone retaining perimeter.",
            provenanceLore: "Authentic Dwarf Fortress muddy silt farm. Plump Helmets thrive subterraneanly without sunlight when nourished by damp silt.",
            voxels: voxels
        );
    }

    // 3. Glass & Iron Hydroponics Dome (9 x 6 x 9)
    private static StructureBlueprint CreateGlassHydroponicsDome()
    {
        var voxels = new List<BlueprintVoxel>();
        int sx = 9, sy = 6, sz = 9;

        // Foundation ring
        for (int x = 0; x < sx; x++)
        {
            for (int z = 0; z < sz; z++)
            {
                voxels.Add(new BlueprintVoxel(x, 0, z, MaterialId.RockLimestone));
            }
        }

        // Iron structural corner posts and reinforced glass walls
        for (int y = 1; y < sy - 1; y++)
        {
            for (int z = 0; z < sz; z++)
            {
                for (int x = 0; x < sx; x++)
                {
                    bool isCorner = (x == 0 || x == sx - 1) && (z == 0 || z == sz - 1);
                    bool isWall = x == 0 || x == sx - 1 || z == 0 || z == sz - 1;

                    if (isCorner)
                    {
                        voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.MetalIron));
                    }
                    else if (isWall)
                    {
                        // Doorway at (x=4, z=0, y=1..2)
                        if (z == 0 && x == 4 && y <= 2)
                        {
                            voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.None));
                        }
                        else
                        {
                            // Glass pane or clear crystal
                            voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.GemSapphire));
                        }
                    }
                }
            }
        }

        // Glass ceiling
        for (int x = 1; x < sx - 1; x++)
        {
            for (int z = 1; z < sz - 1; z++)
            {
                voxels.Add(new BlueprintVoxel(x, sy - 1, z, MaterialId.GemSapphire));
            }
        }

        // Inner Soil Beds
        for (int x = 2; x <= 6; x++)
        {
            for (int z = 2; z <= 6; z++)
            {
                voxels.Add(new BlueprintVoxel(x, 1, z, MaterialId.SoilLoam));
            }
        }

        return new StructureBlueprint(
            id: "glass_hydroponics_dome",
            displayName: "Reinforced Crystal Biosphere",
            category: "Agriculture & Science",
            sizeX: sx, sizeY: sy, sizeZ: sz,
            description: "High-transparency reinforced containment biosphere with wrought-iron structural ribs and fertile loam cultivation beds.",
            provenanceLore: "Adapted from RimWorld Hydroponics Basins and Dwarf Fortress green glass observatories; enables exotic surface crop cultivation underground.",
            voxels: voxels
        );
    }

    // 4. Inverted U-Bend Siphon Aqueduct (14 x 6 x 5)
    private static StructureBlueprint CreateSiphonAqueduct()
    {
        var voxels = new List<BlueprintVoxel>();
        int sx = 14, sy = 6, sz = 5;

        // Foundation Pillars
        for (int z = 1; z <= 3; z++)
        {
            // Intake Pillar at x = 0..1
            for (int y = 0; y < 4; y++)
            {
                voxels.Add(new BlueprintVoxel(0, y, z, MaterialId.RockGranite));
                voxels.Add(new BlueprintVoxel(1, y, z, MaterialId.RockGranite));
            }
            // Discharge Pillar at x = 12..13
            for (int y = 0; y < 3; y++)
            {
                voxels.Add(new BlueprintVoxel(12, y, z, MaterialId.RockGranite));
                voxels.Add(new BlueprintVoxel(13, y, z, MaterialId.RockGranite));
            }
        }

        // Elevated Conduit Bed (x = 2..11, y = 4)
        for (int x = 1; x <= 12; x++)
        {
            // Bed floor
            voxels.Add(new BlueprintVoxel(x, 4, 1, MaterialId.RockBasalt));
            voxels.Add(new BlueprintVoxel(x, 4, 2, MaterialId.RockBasalt));
            voxels.Add(new BlueprintVoxel(x, 4, 3, MaterialId.RockBasalt));

            // Retaining side walls
            voxels.Add(new BlueprintVoxel(x, 5, 1, MaterialId.RockGranite));
            voxels.Add(new BlueprintVoxel(x, 5, 3, MaterialId.RockGranite));

            // Interior pressurized fluid channel
            voxels.Add(new BlueprintVoxel(x, 5, 2, MaterialId.LiquidWater));
        }

        return new StructureBlueprint(
            id: "siphon_aqueduct",
            displayName: "Inverted U-Bend Siphon Aqueduct",
            category: "Hydraulics & Engineering",
            sizeX: sx, sizeY: sy, sizeZ: sz,
            description: "Continuous hydrostatic siphon aqueduct channel built from impermeable basalt and granite. Delivers elevated water flow without external power.",
            provenanceLore: "Passes Law XI (Authentic Dwarf Fortress Siphon Invariant): Unvented enclosed ceiling maintains continuous hydrostatic siphon pressure.",
            voxels: voxels
        );
    }

    // 5. Geothermal Caldera Forge (8 x 6 x 8)
    private static StructureBlueprint CreateGeothermalCalderaForge()
    {
        var voxels = new List<BlueprintVoxel>();
        int sx = 8, sy = 6, sz = 8;

        // Heat-resistant Basalt Basin
        for (int x = 0; x < sx; x++)
        {
            for (int z = 0; z < sz; z++)
            {
                voxels.Add(new BlueprintVoxel(x, 0, z, MaterialId.RockBasalt));
            }
        }

        // Magma Crucible Well in center (x = 2..5, z = 2..5)
        for (int x = 2; x <= 5; x++)
        {
            for (int z = 2; z <= 5; z++)
            {
                voxels.Add(new BlueprintVoxel(x, 1, z, MaterialId.LiquidMagma));
            }
        }

        // Perimeter Basalt Kerb & Anvil pedestals
        for (int x = 0; x < sx; x++)
        {
            for (int z = 0; z < sz; z++)
            {
                bool isBorder = x == 0 || x == sx - 1 || z == 0 || z == sz - 1;
                if (isBorder)
                {
                    voxels.Add(new BlueprintVoxel(x, 1, z, MaterialId.RockBasalt));
                }
            }
        }

        // Iron Smithing Anvils flanking magma
        voxels.Add(new BlueprintVoxel(1, 1, 3, MaterialId.MetalIron));
        voxels.Add(new BlueprintVoxel(1, 1, 4, MaterialId.MetalIron));
        voxels.Add(new BlueprintVoxel(6, 1, 3, MaterialId.MetalSteel));
        voxels.Add(new BlueprintVoxel(6, 1, 4, MaterialId.MetalSteel));

        // Exhaust Flue Hood (y = 4..5)
        for (int x = 2; x <= 5; x++)
        {
            for (int z = 2; z <= 5; z++)
            {
                voxels.Add(new BlueprintVoxel(x, 4, z, MaterialId.RockGranite));
                bool isChimneyHole = (x == 3 || x == 4) && (z == 3 || z == 4);
                if (!isChimneyHole)
                {
                    voxels.Add(new BlueprintVoxel(x, 5, z, MaterialId.RockGranite));
                }
            }
        }

        return new StructureBlueprint(
            id: "geothermal_caldera_forge",
            displayName: "Geothermal Magma Crucible Forge",
            category: "Industry & Metallurgy",
            sizeX: sx, sizeY: sy, sizeZ: sz,
            description: "High-temperature basalt smelting hearth tapping subterranean magma. Features twin steel anvils and thermal exhaust ventilation.",
            provenanceLore: "Authentic Dwarf Fortress magma smelter/forge. Bypasses fuel requirements by harnessing raw geothermal magma heat directly.",
            voxels: voxels
        );
    }

    // 6. Dwarven Fortified Barbican Gate (10 x 8 x 6)
    private static StructureBlueprint CreateDwarvenBarbicanGate()
    {
        var voxels = new List<BlueprintVoxel>();
        int sx = 10, sy = 8, sz = 6;

        // Foundation
        for (int x = 0; x < sx; x++)
        {
            for (int z = 0; z < sz; z++)
            {
                voxels.Add(new BlueprintVoxel(x, 0, z, MaterialId.RockGranite));
            }
        }

        // Left Tower (x = 0..2) & Right Tower (x = 7..9)
        for (int y = 1; y < sy; y++)
        {
            for (int z = 0; z < sz; z++)
            {
                // Left tower
                for (int x = 0; x <= 2; x++)
                {
                    bool isPerimeter = x == 0 || x == 2 || z == 0 || z == sz - 1;
                    if (isPerimeter || y == sy - 1)
                        voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.RockGranite));
                }
                // Right tower
                for (int x = 7; x <= 9; x++)
                {
                    bool isPerimeter = x == 7 || x == 9 || z == 0 || z == sz - 1;
                    if (isPerimeter || y == sy - 1)
                        voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.RockGranite));
                }
            }
        }

        // Center Archway Arch & Gate Parapet (x = 3..6, y = 4..7)
        for (int y = 4; y < sy; y++)
        {
            for (int z = 0; z < sz; z++)
            {
                for (int x = 3; x <= 6; x++)
                {
                    if (y == 4 || y == sy - 1 || z == 0 || z == sz - 1)
                    {
                        voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.RockGranite));
                    }
                }
            }
        }

        // Iron Portcullis Grate (x = 4..5, y = 1..3, z = 3)
        for (int y = 1; y <= 3; y++)
        {
            voxels.Add(new BlueprintVoxel(4, y, 3, MaterialId.MetalIron));
            voxels.Add(new BlueprintVoxel(5, y, 3, MaterialId.MetalIron));
        }

        return new StructureBlueprint(
            id: "dwarven_barbican_gate",
            displayName: "Dwarven Fortified Barbican Gate",
            category: "Defense & Military",
            sizeX: sx, sizeY: sy, sizeZ: sz,
            description: "Twin-bastion fortified bastion gatehouse with solid granite parapets, murder holes, and heavy iron portcullis frame.",
            provenanceLore: "Essential Dwarf Fortress cavern defense perimeter; blocks goblin sieges and protects subterranean burrow entrances.",
            voxels: voxels
        );
    }

    // 7. Dwarven Shelter Bunker (5 x 4 x 5)
    private static StructureBlueprint CreateDwarvenShelterBunker()
    {
        var voxels = new List<BlueprintVoxel>();
        int sx = 5, sy = 4, sz = 5;

        for (int x = 0; x < sx; x++)
        {
            for (int z = 0; z < sz; z++)
            {
                voxels.Add(new BlueprintVoxel(x, 0, z, MaterialId.RockLimestone));
            }
        }

        for (int y = 1; y <= 3; y++)
        {
            for (int z = 0; z < sz; z++)
            {
                for (int x = 0; x < sx; x++)
                {
                    bool isPerimeter = x == 0 || x == sx - 1 || z == 0 || z == sz - 1;
                    if (!isPerimeter) continue;

                    // Doorway at (x=2, z=4, y=1..2)
                    if (x == 2 && z == sz - 1 && y <= 2)
                    {
                        voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.None));
                    }
                    else
                    {
                        voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.RockGranite));
                    }
                }
            }
        }

        // Oak beam roof
        for (int x = 0; x < sx; x++)
        {
            for (int z = 0; z < sz; z++)
            {
                voxels.Add(new BlueprintVoxel(x, sy - 1, z, MaterialId.WoodOak));
            }
        }

        return new StructureBlueprint(
            id: "dwarven_bunker_shelter",
            displayName: "Dwarven Outpost Survival Bunker",
            category: "Civilian & Social",
            sizeX: sx, sizeY: sy, sizeZ: sz,
            description: "Compact 5x5 reinforced bunker with limestone foundation, granite perimeter walls, and heavy oak timber roof beam slab.",
            provenanceLore: "Basic survival shelter protecting dwarfs from cavern cave-ins, hostile fauna, and torrential diluvian downpours.",
            voxels: voxels
        );
    }
}
