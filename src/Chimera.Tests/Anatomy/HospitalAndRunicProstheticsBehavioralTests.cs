using System;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Micro.Anatomy;
using Xunit;

namespace Chimera.Tests.Anatomy;

/// <summary>
/// Independent runtime behavioral and 1,000-tick 0-byte steady-state GC tests
/// for <see cref="HospitalTriageEngine"/>, <see cref="RunicProstheticSurgeryEngine"/>, and <see cref="PawnHealthSet"/>.
/// </summary>
public sealed class HospitalAndRunicProstheticsBehavioralTests
{
    [Fact]
    public void HospitalTriageEngine_CleanVsDirtyBed_ModulatesInfectionImmunityRace()
    {
        var cleanHospital = new HospitalTriageEngine(bedCapacity: 4);
        cleanHospital.RegisterBed(0, 1, 0, cleanliness01: 0.95f, medicalQuality01: 0.90f);

        var dirtyHospital = new HospitalTriageEngine(bedCapacity: 4);
        dirtyHospital.RegisterBed(2, 1, 0, cleanliness01: 0.05f, medicalQuality01: 0.40f);

        var cleanHealth = PawnHealthSet.CreateFresh();
        cleanHealth.InflictDamage(PawnBodyPartIndex.LeftLeg, 12.0f);
        cleanHealth.BloodLoss = 0.25f;

        var dirtyHealth = PawnHealthSet.CreateFresh();
        dirtyHealth.InflictDamage(PawnBodyPartIndex.LeftLeg, 12.0f);
        dirtyHealth.BloodLoss = 0.25f;

        var cleanTreatment = WoundTreatmentState.CreateDefault(patientEntityId: 101);
        var dirtyTreatment = WoundTreatmentState.CreateDefault(patientEntityId: 102);

        var cleanInfection = WoundInfectionState.CreateActive(101, PawnBodyPartIndex.LeftLeg, initialInfection01: 0.20f, initialImmunity01: 0.10f);
        var dirtyInfection = WoundInfectionState.CreateActive(102, PawnBodyPartIndex.LeftLeg, initialInfection01: 0.20f, initialImmunity01: 0.10f);

        // Step 1 tick first to verify both patients are admitted to their respective beds (slot 0).
        cleanHospital.StepTick(1, ref cleanHealth, ref cleanTreatment, ref cleanInfection, patientEntityId: 101);
        dirtyHospital.StepTick(1, ref dirtyHealth, ref dirtyTreatment, ref dirtyInfection, patientEntityId: 102);

        Assert.Equal(0, cleanTreatment.AssignedBedSlot);
        Assert.Equal(0, dirtyTreatment.AssignedBedSlot);

        // Advance remaining 2,999 ticks (50 seconds total at 60Hz) to resolve the race divergence.
        for (ulong tick = 2; tick <= 3000; tick++)
        {
            cleanHospital.StepTick(tick, ref cleanHealth, ref cleanTreatment, ref cleanInfection, patientEntityId: 101);
            dirtyHospital.StepTick(tick, ref dirtyHealth, ref dirtyTreatment, ref dirtyInfection, patientEntityId: 102);
        }

        Assert.True(cleanHospital.Beds[0].HygieneInfectionMultiplier < dirtyHospital.Beds[0].HygieneInfectionMultiplier);
        Assert.True(cleanHospital.Beds[0].HygieneImmunityMultiplier > dirtyHospital.Beds[0].HygieneImmunityMultiplier);

        // Clean sterile bed should cure or keep patient ahead in immunity vs infection;
        // filthy bed accelerates infection toward fatal sepsis.
        float cleanMargin = cleanInfection.Immunity01 - cleanInfection.Infection01;
        float dirtyMargin = dirtyInfection.Immunity01 - dirtyInfection.Infection01;

        Assert.False(cleanHealth.IsDead, "Clean-bed patient should survive infection race.");
        Assert.True(
            cleanInfection.IsCured != 0 || cleanMargin > dirtyMargin,
            $"Expected clean bed to outperform dirty bed in infection vs immunity race. Clean(cured={cleanInfection.IsCured}, imm={cleanInfection.Immunity01:F3}, inf={cleanInfection.Infection01:F3}) vs Dirty(imm={dirtyInfection.Immunity01:F3}, inf={dirtyInfection.Infection01:F3}).");
        Assert.True(dirtyInfection.Infection01 > cleanInfection.Infection01 || dirtyInfection.IsFatalSepsis != 0);
    }

