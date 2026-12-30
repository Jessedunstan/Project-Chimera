using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class LodestoneHeatValveEngineTests
{
    private static void PopulatePortSide(
        VoxelWorld world,
        int minX,
        int maxX,
        int centerY,
        int centerZ,
        MaterialId material,
        ushort tempK)
    {
        for (int x = minX; x <= maxX; x++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                world.SetVoxel(x, centerY + dy, centerZ, Voxel.CreateSolid(material, tempK));
            }
        }
    }

    [Fact]
    public void AnalyticalConductanceAndPolarityGating_VerifyScalingAndGuards()
    {
        // 1. Crystal interface conductance scales with field/base, drops with resistance and Curie overheat
        float condNominal = LodestoneHeatValveEngine.ComputeCrystalInterfaceConductance(
            10.0f, 0.18f, 1.25f, 120.0f);
        float condStrongField = LodestoneHeatValveEngine.ComputeCrystalInterfaceConductance(
            10.0f, 0.18f, 2.50f, 120.0f);
        float condHighResistance = LodestoneHeatValveEngine.ComputeCrystalInterfaceConductance(
            10.0f, 2.20f, 1.25f, 120.0f);
        float condOverheated = LodestoneHeatValveEngine.ComputeCrystalInterfaceConductance(
            10.0f, 0.18f, 1.25f, 950.0f);

        Assert.True(condStrongField > condNominal);
        Assert.True(condHighResistance < condNominal);
        Assert.True(condOverheated < condNominal);

        float condNaN = LodestoneHeatValveEngine.ComputeCrystalInterfaceConductance(
            float.NaN, -3.0f, float.NegativeInfinity, float.NaN);
        Assert.True(float.IsFinite(condNaN) && condNaN > 0.0f);

        // 2. Polarity gate factor passes forward gradient and locks reverse gradient
        float gateForward = LodestoneHeatValveEngine.ComputePolarityGateFactor(
            40.0f, LodestoneValvePolarity.NorthForward, 1.5f, 0.04f);
        float gateReverse = LodestoneHeatValveEngine.ComputePolarityGateFactor(
            -40.0f, LodestoneValvePolarity.NorthForward, 1.5f, 0.04f);
        float gateFlippedOpen = LodestoneHeatValveEngine.ComputePolarityGateFactor(
            -40.0f, LodestoneValvePolarity.SouthReverse, 1.5f, 0.04f);
        float gateFlippedLocked = LodestoneHeatValveEngine.ComputePolarityGateFactor(
            40.0f, LodestoneValvePolarity.SouthReverse, 1.5f, 0.04f);

        Assert.True(gateForward > 0.8f);
        Assert.True(gateReverse < 0.05f);
        Assert.True(gateFlippedOpen > 0.8f);
        Assert.True(gateFlippedLocked < 0.05f);

        // Stronger lodestone field tightens reverse lock leakage
        float leakWeakField = LodestoneHeatValveEngine.ComputePolarityGateFactor(
            -25.0f, LodestoneValvePolarity.NorthForward, 0.5f, 0.06f);
        float leakStrongField = LodestoneHeatValveEngine.ComputePolarityGateFactor(
            -25.0f, LodestoneValvePolarity.NorthForward, 2.5f, 0.06f);
        Assert.True(leakStrongField < leakWeakField);

        Assert.Equal(0.0f, LodestoneHeatValveEngine.ComputePolarityGateFactor(
            float.NaN, LodestoneValvePolarity.NorthForward, 1.25f, 0.04f));

        // 3. Rectification ratio scaling & guards
        float rect = LodestoneHeatValveEngine.ComputeRectificationRatio(12.0f, 0.3f);
        Assert.Equal(40.0f, rect, precision: 3);
        Assert.Equal(1.0f, LodestoneHeatValveEngine.ComputeRectificationRatio(float.NaN, 1.0f));
        Assert.Equal(1.0f, LodestoneHeatValveEngine.ComputeRectificationRatio(5.0f, float.NaN));

        // 4. Engine setter guards & MaxNodes enforcement
        var engine = new LodestoneHeatValveEngine();
        engine.SetGlobalConductanceScale(float.NaN);
        Assert.Equal(1.0f, engine.GlobalConductanceScale);
        engine.SetGlobalConductanceScale(-5.0f);
        Assert.Equal(0.1f, engine.GlobalConductanceScale);
        engine.SetGlobalConductanceScale(99.0f);
        Assert.Equal(5.0f, engine.GlobalConductanceScale);
        engine.SetGlobalConductanceScale(1.0f);

        uint id = engine.RegisterValve(Vector3.Zero, new Vector3(float.NaN, 0.0f, 0.0f));
        Assert.NotEqual(0u, id);
        Assert.True(engine.TryGetNode(id, out var registered));
        Assert.Equal(Vector3.UnitX, registered.ForwardAxis);

        Assert.False(engine.TrySetLodestoneField(id, float.NaN));
        Assert.False(engine.TrySetPolarity(999u, LodestoneValvePolarity.SouthReverse));
        Assert.False(engine.TryGetNode(999u, out _));

        for (int i = 1; i < LodestoneHeatValveEngine.MaxNodes; i++)
        {
            Assert.NotEqual(0u, engine.RegisterValve(new Vector3(i * 3.0f, 0.0f, 0.0f), Vector3.UnitX));
        }
        Assert.Equal(0u, engine.RegisterValve(new Vector3(60.0f, 0.0f, 0.0f), Vector3.UnitX));
    }

    [Fact]
    public void VoxelWorldUnifiedFieldFluxBusCoupling_RectifiesHeatAndFlipsPolarity()
    {
        var engine = new LodestoneHeatValveEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        // Valve at (12, 12, 12) with ForwardAxis +X:
        // Port A at x=11 (hot granite ~227C), center x=12 air separator, Port B at x=13 (solid ice ~-10C)
        Vector3 pos = new(12.0f, 12.0f, 12.0f);
        PopulatePortSide(world, 10, 11, 12, 12, MaterialId.RockGranite, 500);
        PopulatePortSide(world, 13, 14, 12, 12, MaterialId.SolidIce, 263);

        uint id = engine.RegisterValve(
            pos,
            Vector3.UnitX,
            polarity: LodestoneValvePolarity.NorthForward,
            lodestoneFieldStrength: 1.8f,
            baseConductance: 12.0f,
            reverseLeakageRatio: 0.03f);
        Assert.NotEqual(0u, id);

        // Phase 1: Forward flow (Port A hot -> Port B cold under NorthForward)
        for (int t = 0; t < 180; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(id, out var forwardNode));
        Assert.Equal(LodestoneHeatValveStatus.ForwardFlow, forwardNode.Status);
        Assert.False(forwardNode.IsReverseLocked);
        Assert.True(forwardNode.CoupledVoxelsSampled > 0);
        Assert.True(forwardNode.PortATempC > forwardNode.PortBTempC + 50.0f);
        Assert.True(forwardNode.HeatFlux > 100.0f);
        Assert.True(forwardNode.EffectiveConductance > forwardNode.CrystalConductance * 0.8f);
        Assert.True(forwardNode.CumulativeHeatRouted > 10.0f);
        Assert.True(forwardNode.RectificationRatio > 20.0f);

        // UnifiedPotentialField cooled source (Port A) and heated sink (Port B)
        Assert.True(unifiedField.TryGetCell(11, 12, 12, out UnifiedCellState portACell));
        Assert.True(unifiedField.TryGetCell(13, 12, 12, out UnifiedCellState portBCell));
        Assert.True(portACell.ThermalEnthalpyJ < 0.0f);
        Assert.True(portBCell.ThermalEnthalpyJ > 0.0f);
        Assert.True(fluxBus.TotalEmittedCount > 0);
        Assert.True(fluxBus.Sample(new Vector3(13.0f, 12.0f, 12.0f), CausalFluxKind.Thermal, 179UL) > 0.0f);

        // Phase 2: Flip polarity to SouthReverse -> same hot-A/cold-B gradient becomes reverse-locked
        Assert.True(engine.TryTogglePolarity(id));
        engine.Step(180UL, world, fluxBus, unifiedField);

        Assert.True(engine.TryGetNode(id, out var lockedNode));
        Assert.Equal(LodestoneValvePolarity.SouthReverse, lockedNode.Polarity);
        Assert.Equal(LodestoneHeatValveStatus.ReverseLocked, lockedNode.Status);
        Assert.True(lockedNode.IsReverseLocked);
        Assert.True(lockedNode.EffectiveConductance < forwardNode.EffectiveConductance * 0.1f);
        Assert.True(lockedNode.HeatFlux < 0.0f);

        // Phase 3: Seismic strain on CausalFluxBus shifts polarity / elevates crystal resistance
        fluxBus.Emit(CausalFluxQuantum.Create(
            pos, magnitude: 10.0f, radiusMeters: 6.0f, emittedTick: 181UL, CausalFluxKind.SeismicStrain, 3));
        engine.Step(181UL, world, fluxBus, unifiedField);

        Assert.True(engine.TryGetNode(id, out var seismicNode));
        Assert.Equal(LodestoneHeatValveStatus.PolarityShifting, seismicNode.Status);
        Assert.True(seismicNode.CrystalInterfaceResistance > 0.18f);

        // Phase 4: Magma contact pushes valve past CurieOverheatTempC
        uint magmaValveId = engine.RegisterValve(new Vector3(24.0f, 12.0f, 12.0f), Vector3.UnitX);
        PopulatePortSide(world, 22, 23, 12, 12, MaterialId.LiquidMagma, 1080);
        PopulatePortSide(world, 25, 26, 12, 12, MaterialId.RockGranite, 300);

        for (int t = 182; t < 420; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(magmaValveId, out var overheatedNode));
        Assert.Equal(LodestoneHeatValveStatus.Overheated, overheatedNode.Status);
        Assert.True(overheatedNode.PortATempC >= LodestoneHeatValveEngine.CurieOverheatTempC);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_ZeroSteadyStateGcAndFiniteTelemetry()
    {
        var engine = new LodestoneHeatValveEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var snapshotBuffer = new LodestoneHeatValveSnapshotBuffer();

        uint[] ids = new uint[4];
        for (int i = 0; i < ids.Length; i++)
        {
            int cx = 10 + (i * 8);
            Vector3 p = new(cx, 12.0f, 12.0f);
            PopulatePortSide(world, cx - 2, cx - 1, 12, 12, MaterialId.RockGranite, (ushort)(460 + (i * 40)));
            PopulatePortSide(world, cx + 1, cx + 2, 12, 12, MaterialId.SolidIce, 265);

            ids[i] = engine.RegisterValve(
                p,
                Vector3.UnitX,
                polarity: (LodestoneValvePolarity)(i % 2),
                lodestoneFieldStrength: 1.0f + (i * 0.4f),
                baseConductance: 8.0f + (i * 2.5f));
            Assert.NotEqual(0u, ids[i]);
        }

        // Warmup all chunks, nodes, and snapshot buffers
        for (int t = 0; t < 60; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 60; t < 1060; t++)
        {
            if (t % 61 == 0)
            {
                uint target = ids[(t / 61) % ids.Length];
                engine.TryTogglePolarity(target);
                engine.TrySetLodestoneField(target, 0.7f + ((t % 4) * 0.5f));
                engine.SetGlobalConductanceScale(0.8f + ((t % 3) * 0.4f));
            }
            if (t % 83 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    new Vector3(18.0f, 12.0f, 12.0f),
                    magnitude: 6.0f,
                    radiusMeters: 16.0f,
                    emittedTick: (ulong)t,
                    kind: (t % 2 == 0) ? CausalFluxKind.Thermal : CausalFluxKind.SeismicStrain,
                    sourcePillarId: 9));
            }

            engine.Step((ulong)t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.Equal(4, snapshotBuffer.NodeCount);
        Assert.Equal(4, snapshotBuffer.Frame.ActiveNodeCount);
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalHeatFlux));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanConductance));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanRectificationRatio));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanDeltaTempC));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalHeatRouted));
        Assert.True(snapshotBuffer.Frame.MeanConductance > 0.0f);
    }
}
