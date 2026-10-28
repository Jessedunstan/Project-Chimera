using System;

namespace Chimera.Staging.DwarfFortress.Crafting;

/// <summary>
/// Canonical Dwarf Fortress Strange Mood classifications.
/// </summary>
public enum DfStrangeMoodType : byte
{
    None = 0,
    Fey = 1,        // Standard mood, communicates demands clearly, gains massive skill XP
    Secretive = 2,  // Hides actions, mutters cryptic clues, standard artifact
    Possessed = 3,  // Driven by outside force, creates artifact but gains 0 skill XP
    Fell = 4,       // Sinister mood: murders fellow citizen to harvest their bones and skin!
    Macabre = 5     // Morbid mood: demands bones, skulls, and vermin corpses
}

/// <summary>
/// Psychological failure states if a strange mood times out unsatisfied.
/// </summary>
public enum DfInsanityType : byte
{
    None = 0,
    Melancholy = 1, // Complete despair: refuses to eat/drink, drowns in river
    Berserk = 2,    // Violent madness: attacks friends, foes, and animals on sight
    Catatonic = 3   // Stark raving mad: babbling and wandering aimlessly
}

/// <summary>
/// Material demands required by the artisan before commencing artifact construction.
/// </summary>
[Flags]
public enum DfCraftingDemandFlags : ushort
{
    None = 0,
    WoodLogs = 1 << 0,
    CutGems = 1 << 1,
    RoughGems = 1 << 2,
    MetalBars = 1 << 3,
    RawStone = 1 << 4,
    Cloth = 1 << 5,
    Bones = 1 << 6,
    Shells = 1 << 7
}
