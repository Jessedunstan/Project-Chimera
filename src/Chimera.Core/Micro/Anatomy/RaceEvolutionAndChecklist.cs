using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Micro.Anatomy;

public enum CreatureKind : byte
{
    Humanoid = 0,
    Beast = 1
}

[Flags]
public enum BeastAbilityFlags : uint
{
    None = 0,
    ShootThorns = 1 << 0,
    PoisonBite = 1 << 1,
    AcidSpit = 1 << 2,
    MagicEvolutionBurst = 1 << 3
}

public enum CreatureCreationStage : byte
{
    Stage0Unstarted = 0,
    Stage1SkeletonTendonsAndVoxelBase = 1,
    Stage2BodyPartsAndLocomotion = 2,
    Stage3SensoryDetails = 3,
    Stage4LimbJoiningAndFineSculpting = 4,
    Stage5IterativeRefinementQueue = 5
}

public sealed class RaceCompletenessSpec
{
    public string Name { get; set; } = "";
    public CreatureKind Kind { get; set; }
    public bool HasRiggingMapping { get; set; }
    public float GrowRatePerYear { get; set; }
    public float MinAdultAgeYears { get; set; }
    public float MaxLifespanYears { get; set; }
    public float HealFactor { get; set; }
    public List<string> Needs { get; set; } = new();
    public List<string> GeneticsTraits { get; set; } = new();
    public List<string> CultureTags { get; set; } = new();

    // Beast / Mob Evolution mechanics
    public bool SupportsEvolveOnLevelUp { get; set; }
    public int EvolutionTier { get; set; }
    public BeastAbilityFlags BeastAbilities { get; set; }

    // Biological Imperatives, Somatic Nervous System, Temporal Memory & Neuro-Genome Requirements
    public bool HasSomaticNervousSystem { get; set; }
    public bool HasBiologicalImperatives { get; set; }
    public bool HasPsychologySliders { get; set; }
    public bool HasTemporalMemory { get; set; }
    public bool HasMatingAndGenomeSpec { get; set; }

    // Mandatory 5-Stage Creature Creation Pipeline (docs/CREATURE_REFERENCE_CATALOG.md §1A)
    // Stage 1: Skeleton, tendons, rigging down to fingers/claws, and discrete voxel grid base from start
    public bool HasBonesAndTendons { get; set; }
    public bool HasDistalDigitRigging { get; set; }
    public bool HasVoxelGridBase { get; set; }

    // Stage 2: Body parts created and locomotion (walk/fly/swim) verified BEFORE sensory details
    public bool HasBodyPartsAndLocomotionVerified { get; set; }

    // Stage 3: Sensory details (eyes, ears, nose, gills, etc.) added only after Stage 2 locomotion passes
    public bool HasSensoryDetails { get; set; }

    // Stage 4: Clean limb joining & fine anatomical sculpting
    public bool HasLimbJoiningAndFineSculpting { get; set; }

    // Stage 5: Registered in the Iterative Refinement Queue
    public bool IsRegisteredInRefinementQueue { get; set; }
}

public static class RaceAndMaterialChecklistValidator
{
    public static List<string> ValidateFullCreatureSpec(RaceCompletenessSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var errs = ValidateRace(spec);
        if (!spec.HasSomaticNervousSystem)
            errs.Add("Somatic Nervous System (FootPressureN, TorsoImpactForceN, HandGripPressureN, AmbientHeatK, PainSlider) is required.");
        if (!spec.HasBiologicalImperatives)
            errs.Add("Biological Imperatives profile (SurvivalAvoidPain, Hunger, Thermal, OffspringProtection, TerritorialDefense) is required.");
        if (!spec.HasPsychologySliders)
            errs.Add("RimWorld Psychology Sliders (PawnNeedTracker + Big Five TraitPsychologyProfile + Trust/Empathy) are required.");
        if (!spec.HasTemporalMemory)
            errs.Add("Temporal Memory Ring (1s/1m/1h snapshots + Trauma/Joy episodic buffer + Teachable Lessons) is required.");
        if (!spec.HasMatingAndGenomeSpec)
            errs.Add("Heritable NeuroGenomeVector & Mating Spec (opposite-sex consent, 5-yr female cooldown, empathy bonding) is required.");

        ValidateFiveStagePipeline(spec, errs);
        return errs;
    }

    public static void ValidateFiveStagePipeline(RaceCompletenessSpec spec, List<string> errs)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(errs);

        bool stage1Complete = spec.HasBonesAndTendons && spec.HasDistalDigitRigging && spec.HasVoxelGridBase;

        // Stage 1: Bones, tendons, rigging down to fingers/claws, and voxel grid base from the start
        if (!spec.HasBonesAndTendons)
            errs.Add("5-Stage Pipeline Stage 1 (Bones & Tendons): creature must start with explicit bones and tendons matching its anatomy.");
        if (!spec.HasDistalDigitRigging)
            errs.Add("5-Stage Pipeline Stage 1 (Distal Rigging): rigging must extend down to fingers, claws, or terminal extremities.");
        if (!spec.HasVoxelGridBase)
            errs.Add("5-Stage Pipeline Stage 1 (Voxel Grid Base): discrete voxel grid base must be in place from the start.");

