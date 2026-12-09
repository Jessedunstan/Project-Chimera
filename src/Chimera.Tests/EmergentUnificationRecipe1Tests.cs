using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class EmergentUnificationRecipe1Tests
{
    [Fact]
    public void DarcyFluxTensor_IsExact32ByteUnmanagedStruct()
    {
        Assert.Equal(32, Marshal.SizeOf<DarcyFluxTensor>());
    }

    [Fact]
    public void DarcyFluxTensor_FlowsDownPressureGradientAndGravity()
    {
        // Positive +X pressure gradient drives fluid toward -X; gravity drives fluid toward -Y
        var gradP = new Vector3(5000.0f, 0.0f, 0.0f);
        var tensor = SubterraneanHydrologyCoupler.EvaluateDarcyFluxTensor(
            in gradP,
            fluidDensityKgM3: 1000.0f,
            permeabilityM2: 1e-8f,
            dynamicViscosityPaS: 0.001f,
            fluidColumnHeadMeters: 5.0f,
            airPocketBackPressurePa: 0.0f);

        Assert.True(tensor.FluxVelocityMps.X < 0.0f, "Fluid must flow down positive pressure gradient (-X).");
        Assert.True(tensor.FluxVelocityMps.Y < 0.0f, "Gravity must drive porous flow downward (-Y).");
        Assert.Equal(1000.0f * 9.81f * 5.0f, tensor.HydrostaticPressurePa, precision: 1);
        Assert.False(tensor.IsBackPressureBalanced);
    }

    [Fact]
    public void UnventedAirPocket_DevelopsHydrostaticBackPressureEquilibrium_HaltingIngressWithoutBoxes()
    {
        var world = new VoxelWorld();
        // Construct a sealed solid granite inverted diving-bell air pocket around (4, 4, 4)
        world.SetVoxel(4, 5, 4, Voxel.CreateSolid(MaterialId.RockGranite)); // solid roof
        world.SetVoxel(5, 4, 4, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(3, 4, 4, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(4, 4, 5, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(4, 4, 3, Voxel.CreateSolid(MaterialId.RockGranite));

        float hydroP = 1000.0f * 9.81f * 4.0f;
        float sealedBackP = SubterraneanHydrologyCoupler.EvaluateVoxelAirBackPressureEquilibriumPa(world, 4, 4, 4, hydroP);
        Assert.Equal(hydroP, sealedBackP, precision: 2);

        var gradP = new Vector3(1000.0f, 0.0f, 0.0f);
        var sealedFlux = SubterraneanHydrologyCoupler.EvaluateDarcyFluxTensor(
            in gradP, 1000.0f, 1e-8f, 0.001f, fluidColumnHeadMeters: 4.0f, airPocketBackPressurePa: sealedBackP);
        Assert.True(sealedFlux.IsBackPressureBalanced);
        Assert.Equal(Vector3.Zero, sealedFlux.FluxVelocityMps);

        // Now punch a vertical air vent through the roof -> back-pressure drops to 0 Pa and fluid flows in!
        world.SetVoxel(4, 5, 4, Voxel.Air);
        float ventedBackP = SubterraneanHydrologyCoupler.EvaluateVoxelAirBackPressureEquilibriumPa(world, 4, 4, 4, hydroP);
        Assert.Equal(0.0f, ventedBackP, precision: 2);
    }

    [Fact]
    public void Recipe1DarcyFlux_10000Evaluations_ZeroSteadyStateGcAllocationsAndSubFrameBudget()
    {
        var gradP = new Vector3(2500.0f, -1200.0f, 800.0f);
        for (int i = 0; i < 200; i++)
            _ = SubterraneanHydrologyCoupler.EvaluateDarcyFluxTensor(in gradP);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        float accum = 0f;
        for (int i = 0; i < 10_000; i++)
        {
            var t = SubterraneanHydrologyCoupler.EvaluateDarcyFluxTensor(in gradP, 1000f, 1e-9f, 0.001f, 4.0f, (i & 15) * 1000f);
            accum += t.FluxVelocityMps.X + t.NetDrivingHeadPa;
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        double elapsedMs = (tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency;
        Assert.True(elapsedMs < 5.0, $"10,000 Darcy evaluations must finish under 5ms (got {elapsedMs:F3}ms).");
        Assert.True(float.IsFinite(accum));
    }
}
