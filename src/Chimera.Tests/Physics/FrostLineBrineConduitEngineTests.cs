using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class FrostLineBrineConduitEngineTests
{
    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId fillMaterial,
        ushort fillTempK)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        Voxel fill = fillMaterial is MaterialId.LiquidWater or MaterialId.LiquidMagma
            ? Voxel.CreateFluid(fillMaterial, fillTempK, fluidDepth: 7)
            : Voxel.CreateSolid(fillMaterial, fillTempK);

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
    public void ComputeEutecticFreezeTempK_DepressesFreezingPointWithSalinity_AndGuardsInvalidInputs()
    {
        float pureWaterK = FrostLineBrineConduitEngine.ComputeEutecticFreezeTempK(0.0f);
        float midBrineK = FrostLineBrineConduitEngine.ComputeEutecticFreezeTempK(0.10f);
        float naclEutecticK = FrostLineBrineConduitEngine.ComputeEutecticFreezeTempK(FrostLineBrineConduitEngine.DefaultSalinityMassFraction);
        float cacl2BrineK = FrostLineBrineConduitEngine.ComputeEutecticFreezeTempK(FrostLineBrineConduitEngine.MaxSalinityMassFraction);

        Assert.Equal(273.15f, pureWaterK, precision: 3);
        Assert.Equal(252.0f, naclEutecticK, precision: 3);
        Assert.Equal(222.0f, cacl2BrineK, precision: 3);
        Assert.True(pureWaterK > midBrineK && midBrineK > naclEutecticK && naclEutecticK > cacl2BrineK);

        // NaN defaults to NaCl eutectic; out-of-range values clamp cleanly
        Assert.Equal(naclEutecticK, FrostLineBrineConduitEngine.ComputeEutecticFreezeTempK(float.NaN), precision: 3);
        Assert.Equal(pureWaterK, FrostLineBrineConduitEngine.ComputeEutecticFreezeTempK(-0.25f), precision: 3);
        Assert.Equal(cacl2BrineK, FrostLineBrineConduitEngine.ComputeEutecticFreezeTempK(0.95f), precision: 3);
    }

    [Fact]
    public void ChillerLoop_CoolsDownstreamNodes_WithDarcyWeisbachAndHydrostaticPressureDrop()
    {
        var engine = new FrostLineBrineConduitEngine();
        var world = new VoxelWorld();

        Vector3 chillerPos = new(10.5f, 70.5f, 10.5f);
        Vector3 levelPos = new(14.5f, 70.5f, 10.5f);
        Vector3 elevatedPos = new(18.5f, 76.5f, 10.5f);

        PopulateNeighborhood(world, chillerPos, MaterialId.RockGranite, 285);
        PopulateNeighborhood(world, levelPos, MaterialId.RockGranite, 285);
        PopulateNeighborhood(world, elevatedPos, MaterialId.RockGranite, 285);

        uint chillerId = engine.RegisterPipeNode(chillerPos, isChillerNode: true, initialTempK: 272.0f);
        uint levelId = engine.RegisterPipeNode(levelPos, isChillerNode: false, initialTempK: 272.0f);
        uint elevatedId = engine.RegisterPipeNode(elevatedPos, isChillerNode: false, initialTempK: 272.0f);

        Assert.True(engine.LinkPipeNodes(chillerId, levelId));
        Assert.True(engine.LinkPipeNodes(levelId, elevatedId));
        Assert.True(engine.LinkPipeNodes(elevatedId, chillerId));
        Assert.False(engine.LinkPipeNodes(chillerId, chillerId));
        Assert.False(engine.LinkPipeNodes(chillerId, 99999u));

        // Guard NaN and clamp chiller target temperature
        engine.SetChillerTargetTempK(float.NaN);
        Assert.Equal(FrostLineBrineConduitEngine.DefaultChillerTargetTempK, engine.ChillerTargetTempK);
        engine.SetChillerTargetTempK(100.0f);
        Assert.Equal(FrostLineBrineConduitEngine.MinChillerTargetTempK, engine.ChillerTargetTempK);
        engine.SetChillerTargetTempK(245.0f);
        Assert.Equal(245.0f, engine.ChillerTargetTempK);

        for (ulong t = 1; t <= 4800; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(chillerId, out FrostLineBrineConduitNode chiller));
        Assert.True(engine.TryGetNode(levelId, out FrostLineBrineConduitNode level));
        Assert.True(engine.TryGetNode(elevatedId, out FrostLineBrineConduitNode elevated));

        // Chiller actively cools loop well below freezing via enthalpy transport
        Assert.True(chiller.BrineTempK < 262.0f, $"Expected chiller brine < 262 K, got {chiller.BrineTempK} K.");
        Assert.True(level.BrineTempK < 268.0f, $"Expected level downstream brine < 268 K, got {level.BrineTempK} K.");
        Assert.True(elevated.BrineTempK < 271.0f, $"Expected elevated downstream brine < 271 K, got {elevated.BrineTempK} K.");
        Assert.True(chiller.BrineTempK < level.BrineTempK);
        Assert.True(chiller.BrineTempC < 0.0f);

        // Darcy-Weisbach friction & hydrostatic elevation drop across linked nodes
        Assert.True(chiller.ReynoldsNumber > 1000.0f);
        Assert.True(chiller.PressureDropKpa > 0.0f);
        Assert.True(level.PressureDropKpa > 0.0f);
        Assert.True(elevated.PressureDropKpa > 0.0f);
        Assert.True(chiller.MassFlowKgPerSec > 1.5f);
        Assert.True(level.MassFlowKgPerSec > 1.5f);
        Assert.True(chiller.PressureKpa > level.PressureKpa,
            $"Expected pump header ({chiller.PressureKpa} kPa) > downstream level ({level.PressureKpa} kPa).");
        Assert.True(level.PressureKpa > elevated.PressureKpa,
            $"Expected level node ({level.PressureKpa} kPa) > elevated node ({elevated.PressureKpa} kPa) due to hydrostatic head + friction.");

        // Light frost accretes on cold lines exposed to cavern humidity (stays Nominal below 1.5 mm threshold)
        Assert.True(chiller.FrostThicknessMm > 0.0f && chiller.FrostThicknessMm < 1.5f,
            $"Expected thin frost layer (0..1.5 mm) in dry granite, got {chiller.FrostThicknessMm} mm.");
        Assert.Equal(FrostLineBrineConduitStatus.Nominal, chiller.Status);

        FrostLineBrineConduitSnapshotFrame snap = engine.ReadSnapshot();
        Assert.Equal(4800UL, snap.MicroTickIndex);
        Assert.Equal(3, snap.ActiveNodeCount);
        Assert.Equal(1, snap.ChillerNodeCount);
        Assert.Equal(0, snap.BurstNodeCount);
    }

    [Fact]
    public void VoxelWorldCoupling_FreezesAdjacentLiquidWaterToIce_AndQuenchesLiquidMagmaToObsidian()
    {
        var engine = new FrostLineBrineConduitEngine();
        var world = new VoxelWorld();

        // 1) Water-freezing chiller neighborhood
        Vector3 waterNodePos = new(32.5f, 70.5f, 32.5f);
        PopulateNeighborhood(world, waterNodePos, MaterialId.RockBasalt, 272);
        int wx = 32;
        int wy = 70;
        int wz = 32;
        Voxel coldWater = Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 274, fluidDepth: 7);
        world.SetVoxel(wx + 1, wy, wz, coldWater);
        world.SetVoxel(wx - 1, wy, wz, coldWater);
        world.SetVoxel(wx, wy, wz + 1, coldWater);
        world.SetVoxel(wx, wy, wz - 1, coldWater);

        uint waterChillerId = engine.RegisterPipeNode(
            waterNodePos,
            isChillerNode: true,
            initialTempK: 256.0f,
            salinityMassFraction: FrostLineBrineConduitEngine.DefaultSalinityMassFraction);

        // 2) Magma-quenching chiller neighborhood (cooling lava edge at 1032 K -> RockObsidian <= 1020 K)
        Vector3 magmaNodePos = new(56.5f, 70.5f, 56.5f);
        PopulateNeighborhood(world, magmaNodePos, MaterialId.RockBasalt, 270);
        int mx = 56;
        int my = 70;
        int mz = 56;
        Voxel coolingMagma = Voxel.CreateFluid(MaterialId.LiquidMagma, temperatureK: 1032, fluidDepth: 7);
        world.SetVoxel(mx + 1, my, mz, coolingMagma);
        world.SetVoxel(mx - 1, my, mz, coolingMagma);

        uint magmaChillerId = engine.RegisterPipeNode(
            magmaNodePos,
            isChillerNode: true,
            initialTempK: 256.0f,
            salinityMassFraction: FrostLineBrineConduitEngine.DefaultSalinityMassFraction);

        engine.SetChillerTargetTempK(245.0f);

        int totalFrozenReported = 0;
        for (ulong t = 1; t <= 120; t++)
        {
            FrostLineBrineConduitSnapshotFrame frame = engine.Step(t, world);
            totalFrozenReported += frame.VoxelsFrozenCount;
        }

        Assert.True(totalFrozenReported >= 4, $"Expected at least 4 water voxels frozen, reported {totalFrozenReported}.");
        Assert.Equal(MaterialId.SolidIce, world.GetVoxel(wx + 1, wy, wz).Material);
        Assert.Equal(MaterialId.SolidIce, world.GetVoxel(wx - 1, wy, wz).Material);
        Assert.Equal(MaterialId.SolidIce, world.GetVoxel(wx, wy, wz + 1).Material);
        Assert.Equal(MaterialId.SolidIce, world.GetVoxel(wx, wy, wz - 1).Material);

        Assert.Equal(MaterialId.RockObsidian, world.GetVoxel(mx + 1, my, mz).Material);
        Assert.Equal(MaterialId.RockObsidian, world.GetVoxel(mx - 1, my, mz).Material);

        Assert.True(engine.TryGetNode(waterChillerId, out FrostLineBrineConduitNode waterNode));
        Assert.True(engine.TryGetNode(magmaChillerId, out FrostLineBrineConduitNode magmaNode));
        Assert.False(waterNode.IsBurst);
        Assert.False(magmaNode.IsBurst);
    }

    [Fact]
    public void FreezeBurst_AndOverpressureRupture_TransitionState_AndPurgeAndRepairRestoresCirculation()
    {
        var engine = new FrostLineBrineConduitEngine();
        var world = new VoxelWorld();

        // Pure water (salinity = 0 -> freeze point 273.15 K) cooled by 220 K chiller triggers SlushWarning -> BurstFrozen
        Vector3 freezePos = new(16.5f, 70.5f, 16.5f);
        PopulateNeighborhood(world, freezePos, MaterialId.RockGranite, 272);
        uint freezeNodeId = engine.RegisterPipeNode(
            freezePos,
            isChillerNode: true,
            initialTempK: 274.2f,
            salinityMassFraction: 0.0f);

        // Non-chiller line immersed in 1450 K magma superheats past 373.15 K -> BurstOverpressure
        Vector3 magmaPos = new(48.5f, 70.5f, 48.5f);
        PopulateNeighborhood(world, magmaPos, MaterialId.LiquidMagma, 1450);
        uint overpressureNodeId = engine.RegisterPipeNode(
            magmaPos,
            isChillerNode: false,
            initialTempK: 360.0f,
            salinityMassFraction: FrostLineBrineConduitEngine.DefaultSalinityMassFraction);

        engine.SetChillerTargetTempK(220.0f);

        bool sawSlushWarning = false;
        bool sawBurstFrozen = false;
        bool sawBurstOverpressure = false;

        for (ulong t = 1; t <= 600; t++)
        {
            engine.Step(t, world);

            if (engine.TryGetNode(freezeNodeId, out FrostLineBrineConduitNode fNode))
            {
                if (fNode.Status == FrostLineBrineConduitStatus.SlushWarning)
                {
                    sawSlushWarning = true;
                }
                else if (fNode.Status == FrostLineBrineConduitStatus.BurstFrozen)
                {
                    sawBurstFrozen = true;
                    Assert.True(fNode.IsBurst);
                    Assert.Equal(0.0f, fNode.MassFlowKgPerSec);
                    Assert.True(fNode.VentedEnthalpyKj > 0.0f);
                }
            }

            if (engine.TryGetNode(overpressureNodeId, out FrostLineBrineConduitNode oNode) &&
                oNode.Status == FrostLineBrineConduitStatus.BurstOverpressure)
            {
                sawBurstOverpressure = true;
                Assert.True(oNode.IsBurst);
                Assert.Equal(0.0f, oNode.MassFlowKgPerSec);
                Assert.True(oNode.VentedEnthalpyKj > 0.0f);
            }

            if (sawBurstFrozen && sawBurstOverpressure)
            {
                break;
            }
        }

        Assert.True(sawSlushWarning, "Expected low-salinity line to enter SlushWarning before freeze rupture.");
        Assert.True(sawBurstFrozen, "Expected low-salinity line cooled below eutectic - 1.5 K to enter BurstFrozen.");
        Assert.True(sawBurstOverpressure, "Expected magma-superheated line to exceed BurstPressureKpa and enter BurstOverpressure.");
        Assert.Equal(2, engine.LatestSnapshot.BurstNodeCount);

        // Purge & repair single node
        Assert.False(engine.PurgeAndRepairNode(99999u));
        Assert.True(engine.PurgeAndRepairNode(freezeNodeId));
        Assert.True(engine.TryGetNode(freezeNodeId, out FrostLineBrineConduitNode repairedFreeze));
        Assert.Equal(FrostLineBrineConduitStatus.Purged, repairedFreeze.Status);
        Assert.False(repairedFreeze.IsBurst);
        Assert.Equal(0.0f, repairedFreeze.FrostThicknessMm);
        Assert.True(repairedFreeze.BrineTempK >= repairedFreeze.EutecticFreezeTempK + 4.0f);
        Assert.True(repairedFreeze.MassFlowKgPerSec > 0.0f);

        // Raise chiller target above pure-water freezing point & clear magma around overpressure node,
        // letting the vented pipe cool below boiling before purging and restoring circulation.
        engine.SetChillerTargetTempK(280.0f);
        PopulateNeighborhood(world, magmaPos, MaterialId.RockBasalt, 285);
        for (ulong t = 601; t <= 840; t++)
        {
            engine.Step(t, world);
        }

        int purgedCount = engine.PurgeAllBurstNodes();
        Assert.True(purgedCount >= 1);

        for (ulong t = 841; t <= 870; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(freezeNodeId, out FrostLineBrineConduitNode resumedFreeze));
        Assert.True(engine.TryGetNode(overpressureNodeId, out FrostLineBrineConduitNode resumedOverpressure));
        Assert.Equal(FrostLineBrineConduitStatus.Nominal, resumedFreeze.Status);
        Assert.Equal(FrostLineBrineConduitStatus.Nominal, resumedOverpressure.Status);
        Assert.True(resumedFreeze.MassFlowKgPerSec > 1.5f);
        Assert.True(resumedOverpressure.MassFlowKgPerSec > 0.3f);
        Assert.Equal(0, engine.LatestSnapshot.BurstNodeCount);
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldAndSnapshotReadback_ZeroHeapAllocationAndZeroNaNs()
    {
        var engine = new FrostLineBrineConduitEngine();
        var world = new VoxelWorld();

        Vector3 p1 = new(12.5f, 70.5f, 12.5f);
        Vector3 p2 = new(16.5f, 70.5f, 12.5f);
        Vector3 p3 = new(20.5f, 72.5f, 12.5f);
        Vector3 p4 = new(24.5f, 70.5f, 12.5f);

        PopulateNeighborhood(world, p1, MaterialId.RockGranite, 280);
        PopulateNeighborhood(world, p2, MaterialId.LiquidWater, 278);
        PopulateNeighborhood(world, p3, MaterialId.SolidIce, 265);
        PopulateNeighborhood(world, p4, MaterialId.RockBasalt, 310);

        uint id1 = engine.RegisterPipeNode(p1, isChillerNode: true, initialTempK: 258.0f);
        uint id2 = engine.RegisterPipeNode(p2, isChillerNode: false, initialTempK: 262.0f);
        uint id3 = engine.RegisterPipeNode(p3, isChillerNode: false, initialTempK: 264.0f);
        uint id4 = engine.RegisterPipeNode(p4, isChillerNode: false, initialTempK: 268.0f);

        Assert.True(engine.LinkPipeNodes(id1, id2));
        Assert.True(engine.LinkPipeNodes(id2, id3));
        Assert.True(engine.LinkPipeNodes(id3, id4));
        Assert.True(engine.LinkPipeNodes(id4, id1));

        Span<FrostLineBrineConduitNode> copyBuffer = stackalloc FrostLineBrineConduitNode[FrostLineBrineConduitEngine.MaxNodes];

        // Warm up JIT & chunk/snapshot paths
        for (ulong t = 1; t <= 60; t++)
        {
            _ = engine.Step(t, world);
            _ = engine.TryGetNode(id1, out _);
            _ = engine.TryGetSnapshot(out _);
            _ = engine.ReadSnapshot();
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyNodesTo(copyBuffer);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            FrostLineBrineConduitSnapshotFrame snap = engine.Step(t, world);

            Assert.True(engine.TryGetSnapshot(out FrostLineBrineConduitSnapshotFrame readback));
            FrostLineBrineConduitSnapshotBuffer doubleBuf = engine.SnapshotBuffer.Current;
            Assert.True(doubleBuf.Initialized);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(readback.MicroTickIndex == t);
            Assert.True(doubleBuf.NodeCount == 4);

            Assert.True(float.IsFinite(snap.MeanBrineTempK));
            Assert.True(float.IsFinite(snap.MinBrineTempK));
            Assert.True(float.IsFinite(snap.MaxPressureKpa));
            Assert.True(float.IsFinite(snap.TotalEnthalpyFluxKw));
            Assert.True(float.IsFinite(snap.TotalMassFlowKgPerSec));
            Assert.True(float.IsFinite(snap.TotalVentedEnthalpyKj));
            Assert.True(float.IsFinite(snap.MeanFrostThicknessMm));

            int copied = engine.CopyNodesTo(copyBuffer);
            Assert.True(copied == 4);

            for (int i = 0; i < copied; i++)
            {
                ref readonly FrostLineBrineConduitNode n = ref copyBuffer[i];
                Assert.True(float.IsFinite(n.BrineTempK));
                Assert.True(float.IsFinite(n.PressureKpa));
                Assert.True(float.IsFinite(n.PressureDropKpa));
                Assert.True(float.IsFinite(n.MassFlowKgPerSec));
                Assert.True(float.IsFinite(n.EnthalpyFluxKw));
                Assert.True(float.IsFinite(n.VentedEnthalpyKj));
                Assert.True(float.IsFinite(n.FrostThicknessMm));
                Assert.True(float.IsFinite(n.ReynoldsNumber));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
