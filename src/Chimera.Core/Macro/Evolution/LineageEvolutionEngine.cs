using System;
using System.Runtime.CompilerServices;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Genetics;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Races;

namespace Chimera.Core.Macro.Evolution;

/// <summary>The genome type that a lineage population uses.</summary>
public enum LineageSpecies : byte
{
    /// <summary>Genes of <see cref="DwarfGenome"/> (absolute trait values).</summary>
    Dwarf = 0,
    /// <summary>Genes of <see cref="ElvenGenome"/> (relative deviations from the <c>Elven*</c> sliders).</summary>
    Elf = 1,
    /// <summary>
    /// A cavern lizard kind. One relative gene: body size = spawn body size x (1 + gene). <c>CreatureAgent</c> has no
    /// genome, so this lineage holds only the trait that the simulation reads at spawn.
    /// </summary>
    CavernLizard = 2
}

/// <summary>
/// The place where a population lives, as plain numbers. The caller takes them from the Core climate models
/// (<c>AlpineSurfaceClimate</c>, <c>ContinuousBiomeBlender</c>) so that this engine has no world reference.
/// </summary>
public readonly record struct LineageEnvironment(
    float TemperatureK,
    float AltitudeM,
    float HazardFrequency01,
    float FoodRichness01);

/// <summary>One population: a name for the player, its genome type, its place, and its effective size.</summary>
public readonly record struct LineagePopulationSpec(
    string Name,
    LineageSpecies Species,
    LineageEnvironment Environment,
    float PositionX,
    float PositionZ,
    int EffectiveSize);

/// <summary>Tuning values of the evolution model (sliders 830-845).</summary>
public readonly record struct LineageEvolutionSettings(
    float SpanYears,
    float SelectionStrength,
    float SelectionWidth,
    float OptimumShift,
    float NeutralTemperatureK,
    float TemperatureSpanK,
    float AltitudeSpanM,
    float GenerationLifespanFraction,
    float DwarfLifespanYears,
    float EffectivePopulation,
    float MigrationRate,
    float ContactDistanceM,
    float AtavismReactivationRate,
    float AtavismCost,
    int DwarfHoldCount,
    float DwarfHoldRingRadiusM,
    float TemperatureWeight,
    float AltitudeWeight,
    float HazardWeight,
    float FoodWeight,
    float CreatureLifespanYears,
    float CreatureGeneRange,
    float CreatureTraitVariation)
{
    public static LineageEvolutionSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new LineageEvolutionSettings(
            bank.GetSliderValue(SliderId.EvolutionSpanYears),
            bank.GetSliderValue(SliderId.EvolutionSelectionStrength),
            bank.GetSliderValue(SliderId.EvolutionSelectionWidth),
            bank.GetSliderValue(SliderId.EvolutionOptimumShift),
            bank.GetSliderValue(SliderId.EvolutionNeutralTemperatureK),
            bank.GetSliderValue(SliderId.EvolutionTemperatureSpanK),
            bank.GetSliderValue(SliderId.EvolutionAltitudeSpanM),
            bank.GetSliderValue(SliderId.EvolutionGenerationLifespanFraction),
            bank.GetSliderValue(SliderId.EvolutionDwarfLifespanYears),
            bank.GetSliderValue(SliderId.EvolutionEffectivePopulation),
            bank.GetSliderValue(SliderId.EvolutionMigrationRate),
            bank.GetSliderValue(SliderId.EvolutionContactDistanceM),
            bank.GetSliderValue(SliderId.EvolutionAtavismReactivationRate),
            bank.GetSliderValue(SliderId.EvolutionAtavismCost),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EvolutionDwarfHoldCount)),
            bank.GetSliderValue(SliderId.EvolutionDwarfHoldRingRadiusM),
            bank.GetSliderValue(SliderId.EvolutionTemperatureWeight),
            bank.GetSliderValue(SliderId.EvolutionAltitudeWeight),
            bank.GetSliderValue(SliderId.EvolutionHazardWeight),
            bank.GetSliderValue(SliderId.EvolutionFoodWeight),
            bank.GetSliderValue(SliderId.EvolutionLizardLifespanYears),
            bank.GetSliderValue(SliderId.EvolutionLizardGeneRange),
            bank.GetSliderValue(SliderId.BioMutationRate));
    }
}

