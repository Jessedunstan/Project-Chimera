using System;

namespace Chimera.Core.Ecology;

/// <summary>
/// Authoritative Creature Species Taxonomy for Project Chimera.
/// Strictly enforces Law I, Law IV, and Law X:
/// Every biological entity possesses an authoritative unmanaged record defining its
/// phenotypic dimensions, trophic level, mass scaling, and anatomical socket count.
/// </summary>
public enum CreatureSpeciesId : byte
{
    None = 0,

    // Intelligent Humanoids
    Dwarf = 1,
    HighElf = 2,
    Human = 3,
    Goblin = 4,

    // Subterranean Fauna & Troglodytes
    SubterraneanTroglodyte = 10,
    CavernQuadruped = 11,

    // Rain World Trophic Lineage Lizards
    GreenLizard = 20,
    PinkLizard = 21,
    RedLizardApex = 22,
    WhiteLizard = 23,
    CyanLizard = 24,

    // Micro-Fauna & Swarmers
    Batfly = 30,

    // Forgotten Beasts & Titans (6 distinct voxel morphologies)
    ForgottenBeastQuadruped = 31,
    ForgottenBeastSerpent = 32,
    ForgottenBeastBlob = 33,
    ForgottenBeastArthropod = 34,
    ForgottenBeastAvian = 35,
    ForgottenBeastHumanoid = 36,

    // Necromantic Reanimated Thralls (P1-E)
    ThrallSeveredHand = 37,
    ThrallSeveredHead = 38,
    ThrallSkeletalRemains = 39,

    // Clockwork Evolutionary Level-Tester Automaton (P1-H)
    EvolutionaryRobot = 40,

    // Marine & Deep Abyssal Fauna (NMS-Inspired Ocean Expansion)
    ReefMantaRay = 41,
    AbyssalAngler = 42,
    AbyssalLeviathan = 43,
    ArmoredTrenchCrab = 44
}

/// <summary>
/// Unmanaged 32-byte physical archetype record for creature simulation and rendering.
/// 0-byte steady-state GC allocation.
/// </summary>
public readonly record struct CreatureSpeciesRecord(
    CreatureSpeciesId SpeciesId,
    float BaseMassKg,
    float AdultStatureMeters,
    byte TrophicLevel,
    byte SkeletalJointCount,
    byte NaturalArmorDensity,
    ushort ThermalComfortK,
    bool IsHumanoid,
    bool HasTail)
{
    public float VolumeCubicMeters => BaseMassKg / 1050.0f; // Approx density of biological tissue (~1.05 g/cm³)
}

/// <summary>
/// Static catalog mapping CreatureSpeciesId to authoritative biological and anatomical invariants.
/// </summary>
public static class CreatureSpeciesCatalog
{
    private static readonly CreatureSpeciesRecord[] Records = new CreatureSpeciesRecord[64];

    static CreatureSpeciesCatalog()
    {
        // 1. Dwarf: Dense, stocky biped, high muscle mass, subterranean acclimate
        Records[(int)CreatureSpeciesId.Dwarf] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.Dwarf,
            BaseMassKg: 75.0f,
            AdultStatureMeters: 1.35f,
            TrophicLevel: 2,
            SkeletalJointCount: 16,
            NaturalArmorDensity: 120,
            ThermalComfortK: 285,
            IsHumanoid: true,
            HasTail: false
        );

