using System;
using System.Numerics;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class ObsidianTuningMonolithEngineTests
{
    private static void SeedStonePlinth(VoxelWorld world, int bx, int by, int bz, MaterialId material = MaterialId.RockBasalt, ushort tempK = 291)
    {
        for (int ox = -1; ox <= 1; ox++)
        {
            for (int oz = -1; oz <= 1; oz++)
            {
                world.SetVoxel(bx + ox, by - 1, bz + oz, Voxel.CreateSolid(material, tempK));
            }
        }
    }

    private static void SeedFloodedChamber(VoxelWorld world, int bx, int by, int bz, byte fluidDepth = 7)
    {
        SeedStonePlinth(world, bx, by, bz, MaterialId.RockBasalt, tempK: 289);
        for (int ox = -3; ox <= 3; ox++)
        {
            for (int oz = -3; oz <= 3; oz++)
            {
                for (int dy = 0; dy <= 3; dy++)
                {
                    world.SetVoxel(bx + ox, by + dy, bz + oz, Voxel.CreateFluid(MaterialId.LiquidWater, 289, fluidDepth: fluidDepth));
                }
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

    private static bool TryGetMonolith(ObsidianTuningMonolithEngine engine, uint id, out ObsidianMonolithNode node)
    {
        ReadOnlySpan<ObsidianMonolithNode> list = engine.Monoliths;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].MonolithId == id)
            {
                node = list[i];
                return true;
            }
        }

        node = default;
        return false;
    }

    private static bool ContainsEvent(ObsidianTuningMonolithEngine engine, ObsidianHarmonicEventKind kind, uint monolithId = 0u)
    {
        ReadOnlySpan<ObsidianHarmonicEvent> events = engine.RecentEvents;
        for (int i = 0; i < events.Length; i++)
        {
            if (events[i].Kind == kind && (monolithId == 0u || events[i].MonolithId == monolithId))
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void Registration_ClampsBoundsRejectsNonFinite_AndStartsQuiescent()
    {
        var engine = new ObsidianTuningMonolithEngine();

        Assert.Equal(0u, engine.RegisterMonolith(new Vector3(float.NaN, 5.0f, 5.0f)));
        Assert.Equal(0u, engine.RegisterMonolith(new Vector3(5.0f, float.PositiveInfinity, 5.0f)));
        Assert.Equal(0u, engine.RegisterMonolith(new Vector3(5.0f, 5.0f, float.NegativeInfinity)));
        Assert.Equal(0, engine.MonolithCount);

        uint clampedId = engine.RegisterMonolith(
            position: new Vector3(12.5f, 6.0f, 12.5f),
            facingYawRad: float.NaN,
            heightMeters: 99.0f,
            tineWidthMeters: 0.01f,
            tineGapMeters: 5.0f,
            fluteCount: 25,
            temperingTrimHz: 999.0f,
            strikeMode: ObsidianMalletStrikeMode.Dormant,
            signalRangeMeters: 200.0f);

        Assert.NotEqual(0u, clampedId);
        Assert.Equal(1, engine.MonolithCount);
        Assert.True(TryGetMonolith(engine, clampedId, out ObsidianMonolithNode initial));

        Assert.Equal(0.0f, initial.FacingYawRad);
        Assert.Equal(ObsidianTuningMonolithEngine.MaxHeightMeters, initial.HeightMeters);
        Assert.Equal(ObsidianTuningMonolithEngine.MinTineWidthMeters, initial.TineWidthMeters);
        Assert.Equal(1.20f, initial.TineGapMeters);
        Assert.Equal((byte)12, initial.FluteCount);
        Assert.Equal(320.0f, initial.TemperingTrimHz);
        Assert.Equal(ObsidianTuningMonolithEngine.MaxSignalRangeMeters, initial.SignalRangeMeters);

        // Quiescent invariants before stepping
        Assert.Equal((byte)1, initial.IsActive);
        Assert.Equal(0.0f, initial.StandingWaveAmplitude01);
        Assert.Equal(0.0f, initial.StandingWaveDisplacement01);
        Assert.Equal(0.0f, initial.StandingWaveVelocity);
        Assert.Equal(0.0f, initial.AcousticPowerWatts);
        Assert.Equal(0.0f, initial.SoundPressureLevelDb);
        Assert.Equal(0u, initial.TotalStrikeCount);
        Assert.Equal(ObsidianMonolithOperationalState.Silent, initial.OperationalState);
        Assert.False(initial.IsResonating);

        // Stepping a dormant monolith keeps it quiescent
        for (ulong t = 1; t <= 30; t++)
        {
            engine.Step(t);
        }

        Assert.True(TryGetMonolith(engine, clampedId, out ObsidianMonolithNode stepped));
        Assert.Equal(0.0f, stepped.StandingWaveAmplitude01);
        Assert.Equal(0.0f, stepped.AcousticPowerWatts);
        Assert.Equal(ObsidianMonolithOperationalState.Silent, stepped.OperationalState);
        Assert.False(stepped.IsResonating);
        Assert.Equal(0, engine.EventCount);

        // Capacity enforcement up to MaxMonoliths
        for (int i = 1; i < ObsidianTuningMonolithEngine.MaxMonoliths; i++)
        {
            uint extraId = engine.RegisterMonolith(new Vector3(12.5f + (i * 2.0f), 6.0f, 12.5f));
            Assert.NotEqual(0u, extraId);
        }

        Assert.Equal(ObsidianTuningMonolithEngine.MaxMonoliths, engine.MonolithCount);
        Assert.Equal(0u, engine.RegisterMonolith(new Vector3(90.0f, 6.0f, 90.0f)));

        engine.Reset();
        Assert.Equal(0, engine.MonolithCount);
        Assert.Equal(0, engine.OreVeinCount);
        Assert.Equal(0, engine.ChorusLinkCount);
        Assert.Equal(0, engine.EventCount);
    }

    [Fact]
    public void MalletStrike_ExcitesStandingWave_AndQualityFactorDampingDecaysCleanly()
    {
        var world = new VoxelWorld();
        SeedStonePlinth(world, 10, 6, 10);
        // Leave (30, 5, 30) unanchored (air beneath) for Q-factor & anchor comparison

        var engine = new ObsidianTuningMonolithEngine();
        uint anchoredId = engine.RegisterMonolith(
            new Vector3(10.5f, 6.0f, 10.5f),
            heightMeters: 2.20f,
            tineWidthMeters: 0.36f,
            strikeMode: ObsidianMalletStrikeMode.FundamentalStrike);
        uint unanchoredId = engine.RegisterMonolith(
            new Vector3(30.5f, 6.0f, 30.5f),
            heightMeters: 2.20f,
            tineWidthMeters: 0.36f,
            strikeMode: ObsidianMalletStrikeMode.HarmonicOvertone);

        Assert.False(engine.StrikeMonolith(999999u));
        Assert.True(engine.StrikeMonolith(anchoredId, 1.0f));
        Assert.True(engine.StrikeMonolith(unanchoredId, 1.0f));

        Assert.True(TryGetMonolith(engine, anchoredId, out ObsidianMonolithNode preStep));
        Assert.Equal(1u, preStep.TotalStrikeCount);
        Assert.Equal((byte)1, preStep.MalletStrikePulse);
        Assert.True(preStep.StandingWaveAmplitude01 > 0.9f);
        Assert.True(preStep.StandingWaveDisplacement01 > 0.0f);
        Assert.True(preStep.StandingWaveVelocity > 0.0f);

        engine.Step(1UL, world);

        Assert.True(ContainsEvent(engine, ObsidianHarmonicEventKind.MalletStrike, anchoredId));
        Assert.True(ContainsEvent(engine, ObsidianHarmonicEventKind.MalletStrike, unanchoredId));

        Assert.True(TryGetMonolith(engine, anchoredId, out ObsidianMonolithNode anchored));
        Assert.True(TryGetMonolith(engine, unanchoredId, out ObsidianMonolithNode unanchored));

        Assert.Equal((byte)1, anchored.IsAnchoredInStone);
        Assert.Equal((byte)0, unanchored.IsAnchoredInStone);
        Assert.Equal(1.0f, anchored.OvertoneRatio);
        Assert.Equal(2.0f, unanchored.OvertoneRatio);
        Assert.Equal(ObsidianMonolithOperationalState.Resonating, anchored.OperationalState);
        Assert.Equal(ObsidianMonolithOperationalState.DetunedCracked, unanchored.OperationalState);
        Assert.True(anchored.IsResonating);
        Assert.True(anchored.AcousticPowerWatts > 0.0f);
        Assert.True(anchored.SoundPressureLevelDb > 80.0f);
        Assert.True(anchored.QualityFactorQ > unanchored.QualityFactorQ);
        Assert.True(unanchored.EffectiveDampingPerSec > anchored.EffectiveDampingPerSec);

        // Track monotonic envelope decay without re-striking and ensure zero NaN/Infinity
        float prevAmp = anchored.StandingWaveAmplitude01;
        for (ulong t = 2; t <= 1800; t++)
        {
            engine.Step(t, world);
            Assert.True(TryGetMonolith(engine, anchoredId, out ObsidianMonolithNode cur));
            Assert.True(float.IsFinite(cur.StandingWaveAmplitude01));
            Assert.True(float.IsFinite(cur.StandingWaveDisplacement01));
            Assert.True(float.IsFinite(cur.StandingWaveVelocity));
            Assert.True(float.IsFinite(cur.StandingWavePhaseRad));
            Assert.True(float.IsFinite(cur.QualityFactorQ) && cur.QualityFactorQ >= 2.5f);
            Assert.True(float.IsFinite(cur.EffectiveDampingPerSec) && cur.EffectiveDampingPerSec > 0.0f);
            Assert.True(float.IsFinite(cur.AcousticPowerWatts) && cur.AcousticPowerWatts >= 0.0f);
            Assert.True(float.IsFinite(cur.SoundPressureLevelDb) && cur.SoundPressureLevelDb >= 0.0f);

            Assert.True(cur.StandingWaveAmplitude01 <= prevAmp + 1e-6f);
            prevAmp = cur.StandingWaveAmplitude01;
        }

        Assert.True(TryGetMonolith(engine, anchoredId, out ObsidianMonolithNode settled));
        Assert.Equal(0.0f, settled.StandingWaveAmplitude01);
        Assert.Equal(0.0f, settled.AcousticPowerWatts);
        Assert.False(settled.IsResonating);
        Assert.Equal(ObsidianMonolithOperationalState.Silent, settled.OperationalState);
    }

    [Fact]
    public void TuningFrequencyShifts_AndMuteOrFloodDamping_AttenuateResonance()
    {
        var world = new VoxelWorld();
        SeedStonePlinth(world, 8, 6, 8);
        SeedStonePlinth(world, 28, 6, 8);
        SeedFloodedChamber(world, 48, 6, 8, fluidDepth: 7);

        var engine = new ObsidianTuningMonolithEngine();
        uint tunedId = engine.RegisterMonolith(
            new Vector3(8.5f, 6.0f, 8.5f),
            heightMeters: 2.00f,
            tineWidthMeters: 0.40f,
            strikeMode: ObsidianMalletStrikeMode.FundamentalStrike);
        uint mutedId = engine.RegisterMonolith(
            new Vector3(28.5f, 6.0f, 8.5f),
            heightMeters: 2.00f,
            tineWidthMeters: 0.40f,
            strikeMode: ObsidianMalletStrikeMode.FundamentalStrike);
        uint floodedId = engine.RegisterMonolith(
            new Vector3(48.5f, 6.0f, 8.5f),
            heightMeters: 2.00f,
            tineWidthMeters: 0.40f,
            strikeMode: ObsidianMalletStrikeMode.FundamentalStrike);

        Assert.False(engine.TuneMonolith(888888u, 25.0f));
        Assert.False(engine.SetDampingMute(888888u, true));
        Assert.False(engine.SetStrikeMode(888888u, ObsidianMalletStrikeMode.HarmonicOvertone));

        Assert.True(TryGetMonolith(engine, tunedId, out ObsidianMonolithNode baseNode));
        float baseHz = baseNode.FundamentalFreqHz;

        // Higher positive trim and shorter height increase frequency
        Assert.True(engine.TuneMonolith(tunedId, temperingTrimHz: 60.0f, heightMeters: 1.70f));
        Assert.True(TryGetMonolith(engine, tunedId, out ObsidianMonolithNode higherNode));
        Assert.True(higherNode.FundamentalFreqHz > baseHz + 60.0f);

        // Negative trim and taller height reduce frequency
        Assert.True(engine.TuneMonolith(tunedId, temperingTrimHz: -45.0f, heightMeters: 4.50f));
        Assert.True(TryGetMonolith(engine, tunedId, out ObsidianMonolithNode lowerNode));
        Assert.True(lowerNode.FundamentalFreqHz < baseHz);

        // Mute damping attenuates strike and Q-factor
        Assert.True(engine.SetDampingMute(mutedId, true));
        Assert.True(TryGetMonolith(engine, mutedId, out ObsidianMonolithNode mutedPre));
        Assert.Equal((byte)1, mutedPre.IsMuted);
        Assert.Equal(ObsidianMalletStrikeMode.DampedMute, mutedPre.StrikeMode);

        // Prime flooded flag via Step before striking
        engine.Step(1UL, world);

        Assert.True(engine.StrikeMonolith(tunedId, 1.0f));
        Assert.True(engine.StrikeMonolith(mutedId, 1.0f));
        Assert.True(engine.StrikeMonolith(floodedId, 1.0f));

        engine.Step(2UL, world);

        Assert.True(TryGetMonolith(engine, tunedId, out ObsidianMonolithNode dryNode));
        Assert.True(TryGetMonolith(engine, mutedId, out ObsidianMonolithNode mutedNode));
        Assert.True(TryGetMonolith(engine, floodedId, out ObsidianMonolithNode floodedNode));

        Assert.True(dryNode.StandingWaveAmplitude01 > mutedNode.StandingWaveAmplitude01 * 2.0f);
        Assert.True(dryNode.QualityFactorQ > mutedNode.QualityFactorQ * 4.0f);
        Assert.True(mutedNode.EffectiveDampingPerSec > dryNode.EffectiveDampingPerSec * 4.0f);

        Assert.Equal((byte)1, floodedNode.IsFloodedDamped);
        Assert.Equal(ObsidianMonolithOperationalState.FloodedDamped, floodedNode.OperationalState);
        Assert.Equal(0.0f, floodedNode.AcousticPowerWatts);
        Assert.Equal(0.0f, floodedNode.SoundPressureLevelDb);
        Assert.True(dryNode.QualityFactorQ > floodedNode.QualityFactorQ * 6.0f);

        // Unmuting restores FundamentalStrike mode
        Assert.True(engine.SetDampingMute(mutedId, false));
        Assert.True(TryGetMonolith(engine, mutedId, out ObsidianMonolithNode unmuted));
        Assert.Equal((byte)0, unmuted.IsMuted);
        Assert.Equal(ObsidianMalletStrikeMode.FundamentalStrike, unmuted.StrikeMode);
    }

    [Fact]
    public void SympatheticRuneSpireChorus_DetectsIntervals_TransfersEnergy_AndRespectsRockOcclusion()
    {
        static (RuneChorusIntervalKind Interval, float Clarity, float PartnerAmp, byte Occluded, bool IgnitedEvent)
            RunPairCase(float targetRatio, bool addGraniteWall)
        {
            var world = new VoxelWorld();
            SeedStonePlinth(world, 10, 6, 10);
            SeedStonePlinth(world, 22, 6, 10);

            if (addGraniteWall)
            {
                for (int y = 5; y <= 11; y++)
                {
                    for (int z = 8; z <= 12; z++)
                    {
                        world.SetVoxel(16, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 291));
                    }
                }
            }

            var engine = new ObsidianTuningMonolithEngine();
            uint idA = engine.RegisterMonolith(
                new Vector3(10.5f, 6.0f, 10.5f),
                heightMeters: 1.80f,
                tineWidthMeters: 0.42f,
                strikeMode: ObsidianMalletStrikeMode.FundamentalStrike,
                signalRangeMeters: 36.0f);
            uint idB = engine.RegisterMonolith(
                new Vector3(22.5f, 6.0f, 10.5f),
                heightMeters: 1.80f,
                tineWidthMeters: 0.42f,
                strikeMode: ObsidianMalletStrikeMode.FundamentalStrike,
                signalRangeMeters: 36.0f);

            TryGetMonolith(engine, idA, out ObsidianMonolithNode nodeA);
            float trimForRatio = nodeA.FundamentalFreqHz * (targetRatio - 1.0f);
            Assert.True(engine.TuneMonolith(idB, trimForRatio));

            // Strike only spire A; spire B starts at zero amplitude and must gain sympathetic energy
            Assert.True(engine.StrikeMonolith(idA, 0.95f));

            bool sawIgnited = false;
            for (ulong t = 1; t <= 40; t++)
            {
                engine.Step(t, world);
                if (ContainsEvent(engine, ObsidianHarmonicEventKind.RuneChorusIgnited))
                {
                    sawIgnited = true;
                }
            }

            Assert.Equal(1, engine.ChorusLinkCount);
            RuneSpireChorusLink link = engine.ChorusLinks[0];
            TryGetMonolith(engine, idB, out ObsidianMonolithNode nodeB);

            return (link.IntervalKind, link.ChorusClarity01, nodeB.StandingWaveAmplitude01, link.IsRockOccluded, sawIgnited);
        }

        var unison = RunPairCase(1.00f, addGraniteWall: false);
        var octave = RunPairCase(2.00f, addGraniteWall: false);
        var fifth = RunPairCase(1.50f, addGraniteWall: false);
        var fourth = RunPairCase(1.3333f, addGraniteWall: false);
        var dissonant = RunPairCase(1.18f, addGraniteWall: false);
        var occludedUnison = RunPairCase(1.00f, addGraniteWall: true);

        Assert.Equal(RuneChorusIntervalKind.Unison, unison.Interval);
        Assert.Equal(RuneChorusIntervalKind.Octave, octave.Interval);
        Assert.Equal(RuneChorusIntervalKind.PerfectFifth, fifth.Interval);
        Assert.Equal(RuneChorusIntervalKind.PerfectFourth, fourth.Interval);
        Assert.Equal(RuneChorusIntervalKind.DissonantBeat, dissonant.Interval);

        Assert.True(unison.Clarity > 0.70f);
        Assert.True(unison.PartnerAmp > 0.05f);
        Assert.True(unison.IgnitedEvent);
        Assert.Equal((byte)0, unison.Occluded);

        Assert.True(unison.Clarity > dissonant.Clarity * 2.0f);
        Assert.Equal((byte)1, occludedUnison.Occluded);
        Assert.True(occludedUnison.Clarity < unison.Clarity);
    }

    [Fact]
    public void CoupledWorld_StalactiteShatter_OreVeinRinging_AndAcousticFlux_InteractCleanly()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var acousticEngine = new VolumetricAcousticWaveEngine(24, 24, 24, 1.0f);
        var engine = new ObsidianTuningMonolithEngine();

        Vector3 pos = new(12.5f, 6.0f, 12.5f);
        SeedStonePlinth(world, 12, 6, 12);

        // Seed ceiling rock + hanging brittle limestone stalactite tips across all sweep radii (2..8) and 8 directions
        for (int r = 2; r <= 8; r++)
        {
            for (int ox = -r; ox <= r; ox += r)
            {
                for (int oz = -r; oz <= r; oz += r)
                {
                    if (ox == 0 && oz == 0) continue;
                    world.SetVoxel(12 + ox, 11, 12 + oz, Voxel.CreateSolid(MaterialId.RockBasalt, 291));
                    world.SetVoxel(12 + ox, 10, 12 + oz, Voxel.CreateSolid(MaterialId.RockLimestone, 291));
                }
            }
        }

        // Seed resonant subsurface ore and crystal gem veins within OreScanRadiusMeters
        world.SetVoxel(15, 6, 12, Voxel.CreateSolid(MaterialId.OreNativeGold, 291));
        world.SetVoxel(12, 5, 16, Voxel.CreateSolid(MaterialId.GemCrystal, 291));

        for (int cy = 0; cy <= 2; cy++)
        {
            for (int cx = 0; cx <= 2; cx++)
            {
                for (int cz = 0; cz <= 2; cz++)
                {
                    unifiedField.EnsureChunkSlot(cx, cy, cz);
                }
            }
        }

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);
        engine.AttachAcousticEngine(acousticEngine, pos);

        uint id = engine.RegisterMonolith(
            pos,
            heightMeters: 1.80f,
            tineWidthMeters: 0.42f,
            strikeMode: ObsidianMalletStrikeMode.HarmonicOvertone);

        bool sawShatterEvent = false;
        bool sawOreRinging = false;

        for (ulong t = 1; t <= 160; t++)
        {
            if ((t % 12UL) == 1UL)
            {
                Assert.True(engine.StrikeMonolith(id, 1.15f, ObsidianMalletStrikeMode.HarmonicOvertone));
            }

            engine.Step(t, world, unifiedField, acousticEngine, fluxBus);
            acousticEngine.StepSimulation(ObsidianTuningMonolithEngine.FixedDeltaTime);

            if (ContainsEvent(engine, ObsidianHarmonicEventKind.StalactiteShattered, id))
            {
                sawShatterEvent = true;
            }
            if (engine.OreVeinCount > 0)
            {
                sawOreRinging = true;
            }
        }

        Assert.True(sawOreRinging);
        Assert.True(sawShatterEvent);
        Assert.True(TryGetMonolith(engine, id, out ObsidianMonolithNode finalNode));
        Assert.True(finalNode.ShatteredStalactiteCount > 0u);
        Assert.True(finalNode.OreRingingIntensity01 > 0.1f);

        // Acoustic wave engine received pressure impulses near the resonator tip (grid center 12, 13, 12)
        acousticEngine.SampleListener(12, 13, 12, 12, 13, 12, out AcousticListenerSample listener);
        Assert.True(listener.PerceivedAmplitudeRms > 0.0f);

        // CausalFluxBus received KineticShockwave from mallet strikes
        float shockFlux = fluxBus.Sample(pos + new Vector3(0.0f, 1.80f * 0.65f, 0.0f), CausalFluxKind.KineticShockwave, 160UL);
        Assert.True(shockFlux > 0.0f);
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishesLockFreePingPongBuffers_WithoutMutation()
    {
        var world = new VoxelWorld();
        SeedStonePlinth(world, 8, 6, 8);
        SeedStonePlinth(world, 16, 6, 8);

        var engine = new ObsidianTuningMonolithEngine();
        uint id1 = engine.RegisterMonolith(new Vector3(8.5f, 6.0f, 8.5f), heightMeters: 1.80f, tineWidthMeters: 0.42f);
        uint id2 = engine.RegisterMonolith(new Vector3(16.5f, 6.0f, 8.5f), heightMeters: 1.80f, tineWidthMeters: 0.42f);
        Assert.True(engine.StrikeMonolith(id1, 0.90f));

        ObsidianTuningMonolithSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.False(initial.Initialized);

        engine.Step(1UL, world);
        ObsidianTuningMonolithSnapshot snap1 = engine.SnapshotBuffer.Current;
        Assert.True(snap1.Initialized);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);
        Assert.Equal(2, snap1.MonolithCount);
        Assert.Equal(id1, snap1.Monoliths[0].MonolithId);
        Assert.Equal(id2, snap1.Monoliths[1].MonolithId);
        Assert.Equal(engine.OreVeinCount, snap1.OreVeinCount);
        Assert.Equal(engine.ChorusLinkCount, snap1.ChorusLinkCount);
        Assert.Equal(engine.EventCount, snap1.EventCount);

        engine.Step(2UL, world);
        ObsidianTuningMonolithSnapshot snap2 = engine.SnapshotBuffer.Current;
        Assert.False(ReferenceEquals(snap1, snap2));
        Assert.Equal(2UL, snap2.Frame.MicroTickIndex);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);

        engine.Step(3UL, world);
        ObsidianTuningMonolithSnapshot snap3 = engine.SnapshotBuffer.Current;
        Assert.True(ReferenceEquals(snap1, snap3));
        Assert.Equal(3UL, snap3.Frame.MicroTickIndex);

        var customSnapshot = new ObsidianTuningMonolithSnapshot();
        engine.CaptureSnapshot(customSnapshot);
        Assert.True(customSnapshot.Initialized);
        Assert.Equal(3UL, customSnapshot.Frame.MicroTickIndex);
        Assert.Equal(2, customSnapshot.MonolithCount);
        Assert.Equal(engine.ChorusLinkCount, customSnapshot.ChorusLinkCount);

        engine.Reset();
        ObsidianTuningMonolithSnapshot resetSnap = engine.SnapshotBuffer.Current;
        Assert.True(resetSnap.Initialized);
        Assert.Equal(0UL, resetSnap.Frame.MicroTickIndex);
        Assert.Equal(0, resetSnap.MonolithCount);
        Assert.Equal(0, resetSnap.ChorusLinkCount);
        Assert.Equal(0, resetSnap.OreVeinCount);
        Assert.Equal(0, resetSnap.EventCount);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var acousticEngine = new VolumetricAcousticWaveEngine(32, 16, 32, 1.0f);
        var engine = new ObsidianTuningMonolithEngine();
        var manualSnapshot = new ObsidianTuningMonolithSnapshot();

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(14.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 14.5f);
        Vector3 p4 = new(24.5f, 6.0f, 24.5f);

        SeedStonePlinth(world, 6, 6, 6, MaterialId.RockBasalt, 310);
        SeedStonePlinth(world, 14, 6, 6, MaterialId.RockGranite, 290);
        SeedStonePlinth(world, 6, 6, 14, MaterialId.RockObsidian, 275);
        SeedStonePlinth(world, 24, 6, 24, MaterialId.RockBasalt, 340);

        // Granite occlusion wall between p2 and p4
        for (int z = 10; z <= 18; z++)
        {
            for (int y = 5; y <= 11; y++)
            {
                world.SetVoxel(19, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 288));
            }
        }

        // Subsurface ore/gem veins and hanging brittle stalactite near p1 and p2
        world.SetVoxel(8, 6, 6, Voxel.CreateSolid(MaterialId.OreHematite, 295));
        world.SetVoxel(16, 5, 6, Voxel.CreateSolid(MaterialId.GemRuby, 295));
        world.SetVoxel(9, 11, 6, Voxel.CreateSolid(MaterialId.RockBasalt, 291));
        world.SetVoxel(9, 10, 6, Voxel.CreateSolid(MaterialId.RockLimestone, 291));

        // Pre-materialize UnifiedPotentialField chunks covering all sampling and flux regions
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

        SeedUnifiedCell(unifiedField, 6, 5, 6, tempK: 420.0f, seismicWaveAmp: 0.35f);
        SeedUnifiedCell(unifiedField, 14, 5, 6, tempK: 305.0f, seismicWaveVel: 0.45f);
        SeedUnifiedCell(unifiedField, 24, 5, 24, tempK: 350.0f, fractureDamage01: 0.55f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachAcousticEngine(acousticEngine, p1);

        uint id1 = engine.RegisterMonolith(p1, 0.0f, 1.85f, 0.40f, 0.44f, 6, 0.0f, ObsidianMalletStrikeMode.FundamentalStrike, 36.0f);
        uint id2 = engine.RegisterMonolith(p2, 0.6f, 2.20f, 0.34f, 0.48f, 8, 25.0f, ObsidianMalletStrikeMode.HarmonicOvertone, 42.0f);
        uint id3 = engine.RegisterMonolith(p3, 1.2f, 1.95f, 0.38f, 0.40f, 5, -15.0f, ObsidianMalletStrikeMode.ChorusSustain, 32.0f);
        uint id4 = engine.RegisterMonolith(p4, 2.4f, 3.10f, 0.26f, 0.52f, 10, 40.0f, ObsidianMalletStrikeMode.DampedMute, 48.0f);

        // Warmup ticks prior to zero-allocation measurement
        for (ulong t = 1; t <= 20; t++)
        {
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, acousticEngine, fluxBus);
            acousticEngine.StepSimulation(ObsidianTuningMonolithEngine.FixedDeltaTime);
            engine.CaptureSnapshot(manualSnapshot);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long before = GC.GetAllocatedBytesForCurrentThread();

        uint rng = 0xA5C39147U;
        for (ulong t = 21; t <= 1020; t++)
        {
            rng = (rng * 1664525U) + 1013904223U;

            if ((t % 11UL) == 0UL)
            {
                uint targetId = (rng & 3U) switch
                {
                    0U => id1,
                    1U => id2,
                    2U => id3,
                    _ => id4
                };

                float extremeIntensity = -2.0f + (((rng >> 4) & 31U) * 0.25f);
                engine.StrikeMonolith(targetId, extremeIntensity);
            }

            if ((t % 17UL) == 0UL)
            {
                uint tuneTarget = ((rng >> 3) & 1U) == 0U ? id2 : id3;
                float extremeTrim = -500.0f + (((rng >> 8) & 63U) * 22.0f);
                float extremeHeight = -1.0f + (((rng >> 14) & 31U) * 0.45f);
                engine.TuneMonolith(tuneTarget, extremeTrim, extremeHeight);
            }

            if ((t % 23UL) == 0UL)
            {
                uint modeTarget = ((rng >> 5) & 1U) == 0U ? id1 : id4;
                var mode = (ObsidianMalletStrikeMode)((rng >> 9) % 5U);
                engine.SetStrikeMode(modeTarget, mode);
            }

            if ((t % 31UL) == 0UL)
            {
                engine.SetDampingMute(id4, ((rng >> 12) & 1U) != 0U);
            }

            if ((t % 37UL) == 0UL)
            {
                float mag = 1.0f + (((rng >> 16) & 15U) * 0.6f);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 12.0f, t, CausalFluxKind.SeismicStrain, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, mag * 0.7f, 10.0f, t, CausalFluxKind.Thermal, 2));
                fluxBus.Emit(CausalFluxQuantum.Create(p4, mag * 0.9f, 14.0f, t, CausalFluxKind.StructuralCaveIn, 3));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, acousticEngine, fluxBus);
            acousticEngine.StepSimulation(ObsidianTuningMonolithEngine.FixedDeltaTime);
            engine.CaptureSnapshot(manualSnapshot);
            ObsidianTuningMonolithSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly ObsidianTuningMonolithSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveMonolithCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.MonolithCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanQualityFactorQ) && frame.MeanQualityFactorQ >= 0.0f);
            Assert.True(float.IsFinite(frame.MeanStandingAmplitude01) && frame.MeanStandingAmplitude01 >= 0.0f);
            Assert.True(float.IsFinite(frame.PeakSoundPressureLevelDb) && frame.PeakSoundPressureLevelDb >= 0.0f && frame.PeakSoundPressureLevelDb <= 136.0f);
            Assert.True(float.IsFinite(frame.TotalAcousticPowerWatts) && frame.TotalAcousticPowerWatts >= 0.0f);

            for (int i = 0; i < published.MonolithCount; i++)
            {
                ref readonly ObsidianMonolithNode node = ref published.Monoliths[i];
                Assert.True(float.IsFinite(node.FundamentalFreqHz) && node.FundamentalFreqHz >= 90.0f && node.FundamentalFreqHz <= 1200.0f);
                Assert.True(float.IsFinite(node.QualityFactorQ) && node.QualityFactorQ >= 2.5f && node.QualityFactorQ <= 120.0f);
                Assert.True(float.IsFinite(node.EffectiveDampingPerSec) && node.EffectiveDampingPerSec > 0.0f);
                Assert.True(float.IsFinite(node.StandingWaveDisplacement01) && node.StandingWaveDisplacement01 >= -1.2f && node.StandingWaveDisplacement01 <= 1.2f);
                Assert.True(float.IsFinite(node.StandingWaveVelocity) && node.StandingWaveVelocity >= -40.0f && node.StandingWaveVelocity <= 40.0f);
                Assert.True(float.IsFinite(node.StandingWaveAmplitude01) && node.StandingWaveAmplitude01 >= 0.0f && node.StandingWaveAmplitude01 <= 1.15f);
                Assert.True(float.IsFinite(node.StandingWavePhaseRad) && node.StandingWavePhaseRad >= 0.0f && node.StandingWavePhaseRad <= MathF.Tau);
                Assert.True(float.IsFinite(node.AmbientTempK) && node.AmbientTempK >= ObsidianTuningMonolithEngine.MinCavernTempK && node.AmbientTempK <= ObsidianTuningMonolithEngine.MaxCavernTempK);
                Assert.True(float.IsFinite(node.AcousticPowerWatts) && node.AcousticPowerWatts >= 0.0f);
                Assert.True(float.IsFinite(node.SoundPressureLevelDb) && node.SoundPressureLevelDb >= 0.0f && node.SoundPressureLevelDb <= 136.0f);
                Assert.True(float.IsFinite(node.ChorusClarity01) && node.ChorusClarity01 >= 0.0f && node.ChorusClarity01 <= 1.0f);
                Assert.True(float.IsFinite(node.OreRingingIntensity01) && node.OreRingingIntensity01 >= 0.0f && node.OreRingingIntensity01 <= 1.0f);
            }

            for (int c = 0; c < published.ChorusLinkCount; c++)
            {
                ref readonly RuneSpireChorusLink link = ref published.ChorusLinks[c];
                Assert.True(float.IsFinite(link.ChorusClarity01) && link.ChorusClarity01 >= 0.0f && link.ChorusClarity01 <= 1.0f);
                Assert.True(float.IsFinite(link.PhaseErrorRad) && link.PhaseErrorRad >= 0.0f);
                Assert.True(float.IsFinite(link.SpanMeters) && link.SpanMeters >= 0.0f);
                Assert.True(float.IsFinite(link.CoupledGainWatts) && link.CoupledGainWatts >= 0.0f);
                Assert.True(float.IsFinite(link.FreqRatio) && link.FreqRatio >= 1.0f);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(before, after);
        Assert.True(TryGetMonolith(engine, id1, out _));
        Assert.True(TryGetMonolith(engine, id4, out _));
    }
}
