using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Core.Ecology;

public enum CreatureCategory : byte
{
    Humanoid = 0,
    Mammal = 1,
    Reptile = 2,
    Avian = 3,
    Marine = 4,
    Arthropod = 5,
    Draconic = 6,
    Plant = 7
}

public enum CreatureLocomotionKind : byte
{
    BipedalRagdoll = 0,
    QuadrupedGait = 1,
    SerpentineSlither = 2,
    WingedFlight = 3,
    AquaticSwim = 4,
    MultiLeggedCrab = 5,
    StaticRootedFlora = 6
}

public enum CreaturePathfindingKind : byte
{
    VoxelAStar3D = 0,
    PotentialFieldSurface = 1,
    VolumetricFlight3D = 2,
    HydrodynamicSwim3D = 3,
    MultiLegTerrainPlane = 4,
    NoneRooted = 5
}

/// <summary>
/// Authoritative default Base-AI, Pathfinding, Locomotion/Ragdoll, and Habitat Load-In
/// for any <see cref="CreatureSpeciesId"/>. When a SimBot or AI agent embodies a creature,
/// it inherits this baseline profile and applies learned/LLM policy deltas on top.
/// Unmanaged, 0-byte GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CreatureEmbodimentProfile
{
    public readonly CreatureSpeciesId SpeciesId;
    public readonly CreatureCategory Category;
    public readonly HabitatCreatureKind HabitatKind;
    public readonly CreatureLocomotionKind Locomotion;
    public readonly CreaturePathfindingKind Pathfinding;
    public readonly float BaseMassKg;
    public readonly float AdultStatureMeters;
    public readonly float MoveSpeedMs;
    public readonly float JumpImpulseMs;
    public readonly byte SkeletalJointCount;
    public readonly byte NaturalArmorDensity;
    public readonly ushort ThermalComfortK;
    public readonly bool UsesActiveRagdoll;
    public readonly bool CanBreakTreesByWalking;
    public readonly BrainBubbleGenomeTraits DefaultBrainTraits;

    public CreatureEmbodimentProfile(
        CreatureSpeciesId speciesId,
        CreatureCategory category,
        HabitatCreatureKind habitatKind,
        CreatureLocomotionKind locomotion,
        CreaturePathfindingKind pathfinding,
        float baseMassKg,
        float adultStatureMeters,
        float moveSpeedMs,
        float jumpImpulseMs,
        byte skeletalJointCount,
        byte naturalArmorDensity,
        ushort thermalComfortK,
        bool usesActiveRagdoll,
        bool canBreakTreesByWalking,
        in BrainBubbleGenomeTraits defaultBrainTraits)
    {
        SpeciesId = speciesId;
        Category = category;
        HabitatKind = habitatKind;
        Locomotion = locomotion;
        Pathfinding = pathfinding;
        BaseMassKg = baseMassKg;
        AdultStatureMeters = adultStatureMeters;
        MoveSpeedMs = moveSpeedMs;
        JumpImpulseMs = jumpImpulseMs;
        SkeletalJointCount = skeletalJointCount;
        NaturalArmorDensity = naturalArmorDensity;
        ThermalComfortK = thermalComfortK;
        UsesActiveRagdoll = usesActiveRagdoll;
        CanBreakTreesByWalking = canBreakTreesByWalking;
        DefaultBrainTraits = defaultBrainTraits;
    }

    public static CreatureEmbodimentProfile Resolve(CreatureSpeciesId id)
    {
        ref readonly var rec = ref CreatureSpeciesCatalog.GetRecord(id);
        var category = ClassifyCategory(id);
        var habitat = ClassifyHabitatKind(id, category, rec.BaseMassKg);
        var loco = ClassifyLocomotion(id, category);
        var path = ClassifyPathfinding(loco);
        bool ragdoll = loco == CreatureLocomotionKind.BipedalRagdoll || loco == CreatureLocomotionKind.QuadrupedGait;
        bool breakTrees = HabitatAffordanceEngine.EvaluateAffordance(habitat, WorldFeatureKind.Tree, rec.BaseMassKg) == HabitatAffordance.TrampleAndTopple;

        float speed = category switch
        {
            CreatureCategory.Avian => 9.5f,
            CreatureCategory.Marine => 6.8f,
            CreatureCategory.Arthropod => 3.2f,
            CreatureCategory.Draconic => 5.4f,
            CreatureCategory.Reptile => 4.8f,
            _ => 4.4f
        };
        float jump = category == CreatureCategory.Arthropod ? 2.5f : (category == CreatureCategory.Avian ? 8.5f : 5.2f);

        var brain = new BrainBubbleGenomeTraits(
            metabolicRate: Math.Clamp(1.0f + (rec.TrophicLevel * 0.15f), 0.6f, 2.0f),
            caloricEfficiency: category == CreatureCategory.Reptile ? 1.45f : 1.0f,
            painSensitivity: Math.Clamp(1.25f - rec.NaturalArmorDensity * 0.04f, 0.35f, 2.0f),
            dopamineSensitivity: category == CreatureCategory.Humanoid ? 1.0f : 0.75f,
            empathy: category == CreatureCategory.Humanoid ? 0.72f : 0.20f,
            neuroticism: category == CreatureCategory.Humanoid ? 0.35f : 0.25f,
            curiosity: category == CreatureCategory.Humanoid ? 0.65f : 0.40f,
            conformityWeight: category == CreatureCategory.Humanoid ? 0.55f : 0.15f);

        return new CreatureEmbodimentProfile(
            id, category, habitat, loco, path,
            rec.BaseMassKg, rec.AdultStatureMeters, speed, jump,
            rec.SkeletalJointCount, rec.NaturalArmorDensity, rec.ThermalComfortK,
            ragdoll, breakTrees, in brain);
    }

    public static CreatureCategory ClassifyCategory(CreatureSpeciesId id) => id switch
    {
        CreatureSpeciesId.Dwarf or CreatureSpeciesId.HighElf or CreatureSpeciesId.Human or CreatureSpeciesId.Goblin
            or CreatureSpeciesId.SubterraneanTroglodyte or CreatureSpeciesId.ForgottenBeastHumanoid
            or CreatureSpeciesId.EvolutionaryRobot or CreatureSpeciesId.ThrallSkeletalRemains => CreatureCategory.Humanoid,
        CreatureSpeciesId.CavernQuadruped or CreatureSpeciesId.ForgottenBeastQuadruped => CreatureCategory.Mammal,
        CreatureSpeciesId.GreenLizard or CreatureSpeciesId.PinkLizard or CreatureSpeciesId.RedLizardApex
            or CreatureSpeciesId.WhiteLizard or CreatureSpeciesId.CyanLizard or CreatureSpeciesId.ForgottenBeastSerpent => CreatureCategory.Reptile,
        CreatureSpeciesId.Batfly or CreatureSpeciesId.ForgottenBeastAvian => CreatureCategory.Avian,
        CreatureSpeciesId.ReefMantaRay or CreatureSpeciesId.AbyssalAngler or CreatureSpeciesId.AbyssalLeviathan => CreatureCategory.Marine,
        CreatureSpeciesId.ArmoredTrenchCrab or CreatureSpeciesId.ForgottenBeastArthropod => CreatureCategory.Arthropod,
        _ => CreatureCategory.Draconic
    };

    private static HabitatCreatureKind ClassifyHabitatKind(CreatureSpeciesId id, CreatureCategory cat, float massKg)
    {
        if (id == CreatureSpeciesId.ArmoredTrenchCrab) return HabitatCreatureKind.GiantCrab;
        if (massKg >= 450.0f) return HabitatCreatureKind.Megafauna;
        return cat switch
        {
            CreatureCategory.Avian => HabitatCreatureKind.Bird,
            CreatureCategory.Reptile => HabitatCreatureKind.Lizard,
            CreatureCategory.Arthropod => HabitatCreatureKind.GiantCrab,
            _ => HabitatCreatureKind.Dwarf
        };
    }

    private static CreatureLocomotionKind ClassifyLocomotion(CreatureSpeciesId id, CreatureCategory cat) => cat switch
    {
        CreatureCategory.Humanoid => CreatureLocomotionKind.BipedalRagdoll,
        CreatureCategory.Mammal => CreatureLocomotionKind.QuadrupedGait,
        CreatureCategory.Reptile => id == CreatureSpeciesId.ForgottenBeastSerpent ? CreatureLocomotionKind.SerpentineSlither : CreatureLocomotionKind.QuadrupedGait,
        CreatureCategory.Avian => CreatureLocomotionKind.WingedFlight,
        CreatureCategory.Marine => CreatureLocomotionKind.AquaticSwim,
        CreatureCategory.Arthropod => CreatureLocomotionKind.MultiLeggedCrab,
        _ => CreatureLocomotionKind.QuadrupedGait
    };

    private static CreaturePathfindingKind ClassifyPathfinding(CreatureLocomotionKind loco) => loco switch
    {
        CreatureLocomotionKind.WingedFlight => CreaturePathfindingKind.VolumetricFlight3D,
        CreatureLocomotionKind.AquaticSwim => CreaturePathfindingKind.HydrodynamicSwim3D,
        CreatureLocomotionKind.MultiLeggedCrab => CreaturePathfindingKind.MultiLegTerrainPlane,
        CreatureLocomotionKind.StaticRootedFlora => CreaturePathfindingKind.NoneRooted,
        _ => CreaturePathfindingKind.VoxelAStar3D
    };
}
