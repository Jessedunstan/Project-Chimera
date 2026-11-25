// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: DwarvenGearAssemblyEngineTests.cs
// Purpose: Unit and performance regression tests for DwarvenGearAssemblyEngine.
//          Verifies gear reduction kinetics, torque transmission, clutch isolation,
//          axle torsional stress, and 0-byte steady-state GC allocation.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Mechanisms;
using Xunit;

namespace Chimera.Tests
{
    public sealed class DwarvenGearAssemblyEngineTests
    {
        [Fact]
        public void GearAssembly_EvaluatesTorqueAndSpeedRatiosCorrectly()
        {
            var assembly = DwarvenGearAssemblyEngine.CreateAssembly(
                new Vector3(10f, 5f, 10f),
                gearRatio: 2.5f,
                material: MaterialId.MetalBronze,
                axleDiameterM: 0.05f,
                efficiency: 0.98f,
                startEngaged: true);

            DwarvenGearAssemblyEngine.StepGearKinetics(ref assembly, 120.0f, 350.0f);

            // Output RPM should be 120 / 2.5 = 48.0 RPM
            Assert.Equal(48.0f, assembly.OutputRpm, 2);

            // Output Torque should be 350 * 2.5 * 0.98 = 857.5 N·m
            Assert.Equal(857.5f, assembly.OutputTorqueNm, 2);

            Assert.True(assembly.IsRotating);
            Assert.True(assembly.FrictionalLossWatts > 0.0f);
        }

        [Fact]
        public void GearAssembly_DisengagedClutch_IsolatesDownstreamOutput()
        {
            var assembly = DwarvenGearAssemblyEngine.CreateAssembly(
                new Vector3(10f, 5f, 10f),
                gearRatio: 2.0f,
                startEngaged: true);

            DwarvenGearAssemblyEngine.StepGearKinetics(ref assembly, 100.0f, 200.0f);
            Assert.True(assembly.OutputRpm > 0.0f);

            // Toggle clutch dog to disengaged
            DwarvenGearAssemblyEngine.ToggleClutch(ref assembly);
            Assert.False(assembly.IsEngaged);

            DwarvenGearAssemblyEngine.StepGearKinetics(ref assembly, 100.0f, 200.0f);
            Assert.Equal(0.0f, assembly.OutputRpm);
            Assert.Equal(0.0f, assembly.OutputTorqueNm);
            Assert.Equal(0.0f, assembly.FrictionalLossWatts);
            Assert.Equal(0.0f, assembly.TorsionalStressPa);
        }

        [Fact]
        public void GearAssembly_CalculatesAxleTorsionalStressAndSafetyFactor()
        {
            var assembly = DwarvenGearAssemblyEngine.CreateAssembly(
                new Vector3(10f, 5f, 10f),
                gearRatio: 3.0f,
                material: MaterialId.MetalBronze,
                axleDiameterM: 0.04f, // 40mm shaft
                efficiency: 0.96f,
                startEngaged: true);

            DwarvenGearAssemblyEngine.StepGearKinetics(ref assembly, 80.0f, 500.0f);

            // Torque = 500 * 3.0 * 0.96 = 1440 N·m
            Assert.Equal(1440.0f, assembly.OutputTorqueNm, 1);
            Assert.True(assembly.TorsionalStressPa > 0.0f);

            float safetyFactor = DwarvenGearAssemblyEngine.CalculateAxleSafetyFactor(in assembly);
            Assert.True(safetyFactor > 0.0f);
            Assert.True(safetyFactor < 999.0f);
        }

        [Fact]
        public void GearAssembly_StructPackingAndPurityInvariant()
        {
            // Verify blittable unmanaged struct size matches expected Pack = 4 layout (52 bytes)
            int structSize = Marshal.SizeOf<DwarvenGearAssemblyState>();
            Assert.Equal(52, structSize);
        }

        [Fact]
        public void GearAssembly_ZeroSteadyStateHeapAllocation_Across1000Ticks()
        {
            var assembly = DwarvenGearAssemblyEngine.CreateAssembly(
                new Vector3(0f, 0f, 0f),
                gearRatio: 2.5f,
                efficiency: 0.98f,
                startEngaged: true);

            // Warm up
            for (int i = 0; i < 50; i++)
            {
                DwarvenGearAssemblyEngine.StepGearKinetics(ref assembly, 120.0f, 300.0f);
            }

            long startAlloc = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 1000; i++)
            {
                DwarvenGearAssemblyEngine.StepGearKinetics(ref assembly, 120.0f, 300.0f);
            }

            long endAlloc = GC.GetAllocatedBytesForCurrentThread();
            long delta = endAlloc - startAlloc;

            Assert.Equal(0L, delta);
            Assert.True(assembly.OutputTorqueNm > 0.0f);
        }
    }
}
