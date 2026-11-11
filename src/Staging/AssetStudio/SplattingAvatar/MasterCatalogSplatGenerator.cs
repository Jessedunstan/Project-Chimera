using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// Authoritative 50-Item Micro-Voxel Model Catalog & Splat Anchor Factory.
/// Covers the complete Dwarf Fortress, Minecraft, and RimWorld mashup arsenal
/// specified in docs/MASTER_ITEM_REGISTRY.md:
/// - Tools (7 items)
/// - Weapons (7 items)
/// - Engineering (6 items)
/// - Prosthetics (6 items)
/// - Alchemy (7 items)
/// - Utility (6 items)
/// - Organics (10 items)
/// - Blocks (4 items)
/// Total = 50 items.
/// </summary>
public static class MasterCatalogSplatGenerator
{
    public enum MasterItemCategory
    {
        Tools,
        Weapons,
        Engineering,
        Prosthetics,
        Alchemy,
        Utility,
        Organics,
        Blocks
    }

    public record MasterItemEntry(
        string Key,
        string DisplayName,
        MasterItemCategory Category,
        MaterialId Material,
        float MassKg,
        float Sharpness,
        float ContactAreaMm2,
        string Lore,
        Func<ToolMicroVoxel[]> VoxelBuilder,
        BlockbenchModelExporter.SocketDefinition GripSocket,
        BlockbenchModelExporter.SocketDefinition SheathSocket,
        BlockbenchModelExporter.SocketDefinition PocketSocket
    );

    private static readonly Dictionary<string, MasterItemEntry> _items = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<MasterItemEntry> _itemList = new(50);

    static MasterCatalogSplatGenerator()
    {
        InitializeRegistry();
    }

    public static IReadOnlyList<MasterItemEntry> AllItems => _itemList;

    public static MasterItemEntry? GetItem(string key) =>
        _items.TryGetValue(key, out var entry) ? entry : null;

    public static MasterItemEntry GetItemByIndex(int index) =>
        _itemList[Math.Clamp(index, 0, _itemList.Count - 1)];

    public static int ItemCount => _itemList.Count;

    /// <summary>
    /// Exports all 50 items as Blockbench .bbmodel JSON files into the specified directory.
    /// </summary>
    public static int ExportAll50Bbmodels(string targetDir)
    {
        if (!Directory.Exists(targetDir))
            Directory.CreateDirectory(targetDir);

        int exported = 0;
        foreach (var item in _itemList)
        {
            var voxels = item.VoxelBuilder();
            string outPath = Path.Combine(targetDir, $"{item.Key}.bbmodel");
            BlockbenchModelExporter.SaveToFile(
                outPath,
                item.Key,
                item.DisplayName,
                voxels,
                item.GripSocket,
                item.SheathSocket,
                item.PocketSocket
            );
            exported++;
        }

        return exported;
    }

    private static void Register(
        string key,
        string displayName,
        MasterItemCategory category,
        MaterialId material,
        float massKg,
        float sharpness,
        float contactAreaMm2,
        string lore,
        Func<ToolMicroVoxel[]> builder,
        Vector3 gripOffset,
        Vector3 sheathOffset,
        Vector3 pocketOffset)
    {
        var grip = new BlockbenchModelExporter.SocketDefinition("GripSocket", gripOffset, Vector3.Zero);
        var sheath = new BlockbenchModelExporter.SocketDefinition("SheathSocket", sheathOffset, new Vector3(0, 0, 15f));
        var pocket = new BlockbenchModelExporter.SocketDefinition("PocketSocket", pocketOffset, Vector3.Zero);

        var entry = new MasterItemEntry(
            key, displayName, category, material, massKg, sharpness, contactAreaMm2, lore, builder,
            grip, sheath, pocket
        );

        _items[key] = entry;
        _itemList.Add(entry);
    }

    private static Func<ToolMicroVoxel[]> BuildFromPixelArt(string key, MaterialId mat, int depthLayers = 2, float voxelSize = 0.010f)
    {
        return () =>
        {
            uint[,] grid = PixelArtRasterizer.GetPixelGrid(key);
            return MicroVoxelExtruder.ExtrudePixelGrid(grid, mat, depthLayers, voxelSize);
        };
    }

