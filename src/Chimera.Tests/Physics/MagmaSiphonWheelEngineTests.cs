using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class MagmaSiphonWheelEngineTests
{
    private static VoxelWorld BuildBasaltSiphonWorld(
        Vector3 wheelPos,
        bool includeMagmaBelow = true,
        bool floodDeck = false,
        bool blockFlueAbove = false)
    {
        var world = new VoxelWorld();
        int bx = (int)MathF.Floor(wheelPos.X);
        int by = (int)MathF.Floor(wheelPos.Y);
        int bz = (int)MathF.Floor(wheelPos.Z);

        var basalt = Voxel.CreateSolid(MaterialId.RockBasalt, 310);
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(bx + dx, by - 1, bz + dz, basalt);
            }
        }

        if (includeMagmaBelow)
        {
            var magma = new Voxel(MaterialId.LiquidMagma, 1430, 0, VoxelFlags.Fluid | VoxelFlags.Emissive, 0, 220);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    world.SetVoxel(bx + dx, by - 2, bz + dz, magma);
                }
            }
        }

        if (floodDeck)
        {
            var water = Voxel.CreateFluid(MaterialId.LiquidWater, 290, 0, 6);
            world.SetVoxel(bx, by, bz, water);
        }

        if (blockFlueAbove)
        {
            for (int dy = 2; dy <= 4; dy++)
            {
                world.SetVoxel(bx - 1, by + dy, bz, basalt);
            }
        }

        return world;
    }

    [Fact]
    public void RegisterWheel_ValidatesExtremeAndNonFiniteInputs_AndResetsCleanly()
    {
        var engine = new MagmaSiphonWheelEngine();

        Assert.Equal(0, engine.WheelCount);
        Assert.Equal(0, engine.EventCount);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.WheelCount);

        // Non-finite positions must be rejected
        Assert.Equal(0u, engine.RegisterWheel(new Vector3(float.NaN, 20.0f, 10.0f)));
        Assert.Equal(0u, engine.RegisterWheel(new Vector3(10.0f, float.PositiveInfinity, 10.0f)));
        Assert.Equal(0u, engine.RegisterWheel(new Vector3(10.0f, 20.0f, float.NegativeInfinity)));

        // Extreme / NaN scalar parameters must clamp or fall back cleanly without producing NaN
        Vector3 pos = new(14.5f, 20.0f, 14.5f);
        uint id = engine.RegisterWheel(
            pos,
            facingYawRad: float.NaN,
            wheelRadiusMeters: 999.0f,
            wheelMassKg: -50.0f,
            initialMagmaTempK: 99999.0f,
            siphonValveAperture01: float.PositiveInfinity,
            targetMaxAngularVelRadPerSec: float.NegativeInfinity,
            discipline: MagmaSiphonDiscipline.RunestoneWeir);

        Assert.True(id != 0u);
        Assert.Equal(1, engine.WheelCount);
        ref readonly MagmaSiphonWheelNode w = ref engine.Wheels[0];
        Assert.Equal(MagmaSiphonWheelEngine.MaxWheelRadiusMeters, w.PaddleWheelRadiusMeters);
        Assert.Equal(MagmaSiphonWheelEngine.MinWheelMassKg, w.WheelMassKg);
        Assert.Equal(MagmaSiphonWheelEngine.MaxMagmaTempK, w.ReservoirMagmaTempK);
        Assert.True(float.IsFinite(w.FacingYawRad));
        Assert.True(float.IsFinite(w.SiphonValveAperture01));
        Assert.True(float.IsFinite(w.TargetMaxAngularVelRadPerSec));
        Assert.True(float.IsFinite(w.WheelInertiaKgM2));
        Assert.True(float.IsFinite(w.FlywheelKineticEnergyJ));

        // Unknown wheel IDs fail cleanly
        Assert.False(engine.SetDiscipline(9999u, MagmaSiphonDiscipline.HighHeadOverdrive));
        Assert.False(engine.SetValveAperture(9999u, 0.5f));
        Assert.False(engine.SetReservoirTemp(9999u, 1400.0f));
        Assert.False(engine.TriggerSlagShed(9999u));
        Assert.False(engine.TriggerManualBrake(9999u, true));
        Assert.False(engine.SetTargetAngularSpeed(9999u, 5.0f));

        // Extreme / NaN setters leave all node fields finite
        Assert.True(engine.SetValveAperture(id, float.NaN));
        Assert.True(engine.SetReservoirTemp(id, float.PositiveInfinity));
        Assert.True(engine.SetTargetAngularSpeed(id, float.NaN));
        engine.Step(1UL);

        ref readonly MagmaSiphonWheelNode stepped = ref engine.Wheels[0];
        Assert.True(float.IsFinite(stepped.SiphonValveAperture01));
        Assert.True(float.IsFinite(stepped.ReservoirMagmaTempK));
        Assert.True(float.IsFinite(stepped.ConvectionHeadPressureKPa));
        Assert.True(float.IsFinite(stepped.HydrodynamicTorqueNm));
        Assert.True(float.IsFinite(stepped.AngularVelocityRadPerSec));

        // Capacity limit: MaxWheels = 16
        for (int i = 1; i < MagmaSiphonWheelEngine.MaxWheels; i++)
        {
            uint extra = engine.RegisterWheel(new Vector3(20.0f + (i * 5.0f), 20.0f, 14.5f));
            Assert.True(extra != 0u);
        }
        Assert.Equal(MagmaSiphonWheelEngine.MaxWheels, engine.WheelCount);
        Assert.Equal(0u, engine.RegisterWheel(new Vector3(160.0f, 20.0f, 14.5f)));

        // Reset clears wheels and publishes empty snapshot
        engine.Reset();
        Assert.Equal(0, engine.WheelCount);
        Assert.Equal(0, engine.EventCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.WheelCount);
        Assert.Equal(0, engine.SnapshotBuffer.Current.Frame.ActiveWheelCount);
    }

    [Fact]
    public void HeadPressureDrivesWheelTorque_AndValveClosureOrQuenchHaltsSiphon()
    {
        var engine = new MagmaSiphonWheelEngine();
        Vector3 openPos = new(12.5f, 20.0f, 12.5f);
        Vector3 closedPos = new(26.5f, 20.0f, 12.5f);

        var world = BuildBasaltSiphonWorld(openPos, includeMagmaBelow: true);
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(26 + dx, 19, 12 + dz, Voxel.CreateSolid(MaterialId.RockBasalt, 310));
            }
        }

        uint openId = engine.RegisterWheel(
            openPos,
            wheelRadiusMeters: 1.25f,
            wheelMassKg: 420.0f,
            initialMagmaTempK: 1480.0f,
            siphonValveAperture01: 0.95f,
            targetMaxAngularVelRadPerSec: 8.5f,
            discipline: MagmaSiphonDiscipline.HighHeadOverdrive);

        uint closedId = engine.RegisterWheel(
            closedPos,
            wheelRadiusMeters: 1.25f,
            wheelMassKg: 420.0f,
            initialMagmaTempK: 1480.0f,
            siphonValveAperture01: 0.0f,
            targetMaxAngularVelRadPerSec: 8.5f,
            discipline: MagmaSiphonDiscipline.ValveClosed);

        Assert.True(openId != 0u && closedId != 0u);

        for (ulong t = 1; t <= 30; t++)
        {
            engine.Step(t, world);
        }
        Assert.True(engine.Wheels[0].HydrodynamicTorqueNm > 100.0f);
        Assert.True(engine.Wheels[0].ShaftPowerWatts > 100.0f);

        for (ulong t = 31; t <= 240; t++)
        {
            engine.Step(t, world);
        }

        ref readonly MagmaSiphonWheelNode open = ref engine.Wheels[0];
        ref readonly MagmaSiphonWheelNode closed = ref engine.Wheels[1];

        Assert.True(open.IsSiphoning);
        Assert.Equal((byte)1, open.IsAnchoredInBasalt);
        Assert.Equal((byte)1, open.HasMagmaSourceBelow);
        Assert.True(open.ConvectionHeadPressureKPa > 15.0f);
        Assert.True(open.MagmaMassFlowKgPerSec > 20.0f);
        Assert.True(open.SiphonJetVelocityMps > 1.5f);
        Assert.True(open.AngularVelocityRadPerSec > 2.5f);
        Assert.True(open.FlywheelKineticEnergyJ > 1000.0f);
        Assert.True(open.HeatExchangedWatts > 500.0f);

        Assert.False(closed.IsSiphoning);
        Assert.Equal(0.0f, closed.HydrodynamicTorqueNm);
        Assert.Equal(0.0f, closed.AngularVelocityRadPerSec, precision: 3);
        Assert.True(open.ConvectionHeadPressureKPa > closed.ConvectionHeadPressureKPa + 15.0f);

        // Closing the open valve drains head pressure and stops hydrodynamic torque
        Assert.True(engine.SetValveAperture(openId, 0.0f));
        for (ulong t = 241; t <= 360; t++)
        {
            engine.Step(t, world);
        }
        Assert.False(engine.Wheels[0].IsSiphoning);
        Assert.Equal(0.0f, engine.Wheels[0].HydrodynamicTorqueNm);

        // Re-opening and flooding the deck causes WaterQuenchExplosion and FloodQuenched state
        Assert.True(engine.SetValveAperture(openId, 0.90f));
        engine.Step(361UL, world);

        var floodedWorld = BuildBasaltSiphonWorld(openPos, includeMagmaBelow: true, floodDeck: true);
        engine.Step(362UL, floodedWorld);

        Assert.Equal((byte)1, engine.Wheels[0].IsWaterQuenched);
        Assert.Equal(MagmaSiphonWheelMode.FloodQuenched, engine.Wheels[0].OperationalState);
        bool sawQuench = false;
        for (int e = 0; e < engine.RecentEvents.Length; e++)
        {
            if (engine.RecentEvents[e].WheelId == openId &&
                engine.RecentEvents[e].Kind == MagmaSiphonWheelEventKind.WaterQuenchExplosion)
            {
                sawQuench = true;
            }
        }
        Assert.True(sawQuench);
    }

    [Fact]
    public void SlagCrustShedding_ManualAndAutoPulse_ShedObsidianShardsAndEmitEvents()
    {
        var engine = new MagmaSiphonWheelEngine();
        uint manualId = engine.RegisterWheel(
            new Vector3(10.5f, 20.0f, 10.5f),
            initialMagmaTempK: 1320.0f,
            siphonValveAperture01: 0.9f,
            discipline: MagmaSiphonDiscipline.NaturalSiphon);

        uint autoId = engine.RegisterWheel(
            new Vector3(24.5f, 20.0f, 10.5f),
            initialMagmaTempK: 1180.0f,
            siphonValveAperture01: 0.95f,
            discipline: MagmaSiphonDiscipline.AutoSlagPulse);

        // Step a few ticks so initial crust (6.5mm) builds up, then manually trigger shed
        for (ulong t = 1; t <= 10; t++)
        {
            engine.Step(t);
        }

        float crustBeforeManual = engine.Wheels[0].SlagCrustThicknessMm;
        Assert.True(crustBeforeManual >= 5.0f);
        Assert.True(engine.TriggerSlagShed(manualId));
        engine.Step(11UL);

        ref readonly MagmaSiphonWheelNode manual = ref engine.Wheels[0];
        Assert.True(manual.SlagCrustThicknessMm < crustBeforeManual * 0.30f);
        Assert.Equal(1u, manual.SlagShardCountShed);
        Assert.True(manual.TotalObsidianSlagShedKg > 1.0f);
        Assert.Equal(ObsidianSlagState.Shedding, manual.SlagState);

        bool sawManualShedEvent = false;
        for (int e = 0; e < engine.RecentEvents.Length; e++)
        {
            if (engine.RecentEvents[e].WheelId == manualId &&
                engine.RecentEvents[e].Kind == MagmaSiphonWheelEventKind.SlagCrustShed)
            {
                sawManualShedEvent = true;
            }
        }
        Assert.True(sawManualShedEvent);

        int activeShardsForManual = 0;
        for (int s = 0; s < engine.Shards.Length; s++)
        {
            if (engine.Shards[s].IsActive != 0 && engine.Shards[s].SourceWheelId == manualId)
            {
                activeShardsForManual++;
            }
        }
        Assert.True(activeShardsForManual >= 1);

        // AutoSlagPulse discipline sheds automatically once crust reaches threshold (~17.68mm)
        bool autoShedSeen = false;
        for (ulong t = 12; t <= 1800; t++)
        {
            engine.Step(t);
            if (engine.Wheels[1].SlagShardCountShed >= 1u)
            {
                autoShedSeen = true;
                break;
            }
        }
        Assert.True(autoShedSeen);
        Assert.True(engine.Wheels[1].TotalObsidianSlagShedKg > 1.0f);
    }

    [Fact]
    public void DeterminismByTick_AndSnapshotValidity_MatchBitExactlyAcrossEngines()
    {
        static MagmaSiphonWheelEngine CreateConfiguredEngine(out uint w1, out uint w2)
        {
            var e = new MagmaSiphonWheelEngine();
            w1 = e.RegisterWheel(
                new Vector3(12.5f, 20.0f, 12.5f),
                facingYawRad: 0.35f,
                wheelRadiusMeters: 1.30f,
                wheelMassKg: 540.0f,
                initialMagmaTempK: 1410.0f,
                siphonValveAperture01: 0.85f,
                discipline: MagmaSiphonDiscipline.RunestoneWeir);
            w2 = e.RegisterWheel(
                new Vector3(26.5f, 20.0f, 12.5f),
                facingYawRad: -0.60f,
                wheelRadiusMeters: 1.50f,
                wheelMassKg: 720.0f,
                initialMagmaTempK: 1520.0f,
                siphonValveAperture01: 0.92f,
                discipline: MagmaSiphonDiscipline.AutoSlagPulse);
            return e;
        }

        var engA = CreateConfiguredEngine(out uint a1, out uint a2);
        var engB = CreateConfiguredEngine(out uint b1, out uint b2);
        var worldA = BuildBasaltSiphonWorld(new Vector3(12.5f, 20.0f, 12.5f), includeMagmaBelow: true);
        var worldB = BuildBasaltSiphonWorld(new Vector3(12.5f, 20.0f, 12.5f), includeMagmaBelow: true);

        for (ulong t = 1; t <= 200; t++)
        {
            if (t == 60)
            {
                engA.SetValveAperture(a1, 0.55f);
                engB.SetValveAperture(b1, 0.55f);
            }
            if (t == 120)
            {
                engA.TriggerSlagShed(a2);
                engB.TriggerSlagShed(b2);
            }
            engA.Step(t, worldA);
            engB.Step(t, worldB);
        }

        MagmaSiphonWheelSnapshot snapA = engA.SnapshotBuffer.Current;
        MagmaSiphonWheelSnapshot snapB = engB.SnapshotBuffer.Current;
        var scratch = new MagmaSiphonWheelSnapshot();
        engA.CaptureSnapshot(scratch);

        Assert.True(snapA.Initialized);
        Assert.Equal(200UL, snapA.Frame.MicroTickIndex);
        Assert.Equal(2, snapA.WheelCount);
        Assert.Equal(snapA.Frame, engA.LatestFrame);
        Assert.Equal(snapA.Frame, scratch.Frame);
        Assert.Equal(snapA.Frame, snapB.Frame);

        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(snapA.Wheels[i].WheelAngleRad, snapB.Wheels[i].WheelAngleRad);
            Assert.Equal(snapA.Wheels[i].AngularVelocityRadPerSec, snapB.Wheels[i].AngularVelocityRadPerSec);
            Assert.Equal(snapA.Wheels[i].ConvectionHeadPressureKPa, snapB.Wheels[i].ConvectionHeadPressureKPa);
            Assert.Equal(snapA.Wheels[i].SlagCrustThicknessMm, snapB.Wheels[i].SlagCrustThicknessMm);
            Assert.Equal(snapA.Wheels[i].TotalObsidianSlagShedKg, snapB.Wheels[i].TotalObsidianSlagShedKg);
            Assert.Equal(snapA.Wheels[i].HeatExchangedWatts, snapB.Wheels[i].HeatExchangedWatts);
            Assert.Equal(snapA.Wheels[i].WheelAngleRad, scratch.Wheels[i].WheelAngleRad);
        }
    }

    [Fact]
    public void ChaosFuzzing1000Ticks_ExtremeInputsSnapshotParityAndZeroHeapAllocation()
    {
        var engine = new MagmaSiphonWheelEngine();
        Vector3 w1Pos = new(10.5f, 20.0f, 10.5f);
        Vector3 w2Pos = new(18.5f, 20.0f, 18.5f);
        var world = BuildBasaltSiphonWorld(w1Pos, includeMagmaBelow: true);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                world.SetVoxel(18 + dx, 19, 18 + dz, Voxel.CreateSolid(MaterialId.RockBasalt, 310));
                world.SetVoxel(18 + dx, 18, 18 + dz, new Voxel(MaterialId.LiquidMagma, 1500, 0, VoxelFlags.Fluid | VoxelFlags.Emissive, 0, 220));
            }
        }

        var dfThermo = new DfThermodynamicsEngine(24, 24, 24);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachDfThermodynamics(dfThermo, w1Pos);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        uint w1 = engine.RegisterWheel(
            w1Pos,
            facingYawRad: 0.25f,
            wheelRadiusMeters: 1.25f,
            wheelMassKg: 620.0f,
            initialMagmaTempK: 1420.0f,
            siphonValveAperture01: 0.90f,
            discipline: MagmaSiphonDiscipline.RunestoneWeir);

        uint w2 = engine.RegisterWheel(
            w2Pos,
            facingYawRad: 1.15f,
            wheelRadiusMeters: 1.75f,
            wheelMassKg: 1100.0f,
            initialMagmaTempK: 1620.0f,
            siphonValveAperture01: 0.95f,
            discipline: MagmaSiphonDiscipline.AutoSlagPulse);

        Assert.True(w1 != 0u && w2 != 0u);

        var snapshotScratch = new MagmaSiphonWheelSnapshot();
        Vector3 heroPos = w1Pos + new Vector3(1.1f, 1.5f, 0.0f);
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

        uint rng = 0x9A63A51Fu;
        for (ulong t = 121; t <= 1120; t++)
        {
            rng = (rng * 1664525u) + 1013904223u;

            if ((t % 37UL) == 0UL)
            {
                engine.SetDiscipline(w1, (MagmaSiphonDiscipline)(rng % 5u));
                engine.SetValveAperture(w1, ((rng >> 4) & 255u) / 255.0f);
                engine.SetTargetAngularSpeed(w2, 1.2f + ((rng >> 8) & 15u));
            }
            if ((t % 73UL) == 0UL)
            {
                float tempInput = (rng & 3u) == 0u ? 1e6f : (900.0f + ((rng >> 10) & 1023u));
                engine.SetReservoirTemp(w2, tempInput);
                engine.TriggerManualBrake(w1, engaged: (rng & 1u) != 0u);
            }
            if ((t % 113UL) == 0UL)
            {
                engine.TriggerSlagShed(w1);
                engine.TriggerSlagShed(w2);
            }

            heroPos = w1Pos + new Vector3(0.4f + ((rng & 15u) * 0.12f), 0.7f + (((rng >> 4) & 7u) * 0.55f), 0.0f);
            heroVel = new Vector3(0.0f, -0.15f, 0.0f);
            _ = engine.ResolveHeroCollision(ref heroPos, ref heroVel, ref heroGrounded, microTickIndex: t);

            long b0 = GC.GetAllocatedBytesForCurrentThread();
            engine.Step(t, world, unifiedField, dfThermo, fluxBus);
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            dfThermo.Step(t);
            long b2 = GC.GetAllocatedBytesForCurrentThread();

            MagmaSiphonWheelSnapshot published = engine.SnapshotBuffer.Current;
            ref readonly MagmaSiphonWheelSnapshotFrame latest = ref engine.LatestFrame;

            Assert.True(published.Initialized);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(latest.MicroTickIndex == published.Frame.MicroTickIndex);
            Assert.True(latest.ActiveWheelCount == published.Frame.ActiveWheelCount);
            Assert.True(latest.TotalSlagShardsShed == published.Frame.TotalSlagShardsShed);
            Assert.True(latest.TotalShaftPowerWatts == published.Frame.TotalShaftPowerWatts);
            Assert.True(latest.TotalHeatExchangedWatts == published.Frame.TotalHeatExchangedWatts);
            Assert.True(latest.TotalObsidianSlagShedKg == published.Frame.TotalObsidianSlagShedKg);
            Assert.True(latest.CoupledVoxelsStepped == published.Frame.CoupledVoxelsStepped);
            Assert.True(published.WheelCount == 2);

            for (int i = 0; i < published.WheelCount; i++)
            {
                ref readonly MagmaSiphonWheelNode wn = ref published.Wheels[i];
                Assert.True(float.IsFinite(wn.ReservoirMagmaTempK));
                Assert.True(float.IsFinite(wn.ExhaustMagmaTempK));
                Assert.True(float.IsFinite(wn.AmbientCavernTempK));
                Assert.True(float.IsFinite(wn.MagmaViscosityPaS));
                Assert.True(float.IsFinite(wn.ConvectionHeadPressureKPa));
                Assert.True(float.IsFinite(wn.MagmaMassFlowKgPerSec));
                Assert.True(float.IsFinite(wn.SiphonJetVelocityMps));
                Assert.True(float.IsFinite(wn.WheelAngleRad));
                Assert.True(float.IsFinite(wn.AngularVelocityRadPerSec));
                Assert.True(float.IsFinite(wn.HydrodynamicTorqueNm));
                Assert.True(float.IsFinite(wn.NetShaftTorqueNm));
                Assert.True(float.IsFinite(wn.ShaftPowerWatts));
                Assert.True(float.IsFinite(wn.FlywheelKineticEnergyJ));
                Assert.True(float.IsFinite(wn.SlagCrustThicknessMm));
                Assert.True(float.IsFinite(wn.TotalObsidianSlagShedKg));
                Assert.True(float.IsFinite(wn.HeatExchangedWatts));
                Assert.True(float.IsFinite(wn.PlumeDraftVelocityMps));
                Assert.True(float.IsFinite(wn.AcousticHumSplDb));
                Assert.True(wn.AngularVelocityRadPerSec >= 0.0f && wn.AngularVelocityRadPerSec <= MagmaSiphonWheelEngine.MaxAngularVelocityRadPerSec);
                Assert.True(wn.SlagCrustThicknessMm >= 0.0f && wn.SlagCrustThicknessMm <= MagmaSiphonWheelEngine.MaxSlagThicknessMm);
            }

            for (int p = 0; p < published.PlumeCount; p++)
            {
                ref readonly BasaltExchangerPlumeNode pn = ref published.Plumes[p];
                Assert.True(float.IsFinite(pn.UpwardVelocityMps));
                Assert.True(float.IsFinite(pn.PlumeTempK));
                Assert.True(float.IsFinite(pn.RadiusMeters));
            }

            for (int s = 0; s < published.ShardCount; s++)
            {
                ref readonly ObsidianSlagShardNode sn = ref published.Shards[s];
                Assert.True(float.IsFinite(sn.MassKg));
                Assert.True(float.IsFinite(sn.Glow01));
                Assert.True(float.IsFinite(sn.WorldPosition.X) && float.IsFinite(sn.WorldPosition.Y) && float.IsFinite(sn.WorldPosition.Z));
            }

            engine.CaptureSnapshot(snapshotScratch);
            Assert.True(published.Frame.TotalObsidianSlagShedKg == snapshotScratch.Frame.TotalObsidianSlagShedKg);
            long b3 = GC.GetAllocatedBytesForCurrentThread();

            allocStep += (b1 - b0);
            allocDf += (b2 - b1);
            allocAssert += (b3 - b2);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocAfter - allocBefore;
        Assert.True(delta == 0L, $"MagmaSiphonWheel 1,000-tick GC delta={delta} (engine.Step={allocStep}, dfThermo={allocDf}, assert={allocAssert}).");
    }
}
