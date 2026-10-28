using System;
using System.Numerics;
using Xunit;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Micro.SocialWeb;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Storyteller;

namespace Chimera.Tests.Micro;

public class RimWorldPsychologyTests
{
    // ==========================================
    // 1. NEEDS & CHEMICAL DEPENDENCY TESTS
    // ==========================================

    [Fact]
    public void ContinuousNeedCurves_MetabolicConsumption_ScalesWithMassAndExertion()
    {
        float baseline = ContinuousNeedCurves.ComputeMetabolicConsumption(70.0f, 0.0f);
        Assert.True(baseline > 0.0f);

        // Larger mass consumes more calories (Kleiber's Law)
        float heavy = ContinuousNeedCurves.ComputeMetabolicConsumption(140.0f, 0.0f);
        Assert.True(heavy > baseline);

        // Physical exertion consumes more calories
        float sprinting = ContinuousNeedCurves.ComputeMetabolicConsumption(70.0f, 1.0f);
        Assert.True(sprinting > baseline);
        Assert.InRange(sprinting / baseline, 2.1f, 2.3f);
    }

    [Fact]
    public void ContinuousNeedCurves_CabinFever_NeutralAboveThreshold_SteepBelow()
    {
        // 0.50 outdoor exposure -> 0.0 mood penalty
        float neutral = ContinuousNeedCurves.EvaluateCabinFeverMoodOffset(0.50f);
        Assert.Equal(0.0f, neutral);

        // Exactly at 0.20 -> 0.0
        float threshold = ContinuousNeedCurves.EvaluateCabinFeverMoodOffset(0.20f);
        Assert.Equal(0.0f, threshold);

        // Severe confinement (0.0 outdoors) -> -15.0 mood penalty
        float severe = ContinuousNeedCurves.EvaluateCabinFeverMoodOffset(0.0f);
        Assert.Equal(-15.0f, severe);

        // Monotonic increase in penalty as outdoors drops
        float prev = 0.0f;
        for (float o = 0.20f; o >= 0.0f; o -= 0.02f)
        {
            float cur = ContinuousNeedCurves.EvaluateCabinFeverMoodOffset(o);
            Assert.True(cur <= prev);
            prev = cur;
        }
    }

    [Fact]
    public void ContinuousNeedCurves_RecreationTolerance_ReducesJoyEfficiency()
    {
        float rawJoy = 0.20f;
        float freshJoy = ContinuousNeedCurves.ComputeEffectiveRecreationGain(rawJoy, currentTolerance01: 0.0f);
        Assert.Equal(rawJoy, freshJoy);

        float boredJoy = ContinuousNeedCurves.ComputeEffectiveRecreationGain(rawJoy, currentTolerance01: 1.0f);
        Assert.True(boredJoy < freshJoy);
        Assert.Equal(rawJoy * 0.15f, boredJoy, 3); // 15% floor
    }

    [Fact]
    public void ChemicalDependency_IngestionDecayAndWithdrawalPenalty()
    {
        var record = ChemicalDependencyRecord.Create(ChemicalKind.WakeUp);
        Assert.Equal(0.0f, record.Saturation);
        Assert.Equal(0.0f, record.AddictionLevel);

        // Ingest dose
        record.IngestDose(0.80f, 1000, addictiveness: 0.10f);
        Assert.Equal(0.80f, record.Saturation);
        Assert.True(record.AddictionLevel > 0.0f);
        Assert.True(record.Tolerance > 0.0f);

        // While saturation is high, withdrawal severity is 0
        Assert.Equal(0.0f, record.EvaluateWithdrawalMoodOffset());

        // Step decay until saturation is depleted
        record.StepDecay(500_000L);
        Assert.InRange(record.Saturation, 0.0f, 0.01f);

        // Now in withdrawal -> negative mood offset up to MaxWithdrawalMoodPenalty (-22.0)
        float withdrawalMood = record.EvaluateWithdrawalMoodOffset();
        Assert.True(withdrawalMood < 0.0f);
        Assert.True(withdrawalMood >= -22.0f);
    }

