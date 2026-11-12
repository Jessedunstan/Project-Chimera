using System;

namespace Chimera.Core.Macro.Flora;

/// <summary>
/// Authoritative catalog of all 19 tree species across Dwarf Fortress, Minecraft, and RimWorld.
/// Pure C# Core enum with zero presentation references.
/// </summary>
public enum UniversalTreeSpeciesId : byte
{
    None = 0,

    // --- Dwarf Fortress Subterranean Fungi Trees (1 - 6) ---
    TowerCap = 1,       // Monumental round fungal umbrella with fibrous white trunk
    Fungiwood = 2,      // Twisted iridescent subterranean tree with shelf fungi
    SporeTree = 3,      // Tall conical subterranean fungus pulsing spore pods
    GoblinCap = 4,      // Crimson capped subterranean fungus with jagged gill edges
    BlackCap = 5,       // Deep charcoal dense umbrella fungus thriving in dark chasms
    BloodThorn = 6,     // Dense, thorny dark red fibrous subterranean briar tree

    // --- Minecraft Surface & Cavern Trees (7 - 13) ---
    Oak = 7,            // Classic sturdy branching trunk with broad rounded canopy
    Birch = 8,          // Slender white trunk with charcoal markings and vibrant canopy
    Spruce = 9,         // Towering straight conifer with horizontal stepped needle tiers
    DarkOak = 10,       // Massive 2x2 thick dark trunk with sprawling roof canopy
    Acacia = 11,        // Diagonal crooked zig-zagging trunk with flat savanna plates
    Jungle = 12,        // Monumental towering trunk with canopy vines and leafy top
    Mangrove = 13,      // Elevated prop stilt roots spanning mud/water with hanging foliage

    // --- RimWorld Cavern & Exotic Trees (14 - 19) ---
    AnimaTree = 14,     // Sacred psychically resonant tree with glowing cyan psylink needles
    GauranlenTree = 15, // Symbiotic dryad tree with warm amber-orange foliage and pod bulbs
    SaguaroCactus = 16, // Segmented succulent desert column with right-angled upward arms
    WillowTree = 17,    // Weeping bowed crown with tendrils drooping toward the floor
    CavernBamboo = 18,  // Segmented fast-growing vertical green stalks in tight groves
    TeakTree = 19,      // Heavy dense hardwood with broad tiered timber foliage

    // --- Minecraft Nether & End Exotic Flora (Better MC) (20 - 22) ---
    CrimsonFungus = 20, // Nether crimson fungal tree with weeping vines and shroomlight clusters
    WarpedFungus = 21,  // Nether cyan warped fungal tree with twisting upward vines
    ChorusPlant = 22    // End dimension branching purple modular stalks with chorus flowers
}

/// <summary>
/// Continuous growth stages for living procedural trees.
/// </summary>
public enum TreeGrowthStage : byte
{
    Sapling = 0,    // Freshly planted seed / shoot (1-2 voxels)
    Sprout = 1,     // Young growing sapling with budding foliage (3-5 voxels)
    Mature = 2,     // Fully formed adult specimen with authentic species morphology
    Ancient = 3     // Monumental elder specimen with sprawling root systems and expanded canopy
}
