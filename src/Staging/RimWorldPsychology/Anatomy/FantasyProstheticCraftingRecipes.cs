using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Staging.RimWorldPsychology.Anatomy;

/// <summary>
/// Dedicated crafting workstations required to forge runic grafts and high-fantasy prosthetics.
/// </summary>
public enum CraftingWorkstationType : byte
{
    ArtisanWorkbench = 0,
    DwarvenForge = 1,
    RunicAltar = 2,
    FleshWeaverCrucible = 3
}

/// <summary>
/// Unmanaged descriptor defining the material, skill, and workshop requirements to craft a prosthetic.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct ProstheticCraftingRequirement
{
    public RunicAugmentationKind TargetKind { get; }
    public CraftingWorkstationType RequiredStation { get; }
    public float RequiredCraftingSkill { get; }  // [0.0, 20.0]
    public float RequiredArcanaSkill { get; }    // [0.0, 20.0]
    public float MaterialMassKg { get; }
    public int RequiredWoodOrStoneUnits { get; }
    public int RequiredMetalBars { get; }
    public int RequiredRunicShards { get; }
    public long WorkDurationTicks { get; }

    public ProstheticCraftingRequirement(
        RunicAugmentationKind targetKind,
        CraftingWorkstationType requiredStation,
        float requiredCraftingSkill,
        float requiredArcanaSkill,
        float materialMassKg,
        int woodOrStoneUnits,
        int metalBars,
        int runicShards,
        long workDurationTicks)
    {
        TargetKind = targetKind;
        RequiredStation = requiredStation;
        RequiredCraftingSkill = requiredCraftingSkill;
        RequiredArcanaSkill = requiredArcanaSkill;
        MaterialMassKg = materialMassKg;
        RequiredWoodOrStoneUnits = woodOrStoneUnits;
        RequiredMetalBars = metalBars;
        RequiredRunicShards = runicShards;
        WorkDurationTicks = Math.Max(1, workDurationTicks);
    }
}

/// <summary>
/// Unmanaged outcome of a surgical implantation or prosthetic grafting procedure.
/// Blittable, 0 GC pressure.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct SurgicalProcedureResult
{
    public bool IsSuccess { get; }
    public RunicAugmentationKind InstalledKind { get; }
    public float BleedRateInflictedMlPerTick { get; }
    public float InfectionRisk { get; }               // [0.0, 1.0]
    public float TraumaticPainInflicted { get; }       // [0.0, 1.0]
    public bool PartCatastrophicallyDamaged { get; }

    public SurgicalProcedureResult(
        bool isSuccess,
        RunicAugmentationKind installedKind,
        float bleedRateInflictedMlPerTick,
        float infectionRisk,
        float traumaticPainInflicted,
        bool partCatastrophicallyDamaged = false)
    {
        IsSuccess = isSuccess;
        InstalledKind = installedKind;
        BleedRateInflictedMlPerTick = Math.Max(0.0f, bleedRateInflictedMlPerTick);
        InfectionRisk = Math.Clamp(infectionRisk, 0.0f, 1.0f);
        TraumaticPainInflicted = Math.Clamp(traumaticPainInflicted, 0.0f, 1.0f);
        PartCatastrophicallyDamaged = partCatastrophicallyDamaged;
    }
}

/// <summary>
/// High-performance crafting recipe registry and surgical installation risk evaluator.
/// Adapts RimWorld's bionic surgery mechanics into deep medieval-fantasy alchemy and anatomy.
/// </summary>
public static class FantasyProstheticCraftingAndSurgeryEngine
{
    /// <summary>
    /// Gets the deterministic crafting recipe for a given runic prosthetic or graft.
    /// </summary>
    public static ProstheticCraftingRequirement GetRecipe(RunicAugmentationKind kind) => kind switch
    {
        RunicAugmentationKind.IronwoodPegLeg => new(
            kind,
            CraftingWorkstationType.ArtisanWorkbench,
            requiredCraftingSkill: 2.0f,
            requiredArcanaSkill: 0.0f,
            materialMassKg: 4.5f,
            woodOrStoneUnits: 30,
            metalBars: 0,
            runicShards: 0,
            workDurationTicks: 1200),

        RunicAugmentationKind.LivingBranchHand => new(
            kind,
            CraftingWorkstationType.RunicAltar,
            requiredCraftingSkill: 4.0f,
            requiredArcanaSkill: 4.0f,
            materialMassKg: 2.0f,
            woodOrStoneUnits: 20,
            metalBars: 0,
            runicShards: 1,
            workDurationTicks: 2400),

        RunicAugmentationKind.DwarvenClockworkArm => new(
            kind,
            CraftingWorkstationType.DwarvenForge,
            requiredCraftingSkill: 8.0f,
            requiredArcanaSkill: 2.0f,
            materialMassKg: 9.0f,
            woodOrStoneUnits: 0,
            metalBars: 4,
            runicShards: 2,
            workDurationTicks: 6000),

        RunicAugmentationKind.DwarvenClockworkLeg => new(
            kind,
            CraftingWorkstationType.DwarvenForge,
            requiredCraftingSkill: 8.0f,
            requiredArcanaSkill: 2.0f,
            materialMassKg: 13.0f,
            woodOrStoneUnits: 0,
            metalBars: 6,
            runicShards: 2,
            workDurationTicks: 6000),

        RunicAugmentationKind.MythrilRunicSpine => new(
            kind,
            CraftingWorkstationType.DwarvenForge,
            requiredCraftingSkill: 12.0f,
            requiredArcanaSkill: 8.0f,
            materialMassKg: 3.5f,
            woodOrStoneUnits: 0,
            metalBars: 5,
            runicShards: 4,
            workDurationTicks: 12000),

        RunicAugmentationKind.ArcaneGolemArm => new(
            kind,
            CraftingWorkstationType.RunicAltar,
            requiredCraftingSkill: 6.0f,
            requiredArcanaSkill: 10.0f,
            materialMassKg: 16.0f,
            woodOrStoneUnits: 40, // Granite or basalt block
            metalBars: 0,
            runicShards: 6,
            workDurationTicks: 8000),

        RunicAugmentationKind.DragonEyeJewel => new(
            kind,
            CraftingWorkstationType.RunicAltar,
            requiredCraftingSkill: 8.0f,
            requiredArcanaSkill: 14.0f,
            materialMassKg: 0.6f,
            woodOrStoneUnits: 0,
            metalBars: 1, // Gold mounting
            runicShards: 8,
            workDurationTicks: 14000),

        RunicAugmentationKind.TrollBloodHeartGraft => new(
            kind,
            CraftingWorkstationType.FleshWeaverCrucible,
            requiredCraftingSkill: 4.0f,
            requiredArcanaSkill: 12.0f,
            materialMassKg: 2.0f,
            woodOrStoneUnits: 0,
            metalBars: 0,
            runicShards: 6,
            workDurationTicks: 10000),

        _ => new(kind, CraftingWorkstationType.ArtisanWorkbench, 0, 0, 1.0f, 0, 0, 0, 100)
    };