    [Fact]
    public void HospitalTriageEngine_SplintsSuturesAndCrutches_AccelerateHealingAndBoostMobility()
    {
        var treatedHospital = new HospitalTriageEngine(bedCapacity: 2);
        treatedHospital.RegisterBed(0, 1, 0, cleanliness01: 0.85f, medicalQuality01: 0.85f);

        var untreatedHospital = new HospitalTriageEngine(bedCapacity: 2);
        untreatedHospital.RegisterBed(0, 1, 0, cleanliness01: 0.85f, medicalQuality01: 0.85f);

        var treatedHealth = PawnHealthSet.CreateFresh();
        treatedHealth.InflictDamage(PawnBodyPartIndex.RightLeg, 20.0f);
        treatedHealth.BloodLoss = 0.30f;

        var untreatedHealth = PawnHealthSet.CreateFresh();
        untreatedHealth.InflictDamage(PawnBodyPartIndex.RightLeg, 20.0f);
        untreatedHealth.BloodLoss = 0.30f;

        var treatedState = WoundTreatmentState.CreateDefault(patientEntityId: 201);
        var untreatedState = WoundTreatmentState.CreateDefault(patientEntityId: 202);

        HospitalTriageEngine.ApplyTreatment(
            ref treatedState,
            setBone: true,
            applySplint: true,
            applySuture: true,
            grantCrutch: true,
            doctorSkill01: 0.90f);

        Assert.Equal(1, treatedState.IsBoneSet);
        Assert.Equal(1, treatedState.HasSplint);
        Assert.Equal(1, treatedState.HasSuture);
        Assert.Equal(1, treatedState.HasCrutchAssist);
        Assert.True(treatedState.HealingMultiplier > untreatedState.HealingMultiplier);

        // Crutch assist must raise effective moving capacity above impaired base moving.
        treatedHealth.CalculateCapacities(out _, out float baseMoving, out _, out _, out _, out _, out _, out _);
        float crutchMoving = HospitalTriageEngine.ComputeCrutchAssistedMoving(baseMoving, in treatedState);
        Assert.True(crutchMoving > baseMoving, $"Expected crutch moving ({crutchMoving:F3}) > base moving ({baseMoving:F3}).");

        var noInfectionA = default(WoundInfectionState);
        var noInfectionB = default(WoundInfectionState);

        for (ulong tick = 1; tick <= 600; tick++)
        {
            treatedHospital.StepTick(tick, ref treatedHealth, ref treatedState, ref noInfectionA, patientEntityId: 201);
            untreatedHospital.StepTick(tick, ref untreatedHealth, ref untreatedState, ref noInfectionB, patientEntityId: 202);
        }

        Assert.True(
            treatedHealth.GetPartEfficiency(PawnBodyPartIndex.RightLeg) > untreatedHealth.GetPartEfficiency(PawnBodyPartIndex.RightLeg),
            "Splinted/sutured/bone-set patient must heal injured leg faster than untreated patient.");
        Assert.True(
            treatedHealth.BloodLoss < untreatedHealth.BloodLoss,
            "Sutured patient must recover blood loss faster than untreated patient.");
    }

    [Fact]
    public void HospitalTriageEngine_1000Ticks_ZeroSteadyStateGcAllocation()
    {
        var engine = new HospitalTriageEngine(bedCapacity: 8);
        engine.RegisterBed(0, 1, 0, cleanliness01: 0.90f, medicalQuality01: 0.90f);
        engine.RegisterBed(2, 1, 0, cleanliness01: 0.75f, medicalQuality01: 0.80f);

        var health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.Torso, 10.0f);
        health.BloodLoss = 0.25f;

