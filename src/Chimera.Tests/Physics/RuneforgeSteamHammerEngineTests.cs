using System;
using System.Numerics;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class RuneforgeSteamHammerEngineTests
{
    private static VoxelWorld BuildStoneForgeFloor(Vector3 hammerPos, bool includeMagmaHearth = false, bool floodChamber = false)
    {
        var world = new VoxelWorld();
        int bx = (int)MathF.Floor(hammerPos.X);
        int by = (int)MathF.Floor(hammerPos.Y);
        int bz = (int)MathF.Floor(hammerPos.Z);

        var granite = Voxel.CreateSolid(MaterialId.RockGranite, 300);
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                world.SetVoxel(bx + dx, by - 1, bz + dz, granite);
            }
        }

        if (includeMagmaHearth)
        {
            world.SetVoxel(bx + 1, by - 1, bz, new Voxel(MaterialId.LiquidMagma, 1320, 0, VoxelFlags.Fluid | VoxelFlags.Emissive, 0, 220));
        }

        if (floodChamber)
        {
            var deepWater = Voxel.CreateFluid(MaterialId.LiquidWater, 290, 0, 6);
            world.SetVoxel(bx, by, bz, deepWater);
        }

        return world;
    }

    [Fact]
    public void BoilerRunePressurization_ReliefValveAndFloodChoke_FollowThermodynamicCurves()
    {
        var engine = new RuneforgeSteamHammerEngine();
        Vector3 pos = new(10.5f, 20.0f, 10.5f);
        var dryStoneWorld = BuildStoneForgeFloor(pos);

        // Start cold below boiling point (368 K < 373.15 K) -> atmospheric pressure
        uint id = engine.RegisterHammer(
            pos,
            boilerRuneHeatWatts: 120000.0f,
            initialBoilerTempK: 368.0f,
            initialBoilerWaterKg: 8.0f,
            steamValveOpen01: 0.85f,
            cycleMode: RuneforgeHammerCycleMode.Standby);

        Assert.True(id != 0u);
        Assert.Equal(RuneforgeSteamHammerEngine.AtmosphericPressureKPa, engine.Hammers[0].BoilerPressureKPa, precision: 2);
        Assert.False(engine.Hammers[0].IsSteaming);

        // Step until boiler heats past boiling and reaches MinOperatingPressureKPa
        for (ulong t = 1; t <= 3600; t++)
        {
            engine.Step(t, dryStoneWorld);
            if (engine.Hammers[0].BoilerPressureKPa > RuneforgeSteamHammerEngine.MinOperatingPressureKPa)
            {
                break;
            }
        }

        ref readonly RuneforgeHammerNode pressurized = ref engine.Hammers[0];
        Assert.True(pressurized.BoilerTempK > RuneforgeSteamHammerEngine.WaterBoilingTempK);
        Assert.True(pressurized.BoilerPressureKPa > RuneforgeSteamHammerEngine.MinOperatingPressureKPa);
        Assert.True(pressurized.IsSteaming);

        // Stoke aggressively to trigger safety relief valve venting
        Assert.True(engine.StokeBoilerRune(id, 120000.0f, addWaterKg: 0.0f));
        bool sawReliefEvent = false;
        bool sawOverpressureState = false;
        for (ulong t = 3601; t <= 24000; t++)
        {
            engine.Step(t, dryStoneWorld);
            if (engine.Hammers[0].ReliefVentPulse != 0 ||
                engine.Hammers[0].OperationalState == RuneforgeHammerState.BoilerOverpressure)
            {
                sawOverpressureState = true;
            }
            for (int e = 0; e < engine.RecentEvents.Length; e++)
            {
                if (engine.RecentEvents[e].Kind == RuneforgeHammerEventKind.BoilerReliefVent)
                {
                    sawReliefEvent = true;
                }
            }
            if (sawReliefEvent && sawOverpressureState) break;
        }

        Assert.True(sawOverpressureState, "Expected boiler to reach relief valve pressure threshold.");
        Assert.True(sawReliefEvent, "Expected BoilerReliefVent event to be emitted.");

        // Verify flooding the forge chamber chokes the hammer cleanly
        var floodedWorld = BuildStoneForgeFloor(pos, floodChamber: true);
        engine.Step(24001, floodedWorld);
        Assert.Equal(1, engine.Hammers[0].IsFloodedChoked);
        Assert.Equal(RuneforgeHammerState.WaterChoked, engine.Hammers[0].OperationalState);
    }

    [Fact]
    public void DropTupImpactMomentum_SlagScaleShedding_AndAnvilRinging_SatisfyMechanics()
    {
        var engine = new RuneforgeSteamHammerEngine();
        Vector3 lightPos = new(12.5f, 20.0f, 12.5f);
        Vector3 heavyPos = new(24.5f, 20.0f, 24.5f);
        var world = BuildStoneForgeFloor(lightPos);
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                world.SetVoxel(24 + dx, 19, 24 + dz, Voxel.CreateSolid(MaterialId.RockGranite, 300));
            }
        }

        uint lightId = engine.RegisterHammer(
            lightPos,
            tupMassKg: 250.0f,
            boilerRuneHeatWatts: 45000.0f,
            initialBoilerTempK: 520.0f,
            initialBoilerWaterKg: 90.0f,
            steamValveOpen01: 0.95f,
            ingotAlloy: RuneforgeIngotAlloy.RunicSteel,
            initialIngotTempK: 1320.0f,
            cycleMode: RuneforgeHammerCycleMode.Standby);

        uint heavyId = engine.RegisterHammer(
            heavyPos,
            tupMassKg: 900.0f,
            boilerRuneHeatWatts: 45000.0f,
            initialBoilerTempK: 520.0f,
            initialBoilerWaterKg: 90.0f,
            steamValveOpen01: 0.95f,
            ingotAlloy: RuneforgeIngotAlloy.StarIron,
            initialIngotTempK: 1320.0f,
            cycleMode: RuneforgeHammerCycleMode.Standby);

        Assert.True(engine.StrikeSingleBlow(lightId, 1.0f));
        Assert.True(engine.StrikeSingleBlow(heavyId, 1.0f));

        bool sawExhaustPlume = false;
        bool sawTupImpact = false;
        bool sawSlagShed = false;
        bool sawAnvilRing = false;

        for (ulong t = 1; t <= 260; t++)
        {
            engine.Step(t, world);
            for (int e = 0; e < engine.RecentEvents.Length; e++)
            {
                switch (engine.RecentEvents[e].Kind)
                {
                    case RuneforgeHammerEventKind.ExhaustPlumeVented: sawExhaustPlume = true; break;
                    case RuneforgeHammerEventKind.TupImpact: sawTupImpact = true; break;
                    case RuneforgeHammerEventKind.SlagScaleShed: sawSlagShed = true; break;
                    case RuneforgeHammerEventKind.AnvilCavernRing: sawAnvilRing = true; break;
                }
            }
            if (engine.Hammers[0].TotalImpactCount >= 1 && engine.Hammers[1].TotalImpactCount >= 1)
            {
                break;
            }
        }

        ref readonly RuneforgeHammerNode light = ref engine.Hammers[0];
        ref readonly RuneforgeHammerNode heavy = ref engine.Hammers[1];

        Assert.True(light.TotalImpactCount >= 1u);
        Assert.True(heavy.TotalImpactCount >= 1u);
        Assert.True(sawExhaustPlume, "Expected ExhaustPlumeVented at TopCutoff.");
        Assert.True(sawTupImpact, "Expected TupImpact event.");
        Assert.True(sawSlagShed, "Expected SlagScaleShed event on impact.");
        Assert.True(sawAnvilRing, "Expected AnvilCavernRing event on impact.");

        // Exact momentum & kinetic energy relationships
        Assert.Equal(light.TupMassKg * light.LastImpactSpeedMps, light.LastImpactMomentumKgMps, precision: 2);
        Assert.Equal(0.5f * light.TupMassKg * light.LastImpactSpeedMps * light.LastImpactSpeedMps, light.LastImpactEnergyJ, precision: 1);

        // Heavier tup delivers greater impact momentum and lower anvil ring frequency
        Assert.True(heavy.LastImpactMomentumKgMps > light.LastImpactMomentumKgMps * 2.0f);
        Assert.True(heavy.AnvilRingFreqHz < light.AnvilRingFreqHz);

        // Slag scale shedding & ballistic flakes populated
        Assert.True(light.TotalSlagScaleShedKg > 0.0f);
        Assert.True(light.ForgingProgress01 > 0.0f);
        Assert.True(light.AnvilRingAmplitude01 > 0.1f);
        Assert.True(light.AnvilSoundPressureLevelDb > 80.0f);

        int activeSlags = 0;
        for (int s = 0; s < engine.SlagScales.Length; s++)
        {
            if (engine.SlagScales[s].IsActive != 0) activeSlags++;
        }
        Assert.True(activeSlags >= 3);

        // Quench water flash spalls quenched slag scale + spawns quench steam plume
        float preQuenchSlag = light.TotalSlagScaleShedKg;
        Assert.True(engine.TriggerWaterQuench(lightId, 12.0f));
        engine.Step(261, world);

        Assert.True(engine.Hammers[0].TotalSlagScaleShedKg > preQuenchSlag);
        bool sawQuenchPlume = false;
        for (int p = 0; p < engine.Plumes.Length; p++)
        {
            if (engine.Plumes[p].IsActive != 0 && engine.Plumes[p].IsQuenchFlash != 0)
            {
                sawQuenchPlume = true;
                break;
            }
        }
        Assert.True(sawQuenchPlume, "Expected quench steam flash plume.");
    }

    [Fact]
    public void IngotCooling_RadiatesDownBelowGlowThreshold_AndAlloySwapUpdatesState()
    {
        var engine = new RuneforgeSteamHammerEngine();
        Vector3 pos = new(10.5f, 20.0f, 10.5f);
        var world = BuildStoneForgeFloor(pos);

        uint id = engine.RegisterHammer(
            pos,
            ingotAlloy: RuneforgeIngotAlloy.DwarvenBronze,
            initialIngotTempK: 1120.0f,
            cycleMode: RuneforgeHammerCycleMode.DampedHold);

        float initialTempK = engine.Hammers[0].IngotTempK;
        float initialGlow = engine.Hammers[0].IngotGlow01;
        Assert.True(engine.Hammers[0].IsIngotGlowing);

        // Cool passively over 1,200 ticks (20 seconds)
        for (ulong t = 1; t <= 1200; t++)
        {
            engine.Step(t, world);
        }

        ref readonly RuneforgeHammerNode cooled = ref engine.Hammers[0];
        Assert.True(cooled.IngotTempK < initialTempK - 80.0f);
        Assert.True(cooled.IngotGlow01 < initialGlow);

        // Continue cooling until below visible glow threshold (790 K)
        for (ulong t = 1201; t <= 12000; t++)
        {
            engine.Step(t, world);
            if (engine.Hammers[0].IngotGlow01 <= 0.0f) break;
        }
        Assert.False(engine.Hammers[0].IsIngotGlowing);
        Assert.Equal(0.0f, engine.Hammers[0].IngotGlow01);

        // Loading a fresh MithrilAlloy ingot restores glow & resets forging progress
        Assert.True(engine.LoadIngot(id, RuneforgeIngotAlloy.MithrilAlloy, ingotTempK: 1380.0f, massKg: 18.0f));
        Assert.Equal(RuneforgeIngotAlloy.MithrilAlloy, engine.Hammers[0].IngotAlloy);
        Assert.True(engine.Hammers[0].IsIngotGlowing);
        Assert.Equal(0.0f, engine.Hammers[0].ForgingProgress01);

        // Unloading ingot resets temperature to ambient and glow to zero
        Assert.True(engine.LoadIngot(id, RuneforgeIngotAlloy.None));
        Assert.Equal(0.0f, engine.Hammers[0].IngotMassKg);
        Assert.False(engine.Hammers[0].IsIngotGlowing);
    }

    [Fact]
    public void SubsystemsCoupling_VoxelWorldDfThermoUnifiedFieldAcousticsAndFluxBus_PropagateBidirectionally()
    {
        var engine = new RuneforgeSteamHammerEngine();
        Vector3 pos = new(10.5f, 20.0f, 10.5f);
        var world = BuildStoneForgeFloor(pos, includeMagmaHearth: true);

        var dfThermo = new DfThermodynamicsEngine(24, 24, 24);
        dfThermo.InitializeGeothermalGradient();
        var unifiedField = new UnifiedPotentialField();
        var acousticEngine = new VolumetricAcousticWaveEngine(24, 24, 24);
        var fluxBus = new CausalFluxBus();

        engine.AttachDfThermodynamics(dfThermo, gridAnchorWorld: pos);
        engine.AttachAcousticEngine(acousticEngine, gridAnchorWorld: pos);
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        uint id = engine.RegisterHammer(
            pos,
            boilerRuneHeatWatts: 48000.0f,
            initialBoilerTempK: 540.0f,
            initialBoilerWaterKg: 95.0f,
            steamValveOpen01: 0.95f,
            ingotAlloy: RuneforgeIngotAlloy.RunicSteel,
            initialIngotTempK: 1340.0f,
            cycleMode: RuneforgeHammerCycleMode.AutoForging);

        int lx = dfThermo.SizeX / 2;
        int ly = 1;
        int lz = dfThermo.SizeZ / 2;
        float initialDfTempUrist = dfThermo.GetCell(lx, ly, lz).TemperatureUrist;

        // Emit external thermal flux to verify inbound CausalFluxBus sampling
        fluxBus.Emit(CausalFluxQuantum.Create(pos + new Vector3(2.0f, 0.0f, 0.0f), 8.0f, 12.0f, 1UL, CausalFluxKind.Thermal, sourcePillarId: 7));

        bool sawImpact = false;
        float sampledShockwave = 0.0f;
        float sampledThermal = 0.0f;

        for (ulong t = 1; t <= 200; t++)
        {
            engine.Step(t, world, unifiedField, dfThermo, acousticEngine, fluxBus);
            dfThermo.Step(t);
            acousticEngine.StepSimulation(RuneforgeSteamHammerEngine.FixedDeltaTime);

            if (engine.Hammers[0].ImpactPulse != 0)
            {
                sawImpact = true;
                sampledShockwave = MathF.Max(sampledShockwave, fluxBus.Sample(pos + new Vector3(0.0f, 1.05f, 0.0f), CausalFluxKind.KineticShockwave, t));
            }
            sampledThermal = MathF.Max(sampledThermal, fluxBus.Sample(pos + new Vector3(0.0f, 2.2f, 0.0f), CausalFluxKind.Thermal, t));
        }

        Assert.True(sawImpact, "Expected at least one AutoForging tup impact within 200 ticks.");
        Assert.Equal(1, engine.Hammers[0].IsAnchoredInStone);
        Assert.Equal(1, engine.Hammers[0].HasMagmaHearthBelow);
        Assert.True(engine.Hammers[0].CoupledVoxelsCount >= 18);

        // DfThermodynamics cell warmed by forge exhaust & glowing ingot
        float finalDfTempUrist = dfThermo.GetCell(lx, ly, lz).TemperatureUrist;
        Assert.True(finalDfTempUrist > initialDfTempUrist + 20.0f, $"Expected DfThermo cell temp to rise from {initialDfTempUrist}, got {finalDfTempUrist}.");

        // CausalFluxBus received both Thermal and KineticShockwave emissions
        Assert.True(sampledThermal > 0.1f, "Expected Thermal flux emitted on CausalFluxBus.");
        Assert.True(sampledShockwave > 0.1f, "Expected KineticShockwave flux emitted on CausalFluxBus.");

        // VolumetricAcousticWaveEngine received anvil shockwave impulse
        acousticEngine.SampleListener(14, 13, 12, 12, 13, 12, out AcousticListenerSample listener);
        Assert.True(listener.PerceivedDecibelsSpl > 30.0f, $"Expected acoustic wave propagation > 30 dB SPL, got {listener.PerceivedDecibelsSpl}.");

        // UnifiedPotentialField accumulated stress impulse on anvil strike
        Assert.True(unifiedField.TryGetCell(10, 20, 10, out UnifiedCellState uCell));
        Assert.True(uCell.AccumulatedStressImpulseNs > 0.0f);
    }

    [Fact]
    public void ChaosFuzzing1000Ticks_SnapshotParityAndZeroHeapAllocation()
    {
        var engine = new RuneforgeSteamHammerEngine();
        var world = BuildStoneForgeFloor(new Vector3(10.5f, 20.0f, 10.5f), includeMagmaHearth: true);
        var dfThermo = new DfThermodynamicsEngine(24, 24, 24);
        var unifiedField = new UnifiedPotentialField();
        var acousticEngine = new VolumetricAcousticWaveEngine(24, 24, 24);
        var fluxBus = new CausalFluxBus();

        engine.AttachDfThermodynamics(dfThermo, new Vector3(10.5f, 20.0f, 10.5f));
        engine.AttachAcousticEngine(acousticEngine, new Vector3(10.5f, 20.0f, 10.5f));
        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        // Verify NaN/Inf guards do not corrupt engine
        Assert.Equal(0u, engine.RegisterHammer(new Vector3(float.NaN, 20.0f, 10.0f)));
        uint h1 = engine.RegisterHammer(new Vector3(10.5f, 20.0f, 10.5f), tupMassKg: 420.0f, initialBoilerTempK: 500.0f, cycleMode: RuneforgeHammerCycleMode.AutoForging);
        uint h2 = engine.RegisterHammer(new Vector3(14.5f, 20.0f, 14.5f), tupMassKg: 880.0f, initialBoilerTempK: 580.0f, ingotAlloy: RuneforgeIngotAlloy.AdamantFolded, cycleMode: RuneforgeHammerCycleMode.QuenchCycle);
        Assert.True(h1 != 0u && h2 != 0u);

        Assert.True(engine.SetSteamValve(h1, float.NaN));
        Assert.True(engine.StokeBoilerRune(h1, float.PositiveInfinity, float.NaN));
        Assert.True(engine.TriggerWaterQuench(h2, float.NaN));

        var snapshotScratch = new RuneforgeSteamHammerSnapshot();

        // Warmup ticks
        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world, unifiedField, dfThermo, acousticEngine, fluxBus);
            dfThermo.Step(t);
            acousticEngine.StepSimulation(RuneforgeSteamHammerEngine.FixedDeltaTime);
            engine.CaptureSnapshot(snapshotScratch);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        long allocStep = 0L;
        long allocDf = 0L;
        long allocAcoustic = 0L;
        long allocAssert = 0L;

        uint rng = 0x5EED1234u;
        for (ulong t = 121; t <= 1120; t++)
        {
            rng = (rng * 1664525u) + 1013904223u;
            if ((t % 45UL) == 0UL)
            {
                float valve = ((rng & 255u) / 255.0f);
                engine.SetSteamValve(h1, valve);
                engine.StokeBoilerRune(h2, 10000.0f + ((rng >> 8) & 65535u), addWaterKg: ((rng & 1u) != 0 ? 5.0f : 0.0f));
            }
            if ((t % 73UL) == 0UL)
            {
                engine.TriggerWaterQuench(h1, 8.0f);
                engine.StrikeSingleBlow(h2, 1.0f);
            }
            if ((t % 190UL) == 0UL)
            {
                RuneforgeIngotAlloy alloy = (RuneforgeIngotAlloy)(1 + ((rng >> 16) % 5u));
                engine.LoadIngot(h1, alloy, ingotTempK: 900.0f + ((rng >> 4) & 511u), massKg: 8.0f + (rng & 15u));
            }

            long b0 = GC.GetAllocatedBytesForCurrentThread();
            engine.Step(t, world, unifiedField, dfThermo, acousticEngine, fluxBus);
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            dfThermo.Step(t);
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            acousticEngine.StepSimulation(RuneforgeSteamHammerEngine.FixedDeltaTime);
            long b3 = GC.GetAllocatedBytesForCurrentThread();
            allocStep += (b1 - b0);
            allocDf += (b2 - b1);
            allocAcoustic += (b3 - b2);

            // DoubleBufferedSnapshot parity check inside 0B GC loop
            RuneforgeSteamHammerSnapshot published = engine.SnapshotBuffer.Current;
            ref readonly RuneforgeSteamHammerSnapshotFrame latest = ref engine.LatestFrame;

            Assert.True(published.Initialized);
            Assert.True(published.Frame.MicroTickIndex == t);
            Assert.True(latest.MicroTickIndex == published.Frame.MicroTickIndex);
            Assert.True(latest.ActiveHammerCount == published.Frame.ActiveHammerCount);
            Assert.True(latest.TotalImpactCount == published.Frame.TotalImpactCount);
            Assert.True(latest.TotalSlagScaleShedKg == published.Frame.TotalSlagScaleShedKg);
            Assert.True(latest.MeanBoilerPressureKPa == published.Frame.MeanBoilerPressureKPa);
            Assert.True(latest.MeanIngotTempK == published.Frame.MeanIngotTempK);
            Assert.True(latest.PeakAnvilSplDb == published.Frame.PeakAnvilSplDb);
            Assert.True(latest.CoupledVoxelsStepped == published.Frame.CoupledVoxelsStepped);
            Assert.True(published.HammerCount == 2);

            for (int i = 0; i < published.HammerCount; i++)
            {
                ref readonly RuneforgeHammerNode hn = ref published.Hammers[i];
                Assert.True(float.IsFinite(hn.BoilerTempK));
                Assert.True(float.IsFinite(hn.BoilerPressureKPa));
                Assert.True(float.IsFinite(hn.PistonStrokeMeters));
                Assert.True(float.IsFinite(hn.TupVelocityMps));
                Assert.True(float.IsFinite(hn.IngotTempK));
                Assert.True(float.IsFinite(hn.AnvilRingAmplitude01));
                Assert.True(float.IsFinite(hn.AnvilSoundPressureLevelDb));
            }

            engine.CaptureSnapshot(snapshotScratch);
            Assert.True(published.Frame.TotalImpactCount == snapshotScratch.Frame.TotalImpactCount);
            long b4 = GC.GetAllocatedBytesForCurrentThread();
            allocAssert += (b4 - b3);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocAfter - allocBefore;
        Assert.True(delta == 0L, $"Runeforge 1,000-tick GC delta={delta} (engine.Step={allocStep}, dfThermo={allocDf}, acoustic={allocAcoustic}, assert={allocAssert}).");
    }
}
