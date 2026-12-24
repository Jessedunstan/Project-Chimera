using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Presentation;

namespace Chimera.Core.Presentation.AssetStudio;

/// <summary>
/// Authoritative 16-species Stage 5 Iterative Refinement Queue identifiers
/// matching docs/CREATURE_REFERENCE_CATALOG.md §1A.
/// </summary>
public enum Stage5QueueSpecies : byte
{
    Dwarf = 0,
    Elf = 1,
    Goblin = 2,
    Uruk = 3,
    Snaga = 4,
    Bear = 5,
    Wolf = 6,
    CaveLizard = 7,
    Giant = 8,
    HillTroll = 9,
    CaveTroll = 10,
    FireDrake = 11,
    GreatDragon = 12,
    ForgottenBeast = 13,
    CyanLizard = 14,
    AllometricWyvern = 15
}

public enum LocomotionMode : byte
{
    BipedalWalk = 0,
    QuadrupedWalk = 1,
    WingedFlight = 2,
    JetLeapQuadruped = 3
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct LocomotionGaitMetrics(
    LocomotionMode Mode,
    float StrideDisplacementMeters,
    float GroundOrWingClearanceMeters,
    float PeakTendonStressKPa,
    bool IsVerified);

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct Stage5RefinementReport(
    Stage5QueueSpecies Species,
    int RefinementPass,
    int BoneCount,
    int DistalDigitBoneCount,
    int TendonCount,
    int VoxelCount,
    float DerivedMassKg,
    float LocomotionStrideMeters,
    bool LocomotionVerifiedBeforeSensory,
    bool PassedChecklist);

public sealed class CreaturePipelineSpecimen
{
    public Stage5QueueSpecies Species { get; }
    public string AssetId { get; }
    public CreatureCreationStage CurrentStage { get; internal set; }
    public BoneJointDef[] Bones { get; internal set; } = Array.Empty<BoneJointDef>();
    public TendonConnectorDef[] Tendons { get; internal set; } = Array.Empty<TendonConnectorDef>();
    public RigSocketDef[] Sockets { get; internal set; } = Array.Empty<RigSocketDef>();
    public SeverDecapitationPointDef[] SeverPoints { get; internal set; } = Array.Empty<SeverDecapitationPointDef>();
    public List<ToolMicroVoxel> Voxels { get; } = new(512);
    public LocomotionGaitMetrics LocomotionMetrics { get; internal set; }
    public Stage5RefinementReport LastRefinementReport { get; internal set; }
    public int RefinementPass { get; internal set; }
    public RaceCompletenessSpec ChecklistSpec { get; }

    internal CreaturePipelineSpecimen(Stage5QueueSpecies species, string assetId, RaceCompletenessSpec spec)
    {
        Species = species;
        AssetId = assetId;
        ChecklistSpec = spec;
    }
}

/// <summary>
/// Pure C# 5-Stage Creature Creation Pipeline (Law I, Law IV, Law X, §1A):
///   Stage 1: Bones, tendons &amp; distal finger/claw rigging + voxel grid base
///   Stage 2: Body parts &amp; 0-alloc locomotion verification BEFORE sensory details
///   Stage 3: Sensory details (eyes, ears, nose, gills/heat-pits)
///   Stage 4: Clean limb joining &amp; fine anatomical sculpting (Law X hue-shifted ramps)
///   Stage 5: Iterative refinement passes &amp; .bbmodel export
/// Zero Godot references, zero System.Random, 0-byte steady-state GC in EvaluateLocomotionStep0Alloc.
/// </summary>
public static class FiveStageCreaturePipeline
{
    public readonly record struct SpeciesTemplate(
        Stage5QueueSpecies Species,
        string AssetId,
        CreatureKind Kind,
        LocomotionMode Locomotion,
        float StatureMeters,
        float BaseMassKg,
        float VoxelUnitMeters,
        bool HasWings,
        bool HasTail,
        bool HasHornsOrCrest,
        uint BodyHigh,
        uint BodyMid,
        uint BodyShadow,
        uint AccentColor,
        uint EyeColor,
        SpeciesArchetype? CoreArchetype);

    private static uint Pack(byte r, byte g, byte b, byte a = 255) =>
        ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b;

