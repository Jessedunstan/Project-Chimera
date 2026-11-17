using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;
using Xunit;

namespace Chimera.Tests.Micro;

public class InnerSenateAndActiveInferenceTests
{
    [Fact]
    public void Structs_MustBeUnmanagedAndExactStructSize()
    {
        Assert.Equal(12, Marshal.SizeOf<SenateDeliberationResult>());
        Assert.Equal(32, Marshal.SizeOf<TriadicInnerSenateState>());
        Assert.Equal(32, Marshal.SizeOf<ActiveInferenceCuriosityEngine>());
    }

    [Fact]
    public void SatiatedSenate_PioneerDominates_HighPayoffApproved()
    {
        // Dwarf with high ambition, fully satiated (MetabolicSatiety = 1.0)
        var senate = TriadicInnerSenateState.CreateDefault(ambition: 0.85f, paranoia: 0.40f, dogma: 0.50f);
        senate.MetabolicSatiety = 1.0f;

        Assert.Equal(0.0f, senate.CalculateMetabolicHungerSkew(), 2);
        Assert.True(senate.GetEffectivePioneerWeight() > senate.GetEffectiveGuardianWeight());

        // Dilemma: Breach deep ancient vault (High reward = 0.90, Moderate risk = 0.45)
        var result = senate.Deliberate(rewardPotential: 0.90f, perceivedRisk: 0.45f, tribalTraditionAlignment: 0.60f);

        Assert.Equal(1, result.IsApproved);
        Assert.True(result.ConsensusScore > 0.20f);
        Assert.Equal(TriadicVoiceType.Pioneer, result.DominantVoice);
        Assert.Equal(0.0f, result.NetSocialFrictionDelta, 2); // Satiated = zero irritability
    }

    [Fact]
    public void HangrySenate_GuardianAmplified_RejectsAndSpikesFriction()
    {
        // Same dwarf, but fasting / depleted (MetabolicSatiety = 0.15 < 0.35)
        var senate = TriadicInnerSenateState.CreateDefault(ambition: 0.85f, paranoia: 0.40f, dogma: 0.50f);
        senate.MetabolicSatiety = 0.15f;

        // Hunger skew is high (> 0.70)
        float hungerSkew = senate.CalculateMetabolicHungerSkew();
        Assert.True(hungerSkew > 0.70f, $"Expected hungerSkew > 0.70, actual: {hungerSkew}");

        // Guardian voice is amplified by +150%
        float effectiveGuardian = senate.GetEffectiveGuardianWeight();
        Assert.True(effectiveGuardian > 0.80f, $"Effective guardian: {effectiveGuardian}");

        // Same dilemma: Breach deep ancient vault
        var result = senate.Deliberate(rewardPotential: 0.90f, perceivedRisk: 0.45f, tribalTraditionAlignment: 0.60f);

        // Starving state flips consensus: rejected or heavily constrained!
        Assert.Equal(TriadicVoiceType.Guardian, result.DominantVoice);
        // Social friction spikes (Hangry effect: Danziger judicial rule)
        Assert.True(result.NetSocialFrictionDelta > 0.30f, $"Friction: {result.NetSocialFrictionDelta}");
    }

    [Fact]
    public void Arbiter_DogmaticTradition_PrevailsWhenTraditionIsExtreme()
    {
        // Traditional elder dwarf (High dogma = 0.95, balanced ambition and paranoia)
        var senate = TriadicInnerSenateState.CreateDefault(ambition: 0.30f, paranoia: 0.30f, dogma: 0.95f);
        senate.CognitiveStability = 1.0f;

        // Dilemma aligns with sacred ancient ancestral law (Tradition = 0.95)
        var result = senate.Deliberate(rewardPotential: 0.50f, perceivedRisk: 0.50f, tribalTraditionAlignment: 0.95f);

        Assert.Equal(TriadicVoiceType.Arbiter, result.DominantVoice);
        Assert.Equal(1, result.IsApproved);
        Assert.True(result.ConsensusScore > 0.30f);
    }

    [Fact]
    public void ActiveInference_UnobservedHeading_YieldsHighEpistemicGain()
    {
        var engine = ActiveInferenceCuriosityEngine.CreateDefault();

        // Initially no sectors observed
        Assert.Equal(0.0f, engine.ObservedSectorRatio, 2);

        Vector3 forward = new Vector3(1, 0, 0);
        Vector3 candidateNorth = new Vector3(0, 0, 1);

        // Information gain towards unobserved north is high
        float infoGainNorth = engine.CalculateDirectionalEpistemicGain(forward, candidateNorth);
        Assert.True(infoGainNorth > 0.50f, $"Info gain: {infoGainNorth}");

        // Directly observe all north elevation sectors (sectors 2, 10, 18, 26)
        // angle of (0, 0, 1) is atan2(1, 0) = pi/2 -> sector = (pi/2) / (2pi) * 8 = 2
        engine.ObserveSector(2, actualIsSolid: true);
        engine.ObserveSector(10, actualIsSolid: true);
        engine.ObserveSector(18, actualIsSolid: true);
        engine.ObserveSector(26, actualIsSolid: true);

        // Info gain towards north drops because uncertainty was resolved!
        float infoGainNorthAfter = engine.CalculateDirectionalEpistemicGain(forward, candidateNorth);
        Assert.True(infoGainNorthAfter < infoGainNorth);
    }

    [Fact]
    public void ActiveInference_SensorySurprise_SpikesWhenPredictionFails()
    {
        var engine = ActiveInferenceCuriosityEngine.CreateDefault();
        Assert.Equal(0.0f, engine.EpistemicSurpriseMetric, 2);

        // Agent predicts solid stone (default prior belief).
        // Turns a corner into sector 5 and discovers a massive open chasm (actualIsSolid = false)!
        engine.ObserveSector(5, actualIsSolid: false);

        // Variational free energy / surprise spikes!
        Assert.True(engine.EpistemicSurpriseMetric > 0.25f, $"Surprise: {engine.EpistemicSurpriseMetric}");
        Assert.Equal(1.0f, engine.CumulativeEpistemicGain, 2);

        // Step simulation: surprise slowly integrates and decays
        for (int i = 0; i < 60; i++)
        {
            engine.StepSimulation(1.0f / 60.0f);
        }

        Assert.True(engine.EpistemicSurpriseMetric < 0.35f);
    }

    [Fact]
    public void ActiveInference_Habituation_TriggersBoredomAndCuriositySurge()
    {
        var engine = ActiveInferenceCuriosityEngine.CreateDefault();

        // Observe 30 out of 32 surrounding sectors (93% mapped)
        for (int i = 0; i < 30; i++)
        {
            engine.ObserveSector(i, actualIsSolid: true);
        }

        Assert.True(engine.ObservedSectorRatio >= 0.85f);

        // Step simulation for 6 seconds of static confinement
        for (int i = 0; i < 360; i++)
        {
            engine.StepSimulation(1.0f / 60.0f);
        }

        // Habituation boredom has ramped up, surging exploratory drive
        Assert.True(engine.HabituationBoredomTimer > 4.0f);
        Assert.True(engine.CuriosityExplorationDrive > 0.80f);
    }
}