/// <summary>Fixed-size gene values of one individual (the continuous genes of its genome, in genome order).</summary>
[InlineArray(LineageEvolutionEngine.MaxGenes)]
public struct LineageGeneVector
{
    private float _element0;
}

/// <summary>One individual drawn from an evolved population.</summary>
public struct LineageIndividual
{
    public LineageSpecies Species;
    public LineageGeneVector Genes;
    public AtavisticGenomeState Atavisms;
    public uint Generation;
    public ulong LineageHash;
}

/// <summary>
/// Evolves populations, not single agents, so 2,000 years cost little. Each population holds the mean and the
/// additive variance of each continuous gene of its genome type, and the frequency of each expressed atavism of
/// <see cref="AtavisticGenomeState"/>. One generation applies Gaussian stabilising selection toward an optimum
/// that the environment sets (Lande 1976), the blend-and-mutation variance of the genome's own <c>Recombine</c>,
/// gene flow from populations in contact (island model), and drift that scales with 1 / population size.
/// Generation time comes from the lifespan of the species, so a short-lived species evolves faster.
/// The populations are built once and then only read; <see cref="EvolveYears"/> does no heap allocation.
/// </summary>
public sealed class LineageEvolutionEngine
{
    /// <summary>Continuous genes in the largest genome type (buffer capacity).</summary>
    public const int MaxGenes = 10;

    /// <summary>Named atavism loci of <see cref="AtavisticPhenotypeFlags"/> (bits 0..11).</summary>
    public const int AtavismLoci = 12;

    private const int SpeciesCount = 3;
    private const int EnvironmentTerms = 5; // cold, thermal stress, altitude, hazard, food
    private const ulong DriftSalt = 0x45564F4C5554494FUL; // "EVOLUTIO": separates drift draws from other seeded streams
    private const ulong SampleSalt = 0x53414D504C454944UL; // "SAMPLEID"
    private const float RecombinationVarianceRetained = 2.0f / 3.0f; // E[a^2 + (1-a)^2] for a uniform blend of two parents
    private const float DwarfMutationSigmaPerRange = 0.25f; // DwarfGenome.Recombine: delta sigma = mutation rate x range x 0.25

    /// <summary>Names of the continuous genes, in genome order.</summary>
    public static readonly string[][] GeneNames =
    {
        new[] { "PainSensitivity", "MetabolicRate", "CaloricEfficiency", "ThermalToleranceWidth", "SocialMimicryDrive",
                "ConformityWeight", "TeachingWillingness", "TeachingJoyBonus", "TeachingCooldownTicks", "MutationRate" },
        new[] { "Stature", "BodyMassIndex", "LegLengthRatio", "GripStrength", "LifespanYears",
                "CanopyAffinity", "SkyNeed", "Vigilance", "GriefSensitivity", "SongShapingPower" },
        new[] { "BodySize" }
    };

    /// <summary>Number of continuous genes of each species, in <see cref="LineageSpecies"/> order.</summary>
    public static readonly int[] GeneCount = { MaxGenes, MaxGenes, 1 };

    // Legal ranges of the DwarfGenome genes: the clamps of DwarfGenome.Recombine.
    private static readonly float[] DwarfMin = { 0.1f, 0.5f, 0.5f, 20.0f, 0.0f, 0.0f, 0.0f, 0.0f, 600.0f, 0.01f };
    private static readonly float[] DwarfMax = { 3.0f, 2.5f, 2.0f, 120.0f, 1.0f, 1.0f, 1.0f, 1.0f, 18000.0f, 0.20f };
    private static readonly SliderId[] ElfSliders =
    {
        SliderId.ElvenStature, SliderId.ElvenBodyMassIndex, SliderId.ElvenLegLengthRatio, SliderId.ElvenGripStrength,
        SliderId.ElvenLifespanYears, SliderId.ElvenCanopyAffinity, SliderId.ElvenSkyNeed, SliderId.ElvenVigilance,
        SliderId.ElvenGriefSensitivity, SliderId.ElvenSongShapingPower
    };