    public static readonly SpeciesTemplate[] AllTemplates =
    {
        new(Stage5QueueSpecies.Dwarf, "cre_humanoid_subterranean_dwarf_v1", CreatureKind.Humanoid, LocomotionMode.BipedalWalk,
            1.35f, 75f, 0.035f, false, false, false, Pack(225,175,140), Pack(190,135,100), Pack(135,88,65), Pack(195,140,70), Pack(70,180,235), SpeciesArchetype.Dwarf),
        new(Stage5QueueSpecies.Elf, "cre_humanoid_canopy_elf_v1", CreatureKind.Humanoid, LocomotionMode.BipedalWalk,
            1.88f, 58f, 0.035f, false, false, false, Pack(252,238,225), Pack(232,208,192), Pack(178,148,138), Pack(45,195,225), Pack(0,245,255), SpeciesArchetype.Elf),
        new(Stage5QueueSpecies.Goblin, "cre_humanoid_cavern_goblin_v1", CreatureKind.Humanoid, LocomotionMode.BipedalWalk,
            1.25f, 46f, 0.034f, false, false, false, Pack(135,205,115), Pack(95,160,80), Pack(55,100,48), Pack(130,85,65), Pack(255,195,40), SpeciesArchetype.Goblin),
        new(Stage5QueueSpecies.Uruk, "cre_humanoid_raider_uruk_v1", CreatureKind.Humanoid, LocomotionMode.BipedalWalk,
            1.92f, 118f, 0.040f, false, false, false, Pack(118,125,110), Pack(82,88,76), Pack(48,52,46), Pack(145,42,38), Pack(255,90,45), SpeciesArchetype.Uruk),
        new(Stage5QueueSpecies.Snaga, "cre_humanoid_skirmisher_snaga_v1", CreatureKind.Humanoid, LocomotionMode.BipedalWalk,
            1.18f, 40f, 0.032f, false, false, false, Pack(128,152,102), Pack(92,112,72), Pack(54,68,42), Pack(95,72,56), Pack(255,215,65), SpeciesArchetype.Snaga),
        new(Stage5QueueSpecies.Bear, "cre_terrestrial_highland_bear_v1", CreatureKind.Beast, LocomotionMode.QuadrupedWalk,
            1.55f, 340f, 0.050f, false, true, false, Pack(145,98,62), Pack(108,68,40), Pack(65,38,22), Pack(175,135,98), Pack(245,180,60), SpeciesArchetype.Bear),
        new(Stage5QueueSpecies.Wolf, "cre_terrestrial_pack_wolf_v1", CreatureKind.Beast, LocomotionMode.QuadrupedWalk,
            0.95f, 52f, 0.038f, false, true, false, Pack(182,190,202), Pack(128,136,150), Pack(76,82,96), Pack(220,226,236), Pack(255,210,75), SpeciesArchetype.Wolf),
        new(Stage5QueueSpecies.CaveLizard, "cre_terrestrial_subterranean_cave_lizard_v1", CreatureKind.Beast, LocomotionMode.QuadrupedWalk,
            0.70f, 38f, 0.035f, false, true, true, Pack(92,195,112), Pack(58,145,78), Pack(32,88,48), Pack(165,245,120), Pack(255,140,40), SpeciesArchetype.CaveLizard),
        new(Stage5QueueSpecies.Giant, "cre_humanoid_mountain_giant_v1", CreatureKind.Humanoid, LocomotionMode.BipedalWalk,
            4.20f, 1850f, 0.095f, false, false, false, Pack(195,172,152), Pack(148,128,112), Pack(96,82,74), Pack(118,92,68), Pack(255,220,120), SpeciesArchetype.Giant),
        new(Stage5QueueSpecies.HillTroll, "cre_humanoid_hill_troll_v1", CreatureKind.Beast, LocomotionMode.BipedalWalk,
            2.90f, 780f, 0.075f, false, false, true, Pack(156,162,142), Pack(112,118,100), Pack(68,74,62), Pack(125,95,62), Pack(255,95,55), SpeciesArchetype.HillTroll),
        new(Stage5QueueSpecies.CaveTroll, "cre_humanoid_cave_troll_v1", CreatureKind.Beast, LocomotionMode.BipedalWalk,
            3.10f, 920f, 0.080f, false, false, true, Pack(118,128,148), Pack(82,92,112), Pack(46,52,68), Pack(168,182,198), Pack(255,60,90), SpeciesArchetype.CaveTroll),
        new(Stage5QueueSpecies.FireDrake, "cre_sky_volcanic_fire_drake_v1", CreatureKind.Beast, LocomotionMode.WingedFlight,
            2.40f, 640f, 0.070f, true, true, true, Pack(220,78,42), Pack(165,45,24), Pack(96,22,16), Pack(255,185,55), Pack(255,240,95), SpeciesArchetype.FireDrake),
        new(Stage5QueueSpecies.GreatDragon, "cre_sky_ancient_great_dragon_v1", CreatureKind.Beast, LocomotionMode.WingedFlight,
            4.80f, 4800f, 0.110f, true, true, true, Pack(195,48,38), Pack(132,28,24), Pack(72,16,18), Pack(255,215,90), Pack(255,245,120), SpeciesArchetype.GreatDragon),
        new(Stage5QueueSpecies.ForgottenBeast, "cre_terrestrial_subterranean_forgotten_beast_v1", CreatureKind.Beast, LocomotionMode.QuadrupedWalk,
            3.40f, 4200f, 0.120f, true, true, true, Pack(215,215,222), Pack(156,158,172), Pack(92,94,108), Pack(245,165,95), Pack(255,70,50), null),
        new(Stage5QueueSpecies.CyanLizard, "cre_terrestrial_subterranean_cyan_lizard_v1", CreatureKind.Beast, LocomotionMode.JetLeapQuadruped,
            0.56f, 20f, 0.032f, false, true, true, Pack(45,230,255), Pack(25,165,205), Pack(15,95,135), Pack(145,255,255), Pack(255,255,120), null),
        new(Stage5QueueSpecies.AllometricWyvern, "cre_sky_highland_allometric_wyvern_v1", CreatureKind.Beast, LocomotionMode.WingedFlight,
            2.10f, 410f, 0.065f, true, true, true, Pack(92,158,185), Pack(58,112,138), Pack(32,68,88), Pack(235,195,95), Pack(255,225,70), null)
    };

