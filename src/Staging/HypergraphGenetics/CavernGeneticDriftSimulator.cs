using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.HypergraphGenetics;

/// <summary>
/// Unmanaged 0-allocation isolated cavern genetic drift simulation.
/// Tracks a fixed-capacity population of genomes across successive generations in isolated cavern micro-environments,
/// demonstrating organic speciation, trait fixation, and allopatric divergence without random white-noise teleports.
/// Strictly unmanaged arrays / spans, 0-byte GC allocations in steady-state (Law I, Law V, Law XI).
/// </summary>
public unsafe struct CavernGeneticDriftSimulator
{
    public const int MaxPopulationCapacity = 128;

    public fixed byte RawGenomes[MaxPopulationCapacity * 64]; // Fixed buffer for 128 x 64B MultiSpeciesGenome
    public fixed byte RawNextGen[MaxPopulationCapacity * 64];  // Scratch buffer for next generation
    public int CurrentPopulationCount;
    public ulong SimulationTick;
    public ulong SimulationSeed;
    public SpeciesArchetype PrimarySpecies;

    public float CavernAmbientRadiationGray;
    public float CavernMutagenicSiltDensity;
    public float CavernAmbientTemperatureKelvin;

    public static CavernGeneticDriftSimulator Create(
        SpeciesArchetype species,
        int initialCount,
        ulong seed = 1337UL,
        float ambientRadiation = 0.0f,
        float mutagenicSilt = 0.0f,
        float ambientTempK = 293.15f)
    {
        var sim = new CavernGeneticDriftSimulator
        {
            CurrentPopulationCount = Math.Clamp(initialCount, 2, MaxPopulationCapacity),
            SimulationTick = 0,
            SimulationSeed = seed,
            PrimarySpecies = species,
            CavernAmbientRadiationGray = ambientRadiation,
            CavernMutagenicSiltDensity = mutagenicSilt,
            CavernAmbientTemperatureKelvin = ambientTempK
        };

        MultiSpeciesGenome* genomes = (MultiSpeciesGenome*)sim.RawGenomes;
        for (int i = 0; i < sim.CurrentPopulationCount; i++)
        {
            ulong lineageSeed = seed ^ ((ulong)i * 0x9E3779B97F4A7C15UL);
            genomes[i] = MultiSpeciesGenome.CreateDefault(species, lineageSeed);
        }

        return sim;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MultiSpeciesGenome GetGenome(int index)
    {
        if (index < 0 || index >= CurrentPopulationCount)
            throw new IndexOutOfRangeException();

        fixed (byte* ptr = RawGenomes)
        {
            MultiSpeciesGenome* genomes = (MultiSpeciesGenome*)ptr;
            return genomes[index];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetGenome(int index, in MultiSpeciesGenome g)
    {
        if (index < 0 || index >= CurrentPopulationCount)
            throw new IndexOutOfRangeException();

        fixed (byte* ptr = RawGenomes)
        {
            MultiSpeciesGenome* genomes = (MultiSpeciesGenome*)ptr;
            genomes[index] = g;
        }
    }

    /// <summary>
    /// Executes one generation step across the isolated population.
    /// Incorporates:
    /// - Environmental fitness selection (caloric efficiency, thermal resistance, grip).
    /// - Tournament parent selection.
    /// - Deterministic meiosis under ambient radiation and mutagenic silt.
    /// - 0-byte steady-state GC allocation (in-place buffer swap).
    /// </summary>
    public void StepGeneration()
    {
        if (CurrentPopulationCount < 2)
            return;

        SimulationTick++;
        ulong prngState = SimulationSeed ^ (SimulationTick * 0xBF58476D1CE4E5B9UL);

        fixed (byte* currentPtr = RawGenomes)
        fixed (byte* nextPtr = RawNextGen)
        {
            MultiSpeciesGenome* currentGen = (MultiSpeciesGenome*)currentPtr;
            MultiSpeciesGenome* nextGen = (MultiSpeciesGenome*)nextPtr;

            // Tournament selection & reproduction for next generation
            for (int i = 0; i < CurrentPopulationCount; i++)
            {
                // Tournament 1: Pick best of 2 random candidates
                int c1 = (int)((NextPrng(ref prngState) >> 32) % (uint)CurrentPopulationCount);
                int c2 = (int)((NextPrng(ref prngState) >> 32) % (uint)CurrentPopulationCount);
                int parentAIdx = EvaluateFitness(in currentGen[c1]) >= EvaluateFitness(in currentGen[c2]) ? c1 : c2;

                // Tournament 2: Pick best of 2 random candidates
                int c3 = (int)((NextPrng(ref prngState) >> 32) % (uint)CurrentPopulationCount);
                int c4 = (int)((NextPrng(ref prngState) >> 32) % (uint)CurrentPopulationCount);
                int parentBIdx = EvaluateFitness(in currentGen[c3]) >= EvaluateFitness(in currentGen[c4]) ? c3 : c4;

                ulong stepSeed = NextPrng(ref prngState);
                nextGen[i] = MultiSpeciesGenome.Recombine(
                    in currentGen[parentAIdx],
                    in currentGen[parentBIdx],
                    stepSeed,
                    CavernAmbientRadiationGray,
                    CavernMutagenicSiltDensity,
                    CavernAmbientTemperatureKelvin);
            }

            // Copy nextGen to currentGen
            Unsafe.CopyBlock(currentPtr, nextPtr, (uint)(CurrentPopulationCount * sizeof(MultiSpeciesGenome)));
        }
    }

    /// <summary>
    /// Computes environmental fitness score based on adaptation to cavern conditions.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float EvaluateFitness(in MultiSpeciesGenome g)
    {
        float fitness = 1.0f;

        // Thermal tolerance matching:
        float tempDelta = MathF.Abs(293.15f - CavernAmbientTemperatureKelvin);
        if (tempDelta > 10.0f)
        {
            float requiredTolerance = tempDelta * 2.0f;
            fitness *= MathF.Min(2.0f, g.ThermalToleranceWidth / MathF.Max(20.0f, requiredTolerance));
        }

        // Caloric efficiency advantage in scarce cavern ecology
        fitness *= g.CaloricEfficiency;

        // High climbing grip rewarded in vertical cavern topography
        fitness *= (0.7f + (0.3f * g.PrehensileGripStrength));

        // Radiation penalty if not radio-resistant
        if (CavernAmbientRadiationGray > 0.5f && (g.Morphology & MorphologicalFlags.RadioresistantGuanineGlands) == 0)
        {
            fitness *= MathF.Max(0.2f, 1.0f - (CavernAmbientRadiationGray * 0.15f));
        }

        return fitness;
    }

    /// <summary>
    /// Computes phenotypic mean statistics across the active population.
    /// </summary>
    public readonly void ComputePopulationAverages(
        out float avgBoneDensity,
        out float avgOcularAcuity,
        out float avgPrehensileGrip,
        out float avgSensoryPitSensitivity,
        out int countBlindOcularPits,
        out int countPrehensileClaws)
    {
        avgBoneDensity = 0.0f;
        avgOcularAcuity = 0.0f;
        avgPrehensileGrip = 0.0f;
        avgSensoryPitSensitivity = 0.0f;
        countBlindOcularPits = 0;
        countPrehensileClaws = 0;

        if (CurrentPopulationCount <= 0)
            return;

        fixed (byte* ptr = RawGenomes)
        {
            MultiSpeciesGenome* genomes = (MultiSpeciesGenome*)ptr;
            for (int i = 0; i < CurrentPopulationCount; i++)
            {
                avgBoneDensity += genomes[i].BoneDensity;
                avgOcularAcuity += genomes[i].OcularAcuity;
                avgPrehensileGrip += genomes[i].PrehensileGripStrength;
                avgSensoryPitSensitivity += genomes[i].SensoryPitOrganSensitivity;

                if ((genomes[i].Morphology & MorphologicalFlags.AtrophiedBlindOcularPits) != 0)
                    countBlindOcularPits++;

                if ((genomes[i].Morphology & MorphologicalFlags.PrehensileClimbingDigits) != 0)
                    countPrehensileClaws++;
            }
        }

        float inv = 1.0f / CurrentPopulationCount;
        avgBoneDensity *= inv;
        avgOcularAcuity *= inv;
        avgPrehensileGrip *= inv;
        avgSensoryPitSensitivity *= inv;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong NextPrng(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
