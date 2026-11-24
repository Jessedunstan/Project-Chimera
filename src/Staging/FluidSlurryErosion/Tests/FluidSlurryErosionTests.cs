using System;
using System.Runtime.InteropServices;
using Xunit;

namespace Chimera.Staging.FluidSlurryErosion.Tests;

public class FluidSlurryErosionTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(24, Marshal.SizeOf<SlurryCellState>());
        Assert.Equal(20, Marshal.SizeOf<SlurryTelemetry>());
        Assert.Equal(28, Marshal.SizeOf<AlluvialFanConeDescriptor>());
    }

    [Fact]
    public void EinsteinRoscoe_IncreasesDynamicViscosity_WithSedimentLoading()
    {
        float waterViscosity = FluidSlurryErosionEngine.CalculateSlurryViscosity(0.0f, 1.0f);
        Assert.InRange(waterViscosity, 0.00100f, 0.00101f);

        // 500 kg sediment suspended in 1.0 m^3 water (phi ~ 0.16)
        float slurryViscosity = FluidSlurryErosionEngine.CalculateSlurryViscosity(500.0f, 1.0f);
        Assert.True(slurryViscosity > waterViscosity * 1.5f, "Suspended silt must increase dynamic viscosity");
    }

    [Fact]
    public void MassConservation_DetachedBedMass_StrictlyMatchesSuspendedMassGain()
    {
        var cell = new SlurryCellState
        {
            FluidVolumeMeters3 = 1.0f,
            SuspendedSiltMassKg = 0.0f,
            BedrockElevationMeters = 100.0f,
            FlowVelocityMps = 3.5f, // Fast rushing torrent
            DynamicViscosityPaS = FluidSlurryErosionEngine.WaterBaseViscosityPaS
        };

        float initialBedrock = cell.BedrockElevationMeters;
        float initialSuspended = cell.SuspendedSiltMassKg;

        FluidSlurryErosionEngine.StepCellErosionDeposition(
            ref cell,
            particleRadiusMeters: 0.000025f, // 25 micron silt
            dtSeconds: 1.0f / 60.0f,
            out float deltaEroded,
            out float deltaDeposited);

        Assert.True(deltaEroded > 0.0f, "Fast water must erode sediment bed");
        Assert.Equal(0.0f, deltaDeposited);

        // Mass balance: eroded mass turned into suspended silt
        Assert.Equal(deltaEroded, cell.SuspendedSiltMassKg - initialSuspended, precision: 4);

        // Elevation drop equals eroded volume
        float expectedElevDrop = deltaEroded / FluidSlurryErosionEngine.QuartzSedimentDensityKgM3;
        Assert.Equal(initialBedrock - expectedElevDrop, cell.BedrockElevationMeters, precision: 5);
    }

    [Fact]
    public void FlowDeceleration_TriggersAlluvialFanDeposition_WithFertilityBonus()
    {
        Span<SlurryCellState> reach = stackalloc SlurryCellState[10];

        // First 5 cells: narrow steep canyon with high velocity and heavy silt load
        for (int i = 0; i < 5; i++)
        {
            reach[i] = new SlurryCellState
            {
                FluidVolumeMeters3 = 1.0f,
                SuspendedSiltMassKg = 80.0f,
                BedrockElevationMeters = 50.0f - i * 2.0f,
                FlowVelocityMps = 3.0f,
                DynamicViscosityPaS = FluidSlurryErosionEngine.WaterBaseViscosityPaS
            };
        }

        // Next 5 cells: wide subterranean basin with slow tranquil pool
        for (int i = 5; i < 10; i++)
        {
            reach[i] = new SlurryCellState
            {
                FluidVolumeMeters3 = 2.5f,
                SuspendedSiltMassKg = 80.0f,
                BedrockElevationMeters = 40.0f,
                FlowVelocityMps = 0.25f, // Sudden deceleration
                DynamicViscosityPaS = FluidSlurryErosionEngine.WaterBaseViscosityPaS
            };
        }

        Span<AlluvialFanConeDescriptor> cones = stackalloc AlluvialFanConeDescriptor[4];
        FluidSlurryErosionEngine.SimulateReaches(
            reach,
            particleRadiusMeters: 0.000025f,
            dtSeconds: 1.0f / 60.0f,
            cones,
            out int coneCount,
            out var telemetry);

        Assert.True(coneCount >= 1, "Deceleration zone must form alluvial fan cone");
        ref var cone = ref cones[0];
        Assert.True(cone.SoilFertilityModifier > 1.0f, "Alluvial deposition must enhance soil fertility");
        Assert.True(telemetry.TotalDepositedMassKg > 0.0f, "Sediment must precipitate in slow water");
    }

    [Fact]
    public void ZeroGcAlloc_Across1000TickReachesSimulation()
    {
        Span<SlurryCellState> reach = stackalloc SlurryCellState[16];
        for (int i = 0; i < 16; i++)
        {
            reach[i] = new SlurryCellState
            {
                FluidVolumeMeters3 = 1.0f,
                SuspendedSiltMassKg = 15.0f,
                BedrockElevationMeters = 100.0f - i,
                FlowVelocityMps = 1.5f,
                DynamicViscosityPaS = FluidSlurryErosionEngine.WaterBaseViscosityPaS
            };
        }

        Span<AlluvialFanConeDescriptor> cones = stackalloc AlluvialFanConeDescriptor[8];

        // JIT Warmup
        for (int i = 0; i < 50; i++)
        {
            FluidSlurryErosionEngine.SimulateReaches(
                reach,
                0.000025f,
                1.0f / 60.0f,
                cones,
                out _,
                out _);
        }

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 1000; tick++)
        {
            FluidSlurryErosionEngine.SimulateReaches(
                reach,
                0.000025f,
                1.0f / 60.0f,
                cones,
                out _,
                out _);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, allocAfter - allocBefore);
    }
}
