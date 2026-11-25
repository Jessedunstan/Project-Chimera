// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: SubterraneanAcousticResonanceEngineTests.cs
// Purpose: Unit and performance regression tests for SubterraneanAcousticResonanceEngine.
//          Verifies Sabine reverberation (RT60), Helmholtz cavity frequencies,
//          echo delays, and 0-byte steady-state GC allocation across 60Hz loops.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests
{
    public sealed class SubterraneanAcousticResonanceEngineTests
    {
        [Fact]
        public void Acoustics_CalculatesSabineReverberationTimeCorrectly()
        {
            // V = 1000 m³, A = 500 m², alpha = 0.02 (granite rock)
            // Total absorption = 500 * 0.02 = 10
            // RT60 = 0.161 * 1000 / 10 = 16.1 s
            float rt60 = SubterraneanAcousticResonanceEngine.CalculateSabineRt60(1000.0f, 500.0f, 0.02f);
            Assert.Equal(16.1f, rt60, 1);
        }

        [Fact]
        public void Acoustics_CalculatesHelmholtzCavityFrequencyCorrectly()
        {
            // Throat S = 4 m², V = 800 m³, neck L = 3 m
            float freq = SubterraneanAcousticResonanceEngine.CalculateHelmholtzFrequency(4.0f, 800.0f, 3.0f);
            Assert.True(freq > 1.0f);
            Assert.True(freq < 50.0f); // Subterranean infrasound / low-frequency boom
        }

        [Fact]
        public void Acoustics_CalculatesEchoDelayCorrectly()
        {
            var chamber = SubterraneanAcousticResonanceEngine.CreateChamber(
                new Vector3(0f, 0f, 0f),
                volumeM3: 1500.0f,
                boundaryAreaM2: 800.0f,
                nearestWallDistanceM: 34.32f); // 34.32m -> 2 * 34.32 / 343.2 = 0.200s = 200ms

            Assert.Equal(200.0f, chamber.EchoDelayMs, 0);
        }

        [Fact]
        public void Acoustics_StructPackingAndPurityInvariant()
        {
            int structSize = Marshal.SizeOf<SubterraneanAcousticResonanceState>();
            Assert.Equal(44, structSize);
        }

        [Fact]
        public void Acoustics_ZeroSteadyStateHeapAllocation_Across1000Ticks()
        {
            var chamber = SubterraneanAcousticResonanceEngine.CreateChamber(
                new Vector3(10f, 10f, 10f),
                volumeM3: 1200.0f,
                boundaryAreaM2: 700.0f);

            // Warm up
            for (int i = 0; i < 50; i++)
            {
                SubterraneanAcousticResonanceEngine.StepAcousticKinetics(ref chamber, 75.0f);
            }

            long startAlloc = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 1000; i++)
            {
                SubterraneanAcousticResonanceEngine.StepAcousticKinetics(ref chamber, 75.0f);
            }

            long endAlloc = GC.GetAllocatedBytesForCurrentThread();
            long delta = endAlloc - startAlloc;

            Assert.Equal(0L, delta);
            Assert.True(chamber.IsResonating == 1);
        }
    }
}
