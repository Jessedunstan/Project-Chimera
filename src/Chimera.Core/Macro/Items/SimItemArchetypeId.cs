using System;

namespace Chimera.Core.Macro.Items;

/// <summary>
/// Authoritative canonical archetype identifier for all simulated items across Project Chimera.
/// Pure C# Core enum with zero presentation or rendering references.
/// Serves as the single source of truth for simulation identity, kinematics, and trade.
/// </summary>
public enum SimItemArchetypeId : ushort
{
    None = 0,

    // --- Mining & Hand Tools (DF / MC) ---
    IronPickaxe = 1,
    SteelBattleaxe = 2,
    ExcavationSpade = 3,
    SurgicalScalpel = 4,
    SmithingHammer = 5,
    CarvingDagger = 6,
    FishingRod = 7,

    // --- Weapons & Defense (DF / RimWorld) ---
    GladiusSword = 8,
    IronSpear = 9,
    HuntingCrossbow = 10,
    RoundShield = 11,
    DwarvenWarhammer = 12,
    AdamantineBlade = 13,
    QuiverOfBolts = 14,

    // --- Dwarven Engineering & Mechanisms (RimWorld Automata Adapted) ---
    ClockworkAutomatonCore = 15,
    SteamBoilerPressureValve = 16,
    PneumaticSteamPiston = 17,
    TorsionGearAssembly = 18,
    FirefoamAlchemicalFlask = 19,
    RunicMoodResonator = 20,

    // --- Runic Prosthetics & Dwarven Grafts (RimWorld Bionics Adapted) ---
    IronwoodPegLeg = 21,
    LivingBranchHand = 22,
    DwarvenClockworkArm = 23,
    DwarvenClockworkLeg = 24,
    MythrilRunicSpine = 25,
    DragonEyeJewel = 26,

    // --- Alchemical Substances & Brews (RimWorld Drugs Adapted) ---
    HealrootHerbalPoultice = 27,
    HeartyDwarvenAle = 28,
    DreamweedHerbSachet = 29,
    MoonDustSpiritVial = 30,
    CinderTincture = 31,
    BerserkerWarDraught = 32,
    TrollSalvePot = 33,

    // --- Lighting, Utility & Containers (DF / MC) ---
    MinersSafetyTorch = 34,
    SoulSoilLantern = 35,
    BestiaryLoreLens = 36,
    IronBandedWaterBucket = 37,
    VolcanicMagmaCrucible = 38,
    ExpeditionRucksack = 39,

    // --- Organics, Crops & Severed Gibs (DF / RimWorld / MC) ---
    PlumpHelmetMushroom = 40,
    PigTailTextileStalk = 41,
    CaveWheatSheaf = 42,
    SweetPodBulb = 43,
    WildHealrootSpecimen = 44,
    SeveredHumanoidEar = 45,
    ExtractedCanineTooth = 46,
    AnimalTibiaBone = 47,
    CaveMushroomStew = 48,
    HardtackDwarfBread = 49,
    BioluminescentSporePod = 50,
    RawFleshMorsel = 51,

    // --- Voxel Blocks & Refined Slabs (DF / MC) ---
    GraniteVoxelBlock = 52,
    BasaltVoxelBlock = 53,
    LimestoneVoxelBlock = 54,
    AdamantineWafer = 55,

    // --- Protective Subterranean Gear (Law I, IV, VIII, IX) ---
    SporeFilterGasMask = 56,

    // --- Runic Artifacts & Atmospheric Moisture Transducers (Law XI & Scenario 37/35) ---
    RunicSpringBucket = 57,
    ShatteredSpireShard = 58,

    // --- Dwarven Brews, Crafted Artifacts & Strange Mood Demand Materials (P1-B) ---
    DwarvenWine = 59,
    DwarvenBeer = 60,
    DwarvenRum = 61,
    CraftedArtifact = 62,
    TimberWoodLog = 63,
    RoughGemstone = 64,
    CutGemstone = 65,
    ForgedMetalIngot = 66,
    WovenClothRoll = 67,
    ChitinShellPlate = 68,

    // --- Sea trade goods of the NPC economy (coast markets) ---
    DriedSeaFish = 69,
    DiverAirBladder = 70,

    // --- Hero fate (the Earth Forge encounter) ---
    EmberHeartAmulet = 71,

    // --- Wandering mage merchants (ids 72 - 75): a carved Dwarven rune that enchants one item (RuneEnchanting) ---
    Runestone = 72
}