    private static void InitializeRegistry()
    {
        // =========================================================================
        // 1. TOOLS (7 items)
        // =========================================================================
        Register("iron_pickaxe", "Forged Iron Pickaxe (Khazalid War-Mattock)", MasterItemCategory.Tools, MaterialId.MetalSteel,
            3.45f, 0.95f, 12.0f, "Khazalid runic war-mattock forged with dark high-carbon steel, inlaid gold runes, and Bog Oak haft.",
            () => DwarvenPickaxeSculptor.BuildMasterDwarvenPickaxe(1.0f), new Vector3(0, -0.08f, 0), new Vector3(0, 0.05f, 0), Vector3.Zero);

        Register("steel_battleaxe", "Dwarven Steel Battleaxe", MasterItemCategory.Tools, MaterialId.MetalSteel,
            3.20f, 0.92f, 32.0f, "Broad crescent-bladed felling axe with HLD neon-gold runic conduit.",
            () => DwarvenBattleaxeSculptor.BuildMasterDwarvenBattleaxe(1.0f), new Vector3(0, -0.10f, 0), new Vector3(0, 0.06f, 0), Vector3.Zero);

        Register("iron_shovel", "Excavation Spade", MasterItemCategory.Tools, MaterialId.MetalIron,
            1.85f, 0.35f, 120.0f, "Curved iron scoop for loam and mud with forged D-handle.",
            BuildFromPixelArt("iron_shovel", MaterialId.MetalIron, 2, 0.011f), new Vector3(0, -0.12f, 0), new Vector3(0, 0.04f, 0), Vector3.Zero);

        Register("surgical_scalpel", "Precision Surgical Scalpel", MasterItemCategory.Tools, MaterialId.MetalSteel,
            0.12f, 1.00f, 3.5f, "Razor-edge blade for tissue layer surgery with cyan UV glint.",
            BuildFromPixelArt("surgical_scalpel", MaterialId.MetalSteel, 1, 0.008f), new Vector3(0, -0.04f, 0), new Vector3(0, 0.02f, 0), Vector3.Zero);

        Register("smithing_hammer", "Bronze Smithing Hammer", MasterItemCategory.Tools, MaterialId.MetalBronze,
            4.10f, 0.05f, 85.0f, "Square-face bronze hammer for metallurgy and bone shattering.",
            () => DwarvenRelicsSculptor.BuildMasterSmithingHammer(), new Vector3(0, -0.09f, 0), new Vector3(0, 0.05f, 0), Vector3.Zero);

        Register("carving_dagger", "Fine Steel Dagger", MasterItemCategory.Tools, MaterialId.MetalSteel,
            0.45f, 0.95f, 8.0f, "Double-edged skinning and carving dirk with winged dragon guard.",
            BuildFromPixelArt("carving_dagger", MaterialId.MetalSteel, 2, 0.009f), new Vector3(0, -0.05f, 0), new Vector3(0, 0.03f, 0), Vector3.Zero);

        Register("fishing_rod", "Deep Lake Fishing Rod", MasterItemCategory.Tools, MaterialId.WoodOak,
            0.65f, 0.10f, 6.0f, "Bamboo pole with braided spider-silk line & barbed bronze hook.",
            BuildFromPixelArt("fishing_rod", MaterialId.WoodOak, 1, 0.012f), new Vector3(0, -0.15f, 0), new Vector3(0, 0, 0), Vector3.Zero);

        // =========================================================================
        // 2. WEAPONS (7 items)
        // =========================================================================
        Register("gladius_sword", "Dwarven Short Sword", MasterItemCategory.Weapons, MaterialId.MetalSteel,
            1.40f, 0.90f, 22.0f, "Classic thrusting gladius with ruby guard and fuller runes.",
            () => DwarvenSwordSculptor.BuildMasterDwarvenSword(isAdamantine: false, 1.0f), new Vector3(0, -0.10f, 0), new Vector3(0, 0.08f, 0), Vector3.Zero);

        Register("iron_spear", "Boar Spear / Pike", MasterItemCategory.Weapons, MaterialId.MetalIron,
            2.10f, 0.88f, 14.0f, "Ash shaft with leaf-shaped iron head & bronze boar lugs.",
            () => DwarvenArmamentSculptor.BuildMasterSpear(1.0f), new Vector3(0, -0.25f, 0), new Vector3(0, 0.10f, 0), Vector3.Zero);

        Register("hunting_crossbow", "Ash Wood Crossbow", MasterItemCategory.Weapons, MaterialId.WoodOak,
            2.80f, 0.90f, 10.0f, "Cranequin crossbow with steel prod & spider-silk string.",
            () => DwarvenArmamentSculptor.BuildMasterCrossbow(), new Vector3(0, -0.08f, 0), new Vector3(0, 0, 0), Vector3.Zero);

        Register("round_shield", "Iron-Rimmed Round Shield", MasterItemCategory.Weapons, MaterialId.WoodOak,
            3.60f, 0.00f, 350.0f, "Quartered oak buckler with forged iron center boss and ward ruby.",
            () => DwarvenArmamentSculptor.BuildMasterRoundShield(), new Vector3(0, 0, -0.05f), new Vector3(0, 0, -0.08f), Vector3.Zero);

        Register("warhammer", "Dwarven Warhammer", MasterItemCategory.Weapons, MaterialId.MetalSteel,
            4.80f, 0.02f, 95.0f, "Heavy forged steel hammer with gold striking studs and energy core.",
            () => DwarvenWarhammerSculptor.BuildMasterDwarvenWarhammer(1.0f), new Vector3(0, -0.12f, 0), new Vector3(0, 0.06f, 0), Vector3.Zero);

        Register("adamantine_blade", "Adamantine Shortsword", MasterItemCategory.Weapons, MaterialId.MetalAdamantine,
            0.35f, 1.80f, 1.2f, "Divine wafer-forged blade with monomolecular edge and blinding cyan radiance.",
            () => DwarvenSwordSculptor.BuildMasterDwarvenSword(isAdamantine: true, 1.0f), new Vector3(0, -0.10f, 0), new Vector3(0, 0.08f, 0), Vector3.Zero);

        Register("quiver_bolts", "Quiver of Iron Bolts", MasterItemCategory.Weapons, MaterialId.MetalIron,
            1.60f, 0.85f, 12.0f, "Leather back quiver with cyan/magenta fletched bolts.",
            BuildFromPixelArt("quiver_bolts", MaterialId.MetalIron, 2, 0.011f), new Vector3(0, -0.10f, 0), new Vector3(0, 0, 0), Vector3.Zero);

        // =========================================================================
        // 3. ENGINEERING & MECHANISMS (6 items)
        // =========================================================================
        Register("clockwork_core", "Clockwork Automaton Core", MasterItemCategory.Engineering, MaterialId.MetalBronze,
            3.80f, 0.05f, 60.0f, "Brass gear cage encasing a resonant magenta soul gem.",
            () => DwarvenRelicsSculptor.BuildClockworkCore(), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("steam_valve", "Steam Boiler Valve", MasterItemCategory.Engineering, MaterialId.MetalBronze,
            5.20f, 0.00f, 110.0f, "Heavy forged bronze wheel regulator valve with cyan pressure core.",
            BuildFromPixelArt("steam_valve", MaterialId.MetalBronze, 2, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("pneumatic_piston", "Pneumatic Steam Piston", MasterItemCategory.Engineering, MaterialId.MetalBronze,
            6.50f, 0.10f, 90.0f, "High-pressure bronze cylinder with polished chrome rod.",
            BuildFromPixelArt("pneumatic_piston", MaterialId.MetalBronze, 2, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("gear_mechanism", "Torsion Gear Assembly", MasterItemCategory.Engineering, MaterialId.MetalBronze,
            2.90f, 0.05f, 70.0f, "Interlocking bronze cogwheel with square axle hub.",
            BuildFromPixelArt("gear_mechanism", MaterialId.MetalBronze, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("firefoam_flask", "Firefoam Alchemical Flask", MasterItemCategory.Engineering, MaterialId.MetalBronze,
            2.40f, 0.00f, 80.0f, "Pressurized brass flask filled with luminescent acid froth.",
            BuildFromPixelArt("firefoam_flask", MaterialId.MetalBronze, 3, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("runic_resonator", "Runic Mood Resonator", MasterItemCategory.Engineering, MaterialId.RockGranite,
            1.80f, 0.10f, 40.0f, "Carved granite housing an electric cyan resonant quartz crystal.",
            BuildFromPixelArt("runic_resonator", MaterialId.RockGranite, 2, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        // =========================================================================
        // 4. PROSTHETICS (6 items)
        // =========================================================================
        Register("ironwood_peg_leg", "Ironwood Peg Leg", MasterItemCategory.Prosthetics, MaterialId.WoodOak,
            2.10f, 0.00f, 110.0f, "Dense ironwood stave with brass thigh cuff & gold ferrule.",
            BuildFromPixelArt("ironwood_peg_leg", MaterialId.WoodOak, 2, 0.011f), new Vector3(0, 0.20f, 0), Vector3.Zero, Vector3.Zero);

        Register("living_branch_hand", "Living Branch Hand", MasterItemCategory.Prosthetics, MaterialId.WoodOak,
            0.85f, 0.10f, 35.0f, "Flexible willow boughs with bioluminescent cyan leaf digits.",
            BuildFromPixelArt("living_branch_hand", MaterialId.WoodOak, 2, 0.010f), new Vector3(0, -0.08f, 0), Vector3.Zero, Vector3.Zero);

        Register("clockwork_arm", "Dwarven Clockwork Arm", MasterItemCategory.Prosthetics, MaterialId.MetalBronze,
            4.60f, 0.15f, 45.0f, "Articulated brass plates, gears & steel piston fingers.",
            BuildFromPixelArt("clockwork_arm", MaterialId.MetalBronze, 2, 0.011f), new Vector3(0, 0.15f, 0), Vector3.Zero, Vector3.Zero);

        Register("clockwork_leg", "Dwarven Clockwork Leg", MasterItemCategory.Prosthetics, MaterialId.MetalBronze,
            5.80f, 0.10f, 75.0f, "Reinforced bronze femur with hydraulic shock absorber.",
            BuildFromPixelArt("clockwork_leg", MaterialId.MetalBronze, 2, 0.011f), new Vector3(0, 0.25f, 0), Vector3.Zero, Vector3.Zero);

        Register("mythril_spine", "Mythril Runic Spine", MasterItemCategory.Prosthetics, MaterialId.MetalSteel,
            1.25f, 0.00f, 30.0f, "Segmented mythril vertebrae with pulsing cyan vigor conduits.",
            BuildFromPixelArt("mythril_spine", MaterialId.MetalSteel, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("dragon_eye_jewel", "Dragon-Eye Jewel", MasterItemCategory.Prosthetics, MaterialId.RockGranite,
            0.15f, 0.00f, 15.0f, "Faceted ruby wyrm eye with thermal infrared slit pupil.",
            BuildFromPixelArt("dragon_eye_jewel", MaterialId.RockGranite, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        // =========================================================================
        // 5. ALCHEMY (7 items)
        // =========================================================================
        Register("herbal_poultice", "Healroot Poultice", MasterItemCategory.Alchemy, MaterialId.FloraPlumpHelmet,
            0.30f, 0.00f, 50.0f, "Linen bandage package wrapped with viridian healroot salve.",
            BuildFromPixelArt("herbal_poultice", MaterialId.FloraPlumpHelmet, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("dwarven_ale", "Hearty Dwarven Ale", MasterItemCategory.Alchemy, MaterialId.SoilSilt,
            0.90f, 0.00f, 65.0f, "Stoneware ale mug with frothy golden foam head.",
            () => DwarvenRelicsSculptor.BuildDwarvenFlagon(), new Vector3(0, -0.04f, 0), Vector3.Zero, Vector3.Zero);

        Register("dreamweed_sachet", "Dreamweed Sachet", MasterItemCategory.Alchemy, MaterialId.FloraSporeCap,
            0.10f, 0.00f, 25.0f, "Purple silk sachet with gold cinch cord.",
            BuildFromPixelArt("dreamweed_sachet", MaterialId.FloraSporeCap, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("moondust_vial", "MoonDust Spirit Vial", MasterItemCategory.Alchemy, MaterialId.RockLimestone,
            0.15f, 0.00f, 15.0f, "Crystal phial containing luminescent silvery spirit lotus dust.",
            BuildFromPixelArt("moondust_vial", MaterialId.RockLimestone, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("cinder_tincture", "Cinder Tincture", MasterItemCategory.Alchemy, MaterialId.MetalBronze,
            0.25f, 0.00f, 20.0f, "Fiery orange elemental fire essence wakefulness brew.",
            BuildFromPixelArt("cinder_tincture", MaterialId.MetalBronze, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("berserker_draught", "Berserker War Draught", MasterItemCategory.Alchemy, MaterialId.Bone,
            0.60f, 0.00f, 35.0f, "Carved drinking horn brim-full with crimson rage elixir.",
            BuildFromPixelArt("berserker_draught", MaterialId.Bone, 2, 0.011f), new Vector3(0, -0.05f, 0), Vector3.Zero, Vector3.Zero);

        Register("troll_salve", "Troll Salve Pot", MasterItemCategory.Alchemy, MaterialId.RockLimestone,
            0.45f, 0.00f, 30.0f, "Alabaster pot of regenerative green troll marrow.",
            BuildFromPixelArt("troll_salve", MaterialId.RockLimestone, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        // =========================================================================
        // 6. UTILITY (6 items)
        // =========================================================================
        Register("safety_torch", "Miner's Safety Torch", MasterItemCategory.Utility, MaterialId.WoodOak,
            0.85f, 0.00f, 45.0f, "Caged iron Davy lantern with radiant inner solar flame.",
            BuildFromPixelArt("safety_torch", MaterialId.WoodOak, 2, 0.011f), new Vector3(0, -0.10f, 0), Vector3.Zero, Vector3.Zero);

        Register("soul_lantern", "Soul Soil Lantern", MasterItemCategory.Utility, MaterialId.MetalIron,
            1.40f, 0.00f, 60.0f, "Wrought iron lantern radiating cold azure soul flame.",
            () => DwarvenRelicsSculptor.BuildSoulLantern(), new Vector3(0, -0.08f, 0), Vector3.Zero, Vector3.Zero);

        Register("bio_scanner", "Diagnostic Bio-Scanner", MasterItemCategory.Utility, MaterialId.MetalSteel,
            0.65f, 0.00f, 30.0f, "Hexagonal handheld scanner with electric cyan telemetry readout.",
            BuildFromPixelArt("bio_scanner", MaterialId.MetalSteel, 2, 0.010f), new Vector3(0, -0.05f, 0), Vector3.Zero, Vector3.Zero);

        Register("water_bucket", "Iron Banded Water Bucket", MasterItemCategory.Utility, MaterialId.MetalIron,
            2.20f, 0.00f, 180.0f, "Oak staves with forged iron hoops carrying 1000L pressurized fluid.",
            BuildFromPixelArt("water_bucket", MaterialId.MetalIron, 3, 0.011f), new Vector3(0, 0.08f, 0), Vector3.Zero, Vector3.Zero);

        Register("magma_crucible", "Volcanic Magma Crucible", MasterItemCategory.Utility, MaterialId.RockBasalt,
            4.50f, 0.00f, 200.0f, "Refractory basalt vessel holding 1450K molten magma.",
            BuildFromPixelArt("magma_crucible", MaterialId.RockBasalt, 3, 0.011f), new Vector3(0, 0.08f, 0), Vector3.Zero, Vector3.Zero);

        Register("backpack", "Expedition Rucksack", MasterItemCategory.Utility, MaterialId.WoodOak,
            1.80f, 0.00f, 250.0f, "Heavy canvas pack with brass buckles and top bedroll.",
            BuildFromPixelArt("backpack", MaterialId.WoodOak, 3, 0.012f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        // =========================================================================
        // 7. ORGANICS & GIBS (10 items)
        // =========================================================================
        Register("plump_helmet", "Plump Helmet Mushroom", MasterItemCategory.Organics, MaterialId.FloraPlumpHelmet,
            0.35f, 0.00f, 65.0f, "Deep violet subterranean fungus with glowing cyan spore pores.",
            BuildFromPixelArt("plump_helmet", MaterialId.FloraPlumpHelmet, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("pig_tail", "Pig Tail Textile Stalk", MasterItemCategory.Organics, MaterialId.FloraSporeCap,
            0.25f, 0.00f, 30.0f, "Curly cave crop woven into dwarven garments.",
            BuildFromPixelArt("pig_tail", MaterialId.FloraSporeCap, 1, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("sweet_pod", "Sweet Pod Bulb", MasterItemCategory.Organics, MaterialId.FloraPlumpHelmet,
            0.40f, 0.00f, 45.0f, "Purple bulb crop processed into dwarven sugar.",
            BuildFromPixelArt("sweet_pod", MaterialId.FloraPlumpHelmet, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("healroot_plant", "Wild Healroot Specimen", MasterItemCategory.Organics, MaterialId.FloraPlumpHelmet,
            0.50f, 0.00f, 40.0f, "Emerald medicinal plant with serrated leaves and white bloom.",
            BuildFromPixelArt("healroot_plant", MaterialId.FloraPlumpHelmet, 2, 0.010f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("severed_ear", "Severed Humanoid Ear", MasterItemCategory.Organics, MaterialId.Bone,
            0.05f, 0.00f, 15.0f, "Cartilage trophy showing bloodied root and slider morphing.",
            BuildFromPixelArt("severed_ear", MaterialId.Bone, 2, 0.009f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("extracted_tooth", "Extracted Canine Tooth", MasterItemCategory.Organics, MaterialId.Bone,
            0.02f, 0.40f, 4.0f, "Calcified enamel tooth gib with red root pulp.",
            BuildFromPixelArt("extracted_tooth", MaterialId.Bone, 2, 0.008f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("creature_bone", "Animal Tibia Bone", MasterItemCategory.Organics, MaterialId.Bone,
            0.85f, 0.15f, 40.0f, "Dense calcified tibia bone for scrimshaw and needle carving.",
            BuildFromPixelArt("creature_bone", MaterialId.Bone, 2, 0.011f), new Vector3(0, -0.06f, 0), Vector3.Zero, Vector3.Zero);

        Register("cave_wheat", "Cave Wheat Sheaf", MasterItemCategory.Organics, MaterialId.FloraSporeCap,
            0.45f, 0.00f, 50.0f, "Golden subterranean brewing cereal crop.",
            BuildFromPixelArt("cave_wheat", MaterialId.FloraSporeCap, 1, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("mushroom_stew", "Cave Mushroom Stew", MasterItemCategory.Organics, MaterialId.WoodOak,
            0.55f, 0.00f, 85.0f, "Steaming wooden bowl with purple plump helmet broth and cyan morsels.",
            BuildFromPixelArt("mushroom_stew", MaterialId.WoodOak, 3, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("dwarf_bread", "Hardtack Dwarf Bread", MasterItemCategory.Organics, MaterialId.SoilSilt,
            0.95f, 0.05f, 90.0f, "Dense golden hardtack dwarven ration loaf.",
            BuildFromPixelArt("dwarf_bread", MaterialId.SoilSilt, 3, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        // =========================================================================
        // 8. BLOCKS & MINERALS (4 items)
        // =========================================================================
        Register("granite_block", "Granite Voxel Block", MasterItemCategory.Blocks, MaterialId.RockGranite,
            27.0f, 0.10f, 400.0f, "Chiseled 1m solid granite cube with high compressive strength.",
            BuildFromPixelArt("granite_block", MaterialId.RockGranite, 3, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("basalt_block", "Basalt Voxel Block", MasterItemCategory.Blocks, MaterialId.RockBasalt,
            29.5f, 0.12f, 400.0f, "Dark volcanic extrusive basalt rock lining magma chambers.",
            BuildFromPixelArt("basalt_block", MaterialId.RockBasalt, 3, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("limestone_block", "Limestone Voxel Block", MasterItemCategory.Blocks, MaterialId.RockLimestone,
            24.0f, 0.05f, 400.0f, "Sedimentary calcium carbonate cavern rock used as smelting flux.",
            BuildFromPixelArt("limestone_block", MaterialId.RockLimestone, 3, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);

        Register("adamantine_wafer", "Adamantine Wafer", MasterItemCategory.Blocks, MaterialId.MetalAdamantine,
            0.50f, 1.00f, 150.0f, "Legendary divine metal wafer mined at the gates of the Underworld.",
            BuildFromPixelArt("adamantine_wafer", MaterialId.MetalAdamantine, 1, 0.011f), Vector3.Zero, Vector3.Zero, Vector3.Zero);
    }

    // =========================================================================
    // PROCEDURAL MICRO-VOXEL BUILDERS (Discrete, Hue-Shifted, Law X Compliant)
    // =========================================================================

    private static ToolMicroVoxel[] BuildPickaxe()
    {
        var voxels = new List<ToolMicroVoxel>(32);
        const float vs = 0.015f; // 15mm voxel
        // Haft (Ash wood)
        for (int y = -6; y <= 3; y++)
        {
            uint col = (y % 2 == 0) ? 0xFFA66D38 : 0xFF7A4820;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), col, MaterialId.WoodOak, (byte)(y < -3 ? 0x04 : 0x00)));
        }
        // Head (Forged Steel Pick)
        for (int x = -4; x <= 4; x++)
        {
            uint col = (Math.Abs(x) == 4) ? 0xFFD8E6F5 : 0xFF5C687E;
            byte flags = (byte)((Math.Abs(x) == 4) ? 0x01 : 0x00);
            voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 4 * vs, 0), new Vector3(vs, vs, vs), col, MaterialId.MetalIron, flags));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBattleaxe()
    {
        var voxels = new List<ToolMicroVoxel>(80);
        const float vs = 0.014f;
        // Haft (Ash Wood with leather wrapping and bronze pommel)
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -7 * vs, 0), new Vector3(vs * 1.4f, vs, vs * 1.4f), 0xFFB8823B, MaterialId.MetalBronze, 0x04));
        for (int y = -6; y <= 4; y++)
        {
            uint col = (y < -2) ? ((y % 2 == 0) ? 0xFF8B4513 : 0xFF522608) : 0xFFA66D38;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), col, MaterialId.WoodOak, 0));
        }
        // Iron Socket Collar
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 3 * vs, 0), new Vector3(vs * 1.5f, vs * 2.2f, vs * 1.5f), 0xFF3C4452, MaterialId.MetalSteel, 0));
        // Crescent Blades (Left and Right felling beards)
        for (int dir = -1; dir <= 1; dir += 2)
        {
            for (int y = 1; y <= 5; y++)
            {
                float xBase = dir * vs * 1.2f;
                voxels.Add(new ToolMicroVoxel(new Vector3(xBase, y * vs, 0), new Vector3(vs, vs, vs * 0.8f), 0xFF5C687E, MaterialId.MetalSteel, 0));
                voxels.Add(new ToolMicroVoxel(new Vector3(xBase + dir * vs, y * vs, 0), new Vector3(vs, vs, vs * 0.6f), 0xFF9DAFC7, MaterialId.MetalSteel, 0x02));
                // Sharp outer edge
                if (y >= 2 && y <= 4)
                {
                    voxels.Add(new ToolMicroVoxel(new Vector3(xBase + dir * vs * 2f, y * vs, 0), new Vector3(vs, vs, vs * 0.3f), 0xFFD8E6F5, MaterialId.MetalSteel, 0x01));
                }
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildShovel()
    {
        var voxels = new List<ToolMicroVoxel>(28);
        const float vs = 0.015f;
        for (int y = -6; y <= 2; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), 0xFFA66D38, MaterialId.WoodOak, 0));
        for (int x = -1; x <= 1; x++)
        {
            for (int y = 3; y <= 5; y++)
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, y * vs, 0), new Vector3(vs, vs, vs), 0xFF5C687E, MaterialId.MetalIron, (byte)(y == 5 ? 0x01 : 0x00)));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildScalpel()
    {
        var voxels = new List<ToolMicroVoxel>(16);
        const float vs = 0.008f;
        for (int y = -4; y <= 0; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), 0xFF3C4452, MaterialId.MetalSteel, 0x04));
        for (int y = 1; y <= 4; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 0.5f, vs, vs), 0xFFD8E6F5, MaterialId.MetalSteel, 0x01));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildHammer()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        const float vs = 0.016f;
        for (int y = -5; y <= 2; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), 0xFFA66D38, MaterialId.WoodOak, 0));
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -1; z <= 1; z++)
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 3 * vs, z * vs), new Vector3(vs, vs, vs), 0xFFB8823B, MaterialId.MetalBronze, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildDagger()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        const float vs = 0.012f;
        for (int y = -3; y <= -1; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), 0xFF8B4513, MaterialId.WoodOak, 0x04));
        for (int x = -1; x <= 1; x++)
            voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, 0), new Vector3(vs, vs, vs), 0xFFB87333, MaterialId.MetalBronze, 0));
        for (int y = 1; y <= 4; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), 0xFFD8E6F5, MaterialId.MetalSteel, 0x01));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildFishingRod()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        const float vs = 0.018f;
        for (int i = 0; i < 10; i++)
            voxels.Add(new ToolMicroVoxel(new Vector3(i * vs * 0.4f, (i - 5) * vs, 0), new Vector3(vs * 0.8f, vs, vs * 0.8f), 0xFFD49A58, MaterialId.WoodOak, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSword()
    {
        var voxels = new List<ToolMicroVoxel>(70);
        const float vs = 0.014f;
        // Spherical Pommel (Brass counterweight)
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -5 * vs, 0), new Vector3(vs * 1.5f, vs * 1.5f, vs * 1.5f), 0xFFB87333, MaterialId.MetalBronze, 0x04));
        // Fluted Grip (Wrapped Dark Saddle Leather)
        for (int y = -4; y <= -1; y++)
        {
            uint col = (y % 2 == 0) ? 0xFF522608 : 0xFF8B4513;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 1.1f, vs, vs * 1.1f), col, MaterialId.WoodOak, 0x04));
        }
        // Crossguard (Forged Bronze with Quillons)
        for (int x = -3; x <= 3; x++)
        {
            uint col = (Math.Abs(x) == 3) ? 0xFFE5B368 : 0xFFB8823B;
            voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, 0), new Vector3(vs, vs * 0.8f, vs * 1.2f), col, MaterialId.MetalBronze, 0));
        }
        // Double-Edged Blade with Central Fuller & Diamond Cross-Section
        for (int y = 1; y <= 10; y++)
        {
            float width = (y >= 9) ? vs * 0.8f : vs * 1.6f;
            float thickness = (y >= 9) ? vs * 0.3f : vs * 0.6f;
            uint bladeCol = (y == 10) ? 0xFFD8E6F5 : ((y % 2 == 0) ? 0xFF5C687E : 0xFF9DAFC7);
            byte flags = (byte)((y == 10) ? 0x01 : 0x02);
            // Center ridge / fuller
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(width * 0.5f, vs, thickness), 0xFF3C4452, MaterialId.MetalSteel, 0));
            // Beveled cutting edges
            voxels.Add(new ToolMicroVoxel(new Vector3(-width * 0.45f, y * vs, 0), new Vector3(width * 0.45f, vs, thickness * 0.6f), bladeCol, MaterialId.MetalSteel, flags));
            voxels.Add(new ToolMicroVoxel(new Vector3(width * 0.45f, y * vs, 0), new Vector3(width * 0.45f, vs, thickness * 0.6f), bladeCol, MaterialId.MetalSteel, flags));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSpear()
    {
        var voxels = new List<ToolMicroVoxel>(26);
        const float vs = 0.02f;
        for (int y = -8; y <= 3; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 0.6f, vs, vs * 0.6f), 0xFFA66D38, MaterialId.WoodOak, 0));
        for (int y = 4; y <= 6; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs * 0.5f), 0xFFD8E6F5, MaterialId.MetalIron, (byte)(y == 6 ? 0x01 : 0x02)));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildCrossbow()
    {
        var voxels = new List<ToolMicroVoxel>(30);
        const float vs = 0.015f;
        for (int z = -4; z <= 2; z++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, 0, z * vs), new Vector3(vs, vs, vs), 0xFFA66D38, MaterialId.WoodOak, 0));
        for (int x = -4; x <= 4; x++)
            voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, 2 * vs), new Vector3(vs, vs, vs), 0xFF5C687E, MaterialId.MetalIron, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildShield()
    {
        var voxels = new List<ToolMicroVoxel>(36);
        const float vs = 0.02f;
        for (int x = -2; x <= 2; x++)
        {
            for (int y = -2; y <= 2; y++)
            {
                bool isRim = Math.Abs(x) == 2 || Math.Abs(y) == 2;
                bool isBoss = x == 0 && y == 0;
                uint col = isBoss ? 0xFFD8E6F5 : (isRim ? 0xFF3C4452 : 0xFFA66D38);
                MaterialId mat = isRim || isBoss ? MaterialId.MetalIron : MaterialId.WoodOak;
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, y * vs, 0), new Vector3(vs, vs, vs * 0.5f), col, mat, 0));
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildWarhammer()
    {
        var voxels = new List<ToolMicroVoxel>(32);
        const float vs = 0.016f;
        for (int y = -6; y <= 2; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), 0xFFA66D38, MaterialId.WoodOak, 0));
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -1; z <= 1; z++)
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 3 * vs, z * vs), new Vector3(vs, vs, vs), 0xFF3C4452, MaterialId.MetalSteel, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildAdamantineBlade()
    {
        var voxels = new List<ToolMicroVoxel>(30);
        const float vs = 0.015f;
        for (int y = -3; y <= -1; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), 0xFF22262E, MaterialId.MetalSteel, 0x04));
        for (int x = -1; x <= 1; x++)
            voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, 0), new Vector3(vs, vs, vs), 0xFF00E5FF, MaterialId.MetalAdamantine, 0));
        for (int y = 1; y <= 8; y++)
        {
            uint col = (y == 8) ? 0xFFE0FFFF : 0xFF00BCD4;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs * 0.4f), col, MaterialId.MetalAdamantine, (byte)(y == 8 ? 0x01 : 0x02)));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildQuiver()
    {
        var voxels = new List<ToolMicroVoxel>(24);
        const float vs = 0.018f;
        for (int y = -4; y <= 1; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 1.5f, vs, vs), 0xFF8B4513, MaterialId.WoodOak, 0));
        for (int i = -1; i <= 1; i++)
            voxels.Add(new ToolMicroVoxel(new Vector3(i * vs * 0.5f, 2 * vs, 0), new Vector3(vs * 0.4f, vs, vs * 0.4f), 0xFF3C4452, MaterialId.MetalIron, 0x01));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildClockworkCore()
    {
        var voxels = new List<ToolMicroVoxel>(27);
        const float vs = 0.018f;
        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    bool isCenter = (x == 0 && y == 0 && z == 0);
                    uint col = isCenter ? 0xFF00E5FF : 0xFFB8823B;
                    MaterialId mat = isCenter ? MaterialId.RockGranite : MaterialId.MetalBronze;
                    voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, y * vs, z * vs), new Vector3(vs, vs, vs), col, mat, 0));
                }
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSteamValve()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        const float vs = 0.016f;
        // Central axle
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0, 0), new Vector3(vs, vs * 2, vs), 0xFFB8823B, MaterialId.MetalBronze, 0));
        // Wheel rim
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.PI / 4f;
            float x = MathF.Cos(angle) * vs * 2f;
            float z = MathF.Sin(angle) * vs * 2f;
            voxels.Add(new ToolMicroVoxel(new Vector3(x, vs, z), new Vector3(vs, vs * 0.5f, vs), 0xFFE5B368, MaterialId.MetalBronze, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildPiston()
    {
        var voxels = new List<ToolMicroVoxel>(24);
        const float vs = 0.015f;
        for (int y = -3; y <= 1; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 1.5f, vs, vs * 1.5f), 0xFFB8823B, MaterialId.MetalBronze, 0));
        for (int y = 2; y <= 5; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 0.8f, vs, vs * 0.8f), 0xFF9DAFC7, MaterialId.MetalSteel, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildGear()
    {
        var voxels = new List<ToolMicroVoxel>(21);
        const float vs = 0.016f;
        // Hub
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0, 0), new Vector3(vs * 1.5f, vs * 0.5f, vs * 1.5f), 0xFFB8823B, MaterialId.MetalBronze, 0));
        // Cogs
        int[] dx = { 2, -2, 0, 0, 1, -1, 1, -1 };
        int[] dz = { 0, 0, 2, -2, 1, 1, -1, -1 };
        for (int i = 0; i < 8; i++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(dx[i] * vs, 0, dz[i] * vs), new Vector3(vs, vs * 0.5f, vs), 0xFFE5B368, MaterialId.MetalBronze, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildFlask()
    {
        var voxels = new List<ToolMicroVoxel>(24);
        const float vs = 0.015f;
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, -vs, z * vs), new Vector3(vs, vs * 1.5f, vs), 0xFFB8823B, MaterialId.MetalBronze, 0));
            }
        }
        voxels.Add(new ToolMicroVoxel(new Vector3(0, vs, 0), new Vector3(vs * 0.6f, vs, vs * 0.6f), 0xFFE5B368, MaterialId.MetalBronze, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildResonator()
    {
        var voxels = new List<ToolMicroVoxel>(18);
        const float vs = 0.015f;
        // Crystal
        for (int y = -1; y <= 2; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), 0xFFE040FB, MaterialId.RockGranite, 0));
        // Cradle
        for (int x = -1; x <= 1; x += 2)
            voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, 0), new Vector3(vs * 0.5f, vs * 2f, vs * 0.5f), 0xFFB8823B, MaterialId.MetalBronze, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildPegLeg()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        const float vs = 0.02f;
        for (int y = -5; y <= 2; y++)
        {
            uint col = (y == -5) ? 0xFFB8823B : (y >= 1 ? 0xFF8B4513 : 0xFFA66D38);
            MaterialId mat = (y == -5) ? MaterialId.MetalBronze : MaterialId.WoodOak;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), col, mat, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBranchHand()
    {
        var voxels = new List<ToolMicroVoxel>(22);
        const float vs = 0.012f;
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0, 0), new Vector3(vs * 2, vs * 1.5f, vs), 0xFFA66D38, MaterialId.WoodOak, 0));
        for (int f = -2; f <= 2; f++)
            voxels.Add(new ToolMicroVoxel(new Vector3(f * vs * 0.6f, vs * 2, 0), new Vector3(vs * 0.5f, vs * 1.5f, vs * 0.5f), 0xFF4CAF50, MaterialId.WoodOak, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildClockworkArm()
    {
        var voxels = new List<ToolMicroVoxel>(28);
        const float vs = 0.018f;
        for (int y = -4; y <= 3; y++)
        {
            uint col = (y == 0) ? 0xFFE5B368 : 0xFFB8823B;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 1.2f, vs, vs * 1.2f), col, MaterialId.MetalBronze, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildClockworkLeg()
    {
        var voxels = new List<ToolMicroVoxel>(30);
        const float vs = 0.02f;
        for (int y = -5; y <= 4; y++)
        {
            uint col = (y == -1) ? 0xFF9DAFC7 : 0xFFB8823B;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 1.4f, vs, vs * 1.4f), col, MaterialId.MetalBronze, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildMythrilSpine()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        const float vs = 0.016f;
        for (int y = -5; y <= 4; y++)
        {
            uint col = (y % 2 == 0) ? 0xFF00E5FF : 0xFFD8E6F5;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 1.2f, vs * 0.8f, vs * 0.8f), col, MaterialId.MetalSteel, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildDragonEye()
    {
        var voxels = new List<ToolMicroVoxel>(18);
        const float vs = 0.012f;
        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                bool isSlit = (x == 0);
                uint col = isSlit ? 0xFF000000 : 0xFFFF1744;
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, y * vs, 0), new Vector3(vs, vs, vs), col, MaterialId.RockGranite, 0));
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildPoultice()
    {
        var voxels = new List<ToolMicroVoxel>(16);
        const float vs = 0.015f;
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -1; z <= 1; z++)
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, z * vs), new Vector3(vs, vs * 0.6f, vs), 0xFF43A047, MaterialId.FloraPlumpHelmet, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildAleMug()
    {
        var voxels = new List<ToolMicroVoxel>(24);
        const float vs = 0.016f;
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, -vs, z * vs), new Vector3(vs, vs, vs), 0xFF795548, MaterialId.SoilSilt, 0));
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, z * vs), new Vector3(vs, vs, vs), (x == 0 && z == 0) ? 0xFFFFD54F : 0xFF795548, MaterialId.SoilSilt, 0));
            }
        }
        // Handle
        voxels.Add(new ToolMicroVoxel(new Vector3(vs * 1.5f, 0, 0), new Vector3(vs * 0.5f, vs * 1.5f, vs * 0.5f), 0xFF795548, MaterialId.SoilSilt, 0x04));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSachet()
    {
        var voxels = new List<ToolMicroVoxel>(14);
        const float vs = 0.014f;
        for (int x = -1; x <= 1; x++)
            voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, 0), new Vector3(vs, vs * 1.2f, vs), 0xFF8D6E63, MaterialId.FloraSporeCap, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildVial(uint fluidColor)
    {
        var voxels = new List<ToolMicroVoxel>(18);
        const float vs = 0.012f;
        for (int y = -2; y <= 1; y++)
        {
            uint col = (y <= 0) ? fluidColor : 0xFFECEFF1;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 1.5f, vs, vs * 1.5f), col, MaterialId.RockLimestone, 0));
        }
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 2 * vs, 0), new Vector3(vs * 0.8f, vs * 0.8f, vs * 0.8f), 0xFF8D6E63, MaterialId.WoodOak, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildDrinkingHorn()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        const float vs = 0.016f;
        for (int i = 0; i < 7; i++)
        {
            float x = i * vs * 0.35f;
            float y = (i - 3) * vs;
            voxels.Add(new ToolMicroVoxel(new Vector3(x, y, 0), new Vector3(vs * (1.2f - i * 0.1f), vs, vs), 0xFFF5F5DC, MaterialId.Bone, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildPot(uint pasteColor)
    {
        var voxels = new List<ToolMicroVoxel>(20);
        const float vs = 0.016f;
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, z * vs), new Vector3(vs, vs, vs), pasteColor, MaterialId.RockLimestone, 0));
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildTorch()
    {
        var voxels = new List<ToolMicroVoxel>(24);
        const float vs = 0.018f;
        for (int y = -5; y <= 1; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 0.8f, vs, vs * 0.8f), 0xFFA66D38, MaterialId.WoodOak, 0));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 2 * vs, 0), new Vector3(vs, vs, vs), 0xFFFF6D00, MaterialId.WoodOak, 0));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 3 * vs, 0), new Vector3(vs * 0.7f, vs, vs * 0.7f), 0xFFFFD600, MaterialId.WoodOak, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildLantern()
    {
        var voxels = new List<ToolMicroVoxel>(28);
        const float vs = 0.016f;
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                bool isCenter = (x == 0 && z == 0);
                uint col = isCenter ? 0xFF00E5FF : 0xFF263238;
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, z * vs), new Vector3(vs, vs * 1.5f, vs), col, MaterialId.MetalIron, 0));
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBioScanner()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        const float vs = 0.015f;
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -vs, 0), new Vector3(vs, vs * 2, vs), 0xFF37474F, MaterialId.MetalSteel, 0x04));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, vs, 0), new Vector3(vs * 2, vs * 0.5f, vs * 2), 0xFF00E676, MaterialId.MetalSteel, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBucket(uint liquidColor)
    {
        var voxels = new List<ToolMicroVoxel>(26);
        const float vs = 0.02f;
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                bool isCenter = (x == 0 && z == 0);
                uint col = isCenter ? liquidColor : 0xFFA66D38;
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, z * vs), new Vector3(vs, vs * 1.2f, vs), col, MaterialId.WoodOak, 0));
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBackpack()
    {
        var voxels = new List<ToolMicroVoxel>(32);
        const float vs = 0.02f;
        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, y * vs, 0), new Vector3(vs, vs, vs * 1.4f), 0xFF6D4C41, MaterialId.WoodOak, 0));
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildMushroom()
    {
        var voxels = new List<ToolMicroVoxel>(22);
        const float vs = 0.016f;
        // Stipe (White stalk)
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -vs, 0), new Vector3(vs, vs * 1.5f, vs), 0xFFEEEEEE, MaterialId.FloraPlumpHelmet, 0));
        // Pileus (Plump purple cap)
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -1; z <= 1; z++)
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, vs, z * vs), new Vector3(vs, vs, vs), 0xFF6A1B9A, MaterialId.FloraPlumpHelmet, 0));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildPlantStalk(uint plantColor)
    {
        var voxels = new List<ToolMicroVoxel>(18);
        const float vs = 0.016f;
        for (int y = -3; y <= 3; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 0.6f, vs, vs * 0.6f), plantColor, MaterialId.FloraSporeCap, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBulb(uint bulbColor)
    {
        var voxels = new List<ToolMicroVoxel>(20);
        const float vs = 0.018f;
        for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs * 0.7f, 0, z * vs * 0.7f), new Vector3(vs, vs * 1.2f, vs), bulbColor, MaterialId.FloraPlumpHelmet, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildEarGib()
    {
        var voxels = new List<ToolMicroVoxel>(12);
        const float vs = 0.010f;
        for (int y = -2; y <= 2; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs * 0.8f, vs, vs * 1.4f), 0xFFCF9A7B, MaterialId.Bone, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildToothGib()
    {
        var voxels = new List<ToolMicroVoxel>(10);
        const float vs = 0.008f;
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -vs, 0), new Vector3(vs * 0.8f, vs * 1.5f, vs * 0.8f), 0xFFFFF9C4, MaterialId.Bone, 0));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, vs, 0), new Vector3(vs, vs, vs), 0xFFFFFFFF, MaterialId.Bone, 0x01));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBone()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        const float vs = 0.016f;
        for (int y = -4; y <= 4; y++)
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * vs, 0), new Vector3(vs, vs, vs), 0xFFF5F5DC, MaterialId.Bone, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildStewBowl()
    {
        var voxels = new List<ToolMicroVoxel>(24);
        const float vs = 0.016f;
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                uint col = (x == 0 && z == 0) ? 0xFF8D6E63 : 0xFFA66D38;
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, z * vs), new Vector3(vs, vs, vs), col, MaterialId.WoodOak, 0));
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildLoaf()
    {
        var voxels = new List<ToolMicroVoxel>(22);
        const float vs = 0.018f;
        for (int x = -2; x <= 2; x++)
            voxels.Add(new ToolMicroVoxel(new Vector3(x * vs * 0.8f, 0, 0), new Vector3(vs, vs * 0.8f, vs * 1.2f), 0xFF8D6E63, MaterialId.SoilSilt, 0));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildVoxelBlock(uint blockColor, MaterialId mat)
    {
        var voxels = new List<ToolMicroVoxel>(27);
        const float vs = 0.025f; // Chiseled micro-cube
        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, y * vs, z * vs), new Vector3(vs, vs, vs), blockColor, mat, 0));
                }
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildWafer()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        const float vs = 0.02f;
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(x * vs, 0, z * vs), new Vector3(vs, vs * 0.25f, vs), 0xFF00E5FF, MaterialId.MetalAdamantine, 0x02));
            }
        }
        return voxels.ToArray();
    }
}
