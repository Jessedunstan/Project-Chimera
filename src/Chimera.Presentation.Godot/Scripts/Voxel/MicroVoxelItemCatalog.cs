using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Vector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Authoritative 3D micro-voxel relic/weapon blueprint synthesized for procedural creation myth spheres.
/// Carries discrete micro-voxel topology and Law X hue-shifted surface parameters.
/// </summary>
public readonly record struct MicroVoxelBlueprint(
    MythSphereKind Sphere,
    uint Seed,
    string ArchetypeName,
    ToolMicroVoxel[] Voxels,
    MaterialId PrimaryMaterial,
    uint PrimaryColorRgba,
    uint AccentColorRgba,
    float Metallic,
    float Roughness,
    float EmissionStrength
);

/// <summary>
/// Master Micro-Voxel Item & Weapon Registry.
/// Houses discrete 3D micro-voxel models and physical simulation parameters for all items
/// across Dwarf Fortress, Minecraft, and RimWorld mashup domains:
/// - Tools & Mining (Pickaxes, Axes, Shovels, Scalpels, Hammers, Daggers)
/// - Weapons & Defense (Swords, Spears, Crossbows, Shields)
/// - Lighting & Fluid Containment (Torches, Scanners, Buckets, Crucibles)
/// - Organics & DF Gibs (Plump Helmets, Severed Ears, Bones, Cave Wheat, Meat)
/// - Voxel Blocks & Minerals (Granite, Basalt, Limestone, Adamantine Wafer)
/// 
/// Strictly obeys Law X (Pixel-Theory, Hue-Shifted Color Ramps, Discrete Micro-Voxels).
/// Fully bridges Presentation to Authoritative Chimera.Core SimItemInstanceRecords (Law I).
/// </summary>
public static class MicroVoxelItemCatalog
{
    public enum ItemCategory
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

    public record ItemDefinition(
        string Key,
        string DisplayName,
        ItemCategory Category,
        MaterialId Material,
        float MassKg,
        float Sharpness, // 0.0 (blunt) to 1.0 (razor)
        float ContactAreaMm2,
        float YieldKpa,
        string Description,
        Func<ToolMicroVoxel[]> VoxelBuilder,
        string Provenance = "DF / MC",
        string EraLore = "",
        SimItemArchetypeId ArchetypeId = SimItemArchetypeId.None
    )
    {
        /// <summary>
        /// Instantiates an authoritative unmanaged SimItemInstanceRecord in Chimera.Core.
        /// Binds discrete unique InstanceId, ownership claims, and causal wear tracking.
        /// </summary>
        public SimItemInstanceRecord CreateSimInstance(
            ulong ownerEntityId = 0,
            ulong crafterEntityId = 0,
            SimItemQuality quality = SimItemQuality.Standard,
            ulong microTick = 0)
        {
            return SimItemOwnershipEngine.CreateInstance(
                archetype: ArchetypeId,
                material: Material,
                crafterEntityId: crafterEntityId,
                ownerEntityId: ownerEntityId,
                quality: quality,
                baseMassKg: MassKg,
                baseSharpness: Sharpness,
                baseContactAreaMm2: ContactAreaMm2,
                microTick: microTick
            );
        }
    }

    private static readonly Dictionary<string, ItemDefinition> _registry = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ArrayMesh> _meshCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Material?> _pbrMatCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<ItemDefinition> _allList = new();

    static MicroVoxelItemCatalog()
    {
        RegisterAll();
    }

    public static IReadOnlyList<ItemDefinition> AllItems => _allList;

    public static ItemDefinition? Get(string key)
    {
        if (_registry.TryGetValue(key, out var def))
            return def;

        // Common abbreviation alias fallback
        string alias = key switch
        {
            "pickaxe" => "iron_pickaxe",
            "scalpel" => "surgical_scalpel",
            "scanner" => "bestiary_lens",
            "torch" => "safety_torch",
            "battleaxe" => "steel_battleaxe",
            "crossbow" => "hunting_crossbow",
            "shield" => "round_shield",
            "feed" => "plump_helmet",
            "mask" => "spore_gas_mask",
            "gas_mask" => "spore_gas_mask",
            "silt_block" => "granite_block",
            _ => key
        };

        return _registry.TryGetValue(alias, out def) ? def : null;
    }

    public static ArrayMesh GetMesh(string key)
    {
        if (_meshCache.TryGetValue(key, out var cachedMesh))
            return cachedMesh;

        if (Cc0PbrAssetLibrary.TryGetItemMesh(key, out var cc0Mesh, out var cc0Mat) && cc0Mesh != null)
        {
            _meshCache[key] = cc0Mesh;
            _pbrMatCache[key] = cc0Mat;
            return cc0Mesh;
        }

        var def = Get(key);
        if (def == null)
            def = _allList[0];

        var voxels = def.VoxelBuilder();
        var mesh = VoxelToolMeshBuilder.BuildMesh(voxels);
        _meshCache[key] = mesh;
        return mesh;
    }

    public static Material? GetMaterial(string key)
    {
        if (_pbrMatCache.TryGetValue(key, out var mat))
            return mat;
        GetMesh(key);
        return _pbrMatCache.GetValueOrDefault(key);
    }

    public static SimItemArchetypeId ResolveArchetype(string key) => key switch
    {
        "iron_pickaxe" => SimItemArchetypeId.IronPickaxe,
        "steel_battleaxe" => SimItemArchetypeId.SteelBattleaxe,
        "iron_shovel" => SimItemArchetypeId.ExcavationSpade,
        "surgical_scalpel" => SimItemArchetypeId.SurgicalScalpel,
        "smithing_hammer" => SimItemArchetypeId.SmithingHammer,
        "carving_dagger" => SimItemArchetypeId.CarvingDagger,
        "fishing_rod" => SimItemArchetypeId.FishingRod,
        "gladius_sword" => SimItemArchetypeId.GladiusSword,
        "iron_spear" => SimItemArchetypeId.IronSpear,
        "hunting_crossbow" => SimItemArchetypeId.HuntingCrossbow,
        "round_shield" => SimItemArchetypeId.RoundShield,
        "warhammer" => SimItemArchetypeId.DwarvenWarhammer,
        "adamantine_blade" => SimItemArchetypeId.AdamantineBlade,
        "quiver_bolts" => SimItemArchetypeId.QuiverOfBolts,
        "clockwork_core" => SimItemArchetypeId.ClockworkAutomatonCore,
        "steam_valve" => SimItemArchetypeId.SteamBoilerPressureValve,
        "pneumatic_piston" => SimItemArchetypeId.PneumaticSteamPiston,
        "gear_mechanism" => SimItemArchetypeId.TorsionGearAssembly,
        "firefoam_flask" => SimItemArchetypeId.FirefoamAlchemicalFlask,
        "runic_resonator" => SimItemArchetypeId.RunicMoodResonator,
        "ironwood_peg_leg" => SimItemArchetypeId.IronwoodPegLeg,
        "living_branch_hand" => SimItemArchetypeId.LivingBranchHand,
        "clockwork_arm" => SimItemArchetypeId.DwarvenClockworkArm,
        "clockwork_leg" => SimItemArchetypeId.DwarvenClockworkLeg,
        "mythril_spine" => SimItemArchetypeId.MythrilRunicSpine,
        "dragon_eye_jewel" => SimItemArchetypeId.DragonEyeJewel,
        "herbal_poultice" => SimItemArchetypeId.HealrootHerbalPoultice,
        "dwarven_ale" => SimItemArchetypeId.HeartyDwarvenAle,
        "dreamweed_sachet" => SimItemArchetypeId.DreamweedHerbSachet,
        "moondust_vial" => SimItemArchetypeId.MoonDustSpiritVial,
        "cinder_tincture" => SimItemArchetypeId.CinderTincture,
        "berserker_draught" => SimItemArchetypeId.BerserkerWarDraught,
        "troll_salve" => SimItemArchetypeId.TrollSalvePot,
        "safety_torch" => SimItemArchetypeId.MinersSafetyTorch,
        "soul_lantern" => SimItemArchetypeId.SoulSoilLantern,
        "bestiary_lens" => SimItemArchetypeId.BestiaryLoreLens,
        "water_bucket" => SimItemArchetypeId.IronBandedWaterBucket,
        "magma_crucible" => SimItemArchetypeId.VolcanicMagmaCrucible,
        "backpack" => SimItemArchetypeId.ExpeditionRucksack,
        "plump_helmet" => SimItemArchetypeId.PlumpHelmetMushroom,
        "pig_tail" => SimItemArchetypeId.PigTailTextileStalk,
        "cave_wheat" => SimItemArchetypeId.CaveWheatSheaf,
        "sweet_pod" => SimItemArchetypeId.SweetPodBulb,
        "healroot_plant" => SimItemArchetypeId.WildHealrootSpecimen,
        "severed_ear" => SimItemArchetypeId.SeveredHumanoidEar,
        "extracted_tooth" => SimItemArchetypeId.ExtractedCanineTooth,
        "creature_bone" => SimItemArchetypeId.AnimalTibiaBone,
        "mushroom_stew" => SimItemArchetypeId.CaveMushroomStew,
        "dwarf_bread" => SimItemArchetypeId.HardtackDwarfBread,
        "spore_pod" => SimItemArchetypeId.BioluminescentSporePod,
        "raw_meat" => SimItemArchetypeId.RawFleshMorsel,
        "granite_block" => SimItemArchetypeId.GraniteVoxelBlock,
        "basalt_block" => SimItemArchetypeId.BasaltVoxelBlock,
        "limestone_block" => SimItemArchetypeId.LimestoneVoxelBlock,
        "adamantine_wafer" => SimItemArchetypeId.AdamantineWafer,
        "spore_gas_mask" => SimItemArchetypeId.SporeFilterGasMask,
        "runic_spring_bucket" => SimItemArchetypeId.RunicSpringBucket,
        "shattered_spire_shard" => SimItemArchetypeId.ShatteredSpireShard,
        "dwarven_wine" => SimItemArchetypeId.DwarvenWine,
        "dwarven_beer" => SimItemArchetypeId.DwarvenBeer,
        "dwarven_rum" => SimItemArchetypeId.DwarvenRum,
        "crafted_artifact" => SimItemArchetypeId.CraftedArtifact,
        "timber_wood_log" => SimItemArchetypeId.TimberWoodLog,
        "rough_gemstone" => SimItemArchetypeId.RoughGemstone,
        "cut_gemstone" => SimItemArchetypeId.CutGemstone,
        "forged_metal_ingot" => SimItemArchetypeId.ForgedMetalIngot,
        "woven_cloth_roll" => SimItemArchetypeId.WovenClothRoll,
        "chitin_shell_plate" => SimItemArchetypeId.ChitinShellPlate,
        "dried_sea_fish" => SimItemArchetypeId.DriedSeaFish,
        "diver_air_bladder" => SimItemArchetypeId.DiverAirBladder,
        "ember_heart_amulet" => SimItemArchetypeId.EmberHeartAmulet,
        "runestone" => SimItemArchetypeId.Runestone,
        _ => SimItemArchetypeId.None
    };

    /// <summary>
    /// The item kind of a hotbar key. Some hotbar keys are short names ("torch") of a catalog item ("safety_torch").
    /// A hotbar key with no item kind (the silt block) gives None.
    /// </summary>
    public static SimItemArchetypeId ResolveHotbarArchetype(string hotbarKey) => ResolveArchetype(hotbarKey switch
    {
        "pickaxe" => "iron_pickaxe",
        "scalpel" => "surgical_scalpel",
        "scanner" => "bestiary_lens",
        "torch" => "safety_torch",
        "feed" => "plump_helmet",
        "battleaxe" => "steel_battleaxe",
        "crossbow" => "hunting_crossbow",
        "shield" => "round_shield",
        _ => hotbarKey
    });

    private static void Register(ItemDefinition item)
    {
        if (item.ArchetypeId == SimItemArchetypeId.None)
        {
            var resolved = ResolveArchetype(item.Key);
            item = item with { ArchetypeId = resolved };
        }

        // Automatically bind to unified Master Aesthetic Engine (HLD + BG2) & MicroVoxelExtruder when no custom builder was supplied
        if (item.VoxelBuilder == null)
        {
            var masterEntry = MasterCatalogSplatGenerator.GetItem(item.Key);
            if (masterEntry != null)
            {
                item = item with { VoxelBuilder = masterEntry.VoxelBuilder };
            }
            else
            {
                item = item with
                {
                    VoxelBuilder = () => MicroVoxelExtruder.ExtrudePixelGrid(
                        PixelArtRasterizer.GetPixelGrid(item.Key),
                        item.Material,
                        depthLayers: 2,
                        voxelSize: 0.010f)
                };
            }
        }

        _registry[item.Key] = item;
        _allList.Add(item);
    }