    public static SpeciesTemplate GetTemplate(Stage5QueueSpecies species) => AllTemplates[(int)species];

    /// <summary>
    /// Resolves a Stage5QueueSpecies by enum name or canonical AssetId without heap allocation.
    /// </summary>
    public static bool TryResolveSpecies(string nameOrAssetId, out Stage5QueueSpecies species)
    {
        if (string.IsNullOrWhiteSpace(nameOrAssetId))
        {
            species = default;
            return false;
        }

        if (Enum.TryParse(nameOrAssetId, ignoreCase: true, out species) &&
            (uint)species < (uint)AllTemplates.Length)
        {
            return true;
        }

        for (int i = 0; i < AllTemplates.Length; i++)
        {
            if (string.Equals(AllTemplates[i].AssetId, nameOrAssetId, StringComparison.OrdinalIgnoreCase))
            {
                species = AllTemplates[i].Species;
                return true;
            }
        }

        species = default;
        return false;
    }

    /// <summary>
    /// Stage 1: Build explicit bones, tendons, rigging down to fingers/claws, and discrete voxel grid base.
    /// </summary>
    public static CreaturePipelineSpecimen BuildStage1SkeletonAndVoxelBase(Stage5QueueSpecies species)
    {
        var t = GetTemplate(species);
        var spec = t.CoreArchetype.HasValue
            ? NeuroGenomeVector.BuildValidatedRaceSpec(t.CoreArchetype.Value)
            : CreateDefaultBeastSpec(t);

        // Reset stages >= 2 so pipeline progression is genuinely verified step-by-step
        spec.HasBonesAndTendons = true;
        spec.HasDistalDigitRigging = true;
        spec.HasVoxelGridBase = true;
        spec.HasBodyPartsAndLocomotionVerified = false;
        spec.HasSensoryDetails = false;
        spec.HasLimbJoiningAndFineSculpting = false;
        spec.IsRegisteredInRefinementQueue = false;

        var specimen = new CreaturePipelineSpecimen(species, t.AssetId, spec)
        {
            CurrentStage = CreatureCreationStage.Stage1SkeletonTendonsAndVoxelBase
        };

        BuildAnatomicalRig(t, specimen);
        PopulateStage1VoxelGridBase(t, specimen);
        return specimen;
    }

