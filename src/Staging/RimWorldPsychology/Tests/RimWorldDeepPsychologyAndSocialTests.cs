using System;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Staging.RimWorldPsychology.Anatomy;
using Chimera.Staging.RimWorldPsychology.Fantasy;
using Chimera.Staging.RimWorldPsychology.Psychology;
using Chimera.Staging.RimWorldPsychology.Social;
using Chimera.Staging.RimWorldPsychology.Storyteller;
using Xunit;
using RunicAugmentationKind = Chimera.Core.Micro.Anatomy.RunicAugmentationKind;
using FaithMemeKind = Chimera.Core.Micro.Fantasy.FaithMemeKind;
using PawnFaithProfile = Chimera.Core.Micro.Fantasy.PawnFaithProfile;

namespace Chimera.Tests.Micro;

public class RimWorldDeepPsychologyAndSocialTests
{
    // ==========================================
    // 1. ADVENTURE SOCIAL DIALOGUE ENGINE TESTS
    // ==========================================

    [Fact]
    public void AdventureSocialDialogue_HighOpinion_ReturnsWarmGreeting()
    {
        var ctx = new DialogueEvaluationContext(
            heroId: 100,
            npcId: 200,
            topic: DialogueTopicKind.Greeting,
            heroCharisma: 0.80f,
            npcOpinionOfHero: 45.0f,
            ideologicalCompatibility: 0.50f,
            romanceAttraction: 0.20f,
            currentTick: 1000);

        var profile = TraitPsychologyProfile.CreateDefault();
        var result = AdventureSocialDialogueEngine.EvaluateDialogue(ctx, profile);

        Assert.Equal(DialogueResponseTone.WarmlyWelcoming, result.ResponseTone);
        Assert.Equal(DialogueDirectiveToken.WarmAgreement, result.DirectiveToken);
        Assert.True(result.OpinionDeltaToHero > 0.0f);
        Assert.Equal(ThoughtMemoryDefId.Chitchat, result.TriggeredThoughtForNpc);
        Assert.False(result.IsViolentEscalation);
    }

    [Fact]
    public void AdventureSocialDialogue_HostileOpinion_RefusesAid()
    {
        var ctx = new DialogueEvaluationContext(
            heroId: 100,
            npcId: 200,
            topic: DialogueTopicKind.AskForAid,
            heroCharisma: 0.10f,
            npcOpinionOfHero: -30.0f,
            ideologicalCompatibility: 0.0f,
            romanceAttraction: 0.0f,
            currentTick: 1000);

        var profile = TraitPsychologyProfile.CreateDefault();
        var result = AdventureSocialDialogueEngine.EvaluateDialogue(ctx, profile);

        Assert.Equal(DialogueResponseTone.ColdDismissive, result.ResponseTone);
        Assert.Equal(DialogueDirectiveToken.AidRefused, result.DirectiveToken);
        Assert.True(result.OpinionDeltaToHero < 0.0f);
    }

    [Fact]
    public void AdventureSocialDialogue_SevereIdeologicalConflict_TriggersHeresyCondemnation()
    {
        var ctx = new DialogueEvaluationContext(
            heroId: 100,
            npcId: 200,
            topic: DialogueTopicKind.DiscussIdeology,
            heroCharisma: 0.50f,
            npcOpinionOfHero: -10.0f,
            ideologicalCompatibility: -0.80f, // Severe heresy
            romanceAttraction: 0.0f,
            currentTick: 1000);

        var profile = TraitPsychologyProfile.CreateDefault();
        var result = AdventureSocialDialogueEngine.EvaluateDialogue(ctx, profile);

        Assert.Equal(DialogueResponseTone.FanaticalZeal, result.ResponseTone);
        Assert.Equal(DialogueDirectiveToken.HeresyCondemned, result.DirectiveToken);
        Assert.True(result.OpinionDeltaToHero <= -15.0f);
        Assert.True(result.FightEscalationRisk > 0.0f);
    }