    // SIGN of the move of the optimum of each gene for each environment term (cold, thermal stress, altitude, hazard,
    // food). These tables are the model definition: each non-zero sign is one published rule. The SIZE of each term
    // comes from the weight sliders 846-849 (temperature for cold and thermal stress) and slider 833.
    private static readonly sbyte[] DwarfOptimumSigns =
    {
        0, 0, 0, -1, 0,  // PainSensitivity: chronic hazard exposure lowers the pain response (sulfur hardening of DwarfGenome.Recombine)
        1, 0, 0, 0, 1,   // MetabolicRate: non-shivering thermogenesis rises in cold climates (Leonard et al. 2002, basal metabolism of
                         // circumpolar peoples); a rich food supply supports a fast metabolism
        0, 0, 0, 0, -1,  // CaloricEfficiency: scarce food favours the thrifty phenotype (Hales and Barker 1992; DwarfGenome.Recombine)
        0, 1, 0, 0, 0,   // ThermalToleranceWidth: cold or heat stress selects a wide tolerance (climatic variability hypothesis, Janzen 1967)
        0, 0, 0, 1, 0,   // SocialMimicryDrive: social learning pays when own trial and error is dangerous (Boyd and Richerson 1985)
        0, 0, 0, 1, 0,   // ConformityWeight: same rule
        0, 0, 0, 0, 0,   // TeachingWillingness
        0, 0, 0, 0, 0,   // TeachingJoyBonus
        0, 0, 0, 0, 0,   // TeachingCooldownTicks
        0, 0, 0, 0, 0    // MutationRate
    };
    private static readonly sbyte[] ElfOptimumSigns =
    {
        0, 0, -1, 0, 1,  // Stature: good nutrition gives tall adults (secular trend of height); hypoxic high altitude gives small bodies
        1, 0, 0, 0, 0,   // BodyMassIndex: Bergmann's rule (Bergmann 1847), stocky bodies lose less heat in the cold
        -1, 0, 0, 0, 0,  // LegLengthRatio: Allen's rule (Allen 1877), short limbs in the cold
        0, 0, 0, 0, 0,   // GripStrength
        0, 0, 0, -1, 0,  // Longevity: high outside mortality selects a shorter lifespan (Medawar 1952, Williams 1957)
        0, 0, 0, 0, 0,   // CanopyAffinity
        0, 0, 0, 0, 0,   // SkyNeed
        0, 0, 0, 1, 0,   // Vigilance: frequent danger selects more watchfulness (predation risk and vigilance, Lima and Dill 1990)
        0, 0, 0, 0, 0,   // GriefSensitivity
        0, 0, 0, 0, 0    // SongShapingPower
    };
    private static readonly sbyte[] LizardOptimumSigns =
    {
        -1, 0, 0, 0, 1   // BodySize: squamates follow the converse of Bergmann's rule (Ashton and Feldman 2003); rich food gives large bodies
    };

    private readonly LineagePopulationSpec[] _specs;
    private readonly LineageEvolutionSettings _settings;
    private readonly ulong _worldSeed;
    private readonly int _count;

    private readonly float[] _geneMin = new float[SpeciesCount * MaxGenes];
    private readonly float[] _geneMax = new float[SpeciesCount * MaxGenes];
    private readonly float[] _ancestralMean = new float[SpeciesCount * MaxGenes];
    private readonly float[] _ancestralVariance = new float[SpeciesCount * MaxGenes];
    private readonly float[] _expressionBase = new float[SpeciesCount * MaxGenes]; // 0 = gene is the trait value
    private readonly float _elfMutationVariance;
    private readonly float _creatureMutationVariance;
    private readonly float _elfLifespanYears;
    private readonly SliderDefinition _elfLifespanDefinition;

    private readonly float[] _mean;
    private readonly float[] _variance;
    private readonly float[] _optimum;
    private readonly float[] _atavismFrequency;
    private readonly float[] _contactMigration;  // [i * count + j]: share of population i that comes from j each generation
    private readonly double[] _nextGenerationYear;
    private readonly int[] _generations;
    private readonly int[] _effectiveSize;
    private readonly float[] _scratchMean;
    private readonly float[] _scratchAtavism;
    private readonly ulong _dormantJunkDnaMask;

