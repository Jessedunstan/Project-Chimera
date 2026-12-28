using System;
using System.Numerics;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class BarometricCavernWhistleEngineTests
{
    private static void FillBox(
        VoxelWorld world,
        int minX,
        int minY,
        int minZ,
        int maxX,
        int maxY,
        int maxZ,
        Voxel voxel)
    {
        for (int y = minY; y <= maxY; y++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    world.SetVoxel(x, y, z, voxel);
                }
            }
        }
    }

    private static void BuildSealedBulkheadCavern(
        VoxelWorld world,
        int cx,
        int cy,
        int cz,
        MaterialId wallMaterial = MaterialId.RockBasalt)
    {
        // Solid 5x5x5 masonry/rock shell with a 3x3x3 interior air cavity and open +Y throat/exit shaft
        FillBox(world, cx - 2, cy - 2, cz - 2, cx + 2, cy + 2, cz + 2, Voxel.CreateSolid(wallMaterial, 290));
        FillBox(world, cx - 1, cy - 1, cz - 1, cx + 1, cy + 1, cz + 1, Voxel.Air);
        world.SetVoxel(cx, cy + 2, cz, Voxel.Air);
    }

    [Fact]
    public void ComputeHelmholtzFrequencyHz_MatchesAnalyticalRayleighFormula_AndSanitizesInvalidInputs()
    {
        const float c = 343.2f;
        const float area = 0.08f;
        const float volume = 48.0f;
        const float neck = 0.40f;

        float diameter = MathF.Sqrt((4.0f * area) / MathF.PI);
        float expectedLeff = neck + (0.85f * diameter);
        float expectedHz = (c / MathF.Tau) * MathF.Sqrt(area / (volume * expectedLeff));

        float actualHz = BarometricCavernWhistleEngine.ComputeHelmholtzFrequencyHz(c, area, volume, neck);
        Assert.Equal(expectedHz, actualHz, precision: 4);

        // Monotonic physical scaling: larger orifice raises pitch; larger volume or longer neck lowers pitch
        float widerOrificeHz = BarometricCavernWhistleEngine.ComputeHelmholtzFrequencyHz(c, area * 2.0f, volume, neck);
        float largerCavernHz = BarometricCavernWhistleEngine.ComputeHelmholtzFrequencyHz(c, area, volume * 2.0f, neck);
        float longerNeckHz = BarometricCavernWhistleEngine.ComputeHelmholtzFrequencyHz(c, area, volume, neck * 2.0f);
        float hotterAirHz = BarometricCavernWhistleEngine.ComputeHelmholtzFrequencyHz(380.0f, area, volume, neck);

        Assert.True(widerOrificeHz > actualHz);
        Assert.True(largerCavernHz < actualHz);
        Assert.True(longerNeckHz < actualHz);
        Assert.True(hotterAirHz > actualHz);

        // Invalid-input guards for static formula (NaN / Inf fall back to defaults, out-of-range values clamp)
        float fallbackHz = BarometricCavernWhistleEngine.ComputeHelmholtzFrequencyHz(
            343.2f,
            BarometricCavernWhistleEngine.DefaultOrificeAreaM2,
            BarometricCavernWhistleEngine.DefaultCavernVolumeM3,
            BarometricCavernWhistleEngine.DefaultNeckLengthM);

        float nanHz = BarometricCavernWhistleEngine.ComputeHelmholtzFrequencyHz(
            float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.NaN);
        Assert.Equal(fallbackHz, nanHz, precision: 4);

        float minClampedHz = BarometricCavernWhistleEngine.ComputeHelmholtzFrequencyHz(
            10.0f, -5.0f, 10_000_000.0f, 999.0f);
        float expectedMinClampedHz = BarometricCavernWhistleEngine.ComputeHelmholtzFrequencyHz(
            200.0f,
            BarometricCavernWhistleEngine.MinOrificeAreaM2,
            BarometricCavernWhistleEngine.MaxCavernVolumeM3,
            BarometricCavernWhistleEngine.MaxNeckLengthM);
        Assert.Equal(expectedMinClampedHz, minClampedHz, precision: 5);

        // Engine registration and mutation input guards
        var engine = new BarometricCavernWhistleEngine();
        uint id = engine.RegisterWhistle(
            new Vector3(float.NaN, 10.0f, float.PositiveInfinity),
            orificeAreaM2: float.NaN,
            cavernVolumeM3: -25.0f,
            neckLengthM: 100.0f,
            orificeNormal: Vector3.Zero);
        Assert.NotEqual(0u, id);
        Assert.True(engine.TryGetWhistle(id, out BarometricWhistleNode sanitized));
        Assert.Equal(Vector3.Zero, sanitized.Position);
        Assert.Equal(Vector3.UnitY, sanitized.OrificeNormal);
        Assert.Equal(BarometricCavernWhistleEngine.DefaultOrificeAreaM2, sanitized.OrificeAreaM2, precision: 5);
        Assert.Equal(BarometricCavernWhistleEngine.MinCavernVolumeM3, sanitized.CavernVolumeM3, precision: 5);
        Assert.Equal(BarometricCavernWhistleEngine.MaxNeckLengthM, sanitized.NeckLengthM, precision: 5);
        Assert.True(float.IsFinite(sanitized.HelmholtzFreqHz) && sanitized.HelmholtzFreqHz > 0.0f);

        Assert.False(engine.TryGetWhistle(0u, out _));
        Assert.False(engine.TryGetWhistle(999u, out _));
        Assert.False(engine.SetOrificeArea(0u, 0.1f));
        Assert.False(engine.SetOrificeArea(id, float.NaN));
        Assert.False(engine.SetOrificeArea(id, float.PositiveInfinity));
        Assert.False(engine.SetCavernVolume(0u, 32.0f));
        Assert.False(engine.SetCavernVolume(id, float.NegativeInfinity));

        Assert.True(engine.SetOrificeArea(id, 0.25f));
        Assert.True(engine.SetCavernVolume(id, 128.0f));
        Assert.True(engine.TryGetWhistle(id, out BarometricWhistleNode updated));
        Assert.Equal(0.25f, updated.OrificeAreaM2, precision: 5);
        Assert.Equal(128.0f, updated.CavernVolumeM3, precision: 5);

        Assert.False(engine.InjectPressureSurge(0u, 500.0f));
        Assert.False(engine.InjectPressureSurge(id, 0.0f));
        Assert.False(engine.InjectPressureSurge(id, 1.0e-5f));
        Assert.False(engine.InjectPressureSurge(id, float.NaN));
        Assert.False(engine.InjectPressureSurge(id, float.PositiveInfinity));
        Assert.Equal(0, engine.InjectPressureSurgeAtPosition(Vector3.Zero, float.NaN, 20.0f));
        Assert.Equal(0, engine.InjectPressureSurgeAtPosition(Vector3.Zero, 500.0f, 0.05f));
        Assert.Equal(0, engine.InjectPressureSurgeAll(0.0f));
        Assert.Equal(0, engine.InjectPressureSurgeAll(float.NaN));

        // Capacity cap enforcement (MaxWhistles == 32)
        for (int i = 1; i < BarometricCavernWhistleEngine.MaxWhistles; i++)
        {
            Assert.NotEqual(0u, engine.RegisterWhistle(new Vector3(i * 4.0f, 10.0f, 0.0f)));
        }
        Assert.Equal(BarometricCavernWhistleEngine.MaxWhistles, engine.WhistleCount);
        Assert.Equal(0u, engine.RegisterWhistle(new Vector3(200.0f, 10.0f, 0.0f)));
    }

    [Fact]
    public void InjectPressureSurge_DrivesBernoulliDraftVelocity_StrouhalVortexShedding_AndToneDbSpl()
    {
        var engine = new BarometricCavernWhistleEngine();
        uint posSurgeId = engine.RegisterWhistle(new Vector3(0.0f, 20.0f, 0.0f), orificeAreaM2: 0.05f, cavernVolumeM3: 16.0f, neckLengthM: 0.30f);
        uint negSurgeId = engine.RegisterWhistle(new Vector3(40.0f, 20.0f, 0.0f), orificeAreaM2: 0.05f, cavernVolumeM3: 16.0f, neckLengthM: 0.30f);
        uint weakSurgeId = engine.RegisterWhistle(new Vector3(80.0f, 20.0f, 0.0f), orificeAreaM2: 0.05f, cavernVolumeM3: 16.0f, neckLengthM: 0.30f);

        // Baseline calm tick
        BarometricWhistleSnapshotFrame calmSnap = engine.Step(1UL);
        Assert.Equal(3, calmSnap.ActiveWhistleCount);
        Assert.Equal(0, calmSnap.WarningWhistleCount);
        Assert.Equal(BarometricAlertLevel.Calm, calmSnap.NetworkAlertLevel);

        // Inject signed surges: +2400 Pa (inflow), -2400 Pa (storm trough outflow), +240 Pa (10x weaker)
        Assert.True(engine.InjectPressureSurge(posSurgeId, 2400.0f));
        Assert.True(engine.InjectPressureSurge(negSurgeId, -2400.0f));
        Assert.True(engine.InjectPressureSurge(weakSurgeId, 240.0f));

        BarometricWhistleSnapshotFrame surgeSnap = engine.Step(2UL);
        Assert.True(engine.TryGetWhistle(posSurgeId, out BarometricWhistleNode posNode));
        Assert.True(engine.TryGetWhistle(negSurgeId, out BarometricWhistleNode negNode));
        Assert.True(engine.TryGetWhistle(weakSurgeId, out BarometricWhistleNode weakNode));

        // Bernoulli velocity sign and volumetric flow Q = v * A
        Assert.True(posNode.DraftVelocityMps > 20.0f, $"Expected strong positive draft, got {posNode.DraftVelocityMps} m/s.");
        Assert.True(negNode.DraftVelocityMps < -20.0f, $"Expected strong negative storm draft, got {negNode.DraftVelocityMps} m/s.");
        Assert.Equal(posNode.DraftVelocityMps * posNode.OrificeAreaM2, posNode.VolumetricFlowM3s, precision: 4);
        Assert.Equal(negNode.DraftVelocityMps * negNode.OrificeAreaM2, negNode.VolumetricFlowM3s, precision: 4);

        // Bernoulli v ~ sqrt(deltaP): 10x higher pressure delta yields ~sqrt(10) (~3.162x) draft speed
        float speedRatio = posNode.DraftVelocityMps / MathF.Max(1.0e-3f, weakNode.DraftVelocityMps);
        Assert.InRange(speedRatio, 3.05f, 3.28f);

        // Strouhal vortex shedding frequency: f_shed = St * |v| / d_edge
        float expectedStrouhal = (BarometricCavernWhistleEngine.StrouhalNumber * MathF.Abs(posNode.DraftVelocityMps)) /
                                 BarometricCavernWhistleEngine.LabiumEdgeThicknessM;
        Assert.Equal(expectedStrouhal, posNode.StrouhalSheddingHz, precision: 2);

        // Tone intensity (dB SPL) & acoustic power exceed weak surge and scale with Bernoulli jet speed
        Assert.True(posNode.ToneIntensityDb > 70.0f, $"Expected audible whistle SPL > 70 dB, got {posNode.ToneIntensityDb} dB.");
        Assert.True(posNode.ToneIntensityDb > weakNode.ToneIntensityDb + 20.0f);
        Assert.True(posNode.AcousticPowerWatts > weakNode.AcousticPowerWatts);
        Assert.True(surgeSnap.WarningWhistleCount == 3);
        Assert.True(surgeSnap.PeakToneIntensityDb >= posNode.ToneIntensityDb);
        Assert.True(posNode.AlertLevel >= BarometricAlertLevel.StormFront);

        // Surge bias decays and cavern equilibrates over subsequent ticks without new surges
        float initialCavernP = posNode.CavernPressurePa;
        for (ulong t = 3; t <= 360; t++)
        {
            engine.Step(t);
        }
        Assert.True(engine.TryGetWhistle(posSurgeId, out BarometricWhistleNode decayedNode));
        Assert.True(MathF.Abs(decayedNode.DraftVelocityMps) < MathF.Abs(posNode.DraftVelocityMps) * 0.5f);
        Assert.True(decayedNode.ToneIntensityDb < posNode.ToneIntensityDb);
        Assert.True(decayedNode.CavernPressurePa > initialCavernP - 1.0f);

        // Verify harmonic lock-in responds to Helmholtz cavity tuning
        var lockInEngine = new BarometricCavernWhistleEngine();
        // Tune a tiny resonator so Helmholtz f0 is high (~100 Hz) vs large cavern (~5 Hz)
        uint tunedId = lockInEngine.RegisterWhistle(Vector3.Zero, orificeAreaM2: 0.45f, cavernVolumeM3: 1.5f, neckLengthM: 0.08f);
        uint detunedId = lockInEngine.RegisterWhistle(new Vector3(50.0f, 0.0f, 0.0f), orificeAreaM2: 0.45f, cavernVolumeM3: 3200.0f, neckLengthM: 3.5f);

        // ~600 Pa produces draft ~18 m/s -> f_shed ~ 270 Hz (near 2nd/3rd harmonic of tuned ~100 Hz cavity, far from ~0.1 Hz detuned)
        lockInEngine.InjectPressureSurgeAll(600.0f);
        lockInEngine.Step(1UL);
        Assert.True(lockInEngine.TryGetWhistle(tunedId, out BarometricWhistleNode tuned));
        Assert.True(lockInEngine.TryGetWhistle(detunedId, out BarometricWhistleNode detuned));
        Assert.True(tuned.ResonanceMatch01 > detuned.ResonanceMatch01,
            $"Expected tuned resonator lock-in ({tuned.ResonanceMatch01}) > detuned ({detuned.ResonanceMatch01}).");
        Assert.True(tuned.ToneIntensityDb > detuned.ToneIntensityDb);

        // Position-based radial surge & reset
        lockInEngine.ResetAcousticState();
        Assert.Equal(1, lockInEngine.InjectPressureSurgeAtPosition(new Vector3(5.0f, 0.0f, 0.0f), 1500.0f, radiusMeters: 15.0f));
        lockInEngine.Step(2UL);
        Assert.True(lockInEngine.TryGetWhistle(tunedId, out BarometricWhistleNode afterRadial));
        Assert.True(lockInEngine.TryGetWhistle(detunedId, out BarometricWhistleNode outsideRadial));
        Assert.True(afterRadial.ToneIntensityDb > 0.0f);
        Assert.Equal(0.0f, outsideRadial.ToneIntensityDb);

        lockInEngine.Reset();
        Assert.Equal(0, lockInEngine.WhistleCount);
        Assert.True(lockInEngine.SnapshotBuffer.Current.Initialized);
        Assert.Equal(0, lockInEngine.SnapshotBuffer.Current.NodeCount);
    }

    [Fact]
    public void VoxelWorldBulkheadSealAndThroatObstruction_ControlsConductanceAndSilencesBlockedOrifices()
    {
        var world = new VoxelWorld();
        var fluxBus = new CausalFluxBus();
        var engine = new BarometricCavernWhistleEngine();
        engine.AttachFluxBus(fluxBus);

        // 1. Sealed basalt bulkhead chamber with open +Y orifice throat at (20, 50, 20)
        BuildSealedBulkheadCavern(world, 20, 50, 20, MaterialId.RockBasalt);
        Vector3 sealedPos = new(20.5f, 50.5f, 20.5f);
        uint sealedId = engine.RegisterWhistle(sealedPos, orificeAreaM2: 0.08f, cavernVolumeM3: 32.0f, neckLengthM: 0.30f, orificeNormal: Vector3.UnitY);

        // 2. Unsealed open-air site at (60, 50, 60)
        Vector3 openPos = new(60.5f, 50.5f, 60.5f);
        uint openId = engine.RegisterWhistle(openPos, orificeAreaM2: 0.08f, cavernVolumeM3: 32.0f, neckLengthM: 0.30f, orificeNormal: Vector3.UnitY);

        // 3. Solid-plugged bulkhead (throat AND exit solid) at (100, 50, 20)
        BuildSealedBulkheadCavern(world, 100, 50, 20, MaterialId.RockGranite);
        world.SetVoxel(100, 50, 20, Voxel.CreateSolid(MaterialId.RockGranite, 290));
        world.SetVoxel(100, 51, 20, Voxel.CreateSolid(MaterialId.RockGranite, 290));
        uint solidBlockedId = engine.RegisterWhistle(new Vector3(100.5f, 50.5f, 20.5f), 0.08f, 32.0f, 0.30f, Vector3.UnitY);

        // 4. Water-flooded throat at (140, 50, 20)
        BuildSealedBulkheadCavern(world, 140, 50, 20, MaterialId.RockBasalt);
        world.SetVoxel(140, 50, 20, Voxel.CreateFluid(MaterialId.LiquidWater, 290, 255));
        uint floodedId = engine.RegisterWhistle(new Vector3(140.5f, 50.5f, 20.5f), 0.08f, 32.0f, 0.30f, Vector3.UnitY);

        Assert.Equal(4, engine.InjectPressureSurgeAll(3500.0f));
        BarometricWhistleSnapshotFrame snap = engine.Step(10UL, world);

        Assert.True(engine.TryGetWhistle(sealedId, out BarometricWhistleNode sealedNode));
        Assert.True(engine.TryGetWhistle(openId, out BarometricWhistleNode openNode));
        Assert.True(engine.TryGetWhistle(solidBlockedId, out BarometricWhistleNode solidBlockedNode));
        Assert.True(engine.TryGetWhistle(floodedId, out BarometricWhistleNode floodedNode));

        // Bulkhead seal boosts enclosure quality & Bernoulli draft velocity over unsealed open air
        Assert.False(sealedNode.IsThroatObstructed);
        Assert.True(sealedNode.NearbySolidCount >= 90);
        Assert.True(sealedNode.NearbyAirCount >= 20);
        Assert.True(sealedNode.EnclosureSeal01 > openNode.EnclosureSeal01 + 0.35f,
            $"Expected sealed bulkhead ({sealedNode.EnclosureSeal01:F3}) >> open air ({openNode.EnclosureSeal01:F3}).");
        Assert.True(sealedNode.DraftVelocityMps > openNode.DraftVelocityMps * 1.4f,
            $"Expected sealed draft ({sealedNode.DraftVelocityMps:F2}) > open air ({openNode.DraftVelocityMps:F2}).");
        Assert.True(sealedNode.ToneIntensityDb > openNode.ToneIntensityDb);

        // Both solid-plugged and water-flooded throats are silenced and emit zero shockwaves
        Assert.True(solidBlockedNode.IsThroatObstructed);
        Assert.Equal(0.0f, solidBlockedNode.DraftVelocityMps);
        Assert.Equal(0.0f, solidBlockedNode.VolumetricFlowM3s);
        Assert.Equal(0.0f, solidBlockedNode.ToneIntensityDb);
        Assert.Equal(0.0f, solidBlockedNode.AcousticPowerWatts);

        Assert.True(floodedNode.IsThroatObstructed);
        Assert.Equal(0.0f, floodedNode.DraftVelocityMps);
        Assert.Equal(0.0f, floodedNode.VolumetricFlowM3s);
        Assert.Equal(0.0f, floodedNode.ToneIntensityDb);
        Assert.Equal(0.0f, floodedNode.AcousticPowerWatts);

        Assert.Equal(2, snap.ObstructedCount);
        Assert.Equal(0UL, solidBlockedNode.LastEmitTick);
        Assert.Equal(0UL, floodedNode.LastEmitTick);

        // Unblocking the solid plug restores acoustic airflow on the next surge
        world.SetVoxel(100, 50, 20, Voxel.Air);
        world.SetVoxel(100, 51, 20, Voxel.Air);
        engine.InjectPressureSurge(solidBlockedId, 3500.0f);
        engine.Step(11UL, world);
        Assert.True(engine.TryGetWhistle(solidBlockedId, out BarometricWhistleNode clearedNode));
        Assert.False(clearedNode.IsThroatObstructed);
        Assert.True(clearedNode.DraftVelocityMps > 15.0f);
        Assert.True(clearedNode.ToneIntensityDb > 70.0f);
    }

    [Fact]
    public void AtmosphericWeatherAndTectonicSeismicCoupling_PumpsPrecursorDraftsAndStormAlerts()
    {
        // Part A: AtmosphericWeatherEngine & DfAtmosphericWeatherEngine storm front coupling
        var weather = new AtmosphericWeatherEngine(dimX: 16, dimY: 8, dimZ: 16);
        var dfWeather = new DfAtmosphericWeatherEngine(width: 16, length: 16);
        var weatherEngine = new BarometricCavernWhistleEngine();

        Vector3 stormSite = new(0.5f, 20.0f, 0.5f);
        uint stormWhistleId = weatherEngine.RegisterWhistle(stormSite, orificeAreaM2: 0.08f, cavernVolumeM3: 48.0f, neckLengthM: 0.30f, orificeNormal: Vector3.UnitX);

        // Inject a severe barometric trough + headwind + precipitation at the center cell (8, 0, 8)
        weather.InjectLowPressureFront(centerX: 8, centerZ: 8, pressureDropHPa: 26.0f, moistureBoost: 0.55f);
        ref AtmosphericCellState cell = ref weather.GetCell(8, 0, 8);
        cell.WindVelocity = new Vector3(24.0f, 0.0f, 0.0f);
        cell.PrecipitationRateMmHr = 30.0f;

        ref DfAtmosphericCell dfCell = ref dfWeather.GetCell(8, 8);
        dfCell.Precipitation = DfPrecipitationType.Rain;
        dfCell.PrecipitationIntensity = 0.85f;
        dfCell.WindSpeedX = 18.0f;

        BarometricWhistleSnapshotFrame stormSnap = weatherEngine.Step(1UL, weather: weather, dfWeather: dfWeather);
        Assert.True(weatherEngine.TryGetWhistle(stormWhistleId, out BarometricWhistleNode stormNode));
        Assert.True(stormNode.ExternalPressurePa < BarometricCavernWhistleEngine.StandardAtmosphericPressurePa - 1500.0f,
            $"Expected low-pressure front drop, got ExternalPressurePa={stormNode.ExternalPressurePa}.");
        Assert.True(stormNode.StormWarning01 >= 0.70f, $"Expected high storm warning, got {stormNode.StormWarning01}.");
        Assert.True(stormNode.AlertLevel >= BarometricAlertLevel.StormFront);
        Assert.True(stormSnap.StormAlertCount >= 1);
        Assert.True(MathF.Abs(stormNode.DraftVelocityMps) > 10.0f);

        // Part B: TectonicSeismicGridEngine crustal compression & ground-piston pumping
        var world = new VoxelWorld();
        var seismic = new TectonicSeismicGridEngine(
            gridSize: TectonicSeismicGridEngine.GridSize32,
            cellSizeMeters: TectonicSeismicGridEngine.DefaultCellSizeMeters,
            gridOriginWorld: Vector3.Zero);
        var seismicWhistles = new BarometricCavernWhistleEngine();

        Vector3 epicenter = new(8.5f, 50.5f, 8.5f);
        Vector3 distant = new(220.5f, 50.5f, 220.5f);
        BuildSealedBulkheadCavern(world, 8, 50, 8, MaterialId.RockGranite);
        BuildSealedBulkheadCavern(world, 220, 50, 220, MaterialId.RockGranite);

        uint nearId = seismicWhistles.RegisterWhistle(epicenter, 0.08f, 36.0f, 0.30f, Vector3.UnitY);
        uint farId = seismicWhistles.RegisterWhistle(distant, 0.08f, 36.0f, 0.30f, Vector3.UnitY);

        seismic.InjectCrustalImpulse(epicenter, energyJoules: 3.0e9f, tick: 1UL);

        float peakNearPrecursor = 0.0f;
        float peakNearDraftAbs = 0.0f;
        int maxSeismicAlertCount = 0;
        bool sawSeismicAlertTier = false;

        for (ulong t = 1; t <= 45; t++)
        {
            seismic.Tick(t, world, enableCaveInCoupling: false);
            BarometricWhistleSnapshotFrame frame = seismicWhistles.Step(t, world, seismicGrid: seismic);

            Assert.True(seismicWhistles.TryGetWhistle(nearId, out BarometricWhistleNode nearNode));
            Assert.True(seismicWhistles.TryGetWhistle(farId, out BarometricWhistleNode farNode));

            if (t == 1)
            {
                Assert.Equal(0.0f, farNode.SeismicPrecursor01);
            }

            if (nearNode.SeismicPrecursor01 > peakNearPrecursor) peakNearPrecursor = nearNode.SeismicPrecursor01;
            if (MathF.Abs(nearNode.DraftVelocityMps) > peakNearDraftAbs) peakNearDraftAbs = MathF.Abs(nearNode.DraftVelocityMps);
            if (frame.SeismicAlertCount > maxSeismicAlertCount) maxSeismicAlertCount = frame.SeismicAlertCount;
            if (nearNode.AlertLevel == BarometricAlertLevel.SeismicPrecursor) sawSeismicAlertTier = true;
        }

        Assert.True(peakNearPrecursor >= 0.35f, $"Expected seismic precursor >= 0.35, got {peakNearPrecursor}.");
        Assert.True(peakNearDraftAbs > 1.0f, $"Expected seismic piston draft > 1.0 m/s, got {peakNearDraftAbs}.");
        Assert.True(maxSeismicAlertCount >= 1);
        Assert.True(sawSeismicAlertTier);
    }

    [Fact]
    public void CausalFluxBus_EmitsKineticShockwavesOnLoudWhistle_AndSamplesSeismicStrainAndHydrologyPressure()
    {
        var fluxBus = new CausalFluxBus();
        var engine = new BarometricCavernWhistleEngine();
        engine.AttachFluxBus(fluxBus);

        Vector3 posA = new(10.0f, 30.0f, 10.0f);
        Vector3 posB = new(120.0f, 30.0f, 120.0f);
        uint idA = engine.RegisterWhistle(posA, orificeAreaM2: 0.08f, cavernVolumeM3: 16.0f, neckLengthM: 0.25f);
        uint idB = engine.RegisterWhistle(posB, orificeAreaM2: 0.08f, cavernVolumeM3: 16.0f, neckLengthM: 0.25f);

        // 1. Sample CausalFluxKind.SeismicStrain at posA and CausalFluxKind.HydrologyPressure at posB
        fluxBus.Emit(CausalFluxQuantum.Create(posA, magnitude: 1.5f, radiusMeters: 16.0f, emittedTick: 1UL, CausalFluxKind.SeismicStrain));
        fluxBus.Emit(CausalFluxQuantum.Create(posB, magnitude: 1.8f, radiusMeters: 16.0f, emittedTick: 1UL, CausalFluxKind.HydrologyPressure));

        engine.Step(1UL);
        Assert.True(engine.TryGetWhistle(idA, out BarometricWhistleNode nodeA));
        Assert.True(engine.TryGetWhistle(idB, out BarometricWhistleNode nodeB));

        Assert.True(nodeA.SeismicPrecursor01 >= 0.50f, $"Expected SeismicStrain bus sample to drive SeismicPrecursor01, got {nodeA.SeismicPrecursor01}.");
        Assert.True(nodeA.PressureDeltaPa < -500.0f, $"Expected internal seismic pumping overpressure, got {nodeA.PressureDeltaPa} Pa.");
        Assert.True(nodeA.DraftVelocityMps < -10.0f);

        Assert.Equal(0.0f, nodeB.SeismicPrecursor01);
        Assert.True(nodeB.PressureDeltaPa < -1000.0f, $"Expected HydrologyPressure overpressure, got {nodeB.PressureDeltaPa} Pa.");
        Assert.True(nodeB.DraftVelocityMps < -10.0f);

        // 2. Loud whistle emits CausalFluxKind.KineticShockwave with 6-tick cooldown
        ulong shockwavesAfterBusPumping = engine.LatestSnapshot.TotalShockwavesEmitted;
        Assert.Equal(2UL, shockwavesAfterBusPumping);

        fluxBus.Clear();
        engine.ResetAcousticState();
        Assert.True(engine.InjectPressureSurge(idA, 3200.0f));

        BarometricWhistleSnapshotFrame emitTick1 = engine.Step(10UL);
        Assert.True(engine.TryGetWhistle(idA, out BarometricWhistleNode loudNode1));
        Assert.True(loudNode1.ToneIntensityDb >= BarometricCavernWhistleEngine.ShockwaveEmitThresholdDb);
        Assert.Equal(shockwavesAfterBusPumping + 1UL, emitTick1.TotalShockwavesEmitted);
        Assert.Equal(10UL, loudNode1.LastEmitTick);
        Assert.True(fluxBus.Sample(posA, CausalFluxKind.KineticShockwave, 10UL) > 0.0f);

        Span<CausalFluxQuantum> recent = stackalloc CausalFluxQuantum[8];
        int recentCount = fluxBus.CopyRecent(recent);
        Assert.Equal(1, recentCount);
        Assert.Equal(CausalFluxKind.KineticShockwave, recent[0].Kind);
        Assert.Equal((byte)14, recent[0].SourcePillarId);

        // Cooldown prevents re-emit during ticks 11..15, then allows second emission on tick 16
        for (ulong t = 11; t <= 15; t++)
        {
            BarometricWhistleSnapshotFrame cooldownFrame = engine.Step(t);
            Assert.Equal(shockwavesAfterBusPumping + 1UL, cooldownFrame.TotalShockwavesEmitted);
        }

        engine.InjectPressureSurge(idA, 3200.0f);
        BarometricWhistleSnapshotFrame emitTick2 = engine.Step(16UL);
        Assert.Equal(shockwavesAfterBusPumping + 2UL, emitTick2.TotalShockwavesEmitted);
        Assert.True(engine.TryGetWhistle(idA, out BarometricWhistleNode loudNode2));
        Assert.Equal(16UL, loudNode2.LastEmitTick);
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorldSeismicFluxBusAndSnapshotReadback_ZeroHeapAllocationAndZeroNaNs()
    {
        var world = new VoxelWorld();
        var seismic = new TectonicSeismicGridEngine(
            gridSize: TectonicSeismicGridEngine.GridSize32,
            cellSizeMeters: TectonicSeismicGridEngine.DefaultCellSizeMeters,
            gridOriginWorld: Vector3.Zero);
        var weather = new AtmosphericWeatherEngine(dimX: 16, dimY: 8, dimZ: 16);
        var dfWeather = new DfAtmosphericWeatherEngine(width: 16, length: 16);
        var fluxBus = new CausalFluxBus();
        var engine = new BarometricCavernWhistleEngine();
        engine.AttachFluxBus(fluxBus);

        Vector3 cavernA = new(16.5f, 50.5f, 16.5f);
        Vector3 cavernB = new(48.5f, 50.5f, 48.5f);
        BuildSealedBulkheadCavern(world, 16, 50, 16, MaterialId.RockBasalt);
        BuildSealedBulkheadCavern(world, 48, 50, 48, MaterialId.RockGranite);

        uint idA = engine.RegisterWhistle(cavernA, orificeAreaM2: 0.065f, cavernVolumeM3: 24.0f, neckLengthM: 0.30f, orificeNormal: Vector3.UnitY);
        uint idB = engine.RegisterWhistle(cavernB, orificeAreaM2: 0.095f, cavernVolumeM3: 64.0f, neckLengthM: 0.45f, orificeNormal: Vector3.UnitY);

        Span<BarometricWhistleNode> nodeCopy = stackalloc BarometricWhistleNode[BarometricCavernWhistleEngine.MaxWhistles];
        Span<CausalFluxQuantum> fluxCopy = stackalloc CausalFluxQuantum[16];

        // Warm-up through all coupled subsystems and snapshot buffers
        seismic.InjectCrustalImpulse(cavernA, 1.8e9f, 1UL);
        weather.InjectLowPressureFront(9, 9, 14.0f, 0.35f);
        engine.InjectPressureSurgeAll(2600.0f);

        for (ulong t = 1; t <= 120; t++)
        {
            weather.StepSimulation();
            dfWeather.Step();
            seismic.Tick(t, world, enableCaveInCoupling: false);
            _ = engine.Step(t, world, weather, dfWeather, seismic, fluxBus);
            _ = engine.TryGetWhistle(idA, out _);
            _ = engine.TryGetWhistle(idB, out _);
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyNodesTo(nodeCopy);
            _ = fluxBus.Sample(cavernA, CausalFluxKind.KineticShockwave, t);
            _ = fluxBus.CopyRecent(fluxCopy);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 1120; t++)
        {
            if ((t % 120UL) == 0UL)
            {
                seismic.InjectCrustalImpulse(cavernA, 1.5e9f, t);
                engine.InjectPressureSurgeAll(2800.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(cavernB, 1.2f, 20.0f, t, CausalFluxKind.HydrologyPressure));
                fluxBus.Emit(CausalFluxQuantum.Create(cavernA, 0.9f, 20.0f, t, CausalFluxKind.SeismicStrain));
            }

            weather.StepSimulation();
            dfWeather.Step();
            seismic.Tick(t, world, enableCaveInCoupling: false);
            BarometricWhistleSnapshotFrame snap = engine.Step(t, world, weather, dfWeather, seismic, fluxBus);

            BarometricWhistleSnapshotBuffer buf = engine.SnapshotBuffer.Current;
            Assert.True(buf.Initialized);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(buf.Summary.MicroTickIndex == t);
            Assert.True(buf.NodeCount == 2);
            Assert.True(snap.ActiveWhistleCount == 2);
            Assert.True(snap.TotalShockwavesEmitted > 0UL);

            Assert.True(float.IsFinite(snap.PeakToneIntensityDb));
            Assert.True(float.IsFinite(snap.MeanHelmholtzFreqHz));
            Assert.True(float.IsFinite(snap.PeakPressureDeltaPa));
            Assert.True(float.IsFinite(snap.PeakDraftVelocityMps));
            Assert.True(float.IsFinite(snap.MeanEnclosureSeal01));
            Assert.True(float.IsFinite(snap.PeakStormWarning01));
            Assert.True(float.IsFinite(snap.PeakSeismicPrecursor01));

            int copied = engine.CopyNodesTo(nodeCopy);
            Assert.True(copied == 2);

            for (int i = 0; i < copied; i++)
            {
                ref readonly BarometricWhistleNode n = ref nodeCopy[i];
                Assert.True(float.IsFinite(n.ExternalPressurePa));
                Assert.True(float.IsFinite(n.CavernPressurePa));
                Assert.True(float.IsFinite(n.PressureDeltaPa));
                Assert.True(float.IsFinite(n.DraftVelocityMps));
                Assert.True(float.IsFinite(n.VolumetricFlowM3s));
                Assert.True(float.IsFinite(n.HelmholtzFreqHz));
                Assert.True(float.IsFinite(n.StrouhalSheddingHz));
                Assert.True(float.IsFinite(n.ResonanceMatch01));
                Assert.True(float.IsFinite(n.ToneIntensityDb));
                Assert.True(float.IsFinite(n.AcousticPowerWatts));
                Assert.True(float.IsFinite(n.EnclosureSeal01));
                Assert.True(float.IsFinite(n.StormWarning01));
                Assert.True(float.IsFinite(n.SeismicPrecursor01));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