    [Fact]
    public void AdventureSocialDialogue_ProvokeInsult_BloodlustNpc_EscalatesToBrawl()
    {
        var ctx = new DialogueEvaluationContext(
            heroId: 100,
            npcId: 200,
            topic: DialogueTopicKind.ProvokeInsult,
            heroCharisma: 0.20f,
            npcOpinionOfHero: -20.0f,
            ideologicalCompatibility: 0.0f,
            romanceAttraction: 0.0f,
            currentTick: 1000);

        var profile = TraitPsychologyProfile.CreateDefault();
        profile.AddTrait(PawnTraitFlags.Bloodlust);

        var result = AdventureSocialDialogueEngine.EvaluateDialogue(ctx, profile);

        Assert.Equal(DialogueResponseTone.AggressiveHostile, result.ResponseTone);
        Assert.Equal(DialogueDirectiveToken.BrawlInitiated, result.DirectiveToken);
        Assert.True(result.IsViolentEscalation);
        Assert.True(result.FightEscalationRisk >= 0.70f);
    }

    // ==========================================
    // 2. TRAUMA AND CATHARSIS SYSTEM TESTS
    // ==========================================

    [Fact]
    public void ChronicTrauma_DecaysTowardsAsymptoticFloor()
    {
        var profile = TraitPsychologyProfile.CreateDefault();
        long startTick = 1000;
        long halfLife = 60000;

        var trauma = TraumaAndCatharsisSystem.CreateTrauma(
            ChronicTraumaKind.SevereMutilation,
            profile,
            startTick,
            halfLife);

        float penaltyAtStart = trauma.GetCurrentMoodPenalty(startTick);
        float penaltyAfterOneHalfLife = trauma.GetCurrentMoodPenalty(startTick + halfLife);
        float penaltyAfterManyTicks = trauma.GetCurrentMoodPenalty(startTick + halfLife * 20);

        Assert.Equal(trauma.InitialSeverity, penaltyAtStart);
        // Halfway between initial and asymptote
        float expectedHalfway = trauma.AsymptoticFloor + (trauma.InitialSeverity - trauma.AsymptoticFloor) * 0.5f;
        Assert.True(MathF.Abs(penaltyAfterOneHalfLife - expectedHalfway) < 0.1f);
        // Long term approaches asymptote
        Assert.True(MathF.Abs(penaltyAfterManyTicks - trauma.AsymptoticFloor) < 0.1f);
        Assert.True(penaltyAfterManyTicks >= trauma.AsymptoticFloor);
    }

    [Fact]
    public void ChronicTrauma_NeuroticPawn_SuffersHigherFloor()
    {
        var calmProfile = TraitPsychologyProfile.CreateDefault();
        calmProfile.Neuroticism = 0.1f;
        var neuroticProfile = TraitPsychologyProfile.CreateDefault();
        neuroticProfile.Neuroticism = 0.9f;

        var calmTrauma = TraumaAndCatharsisSystem.CreateTrauma(ChronicTraumaKind.LostBondedKin, calmProfile, 0);
        var neuroticTrauma = TraumaAndCatharsisSystem.CreateTrauma(ChronicTraumaKind.LostBondedKin, neuroticProfile, 0);

        Assert.True(neuroticTrauma.InitialSeverity > calmTrauma.InitialSeverity);
        Assert.True(neuroticTrauma.AsymptoticFloor > calmTrauma.AsymptoticFloor);
    }

    [Fact]
    public void Catharsis_DecaysLinearlyAndGrantsBreakResistance()
    {
        long start = 1000;
        long duration = 180000;
        var catharsis = TraumaAndCatharsisSystem.CreateCatharsis(MentalBreakTier.Extreme, start, duration);

        Assert.Equal(60.0f, catharsis.GetCurrentMoodBonus(start));
        Assert.True(catharsis.GetBreakHazardMultiplier(start) <= 0.11f); // 90% resistance

        // Halfway
        long midway = start + duration / 2;
        Assert.True(MathF.Abs(catharsis.GetCurrentMoodBonus(midway) - 30.0f) < 0.5f);
        Assert.True(catharsis.GetBreakHazardMultiplier(midway) < 0.60f);

        // Expired
        long expired = start + duration + 10;
        Assert.Equal(0.0f, catharsis.GetCurrentMoodBonus(expired));
        Assert.Equal(1.0f, catharsis.GetBreakHazardMultiplier(expired));
    }

