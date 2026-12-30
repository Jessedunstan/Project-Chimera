using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class MithrilAqueductSiphonEngineTests
{
    private static void PopulateAqueductSite(
        VoxelWorld world,
        Vector3 intakePos,
        Vector3 flowDir,
        float spanLengthMeters,
        float crestLiftMeters,
        float weirOffsetMeters,
        int waterLayers = 3,
        ushort waterTempK = 290,
        byte mudSilt = 0,
        bool sealedCrestVault = true,
        bool addWeirFloor = true,
        bool blockIntake = false)
    {
        int ix = (int)MathF.Floor(intakePos.X);
        int iy = (int)MathF.Floor(intakePos.Y);
        int iz = (int)MathF.Floor(intakePos.Z);

        // Basin floor and 3x4x3 intake reservoir column
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                world.SetVoxel(ix + dx, iy - 1, iz + dz, Voxel.CreateSolid(MaterialId.RockBasalt, waterTempK));
                for (int dy = 0; dy <= 3; dy++)
                {
                    if (dy < waterLayers)
                    {
                        world.SetVoxel(
                            ix + dx,
                            iy + dy,
                            iz + dz,
                            Voxel.CreateFluid(MaterialId.LiquidWater, waterTempK, fluidDepth: 7));
                        if (mudSilt > 0)
                        {
                            world.SetVoxelMudSilt(ix + dx, iy + dy, iz + dz, mudSilt);
                        }
                    }
                    else
                    {
                        world.SetVoxel(ix + dx, iy + dy, iz + dz, Voxel.Air);
                    }
                }
            }
        }

        if (blockIntake)
        {
            world.SetVoxel(ix, iy, iz, Voxel.CreateSolid(MaterialId.RockGranite, 290));
        }

        // Crest vault voxel (cx, cy + 1, cz) and mid-span breach drop voxel
        Vector3 crestPos = intakePos + (flowDir * (spanLengthMeters * 0.5f)) + new Vector3(0.0f, crestLiftMeters, 0.0f);
        int cx = (int)MathF.Floor(crestPos.X);
        int cy = (int)MathF.Floor(crestPos.Y);
        int cz = (int)MathF.Floor(crestPos.Z);
        world.SetVoxel(
            cx,
            cy + 1,
            cz,
            sealedCrestVault ? Voxel.CreateSolid(MaterialId.RockGranite, 290) : Voxel.Air);
        world.SetVoxel(cx, iy, cz, Voxel.Air);
        world.SetVoxel(cx, iy - 1, cz, Voxel.CreateSolid(MaterialId.RockBasalt, 290));

        // Weir outfall voxels
        Vector3 weirPos = intakePos + (flowDir * spanLengthMeters) + new Vector3(0.0f, weirOffsetMeters, 0.0f);
        int wx = (int)MathF.Floor(weirPos.X);
        int wy = (int)MathF.Floor(weirPos.Y);
        int wz = (int)MathF.Floor(weirPos.Z);
        for (int dy = 0; dy <= 2; dy++)
        {
            world.SetVoxel(wx, wy + dy, wz, Voxel.Air);
        }
        if (addWeirFloor)
        {
            world.SetVoxel(wx, wy - 1, wz, Voxel.CreateSolid(MaterialId.RockBasalt, 290));
        }
    }

    [Fact]
    public void AnalyticalHelpers_AndRegistrationBounds_AreDeterministicAndSafe()
    {
        float vpCold = MithrilAqueductSiphonEngine.ComputeVaporPressureKpa(273.15f);
        float vpWarm = MithrilAqueductSiphonEngine.ComputeVaporPressureKpa(320.0f);
        float vpHot = MithrilAqueductSiphonEngine.ComputeVaporPressureKpa(373.15f);
        float vpNaN = MithrilAqueductSiphonEngine.ComputeVaporPressureKpa(float.NaN);

        Assert.True(float.IsFinite(vpCold) && vpCold >= 0.611f);
        Assert.True(vpWarm > vpCold);
        Assert.True(vpHot > vpWarm);
        Assert.True(float.IsFinite(vpNaN) && vpNaN > 0.0f);

        float pLowLift = MithrilAqueductSiphonEngine.ComputeCrestPressureKpa(2.5f, 1.0f, 1.5f, 0.0f, 0.0f);
        float pHighLift = MithrilAqueductSiphonEngine.ComputeCrestPressureKpa(2.5f, 7.5f, 1.5f, 0.0f, 0.0f);
        float pSiltLoss = MithrilAqueductSiphonEngine.ComputeCrestPressureKpa(2.5f, 7.5f, 1.5f, 0.8f, 0.0f);
        float pAirLocked = MithrilAqueductSiphonEngine.ComputeCrestPressureKpa(2.5f, 7.5f, 0.0f, 0.0f, 1.0f);
        float pInvalid = MithrilAqueductSiphonEngine.ComputeCrestPressureKpa(float.NaN, float.PositiveInfinity, -5.0f, float.NaN, -1.0f);

        Assert.True(pLowLift > pHighLift);
        Assert.True(pHighLift > pSiltLoss);
        Assert.Equal(MithrilAqueductSiphonEngine.AtmosphericPressureKpa, pAirLocked, precision: 3);
        Assert.True(float.IsFinite(pInvalid) && pInvalid >= 0.5f);

        float qZero = MithrilAqueductSiphonEngine.ComputeWeirDischargeM3S(1.0f, 0.0f);
        float qLow = MithrilAqueductSiphonEngine.ComputeWeirDischargeM3S(1.0f, 0.25f);
        float qHigh = MithrilAqueductSiphonEngine.ComputeWeirDischargeM3S(1.0f, 1.0f);
        float qNaN = MithrilAqueductSiphonEngine.ComputeWeirDischargeM3S(float.NaN, 1.0f);

        Assert.Equal(0.0f, qZero);
        Assert.True(qHigh > qLow && qLow > 0.0f);
        Assert.Equal(0.0f, qNaN);

        var engine = new MithrilAqueductSiphonEngine();
        for (int i = 0; i < MithrilAqueductSiphonEngine.MaxNodes; i++)
        {
            uint id = engine.RegisterSiphon(new Vector3(i * 10.0f, 5.0f, 5.0f), Vector3.UnitX);
            Assert.NotEqual(0u, id);
        }

        Assert.Equal(MithrilAqueductSiphonEngine.MaxNodes, engine.NodeCount);
        Assert.Equal(0u, engine.RegisterSiphon(new Vector3(200.0f, 5.0f, 5.0f), Vector3.UnitX));

        Assert.False(engine.TryGetNode(9999u, out _));
        Assert.False(engine.TrySetBleedValve(9999u, false));
        Assert.False(engine.TryPrimeSiphon(9999u));
        Assert.False(engine.TryFlushSilt(9999u));
        Assert.False(engine.TrySetCrestLift(9999u, 2.0f));
        Assert.False(engine.TrySetCrestLift(1u, float.NaN));
        Assert.False(engine.TryTriggerBreach(9999u));
        Assert.False(engine.TryRepairSiphon(9999u));

        engine.Reset();
        Assert.Equal(0, engine.NodeCount);
        Assert.Equal(0, engine.LatestFrame.ActiveNodeCount);
    }

    [Fact]
    public void InvertedUBendPriming_AirLockVsBleedValve_AndWeirDischargeHead()
    {
        var world = new VoxelWorld();
        var engine = new MithrilAqueductSiphonEngine();

        // Node 1: submerged intake, open bleed valve, should prime and siphon over crest
        Vector3 p1 = new(4.5f, 6.0f, 4.5f);
        PopulateAqueductSite(world, p1, Vector3.UnitX, spanLengthMeters: 6.0f, crestLiftMeters: 2.5f, weirOffsetMeters: -1.0f, waterLayers: 3);
        uint primedId = engine.RegisterSiphon(
            p1,
            Vector3.UnitX,
            spanLengthMeters: 6.0f,
            crestLiftMeters: 2.5f,
            conduitRadiusMeters: 0.25f,
            weirOffsetMeters: -1.0f,
            profile: MithrilAqueductConduitProfile.RunicVaultedArch,
            bleedValveOpen: true,
            initialAirLockFraction01: 0.85f);

        // Node 2: low intake head (< 0.72 * crestLift), closed bleed valve, open crest roof -> stays AirLocked
        Vector3 p2 = new(4.5f, 6.0f, 18.5f);
        PopulateAqueductSite(world, p2, Vector3.UnitX, spanLengthMeters: 6.0f, crestLiftMeters: 6.0f, weirOffsetMeters: -1.0f, waterLayers: 2, sealedCrestVault: false);
        uint lockedId = engine.RegisterSiphon(
            p2,
            Vector3.UnitX,
            spanLengthMeters: 6.0f,
            crestLiftMeters: 6.0f,
            conduitRadiusMeters: 0.25f,
            weirOffsetMeters: -1.0f,
            profile: MithrilAqueductConduitProfile.DeepCrestSiphon,
            bleedValveOpen: false,
            initialAirLockFraction01: 0.65f);

        // Node 3: dry intake (0 water layers) -> drains air-lock to Dry
        Vector3 p3 = new(24.5f, 6.0f, 4.5f);
        PopulateAqueductSite(world, p3, Vector3.UnitX, spanLengthMeters: 6.0f, crestLiftMeters: 2.0f, weirOffsetMeters: -1.0f, waterLayers: 0);
        uint dryId = engine.RegisterSiphon(
            p3,
            Vector3.UnitX,
            spanLengthMeters: 6.0f,
            crestLiftMeters: 2.0f,
            weirOffsetMeters: -1.0f,
            bleedValveOpen: true,
            initialAirLockFraction01: 0.50f);

        for (ulong t = 1; t <= 180; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(primedId, out MithrilAqueductSiphonNode primedNode));
        Assert.True(engine.TryGetNode(lockedId, out MithrilAqueductSiphonNode lockedNode));
        Assert.True(engine.TryGetNode(dryId, out MithrilAqueductSiphonNode dryNode));

        Assert.True(primedNode.IsPrimed);
        Assert.Equal(MithrilAqueductSiphonStatus.Siphoning, primedNode.Status);
        Assert.True(primedNode.MassFlowKgPerSec > 5.0f);
        Assert.True(primedNode.WeirDischargeHeadMeters > 0.01f);
        Assert.True(primedNode.TotalTransferredWaterKg > 10.0f);

        Assert.True(lockedNode.IsAirLocked);
        Assert.Equal(MithrilAqueductSiphonStatus.AirLocked, lockedNode.Status);
        Assert.True(lockedNode.AirLockFraction01 > 0.65f);
        Assert.True(lockedNode.MassFlowKgPerSec < primedNode.MassFlowKgPerSec * 0.25f);

        Assert.Equal(MithrilAqueductSiphonStatus.Dry, dryNode.Status);
        Assert.Equal(0.0f, dryNode.MassFlowKgPerSec);

        // Manual prime on the air-locked node opens bleed valve and primes it
        Assert.True(engine.TryPrimeSiphon(lockedId));
        for (ulong t = 181; t <= 360; t++)
        {
            engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(lockedId, out MithrilAqueductSiphonNode nowPrimed));
        Assert.True(nowPrimed.IsPrimed);
        Assert.Equal(MithrilAqueductSiphonStatus.Siphoning, nowPrimed.Status);
        Assert.True(nowPrimed.MassFlowKgPerSec > 5.0f);
    }

    [Fact]
    public void CrestCavitationBleed_DropsPressureAndVentsVapor_OrPitsUnbledArch()
    {
        var world = new VoxelWorld();
        var fluxBus = new CausalFluxBus();
        var engine = new MithrilAqueductSiphonEngine();
        engine.AttachFluxBus(fluxBus);

        // Hot brine + high crest lift (9.6m) triggers sub-atmospheric cavitation at the crown
        Vector3 pBled = new(4.5f, 6.0f, 4.5f);
        PopulateAqueductSite(
            world,
            pBled,
            Vector3.UnitX,
            spanLengthMeters: 8.0f,
            crestLiftMeters: 9.6f,
            weirOffsetMeters: -2.0f,
            waterLayers: 3,
            waterTempK: 345);
        uint bledId = engine.RegisterSiphon(
            pBled,
            Vector3.UnitX,
            spanLengthMeters: 8.0f,
            crestLiftMeters: 9.6f,
            conduitRadiusMeters: 0.30f,
            weirOffsetMeters: -2.0f,
            bleedValveOpen: true,
            initialAirLockFraction01: 0.0f);

        Vector3 pUnbled = new(4.5f, 6.0f, 20.5f);
        PopulateAqueductSite(
            world,
            pUnbled,
            Vector3.UnitX,
            spanLengthMeters: 8.0f,
            crestLiftMeters: 9.6f,
            weirOffsetMeters: -2.0f,
            waterLayers: 3,
            waterTempK: 345);
        uint unbledId = engine.RegisterSiphon(
            pUnbled,
            Vector3.UnitX,
            spanLengthMeters: 8.0f,
            crestLiftMeters: 9.6f,
            conduitRadiusMeters: 0.30f,
            weirOffsetMeters: -2.0f,
            bleedValveOpen: false,
            initialAirLockFraction01: 0.0f);

        for (ulong t = 1; t <= 90; t++)
        {
            if ((t % 15UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(pBled, 4.0f, 8.0f, t, CausalFluxKind.Thermal, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(pUnbled, 4.0f, 8.0f, t, CausalFluxKind.Thermal, 1));
            }
            engine.Step(t, world, fluxBus: fluxBus);
        }

        Assert.True(engine.TryGetNode(bledId, out MithrilAqueductSiphonNode bledNode));
        Assert.True(engine.TryGetNode(unbledId, out MithrilAqueductSiphonNode unbledNode));

        Assert.True(bledNode.CrestAbsolutePressureKpa < MithrilAqueductSiphonEngine.AtmosphericPressureKpa);
        Assert.True(bledNode.TotalCavitationBledKg > 0.05f);
        Assert.True(bledNode.CavitationBleedCount >= 1u);
        Assert.Equal(1.0f, bledNode.ConduitIntegrity01);

        Assert.True(unbledNode.IsCavitating);
        Assert.Equal(MithrilAqueductSiphonStatus.Cavitating, unbledNode.Status);
        Assert.True(unbledNode.CavitationVaporFraction01 > bledNode.CavitationVaporFraction01);
        Assert.True(unbledNode.ConduitIntegrity01 < 1.0f);
        Assert.True(fluxBus.TotalEmittedCount > 0UL);
    }

    [Fact]
    public void SiltEntrainment_ScourFlush_BreachFloodVenting_AndThreePillarCoupling()
    {
        var world = new VoxelWorld();
        var hydrology = new DfPressurizedHydrologyEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new MithrilAqueductSiphonEngine();
        engine.AttachHydrology(hydrology);
        engine.AttachFluxBus(fluxBus);

        Vector3 intakePos = new(4.5f, 6.0f, 8.5f);
        PopulateAqueductSite(
            world,
            intakePos,
            Vector3.UnitX,
            spanLengthMeters: 8.0f,
            crestLiftMeters: 2.2f,
            weirOffsetMeters: -0.8f,
            waterLayers: 3,
            mudSilt: 3,
            sealedCrestVault: true,
            addWeirFloor: true);

        // Mirror intake reservoir and weir basin in DfPressurizedHydrologyEngine
        for (int dy = 0; dy <= 2; dy++)
        {
            hydrology.AddWater(4, 6 + dy, 8, 7);
            ref DfPressurizedFluidCell c = ref hydrology.GetCell(4, 6 + dy, 8);
            c.MudSilt = 3;
            c.PressureHeadKPa = 25.0f;
        }
        hydrology.SetSolid(12, 4, 8, MaterialId.RockBasalt);

        uint id = engine.RegisterSiphon(
            intakePos,
            Vector3.UnitX,
            spanLengthMeters: 8.0f,
            crestLiftMeters: 2.2f,
            conduitRadiusMeters: 0.28f,
            weirOffsetMeters: -0.8f,
            bleedValveOpen: true,
            initialAirLockFraction01: 0.0f);

        // 1. Run gentle flow first to accumulate entrained silt and verify VoxelWorld + Hydrology + FluxBus coupling
        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world, hydrology, fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out MithrilAqueductSiphonNode flowing));
        Assert.True(flowing.CoupledVoxelsSampled > 0);
        Assert.True(flowing.CoupledDfCellsSampled > 0);
        Assert.True(flowing.EntrainedSiltKg > 0.05f);
        Assert.True(fluxBus.TotalEmittedCount > 0UL);

        Vector3 weirPos = MithrilAqueductSiphonEngine.ComputeWeirPosition(in flowing);
        int wx = (int)MathF.Floor(weirPos.X);
        int wy = (int)MathF.Floor(weirPos.Y);
        int wz = (int)MathF.Floor(weirPos.Z);
        Voxel weirVoxel = world.GetVoxel(wx, wy, wz);
        Assert.True(weirVoxel.Material == MaterialId.LiquidWater && weirVoxel.FluidVolume > 0);

        Assert.True(hydrology.TryGetCellSample(wx, wy, wz, out DfPressurizedFluidCell hydroOut));
        Assert.True(hydroOut.WaterDepth > 0);
        Assert.True(hydroOut.FlowVelocityX > 0.0f);
        Assert.True(hydroOut.PressureHeadKPa > 0.0f);

        // 2. Manual silt flush scours & deposits silt onto the weir floor voxel
        Assert.True(engine.TryFlushSilt(id));
        for (ulong t = 121; t <= 220; t++)
        {
            engine.Step(t, world, hydrology, fluxBus);
        }
        byte weirFloorSilt = (byte)world.GetVoxelMudSilt(wx, wy - 1, wz);
        Assert.True(weirFloorSilt > 0);

        // 3. Structural breach flood venting & causal flux emission
        ulong fluxCountBeforeBreach = fluxBus.TotalEmittedCount;
        Assert.True(engine.TryTriggerBreach(id));
        for (ulong t = 221; t <= 280; t++)
        {
            engine.Step(t, world, hydrology, fluxBus);
        }

        Assert.True(engine.TryGetNode(id, out MithrilAqueductSiphonNode breached));
        Assert.True(breached.IsBreached);
        Assert.Equal(MithrilAqueductSiphonStatus.BreachFlooding, breached.Status);
        Assert.Equal(0.0f, breached.MassFlowKgPerSec);
        Assert.True(breached.BreachFloodRateKgPerSec > 4.0f);
        Assert.True(breached.TotalBreachVentedKg > 5.0f);
        Assert.True(breached.BreachEventCount >= 1u);
        Assert.True(fluxBus.TotalEmittedCount > fluxCountBeforeBreach);

        Vector3 crestPos = MithrilAqueductSiphonEngine.ComputeCrestPosition(in breached);
        int bx = (int)MathF.Floor(crestPos.X);
        int by = (int)MathF.Floor(breached.Position.Y);
        int bz = (int)MathF.Floor(crestPos.Z);
        Voxel breachVoxel = world.GetVoxel(bx, by, bz);
        Assert.True(breachVoxel.Material == MaterialId.LiquidWater && breachVoxel.FluidVolume > 0);

        Assert.True(hydrology.TryGetCellSample(bx, by, bz, out DfPressurizedFluidCell hydroBreach));
        Assert.True(hydroBreach.WaterDepth > 0);
        Assert.True(hydroBreach.FlowVelocityY < -1.0f);

        // 4. Clear lingering shockwave flux, then repair restores full integrity and halts breach flooding
        fluxBus.Clear();
        Assert.True(engine.TryRepairSiphon(id));
        engine.Step(281, world, hydrology, fluxBus);
        Assert.True(engine.TryGetNode(id, out MithrilAqueductSiphonNode repaired));
        Assert.False(repaired.IsBreached);
        Assert.Equal(1.0f, repaired.ConduitIntegrity01);
        Assert.Equal(0.0f, repaired.BreachFloodRateKgPerSec);
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishesLockFreeAlternatingBuffersWithoutAllocation()
    {
        var world = new VoxelWorld();
        var engine = new MithrilAqueductSiphonEngine();

        MithrilAqueductSiphonSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.True(initial.Initialized);
        Assert.Equal(0, initial.NodeCount);

        Vector3 p1 = new(4.5f, 6.0f, 4.5f);
        PopulateAqueductSite(world, p1, Vector3.UnitX, 6.0f, 2.5f, -1.0f, waterLayers: 3);
        uint id1 = engine.RegisterSiphon(p1, Vector3.UnitX, 6.0f, 2.5f, 0.24f, -1.0f, bleedValveOpen: true, initialAirLockFraction01: 0.1f);
        uint id2 = engine.RegisterSiphon(p1 + new Vector3(0.0f, 0.0f, 10.0f), Vector3.UnitZ, 6.0f, 2.5f, 0.24f, -1.0f, bleedValveOpen: false, initialAirLockFraction01: 0.6f);

        MithrilAqueductSiphonSnapshotFrame frame1 = engine.Step(1, world);
        MithrilAqueductSiphonSnapshot snap1 = engine.SnapshotBuffer.Current;

        Assert.NotSame(initial, snap1);
        Assert.True(snap1.Initialized);
        Assert.Equal(2, snap1.NodeCount);
        Assert.Equal(frame1.MicroTickIndex, snap1.Frame.MicroTickIndex);
        Assert.Equal(0.5f, snap1.OpenBleedValveRatio, precision: 4);
        Assert.Equal(id1, snap1.Nodes[0].NodeId);
        Assert.Equal(id2, snap1.Nodes[1].NodeId);

        MithrilAqueductSiphonSnapshotFrame frame2 = engine.Step(2, world);
        MithrilAqueductSiphonSnapshot snap2 = engine.SnapshotBuffer.Current;

        Assert.Same(initial, snap2);
        Assert.NotSame(snap1, snap2);
        Assert.Equal(frame2.MicroTickIndex, snap2.Frame.MicroTickIndex);
        Assert.Equal(2, snap2.NodeCount);

        var external = new MithrilAqueductSiphonSnapshot();
        engine.CaptureSnapshot(external);
        Assert.True(external.Initialized);
        Assert.Equal(2, external.NodeCount);
        Assert.Equal(frame2.TotalMassFlowKgPerSec, external.Frame.TotalMassFlowKgPerSec);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var world = new VoxelWorld();
        var hydrology = new DfPressurizedHydrologyEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new MithrilAqueductSiphonEngine();
        var externalSnapshot = new MithrilAqueductSiphonSnapshot();

        engine.AttachHydrology(hydrology);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(3.5f, 6.0f, 4.5f);
        Vector3 p2 = new(18.5f, 6.0f, 4.5f);
        Vector3 p3 = new(4.5f, 6.0f, 18.5f);
        Vector3 p4 = new(18.5f, 6.0f, 18.5f);

        PopulateAqueductSite(world, p1, Vector3.UnitX, 6.0f, 2.5f, -0.8f, waterLayers: 3, waterTempK: 292, mudSilt: 2, sealedCrestVault: true);
        PopulateAqueductSite(world, p2, -Vector3.UnitX, 7.0f, 8.8f, -1.2f, waterLayers: 3, waterTempK: 342, mudSilt: 1, sealedCrestVault: false);
        PopulateAqueductSite(world, p3, Vector3.UnitZ, 4.0f, 2.0f, -0.6f, waterLayers: 2, waterTempK: 288, mudSilt: 3, sealedCrestVault: true);
        PopulateAqueductSite(world, p4, -Vector3.UnitZ, 6.0f, 3.5f, -0.9f, waterLayers: 3, waterTempK: 300, mudSilt: 1, sealedCrestVault: true);

        for (int dy = 0; dy <= 2; dy++)
        {
            hydrology.AddWater(3, 6 + dy, 4, 7);
            hydrology.AddWater(18, 6 + dy, 4, 7);
            hydrology.AddWater(4, 6 + dy, 18, 6);
            hydrology.AddWater(18, 6 + dy, 18, 7);
        }

        uint id1 = engine.RegisterSiphon(p1, Vector3.UnitX, 6.0f, 2.5f, 0.24f, -0.8f, MithrilAqueductConduitProfile.RunicVaultedArch, bleedValveOpen: true, initialAirLockFraction01: 0.4f);
        uint id2 = engine.RegisterSiphon(p2, -Vector3.UnitX, 7.0f, 8.8f, 0.30f, -1.2f, MithrilAqueductConduitProfile.DeepCrestSiphon, bleedValveOpen: false, initialAirLockFraction01: 0.2f);
        uint id3 = engine.RegisterSiphon(p3, Vector3.UnitZ, 4.0f, 2.0f, 0.20f, -0.6f, MithrilAqueductConduitProfile.RunicVaultedArch, bleedValveOpen: true, initialAirLockFraction01: 0.5f);
        uint id4 = engine.RegisterSiphon(p4, -Vector3.UnitZ, 6.0f, 3.5f, 0.26f, -0.9f, MithrilAqueductConduitProfile.DeepCrestSiphon, bleedValveOpen: true, initialAirLockFraction01: 0.1f);

        // Warmup ticks including breach/repair/flush/cavitation/flux to materialize all voxel chunks and buffers
        for (ulong t = 1; t <= 160; t++)
        {
            if (t == 40)
            {
                engine.TryTriggerBreach(id3);
            }
            if (t == 80)
            {
                engine.TryRepairSiphon(id3);
                engine.TryFlushSilt(id1);
            }
            if ((t % 16UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 3.0f, 7.0f, t, CausalFluxKind.Thermal, 1));
            }
            hydrology.Step(t);
            engine.Step(t, world, hydrology, fluxBus);
            _ = engine.SnapshotBuffer.Current;
            engine.CaptureSnapshot(externalSnapshot);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x7A3D91C5U;
        for (ulong t = 161; t <= 1160; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 37UL) == 0UL)
            {
                bool openValves = (rng & 1U) == 0U;
                engine.SetAllBleedValves(openValves);
            }

            if ((t % 53UL) == 0UL)
            {
                uint target = (rng & 3U) switch
                {
                    0U => id1,
                    1U => id2,
                    2U => id3,
                    _ => id4
                };
                engine.TryPrimeSiphon(target);
                engine.TryFlushSilt(id1);
                engine.TrySetCrestLift(id2, 2.0f + ((rng >> 4) & 7U));
            }

            if ((t % 97UL) == 0UL)
            {
                engine.TryTriggerBreach(id3);
            }

            if ((t % 131UL) == 0UL)
            {
                engine.TryRepairSiphon(id3);
            }

            if ((t % 23UL) == 0UL)
            {
                float mag = 1.0f + ((rng >> 8) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 7.0f, t, CausalFluxKind.HydrologyPressure, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, mag * 0.7f, 7.0f, t, CausalFluxKind.Thermal, 3));
                fluxBus.Emit(CausalFluxQuantum.Create(
                    MithrilAqueductSiphonEngine.ComputeCrestPosition(in engine.Nodes[3]),
                    mag * 0.45f,
                    6.0f,
                    t,
                    CausalFluxKind.SeismicStrain,
                    4));
            }

            hydrology.Step(t);
            MithrilAqueductSiphonSnapshotFrame frame = engine.Step(t, world, hydrology, fluxBus);
            MithrilAqueductSiphonSnapshot published = engine.SnapshotBuffer.Current;
            engine.CaptureSnapshot(externalSnapshot);

            Assert.True(frame.ActiveNodeCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.NodeCount == 4);
            Assert.True(externalSnapshot.NodeCount == 4);
            Assert.True(float.IsFinite(frame.TotalMassFlowKgPerSec) && frame.TotalMassFlowKgPerSec >= 0.0f);
            Assert.True(float.IsFinite(frame.MeanCrestPressureKpa) && frame.MeanCrestPressureKpa >= 0.5f);
            Assert.True(float.IsFinite(frame.MinCrestPressureKpa) && frame.MinCrestPressureKpa >= 0.5f);
            Assert.True(float.IsFinite(frame.MeanAirLockFraction01) && frame.MeanAirLockFraction01 >= 0.0f && frame.MeanAirLockFraction01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanCavitationVapor01) && frame.MeanCavitationVapor01 >= 0.0f && frame.MeanCavitationVapor01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanWeirHeadMeters) && frame.MeanWeirHeadMeters >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalEntrainedSiltKg) && frame.TotalEntrainedSiltKg >= 0.0f);
            Assert.True(float.IsFinite(frame.MeanSiltChoke01) && frame.MeanSiltChoke01 >= 0.0f && frame.MeanSiltChoke01 <= 1.0f);
            Assert.True(float.IsFinite(frame.TotalTransferredWaterKg) && frame.TotalTransferredWaterKg >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalBreachVentedKg) && frame.TotalBreachVentedKg >= 0.0f);
            Assert.True(float.IsFinite(published.OpenBleedValveRatio) && published.OpenBleedValveRatio >= 0.0f && published.OpenBleedValveRatio <= 1.0f);

            for (int n = 0; n < published.NodeCount; n++)
            {
                ref readonly MithrilAqueductSiphonNode node = ref published.Nodes[n];
                Assert.True(node.IsActive == 1);
                Assert.True(float.IsFinite(node.IntakeHeadMeters) && node.IntakeHeadMeters >= 0.0f);
                Assert.True(float.IsFinite(node.OutletBackwaterMeters) && node.OutletBackwaterMeters >= 0.0f);
                Assert.True(float.IsFinite(node.DrivingHeadMeters) && node.DrivingHeadMeters >= 0.0f);
                Assert.True(float.IsFinite(node.CrestAbsolutePressureKpa) && node.CrestAbsolutePressureKpa >= 0.5f);
                Assert.True(float.IsFinite(node.AirLockFraction01) && node.AirLockFraction01 >= 0.0f && node.AirLockFraction01 <= 1.0f);
                Assert.True(float.IsFinite(node.PrimingProgress01) && node.PrimingProgress01 >= 0.0f && node.PrimingProgress01 <= 1.0f);
                Assert.True(float.IsFinite(node.CavitationVaporFraction01) && node.CavitationVaporFraction01 >= 0.0f && node.CavitationVaporFraction01 <= 1.0f);
                Assert.True(float.IsFinite(node.CavitationBleedRateKgPerSec) && node.CavitationBleedRateKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.WeirDischargeHeadMeters) && node.WeirDischargeHeadMeters >= 0.0f);
                Assert.True(float.IsFinite(node.FlowVelocityMps) && node.FlowVelocityMps >= 0.0f);
                Assert.True(float.IsFinite(node.MassFlowKgPerSec) && node.MassFlowKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.EntrainedSiltKg) && node.EntrainedSiltKg >= 0.0f);
                Assert.True(float.IsFinite(node.DepositedSiltFraction01) && node.DepositedSiltFraction01 >= 0.0f && node.DepositedSiltFraction01 <= 1.0f);
                Assert.True(float.IsFinite(node.ConduitIntegrity01) && node.ConduitIntegrity01 >= 0.0f && node.ConduitIntegrity01 <= 1.0f);
                Assert.True(float.IsFinite(node.BreachFloodRateKgPerSec) && node.BreachFloodRateKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.BrineTempK) &&
                            node.BrineTempK >= MithrilAqueductSiphonEngine.MinTempK &&
                            node.BrineTempK <= MithrilAqueductSiphonEngine.MaxTempK);
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(engine.TryGetNode(id1, out _));
        Assert.True(engine.TryGetNode(id4, out _));
    }
}
