using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.DwarfFortress.Atmosphere;
using Xunit;

namespace Chimera.Staging.DwarfFortress.Tests;

public class ThermalStackAirwayTests
{
    [Fact]
    public void TestStackPressureAndDraftCalculation()
    {
        // Ambient: 293.15 K (20 C) -> rho ~= 1.204 kg/m^3
        // Hearth: 750.0 K -> rho ~= 0.471 kg/m^3
        // Delta rho ~= 0.733 kg/m^3
        // Height: 55m -> Ideal Delta P ~= 0.733 * 9.81 * 55 ~= 395.5 Pa
        var solver = new ThermalStackAirwaySolver(hearthTempK: 750.0f, ambientTempK: 293.15f, chimneyHeightM: 55.0f);

        Assert.True(solver.IsChimneySealed);
        Assert.Equal(0, solver.BreachCount);
        Assert.InRange(solver.StackPressurePa, 380.0f, 410.0f);
        Assert.True(solver.DraftVelocityMs > 2.0f, $"Draft velocity {solver.DraftVelocityMs} m/s should exceed 2.0 m/s threshold");
    }

    [Fact]
    public void TestBreachAirflowCollapse()
    {
        var solver = new ThermalStackAirwaySolver(hearthTempK: 750.0f, ambientTempK: 293.15f, chimneyHeightM: 55.0f);
        float sealedPressure = solver.StackPressurePa;
        float sealedVelocity = solver.DraftVelocityMs;

        // Introduce breaches into the chimney flue
        solver.SetBreachCount(3);
        solver.Step10Hz(0.1f);

        Assert.False(solver.IsChimneySealed);
        Assert.Equal(3, solver.BreachCount);
        Assert.True(solver.StackPressurePa < sealedPressure * 0.4f, "Pressure must sharply drop upon flue breach");
        Assert.True(solver.DraftVelocityMs < 2.0f, "Draft velocity must drop below 2.0 m/s entrainment threshold upon flue breach");
        Assert.True(solver.DraftVelocityMs < sealedVelocity * 0.6f);
    }

    [Fact]
    public void TestCo2FlushingWhenDraftExceedsThreshold()
    {
        var solver = new ThermalStackAirwaySolver(hearthTempK: 750.0f, ambientTempK: 293.15f, chimneyHeightM: 55.0f);
        Assert.Equal(1.0f, solver.SumpChokeDampConcentration);

        // Step 10Hz for 100 seconds (1000 steps) with active chimney draft
        for (int i = 0; i < 1000; i++)
        {
            solver.Step10Hz(0.1f);
        }

        // CO2 should be completely purged from the sump pit
        Assert.Equal(0.0f, solver.SumpChokeDampConcentration);
    }

    [Fact]
    public void TestCo2AccumulationWhenFlueBreached()
    {
        var solver = new ThermalStackAirwaySolver(hearthTempK: 750.0f, ambientTempK: 293.15f, chimneyHeightM: 55.0f);

        // First purge CO2
        for (int i = 0; i < 1000; i++)
        {
            solver.Step10Hz(0.1f);
        }
        Assert.Equal(0.0f, solver.SumpChokeDampConcentration);

        // Now breach flue to collapse draft below 2.0 m/s
        solver.SetBreachCount(4);
        Assert.True(solver.DraftVelocityMs < 2.0f);

        // Step for 10 seconds (100 steps)
        for (int i = 0; i < 100; i++)
        {
            solver.Step10Hz(0.1f);
        }

        // CO2 should have re-accumulated in the sump pit
        Assert.True(solver.SumpChokeDampConcentration > 0.1f, "CO2 must re-accumulate when airway draft collapses");
    }

    [Fact]
    public void TestTorchAndCanaryBehavioralStates()
    {
        var solver = new ThermalStackAirwaySolver(hearthTempK: 750.0f, ambientTempK: 293.15f, chimneyHeightM: 55.0f);

        // In sump when concentration is 1.0 (fatal choke damp)
        SafetyTorchState torchInSump = solver.EvaluateTorchState(0.0f, -24.0f, 0.0f);
        CagedCanaryState canaryInSump = solver.EvaluateCanaryState(0.0f, -24.0f, 0.0f);
        Assert.Equal(SafetyTorchState.Extinguished, torchInSump);
        Assert.Equal(CagedCanaryState.Distressed, canaryInSump);

        // In main drift outside sump with strong draft
        SafetyTorchState torchInDrift = solver.EvaluateTorchState(6.0f, -20.0f, 0.0f);
        CagedCanaryState canaryInDrift = solver.EvaluateCanaryState(6.0f, -20.0f, 0.0f);
        Assert.Equal(SafetyTorchState.TiltingWithDraft, torchInDrift);
        Assert.Equal(CagedCanaryState.Singing, canaryInDrift);

        // Breached flue state
        solver.SetBreachCount(2);
        solver.Step10Hz(0.1f);
        CagedCanaryState canaryBreached = solver.EvaluateCanaryState(6.0f, -20.0f, 0.0f);
        Assert.Equal(CagedCanaryState.Wobbling, canaryBreached);
    }

    [Fact]
    public void TestZeroAllocationInvariant()
    {
        var solver = new ThermalStackAirwaySolver(hearthTempK: 750.0f, ambientTempK: 293.15f, chimneyHeightM: 55.0f);

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            solver.Step10Hz(0.1f);
            solver.EvaluateTorchState(0.0f, -20.0f, 0.0f);
            solver.EvaluateCanaryState(0.0f, -20.0f, 0.0f);
        }

        // Measure steady-state heap allocations over 1,000 steps
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            solver.Step10Hz(0.1f);
            _ = solver.EvaluateTorchState(0.0f, -22.0f, 0.0f);
            _ = solver.EvaluateCanaryState(0.0f, -22.0f, 0.0f);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long allocatedDelta = allocAfter - allocBefore;

        Assert.Equal(0L, allocatedDelta);
    }

    [Fact]
    public void TestVoxelWorldBreachScanning()
    {
        var world = new VoxelWorld();
        var solver = new ThermalStackAirwaySolver();

        // Build intact basalt chimney walls around (12, 13), Z in [0, 1]
        for (int y = -19; y <= ThermalStackAirwaySolver.ChimneyFlueTopY - 1; y++)
        {
            for (int x = 11; x <= 14; x++)
            {
                world.SetVoxel(x, y, -1, Voxel.CreateSolid(MaterialId.RockBasalt));
                world.SetVoxel(x, y, 2, Voxel.CreateSolid(MaterialId.RockBasalt));
            }
            for (int z = 0; z <= 1; z++)
            {
                world.SetVoxel(11, y, z, Voxel.CreateSolid(MaterialId.RockBasalt));
                world.SetVoxel(14, y, z, Voxel.CreateSolid(MaterialId.RockBasalt));
            }
        }

        solver.ScanVoxelChimneyBreaches(world);
        Assert.True(solver.IsChimneySealed);
        Assert.Equal(0, solver.BreachCount);

        // Breach the chimney by mining out 2 wall blocks
        world.SetVoxel(11, 10, 0, Voxel.Air);
        world.SetVoxel(14, 15, 1, Voxel.Air);

        solver.ScanVoxelChimneyBreaches(world);
        Assert.False(solver.IsChimneySealed);
        Assert.Equal(2, solver.BreachCount);
    }
}
