using System;
using Chimera.Core.Macro.History;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class ProceduralHistoricalChronicleTests
{
    [Fact]
    public void GenerateWorldHistory_PopulatesCivilizationsAndEvents()
    {
        using var ledger = new HistoricalLedger(capacity: 1024);
        var generator = new ProceduralHistoricalChronicleGenerator();

        generator.GenerateWorldHistory(ledger, worldSeed: 42UL, totalYears: 250);

        Assert.True(ledger.Count > 10, $"Expected historical events, got {ledger.Count}");
        Assert.Equal(5, generator.Civilizations.Length);
        Assert.True(generator.Artifacts.Length > 0, "Expected generated artifacts");
        Assert.Equal(1, generator.Spires.Length);

        ref readonly var spire = ref generator.Spires[0];
        Assert.Equal("The Obsidian Spire of Azgaroth", spire.TowerName.ToString());
        Assert.Equal("The Black Slab of Undeath", spire.DeathSlabName.ToString());
        Assert.True(spire.YearErected >= 180);
    }

    [Fact]
    public void GenerateWorldHistory_IsDeterministicAcrossSeeds()
    {
        using var ledger1 = new HistoricalLedger(capacity: 1024);
        using var ledger2 = new HistoricalLedger(capacity: 1024);

        var gen1 = new ProceduralHistoricalChronicleGenerator();
        var gen2 = new ProceduralHistoricalChronicleGenerator();

        gen1.GenerateWorldHistory(ledger1, worldSeed: 1337UL, totalYears: 200);
        gen2.GenerateWorldHistory(ledger2, worldSeed: 1337UL, totalYears: 200);

        Assert.Equal(ledger1.Count, ledger2.Count);
        Assert.Equal(gen1.Artifacts.Length, gen2.Artifacts.Length);

        for (int i = 0; i < gen1.Artifacts.Length; i++)
        {
            Assert.Equal(gen1.Artifacts[i].Name.ToString(), gen2.Artifacts[i].Name.ToString());
            Assert.Equal(gen1.Artifacts[i].CreatedYear, gen2.Artifacts[i].CreatedYear);
        }
    }

    [Theory]
    [InlineData(25, HistoricalEraKind.AgeOfMyth, "The Age of Myth")]
    [InlineData(500, HistoricalEraKind.AgeOfLegends, "The Age of Legends")]
    [InlineData(1100, HistoricalEraKind.AgeOfHeroes, "The Age of Heroes")]
    [InlineData(1700, HistoricalEraKind.AgeOfNecromancy, "The Age of Necromancy")]
    public void GetEra_EvaluatesCorrectEpoch(int year, HistoricalEraKind expectedKind, string expectedName)
    {
        Assert.Equal(expectedKind, ProceduralHistoricalChronicleGenerator.GetEraKind(year));
        Assert.Equal(expectedName, ProceduralHistoricalChronicleGenerator.GetEraName(year));
    }

    [Fact]
    public void ProceduralChronicle_ZeroHeapAllocationInSteadyStateQueryLoop()
    {
        using var ledger = new HistoricalLedger(capacity: 1024);
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.GenerateWorldHistory(ledger, worldSeed: 999UL, totalYears: 200);

        // Warm up JIT
        for (int i = 0; i < 32; i++)
        {
            var civs = generator.Civilizations;
            var artifacts = generator.Artifacts;
            var spires = generator.Spires;
            _ = ProceduralHistoricalChronicleGenerator.GetEraKind(100 + i);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            var civs = generator.Civilizations;
            var artifacts = generator.Artifacts;
            var spires = generator.Spires;
            var era = ProceduralHistoricalChronicleGenerator.GetEraKind(1100);
            if (civs.Length == 0 || artifacts.Length == 0 || spires.Length == 0 || era != HistoricalEraKind.AgeOfHeroes)
            {
                throw new InvalidOperationException();
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, allocAfter - allocBefore);
    }

    [Fact]
    public void NecromancerSpire_DarkSlabLocationAndMetadata_AccuratelyAnchored()
    {
        using var ledger = new HistoricalLedger(capacity: 1024);
        var generator = new ProceduralHistoricalChronicleGenerator();

        int customX = 120;
        int customY = 72;
        int customZ = -160;
        generator.GenerateWorldHistory(ledger, worldSeed: 777UL, totalYears: 250, necromancerTowerX: customX, necromancerTowerY: customY, necromancerTowerZ: customZ);

        Assert.Equal(1, generator.Spires.Length);
        ref readonly var spire = ref generator.Spires[0];

        Assert.Equal(customX, spire.LocationX);
        Assert.Equal(customY, spire.LocationY);
        Assert.Equal(customZ, spire.LocationZ);
        Assert.Equal("The Obsidian Spire of Azgaroth", spire.TowerName.ToString());
        Assert.Equal("Arch-Necromancer Malakor", spire.NecromancerName.ToString());
        Assert.Equal("The Black Slab of Undeath", spire.DeathSlabName.ToString());
        Assert.Equal(64, spire.UndeadMinions);
    }
}
