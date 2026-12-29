using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Authoritative simulation registry of all canonical item archetypes in Project Chimera.
/// Backed by a flat array indexed by (ushort)SimItemArchetypeId for O(1) zero-allocation access.
/// 
/// Enforces Model-View Parity:
/// Presentation layers (MicroVoxelItemCatalog, Viewport, HUD) are strictly consumers of this registry.
/// </summary>
public static class SimItemArchetypeRegistry
{
    private const int MaxArchetypeCount = 128;
    private static readonly SimItemArchetypeDefinition[] Table = new SimItemArchetypeDefinition[MaxArchetypeCount];
    private static readonly Dictionary<string, SimItemArchetypeId> NameLookup = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<SimItemArchetypeDefinition> AllRegisteredList = new();
    private static readonly string[] CanonicalKeys = new string[MaxArchetypeCount];

    static SimItemArchetypeRegistry()
    {
        InitializeRegistry();
    }

    public static IReadOnlyList<SimItemArchetypeDefinition> AllArchetypes => AllRegisteredList;

    public static SimItemArchetypeDefinition GetDefinition(SimItemArchetypeId id)
    {
        ushort idx = (ushort)id;
        return idx < MaxArchetypeCount ? Table[idx] : Table[0];
    }

    public static bool TryGetDefinition(string name, out SimItemArchetypeDefinition def)
    {
        if (NameLookup.TryGetValue(name, out var id))
        {
            def = GetDefinition(id);
            return true;
        }
        def = default;
        return false;
    }

    /// <summary>Returns the canonical key of an item (for example "iron_pickaxe"), or an empty string for an id that is not registered.</summary>
    public static string GetCanonicalKey(SimItemArchetypeId id)
    {
        ushort idx = (ushort)id;
        return idx < MaxArchetypeCount ? CanonicalKeys[idx] ?? string.Empty : string.Empty;
    }

    private static void Register(
        SimItemArchetypeId id,
        string canonicalKey,
        MaterialId material,
        float massKg,
        float sharpness,
        float contactAreaMm2,
        float yieldKpa,
        SimItemClassification classification,
        SimItemCapabilityFlags capabilities = SimItemCapabilityFlags.None)
    {
        var def = new SimItemArchetypeDefinition(id, material, massKg, sharpness, contactAreaMm2, yieldKpa, classification, capabilities);
        ushort idx = (ushort)id;
        Table[idx] = def;
        CanonicalKeys[idx] = canonicalKey;
        NameLookup[canonicalKey] = id;
        NameLookup[id.ToString()] = id;
        AllRegisteredList.Add(def);
    }