    [Fact]
    public void PawnNeedTracker_SimulationTicks_DecaysNeedsAndAccumulatesOffsets()
    {
        var tracker = new PawnNeedTracker(entityId: 501);
        tracker.FoodSaturation = 0.90f;
        tracker.RestEnergy = 0.90f;
        tracker.JoyLevel = 0.80f;
        tracker.OutdoorsExposure = 0.80f;
        tracker.IsIndoors = true;

        // Step 1 in-game hour (2,500 simulation ticks)
        tracker.StepSimulationTicks(1000, NeedConstants.TicksPerHour);

        Assert.True(tracker.FoodSaturation < 0.90f);
        Assert.True(tracker.RestEnergy < 0.90f);
        Assert.True(tracker.JoyLevel < 0.80f);
        Assert.True(tracker.OutdoorsExposure < 0.80f);

        // Calculate mood offsets
        float total = tracker.CalculateTotalNeedMoodOffset(
            out float food,
            out float rest,
            out float joy,
            out float comfort,
            out float beauty,
            out float cabin,
            out float withdrawal);

        Assert.InRange(total, -10.0f, 25.0f);
    }

    // ==========================================
    // 2. THOUGHTS & TRAIT PSYCHOLOGY TESTS
    // ==========================================

    [Fact]
    public void TraitPsychologyProfile_BreakThresholdOffsets_AreConsistent()
    {
        var profile = TraitPsychologyProfile.CreateDefault();
        profile.Neuroticism = 0.50f;
        Assert.Equal(0.0f, profile.CalculateThresholdOffset(), 2);

        // Iron willed trait drops break threshold by ~0.18
        profile.AddTrait(PawnTraitFlags.IronWilled);
        float offset = profile.CalculateThresholdOffset();
        Assert.True(offset < -0.15f);

        // Volatile trait raises break threshold
        var volatileProfile = TraitPsychologyProfile.CreateDefault();
        volatileProfile.AddTrait(PawnTraitFlags.Volatile);
        Assert.True(volatileProfile.CalculateThresholdOffset() > 0.15f);
    }

    [Fact]
    public void TraitPsychologyProfile_TransformsThoughts_BloodlustAndCannibal()
    {
        var normalProfile = TraitPsychologyProfile.CreateDefault();
        var cannibalProfile = TraitPsychologyProfile.CreateDefault();
        cannibalProfile.AddTrait(PawnTraitFlags.Cannibal);

        var bloodlustProfile = TraitPsychologyProfile.CreateDefault();
        bloodlustProfile.AddTrait(PawnTraitFlags.Bloodlust);

        // Eating human meat: normal -15, cannibal +15
        float baseMeatOffset = ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.AteHumanMeat).BaseMoodOffset;
        Assert.Equal(-15.0f, baseMeatOffset);

        float normalMeat = normalProfile.TransformThoughtMoodOffset(StagedThoughtDefId.AteHumanMeat, baseMeatOffset);
        float cannibalMeat = cannibalProfile.TransformThoughtMoodOffset(StagedThoughtDefId.AteHumanMeat, baseMeatOffset);
        Assert.Equal(-15.0f, normalMeat);
        Assert.Equal(15.0f, cannibalMeat);

