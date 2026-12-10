using System;
using System.Numerics;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>Elf speech comes from the real state of the elf and of its settlement, with fixed rules.</summary>
public sealed class ElvenSpeechTests
{
    private const ulong TestSeed = ElvenTestGrove.TestSeed;

    private static (VoxelWorld World, ElvenCanopySettlement Settlement, ElvenSettlementEngine Engine) Create(bool grownUp, Action<ContinuousParameterBank>? configure = null)
    {
        var bank = new ContinuousParameterBank();
        configure?.Invoke(bank);
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(TestSeed, grove, bank);
        if (grownUp)
        {
            Assert.True(settlement.GrowFoundation(world));
            ElvenTestGrove.SingEverything(settlement, world);
        }
        return (world, settlement, new ElvenSettlementEngine(settlement, bank));
    }

    [Fact]
    public void EveryTopic_HasOneLine()
    {
        Assert.Equal(Enum.GetValues<ElvenSpeechTopic>().Length, ElvenSpeech.TopicCount);
        foreach (ElvenSpeechTopic topic in Enum.GetValues<ElvenSpeechTopic>())
        {
            Assert.False(string.IsNullOrWhiteSpace(ElvenSpeech.GetLine(topic)));
        }
    }

    [Fact]
    public void ASinger_OfTheStair_TalksAboutTheStair_AndTheTopicFollowsTheState()
    {
        var (world, settlement, engine) = Create(grownUp: false);
        bool heardStair = false;
        for (ulong tick = 0; tick < 20000 && !heardStair; tick++)
        {
            engine.StepMicroTick(tick, world);
            for (int e = 0; e < engine.Population; e++)
            {
                ElvenSpeechTopic topic = ElvenSpeech.ChooseTopic(engine, e, tick, recentEventTicks: 600);
                Assert.Equal(topic, ElvenSpeech.ChooseTopic(engine, e, tick, recentEventTicks: 600));

                Vector3 needs = engine.GetElfNeeds(e);
                float lowest = MathF.Min(needs.X, MathF.Min(needs.Y, needs.Z));
                if (lowest < 0.5f)
                {
                    Assert.Contains(topic, new[] { ElvenSpeechTopic.Hungry, ElvenSpeechTopic.Tired, ElvenSpeechTopic.LongsForSong });
                }
                else if (engine.GetElfActivity(e) == ElvenActivity.SongShape && engine.GetElfTargetJob(e) == settlement.StairJob)
                {
                    Assert.Equal(ElvenSpeechTopic.SingsTheStair, topic);
                    heardStair = true;
                }
            }
        }

        Assert.True(heardStair, "An elf sang the stair within 20000 ticks.");
    }

    [Fact]
    public void ABirth_IsTheTopic_ForAWhile_ThenTheElvesTalkOfOtherThings()
    {
        var (world, _, engine) = Create(grownUp: true, b => b.SetSliderValue(SliderId.ElvenYearsPerHour, 20000.0f));
        ulong tick = 0;
        while (engine.Births == 0 && tick < 36000)
        {
            engine.StepMicroTick(tick++, world);
        }

        Assert.True(engine.Births > 0);
        Assert.Equal(ElvenLifeEvent.Birth, engine.LastLifeEvent);
        ulong window = 600;
        Assert.Equal(ElvenSpeechTopic.ChildBorn, ElvenSpeech.ChooseTopic(engine, 0, tick, window));
        Assert.NotEqual(ElvenSpeechTopic.ChildBorn, ElvenSpeech.ChooseTopic(engine, 0, engine.LastLifeEventTick + window + 1, window));
    }

    [Fact]
    public void FindNearestElf_ReturnsTheNearestElfInRange_OrNone()
    {
        var (world, _, engine) = Create(grownUp: true);
        engine.StepMicroTick(0, world);
        Vector3 at = engine.GetElfPosition(3);
        int nearest = ElvenSpeech.FindNearestElf(engine, at, 2.0f);
        Assert.True(nearest >= 0);
        Assert.True(Vector3.Distance(engine.GetElfPosition(nearest), at) <= Vector3.Distance(engine.GetElfPosition(3), at) + 1e-4f);
        Assert.Equal(-1, ElvenSpeech.FindNearestElf(engine, at + new Vector3(0.0f, 500.0f, 0.0f), 8.0f));
    }
}