    /// <summary>
    /// Evaluates surgical operation success probability and resulting medical trauma.
    /// Scales continuously with doctor Manipulation, Sight, Medical skill, and room sanitation.
    /// </summary>
    public static SurgicalProcedureResult EvaluateSurgicalInstallation(
        RunicAugmentationKind kind,
        float doctorMedicalSkill,    // [0.0, 20.0]
        float doctorManipulation,    // [0.0, 1.0]
        float doctorSight,           // [0.0, 1.0]
        float roomSanitation,        // [0.0, 1.0]
        float ambientLux,            // [0.0, 1.0]
        bool isPatientSedated,
        float rollZeroToOne)
    {
        float skillNorm = Math.Clamp(doctorMedicalSkill / 20.0f, 0.05f, 1.0f);
        float doctorCompetence = skillNorm * (0.50f * Math.Clamp(doctorManipulation, 0.0f, 1.5f) + 0.50f * Math.Clamp(doctorSight, 0.0f, 1.5f));

        // Unsedated patient flails and thrashes
        if (!isPatientSedated)
        {
            doctorCompetence *= 0.55f;
        }

        float envQuality = 0.70f + 0.20f * Math.Clamp(roomSanitation, 0.0f, 1.0f) + 0.10f * Math.Clamp(ambientLux, 0.0f, 1.0f);

        // Intrinsic difficulty of grafting
        float procedureDifficulty = kind switch
        {
            RunicAugmentationKind.IronwoodPegLeg => 0.85f,
            RunicAugmentationKind.LivingBranchHand => 0.75f,
            RunicAugmentationKind.DwarvenClockworkArm => 0.65f,
            RunicAugmentationKind.DwarvenClockworkLeg => 0.65f,
            RunicAugmentationKind.MythrilRunicSpine => 0.45f,
            RunicAugmentationKind.TrollBloodHeartGraft => 0.40f,
            RunicAugmentationKind.DragonEyeJewel => 0.50f,
            _ => 0.70f
        };

        float successProbability = Math.Clamp(doctorCompetence * envQuality * procedureDifficulty * 1.5f, 0.05f, 0.98f);
        bool isSuccess = rollZeroToOne <= successProbability;

        if (isSuccess)
        {
            // Minor clean incision, easily bandaged
            float bleed = isPatientSedated ? 1.5f : 4.0f;
            float infection = (1.0f - roomSanitation) * 0.15f;
            float pain = isPatientSedated ? 0.20f : 0.75f;

            return new SurgicalProcedureResult(
                isSuccess: true,
                installedKind: kind,
                bleedRateInflictedMlPerTick: bleed,
                infectionRisk: infection,
                traumaticPainInflicted: pain,
                partCatastrophicallyDamaged: false);
        }
        else
        {
            // Surgical mishap
            bool catastrophic = rollZeroToOne > (successProbability + 0.35f);
            float bleed = catastrophic ? 35.0f : 12.0f;
            float infection = (1.0f - roomSanitation) * 0.65f + 0.20f;
            float pain = catastrophic ? 0.95f : 0.60f;

            return new SurgicalProcedureResult(
                isSuccess: false,
                installedKind: RunicAugmentationKind.None,
                bleedRateInflictedMlPerTick: bleed,
                infectionRisk: infection,
                traumaticPainInflicted: pain,
                partCatastrophicallyDamaged: catastrophic);
        }
    }
}
