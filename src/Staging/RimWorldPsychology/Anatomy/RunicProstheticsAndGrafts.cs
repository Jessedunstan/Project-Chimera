using System;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Staging.RimWorldPsychology.Anatomy;

/// <summary>
/// High-fantasy equivalents for RimWorld bionic and archotech modifications.
/// Replaces futuristic cybernetics with ancient runic prosthetics, arcane flesh grafts,
/// dwarven clockwork mechanisms, and elemental enchantments.
/// </summary>
public enum RunicAugmentationKind : byte
{
    None = 0,

    // Prosthetics: Natural & Living Wood
    IronwoodPegLeg = 1,          // Efficiency 0.60 (replaces lost foot or leg)
    LivingBranchHand = 2,        // Efficiency 0.60 (nature-bound wood hand)

    // Dwarven Clockwork & Golemcraft
    DwarvenClockworkArm = 3,     // Efficiency 1.00 (brass gears and piston fingers)
    DwarvenClockworkLeg = 4,     // Efficiency 1.00 (steam-piston stride)
    MythrilRunicSpine = 5,       // Efficiency 1.15 (mythril vertebral brace etched with endurance runes)

    // Arcane & Elemental Grafts
    ArcaneGolemArm = 6,          // Efficiency 1.25 (animated enchanted stone limb)
    ArcaneGolemLeg = 7,          // Efficiency 1.25 (granite-stride golem leg)
    DragonEyeJewel = 8,          // Efficiency 1.35 (faceted wyrm jewel; grants heat vision and +35% sight)
    TrollBloodHeartGraft = 9,    // Efficiency 1.30 (infused troll myocardium; continuous regeneration)
    SylphWingLungs = 10,         // Efficiency 1.25 (wind-spirit gossamer weave; prevents suffocation)
    LeviathanBloodFiltration = 11 // Efficiency 1.30 (deep-sea brine glands; immune to toxins)
}

/// <summary>
/// Unmanaged record describing a runic graft or prosthetic modification.
/// </summary>
public readonly struct RunicAugmentationDef
{
    public RunicAugmentationKind Kind { get; init; }
    public string Name { get; init; }
    public PawnBodyPartIndex TargetPart { get; init; }
    public float EfficiencyMultiplier { get; init; } // Overrides or scales part efficiency
    public float ArcaneAttunementCost { get; init; }  // Magical upkeep or fatigue [0.0, 1.0]

    public RunicAugmentationDef(
        RunicAugmentationKind kind,
        string name,
        PawnBodyPartIndex targetPart,
        float efficiencyMultiplier,
        float arcaneAttunementCost = 0.0f)
    {
        Kind = kind;
        Name = name;
        TargetPart = targetPart;
        EfficiencyMultiplier = efficiencyMultiplier;
        ArcaneAttunementCost = arcaneAttunementCost;
    }
}

/// <summary>
/// O(1) metadata registry for high-fantasy runic augmentations and grafts.
/// </summary>
public static class RunicAugmentationRegistry
{
    public static RunicAugmentationDef GetDef(RunicAugmentationKind kind) => kind switch
    {
        RunicAugmentationKind.IronwoodPegLeg => new(kind, "Ironwood Peg Leg", PawnBodyPartIndex.LeftLeg, 0.60f),
        RunicAugmentationKind.LivingBranchHand => new(kind, "Living Branch Hand", PawnBodyPartIndex.LeftHand, 0.60f),

        RunicAugmentationKind.DwarvenClockworkArm => new(kind, "Dwarven Clockwork Arm", PawnBodyPartIndex.RightArm, 1.00f),
        RunicAugmentationKind.DwarvenClockworkLeg => new(kind, "Dwarven Clockwork Leg", PawnBodyPartIndex.RightLeg, 1.00f),
        RunicAugmentationKind.MythrilRunicSpine => new(kind, "Mythril Runic Spine", PawnBodyPartIndex.Spine, 1.15f),

        RunicAugmentationKind.ArcaneGolemArm => new(kind, "Arcane Golem Arm", PawnBodyPartIndex.LeftArm, 1.25f, 0.10f),
        RunicAugmentationKind.ArcaneGolemLeg => new(kind, "Arcane Golem Leg", PawnBodyPartIndex.LeftLeg, 1.25f, 0.10f),
        RunicAugmentationKind.DragonEyeJewel => new(kind, "Dragon-Eye Jewel", PawnBodyPartIndex.LeftEye, 1.35f, 0.05f),
        RunicAugmentationKind.TrollBloodHeartGraft => new(kind, "Troll-Blood Heart Graft", PawnBodyPartIndex.Heart, 1.30f, 0.15f),
        RunicAugmentationKind.SylphWingLungs => new(kind, "Sylph-Wing Lungs", PawnBodyPartIndex.LeftLung, 1.25f, 0.05f),
        RunicAugmentationKind.LeviathanBloodFiltration => new(kind, "Leviathan Brine Gland", PawnBodyPartIndex.Liver, 1.30f, 0.08f),

        _ => new(RunicAugmentationKind.None, "None", PawnBodyPartIndex.Torso, 1.0f)
    };
}
