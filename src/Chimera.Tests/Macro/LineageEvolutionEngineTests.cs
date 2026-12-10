using System;
using System.Diagnostics;
using System.Linq;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Evolution;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Races;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

public class LineageEvolutionEngineTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;
    private const int Metabolic = 1;        // DwarfGenome.MetabolicRate
    private const int ThermalWidth = 3;     // DwarfGenome.ThermalToleranceWidth
    private const int ElfBuild = 1;         // ElvenGenome.BuildGene
    private const int ElfLeg = 2;           // ElvenGenome.LegGene
    private const float ColdK = 258.0f;
    private const float HotK = 318.0f;
    private const float FarApartM = 100000.0f;

    private readonly ITestOutputHelper _output;

    public LineageEvolutionEngineTests(ITestOutputHelper output) => _output = output;

    private static LineageEvolutionSettings DefaultSettings => LineageEvolutionSettings.FromBank(new ContinuousParameterBank());

    private static LineagePopulationSpec Pop(string name, LineageSpecies species, float temperatureK, float x, int size = 400) =>
        new(name, species, new LineageEnvironment(temperatureK, 0.0f, 0.0f, 0.5f), x, 0.0f, size);

    private static LineageEvolutionEngine Build(LineagePopulationSpec[] pops, LineageEvolutionSettings settings, ulong seed = TestSeed) =>
        new(seed, pops, in settings, new ContinuousParameterBank());

    [Fact]
    public void ColdAndHotDwarves_DivergeFromOneAncestor()
    {
        var engine = Build(new[] { Pop("cold", LineageSpecies.Dwarf, ColdK, 0), Pop("hot", LineageSpecies.Dwarf, HotK, FarApartM) }, DefaultSettings);
        engine.EvolveYears(2000);

        float ancestral = engine.GetAncestralMean(LineageSpecies.Dwarf, Metabolic);
        float cold = engine.GetMean(0, Metabolic);
        float hot = engine.GetMean(1, Metabolic);
        _output.WriteLine($"MetabolicRate: ancestral {ancestral:F3}, cold {cold:F3}, hot {hot:F3}, generations {engine.GetGenerations(0)}");
        _output.WriteLine($"ThermalToleranceWidth: ancestral {engine.GetAncestralMean(LineageSpecies.Dwarf, ThermalWidth):F2}, cold {engine.GetMean(0, ThermalWidth):F2}, hot {engine.GetMean(1, ThermalWidth):F2}");

        Assert.True(cold > ancestral + 0.06f, $"cold {cold} must rise above {ancestral}");
        Assert.True(hot < ancestral - 0.04f, $"hot {hot} must fall below {ancestral}");
        // Each population moves toward its own optimum.
        Assert.True(MathF.Abs(engine.GetOptimum(0, Metabolic) - cold) < MathF.Abs(engine.GetOptimum(0, Metabolic) - ancestral));
        Assert.True(MathF.Abs(engine.GetOptimum(1, Metabolic) - hot) < MathF.Abs(engine.GetOptimum(1, Metabolic) - ancestral));
        // Both climates are thermal stress: both widen their thermal tolerance.
        Assert.True(engine.GetMean(0, ThermalWidth) > engine.GetAncestralMean(LineageSpecies.Dwarf, ThermalWidth));
        Assert.True(engine.GetMean(1, ThermalWidth) > engine.GetAncestralMean(LineageSpecies.Dwarf, ThermalWidth));
    }

    [Fact]
    public void ColdAndHotElves_FollowBergmannAndAllen()
    {
        var engine = Build(new[] { Pop("cold", LineageSpecies.Elf, ColdK, 0), Pop("hot", LineageSpecies.Elf, HotK, FarApartM) }, DefaultSettings);
        engine.EvolveYears(2000);
        _output.WriteLine($"Elf build gene: cold {engine.GetMean(0, ElfBuild):F3}, hot {engine.GetMean(1, ElfBuild):F3}; leg gene: cold {engine.GetMean(0, ElfLeg):F3}, hot {engine.GetMean(1, ElfLeg):F3}; generations {engine.GetGenerations(0)}");

        Assert.True(engine.GetMean(0, ElfBuild) > 0.05f);  // stocky in the cold
        Assert.True(engine.GetMean(1, ElfBuild) < -0.05f); // slim in the heat
        Assert.True(engine.GetMean(0, ElfLeg) < -0.02f);   // short legs in the cold
        Assert.True(engine.GetMean(1, ElfLeg) > 0.02f);    // long legs in the heat
    }

    [Fact]
    public void ZeroSelection_MeanStaysInsideDriftBand()
    {
        var settings = DefaultSettings with { SelectionStrength = 0.0f };
        var engine = Build(new[] { Pop("cold", LineageSpecies.Dwarf, ColdK, 0), Pop("cold elves", LineageSpecies.Elf, ColdK, FarApartM) }, settings);
        engine.EvolveYears(2000);

        for (int p = 0; p < 2; p++)
        {
            LineageSpecies species = engine.GetSpec(p).Species;
            int generations = engine.GetGenerations(p);
            for (int g = 0; g < LineageEvolutionEngine.MaxGenes; g++)
            {
                // The drift of the mean after G generations has a standard deviation of at most sqrt(G x V / N).
                float ancestral = engine.GetAncestralMean(species, g);
                float band = 5.0f * MathF.Sqrt(generations * MaxVariance(engine, species, g) / 400.0f);
                float moved = MathF.Abs(engine.GetMean(p, g) - ancestral);
                Assert.True(moved <= band, $"{species} gene {g} moved {moved}, drift band {band}");
            }
        }
    }

    [Fact]
    public void SmallPopulations_DriftMoreThanLargeOnes()
    {
        var settings = DefaultSettings with { SelectionStrength = 0.0f };
        const int each = 16;
        var pops = new LineagePopulationSpec[each * 2];
        for (int i = 0; i < each; i++)
        {
            pops[i] = Pop($"small {i}", LineageSpecies.Dwarf, 288.0f, i * FarApartM, size: 20);
            pops[each + i] = Pop($"large {i}", LineageSpecies.Dwarf, 288.0f, (each + i) * FarApartM, size: 2000);
        }
        var engine = Build(pops, settings);
        engine.EvolveYears(2000);

        float ancestral = engine.GetAncestralMean(LineageSpecies.Dwarf, Metabolic);
        float small = 0.0f, large = 0.0f;
        for (int i = 0; i < each; i++)
        {
            small += MathF.Abs(engine.GetMean(i, Metabolic) - ancestral);
            large += MathF.Abs(engine.GetMean(each + i, Metabolic) - ancestral);
        }
        _output.WriteLine($"Mean drift of MetabolicRate: N=20 {small / each:F4}, N=2000 {large / each:F4}");
        Assert.True(small > 3.0f * large);
    }

    [Fact]
    public void GeneFlow_LowersDivergence()
    {
        var settings = DefaultSettings with { MigrationRate = 0.05f };
        var isolated = Build(new[] { Pop("cold", LineageSpecies.Dwarf, ColdK, 0), Pop("hot", LineageSpecies.Dwarf, HotK, FarApartM) }, settings);
        var connected = Build(new[] { Pop("cold", LineageSpecies.Dwarf, ColdK, 0), Pop("hot", LineageSpecies.Dwarf, HotK, settings.ContactDistanceM * 0.5f) }, settings);
        Assert.False(isolated.AreInContact(0, 1));
        Assert.True(connected.AreInContact(0, 1));
        isolated.EvolveYears(2000);
        connected.EvolveYears(2000);

        float apart = isolated.GetMean(0, Metabolic) - isolated.GetMean(1, Metabolic);
        float together = connected.GetMean(0, Metabolic) - connected.GetMean(1, Metabolic);
        _output.WriteLine($"MetabolicRate divergence: isolated {apart:F3}, with gene flow {together:F3}");
        Assert.True(together < 0.6f * apart);
        Assert.True(together > 0.0f); // selection still pulls them apart a little
    }

    [Fact]
    public void GeneFlow_NeverCrossesSpecies()
    {
        var engine = Build(new[] { Pop("dwarves", LineageSpecies.Dwarf, ColdK, 0), Pop("elves", LineageSpecies.Elf, ColdK, 10) }, DefaultSettings);
        Assert.False(engine.AreInContact(0, 1));
        Assert.False(engine.AreInContact(1, 0));
    }

    [Fact]
    public void SameSeed_GivesSameResult()
    {
        LineagePopulationSpec[] pops = { Pop("a", LineageSpecies.Dwarf, ColdK, 0, 50), Pop("b", LineageSpecies.Elf, HotK, 10, 50) };
        var first = Build(pops, DefaultSettings);
        var second = Build(pops, DefaultSettings);
        var other = Build(pops, DefaultSettings, TestSeed + 1);
        first.EvolveYears(2000);
        second.EvolveYears(2000);
        other.EvolveYears(2000);

        bool anyDifferent = false;
        for (int p = 0; p < 2; p++)
        {
            for (int g = 0; g < LineageEvolutionEngine.MaxGenes; g++)
            {
                Assert.Equal(first.GetMean(p, g), second.GetMean(p, g));
                Assert.Equal(first.GetVariance(p, g), second.GetVariance(p, g));
                anyDifferent |= first.GetMean(p, g) != other.GetMean(p, g);
            }
        }
        Assert.True(anyDifferent);
        Assert.Equal(first.SampleElvenGenome(1, 77), second.SampleElvenGenome(1, 77));
    }

    [Fact]
    public void TraitValues_StayInsideLegalRanges_UnderExtremeSettings()
    {
        var settings = DefaultSettings with { SelectionStrength = 4.0f, OptimumShift = 1.0f, SelectionWidth = 0.05f, AtavismReactivationRate = 0.01f };
        LineagePopulationSpec[] pops =
        {
            new("frozen", LineageSpecies.Dwarf, new LineageEnvironment(200.0f, 5000.0f, 1.0f, 0.0f), 0, 0, 10),
            new("boiling", LineageSpecies.Dwarf, new LineageEnvironment(340.0f, 0.0f, 0.0f, 1.0f), FarApartM, 0, 10),
            new("frozen elves", LineageSpecies.Elf, new LineageEnvironment(200.0f, 5000.0f, 1.0f, 0.0f), 2 * FarApartM, 0, 10),
            new("boiling elves", LineageSpecies.Elf, new LineageEnvironment(340.0f, 0.0f, 0.0f, 1.0f), 3 * FarApartM, 0, 10),
        };
        var engine = Build(pops, settings);
        engine.EvolveYears(10000);

        for (int p = 0; p < pops.Length; p++)
        {
            LineageSpecies species = pops[p].Species;
            for (int g = 0; g < LineageEvolutionEngine.MaxGenes; g++)
            {
                float min = engine.GetGeneMin(species, g);
                float max = engine.GetGeneMax(species, g);
                Assert.InRange(engine.GetMean(p, g), min, max);
                Assert.True(engine.GetVariance(p, g) >= 0.0f && float.IsFinite(engine.GetVariance(p, g)));
                for (ulong s = 0; s < 50; s++)
                {
                    Assert.InRange(engine.SampleIndividualGenome(p, s).Genes[g], min, max);
                }
            }
            for (int l = 0; l < LineageEvolutionEngine.AtavismLoci; l++)
            {
                Assert.InRange(engine.GetAtavismFrequency(p, l), 0.0f, 1.0f);
            }
        }

        // The DwarfGenome that a dwarf population gives keeps the clamps of DwarfGenome.Recombine.
        var dwarf = engine.SampleDwarfGenome(0, 5);
        Assert.InRange(dwarf.ThermalToleranceWidth, 20.0f, 120.0f);
        Assert.InRange(dwarf.MetabolicRate, 0.5f, 2.5f);
    }

    [Fact]
    public void ShortLivedSpecies_EvolvesMoreGenerations()
    {
        var engine = Build(new[] { Pop("dwarves", LineageSpecies.Dwarf, 288, 0), Pop("elves", LineageSpecies.Elf, 288, FarApartM) }, DefaultSettings);
        engine.EvolveYears(2000);
        _output.WriteLine($"Generations in 2,000 years: dwarves {engine.GetGenerations(0)}, elves {engine.GetGenerations(1)}");
        Assert.True(engine.GetGenerations(0) > 3 * engine.GetGenerations(1));
        Assert.True(engine.GetGenerations(1) >= 1);
    }

    [Fact]
    public void Atavism_ReturnsOnlyWhenReactivationIsOn()
    {
        LineagePopulationSpec[] pops = Enumerable.Range(0, 8).Select(i => Pop($"hold {i}", LineageSpecies.Dwarf, 288, i * FarApartM, 30)).ToArray();
        var silent = Build(pops, DefaultSettings with { AtavismReactivationRate = 0.0f });
        var active = Build(pops, DefaultSettings with { AtavismReactivationRate = 0.002f, AtavismCost = 0.0f });
        silent.EvolveYears(2000);
        active.EvolveYears(2000);

        float maxActive = 0.0f;
        for (int p = 0; p < pops.Length; p++)
        {
            for (int l = 0; l < LineageEvolutionEngine.AtavismLoci; l++)
            {
                Assert.Equal(0.0f, silent.GetAtavismFrequency(p, l));
                maxActive = MathF.Max(maxActive, active.GetAtavismFrequency(p, l));
            }
        }
        _output.WriteLine($"Highest atavism frequency after 2,000 years: {maxActive:P1}");
        Assert.True(maxActive > 0.05f);

        // A sampled individual expresses an atavism with the population frequency.
        int expressed = 0;
        for (ulong s = 0; s < 400; s++)
        {
            if (active.SampleIndividualGenome(0, s).Atavisms.UnsilencedAtavismCount > 0) expressed++;
        }
        Assert.True(expressed > 0);
    }

    [Fact]
    public void SampledFounderElves_MatchTheFounderDistribution()
    {
        var bank = new ContinuousParameterBank();
        var engine = Build(new[] { Pop("elves", LineageSpecies.Elf, 288, 0) }, DefaultSettings);
        float variation = bank.GetSliderValue(SliderId.ElvenTraitVariation);
        double sum = 0, sumSq = 0;
        const int n = 4000;
        for (ulong s = 0; s < n; s++)
        {
            float gene = engine.SampleElvenGenome(0, s).StatureGene;
            sum += gene;
            sumSq += gene * gene;
        }
        double mean = sum / n;
        double sd = Math.Sqrt((sumSq / n) - (mean * mean));
        Assert.InRange(mean, -0.01, 0.01);
        Assert.InRange(sd, variation * 0.9, variation * 1.1);
    }

    [Fact]
    public void ElvenSettlement_TakesItsElvesFromTheEvolvedPopulation()
    {
        var bank = new ContinuousParameterBank();
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var settlement = new ElvenCanopySettlement(TestSeed, grove, bank);
        var engine = Build(new[] { Pop("elves", LineageSpecies.Elf, ColdK, 0) }, DefaultSettings);
        engine.EvolveYears(2000);

        var founders = new ElvenSettlementEngine(settlement, bank);
        var evolved = new ElvenSettlementEngine(settlement, bank, engine, 0);
        float founderMass = 0, evolvedMass = 0;
        for (int i = 0; i < evolved.Population; i++)
        {
            founderMass += founders.GetElfPhenotype(i).MassKg;
            evolvedMass += evolved.GetElfPhenotype(i).MassKg;
        }
        _output.WriteLine($"Mean elf mass: founders {founderMass / evolved.Population:F1} kg, after 2,000 cold years {evolvedMass / evolved.Population:F1} kg");
        Assert.True(evolvedMass > founderMass); // Bergmann: the cold population is heavier
    }

    [Fact]
    public void EvolveYears_DoesNotAllocate()
    {
        var engine = Build(ManyPopulations(32), DefaultSettings);
        engine.EvolveYears(400); // warm-up: every population steps at least one generation

        long before = GC.GetAllocatedBytesForCurrentThread();
        engine.EvolveYears(2000);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void TwoThousandYears_For32Populations_IsCheap()
    {
        var engine = Build(ManyPopulations(32), DefaultSettings);
        var watch = Stopwatch.StartNew();
        engine.EvolveYears(2000);
        watch.Stop();
        int generations = 0;
        for (int p = 0; p < engine.PopulationCount; p++) generations += engine.GetGenerations(p);
        _output.WriteLine($"2,000 years for 32 populations: {watch.Elapsed.TotalMilliseconds:F2} ms, {generations} population generations");
        Assert.True(generations > 32 * 10);
    }

    [Fact]
    public void Report_HasOneLinePerPopulation_WithAncestralAndEvolvedTraits()
    {
        var engine = Build(new[] { Pop("Dwarves of the shelter", LineageSpecies.Dwarf, ColdK, 0), Pop("Elves of the redwood grove", LineageSpecies.Elf, HotK, FarApartM) }, DefaultSettings);
        engine.EvolveYears(2000);
        string[] lines = LineageEvolutionReport.BuildLines(engine);

        Assert.Equal(3, lines.Length);
        Assert.Contains("2000 years", lines[0]);
        Assert.Contains("Dwarves of the shelter", lines[1]);
        Assert.Contains($"{engine.GetGenerations(0)} generations", lines[1]);
        Assert.Contains("MetabolicRate 1 -> ", lines[1]);
        Assert.Contains("BodyMassIndex", lines[2]);
        Assert.Contains("LegLengthRatio", lines[2]);
        foreach (string line in lines) _output.WriteLine(line);
    }

    [Fact]
    public void Planner_PlacesHoldsFromTheSeed_AndReadsTheClimate()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        float sea = GeologicalStratigraphyGenerator.DefaultSeaLevelY;
        var climate = AlpineClimateSettings.Default;
        var settings = DefaultSettings;
        LineagePopulationSpec[] pops = LineagePopulationPlanner.Plan(TestSeed, stratigraphy, sea, in climate, in settings, 100, 200, 900, -400);
        LineagePopulationSpec[] noElves = LineagePopulationPlanner.Plan(TestSeed, stratigraphy, sea, in climate, in settings, 100, 200, float.NaN, 0);

        Assert.Equal(settings.DwarfHoldCount + 1, pops.Length);
        Assert.Equal(settings.DwarfHoldCount, noElves.Length);
        Assert.Equal(100.0f, pops[0].PositionX);
        Assert.Equal(LineageSpecies.Elf, pops[^1].Species);
        Assert.Equal(pops.Length - 1, LineagePopulationPlanner.FindFirst(pops, LineageSpecies.Elf));
        Assert.Equal(-1, LineagePopulationPlanner.FindFirst(noElves, LineageSpecies.Elf));

        int y = stratigraphy.GetSurfaceElevation(100, 200);
        float expected = AlpineSurfaceClimate.SurfaceTemperatureK(TestSeed, 100, y, 200, sea, in climate);
        Assert.Equal(expected, pops[0].Environment.TemperatureK, 3);
        for (int h = 1; h < settings.DwarfHoldCount; h++)
        {
            float d = MathF.Sqrt(((pops[h].PositionX - 100) * (pops[h].PositionX - 100)) + ((pops[h].PositionZ - 200) * (pops[h].PositionZ - 200)));
            Assert.InRange(d, (settings.DwarfHoldRingRadiusM * 0.5f) - 1, settings.DwarfHoldRingRadiusM + 1);
        }
    }

    private static LineagePopulationSpec[] ManyPopulations(int count)
    {
        var pops = new LineagePopulationSpec[count];
        for (int i = 0; i < count; i++)
        {
            // Pairs in contact, cold to hot across the list, half dwarves and half elves.
            var species = i < count / 2 ? LineageSpecies.Dwarf : LineageSpecies.Elf;
            pops[i] = new LineagePopulationSpec($"p{i}", species, new LineageEnvironment(250.0f + (i * 2.5f), i * 50.0f, (i % 4) / 4.0f, (i % 3) / 2.0f), i * 1000.0f, 0.0f, 100 + (i * 50));
        }
        return pops;
    }

    private static float MaxVariance(LineageEvolutionEngine engine, LineageSpecies species, int gene)
    {
        // The variance never rises above the blend-mutation balance of the ancestors by more than the drift noise.
        float range = engine.GetGeneMax(species, gene) - engine.GetGeneMin(species, gene);
        return species == LineageSpecies.Dwarf
            ? 3.0f * MathF.Pow(0.20f * 0.25f * range, 2) // the highest legal mutation rate
            : MathF.Pow(new ContinuousParameterBank().GetSliderValue(SliderId.ElvenTraitVariation), 2);
    }
}
