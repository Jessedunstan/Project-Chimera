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

public sealed class RunestoneTideWeirEngineTests
{
    private static void PopulateBasaltWeirSite(
        VoxelWorld world,
        Vector3 position,
        Vector3 flowDir,
        ushort ambientTempK = 284,
        byte upstreamFluidVolume = 210,
        byte upstreamSiltLevel = 0,
        float crestStrain01 = 0.0f,
        bool includeDownstreamWater = false)
    {
        Vector3 flatDir = new(flowDir.X, 0.0f, flowDir.Z);
        Vector3 safeDir = flatDir.LengthSquared() > 1e-6f ? Vector3.Normalize(flatDir) : Vector3.UnitX;

        int wx = (int)MathF.Floor(position.X);
        int wy = (int)MathF.Floor(position.Y);
        int wz = (int)MathF.Floor(position.Z);

        // Basalt weir abutment masonry and crest stone
        for (int dy = -1; dy <= 1; dy++)
        {
            Voxel crest = dy >= 0
                ? Voxel.CreateSolid(MaterialId.RockBasalt, ambientTempK).WithStrainNormalized(crestStrain01)
                : Voxel.CreateSolid(MaterialId.RockBasalt, ambientTempK);
            world.SetVoxel(wx, wy + dy, wz, crest);
        }

        // Upstream reservoir pool envelope (dx,dz in [-1..1], dy in [0..3])
        Vector3 upPos = position - (safeDir * 2.10f);
        int ux = (int)MathF.Floor(upPos.X);
        int uy = (int)MathF.Floor(upPos.Y);
        int uz = (int)MathF.Floor(upPos.Z);

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                world.SetVoxel(
                    ux + dx,
                    uy - 1,
                    uz + dz,
                    Voxel.CreateSolid(MaterialId.RockBasalt, ambientTempK));

                for (int dy = 0; dy <= 3; dy++)
                {
                    if (upstreamFluidVolume > 0 && dy <= 1)
                    {
                        Voxel fluid = Voxel.CreateFluid(
                            MaterialId.LiquidWater,
                            ambientTempK,
                            fluidVolume: upstreamFluidVolume).WithMudSiltLevel(upstreamSiltLevel);
                        world.SetVoxel(ux + dx, uy + dy, uz + dz, fluid);
                    }
                    else
                    {
                        Voxel cell = upstreamSiltLevel > 0 && dy == 0
                            ? Voxel.CreateSolid(MaterialId.SoilSilt, ambientTempK).WithMudSiltLevel(upstreamSiltLevel)
                            : Voxel.Air.WithMudSiltLevel(dy == 0 ? upstreamSiltLevel : (byte)0);
                        world.SetVoxel(ux + dx, uy + dy, uz + dz, cell);
                    }
                }
            }
        }

        // Downstream outfall plunge basin envelope (dy in [0..2])
        Vector3 downPos = position + (safeDir * 2.40f);
        int ox = (int)MathF.Floor(downPos.X);
        int oy = (int)MathF.Floor(downPos.Y);
        int oz = (int)MathF.Floor(downPos.Z);

        world.SetVoxel(ox, oy - 1, oz, Voxel.CreateSolid(MaterialId.RockBasalt, ambientTempK));
        for (int dy = 0; dy <= 2; dy++)
        {
            Voxel outVox = includeDownstreamWater
                ? Voxel.CreateFluid(MaterialId.LiquidWater, ambientTempK, fluidVolume: 255)
                : Voxel.Air;
            world.SetVoxel(ox, oy + dy, oz, outVox);
        }
    }

    [Fact]
    public void AnalyticalHelpers_PositionHelpers_RegistrationBounds_AndReset_AreDeterministicAndSafe()
    {
        float qZero = RunestoneTideWeirEngine.ComputeTorricelliCrestDischargeM3PerSec(1.65f, 4.20f, 0.001f, 0.0f);
        float qLow = RunestoneTideWeirEngine.ComputeTorricelliCrestDischargeM3PerSec(1.65f, 4.20f, 0.25f, 0.0f);
        float qHigh = RunestoneTideWeirEngine.ComputeTorricelliCrestDischargeM3PerSec(1.65f, 4.20f, 0.90f, 0.0f);
        float qSilted = RunestoneTideWeirEngine.ComputeTorricelliCrestDischargeM3PerSec(1.65f, 4.20f, 0.90f, 0.95f);
        float qNaN = RunestoneTideWeirEngine.ComputeTorricelliCrestDischargeM3PerSec(float.NaN, 4.20f, float.NaN, float.NaN);

        Assert.Equal(0.0f, qZero);
        Assert.True(qLow > 0.0f);
        Assert.True(qHigh > qLow);
        Assert.True(qSilted < qHigh && qSilted > 0.0f);
        Assert.Equal(0.0f, qNaN);

        float gZero = RunestoneTideWeirEngine.ComputeFloodGateUnderflowM3PerSec(2.0f, 0.0f, 2.5f, 0.2f, 0.0f);
        float gLow = RunestoneTideWeirEngine.ComputeFloodGateUnderflowM3PerSec(2.0f, 0.25f, 2.5f, 0.2f, 0.0f);
        float gHigh = RunestoneTideWeirEngine.ComputeFloodGateUnderflowM3PerSec(2.0f, 0.90f, 2.5f, 0.2f, 0.0f);
        float gTailwater = RunestoneTideWeirEngine.ComputeFloodGateUnderflowM3PerSec(2.0f, 0.90f, 2.5f, 1.8f, 0.0f);
        float gSilted = RunestoneTideWeirEngine.ComputeFloodGateUnderflowM3PerSec(2.0f, 0.90f, 2.5f, 0.2f, 0.90f);
        float gNaN = RunestoneTideWeirEngine.ComputeFloodGateUnderflowM3PerSec(2.0f, float.NaN, 2.5f, 0.2f, 0.0f);

        Assert.Equal(0.0f, gZero);
        Assert.True(gLow > 0.0f);
        Assert.True(gHigh > gLow);
        Assert.True(gTailwater < gHigh);
        Assert.True(gSilted < gHigh);
        Assert.Equal(0.0f, gNaN);

        float loadLow = RunestoneTideWeirEngine.ComputeCrestHydrostaticLoadKPa(1.0f, 0.0f);
        float loadHigh = RunestoneTideWeirEngine.ComputeCrestHydrostaticLoadKPa(3.5f, 45.0f);
        float loadNaN = RunestoneTideWeirEngine.ComputeCrestHydrostaticLoadKPa(float.NaN, float.PositiveInfinity);

        Assert.True(loadHigh > loadLow);
        Assert.True(float.IsFinite(loadNaN) && loadNaN >= 0.0f);

        var engine = new RunestoneTideWeirEngine();
        uint sanId = engine.RegisterWeir(
            new Vector3(float.NaN, 5.0f, float.PositiveInfinity),
            Vector3.Zero,
            RunestoneWeirKind.NotchedBasaltCrest,
            crestWidthMeters: 999.0f,
            notchWidthMeters: 0.01f,
            crestElevationMeters: -4.0f,
            initialGateAperture01: 4.0f,
            cisternCapacityM3: 99999.0f,
            initialUpstreamHeadMeters: 50.0f);

        Assert.True(sanId > 0u);
        Assert.True(engine.TryGetNode(sanId, out RunestoneTideWeirNode sanNode));
        Assert.True(float.IsFinite(sanNode.Position.X) && float.IsFinite(sanNode.Position.Z));
        Assert.Equal(Vector3.UnitX, sanNode.FlowDirection);
        Assert.Equal(RunestoneTideWeirEngine.MaxCrestWidthMeters, sanNode.CrestWidthMeters);
        Assert.Equal(RunestoneTideWeirEngine.MinCrestElevationMeters, sanNode.CrestElevationMeters);
        Assert.Equal(1.0f, sanNode.FloodGateAperture01);
        Assert.Equal(RunestoneTideWeirEngine.MaxCisternCapacityM3, sanNode.CisternCapacityM3);
        Assert.Equal(12.0f, sanNode.UpstreamHeadMeters);

        Vector3 upPos = RunestoneTideWeirEngine.ComputeUpstreamPoolPosition(in sanNode);
        Vector3 crestPos = RunestoneTideWeirEngine.ComputeSpillwayCenterPosition(in sanNode);
        Vector3 outPos = RunestoneTideWeirEngine.ComputeOutfallPlungePosition(in sanNode);
        Assert.True(upPos.X < sanNode.Position.X);
        Assert.True(crestPos.Y > sanNode.Position.Y);
        Assert.True(outPos.X > sanNode.Position.X);

        for (int i = 1; i < RunestoneTideWeirEngine.MaxWeirs; i++)
        {
            uint extra = engine.RegisterWeir(new Vector3(i * 4.0f, 5.0f, 0.0f), Vector3.UnitZ);
            Assert.True(extra > 0u);
        }

        Assert.Equal(RunestoneTideWeirEngine.MaxWeirs, engine.WeirCount);
        uint overflow = engine.RegisterWeir(new Vector3(100.0f, 5.0f, 0.0f), Vector3.UnitX);
        Assert.Equal(0u, overflow);
        Assert.False(engine.TryGetNode(9999u, out _));

        engine.Step(1);
        Assert.True(engine.LatestFrame.ActiveWeirCount == RunestoneTideWeirEngine.MaxWeirs);

        engine.Reset();
        Assert.Equal(0, engine.WeirCount);
        Assert.Equal(0, engine.LatestFrame.ActiveWeirCount);
        Assert.Equal(0UL, engine.LatestFrame.MicroTickIndex);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.WeirCount);

        uint afterResetId = engine.RegisterWeir(Vector3.Zero, Vector3.UnitX);
        Assert.Equal(1u, afterResetId);
    }

    [Fact]
    public void NotchedBasaltWeirCresting_AndFloodGateControl_DriveTorricelliDischargeAndCounterweight()
    {
        var world = new VoxelWorld();
        var engine = new RunestoneTideWeirEngine();
        Vector3 pos = new(10.5f, 6.0f, 10.5f);
        PopulateBasaltWeirSite(world, pos, Vector3.UnitX, upstreamFluidVolume: 230);

        uint id1 = engine.RegisterWeir(
            pos,
            Vector3.UnitX,
            RunestoneWeirKind.NotchedBasaltCrest,
            crestWidthMeters: 4.5f,
            notchWidthMeters: 1.8f,
            crestElevationMeters: 1.50f,
            initialGateAperture01: 0.0f,
            cisternCapacityM3: 90.0f,
            initialUpstreamHeadMeters: 2.30f,
            autoSluiceHammer: false);

        float addedInflow = engine.AddUpstreamInflow(id1, 14.0f);
        Assert.True(addedInflow > 0.0f);
        Assert.Equal(0.0f, engine.AddUpstreamInflow(id1, -5.0f));
        Assert.Equal(0.0f, engine.AddUpstreamInflow(999u, 10.0f));

        RunestoneTideWeirSnapshotFrame crestFrame = default;
        for (ulong t = 1; t <= 12; t++)
        {
            crestFrame = engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(id1, out RunestoneTideWeirNode crestNode));
        Assert.True(crestNode.IsOvertopping);
        Assert.True(crestNode.OvertoppingHeadMeters > 0.05f);
        Assert.True(crestNode.TorricelliDischargeM3PerSec > 0.1f);
        Assert.True(crestNode.TotalDischargedM3 > 0.0f);
        Assert.Equal(RunestoneWeirStatus.SpillwayCresting, crestNode.Status);
        Assert.Equal(1, crestFrame.CrestingCount);

        // Reject invalid apertures, accept valid target aperture, and observe counterweight + gate discharge
        Assert.False(engine.SetFloodGateAperture(id1, float.NaN));
        Assert.False(engine.SetFloodGateAperture(999u, 0.5f));
        Assert.Equal(0, engine.SetAllFloodGateApertures(float.PositiveInfinity));

        Assert.True(engine.SetFloodGateAperture(id1, 0.85f));
        for (ulong t = 13; t <= 90; t++)
        {
            engine.AddUpstreamInflow(id1, 0.6f);
            crestFrame = engine.Step(t, world);
        }

        Assert.True(engine.TryGetNode(id1, out RunestoneTideWeirNode gateNode));
        Assert.True(gateNode.FloodGateAperture01 > 0.70f);
        Assert.True(gateNode.CounterweightAngleRad > 0.15f);
        Assert.Equal(RunestoneWeirStatus.FloodGateDischarging, gateNode.Status);
        Assert.Equal(1, crestFrame.GateDischargingCount);

        int allUpdated = engine.SetAllFloodGateApertures(0.40f);
        Assert.Equal(1, allUpdated);
        Assert.True(engine.TryGetNode(id1, out RunestoneTideWeirNode afterAll));
        Assert.Equal(0.40f, afterAll.TargetGateAperture01);

        // AbyssalFloodGate high-head counterweight relief lift opens gate automatically above 1.55x crest
        var abyssalEngine = new RunestoneTideWeirEngine();
        uint idAbyssal = abyssalEngine.RegisterWeir(
            pos,
            Vector3.UnitX,
            RunestoneWeirKind.AbyssalFloodGate,
            crestWidthMeters: 5.0f,
            notchWidthMeters: 1.8f,
            crestElevationMeters: 1.20f,
            initialGateAperture01: 0.0f,
            cisternCapacityM3: 150.0f,
            initialUpstreamHeadMeters: 3.80f,
            autoSluiceHammer: false);

        for (ulong t = 1; t <= 30; t++)
        {
            abyssalEngine.AddUpstreamInflow(idAbyssal, 1.5f);
            abyssalEngine.Step(t, world);
        }

        Assert.True(abyssalEngine.TryGetNode(idAbyssal, out RunestoneTideWeirNode abyssalNode));
        Assert.True(abyssalNode.FloodGateAperture01 > 0.10f);
    }

    [Fact]
    public void SluiceHammerSurge_SiltChoking_ClearSilt_AndStructuralStrain_BehaveEndToEnd()
    {
        var fluxBus = new CausalFluxBus();
        var engine = new RunestoneTideWeirEngine();
        engine.AttachFluxBus(fluxBus);

        uint idHammer = engine.RegisterWeir(
            new Vector3(16.5f, 8.0f, 16.5f),
            Vector3.UnitZ,
            RunestoneWeirKind.SluiceHammerSpillway,
            crestWidthMeters: 4.0f,
            notchWidthMeters: 1.6f,
            crestElevationMeters: 1.60f,
            initialGateAperture01: 0.20f,
            cisternCapacityM3: 80.0f,
            initialUpstreamHeadMeters: 2.05f,
            autoSluiceHammer: false);

        Assert.False(engine.TriggerSluiceHammer(999u));
        Assert.False(engine.SetAutoSluiceHammer(999u, true));
        Assert.False(engine.ClearSiltCrest(999u));

        Assert.True(engine.TriggerSluiceHammer(idHammer));
        RunestoneTideWeirSnapshotFrame surgeFrame = engine.Step(1, fluxBus: fluxBus);

        Assert.True(engine.TryGetNode(idHammer, out RunestoneTideWeirNode surged));
        Assert.Equal(1u, surged.SluiceHammerStrikeCount);
        Assert.True(surged.SluiceHammerImpulseKPa >= 18.0f);
        Assert.Equal(RunestoneWeirStatus.SluiceHammerSurging, surged.Status);
        Assert.Equal(1, surgeFrame.SurgingCount);

        Vector3 plungePos = RunestoneTideWeirEngine.ComputeOutfallPlungePosition(in surged);
        Assert.True(fluxBus.Sample(plungePos, CausalFluxKind.KineticShockwave, 1) > 0.0f);
        Assert.True(fluxBus.Sample(plungePos, CausalFluxKind.HydrologyPressure, 1) > 0.0f);

        // Enable auto sluice-hammer and advance until fatigue decays and waterwheel recharges
        Assert.Equal(1, engine.SetAllAutoSluiceHammers(true));
        uint strikesBeforeAuto = surged.SluiceHammerStrikeCount;
        for (ulong t = 2; t <= 420; t++)
        {
            engine.AddUpstreamInflow(idHammer, 0.8f);
            engine.Step(t, fluxBus: fluxBus);
        }

        Assert.True(engine.TryGetNode(idHammer, out RunestoneTideWeirNode autoStruck));
        Assert.True(autoStruck.SluiceHammerStrikeCount > strikesBeforeAuto);

        // Silt-bed choking in low-velocity ponding regime + ClearSiltCrest recovery
        var siltWorld = new VoxelWorld();
        var siltEngine = new RunestoneTideWeirEngine();
        Vector3 siltPos = new(12.5f, 6.0f, 12.5f);
        PopulateBasaltWeirSite(
            siltWorld,
            siltPos,
            Vector3.UnitX,
            upstreamFluidVolume: 0,
            upstreamSiltLevel: 3,
            includeDownstreamWater: true);

        uint idSilt = siltEngine.RegisterWeir(
            siltPos,
            Vector3.UnitX,
            RunestoneWeirKind.NotchedBasaltCrest,
            crestWidthMeters: 4.5f,
            notchWidthMeters: 1.5f,
            crestElevationMeters: 0.60f,
            initialGateAperture01: 0.0f,
            cisternCapacityM3: RunestoneTideWeirEngine.MinCisternCapacityM3,
            initialUpstreamHeadMeters: 0.55f,
            autoSluiceHammer: false);

        for (ulong t = 1; t <= 1200; t++)
        {
            siltEngine.Step(t, siltWorld);
        }

        Assert.True(siltEngine.TryGetNode(idSilt, out RunestoneTideWeirNode chokedNode));
        Assert.True(chokedNode.SiltCrestAccumulation01 >= RunestoneTideWeirEngine.SiltChokeThreshold01);
        Assert.True(chokedNode.IsSiltChoked);
        Assert.Equal(RunestoneWeirStatus.SiltChoked, chokedNode.Status);

        float siltBeforeClear = chokedNode.SiltCrestAccumulation01;
        Assert.True(siltEngine.ClearSiltCrest(idSilt));
        siltEngine.Step(1201, siltWorld);

        Assert.True(siltEngine.TryGetNode(idSilt, out RunestoneTideWeirNode clearedNode));
        Assert.True(clearedNode.SiltCrestAccumulation01 < siltBeforeClear - 0.50f);
        Assert.False(clearedNode.IsSiltChoked);

        // StructuralStrained regime from strained crest basalt + surge/seismic shock
        var strainWorld = new VoxelWorld();
        var strainBus = new CausalFluxBus();
        var strainEngine = new RunestoneTideWeirEngine();
        Vector3 strainPos = new(24.5f, 6.0f, 24.5f);
        PopulateBasaltWeirSite(
            strainWorld,
            strainPos,
            Vector3.UnitX,
            upstreamFluidVolume: 240,
            crestStrain01: 1.0f);

        uint idStrain = strainEngine.RegisterWeir(
            strainPos,
            Vector3.UnitX,
            RunestoneWeirKind.SluiceHammerSpillway,
            crestWidthMeters: 4.0f,
            notchWidthMeters: 1.5f,
            crestElevationMeters: 1.50f,
            initialGateAperture01: 0.10f,
            cisternCapacityM3: 120.0f,
            initialUpstreamHeadMeters: 6.50f,
            autoSluiceHammer: false);

        strainEngine.TriggerAllSluiceHammers();
        strainBus.Emit(CausalFluxQuantum.Create(strainPos, 35.0f, 8.0f, 1, CausalFluxKind.SeismicStrain, 9));
        strainBus.Emit(CausalFluxQuantum.Create(strainPos, 25.0f, 8.0f, 1, CausalFluxKind.StructuralCaveIn, 9));
        RunestoneTideWeirSnapshotFrame strainFrame = strainEngine.Step(1, strainWorld, fluxBus: strainBus);

        Assert.True(strainEngine.TryGetNode(idStrain, out RunestoneTideWeirNode strainedNode));
        Assert.True(strainedNode.StructuralLoadRatio01 >= RunestoneTideWeirEngine.StrainAlertThreshold01);
        Assert.Equal(RunestoneWeirStatus.StructuralStrained, strainedNode.Status);
        Assert.Equal(1, strainFrame.StrainedCount);
    }

    [Fact]
    public void CouplingWithVoxelWorld_DfPressurizedHydrology_AndCausalFluxBus_PropagatesWaterSiltAndFlux()
    {
        var world = new VoxelWorld();
        var hydrology = new DfPressurizedHydrologyEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        var engine = new RunestoneTideWeirEngine();

        engine.AttachHydrology(hydrology, offsetX: 0, offsetY: 0, offsetZ: 0);
        engine.AttachFluxBus(fluxBus);

        Vector3 pos = new(10.5f, 4.0f, 10.5f);
        PopulateBasaltWeirSite(
            world,
            pos,
            Vector3.UnitX,
            upstreamFluidVolume: 230,
            upstreamSiltLevel: 3,
            includeDownstreamWater: false);

        uint id = engine.RegisterWeir(
            pos,
            Vector3.UnitX,
            RunestoneWeirKind.SluiceHammerSpillway,
            crestWidthMeters: 4.5f,
            notchWidthMeters: 1.8f,
            crestElevationMeters: 1.40f,
            initialGateAperture01: 0.55f,
            cisternCapacityM3: 110.0f,
            initialUpstreamHeadMeters: 3.10f,
            autoSluiceHammer: true);

        Assert.True(engine.TryGetNode(id, out RunestoneTideWeirNode initialNode));
        Vector3 upPos = RunestoneTideWeirEngine.ComputeUpstreamPoolPosition(in initialNode);
        Vector3 downPos = RunestoneTideWeirEngine.ComputeOutfallPlungePosition(in initialNode);

        int hxUp = (int)MathF.Floor(upPos.X);
        int hyUp = (int)MathF.Floor(upPos.Y);
        int hzUp = (int)MathF.Floor(upPos.Z);
        hydrology.AddWater(hxUp, hyUp, hzUp, 6);
        hydrology.GetCell(hxUp, hyUp, hzUp).MudSilt = 2;

        int hxDown = (int)MathF.Floor(downPos.X);
        int hyDown = (int)MathF.Floor(downPos.Y);
        int hzDown = (int)MathF.Floor(downPos.Z);
        hydrology.GetCell(hxDown, hyDown, hzDown).MudSilt = 3;

        // Emit upstream hydrology pressure impulse so CausalFluxBus boosts recharge
        fluxBus.Emit(CausalFluxQuantum.Create(upPos, 8.0f, 6.0f, 1, CausalFluxKind.HydrologyPressure, 12));

        RunestoneTideWeirSnapshotFrame frame = default;
        for (ulong t = 1; t <= 60; t++)
        {
            if (t == 12)
            {
                engine.TriggerSluiceHammer(id);
            }
            engine.AddUpstreamInflow(id, 0.9f);
            frame = engine.Step(t, world);
        }

        Assert.True(frame.CoupledVoxelsStepped > 0);
        Assert.True(frame.CoupledDfCellsStepped > 0);
        Assert.True(engine.TryGetNode(id, out RunestoneTideWeirNode coupledNode));
        Assert.True(coupledNode.TotalSiltScouredKg > 0.0f);

        // VoxelWorld downstream outfall cell receives discharged water
        Voxel outVoxel = world.GetVoxel(hxDown, hyDown, hzDown);
        Assert.Equal(MaterialId.LiquidWater, outVoxel.Material);
        Assert.True(outVoxel.FluidVolume > 0);

        // At least one upstream voxel had its mud silt level scoured below initial level 3
        byte minUpstreamSilt = 3;
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                byte lvl = (byte)world.GetVoxel(hxUp + dx, hyUp, hzUp + dz).CustomData.MudSilt;
                if (lvl < minUpstreamSilt)
                {
                    minUpstreamSilt = lvl;
                }
            }
        }
        Assert.True(minUpstreamSilt < 3);

        // DfPressurizedHydrology downstream cell receives water, velocity, pressure, and suspended silt
        Assert.True(hydrology.TryGetCellSample(hxDown, hyDown, hzDown, out DfPressurizedFluidCell downCell));
        Assert.True(downCell.WaterDepth > 0);
        Assert.True(downCell.FlowVelocityX > 0.0f);
        Assert.True(downCell.PressureHeadKPa > 0.0f);
        Assert.True(downCell.SuspendedSilt > 0 || downCell.MudSilt < 3);

        // CausalFluxBus received weir discharge flux
        Assert.True(fluxBus.Sample(downPos, CausalFluxKind.HydrologyPressure, 60) > 0.0f);
    }

    [Fact]
    public void DoubleBufferedSnapshot_LockFreeSwapsAndCaptureSnapshot_AreConsistent()
    {
        var world = new VoxelWorld();
        var engine = new RunestoneTideWeirEngine();

        RunestoneTideWeirSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.True(initial.Initialized);
        Assert.Equal(0, initial.WeirCount);

        Vector3 p1 = new(8.5f, 5.0f, 8.5f);
        Vector3 p2 = new(20.5f, 5.0f, 8.5f);
        PopulateBasaltWeirSite(world, p1, Vector3.UnitX);
        PopulateBasaltWeirSite(world, p2, Vector3.UnitZ);

        uint id1 = engine.RegisterWeir(p1, Vector3.UnitX, RunestoneWeirKind.NotchedBasaltCrest, initialGateAperture01: 0.25f);
        uint id2 = engine.RegisterWeir(p2, Vector3.UnitZ, RunestoneWeirKind.AbyssalFloodGate, initialGateAperture01: 0.75f);

        RunestoneTideWeirSnapshotFrame frame1 = engine.Step(1, world);
        RunestoneTideWeirSnapshot snap1 = engine.SnapshotBuffer.Current;

        Assert.NotSame(initial, snap1);
        Assert.True(snap1.Initialized);
        Assert.Equal(2, snap1.WeirCount);
        Assert.Equal(frame1.MicroTickIndex, snap1.Frame.MicroTickIndex);
        Assert.Equal(id1, snap1.Nodes[0].NodeId);
        Assert.Equal(id2, snap1.Nodes[1].NodeId);
        Assert.Equal(0.50f, snap1.MeanGateAperture01, precision: 3);

        RunestoneTideWeirSnapshotFrame frame2 = engine.Step(2, world);
        RunestoneTideWeirSnapshot snap2 = engine.SnapshotBuffer.Current;

        Assert.Same(initial, snap2);
        Assert.NotSame(snap1, snap2);
        Assert.Equal(frame2.MicroTickIndex, snap2.Frame.MicroTickIndex);
        Assert.Equal(2, snap2.WeirCount);

        var external = new RunestoneTideWeirSnapshot();
        engine.CaptureSnapshot(external);
        Assert.True(external.Initialized);
        Assert.Equal(2, external.WeirCount);
        Assert.Equal(frame2.TotalDischargeM3PerSec, external.Frame.TotalDischargeM3PerSec);
        Assert.Equal(snap2.MeanGateAperture01, external.MeanGateAperture01, precision: 4);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var world = new VoxelWorld();
        var hydrology = new DfPressurizedHydrologyEngine(28, 16, 28);
        var fluxBus = new CausalFluxBus();
        var engine = new RunestoneTideWeirEngine();
        var externalSnapshot = new RunestoneTideWeirSnapshot();

        engine.AttachHydrology(hydrology);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(19.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 19.5f);
        Vector3 p4 = new(19.5f, 6.0f, 19.5f);

        PopulateBasaltWeirSite(world, p1, Vector3.UnitX, upstreamFluidVolume: 220, upstreamSiltLevel: 1);
        PopulateBasaltWeirSite(world, p2, -Vector3.UnitX, upstreamFluidVolume: 180, upstreamSiltLevel: 2);
        PopulateBasaltWeirSite(world, p3, Vector3.UnitZ, upstreamFluidVolume: 240, upstreamSiltLevel: 3, crestStrain01: 0.35f);
        PopulateBasaltWeirSite(world, p4, -Vector3.UnitZ, upstreamFluidVolume: 140, upstreamSiltLevel: 2);

        uint id1 = engine.RegisterWeir(p1, Vector3.UnitX, RunestoneWeirKind.NotchedBasaltCrest, 4.2f, 1.6f, 1.6f, 0.25f, 80.0f, 2.2f, true);
        uint id2 = engine.RegisterWeir(p2, -Vector3.UnitX, RunestoneWeirKind.AbyssalFloodGate, 5.4f, 1.9f, 1.9f, 0.60f, 140.0f, 2.6f, false);
        uint id3 = engine.RegisterWeir(p3, Vector3.UnitZ, RunestoneWeirKind.SluiceHammerSpillway, 3.8f, 1.5f, 1.4f, 0.15f, 65.0f, 2.8f, true);
        uint id4 = engine.RegisterWeir(p4, -Vector3.UnitZ, RunestoneWeirKind.NotchedBasaltCrest, 6.0f, 2.2f, 2.4f, 0.40f, 210.0f, 1.7f, true);

        // Warmup >= 20 ticks (30 ticks materializes mod-6 VoxelWorld chunks, hydrology cells, flux ring, & both snapshots)
        for (ulong t = 1; t <= 30; t++)
        {
            if ((t % 10UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 3.0f, 6.0f, t, CausalFluxKind.HydrologyPressure, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, 5.0f, 6.0f, t, CausalFluxKind.KineticShockwave, 2));
            }

            hydrology.Step(t);
            engine.Step(t, world, hydrology, fluxBus);
            _ = engine.SnapshotBuffer.Current;
            engine.CaptureSnapshot(externalSnapshot);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long before = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x7E1D904BU;
        for (ulong t = 31; t <= 1030; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;
            uint targetId = (rng & 3U) switch
            {
                0U => id1,
                1U => id2,
                2U => id3,
                _ => id4
            };

            if ((t % 13UL) == 0UL)
            {
                float aperture = ((rng >> 4) & 7U) switch
                {
                    0U => 0.0f,
                    1U => 1.0f,
                    2U => -2.0f,
                    3U => 8.5f,
                    4U => float.NaN,
                    _ => ((rng >> 8) & 15U) / 15.0f
                };
                engine.SetFloodGateAperture(targetId, aperture);
            }

            if ((t % 29UL) == 0UL)
            {
                engine.TriggerSluiceHammer(targetId);
            }

            if ((t % 41UL) == 0UL)
            {
                engine.ClearSiltCrest(targetId);
            }

            if ((t % 19UL) == 0UL)
            {
                float inflow = ((rng >> 14) & 3U) switch
                {
                    0U => 0.0f,
                    1U => 4.5f,
                    2U => 35.0f,
                    _ => float.NaN
                };
                engine.AddUpstreamInflow(targetId, inflow);
            }

            if ((t % 23UL) == 0UL)
            {
                float mag = 1.5f + ((rng >> 20) & 7U);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    RunestoneTideWeirEngine.ComputeUpstreamPoolPosition(in engine.Nodes[0]),
                    mag,
                    6.0f,
                    t,
                    CausalFluxKind.HydrologyPressure,
                    3));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, mag * 0.8f, 6.0f, t, CausalFluxKind.KineticShockwave, 4));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, mag * 0.9f, 6.0f, t, CausalFluxKind.SeismicStrain, 5));
            }

            hydrology.Step(t);
            RunestoneTideWeirSnapshotFrame frame = engine.Step(t, world, hydrology, fluxBus);
            RunestoneTideWeirSnapshot published = engine.SnapshotBuffer.Current;
            engine.CaptureSnapshot(externalSnapshot);

            Assert.True(frame.ActiveWeirCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.WeirCount == 4);
            Assert.True(externalSnapshot.WeirCount == 4);
            Assert.True(float.IsFinite(frame.TotalDischargeM3PerSec) && frame.TotalDischargeM3PerSec >= 0.0f);
            Assert.True(float.IsFinite(frame.MeanUpstreamHeadMeters) && frame.MeanUpstreamHeadMeters >= 0.0f);
            Assert.True(float.IsFinite(frame.MeanGateAperture01) && frame.MeanGateAperture01 >= 0.0f && frame.MeanGateAperture01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanSiltCrest01) && frame.MeanSiltCrest01 >= 0.0f && frame.MeanSiltCrest01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MaxHydrostaticLoadKPa) && frame.MaxHydrostaticLoadKPa >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalSiltScourKgPerSec) && frame.TotalSiltScourKgPerSec >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalCisternReserveM3) && frame.TotalCisternReserveM3 >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalCisternCapacityM3) && frame.TotalCisternCapacityM3 > 0.0f);
            Assert.True(float.IsFinite(frame.TotalDischargedM3) && frame.TotalDischargedM3 >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalSiltScouredKg) && frame.TotalSiltScouredKg >= 0.0f);
            Assert.True(float.IsFinite(published.MeanGateAperture01) && published.MeanGateAperture01 >= 0.0f && published.MeanGateAperture01 <= 1.0f);

            for (int n = 0; n < published.WeirCount; n++)
            {
                ref readonly RunestoneTideWeirNode node = ref published.Nodes[n];
                Assert.True(node.IsActive == 1);
                Assert.True(float.IsFinite(node.UpstreamHeadMeters) && node.UpstreamHeadMeters >= 0.0f && node.UpstreamHeadMeters <= 12.0f);
                Assert.True(float.IsFinite(node.OvertoppingHeadMeters) && node.OvertoppingHeadMeters >= 0.0f);
                Assert.True(float.IsFinite(node.DownstreamTailwaterMeters) && node.DownstreamTailwaterMeters >= 0.0f);
                Assert.True(float.IsFinite(node.HydrostaticLoadKPa) && node.HydrostaticLoadKPa >= 0.0f);
                Assert.True(float.IsFinite(node.BasaltShearCapacityKPa) && node.BasaltShearCapacityKPa > 0.0f);
                Assert.True(float.IsFinite(node.FloodGateAperture01) && node.FloodGateAperture01 >= 0.0f && node.FloodGateAperture01 <= 1.0f);
                Assert.True(float.IsFinite(node.CounterweightAngleRad));
                Assert.True(float.IsFinite(node.TorricelliDischargeM3PerSec) && node.TorricelliDischargeM3PerSec >= 0.0f);
                Assert.True(float.IsFinite(node.SpillwayVelocityMps) && node.SpillwayVelocityMps >= 0.0f);
                Assert.True(float.IsFinite(node.SluiceHammerCharge01) && node.SluiceHammerCharge01 >= 0.0f && node.SluiceHammerCharge01 <= 1.0f);
                Assert.True(float.IsFinite(node.SluiceHammerImpulseKPa) && node.SluiceHammerImpulseKPa >= 0.0f);
                Assert.True(float.IsFinite(node.SluiceHammerFatigueSlider01) && node.SluiceHammerFatigueSlider01 >= 0.0f && node.SluiceHammerFatigueSlider01 <= 1.0f);
                Assert.True(float.IsFinite(node.SiltCrestAccumulation01) && node.SiltCrestAccumulation01 >= 0.0f && node.SiltCrestAccumulation01 <= 1.0f);
                Assert.True(float.IsFinite(node.SiltScourRateKgPerSec) && node.SiltScourRateKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(node.CisternReserveM3) && node.CisternReserveM3 >= 0.0f && node.CisternReserveM3 <= node.CisternCapacityM3);
                Assert.True(float.IsFinite(node.CisternFill01) && node.CisternFill01 >= 0.0f && node.CisternFill01 <= 1.0f);
                Assert.True(float.IsFinite(node.StructuralLoadRatio01) && node.StructuralLoadRatio01 >= 0.0f);
                Assert.True(float.IsFinite(node.TotalDischargedM3) && node.TotalDischargedM3 >= 0.0f);
                Assert.True(float.IsFinite(node.TotalSiltScouredKg) && node.TotalSiltScouredKg >= 0.0f);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(after, before);
        Assert.True(engine.TryGetNode(id1, out _));
        Assert.True(engine.TryGetNode(id4, out _));
    }
}
