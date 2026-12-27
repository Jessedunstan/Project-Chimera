using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class ElectrostaticDustPrecipitatorEngineTests
{
    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId fillMaterial,
        ushort fillTempK,
        byte strainQuantum = 0)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        VoxelSliderVector sliders = new VoxelSliderVector(
            moisture: fillMaterial == MaterialId.LiquidWater ? (byte)255 : (byte)40,
            floraTurfGrowth: 0,
            aggregateGravel: 0,
            strainAndSilt: strainQuantum);

        Voxel fill = fillMaterial == MaterialId.LiquidWater || fillMaterial == MaterialId.LiquidMagma
            ? Voxel.CreateFluid(fillMaterial, fillTempK, fluidDepth: 7)
            : Voxel.CreateSolid(fillMaterial, fillTempK, sliders: sliders);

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
    public void ComputeDeutschAndersonEfficiency_FollowsExponentialLaw_AndGuardsInvalidInputs()
    {
        float low = ElectrostaticDustPrecipitatorEngine.ComputeDeutschAndersonEfficiency(0.10f, 20.0f, 5.0f);
        float high = ElectrostaticDustPrecipitatorEngine.ComputeDeutschAndersonEfficiency(0.30f, 40.0f, 5.0f);

        Assert.InRange(low, 0.30f, 0.36f); // 1 - exp(-0.4) ~ 0.3297
        Assert.InRange(high, 0.90f, 0.92f); // 1 - exp(-2.4) ~ 0.9093
        Assert.True(high > low);

        Assert.Equal(0.0f, ElectrostaticDustPrecipitatorEngine.ComputeDeutschAndersonEfficiency(float.NaN, 30.0f, 5.0f));
        Assert.Equal(0.0f, ElectrostaticDustPrecipitatorEngine.ComputeDeutschAndersonEfficiency(-0.5f, 30.0f, 5.0f));
        Assert.Equal(0.0f, ElectrostaticDustPrecipitatorEngine.ComputeDeutschAndersonEfficiency(0.2f, 0.0f, 5.0f));
    }

    [Fact]
    public void CoronaDischargeAndDeutschAndersonCapture_CouplesWithVoxelWorldDustAshSporeStrata()
    {
        var engine = new ElectrostaticDustPrecipitatorEngine();
        var world = new VoxelWorld();

        Vector3 siltPos = new(12.5f, 70.5f, 12.5f);
        Vector3 sporePos = new(24.5f, 70.5f, 12.5f);

        PopulateNeighborhood(world, siltPos, MaterialId.SoilSilt, 295, strainQuantum: 24);
        PopulateNeighborhood(world, sporePos, MaterialId.FloraSporeCap, 292, strainQuantum: 12);

        uint siltEspId = engine.RegisterPrecipitator(siltPos, targetVoltageKv: 50.0f, airflowM3PerSec: 4.5f, plateAreaM2: 40.0f);
        uint sporeEspId = engine.RegisterPrecipitator(sporePos, targetVoltageKv: 50.0f, airflowM3PerSec: 4.5f, plateAreaM2: 40.0f);

        Assert.True(siltEspId > 0u);
        Assert.True(sporeEspId > 0u);

        // Guard NaN voltage clamping
        engine.SetTargetVoltageKv(float.NaN);
        Assert.Equal(ElectrostaticDustPrecipitatorEngine.DefaultTargetVoltageKv, engine.GlobalTargetVoltageKv);
        engine.SetTargetVoltageKv(50.0f);

        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(siltEspId, out ElectrostaticPrecipitatorNode siltNode));
        Assert.True(engine.TryGetNode(sporeEspId, out ElectrostaticPrecipitatorNode sporeNode));

        Assert.Equal(ElectrostaticPrecipitatorStatus.Nominal, siltNode.Status);
        Assert.Equal(ElectrostaticPrecipitatorStatus.Nominal, sporeNode.Status);
        Assert.True(siltNode.CoronaVoltageKv > 48.0f);
        Assert.True(siltNode.CoronaCurrentMa > 20.0f);
        Assert.True(siltNode.CollectionEfficiency01 > 0.70f,
            $"Expected Deutsch-Anderson efficiency > 70%, got {siltNode.CollectionEfficiency01 * 100.0f:F1}%.");
        Assert.True(siltNode.OutletParticulateMgM3 < siltNode.InletParticulateMgM3 * 0.35f);
        Assert.True(siltNode.CaptureRateMgPerSec > 50.0f);
        Assert.True(siltNode.AmbientDustMgM3 > sporeNode.AmbientDustMgM3);
        Assert.True(sporeNode.AmbientSporeMgM3 > siltNode.AmbientSporeMgM3);
        Assert.True(siltNode.OzoneProductionMgPerSec > 0.0f);
        Assert.True(siltNode.LocalOzonePpm > 0.0f);
        Assert.True(siltNode.PowerDrawKw > 1.5f);

        ElectrostaticPrecipitatorSnapshotFrame snap = engine.ReadSnapshot();
        Assert.Equal(2, snap.ActiveNodeCount);
        Assert.True(snap.CoupledVoxelsStepped >= 54);
        Assert.True(snap.ScrubbedVoxelsCount > 0, "Expected active ESP to scrub dust strain from surrounding voxels.");
    }

    [Fact]
    public void PlateSaturationAndAutomatedRapping_DislodgesDustIntoHopper_AndRespectsHopperFull()
    {
        var engine = new ElectrostaticDustPrecipitatorEngine();
        engine.SetAmbientParticulateLoad(dustMgM3: 12000.0f, ashMgM3: 3000.0f, sporeMgM3: 1000.0f);

        uint id = engine.RegisterPrecipitator(
            new Vector3(10.0f, 64.0f, 10.0f),
            targetVoltageKv: 52.0f,
            airflowM3PerSec: 8.0f,
            plateAreaM2: 45.0f,
            autoRappingEnabled: true,
            plateCapacityKg: 0.25f,
            hopperCapacityKg: 0.45f);

        bool sawRapping = false;
        bool sawHopperFull = false;

        for (ulong t = 1; t <= 1200; t++)
        {
            engine.Step(t, voxelVolume: null);
            Assert.True(engine.TryGetNode(id, out ElectrostaticPrecipitatorNode node));

            if (node.Status == ElectrostaticPrecipitatorStatus.Rapping)
            {
                sawRapping = true;
            }

            if (node.Status == ElectrostaticPrecipitatorStatus.HopperFull)
            {
                sawHopperFull = true;
                break;
            }
        }

        Assert.True(sawRapping, "Expected automated rapping cycle once plate saturation reached 85%.");
        Assert.True(sawHopperFull, "Expected HopperFull once repeated rap cycles filled the mineral hopper.");
        Assert.True(engine.TryGetNode(id, out ElectrostaticPrecipitatorNode fullNode));
        Assert.True(fullNode.RapCycleCount >= 1u);
        Assert.True(fullNode.HopperDustMassKg >= 0.44f);

        float emptiedKg = engine.EmptyHopper(id);
        Assert.True(emptiedKg >= 0.44f);
        engine.Step(1201UL, voxelVolume: null);
        Assert.True(engine.TryGetNode(id, out ElectrostaticPrecipitatorNode resumed));
        Assert.NotEqual(ElectrostaticPrecipitatorStatus.HopperFull, resumed.Status);
        Assert.Equal(0.0f, resumed.HopperDustMassKg);
    }

    [Fact]
    public void HighMoistureAndOvervoltage_TriggersArcOverFault_AndResetsCleanly()
    {
        var engine = new ElectrostaticDustPrecipitatorEngine();
        var world = new VoxelWorld();

        Vector3 wetPos = new(16.5f, 68.5f, 16.5f);
        PopulateNeighborhood(world, wetPos, MaterialId.LiquidWater, 290);

        uint id = engine.RegisterPrecipitator(wetPos, targetVoltageKv: 78.0f);

        bool sawFault = false;
        for (ulong t = 1; t <= 180; t++)
        {
            engine.Step(t, world);
            Assert.True(engine.TryGetNode(id, out ElectrostaticPrecipitatorNode n));
            if (n.IsArcOverFault)
            {
                sawFault = true;
                Assert.Equal(0.0f, n.CoronaCurrentMa);
                Assert.Equal(0.0f, n.PowerDrawKw);
                Assert.True(n.ArcOverCount >= 1u);
                break;
            }
        }

        Assert.True(sawFault, "Expected high humidity + 78 kV overvoltage to trip SparkOver arc-over fault.");
        Assert.Equal(1, engine.LatestSnapshot.FaultedNodeCount);

        Assert.True(engine.ResetArcOverFault(id));
        Assert.False(engine.ResetArcOverFault(99999u));

        for (ulong t = 181; t <= 240; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(id, out ElectrostaticPrecipitatorNode recovered));
        Assert.False(recovered.IsArcOverFault);
        Assert.Equal(ElectrostaticPrecipitatorStatus.Nominal, recovered.Status);
        Assert.True(recovered.TargetVoltageKv < recovered.SparkOverVoltageKv);
        Assert.True(recovered.CoronaCurrentMa > 0.0f);
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldAndSnapshotReadback_ZeroHeapAllocationAndZeroNaNs()
    {
        var engine = new ElectrostaticDustPrecipitatorEngine();
        var world = new VoxelWorld();

        Vector3 p1 = new(10.5f, 70.5f, 10.5f);
        Vector3 p2 = new(18.5f, 70.5f, 10.5f);
        Vector3 p3 = new(26.5f, 70.5f, 10.5f);

        PopulateNeighborhood(world, p1, MaterialId.SoilSilt, 293, strainQuantum: 16);
        PopulateNeighborhood(world, p2, MaterialId.RockBituminousCoal, 310, strainQuantum: 20);
        PopulateNeighborhood(world, p3, MaterialId.FloraSporeCap, 290, strainQuantum: 10);

        uint id1 = engine.RegisterPrecipitator(p1, 48.0f);
        uint id2 = engine.RegisterPrecipitator(p2, 50.0f);
        uint id3 = engine.RegisterPrecipitator(p3, 46.0f);

        Span<ElectrostaticPrecipitatorNode> copyBuffer =
            stackalloc ElectrostaticPrecipitatorNode[ElectrostaticDustPrecipitatorEngine.MaxNodes];

        // Warm up JIT & snapshot paths
        for (ulong t = 1; t <= 60; t++)
        {
            _ = engine.Step(t, world);
            _ = engine.TryGetNode(id1, out _);
            _ = engine.TryGetNode(id2, out _);
            _ = engine.TryGetNode(id3, out _);
            _ = engine.TryGetSnapshot(out _);
            _ = engine.ReadSnapshot();
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyUnitsTo(copyBuffer);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            ElectrostaticPrecipitatorSnapshotFrame snap = engine.Step(t, world);

            Assert.True(engine.TryGetSnapshot(out ElectrostaticPrecipitatorSnapshotFrame readback));
            ElectrostaticPrecipitatorSnapshotBuffer doubleBuf = engine.SnapshotBuffer.Current;
            Assert.True(doubleBuf.Initialized);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(readback.MicroTickIndex == t);
            Assert.True(doubleBuf.NodeCount == 3);

            Assert.True(float.IsFinite(snap.MeanCoronaVoltageKv));
            Assert.True(float.IsFinite(snap.TotalCoronaCurrentMa));
            Assert.True(float.IsFinite(snap.MeanCollectionEfficiency01));
            Assert.True(float.IsFinite(snap.MeanInletParticulateMgM3));
            Assert.True(float.IsFinite(snap.MeanOutletParticulateMgM3));
            Assert.True(float.IsFinite(snap.TotalCaptureRateMgPerSec));
            Assert.True(float.IsFinite(snap.TotalHopperDustMassKg));
            Assert.True(float.IsFinite(snap.MeanPlateSaturation01));
            Assert.True(float.IsFinite(snap.TotalOzoneProductionMgPerSec));
            Assert.True(float.IsFinite(snap.PeakOzonePpm));
            Assert.True(float.IsFinite(snap.TotalPowerDrawKw));

            int copied = engine.CopyUnitsTo(copyBuffer);
            Assert.True(copied == 3);

            for (int i = 0; i < copied; i++)
            {
                ref readonly ElectrostaticPrecipitatorNode n = ref copyBuffer[i];
                Assert.True(float.IsFinite(n.CoronaVoltageKv));
                Assert.True(float.IsFinite(n.CoronaCurrentMa));
                Assert.True(float.IsFinite(n.CollectionEfficiency01));
                Assert.True(float.IsFinite(n.CaptureRateMgPerSec));
                Assert.True(float.IsFinite(n.PlateSaturation01));
                Assert.True(float.IsFinite(n.HopperDustMassKg));
                Assert.True(float.IsFinite(n.LocalOzonePpm));
                Assert.True(float.IsFinite(n.PowerDrawKw));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
