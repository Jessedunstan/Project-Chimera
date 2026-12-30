using System;
using System.Numerics;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class QuicksilverPendulumClockEngineTests
{
    private static void SeedStoneClockPlinth(VoxelWorld world, int bx, int by, int bz, ushort tempK = 293)
    {
        for (int ox = -1; ox <= 1; ox++)
        {
            for (int oz = -1; oz <= 1; oz++)
            {
                world.SetVoxel(bx + ox, by - 1, bz + oz, Voxel.CreateSolid(MaterialId.RockBasalt, tempK));
            }
        }
    }

    private static void SeedHotMagmaChamber(VoxelWorld world, int bx, int by, int bz)
    {
        SeedStoneClockPlinth(world, bx, by, bz, tempK: 460);
        for (int ox = -1; ox <= 1; ox++)
        {
            for (int oz = -1; oz <= 1; oz++)
            {
                if (ox == 0 && oz == 0) continue;
                world.SetVoxel(bx + ox, by, bz + oz, Voxel.CreateSolid(MaterialId.RockBasalt, 520));
            }
        }
    }

    private static void SeedUnifiedCell(
        UnifiedPotentialField field,
        int wx,
        int wy,
        int wz,
        float tempK = UnifiedCellState.DefaultTemperatureKelvin,
        float waterMassKg = 0.0f,
        float seismicWaveAmp = 0.0f,
        float seismicWaveVel = 0.0f,
        float fractureDamage01 = 0.0f,
        float elasticStressPa = 0.0f)
    {
        field.SetCell(wx, wy, wz, new UnifiedCellState
        {
            TemperatureKelvin = tempK,
            ThermalEnthalpyJ = (tempK - UnifiedCellState.DefaultTemperatureKelvin) * UnifiedCellState.DefaultThermalCapacityJPerK,
            WaterMassKg = waterMassKg,
            SeismicWaveAmplitude = seismicWaveAmp,
            SeismicWaveVelocity = seismicWaveVel,
            FractureDamage01 = fractureDamage01,
            ElasticStressPa = elasticStressPa,
            Flags = (ushort)UnifiedCellFlags.Active
        });
    }

    [Fact]
    public void AnalyticalHorology_AndRegistrationBounds_AreDeterministicAndClamped()
    {
        // 1. ComputeRuneWatchPhase wraps smoothly across the 12s cycle and normalizes negative offsets
        ulong quarterTicks = (ulong)(12.0f * 0.25f * 60.0f);
        float p0 = QuicksilverPendulumClockEngine.ComputeRuneWatchPhase(0UL, 0.0f);
        float p1 = QuicksilverPendulumClockEngine.ComputeRuneWatchPhase(quarterTicks, 0.0f);
        float p2 = QuicksilverPendulumClockEngine.ComputeRuneWatchPhase(quarterTicks * 2UL, 0.0f);
        float pFull = QuicksilverPendulumClockEngine.ComputeRuneWatchPhase(quarterTicks * 4UL, 0.0f);

        Assert.InRange(p0, 0.0f, MathF.Tau);
        Assert.True(p1 > p0 && p2 > p1);
        Assert.True(pFull < 0.01f || MathF.Abs(pFull - MathF.Tau) < 0.01f);

        float wrappedNeg = QuicksilverPendulumClockEngine.ComputeRuneWatchPhase(0UL, -0.45f);
        Assert.InRange(wrappedNeg, MathF.Tau - 0.46f, MathF.Tau - 0.44f);

        // 2. ComputeThermalCompensationResidual approaches zero at Graham optimal quicksilver fill
        float optimalResidual = QuicksilverPendulumClockEngine.ComputeThermalCompensationResidual(
            QuicksilverPendulumClockEngine.DefaultNominalLengthM,
            QuicksilverPendulumClockEngine.OptimalQuicksilverFill01);
        float emptyResidual = QuicksilverPendulumClockEngine.ComputeThermalCompensationResidual(
            QuicksilverPendulumClockEngine.DefaultNominalLengthM,
            0.0f);
        Assert.InRange(optimalResidual, 0.0f, 0.01f);
        Assert.InRange(emptyResidual, 0.99f, 1.01f);

        // 3. ComputeCompensatedEffectiveLengthM cancels bronze rod expansion when filled with quicksilver
        float effCompensatedHot = QuicksilverPendulumClockEngine.ComputeCompensatedEffectiveLengthM(
            QuicksilverPendulumClockEngine.DefaultNominalLengthM,
            bobTrimMeters: 0.0f,
            quicksilverFill01: QuicksilverPendulumClockEngine.OptimalQuicksilverFill01,
            rodTempK: 420.0f,
            quicksilverTempK: 420.0f);
        float effUncompensatedHot = QuicksilverPendulumClockEngine.ComputeCompensatedEffectiveLengthM(
            QuicksilverPendulumClockEngine.DefaultNominalLengthM,
            bobTrimMeters: 0.0f,
            quicksilverFill01: 0.0f,
            rodTempK: 420.0f,
            quicksilverTempK: 420.0f);

        Assert.InRange(
            MathF.Abs(effCompensatedHot - QuicksilverPendulumClockEngine.DefaultNominalLengthM),
            0.0f,
            0.0005f);
        Assert.True(effUncompensatedHot > effCompensatedHot + 0.002f);

        float trimmedUp = QuicksilverPendulumClockEngine.ComputeCompensatedEffectiveLengthM(
            1.24f, 0.05f, 0.82f, 293.15f, 293.15f);
        float trimmedDown = QuicksilverPendulumClockEngine.ComputeCompensatedEffectiveLengthM(
            1.24f, -0.05f, 0.82f, 293.15f, 293.15f);
        Assert.True(trimmedUp > 1.24f && trimmedDown < 1.24f);

        float nanFallback = QuicksilverPendulumClockEngine.ComputeCompensatedEffectiveLengthM(
            float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.NaN, float.NaN);
        Assert.True(float.IsFinite(nanFallback));
        Assert.InRange(nanFallback, 0.35f, 3.20f);

        // 4. ComputeTimingDriftSecPerDay: longer pendulum runs slow (< 0), shorter runs fast (> 0), seismic tremor lags
        Assert.Equal(0.0f, QuicksilverPendulumClockEngine.ComputeTimingDriftSecPerDay(1.24f, 1.24f, 0.0f));
        float slowDrift = QuicksilverPendulumClockEngine.ComputeTimingDriftSecPerDay(1.24f, 1.30f, 0.0f);
        float fastDrift = QuicksilverPendulumClockEngine.ComputeTimingDriftSecPerDay(1.24f, 1.18f, 0.0f);
        float seismicDrift = QuicksilverPendulumClockEngine.ComputeTimingDriftSecPerDay(1.24f, 1.24f, 0.5f);
        Assert.True(slowDrift < 0.0f);
        Assert.True(fastDrift > 0.0f);
        Assert.InRange(seismicDrift, -21.1f, -20.9f);

        // 5. Registration rejection, clamping, MaxClocks cap, invalid IDs, and Reset()
        var engine = new QuicksilverPendulumClockEngine();
        Assert.Equal(0u, engine.RegisterClock(new Vector3(float.NaN, 6.0f, 6.0f)));
        Assert.Equal(0u, engine.RegisterClock(new Vector3(6.0f, float.PositiveInfinity, 6.0f)));

        uint c1 = engine.RegisterClock(
            new Vector3(8.5f, 6.0f, 8.5f),
            facingYawRad: float.NaN,
            nominalLengthM: 9.0f,
            quicksilverFill01: 2.5f,
            initialWind01: 3.0f,
            bellFundamentalFreqHz: 9999.0f,
            cadenceMode: QuicksilverClockCadenceMode.Watchkeeping,
            chimeIntervalSec: 0.5f,
            signalRangeMeters: 500.0f);
        Assert.Equal(1u, c1);
        Assert.True(engine.TryGetClock(c1, out QuicksilverPendulumClockNode node1));
        Assert.Equal(0.0f, node1.FacingYawRad);
        Assert.Equal(QuicksilverPendulumClockEngine.MaxNominalLengthM, node1.NominalLengthM);
        Assert.Equal(1.0f, node1.QuicksilverFill01);
        Assert.Equal(1.0f, node1.TorsionWind01);
        Assert.Equal(QuicksilverPendulumClockEngine.MaxBellFreqHz, node1.BellFundamentalFreqHz);
        Assert.Equal(QuicksilverPendulumClockEngine.MinChimeIntervalSec, node1.ChimeIntervalSec);
        Assert.Equal(QuicksilverPendulumClockEngine.MaxSignalRangeMeters, node1.SignalRangeMeters);

        // Invalid ID & NaN parameter guards
        Assert.False(engine.TryGetClock(999u, out _));
        Assert.False(engine.WindTorsionSpring(999u, 0.5f));
        Assert.False(engine.WindTorsionSpring(c1, float.NaN));
        Assert.False(engine.StrikeChimeBell(999u));
        Assert.False(engine.StrikeChimeBell(c1, float.NaN));
        Assert.False(engine.AdjustPendulumBob(999u, 0.02f));
        Assert.False(engine.AdjustPendulumBob(c1, float.PositiveInfinity));
        Assert.False(engine.SetWatchCadenceMode(999u, QuicksilverClockCadenceMode.RuneSyncMaster));
        Assert.False(engine.SetChimeIntervalSeconds(999u, 10.0f));
        Assert.False(engine.SetChimeIntervalSeconds(c1, float.NaN));

        for (int i = 1; i < QuicksilverPendulumClockEngine.MaxClocks; i++)
        {
            uint extraId = engine.RegisterClock(new Vector3(12.0f + i * 2.0f, 6.0f, 8.5f));
            Assert.NotEqual(0u, extraId);
        }

        Assert.Equal(QuicksilverPendulumClockEngine.MaxClocks, engine.ClockCount);
        Assert.Equal(0u, engine.RegisterClock(new Vector3(99.0f, 6.0f, 8.5f)));

        engine.Reset();
        Assert.Equal(0, engine.ClockCount);
        Assert.Equal(0, engine.SyncLinkCount);
        Assert.Equal(0, engine.LatestFrame.ActiveClockCount);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.ClockCount);

        uint afterResetId = engine.RegisterClock(new Vector3(8.5f, 6.0f, 8.5f));
        Assert.Equal(1u, afterResetId);
    }

    [Fact]
    public void PendulumOscillation_BobTrim_CadenceModes_AndBronzeBellChimes_ExecuteDeterministically()
    {
        var world = new VoxelWorld();
        SeedStoneClockPlinth(world, 8, 6, 8);

        var engine = new QuicksilverPendulumClockEngine();
        uint clockId = engine.RegisterClock(
            new Vector3(8.5f, 6.0f, 8.5f),
            nominalLengthM: QuicksilverPendulumClockEngine.DefaultNominalLengthM,
            quicksilverFill01: QuicksilverPendulumClockEngine.OptimalQuicksilverFill01,
            initialWind01: 0.90f,
            cadenceMode: QuicksilverClockCadenceMode.Watchkeeping,
            chimeIntervalSec: 18.0f);
        Assert.NotEqual(0u, clockId);

        // Step via UpdateSimulation with irregular caller deltaTime (Law I enforces fixed 60Hz)
        for (ulong t = 1; t <= 240; t++)
        {
            engine.UpdateSimulation(t, deltaTime: 0.05f, voxelWorld: world);
        }

        Assert.True(engine.TryGetClock(clockId, out QuicksilverPendulumClockNode tickingNode));
        Assert.Equal((byte)1, tickingNode.IsAnchoredInStone);
        Assert.True(tickingNode.IsTicking);
        Assert.True(tickingNode.EscapementBeatCount >= 2u);
        Assert.True(tickingNode.EscapementWheelAngleRad > 0.0f);
        Assert.True(tickingNode.TorsionWind01 < 0.90f);
        Assert.InRange(tickingNode.PendulumAmplitudeRad, 0.08f, 0.25f);

        // Bob trim & quicksilver fill adjustment alters effective length and drift
        Assert.True(engine.AdjustPendulumBob(clockId, bobTrimMeters: 0.50f, quicksilverFill01: 0.25f));
        engine.Step(241UL, world);
        Assert.True(engine.TryGetClock(clockId, out QuicksilverPendulumClockNode trimmedNode));
        Assert.Equal(QuicksilverPendulumClockEngine.MaxBobTrimM, trimmedNode.BobTrimMeters);
        Assert.Equal(0.25f, trimmedNode.QuicksilverFill01);
        Assert.True(trimmedNode.EffectiveLengthM > trimmedNode.NominalLengthM + 0.10f);
        Assert.True(trimmedNode.TimingDriftSecPerDay < -1000.0f);
        Assert.True(trimmedNode.ThermalCompensationResidual01 > 0.50f);

        // Restore trim and accelerate scheduled chime using ForgeChimeCadence + short chime interval
        Assert.True(engine.AdjustPendulumBob(clockId, bobTrimMeters: 0.0f, quicksilverFill01: QuicksilverPendulumClockEngine.OptimalQuicksilverFill01));
        Assert.True(engine.SetWatchCadenceMode(clockId, QuicksilverClockCadenceMode.ForgeChimeCadence));
        Assert.True(engine.SetChimeIntervalSeconds(clockId, 2.0f)); // clamps to MinChimeIntervalSec (4.0s)

        Assert.True(engine.TryGetClock(clockId, out QuicksilverPendulumClockNode preChimeNode));
        Assert.Equal(QuicksilverPendulumClockEngine.MinChimeIntervalSec, preChimeNode.ChimeIntervalSec);
        Assert.True(preChimeNode.ChimeCountdownSec <= QuicksilverPendulumClockEngine.MinChimeIntervalSec);

        uint chimesBefore = preChimeNode.TotalChimeCount;
        bool observedScheduledChime = false;
        for (ulong t = 242; t <= 540; t++)
        {
            engine.Step(t, world);
            if (engine.TryGetClock(clockId, out QuicksilverPendulumClockNode probe) &&
                probe.TotalChimeCount > chimesBefore &&
                probe.IsChiming)
            {
                observedScheduledChime = true;
                Assert.Equal(QuicksilverClockOperationalState.ChimingBell, probe.OperationalState);
                Assert.True(probe.BellAcousticPowerWatts > 0.5f);
                Assert.True(probe.BellSoundPressureLevelDb > 80.0f);
                break;
            }
        }
        Assert.True(observedScheduledChime);

        // Explicit multi-strike bell command fires immediate strike and sequences remaining strikes
        uint multiId = engine.RegisterClock(new Vector3(16.5f, 6.0f, 8.5f), cadenceMode: QuicksilverClockCadenceMode.ForgeChimeCadence, chimeIntervalSec: 18.0f);
        engine.Step(540UL, world);
        Assert.True(engine.TryGetClock(multiId, out QuicksilverPendulumClockNode beforeStrike));
        uint countBeforeStrike = beforeStrike.TotalChimeCount;
        Assert.True(engine.StrikeChimeBell(multiId, hammerIntensity01: 1.0f, chimeCount: 3u));
        Assert.True(engine.TryGetClock(multiId, out QuicksilverPendulumClockNode immediateStrike));
        Assert.Equal((byte)1, immediateStrike.ChimeStrikePulse);
        Assert.Equal(countBeforeStrike + 1u, immediateStrike.TotalChimeCount);
        Assert.Equal(2u, immediateStrike.ChimeStrikesRemaining);

        for (ulong t = 541; t <= 840; t++)
        {
            engine.Step(t, world);
            if (engine.TryGetClock(multiId, out QuicksilverPendulumClockNode cur) && cur.ChimeStrikesRemaining == 0u)
            {
                break;
            }
        }

        Assert.True(engine.TryGetClock(multiId, out QuicksilverPendulumClockNode afterMultiStrike));
        Assert.Equal(0u, afterMultiStrike.ChimeStrikesRemaining);
        Assert.True(afterMultiStrike.TotalChimeCount >= countBeforeStrike + 3u);

        // Dormant cadence stops ticking cleanly
        Assert.True(engine.SetWatchCadenceMode(clockId, QuicksilverClockCadenceMode.Dormant));
        engine.Step(841UL, world);
        Assert.True(engine.TryGetClock(clockId, out QuicksilverPendulumClockNode dormantNode));
        Assert.False(dormantNode.IsTicking);
        Assert.Equal(QuicksilverClockOperationalState.Stopped, dormantNode.OperationalState);
    }

    [Fact]
    public void SpringExhaustion_FloodedJammed_SeismicDetuned_AndRuneWatchSyncLinks_BehaveEndToEnd()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        SeedStoneClockPlinth(world, 8, 6, 8);
        SeedStoneClockPlinth(world, 18, 6, 8);

        var engine = new QuicksilverPendulumClockEngine();
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        // 1. Spring exhaustion -> stops ticking; WindTorsionSpring -> resumes ticking
        uint lowWindId = engine.RegisterClock(
            new Vector3(8.5f, 6.0f, 8.5f),
            initialWind01: 0.016f,
            cadenceMode: QuicksilverClockCadenceMode.RuneSyncMaster,
            signalRangeMeters: 32.0f);

        bool exhausted = false;
        for (ulong t = 1; t <= 180; t++)
        {
            engine.Step(t, world, unifiedField, null, fluxBus);
            if (engine.TryGetClock(lowWindId, out QuicksilverPendulumClockNode probe) &&
                probe.OperationalState == QuicksilverClockOperationalState.SpringExhausted)
            {
                exhausted = true;
                Assert.False(probe.IsTicking);
                Assert.True(probe.TorsionWind01 <= QuicksilverPendulumClockEngine.MinOperatingWind01);
                break;
            }
        }
        Assert.True(exhausted);

        Assert.True(engine.TryGetClock(lowWindId, out QuicksilverPendulumClockNode exhaustedNode));
        uint beatsWhileExhausted = exhaustedNode.EscapementBeatCount;
        for (ulong t = 181; t <= 220; t++)
        {
            engine.Step(t, world, unifiedField, null, fluxBus);
        }
        Assert.True(engine.TryGetClock(lowWindId, out QuicksilverPendulumClockNode stillExhausted));
        Assert.Equal(beatsWhileExhausted, stillExhausted.EscapementBeatCount);

        // Wind torsion spring and verify recovery
        Assert.True(engine.WindTorsionSpring(lowWindId, 0.85f));
        Assert.True(engine.TryGetClock(lowWindId, out QuicksilverPendulumClockNode rewound));
        Assert.True(rewound.TorsionWind01 > 0.80f);
        Assert.Equal(rewound.TorsionWind01, rewound.CounterweightHeight01);
        Assert.True(rewound.TorsionTorqueNm > 35.0f);

        for (ulong t = 221; t <= 340; t++)
        {
            engine.Step(t, world, unifiedField, null, fluxBus);
        }
        Assert.True(engine.TryGetClock(lowWindId, out QuicksilverPendulumClockNode recoveredFromWind));
        Assert.True(recoveredFromWind.IsTicking);
        Assert.True(recoveredFromWind.EscapementBeatCount > beatsWhileExhausted);

        // 2. FloodedOrJammed via VoxelWorld deep water and recovery
        world.SetVoxel(8, 5, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 7));
        engine.Step(341UL, world, unifiedField, null, fluxBus);
        Assert.True(engine.TryGetClock(lowWindId, out QuicksilverPendulumClockNode floodedNode));
        Assert.Equal((byte)1, floodedNode.IsFloodedOrJammed);
        Assert.Equal(QuicksilverClockOperationalState.FloodedOrJammed, floodedNode.OperationalState);
        Assert.False(floodedNode.IsTicking);
        Assert.False(engine.StrikeChimeBell(lowWindId));
        Assert.Equal(0.0f, floodedNode.BellAcousticPowerWatts);
        Assert.Equal(0.0f, floodedNode.BellSoundPressureLevelDb);

        // Restore stone foundation -> recovers
        world.SetVoxel(8, 5, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 293));
        engine.Step(342UL, world, unifiedField, null, fluxBus);
        Assert.True(engine.TryGetClock(lowWindId, out QuicksilverPendulumClockNode drainedNode));
        Assert.Equal((byte)0, drainedNode.IsFloodedOrJammed);
        Assert.True(drainedNode.IsTicking);

        // FloodedOrJammed via UnifiedPotentialField WaterMassKg > 550 kg
        SeedUnifiedCell(unifiedField, 9, 5, 8, waterMassKg: 700.0f);
        engine.Step(343UL, world, unifiedField, null, fluxBus);
        Assert.True(engine.TryGetClock(lowWindId, out QuicksilverPendulumClockNode fieldFlooded));
        Assert.Equal((byte)1, fieldFlooded.IsFloodedOrJammed);
        Assert.Equal(QuicksilverClockOperationalState.FloodedOrJammed, fieldFlooded.OperationalState);
        SeedUnifiedCell(unifiedField, 9, 5, 8, waterMassKg: 0.0f);

        // 3. RuneWatchSyncLink formation between Master (8.5, 6, 8.5) and Follower (18.5, 6, 8.5) + Rock Occlusion
        uint followerId = engine.RegisterClock(
            new Vector3(18.5f, 6.0f, 8.5f),
            initialWind01: 0.90f,
            cadenceMode: QuicksilverClockCadenceMode.Watchkeeping,
            signalRangeMeters: 32.0f);

        for (ulong t = 344; t <= 420; t++)
        {
            engine.Step(t, world, unifiedField, null, fluxBus);
        }

        Assert.Equal(1, engine.SyncLinkCount);
        RuneWatchSyncLink clearLink = engine.SyncLinks[0];
        Assert.Equal((byte)1, clearLink.IsActive);
        Assert.Equal((byte)0, clearLink.IsRockOccluded);
        Assert.False(clearLink.HasRockOcclusion);
        Assert.InRange(clearLink.SpanMeters, 9.9f, 10.1f);
        Assert.True(clearLink.SyncClarity01 > 0.50f);

        // Place granite occlusion wall along bell-tower height (y = 7..12) between x = 8 and x = 18
        for (int y = 7; y <= 12; y++)
        {
            for (int z = 7; z <= 10; z++)
            {
                world.SetVoxel(13, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 290));
            }
        }

        engine.Step(421UL, world, unifiedField, null, fluxBus);
        Assert.Equal(1, engine.SyncLinkCount);
        RuneWatchSyncLink occludedLink = engine.SyncLinks[0];
        Assert.Equal((byte)1, occludedLink.IsRockOccluded);
        Assert.True(occludedLink.HasRockOcclusion);
        Assert.True(occludedLink.SyncClarity01 < clearLink.SyncClarity01 * 0.65f);

        // 4. SeismicDetuned & SeismicSentinel automatic warning chimes
        Assert.True(engine.SetWatchCadenceMode(followerId, QuicksilverClockCadenceMode.SeismicSentinel));
        Assert.True(engine.SetChimeIntervalSeconds(followerId, 120.0f));
        Assert.True(engine.TryGetClock(followerId, out QuicksilverPendulumClockNode preSeismicFollower));
        uint chimesBeforeSeismic = preSeismicFollower.TotalChimeCount;

        // Seed seismic strain around follower (18, 5, 8)
        SeedUnifiedCell(
            unifiedField,
            19,
            5,
            8,
            seismicWaveAmp: 0.75f,
            seismicWaveVel: 0.65f,
            fractureDamage01: 0.85f,
            elasticStressPa: 650_000.0f);

        bool observedDetuned = false;
        bool observedSentinelChime = false;
        for (ulong t = 422; t <= 470; t++)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(new Vector3(18.5f, 6.0f, 8.5f), 4.0f, 12.0f, t, CausalFluxKind.SeismicStrain, 3));
            engine.Step(t, world, unifiedField, null, fluxBus);

            if (engine.TryGetClock(followerId, out QuicksilverPendulumClockNode seismicProbe))
            {
                if (seismicProbe.SeismicTremorIntensity01 >= 0.18f &&
                    seismicProbe.OperationalState == QuicksilverClockOperationalState.SeismicDetuned)
                {
                    observedDetuned = true;
                    Assert.True(seismicProbe.TimingDriftSecPerDay < -7.0f);
                }
                if (seismicProbe.TotalChimeCount > chimesBeforeSeismic && seismicProbe.IsChiming)
                {
                    observedSentinelChime = true;
                }
            }
        }

        Assert.True(observedDetuned || observedSentinelChime);
        Assert.True(observedSentinelChime);
    }

    [Fact]
    public void CoupledWorld_PotentialField_AcousticEngine_AndFluxBus_InteractBidirectionally()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var acousticEngine = new VolumetricAcousticWaveEngine(16, 16, 16, 1.0f);
        var engine = new QuicksilverPendulumClockEngine();

        Vector3 posA = new(8.5f, 6.0f, 8.5f);
        SeedHotMagmaChamber(world, 8, 6, 8);
        SeedUnifiedCell(unifiedField, 9, 5, 8, tempK: 480.0f);

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);
        engine.AttachAcousticEngine(acousticEngine, posA);
        engine.SetAcousticGridAnchor(posA);
        Assert.Equal(posA, engine.AcousticGridAnchorWorld);

        uint idA = engine.RegisterClock(
            posA,
            nominalLengthM: QuicksilverPendulumClockEngine.DefaultNominalLengthM,
            quicksilverFill01: QuicksilverPendulumClockEngine.OptimalQuicksilverFill01,
            initialWind01: 0.95f,
            cadenceMode: QuicksilverClockCadenceMode.Watchkeeping,
            signalRangeMeters: 32.0f);

        // Strike bell on a tick aligned with (t % 4 == 0) so VolumetricAcousticWaveEngine receives impulses
        Assert.True(engine.StrikeChimeBell(idA, hammerIntensity01: 1.0f, chimeCount: 2u));

        for (ulong t = 1; t <= 24; t++)
        {
            if ((t % 6UL) == 1UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(posA, 3.0f, 10.0f, t, CausalFluxKind.Thermal, 1));
            }

            engine.Step(t, world, unifiedField, acousticEngine, fluxBus);
            acousticEngine.StepSimulation(QuicksilverPendulumClockEngine.FixedDeltaTime);
            unifiedField.StepTick(t, world, fluxBus);
        }

        // Verify thermal heating and Graham thermal compensation keeping EffectiveLengthM close to NominalLengthM
        Assert.True(engine.TryGetClock(idA, out QuicksilverPendulumClockNode heatedNode));
        Assert.True(heatedNode.CoupledVoxelsCount > 0);
        Assert.True(heatedNode.AmbientTempK > QuicksilverPendulumClockEngine.ReferenceCavernTempK + 20.0f);
        Assert.True(heatedNode.QuicksilverTempK > QuicksilverPendulumClockEngine.ReferenceCavernTempK + 10.0f);
        Assert.True(heatedNode.AmbientTempK > heatedNode.QuicksilverTempK); // bronze rod warms faster than Hg reservoir
        Assert.InRange(MathF.Abs(heatedNode.EffectiveLengthM - heatedNode.NominalLengthM), 0.0f, 0.005f);
        Assert.True(heatedNode.ThermalCompensationResidual01 < 0.01f);

        // Verify VolumetricAcousticWaveEngine received bell impulse at grid center (8, 11, 8)
        acousticEngine.SampleListener(8, 11, 8, 8, 11, 8, out AcousticListenerSample listenerSample);
        Assert.True(listenerSample.PerceivedAmplitudeRms > 0.0f);
        Assert.True(listenerSample.PerceivedDecibelsSpl > 20.0f);

        // Strike bell on tick 25 before unifiedField.StepTick so AccumulatedStressImpulseNs is directly observable
        Assert.True(engine.StrikeChimeBell(idA, hammerIntensity01: 1.0f, chimeCount: 1u));
        engine.Step(25UL, world, unifiedField, acousticEngine, fluxBus);

        // Verify UnifiedPotentialField received stress impulse from bell strike at (8, 6, 8)
        Assert.True(unifiedField.TryGetCell(8, 6, 8, out UnifiedCellState cellAtClock));
        Assert.True(cellAtClock.AccumulatedStressImpulseNs > 0.0f || MathF.Abs(cellAtClock.ElasticStressPa) > 0.0f);

        // Verify CausalFluxBus received KineticShockwave quantum from bell tower chime
        float shockFlux = fluxBus.Sample(posA + new Vector3(0.0f, 3.2f, 0.0f), CausalFluxKind.KineticShockwave, 24UL);
        Assert.True(shockFlux > 0.0f);
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishesLockFreePingPongBuffers_WithoutMutation()
    {
        var world = new VoxelWorld();
        SeedStoneClockPlinth(world, 8, 6, 8);
        SeedStoneClockPlinth(world, 16, 6, 8);

        var engine = new QuicksilverPendulumClockEngine();
        uint id1 = engine.RegisterClock(new Vector3(8.5f, 6.0f, 8.5f), cadenceMode: QuicksilverClockCadenceMode.RuneSyncMaster);
        uint id2 = engine.RegisterClock(new Vector3(16.5f, 6.0f, 8.5f), cadenceMode: QuicksilverClockCadenceMode.Watchkeeping);

        QuicksilverPendulumClockSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.False(initial.Initialized);

        engine.Step(1UL, world);
        QuicksilverPendulumClockSnapshot snap1 = engine.SnapshotBuffer.Current;
        Assert.True(snap1.Initialized);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);
        Assert.Equal(2, snap1.ClockCount);
        Assert.Equal(id1, snap1.Clocks[0].ClockId);
        Assert.Equal(id2, snap1.Clocks[1].ClockId);
        Assert.Equal(engine.SyncLinkCount, snap1.SyncLinkCount);

        engine.Step(2UL, world);
        QuicksilverPendulumClockSnapshot snap2 = engine.SnapshotBuffer.Current;
        Assert.False(ReferenceEquals(snap1, snap2));
        Assert.Equal(2UL, snap2.Frame.MicroTickIndex);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);

        engine.Step(3UL, world);
        QuicksilverPendulumClockSnapshot snap3 = engine.SnapshotBuffer.Current;
        Assert.True(ReferenceEquals(snap1, snap3));
        Assert.Equal(3UL, snap3.Frame.MicroTickIndex);

        var customSnapshot = new QuicksilverPendulumClockSnapshot();
        engine.CaptureSnapshot(customSnapshot);
        Assert.True(customSnapshot.Initialized);
        Assert.Equal(3UL, customSnapshot.Frame.MicroTickIndex);
        Assert.Equal(2, customSnapshot.ClockCount);
        Assert.Equal(engine.SyncLinkCount, customSnapshot.SyncLinkCount);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var acousticEngine = new VolumetricAcousticWaveEngine(32, 16, 32, 1.0f);
        var engine = new QuicksilverPendulumClockEngine();
        var manualSnapshot = new QuicksilverPendulumClockSnapshot();

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(14.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 14.5f);
        Vector3 p4 = new(24.5f, 6.0f, 24.5f);

        SeedHotMagmaChamber(world, 6, 6, 6);
        SeedStoneClockPlinth(world, 14, 6, 6, tempK: 295);
        SeedStoneClockPlinth(world, 6, 6, 14, tempK: 275);
        SeedStoneClockPlinth(world, 24, 6, 24, tempK: 340);

        // Granite occlusion wall between p2 and p4
        for (int z = 10; z <= 18; z++)
        {
            for (int y = 5; y <= 11; y++)
            {
                world.SetVoxel(19, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 286));
            }
        }

        // Pre-materialize UnifiedPotentialField chunks covering all sampling, accumulation, and flux regions
        for (int cy = 0; cy <= 2; cy++)
        {
            for (int cx = -2; cx <= 4; cx++)
            {
                for (int cz = -2; cz <= 4; cz++)
                {
                    unifiedField.EnsureChunkSlot(cx, cy, cz);
                }
            }
        }

        SeedUnifiedCell(unifiedField, 6, 5, 6, tempK: 490.0f);
        SeedUnifiedCell(unifiedField, 14, 5, 6, tempK: 310.0f, seismicWaveAmp: 0.25f);
        SeedUnifiedCell(unifiedField, 24, 5, 24, tempK: 360.0f, fractureDamage01: 0.40f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachAcousticEngine(acousticEngine, p1);

        uint id1 = engine.RegisterClock(p1, 0.0f, 1.24f, 0.82f, 0.90f, 293.66f, QuicksilverClockCadenceMode.RuneSyncMaster, 12.0f, 28.0f);
        uint id2 = engine.RegisterClock(p2, 0.5f, 1.50f, 0.78f, 0.80f, 329.63f, QuicksilverClockCadenceMode.Watchkeeping, 16.0f, 28.0f);
        uint id3 = engine.RegisterClock(p3, 1.1f, 0.95f, 0.85f, 0.75f, 246.94f, QuicksilverClockCadenceMode.ForgeChimeCadence, 10.0f, 24.0f);
        uint id4 = engine.RegisterClock(p4, 2.2f, 1.85f, 0.65f, 0.85f, 196.00f, QuicksilverClockCadenceMode.SeismicSentinel, 20.0f, 36.0f);

        // Warmup ticks prior to zero-allocation measurement
        for (ulong t = 1; t <= 20; t++)
        {
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, acousticEngine, fluxBus);
            acousticEngine.StepSimulation(QuicksilverPendulumClockEngine.FixedDeltaTime);
            engine.CaptureSnapshot(manualSnapshot);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long before = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0x9E3779B9U;
        for (ulong t = 21; t <= 1020; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 13UL) == 0UL)
            {
                uint targetId = (rng & 3U) switch
                {
                    0U => id1,
                    1U => id2,
                    2U => id3,
                    _ => id4
                };

                float windDelta = -0.05f + (((rng >> 4) & 31U) * 0.025f);
                engine.WindTorsionSpring(targetId, windDelta);

                float bobTrim = -0.10f + (((rng >> 10) & 31U) * 0.007f);
                float hgFill = 0.25f + (((rng >> 16) & 15U) * 0.05f);
                engine.AdjustPendulumBob(targetId, bobTrim, hgFill);
            }

            if ((t % 23UL) == 0UL)
            {
                uint modeTarget = ((rng >> 3) & 1U) == 0U ? id2 : id3;
                QuicksilverClockCadenceMode mode = (QuicksilverClockCadenceMode)(1U + ((rng >> 6) % 4U));
                engine.SetWatchCadenceMode(modeTarget, mode);

                float interval = 4.0f + (((rng >> 12) & 15U) * 3.0f);
                engine.SetChimeIntervalSeconds(modeTarget, interval);
            }

            if ((t % 29UL) == 0UL)
            {
                uint bellTarget = ((rng >> 2) & 1U) == 0U ? id1 : id4;
                float intensity = 0.25f + (((rng >> 14) & 7U) * 0.1f);
                uint strikes = 1U + ((rng >> 19) & 3U);
                engine.StrikeChimeBell(bellTarget, intensity, strikes);
            }

            if ((t % 37UL) == 0UL)
            {
                float mag = 1.5f + ((rng >> 8) & 15U) * 0.4f;
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 12.0f, t, CausalFluxKind.Thermal, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p4, mag * 0.8f, 14.0f, t, CausalFluxKind.SeismicStrain, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, mag * 0.5f, 10.0f, t, CausalFluxKind.StructuralCaveIn, 3));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, acousticEngine, fluxBus);
            acousticEngine.StepSimulation(QuicksilverPendulumClockEngine.FixedDeltaTime);
            engine.CaptureSnapshot(manualSnapshot);
            QuicksilverPendulumClockSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly QuicksilverPendulumClockSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveClockCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.ClockCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanTorsionWind01) && frame.MeanTorsionWind01 >= 0.0f && frame.MeanTorsionWind01 <= 1.0f);
            Assert.True(float.IsFinite(frame.MeanQuicksilverTempK) && frame.MeanQuicksilverTempK >= QuicksilverPendulumClockEngine.MinCavernTempK && frame.MeanQuicksilverTempK <= QuicksilverPendulumClockEngine.MaxCavernTempK);
            Assert.True(float.IsFinite(frame.MeanAbsoluteDriftSecPerDay) && frame.MeanAbsoluteDriftSecPerDay >= 0.0f);
            Assert.True(float.IsFinite(frame.PeakBellLevelDb) && frame.PeakBellLevelDb >= 0.0f && frame.PeakBellLevelDb <= 134.0f);
            Assert.True(float.IsFinite(frame.TotalBellAcousticPowerWatts) && frame.TotalBellAcousticPowerWatts >= 0.0f);
            Assert.True(float.IsFinite(frame.GlobalRuneWatchPhaseRad) && frame.GlobalRuneWatchPhaseRad >= 0.0f && frame.GlobalRuneWatchPhaseRad <= MathF.Tau);

            for (int i = 0; i < published.ClockCount; i++)
            {
                ref readonly QuicksilverPendulumClockNode clock = ref published.Clocks[i];
                Assert.True(float.IsFinite(clock.EffectiveLengthM) && clock.EffectiveLengthM >= 0.35f && clock.EffectiveLengthM <= 3.20f);
                Assert.True(float.IsFinite(clock.PendulumAngleRad) && clock.PendulumAngleRad >= -0.75f && clock.PendulumAngleRad <= 0.75f);
                Assert.True(float.IsFinite(clock.PendulumAngularVelRadS) && clock.PendulumAngularVelRadS >= -3.5f && clock.PendulumAngularVelRadS <= 3.5f);
                Assert.True(float.IsFinite(clock.PendulumAmplitudeRad) && clock.PendulumAmplitudeRad >= 0.0f);
                Assert.True(float.IsFinite(clock.PendulumPhaseRad) && clock.PendulumPhaseRad >= 0.0f && clock.PendulumPhaseRad <= MathF.Tau);
                Assert.True(float.IsFinite(clock.NaturalFrequencyRadS) && clock.NaturalFrequencyRadS > 0.0f);
                Assert.True(float.IsFinite(clock.EscapementWheelAngleRad) && clock.EscapementWheelAngleRad >= 0.0f && clock.EscapementWheelAngleRad <= MathF.Tau);
                Assert.True(float.IsFinite(clock.MinuteHandAngleRad) && clock.MinuteHandAngleRad >= 0.0f && clock.MinuteHandAngleRad <= MathF.Tau);
                Assert.True(float.IsFinite(clock.HourHandAngleRad) && clock.HourHandAngleRad >= 0.0f && clock.HourHandAngleRad <= MathF.Tau);
                Assert.True(float.IsFinite(clock.TorsionWind01) && clock.TorsionWind01 >= 0.0f && clock.TorsionWind01 <= 1.0f);
                Assert.True(float.IsFinite(clock.TorsionTorqueNm) && clock.TorsionTorqueNm >= 0.0f && clock.TorsionTorqueNm <= QuicksilverPendulumClockEngine.MaxTorsionTorqueNm);
                Assert.True(float.IsFinite(clock.CounterweightHeight01) && clock.CounterweightHeight01 >= 0.0f && clock.CounterweightHeight01 <= 1.0f);
                Assert.True(float.IsFinite(clock.AmbientTempK) && clock.AmbientTempK >= QuicksilverPendulumClockEngine.MinCavernTempK && clock.AmbientTempK <= QuicksilverPendulumClockEngine.MaxCavernTempK);
                Assert.True(float.IsFinite(clock.QuicksilverTempK) && clock.QuicksilverTempK >= QuicksilverPendulumClockEngine.MinCavernTempK && clock.QuicksilverTempK <= QuicksilverPendulumClockEngine.MaxCavernTempK);
                Assert.True(float.IsFinite(clock.ThermalCompensationResidual01) && clock.ThermalCompensationResidual01 >= 0.0f && clock.ThermalCompensationResidual01 <= 2.0f);
                Assert.True(float.IsFinite(clock.SeismicTremorIntensity01) && clock.SeismicTremorIntensity01 >= 0.0f && clock.SeismicTremorIntensity01 <= 1.0f);
                Assert.True(float.IsFinite(clock.TimingDriftSecPerDay));
                Assert.True(float.IsFinite(clock.ChimeCountdownSec));
                Assert.True(float.IsFinite(clock.BellStrikeTimerSec) && clock.BellStrikeTimerSec >= 0.0f);
                Assert.True(float.IsFinite(clock.BellVibrationAmplitude01) && clock.BellVibrationAmplitude01 >= 0.0f && clock.BellVibrationAmplitude01 <= 1.0f);
                Assert.True(float.IsFinite(clock.BellAcousticPowerWatts) && clock.BellAcousticPowerWatts >= 0.0f);
                Assert.True(float.IsFinite(clock.BellSoundPressureLevelDb) && clock.BellSoundPressureLevelDb >= 0.0f && clock.BellSoundPressureLevelDb <= 134.0f);
                Assert.True(float.IsFinite(clock.RuneSyncPhaseErrorRad));
                Assert.True(float.IsFinite(clock.RuneSyncClarity01) && clock.RuneSyncClarity01 >= 0.0f && clock.RuneSyncClarity01 <= 1.0f);
            }

            for (int l = 0; l < published.SyncLinkCount; l++)
            {
                ref readonly RuneWatchSyncLink link = ref published.SyncLinks[l];
                Assert.True(float.IsFinite(link.SyncClarity01) && link.SyncClarity01 >= 0.0f && link.SyncClarity01 <= 1.0f);
                Assert.True(float.IsFinite(link.PhaseErrorRad) && link.PhaseErrorRad >= 0.0f);
                Assert.True(float.IsFinite(link.SpanMeters) && link.SpanMeters >= 0.0f);
                Assert.True(float.IsFinite(link.ChimeResonanceDb) && link.ChimeResonanceDb >= 0.0f && link.ChimeResonanceDb <= 134.0f);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(before, after);
        Assert.True(engine.TryGetClock(id1, out _));
        Assert.True(engine.TryGetClock(id4, out _));
    }
}
