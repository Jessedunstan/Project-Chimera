using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class AetherStormSailEngineTests
{
    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId fillMaterial,
        ushort fillTempK,
        byte mudSiltLevel = 0)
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
                    Voxel v = fillMaterial == MaterialId.None
                        ? Voxel.Air
                        : Voxel.CreateSolid(fillMaterial, fillTempK);
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, v);
                    if (mudSiltLevel > 0 && fillMaterial != MaterialId.None)
                    {
                        world.SetVoxelMudSilt(cx + dx, cy + dy, cz + dz, mudSiltLevel);
                    }
                }
            }
        }
    }

    [Fact]
    public void AnalyticalAetherDriftAndGaleScaling_VerifyScalingAndGuards()
    {
        // 1. Inception threshold scales with moisture/rig mode and guards invalid inputs
        float threshMastDry = AetherStormSailEngine.ComputeInceptionThreshold(
            288.15f, 0.0f, 0.0f, AetherStormSailRigMode.GaleEmitterMast);
        float threshMastWet = AetherStormSailEngine.ComputeInceptionThreshold(
            288.15f, 0.9f, 0.0f, AetherStormSailRigMode.GaleEmitterMast);
        float threshBlowerDry = AetherStormSailEngine.ComputeInceptionThreshold(
            288.15f, 0.0f, 0.0f, AetherStormSailRigMode.AirCurtainBlower);

        Assert.True(threshMastWet > threshMastDry);
        Assert.True(threshBlowerDry < threshMastDry);

        float threshNaN = AetherStormSailEngine.ComputeInceptionThreshold(
            float.NaN, -5.0f, float.NegativeInfinity, AetherStormSailRigMode.GaleEmitterMast);
        Assert.True(float.IsFinite(threshNaN) && threshNaN is >= 3.5f and <= 20.0f);

        // 2. Stormfire arc threshold stays safely above inception and guards NaN/negative inputs
        float arcClean = AetherStormSailEngine.ComputeStormfireArcThreshold(
            288.15f, 0.0f, 0.0f, threshMastDry, AetherStormSailRigMode.GaleEmitterMast);
        float arcDusty = AetherStormSailEngine.ComputeStormfireArcThreshold(
            288.15f, 0.4f, 0.9f, threshMastDry, AetherStormSailRigMode.GaleEmitterMast);
        Assert.True(arcClean >= threshMastDry + 8.0f);
        Assert.True(arcDusty < arcClean);

        float arcNaN = AetherStormSailEngine.ComputeStormfireArcThreshold(
            float.NaN, float.NaN, -1.0f, threshMastDry, AetherStormSailRigMode.AirCurtainBlower);
        Assert.True(float.IsFinite(arcNaN) && arcNaN >= threshMastDry + 8.0f);

        // 3. Aether-drift current is zero at/below inception or on NaN/negative, scales monotonically above
        Assert.Equal(0.0f, AetherStormSailEngine.ComputeAetherDriftCurrent(
            float.NaN, threshMastDry, arcClean, 0.0f, AetherStormSailRigMode.GaleEmitterMast));
        Assert.Equal(0.0f, AetherStormSailEngine.ComputeAetherDriftCurrent(
            -12.0f, threshMastDry, arcClean, 0.0f, AetherStormSailRigMode.GaleEmitterMast));
        Assert.Equal(0.0f, AetherStormSailEngine.ComputeAetherDriftCurrent(
            threshMastDry, threshMastDry, arcClean, 0.0f, AetherStormSailRigMode.GaleEmitterMast));

        float driftLow = AetherStormSailEngine.ComputeAetherDriftCurrent(
            threshMastDry + 4.0f, threshMastDry, arcClean, 0.0f, AetherStormSailRigMode.GaleEmitterMast);
        float driftHigh = AetherStormSailEngine.ComputeAetherDriftCurrent(
            threshMastDry + 16.0f, threshMastDry, arcClean, 0.0f, AetherStormSailRigMode.GaleEmitterMast);
        float driftPreArc = AetherStormSailEngine.ComputeAetherDriftCurrent(
            arcClean - 0.1f, threshMastDry, arcClean, 0.0f, AetherStormSailRigMode.GaleEmitterMast);
        float driftCollapsed = AetherStormSailEngine.ComputeAetherDriftCurrent(
            arcClean + 0.1f, threshMastDry, arcClean, 0.5f, AetherStormSailRigMode.GaleEmitterMast);
        Assert.True(driftHigh > driftLow && driftLow > 0.0f);
        Assert.True(driftCollapsed < driftPreArc);

        // 4. Gale thrust & purge flow scaling + NaN/negative guards + arcing penalty
        AetherStormSailEngine.ComputeGaleThrustAndPurge(
            float.NaN, -4.0f, false, AetherStormSailRigMode.GaleEmitterMast,
            out float thrustNaN, out float purgeNaN);
        Assert.Equal(0.0f, thrustNaN);
        Assert.Equal(0.0f, purgeNaN);

        AetherStormSailEngine.ComputeGaleThrustAndPurge(
            -3.0f, 10.0f, false, AetherStormSailRigMode.GaleEmitterMast,
            out float thrustNeg, out float purgeNeg);
        Assert.Equal(0.0f, thrustNeg);
        Assert.Equal(0.0f, purgeNeg);

        AetherStormSailEngine.ComputeGaleThrustAndPurge(
            driftHigh, 28.0f, false, AetherStormSailRigMode.GaleEmitterMast,
            out float mastThrust, out float mastPurge);
        AetherStormSailEngine.ComputeGaleThrustAndPurge(
            driftHigh, 28.0f, false, AetherStormSailRigMode.AirCurtainBlower,
            out float blowerThrust, out float blowerPurge);
        AetherStormSailEngine.ComputeGaleThrustAndPurge(
            driftHigh, 28.0f, true, AetherStormSailRigMode.GaleEmitterMast,
            out float arcThrust, out float arcPurge);

        Assert.True(mastThrust > blowerThrust);
        Assert.True(blowerPurge > mastPurge);
        Assert.True(arcThrust < mastThrust);
        Assert.True(arcPurge < mastPurge);

        // 5. Engine setter guards & MaxNodes capacity enforcement
        var engine = new AetherStormSailEngine();
        engine.SetGlobalChargeScale(float.NaN);
        Assert.Equal(1.0f, engine.GlobalChargeScale);
        engine.SetGlobalChargeScale(-2.0f);
        Assert.Equal(0.0f, engine.GlobalChargeScale);
        engine.SetGlobalChargeScale(10.0f);
        Assert.Equal(2.5f, engine.GlobalChargeScale);
        engine.SetGlobalChargeScale(1.0f);

        uint id = engine.RegisterStormSail(Vector3.Zero, Vector3.UnitX, targetRuneCharge: 20.0f);
        Assert.NotEqual(0u, id);
        Assert.False(engine.TrySetRuneCharge(id, float.NaN));
        Assert.False(engine.TrySetThrustDirection(id, Vector3.Zero));
        Assert.False(engine.TrySetThrustDirection(id, new Vector3(float.NaN, 0.0f, 0.0f)));
        Assert.False(engine.TryGetNode(999u, out _));

        for (int i = 1; i < AetherStormSailEngine.MaxNodes; i++)
        {
            Assert.NotEqual(0u, engine.RegisterStormSail(new Vector3(i * 2.0f, 0.0f, 0.0f), Vector3.UnitX));
        }
        Assert.Equal(0u, engine.RegisterStormSail(new Vector3(40.0f, 0.0f, 0.0f), Vector3.UnitX));
    }

    [Fact]
    public void VoxelWorldUnifiedFieldFluxBusCoupling_PurgesDownstreamSiltAndTriggersStormfireArc()
    {
        var engine = new AetherStormSailEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);

        Vector3 pos = new(12.0f, 12.0f, 12.0f);
        PopulateNeighborhood(world, pos, MaterialId.RockGranite, 290, mudSiltLevel: 2);

        // Downstream silt corridor along +X (steps 1..4, dy -1..0)
        for (int step = 1; step <= 4; step++)
        {
            for (int dy = -1; dy <= 0; dy++)
            {
                int wx = 12 + step;
                int wy = 12 + dy;
                int wz = 12;
                world.SetVoxel(wx, wy, wz, Voxel.CreateSolid(MaterialId.RockBasalt, 290));
                Assert.True(world.SetVoxelMudSilt(wx, wy, wz, 3));
            }
        }

        uint id = engine.RegisterStormSail(
            pos,
            Vector3.UnitX,
            targetRuneCharge: 26.0f,
            rigMode: AetherStormSailRigMode.AirCurtainBlower);
        Assert.NotEqual(0u, id);

        // Phase 1: Gale thrust + mud-silt purge below stormfire arc threshold
        bool observedPurgeDraft = false;
        for (int t = 0; t < 360; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
            if (engine.TryGetNode(id, out var stepNode) &&
                stepNode.Status == AetherStormSailStatus.PurgeDrafting)
            {
                observedPurgeDraft = true;
            }
        }

        Assert.True(engine.TryGetNode(id, out var purgeNode));
        Assert.True(observedPurgeDraft);
        Assert.True(purgeNode.CoupledVoxelsSampled > 0);
        Assert.True(purgeNode.GaleThrustNewtons > 0.0f);
        Assert.True(purgeNode.PurgeDraftFlowM3PerS > 0.0f);
        Assert.True(purgeNode.PurgedVoxelCount > 0);
        Assert.True(purgeNode.DustPurgedMassKg > 0.0f);

        int remainingDownstreamSilt = 0;
        for (int step = 1; step <= 4; step++)
        {
            for (int dy = -1; dy <= 0; dy++)
            {
                remainingDownstreamSilt += world.GetVoxel(12 + step, 12 + dy, 12).CustomData.MudSiltLevel;
            }
        }
        Assert.True(remainingDownstreamSilt < 24);

        Assert.True(unifiedField.TryGetCell(12, 12, 12, out UnifiedCellState nodeCell));
        Assert.True(nodeCell.ThermalEnthalpyJ > 0.0f);
        Assert.True(unifiedField.TryGetCell(14, 12, 12, out UnifiedCellState downstreamCell));
        Assert.True(downstreamCell.ElasticStressPa > 0.0f);
        Assert.True(fluxBus.TotalEmittedCount > 0);

        // Phase 2: Over-charge past stormfire arc threshold & verify arc discharge + flux emission
        Assert.True(engine.TrySetRuneCharge(id, 60.0f));
        fluxBus.Emit(CausalFluxQuantum.Create(
            pos, magnitude: 4.0f, radiusMeters: 6.0f, emittedTick: 360UL, CausalFluxKind.HydrologyPressure, 5));

        ulong emittedBeforeArc = fluxBus.TotalEmittedCount;
        for (int t = 360; t < 480; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(id, out var arcNode));
        Assert.True(arcNode.IsStormfireArcing);
        Assert.Equal(AetherStormSailStatus.StormfireArcing, arcNode.Status);
        Assert.True(arcNode.ArcStressLoad > 0.5f);
        Assert.True(arcNode.StormfireArcHeatRate > 200.0f);
        Assert.True(arcNode.SailTempK > AetherStormSailEngine.AmbientCavernTempK);
        Assert.True(fluxBus.TotalEmittedCount > emittedBeforeArc);

        float emittedThermal = fluxBus.Sample(pos, CausalFluxKind.Thermal, 479UL);
        float emittedKinetic = fluxBus.Sample(pos, CausalFluxKind.KineticShockwave, 479UL);
        Assert.True(emittedThermal > 0.0f);
        Assert.True(emittedKinetic > 0.0f);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_ZeroSteadyStateGcAndFiniteTelemetry()
    {
        var engine = new AetherStormSailEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var snapshotBuffer = new AetherStormSailSnapshotBuffer();

        uint[] ids = new uint[4];
        for (int i = 0; i < ids.Length; i++)
        {
            Vector3 p = new(8.0f + (i * 6.0f), 10.0f, 10.0f);
            PopulateNeighborhood(world, p, MaterialId.RockGranite, 292, mudSiltLevel: 2);
            for (int step = 1; step <= 4; step++)
            {
                world.SetVoxel((int)p.X + step, 10, 10, Voxel.CreateSolid(MaterialId.RockBasalt, 292));
                world.SetVoxelMudSilt((int)p.X + step, 10, 10, 3);
            }

            ids[i] = engine.RegisterStormSail(
                p,
                Vector3.UnitX,
                targetRuneCharge: 18.0f + (i * 10.0f),
                rigMode: (AetherStormSailRigMode)(i % 2));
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
            if (t % 73 == 0)
            {
                uint target = ids[(t / 73) % ids.Length];
                engine.TrySetRuneCharge(target, (t % 2 == 0) ? 58.0f : 24.0f);
                engine.SetGlobalChargeScale(0.85f + ((t % 5) * 0.12f));
            }
            if (t % 89 == 0)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    new Vector3(14.0f, 10.0f, 10.0f),
                    magnitude: 5.0f,
                    radiusMeters: 12.0f,
                    emittedTick: (ulong)t,
                    kind: (t % 2 == 0) ? CausalFluxKind.Thermal : CausalFluxKind.HydrologyPressure,
                    sourcePillarId: 7));
            }

            engine.Step((ulong)t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.Equal(4, snapshotBuffer.NodeCount);
        Assert.Equal(4, snapshotBuffer.Frame.ActiveNodeCount);
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalGaleThrustNewtons));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalPurgeDraftFlowM3PerS));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalAetherDriftCurrent));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanRuneCharge));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanSailTempK));
        Assert.InRange(
            snapshotBuffer.Frame.MeanSailTempK,
            AetherStormSailEngine.MinTempK,
            AetherStormSailEngine.MaxTempK);
    }
}
