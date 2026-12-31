using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class BasaltUpdraftVaneEngineTests
{
    private static VoxelWorld BuildBasaltChimneyWorld(
        Vector3 vanePos,
        bool includeMagmaVent = false,
        bool floodThroat = false,
        bool blockShaftAbove = false)
    {
        var world = new VoxelWorld();
        int bx = (int)MathF.Floor(vanePos.X);
        int by = (int)MathF.Floor(vanePos.Y);
        int bz = (int)MathF.Floor(vanePos.Z);

        var basalt = Voxel.CreateSolid(MaterialId.RockBasalt, 300);
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(bx + dx, by - 1, bz + dz, basalt);
            }
        }

        if (includeMagmaVent)
        {
            world.SetVoxel(
                bx,
                by - 2,
                bz,
                new Voxel(MaterialId.LiquidMagma, 1320, 0, VoxelFlags.Fluid | VoxelFlags.Emissive, 0, 220));
        }

        if (floodThroat)
        {
            var floodWater = Voxel.CreateFluid(MaterialId.LiquidWater, 290, 0, 6);
            world.SetVoxel(bx, by, bz, floodWater);
        }

        if (blockShaftAbove)
        {
            for (int dy = 2; dy <= 5; dy++)
            {
                world.SetVoxel(bx, by + dy, bz, basalt);
            }
        }

        return world;
    }

    [Fact]
    public void RegisterVaneAndInitialSnapshot_InitializesInertiaGuardsAndResetsCleanly()
    {
        var engine = new BasaltUpdraftVaneEngine();

        Assert.Equal(0, engine.VaneCount);
        Assert.Equal(0, engine.EventCount);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.VaneCount);

        // Invalid NaN/Infinity positions must be rejected
        Assert.Equal(0u, engine.RegisterVane(new Vector3(float.NaN, 20.0f, 10.0f)));
        Assert.Equal(0u, engine.RegisterVane(new Vector3(10.0f, 20.0f, float.NegativeInfinity)));

        Vector3 pos = new(12.5f, 20.0f, 12.5f);
        uint id = engine.RegisterVane(
            pos,
            facingYawRad: 0.5f,
            rotorRadiusMeters: 1.80f,
            flywheelMassKg: 480.0f,
            initialChimneyTempK: 580.0f,
            cowlAperture01: 0.90f,
            targetMaxAngularVelRadPerSec: 8.5f,
            weaveGrade: BasaltLoomWeaveGrade.RunethreadBrocade,
            governorMode: BasaltVaneGovernorMode.RunestoneGoverned);

        Assert.True(id != 0u);
        Assert.Equal(1, engine.VaneCount);
        ref readonly BasaltUpdraftVaneNode v = ref engine.Vanes[0];
        Assert.Equal(id, v.VaneId);
        Assert.Equal(pos, v.Position);
        Assert.Equal(1.80f, v.RotorRadiusMeters, precision: 3);
        Assert.Equal(480.0f, v.FlywheelMassKg, precision: 2);
        Assert.Equal(0.5f * v.FlywheelMassKg * v.FlywheelRadiusMeters * v.FlywheelRadiusMeters, v.FlywheelInertiaKgM2, precision: 2);
        Assert.Equal((byte)1, v.IsActive);
        Assert.Equal((byte)1, v.LoomEngaged);
        Assert.Equal(BasaltLoomWeaveGrade.RunethreadBrocade, v.WeaveGrade);
        Assert.Equal(BasaltVaneGovernorMode.RunestoneGoverned, v.GovernorMode);

        // Unknown vane IDs fail cleanly
        Assert.False(engine.SetGovernorMode(9999u, BasaltVaneGovernorMode.FreeSpin));
        Assert.False(engine.SetCowlAperture(9999u, 0.5f));
        Assert.False(engine.SetWeaveGrade(9999u, BasaltLoomWeaveGrade.CaveSilk));
        Assert.False(engine.StokeChimneyHearth(9999u, 700.0f));
        Assert.False(engine.TriggerManualBrake(9999u, true));
        Assert.False(engine.SetTargetAngularSpeed(9999u, 6.0f));

        // Step once and verify CaptureSnapshot parity
        engine.Step(1UL);
        var snap = new BasaltUpdraftVaneSnapshot();
        engine.CaptureSnapshot(snap);
        BasaltUpdraftVaneSnapshot published = engine.SnapshotBuffer.Current;
        Assert.True(published.Initialized);
        Assert.Equal(1, published.VaneCount);
        Assert.Equal(1UL, published.Frame.MicroTickIndex);
        Assert.Equal(published.Frame.ActiveVaneCount, snap.Frame.ActiveVaneCount);

        // Capacity limit: MaxVanes = 16
        for (int i = 1; i < BasaltUpdraftVaneEngine.MaxVanes; i++)
        {
            uint extra = engine.RegisterVane(new Vector3(20.0f + (i * 5.0f), 20.0f, 12.5f));
            Assert.True(extra != 0u);
        }
        Assert.Equal(BasaltUpdraftVaneEngine.MaxVanes, engine.VaneCount);
        Assert.Equal(0u, engine.RegisterVane(new Vector3(140.0f, 20.0f, 12.5f)));

        // Reset clears all vanes and publishes empty snapshot
        engine.Reset();
        Assert.Equal(0, engine.VaneCount);
        Assert.Equal(0, engine.EventCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.VaneCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.Frame.ActiveVaneCount);
    }

    [Fact]
    public void GeothermalChimneyDraftTorqueAndAngularVelocityRamp_AcceleratesRotorAndHandlesChoking()
    {
        var engine = new BasaltUpdraftVaneEngine();
        Vector3 openPos = new(10.5f, 20.0f, 10.5f);
        Vector3 blockedPos = new(24.5f, 20.0f, 10.5f);

        var world = BuildBasaltChimneyWorld(openPos, includeMagmaVent: true);
        // Copy blocked chimney in same VoxelWorld
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(24 + dx, 19, 10 + dz, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
            }
        }
        for (int dy = 2; dy <= 5; dy++)
        {
            world.SetVoxel(24, 20 + dy, 10, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
        }

        uint openId = engine.RegisterVane(
            openPos,
            rotorRadiusMeters: 1.55f,
            flywheelMassKg: 300.0f,
            initialChimneyTempK: 680.0f,
            cowlAperture01: 0.95f,
            weaveGrade: BasaltLoomWeaveGrade.CaveSilk,
            governorMode: BasaltVaneGovernorMode.FreeSpin);

        uint blockedId = engine.RegisterVane(
            blockedPos,
            rotorRadiusMeters: 1.55f,
            flywheelMassKg: 300.0f,
            initialChimneyTempK: 680.0f,
            cowlAperture01: 0.95f,
            weaveGrade: BasaltLoomWeaveGrade.CaveSilk,
            governorMode: BasaltVaneGovernorMode.FreeSpin);

        Assert.True(openId != 0u && blockedId != 0u);
        float initialOmega = engine.Vanes[0].AngularVelocityRadPerSec;

        for (ulong t = 1; t <= 300; t++)
        {
            engine.Step(t, world);
        }

        ref readonly BasaltUpdraftVaneNode open = ref engine.Vanes[0];
        ref readonly BasaltUpdraftVaneNode blocked = ref engine.Vanes[1];

        Assert.Equal((byte)1, open.IsAnchoredInBasalt);
        Assert.Equal((byte)1, open.HasGeothermalVentBelow);
        Assert.Equal((byte)0, open.IsFloodedChoked);
        Assert.True(open.IsDrafting);
        Assert.True(open.ThermalBuoyancyDeltaK > 200.0f);
        Assert.True(open.UpdraftVelocityMps > blocked.UpdraftVelocityMps * 2.0f);
        Assert.True(open.DraftMassFlowKgPerSec > 0.0f);
        Assert.True(open.AerodynamicTorqueNm > 0.0f);
        Assert.True(open.AngularVelocityRadPerSec > initialOmega);
        Assert.True(open.AngularVelocityRadPerSec > blocked.AngularVelocityRadPerSec);
        Assert.True(open.ShaftPowerWatts > 0.0f);
        Assert.True(open.AcousticHumSplDb > 20.0f);
        Assert.Equal(0.5f * open.FlywheelInertiaKgM2 * open.AngularVelocityRadPerSec * open.AngularVelocityRadPerSec, open.FlywheelKineticEnergyJ, precision: 1);

        int activePlumes = 0;
        for (int p = 0; p < engine.Plumes.Length; p++)
        {
            if (engine.Plumes[p].IsActive != 0 && engine.Plumes[p].SourceVaneId == openId)
            {
                activePlumes++;
            }
        }
        Assert.True(activePlumes >= 1);

        // Closing cowl chokes updraft & emits ChimneyCowlAdjusted event
        Assert.True(engine.SetCowlAperture(openId, 0.0f));
        bool sawCowlEvent = false;
        for (int e = 0; e < engine.RecentEvents.Length; e++)
        {
            if (engine.RecentEvents[e].Kind == BasaltUpdraftVaneEventKind.ChimneyCowlAdjusted)
            {
                sawCowlEvent = true;
            }
        }
        Assert.True(sawCowlEvent);

        for (ulong t = 301; t <= 420; t++)
        {
            engine.Step(t, world);
        }
        Assert.True(engine.Vanes[0].UpdraftVelocityMps < 0.25f);

        // Flooding throat sets WaterChoked immediately
        var floodedWorld = BuildBasaltChimneyWorld(openPos, floodThroat: true);
        engine.Step(421UL, floodedWorld);
        Assert.Equal((byte)1, engine.Vanes[0].IsFloodedChoked);
        Assert.Equal(0.0f, engine.Vanes[0].UpdraftVelocityMps);
        Assert.Equal(BasaltVaneOperationalState.WaterChoked, engine.Vanes[0].OperationalState);
    }

    [Fact]
    public void GovernorModeStallFeatheringAndManualBrake_ClampOverspeedAndHaltRotor()
    {
        var engine = new BasaltUpdraftVaneEngine();
        Vector3 freePos = new(10.5f, 20.0f, 10.5f);
        Vector3 govPos = new(24.5f, 20.0f, 10.5f);

        uint freeId = engine.RegisterVane(
            freePos,
            rotorRadiusMeters: 1.65f,
            flywheelMassKg: 260.0f,
            initialChimneyTempK: 760.0f,
            cowlAperture01: 1.0f,
            targetMaxAngularVelRadPerSec: 14.5f,
            weaveGrade: BasaltLoomWeaveGrade.None,
            governorMode: BasaltVaneGovernorMode.FreeSpin);

        uint govId = engine.RegisterVane(
            govPos,
            rotorRadiusMeters: 1.65f,
            flywheelMassKg: 260.0f,
            initialChimneyTempK: 760.0f,
            cowlAperture01: 1.0f,
            targetMaxAngularVelRadPerSec: 4.2f,
            weaveGrade: BasaltLoomWeaveGrade.None,
            governorMode: BasaltVaneGovernorMode.RunestoneGoverned);

        bool sawOverspeedClamp = false;
        for (ulong t = 1; t <= 420; t++)
        {
            engine.Step(t);
            for (int e = 0; e < engine.RecentEvents.Length; e++)
            {
                if (engine.RecentEvents[e].VaneId == govId &&
                    engine.RecentEvents[e].Kind == BasaltUpdraftVaneEventKind.FlywheelOverspeedClamp)
                {
                    sawOverspeedClamp = true;
                }
            }
        }

        ref readonly BasaltUpdraftVaneNode free = ref engine.Vanes[0];
        ref readonly BasaltUpdraftVaneNode governed = ref engine.Vanes[1];

        Assert.True(free.AngularVelocityRadPerSec > governed.AngularVelocityRadPerSec + 1.0f);
        Assert.Equal((byte)1, governed.GovernorBrakeActive);
        Assert.True(governed.GovernorBrakeTorqueNm > 0.0f);
        Assert.True(governed.BrakeShoeHeatK > governed.AmbientCavernTempK);
        Assert.True(sawOverspeedClamp);

        // Surge hearth past StallFeatherThresholdMps -> automatic aerodynamic stall-feathering
        Assert.True(engine.StokeChimneyHearth(freeId, targetTempK: 1150.0f, boostAperture01: 1.0f));
        bool sawDraftSurge = false;
        bool sawStallFeather = false;
        for (ulong t = 421; t <= 720; t++)
        {
            engine.Step(t);
            for (int e = 0; e < engine.RecentEvents.Length; e++)
            {
                if (engine.RecentEvents[e].VaneId == freeId)
                {
                    if (engine.RecentEvents[e].Kind == BasaltUpdraftVaneEventKind.DraftSurge) sawDraftSurge = true;
                    if (engine.RecentEvents[e].Kind == BasaltUpdraftVaneEventKind.VaneStallFeathered) sawStallFeather = true;
                }
            }
        }

        Assert.True(sawDraftSurge);
        Assert.True(sawStallFeather);
        Assert.Equal((byte)1, engine.Vanes[0].IsStallFeathered);
        Assert.True(engine.Vanes[0].FeatherAngle01 >= 0.35f);
        Assert.True(engine.Vanes[0].VanePitchRad > 0.50f);

        // Explicit StallFeathered governor mode drives feathering to 1.0
        Assert.True(engine.SetGovernorMode(govId, BasaltVaneGovernorMode.StallFeathered));
        for (ulong t = 721; t <= 820; t++)
        {
            engine.Step(t);
        }
        Assert.True(engine.Vanes[1].FeatherAngle01 > 0.90f);
        Assert.Equal(BasaltVaneOperationalState.StallFeathered, engine.Vanes[1].OperationalState);

        // Manual brake locks flywheel down to 0 rad/s, then releasing restores spin
        Assert.True(engine.TriggerManualBrake(freeId, engaged: true));
        bool sawBrakeEvent = false;
        for (int e = 0; e < engine.RecentEvents.Length; e++)
        {
            if (engine.RecentEvents[e].Kind == BasaltUpdraftVaneEventKind.GovernorBrakeEngaged) sawBrakeEvent = true;
        }
        Assert.True(sawBrakeEvent);

        for (ulong t = 821; t <= 1240; t++)
        {
            engine.Step(t);
        }
        Assert.Equal(BasaltVaneGovernorMode.BrakeLocked, engine.Vanes[0].GovernorMode);
        Assert.Equal(0.0f, engine.Vanes[0].AngularVelocityRadPerSec, precision: 3);
        Assert.Equal(BasaltVaneOperationalState.GovernorBraking, engine.Vanes[0].OperationalState);

        Assert.True(engine.TriggerManualBrake(freeId, engaged: false));
        for (ulong t = 1241; t <= 1420; t++)
        {
            engine.Step(t);
        }
        Assert.True(engine.Vanes[0].AngularVelocityRadPerSec > 1.5f);
    }

    [Fact]
    public void RuneLoomWeavingOutput_DrivesShuttleCompletesBoltsAndDisengagesOnNone()
    {
        var engine = new BasaltUpdraftVaneEngine();
        uint id = engine.RegisterVane(
            new Vector3(12.5f, 20.0f, 12.5f),
            rotorRadiusMeters: 1.85f,
            flywheelMassKg: 260.0f,
            initialChimneyTempK: 920.0f,
            cowlAperture01: 1.0f,
            targetMaxAngularVelRadPerSec: 16.0f,
            weaveGrade: BasaltLoomWeaveGrade.DwarvenSackcloth,
            governorMode: BasaltVaneGovernorMode.LoomOverdrive);

        Assert.True(engine.StokeChimneyHearth(id, 960.0f, 1.0f));

        bool sawBoltWovenEvent = false;
        for (ulong t = 1; t <= 7200; t++)
        {
            engine.Step(t);
            for (int e = 0; e < engine.RecentEvents.Length; e++)
            {
                if (engine.RecentEvents[e].Kind == BasaltUpdraftVaneEventKind.LoomBoltWoven)
                {
                    sawBoltWovenEvent = true;
                }
            }
            if (engine.Vanes[0].CompletedBoltsCount >= 1u && sawBoltWovenEvent)
            {
                break;
            }
        }

        ref readonly BasaltUpdraftVaneNode weaving = ref engine.Vanes[0];
        Assert.True(weaving.IsWeaving);
        Assert.True(weaving.CompletedBoltsCount >= 1u);
        Assert.True(weaving.TotalBoltMetersWoven >= 12.0f);
        Assert.True(weaving.LoomShuttleCadenceHz > 0.5f);
        Assert.True(weaving.LoomDriveTorqueNm > 0.0f);
        Assert.Equal((weaving.AngularVelocityRadPerSec * 60.0f / MathF.Tau) * weaving.LoomGearRatio, weaving.LoomShaftRpm, precision: 2);
        Assert.True(sawBoltWovenEvent);

        // Disengaging loom stops weaving output and resets shaft load
        float metersBeforeStop = weaving.TotalBoltMetersWoven;
        Assert.True(engine.SetWeaveGrade(id, BasaltLoomWeaveGrade.None));
        engine.Step(7201UL);

        ref readonly BasaltUpdraftVaneNode stopped = ref engine.Vanes[0];
        Assert.Equal((byte)0, stopped.LoomEngaged);
        Assert.False(stopped.IsWeaving);
        Assert.Equal(0.0f, stopped.LoomShaftRpm);
        Assert.Equal(0.0f, stopped.LoomDriveTorqueNm);
        Assert.Equal(metersBeforeStop, stopped.TotalBoltMetersWoven);
    }

    [Fact]
    public void ResolveHeroCollision_HandlesPlinthStepUpSpindlePushOutVaneSweepAndUpdraftLift()
    {
        var engine = new BasaltUpdraftVaneEngine();
        Vector3 vanePos = new(16.0f, 20.0f, 16.0f);
        uint id = engine.RegisterVane(
            vanePos,
            rotorRadiusMeters: 1.60f,
            initialChimneyTempK: 720.0f,
            cowlAperture01: 1.0f,
            governorMode: BasaltVaneGovernorMode.FreeSpin);
        Assert.True(id != 0u);

        // Spin up chimney draft & rotor
        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t);
        }
        Assert.True(engine.Vanes[0].IsDrafting);
        Assert.True(engine.Vanes[0].AngularVelocityRadPerSec > 2.0f);

        // 1. Stepping onto octagonal basalt plinth top (plinthTopY = 0.92m)
        Vector3 plinthPos = vanePos + new Vector3(0.95f, 0.72f, 0.0f);
        Vector3 plinthVel = new(0.0f, -1.5f, 0.0f);
        bool plinthGrounded = false;
        Assert.True(engine.ResolveHeroCollision(ref plinthPos, ref plinthVel, ref plinthGrounded, microTickIndex: 120UL));
        Assert.True(plinthGrounded);
        Assert.Equal(vanePos.Y + 0.92f, plinthPos.Y, precision: 3);
        Assert.Equal(0.0f, plinthVel.Y, precision: 4);

        // 2. Central spindle horizontal push-out (dy = 2.0m, inside spindleRadius + heroRadius)
        Vector3 spindlePos = vanePos + new Vector3(0.30f, 2.00f, 0.0f);
        Vector3 spindleVel = Vector3.Zero;
        bool spindleGrounded = false;
        Assert.True(engine.ResolveHeroCollision(ref spindlePos, ref spindleVel, ref spindleGrounded, microTickIndex: 121UL));
        Assert.True(spindlePos.X > vanePos.X + 0.55f);

        // 3. Spinning sail-vane sweep contact (dy = 1.6m, dist = 1.1m) emits HeroContactSpinTransfer on mod 15
        float preSweepOmega = engine.Vanes[0].AngularVelocityRadPerSec;
        Vector3 sweepPos = vanePos + new Vector3(1.10f, 1.60f, 0.0f);
        Vector3 sweepVel = Vector3.Zero;
        bool sweepGrounded = false;
        Assert.True(engine.ResolveHeroCollision(ref sweepPos, ref sweepVel, ref sweepGrounded, microTickIndex: 135UL));
        Assert.True(sweepVel.X > 0.0f);
        Assert.True(sweepVel.Z > 0.0f);
        Assert.True(engine.Vanes[0].AngularVelocityRadPerSec < preSweepOmega);

        bool sawContactEvent = false;
        for (int e = 0; e < engine.RecentEvents.Length; e++)
        {
            if (engine.RecentEvents[e].Kind == BasaltUpdraftVaneEventKind.HeroContactSpinTransfer)
            {
                sawContactEvent = true;
            }
        }
        Assert.True(sawContactEvent);

        // 4. Buoyant geothermal chimney updraft column lift above cowl (dy = 4.2m, inside throat plume radius)
        Vector3 updraftPos = vanePos + new Vector3(0.45f, 4.20f, 0.0f);
        Vector3 updraftVel = new(0.0f, 0.1f, 0.0f);
        bool updraftGrounded = true;
        Assert.True(engine.ResolveHeroCollision(ref updraftPos, ref updraftVel, ref updraftGrounded, microTickIndex: 136UL));
        Assert.True(updraftVel.Y > 0.1f);
        Assert.False(updraftGrounded);

        // 5. Far away Hero does not collide
        Vector3 farPos = vanePos + new Vector3(10.0f, 2.0f, 10.0f);
        Vector3 farVel = new(0.5f, 0.0f, -0.5f);
        bool farGrounded = true;
        Assert.False(engine.ResolveHeroCollision(ref farPos, ref farVel, ref farGrounded, microTickIndex: 137UL));
        Assert.Equal(vanePos + new Vector3(10.0f, 2.0f, 10.0f), farPos);
        Assert.Equal(new Vector3(0.5f, 0.0f, -0.5f), farVel);
    }

    [Fact]
    public void SubsystemsCouplingAndDoubleBufferedSnapshot_PropagateThermalMixAndMaintainParity()
    {
        var engine = new BasaltUpdraftVaneEngine();
        Vector3 pos = new(12.5f, 20.0f, 12.5f);
        var world = BuildBasaltChimneyWorld(pos, includeMagmaVent: true);

        var dfThermo = new DfThermodynamicsEngine(24, 24, 24);
        dfThermo.InitializeGeothermalGradient();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachDfThermodynamics(dfThermo, gridAnchorWorld: pos);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        uint id = engine.RegisterVane(
            pos,
            initialChimneyTempK: 680.0f,
            cowlAperture01: 0.95f,
            weaveGrade: BasaltLoomWeaveGrade.RunethreadBrocade,
            governorMode: BasaltVaneGovernorMode.RunestoneGoverned);
        Assert.True(id != 0u);

        int lx = dfThermo.SizeX / 2;
        int ly = 2;
        int lz = dfThermo.SizeZ / 2;
        float initialDfTempUrist = dfThermo.GetCell(lx, ly, lz).TemperatureUrist;

        fluxBus.Emit(CausalFluxQuantum.Create(pos + new Vector3(2.0f, 0.0f, 0.0f), 6.0f, 12.0f, 1UL, CausalFluxKind.Thermal, sourcePillarId: 9));

        float sampledThermal = 0.0f;
        for (ulong t = 1; t <= 160; t++)
        {
            engine.Step(t, world, unifiedField, dfThermo, fluxBus);
            dfThermo.Step(t);
            sampledThermal = MathF.Max(sampledThermal, fluxBus.Sample(pos + new Vector3(0.0f, 3.2f, 0.0f), CausalFluxKind.Thermal, t));
        }

        ref readonly BasaltUpdraftVaneNode coupled = ref engine.Vanes[0];
        Assert.Equal((byte)1, coupled.IsAnchoredInBasalt);
        Assert.Equal((byte)1, coupled.HasGeothermalVentBelow);
        Assert.True(coupled.CoupledVoxelsCount >= 20);
        Assert.True(dfThermo.GetCell(lx, ly, lz).TemperatureUrist > initialDfTempUrist + 10.0f);
        Assert.True(sampledThermal > 0.2f);
        Assert.True(unifiedField.TryGetCell(12, 22, 12, out UnifiedCellState uCell));
        Assert.True(uCell.ThermalEnthalpyJ > 0.0f);

        BasaltUpdraftVaneSnapshot published = engine.SnapshotBuffer.Current;
        var scratch = new BasaltUpdraftVaneSnapshot();
        engine.CaptureSnapshot(scratch);

        Assert.True(published.Initialized);
        Assert.Equal(160UL, published.Frame.MicroTickIndex);
        Assert.Equal(engine.LatestFrame.ActiveVaneCount, published.Frame.ActiveVaneCount);
        Assert.Equal(engine.LatestFrame.MeanUpdraftVelocityMps, published.Frame.MeanUpdraftVelocityMps);
        Assert.Equal(engine.LatestFrame.MeanAngularVelocityRadPerSec, published.Frame.MeanAngularVelocityRadPerSec);
        Assert.Equal(engine.LatestFrame.TotalShaftPowerWatts, published.Frame.TotalShaftPowerWatts);
        Assert.Equal(engine.LatestFrame.TotalBoltMetersWoven, published.Frame.TotalBoltMetersWoven);
        Assert.Equal(published.Frame.TotalBoltMetersWoven, scratch.Frame.TotalBoltMetersWoven);
        Assert.Equal(published.VaneCount, scratch.VaneCount);
        Assert.Equal(coupled.AngularVelocityRadPerSec, published.Vanes[0].AngularVelocityRadPerSec);
    }

    [Fact]
    public void ChaosFuzzing1000Ticks_SnapshotParityAndZeroHeapAllocation()
    {
        var engine = new BasaltUpdraftVaneEngine();
        Vector3 v1Pos = new(10.5f, 20.0f, 10.5f);
        Vector3 v2Pos = new(16.5f, 20.0f, 16.5f);
        var world = BuildBasaltChimneyWorld(v1Pos, includeMagmaVent: true);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                world.SetVoxel(16 + dx, 19, 16 + dz, Voxel.CreateSolid(MaterialId.RockBasalt, 300));
            }
        }

        var dfThermo = new DfThermodynamicsEngine(24, 24, 24);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachDfThermodynamics(dfThermo, v1Pos);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        uint v1 = engine.RegisterVane(
            v1Pos,
            rotorRadiusMeters: 1.55f,
            flywheelMassKg: 340.0f,
            initialChimneyTempK: 640.0f,
            weaveGrade: BasaltLoomWeaveGrade.RunethreadBrocade,
            governorMode: BasaltVaneGovernorMode.RunestoneGoverned);

        uint v2 = engine.RegisterVane(
            v2Pos,
            rotorRadiusMeters: 1.80f,
            flywheelMassKg: 420.0f,
            initialChimneyTempK: 720.0f,
            weaveGrade: BasaltLoomWeaveGrade.GossamerMithril,
            governorMode: BasaltVaneGovernorMode.LoomOverdrive);

        Assert.True(v1 != 0u && v2 != 0u);

        var snapshotScratch = new BasaltUpdraftVaneSnapshot();
        Vector3 heroPos = v1Pos + new Vector3(1.1f, 1.4f, 0.0f);
        Vector3 heroVel = new(0.1f, -0.2f, 0.0f);
        bool heroGrounded = false;

        // Warmup ticks
        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world, unifiedField, dfThermo, fluxBus);
            dfThermo.Step(t);
            engine.CaptureSnapshot(snapshotScratch);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        long allocStep = 0L;
        long allocDf = 0L;
        long allocAssert = 0L;

        uint rng = 0xB45A1799u;
        for (ulong t = 121; t <= 1120; t++)
        {
            rng = (rng * 1664525u) + 1013904223u;

            if ((t % 41UL) == 0UL)
            {
                engine.SetGovernorMode(v1, (BasaltVaneGovernorMode)(rng % 5u));
                engine.SetCowlAperture(v1, 0.25f + (((rng >> 4) & 255u) / 340.0f));
                engine.SetTargetAngularSpeed(v2, 4.0f + ((rng >> 8) & 7u));
            }
            if ((t % 83UL) == 0UL)
            {
                engine.StokeChimneyHearth(v2, 520.0f + ((rng >> 10) & 511u), 0.90f);
                engine.TriggerManualBrake(v1, engaged: (rng & 1u) != 0u);
            }
            if ((t % 160UL) == 0UL)
            {
                engine.SetWeaveGrade(v1, (BasaltLoomWeaveGrade)(rng % 6u));
            }

            heroPos = v1Pos + new Vector3(0.4f + ((rng & 15u) * 0.08f), 1.4f + (((rng >> 4) & 7u) * 0.35f), 0.0f);
            heroVel = new Vector3(0.0f, -0.15f, 0.0f);
            _ = engine.ResolveHeroCollision(ref heroPos, ref heroVel, ref heroGrounded, microTickIndex: t);

            long b0 = GC.GetAllocatedBytesForCurrentThread();
            engine.Step(t, world, unifiedField, dfThermo, fluxBus);
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            dfThermo.Step(t);
            long b2 = GC.GetAllocatedBytesForCurrentThread();

            BasaltUpdraftVaneSnapshot published = engine.SnapshotBuffer.Current;
            ref readonly BasaltUpdraftVaneSnapshotFrame latest = ref engine.LatestFrame;

            Assert.True(published.Initialized);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(latest.MicroTickIndex == published.Frame.MicroTickIndex);
            Assert.True(latest.ActiveVaneCount == published.Frame.ActiveVaneCount);
            Assert.True(latest.TotalCompletedBolts == published.Frame.TotalCompletedBolts);
            Assert.True(latest.MeanUpdraftVelocityMps == published.Frame.MeanUpdraftVelocityMps);
            Assert.True(latest.PeakUpdraftVelocityMps == published.Frame.PeakUpdraftVelocityMps);
            Assert.True(latest.MeanAngularVelocityRadPerSec == published.Frame.MeanAngularVelocityRadPerSec);
            Assert.True(latest.TotalShaftPowerWatts == published.Frame.TotalShaftPowerWatts);
            Assert.True(latest.TotalFlywheelEnergyJ == published.Frame.TotalFlywheelEnergyJ);
            Assert.True(latest.TotalBoltMetersWoven == published.Frame.TotalBoltMetersWoven);
            Assert.True(latest.CoupledVoxelsStepped == published.Frame.CoupledVoxelsStepped);
            Assert.True(published.VaneCount == 2);

            for (int i = 0; i < published.VaneCount; i++)
            {
                ref readonly BasaltUpdraftVaneNode vn = ref published.Vanes[i];
                Assert.True(float.IsFinite(vn.ChimneyFloorTempK));
                Assert.True(float.IsFinite(vn.ChimneyTopTempK));
                Assert.True(float.IsFinite(vn.UpdraftVelocityMps));
                Assert.True(float.IsFinite(vn.DraftMassFlowKgPerSec));
                Assert.True(float.IsFinite(vn.FeatherAngle01));
                Assert.True(float.IsFinite(vn.AngularVelocityRadPerSec));
                Assert.True(float.IsFinite(vn.RotorAngleRad));
                Assert.True(float.IsFinite(vn.AerodynamicTorqueNm));
                Assert.True(float.IsFinite(vn.ShaftPowerWatts));
                Assert.True(float.IsFinite(vn.FlywheelKineticEnergyJ));
                Assert.True(float.IsFinite(vn.GovernorBrakeEngagement01));
                Assert.True(float.IsFinite(vn.BrakeShoeHeatK));
                Assert.True(float.IsFinite(vn.LoomShaftRpm));
                Assert.True(float.IsFinite(vn.TotalBoltMetersWoven));
                Assert.True(float.IsFinite(vn.AcousticHumSplDb));
                Assert.True(vn.FeatherAngle01 >= 0.0f && vn.FeatherAngle01 <= 1.0f);
                Assert.True(vn.GovernorBrakeEngagement01 >= 0.0f && vn.GovernorBrakeEngagement01 <= 1.0f);
                Assert.True(vn.AngularVelocityRadPerSec >= 0.0f && vn.AngularVelocityRadPerSec <= BasaltUpdraftVaneEngine.MaxAngularVelocityRadPerSec);
            }

            for (int p = 0; p < published.PlumeCount; p++)
            {
                ref readonly BasaltUpdraftPlumeNode pn = ref published.Plumes[p];
                Assert.True(float.IsFinite(pn.UpwardVelocityMps));
                Assert.True(float.IsFinite(pn.PlumeTempK));
                Assert.True(float.IsFinite(pn.RadiusMeters));
            }

            engine.CaptureSnapshot(snapshotScratch);
            Assert.True(published.Frame.TotalBoltMetersWoven == snapshotScratch.Frame.TotalBoltMetersWoven);
            long b3 = GC.GetAllocatedBytesForCurrentThread();

            allocStep += (b1 - b0);
            allocDf += (b2 - b1);
            allocAssert += (b3 - b2);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocAfter - allocBefore;
        Assert.True(delta == 0L, $"BasaltUpdraftVane 1,000-tick GC delta={delta} (engine.Step={allocStep}, dfThermo={allocDf}, assert={allocAssert}).");
    }
}
