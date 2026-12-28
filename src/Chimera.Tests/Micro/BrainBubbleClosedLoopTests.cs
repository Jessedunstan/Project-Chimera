using System;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Simulation;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class BrainBubbleClosedLoopTests
{
    [Fact]
    public void Hunger_To_Want_To_Eat_Grants_Dopamine_And_Drops_Want()
    {
        var genome = DwarfGenome.CreateDefault(42UL);
        var profile = TraitPsychologyProfile.CreateDefault();
        profile.Agreeableness = 0.7f;
        profile.Neuroticism = 0.3f;
        var traits = BrainBubbleGenomeTraits.FromGenomeAndTraits(in genome, in profile);
        var state = BrainBubbleState.CreateDefault(in traits);
        Assert.Equal(MoodConstants.BaselineMood, state.Mood01, 5);
        Assert.Equal(0.32f, state.Mood01, 5);

        // 1. Exertion drives hunger and WantEat up
        var exertSensory = new SensoryMembraneInput { Exertion01 = 1.0f };
        for (int i = 0; i < 60; i++)
        {
            BrainBubbleClosedLoopEngine.StepTick(ref state, in traits, in exertSensory, 0.5f);
        }

        Assert.True(state.Hunger01 > 0.60f, $"Expected high hunger, got {state.Hunger01}");
        Assert.True(state.WantEat01 > 0.60f, $"Expected high WantEat, got {state.WantEat01}");

        // 2. Eating while hungry grants strong dopamine and drops WantEat
        float wantBeforeEat = state.WantEat01;
        float dopamineBeforeEat = state.DopamineLevel01;
        var eatSensory = new SensoryMembraneInput { CaloricIntake01 = 0.85f };
        BrainBubbleClosedLoopEngine.StepTick(ref state, in traits, in eatSensory, 0.1f);

        Assert.True(state.DopamineLevel01 > dopamineBeforeEat + 0.15f, "Eating when hungry must reward dopamine.");
        Assert.True(state.WantEat01 < wantBeforeEat - 0.50f, "Eating must drop WantEat.");

        // 3. Eating again when WantEat is already ~0 yields minimal dopamine (Satiation Gate)
        float lowWantReward = BrainBubbleClosedLoopEngine.ComputeSatiationGatedDopamine(
            state.WantEat01, 0.85f, traits.DopamineSensitivity);
        Assert.True(lowWantReward < 0.05f, $"Expected near-zero dopamine when want is low, got {lowWantReward}");
    }

    [Fact]
    public void Offspring_Genetics_Deterministically_Control_Empathy_And_Metabolism()
    {
        var p1 = DwarfGenome.CreateDefault(101UL);
        p1.MetabolicRate = 1.8f;
        p1.SocialMimicryDrive = 0.95f;
        p1.TeachingWillingness = 0.90f;

        var p2 = DwarfGenome.CreateDefault(202UL);
        p2.MetabolicRate = 0.7f;
        p2.SocialMimicryDrive = 0.20f;
        p2.TeachingWillingness = 0.25f;

        var childA = DwarfGenome.Recombine(in p1, in p2, 999UL);
        var childB = DwarfGenome.Recombine(in p1, in p2, 999UL);

        var profile = TraitPsychologyProfile.CreateDefault();
        profile.Agreeableness = 0.6f;
        profile.Neuroticism = 0.3f;
        var traitsA = BrainBubbleGenomeTraits.FromGenomeAndTraits(in childA, in profile);
        var traitsB = BrainBubbleGenomeTraits.FromGenomeAndTraits(in childB, in profile);

        Assert.Equal(traitsA.MetabolicRate, traitsB.MetabolicRate);
        Assert.Equal(traitsA.Empathy, traitsB.Empathy);
        Assert.Equal(traitsA.DopamineSensitivity, traitsB.DopamineSensitivity);
    }

    [Fact]
    public void StepTick_Allocates_Zero_Heap_Bytes_In_Steady_State()
    {
        var genome = DwarfGenome.CreateDefault(7UL);
        var profile = TraitPsychologyProfile.CreateDefault();
        var traits = BrainBubbleGenomeTraits.FromGenomeAndTraits(in genome, in profile);
        var state = BrainBubbleState.CreateDefault(in traits);
        var somatic = UnifiedSomaticState.CreateDefault(in traits);
        var sensory = new SensoryMembraneInput { Exertion01 = 0.4f, SightBeauty01 = 0.6f };

        // Warmup
        BrainBubbleClosedLoopEngine.StepTick(ref somatic, ref state, in traits, in sensory, 1f / 60f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            BrainBubbleClosedLoopEngine.StepTick(ref somatic, ref state, in traits, in sensory, 1f / 60f);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.Equal(state.Mood01, somatic.Mood01, 5);
    }
}
