using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Anatomy;

/// <summary>
/// Categorical result of a surgical runic prosthetic implantation attempt.
/// </summary>
public enum SurgeryOutcomeKind : byte
{
    Success = 0,
    MinorFail = 1,
    MajorFail = 2,
    CatastrophicFail = 3,
    InvalidBill = 4
}

/// <summary>
/// Unmanaged surgical bill specifying the target part, augmentation, anesthesia depth,
/// surgeon medical skill [0..20], and operating room cleanliness [0..1].
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SurgicalBill
{
    public PawnBodyPartIndex TargetPart;
    public RunicAugmentationKind AugmentationKind;
    public float AnesthesiaDepth01;   // [0.0, 1.0]
    public float SurgeonSkill;        // [0.0, 20.0]
    public float RoomCleanliness01;   // [0.0, 1.0]
    public float SurgeonManipulation; // [0.0, 2.0], defaults to 1.0 if <= 0
    public float SurgeonSight;        // [0.0, 2.0], defaults to 1.0 if <= 0

    public SurgicalBill(
        PawnBodyPartIndex targetPart,
        RunicAugmentationKind augmentationKind,
        float anesthesiaDepth01,
        float surgeonSkill,
        float roomCleanliness01,
        float surgeonManipulation = 1.0f,
        float surgeonSight = 1.0f)
    {
        TargetPart = targetPart;
        AugmentationKind = augmentationKind;
        AnesthesiaDepth01 = Math.Clamp(anesthesiaDepth01, 0.0f, 1.0f);
        SurgeonSkill = Math.Clamp(surgeonSkill, 0.0f, 20.0f);
        RoomCleanliness01 = Math.Clamp(roomCleanliness01, 0.0f, 1.0f);
        SurgeonManipulation = Math.Clamp(surgeonManipulation, 0.05f, 2.0f);
        SurgeonSight = Math.Clamp(surgeonSight, 0.05f, 2.0f);
    }
}

/// <summary>
/// Unmanaged outcome returned by <see cref="RunicProstheticSurgeryEngine.TryExecuteSurgery"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SurgeryOutcome
{
    public SurgeryOutcomeKind OutcomeKind;
    public byte Success;
    public PawnBodyPartIndex TargetPart;
    public RunicAugmentationKind InstalledKind;
    public float SuccessChance01;
    public float Roll01;
    public float ResultingEfficiencyMultiplier;
    public float BloodLossInflicted;
    public float PainInflicted;
    public float InfectionSeed01;
    public float PartDamageInflicted;

    public readonly bool IsSuccess => Success != 0;
}

/// <summary>
/// Skill-gated runic prosthetic surgical evaluation and implantation engine.
/// Pure C#, deterministic, zero heap allocations.
/// </summary>
public static class RunicProstheticSurgeryEngine
{
    /// <summary>
    /// Skill-gated metadata row defining minimum medical skill, difficulty factor, and trauma potential.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly struct SurgicalSkillTier
    {
        public RunicAugmentationKind Kind { get; }
        public float MinRecommendedSkill { get; }
        public float BaseDifficultyFactor { get; }
        public float BaseTraumaScale { get; }

        public SurgicalSkillTier(RunicAugmentationKind kind, float minRecommendedSkill, float baseDifficultyFactor, float baseTraumaScale)
        {
            Kind = kind;
            MinRecommendedSkill = minRecommendedSkill;
            BaseDifficultyFactor = baseDifficultyFactor;
            BaseTraumaScale = baseTraumaScale;
        }
    }

