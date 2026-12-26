using System;
using Chimera.Core.Simulation;
using Xunit;

namespace Chimera.Tests;

public class ObservatoryNeedsAndMortalityTests
{
    [Fact]
    public void StepSingleSimTick_ZeroHeapAllocation_WithSensesBedsAndNeuronHeatmap()
    {
        var engine = new ChimeraObservatoryEngine(initialBots: 4);
        Assert.True(engine.BedCount >= 4);

        // Warmup
        engine.StepTicks(10);

        long before = GC.GetAllocatedBytesForCurrentThread();
        engine.StepTicks(120);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }

    [Fact]
    public void NeuronHeatmap_TracksRecentFiringAgeInSeconds()
    {
        var engine = new ChimeraObservatoryEngine(initialBots: 2);
        engine.StepTicks(60);

        Span<float> act = stackalloc float[ChimeraObservatoryEngine.NeuronTrackCount];
        Span<float> ages = stackalloc float[ChimeraObservatoryEngine.NeuronTrackCount];
        engine.CopyBotNeuronHeatmap(0, act, ages);

        // Mood / Dopamine fire on active bots (< 10s age)
        bool anyActiveUnder10s = false;
        for (int i = 0; i < ages.Length; i++)
        {
            if (ages[i] < 10.0f) anyActiveUnder10s = true;
        }
        Assert.True(anyActiveUnder10s);
    }

    [Fact]
    public void BotHazardDeath_EmitsCounterfactual_And_ReplacementAvoidsFailedTraits()
    {
        var engine = new ChimeraObservatoryEngine(initialBots: 2);
        int daredevilSlot = engine.SpawnBot(engine.AnchorX + 4, engine.AnchorZ + 4, archetypeId: 2);
        Assert.True(engine.TryGetBotBrainSnapshot(daredevilSlot, out _, out var deadTraits));

        // Apply lethal heat + pressure hazard until death
        for (int s = 0; s < 12 && engine.TryGetBotVitalsSnapshot(daredevilSlot, out var v) && v.Alive; s++)
        {
            engine.ApplyBotHazardDamage(daredevilSlot, heat01: 0.95f, pressure01: 0.90f, "ThermalBlastHazard");
        }

        Assert.True(engine.TryGetBotVitalsSnapshot(daredevilSlot, out var postDeath));
        Assert.False(postDeath.Alive);
        Assert.Equal(1, engine.DeadBotCount);
        Assert.Equal(1, engine.GetCounterfactualFailures().Length);

        // Spawn replacement with same archetype: must NOT inherit high neuroticism / low pain sensitivity
        int replSlot = engine.SpawnReplacementBot(engine.AnchorX + 5, engine.AnchorZ + 5, archetypeId: 2);
        Assert.True(engine.TryGetBotBrainSnapshot(replSlot, out _, out var replTraits));
        Assert.True(replTraits.Neuroticism <= deadTraits.Neuroticism);
        Assert.True(replTraits.PainSensitivity >= deadTraits.PainSensitivity);
    }

    [Fact]
    public void PlaceBed_IncreasesBotPlayerOpinion()
    {
        var engine = new ChimeraObservatoryEngine(initialBots: 2);
        engine.TryGetBotVitalsSnapshot(0, out var before);
        Assert.True(engine.PlaceBed(engine.AnchorX + 2, engine.AnchorZ + 2));
        engine.TryGetBotVitalsSnapshot(0, out var after);

        Assert.True(after.PlayerOpinion > before.PlayerOpinion);
    }
}