    // ==========================================
    // 3. FANTASY PROSTHETIC CRAFTING & SURGERY TESTS
    // ==========================================

    [Fact]
    public void FantasyProsthetic_Recipes_HaveValidRequirements()
    {
        var ironwoodRecipe = FantasyProstheticCraftingAndSurgeryEngine.GetRecipe(RunicAugmentationKind.IronwoodPegLeg);
        Assert.Equal(CraftingWorkstationType.ArtisanWorkbench, ironwoodRecipe.RequiredStation);
        Assert.True(ironwoodRecipe.RequiredWoodOrStoneUnits > 0);

        var clockworkRecipe = FantasyProstheticCraftingAndSurgeryEngine.GetRecipe(RunicAugmentationKind.DwarvenClockworkArm);
        Assert.Equal(CraftingWorkstationType.DwarvenForge, clockworkRecipe.RequiredStation);
        Assert.True(clockworkRecipe.RequiredMetalBars > 0);
        Assert.True(clockworkRecipe.RequiredRunicShards > 0);

        var golemRecipe = FantasyProstheticCraftingAndSurgeryEngine.GetRecipe(RunicAugmentationKind.ArcaneGolemArm);
        Assert.Equal(CraftingWorkstationType.RunicAltar, golemRecipe.RequiredStation);
        Assert.True(golemRecipe.RequiredArcanaSkill >= 10.0f);
    }

    [Fact]
    public void FantasySurgery_HighSkillAndSanitation_YieldsSuccess()
    {
        var result = FantasyProstheticCraftingAndSurgeryEngine.EvaluateSurgicalInstallation(
            kind: RunicAugmentationKind.DwarvenClockworkLeg,
            doctorMedicalSkill: 18.0f,
            doctorManipulation: 1.0f,
            doctorSight: 1.0f,
            roomSanitation: 0.95f,
            ambientLux: 0.90f,
            isPatientSedated: true,
            rollZeroToOne: 0.15f); // Low roll = success

        Assert.True(result.IsSuccess);
        Assert.Equal(RunicAugmentationKind.DwarvenClockworkLeg, result.InstalledKind);
        Assert.False(result.PartCatastrophicallyDamaged);
        Assert.True(result.BleedRateInflictedMlPerTick < 5.0f);
        Assert.True(result.InfectionRisk < 0.05f);
    }

    [Fact]
    public void FantasySurgery_UnsedatedIncompetent_CausesSevereMishap()
    {
        var result = FantasyProstheticCraftingAndSurgeryEngine.EvaluateSurgicalInstallation(
            kind: RunicAugmentationKind.MythrilRunicSpine,
            doctorMedicalSkill: 3.0f,
            doctorManipulation: 0.5f,
            doctorSight: 0.5f,
            roomSanitation: 0.10f,
            ambientLux: 0.10f,
            isPatientSedated: false, // Thrashing
            rollZeroToOne: 0.95f);  // High roll = failure

        Assert.False(result.IsSuccess);
        Assert.True(result.BleedRateInflictedMlPerTick > 10.0f);
        Assert.True(result.InfectionRisk > 0.40f);
        Assert.True(result.TraumaticPainInflicted > 0.50f);
    }

    // ==========================================
    // 4. ALCHEMICAL PHARMACOKINETICS ENGINE TESTS
    // ==========================================

