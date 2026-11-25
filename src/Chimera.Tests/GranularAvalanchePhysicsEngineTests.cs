// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: GranularAvalanchePhysicsEngineTests.cs
// Purpose: Unit and performance regression tests for GranularAvalanchePhysicsEngine.
//          Verifies Mohr-Coulomb angle of repose, particulate mass conservation,
//          kinetic impact forces, and 0-byte steady-state GC allocation.
// ============================================================================

using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests
{
    public sealed class GranularAvalanchePhysicsEngineTests
    {
        [Fact]
        public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
        {
            Assert.Equal(24, Marshal.SizeOf<GranularCellState>());
            Assert.Equal(16, Marshal.SizeOf<AvalancheTelemetry>());
            Assert.Equal(24, Marshal.SizeOf<TalusSlopeApronDescriptor>());
        }

        [Fact]
        public void AngleOfRepose_EnforcesCriticalSlopeThreshold()
        {
            // Internal friction angle 35 deg -> tan(35 deg) ~ 0.7002m
            float critDelta = GranularAvalanchePhysicsEngine.CalculateCriticalReposeElevationDelta(35.0f, 1.0f);
            Assert.InRange(critDelta, 0.699f, 0.702f);

            // Sub-critical slope (0.5m delta < 0.70m): stable, no sliding
            var cellA = new GranularCellState { GranularVolumeM3 = 1.0f, SurfaceElevationMeters = 10.5f, InternalFrictionDeg = 35.0f };
            var cellB = new GranularCellState { GranularVolumeM3 = 0.5f, SurfaceElevationMeters = 10.0f, InternalFrictionDeg = 35.0f };

            GranularAvalanchePhysicsEngine.StepPairwiseAvalanche(
                ref cellA,
                ref cellB,
                1.0f,
                1.0f / 60.0f,
                out float volTransferred,
                out float impactN);

            Assert.Equal(0.0f, volTransferred);
            Assert.Equal(0.0f, impactN);
        }

        [Fact]
        public void MassConservation_StrictParticulateVolumePreservedDuringCascade()
        {
            Span<GranularCellState> slope = stackalloc GranularCellState[5];

            // Cell 0 has a tall 6.0m over-steepened pile of blasted rock rubble (InternalFriction = 40 deg)
            slope[0] = new GranularCellState { GranularVolumeM3 = 6.0f, SurfaceElevationMeters = 16.0f, InternalFrictionDeg = 40.0f };
            for (int i = 1; i < 5; i++)
            {
                slope[i] = new GranularCellState { GranularVolumeM3 = 0.0f, SurfaceElevationMeters = 10.0f, InternalFrictionDeg = 40.0f };
            }

            float initialTotalVolume = 0.0f;
            for (int i = 0; i < slope.Length; i++)
            {
                initialTotalVolume += slope[i].GranularVolumeM3;
            }

            Span<TalusSlopeApronDescriptor> aprons = stackalloc TalusSlopeApronDescriptor[2];

            // Simulate multi-tick cascade
            for (int tick = 0; tick < 30; tick++)
            {
                GranularAvalanchePhysicsEngine.SimulateGranularCascade(
                    slope,
                    1.0f / 60.0f,
                    aprons,
                    out _,
                    out _);
            }

            float finalTotalVolume = 0.0f;
            for (int i = 0; i < slope.Length; i++)
            {
                finalTotalVolume += slope[i].GranularVolumeM3;
            }

            // Strict mass conservation: volume before equals volume after
            Assert.Equal(initialTotalVolume, finalTotalVolume, precision: 5);
            Assert.True(slope[1].GranularVolumeM3 > 0.0f, "Debris must have slumped downhill");
        }

        [Fact]
        public void DynamicAvalanche_GeneratesKineticImpactForce()
        {
            var topCell = new GranularCellState
            {
                GranularVolumeM3 = 3.0f,
                SurfaceElevationMeters = 14.0f, // 4m vertical cliff
                InternalFrictionDeg = 32.0f
            };

            var bottomCell = new GranularCellState
            {
                GranularVolumeM3 = 0.0f,
                SurfaceElevationMeters = 10.0f,
                InternalFrictionDeg = 32.0f
            };

            GranularAvalanchePhysicsEngine.StepPairwiseAvalanche(
                ref topCell,
                ref bottomCell,
                1.0f,
                1.0f / 60.0f,
                out float transferred,
                out float forceN);

            Assert.True(transferred > 0.0f);
            Assert.True(forceN > 100.0f, "Sliding debris must deliver kinetic impact force");
            Assert.True(bottomCell.IsInMotion == 1);
        }

        [Fact]
        public void GranularSimulation_AllocatesZeroBytesGC_AcrossDiscreteTicks()
        {
            Span<GranularCellState> slope = stackalloc GranularCellState[8];
            for (int i = 0; i < slope.Length; i++)
            {
                slope[i] = new GranularCellState
                {
                    GranularVolumeM3 = 2.0f,
                    SurfaceElevationMeters = 20.0f - (i * 0.8f),
                    InternalFrictionDeg = 35.0f
                };
            }

            Span<TalusSlopeApronDescriptor> aprons = stackalloc TalusSlopeApronDescriptor[4];

            // Warm up / JIT
            for (int i = 0; i < 50; i++)
            {
                GranularAvalanchePhysicsEngine.SimulateGranularCascade(slope, 1.0f / 60.0f, aprons, out _, out _);
            }

            long startAlloc = GC.GetAllocatedBytesForCurrentThread();

            for (int tick = 0; tick < 1000; tick++)
            {
                GranularAvalanchePhysicsEngine.SimulateGranularCascade(slope, 1.0f / 60.0f, aprons, out _, out _);
            }

            long endAlloc = GC.GetAllocatedBytesForCurrentThread();
            long delta = endAlloc - startAlloc;

            Assert.Equal(0L, delta);
        }
    }
}
