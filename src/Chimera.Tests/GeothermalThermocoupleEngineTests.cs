using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Mechanisms;
using Xunit;

namespace Chimera.Tests;

public class GeothermalThermocoupleEngineTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(52, Marshal.SizeOf<GeothermalThermocoupleState>());
    }

    [Fact]
    public void StepSimulation_GuaranteesZeroGcAlloc_Across1000Ticks()
    {
        var state = GeothermalThermocoupleEngine.CreateDefault(new Vector3(0, 10, 0), gridComponentId: 50);

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            GeothermalThermocoupleEngine.StepSimulation(ref state, 1.0f / 60.0f, 1420.0f, 285.0f);
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            GeothermalThermocoupleEngine.StepSimulation(ref state, 1.0f / 60.0f, 1420.0f, 285.0f);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
        Assert.True(state.OutputWatts > 0.0f);
        Assert.True(state.OutputGridMechanicalPower > 0);
    }

    [Fact]
    public void CarnotEfficiency_CompliesWithThermodynamicLimits()
    {
        // Cold > Hot -> 0 efficiency
        float zeroEff = GeothermalThermocoupleEngine.ComputeCarnotEfficiency(285.0f, 300.0f);
        Assert.Equal(0.0f, zeroEff);

        // Hot = 1400K, Cold = 285K -> ~79.6% Carnot limit
        float carnot = GeothermalThermocoupleEngine.ComputeCarnotEfficiency(1400.0f, 285.0f);
        Assert.True(carnot > 0.75f && carnot < 0.85f);
    }

    [Fact]
    public void PowerOutput_ScalesWithTemperatureGradient()
    {
        var state1 = GeothermalThermocoupleEngine.CreateDefault(Vector3.Zero);
        state1.HotJunctionTempKelvin = 600.0f; // Low geothermal heat
        state1.ColdJunctionTempKelvin = 300.0f;
        GeothermalThermocoupleEngine.RecalculatePowerOutput(ref state1);

        var state2 = GeothermalThermocoupleEngine.CreateDefault(Vector3.Zero);
        state2.HotJunctionTempKelvin = 1420.0f; // Pure deep magma
        state2.ColdJunctionTempKelvin = 285.0f;
        GeothermalThermocoupleEngine.RecalculatePowerOutput(ref state2);

        Assert.True(state2.OutputWatts > state1.OutputWatts * 3.0f);
        Assert.True(state2.OutputGridMechanicalPower > state1.OutputGridMechanicalPower);
    }

    [Fact]
    public void OverheatDetection_FlagsStateWhenExceedingMeltingPoint()
    {
        var state = GeothermalThermocoupleEngine.CreateDefault(Vector3.Zero);
        state.HotJunctionTempKelvin = 1600.0f; // Exceeds obsidian melting point (1500K)
        GeothermalThermocoupleEngine.RecalculatePowerOutput(ref state);

        Assert.True(state.IsOverheated);
    }

    [Fact]
    public void MechanicalPowerGrid_SuccessfullyInjectsThermocouplePower()
    {
        var state = GeothermalThermocoupleEngine.CreateDefault(new Vector3(5, 5, 5), gridComponentId: 25);
        var grid = new DfMechanicalPowerGrid();

        bool registered = GeothermalThermocoupleEngine.TryRegisterWithGrid(in state, grid);
        Assert.True(registered);

        // Add 3 Screw Pumps consuming 10 power each (30 total load)
        grid.TryAddComponent(new DfMachineComponent(1, DfMachineComponentType.ScrewPump, 5, 6, 5));
        grid.TryAddComponent(new DfMachineComponent(2, DfMachineComponentType.ScrewPump, 6, 7, 5));
        grid.TryAddComponent(new DfMachineComponent(3, DfMachineComponentType.ScrewPump, 7, 8, 5));

        grid.EvaluatePowerGrid();

        Assert.True(grid.TotalPowerGenerated > 50); // Thermocouple generates ~150+ power
        Assert.Equal(30, grid.TotalPowerLoad);
        Assert.True(grid.IsGridOperational);
    }
}