    public LineageEvolutionEngine(ulong worldSeed, LineagePopulationSpec[] populations, in LineageEvolutionSettings settings, ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(populations);
        ArgumentNullException.ThrowIfNull(bank);
        _worldSeed = worldSeed;
        _specs = (LineagePopulationSpec[])populations.Clone();
        _settings = settings;
        _count = populations.Length;

        DwarfGenome dwarf = DwarfGenome.CreateDefault();
        ReadDwarfGenes(in dwarf, out LineageGeneVector dwarfGenes);
        float dwarfMutationVariance = DwarfMutationVariance(dwarf.MutationRate, 1.0f);
        float elfVariation = MathF.Max(0.0f, bank.GetSliderValue(SliderId.ElvenTraitVariation));
        _elfMutationVariance = elfVariation * elfVariation / 3.0f; // ElvenGenome.Recombine: drift sigma = variation / sqrt(3)
        _elfLifespanYears = bank.GetSliderValue(SliderId.ElvenLifespanYears);
        ContinuousParameterBank.TryGetDefinition(SliderId.ElvenLifespanYears, out _elfLifespanDefinition);

        for (int g = 0; g < MaxGenes; g++)
        {
            int d = g;
            _geneMin[d] = DwarfMin[g];
            _geneMax[d] = DwarfMax[g];
            _ancestralMean[d] = dwarfGenes[g];
            float range = DwarfMax[g] - DwarfMin[g];
            // An old ancestral population sits at the blend-mutation balance: V = Vm / (1 - 2/3).
            _ancestralVariance[d] = dwarfMutationVariance * range * range / (1.0f - RecombinationVarianceRetained);

            int e = MaxGenes + g;
            float slider = bank.GetSliderValue(ElfSliders[g]);
            _expressionBase[e] = slider;
            ContinuousParameterBank.TryGetDefinition(ElfSliders[g], out SliderDefinition def);
            // A gene outside these bounds expresses the same clamped trait as the bound (ElvenPhenotype.Express).
            _geneMin[e] = slider > 0.0f ? (def.MinValue / slider) - 1.0f : 0.0f;
            _geneMax[e] = slider > 0.0f ? (def.MaxValue / slider) - 1.0f : 0.0f;
            _ancestralMean[e] = 0.0f;
            _ancestralVariance[e] = elfVariation * elfVariation; // ElvenGenome.CreateFounder: sigma = variation
        }

        // Cavern lizard: relative genes inside +-CreatureGeneRange; variation from BioMutationRate (as the elf genome).
        for (int g = 0; g < GeneCount[(int)LineageSpecies.CavernLizard]; g++)
        {
            int c = (2 * MaxGenes) + g;
            float range = MathF.Max(0.0f, settings.CreatureGeneRange);
            _geneMin[c] = -range;
            _geneMax[c] = range;
            _ancestralMean[c] = 0.0f;
            _ancestralVariance[c] = settings.CreatureTraitVariation * settings.CreatureTraitVariation;
            _expressionBase[c] = 1.0f; // the report shows the factor on the spawn value
        }
        _creatureMutationVariance = settings.CreatureTraitVariation * settings.CreatureTraitVariation / 3.0f;

        _dormantJunkDnaMask = AtavisticGenomeState.CreateDefault().DormantJunkDnaMask;
        _mean = new float[_count * MaxGenes];
        _variance = new float[_count * MaxGenes];
        _optimum = new float[_count * MaxGenes];
        _atavismFrequency = new float[_count * AtavismLoci];
        _contactMigration = new float[_count * _count];
        _nextGenerationYear = new double[_count];
        _generations = new int[_count];
        _effectiveSize = new int[_count];
        _scratchMean = new float[MaxGenes];
        _scratchAtavism = new float[AtavismLoci];

        for (int i = 0; i < _count; i++)
        {
            _effectiveSize[i] = Math.Max(1, _specs[i].EffectiveSize);
            int s = (int)_specs[i].Species * MaxGenes;
            for (int g = 0; g < GeneCount[(int)_specs[i].Species]; g++)
            {
                _mean[(i * MaxGenes) + g] = _ancestralMean[s + g];
                _variance[(i * MaxGenes) + g] = _ancestralVariance[s + g];
                _optimum[(i * MaxGenes) + g] = ComputeOptimum(_specs[i].Species, g, _specs[i].Environment);
            }

            for (int j = 0; j < _count; j++)
            {
                if (i == j || _specs[i].Species != _specs[j].Species) continue;
                float dx = _specs[i].PositionX - _specs[j].PositionX;
                float dz = _specs[i].PositionZ - _specs[j].PositionZ;
                if ((dx * dx) + (dz * dz) <= settings.ContactDistanceM * settings.ContactDistanceM)
                {
                    _contactMigration[(i * _count) + j] = settings.MigrationRate;
                }
            }
        }

        // The migrant shares of one population cannot add up to more than the whole population.
        for (int i = 0; i < _count; i++)
        {
            float total = 0.0f;
            for (int j = 0; j < _count; j++) total += _contactMigration[(i * _count) + j];
            if (total > 1.0f)
            {
                for (int j = 0; j < _count; j++) _contactMigration[(i * _count) + j] /= total;
            }
        }
    }

