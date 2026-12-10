using System;
using System.Collections.Generic;
using System.Diagnostics;
using Chimera.Core.Macro.History;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>Long pre-play history: benchmark, budget, allocation, determinism, live dynamics, era coverage and the /history text.</summary>
public sealed class ChronicleHistoryScaleTests
{
    private const ulong TestSeed = 0x03249654F4F44954UL;
    private static readonly ulong[] OtherSeeds = { 1UL, 42UL, 777UL, 1337UL, 2024UL, 31337UL, 0xDEADBEEFUL, 123456789UL, 0x5EED5EEDUL, 9_000_000_001UL };

    /// <summary>World start budget for the history generation, ms. The test allows this budget under the heavy load of a shared build machine.</summary>
    private const double WorldStartBudgetMs = 25.0;

    private readonly ITestOutputHelper _output;

    public ChronicleHistoryScaleTests(ITestOutputHelper output) => _output = output;

    public static IEnumerable<object[]> AllSeeds()
    {
        yield return new object[] { TestSeed };
        foreach (ulong seed in OtherSeeds) yield return new object[] { seed };
    }

    private static ProceduralHistoricalChronicleGenerator Generate(ulong seed, int years, HistoricalLedger ledger)
    {
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.GenerateWorldHistory(ledger, seed, ChronicleHistorySettings.Default.WithSpan(years), 80, 64, -120);
        return generator;
    }

    [Fact]
    public void Benchmark_250And2000And4000Years_PrintsTimeAndAllocatedBytes()
    {
        foreach (int years in new[] { 250, 2000, 4000 })
        {
            using (var warm = new HistoricalLedger(capacity: 4096))
            {
                Generate(TestSeed, years, warm);
            }

            using var ledger = new HistoricalLedger(capacity: 4096);
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            var generator = Generate(TestSeed, years, ledger);
            watch.Stop();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            _output.WriteLine($"years={years} ms={watch.Elapsed.TotalMilliseconds:F3} allocatedBytes={allocated} ledgerEvents={ledger.Count} eras={generator.Eras.Length} rises={generator.RiseCount} falls={generator.FallCount} living={generator.LivingRealmCount}");
            Assert.True(ledger.Count > 0);
        }
    }