        var treatment = WoundTreatmentState.CreateDefault(patientEntityId: 301);
        HospitalTriageEngine.ApplyTreatment(ref treatment, setBone: true, applySplint: true, applySuture: true, grantCrutch: true, doctorSkill01: 0.80f);
        var infection = WoundInfectionState.CreateActive(301, PawnBodyPartIndex.Torso, initialInfection01: 0.10f, initialImmunity01: 0.05f);

        // Warm up JIT & steady-state paths
        for (ulong i = 0; i < 60; i++)
        {
            engine.StepTick(i, ref health, ref treatment, ref infection, patientEntityId: 301);
        }

        // Re-arm active injury/infection before 1,000-tick measurement so full triage + healing + race run every tick
        health = PawnHealthSet.CreateFresh();
        health.InflictDamage(PawnBodyPartIndex.Torso, 15.0f);
        health.BloodLoss = 0.40f;
        infection = WoundInfectionState.CreateActive(301, PawnBodyPartIndex.Torso, initialInfection01: 0.05f, initialImmunity01: 0.02f);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong tick = 1; tick <= 1000; tick++)
        {
            if (tick % 200 == 0)
            {
                health.InflictDamage(PawnBodyPartIndex.Torso, 5.0f);
                health.BloodLoss = 0.35f;
                infection.IsActive = 1;
                infection.IsCured = 0;
                infection.Infection01 = 0.10f;
                infection.Immunity01 = 0.15f;
            }
            engine.StepTick(tick, ref health, ref treatment, ref infection, patientEntityId: 301);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void RunicProstheticSurgeryEngine_SuccessInstallsAugmentationAndIncreasesCapacitiesViaRegistryMultiplier()
    {
        var baseline = PawnHealthSet.CreateFresh();
        baseline.CalculateCapacities(
            out _,
            out float baseMoving,
            out float baseManipulation,
            out float baseSight,
            out _,
            out _,
            out _,
            out _);

        // 1. Install DragonEyeJewel on LeftEye (EfficiencyMultiplier = 1.35f)
        var eyeBill = new SurgicalBill(
            PawnBodyPartIndex.LeftEye,
            RunicAugmentationKind.DragonEyeJewel,
            anesthesiaDepth01: 1.0f,
            surgeonSkill: 19.0f,
            roomCleanliness01: 1.0f,
            surgeonManipulation: 1.25f,
            surgeonSight: 1.25f);

        ulong successEyeSeed = FindDeterministicSeed(in eyeBill, expectSuccess: true);
        var health = PawnHealthSet.CreateFresh();

        bool okEye = RunicProstheticSurgeryEngine.TryExecuteSurgery(ref health, in eyeBill, successEyeSeed, out SurgeryOutcome eyeOutcome);

        var eyeDef = RunicAugmentationRegistry.GetDef(RunicAugmentationKind.DragonEyeJewel);
        Assert.True(okEye);
        Assert.True(eyeOutcome.IsSuccess);
        Assert.Equal(SurgeryOutcomeKind.Success, eyeOutcome.OutcomeKind);
        Assert.Equal(RunicAugmentationKind.DragonEyeJewel, eyeOutcome.InstalledKind);
        Assert.Equal(RunicAugmentationKind.DragonEyeJewel, health.GetInstalledAugmentation(PawnBodyPartIndex.LeftEye));
        Assert.Equal(eyeDef.EfficiencyMultiplier, eyeOutcome.ResultingEfficiencyMultiplier, precision: 4);

        health.CalculateCapacities(out _, out _, out _, out float augSight, out _, out _, out _, out _);
        float expectedSight = (eyeDef.EfficiencyMultiplier + 1.0f) * 0.5f;
        Assert.True(augSight > baseSight, $"Expected augmented sight ({augSight:F3}) > baseline ({baseSight:F3}).");
        Assert.Equal(expectedSight, augSight, precision: 3);

        // 2. Install ArcaneGolemLeg on RightLeg (EfficiencyMultiplier = 1.25f) and check Moving capacity increases
        var legBill = new SurgicalBill(
            PawnBodyPartIndex.RightLeg,
            RunicAugmentationKind.ArcaneGolemLeg,
            anesthesiaDepth01: 1.0f,
            surgeonSkill: 19.0f,
            roomCleanliness01: 1.0f);

        ulong successLegSeed = FindDeterministicSeed(in legBill, expectSuccess: true);
        bool okLeg = RunicProstheticSurgeryEngine.TryExecuteSurgery(ref health, in legBill, successLegSeed, out SurgeryOutcome legOutcome);

        var legDef = RunicAugmentationRegistry.GetDef(RunicAugmentationKind.ArcaneGolemLeg);
        Assert.True(okLeg);
        Assert.Equal(RunicAugmentationKind.ArcaneGolemLeg, health.GetInstalledAugmentation(PawnBodyPartIndex.RightLeg));
        Assert.Equal(legDef.EfficiencyMultiplier, legOutcome.ResultingEfficiencyMultiplier, precision: 4);

        health.CalculateCapacities(out _, out float augMoving, out _, out _, out _, out _, out _, out _);
        Assert.True(augMoving > baseMoving, $"Expected augmented moving ({augMoving:F3}) > baseline ({baseMoving:F3}).");
        Assert.True(baseManipulation > 0.0f);
    }

    [Fact]
    public void RunicProstheticSurgeryEngine_FailedSurgeryInflictsPainAndDamageWithoutInstalling()
    {
        var botchedBill = new SurgicalBill(
            PawnBodyPartIndex.LeftArm,
            RunicAugmentationKind.ArcaneGolemArm,
            anesthesiaDepth01: 0.15f,
            surgeonSkill: 1.0f,
            roomCleanliness01: 0.10f,
            surgeonManipulation: 0.60f,
            surgeonSight: 0.60f);

        ulong failSeed = FindDeterministicSeed(in botchedBill, expectSuccess: false);

        var health = PawnHealthSet.CreateFresh();
        float initialPain = health.Pain;
        float initialBloodLoss = health.BloodLoss;
        float initialArmEff = health.GetPartEfficiency(PawnBodyPartIndex.LeftArm);

        bool succeeded = RunicProstheticSurgeryEngine.TryExecuteSurgery(ref health, in botchedBill, failSeed, out SurgeryOutcome outcome);

        Assert.False(succeeded);
        Assert.False(outcome.IsSuccess);
        Assert.NotEqual(SurgeryOutcomeKind.Success, outcome.OutcomeKind);
        Assert.NotEqual(SurgeryOutcomeKind.InvalidBill, outcome.OutcomeKind);
        Assert.Equal(RunicAugmentationKind.None, outcome.InstalledKind);
        Assert.Equal(RunicAugmentationKind.None, health.GetInstalledAugmentation(PawnBodyPartIndex.LeftArm));
        Assert.True(outcome.PainInflicted > 0.0f);
        Assert.True(outcome.PartDamageInflicted > 0.0f);
        Assert.True(health.Pain > initialPain, "Failed surgery must inflict pain.");
        Assert.True(health.BloodLoss > initialBloodLoss, "Failed surgery must inflict blood loss.");
        Assert.True(health.GetPartEfficiency(PawnBodyPartIndex.LeftArm) < initialArmEff, "Failed surgery must damage target body part.");
    }

    private static ulong FindDeterministicSeed(in SurgicalBill bill, bool expectSuccess)
    {
        for (ulong seed = 1; seed <= 5000; seed++)
        {
            var probe = PawnHealthSet.CreateFresh();
            bool ok = RunicProstheticSurgeryEngine.TryExecuteSurgery(ref probe, in bill, seed, out SurgeryOutcome outcome);
            if (ok == expectSuccess && outcome.OutcomeKind != SurgeryOutcomeKind.InvalidBill)
            {
                return seed;
            }
        }

        throw new InvalidOperationException($"Could not find deterministic seed with expectSuccess={expectSuccess}.");
    }
}
