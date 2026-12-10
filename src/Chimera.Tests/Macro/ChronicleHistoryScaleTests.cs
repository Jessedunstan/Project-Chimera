using System;
using System.Collections.Generic;
using System.Diagnostics;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.History;
using Chimera.Core.MathEngine;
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
        var generator = new ProceduralHistoricalChronicleGenerator(); // the game makes one generator; its buffers are reused
        for (int run = 0; run < 3; run++)
        {
            using var ledger = new HistoricalLedger(capacity: 2048);
            var watch = Stopwatch.StartNew();
            generator.GenerateWorldHistory(ledger, TestSeed, ChronicleHistorySettings.Default, 80, 64, -120);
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
    public void AllCapitals_UseTheSurfaceElevationSampler()
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.GenerateWorldHistory(ledger, TestSeed, ChronicleHistorySettings.Default, 80, 64, -120, new ChronicleTerrainQuery((x, z) => 1000 + x - z, seaLevelY: 0));

        for (int i = 0; i < 4; i++)
        {
            ref readonly var civ = ref generator.Civilizations[i];
            Assert.Equal(1000 + civ.CapitalX - civ.CapitalZ, civ.CapitalY);
        }
        foreach (var era in generator.Eras)
        {
            if (era.LineageId != 5) Assert.Equal(1000 + era.CapitalX - era.CapitalZ, era.CapitalY); // the Sky Nomads live in the sky
        }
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

    private static ChronicleHistorySettings SettingsWith(params (SliderId Id, float Value)[] changes)
    {
        var bank = new ContinuousParameterBank();
        foreach (var (id, value) in changes) bank.SetSliderValue(id, value);
        return ChronicleHistorySettings.FromBank(bank);
    }

    [Fact]
    public void RadarBeacons_FallenRealmIsRuinMarker_NotLivingCapital()
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = Generate(TestSeed, 2000, ledger);
        var beacons = new DiplomacyRadarBeacon[DiplomacyRadarProjector.MaxProjectedBlips];
        int count = DiplomacyRadarProjector.BuildHistoryBeacons(generator.Civilizations, generator.Spires, generator.RuinSites, ledger, 16, beacons);

        int inactive = 0;
        for (int i = 0; i < generator.Civilizations.Length; i++)
        {
            ref readonly var civ = ref generator.Civilizations[i];
            var expected = civ.IsActive != 0 ? RadarBeaconKind.CivilizationCapital : RadarBeaconKind.RuinSite;
            Assert.Equal(expected, beacons[i].Kind);
            Assert.Equal(civ.CapitalX, beacons[i].WorldX);
            if (civ.IsActive == 0) inactive++;
        }
        Assert.True(inactive > 0, "The TEST SEED must have a lineage in ruins at year 2,000 for this check.");

        int ruinBeacons = 0, capitalBeacons = 0;
        for (int i = 0; i < count; i++)
        {
            if (beacons[i].Kind == RadarBeaconKind.RuinSite) ruinBeacons++;
            if (beacons[i].Kind == RadarBeaconKind.CivilizationCapital) capitalBeacons++;
        }
        Assert.Equal(generator.LivingRealmCount, capitalBeacons);
        Assert.True(ruinBeacons > inactive, "Older ruin sites must also show on the radar.");
        Assert.Equal(generator.FallCount, generator.RuinSites.Length);
    }

    [Theory]
    [InlineData(4000, 4000, 28.0f)]
    [InlineData(2000, 2000, 1.0f)]
    public void Ledger_AtSliderExtremes_KeepsReserveAndNewestYears(int span, int window, float meanReignYears)
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var settings = SettingsWith((SliderId.HistorySpanYears, span), (SliderId.HistoryDetailWindowYears, window), (SliderId.HistoryMeanReignYears, meanReignYears));
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.GenerateWorldHistory(ledger, TestSeed, settings, 80, 64, -120);
        _output.WriteLine($"span={span} window={window} reign={meanReignYears}: ledger {ledger.Count}/{ledger.Capacity}, dropped {generator.DetailEventsDropped}, oldest detail year {generator.OldestDetailYear}");

        Assert.True(generator.DetailEventsDropped > 0, "These sliders must overflow the ledger for this check.");
        Assert.True(ledger.Count <= ledger.Capacity - ProceduralHistoricalChronicleGenerator.LedgerReserveEvents);
        int newestYear = 0;
        foreach (var ev in ledger.AsSpan()) newestYear = Math.Max(newestYear, (int)((ulong)ev.WorldTick / ProceduralHistoricalChronicleGenerator.MicroTicksPerYear));
        Assert.True(newestYear >= span - 5, $"The newest years must stay in the ledger; newest is {newestYear}.");
        Assert.True(generator.OldestDetailYear > span - window, "The dropped detail must be the oldest years.");

        int before = ledger.Count;
        for (int i = 0; i < 100; i++) ledger.RecordEvent(HistoricalEventType.WarDeclared, 1, 1, 2, 0, 0, 0, "runtime event");
        Assert.Equal(before + 100, ledger.Count);
    }

    [Fact]
    public void PopulationSeam_RuinsCarrySurvivors_AndSuccessorFoundsFromThem()
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = Generate(TestSeed, 2000, ledger);
        var settings = ChronicleHistorySettings.Default;
        float survivorCeiling = settings.CollapsePopulationFraction * settings.CarryingCapacity * settings.SurvivorFraction;
        int checkedRuins = 0, checkedCenturies = 0;

        for (int lineage = 1; lineage <= 4; lineage++)
        {
            var eras = new List<CivilizationEraSummary>();
            foreach (var era in generator.Eras) if (era.LineageId == lineage) eras.Add(era);
            eras.Sort((a, b) => a.StartYear.CompareTo(b.StartYear));
            for (int k = 0; k < eras.Count; k++)
            {
                var ruins = eras[k];
                if (ruins.Kind != ChronicleEraKind.Ruins) continue;
                checkedRuins++;
                // Survivors: a fraction of the people at the fall, so at most the slider fraction of the collapse floor; never 0.
                Assert.InRange(ruins.FoundingPopulation, 1, (int)survivorCeiling + 1);
                Assert.True(ruins.PeakPopulation >= ruins.FoundingPopulation);
                if (k + 1 < eras.Count) Assert.Equal(ruins.PeakPopulation, eras[k + 1].FoundingPopulation); // the successor founds from the people of the ruins

                // A century that ends inside the ruins era carries the people in the ruins, not 0 and not the old peak.
                for (int c = 1; c <= generator.CenturiesPerLineage; c++)
                {
                    int centuryEnd = c * 100;
                    if (centuryEnd < ruins.StartYear || centuryEnd > ruins.EndYear) continue;
                    var sample = generator.CenturyPopulations[((lineage - 1) * generator.CenturiesPerLineage) + c - 1];
                    Assert.Equal(0, sample.LivingPolityId);
                    Assert.InRange(sample.EndPopulation, ruins.FoundingPopulation, ruins.PeakPopulation);
                    checkedCenturies++;
                }

                // The century of the fall shows the bottleneck as its minimum.
                int fallCentury = ((ruins.StartYear - 2) / 100) + 1;
                var fallSample = generator.CenturyPopulations[((lineage - 1) * generator.CenturiesPerLineage) + fallCentury - 1];
                Assert.InRange(fallSample.MinPopulation, 1, ruins.FoundingPopulation);
            }
        }
        Assert.True(checkedRuins > 0 && checkedCenturies > 0, $"Checked {checkedRuins} ruins eras and {checkedCenturies} ruins centuries.");
    }

    [Fact]
    public void WarChanceSlider_Zero_GivesNoBattles()
    {
        using var ledger = new HistoricalLedger(capacity: 4096);
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.GenerateWorldHistory(ledger, TestSeed, SettingsWith((SliderId.HistoryWarChance, 0.0f)).WithDetailWindow(2000), 80, 64, -120);
        foreach (var era in generator.Eras) Assert.Equal(0, era.WarCount);
        foreach (var ev in ledger.AsSpan()) Assert.NotEqual(HistoricalEventType.FieldBattle, ev.EventType);
    }

    [Fact]
    public void FoundingCapitals_OnLand_SpacedApart_InBounds_ElvesNearestTheGrove()
    {
        // Land only east of x = -50 (sea level 56); the grove is at (300, -300).
        int Surface(int x, int z) => x > -50 ? 60 + ((x + 500) / 20) + (Math.Abs(z) % 7) : 40;
        var terrain = new ChronicleTerrainQuery(Surface, seaLevelY: 56, hasElvenGrove: true, elvenGroveX: 300, elvenGroveZ: -300);
        float spacing = ChronicleHistorySettings.Default.CapitalMinSpacing;

        foreach (var (seed, _) in new[] { (TestSeed, 0), (42UL, 0), (777UL, 0) })
        {
            using var ledger = new HistoricalLedger(capacity: 2048);
            var generator = new ProceduralHistoricalChronicleGenerator();
            generator.BeginHistory(ledger, seed, ChronicleHistorySettings.Default, 80, 64, -120, terrain); // year 1 only: the founding capitals
            var civs = generator.Civilizations.ToArray();
            for (int i = 0; i < 4; i++)
            {
                Assert.True(civs[i].CapitalX > -50, $"Capital {i} of seed {seed} is in the sea.");
                Assert.Equal(Surface(civs[i].CapitalX, civs[i].CapitalZ), civs[i].CapitalY);
                Assert.InRange(civs[i].CapitalX, -500, 500);
                Assert.InRange(civs[i].CapitalZ, -500, 500);
                for (int j = 0; j < i; j++)
                {
                    float dx = civs[i].CapitalX - civs[j].CapitalX, dz = civs[i].CapitalZ - civs[j].CapitalZ;
                    Assert.True(MathF.Sqrt((dx * dx) + (dz * dz)) >= spacing, $"Capitals {j} and {i} are closer than {spacing} m.");
                }
            }
            float GroveDist(int i) => MathF.Sqrt(MathF.Pow(civs[i].CapitalX - 300, 2) + MathF.Pow(civs[i].CapitalZ + 300, 2));
            Assert.True(GroveDist(1) <= GroveDist(0) && GroveDist(1) <= GroveDist(2) && GroveDist(1) <= GroveDist(3), "The elves must be the realm nearest the grove.");
        }
    }

    [Fact]
    public void SuccessorCapitals_AreNeverInTheSea()
    {
        // A checkerboard of land and sea: half of all drift points are sea.
        var terrain = new ChronicleTerrainQuery((x, z) => ((x + z) & 1) == 0 ? 70 : 30, seaLevelY: 56);
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.GenerateWorldHistory(ledger, TestSeed, ChronicleHistorySettings.Default, 80, 64, -120, terrain);
        Assert.True(generator.RiseCount > 10);
        foreach (var era in generator.Eras)
        {
            if (era.LineageId != 5) Assert.Equal(70, era.CapitalY);
        }
    }

    [Fact]
    public void HistoryText_NearestRuins_ThreeNearestWithCompassAndDistance()
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = Generate(TestSeed, 2000, ledger);
        var lines = ChronicleHistoryText.BuildNearestRuins(generator, 0.0f, 0.0f);
        foreach (string line in lines) _output.WriteLine(line);
        Assert.Equal(4, lines.Count);
        int last = -1;
        for (int i = 1; i < 4; i++)
        {
            int meters = int.Parse(lines[i].Substring(0, lines[i].IndexOf(' ')));
            Assert.True(meters >= last, "Ruins must be listed nearest first.");
            last = meters;
            Assert.Contains("the ruins of ", lines[i]);
            Assert.Contains(" fell to ", lines[i]);
        }

        var marked = ChronicleHistoryText.BuildNearestRuins(generator, 0.0f, 0.0f, isStanding: id => id % 2 == 0);
        for (int i = 1; i < 4; i++) Assert.True(marked[i].EndsWith(" A ruin stands there.") || marked[i].EndsWith(" Nothing remains."));

        Assert.Equal("north", ChronicleHistoryText.CompassWord(0, -10));
        Assert.Equal("east", ChronicleHistoryText.CompassWord(10, 0));
        Assert.Equal("south", ChronicleHistoryText.CompassWord(0, 10));
        Assert.Equal("west", ChronicleHistoryText.CompassWord(-10, 0));
        Assert.Equal("northeast", ChronicleHistoryText.CompassWord(10, -10));
        Assert.Equal("southwest", ChronicleHistoryText.CompassWord(-10, 10));
    }

    [Fact]
    public void CapitalFallback_PrefersLand_AndIsCounted()
    {
        // Land only east of x = 0, and capitals 400 m apart: not all 4 fit, but every capital must stay on land.
        var island = new ChronicleTerrainQuery((x, z) => x > 0 ? 70 : 30, seaLevelY: 56);
        using var ledger = new HistoricalLedger(capacity: 2048);
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.BeginHistory(ledger, TestSeed, SettingsWith((SliderId.HistoryCapitalMinSpacing, 400.0f)), 80, 64, -120, island);
        Assert.True(generator.CapitalPlacementFallbacks >= 1, $"fallbacks {generator.CapitalPlacementFallbacks}");
        for (int i = 0; i < 4; i++) Assert.Equal(70, generator.Civilizations[i].CapitalY);

        var sea = new ChronicleTerrainQuery((x, z) => 30, seaLevelY: 56);
        generator.BeginHistory(ledger, TestSeed, ChronicleHistorySettings.Default, 80, 64, -120, sea);
        Assert.Equal(4, generator.CapitalPlacementFallbacks);
    }

    [Fact]
    public void RadarBeacons_ShowTheNewestBattles()
    {
        using var ledger = new HistoricalLedger(capacity: 4096);
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.GenerateWorldHistory(ledger, TestSeed, ChronicleHistorySettings.Default.WithDetailWindow(2000), 80, 64, -120);
        var beacons = new DiplomacyRadarBeacon[DiplomacyRadarProjector.MaxProjectedBlips];
        int count = DiplomacyRadarProjector.BuildHistoryBeacons(generator.Civilizations, generator.Spires, default, ledger, 16, beacons);
        long newestBattle = 0;
        foreach (var ev in ledger.AsSpan()) if (ev.EventType == HistoricalEventType.FieldBattle) newestBattle = Math.Max(newestBattle, ev.WorldTick);
        var last = ledger.AsSpan();
        int firstBattleBeacon = -1;
        for (int i = 0; i < count; i++) if (beacons[i].Kind == RadarBeaconKind.FrontierBattlefield) { firstBattleBeacon = i; break; }
        Assert.True(firstBattleBeacon >= 0);
        // The first battle beacon is the newest battle of the ledger.
        for (int i = last.Length - 1; i >= 0; i--)
        {
            if (last[i].EventType != HistoricalEventType.FieldBattle) continue;
            Assert.Equal(newestBattle, last[i].WorldTick);
            Assert.Equal(last[i].LocationX, beacons[firstBattleBeacon].WorldX);
            Assert.Equal(last[i].LocationZ, beacons[firstBattleBeacon].WorldZ);
            break;
        }
    }

    [Fact]
    public void WarChance_IsTheRealYearlyRate_WhileTwoRealmsStand()
    {
        using var ledger = new HistoricalLedger(capacity: 8192);
        var generator = new ProceduralHistoricalChronicleGenerator();
        var settings = ChronicleHistorySettings.Default.WithDetailWindow(2000);
        generator.GenerateWorldHistory(ledger, TestSeed, settings, 80, 64, -120);
        int battles = 0;
        foreach (var ev in ledger.AsSpan()) if (ev.EventType == HistoricalEventType.FieldBattle) battles++;
        float rate = battles / 2000.0f;
        _output.WriteLine($"battles {battles}, rate {rate:F3}, slider {settings.WarChancePerYear}");
        // Years with fewer than 2 living ground realms have no war, so the rate is a little below the slider (it was about half before the fix).
        Assert.InRange(rate, settings.WarChancePerYear * 0.65f, settings.WarChancePerYear * 1.05f);
    }

    [Fact]
    public void Battlefields_AreNeverInTheSea()
    {
        // A sea strip through the middle of the world: many capital pairs have their middle point in it.
        var strip = new ChronicleTerrainQuery((x, z) => Math.Abs(x) < 60 ? 30 : 70, seaLevelY: 56);
        using var ledger = new HistoricalLedger(capacity: 8192);
        var generator = new ProceduralHistoricalChronicleGenerator();
        generator.GenerateWorldHistory(ledger, TestSeed, ChronicleHistorySettings.Default.WithDetailWindow(2000), 80, 64, -120, strip);
        int battles = 0;
        foreach (var ev in ledger.AsSpan())
        {
            if (ev.EventType != HistoricalEventType.FieldBattle) continue;
            battles++;
            Assert.Equal(70, ev.LocationY);
        }
        Assert.True(battles > 50);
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
            Mix(e.RulerCount); Mix(e.WarCount); Mix(e.PeakPopulation); Mix(e.FoundingPopulation); MixText(e.Name); Mix(e.CapitalX); Mix(e.CapitalY); Mix(e.CapitalZ);
        }
        foreach (var c in g.Civilizations)
        {
            Mix(c.CivilizationId); Mix(c.FoundedYear); Mix(c.IsActive); MixText(c.Name); MixText(c.RulerName); Mix(c.CapitalX); Mix(c.CapitalY); Mix(c.CapitalZ);
        }
        foreach (var s in g.CenturyPopulations)
        {
            Mix(s.PeakPopulation); Mix(s.MinPopulation); Mix(s.EndPopulation); Mix(s.LivingPolityId);
        }
        foreach (var ev in ledger.AsSpan())
        {
            Mix((long)ev.EventType); Mix(ev.WorldTick); Mix(ev.PrimaryEntityId); Mix(ev.SecondaryEntityId); MixText(ev.Summary);
        }
        return h;
    }
}
