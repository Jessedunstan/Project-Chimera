// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: GeothermalSteamVentEngineTests.cs
// Purpose: Unit and performance regression tests for GeothermalSteamVentEngine.
//          Verifies choked nozzle mass flow, safety relief valve triggering,
//          turbine shaft power extraction, and 0-byte steady-state GC allocation.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Mechanisms;
using Xunit;

namespace Chimera.Tests
{
    public sealed class GeothermalSteamVentEngineTests
    {
        [Fact]
        public void SteamVent_EvaluatesChokedSonicFlowAndTurbineWork()
        {
            var vent = GeothermalSteamVentEngine.CreateVent(
                new Vector3(15f, 2f, 15f),
                initialPressureKPa: 1500.0f,
                temperatureKelvin: 480.0f,
                reliefThresholdKPa: 2200.0f,
                material: MaterialId.RockBasalt,
                connectTurbine: true);

            GeothermalSteamVentEngine.StepSteamKinetics(ref vent, rechargePressureRateKPaPerSec: 50.0f, dtSeconds: 0.01666667f);

            // Supersonic jet velocity v_sonic ~ sqrt(1.33 * 461.5 * 480) ~ 542.7 m/s
            Assert.True(vent.JetVelocityMps > 500.0f);
            Assert.True(vent.MassFlowRateKgPerSec > 0.5f);
            Assert.True(vent.TurbinePowerOutputWatts > 1000.0f);
            Assert.True(vent.IsGenerating);
            Assert.False(vent.IsVenting);
        }

        [Fact]
        public void SteamVent_AutomaticSafetyReliefValve_PopsAtThreshold()
        {
            var vent = GeothermalSteamVentEngine.CreateVent(
                new Vector3(15f, 2f, 15f),
                initialPressureKPa: 1980.0f,
                temperatureKelvin: 480.0f,
                reliefThresholdKPa: 2000.0f,
                connectTurbine: false);

            Assert.False(vent.IsVenting);

            // Step with high recharge to breach 2000 kPa threshold
            GeothermalSteamVentEngine.StepSteamKinetics(ref vent, rechargePressureRateKPaPerSec: 1500.0f, dtSeconds: 0.01666667f);

            // Safety relief valve must have popped open
            Assert.True(vent.IsVenting);
        }

        [Fact]
        public void SteamVent_ManualReliefValveToggle_BypassesTurbine()
        {
            var vent = GeothermalSteamVentEngine.CreateVent(
                new Vector3(0f, 0f, 0f),
                initialPressureKPa: 1200.0f,
                connectTurbine: true);

            Assert.False(vent.IsVenting);

            GeothermalSteamVentEngine.ToggleReliefValve(ref vent);
            Assert.True(vent.IsVenting);

            GeothermalSteamVentEngine.ToggleReliefValve(ref vent);
            Assert.False(vent.IsVenting);
        }

        [Fact]
        public void SteamVent_StructPackingAndPurityInvariant()
        {
            int structSize = Marshal.SizeOf<GeothermalSteamVentState>();
            Assert.Equal(44, structSize);
        }

        [Fact]
        public void SteamVent_ZeroSteadyStateHeapAllocation_Across1000Ticks()
        {
            var vent = GeothermalSteamVentEngine.CreateVent(
                new Vector3(0f, 0f, 0f),
                initialPressureKPa: 1400.0f,
                temperatureKelvin: 480.0f,
                connectTurbine: true);

            // Warm up
            for (int i = 0; i < 50; i++)
            {
                GeothermalSteamVentEngine.StepSteamKinetics(ref vent, rechargePressureRateKPaPerSec: 20.0f);
            }

            long startAlloc = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 1000; i++)
            {
                GeothermalSteamVentEngine.StepSteamKinetics(ref vent, rechargePressureRateKPaPerSec: 20.0f);
            }

            long endAlloc = GC.GetAllocatedBytesForCurrentThread();
            long delta = endAlloc - startAlloc;

            Assert.Equal(0L, delta);
            Assert.True(vent.TurbinePowerOutputWatts > 0.0f);
        }
    }
}
