// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: AcousticWaveSimulationTests.cs
// Purpose: Unit and invariant tests for VolumetricAcousticWaveEngine in Chimera.Core.
// ============================================================================

using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Acoustics;
using Xunit;

namespace Chimera.Tests;

public sealed class AcousticWaveSimulationTests
{
    [Fact]
    public unsafe void AcousticCellState_StructLayout_IsExpectedSizeAndBlittable()
    {
        Assert.Equal(16, sizeof(AcousticCellState));
        Assert.Equal(16, Marshal.SizeOf<AcousticCellState>());
    }

    [Fact]
    public void AcousticWave_PropagatesThroughOpenAir()
    {
        var engine = new VolumetricAcousticWaveEngine(16, 8, 8, cellSizeMeters: 1.0f);

        // Inject initial acoustic impulse at x=2
        engine.InjectImpulse(x: 2, y: 4, z: 4, amplitudePa: 50.0f);

        // Step simulation for 12 time steps (dt = 0.001s)
        for (int i = 0; i < 12; i++)
        {
            engine.StepSimulation(dtSeconds: 0.001f);
        }

        // Listener at x=6, y=4, z=4 should detect significant acoustic pressure
        engine.SampleListener(
            listenerX: 6, listenerY: 4, listenerZ: 4,
            sourceX: 2, sourceY: 4, sourceZ: 4,
            out var sample);

        Assert.True(sample.PerceivedAmplitudeRms > 0.01f, "Wave should propagate across open air corridor");
        Assert.True(sample.PerceivedDecibelsSpl > 40.0f, "SPL should register sound above ambient noise");
        Assert.Equal(0f, sample.OcclusionFactor); // Line of sight open
    }

    [Fact]
    public void AcousticWave_SolidStoneWall_AttenuatesPressureAndOccludesSound()
    {
        var engineOpen = new VolumetricAcousticWaveEngine(16, 8, 8, cellSizeMeters: 1.0f);
        var engineWalled = new VolumetricAcousticWaveEngine(16, 8, 8, cellSizeMeters: 1.0f);

        // Build solid granite wall at x=4 across the room in engineWalled
        for (int y = 0; y < 8; y++)
        {
            for (int z = 0; z < 8; z++)
            {
                engineWalled.SetSolidObstacle(x: 4, y: y, z: z, mediumType: 1, absorptionCoeff: 0.02f, materialId: 10);
            }
        }

        // Inject identical 100 Pa impulse at x=2
        engineOpen.InjectImpulse(x: 2, y: 4, z: 4, amplitudePa: 100.0f);
        engineWalled.InjectImpulse(x: 2, y: 4, z: 4, amplitudePa: 100.0f);

        for (int i = 0; i < 15; i++)
        {
            engineOpen.StepSimulation(dtSeconds: 0.001f);
            engineWalled.StepSimulation(dtSeconds: 0.001f);
        }

        engineOpen.SampleListener(listenerX: 7, listenerY: 4, listenerZ: 4, sourceX: 2, sourceY: 4, sourceZ: 4, out var sampleOpen);
        engineWalled.SampleListener(listenerX: 7, listenerY: 4, listenerZ: 4, sourceX: 2, sourceY: 4, sourceZ: 4, out var sampleWalled);

        Assert.True(sampleWalled.OcclusionFactor > 0.5f, "Stone wall must register high acoustic occlusion factor");
        Assert.True(sampleWalled.PerceivedAmplitudeRms < sampleOpen.PerceivedAmplitudeRms * 0.20f,
            $"Walled pressure ({sampleWalled.PerceivedAmplitudeRms}) should be < 20% of open pressure ({sampleOpen.PerceivedAmplitudeRms})");
    }

    [Fact]
    public void AcousticWaveEngine_SteadyStateExecution_ZeroAllocations()
    {
        var engine = new VolumetricAcousticWaveEngine(12, 6, 6, cellSizeMeters: 1.0f);
        engine.InjectImpulse(3, 3, 3, 20.0f);

        // Warm up JIT
        engine.StepSimulation(0.001f);
        engine.SampleListener(5, 3, 3, 3, 3, 3, out _);

        long memBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            engine.StepSimulation(0.001f);
            engine.SampleListener(5, 3, 3, 3, 3, 3, out _);
        }

        long memAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, memAfter - memBefore);
    }
}