    /// <summary>
    /// Stage 2: Create body parts over the Stage 1 skeleton/voxel base and verify 0-alloc walk/fly locomotion
    /// BEFORE any sensory details are added.
    /// </summary>
    public static LocomotionGaitMetrics VerifyStage2BodyPartsAndLocomotion(CreaturePipelineSpecimen specimen, float timeSec = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(specimen);
        if (specimen.CurrentStage < CreatureCreationStage.Stage1SkeletonTendonsAndVoxelBase ||
            !specimen.ChecklistSpec.HasBonesAndTendons ||
            !specimen.ChecklistSpec.HasDistalDigitRigging ||
            !specimen.ChecklistSpec.HasVoxelGridBase)
        {
            throw new InvalidOperationException("Stage 1 (bones, tendons, distal digits, voxel base) must be completed before Stage 2.");
        }

        var t = GetTemplate(specimen.Species);
        BuildStage2BodyParts(t, specimen);

        var metrics = EvaluateLocomotionStep0Alloc(t.Locomotion, t.StatureMeters, t.BaseMassKg, specimen.Tendons, timeSec);
        if (!metrics.IsVerified)
        {
            throw new InvalidOperationException($"Stage 2 locomotion verification failed for {specimen.Species}.");
        }

        specimen.LocomotionMetrics = metrics;
        specimen.ChecklistSpec.HasBodyPartsAndLocomotionVerified = true;
        specimen.CurrentStage = CreatureCreationStage.Stage2BodyPartsAndLocomotion;
        return metrics;
    }

    /// <summary>
    /// Pure 0-byte steady-state GC locomotion verifier for walk, quadruped, jet-leap, and wing-flight gaits.
    /// </summary>
    public static LocomotionGaitMetrics EvaluateLocomotionStep0Alloc(
        LocomotionMode mode,
        float statureMeters,
        float massKg,
        ReadOnlySpan<TendonConnectorDef> tendons,
        float timeSec)
    {
        if (tendons.Length == 0 || statureMeters <= 0f || massKg <= 0f || float.IsNaN(timeSec))
            return new LocomotionGaitMetrics(mode, 0f, 0f, 0f, false);

        float kleiberScale = MathF.Pow(massKg / 75f, -0.25f);
        float freqHz = Math.Clamp(1.8f * kleiberScale, 0.55f, 3.2f);
        float phase = timeSec * freqHz * MathF.PI * 2f;
        float swing = MathF.Abs(MathF.Sin(phase)) + 0.35f;

        float stride = mode switch
        {
            LocomotionMode.BipedalWalk => statureMeters * 0.42f * swing,
            LocomotionMode.QuadrupedWalk => statureMeters * 0.65f * swing,
            LocomotionMode.JetLeapQuadruped => statureMeters * 1.45f * swing,
            LocomotionMode.WingedFlight => statureMeters * 1.85f * swing,
            _ => 0f
        };

        float clearance = mode == LocomotionMode.WingedFlight
            ? statureMeters * (0.8f + 0.25f * MathF.Abs(MathF.Cos(phase)))
            : statureMeters * 0.14f * MathF.Abs(MathF.Sin(phase));

        float primaryStiffness = tendons[0].StiffnessNPerM;
        float peakStressKPa = (massKg * 9.81f) / MathF.Max(1f, primaryStiffness * 0.01f);
        bool valid = stride > 0.05f && !float.IsNaN(stride) && !float.IsInfinity(peakStressKPa);

        return new LocomotionGaitMetrics(mode, stride, clearance, peakStressKPa, valid);
    }