    public int PopulationCount => _count;
    public LineageEvolutionSettings Settings => _settings;
    public double YearsEvolved { get; private set; }

    public LineagePopulationSpec GetSpec(int populationId) => _specs[populationId];
    public int GetGenerations(int populationId) => _generations[populationId];
    public int GetEffectiveSize(int populationId) => _effectiveSize[populationId];

    /// <summary>
    /// Sets the effective size of a population from now on (for example from the history of its realm). A small size
    /// is a genetic bottleneck: drift rises and variance falls. The minimum is 1.
    /// </summary>
    public void SetEffectiveSize(int populationId, int effectiveSize) => _effectiveSize[populationId] = Math.Max(1, effectiveSize);
    public float GetMean(int populationId, int gene) => _mean[(populationId * MaxGenes) + gene];
    public float GetVariance(int populationId, int gene) => _variance[(populationId * MaxGenes) + gene];
    public float GetOptimum(int populationId, int gene) => _optimum[(populationId * MaxGenes) + gene];
    public float GetAncestralMean(LineageSpecies species, int gene) => _ancestralMean[((int)species * MaxGenes) + gene];
    public float GetGeneMin(LineageSpecies species, int gene) => _geneMin[((int)species * MaxGenes) + gene];
    public float GetGeneMax(LineageSpecies species, int gene) => _geneMax[((int)species * MaxGenes) + gene];
    public float GetAtavismFrequency(int populationId, int locus) => _atavismFrequency[(populationId * AtavismLoci) + locus];
    public bool AreInContact(int a, int b) => _contactMigration[(a * _count) + b] > 0.0f;

    /// <summary>Trait value that a gene value expresses (elf genes: slider x (1 + gene); dwarf genes: the gene).</summary>
    public float ExpressTrait(LineageSpecies species, int gene, float geneValue)
    {
        float b = _expressionBase[((int)species * MaxGenes) + gene];
        return b > 0.0f ? b * (1.0f + geneValue) : geneValue;
    }

    /// <summary>Years between two generations of a population, from the lifespan of its species.</summary>
    public float GenerationYears(int populationId)
    {
        float lifespan = _specs[populationId].Species switch
        {
            LineageSpecies.Dwarf => _settings.DwarfLifespanYears,
            LineageSpecies.Elf => _elfLifespanDefinition.Clamp(_elfLifespanYears * (1.0f + _mean[(populationId * MaxGenes) + 4])), // gene 4 = LongevityGene
            _ => _settings.CreatureLifespanYears
        };
        return MathF.Max(1.0f, lifespan * _settings.GenerationLifespanFraction);
    }