    /// <summary>
    /// Returns the skill-gated difficulty parameters for each <see cref="RunicAugmentationKind"/>.
    /// </summary>
    public static SurgicalSkillTier GetSkillGate(RunicAugmentationKind kind) => kind switch
    {
        RunicAugmentationKind.IronwoodPegLeg => new(kind, minRecommendedSkill: 2.0f, baseDifficultyFactor: 0.92f, baseTraumaScale: 0.35f),
        RunicAugmentationKind.LivingBranchHand => new(kind, minRecommendedSkill: 4.0f, baseDifficultyFactor: 0.85f, baseTraumaScale: 0.45f),

        RunicAugmentationKind.DwarvenClockworkArm => new(kind, minRecommendedSkill: 7.0f, baseDifficultyFactor: 0.78f, baseTraumaScale: 0.60f),
        RunicAugmentationKind.DwarvenClockworkLeg => new(kind, minRecommendedSkill: 7.0f, baseDifficultyFactor: 0.78f, baseTraumaScale: 0.60f),
        RunicAugmentationKind.MythrilRunicSpine => new(kind, minRecommendedSkill: 11.0f, baseDifficultyFactor: 0.62f, baseTraumaScale: 0.85f),

        RunicAugmentationKind.ArcaneGolemArm => new(kind, minRecommendedSkill: 10.0f, baseDifficultyFactor: 0.70f, baseTraumaScale: 0.75f),
        RunicAugmentationKind.ArcaneGolemLeg => new(kind, minRecommendedSkill: 10.0f, baseDifficultyFactor: 0.70f, baseTraumaScale: 0.75f),
        RunicAugmentationKind.DragonEyeJewel => new(kind, minRecommendedSkill: 12.0f, baseDifficultyFactor: 0.60f, baseTraumaScale: 0.80f),
        RunicAugmentationKind.TrollBloodHeartGraft => new(kind, minRecommendedSkill: 14.0f, baseDifficultyFactor: 0.52f, baseTraumaScale: 1.00f),
        RunicAugmentationKind.SylphWingLungs => new(kind, minRecommendedSkill: 12.0f, baseDifficultyFactor: 0.60f, baseTraumaScale: 0.85f),
        RunicAugmentationKind.LeviathanBloodFiltration => new(kind, minRecommendedSkill: 13.0f, baseDifficultyFactor: 0.56f, baseTraumaScale: 0.90f),

        _ => new(RunicAugmentationKind.None, 0.0f, 0.0f, 1.0f)
    };

    /// <summary>
    /// Checks whether <paramref name="part"/> is anatomically compatible with <paramref name="kind"/>
    /// (allowing symmetrical left/right paired limbs, eyes, lungs, and kidneys).
    /// </summary>
    public static bool IsPartCompatible(PawnBodyPartIndex part, RunicAugmentationKind kind)
    {
        if (kind == RunicAugmentationKind.None || (uint)part >= PawnBodyPartRegistry.TotalParts)
            return false;

        return kind switch
        {
            RunicAugmentationKind.IronwoodPegLeg or
            RunicAugmentationKind.DwarvenClockworkLeg or
            RunicAugmentationKind.ArcaneGolemLeg => part is PawnBodyPartIndex.LeftLeg or PawnBodyPartIndex.RightLeg or PawnBodyPartIndex.LeftFoot or PawnBodyPartIndex.RightFoot,

            RunicAugmentationKind.LivingBranchHand => part is PawnBodyPartIndex.LeftHand or PawnBodyPartIndex.RightHand,

            RunicAugmentationKind.DwarvenClockworkArm or
            RunicAugmentationKind.ArcaneGolemArm => part is PawnBodyPartIndex.LeftArm or PawnBodyPartIndex.RightArm or PawnBodyPartIndex.LeftHand or PawnBodyPartIndex.RightHand,

            RunicAugmentationKind.MythrilRunicSpine => part == PawnBodyPartIndex.Spine,
            RunicAugmentationKind.DragonEyeJewel => part is PawnBodyPartIndex.LeftEye or PawnBodyPartIndex.RightEye,
            RunicAugmentationKind.TrollBloodHeartGraft => part == PawnBodyPartIndex.Heart,
            RunicAugmentationKind.SylphWingLungs => part is PawnBodyPartIndex.LeftLung or PawnBodyPartIndex.RightLung,
            RunicAugmentationKind.LeviathanBloodFiltration => part is PawnBodyPartIndex.Liver or PawnBodyPartIndex.LeftKidney or PawnBodyPartIndex.RightKidney,
            _ => false
        };
    }