        // Stage 2: Body parts & locomotion verification (and Stage 1 prerequisite check)
        if (spec.HasBodyPartsAndLocomotionVerified && !stage1Complete)
            errs.Add("5-Stage Pipeline Order Violation: Stage 2 (body parts & locomotion) cannot be verified before Stage 1 (bones, tendons, finger/claw rigging, voxel grid base).");
        if (!spec.HasBodyPartsAndLocomotionVerified)
            errs.Add("5-Stage Pipeline Stage 2 (Body Parts & Locomotion): body parts must be built and walking/flying/swimming locomotion verified.");

        // Stage 3: Locomotion-before-sensory gate + sensory details
        if (spec.HasSensoryDetails && !spec.HasBodyPartsAndLocomotionVerified)
            errs.Add("5-Stage Pipeline Locomotion-Before-Sensory Gate Violation: sensory details (eyes, ears, nose, gills) cannot be added before Stage 2 locomotion is verified.");
        if (!spec.HasSensoryDetails)
            errs.Add("5-Stage Pipeline Stage 3 (Sensory Details): sensory organs (eyes, ears, nose, gills, etc.) are required after locomotion verification.");

        // Stage 4: Limb joining & fine sculpting
        if (spec.HasLimbJoiningAndFineSculpting && !spec.HasSensoryDetails)
            errs.Add("5-Stage Pipeline Order Violation: Stage 4 (limb joining & fine sculpting) requires Stage 3 sensory details first.");
        if (!spec.HasLimbJoiningAndFineSculpting)
            errs.Add("5-Stage Pipeline Stage 4 (Limb Joining & Fine Sculpting): limbs must be cleanly joined and fine anatomical sculpting completed.");

        // Stage 5: Iterative refinement queue registration
        if (spec.IsRegisteredInRefinementQueue && !spec.HasLimbJoiningAndFineSculpting)
            errs.Add("5-Stage Pipeline Order Violation: Stage 5 (refinement queue registration) requires Stage 4 limb joining & fine sculpting first.");
        if (!spec.IsRegisteredInRefinementQueue)
            errs.Add("5-Stage Pipeline Stage 5 (Iterative Refinement Queue): creature must be registered in the Stage 5 iterative refinement queue.");
    }

    public static List<string> ValidateRace(RaceCompletenessSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var errs = new List<string>();
        if (string.IsNullOrWhiteSpace(spec.Name)) errs.Add("Race Name is required.");
        if (!spec.HasRiggingMapping) errs.Add("Rigging / BodyPartDef mapping is required.");
        if (spec.GrowRatePerYear <= 0f) errs.Add("GrowRatePerYear must be > 0.");
        if (spec.MinAdultAgeYears <= 0f || spec.MaxLifespanYears <= spec.MinAdultAgeYears)
            errs.Add("AgeRanges (MinAdultAgeYears < MaxLifespanYears) must be valid.");
        if (spec.HealFactor <= 0f) errs.Add("HealFactor must be > 0.");
        if (spec.Needs.Count == 0) errs.Add("Needs list cannot be empty.");
        if (spec.GeneticsTraits.Count == 0) errs.Add("GeneticsTraits cannot be empty.");
        if (spec.CultureTags.Count == 0) errs.Add("CultureTags (Elven/Dwarf/Human/Wild) required.");
        if (spec.Kind == CreatureKind.Beast)
        {
            if (!spec.SupportsEvolveOnLevelUp) errs.Add("Beast/Mob races must support the Evolve level-up mechanic.");
            if (spec.BeastAbilities == BeastAbilityFlags.None)
                errs.Add("Beast/Mob races must define at least one ability (e.g. ShootThorns, PoisonBite).");
        }
        return errs;
    }

    public static void EvolveBeast(RaceCompletenessSpec beast, BeastAbilityFlags unlockedAbility)
    {
        ArgumentNullException.ThrowIfNull(beast);

        if (beast.Kind != CreatureKind.Beast || !beast.SupportsEvolveOnLevelUp)
            throw new InvalidOperationException("Only Beast/Mob races with SupportsEvolveOnLevelUp can evolve.");
        beast.EvolutionTier++;
        beast.HealFactor *= 1.15f;
        beast.BeastAbilities |= unlockedAbility;
    }

    public static List<string> ValidateMaterialRegistered(MaterialId id)
    {
        var errs = new List<string>();
        var props = MaterialRegistry.GetProperties(id);
        if (props.Id == MaterialId.None) errs.Add($"MaterialId {id} is not registered in MaterialRegistry.");
        if (props.SolidDensity <= 0f) errs.Add($"MaterialId {id} must have SolidDensity > 0.");
        if (props.SpecificHeat <= 0f) errs.Add($"MaterialId {id} must have SpecificHeat > 0.");
        return errs;
    }
}