    /// <summary>
    /// Stage 3: Add sensory details (eyes, ears, nose, gills/heat-pits) strictly AFTER Stage 2 locomotion passes.
    /// </summary>
    public static void AddStage3SensoryDetails(CreaturePipelineSpecimen specimen)
    {
        ArgumentNullException.ThrowIfNull(specimen);
        if (!specimen.ChecklistSpec.HasBodyPartsAndLocomotionVerified)
            throw new InvalidOperationException("Locomotion-Before-Sensory Gate Violation: Stage 2 locomotion must be verified before Stage 3 sensory details.");

        var t = GetTemplate(specimen.Species);
        float s = t.VoxelUnitMeters;
        float headY = t.Kind == CreatureKind.Humanoid ? t.StatureMeters * 0.85f : t.StatureMeters * 0.72f;
        float headZ = t.Kind == CreatureKind.Humanoid ? 1.5f * s : 5.5f * s;

        // Twin eyes (Law X emissive/iris contrast)
        AddVoxel(specimen.Voxels, new Vector3(-1.2f * s, headY + 0.8f * s, headZ), s, t.EyeColor, MaterialId.GemRuby);
        AddVoxel(specimen.Voxels, new Vector3(1.2f * s, headY + 0.8f * s, headZ), s, t.EyeColor, MaterialId.GemRuby);

        // Nose / snout / sensory pit
        AddVoxel(specimen.Voxels, new Vector3(0f, headY, headZ + s), s, t.BodyShadow, MaterialId.Bone);

        // Ears / pinnae or thermal gill vents
        float earLen = t.Species == Stage5QueueSpecies.Elf ? 3f : (t.Species is Stage5QueueSpecies.Goblin or Stage5QueueSpecies.Wolf ? 2f : 1f);
        for (int e = 1; e <= (int)earLen; e++)
        {
            AddVoxel(specimen.Voxels, new Vector3((-2f - e * 0.6f) * s, headY + e * 0.4f * s, headZ - s), s, t.BodyHigh, MaterialId.WoodOak);
            AddVoxel(specimen.Voxels, new Vector3((2f + e * 0.6f) * s, headY + e * 0.4f * s, headZ - s), s, t.BodyHigh, MaterialId.WoodOak);
        }

        if (t.Species is Stage5QueueSpecies.FireDrake or Stage5QueueSpecies.GreatDragon or Stage5QueueSpecies.CyanLizard or Stage5QueueSpecies.AllometricWyvern)
        {
            // Thermal gill / vent slits along neck
            AddVoxel(specimen.Voxels, new Vector3(-1.8f * s, headY - 2f * s, headZ - 2.5f * s), s, t.AccentColor, MaterialId.GemCrystal);
            AddVoxel(specimen.Voxels, new Vector3(1.8f * s, headY - 2f * s, headZ - 2.5f * s), s, t.AccentColor, MaterialId.GemCrystal);
        }

        specimen.ChecklistSpec.HasSensoryDetails = true;
        specimen.CurrentStage = CreatureCreationStage.Stage3SensoryDetails;
    }

    /// <summary>
    /// Stage 4: Join limbs cleanly across tendon bridges and sculpt finer anatomical details (crests, claws, bevels).
    /// </summary>
    public static void JoinLimbsAndFineSculptStage4(CreaturePipelineSpecimen specimen)
    {
        ArgumentNullException.ThrowIfNull(specimen);
        if (!specimen.ChecklistSpec.HasSensoryDetails)
            throw new InvalidOperationException("Stage 3 sensory details must be added before Stage 4 limb joining & fine sculpting.");

        var t = GetTemplate(specimen.Species);
        float s = t.VoxelUnitMeters;
        float shoulderY = t.Kind == CreatureKind.Humanoid ? t.StatureMeters * 0.68f : t.StatureMeters * 0.52f;

        // Clean shoulder/hip tendon bridge collars
        for (int side = -1; side <= 1; side += 2)
        {
            AddVoxel(specimen.Voxels, new Vector3(side * 2.5f * s, shoulderY, 0f), s * 1.15f, t.BodyHigh, MaterialId.Bone);
            AddVoxel(specimen.Voxels, new Vector3(side * 2.2f * s, shoulderY - s, s * 0.5f), s, t.BodyShadow, MaterialId.WoodOak);

            // Stepped tapering claws / fingers on terminal extremities
            AddVoxel(specimen.Voxels, new Vector3(side * 3.5f * s, s * 0.5f, 2.2f * s), s * 0.7f, t.AccentColor, MaterialId.Bone);
            AddVoxel(specimen.Voxels, new Vector3(side * 3.0f * s, s * 0.5f, 2.4f * s), s * 0.7f, t.AccentColor, MaterialId.Bone);
        }

        if (t.HasHornsOrCrest)
        {
            float crownY = t.Kind == CreatureKind.Humanoid ? t.StatureMeters * 0.96f : t.StatureMeters * 0.88f;
            AddVoxel(specimen.Voxels, new Vector3(-1.4f * s, crownY, 2f * s), s, t.AccentColor, MaterialId.Bone);
            AddVoxel(specimen.Voxels, new Vector3(1.4f * s, crownY, 2f * s), s, t.AccentColor, MaterialId.Bone);
            AddVoxel(specimen.Voxels, new Vector3(-1.8f * s, crownY + s, 1.4f * s), s * 0.8f, t.AccentColor, MaterialId.Bone);
            AddVoxel(specimen.Voxels, new Vector3(1.8f * s, crownY + s, 1.4f * s), s * 0.8f, t.AccentColor, MaterialId.Bone);
        }

        specimen.ChecklistSpec.HasLimbJoiningAndFineSculpting = true;
        specimen.CurrentStage = CreatureCreationStage.Stage4LimbJoiningAndFineSculpting;
    }