    private static void InitializeRegistry()
    {
        // 1. Mining & Hand Tools
        Register(SimItemArchetypeId.IronPickaxe, "iron_pickaxe", MaterialId.MetalIron, 2.45f, 0.85f, 18.0f, 4800f, SimItemClassification.Tool);
        Register(SimItemArchetypeId.SteelBattleaxe, "steel_battleaxe", MaterialId.MetalSteel, 3.20f, 0.92f, 32.0f, 6400f, SimItemClassification.Tool | SimItemClassification.WeaponEdged);
        Register(SimItemArchetypeId.ExcavationSpade, "iron_shovel", MaterialId.MetalIron, 1.85f, 0.35f, 120.0f, 2400f, SimItemClassification.Tool);
        Register(SimItemArchetypeId.SurgicalScalpel, "surgical_scalpel", MaterialId.MetalSteel, 0.12f, 1.00f, 3.5f, 8500f, SimItemClassification.Tool | SimItemClassification.WeaponEdged);
        Register(SimItemArchetypeId.SmithingHammer, "smithing_hammer", MaterialId.MetalBronze, 4.10f, 0.05f, 85.0f, 5200f, SimItemClassification.Tool | SimItemClassification.WeaponBlunt);
        Register(SimItemArchetypeId.CarvingDagger, "carving_dagger", MaterialId.MetalSteel, 0.45f, 0.95f, 8.0f, 7200f, SimItemClassification.Tool | SimItemClassification.WeaponEdged);
        Register(SimItemArchetypeId.FishingRod, "fishing_rod", MaterialId.WoodOak, 0.65f, 0.10f, 6.0f, 1200f, SimItemClassification.Tool);

        // 2. Weapons & Defense
        Register(SimItemArchetypeId.GladiusSword, "gladius_sword", MaterialId.MetalSteel, 1.40f, 0.90f, 22.0f, 6800f, SimItemClassification.WeaponEdged);
        Register(SimItemArchetypeId.IronSpear, "iron_spear", MaterialId.MetalIron, 2.10f, 0.88f, 14.0f, 5400f, SimItemClassification.WeaponEdged);
        Register(SimItemArchetypeId.HuntingCrossbow, "hunting_crossbow", MaterialId.WoodOak, 2.80f, 0.90f, 10.0f, 3200f, SimItemClassification.BallisticMissile);
        Register(SimItemArchetypeId.RoundShield, "round_shield", MaterialId.WoodOak, 3.60f, 0.00f, 350.0f, 4200f, SimItemClassification.WeaponBlunt);
        Register(SimItemArchetypeId.DwarvenWarhammer, "warhammer", MaterialId.MetalSteel, 4.80f, 0.02f, 95.0f, 6200f, SimItemClassification.WeaponBlunt);
        Register(SimItemArchetypeId.AdamantineBlade, "adamantine_blade", MaterialId.MetalAdamantine, 0.35f, 1.80f, 1.2f, 98000f, SimItemClassification.WeaponEdged);
        Register(SimItemArchetypeId.QuiverOfBolts, "quiver_bolts", MaterialId.MetalIron, 1.60f, 0.85f, 12.0f, 4800f, SimItemClassification.BallisticMissile);

        // 3. Dwarven Engineering & Mechanisms
        Register(SimItemArchetypeId.ClockworkAutomatonCore, "clockwork_core", MaterialId.MetalBronze, 3.80f, 0.05f, 60.0f, 5400f, SimItemClassification.EngineeringMechanism);
        Register(SimItemArchetypeId.SteamBoilerPressureValve, "steam_valve", MaterialId.MetalBronze, 5.20f, 0.00f, 110.0f, 5800f, SimItemClassification.EngineeringMechanism);
        Register(SimItemArchetypeId.PneumaticSteamPiston, "pneumatic_piston", MaterialId.MetalBronze, 6.50f, 0.10f, 90.0f, 6200f, SimItemClassification.EngineeringMechanism);
        Register(SimItemArchetypeId.TorsionGearAssembly, "gear_mechanism", MaterialId.MetalBronze, 2.90f, 0.05f, 70.0f, 4800f, SimItemClassification.EngineeringMechanism);
        Register(SimItemArchetypeId.FirefoamAlchemicalFlask, "firefoam_flask", MaterialId.MetalBronze, 2.40f, 0.00f, 80.0f, 3200f, SimItemClassification.EngineeringMechanism);
        Register(SimItemArchetypeId.RunicMoodResonator, "runic_resonator", MaterialId.RockGranite, 1.80f, 0.10f, 40.0f, 4200f, SimItemClassification.EngineeringMechanism);

        // 4. Runic Prosthetics & Grafts
        Register(SimItemArchetypeId.IronwoodPegLeg, "ironwood_peg_leg", MaterialId.WoodOak, 2.10f, 0.00f, 110.0f, 1800f, SimItemClassification.RunicProsthetic);
        Register(SimItemArchetypeId.LivingBranchHand, "living_branch_hand", MaterialId.WoodOak, 0.85f, 0.10f, 35.0f, 1600f, SimItemClassification.RunicProsthetic);
        Register(SimItemArchetypeId.DwarvenClockworkArm, "clockwork_arm", MaterialId.MetalBronze, 4.60f, 0.15f, 45.0f, 5600f, SimItemClassification.RunicProsthetic);
        Register(SimItemArchetypeId.DwarvenClockworkLeg, "clockwork_leg", MaterialId.MetalBronze, 5.80f, 0.10f, 75.0f, 5900f, SimItemClassification.RunicProsthetic);
        Register(SimItemArchetypeId.MythrilRunicSpine, "mythril_spine", MaterialId.MetalSteel, 1.25f, 0.00f, 30.0f, 8500f, SimItemClassification.RunicProsthetic);
        Register(SimItemArchetypeId.DragonEyeJewel, "dragon_eye_jewel", MaterialId.RockGranite, 0.15f, 0.00f, 15.0f, 9200f, SimItemClassification.RunicProsthetic);

        // 5. Alchemical Substances & Brews
        Register(SimItemArchetypeId.HealrootHerbalPoultice, "herbal_poultice", MaterialId.FloraPlumpHelmet, 0.30f, 0.00f, 50.0f, 150f, SimItemClassification.AlchemicalConsumable);
        Register(SimItemArchetypeId.HeartyDwarvenAle, "dwarven_ale", MaterialId.SoilSilt, 0.90f, 0.00f, 65.0f, 400f, SimItemClassification.AlchemicalConsumable);
        Register(SimItemArchetypeId.DreamweedHerbSachet, "dreamweed_sachet", MaterialId.FloraSporeCap, 0.10f, 0.00f, 25.0f, 80f, SimItemClassification.AlchemicalConsumable);
        Register(SimItemArchetypeId.MoonDustSpiritVial, "moondust_vial", MaterialId.RockLimestone, 0.15f, 0.00f, 15.0f, 350f, SimItemClassification.AlchemicalConsumable);
        Register(SimItemArchetypeId.CinderTincture, "cinder_tincture", MaterialId.MetalBronze, 0.25f, 0.00f, 20.0f, 500f, SimItemClassification.AlchemicalConsumable);
        Register(SimItemArchetypeId.BerserkerWarDraught, "berserker_draught", MaterialId.Bone, 0.60f, 0.00f, 35.0f, 850f, SimItemClassification.AlchemicalConsumable);
        Register(SimItemArchetypeId.TrollSalvePot, "troll_salve", MaterialId.RockLimestone, 0.45f, 0.00f, 30.0f, 650f, SimItemClassification.AlchemicalConsumable);

        // 6. Lighting, Utility & Containers
        Register(SimItemArchetypeId.MinersSafetyTorch, "safety_torch", MaterialId.WoodOak, 0.85f, 0.00f, 45.0f, 600f, SimItemClassification.LightingUtility);
        Register(SimItemArchetypeId.SoulSoilLantern, "soul_lantern", MaterialId.MetalIron, 1.40f, 0.00f, 60.0f, 1800f, SimItemClassification.LightingUtility);
        Register(SimItemArchetypeId.BestiaryLoreLens, "bestiary_lens", MaterialId.MetalSteel, 0.65f, 0.00f, 30.0f, 4500f, SimItemClassification.Tool);
        Register(SimItemArchetypeId.IronBandedWaterBucket, "water_bucket", MaterialId.MetalIron, 2.20f, 0.00f, 180.0f, 1800f, SimItemClassification.Tool);
        Register(SimItemArchetypeId.VolcanicMagmaCrucible, "magma_crucible", MaterialId.RockBasalt, 4.50f, 0.00f, 200.0f, 6200f, SimItemClassification.Tool);
        Register(SimItemArchetypeId.ExpeditionRucksack, "backpack", MaterialId.WoodOak, 1.80f, 0.00f, 250.0f, 1200f, SimItemClassification.WearableContainer);

        // 7. Organics, Crops & Severed Gibs
        Register(SimItemArchetypeId.PlumpHelmetMushroom, "plump_helmet", MaterialId.FloraPlumpHelmet, 0.35f, 0.00f, 65.0f, 120f, SimItemClassification.CropOrFood);
        Register(SimItemArchetypeId.PigTailTextileStalk, "pig_tail", MaterialId.FloraSporeCap, 0.25f, 0.00f, 30.0f, 90f, SimItemClassification.CropOrFood);
        Register(SimItemArchetypeId.CaveWheatSheaf, "cave_wheat", MaterialId.FloraCaveWheat, 0.45f, 0.00f, 50.0f, 80f, SimItemClassification.CropOrFood);
        Register(SimItemArchetypeId.SweetPodBulb, "sweet_pod", MaterialId.FloraPlumpHelmet, 0.40f, 0.00f, 45.0f, 110f, SimItemClassification.CropOrFood);
        Register(SimItemArchetypeId.WildHealrootSpecimen, "healroot_plant", MaterialId.FloraPlumpHelmet, 0.50f, 0.00f, 40.0f, 140f, SimItemClassification.CropOrFood);
        Register(SimItemArchetypeId.SeveredHumanoidEar, "severed_ear", MaterialId.Bone, 0.05f, 0.00f, 15.0f, 45f, SimItemClassification.OrganicGib);
        Register(SimItemArchetypeId.ExtractedCanineTooth, "extracted_tooth", MaterialId.Bone, 0.02f, 0.40f, 4.0f, 1500f, SimItemClassification.OrganicGib);
        Register(SimItemArchetypeId.AnimalTibiaBone, "creature_bone", MaterialId.Bone, 0.85f, 0.15f, 40.0f, 1800f, SimItemClassification.OrganicGib);
        Register(SimItemArchetypeId.CaveMushroomStew, "mushroom_stew", MaterialId.WoodOak, 0.55f, 0.00f, 85.0f, 200f, SimItemClassification.CropOrFood);
        Register(SimItemArchetypeId.HardtackDwarfBread, "dwarf_bread", MaterialId.SoilSilt, 0.95f, 0.05f, 90.0f, 1400f, SimItemClassification.CropOrFood);
        Register(SimItemArchetypeId.BioluminescentSporePod, "spore_pod", MaterialId.FloraSporeCap, 0.20f, 0.00f, 25.0f, 60f, SimItemClassification.OrganicGib);
        Register(SimItemArchetypeId.RawFleshMorsel, "raw_meat", MaterialId.Bone, 0.75f, 0.00f, 55.0f, 90f, SimItemClassification.CropOrFood);

        // 8. Voxel Blocks & Refined Slabs
        Register(SimItemArchetypeId.GraniteVoxelBlock, "granite_block", MaterialId.RockGranite, 27.0f, 0.10f, 400.0f, 4800f, SimItemClassification.SolidVoxelBlock);
        Register(SimItemArchetypeId.BasaltVoxelBlock, "basalt_block", MaterialId.RockBasalt, 29.5f, 0.12f, 400.0f, 6200f, SimItemClassification.SolidVoxelBlock);
        Register(SimItemArchetypeId.LimestoneVoxelBlock, "limestone_block", MaterialId.RockLimestone, 24.0f, 0.05f, 400.0f, 2200f, SimItemClassification.SolidVoxelBlock);
        Register(SimItemArchetypeId.AdamantineWafer, "adamantine_wafer", MaterialId.MetalAdamantine, 0.50f, 1.00f, 150.0f, 95000f, SimItemClassification.SolidVoxelBlock);

        // 9. Protective Subterranean Gear & Runic Artifacts (Law I, IV, VIII, IX)
        Register(SimItemArchetypeId.SporeFilterGasMask, "spore_gas_mask", MaterialId.MetalBronze, 1.20f, 0.00f, 150.0f, 3200f, SimItemClassification.WearableContainer, SimItemCapabilityFlags.WearableApparel | SimItemCapabilityFlags.RespiratoryApparatus);
        Register(SimItemArchetypeId.RunicSpringBucket, "runic_spring_bucket", MaterialId.MetalSteel, 3.80f, 0.00f, 300.0f, 5400f, SimItemClassification.Tool, SimItemCapabilityFlags.FluidContainer | SimItemCapabilityFlags.RunicTransducer);
        Register(SimItemArchetypeId.ShatteredSpireShard, "shattered_spire_shard", MaterialId.ShatteredSpireStone, 2.50f, 0.15f, 120.0f, 24000f, SimItemClassification.SolidVoxelBlock);

        // 10. Dwarven Brews, Crafted Artifacts & Strange Mood Demand Materials (P1-B)
        Register(SimItemArchetypeId.DwarvenWine, "dwarven_wine", MaterialId.FloraPlumpHelmet, 1.15f, 0.00f, 35.0f, 95f, SimItemClassification.AlchemicalConsumable);
        Register(SimItemArchetypeId.DwarvenBeer, "dwarven_beer", MaterialId.FloraCaveWheat, 1.15f, 0.00f, 35.0f, 80f, SimItemClassification.AlchemicalConsumable);
        Register(SimItemArchetypeId.DwarvenRum, "dwarven_rum", MaterialId.FloraPlumpHelmet, 1.10f, 0.00f, 35.0f, 120f, SimItemClassification.AlchemicalConsumable);
        Register(SimItemArchetypeId.CraftedArtifact, "crafted_artifact", MaterialId.MetalAdamantine, 3.20f, 0.90f, 450.0f, 12000f, SimItemClassification.WeaponEdged);
        Register(SimItemArchetypeId.TimberWoodLog, "timber_wood_log", MaterialId.WoodOak, 18.0f, 0.05f, 220.0f, 650f, SimItemClassification.SolidVoxelBlock);
        Register(SimItemArchetypeId.RoughGemstone, "rough_gemstone", MaterialId.GemSapphire, 0.80f, 0.25f, 120.0f, 3200f, SimItemClassification.SolidVoxelBlock);
        Register(SimItemArchetypeId.CutGemstone, "cut_gemstone", MaterialId.GemSapphire, 0.45f, 0.65f, 120.0f, 6800f, SimItemClassification.SolidVoxelBlock);
        Register(SimItemArchetypeId.ForgedMetalIngot, "forged_metal_ingot", MaterialId.MetalSteel, 7.80f, 0.35f, 320.0f, 4500f, SimItemClassification.SolidVoxelBlock);
        Register(SimItemArchetypeId.WovenClothRoll, "woven_cloth_roll", MaterialId.FloraSporeCap, 1.20f, 0.00f, 95.0f, 90f, SimItemClassification.OrganicGib);
        Register(SimItemArchetypeId.ChitinShellPlate, "chitin_shell_plate", MaterialId.Bone, 1.60f, 0.20f, 110.0f, 2400f, SimItemClassification.OrganicGib);

        // 11. Sea trade goods of the NPC economy (coast markets make them from their water columns)
        Register(SimItemArchetypeId.DriedSeaFish, "dried_sea_fish", MaterialId.Bone, 0.60f, 0.00f, 60.0f, 90f, SimItemClassification.CropOrFood);
        // A waxed gut bladder with a bone mouthpiece: it holds one more lungful of air (MainWorld: +1 full breath while carried).
        Register(SimItemArchetypeId.DiverAirBladder, "diver_air_bladder", MaterialId.Bone, 0.90f, 0.00f, 140.0f, 900f, SimItemClassification.WearableContainer);

        // 12. Hero fate: the amulet of the Earth Forge (worn on the neck; it mends a mortal wound)
        Register(SimItemArchetypeId.EmberHeartAmulet, "ember_heart_amulet", MaterialId.MetalGold, 0.12f, 0.00f, 20.0f, 9000f, SimItemClassification.WearableContainer, SimItemCapabilityFlags.WearableApparel);

        // 13. A rune stone of a wandering mage: a slate disc with a cut Dwarven rune; applied to an item, it enchants it (RuneEnchanting).
        Register(SimItemArchetypeId.Runestone, "runestone", MaterialId.RockSlate, 0.40f, 0.00f, 60.0f, 4000f, SimItemClassification.RunicProsthetic);
    }
}
