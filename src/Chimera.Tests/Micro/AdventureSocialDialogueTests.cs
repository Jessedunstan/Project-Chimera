using System;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Social;
using Chimera.Core.Micro.Thoughts;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class AdventureSocialDialogueTests
{
    [Fact]
    public void EvaluateDialogue_GreetingWithHighOpinion_ReturnsWarmAgreement()
    {
        var ctx = new DialogueEvaluationContext(
            heroId: 101,
            npcId: 202,
            topic: DialogueTopicKind.Greeting,
            heroCharisma: 0.8f,
            npcOpinionOfHero: 45.0f,
            ideologicalCompatibility: 0.5f,
            romanceAttraction: 0.0f,
            currentTick: 1000);

        var profile = TraitPsychologyProfile.CreateDefault();

        var result = AdventureSocialDialogueEngine.EvaluateDialogue(in ctx, in profile);

        Assert.Equal(DialogueResponseTone.WarmlyWelcoming, result.ResponseTone);
        Assert.Equal(DialogueDirectiveToken.WarmAgreement, result.DirectiveToken);
        Assert.True(result.OpinionDeltaToHero > 0f);
        Assert.Equal(ThoughtMemoryDefId.Chitchat, result.TriggeredThoughtForNpc);
        Assert.False(result.IsViolentEscalation);
    }

    [Fact]
    public void EvaluateDialogue_GreetingWithLowOpinion_ReturnsColdDismissive()
    {
        var ctx = new DialogueEvaluationContext(
            heroId: 101,
            npcId: 202,
            topic: DialogueTopicKind.Greeting,
            heroCharisma: 0.2f,
            npcOpinionOfHero: -40.0f,
            ideologicalCompatibility: 0.0f,
            romanceAttraction: 0.0f,
            currentTick: 1000);

        var profile = TraitPsychologyProfile.CreateDefault();

        var result = AdventureSocialDialogueEngine.EvaluateDialogue(in ctx, in profile);

        Assert.Equal(DialogueResponseTone.ColdDismissive, result.ResponseTone);
        Assert.Equal(DialogueDirectiveToken.AidRefused, result.DirectiveToken);
        Assert.True(result.OpinionDeltaToHero < 0f);
        Assert.Equal(ThoughtMemoryDefId.Slighted, result.TriggeredThoughtForHero);
    }

    [Fact]
    public void EvaluateDialogue_ProvokeInsultWithBloodlust_InitiatesViolentBrawl()
    {
        var ctx = new DialogueEvaluationContext(
            heroId: 101,
            npcId: 202,
            topic: DialogueTopicKind.ProvokeInsult,
            heroCharisma: 0.1f,
            npcOpinionOfHero: -10.0f,
            ideologicalCompatibility: -0.5f,
            romanceAttraction: 0.0f,
            currentTick: 1000);

        var profile = TraitPsychologyProfile.CreateDefault();
        profile.AddTrait(PawnTraitFlags.Bloodlust);
        profile.Neuroticism = 0.85f;

        var result = AdventureSocialDialogueEngine.EvaluateDialogue(in ctx, in profile);

        Assert.Equal(DialogueResponseTone.AggressiveHostile, result.ResponseTone);
        Assert.Equal(DialogueDirectiveToken.BrawlInitiated, result.DirectiveToken);
        Assert.True(result.IsViolentEscalation);
        Assert.Equal(ThoughtMemoryDefId.Insulted, result.TriggeredThoughtForNpc);
    }

    [Fact]
    public void EvaluateDialogue_DiscussIdeology_CompatibleDogma_ReturnsFanaticalZeal()
    {
        var ctx = new DialogueEvaluationContext(
            heroId: 101,
            npcId: 202,
            topic: DialogueTopicKind.DiscussIdeology,
            heroCharisma: 0.5f,
            npcOpinionOfHero: 10.0f,
            ideologicalCompatibility: 0.75f,
            romanceAttraction: 0.0f,
            currentTick: 1000);

        var profile = TraitPsychologyProfile.CreateDefault();

        var result = AdventureSocialDialogueEngine.EvaluateDialogue(in ctx, in profile);

        Assert.Equal(DialogueResponseTone.FanaticalZeal, result.ResponseTone);
        Assert.Equal(DialogueDirectiveToken.DogmaAligned, result.DirectiveToken);
        Assert.True(result.OpinionDeltaToHero >= 12.0f);
        Assert.Equal(ThoughtMemoryDefId.IdeologicalConcurrence, result.TriggeredThoughtForNpc);
    }

    [Fact]
    public void ResolveBrawlStrike_HeavyHookAgainstThinBone_CausesFractureAndKnockdown()
    {
        var strike = new BrawlStrikeAttempt(
            attackerId: 10,
            defenderId: 20,
            targetPartId: 1, // Jaw/Head
            strikeType: BrawlStrikeType.HeavyHook,
            attackerMassKg: 85.0f,
            attackerPhysicalProwess: 1.2f,
            hasBrawlerTrait: true,
            hasBloodlustTrait: false);

        var outcome = SocialBrawlCombatResolver.ResolveBrawlStrike(
            in strike,
            defenderMassKg: 60.0f,
            targetPartBoneThicknessMm: 3.0f, // Fragile bone
            targetPartMuscleThicknessMm: 4.0f);

        Assert.True(outcome.CausedBruising);
        Assert.True(outcome.FracturedBone);
        Assert.True(outcome.KnockedDown);
        Assert.True(outcome.DeliveredImpulseNs > 0f);
    }

    [Fact]
    public void TraumaSystem_NonLinearAsymptoticDecay_NeverDropsBelowAsymptoticFloor()
    {
        var trauma = new ChronicTraumaRecord(
            ChronicTraumaKind.WitnessedMassacre,
            initialSeverity: 35.0f,
            asymptoticFloor: 8.0f,
            halfLifeTicks: 10000.0f,
            startTick: 5000);

        // Immediate tick
        Assert.Equal(35.0f, trauma.GetCurrentMoodPenalty(5000));

        // After 1 half-life (10,000 ticks later): 8 + (35 - 8) * 0.5 = 8 + 13.5 = 21.5
        float penaltyAtHalfLife = trauma.GetCurrentMoodPenalty(15000);
        Assert.InRange(penaltyAtHalfLife, 21.4f, 21.6f);

        // After 10 half-lives: must not drop below asymptotic floor
        float penaltyDistantFuture = trauma.GetCurrentMoodPenalty(105000);
        Assert.True(penaltyDistantFuture >= 8.0f);
        Assert.InRange(penaltyDistantFuture, 8.0f, 8.1f);
    }

    [Fact]
    public void TraumaSystem_CatharsisMemory_GeneratesPositiveMoodBonus()
    {
        var catharsis = TraumaAndCatharsisSystem.CreateCatharsisMemory(10000, StagedBreakTier.Extreme);

        Assert.Equal("Catharsis", catharsis.DefName);
        Assert.Equal(40.0f, catharsis.InitialMoodOffset);
        Assert.Equal(0.0f, catharsis.ElapsedSeconds);
    }
}
