using System;
using System.Numerics;
using Chimera.Core.Simulation;
using Xunit;

namespace Chimera.Tests;

public class BotMultiHorizonRingBufferTests
{
    [Fact]
    public void RecordTick_ZeroHeapAllocation_AcrossMultiHour60HzTicks()
    {
        var ring = new BotMultiHorizonRingBuffer();
        var warmSnap = new BotHorizonSnapshot
        {
            TickIndex = 1,
            Position = new Vector3(1, 10, 1),
            Discomfort = 0.2f,
            Flow = 0.5f,
            Safety = 0.8f,
            Novelty = 0.4f,
            Energy = 0.7f,
            Openness = 0.5f,
            MaterialUnderFeet = 1,
            ActiveGoalId = 1
        };
        ring.RecordTick(in warmSnap, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 2; t <= 3700; t++)
        {
            var snap = new BotHorizonSnapshot
            {
                TickIndex = t,
                Position = new Vector3(t * 0.05f, 10, 1),
                Discomfort = 0.25f,
                Flow = 0.6f,
                Safety = 0.8f,
                Novelty = 0.4f,
                Energy = 0.7f,
                Openness = 0.5f,
                MaterialUnderFeet = 1,
                ActiveGoalId = 1
            };
            ring.RecordTick(in snap, out _);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }

    [Fact]
    public void Horizons_Track_1s_1m_1h_Deltas_And_EmitReflectionTriggers()
    {
        var ring = new BotMultiHorizonRingBuffer();

        // Simulate 1h+ (216,060 ticks) using 60-tick / 3600-tick cadences
        for (ulong t = 0; t <= 216_000; t += 60)
        {
            float disc = t < 212_400 ? 0.10f : 0.75f; // degrade in final hour
            var snap = new BotHorizonSnapshot
            {
                TickIndex = t,
                Position = new Vector3(10, 10, 10), // stationary -> 1m stagnation
                Discomfort = disc,
                Flow = -0.8f,
                Safety = 0.2f,
                Novelty = -0.5f,
                Energy = 0.4f,
                Openness = -0.3f,
                MaterialUnderFeet = 2,
                ActiveGoalId = 1
            };
            ring.RecordTick(in snap, out var trigger);

            if (t == 216_000)
            {
                Assert.True(trigger.IsTriggered);
                Assert.NotEqual(0, trigger.ReasonFlags & BotReflectionTrigger.FlagStagnation1m);
                Assert.NotEqual(0, trigger.ReasonFlags & BotReflectionTrigger.FlagDegradation1h);
                Assert.True(trigger.DeltaDiscomfort1h > 0.50f);
            }
        }

        // Verify 1s ring accuracy across 60 consecutive 60Hz ticks
        for (ulong t = 216_001; t <= 216_060; t++)
        {
            var snap = new BotHorizonSnapshot
            {
                TickIndex = t,
                Position = new Vector3(10 + (t - 216_000) * 0.1f, 10, 10),
                Discomfort = 0.90f,
                ActiveGoalId = 1
            };
            ring.RecordTick(in snap, out _);
        }

        ring.GetHorizons(out var now, out var sec1Ago, out _, out var hour1Ago);
        Assert.Equal(216_060UL, now.TickIndex);
        Assert.Equal(216_001UL, sec1Ago.TickIndex);
        Assert.True(now.Position.X - sec1Ago.Position.X > 5.0f);
        Assert.True(now.Discomfort - hour1Ago.Discomfort > 0.50f);
    }

    [Fact]
    public void ObservatoryEngine_RecordsHorizons_WithZeroAllocation()
    {
        var engine = new ChimeraObservatoryEngine(initialBots: 2);
        engine.StepTicks(10);

        long before = GC.GetAllocatedBytesForCurrentThread();
        engine.StepTicks(120);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.True(engine.TryGetBotHorizons(0, out var now, out _, out _, out _, out _));
        Assert.Equal(130UL, now.TickIndex);
    }
}