    /// <summary>
    /// Evaluates deterministic surgical success probability [0.02, 0.99] from the skill-gated table,
    /// anesthesia depth [0..1], room cleanliness [0..1], and surgeon capacities.
    /// </summary>
    public static float EvaluateSuccessChance(in SurgicalBill bill)
    {
        if (!IsPartCompatible(bill.TargetPart, bill.AugmentationKind)) return 0.0f;

        SurgicalSkillTier gate = GetSkillGate(bill.AugmentationKind);
        float skill = Math.Clamp(bill.SurgeonSkill, 0.0f, 20.0f);
        float anesthesia = Math.Clamp(bill.AnesthesiaDepth01, 0.0f, 1.0f);
        float cleanliness = Math.Clamp(bill.RoomCleanliness01, 0.0f, 1.0f);
        float manip = bill.SurgeonManipulation > 0.0f ? Math.Clamp(bill.SurgeonManipulation, 0.05f, 2.0f) : 1.0f;
        float sight = bill.SurgeonSight > 0.0f ? Math.Clamp(bill.SurgeonSight, 0.05f, 2.0f) : 1.0f;

        float capacityFactor = ContinuousCapacityCalculations.CalculatePrecisionSuccessMultiplier(manip, sight);

        // Skill gate: sharp penalty below MinRecommendedSkill, smooth mastery curve above it.
        float skillFactor;
        if (skill < gate.MinRecommendedSkill)
        {
            float deficitRatio = gate.MinRecommendedSkill > 0.0f ? skill / gate.MinRecommendedSkill : 1.0f;
            skillFactor = 0.15f + 0.45f * deficitRatio * deficitRatio;
        }
        else
        {
            float surplus = (skill - gate.MinRecommendedSkill) / Math.Max(1.0f, 20.0f - gate.MinRecommendedSkill);
            skillFactor = 0.72f + (0.43f * surplus);
        }

        // Unsedated / shallow anesthesia causes involuntary flinching.
        float anesthesiaFactor = 0.45f + (0.55f * anesthesia);
        float cleanlinessFactor = 0.75f + (0.25f * cleanliness);

        float rawChance = gate.BaseDifficultyFactor * skillFactor * anesthesiaFactor * cleanlinessFactor * Math.Clamp(capacityFactor, 0.25f, 1.50f);
        return Math.Clamp(rawChance, 0.02f, 0.99f);
    }

