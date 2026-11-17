using System;
using Chimera.Core.Macro.History;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class SynopticHistomapTests
{
    [Fact]
    public void StreamSample_AlwaysConservesUnity()
    {
        var sample1 = new SynopticStreamSample(1000, 10f, 20f, 30f, 40f);
        float sum1 = sample1.DwarvenShare + sample1.ElvenShare + sample1.GoblinShare + sample1.HumanShare;
        Assert.Equal(1.0f, sum1, precision: 5);

        var sampleZero = new SynopticStreamSample(2000, 0f, 0f, 0f, 0f);
        float sumZero = sampleZero.DwarvenShare + sampleZero.ElvenShare + sampleZero.GoblinShare + sampleZero.HumanShare;
        Assert.Equal(1.0f, sumZero, precision: 5);
        Assert.Equal(0.25f, sampleZero.DwarvenShare);
    }

    [Fact]
    public void Sampler_RibbonBands_AreContiguousAndBounded()
    {
        var samples = new SynopticStreamSample[]
        {
            new(0,    40f, 30f, 10f, 20f),
            new(1000, 20f, 50f, 20f, 10f),
            new(2000, 10f, 10f, 60f, 20f)
        };

        for (long t = -100; t <= 2500; t += 50)
        {
            SynopticStreamgraphSampler.SampleRibbonBands(
                t, samples,
                out float dw0, out float dw1,
                out float el0, out float el1,
                out float gb0, out float gb1,
                out float hm0, out float hm1);

            // Invariants: Centered stream baseline = -0.5, ceiling = +0.5
            Assert.Equal(-0.50f, dw0, precision: 4);
            Assert.Equal(dw1, el0, precision: 4);
            Assert.Equal(el1, gb0, precision: 4);
            Assert.Equal(gb1, hm0, precision: 4);
            Assert.Equal(0.50f, hm1, precision: 4);

            // Each band has positive height
            Assert.True(dw1 > dw0);
            Assert.True(el1 > el0);
            Assert.True(gb1 > gb0);
            Assert.True(hm1 > hm0);
        }
    }

    [Fact]
    public void Sampler_FindEventRange_BinarySearchSlicesCorrectly()
    {
        var events = new HistoricalEvent[]
        {
            new(1, 100, HistoricalEventType.SiteFounded, 1, 0, 0, 0, 0, new FixedString64("Fortress Founded")),
            new(2, 250, HistoricalEventType.WarDeclared, 1, 2, 0, 0, 0, new FixedString64("War Declared")),
            new(3, 500, HistoricalEventType.FieldBattle, 1, 2, 10, 5, 20, new FixedString64("Battle of Granite Gate")),
            new(4, 750, HistoricalEventType.ArtifactCreated, 1, 0, 0, 0, 0, new FixedString64("Hammer of Bronze")),
            new(5, 900, HistoricalEventType.PeaceTreatySigned, 1, 2, 0, 0, 0, new FixedString64("Truce"))
        };

        // Query middle range [200, 800] -> events 2, 3, 4
        SynopticStreamgraphSampler.FindEventRange(events, 200, 800, out int start, out int count);
        Assert.Equal(1, start);
        Assert.Equal(3, count);
        Assert.Equal(2, events[start].EventId);
        Assert.Equal(4, events[start + count - 1].EventId);

        // Query single point
        SynopticStreamgraphSampler.FindEventRange(events, 500, 500, out start, out count);
        Assert.Equal(2, start);
        Assert.Equal(1, count);
        Assert.Equal(3, events[start].EventId);

        // Query out of range
        SynopticStreamgraphSampler.FindEventRange(events, 1000, 2000, out start, out count);
        Assert.Equal(0, count);
    }

    [Fact]
    public void Sampler_InnerLoop_AllocatesZeroBytesOnHeap()
    {
        var samples = new SynopticStreamSample[]
        {
            new(0,    40f, 30f, 10f, 20f),
            new(1000, 20f, 50f, 20f, 10f),
            new(2000, 10f, 10f, 60f, 20f)
        };

        // Warm up JIT
        for (int i = 0; i < 100; i++)
        {
            SynopticStreamgraphSampler.SampleRibbonBands(i * 10, samples, out _, out _, out _, out _, out _, out _, out _, out _);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 10_000; i++)
        {
            SynopticStreamgraphSampler.SampleRibbonBands(
                i % 2500, samples,
                out float dw0, out float dw1,
                out float el0, out float el1,
                out float gb0, out float gb1,
                out float hm0, out float hm1);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long deltaAlloc = afterAlloc - beforeAlloc;

        Assert.Equal(0L, deltaAlloc);
    }
}
