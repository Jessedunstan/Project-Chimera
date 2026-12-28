using System;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Combat;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Social;
using Chimera.Core.Micro.SocialWeb;
using Chimera.Core.Micro.Storyteller;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Simulation;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class PsychologyStorytellerIntegrationTests
{
    [Fact]
    public void TraumaAndCatharsis_NeuroticAsymptoteAndSingleCatharsisOnBreakRecovery()
    {
        var calmProfile = new TraitPsychologyProfile { Neuroticism = 0.25f, Agreeableness = 0.7f, Conscientiousness = 0.7f, Extraversion = 0.5f, Openness = 0.5f };
        var neuroticProfile = new TraitPsychologyProfile { Neuroticism = 0.90f, Agreeableness = 0.7f, Conscientiousness = 0.7f, Extraversion = 0.5f, Openness = 0.5f };

        var calmTrauma = TraumaAndCatharsisSystem.CreateTrauma(ChronicTraumaKind.SevereMutilation, in calmProfile, startTick: 0);
        var neuroticTrauma = TraumaAndCatharsisSystem.CreateTrauma(ChronicTraumaKind.SevereMutilation, in neuroticProfile, startTick: 0);

        Assert.True(neuroticTrauma.AsymptoticFloor > calmTrauma.AsymptoticFloor);
        Assert.True(neuroticTrauma.GetCurrentMoodPenalty(10_000_000) >= neuroticTrauma.AsymptoticFloor - 0.001f);

        Span<ChronicTraumaRecord> buffer = stackalloc ChronicTraumaRecord[TraumaAndCatharsisSystem.MaxTraumaSlots];
        TraumaAndCatharsisSystem.RecordTrauma(buffer, ChronicTraumaKind.SevereMutilation, in neuroticProfile, currentTick: 100);
        Assert.True(TraumaAndCatharsisSystem.EvaluateAggregateBreakThresholdElevation(buffer, 100) > 0.05f);

        // Verify AdvancedMentalBreakSystem injects Catharsis once upon recovery when ThoughtMemoryPool is passed
        var mental = new AdvancedMentalBreakSystem();
        var pool = new ThoughtMemoryPool();
        mental.UpdateThresholds(in neuroticProfile);
        mental.TriggerMentalBreak(StagedBreakTier.Minor, 1000, in neuroticProfile);
        Assert.True(mental.IsInMentalBreak);

        // Advance past Minor break duration
        mental.StepMentalState(61000, currentMood: 0.20f, in neuroticProfile, memoryPool: pool, elapsedTicks: 60000);
        Assert.False(mental.IsInMentalBreak);

        // Single CatharsisBonus (+40), NOT double-applied (+80)
        float catharsisMood = pool.GetAggregateMoodOffset(61000);
        Assert.InRange(catharsisMood, 39.0f, 41.0f);
    }

    [Fact]
    public void SocialInteractionSimulator_RoutesOpinionAndEscalatesToBrawl()
    {
        var abrasiveProfile = new TraitPsychologyProfile
        {
            Traits = PawnTraitFlags.Abrasive,
            Agreeableness = 0.05f,
            Neuroticism = 0.8f,
            Conscientiousness = 0.3f,
            Extraversion = 0.6f,
            Openness = 0.4f
        };
        var targetProfile = new TraitPsychologyProfile
        {
            Traits = PawnTraitFlags.Bloodlust,
            Agreeableness = 0.05f,
            Neuroticism = 0.7f,
            Conscientiousness = 0.4f,
            Extraversion = 0.5f,
            Openness = 0.4f
        };

        var initSocial = new UnmanagedSocialMatrix();
        var targetSocial = new UnmanagedSocialMatrix();
        targetSocial.GetOrCreateRecord(1).BaseOpinion = -60.0f;

        var result = SocialInteractionSimulator.ExecuteInteraction(
            initiatorId: 1,
            targetId: 201,
            initiatorMood: 0.15f,
            in abrasiveProfile,
            in targetProfile,
            initSocial,
            targetSocial,
            currentTick: 1000,
            pseudoRandomRoll01: 0.01f);

        Assert.True(result.TriggeredSocialFight);
        Assert.Equal(SocialInteractionType.SocialFightTriggered, result.Type);

        var brawl = new BrawlStrikeAttempt(201, 1, 1, BrawlStrikeType.JabPunch, 70.0f, 1.0f, false, true);
        var wound = SocialBrawlCombatResolver.ResolveBrawlStrike(in brawl, 80.0f, 4.0f, 6.0f);
        Assert.True(wound.WoundSeverity.PainInflicted > 0.0f);
    }

    [Fact]
    public void StorytellerTensionEngine_CalculatesWealthFromCatalog_AndTriggersAtPlayableTimeScale()
    {
        var item = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.DwarvenWine, quality: SimItemQuality.Fine);
        Span<SimItemInstanceRecord> items = stackalloc SimItemInstanceRecord[1];
        items[0] = item;

        var artifact = new DfArtifactRecord { ArtifactId = 1, BaseMaterialValue = 200.0f, QualityMultiplier = 6.0f };
        Span<DfArtifactRecord> artifacts = stackalloc DfArtifactRecord[1];
        artifacts[0] = artifact;

        var depot = new DwarvenTradeDepotState();
        float wealth = DwarvenTradeDepotStation.CalculateColonyWealth(items, artifacts, in depot);
        Assert.True(wealth >= 1200.0f);

        var storyteller = new StorytellerTensionEngine
        {
            Personality = StorytellerPersonality.CassandraClassic,
            TimeScaleMultiplier = 40.0f
        };

        bool triggered = false;
        IncidentEvaluationResult lastIncident = default;
        // 120 1Hz steps * 60 ticks * 40x = 288,000 scaled ticks (> CassandraOnPhaseTicks 276,000)
        for (int sec = 1; sec <= 125; sec++)
        {
            var res = storyteller.StepStoryteller((ulong)(sec * 60), colonistCount: 2, wealth, averageColonyMood01: 0.65f, elapsedTicks: 60, pseudoRandomRoll01: 0.75f);
            if (res.Triggered && res.Category == IncidentCategory.MajorThreat)
            {
                triggered = true;
                lastIncident = res;
                break;
            }
        }

        Assert.True(triggered, "CassandraClassic should reach MajorThreat within 125 seconds at TimeScaleMultiplier=40.");
        Assert.True(lastIncident.ThreatPoints > 35.0f);
    }

    [Fact]
    public void PsychologyAndStoryteller_ZeroSteadyStateGcAllocations()
    {
        var profile = new TraitPsychologyProfile { Neuroticism = 0.4f, Agreeableness = 0.6f, Conscientiousness = 0.6f, Extraversion = 0.5f, Openness = 0.5f };
        var needs = new PawnNeedTracker(201);
        var mental = new AdvancedMentalBreakSystem();
        var pool = new ThoughtMemoryPool();
        var initSocial = new UnmanagedSocialMatrix();
        var targetSocial = new UnmanagedSocialMatrix();
        var storyteller = new StorytellerTensionEngine { TimeScaleMultiplier = 40.0f };
        var traumas = new ChronicTraumaRecord[TraumaAndCatharsisSystem.MaxTraumaSlots];
        TraumaAndCatharsisSystem.RecordTrauma(traumas, ChronicTraumaKind.ProlongedStarvation, in profile, 0);

        var somatic = UnifiedSomaticState.CreateDefault();
        Assert.Equal(MoodConstants.BaselineMood, somatic.Mood01, 5);
        float neutralSomaticTarget = ContinuousMoodModel.CalculateTargetMood(
            hungerOffset: 0f,
            restOffset: 0f,
            joyOffset: 0f,
            comfortOffset: 0f,
            beautyOffset: 0f,
            roomSizeOffset: 0f,
            painOffset: 0f,
            thermalOffset: 0f,
            memoryMoodSum: 0f);
        Assert.Equal(MoodConstants.BaselineMood, neutralSomaticTarget, 5);

        float mood = MoodConstants.BaselineMood;
        // Warmup
        for (int i = 1; i <= 10; i++)
        {
            long t = i * 60L;
            needs.StepSimulationTicks((ulong)i, 1);
            float traumaP = TraumaAndCatharsisSystem.ApplyTraumaToSomatic(traumas, t, ref somatic);
            float mem = pool.GetAggregateMoodOffset(t);
            float target = ContinuousMoodModel.CalculateTargetMood(0, 0, 0, 0, 0, 0, 0, 0, mem - traumaP);
            mood = ContinuousMoodModel.StepMoodTowardTarget(mood, target, 60);
            mental.StepMentalState(t, mood, in profile, pool, 60);
            storyteller.StepStoryteller((ulong)t, 1, 500.0f, mood, 60, 0.5f);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 11; i <= 250; i++)
        {
            long t = i * 60L;
            needs.StepSimulationTicks((ulong)i, 1);
            float traumaP = TraumaAndCatharsisSystem.ApplyTraumaToSomatic(traumas, t, ref somatic);
            float mem = pool.GetAggregateMoodOffset(t);
            float target = ContinuousMoodModel.CalculateTargetMood(0, 0, 0, 0, 0, 0, 0, 0, mem - traumaP);
            mood = ContinuousMoodModel.StepMoodTowardTarget(mood, target, 60);
            mental.StepMentalState(t, mood, in profile, pool, 60);
            SocialInteractionSimulator.ExecuteInteraction(1, 201, mood, in profile, in profile, initSocial, targetSocial, (ulong)t, 0.5f);
            storyteller.StepStoryteller((ulong)t, 1, 500.0f, mood, 60, 0.5f);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