    /// <summary>
    /// Executes a bionic/runic surgical procedure against <paramref name="health"/> using deterministic
    /// SplitMix64 sampling of <paramref name="seed"/>. On success, installs the <see cref="RunicAugmentationKind"/>
    /// onto <paramref name="health"/> and recalculates capacities. Zero heap allocations.
    /// </summary>
    public static bool TryExecuteSurgery(
        ref PawnHealthSet health,
        in SurgicalBill bill,
        ulong seed,
        out SurgeryOutcome outcome)
    {
        if (health.IsDead || !IsPartCompatible(bill.TargetPart, bill.AugmentationKind))
        {
            outcome = new SurgeryOutcome
            {
                OutcomeKind = SurgeryOutcomeKind.InvalidBill,
                Success = 0,
                TargetPart = bill.TargetPart,
                InstalledKind = RunicAugmentationKind.None,
                ResultingEfficiencyMultiplier = 0.0f
            };
            return false;
        }

        float chance01 = EvaluateSuccessChance(in bill);
        float roll01 = DeterministicUnitFloat(seed ^ ((ulong)bill.TargetPart << 16) ^ ((ulong)bill.AugmentationKind << 24));
        float anesthesia = Math.Clamp(bill.AnesthesiaDepth01, 0.0f, 1.0f);
        float cleanliness = Math.Clamp(bill.RoomCleanliness01, 0.0f, 1.0f);
        SurgicalSkillTier gate = GetSkillGate(bill.AugmentationKind);
        var def = RunicAugmentationRegistry.GetDef(bill.AugmentationKind);

        if (roll01 <= chance01)
        {
            health.SetInstalledAugmentation(bill.TargetPart, bill.AugmentationKind);

            float mildBlood = 0.01f + (1.0f - anesthesia) * 0.02f;
            float mildPain = (1.0f - anesthesia) * 0.30f + 0.03f;
            float infectionRisk = (1.0f - cleanliness) * 0.18f;

            health.BloodLoss = Math.Clamp(health.BloodLoss + mildBlood, 0.0f, 1.0f);
            health.Pain = Math.Clamp(health.Pain + mildPain, 0.0f, 1.0f);
            health.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out _);

            outcome = new SurgeryOutcome
            {
                OutcomeKind = SurgeryOutcomeKind.Success,
                Success = 1,
                TargetPart = bill.TargetPart,
                InstalledKind = bill.AugmentationKind,
                SuccessChance01 = chance01,
                Roll01 = roll01,
                ResultingEfficiencyMultiplier = def.EfficiencyMultiplier,
                BloodLossInflicted = mildBlood,
                PainInflicted = mildPain,
                InfectionSeed01 = infectionRisk,
                PartDamageInflicted = 0.0f
            };
            return true;
        }

        // Skill-gated failure severity table
        float failMargin = roll01 - chance01;
        float skillDeficit = Math.Max(0.0f, (gate.MinRecommendedSkill - bill.SurgeonSkill) / 20.0f);
        float severity = failMargin + skillDeficit * 0.35f;

        SurgeryOutcomeKind failKind = severity switch
        {
            >= 0.55f => SurgeryOutcomeKind.CatastrophicFail,
            >= 0.25f => SurgeryOutcomeKind.MajorFail,
            _ => SurgeryOutcomeKind.MinorFail
        };

        float partDamage = failKind switch
        {
            SurgeryOutcomeKind.CatastrophicFail => 18.0f * gate.BaseTraumaScale,
            SurgeryOutcomeKind.MajorFail => 9.0f * gate.BaseTraumaScale,
            _ => 3.5f * gate.BaseTraumaScale
        };
        float bloodLoss = failKind switch
        {
            SurgeryOutcomeKind.CatastrophicFail => 0.28f * gate.BaseTraumaScale,
            SurgeryOutcomeKind.MajorFail => 0.12f * gate.BaseTraumaScale,
            _ => 0.04f
        };
        float pain = Math.Clamp((failKind == SurgeryOutcomeKind.CatastrophicFail ? 0.65f : 0.35f) * (1.15f - anesthesia * 0.65f), 0.05f, 1.0f);
        float infectionSeed = Math.Clamp((1.0f - cleanliness) * 0.45f + (failKind == SurgeryOutcomeKind.CatastrophicFail ? 0.35f : 0.15f), 0.0f, 1.0f);

        health.InflictDamage(bill.TargetPart, partDamage);
        health.BloodLoss = Math.Clamp(health.BloodLoss + bloodLoss, 0.0f, 1.0f);
        health.Pain = Math.Clamp(health.Pain + pain, 0.0f, 1.0f);
        health.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out _);

        outcome = new SurgeryOutcome
        {
            OutcomeKind = failKind,
            Success = 0,
            TargetPart = bill.TargetPart,
            InstalledKind = RunicAugmentationKind.None,
            SuccessChance01 = chance01,
            Roll01 = roll01,
            ResultingEfficiencyMultiplier = 0.0f,
            BloodLossInflicted = bloodLoss,
            PainInflicted = pain,
            InfectionSeed01 = infectionSeed,
            PartDamageInflicted = partDamage
        };
        return false;
    }

    private static float DeterministicUnitFloat(ulong seed)
    {
        ulong z = seed + 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 40) * (1.0f / 16777216.0f);
    }
}
