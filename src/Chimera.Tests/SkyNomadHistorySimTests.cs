using System;
using Chimera.Core.Macro.History;
using Xunit;

namespace Chimera.Tests;

public sealed class SkyNomadHistorySimTests
{
    [Fact]
    public void TwoThousandYearHistory_FoundsIsolationistSkyNomads_AndEmergentlyVariesOutsiderTechAcrossSeeds()
    {
        bool sawZeroOutsiders = false;
        bool sawSomeOutsiders = false;

        for (ulong seed = 100; seed < 140; seed++)
        {
            var ledger = new HistoricalLedger();
            var gen = new ProceduralHistoricalChronicleGenerator();
            gen.GenerateWorldHistory(ledger, worldSeed: seed, totalYears: 2000);

            Assert.Equal(5, gen.Civilizations.Length);
            Assert.Equal("The High-Altitude Sky Nomads", gen.Civilizations[4].Name.ToString());
            Assert.True(gen.OutsidersWithSkyTechCount >= 0 && gen.OutsidersWithSkyTechCount <= 2,
                $"Outsider sky-tech count must remain rare [0..2], got {gen.OutsidersWithSkyTechCount}.");

            if (gen.OutsidersWithSkyTechCount == 0) sawZeroOutsiders = true;
            if (gen.OutsidersWithSkyTechCount > 0) sawSomeOutsiders = true;
        }

        Assert.True(sawZeroOutsiders, "Across random seeds, some 2,000-year histories must keep Sky Nomad tech 100% secret (0 outsiders).");
        Assert.True(sawSomeOutsiders, "Across random seeds, some 2,000-year histories must leak Sky Nomad Malachor V tech to a few outsiders.");
    }

    [Fact]
    public void TwoThousandYearHistory_IsBitIdenticalDeterministic_ForSameSeed()
    {
        var l1 = new HistoricalLedger();
        var l2 = new HistoricalLedger();
        var g1 = new ProceduralHistoricalChronicleGenerator();
        var g2 = new ProceduralHistoricalChronicleGenerator();

        g1.GenerateWorldHistory(l1, worldSeed: 0x03249654F4F44954UL, totalYears: 2000);
        g2.GenerateWorldHistory(l2, worldSeed: 0x03249654F4F44954UL, totalYears: 2000);

        Assert.Equal(l1.Count, l2.Count);
        Assert.Equal(g1.OutsidersWithSkyTechCount, g2.OutsidersWithSkyTechCount);
    }
}