    [Fact]
    public void TwoThousandYears_FinishesInsideWorldStartBudget()
    {
        double best = double.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            using var ledger = new HistoricalLedger(capacity: 2048);
            var watch = Stopwatch.StartNew();
            Generate(TestSeed, 2000, ledger);
            watch.Stop();
            best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
        }
        _output.WriteLine($"2,000 years best of 3: {best:F3} ms (budget {WorldStartBudgetMs} ms)");
        Assert.True(best < WorldStartBudgetMs, $"2,000 years took {best:F3} ms; the world start budget is {WorldStartBudgetMs} ms.");
    }

    [Fact]
    public void StepYear_SteadyState_HasZeroHeapAllocation()
    {
        using var ledger = new HistoricalLedger(capacity: 65536);
        var generator = new ProceduralHistoricalChronicleGenerator();
        // The detail window covers all years, so the measured years also write detailed ledger text.
        var settings = ChronicleHistorySettings.Default.WithSpan(4000).WithDetailWindow(4000);
        generator.BeginHistory(ledger, TestSeed, settings, 80, 64, -120);
        for (int i = 0; i < 400; i++) Assert.True(generator.StepYear()); // warm-up past the one-time spire at year 180

        int fallsBefore = generator.FallCount;
        int risesBefore = generator.RiseCount;
        int eventsBefore = ledger.Count;
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 3000; i++) generator.StepYear();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        generator.FinishHistory();

        Assert.True(generator.FallCount > fallsBefore, "The measured years must include a fall.");
        Assert.True(generator.RiseCount > risesBefore, "The measured years must include a rise.");
        Assert.True(ledger.Count > eventsBefore, "The measured years must write ledger events.");
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void SameSeed_GivesSameHistoryHash_OtherSeedGivesOtherHash()
    {
        using var l1 = new HistoricalLedger(capacity: 4096);
        using var l2 = new HistoricalLedger(capacity: 4096);
        using var l3 = new HistoricalLedger(capacity: 4096);
        ulong h1 = HistoryHash(Generate(TestSeed, 2000, l1), l1);
        ulong h2 = HistoryHash(Generate(TestSeed, 2000, l2), l2);
        ulong h3 = HistoryHash(Generate(42UL, 2000, l3), l3);
        _output.WriteLine($"hash(test seed)=0x{h1:X16}");
        Assert.Equal(h1, h2);
        Assert.NotEqual(h1, h3);
    }

    [Theory]
    [MemberData(nameof(AllSeeds))]
    public void TwoThousandYears_HistoryStaysAlive_WithRisesAndFalls(ulong seed)
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = Generate(seed, 2000, ledger);

        int livingGround = 0;
        for (int i = 0; i < 4; i++) if (generator.Civilizations[i].IsActive == 1) livingGround++;
        _output.WriteLine($"seed=0x{seed:X} rises={generator.RiseCount} falls={generator.FallCount} livingGround={livingGround} eras={generator.Eras.Length} ledger={ledger.Count}");

        Assert.True(livingGround >= 1, "At year 2,000 at least one ground realm must stand.");
        Assert.True(generator.FallCount >= 2, $"Expected more than one fall, got {generator.FallCount}.");
        Assert.True(generator.RiseCount >= 2, $"Expected more than one successor rise, got {generator.RiseCount}.");
    }

    [Theory]
    [MemberData(nameof(AllSeeds))]
    public void EraSummaries_CoverWholeSpan_WithNoGapAndNoOverlap(ulong seed)
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = Generate(seed, 2000, ledger);
        ushort[] foundingYears = { 1, 1, 5, 12, 1 };

        for (int lineage = 1; lineage <= ProceduralHistoricalChronicleGenerator.LineageCount; lineage++)
        {
            var eras = new List<CivilizationEraSummary>();
            foreach (var era in generator.Eras) if (era.LineageId == lineage) eras.Add(era);
            eras.Sort((a, b) => a.StartYear.CompareTo(b.StartYear));

            Assert.NotEmpty(eras);
            Assert.Equal(foundingYears[lineage - 1], eras[0].StartYear);
            Assert.Equal(2000, eras[^1].EndYear);
            for (int k = 0; k < eras.Count; k++)
            {
                Assert.True(eras[k].StartYear <= eras[k].EndYear, $"Lineage {lineage} era {k} has start {eras[k].StartYear} after end {eras[k].EndYear}.");
                if (k > 0) Assert.Equal(eras[k - 1].EndYear + 1, (int)eras[k].StartYear);
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllSeeds))]
    public void ConsumerData_StaysValid_NamesCapitalsSpiresAndCenturies(ulong seed)
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = Generate(seed, 2000, ledger);

        Assert.Equal(5, generator.Civilizations.Length);
        Assert.Equal("The High-Altitude Sky Nomads", generator.Civilizations[4].Name.ToString());
        for (int i = 0; i < generator.Civilizations.Length; i++)
        {
            ref readonly var civ = ref generator.Civilizations[i];
            Assert.Equal(i + 1, civ.CivilizationId); // the diplomacy radar reads id 4 as the goblin lineage
            Assert.False(civ.Name.IsEmpty);
            Assert.False(civ.RulerName.IsEmpty);
            Assert.InRange(civ.CapitalX, -500, 500); // spawn and landmark bound of the project rules
            Assert.InRange(civ.CapitalZ, -500, 500);
        }
        Assert.Equal(1, generator.Spires.Length);
        Assert.True(ledger.Count < ledger.Capacity, "The detail window must fit the 2,048-event ledger of MainWorld.");

        Assert.Equal(20, generator.CenturiesPerLineage);
        var centuries = generator.CenturyPopulations;
        Assert.Equal(5 * 20, centuries.Length);
        for (int lineage = 0; lineage < 5; lineage++)
        {
            for (int c = 0; c < 20; c++)
            {
                var sample = centuries[(lineage * 20) + c];
                Assert.Equal(lineage + 1, sample.LineageId);
                Assert.Equal(c + 1, sample.Century);
                Assert.True(sample.PeakPopulation >= sample.EndPopulation);
            }
        }
    }

    [Fact]
    public void SuccessorCapitals_UseTheSurfaceElevationSampler()
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.GenerateWorldHistory(ledger, TestSeed, ChronicleHistorySettings.Default, 80, 64, -120, (x, z) => 1000 + x - z);

        int checkedSuccessors = 0;
        for (int i = 0; i < 4; i++)
        {
            ref readonly var civ = ref generator.Civilizations[i];
            if (civ.FoundedYear <= 12) continue; // a founding realm keeps its first capital
            Assert.Equal(1000 + civ.CapitalX - civ.CapitalZ, civ.CapitalY);
            checkedSuccessors++;
        }
        Assert.True(checkedSuccessors > 0, "The TEST SEED must have a successor realm at the last year.");
    }

    [Fact]
    public void HistoryText_WorldChronicle_HasSummaryAndFiveToEightEraLinesOldestFirst()
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = Generate(TestSeed, 2000, ledger);

        var lines = ChronicleHistoryText.BuildWorldChronicle(generator);
        foreach (string line in lines) _output.WriteLine(line);

        Assert.StartsWith("Chronicle of 2000 years:", lines[0]);
        Assert.Contains($"{generator.FallCount} fell", lines[0]);
        Assert.InRange(lines.Count - 1, 5, 8);
        int lastStart = 0;
        for (int i = 1; i < lines.Count; i++)
        {
            Assert.StartsWith("Years ", lines[i]);
            int start = int.Parse(lines[i].Substring(6, lines[i].IndexOf('-') - 6));
            Assert.True(start >= lastStart, "Era lines must go from the oldest to the newest.");
            lastStart = start;
        }
        Assert.Contains("The Iron Bastion of Granite", lines[1]);
        Assert.Contains(lines, l => l.Contains("fell to "));
    }

    [Fact]
    public void HistoryText_CivilizationQuery_ListsErasOfThatLineage_AndUnknownNameGivesHelp()
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = Generate(TestSeed, 2000, ledger);

        var lines = ChronicleHistoryText.BuildCivilizationChronicle(generator, "iron bastion");
        foreach (string line in lines) _output.WriteLine(line);
        Assert.Contains("The Iron Bastion of Granite", lines[0]);
        Assert.Contains("dwarves", lines[0]);
        Assert.StartsWith("> Years 1-", lines[1]);
        Assert.True(lines.Count >= 3, "A 2,000-year dwarf line must have more than one era.");

        var none = ChronicleHistoryText.BuildCivilizationChronicle(generator, "Nowhere Realm");
        Assert.Single(none);
        Assert.Contains("No realm named 'Nowhere Realm'", none[0]);
    }

    private static ulong HistoryHash(ProceduralHistoricalChronicleGenerator g, HistoricalLedger ledger)
    {
        ulong h = 14695981039346656037UL; // FNV-1a 64-bit offset basis
        void Mix(long v)
        {
            h ^= (ulong)v;
            h *= 1099511628211UL; // FNV-1a 64-bit prime
        }
        void MixText(FixedString64 text)
        {
            foreach (byte b in text.AsSpan()) Mix(b);
        }

        foreach (var e in g.Eras)
        {
            Mix(e.LineageId); Mix(e.PolityId); Mix((long)e.Kind); Mix((long)e.FallCause); Mix(e.StartYear); Mix(e.EndYear);
            Mix(e.RulerCount); Mix(e.WarCount); Mix(e.PeakPopulation); MixText(e.Name); Mix(e.CapitalX); Mix(e.CapitalY); Mix(e.CapitalZ);
        }
        foreach (var c in g.Civilizations)
        {
            Mix(c.CivilizationId); Mix(c.FoundedYear); Mix(c.IsActive); MixText(c.Name); MixText(c.RulerName); Mix(c.CapitalX); Mix(c.CapitalY); Mix(c.CapitalZ);
        }
        foreach (var s in g.CenturyPopulations)
        {
            Mix(s.PeakPopulation); Mix(s.EndPopulation); Mix(s.LivingPolityId);
        }
        foreach (var ev in ledger.AsSpan())
        {
            Mix((long)ev.EventType); Mix(ev.WorldTick); Mix(ev.PrimaryEntityId); Mix(ev.SecondaryEntityId); MixText(ev.Summary);
        }
        return h;
    }
}