    /// <summary>
    /// Stage 5: Execute an iterative refinement pass, register in the Stage 5 Queue, and validate against
    /// RaceAndMaterialChecklistValidator.
    /// </summary>
    public static Stage5RefinementReport RunStage5RefinementPass(CreaturePipelineSpecimen specimen, int targetPass = 1)
    {
        ArgumentNullException.ThrowIfNull(specimen);
        if (!specimen.ChecklistSpec.HasLimbJoiningAndFineSculpting)
            throw new InvalidOperationException("Stage 4 limb joining & fine sculpting must complete before Stage 5 refinement.");

        var t = GetTemplate(specimen.Species);
        specimen.ChecklistSpec.IsRegisteredInRefinementQueue = true;
        specimen.CurrentStage = CreatureCreationStage.Stage5IterativeRefinementQueue;

        // Iterative refinement pass: add stepped dorsal/pectoral bevels per pass
        while (specimen.RefinementPass < targetPass)
        {
            specimen.RefinementPass++;
            float s = t.VoxelUnitMeters;
            float y = t.StatureMeters * (0.45f + 0.05f * specimen.RefinementPass);
            AddVoxel(specimen.Voxels, new Vector3(0f, y, -1.6f * s), s * 0.9f, t.AccentColor, MaterialId.Bone);
        }

        var errs = RaceAndMaterialChecklistValidator.ValidateFullCreatureSpec(specimen.ChecklistSpec);
        int distalCount = 0;
        for (int i = 0; i < specimen.Bones.Length; i++)
        {
            if (specimen.Bones[i].BoneId >= 100) distalCount++;
        }

        float voxelVol = t.VoxelUnitMeters * t.VoxelUnitMeters * t.VoxelUnitMeters;
        float derivedMass = specimen.Voxels.Count * voxelVol * 1050f;

        var report = new Stage5RefinementReport(
            specimen.Species,
            specimen.RefinementPass,
            specimen.Bones.Length,
            distalCount,
            specimen.Tendons.Length,
            specimen.Voxels.Count,
            derivedMass,
            specimen.LocomotionMetrics.StrideDisplacementMeters,
            specimen.ChecklistSpec.HasBodyPartsAndLocomotionVerified,
            errs.Count == 0);

        specimen.LastRefinementReport = report;
        return report;
    }

    /// <summary>
    /// Runs the full 5-Stage Pipeline end-to-end for a queued species.
    /// </summary>
    public static CreaturePipelineSpecimen BuildCompleteStage5Specimen(Stage5QueueSpecies species, int refinementPass = 1)
    {
        var specimen = BuildStage1SkeletonAndVoxelBase(species);
        VerifyStage2BodyPartsAndLocomotion(specimen);
        AddStage3SensoryDetails(specimen);
        JoinLimbsAndFineSculptStage4(specimen);
        RunStage5RefinementPass(specimen, refinementPass);
        return specimen;
    }

