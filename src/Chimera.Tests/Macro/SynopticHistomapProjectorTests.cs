using System;
using Chimera.Core.Macro.History;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class SynopticHistomapProjectorTests
{
    [Fact]
    public void BuildStreamSamples_And_ExtractCandidates_AreDeterministicAndZeroAlloc()
    {
        var gen = new ProceduralHistoricalChronicleGenerator();
        var ledger = new HistoricalLedger(4096);
        var terrain = new ChronicleTerrainQuery((_, _) => 12, seaLevelY: 0);
        gen.GenerateWorldHistory(ledger, worldSeed: 3249654UL, ChronicleHistorySettings.Default, 40, 12, 40, terrain);

        Span<SynopticStreamSample> samples = stackalloc SynopticStreamSample[64];
        int sampleCount = SynopticHistomapProjector.BuildStreamSamples(gen, samples);
        Assert.True(sampleCount >= 1);

        SynopticStreamgraphSampler.SampleRibbonBands(
            samples[0].WorldTick,
            samples[..sampleCount],
            out float dw0, out float dw1,
            out float el0, out float el1,
            out float gb0, out float gb1,
            out float hm0, out float hm1);

        Assert.InRange(dw0, -0.51f, 0.51f);
        Assert.True(hm1 >= dw0);

        Span<HistoricalPersonCandidate> people1 = stackalloc HistoricalPersonCandidate[32];
        Span<HistoricalPersonCandidate> people2 = stackalloc HistoricalPersonCandidate[32];
        int pCount1 = SynopticHistomapProjector.ExtractPersonCandidates(gen, 3249654UL, people1);
        int pCount2 = SynopticHistomapProjector.ExtractPersonCandidates(gen, 3249654UL, people2);

        Assert.True(pCount1 > 0);
        Assert.Equal(pCount1, pCount2);
        Assert.Equal(people1[0].GenomeSeed, people2[0].GenomeSeed);

        var forecast = SynopticHistomapProjector.LookaheadQuery(gen, 1200UL);
        Assert.True(forecast.ForecastMicroTick > 1200UL);
        Assert.InRange(forecast.Confidence, 0.0f, 1.0f);
    }

    [Fact]
    public void ReconstructEraAtYear_IsDeterministic_AndTracksEraProgression()
    {
        var gen = new ProceduralHistoricalChronicleGenerator();
        var ledger = new HistoricalLedger(4096);
        var terrain = new ChronicleTerrainQuery((_, _) => 12, seaLevelY: 0);
        gen.GenerateWorldHistory(ledger, worldSeed: 3249654UL, ChronicleHistorySettings.Default, 40, 12, 40, terrain);

        var earlyA = SynopticHistomapProjector.ReconstructEraAtYear(gen, 3249654UL, 25);
        var earlyB = SynopticHistomapProjector.ReconstructEraAtYear(gen, 3249654UL, 25);
        var late = SynopticHistomapProjector.ReconstructEraAtYear(gen, 3249654UL, 1800);

        Assert.Equal(earlyA.EraSeed, earlyB.EraSeed);
        Assert.Equal(earlyA.EraMicroTick, earlyB.EraMicroTick);
        Assert.Equal(earlyA.ActiveCivilizations, earlyB.ActiveCivilizations);
        Assert.True(late.EraMicroTick > earlyA.EraMicroTick);
        Assert.True(late.ActiveCivilizations >= earlyA.ActiveCivilizations);
        Assert.False(string.IsNullOrWhiteSpace(late.EraAgeLabel.ToString()));
    }
}