        // Witnessing death: normal -5, bloodlust +8
        float baseDeathOffset = ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.WitnessedDeath).BaseMoodOffset;
        float normalDeath = normalProfile.TransformThoughtMoodOffset(StagedThoughtDefId.WitnessedDeath, baseDeathOffset);
        float bloodlustDeath = bloodlustProfile.TransformThoughtMoodOffset(StagedThoughtDefId.WitnessedDeath, baseDeathOffset);
        Assert.Equal(-5.0f, normalDeath);
        Assert.Equal(8.0f, bloodlustDeath);
    }

    [Fact]
    public void SituationalThoughtEvaluator_EvaluatesDarknessTableAndNightOwl()
    {
        var profile = TraitPsychologyProfile.CreateDefault();
        profile.AddTrait(PawnTraitFlags.NightOwl);

        // Daylight at 14:00 without table in darkness
        var contextDay = new PawnEnvironmentContext
        {
            AteWithoutTable = true,
            AmbientLux = 0.0f,
            DayHour = 14.0f,
            IsSleeping = false,
            BedroomImpressiveness01 = 0.50f
        };

        float moodDay = SituationalThoughtEvaluator.EvaluateSituationalMoodOffset(in contextDay, in profile);
        // AteWithoutTable (-3) + Darkness (-5) + NightOwlInDaylight (-10) + DecentBedroom (+2) = -16.0
        Assert.Equal(-16.0f, moodDay, 1);

        // Night time at 02:00 in well-lit room
        var contextNight = new PawnEnvironmentContext
        {
            AteWithoutTable = false,
            AmbientLux = 0.80f,
            DayHour = 2.0f,
            IsSleeping = false,
            BedroomImpressiveness01 = 0.80f
        };

        float moodNight = SituationalThoughtEvaluator.EvaluateSituationalMoodOffset(in contextNight, in profile);
        // NightOwlAtNight (+16) + ImpressiveBedroom (+5) = +21.0
        Assert.Equal(21.0f, moodNight, 1);
    }

    // ==========================================
    // 3. SOCIAL MATRIX & INTERACTION TESTS
    // ==========================================

    [Fact]
    public void UnmanagedSocialMatrix_CalculatesNetOpinionAndRomanceProbability()
    {
        var matrix = new UnmanagedSocialMatrix();
        ref var rel = ref matrix.GetOrCreateRecord(601);
        rel.BaseOpinion = 20.0f;
        rel.IdeologicalCompatibility = 0.50f; // +15
        rel.PersonalityCompatibility = 0.50f; // +10
        rel.ChitchatCount = 10;                 // +6.6
        rel.RomanceAttraction = 0.80f;

        var profile = TraitPsychologyProfile.CreateDefault();
        float opinion = matrix.EvaluateOpinion(601, 1000, null, in profile);
        // 20 + 15 + 10 + 6.6 = 51.6
        Assert.InRange(opinion, 50.0f, 53.0f);

        float romanceChance = matrix.EvaluateRomanceAttemptChance(
            601,
            netOpinion: opinion,
            initiatorHasPartner: false,
            targetHasPartner: false);

        Assert.True(romanceChance > 0.30f);

        // If target already has partner, romance chance drops drastically
        float marriedRomanceChance = matrix.EvaluateRomanceAttemptChance(
            601,
            netOpinion: opinion,
            initiatorHasPartner: false,
            targetHasPartner: true);

        Assert.True(marriedRomanceChance < romanceChance * 0.20f);
    }

    [Fact]
    public void SocialInteractionSimulator_InsultEscalatesToSocialFightUnderHostility()
    {
        var initSocial = new UnmanagedSocialMatrix();
        var targetSocial = new UnmanagedSocialMatrix();

        var initProfile = TraitPsychologyProfile.CreateDefault();
        initProfile.AddTrait(PawnTraitFlags.Abrasive);
        initProfile.Agreeableness = 0.10f;

        var targetProfile = TraitPsychologyProfile.CreateDefault();
        targetProfile.AddTrait(PawnTraitFlags.Bloodlust);
        targetProfile.Agreeableness = 0.10f;

        ref var targetRel = ref targetSocial.GetOrCreateRecord(701);
        targetRel.BaseOpinion = -40.0f; // Existing dislike

        // Low pseudo random roll ensures insult path triggers
        var result = SocialInteractionSimulator.ExecuteInteraction(
            initiatorId: 701,
            targetId: 702,
            initiatorMood: 0.10f, // Bad mood
            in initProfile,
            in targetProfile,
            initSocial,
            targetSocial,
            currentTick: 10_000,
            pseudoRandomRoll01: 0.05f);

        Assert.True(result.Type == SocialInteractionType.Insult || result.Type == SocialInteractionType.SocialFightTriggered);
        Assert.True(result.OpinionDelta < 0.0f);
    }

    // ==========================================
    // 4. ADVANCED MENTAL BREAK TESTS
    // ==========================================

    [Fact]
    public void AdvancedMentalBreakSystem_TriggersPyromaniacSpreeAndRecoversCatharsis()
    {
        var breakSystem = new AdvancedMentalBreakSystem();
        var pyroProfile = TraitPsychologyProfile.CreateDefault();
        pyroProfile.AddTrait(PawnTraitFlags.Pyromaniac);

        breakSystem.UpdateThresholds(in pyroProfile);

        // Extreme low mood (0.01)
        long currentTick = 1000;
        var memoryPool = new ThoughtMemoryPool();

        // Step until break triggers
        while (!breakSystem.IsInMentalBreak && currentTick < 100_000)
        {
            currentTick += 100;
            breakSystem.StepMentalState(currentTick, 0.01f, in pyroProfile, memoryPool, elapsedTicks: 100, pseudoRandomRoll01: 0.01f);
        }

        Assert.True(breakSystem.IsInMentalBreak);
        Assert.Equal(StagedBreakTier.Extreme, breakSystem.CurrentDirective.Tier);
        Assert.Equal(StagedBreakKind.FireStartingSpree, breakSystem.CurrentDirective.Kind);

        // Fast forward break duration to trigger recovery
        breakSystem.RecoverFromBreak(currentTick, memoryPool);
        Assert.False(breakSystem.IsInMentalBreak);

        // Verify Catharsis memory (+60 mood for Extreme break) was added to memory pool
        float catharsis = memoryPool.GetAggregateMoodOffset(currentTick);
        Assert.InRange(catharsis, 59.0f, 61.0f);
    }

    // ==========================================
    // 5. STORYTELLER TENSION & THREAT POINTS TESTS
    // ==========================================

    [Fact]
    public void StorytellerTensionEngine_ThreatPoints_ScaleWithWealthAndMoodSympathy()
    {
        var engine = new StorytellerTensionEngine();

        // Baseline: 5 colonists, 50,000 wealth, normal mood (0.50)
        float basePoints = engine.ComputeThreatPoints(colonistCount: 5, colonyWealth: 50_000.0f, averageColonyMood01: 0.50f);
        // popPoints: 5 * 40 = 200, wealthPoints: 50,000 * 0.005 = 250 -> 450 total points
        Assert.Equal(450.0f, basePoints);

        // High wealth (200,000) scales points up
        float wealthyPoints = engine.ComputeThreatPoints(colonistCount: 5, colonyWealth: 200_000.0f, averageColonyMood01: 0.50f);
        Assert.True(wealthyPoints > basePoints);

        // Depressed colony on verge of mental break (mood = 0.05) triggers sympathy dampening (drops by ~40-50%)
        float brokenColonyPoints = engine.ComputeThreatPoints(colonistCount: 5, colonyWealth: 50_000.0f, averageColonyMood01: 0.05f);
        Assert.True(brokenColonyPoints < basePoints);
        Assert.InRange(brokenColonyPoints / basePoints, 0.55f, 0.65f);
    }

    [Fact]
    public void StorytellerTensionEngine_CassandraPacing_TransitionsRampToLull()
    {
        var engine = new StorytellerTensionEngine
        {
            Personality = StorytellerPersonality.CassandraClassic
        };

        // Advance 2.3 days (50% through on-phase)
        long halfOnTicks = StorytellerTensionEngine.CassandraOnPhaseTicks / 2;
        var res1 = engine.StepStoryteller(1000, 5, 50_000.0f, 0.50f, elapsedTicks: halfOnTicks);
        Assert.InRange(engine.CurrentTension, 0.49f, 0.51f);
        Assert.False(res1.Triggered);

        // Advance the remainder of the on-phase -> should trigger major threat and enter lull
        var res2 = engine.StepStoryteller(1000 + (ulong)halfOnTicks, 5, 50_000.0f, 0.50f, elapsedTicks: halfOnTicks + 1);
        Assert.True(res2.Triggered);
        Assert.Equal(IncidentCategory.MajorThreat, res2.Category);
        Assert.True(engine.LullTicksRemaining > 0);
    }

    // ==========================================
    // 6. ANATOMY & 3D VOXEL RIG TESTS
    // ==========================================

    [Fact]
    public void PawnHealthSet_CalculatesContinuousCapacitiesAndTrauma()
    {
        var health = PawnHealthSet.CreateFresh();
        Assert.False(health.IsDead);
        Assert.False(health.IsDowned);

        health.CalculateCapacities(
            out float cons,
            out float moving,
            out float manip,
            out float sight,
            out float hearing,
            out float talking,
            out float breathing,
            out float bloodPumping);

        Assert.Equal(1.0f, cons, 2);
        Assert.Equal(1.0f, moving, 2);
        Assert.Equal(1.0f, manip, 2);

        // Inflict severe damage on Left Leg (20 HP out of 30)
        health.InflictDamage(PawnBodyPartIndex.LeftLeg, 20.0f);
        health.CalculateCapacities(out _, out float movingInjured, out _, out _, out _, out _, out _, out _);
        Assert.True(movingInjured < 1.0f);
        Assert.True(movingInjured > 0.0f);

        // Amputate Spine -> moving drops to 0, pawn collapses (downed)
        health.AmputatePart(PawnBodyPartIndex.Spine);
        health.CalculateCapacities(out _, out float movingParalyzed, out _, out _, out _, out _, out _, out _);
        Assert.Equal(0.0f, movingParalyzed);
        Assert.True(health.IsDowned);

        // Destroy Brain -> Instant Death
        health.InflictDamage(PawnBodyPartIndex.Brain, 50.0f);
        Assert.True(health.IsDead);
    }

    [Fact]
    public void PawnHealthSet_Amputation_RecursivelyDestroysChildren()
    {
        var health = PawnHealthSet.CreateFresh();
        Assert.True(health.GetPartEfficiency(PawnBodyPartIndex.LeftArm) > 0.0f);
        Assert.True(health.GetPartEfficiency(PawnBodyPartIndex.LeftHand) > 0.0f);

        // Amputate Left Clavicle (shoulder)
        health.AmputatePart(PawnBodyPartIndex.LeftClavicle);

        // Arm and Hand should be automatically destroyed
        Assert.Equal(0.0f, health.GetPartEfficiency(PawnBodyPartIndex.LeftClavicle));
        Assert.Equal(0.0f, health.GetPartEfficiency(PawnBodyPartIndex.LeftArm));
        Assert.Equal(0.0f, health.GetPartEfficiency(PawnBodyPartIndex.LeftHand));

        // Right side is untouched
        Assert.Equal(1.0f, health.GetPartEfficiency(PawnBodyPartIndex.RightArm));
    }

    [Fact]
    public void PawnVoxelRigDescriptor_RaycastHitTestingAndAmputationMasking()
    {
        var health = PawnHealthSet.CreateFresh();

        // 1. Raycast fired directly at Head: (0, 1.55, 3.0) towards -Z
        bool headHit = PawnVoxelRigDescriptor.TryRaycastPawnRig(
            new Vector3(0, 1.55f, 3.0f),
            new Vector3(0, 0, -1.0f),
            in health,
            out var hitBone,
            out var hitPart,
            out float dist);

        Assert.True(headHit);
        Assert.Equal(VoxelBoneKind.Head, hitBone);
        Assert.True(dist > 0.0f);

        // 2. Raycast fired at Left Arm: (-0.35, 0.95, 3.0) towards -Z
        bool armHit = PawnVoxelRigDescriptor.TryRaycastPawnRig(
            new Vector3(-0.35f, 0.95f, 3.0f),
            new Vector3(0, 0, -1.0f),
            in health,
            out var armBone,
            out _,
            out _);

        Assert.True(armHit);
        Assert.Equal(VoxelBoneKind.LeftArm, armBone);

        // 3. Amputate Left Arm -> subsequent raycast passes through!
        health.AmputatePart(PawnBodyPartIndex.LeftArm);
        bool severedArmHit = PawnVoxelRigDescriptor.TryRaycastPawnRig(
            new Vector3(-0.35f, 0.95f, 3.0f),
            new Vector3(0, 0, -1.0f),
            in health,
            out _,
            out _,
            out _);

        Assert.False(severedArmHit, "Raycast should not hit an amputated limb box.");
    }

    [Fact]
    public void ContinuousCapacityCalculations_ScalesMoveAndWorkSpeeds()
    {
        // 1.0 moving -> 4.6 m/s
        float normalSpeed = ContinuousCapacityCalculations.CalculateMoveSpeedMps(1.0f);
        Assert.Equal(4.60f, normalSpeed, 2);

        // 0.50 moving -> 2.3 m/s
        float halfSpeed = ContinuousCapacityCalculations.CalculateMoveSpeedMps(0.50f);
        Assert.Equal(2.30f, halfSpeed, 2);

        // Incapacitated -> 0.0 m/s
        Assert.Equal(0.0f, ContinuousCapacityCalculations.CalculateMoveSpeedMps(0.02f));

        // Work speed
        float normalWork = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(1.0f, 1.0f);
        Assert.Equal(1.0f, normalWork, 2);

        float impairedWork = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(0.50f, 0.50f);
        Assert.True(impairedWork < normalWork);
        Assert.InRange(impairedWork, 0.40f, 0.50f);
    }
}
