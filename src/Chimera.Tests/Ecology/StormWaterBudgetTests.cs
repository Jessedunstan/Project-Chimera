using System;
using System.Collections.Generic;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.MathEngine;
using Xunit;

namespace Chimera.Tests.Ecology;

/// <summary>The storm mode of the hazard cycle: the weather starts and ends a hazard, not a clock.</summary>
public sealed class StormWaterBudgetTests
{
    private static readonly StormWaterSettings Settings = StormWaterSettings.FromBank(new ContinuousParameterBank());

    private static List<(ulong Tick, RainHazardPhase Phase)> RunPhases(float cloud, ulong ticks, out EnvironmentalHazardCycle cycle)
    {
        cycle = new EnvironmentalHazardCycle(400);
        var changes = new List<(ulong, RainHazardPhase)>();
        RainHazardPhase last = cycle.CurrentPhase;
        for (ulong t = 1; t <= ticks; t++)
        {
            cycle.StepStormTick(t, cloud, in Settings);
            if (cycle.CurrentPhase != last)
            {
                changes.Add((t, cycle.CurrentPhase));
                last = cycle.CurrentPhase;
            }
        }
        return changes;
    }

    [Fact]
    public void CloudyWeather_RunsAFullCycle_ClearPrecycleDownpourClear_WithoutACommand()
    {
        var changes = RunPhases(cloud: 0.9f, ticks: 3000, out var cycle);

        Assert.True(changes.Count >= 4, $"Only {changes.Count} phase changes.");
        Assert.Equal(RainHazardPhase.PrecycleTremor, changes[0].Phase);
        Assert.Equal(RainHazardPhase.WaterAccumulation, changes[1].Phase);
        Assert.Equal(RainHazardPhase.LethalDownpour, changes[2].Phase);
        Assert.Equal(RainHazardPhase.Clear, changes[3].Phase); // the natural end: the storm water is spent
        Assert.True(cycle.TotalCompletedCycles >= 1);

        // The precycle starts when the budget reaches the start budget: 300 / (1.0 * 0.9) = 334 ticks
        Assert.InRange((long)changes[0].Tick, 330L, 340L);
    }

    [Fact]
    public void ClearWeather_NeverStartsAHazard()
    {
        var changes = RunPhases(cloud: 0.2f, ticks: 5000, out var cycle);
        Assert.Empty(changes);
        Assert.Equal(0.0f, cycle.StormWaterBudget);
    }

    [Fact]
    public void StormTick_IsDeterministic()
    {
        var a = RunPhases(cloud: 0.75f, ticks: 4000, out _);
        var b = RunPhases(cloud: 0.75f, ticks: 4000, out _);
        Assert.Equal(a, b);
    }

    [Fact]
    public void StormTick_DoesNotAllocate()
    {
        var cycle = new EnvironmentalHazardCycle(400);
        var settings = Settings;
        cycle.StepStormTick(1, 0.9f, in settings);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 2; t < 3000; t++) cycle.StepStormTick(t, 0.9f, in settings);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ForcedStorm_UnderAClearSky_HasADownpourOfAtLeastStartBudgetOverDrainSeconds()
    {
        var cycle = new EnvironmentalHazardCycle(400);
        ulong t = 0;
        while (cycle.CurrentPhase != RainHazardPhase.LethalDownpour && t < 10)
        {
            cycle.ForceNextPhase(++t, in Settings); // the /hazard next command, three times
        }
        Assert.Equal(RainHazardPhase.LethalDownpour, cycle.CurrentPhase);

        int downpourSeconds = 0;
        while (cycle.CurrentPhase == RainHazardPhase.LethalDownpour && downpourSeconds < 100000)
        {
            cycle.StepStormTick(++t, cloudWater01: 0.0f, in Settings); // clear sky: no new storm water
            if (cycle.CurrentPhase == RainHazardPhase.LethalDownpour) downpourSeconds++;
        }
        Assert.True(downpourSeconds >= (int)(Settings.StartBudget / Settings.DrainPerSecond) - 1,
            $"The forced downpour lasted {downpourSeconds} s; it must last at least {Settings.StartBudget / Settings.DrainPerSecond:F0} s.");
    }
}