        // 2. High Elf: Slender, elongated biped, low mass, agile
        Records[(int)CreatureSpeciesId.HighElf] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.HighElf,
            BaseMassKg: 58.0f,
            AdultStatureMeters: 1.88f,
            TrophicLevel: 2,
            SkeletalJointCount: 16,
            NaturalArmorDensity: 80,
            ThermalComfortK: 295,
            IsHumanoid: true,
            HasTail: false
        );

        // 3. Human: Balanced athletic biped
        Records[(int)CreatureSpeciesId.Human] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.Human,
            BaseMassKg: 78.0f,
            AdultStatureMeters: 1.78f,
            TrophicLevel: 2,
            SkeletalJointCount: 16,
            NaturalArmorDensity: 90,
            ThermalComfortK: 293,
            IsHumanoid: true,
            HasTail: false
        );

        // 4. Goblin: Compact, wiry biped, scavenger/raider
        Records[(int)CreatureSpeciesId.Goblin] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.Goblin,
            BaseMassKg: 46.0f,
            AdultStatureMeters: 1.25f,
            TrophicLevel: 2,
            SkeletalJointCount: 16,
            NaturalArmorDensity: 95,
            ThermalComfortK: 288,
            IsHumanoid: true,
            HasTail: false
        );

        // 10. Subterranean Troglodyte: Blind, clawed knuckle-walker / climber
        Records[(int)CreatureSpeciesId.SubterraneanTroglodyte] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.SubterraneanTroglodyte,
            BaseMassKg: 65.0f,
            AdultStatureMeters: 1.45f,
            TrophicLevel: 3,
            SkeletalJointCount: 18,
            NaturalArmorDensity: 140,
            ThermalComfortK: 282,
            IsHumanoid: false,
            HasTail: false
        );

        // 11. Cavern Quadruped: Pack beast / herbivore, dense hooves, wide ribcage
        Records[(int)CreatureSpeciesId.CavernQuadruped] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.CavernQuadruped,
            BaseMassKg: 320.0f,
            AdultStatureMeters: 1.65f,
            TrophicLevel: 1,
            SkeletalJointCount: 22,
            NaturalArmorDensity: 160,
            ThermalComfortK: 280,
            IsHumanoid: false,
            HasTail: true
        );

        // 20. Green Lizard: Heavy armored terrestrial ambush predator
        Records[(int)CreatureSpeciesId.GreenLizard] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.GreenLizard,
            BaseMassKg: 38.0f,
            AdultStatureMeters: 0.70f,
            TrophicLevel: 3,
            SkeletalJointCount: 24,
            NaturalArmorDensity: 210,
            ThermalComfortK: 290,
            IsHumanoid: false,
            HasTail: true
        );

        // 21. Pink Lizard: Agile cavern climber, prehensile tail
        Records[(int)CreatureSpeciesId.PinkLizard] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.PinkLizard,
            BaseMassKg: 24.0f,
            AdultStatureMeters: 0.60f,
            TrophicLevel: 3,
            SkeletalJointCount: 24,
            NaturalArmorDensity: 130,
            ThermalComfortK: 292,
            IsHumanoid: false,
            HasTail: true
        );

        // 23. White Lizard: Chromatic camouflage ambush stalker
        Records[(int)CreatureSpeciesId.WhiteLizard] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.WhiteLizard,
            BaseMassKg: 22.0f,
            AdultStatureMeters: 0.58f,
            TrophicLevel: 3,
            SkeletalJointCount: 24,
            NaturalArmorDensity: 115,
            ThermalComfortK: 288,
            IsHumanoid: false,
            HasTail: true
        );

        // 24. Cyan Lizard: Pressurized bio-gas jet-leap aerial predator
        Records[(int)CreatureSpeciesId.CyanLizard] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.CyanLizard,
            BaseMassKg: 20.0f,
            AdultStatureMeters: 0.56f,
            TrophicLevel: 3,
            SkeletalJointCount: 24,
            NaturalArmorDensity: 120,
            ThermalComfortK: 295,
            IsHumanoid: false,
            HasTail: true
        );

        // 22. Red Lizard Apex: Massive armored hyper-predator, fire breath / bite force
        Records[(int)CreatureSpeciesId.RedLizardApex] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.RedLizardApex,
            BaseMassKg: 85.0f,
            AdultStatureMeters: 0.95f,
            TrophicLevel: 4,
            SkeletalJointCount: 26,
            NaturalArmorDensity: 250,
            ThermalComfortK: 305,
            IsHumanoid: false,
            HasTail: true
        );

        // 30. Batfly: Small winged cavern prey organism
        Records[(int)CreatureSpeciesId.Batfly] = new CreatureSpeciesRecord(
            SpeciesId: CreatureSpeciesId.Batfly,
            BaseMassKg: 0.15f,
            AdultStatureMeters: 0.22f,
            TrophicLevel: 1,
            SkeletalJointCount: 6,
            NaturalArmorDensity: 20,
            ThermalComfortK: 288,
            IsHumanoid: false,
            HasTail: false
        );

        // 31-36. Forgotten Beasts & Titans (distinct morphologies)
        Records[(int)CreatureSpeciesId.ForgottenBeastQuadruped] = new CreatureSpeciesRecord(CreatureSpeciesId.ForgottenBeastQuadruped, 4200f, 3.4f, 4, 24, 210, 290, false, true);
        Records[(int)CreatureSpeciesId.ForgottenBeastSerpent] = new CreatureSpeciesRecord(CreatureSpeciesId.ForgottenBeastSerpent, 3600f, 4.2f, 4, 28, 190, 290, false, true);
        Records[(int)CreatureSpeciesId.ForgottenBeastBlob] = new CreatureSpeciesRecord(CreatureSpeciesId.ForgottenBeastBlob, 2800f, 2.8f, 4, 8, 150, 295, false, false);
        Records[(int)CreatureSpeciesId.ForgottenBeastArthropod] = new CreatureSpeciesRecord(CreatureSpeciesId.ForgottenBeastArthropod, 3100f, 3.1f, 4, 32, 230, 288, false, true);
        Records[(int)CreatureSpeciesId.ForgottenBeastAvian] = new CreatureSpeciesRecord(CreatureSpeciesId.ForgottenBeastAvian, 2600f, 3.6f, 4, 22, 175, 292, false, true);
        Records[(int)CreatureSpeciesId.ForgottenBeastHumanoid] = new CreatureSpeciesRecord(CreatureSpeciesId.ForgottenBeastHumanoid, 3900f, 3.8f, 4, 20, 200, 290, false, false);

        // 37-39. Necromantic Reanimated Thralls
        Records[(int)CreatureSpeciesId.ThrallSeveredHand] = new CreatureSpeciesRecord(CreatureSpeciesId.ThrallSeveredHand, 1.8f, 0.35f, 3, 5, 110, 275, false, false);
        Records[(int)CreatureSpeciesId.ThrallSeveredHead] = new CreatureSpeciesRecord(CreatureSpeciesId.ThrallSeveredHead, 4.2f, 0.42f, 3, 2, 130, 275, false, false);
        Records[(int)CreatureSpeciesId.ThrallSkeletalRemains] = new CreatureSpeciesRecord(CreatureSpeciesId.ThrallSkeletalRemains, 18.0f, 1.45f, 3, 14, 130, 275, false, false);

        // 40. Evolutionary Clockwork Automaton (P1-H)
        Records[(int)CreatureSpeciesId.EvolutionaryRobot] = new CreatureSpeciesRecord(CreatureSpeciesId.EvolutionaryRobot, 45.0f, 0.90f, 2, 10, 220, 293, false, false);

        // 41-44. Marine & Deep Abyssal Fauna
        Records[(int)CreatureSpeciesId.ReefMantaRay] = new CreatureSpeciesRecord(CreatureSpeciesId.ReefMantaRay, 420.0f, 2.40f, 2, 14, 75, 286, false, true);
        Records[(int)CreatureSpeciesId.AbyssalAngler] = new CreatureSpeciesRecord(CreatureSpeciesId.AbyssalAngler, 68.0f, 1.15f, 3, 12, 95, 276, false, true);
        Records[(int)CreatureSpeciesId.AbyssalLeviathan] = new CreatureSpeciesRecord(CreatureSpeciesId.AbyssalLeviathan, 14500.0f, 14.0f, 4, 24, 240, 276, false, true);
        Records[(int)CreatureSpeciesId.ArmoredTrenchCrab] = new CreatureSpeciesRecord(CreatureSpeciesId.ArmoredTrenchCrab, 185.0f, 1.35f, 2, 18, 230, 278, false, false);
    }

    public static ref readonly CreatureSpeciesRecord GetRecord(CreatureSpeciesId speciesId)
    {
        int idx = (int)speciesId;
        if (idx >= 0 && idx < Records.Length && Records[idx].SpeciesId != CreatureSpeciesId.None)
        {
            return ref Records[idx];
        }
        return ref Records[(int)CreatureSpeciesId.Dwarf];
    }

    public static bool TryGetRecord(CreatureSpeciesId speciesId, out CreatureSpeciesRecord record)
    {
        int idx = (int)speciesId;
        if (idx >= 0 && idx < Records.Length && Records[idx].SpeciesId != CreatureSpeciesId.None)
        {
            record = Records[idx];
            return true;
        }
        record = default;
        return false;
    }
}
