using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>Children of the elves: small bodies that grow to adult size at maturity, and no adult work.</summary>
public sealed class ElvenChildTests
{
    private const int TicksPerMinute = 3600;
    private const int SampleTicks = 30;

    private readonly ITestOutputHelper _output;

    public ElvenChildTests(ITestOutputHelper output) => _output = output;

    private static (VoxelWorld World, ElvenSettlementEngine Engine, ContinuousParameterBank Bank) CreateGrownSim()
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.ElvenYearsPerHour, 20000.0f); // maturity of 50 years = 9 s, many births in a few minutes
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, bank);
        Assert.True(settlement.GrowFoundation(world));
        ElvenTestGrove.SingEverything(settlement, world);
        return (world, new ElvenSettlementEngine(settlement, bank), bank);
    }

    [Fact]
    public void Founders_AreAdults()
    {
        (_, ElvenSettlementEngine engine, ContinuousParameterBank bank) = CreateGrownSim();
        float maturity = bank.GetSliderValue(SliderId.ElvenMaturityYears);
        for (int e = 0; e < engine.Population; e++)
        {
            Assert.False(engine.IsElfChild(e));
            Assert.True(engine.GetElfAgeYears(e) >= maturity - 0.01f);
            Assert.Equal(1.0f, engine.GetElfGrowthScale(e));
        }
    }

    [Fact]
    public void Child_IsSmall_GrowsToAdultSizeAtMaturity_AndDoesNoAdultWork()
    {
        (VoxelWorld world, ElvenSettlementEngine engine, ContinuousParameterBank bank) = CreateGrownSim();
        float maturity = bank.GetSliderValue(SliderId.ElvenMaturityYears);
        float newborn = bank.GetSliderValue(SliderId.ElvenNewbornStatureFraction);
        var render = new ElfRenderState[ElvenSettlementEngine.MaxElves];
        var samples = new List<(float Age, float Scale)>();
        int childSamples = 0;
        float smallest = 1.0f;
        int childTopics = 0;
        ulong tick = 0;
        for (int t = 0; t < 10 * TicksPerMinute; t++)
        {
            engine.StepMicroTick(tick++, world);
            if (t % SampleTicks != 0)
            {
                continue;
            }

            int n = engine.ProjectRenderStates(render);
            for (int e = 0; e < n; e++)
            {
                float age = engine.GetElfAgeYears(e);
                float scale = engine.GetElfGrowthScale(e);
                bool child = engine.IsElfChild(e);
                Assert.Equal(age < maturity, child);
                Assert.InRange(scale, newborn, 1.0f);
                Assert.Equal(child, render[e].IsChild);
                Assert.Equal(engine.GetElfPhenotype(e).StatureM * scale, render[e].StatureM, 4);
                if (!child)
                {
                    Assert.Equal(1.0f, scale);
                    continue;
                }

                childSamples++;
                smallest = MathF.Min(smallest, scale);
                samples.Add((age, scale));
                ElvenActivity activity = engine.GetElfActivity(e);
                Assert.True(activity is not (ElvenActivity.SongShape or ElvenActivity.Tend or ElvenActivity.Watch),
                    $"Child {e} (age {age:F1}) does adult work: {activity}.");

                ElvenSpeechTopic topic = ElvenSpeech.ChooseTopic(engine, e, tick, recentEventTicks: 0);
                Assert.False(topic is ElvenSpeechTopic.SingsTheStair or ElvenSpeechTopic.SingsATalan or ElvenSpeechTopic.SingsAChamber
                    or ElvenSpeechTopic.SingsABridge or ElvenSpeechTopic.SingsWithTheChoir or ElvenSpeechTopic.TendsTheTree
                    or ElvenSpeechTopic.KeepsWatch, $"Child {e} speaks of adult work: {topic}.");
                childTopics += topic is ElvenSpeechTopic.ChildPlays or ElvenSpeechTopic.ChildAsks ? 1 : 0;
            }
        }

        _output.WriteLine($"Births {engine.Births}, child samples {childSamples}, smallest scale {smallest:F2}, child topics {childTopics}.");
        Assert.True(engine.Births >= 1, "Children are born in the run.");
        Assert.True(smallest < 0.6f, "A young child is much smaller than an adult.");
        Assert.True(childTopics > 0, "Children speak their own lines.");

        // The growth curve rises with age (it never shrinks).
        samples.Sort((a, b) => a.Age.CompareTo(b.Age));
        for (int i = 1; i < samples.Count; i++)
        {
            Assert.True(samples[i].Scale >= samples[i - 1].Scale - 1e-5f, $"Scale falls from {samples[i - 1]} to {samples[i]}.");
        }
    }

    [Fact]
    public void ChildLines_Exist()
    {
        Assert.False(string.IsNullOrWhiteSpace(ElvenSpeech.GetLine(ElvenSpeechTopic.ChildPlays)));
        Assert.False(string.IsNullOrWhiteSpace(ElvenSpeech.GetLine(ElvenSpeechTopic.ChildAsks)));
        Assert.NotEqual(ElvenSpeech.GetLine(ElvenSpeechTopic.ChildPlays), ElvenSpeech.GetLine(ElvenSpeechTopic.ChildAsks));
    }
}
