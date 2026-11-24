using System;
using Chimera.Core.Common;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Voxels;
using Chimera.Staging.HypergraphGenetics;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Steady-State Heap Allocation Benchmark Guard for Staging Modules (chimera-benchmark-guard).
/// Automates 0-byte GC delta verification across discrete tick loops, ensuring strict compliance
/// with Data-Oriented Design (DoD) invariants before staging code merges into Chimera.Core.
/// </summary>
public class StagingSteadyStateAllocationBenchmarkTests
{
    [Fact]
    public void Benchmark_HypergraphGenetics_ZeroGcAlloc_DuringMultiGenerationDrift()
    {
        var sim = CavernGeneticDriftSimulator.Create(
            SpeciesArchetype.Dwarf,
            initialCount: 32,
            seed: 0x03249654F4F44954UL,
            ambientRadiation: 0.15f,
            mutagenicSilt: 0.25f,
            ambientTempK: 295.0f);

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            sim.StepGeneration();
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        // 50 generation steps of tournament selection and recombination
        for (int i = 0; i < 50; i++)
        {
            sim.StepGeneration();
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
    }

    [Fact]
    public void Benchmark_RimWorldPsychology_ZeroGcAlloc_DuringAlchemicalPharmacokinetics()
    {
        var state = Chimera.Staging.RimWorldPsychology.Fantasy.PawnAlchemicalState.CreateClean();
        Chimera.Staging.RimWorldPsychology.Fantasy.AlchemicalPharmacokineticsEngine.IngestDose(
            ref state, 
            Chimera.Staging.RimWorldPsychology.Fantasy.FantasySubstanceKind.BerserkerDraught, 
            doseStrength: 0.85f, 
            currentTick: 100);

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            Chimera.Staging.RimWorldPsychology.Fantasy.AlchemicalPharmacokineticsEngine.Step(ref state, 1.0f / 60.0f);
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        // 1,000 discrete 60Hz ticks
        for (int i = 0; i < 1000; i++)
        {
            Chimera.Staging.RimWorldPsychology.Fantasy.AlchemicalPharmacokineticsEngine.Step(ref state, 1.0f / 60.0f);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
        Assert.True(state.TissueConcentration > 0.0f);
    }

    [Fact]
    public void Benchmark_ContinuousSliderBank_ZeroGcAlloc_AcrossContinuousMutations()
    {
        var bank = new ContinuousParameterBank();

        // Warm up
        for (int i = 0; i < 50; i++)
        {
            bank.SetSliderValue(SliderId.MaterialDensity, 2700.0f + i);
            _ = bank.GetSliderValue(SliderId.MaterialDensity);
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        // 1,000 continuous slider reads and mutations
        for (int i = 0; i < 1000; i++)
        {
            bank.SetSliderValue(SliderId.MaterialDensity, 2700.0f + (i & 0xF));
            float val = bank.GetSliderValue(SliderId.MaterialDensity);
            Assert.True(val > 0.0f);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
    }
}
