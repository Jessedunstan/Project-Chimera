namespace Chimera.Core.Macro.Structures;

/// <summary>
/// Categorization of authentic procedural voxel structures.
/// Satisfies Law IV (Voxel Primacy - zero primitive BoxMesh mockups, 100% discrete VoxelWorld voxels),
/// Law V (Zero Hardcoding - derived from seed and surface terrain), and Law XI (DF Test).
/// </summary>
public enum StructureType : byte
{
    None = 0,

    /// <summary>Colossal mountain-height Redwood / Yggdrasil tree (70-110m tall) with hollow core, spiral ramp, and multi-tier canopies.</summary>
    MountainGiantRedwoodTree = 1,

    /// <summary>Fortified subterranean or surface Dwarven fortress outpost with granite battlements, forge chimneys, and anvil hearth.</summary>
    DwarvenMiningFortress = 2,

    /// <summary>Ancient mossy stone shrine with towering pillars, rune altar, and crypt stairway descending to caverns.</summary>
    AncientOvergrownShrine = 3,

    /// <summary>Arid sandstone sun pyramid with chiseled gold sanctum and hidden subterranean tomb.</summary>
    DesertSunPyramid = 4,

    /// <summary>Troglodyte subterranean living burrow featuring an authentic inverted U-bend siphon air-trap (Law XI compliant).</summary>
    TroglodyteSiphonBurrow = 5,

    /// <summary>Pandora sky island celestial altar with quartzite pillars, crystal conduits, and cascading waterfall font.</summary>
    PandoraSkyAltar = 6,

    /// <summary>Oceanic sunken shipwreck with waterlogged oak timbers, broken mast, and buried sea-chest vault.</summary>
    OceanSunkenShipwreck = 7,

    /// <summary>Plains and meadow agricultural settlement outpost with timber log huts, stone hearth, and grain silos.</summary>
    PlainsAgriculturalOutpost = 8,

    /// <summary>Taiga and icy frontier pillager watchtower with reinforced pine palisades, archer crow's nest, and iron cage.</summary>
    FrontierWatchtower = 9,

    /// <summary>Windswept and mountain-top ruin with granite crumbling arches, cracked flagstones, and forgotten cellar.</summary>
    AlpineAncientRuin = 10,

    /// <summary>Dark obsidian and basalt necromancer spire with spiral stone steps, ritual altar, and secret slab library (Law IV & XI compliant).</summary>
    NecromancerSpireTower = 11
}