    private static void BuildAnatomicalRig(SpeciesTemplate t, CreaturePipelineSpecimen specimen)
    {
        // Root (0: Torso), Neck (1), Head (2), Limbs (3..6), plus distal fingers/claws (100..107)
        var bones = new List<BoneJointDef>(16)
        {
            new(0, -1, Vector3.Zero, t.StatureMeters * 0.40f, t.StatureMeters * 0.16f, t.BaseMassKg * 0.44f, DfTissueType.Muscle, true),
            new(1, 0, new Vector3(0, t.StatureMeters * 0.35f, 0), t.StatureMeters * 0.12f, t.StatureMeters * 0.08f, t.BaseMassKg * 0.06f, DfTissueType.Bone, true),
            new(2, 1, new Vector3(0, t.StatureMeters * 0.14f, 0), t.StatureMeters * 0.18f, t.StatureMeters * 0.12f, t.BaseMassKg * 0.10f, DfTissueType.Bone, true),
            new(3, 0, new Vector3(-t.StatureMeters * 0.22f, t.StatureMeters * 0.24f, 0), t.StatureMeters * 0.32f, t.StatureMeters * 0.06f, t.BaseMassKg * 0.08f, DfTissueType.Muscle, false),
            new(4, 0, new Vector3(t.StatureMeters * 0.22f, t.StatureMeters * 0.24f, 0), t.StatureMeters * 0.32f, t.StatureMeters * 0.06f, t.BaseMassKg * 0.08f, DfTissueType.Muscle, false),
            new(5, 0, new Vector3(-t.StatureMeters * 0.14f, -t.StatureMeters * 0.20f, 0), t.StatureMeters * 0.38f, t.StatureMeters * 0.08f, t.BaseMassKg * 0.11f, DfTissueType.Muscle, false),
            new(6, 0, new Vector3(t.StatureMeters * 0.14f, -t.StatureMeters * 0.20f, 0), t.StatureMeters * 0.38f, t.StatureMeters * 0.08f, t.BaseMassKg * 0.11f, DfTissueType.Muscle, false),
            // Distal fingers / claws on left & right terminal limbs
            new(100, 3, new Vector3(-0.04f, -0.08f, 0.03f), 0.06f, 0.015f, t.BaseMassKg * 0.005f, DfTissueType.Bone, false),
            new(101, 3, new Vector3(-0.02f, -0.08f, 0.04f), 0.06f, 0.015f, t.BaseMassKg * 0.005f, DfTissueType.Bone, false),
            new(102, 4, new Vector3(0.04f, -0.08f, 0.03f), 0.06f, 0.015f, t.BaseMassKg * 0.005f, DfTissueType.Bone, false),
            new(103, 4, new Vector3(0.02f, -0.08f, 0.04f), 0.06f, 0.015f, t.BaseMassKg * 0.005f, DfTissueType.Bone, false),
            new(104, 5, new Vector3(-0.02f, -0.06f, 0.06f), 0.05f, 0.015f, t.BaseMassKg * 0.005f, DfTissueType.Bone, false),
            new(105, 6, new Vector3(0.02f, -0.06f, 0.06f), 0.05f, 0.015f, t.BaseMassKg * 0.005f, DfTissueType.Bone, false)
        };

        if (t.HasWings)
        {
            bones.Add(new(7, 0, new Vector3(-t.StatureMeters * 0.35f, t.StatureMeters * 0.28f, -0.1f), t.StatureMeters * 0.75f, 0.05f, t.BaseMassKg * 0.07f, DfTissueType.Bone, false));
            bones.Add(new(8, 0, new Vector3(t.StatureMeters * 0.35f, t.StatureMeters * 0.28f, -0.1f), t.StatureMeters * 0.75f, 0.05f, t.BaseMassKg * 0.07f, DfTissueType.Bone, false));
            bones.Add(new(106, 7, new Vector3(-t.StatureMeters * 0.45f, 0.04f, -0.1f), 0.18f, 0.02f, t.BaseMassKg * 0.005f, DfTissueType.Bone, false));
            bones.Add(new(107, 8, new Vector3(t.StatureMeters * 0.45f, 0.04f, -0.1f), 0.18f, 0.02f, t.BaseMassKg * 0.005f, DfTissueType.Bone, false));
        }

        float stiff = MathF.Max(18000f, t.BaseMassKg * 260f);
        var tendons = new List<TendonConnectorDef>
        {
            new(0, 0, 1, stiff, 6800f, t.StatureMeters * 0.18f),
            new(1, 1, 2, stiff * 0.9f, 6200f, t.StatureMeters * 0.14f),
            new(2, 0, 3, stiff * 0.8f, 5400f, t.StatureMeters * 0.28f),
            new(3, 0, 4, stiff * 0.8f, 5400f, t.StatureMeters * 0.28f),
            new(4, 0, 5, stiff * 1.1f, 7200f, t.StatureMeters * 0.35f),
            new(5, 0, 6, stiff * 1.1f, 7200f, t.StatureMeters * 0.35f),
            new(6, 3, 100, stiff * 0.4f, 3200f, 0.07f),
            new(7, 4, 102, stiff * 0.4f, 3200f, 0.07f)
        };

        specimen.Bones = bones.ToArray();
        specimen.Tendons = tendons.ToArray();
        specimen.Sockets = new[]
        {
            new RigSocketDef(0, 2, RigSocketKind.Jaw, new Vector3(0, -0.05f, 0.12f), 4500f),
            new RigSocketDef(1, 4, RigSocketKind.WeaponHand, new Vector3(0.15f, 0f, 0.1f), 2500f),
            new RigSocketDef(2, 0, RigSocketKind.MountSaddle, new Vector3(0, 0.2f, 0f), 45000f)
        };
        specimen.SeverPoints = new[]
        {
            new SeverDecapitationPointDef(0, 1, true, true, 7500f, 5.2f, t.BaseMassKg * 80f)
        };
    }