    private static void RegisterAll()
    {
        // =========================================================================
        // 1. MINING & HAND TOOLS (DF / MC)
        // =========================================================================
        Register(new ItemDefinition(
            "iron_pickaxe", "Forged Iron Pickaxe", ItemCategory.Tools, MaterialId.MetalIron,
            2.45f, 0.85f, 18.0f, 4800f,
            "Dual-beaked high-carbon iron pickaxe. Strikes granite and basalt fracture tensors.",
            () => VoxelToolModelGenerator.BuildAuthenticVoxelPickaxe(1.0f),
            "DF / MC", "Standard dwarven mining implement with pick-face and chisel beak."
        ));

        Register(new ItemDefinition(
            "steel_battleaxe", "Dwarven Steel Battleaxe", ItemCategory.Tools, MaterialId.MetalSteel,
            3.20f, 0.92f, 32.0f, 6400f,
            "Broad crescent-bladed dwarven felling axe. High rotational shear and cleaving force.",
            BuildBattleaxe,
            "DF", "Forged in magma-fired crucible furnaces for timber felling and combat."
        ));

        Register(new ItemDefinition(
            "iron_shovel", "Excavation Spade", ItemCategory.Tools, MaterialId.MetalIron,
            1.85f, 0.35f, 120.0f, 2400f,
            "Curved iron spade scoop. High scoop volume for mud silt, loose loam, and gravel.",
            BuildShovel,
            "MC", "Essential earthmoving spade for digging irrigation canals and loamy beds."
        ));

        Register(new ItemDefinition(
            "surgical_scalpel", "Precision Surgical Scalpel", ItemCategory.Tools, MaterialId.MetalSteel,
            0.12f, 1.00f, 3.5f, 8500f,
            "Fine surgical razor blade. Precision dissection of unmanaged DF anatomical tissue layers.",
            BuildScalpel,
            "DF", "Chief medical dwarf instrument for suturing and delicate limb amputations."
        ));

        Register(new ItemDefinition(
            "smithing_hammer", "Bronze Smithing Hammer", ItemCategory.Tools, MaterialId.MetalBronze,
            4.10f, 0.05f, 85.0f, 5200f,
            "Heavy cast bronze square-face hammer. Bludgeons bone and delivers concussive shockwaves.",
            () => VoxelToolModelGenerator.BuildAuthenticVoxelSledgehammer(),
            "DF", "Dense smithing hammer used at magma forges to shape hot ingots."
        ));

        Register(new ItemDefinition(
            "carving_dagger", "Fine Steel Dagger", ItemCategory.Tools, MaterialId.MetalSteel,
            0.45f, 0.95f, 8.0f, 7200f,
            "Double-edged steel dirk with leather wrapped grip. Rapid thrusts and carcass skinning.",
            BuildDagger,
            "DF / MC", "Hunter's sidearm for field skinning and close-quarters cavern defense."
        ));

        Register(new ItemDefinition(
            "fishing_rod", "Deep Lake Fishing Rod", ItemCategory.Tools, MaterialId.WoodOak,
            0.65f, 0.10f, 6.0f, 1200f,
            "Flexible bamboo rod with braided spider-silk line and barbed iron fishhook.",
            BuildFishingRod,
            "MC", "Used to catch cave fish and blind subterranean crayfish in subterranean lakes."
        ));

        // =========================================================================
        // 2. WEAPONS & DEFENSE (DF / RimWorld)
        // =========================================================================
        Register(new ItemDefinition(
            "gladius_sword", "Dwarven Short Sword (Gladius)", ItemCategory.Weapons, MaterialId.MetalSteel,
            1.40f, 0.90f, 22.0f, 6800f,
            "Classic short thrusting sword. Ideal for vaulted stone caverns and subterranean melee.",
            BuildSword,
            "DF", "Standard infantry sword engineered for confined crawlways and shield walls."
        ));

        Register(new ItemDefinition(
            "iron_spear", "Boar Spear / Pike", ItemCategory.Weapons, MaterialId.MetalIron,
            2.10f, 0.88f, 14.0f, 5400f,
            "Ash wood shaft tipped with leaf-shaped iron head and cross-lugs. Impales fauna.",
            BuildSpear,
            "DF", "Long reach piercing weapon designed to keep troglodytes and cave crocs at bay."
        ));

        Register(new ItemDefinition(
            "hunting_crossbow", "Ash Wood Crossbow", ItemCategory.Weapons, MaterialId.WoodOak,
            2.80f, 0.90f, 10.0f, 3200f,
            "Dwarven cranequin crossbow. Fires ballistic iron bolts that pierce leather and chitin.",
            BuildCrossbow,
            "DF", "High-tension cranequin firing heavy square-quarreled steel bolts."
        ));

        Register(new ItemDefinition(
            "round_shield", "Iron-Rimmed Round Shield", ItemCategory.Weapons, MaterialId.WoodOak,
            3.60f, 0.00f, 350.0f, 4200f,
            "Oak plank buckler with forged iron center boss and protective rim. Deflects blows.",
            BuildShield,
            "DF / MC", "Sturdy oak buckler capable of deflecting cave-in debris and projectile darts."
        ));

        Register(new ItemDefinition(
            "warhammer", "Dwarven Warhammer", ItemCategory.Weapons, MaterialId.MetalSteel,
            4.80f, 0.02f, 95.0f, 6200f,
            "Massive forged steel hammer. Shatters armor and transmits shockwaves into internal organs.",
            BuildWarhammer,
            "DF", "Favored anti-armor weapon of fortress champions against bronze colossi."
        ));

        Register(new ItemDefinition(
            "adamantine_blade", "Adamantine Shortsword", ItemCategory.Weapons, MaterialId.MetalAdamantine,
            0.35f, 1.80f, 1.2f, 98000f,
            "Divine wafer-forged sword. Practically weightless with a razor-honed runic edge.",
            BuildAdamantineBlade,
            "DF", "Spun from raw adamantine wafers. Slices through steel breastplates like silk."
        ));

        Register(new ItemDefinition(
            "quiver_bolts", "Quiver of Iron Bolts", ItemCategory.Weapons, MaterialId.MetalIron,
            1.60f, 0.85f, 12.0f, 4800f,
            "Leather back quiver loaded with twenty forged iron bolts with fletched vanes.",
            BuildQuiver,
            "DF", "Carried by fortress marksdwarves to reload cranequin crossbows."
        ));

        // =========================================================================
        // 3. DWARVEN ENGINEERING & MECHANISMS (RimWorld Automata Adapted to Lore)
        // =========================================================================
        Register(new ItemDefinition(
            "clockwork_core", "Clockwork Automaton Core", ItemCategory.Engineering, MaterialId.MetalBronze,
            3.80f, 0.05f, 60.0f, 5400f,
            "Intricate brass gear cage housing a resonant soul-gem. Powers autonomous dwarven golems.",
            BuildClockworkCore,
            "RimWorld", "Dwarven high-fantasy adaptation of the Mechanoid Subcore. Uses brass cogs and soul gems."
        ));

        Register(new ItemDefinition(
            "steam_valve", "Steam Boiler Pressure Valve", ItemCategory.Engineering, MaterialId.MetalBronze,
            5.20f, 0.00f, 110.0f, 5800f,
            "Heavy forged bronze wheel valve. Regulates geothermal steam pressure and geyser pressure-wheels.",
            BuildSteamValve,
            "RimWorld / DF", "Replaces high-tech thermal generator components with era-appropriate steam engineering."
        ));

        Register(new ItemDefinition(
            "pneumatic_piston", "Pneumatic Steam Piston", ItemCategory.Engineering, MaterialId.MetalBronze,
            6.50f, 0.10f, 90.0f, 6200f,
            "High-pressure bronze actuator cylinder. Converts geothermal steam thrust into mechanical work.",
            BuildPneumaticPiston,
            "RimWorld", "Dwarven steam-driven brass actuator restoring full steamcraft utility."
        ));

        Register(new ItemDefinition(
            "gear_mechanism", "Torsion Gear Assembly", ItemCategory.Engineering, MaterialId.MetalBronze,
            2.90f, 0.05f, 70.0f, 4800f,
            "Interlocking cast bronze cogwheels. The fundamental mechanical unit for levers and bridges.",
            BuildGearMechanism,
            "DF", "Classic DF mechanism component used to link levers to floodgates and drawbridges."
        ));

        Register(new ItemDefinition(
            "firefoam_flask", "Firefoam Alchemical Flask", ItemCategory.Engineering, MaterialId.MetalBronze,
            2.40f, 0.00f, 80.0f, 3200f,
            "Pressurized canister filled with alchemical fire-suppressing foam. Extinguishes magma flares.",
            BuildFirefoamFlask,
            "RimWorld", "Replaces modern Firefoam Popper with a pressurized brass alchemical flask."
        ));

        Register(new ItemDefinition(
            "runic_resonator", "Runic Mood Resonator", ItemCategory.Engineering, MaterialId.RockGranite,
            1.80f, 0.10f, 40.0f, 4200f,
            "Chiseled crystalline quartz core mounted in copper coils. Emits calming mental harmonics.",
            BuildRunicResonator,
            "RimWorld", "Replaces Psychic Harmonizer / Emanator with an etched quartz resonance emitter."
        ));

        // =========================================================================
        // 4. RUNIC PROSTHETICS & GRAFTS (RimWorld Bionics Adapted to Lore)
        // =========================================================================
        Register(new ItemDefinition(
            "ironwood_peg_leg", "Ironwood Peg Leg", ItemCategory.Prosthetics, MaterialId.WoodOak,
            2.10f, 0.00f, 110.0f, 1800f,
            "Dense subterranean ironwood stave with bronze ferrule and padded leather thigh cuff.",
            BuildIronwoodPegLeg,
            "RimWorld", "Natural wood prosthetic replacing amputated limbs with 60% movement efficiency."
        ));

        Register(new ItemDefinition(
            "living_branch_hand", "Living Branch Hand", ItemCategory.Prosthetics, MaterialId.WoodOak,
            0.85f, 0.10f, 35.0f, 1600f,
            "Articulated willow branch digits bound with living sinew. Flexes and grasps naturally.",
            BuildLivingBranchHand,
            "RimWorld", "Nature-bound wood hand graft offering 60% fine manipulation."
        ));

        Register(new ItemDefinition(
            "clockwork_arm", "Dwarven Clockwork Arm", ItemCategory.Prosthetics, MaterialId.MetalBronze,
            4.60f, 0.15f, 45.0f, 5600f,
            "Masterwork brass prosthesis with internal clockwork gears and steam-piston fingers.",
            BuildClockworkArm,
            "RimWorld", "Masterwork brass clockwork arm restoring full anatomical manipulation."
        ));

        Register(new ItemDefinition(
            "clockwork_leg", "Dwarven Clockwork Leg", ItemCategory.Prosthetics, MaterialId.MetalBronze,
            5.80f, 0.10f, 75.0f, 5900f,
            "Reinforced bronze leg assembly with articulated ankle shock damper and pneumatic stride.",
            BuildClockworkLeg,
            "RimWorld", "Masterwork brass clockwork leg restoring full locomotive stride."
        ));

        Register(new ItemDefinition(
            "mythril_spine", "Mythril Runic Spine", ItemCategory.Prosthetics, MaterialId.MetalSteel,
            1.25f, 0.00f, 30.0f, 8500f,
            "Segmented mythril vertebrae etched with cyan endurance runes. Cures somatic paralysis.",
            BuildMythrilSpine,
            "RimWorld", "Runic mythril spine restoring 115% spinal resilience through dwarven smithcraft."
        ));

        Register(new ItemDefinition(
            "dragon_eye_jewel", "Dragon-Eye Jewel", ItemCategory.Prosthetics, MaterialId.RockGranite,
            0.15f, 0.00f, 15.0f, 9200f,
            "Faceted ruby wyrm jewel with vertical iris slit. Grants thermal vision in pitch-black caverns.",
            BuildDragonEyeJewel,
            "RimWorld", "Mystical wyrm-jewel ocular graft granting sharp cavern sight (+35% sight)."
        ));

        // =========================================================================
        // 5. ALCHEMICAL SUBSTANCES & BREWS (RimWorld Drugs Adapted to Lore)
        // =========================================================================
        Register(new ItemDefinition(
            "herbal_poultice", "Healroot Herbal Poultice", ItemCategory.Alchemy, MaterialId.FloraPlumpHelmet,
            0.30f, 0.00f, 50.0f, 150f,
            "Macerated wild healroot paste wrapped in clean linen. Prevents wound infection.",
            BuildHerbalPoultice,
            "RimWorld", "Adapts RimWorld Herbal Medicine into an authentic medieval-fantasy poultice."
        ));

        Register(new ItemDefinition(
            "dwarven_ale", "Hearty Dwarven Ale", ItemCategory.Alchemy, MaterialId.SoilSilt,
            0.90f, 0.00f, 65.0f, 400f,
            "Dark fermented cave malt ale topped with thick white foam. Boosts dwarf morale and courage.",
            BuildDwarvenAle,
            "DF / RimWorld", "Replaces modern alcohol with authentic Dwarven cavern ale (+15 Joy)."
        ));

        Register(new ItemDefinition(
            "dreamweed_sachet", "Dreamweed Herb Sachet", ItemCategory.Alchemy, MaterialId.FloraSporeCap,
            0.10f, 0.00f, 25.0f, 80f,
            "Woven burlap sachet filled with dried euphoric cave moss. Smoked to soothe anxiety.",
            BuildDreamweedSachet,
            "RimWorld", "Adapts RimWorld Smokeleaf into an era-appropriate herbal smoking sachet."
        ));

        Register(new ItemDefinition(
            "moondust_vial", "MoonDust Spirit Vial", ItemCategory.Alchemy, MaterialId.RockLimestone,
            0.15f, 0.00f, 15.0f, 350f,
            "Crystalline phial of glistening luminescent cave lotus dust. Sharpens focus and joy.",
            BuildMoonDustVial,
            "RimWorld", "Adapts RimWorld Psychite into refined subterranean spirit pollen."
        ));

        Register(new ItemDefinition(
            "cinder_tincture", "Cinder Tincture", ItemCategory.Alchemy, MaterialId.MetalBronze,
            0.25f, 0.00f, 20.0f, 500f,
            "Flask of glowing orange elemental magma essence. Banishes drowsiness for 24 hours.",
            BuildCinderTincture,
            "RimWorld", "Adapts RimWorld WakeUp into a stamina-boosting elemental fire tincture."
        ));

        Register(new ItemDefinition(
            "berserker_draught", "Berserker War Draught", ItemCategory.Alchemy, MaterialId.Bone,
            0.60f, 0.00f, 35.0f, 850f,
            "Carved bone drinking horn filled with bubbling crimson root brew. Eliminates pain perception.",
            BuildBerserkerDraught,
            "RimWorld", "Adapts RimWorld Go-Juice into an ancient berserker war draught (-80% pain)."
        ));

        Register(new ItemDefinition(
            "troll_salve", "Troll Salve Pot", ItemCategory.Alchemy, MaterialId.RockLimestone,
            0.45f, 0.00f, 30.0f, 650f,
            "Alabaster jar of translucent green troll myocardium marrow. Closes lacerations instantly.",
            BuildTrollSalve,
            "RimWorld", "Adapts RimWorld Glitterworld Medicine into rare regenerating troll salve."
        ));

        // =========================================================================
        // 6. LIGHTING, UTILITY & CONTAINERS (DF / MC)
        // =========================================================================
        Register(new ItemDefinition(
            "safety_torch", "Miner's Safety Torch", ItemCategory.Utility, MaterialId.WoodOak,
            0.85f, 0.00f, 45.0f, 600f,
            "Wrought iron caged lantern. Tilts in airflow drafts and snuffs in toxic Choke Damp.",
            BuildTorch,
            "DF / MC", "Standard subterranean lantern with wire gauze mesh preventing damp flareups."
        ));

        Register(new ItemDefinition(
            "soul_lantern", "Soul Soil Lantern", ItemCategory.Utility, MaterialId.MetalIron,
            1.40f, 0.00f, 60.0f, 1800f,
            "Forged iron lantern burning azure soul essence. Repels nocturnal subterranean predators.",
            BuildSoulLantern,
            "MC", "Authentic Minecraft soul lantern casting chilling azure bioluminescence."
        ));

        Register(new ItemDefinition(
            "bestiary_lens", "Bestiary Lore-Lens", ItemCategory.Utility, MaterialId.MetalSteel,
            0.65f, 0.00f, 30.0f, 4500f,
            "Runic sight-lens. Evaluates creature tissue wounds, vitality, and somatic traits.",
            BuildBestiaryLoreLens,
            "RW", "Runic optical inspection lens evaluating anatomical layer wounds."
        ));

        Register(new ItemDefinition(
            "water_bucket", "Iron Banded Water Bucket", ItemCategory.Utility, MaterialId.MetalIron,
            2.20f, 0.00f, 180.0f, 1800f,
            "Heavy wooden bucket with forged iron hoops. Transports 12L finite fluid.",
            BuildWaterBucket,
            "MC / DF", "Transports finite 12L water or silt mud to fill reservoir tanks."
        ));

        Register(new ItemDefinition(
            "runic_spring_bucket", "Runic Spring Bucket", ItemCategory.Utility, MaterialId.MetalSteel,
            3.80f, 0.00f, 220.0f, 5400f,
            "Steel bucket inscribed with Rune of Endless Spring. Siphons atmospheric moisture into fresh water via mana.",
            BuildWaterBucket,
            "DF / Arcane", "Endless spring transducer for deep cavern expeditions without surface water sources."
        ));

        Register(new ItemDefinition(
            "magma_crucible", "Volcanic Magma Crucible", ItemCategory.Utility, MaterialId.RockBasalt,
            4.50f, 0.00f, 200.0f, 6200f,
            "Refractory basalt vessel. Safely holds molten 1450K basalt lava without thermal melting.",
            BuildMagmaCrucible,
            "DF", "Essential metallurgy ladle for tapping subterranean magma tubes."
        ));

        Register(new ItemDefinition(
            "backpack", "Expedition Rucksack", ItemCategory.Utility, MaterialId.WoodOak,
            1.80f, 0.00f, 250.0f, 1200f,
            "Heavy oilcloth and leather rucksack with brass buckles and top-mounted wool bedroll.",
            BuildBackpack,
            "DF / MC", "Expands avatar inventory capacity with external strapping loops."
        ));

        // =========================================================================
        // 7. ORGANICS, FLORA & DF SEVERED GIBS
        // =========================================================================
        Register(new ItemDefinition(
            "plump_helmet", "Plump Helmet Mushroom", ItemCategory.Organics, MaterialId.FloraPlumpHelmet,
            0.35f, 0.00f, 65.0f, 120f,
            "Dwarf Fortress staple subterranean fungus. Edible raw or brewed into Dwarven Wine.",
            BuildPlumpHelmet,
            "DF", "Thick purple subterranean edible mushroom grown in dark silt beds."
        ));

        Register(new ItemDefinition(
            "pig_tail", "Pig Tail Textile Stalk", ItemCategory.Organics, MaterialId.FloraSporeCap,
            0.25f, 0.00f, 30.0f, 90f,
            "Fibrous cave crop with curly plumes. Woven into durable dwarven cloth and garments.",
            BuildPigTail,
            "DF", "Subterranean textile crop providing thread, cloth, and paper."
        ));

        Register(new ItemDefinition(
            "cave_wheat", "Cave Wheat Sheaf", ItemCategory.Organics, MaterialId.FloraSporeCap,
            0.45f, 0.00f, 50.0f, 80f,
            "Golden subterranean cereal crop. Grown on mud silt floors to brew dwarven beer.",
            BuildCaveWheat,
            "DF", "Stalk cereal harvested to mill dwarven flour and brew cave beer."
        ));

        Register(new ItemDefinition(
            "sweet_pod", "Sweet Pod Bulb", ItemCategory.Organics, MaterialId.FloraPlumpHelmet,
            0.40f, 0.00f, 45.0f, 110f,
            "Bulbous crimson root vegetable. Extracted into sweet dwarven syrup and sugar candy.",
            BuildSweetPod,
            "DF", "Subterranean cash crop processed into dwarven sugar and syrup."
        ));

        Register(new ItemDefinition(
            "healroot_plant", "Wild Healroot Specimen", ItemCategory.Organics, MaterialId.FloraPlumpHelmet,
            0.50f, 0.00f, 40.0f, 140f,
            "Hardy slow-growing medicinal wild root dug from fertile cavern loam banks.",
            BuildHealrootPlant,
            "RimWorld", "Raw medicinal tuber providing the active component for herbal medicine."
        ));

        Register(new ItemDefinition(
            "severed_ear", "Severed Humanoid Ear (Gib)", ItemCategory.Organics, MaterialId.Bone,
            0.05f, 0.00f, 15.0f, 45f,
            "Severed external cartilage trophy. Displays slider morph ear elongation and flare.",
            BuildSeveredEar,
            "DF", "Amputated anatomical gib showing authentic ear cartilage topology."
        ));

        Register(new ItemDefinition(
            "extracted_tooth", "Extracted Canine Tooth (Gib)", ItemCategory.Organics, MaterialId.Bone,
            0.02f, 0.40f, 4.0f, 1500f,
            "Dense calcified enamel canine tooth knocked out in kinetic cavern brawls.",
            BuildExtractedTooth,
            "DF", "Individual unmanaged tooth severed during blunt concussive impacts."
        ));

        Register(new ItemDefinition(
            "creature_bone", "Animal Tibia Bone", ItemCategory.Organics, MaterialId.Bone,
            0.85f, 0.15f, 40.0f, 1800f,
            "Dense calcified limb bone. Usable as a primitive bludgeon or carved into bone craft pins.",
            BuildBone,
            "DF / MC", "Harvested from butchered fauna to carve bone bolts and armor plates."
        ));

        Register(new ItemDefinition(
            "mushroom_stew", "Cave Mushroom Stew", ItemCategory.Organics, MaterialId.WoodOak,
            0.55f, 0.00f, 85.0f, 200f,
            "Steaming carved wooden bowl filled with savory plump helmet and tallow broth.",
            BuildMushroomStew,
            "MC", "Wholesome subterranean meal restoring full pawn nutrition and warmth."
        ));

        Register(new ItemDefinition(
            "dwarf_bread", "Hardtack Dwarf Bread", ItemCategory.Organics, MaterialId.SoilSilt,
            0.95f, 0.05f, 90.0f, 1400f,
            "Indestructible stoneground dwarven trail loaf. Never spoils across multi-year expeditions.",
            BuildDwarfBread,
            "DF", "Dense rock-hard trail bread carried on long subterranean military marches."
        ));

        Register(new ItemDefinition(
            "spore_pod", "Bioluminescent Spore Pod", ItemCategory.Organics, MaterialId.FloraSporeCap,
            0.20f, 0.00f, 25.0f, 60f,
            "Pulsating purple fungal bulb. Disperses luminescent spore motes when shaken.",
            BuildSporePod,
            "DF", "Active fungal spore emitter providing organic light and spores."
        ));

        Register(new ItemDefinition(
            "raw_meat", "Raw Flesh Morsel", ItemCategory.Organics, MaterialId.Bone,
            0.75f, 0.00f, 55.0f, 90f,
            "Fresh butchered animal protein. Attracts hungry troglodytes and subterranean fauna.",
            BuildRawMeat,
            "DF / MC", "Fresh butchered muscle tissue used for cooking or training war beasts."
        ));

        // =========================================================================
        // 8. VOXEL BLOCKS & MINERALS
        // =========================================================================
        Register(new ItemDefinition(
            "granite_block", "Granite Voxel Block", ItemCategory.Blocks, MaterialId.RockGranite,
            27.0f, 0.10f, 400.0f, 4800f,
            "Chiseled 1m solid granite cube. High compressive strength foundation block.",
            () => BuildBlock(0xFF9E9A96, 0xFF76726E, 0xFF4A4642),
            "DF / MC", "Primary igneous intrusive masonry block for fortress walls."
        ));

        Register(new ItemDefinition(
            "basalt_block", "Basalt Voxel Block", ItemCategory.Blocks, MaterialId.RockBasalt,
            29.5f, 0.12f, 400.0f, 6200f,
            "Dark volcanic extrusive basalt rock. Excellent thermal and pressure resistance.",
            () => BuildBlock(0xFF424246, 0xFF2A2A2E, 0xFF18181A),
            "DF / MC", "Extrusive volcanic stone lining magma reservoirs and forge chambers."
        ));

        Register(new ItemDefinition(
            "limestone_block", "Limestone Voxel Block", ItemCategory.Blocks, MaterialId.RockLimestone,
            24.0f, 0.05f, 400.0f, 2200f,
            "Sedimentary calcium carbonate cavern rock. Easily quarried for fortress masonry.",
            () => BuildBlock(0xFFE2DDD5, 0xFFB8B2A6, 0xFF787268),
            "DF / MC", "Sedimentary stone used as flux in blast furnaces to refine pig iron into steel."
        ));

        Register(new ItemDefinition(
            "adamantine_wafer", "Adamantine Wafer", ItemCategory.Blocks, MaterialId.MetalAdamantine,
            0.50f, 1.00f, 150.0f, 95000f,
            "Legendary divine metal wafer extracted from deep cavern spires. Weightless and indestructible.",
            BuildAdamantineWafer,
            "DF", "The most precious substance in the universe. Mined at the gates of the Underworld."
        ));

        Register(new ItemDefinition(
            "spore_gas_mask", "Spore Filter Gas Mask", ItemCategory.Utility, MaterialId.MetalCopper,
            1.20f, 0.45f, 250.0f, 1500f,
            "Copper respirator mask with woven charcoal canister and oiled leather straps. Filters 95% of subterranean fungal spores.",
            BuildSporeGasMask,
            "DF / RimWorld", "Essential personal protective equipment for expedition into Cavern Layer 1 Spore Forests."
        ));

        Register(new ItemDefinition(
            "shattered_spire_shard", "Shattered Spire Shard", ItemCategory.Blocks, MaterialId.ShatteredSpireStone,
            2.50f, 0.15f, 120.0f, 24000f,
            "Pale white buoyant crystal-rock that lifts carriers skyward in the world-ether field.",
            BuildShatteredSpireShard,
            "Sky Archipelago / Chimera", "Carrying shards lowers effective weight; high-purity shards lift islands and sky-vessels."
        ));

        Register(new ItemDefinition("dwarven_wine", "Dwarven Wine", ItemCategory.Alchemy, MaterialId.FloraPlumpHelmet, 1.15f, 0.00f, 35.0f, 95f, "Fermented plump helmet wine.", BuildDwarvenAle, "DF", "Dwarven cellar vintage brewed from Plump Helmets."));
        Register(new ItemDefinition("dwarven_beer", "Dwarven Beer", ItemCategory.Alchemy, MaterialId.FloraCaveWheat, 1.15f, 0.00f, 35.0f, 80f, "Malted cave wheat beer.", BuildDwarvenAle, "DF", "Hearty subterranean beer brewed from Cave Wheat."));
        Register(new ItemDefinition("dwarven_rum", "Dwarven Rum", ItemCategory.Alchemy, MaterialId.FloraPlumpHelmet, 1.10f, 0.00f, 35.0f, 120f, "Distilled sweet pod rum.", BuildDwarvenAle, "DF", "High-proof cavern rum distilled from Sweet Pods."));
        Register(new ItemDefinition("crafted_artifact", "Masterwork Artifact", ItemCategory.Weapons, MaterialId.MetalAdamantine, 3.20f, 0.90f, 450.0f, 12000f, "Legendary Strange Mood artifact.", () => BuildSphereArtifactBlueprint(MythSphereKind.Forge, 0x3249654Fu).Voxels, "DF", "Priceless unique dwarven artifact forged during a Strange Mood."));
        Register(new ItemDefinition("timber_wood_log", "Timber Wood Log", ItemCategory.Blocks, MaterialId.WoodOak, 18.0f, 0.05f, 220.0f, 650f, "Felled timber log.", () => BuildBlock(0xFF7D5333, 0xFF593822, 0xFF3E2616), "DF / MC", "Raw felled timber log for carpentry and Strange Mood demands."));
        Register(new ItemDefinition("rough_gemstone", "Rough Gemstone", ItemCategory.Blocks, MaterialId.GemSapphire, 0.80f, 0.25f, 120.0f, 3200f, "Uncut mineral gem crystal.", () => BuildBlock(0xFF2858B8, 0xFF1A3A82, 0xFF122658), "DF", "Uncut subterranean gemstone ready for cutting or artifact inlay."));
        Register(new ItemDefinition("cut_gemstone", "Cut Gemstone", ItemCategory.Blocks, MaterialId.GemSapphire, 0.45f, 0.65f, 120.0f, 6800f, "Faceted jewelcraft gem.", BuildDragonEyeJewel, "DF", "Precision-faceted gemstone for artifact encrusting."));
        Register(new ItemDefinition("forged_metal_ingot", "Forged Metal Ingot", ItemCategory.Blocks, MaterialId.MetalSteel, 7.80f, 0.35f, 320.0f, 4500f, "Smelted steel bar.", BuildAdamantineWafer, "DF", "Refined metal bar forged in the Dwarven Blast Furnace."));
        Register(new ItemDefinition("woven_cloth_roll", "Woven Cloth Roll", ItemCategory.Organics, MaterialId.FloraSporeCap, 1.20f, 0.00f, 95.0f, 90f, "Loom-woven pig tail cloth.", BuildPigTail, "DF", "Spun and woven subterranean textile cloth."));
        Register(new ItemDefinition("chitin_shell_plate", "Chitin Shell Plate", ItemCategory.Organics, MaterialId.Bone, 1.60f, 0.20f, 110.0f, 2400f, "Hardened cavern shell plate.", BuildBone, "DF", "Armored carapace shell harvested from cavern arthropods."));
        Register(new ItemDefinition("dried_sea_fish", "Dried Sea Fish", ItemCategory.Organics, MaterialId.Bone, 0.60f, 0.00f, 60.0f, 90f, "Salted and sun-dried sea fish from a coast market.", BuildRawMeat, "Chimera", "Coast markets dry the catch of their sea columns for the inland trade."));
        Register(new ItemDefinition("diver_air_bladder", "Diver Air Bladder", ItemCategory.Utility, MaterialId.MetalBronze, 0.90f, 0.00f, 140.0f, 900f, "Waxed sealskin bladder with a bronze mouthpiece: one more lungful of air under water.", BuildSporeGasMask, "Chimera", "Sea merchants sell it to divers; carried, it doubles the breath of the Hero under water."));
        Register(new ItemDefinition("ember_heart_amulet", "Ember-Heart Amulet", ItemCategory.Utility, MaterialId.MetalGold, 0.12f, 0.00f, 20.0f, 9000f, "A gold amulet on a chain. A coal from the Earth Forge glows in it. Worn on the neck, it mends a mortal wound.", BuildEmberHeartAmulet, "Chimera", "The Earth Forge gives it to a dying believer who still has a part to play."));
        Register(new ItemDefinition("runestone", "Rune Stone", ItemCategory.Utility, MaterialId.RockSlate, 0.40f, 0.00f, 60.0f, 4000f, "A slate disc with a cut Dwarven rune that glows blue. Set into a Diver Air Bladder (/enchant bladder), it makes the bladder hold more breath.", BuildRuneStone, "Chimera", "Wandering mages carve them and sell them at the markets where they stay."));
    }