    /// <summary>
    /// Advances every population by <paramref name="years"/>. Each population steps a generation when its own
    /// generation time has passed, so gene flow always reads the current state of the neighbours.
    /// Zero heap allocation.
    /// </summary>
    public void EvolveYears(double years)
    {
        if (_count == 0 || years <= 0.0) return;
        double end = YearsEvolved + years;
        for (int i = 0; i < _count; i++)
        {
            if (_nextGenerationYear[i] <= 0.0) _nextGenerationYear[i] = GenerationYears(i);
        }

        while (true)
        {
            int next = -1;
            double nextYear = double.MaxValue;
            for (int i = 0; i < _count; i++)
            {
                if (_nextGenerationYear[i] < nextYear)
                {
                    nextYear = _nextGenerationYear[i];
                    next = i;
                }
            }
            if (next < 0 || nextYear > end) break;
            StepGeneration(next);
            _nextGenerationYear[next] += GenerationYears(next);
        }

        YearsEvolved = end;
    }

    /// <summary>One generation of one population. Zero heap allocation.</summary>
    public void StepGeneration(int populationId)
    {
        int i = populationId;
        LineagePopulationSpec spec = _specs[i];
        int s = (int)spec.Species * MaxGenes;
        float n = _effectiveSize[i];
        ulong prng = ElvenGenome.Mix(_worldSeed ^ DriftSalt, ((ulong)(uint)i << 32) | (uint)_generations[i]);

        // Gene flow reads the neighbours before this population changes.
        float stay = 1.0f;
        for (int g = 0; g < MaxGenes; g++) _scratchMean[g] = 0.0f;
        for (int l = 0; l < AtavismLoci; l++) _scratchAtavism[l] = 0.0f;
        for (int j = 0; j < _count; j++)
        {
            float m = _contactMigration[(i * _count) + j];
            if (m <= 0.0f) continue;
            stay -= m;
            for (int g = 0; g < MaxGenes; g++) _scratchMean[g] += m * _mean[(j * MaxGenes) + g];
            for (int l = 0; l < AtavismLoci; l++) _scratchAtavism[l] += m * _atavismFrequency[(j * AtavismLoci) + l];
        }

        float mutationVariance = spec.Species switch
        {
            LineageSpecies.Dwarf => DwarfMutationVariance(_mean[(i * MaxGenes) + 9], 1.0f), // gene 9 = MutationRate
            LineageSpecies.Elf => _elfMutationVariance,
            _ => _creatureMutationVariance
        };

        int geneCount = GeneCount[(int)spec.Species];
        for (int g = 0; g < geneCount; g++)
        {
            int k = (i * MaxGenes) + g;
            float min = _geneMin[s + g];
            float max = _geneMax[s + g];
            float range = MathF.Max(max - min, 1e-6f);
            float mean = _mean[k];
            float v = _variance[k];

            // 1. Gaussian stabilising selection: w(z) = exp(-(z - theta)^2 / (2 w^2)), 1 / w^2 = strength / (width x range)^2.
            float width = MathF.Max(_settings.SelectionWidth, 1e-3f) * range;
            float kSel = MathF.Max(0.0f, _settings.SelectionStrength) / (width * width);
            float response = v * kSel / (1.0f + (v * kSel));
            mean += response * (_optimum[k] - mean);
            v /= 1.0f + (v * kSel);

            // 2. Recombination blend keeps 2/3 of the variance; mutation adds the genome's own variance.
            float vm = spec.Species == LineageSpecies.Dwarf ? mutationVariance * range * range : mutationVariance;
            v = (v * RecombinationVarianceRetained) + vm;

            // 3. Gene flow (island model): migrants pull the mean and add the variance between the populations.
            if (stay < 1.0f)
            {
                float mixed = (stay * mean) + _scratchMean[g];
                float between = 0.0f;
                for (int j = 0; j < _count; j++)
                {
                    float m = _contactMigration[(i * _count) + j];
                    if (m <= 0.0f) continue;
                    float d = _mean[(j * MaxGenes) + g] - mixed;
                    between += m * d * d;
                }
                v += between + (stay * (mean - mixed) * (mean - mixed));
                mean = mixed;
            }

            // 4. Drift: the mean of N parents has sampling variance V / N; the variance loses 1 / (2N) each generation.
            mean += MathF.Sqrt(MathF.Max(v, 0.0f) / n) * NextGaussian(ref prng);
            v *= 1.0f - (0.5f / n);

            _mean[k] = Math.Clamp(mean, min, max);
            float halfRange = 0.5f * range;
            _variance[k] = Math.Clamp(v, 0.0f, halfRange * halfRange);
        }

        // Atavisms: reactivation of dormant junk DNA, a cost for the throwback, gene flow, and binomial drift.
        float mu = MathF.Max(0.0f, _settings.AtavismReactivationRate);
        float cost = Math.Clamp(_settings.AtavismCost, 0.0f, 0.99f);
        for (int l = 0; l < AtavismLoci; l++)
        {
            int k = (i * AtavismLoci) + l;
            float p = _atavismFrequency[k];
            if ((_dormantJunkDnaMask & (1UL << l)) != 0) p += mu * (1.0f - p);
            p -= cost * p * (1.0f - p) / (1.0f - (cost * p));
            if (stay < 1.0f) p = (stay * p) + _scratchAtavism[l];
            p += MathF.Sqrt(MathF.Max(p * (1.0f - p), 0.0f) / (2.0f * n)) * NextGaussian(ref prng);
            _atavismFrequency[k] = Math.Clamp(p, 0.0f, 1.0f);
        }

        _generations[i]++;
    }

