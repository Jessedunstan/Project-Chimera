using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class CryogenicSuperfluidHeatpipeEngineTests
{
    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId material,
        ushort tempK)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        Voxel fill = material switch
        {
            MaterialId.None => Voxel.Air,
            MaterialId.LiquidWater or MaterialId.LiquidMagma => Voxel.CreateFluid(material, tempK, fluidDepth: 7),
            _ => Voxel.CreateSolid(material, tempK)
        };

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, fill);
                }
            }
        }
    }

    [Fact]
    public void AnalyticalLandauTiszaAndLondonGorterPhysics_VerifyScalingAndGuards()
    {
        // Landau-Tisza superfluid fraction: 1 at 0K, decreases monotonically toward T_lambda, 0 at/above T_lambda
        float sf0 = CryogenicSuperfluidHeatpipeEngine.ComputeLandauTiszaSuperfluidFraction(0.0f);
        float sfCold = CryogenicSuperfluidHeatpipeEngine.ComputeLandauTiszaSuperfluidFraction(1.2f);
        float sfWarm = CryogenicSuperfluidHeatpipeEngine.ComputeLandauTiszaSuperfluidFraction(2.0f);
        float sfLambda = CryogenicSuperfluidHeatpipeEngine.ComputeLandauTiszaSuperfluidFraction(
            CryogenicSuperfluidHeatpipeEngine.LambdaTempK);
        float sfAbove = CryogenicSuperfluidHeatpipeEngine.ComputeLandauTiszaSuperfluidFraction(4.2f);

        Assert.Equal(1.0f, sf0, 5);
        Assert.True(sfCold > sfWarm && sfWarm > 0.0f);
        Assert.Equal(0.0f, sfLambda);
        Assert.Equal(0.0f, sfAbove);
        Assert.Equal(0.0f, CryogenicSuperfluidHeatpipeEngine.ComputeLandauTiszaSuperfluidFraction(float.NaN));
        Assert.Equal(1.0f, CryogenicSuperfluidHeatpipeEngine.ComputeLandauTiszaSuperfluidFraction(-1.0f), 5);

        // London-Gorter fountain pressure increases with deltaT below lambda and returns 0 on invalid/inverted inputs
        float pSmall = CryogenicSuperfluidHeatpipeEngine.ComputeLondonGorterFountainPressurePa(1.4f, 1.6f);
        float pLarge = CryogenicSuperfluidHeatpipeEngine.ComputeLondonGorterFountainPressurePa(1.4f, 2.0f);
        Assert.True(pSmall > 0.0f && pLarge > pSmall);
        Assert.Equal(0.0f, CryogenicSuperfluidHeatpipeEngine.ComputeLondonGorterFountainPressurePa(1.8f, 1.4f));
        Assert.Equal(0.0f, CryogenicSuperfluidHeatpipeEngine.ComputeLondonGorterFountainPressurePa(2.3f, 2.8f));
        Assert.Equal(0.0f, CryogenicSuperfluidHeatpipeEngine.ComputeLondonGorterFountainPressurePa(float.NaN, 1.8f));
        Assert.Equal(0.0f, CryogenicSuperfluidHeatpipeEngine.ComputeLondonGorterFountainPressurePa(1.4f, float.NaN));

        // Critical velocity scales with superfluid fraction and inversely with channel diameter
        float vcNarrow = CryogenicSuperfluidHeatpipeEngine.ComputeCriticalVelocityMs(0.002f, sfCold);
        float vcWide = CryogenicSuperfluidHeatpipeEngine.ComputeCriticalVelocityMs(0.050f, sfCold);
        float vcWeakSf = CryogenicSuperfluidHeatpipeEngine.ComputeCriticalVelocityMs(0.002f, 0.1f);
        Assert.True(vcNarrow > vcWide && vcWide > 0.0f);
        Assert.True(vcNarrow > vcWeakSf);
        Assert.True(vcNarrow <= CryogenicSuperfluidHeatpipeEngine.MaxLandauVelocityMs);
        Assert.Equal(0.0f, CryogenicSuperfluidHeatpipeEngine.ComputeCriticalVelocityMs(0.01f, 0.0f));
        Assert.Equal(0.0f, CryogenicSuperfluidHeatpipeEngine.ComputeCriticalVelocityMs(float.NaN, sfCold));

        // Counterflow velocity clamping & quench trigger
        float vSafe = CryogenicSuperfluidHeatpipeEngine.ClampCounterflowVelocity(0.5f * vcNarrow, vcNarrow, sfCold, out bool qSafe);
        float vOver = CryogenicSuperfluidHeatpipeEngine.ClampCounterflowVelocity(2.0f * vcNarrow, vcNarrow, sfCold, out bool qOver);
        float vNan = CryogenicSuperfluidHeatpipeEngine.ClampCounterflowVelocity(float.NaN, vcNarrow, sfCold, out bool qNan);
        Assert.False(qSafe);
        Assert.Equal(0.5f * vcNarrow, vSafe, 5);
        Assert.True(qOver);
        Assert.Equal(vcNarrow, vOver, 5);
        Assert.True(qNan);
        Assert.Equal(0.0f, vNan);
    }

    [Fact]
    public void VoxelWorldUnifiedFieldAndFluxBusCoupling_CoolsFreezesAndHandlesQuenchBoilOff()
    {
        var engine = new CryogenicSuperfluidHeatpipeEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        Vector3 pos = new(16.0f, 16.0f, 16.0f);
        Vector3 axis = Vector3.UnitY;
        float pipeLen = 3.0f;
        // Two water voxels keep environmental load within critical counterflow capacity for D=0.15m
        world.SetVoxel(15, 15, 15, Voxel.CreateFluid(MaterialId.LiquidWater, 273, fluidDepth: 7));
        world.SetVoxel(16, 15, 15, Voxel.CreateFluid(MaterialId.LiquidWater, 273, fluidDepth: 7));

        uint id = engine.RegisterHeatpipe(
            pos,
            axis,
            appliedHeatLoadWatts: 15.0f,
            pipeLengthMeters: pipeLen,
            channelDiameterM: 0.15f);
        Assert.NotEqual(0u, id);

        // Setter & invalid input guards
        Assert.False(engine.TrySetHeatLoad(id, float.NaN));
        Assert.False(engine.TrySetHeatLoad(999u, 100.0f));
        engine.SetGlobalHeatLoadScale(float.NaN);
        Assert.Equal(1.0f, engine.GlobalHeatLoadScale);

        for (ulong t = 0; t < 40; t++)
        {
            engine.Step(t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(id, out var node));
        Assert.True(node.IsBelowLambda);
        Assert.Equal(0, node.IsQuenched);
        Assert.True(node.SuperfluidFraction01 > 0.0f);
        Assert.True(node.FountainPressurePa > 0.0f);
        Assert.True(node.HeatExtractionWatts > 0.0f);
        Assert.True(node.CumulativeHeatExtractedKj > 0.0f);
        Assert.True(node.VoxelsFrozenCount > 0);
        Assert.Equal(MaterialId.SolidIce, world.GetVoxel(15, 15, 15).Material);

        // Condenser deposits rejected thermal enthalpy and emits Thermal flux
        Vector3 condenserPos = pos + (axis * pipeLen);
        Assert.True(unifiedField.TryGetCell(
            (int)MathF.Floor(condenserPos.X),
            (int)MathF.Floor(condenserPos.Y),
            (int)MathF.Floor(condenserPos.Z),
            out var condenserCell));
        Assert.True(condenserCell.ThermalEnthalpyJ > 0.0f);
        Assert.True(fluxBus.Sample(condenserPos, CausalFluxKind.Thermal, 40UL) > 0.0f);

        // Exceeding critical velocity with extreme heat flux triggers QuenchBoilOff + pressure/shockwave emissions
        uint quenchId = engine.RegisterHeatpipe(
            new Vector3(32.0f, 16.0f, 16.0f),
            Vector3.UnitY,
            appliedHeatLoadWatts: 5000.0f,
            pipeLengthMeters: 2.0f,
            channelDiameterM: 0.15f);
        Assert.NotEqual(0u, quenchId);

        engine.Step(40UL, world, fluxBus, unifiedField);
        Assert.True(engine.TryGetNode(quenchId, out var quenched));
        Assert.Equal(1, quenched.IsQuenched);
        Assert.Equal(CryogenicHeatpipeStatus.QuenchBoilOff, quenched.Status);
        Assert.True(quenched.BoilOffVentRateKgS > 0.0f);
        Assert.True(quenched.EvaporatorTempK > CryogenicSuperfluidHeatpipeEngine.LambdaTempK);

        Vector3 ventPos = new Vector3(32.0f, 16.0f, 16.0f) + Vector3.UnitY;
        Assert.True(fluxBus.Sample(ventPos, CausalFluxKind.HydrologyPressure, 40UL) > 0.0f);
        Assert.True(fluxBus.Sample(ventPos, CausalFluxKind.KineticShockwave, 40UL) > 0.0f);

        // Explicit reset + reduced load recovers back below lambda
        Assert.True(engine.TrySetHeatLoad(quenchId, 5.0f));
        Assert.True(engine.TryResetQuench(quenchId));
        engine.Step(41UL, world, fluxBus, unifiedField);
        Assert.True(engine.TryGetNode(quenchId, out var recovered));
        Assert.Equal(0, recovered.IsQuenched);
        Assert.True(recovered.IsBelowLambda);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_ZeroSteadyStateGcAndFiniteTelemetry()
    {
        var engine = new CryogenicSuperfluidHeatpipeEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var snapshotBuffer = new CryogenicSuperfluidHeatpipeSnapshotBuffer();

        for (int i = 0; i < 4; i++)
        {
            Vector3 p = new(8.0f + (i * 6.0f), 12.0f, 12.0f);
            PopulateNeighborhood(world, p, MaterialId.RockGranite, (ushort)(280 + (i * 15)));
            engine.RegisterHeatpipe(
                p,
                Vector3.UnitY,
                appliedHeatLoadWatts: 80.0f + (i * 60.0f),
                pipeLengthMeters: 2.0f + (i * 0.5f),
                channelDiameterM: 0.010f + (i * 0.004f));
        }

        // Warmup so UnifiedPotentialField chunk slots and bus rings are initialized
        for (ulong t = 0; t < 60; t++)
        {
            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 60; t < 1060; t++)
        {
            if (t % 83UL == 0UL)
            {
                engine.TrySetHeatLoad(1u, 60.0f + ((t % 6UL) * 40.0f));
                engine.SetGlobalHeatLoadScale(0.5f + ((t % 4UL) * 0.35f));
            }
            if (t % 127UL == 0UL)
            {
                engine.SetGlobalHeatLoadWatts(140.0f);
            }
            if (t % 101UL == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    new Vector3(14.0f, 12.0f, 12.0f), 12.0f, 5.0f, t, CausalFluxKind.Thermal, 3));
            }

            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.Equal(4, snapshotBuffer.Frame.ActiveNodeCount);
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalHeatExtractionW));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalBoilOffVentKgS));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanSuperfluidFraction01));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanFountainPressurePa));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanEvaporatorTempK));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalHeatExtractedKj));
        Assert.True(snapshotBuffer.Frame.MeanEvaporatorTempK >= CryogenicSuperfluidHeatpipeEngine.MinCryoTempK);
    }
}