    [Fact]
    public void Pharmacokinetics_IngestionAndTwoCompartmentClearance()
    {
        var state = PawnAlchemicalState.CreateClean();
        long startTick = 100;

        // Ingest Dwarven Malt Ale
        AlchemicalPharmacokineticsEngine.IngestDose(ref state, FantasySubstanceKind.DwarvenAle, 1.0f, startTick);

        Assert.Equal(FantasySubstanceKind.DwarvenAle, state.Substance);
        Assert.True(state.BloodConcentration > 0.90f);
        Assert.Equal(0.0f, state.TissueConcentration);

        // Step simulation for 60 seconds
        for (int i = 0; i < 3600; i++) // 3600 ticks @ 60Hz = 60s
        {
            AlchemicalPharmacokineticsEngine.Step(ref state, 1.0f / 60.0f);
        }

        // Blood transfers to tissue
        Assert.True(state.TissueConcentration > 0.05f);
        Assert.True(state.BloodConcentration < 1.0f);

        // Evaluate active physiological effects
        AlchemicalPharmacokineticsEngine.EvaluateActiveEffects(
            state,
            out float painReduction,
            out float joyBoost,
            out float moveSpeed,
            out float workSpeed,
            out float withdrawalPenalty);

        Assert.True(painReduction < 1.0f); // Pain dampened
        Assert.True(joyBoost > 0.0f);       // Joy boosted
        Assert.Equal(0.0f, withdrawalPenalty);
    }

    // ==========================================
    // 5. IDEOLIGION STORYTELLER COUPLER TESTS
    // ==========================================

    [Fact]
    public void IdeoligionCensus_ComputesDominanceAndEntropy()
    {
        Span<PawnFaithProfile> profiles = stackalloc PawnFaithProfile[4];
        profiles[0] = new PawnFaithProfile { Meme = FaithMemeKind.EarthForge, Devotion = 0.80f };
        profiles[1] = new PawnFaithProfile { Meme = FaithMemeKind.EarthForge, Devotion = 0.90f };
        profiles[2] = new PawnFaithProfile { Meme = FaithMemeKind.SunlightPurity, Devotion = 0.70f };
        profiles[3] = new PawnFaithProfile { Meme = FaithMemeKind.BloodTribe, Devotion = 0.60f };

        var census = IdeoligionStorytellerCoupler.ComputeCensus(profiles);

        Assert.Equal(FaithMemeKind.EarthForge, census.DominantMeme);
        Assert.Equal(0.50f, census.DominantMemeFraction); // 2 out of 4
        Assert.True(census.AverageDevotion > 0.70f);
        Assert.True(census.HereticalEntropy > 0.40f); // Mixed beliefs

        var modifiers = IdeoligionStorytellerCoupler.EvaluateStorytellerModifiers(census);
        Assert.True(modifiers.SocialFightRiskMultiplier > 1.0f); // Higher friction from entropy
    }

    // ==========================================
    // 6. PHYSICAL SOCIAL BRAWL COMBAT RESOLVER TESTS
    // ==========================================

    [Fact]
    public void SocialBrawlCombat_HeavyHook_BruisesTissueAndAccumulatesPain()
    {
        // Setup anatomical body part (e.g. Jaw or Torso)
        var skin = new DfTissueLayer(DfMaterialType.Skin, 0.002f);
        var fat = new DfTissueLayer(DfMaterialType.Fat, 0.006f);
        var muscle = new DfTissueLayer(DfMaterialType.Muscle, 0.025f);
        var bone = new DfTissueLayer(DfMaterialType.Bone, 0.015f);
        var targetPart = new DfBodyPartAnatomy(partId: 1, parentPartId: 0, skin, fat, muscle, bone);

        var attempt = new BrawlStrikeAttempt(
            attackerId: 1,
            defenderId: 2,
            targetPartId: 1,
            strikeType: BrawlStrikeType.HeavyHook,
            attackerMassKg: 75.0f,
            attackerPhysicalProwess: 1.20f,
            hasBrawlerTrait: true,
            hasBloodlustTrait: false);

        var outcome = SocialBrawlCombatResolver.ResolveBrawlStrike(attempt, ref targetPart);

        Assert.Equal(BrawlStrikeType.HeavyHook, outcome.StrikeType);
        Assert.True(outcome.AppliedBluntEnergyJoules > 40.0f);
        Assert.True(outcome.AppliedShearStressKpa > 0.0f);
        Assert.True(outcome.BruiseDamageDealt > 0.0f);
        Assert.True(outcome.PainInflicted > 0.0f);
        Assert.True(targetPart.PainLevel > 0.0f);
        Assert.True(targetPart.Layer0.AccumulatedStrain > 0.0f); // Skin contusion
        Assert.True(targetPart.Layer1.AccumulatedStrain > 0.0f); // Fat contusion
    }
}