    /// <summary>
    /// Draws one individual from the evolved distribution of a population. Deterministic for the same world seed,
    /// population and individual seed. Each gene stays inside the legal range of its genome.
    /// </summary>
    public LineageIndividual SampleIndividualGenome(int populationId, ulong individualSeed)
    {
        LineagePopulationSpec spec = _specs[populationId];
        int s = (int)spec.Species * MaxGenes;
        ulong prng = ElvenGenome.Mix(_worldSeed ^ SampleSalt ^ individualSeed, (ulong)(uint)populationId);
        var individual = new LineageIndividual
        {
            Species = spec.Species,
            Generation = (uint)_generations[populationId],
            Atavisms = AtavisticGenomeState.CreateDefault(_dormantJunkDnaMask)
        };

        for (int g = 0; g < GeneCount[(int)spec.Species]; g++)
        {
            int k = (populationId * MaxGenes) + g;
            float value = _mean[k] + (MathF.Sqrt(_variance[k]) * NextGaussian(ref prng));
            individual.Genes[g] = Math.Clamp(value, _geneMin[s + g], _geneMax[s + g]);
        }

        for (int l = 0; l < AtavismLoci; l++)
        {
            if (ElvenGenome.NextFloat01(ref prng) < _atavismFrequency[(populationId * AtavismLoci) + l])
            {
                individual.Atavisms.UnsilenceTrait((AtavisticPhenotypeFlags)(1UL << l));
            }
        }

        individual.LineageHash = ElvenGenome.NextPrng(ref prng);
        return individual;
    }

    /// <summary>Draws an elf from an elf population as an <see cref="ElvenGenome"/>. The lineage hash is the individual seed.</summary>
    public ElvenGenome SampleElvenGenome(int populationId, ulong individualSeed)
    {
        if (_specs[populationId].Species != LineageSpecies.Elf)
        {
            throw new ArgumentException($"Population {populationId} ('{_specs[populationId].Name}') is not an elf population. Use an elf population id.", nameof(populationId));
        }

        LineageIndividual x = SampleIndividualGenome(populationId, individualSeed);
        return new ElvenGenome
        {
            StatureGene = x.Genes[0],
            BuildGene = x.Genes[1],
            LegGene = x.Genes[2],
            GripGene = x.Genes[3],
            LongevityGene = x.Genes[4],
            CanopyGene = x.Genes[5],
            SkyGene = x.Genes[6],
            VigilanceGene = x.Genes[7],
            GriefGene = x.Genes[8],
            SongGene = x.Genes[9],
            LineageHash = individualSeed,
            Generation = x.Generation
        };
    }

