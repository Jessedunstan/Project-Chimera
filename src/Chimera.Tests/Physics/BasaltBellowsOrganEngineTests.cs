using System;
using System.Numerics;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class BasaltBellowsOrganEngineTests
{
    private static void SeedMagmaVentPlinth(VoxelWorld world, int bx, int by, int bz)
    {
        world.SetVoxel(bx, by - 1, bz, Voxel.CreateSolid(MaterialId.RockBasalt, 420));
        for (int ox = -2; ox <= 2; ox += 2)
        {
            for (int oz = -2; oz <= 2; oz += 2)
            {
                if (ox == 0 && oz == 0) continue;
                world.SetVoxel(bx + ox, by - 2, bz + oz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1280));
                world.SetVoxel(bx + ox, by - 1, bz + oz, Voxel.CreateFluid(MaterialId.LiquidMagma, 1260));
            }
        }
    }

    private static void SeedUnifiedThermalCell(
        UnifiedPotentialField field,
        int wx,
        int wy,
        int wz,
        float tempK,
        float enthalpyJ,
        float waterMassKg = 0.0f)
    {
        field.SetCell(wx, wy, wz, new UnifiedCellState
        {
            TemperatureKelvin = tempK,
            ThermalEnthalpyJ = enthalpyJ,
            WaterMassKg = waterMassKg,
            Flags = (ushort)UnifiedCellFlags.Active
        });
    }

    [Fact]
    public void AnalyticalAcoustics_AndRegistrationGuards_AreDeterministicAndClamped()
    {
        // 1. Chorus phase wraps across the 12s cycle and handles negative offsets
        ulong quarterTicks = (ulong)(BasaltBellowsOrganEngine.ChorusCycleSeconds * 0.25f * 60.0f);
        float p0 = BasaltBellowsOrganEngine.ComputeChorusPhase(0UL, 0.0f);
        float p1 = BasaltBellowsOrganEngine.ComputeChorusPhase(quarterTicks, 0.0f);
        float p2 = BasaltBellowsOrganEngine.ComputeChorusPhase(quarterTicks * 2UL, 0.0f);
        float pFull = BasaltBellowsOrganEngine.ComputeChorusPhase(quarterTicks * 4UL, 0.0f);

        Assert.InRange(p0, 0.0f, MathF.Tau);
        Assert.True(p1 > p0 && p2 > p1);
        Assert.True(pFull < 0.01f || MathF.Abs(pFull - MathF.Tau) < 0.01f);

        float wrappedNeg = BasaltBellowsOrganEngine.ComputeChorusPhase(0UL, -0.5f);
        Assert.InRange(wrappedNeg, MathF.Tau - 0.51f, MathF.Tau - 0.49f);

        // 2. Ideal gas density decreases & speed of sound increases with magma draft temperature
        float rhoAmbient = BasaltBellowsOrganEngine.ComputeAirDensityKgM3(BasaltBellowsOrganEngine.AmbientCavernTempK);
        float rhoMagma = BasaltBellowsOrganEngine.ComputeAirDensityKgM3(BasaltBellowsOrganEngine.MagmaDraftReferenceTempK);
        Assert.True(rhoAmbient > rhoMagma);
        Assert.Equal(rhoAmbient, BasaltBellowsOrganEngine.ComputeAirDensityKgM3(float.NaN));

        float sosAmbient = BasaltBellowsOrganEngine.ComputeSpeedOfSoundMps(BasaltBellowsOrganEngine.AmbientCavernTempK);
        float sosMagma = BasaltBellowsOrganEngine.ComputeSpeedOfSoundMps(BasaltBellowsOrganEngine.MagmaDraftReferenceTempK);
        Assert.True(sosMagma > sosAmbient);
        Assert.Equal(sosAmbient, BasaltBellowsOrganEngine.ComputeSpeedOfSoundMps(float.PositiveInfinity));

        // 3. Volcanic stack updraft velocity is zero at ambient temperature and positive when heated
        Assert.Equal(0.0f, BasaltBellowsOrganEngine.ComputeStackUpdraftVelocityMps(BasaltBellowsOrganEngine.AmbientCavernTempK));
        Assert.Equal(0.0f, BasaltBellowsOrganEngine.ComputeStackUpdraftVelocityMps(float.NaN));
        float updraftCold = BasaltBellowsOrganEngine.ComputeStackUpdraftVelocityMps(450.0f);
        float updraftHot = BasaltBellowsOrganEngine.ComputeStackUpdraftVelocityMps(1100.0f);
        Assert.True(updraftHot > updraftCold && updraftCold > 0.0f);

        // 4. Stop rank orifice area, harmonic richness, and thermal pitch drift
        float bleedArea = BasaltBellowsOrganEngine.ComputeStopOrificeAreaM2(BasaltOrganStopRank.None);
        float subBassArea = BasaltBellowsOrganEngine.ComputeStopOrificeAreaM2(BasaltOrganStopRank.SubBassBourdon16);
        float allStopsArea = BasaltBellowsOrganEngine.ComputeStopOrificeAreaM2(BasaltOrganStopRank.AllStops);
        Assert.True(allStopsArea > subBassArea && subBassArea > bleedArea);

        Assert.Equal(0.0f, BasaltBellowsOrganEngine.ComputeStopHarmonicRichness(BasaltOrganStopRank.None));
        Assert.Equal(1.0f, BasaltBellowsOrganEngine.ComputeStopHarmonicRichness(BasaltOrganStopRank.AllStops));
        Assert.InRange(BasaltBellowsOrganEngine.ComputeStopHarmonicRichness(BasaltBellowsOrganEngine.DefaultStops), 0.59f, 0.61f);

        float basePitch = BasaltBellowsOrganEngine.ComputePipeEffectiveFrequencyHz(
            110.0f, BasaltBellowsOrganEngine.AmbientCavernTempK, BasaltOrganStopRank.PrincipalDiapason8);
        float subBassPitch = BasaltBellowsOrganEngine.ComputePipeEffectiveFrequencyHz(
            110.0f, BasaltBellowsOrganEngine.AmbientCavernTempK, BasaltOrganStopRank.SubBassBourdon16);
        float fifteenthPitch = BasaltBellowsOrganEngine.ComputePipeEffectiveFrequencyHz(
            110.0f, BasaltBellowsOrganEngine.AmbientCavernTempK, BasaltOrganStopRank.EmberFifteenth2);
        float hotPitch = BasaltBellowsOrganEngine.ComputePipeEffectiveFrequencyHz(
            110.0f, BasaltBellowsOrganEngine.MagmaDraftReferenceTempK, BasaltOrganStopRank.PrincipalDiapason8);
        Assert.InRange(subBassPitch, basePitch * 0.49f, basePitch * 0.51f);
        Assert.InRange(fifteenthPitch, basePitch * 3.99f, basePitch * 4.01f);
        Assert.True(hotPitch > basePitch);

        // 5. Registration clamping, NaN rejection, MaxOrgans cap, and Reset()
        var engine = new BasaltBellowsOrganEngine();
        Assert.Equal(0u, engine.RegisterOrgan(new Vector3(float.NaN, 6.0f, 6.0f)));
        Assert.Equal(0u, engine.RegisterOrgan(new Vector3(6.0f, float.PositiveInfinity, 6.0f)));

        uint o1 = engine.RegisterOrgan(
            new Vector3(8.5f, 6.0f, 8.5f),
            facingYawRad: float.NaN,
            fundamentalFreqHz: 999.0f,
            enabledStops: BasaltOrganStopRank.AllStops,
            chordMode: BasaltOrganChordMode.CavernSignalFanfare,
            initialPressurePa: 99999.0f,
            signalRangeMeters: 2.0f);
        Assert.NotEqual(0u, o1);
        Assert.True(engine.TryGetOrgan(o1, out BasaltBellowsOrganNode node1));
        Assert.Equal(0.0f, node1.FacingYawRad);
        Assert.Equal(BasaltBellowsOrganEngine.MaxFundamentalHz, node1.FundamentalFreqHz);
        Assert.Equal(BasaltBellowsOrganEngine.MaxWindchestPressurePa, node1.WindchestPressurePa);
        Assert.Equal(BasaltBellowsOrganEngine.MinSignalRangeMeters, node1.CavernSignalRangeMeters);
        Assert.Equal(1.0f, node1.HarmonicRichness01);

        Assert.False(engine.TryGetOrgan(999u, out _));

        for (int i = 1; i < BasaltBellowsOrganEngine.MaxOrgans; i++)
        {
            uint extraId = engine.RegisterOrgan(new Vector3(12.0f + i * 2.0f, 6.0f, 8.5f));
            Assert.NotEqual(0u, extraId);
        }
        Assert.Equal(BasaltBellowsOrganEngine.MaxOrgans, engine.OrganCount);
        Assert.Equal(0u, engine.RegisterOrgan(new Vector3(60.0f, 6.0f, 60.0f)));

        engine.Reset();
        Assert.Equal(0, engine.OrganCount);
        Assert.Equal(0, engine.ChorusLinkCount);
        Assert.True(engine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, engine.SnapshotBuffer.Current.OrganCount);
    }

    [Fact]
    public void VolcanicUpdraft_ManualBellowsDrive_PitchTuning_AndChords_ControlWindchestAndSound()
    {
        // 1. Volcanic updraft windchest pressurization vs ambient cold cavern (with zero manual pumping)
        var magmaWorld = new VoxelWorld();
        SeedMagmaVentPlinth(magmaWorld, 8, 6, 8);
        var coldWorld = new VoxelWorld();
        coldWorld.SetVoxel(8, 5, 8, Voxel.CreateSolid(MaterialId.RockBasalt, 288));

        var magmaEngine = new BasaltBellowsOrganEngine();
        var coldEngine = new BasaltBellowsOrganEngine();

        uint idMagma = magmaEngine.RegisterOrgan(
            new Vector3(8.5f, 6.0f, 8.5f),
            enabledStops: BasaltOrganStopRank.PrincipalDiapason8,
            chordMode: BasaltOrganChordMode.CavernSignalFanfare,
            initialPressurePa: 0.0f);
        uint idCold = coldEngine.RegisterOrgan(
            new Vector3(8.5f, 6.0f, 8.5f),
            enabledStops: BasaltOrganStopRank.PrincipalDiapason8,
            chordMode: BasaltOrganChordMode.CavernSignalFanfare,
            initialPressurePa: 0.0f);

        Assert.True(magmaEngine.SetManualBellowsDrive(idMagma, 0.0f));
        Assert.True(coldEngine.SetManualBellowsDrive(idCold, 0.0f));

        // Clear initial chord pulse so draft alone differentiates pressure
        Assert.True(magmaEngine.TriggerChord(idMagma, BasaltOrganChordMode.Dormant));
        Assert.True(coldEngine.TriggerChord(idCold, BasaltOrganChordMode.Dormant));
        Assert.True(magmaEngine.TriggerChord(idMagma, BasaltOrganChordMode.CavernSignalFanfare, 0.25f, 1.0f));
        Assert.True(coldEngine.TriggerChord(idCold, BasaltOrganChordMode.CavernSignalFanfare, 0.25f, 1.0f));

        for (ulong t = 1; t <= 120; t++)
        {
            magmaEngine.Step(t, magmaWorld);
            coldEngine.Step(t, coldWorld);
        }

        Assert.True(magmaEngine.TryGetOrgan(idMagma, out BasaltBellowsOrganNode magmaNode));
        Assert.True(coldEngine.TryGetOrgan(idCold, out BasaltBellowsOrganNode coldNode));

        Assert.Equal((byte)1, magmaNode.HasMagmaVentNearby);
        Assert.Equal((byte)0, coldNode.HasMagmaVentNearby);
        Assert.Equal((byte)1, magmaNode.IsWindchestSealed);
        Assert.True(magmaNode.MagmaDraftTempK > coldNode.MagmaDraftTempK + 300.0f);
        Assert.True(magmaNode.MagmaUpdraftVelocityMps > coldNode.MagmaUpdraftVelocityMps + 3.0f);
        Assert.True(magmaNode.ThermalDraftCoupling01 > coldNode.ThermalDraftCoupling01);
        Assert.True(magmaNode.WindchestPressurePa > coldNode.WindchestPressurePa);

        // 2. Manual bellows drive boosts windchest pressure & bellows compression without magma
        var pumpEngine = new BasaltBellowsOrganEngine();
        uint idLowPump = pumpEngine.RegisterOrgan(new Vector3(8.5f, 6.0f, 8.5f), initialPressurePa: 50.0f);
        uint idHighPump = pumpEngine.RegisterOrgan(new Vector3(28.5f, 6.0f, 8.5f), initialPressurePa: 50.0f);
        Assert.True(pumpEngine.SetManualBellowsDrive(idLowPump, 0.0f));
        Assert.True(pumpEngine.SetManualBellowsDrive(idHighPump, 1.0f));
        Assert.False(pumpEngine.SetManualBellowsDrive(idHighPump, float.NaN));
        Assert.False(pumpEngine.SetManualBellowsDrive(999u, 0.5f));

        for (ulong t = 1; t <= 60; t++)
        {
            pumpEngine.UpdateSimulation(t, BasaltBellowsOrganEngine.FixedDeltaTime, coldWorld);
        }

        Assert.True(pumpEngine.TryGetOrgan(idLowPump, out BasaltBellowsOrganNode lowPumpNode));
        Assert.True(pumpEngine.TryGetOrgan(idHighPump, out BasaltBellowsOrganNode highPumpNode));
        Assert.True(highPumpNode.WindchestPressurePa > lowPumpNode.WindchestPressurePa + 400.0f);
        Assert.True(highPumpNode.IsSounding);
        Assert.True(highPumpNode.AcousticPowerWatts > lowPumpNode.AcousticPowerWatts);

        // 3. SetPipeStops, TuneOrganPitch, and TriggerChord across all four active chord modes + Dormant
        Assert.False(pumpEngine.SetPipeStops(999u, BasaltOrganStopRank.AllStops));
        Assert.False(pumpEngine.TuneOrganPitch(idHighPump, float.NaN));
        Assert.False(pumpEngine.TuneOrganPitch(999u, 110.0f));
        Assert.True(pumpEngine.TuneOrganPitch(idHighPump, 15.0f));
        Assert.True(pumpEngine.TryGetOrgan(idHighPump, out highPumpNode));
        Assert.Equal(BasaltBellowsOrganEngine.MinFundamentalHz, highPumpNode.FundamentalFreqHz);

        Assert.True(pumpEngine.TuneOrganPitch(idHighPump, 146.83f));
        Assert.True(pumpEngine.TryGetOrgan(idHighPump, out highPumpNode));
        Assert.InRange(highPumpNode.FundamentalFreqHz, 146.82f, 146.84f);

        Assert.False(pumpEngine.TriggerChord(idHighPump, BasaltOrganChordMode.ForgeDraftChorus, float.NaN, 4.0f));
        Assert.False(pumpEngine.TriggerChord(idHighPump, BasaltOrganChordMode.ForgeDraftChorus, 0.8f, float.PositiveInfinity));
        Assert.False(pumpEngine.TriggerChord(999u, BasaltOrganChordMode.ForgeDraftChorus));

        // ForgeDraftChorus -> boosts forge draft
        Assert.True(pumpEngine.SetPipeStops(idHighPump, BasaltOrganStopRank.PrincipalDiapason8 | BasaltOrganStopRank.ForgeOctave4));
        Assert.True(pumpEngine.TriggerChord(idHighPump, BasaltOrganChordMode.ForgeDraftChorus, 0.9f, 5.0f));
        pumpEngine.Step(61UL, coldWorld);
        Assert.True(pumpEngine.TryGetOrgan(idHighPump, out highPumpNode));
        Assert.True(highPumpNode.ForgeDraftBoost01 > 0.10f);
        Assert.Equal(BasaltOrganOperationalState.SoundingChorus, highPumpNode.OperationalState);

        // BeastWardingBass -> projects beast deterrence impulse & BeastWarding state
        Assert.True(pumpEngine.SetPipeStops(idHighPump, BasaltOrganStopRank.None));
        Assert.True(pumpEngine.TriggerChord(idHighPump, BasaltOrganChordMode.BeastWardingBass, 1.0f, 6.0f));
        pumpEngine.Step(62UL, coldWorld);
        Assert.True(pumpEngine.TryGetOrgan(idHighPump, out highPumpNode));
        Assert.NotEqual(BasaltOrganStopRank.None, highPumpNode.EnabledStops);
        Assert.True(highPumpNode.BeastWardImpulseNs > 0.10f);
        Assert.True(highPumpNode.IsBeastWarding);
        Assert.Equal(BasaltOrganOperationalState.BeastWarding, highPumpNode.OperationalState);

        // CavernSignalFanfare -> opens higher ranks if closed and sounds chorus
        Assert.True(pumpEngine.SetPipeStops(idHighPump, BasaltOrganStopRank.None));
        Assert.True(pumpEngine.TriggerChord(idHighPump, BasaltOrganChordMode.CavernSignalFanfare, 0.85f, 4.0f));
        pumpEngine.Step(63UL, coldWorld);
        Assert.True(pumpEngine.TryGetOrgan(idHighPump, out highPumpNode));
        Assert.True((highPumpNode.EnabledStops & BasaltOrganStopRank.QuicksilverTwelfth) != 0);
        Assert.Equal(BasaltOrganOperationalState.SoundingChorus, highPumpNode.OperationalState);

        // MagmaSurgeHymn -> opens AllStops and drives both forge boost and beast ward impulse
        Assert.True(pumpEngine.SetPipeStops(idHighPump, BasaltOrganStopRank.None));
        Assert.True(pumpEngine.TriggerChord(idHighPump, BasaltOrganChordMode.MagmaSurgeHymn, 1.0f, 6.0f));
        pumpEngine.Step(64UL, coldWorld);
        Assert.True(pumpEngine.TryGetOrgan(idHighPump, out highPumpNode));
        Assert.Equal(BasaltOrganStopRank.AllStops, highPumpNode.EnabledStops);
        Assert.True(highPumpNode.ForgeDraftBoost01 > 0.10f);
        Assert.True(highPumpNode.BeastWardImpulseNs > 0.05f);

        // Dormant silences chord pulse and stops acoustic radiation
        Assert.True(pumpEngine.TriggerChord(idHighPump, BasaltOrganChordMode.Dormant));
        pumpEngine.Step(65UL, coldWorld);
        Assert.True(pumpEngine.TryGetOrgan(idHighPump, out highPumpNode));
        Assert.Equal(0.0f, highPumpNode.ChordPulseTimerSec);
        Assert.Equal(0.0f, highPumpNode.AcousticPowerWatts);
    }

    [Fact]
    public void CoupledWorld_PotentialField_AcousticEngine_FluxBus_AndChorusOcclusion_InteractBidirectionally()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var acousticEngine = new VolumetricAcousticWaveEngine(16, 16, 16, 1.0f);
        var engine = new BasaltBellowsOrganEngine();

        Vector3 posA = new(8.5f, 6.0f, 8.5f);
        Vector3 posB = new(18.5f, 6.0f, 8.5f);

        SeedMagmaVentPlinth(world, 8, 6, 8);
        SeedMagmaVentPlinth(world, 18, 6, 8);
        SeedUnifiedThermalCell(unifiedField, 10, 5, 8, tempK: 720.0f, enthalpyJ: 900_000.0f);

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);
        engine.AttachAcousticEngine(acousticEngine, posA);
        engine.SetAcousticGridAnchor(posA);

        uint idA = engine.RegisterOrgan(
            posA,
            fundamentalFreqHz: 110.0f,
            enabledStops: BasaltOrganStopRank.AllStops,
            chordMode: BasaltOrganChordMode.MagmaSurgeHymn,
            initialPressurePa: 1200.0f,
            signalRangeMeters: 28.0f);
        uint idB = engine.RegisterOrgan(
            posB,
            fundamentalFreqHz: 165.0f, // perfect fifth above 110 Hz
            enabledStops: BasaltOrganStopRank.PrincipalDiapason8 | BasaltOrganStopRank.ForgeOctave4,
            chordMode: BasaltOrganChordMode.CavernSignalFanfare,
            initialPressurePa: 1100.0f,
            signalRangeMeters: 28.0f);

        Assert.True(engine.SetManualBellowsDrive(idA, 0.9f));
        Assert.True(engine.SetManualBellowsDrive(idB, 0.9f));
        Assert.True(engine.TriggerChord(idA, BasaltOrganChordMode.MagmaSurgeHymn, 1.0f, 10.0f));
        Assert.True(engine.TriggerChord(idB, BasaltOrganChordMode.CavernSignalFanfare, 0.9f, 10.0f));

        for (ulong t = 1; t <= 24; t++)
        {
            if ((t % 8UL) == 1UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(posA, 4.0f, 12.0f, t, CausalFluxKind.Thermal, 1));
            }

            engine.Step(t, world, unifiedField, acousticEngine, fluxBus);
            acousticEngine.StepSimulation(BasaltBellowsOrganEngine.FixedDeltaTime);
            unifiedField.StepTick(t, world, fluxBus);
        }

        // Verify VolumetricAcousticWaveEngine received impulse injection at anchor center (8, 8, 8)
        acousticEngine.SampleListener(8, 8, 8, 8, 8, 8, out AcousticListenerSample listenerSample);
        Assert.True(listenerSample.PerceivedAmplitudeRms > 0.0f);
        Assert.True(listenerSample.PerceivedDecibelsSpl > 20.0f);

        // Verify UnifiedPotentialField received thermal flux & stress impulse from organ A
        Assert.True(unifiedField.TryGetCell(8, 6, 8, out UnifiedCellState cellAtOrgan));
        Assert.True(cellAtOrgan.TemperatureKelvin > UnifiedCellState.DefaultTemperatureKelvin ||
                    cellAtOrgan.AccumulatedThermalFluxJ > 0.0f);

        // Verify CausalFluxBus received both KineticShockwave and Thermal quanta
        float shockFlux = fluxBus.Sample(posA + new Vector3(0.0f, 2.2f, 0.0f), CausalFluxKind.KineticShockwave, 24UL);
        float thermalFlux = fluxBus.Sample(posA + new Vector3(0.0f, 1.1f, 0.0f), CausalFluxKind.Thermal, 24UL);
        Assert.True(shockFlux > 0.0f);
        Assert.True(thermalFlux > 0.0f);

        // Verify clear-line-of-sight inter-organ Cavern Signal Chorus link
        Assert.True(engine.TryGetOrgan(idA, out BasaltBellowsOrganNode nodeA));
        Assert.True(nodeA.CoupledVoxelsCount > 0);
        Assert.Equal(1, nodeA.CoupledChorusLinks);
        Assert.Equal(1, engine.ChorusLinkCount);

        BasaltSignalChorusLink clearLink = engine.ChorusLinks[0];
        Assert.Equal(idA, clearLink.SourceOrganId);
        Assert.Equal(idB, clearLink.TargetOrganId);
        Assert.Equal((byte)0, clearLink.IsRockOccluded);
        Assert.False(clearLink.HasRockOcclusion);
        Assert.InRange(clearLink.SpanMeters, 9.9f, 10.1f);
        Assert.True(clearLink.ResonanceClarity01 > 0.5f);

        // Place solid granite wall between posA and posB at chord height (y = 9) -> triggers VoxelRaycast occlusion
        for (int y = 7; y <= 11; y++)
        {
            for (int z = 7; z <= 10; z++)
            {
                world.SetVoxel(13, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 286));
            }
        }

        engine.Step(25UL, world, unifiedField, acousticEngine, fluxBus);
        Assert.Equal(1, engine.ChorusLinkCount);
        BasaltSignalChorusLink occludedLink = engine.ChorusLinks[0];
        Assert.Equal((byte)1, occludedLink.IsRockOccluded);
        Assert.True(occludedLink.HasRockOcclusion);
        Assert.True(occludedLink.ResonanceClarity01 < clearLink.ResonanceClarity01 * 0.65f);
        Assert.True(occludedLink.ChorusAmplitudeDb < clearLink.ChorusAmplitudeDb * 0.65f);
    }

    [Fact]
    public void OverpressureVenting_AndFloodedChokedStates_TransitionAndRecoverCleanly()
    {
        var world = new VoxelWorld();
        SeedMagmaVentPlinth(world, 10, 6, 10);
        var unifiedField = new UnifiedPotentialField();
        var engine = new BasaltBellowsOrganEngine();

        // 1. Overpressure venting when windchest exceeds ReliefValvePressurePa
        uint id = engine.RegisterOrgan(
            new Vector3(10.5f, 6.0f, 10.5f),
            enabledStops: BasaltOrganStopRank.SubBassBourdon16,
            chordMode: BasaltOrganChordMode.MagmaSurgeHymn,
            initialPressurePa: 3250.0f);
        Assert.True(engine.SetManualBellowsDrive(id, 1.0f));

        engine.Step(1UL, world, unifiedField);
        Assert.True(engine.TryGetOrgan(id, out BasaltBellowsOrganNode ventingNode));
        Assert.Equal(BasaltOrganOperationalState.OverpressureVenting, ventingNode.OperationalState);
        Assert.True(ventingNode.WindchestPressurePa >= BasaltBellowsOrganEngine.ReliefValvePressurePa * 0.96f);
        Assert.True(ventingNode.WindchestPressurePa < 3250.0f);
        Assert.True(ventingNode.WindchestPressurePa <= BasaltBellowsOrganEngine.MaxWindchestPressurePa);

        // 2. Flooded/choked transition when intake voxel is submerged in deep water
        world.SetVoxel(10, 5, 10, Voxel.CreateFluid(MaterialId.LiquidWater, 288, fluidDepth: 7));
        for (ulong t = 2; t <= 20; t++)
        {
            engine.Step(t, world, unifiedField);
        }

        Assert.True(engine.TryGetOrgan(id, out BasaltBellowsOrganNode floodedNode));
        Assert.Equal((byte)1, floodedNode.IsFloodedOrChoked);
        Assert.Equal(BasaltOrganOperationalState.ChokedOrFlooded, floodedNode.OperationalState);
        Assert.False(floodedNode.IsSounding);
        Assert.Equal(0.0f, floodedNode.MagmaUpdraftVelocityMps);
        Assert.Equal(0.0f, floodedNode.AcousticPowerWatts);
        Assert.True(floodedNode.WindchestPressurePa < 200.0f);

        // 3. Clearing voxel water and draining flood allows recovery back to sounding state
        world.SetVoxel(10, 5, 10, Voxel.CreateSolid(MaterialId.RockBasalt, 420));
        Assert.True(engine.TriggerChord(id, BasaltOrganChordMode.CavernSignalFanfare, 1.0f, 8.0f));
        for (ulong t = 21; t <= 50; t++)
        {
            engine.Step(t, world, unifiedField);
        }

        Assert.True(engine.TryGetOrgan(id, out BasaltBellowsOrganNode recoveredNode));
        Assert.Equal((byte)0, recoveredNode.IsFloodedOrChoked);
        Assert.True(recoveredNode.IsSounding);
        Assert.NotEqual(BasaltOrganOperationalState.ChokedOrFlooded, recoveredNode.OperationalState);

        // 4. UnifiedPotentialField high WaterMassKg (> 450 kg) also chokes the intake
        SeedUnifiedThermalCell(unifiedField, 12, 5, 10, tempK: 290.0f, enthalpyJ: 0.0f, waterMassKg: 600.0f);
        engine.Step(51UL, world, unifiedField);
        Assert.True(engine.TryGetOrgan(id, out BasaltBellowsOrganNode fieldFloodedNode));
        Assert.Equal((byte)1, fieldFloodedNode.IsFloodedOrChoked);
        Assert.Equal(BasaltOrganOperationalState.ChokedOrFlooded, fieldFloodedNode.OperationalState);
        Assert.False(fieldFloodedNode.IsSounding);
    }

    [Fact]
    public void DoubleBufferedSnapshot_PublishesLockFreePingPongBuffers_WithoutMutation()
    {
        var world = new VoxelWorld();
        SeedMagmaVentPlinth(world, 8, 6, 8);
        SeedMagmaVentPlinth(world, 16, 6, 8);

        var engine = new BasaltBellowsOrganEngine();
        uint id1 = engine.RegisterOrgan(new Vector3(8.5f, 6.0f, 8.5f), initialPressurePa: 1100.0f);
        uint id2 = engine.RegisterOrgan(new Vector3(16.5f, 6.0f, 8.5f), initialPressurePa: 1050.0f);

        BasaltBellowsOrganSnapshot initial = engine.SnapshotBuffer.Current;
        Assert.NotNull(initial);
        Assert.False(initial.Initialized);

        engine.Step(1UL, world);
        BasaltBellowsOrganSnapshot snap1 = engine.SnapshotBuffer.Current;
        Assert.True(snap1.Initialized);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);
        Assert.Equal(2, snap1.OrganCount);
        Assert.Equal(id1, snap1.Organs[0].OrganId);
        Assert.Equal(id2, snap1.Organs[1].OrganId);
        Assert.Equal(engine.ChorusLinkCount, snap1.ChorusLinkCount);

        engine.Step(2UL, world);
        BasaltBellowsOrganSnapshot snap2 = engine.SnapshotBuffer.Current;
        Assert.False(ReferenceEquals(snap1, snap2));
        Assert.Equal(2UL, snap2.Frame.MicroTickIndex);
        Assert.Equal(1UL, snap1.Frame.MicroTickIndex);

        engine.Step(3UL, world);
        BasaltBellowsOrganSnapshot snap3 = engine.SnapshotBuffer.Current;
        Assert.True(ReferenceEquals(snap1, snap3));
        Assert.Equal(3UL, snap3.Frame.MicroTickIndex);

        var customSnapshot = new BasaltBellowsOrganSnapshot();
        engine.CaptureSnapshot(customSnapshot);
        Assert.True(customSnapshot.Initialized);
        Assert.Equal(3UL, customSnapshot.Frame.MicroTickIndex);
        Assert.Equal(2, customSnapshot.OrganCount);
        Assert.Equal(engine.ChorusLinkCount, customSnapshot.ChorusLinkCount);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledSystemsAndSnapshot_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var acousticEngine = new VolumetricAcousticWaveEngine(32, 16, 32, 1.0f);
        var engine = new BasaltBellowsOrganEngine();
        var manualSnapshot = new BasaltBellowsOrganSnapshot();

        Vector3 p1 = new(6.5f, 6.0f, 6.5f);
        Vector3 p2 = new(14.5f, 6.0f, 6.5f);
        Vector3 p3 = new(6.5f, 6.0f, 14.5f);
        Vector3 p4 = new(24.5f, 6.0f, 24.5f);

        SeedMagmaVentPlinth(world, 6, 6, 6);
        SeedMagmaVentPlinth(world, 14, 6, 6);
        world.SetVoxel(6, 5, 14, Voxel.CreateSolid(MaterialId.RockBasalt, 310));
        SeedMagmaVentPlinth(world, 24, 6, 24);

        // Granite occlusion wall between p2 and p4
        for (int z = 10; z <= 18; z++)
        {
            for (int y = 5; y <= 10; y++)
            {
                world.SetVoxel(19, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 286));
            }
        }

        // Pre-materialize UnifiedPotentialField chunks covering all sampling, accumulation, and flux emission regions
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

        SeedUnifiedThermalCell(unifiedField, 6, 5, 6, 950.0f, 600_000.0f);
        SeedUnifiedThermalCell(unifiedField, 14, 5, 6, 780.0f, 320_000.0f);
        SeedUnifiedThermalCell(unifiedField, 24, 5, 24, 1100.0f, 800_000.0f);

        engine.AttachFluxBus(fluxBus);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachAcousticEngine(acousticEngine, p1);

        uint id1 = engine.RegisterOrgan(p1, 0.0f, 110.0f, BasaltOrganStopRank.AllStops, BasaltOrganChordMode.ForgeDraftChorus, 1200.0f, 24.0f);
        uint id2 = engine.RegisterOrgan(p2, 0.5f, 165.0f, BasaltBellowsOrganEngine.DefaultStops, BasaltOrganChordMode.BeastWardingBass, 1000.0f, 26.0f);
        uint id3 = engine.RegisterOrgan(p3, 1.1f, 82.41f, BasaltOrganStopRank.SubBassBourdon16 | BasaltOrganStopRank.PrincipalDiapason8, BasaltOrganChordMode.CavernSignalFanfare, 900.0f, 22.0f);
        uint id4 = engine.RegisterOrgan(p4, 2.2f, 220.0f, BasaltOrganStopRank.AllStops, BasaltOrganChordMode.MagmaSurgeHymn, 2800.0f, 36.0f);

        // Warmup ticks prior to zero-allocation measurement
        for (ulong t = 1; t <= 20; t++)
        {
            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, acousticEngine, fluxBus);
            acousticEngine.StepSimulation(BasaltBellowsOrganEngine.FixedDeltaTime);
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

            if ((t % 17UL) == 0UL)
            {
                uint targetId = (rng & 3U) switch
                {
                    0U => id1,
                    1U => id2,
                    2U => id3,
                    _ => id4
                };

                BasaltOrganStopRank stops = (BasaltOrganStopRank)((rng >> 4) & (uint)BasaltOrganStopRank.AllStops);
                engine.SetPipeStops(targetId, stops);

                float pitch = 20.0f + ((rng >> 9) & 0xFFU) * 1.2f;
                engine.TuneOrganPitch(targetId, pitch);

                float drive = -0.25f + (((rng >> 17) & 31U) * 0.05f);
                engine.SetManualBellowsDrive(targetId, drive);
            }

            if ((t % 29UL) == 0UL)
            {
                uint chordTarget = ((rng >> 2) & 1U) == 0U ? id1 : id2;
                BasaltOrganChordMode mode = (BasaltOrganChordMode)((rng >> 6) % 5U);
                float intensity = ((rng >> 12) & 15U) * 0.1f;
                float duration = 0.25f + (((rng >> 16) & 15U) * 2.5f);
                engine.TriggerChord(chordTarget, mode, intensity, duration);
            }

            if ((t % 37UL) == 0UL)
            {
                float mag = 2.0f + ((rng >> 8) & 15U);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, mag, 12.0f, t, CausalFluxKind.Thermal, 1));
                fluxBus.Emit(CausalFluxQuantum.Create(p3, mag * 0.6f, 10.0f, t, CausalFluxKind.KineticShockwave, 2));
            }

            unifiedField.StepTick(t, world, fluxBus);
            engine.Step(t, world, unifiedField, acousticEngine, fluxBus);
            acousticEngine.StepSimulation(BasaltBellowsOrganEngine.FixedDeltaTime);
            engine.CaptureSnapshot(manualSnapshot);
            BasaltBellowsOrganSnapshot published = engine.SnapshotBuffer.Current;

            ref readonly BasaltBellowsOrganSnapshotFrame frame = ref engine.LatestFrame;
            Assert.True(frame.ActiveOrganCount == 4);
            Assert.True(published.Initialized);
            Assert.True(published.OrganCount == 4);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(float.IsFinite(frame.MeanWindchestPressurePa) && frame.MeanWindchestPressurePa >= 0.0f && frame.MeanWindchestPressurePa <= BasaltBellowsOrganEngine.MaxWindchestPressurePa);
            Assert.True(float.IsFinite(frame.MeanMagmaDraftTempK) && frame.MeanMagmaDraftTempK >= 0.0f && frame.MeanMagmaDraftTempK <= BasaltBellowsOrganEngine.MaxMagmaDraftTempK);
            Assert.True(float.IsFinite(frame.PeakSoundLevelDb) && frame.PeakSoundLevelDb >= 0.0f && frame.PeakSoundLevelDb <= 142.0f);
            Assert.True(float.IsFinite(frame.TotalAcousticPowerWatts) && frame.TotalAcousticPowerWatts >= 0.0f);
            Assert.True(float.IsFinite(frame.TotalBeastWardImpulseNs) && frame.TotalBeastWardImpulseNs >= 0.0f);
            Assert.True(float.IsFinite(frame.GlobalChorusPhaseRad));

            for (int i = 0; i < published.OrganCount; i++)
            {
                ref readonly BasaltBellowsOrganNode organ = ref published.Organs[i];
                Assert.True(float.IsFinite(organ.BellowsVolumeM3) && organ.BellowsVolumeM3 > 0.0f);
                Assert.True(float.IsFinite(organ.BellowsStrokePhaseRad));
                Assert.True(float.IsFinite(organ.BellowsCompression01) && organ.BellowsCompression01 >= 0.0f && organ.BellowsCompression01 <= 1.0f);
                Assert.True(float.IsFinite(organ.WindchestPressurePa) && organ.WindchestPressurePa >= 0.0f && organ.WindchestPressurePa <= BasaltBellowsOrganEngine.MaxWindchestPressurePa);
                Assert.True(float.IsFinite(organ.TargetWindPressurePa) && organ.TargetWindPressurePa >= 0.0f);
                Assert.True(float.IsFinite(organ.MassAirflowKgPerSec) && organ.MassAirflowKgPerSec >= 0.0f);
                Assert.True(float.IsFinite(organ.MagmaDraftTempK) && organ.MagmaDraftTempK > 0.0f);
                Assert.True(float.IsFinite(organ.MagmaUpdraftVelocityMps) && organ.MagmaUpdraftVelocityMps >= 0.0f);
                Assert.True(float.IsFinite(organ.ThermalDraftCoupling01) && organ.ThermalDraftCoupling01 >= 0.0f && organ.ThermalDraftCoupling01 <= 1.0f);
                Assert.True(float.IsFinite(organ.ManualPumpDrive01) && organ.ManualPumpDrive01 >= 0.0f && organ.ManualPumpDrive01 <= 1.0f);
                Assert.True(float.IsFinite(organ.FundamentalFreqHz) && organ.FundamentalFreqHz >= BasaltBellowsOrganEngine.MinFundamentalHz && organ.FundamentalFreqHz <= BasaltBellowsOrganEngine.MaxFundamentalHz);
                Assert.True(float.IsFinite(organ.AcousticPowerWatts) && organ.AcousticPowerWatts >= 0.0f);
                Assert.True(float.IsFinite(organ.SoundPressureLevelDb) && organ.SoundPressureLevelDb >= 0.0f && organ.SoundPressureLevelDb <= 142.0f);
                Assert.True(float.IsFinite(organ.HarmonicRichness01) && organ.HarmonicRichness01 >= 0.0f && organ.HarmonicRichness01 <= 1.0f);
                Assert.True(float.IsFinite(organ.BeastWardImpulseNs) && organ.BeastWardImpulseNs >= 0.0f);
                Assert.True(float.IsFinite(organ.TotalBeastWardImpulseNs) && organ.TotalBeastWardImpulseNs >= 0.0f);
                Assert.True(float.IsFinite(organ.ForgeDraftBoost01) && organ.ForgeDraftBoost01 >= 0.0f && organ.ForgeDraftBoost01 <= 1.0f);
                Assert.True(float.IsFinite(organ.ReedVibrationAmplitude01) && organ.ReedVibrationAmplitude01 >= 0.0f && organ.ReedVibrationAmplitude01 <= 1.0f);
            }

            for (int l = 0; l < published.ChorusLinkCount; l++)
            {
                ref readonly BasaltSignalChorusLink link = ref published.ChorusLinks[l];
                Assert.True(float.IsFinite(link.ResonanceClarity01) && link.ResonanceClarity01 >= 0.0f && link.ResonanceClarity01 <= 1.0f);
                Assert.True(float.IsFinite(link.ChorusAmplitudeDb) && link.ChorusAmplitudeDb >= 0.0f);
                Assert.True(float.IsFinite(link.SpanMeters) && link.SpanMeters >= 0.0f);
                Assert.True(float.IsFinite(link.PhaseOffsetRad));
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(before, after);
        Assert.True(engine.TryGetOrgan(id1, out _));
        Assert.True(engine.TryGetOrgan(id4, out _));
    }
}
