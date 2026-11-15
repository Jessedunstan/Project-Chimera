namespace Chimera.Core.Macro.Biomes;

/// <summary>
/// Strongly-typed 16-bit identifier for surface, subterranean, and atmospheric biomes.
/// Encompasses Minecraft standard biomes, Dwarf Fortress surface/cavern environments,
/// and novel procedural biomes (Pandora Floating Islands, Giant Redwood Groves, Crystal Grottos).
/// </summary>
public enum BiomeId : ushort
{
    None = 0,

    // --- Minecraft Surface Biomes ---
    Plains = 1,
    Forest = 2,
    BirchForest = 3,
    DarkForest = 4,
    Taiga = 5,
    SnowyTundra = 6,
    Desert = 7,
    Savanna = 8,
    Jungle = 9,
    BadlandsMesa = 10,
    Swamp = 11,
    MangroveSwamp = 12,
    MushroomFields = 13,
    DeepDark = 14,

    // --- Dwarf Fortress Surface & Cavern Biomes ---
    DfGlacialWasteland = 20,
    DfPeatBog = 21,
    DfVolcanicCaldera = 22,
    DfSiltBasin = 23,
    DfTowerCapForest = 24, // Cavern Layer 1
    DfSunkenSea = 25,      // Cavern Layer 2
    DfMagmaSea = 26,       // Cavern Layer 3

    // --- Novel Requested Biomes ---
    PandoraFloatingIslands = 30, // Avatar-style sky islands, waterfalls, hanging roots (Y = 130..210)
    GiantRedwoodCanopyGrove = 31, // Mountain-height colossal Redwood / Yggdrasil trees
    SubterraneanCrystalGrotto = 32, // Deep luminous azure crystal caverns & subterranean springs

    // Sprint 2: Minecraft parity - oceans, shores, alpine, cherry/meadow/flower, bamboo, old growth
    Ocean = 40,
    DeepOcean = 41,
    FrozenOcean = 42,
    Beach = 43,
    StonyShore = 44,
    WindsweptHills = 45,
    FrozenPeaks = 46,
    IceSpikes = 47,
    CherryGrove = 48,
    Meadow = 49,
    FlowerForest = 50,
    BambooJungle = 51,
    OldGrowthTaiga = 52,

    // Sprint 2: Dwarf Fortress parity surface biomes
    DfShrubland = 53,
    DfGrassland = 54,
    DfRockyWasteland = 55,
    DfMarsh = 56,

    // Sprint 2: extra subterranean biomes
    SubterraneanLushCaves = 57,
    SubterraneanDripstoneCaverns = 58
}