    /// <summary>Draws a dwarf from a dwarf population as a <see cref="DwarfGenome"/>.</summary>
    public DwarfGenome SampleDwarfGenome(int populationId, ulong individualSeed)
    {
        if (_specs[populationId].Species != LineageSpecies.Dwarf)
        {
            throw new ArgumentException($"Population {populationId} ('{_specs[populationId].Name}') is not a dwarf population. Use a dwarf population id.", nameof(populationId));
        }

        LineageIndividual x = SampleIndividualGenome(populationId, individualSeed);
        DwarfGenome genome = DwarfGenome.CreateDefault(x.LineageHash);
        genome.PainSensitivity = x.Genes[0];
        genome.MetabolicRate = x.Genes[1];
        genome.CaloricEfficiency = x.Genes[2];
        genome.ThermalToleranceWidth = x.Genes[3];
        genome.SocialMimicryDrive = x.Genes[4];
        genome.ConformityWeight = x.Genes[5];
        genome.TeachingWillingness = x.Genes[6];
        genome.TeachingJoyBonus = x.Genes[7];
        genome.TeachingCooldownTicks = x.Genes[8];
        genome.MutationRate = x.Genes[9];
        genome.GenerationIndex = x.Generation;
        return genome;
    }

    private float ComputeOptimum(LineageSpecies species, int gene, in LineageEnvironment env)
    {
        float cold = Math.Clamp((_settings.NeutralTemperatureK - env.TemperatureK) / MathF.Max(_settings.TemperatureSpanK, 1e-3f), -1.0f, 1.0f);
        float stress = MathF.Abs(cold);
        float altitude = Math.Clamp(env.AltitudeM / MathF.Max(_settings.AltitudeSpanM, 1e-3f), 0.0f, 1.0f);
        float hazard = Math.Clamp(env.HazardFrequency01, 0.0f, 1.0f);
        float food = (2.0f * Math.Clamp(env.FoodRichness01, 0.0f, 1.0f)) - 1.0f;

        sbyte[] sign = species switch
        {
            LineageSpecies.Dwarf => DwarfOptimumSigns,
            LineageSpecies.Elf => ElfOptimumSigns,
            _ => LizardOptimumSigns
        };
        int o = gene * EnvironmentTerms;
        float push = (sign[o] * _settings.TemperatureWeight * cold)
                   + (sign[o + 1] * _settings.TemperatureWeight * stress)
                   + (sign[o + 2] * _settings.AltitudeWeight * altitude)
                   + (sign[o + 3] * _settings.HazardWeight * hazard)
                   + (sign[o + 4] * _settings.FoodWeight * food);

        int s = ((int)species * MaxGenes) + gene;
        float range = _geneMax[s] - _geneMin[s];
        return Math.Clamp(_ancestralMean[s] + (push * _settings.OptimumShift * range), _geneMin[s], _geneMax[s]);
    }

    /// <summary>Per-generation mutation variance of a DwarfGenome gene, as a fraction of range squared.</summary>
    private static float DwarfMutationVariance(float mutationRate, float range)
    {
        float sigma = Math.Clamp(mutationRate, 0.005f, 0.20f) * range * DwarfMutationSigmaPerRange; // clamp of DwarfGenome.Recombine
        return sigma * sigma;
    }

    private static void ReadDwarfGenes(in DwarfGenome d, out LineageGeneVector genes)
    {
        genes = default;
        genes[0] = d.PainSensitivity;
        genes[1] = d.MetabolicRate;
        genes[2] = d.CaloricEfficiency;
        genes[3] = d.ThermalToleranceWidth;
        genes[4] = d.SocialMimicryDrive;
        genes[5] = d.ConformityWeight;
        genes[6] = d.TeachingWillingness;
        genes[7] = d.TeachingJoyBonus;
        genes[8] = d.TeachingCooldownTicks;
        genes[9] = d.MutationRate;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float NextGaussian(ref ulong state)
    {
        // Box-Muller transform on the SplitMix64 stream of ElvenGenome.
        float u1 = MathF.Max(float.Epsilon, ElvenGenome.NextFloat01(ref state));
        float u2 = ElvenGenome.NextFloat01(ref state);
        return MathF.Sqrt(-2.0f * MathF.Log(u1)) * MathF.Cos(2.0f * MathF.PI * u2);
    }
}
