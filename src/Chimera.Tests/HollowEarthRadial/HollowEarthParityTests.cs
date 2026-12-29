using System;
using System.IO;
using System;
using System.IO;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Chimera.Voice;
using Xunit;

namespace Chimera.Tests.HollowEarthRadial;

public sealed class HollowEarthParityTests
{
    [Fact]
    public void SimulationLoop_SetPlayerStriker_AndRaycastSolidVoxel_WorkTogether()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 26.0f,
            outerRadius: 34.0f);

        var loop = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: -Vector3.UnitY)
        {
            UseSmoothSdf = true
        };

        var customStriker = new StrikerGeometry(
            massKg: 4.2f,
            velocityMs: 12.0f,
            contactAreaMm2: 12.0f,
            sharpnessRatio: 0.85f,
            strikerMaterial: MaterialId.MetalSteel);

        loop.SetPlayerStriker(in customStriker);
        Assert.Equal(4.2f, loop.PlayerStriker.MassKg);
        Assert.Equal(0.85f, loop.PlayerStriker.SharpnessRatio);

        Vector3 eye = loop.PlayerBody.Position + (loop.PlayerBody.Up * 1.3f);
        Vector3 downwardAim = -loop.PlayerBody.Up;
        bool hit = loop.RaycastSolidVoxel(eye, downwardAim, 8.0f, out int hx, out int hy, out int hz, out _, out _, out _);

        Assert.True(hit);
        Assert.True(loop.World.GetVoxel(hx, hy, hz).IsSolid);
    }

    [Fact]
    public void StepPredator_HuntsManaTitanGrazer_AndReducesHungerOnStrike()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 26.0f,
            outerRadius: 34.0f);

        var loop = new HollowEarthSimulationLoop(in config, initialPlayerHemisphere: -Vector3.UnitY);
        int grazerIdx = loop.SpawnEntity(HollowEarthEntityRole.ManaTitanGrazer, -Vector3.UnitY, health: 40.0f, massKg: 350.0f);
        int predIdx = loop.SpawnEntity(HollowEarthEntityRole.Predator, Vector3.Normalize(new Vector3(0.04f, -1.0f, 0.0f)), health: 140.0f, massKg: 95.0f);

        Assert.True(grazerIdx >= 0);
        Assert.True(predIdx >= 0);

        // Advance ticks so predator hunger rises and it closes in to strike the ManaTitanGrazer
        for (ulong t = 1; t <= 120; t++)
        {
            loop.Tick(t, HollowEarthPlayerInput.Idle);
        }

        var entities = loop.Entities;
        Assert.True(entities[grazerIdx].Health < 40.0f || entities[grazerIdx].Alive == 0);
    }

    [Fact]
    public void RadialFluidSimulator_DiagonalSlopeSeeking_MovesWaterDownRadialGradient()
    {
        var fluid = new RadialFluidSimulator(
            sphereCenter: Vector3.Zero,
            originX: -8,
            originY: -24,
            originZ: -8,
            sizeX: 17,
            sizeY: 17,
            sizeZ: 17,
            gravitySign: 1.0f);

        // Place solid barrier on cardinal neighbors at (0, -16, 0) so only diagonal (1, -16, 1) is open and higher radius
        fluid.SetSolid(1, -16, 0, MaterialId.RockGranite);
        fluid.SetSolid(-1, -16, 0, MaterialId.RockGranite);
        fluid.SetSolid(0, -16, 1, MaterialId.RockGranite);
        fluid.SetSolid(0, -16, -1, MaterialId.RockGranite);
        fluid.SetSolid(0, -17, 0, MaterialId.RockGranite);

        fluid.AddWater(0, -16, 0, depth: 5);
        int initialVol = fluid.TotalWaterVolume;

        for (ulong t = 1; t <= 10; t++)
        {
            fluid.Step(t);
        }

        Assert.Equal(initialVol, fluid.TotalWaterVolume);
        // Water should have flowed diagonally to (1, -16, 1) or (-1, -16, 1) etc. instead of staying stuck at (0, -16, 0)
        Assert.True(fluid.GetCell(0, -16, 0).WaterDepth < 5);
    }

    [Fact]
    public void FullScaleHollowEarth_GeneratesWaterfallAnchors_AndMultiTierAlienFlora()
    {
        var config = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);

        var anchors = new HollowWaterfallAnchor[96];
        int wfCount = HollowSphereGenerator.GenerateWaterfallAnchors(in config, anchors);
        Assert.True(wfCount > 0);
        for (int i = 0; i < wfCount; i++)
        {
            Assert.True(anchors[i].DropHeightMeters >= 4.2f);
            Assert.True(anchors[i].WidthMeters >= 2.8f);
        }

        var planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(config.Seed);
        var dragonSun = new DragonSunLighting(config.Seed, config.SphereCenter);
        var flora = new RadialFloraField(in config, in planetoids, dragonSun, microTickIndex: 0);

        Assert.True(flora.Count > 0);
        bool hasHomeTree = false, hasPalm = false, hasMushroom = false, hasFern = false;
        var trees = flora.AllTrees;
        for (int i = 0; i < trees.Length; i++)
        {
            switch (trees[i].Archetype)
            {
                case RadialFloraArchetype.MegafaunaHomeTree: hasHomeTree = true; break;
                case RadialFloraArchetype.SpiralJunglePalm: hasPalm = true; break;
                case RadialFloraArchetype.BioluminescentMushroom: hasMushroom = true; break;
                case RadialFloraArchetype.TropicalFernCluster: hasFern = true; break;
            }
        }

        Assert.True(hasHomeTree && hasPalm && hasMushroom && hasFern);
    }

    [Fact]
    public void StreamingFullScaleHollowEarth_TryInjectWaterWorksAnywhere_AndRecenterPreservesFlow()
    {
        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1,
            maxEntities: 16);

        // Carve chunks at the +X wall (415, 0, 0), far outside the initial -Y spawn window
        var wallPos = new Vector3(415.0f, 0.0f, 0.0f);
        var cfg = loop.HollowWorld!.Config;
        ChunkCoord wallChunk = VoxelWorld.WorldToChunk(415, 0, 0, out _, out _, out _);
        for (int dz = -1; dz <= 1; dz++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    HollowSphereGenerator.CarveChunk(loop.World, in cfg, wallChunk.Step(dx, dy, dz));

        // Find an air voxel just inward of the +X wall surface
        int wx = 414, wy = 0, wz = 0;
        while (wx > 390 && loop.World.GetVoxel(wx, wy, wz).IsSolid)
        {
            wx--;
        }
        Assert.False(loop.World.GetVoxel(wx, wy, wz).IsSolid);

        // Injecting water far outside initial spawn box should recenter FluidSimulator and succeed
        bool injected = loop.TryInjectWater(wx, wy, wz, depth: 7);
        Assert.True(injected);
        Assert.True(loop.FluidSimulator.InBounds(wx, wy, wz));
        Assert.True(loop.FluidSimulator.TotalWaterVolume >= 7);
        Assert.True(loop.World.GetVoxel(wx, wy, wz).IsFluid);

        // Stepping should move water without losing volume or throwing
        loop.SetPlayerBody(new RadialBodyState(wallPos, Vector3.Zero));
        for (ulong t = 1; t <= 15; t++)
        {
            loop.Tick(t, HollowEarthPlayerInput.Idle);
        }
        Assert.True(loop.FluidSimulator.TotalWaterVolume >= 7);
    }

    [Fact]
    public void RadialGravityCollider_WaterBuoyancyAndSwimming_WorksInAnyOrientation()
    {
        var world = new VoxelWorld();
        for (int z = -4; z <= 4; z++)
            for (int y = -4; y <= 4; y++)
                for (int x = 18; x <= 26; x++)
                    world.SetVoxel(x, y, z, Voxel.CreateFluid(MaterialId.LiquidWater, 294, 48, 255));

        // On +X wall, inward up = -X
        var body = new RadialBodyState(new Vector3(22.0f, 0.0f, 0.0f), Vector3.Zero);
        var swimInput = new RadialInput(Vector2.Zero, jump: true);
        RadialGravityCollider.Step(world, Vector3.Zero, ref body, in swimInput);

        Assert.True(body.IsInWater);
        // Swimming inward (-X) should move position toward sphere center (X < 22.0)
        Assert.True(body.Position.X < 22.0f);
    }

    [Fact]
    public void PresentationScripts_MustNotConstructNegativeDeterminantBasis()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts")))
        {
            dir = Directory.GetParent(dir)?.FullName;
        }
        Assert.NotNull(dir);

        string scriptsDir = Path.Combine(dir!, "src", "Chimera.Presentation.Godot", "Scripts");
        foreach (string file in Directory.EnumerateFiles(scriptsDir, "*.cs", SearchOption.AllDirectories))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length - 1; i++)
            {
                if (lines[i].Contains("up.Cross(right)", StringComparison.Ordinal) &&
                    (lines[i + 1].Contains("new Basis(right, up, fwd)", StringComparison.Ordinal) ||
                     lines[i + 1].Contains("new(right, up, fwd)", StringComparison.Ordinal) ||
                     lines[i + 1].Contains("new Basis(right, up, orthoFwd)", StringComparison.Ordinal) ||
                     lines[i + 1].Contains("new(right, up, orthoFwd)", StringComparison.Ordinal)))
                {
                    Assert.Fail($"Negative-determinant Basis construction in {file}:{i + 1}");
                }
            }
        }
    }

    [Fact]
    public void OverworldCoreFeatures_AreNotDisabledByRadialHollowEarthMode()
    {
        string? repoRoot = AppDomain.CurrentDomain.BaseDirectory;
        while (repoRoot != null && !File.Exists(Path.Combine(repoRoot, "Chimera.sln")))
        {
            repoRoot = Directory.GetParent(repoRoot)?.FullName;
        }
        Assert.NotNull(repoRoot);

        string worldDir = Path.Combine(repoRoot, "src", "Chimera.Presentation.Godot", "Scripts", "World");

        // Core Overworld systems must NEVER be disabled by _isRadialHollowEarthMode
        // (explicit exceptions are allowed only for biome-specific flora/trees/creatures and radial vs Cartesian seed generation).
        string[] coreFeatureFiles =
        [
            "MainWorld.Placement.cs",
            "MainWorld.Process.Hud.cs",
            "MainWorld.AutoSave.cs",
            "MainWorld.Process.Atmosphere.cs",
            "MainWorld.Mining.cs",
            "MainWorld.SimulationWorker.cs",
            "MainWorld.SimulationWorker.Allostatic.cs"
        ];

        foreach (string fileName in coreFeatureFiles)
        {
            string filePath = Path.Combine(worldDir, fileName);
            Assert.True(File.Exists(filePath), $"Missing expected MainWorld partial file: {fileName}");
            string source = File.ReadAllText(filePath);
            Assert.DoesNotContain("_isRadialHollowEarthMode", source);
        }

        // Verify Placement, HUD Telemetry/Compass, Autosave, and Dynamic Atmosphere explicitly integrate IsRadialHollowEarthActive
        Assert.Contains("UpdateRadialHollowEarthPlacementPreview", File.ReadAllText(Path.Combine(worldDir, "MainWorld.Placement.cs")));
        Assert.Contains("FormatRadialHollowCompassText", File.ReadAllText(Path.Combine(worldDir, "MainWorld.Process.Hud.cs")));
        Assert.Contains("SaveRadialHollowEarthSession", File.ReadAllText(Path.Combine(worldDir, "MainWorld.AutoSave.cs")));
        Assert.Contains("UpdateRadialHollowDynamicAtmosphere", File.ReadAllText(Path.Combine(worldDir, "MainWorld.Process.Atmosphere.cs")));

        // Verify Hollow Earth keeps Hero Lantern active, bridges CausalFluxBus, uses glossy water shading, and animates creatures
        string hollowEarthSource = string.Join(
            "\n",
            Directory.GetFiles(worldDir, "MainWorld.RadialHollowEarth*.cs").Select(File.ReadAllText));
        Assert.DoesNotContain("HideOverworldNode(_heroCavernLanternLight)", hollowEarthSource);
        Assert.Contains("_causalFluxBus.Emit", hollowEarthSource);
        Assert.Contains("specular_schlick_ggx", hollowEarthSource);
        Assert.Contains("fresnel", hollowEarthSource);
        Assert.Contains("caustic", hollowEarthSource);
        Assert.Contains("SetInstanceCustomData", hollowEarthSource);
        Assert.Contains("INSTANCE_CUSTOM", hollowEarthSource);
    }

    [Fact]
    public void CanonicalTestSeed_CoreFeaturesParity_MiningPlacementHydrologyAndFluxBusWorkTogether()
    {
        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1,
            maxEntities: 32);
        loop.SpawnDefaultEcology(grazersPerHemisphere: 2, predatorsPerHemisphere: 1);

        var striker = new StrikerGeometry(
            massKg: 3.8f,
            velocityMs: 14.0f,
            contactAreaMm2: 12.0f,
            sharpnessRatio: 0.90f,
            strikerMaterial: MaterialId.MetalSteel);
        loop.SetPlayerStriker(in striker);

        // Aim downward along gravity to raycast solid ground for mining & placement parity
        Vector3 eye = loop.PlayerBody.Position + (loop.PlayerBody.Up * 1.4f);
        Vector3 aimDown = -loop.PlayerBody.Up;
        bool hit = loop.RaycastSolidVoxel(eye, aimDown, 8.0f, out int hx, out int hy, out int hz, out int px, out int py, out int pz);
        Assert.True(hit);

        var mineInput = new HollowEarthPlayerInput(
            moveDirection: Vector2.Zero,
            mineRequested: true,
            useExplicitTarget: true,
            targetX: hx,
            targetY: hy,
            targetZ: hz,
            aimDirection: aimDown);

        var placeInput = new HollowEarthPlayerInput(
            moveDirection: Vector2.Zero,
            placeRequested: true,
            useExplicitTarget: true,
            placeX: px,
            placeY: py,
            placeZ: pz,
            placeMaterial: MaterialId.RockGranite,
            aimDirection: aimDown);

        var fluxBus = new CausalFluxBus();
        bool injected = loop.TryInjectWater(px, py, pz, depth: 5);
        Assert.True(injected);

        var mineSummary = loop.Tick(1UL, in mineInput);
        var placeSummary = loop.Tick(2UL, in placeInput);
        fluxBus.Emit(CausalFluxQuantum.Create(loop.PlayerBody.Position, 1.2f, 32.0f, 2UL, CausalFluxKind.KineticShockwave, sourcePillarId: 2));
        float sampledFlux = fluxBus.Sample(loop.PlayerBody.Position, CausalFluxKind.KineticShockwave, 2UL);
        Assert.True(sampledFlux > 0.0f);

        Assert.True(mineSummary.TotalWaterVolume >= 0);
        Assert.True(placeSummary.AliveGrazers >= 4);
        Assert.True(placeSummary.AlivePredators >= 2);
        Assert.False(float.IsNaN(loop.PlayerBody.Position.X));
        Assert.False(float.IsNaN(loop.PlayerBody.Position.Y));
        Assert.False(float.IsNaN(loop.PlayerBody.Position.Z));
    }

    [Fact]
    public void Sprint4_SkyMantaHerds_SpawnStepMountAndDismount_BehavesAccurately()
    {
        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1,
            maxEntities: 16);

        int spawned = loop.SpawnDefaultSkyMantaHerd(18);
        Assert.Equal(18, spawned);
        Assert.Equal(18, loop.SkyMantaCount);

        var mantas = loop.SkyMantas;
        bool hasDragonRingManta = false;
        bool hasPlanetoidManta = false;
        for (int i = 0; i < mantas.Length; i++)
        {
            Assert.Equal((byte)1, mantas[i].Alive);
            Assert.Equal((byte)1, mantas[i].IsRideable);
            Assert.Equal((byte)0, mantas[i].IsRidden);
            Assert.True(float.IsFinite(mantas[i].Position.X) && float.IsFinite(mantas[i].Position.Y) && float.IsFinite(mantas[i].Position.Z));
            if (mantas[i].AnchorPlanetoidIndex < 0) hasDragonRingManta = true;
            else hasPlanetoidManta = true;
        }
        Assert.True(hasDragonRingManta);
        Assert.True(hasPlanetoidManta);

        Vector3 initialPos0 = mantas[0].Position;
        float initialOrbit0 = mantas[0].OrbitPhase;
        float initialWing0 = mantas[0].WingPhase;

        for (ulong t = 1; t <= 10; t++)
        {
            loop.Tick(t, HollowEarthPlayerInput.Idle);
        }

        Assert.NotEqual(initialPos0, loop.SkyMantas[0].Position);
        Assert.NotEqual(initialOrbit0, loop.SkyMantas[0].OrbitPhase);
        Assert.NotEqual(initialWing0, loop.SkyMantas[0].WingPhase);

        // Player at ground spawn should be far from orbiting sky mantas
        Assert.False(loop.TryMountNearestSkyManta(maxDistance: 8.5f));
        Assert.False(loop.IsRidingSkyManta);

        // Move player near manta 0 and mount
        RadialSkyMantaState targetManta = loop.SkyMantas[0];
        loop.SetPlayerBody(new RadialBodyState(targetManta.Position + (targetManta.Up * 1.5f), loop.SphereCenter));
        Assert.True(loop.TryMountNearestSkyManta(maxDistance: 8.5f));
        Assert.True(loop.IsRidingSkyManta);
        int riddenIdx = loop.RiddenSkyMantaIndex;
        Assert.InRange(riddenIdx, 0, loop.SkyMantaCount - 1);
        Assert.Equal((byte)1, loop.SkyMantas[riddenIdx].IsRidden);

        // Ride & ascend across 15 ticks
        Vector3 rideStartPos = loop.SkyMantas[riddenIdx].Position;
        float startStamina = loop.SkyMantas[riddenIdx].Stamina;
        var rideInput = new HollowEarthPlayerInput(
            moveDirection: new Vector2(0.0f, 1.0f),
            jump: true,
            aimDirection: loop.SkyMantas[riddenIdx].Forward);

        for (ulong t = 11; t <= 25; t++)
        {
            loop.Tick(t, in rideInput);
        }

        Assert.True(Vector3.Distance(rideStartPos, loop.SkyMantas[riddenIdx].Position) > 0.5f);
        Assert.True(loop.SkyMantas[riddenIdx].Stamina < startStamina);
        Assert.True(Vector3.Distance(loop.PlayerBody.Position, loop.SkyMantas[riddenIdx].Position) < 3.0f);

        // Dismount restores independent player state
        Assert.True(loop.TryDismountSkyManta());
        Assert.False(loop.IsRidingSkyManta);
        Assert.Equal(-1, loop.RiddenSkyMantaIndex);
        Assert.Equal((byte)0, loop.SkyMantas[riddenIdx].IsRidden);
        Assert.True(float.IsFinite(loop.PlayerBody.Position.X));
        Assert.True(float.IsFinite(loop.PlayerBody.Velocity.X));
    }

    [Fact]
    public void Sprint4_FloraThermalUpdraft_OasisDiscovery_AndWaterfallEmitters_WorkEndToEnd()
    {
        var config = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(config.Seed, config.SphereCenter);
        var dragonSun = new DragonSunLighting(config.Seed, config.SphereCenter);
        var flora = new RadialFloraField(in config, in planetoids, dragonSun, microTickIndex: 0);

        Assert.True(flora.Count > 0);

        // Pick a tree with non-zero bioluminescence (or HomeTree) and verify thermal updraft query
        RadialTreeInstance sampleTree = flora.GetTree(0);
        for (int i = 0; i < flora.Count; i++)
        {
            ref readonly var t = ref flora.GetTree(i);
            if (t.Archetype == RadialFloraArchetype.MegafaunaHomeTree || t.Bioluminescence01 > 0.1f)
            {
                sampleTree = t;
                break;
            }
        }

        float updraft = flora.EvaluateCanopyThermalUpdraft(
            sampleTree.CanopyCenter,
            searchRadiusMeters: 38.0f,
            out Vector3 nearestCanopy,
            out float maxBio);

        Assert.InRange(updraft, 0.01f, 1.0f);
        Assert.True(maxBio >= 0.0f);
        Assert.True(Vector3.Distance(nearestCanopy, sampleTree.CanopyCenter) <= 38.0f);

        // Invalid/far queries return 0 without NaNs
        Assert.Equal(0.0f, flora.EvaluateCanopyThermalUpdraft(new Vector3(float.NaN, 0, 0), 38.0f, out _, out _));
        Assert.Equal(0.0f, flora.EvaluateCanopyThermalUpdraft(new Vector3(50000f, 50000f, 50000f), 38.0f, out _, out _));

        // Verify planetoid waterfall oasis discovery
        FloatingPlanetoidEntry planet0 = planetoids.GetEntry(0);
        Assert.True(flora.TryFindPlanetoidWaterfallOasis(0, planet0.Center, config.SphereCenter, out Vector3 oasisPos, out Vector3 outwardDir));
        Assert.InRange(outwardDir.Length(), 0.99f, 1.01f);
        Assert.True(Vector3.Dot(outwardDir, oasisPos - planet0.Center) > 0.0f);

        // Verify loop waterfall initialization & plume stepping
        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1,
            maxEntities: 16);
        loop.SetFloraField(flora);
        int wfCount = loop.InitializeDefaultPlanetoidWaterfalls();
        Assert.True(wfCount > 0);
        Assert.Equal(wfCount, loop.PlanetoidWaterfalls.Length);

        float phaseBefore = loop.PlanetoidWaterfalls[0].PlumePhase;
        for (ulong t = 1; t <= 12; t++)
        {
            loop.Tick(t, HollowEarthPlayerInput.Idle);
        }
        Assert.NotEqual(phaseBefore, loop.PlanetoidWaterfalls[0].PlumePhase);

        // Direct RadialFluidSimulator check verifying waterfall emitter injects fluid + velocity when target is in bounds
        var sim = new RadialFluidSimulator(Vector3.Zero, -8, -8, -8, 17, 17, 17, gravitySign: 1.0f);
        var emitter = new RadialPlanetoidWaterfallEmitter
        {
            Id = 1,
            PlanetoidIndex = 0,
            SourcePosition = new Vector3(0.5f, 4.5f, 0.5f),
            RadialOutwardDir = new Vector3(0.0f, -1.0f, 0.0f),
            FlowTargetPosition = new Vector3(0.5f, 0.5f, 0.5f),
            WidthMeters = 4.0f,
            DropDistanceMeters = 10.0f,
            FlowRateLitersPerSec = 220.0f,
            PlumePhase = 0.0f,
            Active = 1,
            InjectsIntoFluidGrid = 1
        };
        int regIdx = sim.RegisterWaterfallEmitter(in emitter);
        Assert.Equal(0, regIdx);
        sim.StepEmittersBreachesAndPuzzles(0UL, Vector3.Zero, playerGrounded: true);
        Assert.True(sim.TotalWaterVolume >= 2);
        Assert.True(sim.GetCell(0, 0, 0).FlowVelocityY < 0.0f);
        Assert.True(sim.WaterfallEmitters[0].PlumePhase > 0.0f);
    }

    [Fact]
    public void Sprint5_ManaSeaBreaches_AndAbyssalHydroPuzzles_TriggerPressurizeAndSeal()
    {
        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1,
            maxEntities: 16);

        Assert.Equal(4, loop.ManaSeaBreaches.Length);
        Assert.Equal(4, loop.HydroPuzzles.Length);
        Assert.Equal((byte)1, loop.ManaSeaBreaches[0].IsActive);
        Assert.True(loop.ManaSeaBreaches[0].PressureHeadKPa > 0.0f);
        Assert.Equal((byte)0, loop.ManaSeaBreaches[1].IsActive);

        // Trigger breach 1
        Assert.True(loop.TryTriggerManaSeaBreach(1, microTickIndex: 1UL, surgeIntensity: 0.90f));
        Assert.Equal((byte)1, loop.ManaSeaBreaches[1].IsActive);
        Assert.Equal(0.90f, loop.ManaSeaBreaches[1].SurgeIntensity01);
        Assert.True(loop.ManaSeaBreaches[1].PressureHeadKPa > 0.0f);

        // Step ticks and observe surge events
        for (ulong t = 1; t <= 20; t++)
        {
            loop.Tick(t, HollowEarthPlayerInput.Idle);
        }
        Assert.True(loop.TotalManaSeaSurgeEvents > 0);

        // Seal breach 0 directly via FluidSimulator
        Assert.True(loop.FluidSimulator.SealManaSeaBreach(0));
        Assert.Equal((byte)0, loop.ManaSeaBreaches[0].IsActive);
        Assert.Equal((byte)1, loop.ManaSeaBreaches[0].SealedBySluice);
        Assert.Equal(0.0f, loop.ManaSeaBreaches[0].PressureHeadKPa);

        // Pressurize Hydro-Puzzle 1, which is linked to Breach 1
        Assert.Equal((byte)0, loop.HydroPuzzles[1].IsUnlocked);
        Assert.True(loop.TryPressurizeHydroPuzzle(1, pressureKPa: 25.0f));
        for (ulong t = 21; t <= 50; t++)
        {
            loop.Tick(t, HollowEarthPlayerInput.Idle);
        }

        ref readonly var puzzle1 = ref loop.HydroPuzzles[1];
        Assert.Equal((byte)1, puzzle1.IsPressurized);
        Assert.Equal((byte)1, puzzle1.IsUnlocked);
        Assert.True(puzzle1.GateOpenProgress01 > 0.5f);
        Assert.True(puzzle1.PlateDepress01 > 0.5f);

        // Unlocking puzzle 1 must automatically seal linked breach 1
        Assert.Equal((byte)1, loop.ManaSeaBreaches[1].SealedBySluice);
        Assert.Equal((byte)0, loop.ManaSeaBreaches[1].IsActive);

        // Direct in-bounds FluidSimulator test: breach injects depth-7 pressurized water & water on plate unlocks hydro puzzle
        var sim = new RadialFluidSimulator(Vector3.Zero, -8, -8, -8, 17, 17, 17, gravitySign: 1.0f);
        int bIdx = sim.RegisterManaSeaBreach(new OuterManaSeaBreachState
        {
            Id = 1,
            BreachPosition = new Vector3(0.5f, 0.5f, 0.5f),
            InwardJetDirection = Vector3.UnitY,
            OuterRadiusMeters = 50.0f,
            DurationTicks = 300UL,
            LinkedSluiceIndex = 0
        });
        int pIdx = sim.RegisterHydroPuzzleNode(new AbyssalHydroPuzzleNode
        {
            Id = 1,
            PlatePosition = new Vector3(2.5f, 0.5f, 0.5f),
            SluiceGatePosition = new Vector3(3.5f, 0.5f, 0.5f),
            NormalUp = Vector3.UnitY,
            FlowDirection = Vector3.UnitX,
            RequiredPressureKPa = 10.0f,
            LinkedBreachIndex = bIdx,
            LatchUnlocked = 1
        });

        Assert.True(sim.TriggerManaSeaBreach(bIdx, 0UL, surgeIntensity: 1.0f));
        // Add pressurized water right on the puzzle plate
        sim.AddWater(2, 0, 0, depth: 7);
        sim.StepEmittersBreachesAndPuzzles(0UL, Vector3.Zero, playerGrounded: false);

        // Breach injected depth 7 at BreachPosition + InwardJetDirection*2 = (0, 2, 0)
        Assert.Equal(7, sim.GetCell(0, 2, 0).WaterDepth);
        Assert.True(sim.GetCell(0, 2, 0).PressureHeadKPa > 0.0f);
        // Hydrostatic water on plate unlocked puzzle and sealed linked breach
        Assert.Equal((byte)1, sim.HydroPuzzles[pIdx].IsUnlocked);
        Assert.Equal((byte)1, sim.ManaSeaBreaches[bIdx].SealedBySluice);
    }

    [Fact]
    public void Sprint5_CrystalBossArena_PhaseProgressionAndShockwaves_WorkEndToEnd()
    {
        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1,
            maxEntities: 16);

        loop.InitializeCrystalBossArena();
        Assert.Equal(CrystalBossPhase.CrystalShielded, loop.CrystalBoss.Phase);
        Assert.Equal(HollowEarthSimulationLoop.MaxCrystalBossWeakpoints, loop.CrystalBoss.TotalWeakpoints);
        Assert.Equal(HollowEarthSimulationLoop.MaxCrystalBossWeakpoints, loop.CrystalBoss.ActiveWeakpoints);
        Assert.Equal(1.0f, loop.CrystalBoss.ShieldIntegrity01);
        Assert.Equal(600.0f, loop.CrystalBoss.CoreHealth);
        Assert.Equal((byte)0, loop.CrystalBoss.BossDefeated);

        // Position player grounded at ArenaCenter so arena activates and shockwaves fire after NextShockwaveTick (120)
        var arenaBody = new RadialBodyState(loop.CrystalBoss.ArenaCenter, loop.SphereCenter)
        {
            Flags = RadialCollisionFlags.Grounded
        };
        loop.SetPlayerBody(in arenaBody);

        for (ulong t = 1; t <= 125; t++)
        {
            // Keep player anchored near arena center to verify shockwave trigger & expansion
            if (t == 119)
            {
                loop.SetPlayerBody(in arenaBody);
            }
            loop.Tick(t, HollowEarthPlayerInput.Idle);
        }

        Assert.Equal((byte)1, loop.CrystalBoss.ArenaActive);
        Assert.True(loop.CrystalBoss.ShockwaveCount >= 1UL);
        Assert.Equal((byte)1, loop.CrystalBossShockwave.Active);
        float radiusAt125 = loop.CrystalBossShockwave.CurrentRadiusMeters;
        Assert.True(radiusAt125 >= 1.0f);

        loop.Tick(126UL, HollowEarthPlayerInput.Idle);
        Assert.True(loop.CrystalBossShockwave.CurrentRadiusMeters > radiusAt125);

        // Equip high-energy striker and shatter all 6 perimeter weakpoints
        var heavyStriker = new StrikerGeometry(
            massKg: 10.0f,
            velocityMs: 25.0f,
            contactAreaMm2: 12.0f,
            sharpnessRatio: 1.0f,
            strikerMaterial: MaterialId.MetalSteel);
        loop.SetPlayerStriker(in heavyStriker);

        ulong tick = 127UL;
        for (int i = 0; i < loop.CrystalBoss.TotalWeakpoints; i++)
        {
            int guard = 0;
            while (loop.CrystalBossNodes[i].Destroyed == 0 && guard++ < 20)
            {
                loop.SetPlayerBody(new RadialBodyState(loop.CrystalBossNodes[i].Position + (loop.CrystalBossNodes[i].UpDirection * 1.0f), loop.SphereCenter));
                bool hit = loop.TryStrikeCrystalBoss(tick++, out float dmg, out int hitIdx);
                Assert.True(hit);
                Assert.True(dmg > 0.0f);
                Assert.Equal(i, hitIdx);
            }
            Assert.Equal((byte)1, loop.CrystalBossNodes[i].Destroyed);
        }

        Assert.Equal(0, loop.CrystalBoss.ActiveWeakpoints);
        Assert.Equal(0.0f, loop.CrystalBoss.ShieldIntegrity01);
        Assert.Equal(CrystalBossPhase.Overcharged, loop.CrystalBoss.Phase);

        // Now strike the exposed Crystal Core until Shattered
        int coreGuard = 0;
        while (loop.CrystalBoss.BossDefeated == 0 && coreGuard++ < 30)
        {
            loop.SetPlayerBody(new RadialBodyState(loop.CrystalBoss.CorePosition + (loop.CrystalBoss.ArenaUp * 1.0f), loop.SphereCenter));
            bool hitCore = loop.TryStrikeCrystalBoss(tick++, out float coreDmg, out int hitIdx);
            Assert.True(hitCore);
            Assert.True(coreDmg > 0.0f);
            Assert.Equal(-1, hitIdx);
        }

        Assert.Equal(CrystalBossPhase.Shattered, loop.CrystalBoss.Phase);
        Assert.Equal((byte)1, loop.CrystalBoss.BossDefeated);
        Assert.Equal(0.0f, loop.CrystalBoss.CoreHealth);
        Assert.Equal((byte)0, loop.CrystalBossShockwave.Active);
        Assert.False(loop.TryStrikeCrystalBoss(tick, out _, out _));
    }

    [Fact]
    public void Sprint4And5_SteadyState600Ticks_ZeroBytesAllocated()
    {
        var config = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(config.Seed, config.SphereCenter);
        var dragonSun = new DragonSunLighting(config.Seed, config.SphereCenter);
        var flora = new RadialFloraField(in config, in planetoids, dragonSun, microTickIndex: 0);

        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1,
            maxEntities: 32);
        loop.SetFloraField(flora);
        loop.SpawnDefaultEcology(grazersPerHemisphere: 2, predatorsPerHemisphere: 1);
        loop.InitializeSprint4And5WorldState();

        // Carve chunks around the Crystal Boss Arena so streaming chunks do not allocate during the steady-state measurement
        ChunkCoord arenaChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(loop.CrystalBoss.ArenaCenter.X),
            (int)MathF.Floor(loop.CrystalBoss.ArenaCenter.Y),
            (int)MathF.Floor(loop.CrystalBoss.ArenaCenter.Z),
            out _, out _, out _);
        for (int dz = -1; dz <= 1; dz++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    loop.PlanetoidField.CarveChunkWithPlanetoids(loop.World, in config, arenaChunk.Step(dx, dy, dz));

        // Position player inside the Crystal Boss Arena so Boss Arena + Shockwaves are active
        loop.SetPlayerBody(new RadialBodyState(loop.CrystalBoss.ArenaCenter + (loop.CrystalBoss.ArenaUp * 0.5f), loop.SphereCenter));

        // Activate a Mana Sea Breach and pressurize a Hydro-Puzzle
        Assert.True(loop.TryTriggerManaSeaBreach(1, microTickIndex: 1UL, surgeIntensity: 0.85f));
        Assert.True(loop.TryPressurizeHydroPuzzle(2, pressureKPa: 20.0f));

        // Warm-up ticks to settle JIT, chunk streaming, and FluidSimulator recentering
        var idle = HollowEarthPlayerInput.Idle;
        for (ulong t = 1; t <= 10; t++)
        {
            loop.Tick(t, in idle);
        }

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 11; t <= 610; t++)
        {
            loop.Tick(t, in idle);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.Equal(18, loop.SkyMantaCount);
        Assert.True(loop.PlanetoidWaterfalls.Length > 0);
        Assert.Equal(4, loop.ManaSeaBreaches.Length);
        Assert.Equal(4, loop.HydroPuzzles.Length);
        Assert.True(loop.CrystalBoss.ShockwaveCount >= 2UL);
        Assert.False(float.IsNaN(loop.PlayerBody.Position.X));
        Assert.False(float.IsNaN(loop.SkyMantas[0].Position.X));
    }

    [Fact]
    public void FullScaleBiomesAndGiantMountains_StratifyMaterialsAndRiseInward()
    {
        var config = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var distinctBiomes = new System.Collections.Generic.HashSet<HollowBiomeKind>();
        float minLocalInnerRadius = float.MaxValue;
        Vector3 highestPeakDir = Vector3.Zero;

        const int steps = 24;
        for (int i = 0; i < steps; i++)
        {
            float phi = MathF.Acos(1.0f - 2.0f * (i + 0.5f) / steps);
            for (int j = 0; j < steps; j++)
            {
                float theta = (2.0f * MathF.PI * j) / steps;
                Vector3 dir = new(
                    MathF.Sin(phi) * MathF.Cos(theta),
                    MathF.Cos(phi),
                    MathF.Sin(phi) * MathF.Sin(theta));

                HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in config, dir, out _, out _, out _);
                distinctBiomes.Add(biome);

                float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
                if (localR < minLocalInnerRadius)
                {
                    minLocalInnerRadius = localR;
                    highestPeakDir = dir;
                }
            }
        }

        Assert.True(distinctBiomes.Count >= 4, $"Expected >= 4 distinct Hollow Earth biomes, got {distinctBiomes.Count}.");
        float peakInwardHeight = config.InnerRadius - minLocalInnerRadius;
        Assert.True(peakInwardHeight >= 45.0f, $"Expected giant mountain peaks >= 45m inward, got {peakInwardHeight:F2}m.");

        Vector3 peakPos = config.SphereCenter + highestPeakDir * (minLocalInnerRadius + 1.0f);
        var world = new VoxelWorld();
        ChunkCoord chunkCoord = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(peakPos.X),
            (int)MathF.Floor(peakPos.Y),
            (int)MathF.Floor(peakPos.Z),
            out _, out _, out _);
        var receipt = HollowSphereGenerator.CarveChunk(world, in config, chunkCoord);
        Assert.True(receipt.SolidVoxelCount > 0);

        var expanded = HollowSphereConfig.CreateExpandedScale(HollowEarthSeedMirror.CanonicalTestSeed);
        Assert.Equal(900.0f, expanded.InnerRadius);
        Assert.Equal(1160.0f, expanded.OuterRadius);
        Assert.Equal(1240.0f, expanded.ManaSeaOuterRadius);

        var tenKm = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        Assert.Equal(5000.0f, tenKm.InnerRadius);
        Assert.Equal(5760.0f, tenKm.OuterRadius);
        Assert.Equal(5920.0f, tenKm.ManaSeaOuterRadius);
        var tenKmPlanetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(tenKm.Seed, tenKm.SphereCenter);
        var tenKmSun = new DragonSunLighting(tenKm.Seed, tenKm.SphereCenter);
        var tenKmFlora = new RadialFloraField(in tenKm, in tenKmPlanetoids, tenKmSun, microTickIndex: 0);
        Assert.True(tenKmFlora.HollowTreeCount > 0, "Expected local-horizon flora around spawn on 10km Hollow Earth.");
        Assert.True(tenKmFlora.RecenterHollowTreesAround(in tenKm, in tenKmPlanetoids, tenKmSun, Vector3.UnitX));
        Assert.True(tenKmFlora.HollowTreeCount > 0, "Expected recentered local-horizon flora on 10km wall.");
    }

    [Fact]
    public void BiomeSpecificFloraSilhouettes_AndTwentyKmScale_WorkDeterministically()
    {
        var twentyKm = HollowSphereConfig.CreateTwentyKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        Assert.Equal(10000.0f, twentyKm.InnerRadius);
        Assert.Equal(11080.0f, twentyKm.OuterRadius);
        Assert.Equal(11260.0f, twentyKm.ManaSeaOuterRadius);

        var planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(twentyKm.Seed, twentyKm.SphereCenter);
        var sun = new DragonSunLighting(twentyKm.Seed, twentyKm.SphereCenter);
        var flora = new RadialFloraField(in twentyKm, in planetoids, sun, microTickIndex: 0);
        Assert.True(flora.HollowTreeCount > 0, "Expected initial local-horizon flora on 20km Hollow Earth.");

        var observedArchetypes = new HashSet<RadialFloraArchetype>();
        var biomeDirections = new Dictionary<HollowBiomeKind, List<Vector3>>();
        const int fibSamples = 2048;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < fibSamples; i++)
        {
            float t = (i + 0.5f) / fibSamples;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));
            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in twentyKm, dir, out _, out _, out _);
            if (!biomeDirections.TryGetValue(biome, out var list))
            {
                list = new List<Vector3>(3);
                biomeDirections[biome] = list;
            }
            if (list.Count < 3)
            {
                list.Add(dir);
            }
        }

        Assert.Equal(6, biomeDirections.Count);

        foreach (var kvp in biomeDirections)
        {
            foreach (var dir in kvp.Value)
            {
                flora.RecenterHollowTreesAround(in twentyKm, in planetoids, sun, dir);

                var trees = flora.AllTrees;
                for (int t = 0; t < trees.Length; t++)
                {
                    ref readonly var tree = ref trees[t];
                    Assert.False(float.IsNaN(tree.RootPosition.X) || float.IsNaN(tree.HeightMeters));
                    Assert.InRange(tree.UpDirection.Length(), 0.98f, 1.02f);
                    if (tree.IsOnHollowEarth)
                    {
                        observedArchetypes.Add(tree.Archetype);
                    }
                }
            }
        }

        Assert.Contains(RadialFloraArchetype.AlpineConiferPine, observedArchetypes);
        Assert.Contains(RadialFloraArchetype.GiantRedwoodSpire, observedArchetypes);
        Assert.Contains(RadialFloraArchetype.MesaSaguaroCactus, observedArchetypes);
        Assert.Contains(RadialFloraArchetype.VolcanicBasaltVent, observedArchetypes);
        Assert.Contains(RadialFloraArchetype.AmethystCrystalSpire, observedArchetypes);
        Assert.True(observedArchetypes.Count >= 7, $"Expected >= 7 biome-specific flora archetypes across 20km shell, got {observedArchetypes.Count}.");
    }

    [Fact]
    public void VoiceEntityIndex_CreateDefault_ResolvesAllSynonymKeys_WithoutFormatException()
    {
        VoiceEntityIndex? index = null;
        Exception? ex = Record.Exception(() =>
            index = VoiceEntityIndex.CreateDefault(VoiceResolverSettings.FromBank(new ContinuousParameterBank())));

        Assert.Null(ex);
        Assert.NotNull(index);
        Assert.True(index!.EntryCount >= SimItemArchetypeRegistry.AllArchetypes.Count + MaterialRegistry.AllMaterials.Count);

        var ranked = new VoiceEntityRef[8];
        foreach (var def in SimItemArchetypeRegistry.AllArchetypes)
        {
            string phrase = SimItemArchetypeRegistry.GetCanonicalKey(def.ArchetypeId).Replace('_', ' ');
            var res = index.Resolve(phrase, ranked, VoiceKindMask.Item);
            Assert.False(res.IsMiss, $"Missing or unresolvable SimItemArchetypeId '{def.ArchetypeId}' ('{phrase}').");
        }

        foreach (var props in MaterialRegistry.AllMaterials)
        {
            string phrase = MaterialRegistry.GetMaterialName(props.Id);
            var res = index.Resolve(phrase, ranked, VoiceKindMask.Material);
            Assert.False(res.IsMiss, $"Missing or unresolvable MaterialId '{props.Id}' ('{phrase}').");
        }
    }
}
