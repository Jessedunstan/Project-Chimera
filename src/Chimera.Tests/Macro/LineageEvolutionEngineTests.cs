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
    public void ZeroSelection_MeanStaysInsideDriftBand_AndSelectionLeavesIt()
    {
        LineagePopulationSpec[] pops = { Pop("cold", LineageSpecies.Dwarf, ColdK, 0), Pop("cold elves", LineageSpecies.Elf, ColdK, FarApartM) };
        var neutral = Build(pops, DefaultSettings with { SelectionStrength = 0.0f });
        var selected = Build(pops, DefaultSettings);

        // The band comes from the real start variance V0 of each gene. Without selection the variance stays at or
        // below V0 (the blend-mutation balance minus drift loss), so the mean drift after G generations has a standard
        // deviation of at most sqrt(G x V0 / N). The band is 5 standard deviations.
        float[,] band = new float[pops.Length, LineageEvolutionEngine.MaxGenes];
        neutral.EvolveYears(2000);
        selected.EvolveYears(2000);
        for (int p = 0; p < pops.Length; p++)
        {
            var fresh = Build(pops, DefaultSettings);
            for (int g = 0; g < LineageEvolutionEngine.GeneCount[(int)pops[p].Species]; g++)
            {
                band[p, g] = 5.0f * MathF.Sqrt(neutral.GetGenerations(p) * fresh.GetVariance(p, g) / pops[p].EffectiveSize);
                float moved = MathF.Abs(neutral.GetMean(p, g) - neutral.GetAncestralMean(pops[p].Species, g));
                Assert.True(moved <= band[p, g], $"{pops[p].Species} gene {g} moved {moved} without selection, drift band {band[p, g]}");
            }
        }

        // With selection on, the genes that the cold pushes leave the same band.
        float dwarfMove = MathF.Abs(selected.GetMean(0, Metabolic) - selected.GetAncestralMean(LineageSpecies.Dwarf, Metabolic));
        float elfMove = MathF.Abs(selected.GetMean(1, ElfBuild) - selected.GetAncestralMean(LineageSpecies.Elf, ElfBuild));
        _output.WriteLine($"MetabolicRate: moved {dwarfMove:F3}, band {band[0, Metabolic]:F3}; elf build: moved {elfMove:F3}, band {band[1, ElfBuild]:F3}");
        Assert.True(dwarfMove > band[0, Metabolic]);
        Assert.True(elfMove > band[1, ElfBuild]);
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
    public void Report_HasOneLinePerPopulation_WithAncestralAndEvolvedTraits()
    {
        var engine = Build(new[] { Pop("Dwarves of the shelter", LineageSpecies.Dwarf, ColdK, 0), Pop("Elves of the redwood grove", LineageSpecies.Elf, HotK, FarApartM) }, DefaultSettings);
        engine.EvolveYears(2000);
        string[] lines = LineageEvolutionReport.BuildLines(engine, new[] { "spawns: the elder dwarf", "spawns: the grove elves" });

        Assert.Equal(3, lines.Length);
        Assert.Contains("2000 years", lines[0]);
        Assert.Contains("Dwarves of the shelter", lines[1]);
        Assert.Contains($"{engine.GetGenerations(0)} generations", lines[1]);
        Assert.Contains("MetabolicRate 1 -> ", lines[1]);
        Assert.Contains("BodyMassIndex", lines[2]);
        Assert.Contains("LegLengthRatio", lines[2]);
        Assert.EndsWith("| spawns: the elder dwarf", lines[1]);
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
        LineagePopulationSpec[] withLizards = LineagePopulationPlanner.Plan(TestSeed, stratigraphy, sea, in climate, in settings, 100, 200, 900, -400, 120, 210);
        Assert.Equal(pops.Length + 1, withLizards.Length);
        Assert.Equal(LineageSpecies.CavernLizard, withLizards[^1].Species);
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

    [Theory]
    [InlineData(0)] // temperature (cold and thermal stress)
    [InlineData(1)] // altitude
    [InlineData(2)] // hazard
    [InlineData(3)] // food
    public void EachWeightSliderAtZero_RemovesItsEnvironmentTerm(int term)
    {
        // An environment where only this term pushes: neutral values for the others.
        var neutral = DefaultSettings;
        var env = term switch
        {
            0 => new LineageEnvironment(ColdK, 0.0f, 0.0f, 0.5f),
            1 => new LineageEnvironment(neutral.NeutralTemperatureK, 3000.0f, 0.0f, 0.5f),
            2 => new LineageEnvironment(neutral.NeutralTemperatureK, 0.0f, 1.0f, 0.5f),
            _ => new LineageEnvironment(neutral.NeutralTemperatureK, 0.0f, 0.0f, 1.0f)
        };
        var off = term switch
        {
            0 => neutral with { TemperatureWeight = 0.0f },
            1 => neutral with { AltitudeWeight = 0.0f },
            2 => neutral with { HazardWeight = 0.0f },
            _ => neutral with { FoodWeight = 0.0f }
        };
        LineagePopulationSpec[] pops =
        {
            new("dwarves", LineageSpecies.Dwarf, env, 0, 0, 400),
            new("elves", LineageSpecies.Elf, env, FarApartM, 0, 400),
            new("lizards", LineageSpecies.CavernLizard, env, 2 * FarApartM, 0, 400)
        };
        var withTerm = Build(pops, neutral);
        var withoutTerm = Build(pops, off);

        bool anyMoved = false;
        for (int p = 0; p < pops.Length; p++)
        {
            for (int g = 0; g < LineageEvolutionEngine.GeneCount[(int)pops[p].Species]; g++)
            {
                float ancestral = withoutTerm.GetAncestralMean(pops[p].Species, g);
                Assert.Equal(ancestral, withoutTerm.GetOptimum(p, g), 5);
                anyMoved |= MathF.Abs(withTerm.GetOptimum(p, g) - ancestral) > 1e-4f;
            }
        }
        Assert.True(anyMoved, $"term {term} must move at least one optimum when its weight is on");
    }

    [Fact]
    public void ColdLizards_GetSmaller_ConverseBergmann()
    {
        var engine = Build(new[] { Pop("cold", LineageSpecies.CavernLizard, ColdK, 0), Pop("hot", LineageSpecies.CavernLizard, HotK, FarApartM) }, DefaultSettings);
        engine.EvolveYears(2000);
        _output.WriteLine($"Lizard body size gene: cold {engine.GetMean(0, 0):F3}, hot {engine.GetMean(1, 0):F3}; generations {engine.GetGenerations(0)}");
        Assert.True(engine.GetMean(0, 0) < -0.05f);
        Assert.True(engine.GetMean(1, 0) > 0.05f);
        for (ulong s = 0; s < 100; s++)
        {
            Assert.InRange(engine.SampleIndividualGenome(0, s).Genes[0], engine.GetGeneMin(LineageSpecies.CavernLizard, 0), engine.GetGeneMax(LineageSpecies.CavernLizard, 0));
            Assert.Equal(0.0f, engine.SampleIndividualGenome(0, s).Genes[1]); // the lizard lineage has one gene only
        }
    }

    [Fact]
    public void PopulationHistory_Bottleneck_LosesVarianceAndDriftsMore()
    {
        var settings = DefaultSettings with { SelectionStrength = 0.0f };
        const int centuries = 20;
        const int lineages = 16;
        // Lineages 0..15 stay at 20,000 people; lineages 16..31 fall to 200 people for centuries 5, 6 and 7.
        var pops = new LineagePopulationSpec[lineages * 2];
        int[] census = new int[pops.Length * centuries];
        for (int p = 0; p < pops.Length; p++)
        {
            pops[p] = Pop($"realm {p}", LineageSpecies.Dwarf, 288.0f, p * FarApartM);
            for (int c = 0; c < centuries; c++)
            {
                census[(p * centuries) + c] = p >= lineages && c >= 5 && c <= 7 ? 200 : 20000;
            }
        }
        var engine = Build(pops, settings);
        float ratio = new ContinuousParameterBank().GetSliderValue(SliderId.EvolutionEffectiveToCensusRatio);
        LineagePopulationHistory.EvolveWithPopulationHistory(engine, census, centuries, 2000, ratio);

        float ancestral = engine.GetAncestralMean(LineageSpecies.Dwarf, Metabolic);
        float stableDrift = 0, bottleDrift = 0, stableVar = 0, bottleVar = 0;
        for (int p = 0; p < lineages; p++)
        {
            stableDrift += MathF.Abs(engine.GetMean(p, Metabolic) - ancestral);
            bottleDrift += MathF.Abs(engine.GetMean(lineages + p, Metabolic) - ancestral);
            stableVar += engine.GetVariance(p, ThermalWidth);
            bottleVar += engine.GetVariance(lineages + p, ThermalWidth);
        }
        _output.WriteLine($"Drift of MetabolicRate: stable {stableDrift / lineages:F4}, bottleneck {bottleDrift / lineages:F4}; variance of ThermalToleranceWidth: stable {stableVar / lineages:F3}, bottleneck {bottleVar / lineages:F3}");
        Assert.Equal(20000 * ratio, engine.GetEffectiveSize(0), 0);
        Assert.True(bottleDrift > 1.5f * stableDrift);

        // Variance just after the bottleneck: evolve a second set only to the end of century 7.
        var shortEngine = Build(pops, settings);
        int[] firstEight = new int[pops.Length * 8];
        for (int p = 0; p < pops.Length; p++) Array.Copy(census, p * centuries, firstEight, p * 8, 8);
        LineagePopulationHistory.EvolveWithPopulationHistory(shortEngine, firstEight, 8, 800, ratio);
        float stableAfter = 0, bottleAfter = 0;
        for (int p = 0; p < lineages; p++)
        {
            stableAfter += shortEngine.GetVariance(p, ThermalWidth);
            bottleAfter += shortEngine.GetVariance(lineages + p, ThermalWidth);
        }
        _output.WriteLine($"Variance of ThermalToleranceWidth after the bottleneck: stable {stableAfter / lineages:F3}, bottleneck {bottleAfter / lineages:F3}");
        Assert.True(bottleAfter < stableAfter);
    }

    [Fact]
    public void CenturyCensus_IsTheHarmonicMeanOfMinAndEnd_AndZeroBeforeTheFounding()
    {
        Assert.Equal(20000, LineagePopulationHistory.CenturyCensus(20000, 20000));
        Assert.Equal(396, LineagePopulationHistory.CenturyCensus(200, 20000)); // 2 / (1/200 + 1/20000) = 396.04: the bottleneck dominates
        Assert.Equal(0, LineagePopulationHistory.CenturyCensus(0, 500));
        Assert.Equal(0, LineagePopulationHistory.CenturyCensus(500, 0));
    }

    [Fact]
    public void PopulationHistory_RejectsAShortCensusTable()
    {
        var engine = Build(new[] { Pop("a", LineageSpecies.Dwarf, 288, 0), Pop("b", LineageSpecies.Dwarf, 288, FarApartM) }, DefaultSettings);
        Assert.Throws<ArgumentException>(() => LineagePopulationHistory.EvolveWithPopulationHistory(engine, new int[3], 2, 200, 0.1f));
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
}

/// <summary>Timing test of the evolution engine. It runs in the serial Perf collection.</summary>
[Collection(PerfTestCollection.Name)]
public class LineageEvolutionPerfTests
{
    private readonly ITestOutputHelper _output;

    public LineageEvolutionPerfTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void TwoThousandYears_For32Populations_StepsEveryGeneration_InUnder100Ms()
    {
        // 16 dwarf holds and 16 lizard populations: both have a fixed generation time, so the count is exact.
        var pops = new LineagePopulationSpec[32];
        for (int i = 0; i < pops.Length; i++)
        {
            var species = i < 16 ? LineageSpecies.Dwarf : LineageSpecies.CavernLizard;
            pops[i] = new LineagePopulationSpec($"p{i}", species, new LineageEnvironment(250.0f + (i * 2.5f), i * 50.0f, (i % 4) / 4.0f, (i % 3) / 2.0f), i * 1000.0f, 0.0f, 100 + (i * 50));
        }
        var settings = LineageEvolutionSettings.FromBank(new ContinuousParameterBank());
        var engine = new LineageEvolutionEngine(0x3249654f4f44954UL, pops, in settings, new ContinuousParameterBank());

        var watch = Stopwatch.StartNew();
        engine.EvolveYears(2000);
        watch.Stop();

        int expected = 0, actual = 0;
        for (int p = 0; p < pops.Length; p++)
        {
            expected += (int)Math.Floor(2000.0 / engine.GenerationYears(p));
            actual += engine.GetGenerations(p);
        }
        _output.WriteLine($"2,000 years for 32 populations: {watch.Elapsed.TotalMilliseconds:F2} ms, {actual} population generations");
        Assert.Equal(expected, actual);
        Assert.True(watch.Elapsed.TotalMilliseconds < 100.0, $"took {watch.Elapsed.TotalMilliseconds:F1} ms");
    }
}
