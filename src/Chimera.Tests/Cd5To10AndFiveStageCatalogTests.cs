namespace Chimera.Tests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Core.Simulation;
using Xunit;

public class Cd5To10AndFiveStageCatalogTests
{
    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "Chimera.sln")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new DirectoryNotFoundException("Could not locate Chimera.sln from AppContext.BaseDirectory.");
    }

    // -------------------------------------------------------------------------
    // 1. PickpocketAndJailEngine (CD-5 / CD-6)
    // -------------------------------------------------------------------------

    [Fact]
    public void PickpocketAndJail_FullCaptureCarryJailAndEscapeLifecycle()
    {
        var engine = new PickpocketAndJailEngine();

        int idx = engine.RegisterPickpocketTheft(101UL, new Vector3(10f, 0f, 10f), 40f);
        Assert.Equal(0, idx);
        Assert.Equal(CriminalCaptureState.Free, engine.Criminals[idx].State);

        // Cannot hogtie from too far away
        Assert.False(engine.TryHogtie(idx, 3.0f));
        // Cannot lift before hogtying
        Assert.False(engine.TryLiftToShoulder(idx, out _));

        // Hogtie within 2.5m
        Assert.True(engine.TryHogtie(idx, 1.8f));
        Assert.Equal(CriminalCaptureState.Hogtied, engine.Criminals[idx].State);
        Assert.Equal(1.0f, engine.Criminals[idx].RopeIntegrity01, 4);

        // Lift to shoulder adds 72kg burden
        Assert.True(engine.TryLiftToShoulder(idx, out float burdenKg));
        Assert.Equal(72.0f, burdenKg, 3);
        Assert.Equal(CriminalCaptureState.Carried, engine.Criminals[idx].State);

        // Lock in voxel jail yields 2.5 * stolenGold + 25
        var jailCenter = new Vector3(2f, 1f, 3f);
        Assert.True(engine.TryLockInVoxelJail(idx, jailCenter, 2.0f, out float bounty));
        Assert.Equal(125.0f, bounty, 3);
        Assert.Equal(CriminalCaptureState.Jailed, engine.Criminals[idx].State);
        Assert.Equal(jailCenter, engine.Criminals[idx].Position);

        // Digging progresses while jail walls intact
        engine.Step(0.05f, jailWallsIntact: true);
        Assert.True(engine.Criminals[idx].EscapeDigProgress01 > 0f);
        Assert.Equal(CriminalCaptureState.Jailed, engine.Criminals[idx].State);

        // Breached jail walls immediately free jailed criminal
        engine.Step(0.05f, jailWallsIntact: false);
        Assert.Equal(CriminalCaptureState.Free, engine.Criminals[idx].State);
    }

    [Fact]
    public void PickpocketAndJail_RopeDegradesAndRegistryCapacityCapped()
    {
        var engine = new PickpocketAndJailEngine();
        for (int i = 0; i < PickpocketAndJailEngine.MaxCriminals; i++)
        {
            Assert.Equal(i, engine.RegisterPickpocketTheft((ulong)(i + 1), Vector3.Zero, 10f));
        }
        Assert.Equal(-1, engine.RegisterPickpocketTheft(999UL, Vector3.Zero, 10f));

        Assert.True(engine.TryHogtie(0, 1.0f));
        for (int tick = 0; tick < 2000; tick++)
        {
            engine.Step(0.05f, jailWallsIntact: true);
        }
        Assert.Equal(CriminalCaptureState.Free, engine.Criminals[0].State);
        Assert.Equal(0.0f, engine.Criminals[0].RopeIntegrity01, 4);
    }

    [Fact]
    public void PickpocketAndJail_Step_ZeroByteGcSteadyState()
    {
        var engine = new PickpocketAndJailEngine();
        int idx0 = engine.RegisterPickpocketTheft(1UL, Vector3.Zero, 20f);
        int idx1 = engine.RegisterPickpocketTheft(2UL, Vector3.One, 30f);
        engine.TryHogtie(idx0, 1.0f);
        engine.TryHogtie(idx1, 1.0f);
        engine.TryLockInVoxelJail(idx1, Vector3.UnitY, 2.0f, out _);

        // Warmup
        engine.Step(1f / 60f, jailWallsIntact: true);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            engine.Step(1f / 60f, jailWallsIntact: true);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
    }

    // -------------------------------------------------------------------------
    // 2. AllometricWyvernState (CD-7)
    // -------------------------------------------------------------------------

    [Fact]
    public void AllometricWyvern_KleiberScalingAndRideabilityProgression()
    {
        var wyvern = AllometricWyvernState.CreateHatchling();
        Assert.Equal(4.5f, wyvern.BiomassKg, 4);
        Assert.Equal(WyvernGrowthStage.Hatchling, wyvern.Stage);
        Assert.Equal(0.0f, wyvern.SaddleCapacityKg, 4);
        Assert.False(wyvern.CanCarryRider(75f));

        // Non-positive feed is ignored
        wyvern.FeedBiomass(-10f);
        Assert.Equal(4.5f, wyvern.BiomassKg, 4);

        // Feed into Juvenile [35, 140)
        wyvern.FeedBiomass(100f); // +45 => 49.5 kg
        Assert.Equal(WyvernGrowthStage.Juvenile, wyvern.Stage);
        Assert.Equal(0.0f, wyvern.SaddleCapacityKg, 4);

        // Feed into SubAdult [140, 280)
        wyvern.FeedBiomass(300f); // +135 => 184.5 kg
        Assert.Equal(WyvernGrowthStage.SubAdult, wyvern.Stage);
        Assert.False(wyvern.CanCarryRider(75f));

        // Feed into RideableDragon (>= 280)
        wyvern.FeedBiomass(300f); // +135 => 319.5 kg
        Assert.Equal(WyvernGrowthStage.RideableDragon, wyvern.Stage);
        float expectedKleiber = MathF.Pow(wyvern.BiomassKg, 0.75f);
        Assert.Equal(95.0f * expectedKleiber, wyvern.LiftThrustNewtons, 2);
        Assert.Equal(18.0f * expectedKleiber, wyvern.BreathThermalEnergyKj, 2);
        Assert.Equal(wyvern.BiomassKg * 0.28f, wyvern.SaddleCapacityKg, 3);
        Assert.True(wyvern.CanCarryRider(75f));
        Assert.False(wyvern.CanCarryRider(wyvern.SaddleCapacityKg + 1f));

        // Upper clamp at 2400 kg
        wyvern.FeedBiomass(10000f);
        Assert.Equal(2400.0f, wyvern.BiomassKg, 3);
    }

    [Fact]
    public void AllometricWyvern_ZeroByteGcSteadyState()
    {
        var wyvern = AllometricWyvernState.CreateHatchling();
        wyvern.FeedBiomass(500f);
        _ = wyvern.CanCarryRider(70f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            wyvern.FeedBiomass(0.1f);
            AllometricWyvernState.RecalculateAllometry(ref wyvern);
            _ = wyvern.CanCarryRider(70f);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
    }

    // -------------------------------------------------------------------------
    // 3. PressurizedSubmarineState & SkyStoneAirshipState (CD-8 / CD-10)
    // -------------------------------------------------------------------------

    [Fact]
    public void SubmarineAndAirship_BallastCrushAndShutterLockBehavior()
    {
        var sub = new PressurizedSubmarineState
        {
            DepthMeters = 0f,
            BallastFill01 = 0f,
            HullYieldKpa = 500f,
            InternalPressureKpa = 101.325f,
            IsHullCrushed = false
        };

        // Diving with full ballast increases depth and triggers crush once diff > 500 kPa (~50m)
        for (int i = 0; i < 600; i++)
        {
            sub.Step(0.05f, targetBallast01: 1.0f);
        }
        Assert.True(sub.DepthMeters > 50f);
        Assert.True(sub.IsHullCrushed);

        var airship = new SkyStoneAirshipState
        {
            AltitudeMeters = 0f,
            SkyStoneShutter01 = 0f,
            TargetLockAltitudeM = 120f,
            ForwardSpeedMs = 0f
        };

        for (int i = 0; i < 300; i++)
        {
            airship.Step(0.05f, shutter01: 1.0f, sailTrim01: 1.0f, windSpeedMs: 20f);
        }
        Assert.InRange(airship.AltitudeMeters, 118f, 121f);
        Assert.Equal(17.0f, airship.ForwardSpeedMs, 3);

        // Closing shutter descends
        float peakAlt = airship.AltitudeMeters;
        for (int i = 0; i < 60; i++)
        {
            airship.Step(0.05f, shutter01: 0.0f, sailTrim01: 0.5f, windSpeedMs: 20f);
        }
        Assert.True(airship.AltitudeMeters < peakAlt);
        Assert.Equal(8.5f, airship.ForwardSpeedMs, 3);
    }

    [Fact]
    public void SubmarineAndAirship_Step_ZeroByteGcSteadyState()
    {
        var sub = new PressurizedSubmarineState { HullYieldKpa = 1200f, InternalPressureKpa = 101.325f };
        var airship = new SkyStoneAirshipState { TargetLockAltitudeM = 100f };

        sub.Step(1f / 60f, 0.5f);
        airship.Step(1f / 60f, 0.5f, 0.5f, 12f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            sub.Step(1f / 60f, 0.6f);
            airship.Step(1f / 60f, 0.8f, 0.7f, 15f);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
    }

    // -------------------------------------------------------------------------
    // 4. SpectralOceanField.SampleShoalingAndSolitonWave
    // -------------------------------------------------------------------------

    [Fact]
    public void SpectralOcean_ShoalingFoamAndDeepTrenchSolitonWave()
    {
        // Shallow bathymetry (<2.5m) boosts foam relative to deeper water (20m)
        var shallow = SpectralOceanField.SampleShoalingAndSolitonWave(
            worldX: 12f, worldZ: 8f, simTimeSeconds: 5.0, windSpeedMs: 8f,
            waterDepthMeters: 0.5f, openFetchMeters: 500f,
            solitonCenterX: 0f, solitonPhaseSpeedMs: 10f, solitonAmplitudeM: 5f);

        var midDepth = SpectralOceanField.SampleShoalingAndSolitonWave(
            worldX: 12f, worldZ: 8f, simTimeSeconds: 5.0, windSpeedMs: 8f,
            waterDepthMeters: 20.0f, openFetchMeters: 500f,
            solitonCenterX: 0f, solitonPhaseSpeedMs: 10f, solitonAmplitudeM: 5f);

        Assert.True(shallow.JacobianFoam > midDepth.JacobianFoam);

        // Deep trench (>40m) activates KdV sech^2 soliton swell centered at center + speed * t = 50m
        var crest = SpectralOceanField.SampleShoalingAndSolitonWave(
            worldX: 50f, worldZ: 8f, simTimeSeconds: 5.0, windSpeedMs: 8f,
            waterDepthMeters: 80.0f, openFetchMeters: 500f,
            solitonCenterX: 0f, solitonPhaseSpeedMs: 10f, solitonAmplitudeM: 6.0f);

        var farFlank = SpectralOceanField.SampleShoalingAndSolitonWave(
            worldX: 250f, worldZ: 8f, simTimeSeconds: 5.0, windSpeedMs: 8f,
            waterDepthMeters: 80.0f, openFetchMeters: 500f,
            solitonCenterX: 0f, solitonPhaseSpeedMs: 10f, solitonAmplitudeM: 6.0f);

        var noSoliton = SpectralOceanField.SampleShoalingAndSolitonWave(
            worldX: 50f, worldZ: 8f, simTimeSeconds: 5.0, windSpeedMs: 8f,
            waterDepthMeters: 80.0f, openFetchMeters: 500f,
            solitonCenterX: 0f, solitonPhaseSpeedMs: 10f, solitonAmplitudeM: 0.0f);

        Assert.Equal(noSoliton.HeightOffsetMeters + 6.0f, crest.HeightOffsetMeters, 3);
        Assert.Equal(noSoliton.EffectiveAmplitudeMeters + 6.0f, crest.EffectiveAmplitudeMeters, 3);
        Assert.True(crest.HeightOffsetMeters > farFlank.HeightOffsetMeters + 5.0f);
    }

    [Fact]
    public void SpectralOcean_SampleShoalingAndSolitonWave_ZeroByteGcSteadyState()
    {
        _ = SpectralOceanField.SampleShoalingAndSolitonWave(10f, 10f, 1.0, 12f, 80f, 1000f, 0f, 10f, 5f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            _ = SpectralOceanField.SampleShoalingAndSolitonWave(10f + i * 0.1f, 10f, 1.0 + i * 0.01, 12f, 80f, 1000f, 0f, 10f, 5f);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
    }

    // -------------------------------------------------------------------------
    // 5. FiveStageCreaturePipeline
    // -------------------------------------------------------------------------

    [Fact]
    public void FiveStagePipeline_All16SpeciesPassAndStageGatesEnforced()
    {
        var allSpecies = Enum.GetValues<Stage5QueueSpecies>();
        Assert.Equal(16, allSpecies.Length);
        Assert.Equal(16, FiveStageCreaturePipeline.AllTemplates.Length);

        foreach (var species in allSpecies)
        {
            var specimen = FiveStageCreaturePipeline.BuildCompleteStage5Specimen(species, refinementPass: 2);
            var report = specimen.LastRefinementReport;

            Assert.Equal(CreatureCreationStage.Stage5IterativeRefinementQueue, specimen.CurrentStage);
            Assert.True(report.PassedChecklist, $"{species} failed checklist");
            Assert.True(report.LocomotionVerifiedBeforeSensory, $"{species} missed locomotion gate");
            Assert.True(report.DistalDigitBoneCount >= 6, $"{species} missing distal digits");
            Assert.True(report.BoneCount >= 13, $"{species} missing bones");
            Assert.True(report.TendonCount >= 8, $"{species} missing tendons");
            Assert.True(report.VoxelCount > 0, $"{species} has no voxels");
            Assert.True(report.DerivedMassKg > 0f, $"{species} has zero derived mass");

            Assert.True(FiveStageCreaturePipeline.TryResolveSpecies(species.ToString(), out var byName));
            Assert.Equal(species, byName);
            Assert.True(FiveStageCreaturePipeline.TryResolveSpecies(specimen.AssetId, out var byId));
            Assert.Equal(species, byId);
        }

        // Stage gate enforcement: cannot skip Stage 2 locomotion before Stage 3 sensory
        var s1 = FiveStageCreaturePipeline.BuildStage1SkeletonAndVoxelBase(Stage5QueueSpecies.Wolf);
        Assert.Throws<InvalidOperationException>(() => FiveStageCreaturePipeline.AddStage3SensoryDetails(s1));

        // Cannot skip Stage 3 before Stage 4
        FiveStageCreaturePipeline.VerifyStage2BodyPartsAndLocomotion(s1);
        Assert.Throws<InvalidOperationException>(() => FiveStageCreaturePipeline.JoinLimbsAndFineSculptStage4(s1));

        // Cannot skip Stage 4 before Stage 5
        FiveStageCreaturePipeline.AddStage3SensoryDetails(s1);
        Assert.Throws<InvalidOperationException>(() => FiveStageCreaturePipeline.RunStage5RefinementPass(s1));
    }

    [Fact]
    public void FiveStagePipeline_EvaluateLocomotionAndResolve_ZeroByteGcSteadyState()
    {
        var specimen = FiveStageCreaturePipeline.BuildStage1SkeletonAndVoxelBase(Stage5QueueSpecies.AllometricWyvern);
        ReadOnlySpan<TendonConnectorDef> tendons = specimen.Tendons;

        // Warmup
        _ = FiveStageCreaturePipeline.EvaluateLocomotionStep0Alloc(LocomotionMode.WingedFlight, 2.1f, 410f, tendons, 0.25f);
        _ = FiveStageCreaturePipeline.TryResolveSpecies("cre_sky_highland_allometric_wyvern_v1", out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            var mode = (LocomotionMode)(i & 3);
            var m = FiveStageCreaturePipeline.EvaluateLocomotionStep0Alloc(mode, 2.1f, 410f, tendons, i * 0.016f);
            Assert.True(m.IsVerified);
            Assert.True(FiveStageCreaturePipeline.TryResolveSpecies("cre_sky_highland_allometric_wyvern_v1", out _));
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
    }

    // -------------------------------------------------------------------------
    // 6. P1AndCdAssetSculptor
    // -------------------------------------------------------------------------

    [Fact]
    public void P1AndCdAssetSculptor_All25AssetsSculptValidMicroVoxelsAndLookupWorks()
    {
        Assert.Equal(25, P1AndCdAssetSculptor.AllAssets.Length);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < P1AndCdAssetSculptor.AllAssets.Length; i++)
        {
            var spec = P1AndCdAssetSculptor.AllAssets[i];
            Assert.True(keys.Add(spec.Key), $"Duplicate asset key {spec.Key}");

            var voxels = spec.Builder();
            Assert.NotNull(voxels);
            Assert.NotEmpty(voxels);
            for (int v = 0; v < voxels.Length; v++)
            {
                Assert.True(voxels[v].Size.X > 0f && voxels[v].Size.Y > 0f && voxels[v].Size.Z > 0f);
            }

            Assert.Equal(i, P1AndCdAssetSculptor.GetAssetIndex(spec.Key.ToUpperInvariant()));
            Assert.True(P1AndCdAssetSculptor.TryGetAsset(spec.Key, out var found));
            Assert.Equal(spec.DisplayName, found.DisplayName);
        }

        Assert.Equal(-1, P1AndCdAssetSculptor.GetAssetIndex("non_existent_asset"));
        Assert.False(P1AndCdAssetSculptor.TryGetAsset("", out _));
    }

    [Fact]
    public void P1AndCdAssetSculptor_Lookups_ZeroByteGcSteadyState()
    {
        _ = P1AndCdAssetSculptor.GetAssetIndex("destructible_submarine");
        _ = P1AndCdAssetSculptor.TryGetAsset("allometric_wyvern", out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Assert.True(P1AndCdAssetSculptor.GetAssetIndex("destructible_submarine") >= 0);
            Assert.True(P1AndCdAssetSculptor.TryGetAsset("allometric_wyvern", out _));
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
    }

    // -------------------------------------------------------------------------
    // 7. Creature Forge .glb Rigs Existence Check
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("wolf.glb")]
    [InlineData("bear.glb")]
    [InlineData("firedrake.glb")]
    [InlineData("dwarf.glb")]
    [InlineData("goblin.glb")]
    public void CreatureForgeGlbRigs_All5ExpectedRigsExistAndAreNonEmpty(string fileName)
    {
        string repoRoot = FindRepoRoot();
        string fullPath = Path.Combine(
            repoRoot,
            "src",
            "Chimera.Presentation.Godot",
            "assets",
            "forge",
            "creatures",
            fileName);

        Assert.True(File.Exists(fullPath), $"Missing creature rig: {fullPath}");
        var info = new FileInfo(fullPath);
        Assert.True(info.Length > 0, $"Empty creature rig: {fullPath}");
    }
}
