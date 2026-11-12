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
    PandoraSkyAltar = 6
}