    private static void PopulateStage1VoxelGridBase(SpeciesTemplate t, CreaturePipelineSpecimen specimen)
    {
        float s = t.VoxelUnitMeters;
        // Discrete axial voxel grid base anchored to spine & limbs
        for (int y = 0; y < 8; y++)
        {
            AddVoxel(specimen.Voxels, new Vector3(0f, (y + 0.5f) * s * 1.5f, 0f), s, t.BodyShadow, MaterialId.Bone);
        }
        // Distal digit grid anchors
        for (int side = -1; side <= 1; side += 2)
        {
            AddVoxel(specimen.Voxels, new Vector3(side * 2.5f * s, s * 0.5f, 1.5f * s), s, t.BodyShadow, MaterialId.Bone);
            AddVoxel(specimen.Voxels, new Vector3(side * 3.0f * s, s * 0.5f, 2.0f * s), s, t.BodyShadow, MaterialId.Bone);
        }
    }

    private static void BuildStage2BodyParts(SpeciesTemplate t, CreaturePipelineSpecimen specimen)
    {
        float s = t.VoxelUnitMeters;
        bool isQuad = t.Locomotion is LocomotionMode.QuadrupedWalk or LocomotionMode.JetLeapQuadruped;

        // Torso & limbs (zero sensory organs yet!)
        int torsoMinY = isQuad ? 3 : 5;
        int torsoMaxY = isQuad ? 6 : 11;
        int torsoMinZ = isQuad ? -3 : -1;
        int torsoMaxZ = isQuad ? 3 : 1;

        for (int y = torsoMinY; y <= torsoMaxY; y++)
        {
            for (int z = torsoMinZ; z <= torsoMaxZ; z++)
            {
                for (int x = -2; x <= 2; x++)
                {
                    uint col = z == torsoMaxZ ? t.BodyHigh : (z == torsoMinZ ? t.BodyShadow : t.BodyMid);
                    AddVoxel(specimen.Voxels, new Vector3(x * s, y * s, z * s), s, col, MaterialId.WoodOak);
                }
            }
        }

        // Legs / arms
        for (int side = -1; side <= 1; side += 2)
        {
            for (int y = 0; y < torsoMinY; y++)
            {
                AddVoxel(specimen.Voxels, new Vector3(side * 2f * s, (y + 0.5f) * s, isQuad ? 2f * s : 0f), s, t.BodyMid, MaterialId.WoodOak);
                if (isQuad)
                    AddVoxel(specimen.Voxels, new Vector3(side * 2f * s, (y + 0.5f) * s, -2f * s), s, t.BodyMid, MaterialId.WoodOak);
            }
        }

        // Wings if flying species
        if (t.HasWings)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                for (int w = 3; w <= 7; w++)
                {
                    AddVoxel(specimen.Voxels, new Vector3(side * w * s, (torsoMaxY - 1) * s, -s), s, t.BodyHigh, MaterialId.WoodOak);
                    AddVoxel(specimen.Voxels, new Vector3(side * w * s, (torsoMaxY - 2) * s, -2f * s), s, t.BodyShadow, MaterialId.WoodOak);
                }
            }
        }

        if (t.HasTail)
        {
            for (int tz = 1; tz <= 4; tz++)
                AddVoxel(specimen.Voxels, new Vector3(0f, torsoMinY * s, (torsoMinZ - tz) * s), s, t.BodyMid, MaterialId.WoodOak);
        }
    }

    private static void AddVoxel(List<ToolMicroVoxel> list, Vector3 pos, float size, uint color, MaterialId mat)
    {
        list.Add(new ToolMicroVoxel(pos, new Vector3(size, size, size), color, mat));
    }

    private static RaceCompletenessSpec CreateDefaultBeastSpec(SpeciesTemplate t)
    {
        return new RaceCompletenessSpec
        {
            Name = t.AssetId,
            Kind = t.Kind,
            HasRiggingMapping = true,
            GrowRatePerYear = 0.08f,
            MinAdultAgeYears = 3f,
            MaxLifespanYears = 120f,
            HealFactor = 1.1f,
            Needs = new List<string> { "Hunger", "Rest", "Safety" },
            GeneticsTraits = new List<string> { "Allometry", "Locomotion" },
            CultureTags = new List<string> { "Subterranean" },
            SupportsEvolveOnLevelUp = true,
            EvolutionTier = 1,
            BeastAbilities = BeastAbilityFlags.PoisonBite | BeastAbilityFlags.MagicEvolutionBurst,
            HasSomaticNervousSystem = true,
            HasBiologicalImperatives = true,
            HasPsychologySliders = true,
            HasTemporalMemory = true,
            HasMatingAndGenomeSpec = true
        };
    }
}