    // =========================================================================
    // PROCEDURAL DISCRETE MICRO-VOXEL MESH BUILDERS (SurfaceTool / CCW Winding)
    // =========================================================================

    private static ToolMicroVoxel[] BuildBattleaxe()
    {
        var voxels = new List<ToolMicroVoxel>(50);
        // Shaft (Ash Wood)
        for (int i = 0; i < 11; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, i * 0.026f, 0),
                new Vector3(0.022f, 0.026f, 0.022f),
                (i % 2 == 0) ? 0xFFA66D38 : 0xFF7A4820,
                MaterialId.WoodOak));
        }
        // Double Crescent Steel Blades
        for (int b = -3; b <= 3; b++)
        {
            float arcX = 0.07f - Math.Abs(b) * 0.012f;
            voxels.Add(new ToolMicroVoxel(
                new Vector3(arcX, 0.22f + b * 0.018f, 0),
                new Vector3(0.045f, 0.018f, 0.015f),
                (b == 0) ? 0xFFD8E6F5 : 0xFF5C687E,
                MaterialId.MetalSteel));
            // Back spike / secondary bit
            voxels.Add(new ToolMicroVoxel(
                new Vector3(-0.04f, 0.22f + b * 0.012f, 0),
                new Vector3(0.030f, 0.012f, 0.015f),
                0xFF3C4452,
                MaterialId.MetalSteel));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildShovel()
    {
        var voxels = new List<ToolMicroVoxel>(35);
        // Shaft
        for (int i = 0; i < 9; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, i * 0.028f, 0),
                new Vector3(0.020f, 0.028f, 0.020f),
                0xFFA66D38,
                MaterialId.WoodOak));
        }
        // D-Grip Handle at top
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 9 * 0.028f + 0.015f, 0), new Vector3(0.06f, 0.018f, 0.022f), 0xFFB87333, MaterialId.MetalBronze));
        // Steel Curved Scoop Blade
        for (int s = 0; s < 4; s++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, -0.02f - s * 0.022f, s * 0.008f),
                new Vector3(0.075f - s * 0.01f, 0.022f, 0.012f),
                (s == 3) ? 0xFFD8E6F5 : 0xFF5C687E,
                MaterialId.MetalIron));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildScalpel()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Knurled Brass Handle
        for (int i = 0; i < 7; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, i * 0.020f, 0),
                new Vector3(0.014f, 0.020f, 0.014f),
                (i % 2 == 0) ? 0xFFE5B368 : 0xFFB8823B,
                MaterialId.MetalBrass));
        }
        // Fine surgical razor point
        for (int i = 0; i < 4; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, 7 * 0.020f + i * 0.016f, 0),
                new Vector3(0.008f - i * 0.0015f, 0.016f, 0.006f),
                (i == 3) ? 0xFFFFFFFF : 0xFFD8E6F5,
                MaterialId.MetalSteel));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildDagger()
    {
        var voxels = new List<ToolMicroVoxel>(30);
        // Leather Grip
        for (int i = 0; i < 5; i++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(0, i * 0.018f, 0), new Vector3(0.018f, 0.018f, 0.018f), 0xFF8B4513, MaterialId.WoodOak));
        }
        // Crossguard
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 5 * 0.018f, 0), new Vector3(0.070f, 0.012f, 0.022f), 0xFFB87333, MaterialId.MetalBronze));
        // Double-Edged Blade
        for (int i = 0; i < 6; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, 5 * 0.018f + 0.012f + i * 0.024f, 0),
                new Vector3(0.028f - i * 0.003f, 0.024f, 0.010f),
                (i == 5) ? 0xFFFFFFFF : 0xFFD8E6F5,
                MaterialId.MetalSteel));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSword()
    {
        var voxels = new List<ToolMicroVoxel>(45);
        // Pommel
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.015f, 0), new Vector3(0.030f, 0.020f, 0.030f), 0xFFB87333, MaterialId.MetalBronze));
        // Handle
        for (int i = 0; i < 6; i++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(0, i * 0.018f, 0), new Vector3(0.018f, 0.018f, 0.018f), 0xFF522608, MaterialId.WoodOak));
        }
        // Crossguard
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 6 * 0.018f, 0), new Vector3(0.090f, 0.014f, 0.024f), 0xFF5C687E, MaterialId.MetalSteel));
        // Fullered Gladius Blade
        for (int i = 0; i < 11; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, 6 * 0.018f + 0.014f + i * 0.026f, 0),
                new Vector3(0.038f - i * 0.002f, 0.026f, 0.012f),
                (i == 10) ? 0xFFFFFFFF : 0xFFD8E6F5,
                MaterialId.MetalSteel));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSpear()
    {
        var voxels = new List<ToolMicroVoxel>(40);
        // Long Shaft
        for (int i = 0; i < 15; i++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(0, (i - 5) * 0.028f, 0), new Vector3(0.016f, 0.028f, 0.016f), 0xFFA66D38, MaterialId.WoodOak));
        }
        // Iron Spearhead
        for (int i = 0; i < 5; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, 10 * 0.028f + i * 0.024f, 0),
                new Vector3(0.032f - i * 0.005f, 0.024f, 0.008f),
                (i == 4) ? 0xFFFFFFFF : 0xFFD8E6F5,
                MaterialId.MetalIron));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildCrossbow()
    {
        var voxels = new List<ToolMicroVoxel>(40);
        // Tiller / Stock
        for (int i = 0; i < 8; i++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(0, i * 0.026f, 0), new Vector3(0.026f, 0.026f, 0.035f), 0xFFA66D38, MaterialId.WoodOak));
        }
        // Steel Prod / Bow Arms
        for (int w = -4; w <= 4; w++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(w * 0.028f, 7 * 0.026f, -Math.Abs(w) * 0.01f), new Vector3(0.028f, 0.018f, 0.014f), 0xFF5C687E, MaterialId.MetalSteel));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildShield()
    {
        var voxels = new List<ToolMicroVoxel>(50);
        // Wood Plank Disc with Iron Rim
        for (int r = -4; r <= 4; r++)
        {
            for (int c = -4; c <= 4; c++)
            {
                if (r * r + c * c <= 18)
                {
                    bool isRim = (r * r + c * c >= 13);
                    bool isBoss = (r * r + c * c <= 2);
                    uint col = isBoss ? 0xFFD8E6F5 : (isRim ? 0xFF5C687E : 0xFFA66D38);
                    voxels.Add(new ToolMicroVoxel(
                        new Vector3(c * 0.022f, r * 0.022f, isBoss ? 0.012f : 0),
                        new Vector3(0.022f, 0.022f, isBoss ? 0.020f : 0.014f),
                        col,
                        isBoss ? MaterialId.MetalIron : MaterialId.WoodOak));
                }
            }
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildTorch()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Wood Shaft
        for (int i = 0; i < 7; i++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(0, i * 0.024f, 0), new Vector3(0.020f, 0.024f, 0.020f), 0xFFA66D38, MaterialId.WoodOak));
        }
        // Iron Cage
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 7 * 0.024f, 0), new Vector3(0.038f, 0.030f, 0.038f), 0xFF3C4452, MaterialId.MetalIron));
        // Glowing Fire Core
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 7 * 0.024f + 0.010f, 0), new Vector3(0.024f, 0.024f, 0.024f), 0xFFFFAA00, MaterialId.LiquidMagma));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 7 * 0.024f + 0.025f, 0), new Vector3(0.014f, 0.014f, 0.014f), 0xFFFFFF88, MaterialId.LiquidMagma));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBestiaryLoreLens()
    {
        var voxels = new List<ToolMicroVoxel>(30);
        // Handle
        for (int i = 0; i < 5; i++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(0, i * 0.018f, 0), new Vector3(0.016f, 0.018f, 0.016f), 0xFF2A4365, MaterialId.MetalSteel));
        }
        // Hexagonal Frame
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 5 * 0.018f + 0.03f, 0), new Vector3(0.075f, 0.065f, 0.022f), 0xFF3182CE, MaterialId.MetalSteel));
        // Glowing Runic Sight-Lens
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 5 * 0.018f + 0.03f, 0.005f), new Vector3(0.055f, 0.045f, 0.015f), 0xFF38FFB0, MaterialId.GemEmerald));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildWaterBucket()
    {
        var voxels = new List<ToolMicroVoxel>(40);
        // Bucket Shell
        for (int y = 0; y < 6; y++)
        {
            float w = 0.065f + y * 0.005f;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * 0.022f, 0), new Vector3(w, 0.022f, w), (y == 1 || y == 4) ? 0xFF718096 : 0xFF7A4820, MaterialId.WoodOak));
        }
        // Water Fill
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 5 * 0.022f, 0), new Vector3(0.080f, 0.012f, 0.080f), 0xFF38BDF8, MaterialId.LiquidWater));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildMagmaCrucible()
    {
        var voxels = new List<ToolMicroVoxel>(40);
        // Basalt Crucible Shell
        for (int y = 0; y < 6; y++)
        {
            float w = 0.070f + y * 0.004f;
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * 0.022f, 0), new Vector3(w, 0.022f, w), 0xFF2D3748, MaterialId.RockBasalt));
        }
        // Bubbling Magma
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 5 * 0.022f, 0), new Vector3(0.080f, 0.012f, 0.080f), 0xFFEF4444, MaterialId.LiquidMagma));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.01f, 5 * 0.022f + 0.008f, 0.01f), new Vector3(0.022f, 0.010f, 0.022f), 0xFFFBBF24, MaterialId.LiquidMagma));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildPlumpHelmet()
    {
        var voxels = new List<ToolMicroVoxel>(35);
        // Pale Mycelial Stalk
        for (int y = 0; y < 4; y++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * 0.020f, 0), new Vector3(0.024f, 0.020f, 0.024f), 0xFFFEEBC8, MaterialId.WoodOak));
        }
        // Deep Purple Umbrella Cap
        for (int y = 0; y < 4; y++)
        {
            float w = (y == 0) ? 0.075f : (y == 1 ? 0.090f : 0.065f);
            voxels.Add(new ToolMicroVoxel(new Vector3(0, 4 * 0.020f + y * 0.022f, 0), new Vector3(w, 0.022f, w), (y == 3) ? 0xFFE9D8FD : 0xFF6B21A8, MaterialId.FloraPlumpHelmet));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSeveredEar()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Cartilage Ear Shape
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0, 0), new Vector3(0.015f, 0.025f, 0.008f), 0xFFE2E8F0, MaterialId.Bone));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.025f, 0), new Vector3(0.022f, 0.035f, 0.008f), 0xFFECC8B2, MaterialId.Bone));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.060f, 0.005f), new Vector3(0.018f, 0.025f, 0.006f), 0xFFD4A286, MaterialId.Bone));
        // Pointed Tip (Elven trait)
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.085f, 0.010f), new Vector3(0.010f, 0.020f, 0.005f), 0xFFFFE8D6, MaterialId.Bone));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBone()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Diaphysis (Shaft)
        for (int y = 0; y < 7; y++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * 0.026f, 0), new Vector3(0.018f, 0.026f, 0.018f), 0xFFEDF2F7, MaterialId.Bone));
        }
        // Epiphysis (Knobby Condyle Ends)
        voxels.Add(new ToolMicroVoxel(new Vector3(0.01f, -0.015f, 0), new Vector3(0.035f, 0.020f, 0.030f), 0xFFE2E8F0, MaterialId.Bone));
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.01f, 7 * 0.026f + 0.010f, 0), new Vector3(0.035f, 0.020f, 0.030f), 0xFFE2E8F0, MaterialId.Bone));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildCaveWheat()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Stems
        for (int y = 0; y < 6; y++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y * 0.026f, 0), new Vector3(0.012f, 0.026f, 0.012f), 0xFFECC94B, MaterialId.FloraSporeCap));
        }
        // Wheat Ears / Spikes
        for (int y = 0; y < 4; y++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3((y % 2 == 0) ? 0.012f : -0.012f, 6 * 0.026f + y * 0.018f, 0), new Vector3(0.025f, 0.018f, 0.018f), 0xFFD69E2E, MaterialId.FloraSporeCap));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSporePod()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Central glowing bulb
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.03f, 0), new Vector3(0.060f, 0.060f, 0.060f), 0xFF9F7AEA, MaterialId.FloraSporeCap));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.03f, 0), new Vector3(0.075f, 0.075f, 0.075f), 0xFFB794F4, MaterialId.FloraSporeCap));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildRawMeat()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Flesh steak with bone marrow
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.02f, 0), new Vector3(0.080f, 0.035f, 0.060f), 0xFFE53E3E, MaterialId.Bone));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.02f, 0.02f, 0), new Vector3(0.025f, 0.038f, 0.025f), 0xFFFFFFFF, MaterialId.Bone)); // Marrow bone
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBlock(uint topColor, uint sideColor, uint bottomColor)
    {
        // 1m cube represented as miniature discrete micro-voxel block
        return new ToolMicroVoxel[]
        {
            new(new Vector3(0, 0.05f, 0), new Vector3(0.12f, 0.12f, 0.12f), topColor, MaterialId.RockGranite)
        };
    }

    private static ToolMicroVoxel[] BuildAdamantineWafer()
    {
        var voxels = new List<ToolMicroVoxel>(15);
        // Ultra-thin shimmering cyan wafer
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.02f, 0), new Vector3(0.090f, 0.008f, 0.055f), 0xFF00FFFF, MaterialId.MetalAdamantine));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.024f, 0), new Vector3(0.070f, 0.004f, 0.040f), 0xFFE0FFFF, MaterialId.MetalAdamantine));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildShatteredSpireShard()
    {
        var voxels = new List<ToolMicroVoxel>(8);
        // Pale ivory-white Malachor V diamagnetic spire with subtle sky-blue magnetic core
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.03f, 0), new Vector3(0.055f, 0.085f, 0.050f), 0xFFEEF3FA, MaterialId.ShatteredSpireStone));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.015f, 0.075f, 0.005f), new Vector3(0.036f, 0.055f, 0.034f), 0xFFFFFFFF, MaterialId.ShatteredSpireStone));
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.016f, 0.018f, -0.010f), new Vector3(0.032f, 0.042f, 0.030f), 0xFFD9E6F7, MaterialId.ShatteredSpireStone));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildFishingRod()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        for (int i = 0; i < 10; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(i * 0.015f, i * 0.026f, 0),
                new Vector3(0.014f, 0.028f, 0.014f),
                (i % 2 == 0) ? 0xFFC29B38 : 0xFF8A6C20,
                MaterialId.WoodOak));
        }
        // Line & Hook
        voxels.Add(new ToolMicroVoxel(new Vector3(0.14f, 0.16f, 0), new Vector3(0.004f, 0.08f, 0.004f), 0xFFCCCCCC, MaterialId.WoodOak));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.14f, 0.11f, 0), new Vector3(0.012f, 0.016f, 0.006f), 0xFFEEEEEE, MaterialId.MetalIron));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildWarhammer()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        for (int i = 0; i < 9; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, i * 0.026f, 0),
                new Vector3(0.022f, 0.026f, 0.022f),
                0xFF7A4820,
                MaterialId.WoodOak));
        }
        // Heavy steel hammer head
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.22f, 0), new Vector3(0.070f, 0.045f, 0.055f), 0xFF5A6678, MaterialId.MetalSteel));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.038f, 0.22f, 0), new Vector3(0.020f, 0.040f, 0.050f), 0xFF9EAEBF, MaterialId.MetalSteel)); // Striking face
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.038f, 0.22f, 0), new Vector3(0.025f, 0.018f, 0.025f), 0xFF3D4754, MaterialId.MetalSteel)); // Back beak
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildAdamantineBlade()
    {
        var voxels = new List<ToolMicroVoxel>(30);
        // Golden hilt
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.02f, 0), new Vector3(0.020f, 0.045f, 0.020f), 0xFFDAA520, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.05f, 0), new Vector3(0.065f, 0.012f, 0.022f), 0xFFFFD700, MaterialId.MetalBronze)); // Crossguard
        // Divine cyan blade
        for (int i = 0; i < 8; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, 0.065f + i * 0.028f, 0),
                new Vector3(0.028f, 0.028f, 0.008f),
                (i % 2 == 0) ? 0xFF00E5FF : 0xFF18FFFF,
                MaterialId.MetalAdamantine));
        }
        // Monomolecular tip
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.295f, 0), new Vector3(0.014f, 0.022f, 0.006f), 0xFFE0FFFF, MaterialId.MetalAdamantine));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildQuiver()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Leather body
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.10f, 0), new Vector3(0.055f, 0.18f, 0.055f), 0xFF5C381E, MaterialId.WoodOak));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.18f, 0), new Vector3(0.062f, 0.025f, 0.062f), 0xFF8A5A2B, MaterialId.WoodOak));
        // Protruding arrow shafts & fletchings
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.012f, 0.22f, 0), new Vector3(0.010f, 0.07f, 0.010f), 0xFFE0E0E0, MaterialId.WoodOak));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.012f, 0.23f, 0), new Vector3(0.010f, 0.08f, 0.010f), 0xFFE0E0E0, MaterialId.WoodOak));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildClockworkCore()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Brass cubic outer cage
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.06f, 0), new Vector3(0.090f, 0.090f, 0.090f), 0xFFB8860B, MaterialId.MetalBronze));
        // Exposed gear rim
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.06f, 0), new Vector3(0.105f, 0.040f, 0.105f), 0xFFCD7F32, MaterialId.MetalBronze));
        // Resonant soul gem core
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.06f, 0), new Vector3(0.045f, 0.045f, 0.045f), 0xFF00E5FF, MaterialId.MetalAdamantine));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSteamValve()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Stem
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.04f, 0), new Vector3(0.035f, 0.08f, 0.035f), 0xFF8C6239, MaterialId.MetalBronze));
        // Circular wheel rim
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.09f, 0), new Vector3(0.120f, 0.018f, 0.120f), 0xFFD4AF37, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.09f, 0), new Vector3(0.040f, 0.024f, 0.040f), 0xFFB8860B, MaterialId.MetalBronze));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildPneumaticPiston()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Outer bronze cylinder
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.06f, 0), new Vector3(0.060f, 0.11f, 0.060f), 0xFFCD7F32, MaterialId.MetalBronze));
        // Extending steel piston rod
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.15f, 0), new Vector3(0.028f, 0.10f, 0.028f), 0xFFE0E0E0, MaterialId.MetalSteel));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildGearMechanism()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Central hub
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.05f, 0), new Vector3(0.045f, 0.025f, 0.045f), 0xFF654321, MaterialId.MetalBronze));
        // Cog body
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.05f, 0), new Vector3(0.110f, 0.018f, 0.110f), 0xFFB8860B, MaterialId.MetalBronze));
        // Teeth
        voxels.Add(new ToolMicroVoxel(new Vector3(0.065f, 0.05f, 0), new Vector3(0.020f, 0.018f, 0.020f), 0xFFCD7F32, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.065f, 0.05f, 0), new Vector3(0.020f, 0.018f, 0.020f), 0xFFCD7F32, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.05f, 0.065f), new Vector3(0.020f, 0.018f, 0.020f), 0xFFCD7F32, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.05f, -0.065f), new Vector3(0.020f, 0.018f, 0.020f), 0xFFCD7F32, MaterialId.MetalBronze));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildFirefoamFlask()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Cylindrical bronze flask
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.05f, 0), new Vector3(0.075f, 0.10f, 0.075f), 0xFFCD7F32, MaterialId.MetalBronze));
        // Pressure gauge & nozzle
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.11f, 0), new Vector3(0.030f, 0.035f, 0.030f), 0xFFFFD700, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.03f, 0.09f, 0), new Vector3(0.025f, 0.025f, 0.015f), 0xFFFFFFFF, MaterialId.MetalSteel));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildRunicResonator()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Copper cradle
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.02f, 0), new Vector3(0.070f, 0.025f, 0.070f), 0xFFB87333, MaterialId.MetalBronze));
        // Glowing quartz crystal
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.07f, 0), new Vector3(0.045f, 0.090f, 0.045f), 0xFFE0FFFF, MaterialId.RockGranite));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.12f, 0), new Vector3(0.025f, 0.030f, 0.025f), 0xFFFFFFFF, MaterialId.RockGranite));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildIronwoodPegLeg()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Stave
        for (int i = 0; i < 7; i++)
        {
            float scale = 0.038f - i * 0.003f;
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, i * 0.032f, 0),
                new Vector3(scale, 0.032f, scale),
                (i % 2 == 0) ? 0xFF4A2A12 : 0xFF2F1808,
                MaterialId.WoodOak));
        }
        // Brass ferrule tip
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.0f, 0), new Vector3(0.026f, 0.020f, 0.026f), 0xFFD4AF37, MaterialId.MetalBronze));
        // Leather thigh cuff
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.22f, 0), new Vector3(0.055f, 0.045f, 0.055f), 0xFF8A5A2B, MaterialId.WoodOak));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildLivingBranchHand()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Wrist
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.03f, 0), new Vector3(0.040f, 0.06f, 0.030f), 0xFF5C381E, MaterialId.WoodOak));
        // Palm
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.08f, 0), new Vector3(0.055f, 0.05f, 0.025f), 0xFF7A4820, MaterialId.WoodOak));
        // Digits with leaves
        for (int d = -2; d <= 2; d++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(d * 0.012f, 0.13f, 0), new Vector3(0.009f, 0.055f, 0.010f), 0xFF5C381E, MaterialId.WoodOak));
            if (d != 0)
                voxels.Add(new ToolMicroVoxel(new Vector3(d * 0.012f, 0.16f, 0), new Vector3(0.014f, 0.014f, 0.006f), 0xFF4CAF50, MaterialId.FloraSporeCap));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildClockworkArm()
    {
        var voxels = new List<ToolMicroVoxel>(30);
        // Forearm brass casing
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.06f, 0), new Vector3(0.050f, 0.11f, 0.045f), 0xFFCD7F32, MaterialId.MetalBronze));
        // Elbow cogs
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.01f, 0), new Vector3(0.062f, 0.025f, 0.062f), 0xFFB8860B, MaterialId.MetalBronze));
        // Articulated hand & piston fingers
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.13f, 0), new Vector3(0.045f, 0.035f, 0.025f), 0xFFD4AF37, MaterialId.MetalBronze));
        for (int i = -1; i <= 1; i++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(i * 0.014f, 0.17f, 0), new Vector3(0.008f, 0.040f, 0.008f), 0xFFE0E0E0, MaterialId.MetalSteel));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildClockworkLeg()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Piston strut
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.07f, 0), new Vector3(0.050f, 0.12f, 0.050f), 0xFFB8860B, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.16f, 0), new Vector3(0.032f, 0.09f, 0.032f), 0xFFE0E0E0, MaterialId.MetalSteel));
        // Articulated foot plate
        voxels.Add(new ToolMicroVoxel(new Vector3(0.02f, 0.01f, 0), new Vector3(0.080f, 0.022f, 0.050f), 0xFFCD7F32, MaterialId.MetalBronze));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildMythrilSpine()
    {
        var voxels = new List<ToolMicroVoxel>(30);
        // Flexible ladder of vertebrae
        for (int i = 0; i < 9; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, i * 0.026f, 0),
                new Vector3(0.045f, 0.016f, 0.030f),
                (i % 2 == 0) ? 0xFF00E5FF : 0xFFB0BEC5,
                MaterialId.MetalSteel));
        }
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildDragonEyeJewel()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Golden mounting prongs
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.02f, 0), new Vector3(0.065f, 0.020f, 0.065f), 0xFFFFD700, MaterialId.MetalBronze));
        // Ruby eyeball sphere
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.05f, 0), new Vector3(0.055f, 0.055f, 0.055f), 0xFFD50000, MaterialId.RockGranite));
        // Vertical cat/dragon slit pupil
        voxels.Add(new ToolMicroVoxel(new Vector3(0.028f, 0.05f, 0), new Vector3(0.005f, 0.045f, 0.012f), 0xFF000000, MaterialId.RockBasalt));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildEmberHeartAmulet()
    {
        var voxels = new List<ToolMicroVoxel>(12);
        // Gold chain links (a loop above the pendant)
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.030f, 0.085f, 0), new Vector3(0.008f, 0.040f, 0.008f), 0xFFE6B422, MaterialId.MetalGold));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.030f, 0.085f, 0), new Vector3(0.008f, 0.040f, 0.008f), 0xFFE6B422, MaterialId.MetalGold));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.108f, 0), new Vector3(0.068f, 0.008f, 0.008f), 0xFFB8860B, MaterialId.MetalGold));
        // Gold setting (hue-shifted ramp: bright face, darker rim)
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.040f, 0), new Vector3(0.060f, 0.060f, 0.016f), 0xFF8B5A00, MaterialId.MetalGold));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.040f, 0.004f), new Vector3(0.048f, 0.048f, 0.014f), 0xFFFFC94A, MaterialId.MetalGold));
        // The ember heart: a glowing coal of the Forge
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.040f, 0.010f), new Vector3(0.026f, 0.026f, 0.010f), 0xFFFF5A1F, MaterialId.RockGranite));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.044f, 0.014f), new Vector3(0.010f, 0.010f, 0.006f), 0xFFFFE08A, MaterialId.RockGranite));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildRuneStone()
    {
        var voxels = new List<ToolMicroVoxel>(8);
        // Slate disc (hue-shifted ramp: dark rim, lighter face)
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.040f, 0), new Vector3(0.070f, 0.070f, 0.020f), 0xFF37474F, MaterialId.RockSlate));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.040f, 0.004f), new Vector3(0.056f, 0.056f, 0.016f), 0xFF607D8B, MaterialId.RockSlate));
        // The cut rune: a staff with two branches, filled with a blue glow
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.040f, 0.012f), new Vector3(0.008f, 0.044f, 0.004f), 0xFF4FC3F7, MaterialId.GemCrystal));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.010f, 0.052f, 0.012f), new Vector3(0.020f, 0.006f, 0.004f), 0xFF4FC3F7, MaterialId.GemCrystal));
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.010f, 0.030f, 0.012f), new Vector3(0.020f, 0.006f, 0.004f), 0xFFB3E5FC, MaterialId.GemCrystal));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildHerbalPoultice()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Linen cloth wrap
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.03f, 0), new Vector3(0.075f, 0.055f, 0.050f), 0xFFE0D8C8, MaterialId.FloraPlumpHelmet));
        // Emerald herbal paste staining center
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.035f, 0), new Vector3(0.050f, 0.050f, 0.040f), 0xFF2E7D32, MaterialId.FloraPlumpHelmet));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildDwarvenAle()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Stoneware tankard
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.05f, 0), new Vector3(0.075f, 0.090f, 0.075f), 0xFF5D4037, MaterialId.SoilSilt));
        // Handle
        voxels.Add(new ToolMicroVoxel(new Vector3(0.045f, 0.05f, 0), new Vector3(0.020f, 0.060f, 0.020f), 0xFF3E2723, MaterialId.SoilSilt));
        // Thick white frothy foam
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.098f, 0), new Vector3(0.078f, 0.022f, 0.078f), 0xFFFFFDE7, MaterialId.FloraSporeCap));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildDreamweedSachet()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Burlap bag
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.04f, 0), new Vector3(0.065f, 0.070f, 0.050f), 0xFF8D6E63, MaterialId.FloraSporeCap));
        // Tied neck with herb bundle
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.08f, 0), new Vector3(0.035f, 0.020f, 0.035f), 0xFF388E3C, MaterialId.FloraSporeCap));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildMoonDustVial()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Crystal vial
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.04f, 0), new Vector3(0.045f, 0.075f, 0.045f), 0xFFE0F7FA, MaterialId.RockLimestone));
        // Silvery luminescent dust
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.035f, 0), new Vector3(0.038f, 0.055f, 0.038f), 0xFFFFFFFF, MaterialId.RockLimestone));
        // Cork stopper
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.085f, 0), new Vector3(0.025f, 0.020f, 0.025f), 0xFF8D6E63, MaterialId.WoodOak));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildCinderTincture()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Amber triangular flask
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.04f, 0), new Vector3(0.065f, 0.075f, 0.065f), 0xFFE65100, MaterialId.MetalBronze));
        // Incandescent flame glow inside
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.04f, 0), new Vector3(0.045f, 0.055f, 0.045f), 0xFFFFAB00, MaterialId.MetalBronze));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBerserkerDraught()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Curved drinking horn
        for (int i = 0; i < 6; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(i * 0.012f, i * 0.025f, 0),
                new Vector3(0.045f - i * 0.005f, 0.025f, 0.040f - i * 0.005f),
                (i % 2 == 0) ? 0xFFFFF8E1 : 0xFFD7CCC8,
                MaterialId.Bone));
        }
        // Crimson tonic spilling at top
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.13f, 0), new Vector3(0.040f, 0.015f, 0.035f), 0xFFB71C1C, MaterialId.Bone));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildTrollSalve()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Alabaster jar
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.035f, 0), new Vector3(0.075f, 0.065f, 0.075f), 0xFFF5F5F5, MaterialId.RockLimestone));
        // Bright green salve ointment
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.068f, 0), new Vector3(0.060f, 0.015f, 0.060f), 0xFF00E676, MaterialId.FloraSporeCap));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSoulLantern()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Wrought iron cage
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.01f, 0), new Vector3(0.070f, 0.018f, 0.070f), 0xFF263238, MaterialId.MetalIron));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.11f, 0), new Vector3(0.070f, 0.022f, 0.070f), 0xFF263238, MaterialId.MetalIron));
        // Azure soul flame
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.06f, 0), new Vector3(0.040f, 0.055f, 0.040f), 0xFF00E5FF, MaterialId.MetalAdamantine));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildBackpack()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Leather pack
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.07f, 0), new Vector3(0.110f, 0.130f, 0.075f), 0xFF5D4037, MaterialId.WoodOak));
        // Flap & brass buckles
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.12f, 0.04f), new Vector3(0.115f, 0.035f, 0.015f), 0xFF3E2723, MaterialId.WoodOak));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.03f, 0.09f, 0.042f), new Vector3(0.012f, 0.015f, 0.005f), 0xFFFFD700, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.03f, 0.09f, 0.042f), new Vector3(0.012f, 0.015f, 0.005f), 0xFFFFD700, MaterialId.MetalBronze));
        // Wool bedroll strapped on top
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.15f, 0), new Vector3(0.125f, 0.040f, 0.050f), 0xFF78909C, MaterialId.WoodOak));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildPigTail()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Green stem
        for (int i = 0; i < 6; i++)
        {
            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, i * 0.025f, 0),
                new Vector3(0.012f, 0.025f, 0.012f),
                0xFF2E7D32,
                MaterialId.FloraSporeCap));
        }
        // Fluffy white gossamer plume
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.16f, 0), new Vector3(0.050f, 0.045f, 0.050f), 0xFFECEFF1, MaterialId.FloraSporeCap));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSweetPod()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Bulbous purple root
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.045f, 0), new Vector3(0.080f, 0.080f, 0.080f), 0xFF6A1B9A, MaterialId.FloraPlumpHelmet));
        // Green top shoots
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.095f, 0), new Vector3(0.035f, 0.035f, 0.035f), 0xFF388E3C, MaterialId.FloraSporeCap));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildHealrootPlant()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Broad green rosette leaves
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.02f, 0), new Vector3(0.120f, 0.015f, 0.120f), 0xFF1B5E20, MaterialId.FloraPlumpHelmet));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.04f, 0), new Vector3(0.085f, 0.025f, 0.085f), 0xFF43A047, MaterialId.FloraPlumpHelmet));
        // Medicated yellowish root tuber
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.02f, 0), new Vector3(0.040f, 0.055f, 0.040f), 0xFFFDD835, MaterialId.FloraPlumpHelmet));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildExtractedTooth()
    {
        var voxels = new List<ToolMicroVoxel>(15);
        // Enamel crown
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.03f, 0), new Vector3(0.035f, 0.038f, 0.030f), 0xFFFFFDE7, MaterialId.Bone));
        // Bloody pulp roots
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.008f, 0.008f, 0), new Vector3(0.010f, 0.022f, 0.010f), 0xFFC62828, MaterialId.Bone));
        voxels.Add(new ToolMicroVoxel(new Vector3(0.008f, 0.008f, 0), new Vector3(0.010f, 0.022f, 0.010f), 0xFFC62828, MaterialId.Bone));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildMushroomStew()
    {
        var voxels = new List<ToolMicroVoxel>(25);
        // Wooden bowl
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.025f, 0), new Vector3(0.090f, 0.045f, 0.090f), 0xFF5D4037, MaterialId.WoodOak));
        // Savory broth
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.042f, 0), new Vector3(0.075f, 0.015f, 0.075f), 0xFF8D6E63, MaterialId.FloraPlumpHelmet));
        // Mushroom slices floating
        voxels.Add(new ToolMicroVoxel(new Vector3(0.018f, 0.048f, 0), new Vector3(0.025f, 0.008f, 0.025f), 0xFF6A1B9A, MaterialId.FloraPlumpHelmet));
        voxels.Add(new ToolMicroVoxel(new Vector3(-0.015f, 0.048f, 0.01f), new Vector3(0.020f, 0.008f, 0.020f), 0xFF8E24AA, MaterialId.FloraPlumpHelmet));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildDwarfBread()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Rock-hard dense loaf
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.035f, 0), new Vector3(0.120f, 0.055f, 0.075f), 0xFF6D4C41, MaterialId.SoilSilt));
        // Flour dusting crust
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.064f, 0), new Vector3(0.105f, 0.010f, 0.065f), 0xFFD7CCC8, MaterialId.SoilSilt));
        return voxels.ToArray();
    }

    private static ToolMicroVoxel[] BuildSporeGasMask()
    {
        var voxels = new List<ToolMicroVoxel>(20);
        // Copper respirator snout
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.02f, 0.04f), new Vector3(0.06f, 0.05f, 0.05f), 0xFFD97706, MaterialId.MetalCopper));
        // Charcoal filter canister
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.01f, 0.06f), new Vector3(0.04f, 0.04f, 0.04f), 0xFF374151, MaterialId.RockBasalt));
        // Leather face seal
        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.03f, 0.01f), new Vector3(0.09f, 0.08f, 0.03f), 0xFF78350F, MaterialId.WoodOak));
        return voxels.ToArray();
    }

    // =========================================================================
    // MYTHIC SPHERE ARTIFACT BLUEPRINTS (Law X Hue-Shifted Ramps & 3D Geometry)
    // =========================================================================

    /// <summary>
    /// Sculpts a distinct, deterministic 3D micro-voxel mythic artifact blueprint tailored to
    /// <paramref name="sphere"/> and <paramref name="seed"/> with Law X hue-shifted color ramps.
    /// </summary>
    public static MicroVoxelBlueprint BuildSphereArtifactBlueprint(MythSphereKind sphere, uint seed)
    {
        int variant = (int)(seed % 3u);
        return sphere switch
        {
            MythSphereKind.Forge => BuildForgeSphereArtifact(seed, variant),
            MythSphereKind.Stone => BuildStoneSphereArtifact(seed, variant),
            MythSphereKind.Aether => BuildAetherSphereArtifact(seed, variant),
            MythSphereKind.Ember => BuildEmberSphereArtifact(seed, variant),
            MythSphereKind.Frost => BuildFrostSphereArtifact(seed, variant),
            MythSphereKind.Shadow => BuildShadowSphereArtifact(seed, variant),
            MythSphereKind.Verdant => BuildVerdantSphereArtifact(seed, variant),
            MythSphereKind.Quicksilver => BuildQuicksilverSphereArtifact(seed, variant),
            _ => BuildForgeSphereArtifact(seed, variant)
        };
    }

    private static MicroVoxelBlueprint BuildForgeSphereArtifact(uint seed, int variant)
    {
        // Runic Anvil-Maul: Ash haft, bronze pommel, stepped high-carbon steel head, glowing hearth inlay
        var v = new List<ToolMicroVoxel>(48);
        const float u = 0.024f;

        // Bronze pommel & collar
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.014f, 0), new Vector3(u * 1.35f, u * 0.9f, u * 1.35f), 0xFF8C5319, MaterialId.MetalBronze));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.032f, 0), new Vector3(u * 1.15f, u * 0.6f, u * 1.15f), 0xFFD4AF37, MaterialId.MetalGold));

        // Charred ash haft with hue-shifted wood ramp
        for (int i = 0; i < 8; i++)
        {
            uint woodCol = (i % 2 == 0) ? 0xFF7A4820u : 0xFF522D12u;
            if (i == 4) woodCol = 0xFFB87333u; // Cast bronze grip band
            v.Add(new ToolMicroVoxel(
                new Vector3(0, 0.052f + i * 0.024f, 0),
                new Vector3(u * 0.92f, u, u * 0.92f),
                woodCol,
                i == 4 ? MaterialId.MetalBronze : MaterialId.WoodOak,
                flags: 0x04));
        }

        // Stepped steel anvil-maul head (cool shadow -> slate body -> bright honed bevel)
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.256f, 0), new Vector3(0.110f, 0.056f, 0.068f), 0xFF3C4452, MaterialId.MetalSteel));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.288f, 0), new Vector3(0.128f, 0.020f, 0.074f), 0xFF5C687E, MaterialId.MetalSteel));
        // Striking horn (+X) and counterweight beak (-X)
        v.Add(new ToolMicroVoxel(new Vector3(0.068f, 0.260f, 0), new Vector3(0.028f, 0.048f, 0.060f), 0xFF9DAFC7, MaterialId.MetalSteel, flags: 0x02));
        v.Add(new ToolMicroVoxel(new Vector3(0.086f, 0.266f, 0), new Vector3(0.016f, 0.036f, 0.046f), 0xFFD8E6F5, MaterialId.MetalSteel, flags: 0x01));
        v.Add(new ToolMicroVoxel(new Vector3(-0.066f, 0.262f, 0), new Vector3(0.026f, 0.034f, 0.044f), 0xFF22262E, MaterialId.MetalSteel));
        v.Add(new ToolMicroVoxel(new Vector3(-0.088f, 0.268f, 0), new Vector3(0.020f, 0.018f, 0.024f), 0xFFD8E6F5, MaterialId.MetalSteel, flags: 0x01));

        // Incandescent rune hearth inlaid on both +/-Z faces
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.258f, 0), new Vector3(0.042f, 0.032f, 0.078f), 0xFFE65100, MaterialId.MetalBronze));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.260f, 0), new Vector3(0.022f, 0.018f, 0.084f), 0xFFFFB300, MaterialId.MetalGold));

        // Seeded crest finial variant
        if (variant >= 1)
        {
            v.Add(new ToolMicroVoxel(new Vector3(0, 0.308f, 0), new Vector3(0.046f, 0.022f, 0.036f), 0xFFD4AF37, MaterialId.MetalGold));
        }
        if (variant == 2)
        {
            v.Add(new ToolMicroVoxel(new Vector3(0, 0.326f, 0), new Vector3(0.020f, 0.022f, 0.020f), 0xFFFFE082, MaterialId.GemRuby));
        }

        return new MicroVoxelBlueprint(
            MythSphereKind.Forge, seed, "Runic Anvil-Maul", v.ToArray(),
            MaterialId.MetalSteel, 0xFF5C687E, 0xFFFF9800,
            Metallic: 0.85f, Roughness: 0.24f, EmissionStrength: 0.45f);
    }

    private static MicroVoxelBlueprint BuildStoneSphereArtifact(uint seed, int variant)
    {
        // Deep-Delver Crown-Monolith: Tiered granite & basalt spire with sapphire rune arches
        var v = new List<ToolMicroVoxel>(48);

        // Stepped plinth
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.016f, 0), new Vector3(0.116f, 0.032f, 0.116f), 0xFF2B2F36, MaterialId.RockBasalt));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.044f, 0), new Vector3(0.092f, 0.024f, 0.092f), 0xFF4F5661, MaterialId.RockGranite));

        // Four corner basalt rune pillars
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                float px = sx * 0.034f;
                float pz = sz * 0.034f;
                v.Add(new ToolMicroVoxel(new Vector3(px, 0.096f, pz), new Vector3(0.022f, 0.080f, 0.022f), 0xFF3A404A, MaterialId.RockBasalt));
                v.Add(new ToolMicroVoxel(new Vector3(px, 0.146f, pz), new Vector3(0.026f, 0.022f, 0.026f), 0xFF8A929E, MaterialId.RockGranite));
                if (variant != 1)
                {
                    v.Add(new ToolMicroVoxel(new Vector3(px, 0.168f, pz), new Vector3(0.016f, 0.022f, 0.016f), 0xFF2962FF, MaterialId.GemSapphire));
                }
            }
        }

        // Central lapis & sapphire monolith core
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.105f, 0), new Vector3(0.044f, 0.098f, 0.044f), 0xFF1A3A82, MaterialId.GemLapisLazuli));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.168f, 0), new Vector3(0.056f, 0.030f, 0.056f), 0xFF707885, MaterialId.RockGranite));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.198f, 0), new Vector3(0.036f, 0.034f, 0.036f), 0xFF448AFF, MaterialId.GemSapphire));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.228f, 0), new Vector3(0.018f, 0.026f, 0.018f), 0xFFB3E5FC, MaterialId.GemDiamond, flags: 0x01));

        if (variant == 2)
        {
            v.Add(new ToolMicroVoxel(new Vector3(0, 0.115f, 0), new Vector3(0.096f, 0.016f, 0.024f), 0xFF9AA3B0, MaterialId.RockGranite));
            v.Add(new ToolMicroVoxel(new Vector3(0, 0.115f, 0), new Vector3(0.024f, 0.016f, 0.096f), 0xFF9AA3B0, MaterialId.RockGranite));
        }

        return new MicroVoxelBlueprint(
            MythSphereKind.Stone, seed, "Deep-Delver Crown", v.ToArray(),
            MaterialId.RockGranite, 0xFF707885, 0xFF448AFF,
            Metallic: 0.22f, Roughness: 0.42f, EmissionStrength: 0.35f);
    }

    private static MicroVoxelBlueprint BuildAetherSphereArtifact(uint seed, int variant)
    {
        // Star-Weaver Astrolabe: Electrum cradle + orthogonal gyroscopic rings + levitating adamantine star core
        var v = new List<ToolMicroVoxel>(56);

        // Electrum stand
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.014f, 0), new Vector3(0.096f, 0.024f, 0.096f), 0xFF8C6D1F, MaterialId.MetalElectrum));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.044f, 0), new Vector3(0.032f, 0.040f, 0.032f), 0xFFD4AF37, MaterialId.MetalGold));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.072f, 0), new Vector3(0.068f, 0.018f, 0.028f), 0xFFFFE57F, MaterialId.MetalElectrum));

        // Outer vertical astrolabe ring (8 segments around Y = 0.17)
        const float cy = 0.172f;
        const float rOuter = 0.074f;
        for (int i = 0; i < 8; i++)
        {
            float ang = i * (MathF.PI * 0.25f);
            float rx = MathF.Cos(ang) * rOuter;
            float ry = cy + MathF.Sin(ang) * rOuter;
            uint ringCol = (i % 2 == 0) ? 0xFFFFE57Fu : 0xFFD4AF37u;
            v.Add(new ToolMicroVoxel(new Vector3(rx, ry, 0), new Vector3(0.022f, 0.022f, 0.014f), ringCol, MaterialId.MetalElectrum));
        }

        // Inner orthogonal ring around Z/X
        const float rInner = 0.052f;
        for (int i = 0; i < 8; i++)
        {
            float ang = i * (MathF.PI * 0.25f) + (variant * 0.2f);
            float rz = MathF.Cos(ang) * rInner;
            float ry = cy + MathF.Sin(ang) * rInner;
            uint ringCol = (i % 2 == 0) ? 0xFF80DEEAu : 0xFF00ACC1u;
            v.Add(new ToolMicroVoxel(new Vector3(0, ry, rz), new Vector3(0.012f, 0.018f, 0.018f), ringCol, MaterialId.MetalAdamantine));
        }

        // Floating celestial star core
        v.Add(new ToolMicroVoxel(new Vector3(0, cy, 0), new Vector3(0.036f, 0.036f, 0.036f), 0xFF00E5FF, MaterialId.GemSapphire));
        v.Add(new ToolMicroVoxel(new Vector3(0, cy, 0), new Vector3(0.018f, 0.064f, 0.018f), 0xFFE0FFFF, MaterialId.MetalAdamantine, flags: 0x01));
        v.Add(new ToolMicroVoxel(new Vector3(0, cy, 0), new Vector3(0.064f, 0.018f, 0.018f), 0xFFE0FFFF, MaterialId.MetalAdamantine));

        return new MicroVoxelBlueprint(
            MythSphereKind.Aether, seed, "Star-Weaver Astrolabe", v.ToArray(),
            MaterialId.MetalElectrum, 0xFFD4AF37, 0xFF00E5FF,
            Metallic: 0.88f, Roughness: 0.18f, EmissionStrength: 0.55f);
    }

    private static MicroVoxelBlueprint BuildEmberSphereArtifact(uint seed, int variant)
    {
        // Cinder-Heart Flamebrand: Obsidian-bronze brazier hilt + rising multi-tone fire tongues
        var v = new List<ToolMicroVoxel>(48);

        // Obsidian & bronze hilt
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.018f, 0), new Vector3(0.034f, 0.030f, 0.034f), 0xFF8C5319, MaterialId.MetalBronze));
        for (int i = 0; i < 4; i++)
        {
            v.Add(new ToolMicroVoxel(
                new Vector3(0, 0.044f + i * 0.024f, 0),
                new Vector3(0.024f, 0.024f, 0.024f),
                (i % 2 == 0) ? 0xFF1F1826u : 0xFF362A42u,
                MaterialId.RockObsidian,
                flags: 0x04));
        }

        // Flared dragonfire crucible guard
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.138f, 0), new Vector3(0.088f, 0.024f, 0.088f), 0xFFCD7F32, MaterialId.MetalBronze));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.156f, 0), new Vector3(0.068f, 0.018f, 0.068f), 0xFF8B1A1A, MaterialId.RockObsidian));

        // Layered rising flame tongues (hue-shifted deep crimson -> ember orange -> gold -> white-yellow tip)
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.186f, 0), new Vector3(0.052f, 0.042f, 0.052f), 0xFFC62828, MaterialId.GemRuby));
        v.Add(new ToolMicroVoxel(new Vector3(0.012f, 0.222f, 0.008f), new Vector3(0.038f, 0.046f, 0.038f), 0xFFEF6C00, MaterialId.GemRuby));
        v.Add(new ToolMicroVoxel(new Vector3(-0.014f, 0.214f, -0.006f), new Vector3(0.028f, 0.038f, 0.028f), 0xFFFF8F00, MaterialId.MetalGold));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.262f, 0), new Vector3(0.026f, 0.048f, 0.026f), 0xFFFFCA28, MaterialId.MetalGold));
        v.Add(new ToolMicroVoxel(new Vector3(0.006f * (variant - 1), 0.304f, 0), new Vector3(0.014f, 0.040f, 0.014f), 0xFFFFF59D, MaterialId.GemDiamond, flags: 0x01));

        // Side cinder sparks
        v.Add(new ToolMicroVoxel(new Vector3(0.036f, 0.184f, 0), new Vector3(0.016f, 0.028f, 0.016f), 0xFFFF7043, MaterialId.GemRuby));
        v.Add(new ToolMicroVoxel(new Vector3(-0.036f, 0.178f, 0), new Vector3(0.016f, 0.024f, 0.016f), 0xFFFFA726, MaterialId.MetalGold));

        return new MicroVoxelBlueprint(
            MythSphereKind.Ember, seed, "Cinder-Heart Flamebrand", v.ToArray(),
            MaterialId.MetalBronze, 0xFFCD7F32, 0xFFFF6D00,
            Metallic: 0.62f, Roughness: 0.28f, EmissionStrength: 0.62f);
    }

    private static MicroVoxelBlueprint BuildFrostSphereArtifact(uint seed, int variant)
    {
        // Rime-Bound Glacial Spire: Silver-mithril shaft + crystalline diamond-ice lattice & wings
        var v = new List<ToolMicroVoxel>(48);

        // Silver shaft
        for (int i = 0; i < 6; i++)
        {
            v.Add(new ToolMicroVoxel(
                new Vector3(0, 0.018f + i * 0.024f, 0),
                new Vector3(0.020f, 0.024f, 0.020f),
                (i % 2 == 0) ? 0xFF78909Cu : 0xFFB0BEC5u,
                MaterialId.MetalSilver,
                flags: 0x04));
        }

        // Cross-collar & crystal cage
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.162f, 0), new Vector3(0.096f, 0.018f, 0.028f), 0xFFECEFF1, MaterialId.MetalSilver));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.162f, 0), new Vector3(0.028f, 0.018f, 0.068f), 0xFFCFD8DC, MaterialId.MetalSilver));

        // Central glacial crystal spire (hue-shifted deep sapphire -> sky cyan -> crisp frost white)
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.198f, 0), new Vector3(0.044f, 0.056f, 0.044f), 0xFF1565C0, MaterialId.SolidIce));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.244f, 0), new Vector3(0.032f, 0.052f, 0.032f), 0xFF29B6F6, MaterialId.GemCrystal));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.288f, 0), new Vector3(0.018f, 0.044f, 0.018f), 0xFFE1F5FE, MaterialId.GemDiamond, flags: 0x01));

        // Crystalline lateral rime-wings
        for (int s = -1; s <= 1; s += 2)
        {
            v.Add(new ToolMicroVoxel(new Vector3(s * 0.044f, 0.198f, 0), new Vector3(0.022f, 0.044f, 0.018f), 0xFF4FC3F7, MaterialId.SolidIce));
            v.Add(new ToolMicroVoxel(new Vector3(s * 0.062f, 0.226f, 0), new Vector3(0.016f, 0.038f, 0.014f), 0xFFB3E5FC, MaterialId.GemDiamond, flags: 0x02));
            if (variant != 0)
            {
                v.Add(new ToolMicroVoxel(new Vector3(0, 0.214f, s * 0.034f), new Vector3(0.014f, 0.034f, 0.014f), 0xFF81D4FA, MaterialId.SolidIce));
            }
        }

        return new MicroVoxelBlueprint(
            MythSphereKind.Frost, seed, "Rime-Bound Spire", v.ToArray(),
            MaterialId.SolidIce, 0xFF4FC3F7, 0xFFE1F5FE,
            Metallic: 0.45f, Roughness: 0.14f, EmissionStrength: 0.42f);
    }

    private static MicroVoxelBlueprint BuildShadowSphereArtifact(uint seed, int variant)
    {
        // Veil-Walker Eclipse Crescent: Sweeping obsidian crescent moon cradling an amethyst eclipse core
        var v = new List<ToolMicroVoxel>(48);

        // Dark silvered stem
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.016f, 0), new Vector3(0.056f, 0.026f, 0.056f), 0xFF1A1624, MaterialId.RockObsidian));
        for (int i = 0; i < 4; i++)
        {
            v.Add(new ToolMicroVoxel(
                new Vector3(0, 0.042f + i * 0.024f, 0),
                new Vector3(0.022f, 0.024f, 0.022f),
                (i % 2 == 0) ? 0xFF2E2740u : 0xFF4A3F6Bu,
                MaterialId.MetalSilver));
        }

        // Sweeping crescent arc (curved in X-Y plane)
        var crescentPts = new (float x, float y, uint col)[]
        {
            (-0.068f, 0.258f, 0xFF9F86C0u),
            (-0.072f, 0.222f, 0xFF5E548Eu),
            (-0.058f, 0.184f, 0xFF332A4Au),
            (-0.030f, 0.156f, 0xFF1B1628u),
            ( 0.000f, 0.146f, 0xFF1B1628u),
            ( 0.030f, 0.156f, 0xFF1B1628u),
            ( 0.058f, 0.184f, 0xFF332A4Au),
            ( 0.072f, 0.222f, 0xFF5E548Eu),
            ( 0.068f, 0.258f, 0xFF9F86C0u),
        };
        for (int i = 0; i < crescentPts.Length; i++)
        {
            var p = crescentPts[i];
            v.Add(new ToolMicroVoxel(new Vector3(p.x, p.y, 0), new Vector3(0.026f, 0.028f, 0.020f), p.col, MaterialId.RockObsidian, flags: 0x02));
        }

        // Floating amethyst eclipse eye inside crescent
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.224f, 0), new Vector3(0.038f, 0.038f, 0.032f), 0xFF6A1B9A, MaterialId.GemAmethyst));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.224f, 0), new Vector3(0.020f, 0.026f, 0.038f), 0xFFEA80FC, MaterialId.GemAmethyst));
        if (variant >= 1)
        {
            v.Add(new ToolMicroVoxel(new Vector3(0, 0.292f, 0), new Vector3(0.016f, 0.022f, 0.016f), 0xFFCE93D8, MaterialId.GemAmethyst, flags: 0x01));
        }

        return new MicroVoxelBlueprint(
            MythSphereKind.Shadow, seed, "Veil-Walker Crescent", v.ToArray(),
            MaterialId.RockObsidian, 0xFF332A4A, 0xFFCE93D8,
            Metallic: 0.42f, Roughness: 0.22f, EmissionStrength: 0.48f);
    }

    private static MicroVoxelBlueprint BuildVerdantSphereArtifact(uint seed, int variant)
    {
        // Root-Singer World-Bough: Gnarled spiral oakwood staff with emerald leaf canopy & golden sun-bud
        var v = new List<ToolMicroVoxel>(48);

        // Twisted living oak stem
        for (int i = 0; i < 8; i++)
        {
            float spiralX = MathF.Sin(i * 0.75f + variant) * 0.012f;
            float spiralZ = MathF.Cos(i * 0.75f + variant) * 0.012f;
            uint barkCol = (i % 2 == 0) ? 0xFF6D4C2Fu : 0xFF4A301Au;
            v.Add(new ToolMicroVoxel(new Vector3(spiralX, 0.018f + i * 0.024f, spiralZ), new Vector3(0.024f, 0.026f, 0.024f), barkCol, MaterialId.WoodOak, flags: 0x04));
        }

        // Root flare at base
        v.Add(new ToolMicroVoxel(new Vector3(0.022f, 0.014f, 0), new Vector3(0.024f, 0.018f, 0.018f), 0xFF3E2616, MaterialId.WoodOak));
        v.Add(new ToolMicroVoxel(new Vector3(-0.022f, 0.014f, 0), new Vector3(0.024f, 0.018f, 0.018f), 0xFF3E2616, MaterialId.WoodOak));

        // Forked upper boughs & layered emerald canopy
        v.Add(new ToolMicroVoxel(new Vector3(-0.026f, 0.214f, 0), new Vector3(0.032f, 0.030f, 0.032f), 0xFF1B5E20, MaterialId.FloraLeaves));
        v.Add(new ToolMicroVoxel(new Vector3(0.028f, 0.222f, 0.012f), new Vector3(0.034f, 0.030f, 0.034f), 0xFF2E7D32, MaterialId.FloraLeaves));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.242f, -0.014f), new Vector3(0.044f, 0.032f, 0.044f), 0xFF43A047, MaterialId.FloraLeaves));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.268f, 0), new Vector3(0.032f, 0.024f, 0.032f), 0xFF81C784, MaterialId.FloraLeaves));

        // Golden-emerald sun-blossom core
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.290f, 0), new Vector3(0.024f, 0.026f, 0.024f), 0xFFFFB300, MaterialId.GemEmerald));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.310f, 0), new Vector3(0.014f, 0.018f, 0.014f), 0xFFFFEE58, MaterialId.MetalGold, flags: 0x01));

        return new MicroVoxelBlueprint(
            MythSphereKind.Verdant, seed, "Root-Singer World-Bough", v.ToArray(),
            MaterialId.WoodOak, 0xFF43A047, 0xFFA5D6A7,
            Metallic: 0.14f, Roughness: 0.48f, EmissionStrength: 0.32f);
    }

    private static MicroVoxelBlueprint BuildQuicksilverSphereArtifact(uint seed, int variant)
    {
        // Mercurial Twin-Helix Chalice: Platinum cup + swirling liquid silver tendrils + crystal pearl
        var v = new List<ToolMicroVoxel>(48);

        // Chalice foot & stem
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.014f, 0), new Vector3(0.074f, 0.020f, 0.074f), 0xFF546E7A, MaterialId.MetalPlatinum));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.048f, 0), new Vector3(0.024f, 0.050f, 0.024f), 0xFF90A4AE, MaterialId.MetalSilver));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.082f, 0), new Vector3(0.044f, 0.018f, 0.044f), 0xFFCFD8DC, MaterialId.MetalPlatinum));

        // Chalice bowl
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.114f, 0), new Vector3(0.084f, 0.048f, 0.084f), 0xFFB0BEC5, MaterialId.MetalSilver));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.138f, 0), new Vector3(0.094f, 0.016f, 0.094f), 0xFFECEFF1, MaterialId.MetalPlatinum));
        // Shimmering liquid quicksilver surface
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.146f, 0), new Vector3(0.070f, 0.010f, 0.070f), 0xFFFFFFFF, MaterialId.MetalSilver));

        // Twin helical quicksilver ribbons spiraling up around a suspended pearl
        for (int i = 0; i < 6; i++)
        {
            float ang = i * 0.85f + (variant * 0.5f);
            float r = 0.042f - i * 0.004f;
            float y = 0.162f + i * 0.022f;
            v.Add(new ToolMicroVoxel(new Vector3(MathF.Cos(ang) * r, y, MathF.Sin(ang) * r), new Vector3(0.016f, 0.020f, 0.016f), 0xFFE0F7FA, MaterialId.MetalSilver));
            v.Add(new ToolMicroVoxel(new Vector3(-MathF.Cos(ang) * r, y, -MathF.Sin(ang) * r), new Vector3(0.016f, 0.020f, 0.016f), 0xFFB0BEC5, MaterialId.MetalPlatinum));
        }

        // Levitating mercurial pearl
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.228f, 0), new Vector3(0.032f, 0.032f, 0.032f), 0xFF80DEEA, MaterialId.GemCrystal));
        v.Add(new ToolMicroVoxel(new Vector3(0, 0.228f, 0), new Vector3(0.018f, 0.042f, 0.018f), 0xFFFFFFFF, MaterialId.GemDiamond, flags: 0x01));

        return new MicroVoxelBlueprint(
            MythSphereKind.Quicksilver, seed, "Mercurial Helix Chalice", v.ToArray(),
            MaterialId.MetalSilver, 0xFFCFD8DC, 0xFF80DEEA,
            Metallic: 0.94f, Roughness: 0.10f, EmissionStrength: 0.38f);
    }
}
