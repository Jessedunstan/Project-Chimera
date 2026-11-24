// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: RunicMechanicalNetworkEngineTests.cs
// Purpose: Unit tests for Dwarven Runic Mechanical Networks:
//          Struct size, 0-byte GC delta, mass-threshold pressure plate triggering,
//          spring potential discharge, and lever actuation.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Mechanisms;
using Xunit;

namespace Chimera.Tests
{
    public sealed class RunicMechanicalNetworkEngineTests
    {
        [Fact]
        public void RunicMechanismDevice_MustBeUnmanagedBlittable_AndExact32Bytes()
        {
            int size = Marshal.SizeOf<RunicMechanismDevice>();
            Assert.Equal(32, size);
        }

        [Fact]
        public void PressurePlate_OnlyTriggers_WhenMassMeetsOrExceedsThreshold()
        {
            var plate = RunicMechanicalNetworkEngine.CreateDevice(
                new Vector3(5, 0, 5),
                MechanicalDeviceKind.PressurePlate,
                MaterialId.RockGranite,
                thresholdMassKg: 45.0f);

            // Light creature (8kg) does not trigger plate
            RunicMechanicalNetworkEngine.EvaluatePressurePlate(ref plate, 8.0f);
            Assert.Equal((byte)0, plate.IsTriggered);
            Assert.False(plate.IsTripped);

            // Dwarf colonist (70kg) triggers plate
            RunicMechanicalNetworkEngine.EvaluatePressurePlate(ref plate, 70.0f);
            Assert.Equal((byte)1, plate.IsTriggered);
            Assert.True(plate.IsTripped);
        }

        [Fact]
        public void SprungSpikeTrap_ReleasesSpringEnergy_AndCanBeRearmed()
        {
            var trap = RunicMechanicalNetworkEngine.CreateDevice(
                new Vector3(6, 0, 5),
                MechanicalDeviceKind.SprungSpikeTrap,
                MaterialId.MetalSteel);

            Assert.True(trap.IsArmed);
            Assert.True(trap.KineticSpringEnergyJoules > 2000.0f);

            // Trigger trap
            bool fired = RunicMechanicalNetworkEngine.TriggerSpikeTrap(ref trap, triggerSignal: true, out float impactJoules);
            Assert.True(fired);
            Assert.True(impactJoules > 2000.0f);
            Assert.False(trap.IsArmed);
            Assert.Equal(0.0f, trap.KineticSpringEnergyJoules);

            // Rearm trap
            RunicMechanicalNetworkEngine.RearmSpikeTrap(ref trap);
            Assert.True(trap.IsArmed);
            Assert.True(trap.KineticSpringEnergyJoules > 2000.0f);
        }

        [Fact]
        public void ToggleLever_InvertsEngagementState()
        {
            var lever = RunicMechanicalNetworkEngine.CreateDevice(
                new Vector3(4, 1, 5),
                MechanicalDeviceKind.LeverActuator,
                MaterialId.MetalBronze);

            Assert.Equal((byte)0, lever.IsEngaged);

            RunicMechanicalNetworkEngine.ToggleLever(ref lever);
            Assert.Equal((byte)1, lever.IsEngaged);

            RunicMechanicalNetworkEngine.ToggleLever(ref lever);
            Assert.Equal((byte)0, lever.IsEngaged);
        }

        [Fact]
        public void RunicMechanicalNetworkEngine_MustHaveZeroHeapAllocations_Across1000Ticks()
        {
            var plate = RunicMechanicalNetworkEngine.CreateDevice(
                new Vector3(0, 0, 0),
                MechanicalDeviceKind.PressurePlate,
                MaterialId.RockGranite);

            // Warm up JIT
            for (int i = 0; i < 50; i++)
            {
                RunicMechanicalNetworkEngine.EvaluatePressurePlate(ref plate, i % 2 == 0 ? 60.0f : 10.0f);
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 1000; i++)
            {
                RunicMechanicalNetworkEngine.EvaluatePressurePlate(ref plate, i % 2 == 0 ? 60.0f : 10.0f);
            }

            long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
            long delta = afterAlloc - beforeAlloc;

            Assert.Equal(0, delta);
        }
    }
}
