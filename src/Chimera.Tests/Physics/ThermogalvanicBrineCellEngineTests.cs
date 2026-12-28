using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class ThermogalvanicBrineCellEngineTests
{
    private static void PopulateThermalGradientNeighborhood(VoxelWorld world, Vector3 center)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Voxel v = dy < 0
                        ? new Voxel(MaterialId.LiquidMagma, 1080, 0, VoxelFlags.Fluid | VoxelFlags.Transparent, 0, 200)
                        : new Voxel(MaterialId.LiquidWater, 286, 0, VoxelFlags.Fluid | VoxelFlags.Transparent, 0, 200);
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, v);
                }
            }
        }
    }

    [Fact]
    public void AnalyticalSeebeckSoretAndButlerVolmer_VerifyScalingAndGuards()
    {
        // Seebeck Voc scales linearly with deltaT and rejects NaN
        float voc30 = ThermogalvanicBrineCellEngine.ComputeSeebeckOpenCircuitVoltage(1.42f, 320.0f, 290.0f);
        float voc60 = ThermogalvanicBrineCellEngine.ComputeSeebeckOpenCircuitVoltage(1.42f, 350.0f, 290.0f);
        Assert.InRange(MathF.Abs(voc60 - (voc30 * 2.0f)), 0.0f, 1e-4f);
        Assert.Equal(0.0f, ThermogalvanicBrineCellEngine.ComputeSeebeckOpenCircuitVoltage(float.NaN, 320.0f, 290.0f));

        // Exchange current density increases with temperature & salinity, decreases with fouling
        float j0Clean = ThermogalvanicBrineCellEngine.ComputeExchangeCurrentDensityAm2(
            340.0f, 0.8f, 0.0f, ThermogalvanicRedoxCouple.FerriFerrocyanide);
        float j0Fouled = ThermogalvanicBrineCellEngine.ComputeExchangeCurrentDensityAm2(
            340.0f, 0.8f, 0.6f, ThermogalvanicRedoxCouple.FerriFerrocyanide);
        Assert.True(j0Clean > j0Fouled);

        // Butler-Volmer overpotential grows monotonically with current density
        float etaLow = ThermogalvanicBrineCellEngine.ComputeButlerVolmerOverpotentialV(5.0f, j0Clean, 340.0f);
        float etaHigh = ThermogalvanicBrineCellEngine.ComputeButlerVolmerOverpotentialV(50.0f, j0Clean, 340.0f);
        Assert.True(etaLow > 0.0f && etaHigh > etaLow);
    }

    [Fact]
    public void MagmaBrineThermalGradient_HarvestsPowerAndAccumulatesEnergy()
    {
        var engine = new ThermogalvanicBrineCellEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        Vector3 pos = new(12.0f, 10.0f, 12.0f);
        PopulateThermalGradientNeighborhood(world, pos);

        uint id = engine.RegisterCell(pos, ThermogalvanicRedoxCouple.FerriFerrocyanide, loadResistanceOhms: 1.5f);
        Assert.NotEqual(0u, id);

        for (int t = 0; t < 180; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(id, out var node));
        Assert.True(node.DeltaTempK > 50.0f);
        Assert.True(node.OpenCircuitVoltageV > 0.05f);
        Assert.True(node.OutputPowerWatts > 0.0f);
        Assert.True(node.CumulativeEnergyJ > 0.0f);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_ZeroSteadyStateGcAndFiniteTelemetry()
    {
        var engine = new ThermogalvanicBrineCellEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var snapshotBuffer = new ThermogalvanicBrineCellSnapshotBuffer();

        for (int i = 0; i < 4; i++)
        {
            Vector3 p = new(8.0f + (i * 4.0f), 10.0f, 8.0f);
            PopulateThermalGradientNeighborhood(world, p);
            engine.RegisterCell(p, (ThermogalvanicRedoxCouple)(i % 2), loadResistanceOhms: 1.5f + (i * 0.4f));
        }

        for (int t = 0; t < 60; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 60; t < 1060; t++)
        {
            if (t % 200 == 0)
            {
                engine.TryCleanElectrodes(1u);
            }
            engine.Step((ulong)t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalOutputPowerW));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanOpenCircuitVoltageV));
        Assert.True(snapshotBuffer.Frame.TotalEnergyHarvestedKj > 0.0f);
    }
}
