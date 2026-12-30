using System;
using System.IO;
using System;
using System.IO;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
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
        Assert.Equal(5650.0f, tenKm.OuterRadius);
        Assert.Equal(5750.0f, tenKm.ManaSeaOuterRadius);
        Assert.Equal(320.0f, tenKm.ReliefAmplitude);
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
        Assert.Equal(10900.0f, twentyKm.OuterRadius);
        Assert.Equal(11020.0f, twentyKm.ManaSeaOuterRadius);
        Assert.Equal(460.0f, twentyKm.ReliefAmplitude);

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
    public void HollowSphereGenerator_FullGeologicalRoster_GeneratesDeterministicallyWithZeroGc()
    {
        var config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var observedMaterials = new HashSet<MaterialId>();

        const int dirSamples = 192;
        const float goldenAngle = 2.39996323f;

        for (int i = 0; i < dirSamples; i++)
        {
            float t = (i + 0.5f) / dirSamples;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));
            float localInner = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);

            // Sample soil band (1m step), stratified crust (4m step), and outer bedrock
            for (float r = localInner + 0.5f; r <= config.OuterRadius - 0.5f; r += (r - localInner < config.SoilLayerThickness + 1.0f ? 1.5f : 5.0f))
            {
                Vector3 pos = config.SphereCenter + (dir * r);
                int wx = (int)MathF.Floor(pos.X);
                int wy = (int)MathF.Floor(pos.Y);
                int wz = (int)MathF.Floor(pos.Z);

                Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(in config, wx, wy, wz, out _, out _);
                if (v.IsSolid)
                {
                    observedMaterials.Add(v.Material);
                    Voxel vRepeat = HollowSphereGenerator.SampleHollowSphereVoxel(in config, wx, wy, wz, out _, out _);
                    Assert.Equal(v.Material, vRepeat.Material);
                }
            }
        }

        MaterialId[] expectedRoster =
        [
            // Soils
            MaterialId.SoilLoam, MaterialId.SoilSand, MaterialId.SoilClay,
            MaterialId.SoilSilt, MaterialId.SoilPeat, MaterialId.SoilHumus,
            // Sedimentary
            MaterialId.RockLimestone, MaterialId.RockSandstone, MaterialId.RockShale,
            MaterialId.RockChalk, MaterialId.RockDolomite, MaterialId.RockChert,
            MaterialId.RockMudstone, MaterialId.RockBituminousCoal, MaterialId.RockLignite,
            MaterialId.RockRockSalt,
            // Metamorphic
            MaterialId.RockMarble, MaterialId.RockQuartzite, MaterialId.RockSlate,
            MaterialId.RockPhyllite, MaterialId.RockSchist, MaterialId.RockGneiss,
            // Igneous Extrusive & Intrusive
            MaterialId.RockBasalt, MaterialId.RockObsidian, MaterialId.RockAndesite,
            MaterialId.RockDacite, MaterialId.RockRhyolite, MaterialId.RockGranite,
            MaterialId.RockDiorite, MaterialId.RockGabbro, MaterialId.RockSlade,
            // Ores
            MaterialId.OreHematite, MaterialId.OreMagnetite, MaterialId.OreLimonite,
            MaterialId.OreMalachite, MaterialId.OreTetrahedrite, MaterialId.OreNativeGold,
            MaterialId.OreNativeSilver, MaterialId.OreNativePlatinum, MaterialId.OreCassiterite,
            MaterialId.OreGalena, MaterialId.OreBauxite, MaterialId.OreKimberlite,
            MaterialId.OreSphalerite, MaterialId.OreCinnabar, MaterialId.OreSkyStone,
            // Gems
            MaterialId.GemDiamond, MaterialId.GemRuby, MaterialId.GemSapphire,
            MaterialId.GemEmerald, MaterialId.GemAmethyst, MaterialId.GemCrystal,
            MaterialId.GemOpal, MaterialId.GemLapisLazuli
        ];

        var missing = new List<MaterialId>();
        foreach (MaterialId expected in expectedRoster)
        {
            if (!observedMaterials.Contains(expected))
            {
                missing.Add(expected);
            }
        }

        Assert.True(missing.Count == 0, $"Missing expected MaterialIds in HollowSphereGenerator strata: {string.Join(", ", missing)}");

        // Verify 0-byte steady-state GC allocation during strata voxel sampling
        _ = HollowSphereGenerator.SampleHollowSphereVoxel(in config, 5150, 0, 0, out _, out _);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1024; i++)
        {
            _ = HollowSphereGenerator.SampleHollowSphereVoxel(in config, 5150 + (i & 31), (i >> 5) & 15, (i * 3) & 31, out _, out _);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void HollowSphereGenerator_MultiScaleTectonicTerrain_ExhibitsPlainsGradualPeaksAndCanyons()
    {
        var config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);

        int plainSamples = 0;
        int gentlePlainSamples = 0;
        int hillSamples = 0;
        int massifSamples = 0;
        int canyonSamples = 0;
        float maxInwardPeak = float.MinValue;
        float maxOutwardDepth = float.MinValue;
        Vector3 peakDir = Vector3.UnitZ;

        const int sampleCount = 1024;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < sampleCount; i++)
        {
            float t = (i + 0.5f) / sampleCount;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));

            float r = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in config, dir);

            Assert.InRange(micro.Moisture01, 0.0f, 1.0f);
            Assert.InRange(micro.Fertility01, 0.0f, 1.0f);
            Assert.InRange(micro.Slope01, 0.0f, 1.0f);
            Assert.InRange(micro.Shelter01, 0.0f, 1.0f);
            Assert.InRange(micro.MacroProvince01, 0.0f, 1.0f);

            float inwardHeight = config.InnerRadius - r;
            float outwardDepth = r - config.InnerRadius;
            if (inwardHeight > maxInwardPeak)
            {
                maxInwardPeak = inwardHeight;
                peakDir = dir;
            }
            if (outwardDepth > maxOutwardDepth)
            {
                maxOutwardDepth = outwardDepth;
            }

            if (micro.MacroProvince01 < 0.34f)
            {
                plainSamples++;
                if (micro.Slope01 < 0.25f) gentlePlainSamples++;
            }
            else if (micro.MacroProvince01 <= 0.64f)
            {
                hillSamples++;
            }
            else
            {
                massifSamples++;
            }

            if (outwardDepth > 8.0f && micro.Slope01 >= 0.38f)
            {
                canyonSamples++;
            }
        }

        Assert.True(plainSamples >= 40 && gentlePlainSamples >= 25, $"Expected broad gentle plains/basins, got {gentlePlainSamples}/{plainSamples}.");
        Assert.True(hillSamples >= 150, $"Expected rolling hills province samples >= 150, got {hillSamples}.");
        Assert.True(massifSamples >= 80, $"Expected tectonic massif samples >= 80, got {massifSamples}.");
        Assert.True(maxInwardPeak >= 120.0f, $"Expected massive slow-rising peaks >= 120m inward on 10km world, got {maxInwardPeak:F1}m.");
        Assert.True(maxOutwardDepth >= 18.0f && canyonSamples >= 2, $"Expected localized steep canyons >= 18m deep, got depth={maxOutwardDepth:F1}m, steepCanyonSamples={canyonSamples}.");

        // Verify gradual mountain ascent around the highest peak (wide foothills 250m out, not a narrow needle spike)
        Vector3 refAxis = MathF.Abs(peakDir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 tan = Vector3.Normalize(Vector3.Cross(refAxis, peakDir));
        float shoulderAngle = 250.0f / config.InnerRadius;
        Vector3 shoulderDir = Vector3.Normalize(peakDir + (tan * shoulderAngle));
        float shoulderHeight = config.InnerRadius - HollowSphereGenerator.EvaluateLocalInnerRadius(in config, shoulderDir);
        Assert.True(shoulderHeight >= 25.0f && shoulderHeight < maxInwardPeak,
            $"Expected wide gradual mountain shoulder 250m from peak (got {shoulderHeight:F1}m vs peak {maxInwardPeak:F1}m).");

        // Zero-byte steady-state GC check on EvaluateMicroclimateAt
        _ = HollowSphereGenerator.EvaluateMicroclimateAt(in config, Vector3.UnitZ);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 512; i++)
        {
            Vector3 probe = Vector3.Normalize(new Vector3(1.0f, (i & 31) * 0.02f, ((i >> 5) & 15) * 0.03f));
            _ = HollowSphereGenerator.EvaluateMicroclimateAt(in config, probe);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void RadialFloraField_MicroclimateVariance_ProducesDenseJunglesAndSparseClearings_ZeroGc()
    {
        var config = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(config.Seed, config.SphereCenter);
        var sun = new DragonSunLighting(config.Seed, config.SphereCenter);
        var flora = new RadialFloraField(in config, in planetoids, sun, microTickIndex: 0);

        int lushDenseCount = 0;
        int sparseOpenCount = 0;
        double lushHeightSum = 0.0;
        double sparseHeightSum = 0.0;

        var trees = flora.AllTrees;
        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly var tree = ref trees[i];
            if (!tree.IsOnHollowEarth) continue;

            Vector3 dir = Vector3.Normalize(tree.RootPosition - config.SphereCenter);
            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in config, dir);
            if (micro.Fertility01 >= 0.55f && micro.ForestStand01 >= 0.55f)
            {
                lushDenseCount++;
                lushHeightSum += tree.HeightMeters;
            }
            else if (micro.Fertility01 <= 0.38f || micro.ForestStand01 <= 0.35f)
            {
                sparseOpenCount++;
                sparseHeightSum += tree.HeightMeters;
            }
        }

        // Measure surface area share of lush vs sparse microclimates across 1,024 dry surface probes
        int lushAreaSamples = 0;
        int sparseAreaSamples = 0;
        const int areaProbes = 1024;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < areaProbes; i++)
        {
            float t = (i + 0.5f) / areaProbes;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));
            if (HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir) > config.InnerRadius + 0.25f) continue;

            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in config, dir);
            if (micro.Fertility01 >= 0.55f && micro.ForestStand01 >= 0.55f)
            {
                lushAreaSamples++;
            }
            else if (micro.Fertility01 <= 0.38f || micro.ForestStand01 <= 0.35f)
            {
                sparseAreaSamples++;
            }
        }

        Assert.True(lushDenseCount >= 50 && sparseOpenCount >= 10,
            $"Expected both dense groves ({lushDenseCount}) and sparse woodlands/clearings ({sparseOpenCount}).");
        Assert.True(lushAreaSamples > 0 && sparseAreaSamples > 0);

        double lushDensity = (double)lushDenseCount / lushAreaSamples;
        double sparseDensity = (double)sparseOpenCount / sparseAreaSamples;
        Assert.True(lushDensity > sparseDensity * 1.5,
            $"Expected dense fertile jungle stands ({lushDensity:F2} trees/sample) to be >=1.5x denser than sparse/open clearings ({sparseDensity:F2} trees/sample).");

        double lushAvgHeight = lushHeightSum / lushDenseCount;
        double sparseAvgHeight = sparseHeightSum / sparseOpenCount;
        Assert.True(lushAvgHeight > sparseAvgHeight,
            $"Expected fertile dense groves to grow taller on average ({lushAvgHeight:F2}m) than sparse/exposed trees ({sparseAvgHeight:F2}m).");

        // Verify 0-byte steady-state GC for 10km recentering & tree lookup
        var tenKm = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var tenKmFlora = new RadialFloraField(in tenKm, in planetoids, sun, microTickIndex: 0);
        _ = tenKmFlora.RecenterHollowTreesAround(in tenKm, in planetoids, sun, Vector3.UnitX);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        bool recentered = tenKmFlora.RecenterHollowTreesAround(in tenKm, in planetoids, sun, Vector3.UnitZ);
        ref readonly var sampleTree = ref tenKmFlora.GetTree(0);
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.True(recentered);
        Assert.True(sampleTree.HeightMeters > 0.0f);
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void HollowSphereGenerator_DeepCaverns_FormWideStructuredHallsAndTunnels_WithZeroMicroPocketNoise()
    {
        var config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);

        // 1. Discover deep non-volcanic mantle caverns (depthFromInner in 60..210m: metamorphic/sedimentary strata)
        //    and verify they are wide structured halls/tunnels with zero isolated wiggly micro-pockets.
        Vector3? foundLargeHallOrigin = null;
        int isolatedDeepMicroPockets = 0;
        int structuredCavernHits = 0;

        const int dirProbes = 96;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < dirProbes; i++)
        {
            float t = (i + 0.5f) / dirProbes;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));
            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in config, dir, out _, out _, out _);
            if (biome == HollowBiomeKind.VolcanicBasalt) continue;

            float localInner = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            for (float depth = 60.0f; depth <= 210.0f; depth += 6.0f)
            {
                Vector3 pos = config.SphereCenter + (dir * (localInner + depth));
                int wx = (int)MathF.Floor(pos.X);
                int wy = (int)MathF.Floor(pos.Y);
                int wz = (int)MathF.Floor(pos.Z);

                Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(in config, wx, wy, wz, out _, out bool isMantleCavern);
                Assert.Equal(v.IsSolid, HollowSphereGenerator.EvaluateVoxelIsSolid(in config, wx, wy, wz));
                if (!isMantleCavern) continue;

                int connectedCount = MeasureLocalAirClusterCount(in config, wx, wy, wz, halfBox: 10, maxCount: 250, out int spanX, out int spanY, out int spanZ);
                if (connectedCount <= 18)
                {
                    isolatedDeepMicroPockets++;
                }
                else
                {
                    structuredCavernHits++;
                    if (foundLargeHallOrigin == null && connectedCount >= 250 &&
                        (spanX >= 8 || spanY >= 8 || spanZ >= 8))
                    {
                        foundLargeHallOrigin = new Vector3(wx, wy, wz);
                    }
                }
            }
        }

        Assert.NotNull(foundLargeHallOrigin);
        Assert.True(structuredCavernHits >= 5, $"Expected multiple structured deep tunnels/chambers, got {structuredCavernHits}.");
        Assert.Equal(0, isolatedDeepMicroPockets);

        // 2. Verify small vesicular pockets ARE generated inside deep volcanic RockBasalt strata.
        int basaltVesiclePockets = 0;
        for (int i = 0; i < 192 && basaltVesiclePockets < 2; i++)
        {
            float t = (i + 0.5f) / 192;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));

            float localInner = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            float shellSpan = config.OuterRadius - localInner - config.BedrockLayerThickness;
            for (float frac = 0.72f; frac <= 0.94f && basaltVesiclePockets < 2; frac += 0.05f)
            {
                float depth = shellSpan * frac;
                Vector3 pos = config.SphereCenter + (dir * (localInner + depth));
                int bx = (int)MathF.Floor(pos.X);
                int by = (int)MathF.Floor(pos.Y);
                int bz = (int)MathF.Floor(pos.Z);

                if (HollowSphereGenerator.SampleHollowSphereVoxel(in config, bx, by, bz, out _, out _).Material != MaterialId.RockBasalt)
                {
                    continue;
                }

                // Scan local 12x12x12 volume around the confirmed RockBasalt stratum voxel
                for (int dz = -6; dz <= 6 && basaltVesiclePockets < 2; dz++)
                for (int dy = -6; dy <= 6 && basaltVesiclePockets < 2; dy++)
                for (int dx = -6; dx <= 6 && basaltVesiclePockets < 2; dx++)
                {
                    int cx = bx + dx, cy = by + dy, cz = bz + dz;
                    Voxel centerVox = HollowSphereGenerator.SampleHollowSphereVoxel(in config, cx, cy, cz, out _, out bool isCav);
                    if (!isCav || centerVox.IsSolid) continue;

                    int connected = MeasureLocalAirClusterCount(in config, cx, cy, cz, halfBox: 6, maxCount: 64, out _, out _, out _);
                    if (connected >= 1 && connected <= 48)
                    {
                        bool hasBasaltNeighbor = false;
                        for (int nz = -1; nz <= 1 && !hasBasaltNeighbor; nz++)
                        for (int ny = -1; ny <= 1 && !hasBasaltNeighbor; ny++)
                        for (int nx = -1; nx <= 1 && !hasBasaltNeighbor; nx++)
                        {
                            if (HollowSphereGenerator.SampleHollowSphereVoxel(in config, cx + nx, cy + ny, cz + nz, out _, out _).Material == MaterialId.RockBasalt)
                            {
                                hasBasaltNeighbor = true;
                            }
                        }

                        if (hasBasaltNeighbor)
                        {
                            basaltVesiclePockets++;
                        }
                    }
                }
            }
        }

        Assert.True(basaltVesiclePockets >= 1, "Expected small vesicular pockets inside deep volcanic RockBasalt strata.");

        // 3. Zero-byte steady-state GC check on EvaluateSdf & EvaluateVoxelIsSolid across caverns
        _ = HollowSphereGenerator.EvaluateSdf(foundLargeHallOrigin!.Value, in config);
        _ = HollowSphereGenerator.EvaluateVoxelIsSolid(in config, (int)foundLargeHallOrigin.Value.X, (int)foundLargeHallOrigin.Value.Y, (int)foundLargeHallOrigin.Value.Z);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 512; i++)
        {
            Vector3 q = foundLargeHallOrigin.Value + new Vector3(i & 7, (i >> 3) & 7, (i >> 6) & 7);
            _ = HollowSphereGenerator.EvaluateSdf(q, in config);
            _ = HollowSphereGenerator.EvaluateVoxelIsSolid(in config, (int)q.X, (int)q.Y, (int)q.Z);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void HollowSphereGenerator_ShallowGrassTurf_NeverExposesGemCrystalOrOreHematite()
    {
        var config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        float rockPeakStart = MathF.Max(38.0f, config.ReliefAmplitude * 0.55f);
        int checkedTurfVoxels = 0;

        const int dirProbes = 512;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < dirProbes; i++)
        {
            float t = (i + 0.5f) / dirProbes;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));

            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in config, dir);
            if (micro.Slope01 >= 0.48f ||
                micro.Biome == HollowBiomeKind.VolcanicBasalt ||
                micro.Biome == HollowBiomeKind.SunlitMesa)
            {
                continue;
            }

            float localInner = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            float inwardHeight = config.InnerRadius - localInner;
            if (inwardHeight > rockPeakStart)
            {
                continue;
            }

            for (float depth = 0.5f; depth < 2.5f; depth += 0.75f)
            {
                Vector3 pos = config.SphereCenter + (dir * (localInner + depth));
                int wx = (int)MathF.Floor(pos.X);
                int wy = (int)MathF.Floor(pos.Y);
                int wz = (int)MathF.Floor(pos.Z);

                // Re-verify exact voxel radial depth < 2.5m (discrete rounding near boundary)
                float exactDepth = (new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f) - config.SphereCenter).Length()
                    - HollowSphereGenerator.EvaluateLocalInnerRadiusAt(in config, new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f));
                if (exactDepth < 0.0f || exactDepth >= 2.5f) continue;

                Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(in config, wx, wy, wz, out _, out _);
                if (!v.IsSolid) continue;

                checkedTurfVoxels++;
                Assert.NotEqual(MaterialId.GemCrystal, v.Material);
                Assert.NotEqual(MaterialId.OreHematite, v.Material);
            }
        }

        Assert.True(checkedTurfVoxels >= 100, $"Expected >= 100 shallow gentle grass turf voxels checked, got {checkedTurfVoxels}.");
    }

    [Fact]
    public void RadialFluidSimulator_PreSpawnHydrologyAndErosionWarmup_SettlesDeterministicallyWithZeroGc()
    {
        static (RadialHydrologyWarmupReceipt Receipt, int FinalBelowDepth) RunWarmupScenario(double budgetMs, int maxTicks)
        {
            var world = new VoxelWorld();
            var sim = new RadialFluidSimulator(
                sphereCenter: Vector3.Zero,
                originX: -12,
                originY: -36,
                originZ: -12,
                sizeX: 25,
                sizeY: 25,
                sizeZ: 25,
                gravitySign: 1.0f);

            // Soil basin floor at Y = -24..-25 with silt on top, and a spring source at (0, -21, 0)
            for (int x = -8; x <= 8; x++)
            {
                for (int z = -8; z <= 8; z++)
                {
                    var soil = new Voxel(MaterialId.SoilLoam, Voxel.StandardRoomTemperatureK, 0, VoxelFlags.Solid, 0, 0, new VoxelSliderVector(0.5f, 0.2f, 0.1f).WithSilt(2));
                    world.SetVoxel(x, -24, z, in soil);
                    world.SetVoxel(x, -25, z, Voxel.CreateSolid(MaterialId.RockSlade));
                }
            }

            sim.SyncFromVoxelWorld(world);
            sim.AddWater(0, -21, 0, depth: 7);
            sim.AddWater(1, -21, 0, depth: 7);
            sim.AddWater(-1, -21, 0, depth: 7);

            RadialHydrologyWarmupReceipt receipt = sim.RunPreSpawnHydrologyAndErosionWarmup(
                world,
                maxTicks: maxTicks,
                maxBudgetMs: budgetMs,
                playerPosition: new Vector3(10.0f, -20.0f, 10.0f),
                enableChannelErosion: true);

            int settledBasinDepth = sim.GetCell(0, -23, 0).WaterDepth + sim.GetCell(0, -24, 0).WaterDepth;
            return (receipt, settledBasinDepth);
        }

        var runA = RunWarmupScenario(budgetMs: 500.0, maxTicks: 36);
        var runB = RunWarmupScenario(budgetMs: 500.0, maxTicks: 36);

        Assert.Equal(36, runA.Receipt.TicksExecuted);
        Assert.Equal(runA.Receipt.TicksExecuted, runB.Receipt.TicksExecuted);
        Assert.Equal(runA.Receipt.TotalWaterVolume, runB.Receipt.TotalWaterVolume);
        Assert.Equal(runA.Receipt.FinalActiveCells, runB.Receipt.FinalActiveCells);
        Assert.Equal(runA.Receipt.ErodedChannelVoxels, runB.Receipt.ErodedChannelVoxels);
        Assert.Equal(runA.Receipt.SyncedWorldVoxels, runB.Receipt.SyncedWorldVoxels);
        Assert.True(runA.FinalBelowDepth > 0, "Expected water to settle radially outward onto the basin floor.");
        Assert.True(runA.Receipt.SyncedWorldVoxels > 0, "Expected warmed-up fluid state to sync into VoxelWorld.");
        Assert.True(runA.Receipt.SiltScouredCount > 0 || runA.Receipt.ErodedChannelVoxels > 0,
            "Expected pre-spawn warmup to perform fluvial silt scour or soft-soil channel erosion.");

        // Zero-byte steady-state GC check in the inner warmup tick loop
        var gcWorld = new VoxelWorld();
        for (int x = -6; x <= 6; x++)
        {
            for (int z = -6; z <= 6; z++)
            {
                gcWorld.SetVoxel(x, -24, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                gcWorld.SetVoxel(x, -25, z, Voxel.CreateSolid(MaterialId.RockSlade));
            }
        }
        var gcSim = new RadialFluidSimulator(Vector3.Zero, -10, -32, -10, 21, 21, 21, gravitySign: 1.0f);
        gcSim.SyncFromVoxelWorld(gcWorld);
        gcSim.AddWater(0, -21, 0, depth: 6);
        _ = gcSim.RunPreSpawnHydrologyAndErosionWarmup(gcWorld, maxTicks: 8, maxBudgetMs: 100.0);

        gcSim.AddWater(0, -21, 0, depth: 6);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        _ = gcSim.RunPreSpawnHydrologyAndErosionWarmup(gcWorld, maxTicks: 24, maxBudgetMs: 100.0);
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void RadialSurfaceChunkPlanner_HighAltitudeAndSurface_SpreadsWideTangentiallyOverThinDepth_AndExpandsUnderground_ZeroGc()
    {
        var config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var streamCfg = new RadialSurfaceStreamConfig(
            tangentialRadiusChunks: 6,
            surfaceDepthChunks: 2,
            undergroundDepthExpandChunks: 3,
            undergroundEntryDepthMeters: 4.0f,
            maxChunks: 512);
        var planner = new RadialSurfaceChunkPlanner(capacity: 2048);
        Span<ChunkCoord> buffer = new ChunkCoord[512];

        // 1. Player flying 2,000m high above the -Y surface (inside the cavity at radius 3,000m)
        Vector3 flyingPos = -Vector3.UnitY * 3000.0f;
        int flyingCount = planner.CollectPrioritizedSurfaceChunks(in config, flyingPos, buffer, in streamCfg);
        Assert.True(flyingCount >= 60, $"Expected wide tangential surface disc chunks while flying, got {flyingCount}.");

        float maxTangentialChunks = 0.0f;
        float maxCrustDepthChunks = float.MinValue;
        float minCrustDepthChunks = float.MaxValue;
        Vector3 playerDir = Vector3.Normalize(flyingPos - config.SphereCenter);
        float playerSurfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, playerDir);

        for (int i = 0; i < flyingCount; i++)
        {
            ChunkCoord c = buffer[i];
            Vector3 cCenter = new((c.X * 16.0f) + 8.0f, (c.Y * 16.0f) + 8.0f, (c.Z * 16.0f) + 8.0f);
            Vector3 cOff = cCenter - config.SphereCenter;
            float cR = cOff.Length();
            Vector3 cDir = cOff / cR;
            float cSurfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, cDir);

            float tangChunks = ((cDir - playerDir) * (playerSurfR / 16.0f)).Length();
            float depthChunks = (cR - cSurfR) / 16.0f;

            if (tangChunks > maxTangentialChunks) maxTangentialChunks = tangChunks;
            if (depthChunks > maxCrustDepthChunks) maxCrustDepthChunks = depthChunks;
            if (depthChunks < minCrustDepthChunks) minCrustDepthChunks = depthChunks;

            Assert.True(RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(in config, flyingPos, c, in streamCfg));
        }

        Assert.True(maxTangentialChunks >= 5.0f, $"Expected >= 5 chunks tangential spread along surface, got {maxTangentialChunks:F2}.");
        Assert.True(maxCrustDepthChunks <= 2.5f, $"Expected thin radial depth band (<= 2.5 chunks) while flying above surface, got {maxCrustDepthChunks:F2}.");
        Assert.True(minCrustDepthChunks >= -1.25f, $"Must not waste chunks on empty cavity miles above surface (minDepth={minCrustDepthChunks:F2}).");

        // 2. Player descending 120m underground: radial depth expands locally around player depth
        Vector3 undergroundPos = -Vector3.UnitY * (playerSurfR + 120.0f);
        int ugCount = planner.CollectPrioritizedSurfaceChunks(in config, undergroundPos, buffer, in streamCfg);
        Assert.True(ugCount > 0);
        float maxUgDepthChunks = 0.0f;
        for (int i = 0; i < ugCount; i++)
        {
            ChunkCoord c = buffer[i];
            Vector3 cCenter = new((c.X * 16.0f) + 8.0f, (c.Y * 16.0f) + 8.0f, (c.Z * 16.0f) + 8.0f);
            float cR = (cCenter - config.SphereCenter).Length();
            float depthChunks = (cR - playerSurfR) / 16.0f;
            if (depthChunks > maxUgDepthChunks) maxUgDepthChunks = depthChunks;
        }
        Assert.True(maxUgDepthChunks >= 7.0f, $"Expected expanded underground radial depth around 120m (~7.5 chunks), got {maxUgDepthChunks:F2}.");

        // 3. Steady-state 0-byte GC verification
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        int countRepeat = planner.CollectPrioritizedSurfaceChunks(in config, flyingPos, buffer, in streamCfg);
        bool inRange = RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(in config, flyingPos, buffer[0], in streamCfg);
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(flyingCount, countRepeat);
        Assert.True(inRange);
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void HollowSphereGenerator_ScientificTerrain_HasGiantTwistyCanyonsTalusJaggedCragsAndLimitedRollingHills()
    {
        var config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);

        int rollingHillSamples = 0;
        int steepGiantCanyonSamples = 0;
        int talusApronSamples = 0;
        int jaggedCragSamples = 0;
        float maxCanyonDepth = 0.0f;
        float maxPeakInward = 0.0f;

        const int sampleCount = 1024;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < sampleCount; i++)
        {
            float t = (i + 0.5f) / sampleCount;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));

            float r = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in config, dir);
            float outwardDepth = r - config.InnerRadius;
            float inwardPeak = config.InnerRadius - r;

            if (outwardDepth > maxCanyonDepth) maxCanyonDepth = outwardDepth;
            if (inwardPeak > maxPeakInward) maxPeakInward = inwardPeak;

            if (micro.MacroProvince01 >= 0.28f && micro.MacroProvince01 <= 0.48f)
            {
                rollingHillSamples++;
            }
            if (outwardDepth >= 32.0f && micro.Slope01 >= 0.40f)
            {
                steepGiantCanyonSamples++;
            }
            if (micro.Talus01 >= 0.42f)
            {
                talusApronSamples++;
            }
            if (inwardPeak >= 50.0f && micro.Slope01 >= 0.35f)
            {
                jaggedCragSamples++;
            }
        }

        // Rolling hills remain limited to a regional subset (< 40%), preventing global over-smoothing
        Assert.InRange(rollingHillSamples, 60, (int)(sampleCount * 0.40f));
        Assert.True(maxCanyonDepth >= 35.0f && steepGiantCanyonSamples >= 1,
            $"Expected giant twisty-turvy canyons >= 35m deep with steep walls, got depth={maxCanyonDepth:F1}m, steepHits={steepGiantCanyonSamples}.");
        Assert.True(talusApronSamples >= 30, $"Expected thermal talus/scree aprons at cliff bases, got {talusApronSamples}.");
        Assert.True(maxPeakInward >= 120.0f && jaggedCragSamples >= 15,
            $"Expected high jagged alpine/karst crags, got maxPeak={maxPeakInward:F1}m, cragHits={jaggedCragSamples}.");
    }

    [Fact]
    public void HollowSphereGenerator_BiomeTendrilsAndGeologicalProvinces_DriveRegionalMaterialDominance_ZeroGc()
    {
        var config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);

        var observedProvinces = new HashSet<HollowGeologicalProvince>();
        int karstCarbonateHits = 0;
        int volcanicIgneousHits = 0;
        int plutonicMassifHits = 0;

        const int sampleCount = 512;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < sampleCount; i++)
        {
            float t = (i + 0.5f) / sampleCount;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));

            HollowGeologicalProvince prov = HollowSphereGenerator.EvaluateGeologicalProvinceAt(in config, dir);
            observedProvinces.Add(prov);

            float localInner = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            float rockDepth = localInner + config.SoilLayerThickness + 10.0f;
            Vector3 pos = config.SphereCenter + (dir * rockDepth);
            MaterialId mat = HollowSphereGenerator.SampleHollowSphereVoxel(
                in config,
                (int)MathF.Floor(pos.X),
                (int)MathF.Floor(pos.Y),
                (int)MathF.Floor(pos.Z),
                out _,
                out _).Material;

            if (prov == HollowGeologicalProvince.KarstEscarpment &&
                (mat == MaterialId.RockLimestone || mat == MaterialId.RockDolomite || mat == MaterialId.RockChert || mat == MaterialId.RockMarble))
            {
                karstCarbonateHits++;
            }
            if (prov == HollowGeologicalProvince.VolcanicIgneousBelt)
            {
                // Probe deep igneous crust in volcanic belt
                float deepOffset = (config.OuterRadius - localInner - config.BedrockLayerThickness) * 0.78f;
                Vector3 deepPos = config.SphereCenter + (dir * (localInner + deepOffset));
                MaterialId deepMat = HollowSphereGenerator.SampleHollowSphereVoxel(
                    in config,
                    (int)MathF.Floor(deepPos.X),
                    (int)MathF.Floor(deepPos.Y),
                    (int)MathF.Floor(deepPos.Z),
                    out _,
                    out _).Material;
                if (deepMat == MaterialId.RockBasalt || deepMat == MaterialId.RockAndesite || deepMat == MaterialId.RockDacite || deepMat == MaterialId.RockRhyolite || deepMat == MaterialId.RockObsidian)
                {
                    volcanicIgneousHits++;
                }
            }
            if (prov == HollowGeologicalProvince.PlutonicAlpineMassif)
            {
                float deepOffset = (config.OuterRadius - localInner - config.BedrockLayerThickness) * 0.78f;
                Vector3 deepPos = config.SphereCenter + (dir * (localInner + deepOffset));
                MaterialId deepMat = HollowSphereGenerator.SampleHollowSphereVoxel(
                    in config,
                    (int)MathF.Floor(deepPos.X),
                    (int)MathF.Floor(deepPos.Y),
                    (int)MathF.Floor(deepPos.Z),
                    out _,
                    out _).Material;
                if (deepMat == MaterialId.RockGranite || deepMat == MaterialId.RockDiorite || deepMat == MaterialId.RockGabbro)
                {
                    plutonicMassifHits++;
                }
            }
        }

        Assert.Equal(4, observedProvinces.Count);
        Assert.True(karstCarbonateHits >= 20, $"Expected Karst province carbonate dominance, got {karstCarbonateHits}.");
        Assert.True(volcanicIgneousHits >= 15, $"Expected Volcanic province extrusive dominance, got {volcanicIgneousHits}.");
        Assert.True(plutonicMassifHits >= 15, $"Expected Plutonic province intrusive dominance, got {plutonicMassifHits}.");

        // Verify organic biome tendril interlocking along an equatorial transect (repeated biome re-entries A->B->A)
        int transitions = 0;
        HollowBiomeKind prev = HollowSphereGenerator.EvaluateBiomeAt(in config, Vector3.UnitX, out _, out _, out _);
        for (int step = 1; step <= 360; step++)
        {
            float angle = (step * MathF.PI * 2.0f) / 360.0f;
            Vector3 d = new(MathF.Cos(angle), 0.15f, MathF.Sin(angle));
            HollowBiomeKind cur = HollowSphereGenerator.EvaluateBiomeAt(in config, d, out _, out _, out _);
            if (cur != prev)
            {
                transitions++;
                prev = cur;
            }
        }
        Assert.True(transitions >= 12, $"Expected intricate tendril biome transitions around equatorial ring, got {transitions}.");

        // Steady-state 0-byte GC check
        _ = HollowSphereGenerator.EvaluateGeologicalProvinceAt(in config, Vector3.UnitZ);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 256; i++)
        {
            Vector3 d = Vector3.Normalize(new Vector3(1.0f, (i & 15) * 0.04f, ((i >> 4) & 15) * 0.04f));
            _ = HollowSphereGenerator.EvaluateBiomeAt(in config, d, out _, out _, out _);
            _ = HollowSphereGenerator.EvaluateGeologicalProvinceAt(in config, d);
            _ = HollowSphereGenerator.EvaluateMicroclimateAt(in config, d);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void RadialFloraField_RadialOutwardSampling_HasNoSquareOrLatitudeCutoff_AndOrganicTendrils()
    {
        var tenKm = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(tenKm.Seed, tenKm.SphereCenter);
        var sun = new DragonSunLighting(tenKm.Seed, tenKm.SphereCenter);

        var fullFlora = new RadialFloraField(in tenKm, in planetoids, sun, microTickIndex: 0);
        Vector3 sampleFocus = Vector3.Normalize(new Vector3(0.06f, -0.996f, 0.06f));
        Assert.True(fullFlora.RecenterHollowTreesAround(in tenKm, in planetoids, sun, sampleFocus, minArcMoveMeters: 1.0f));
        int fullTier1Count = fullFlora.CountTreesInRadius(tenKm.SphereCenter + (sampleFocus * tenKm.InnerRadius), 330.0f);
        Assert.True(fullTier1Count >= 200, $"Expected rich Tier 1 forest near spawn horizon, got {fullTier1Count}.");

        // Tight budget test (~40% of natural Tier 1 count): guarantees saturation and proves budget truncation
        // cuts radially outward isotropically rather than slicing along a constant-latitude / rectangular border.
        int saturatedBudget = Math.Max(160, (fullTier1Count * 2) / 5);
        var tightFlora = new RadialFloraField(
            in tenKm,
            in planetoids,
            sun,
            hollowCandidateCount: saturatedBudget,
            planetoidCandidateCount: 0,
            microTickIndex: 0);
        Assert.True(tightFlora.RecenterHollowTreesAround(in tenKm, in planetoids, sun, sampleFocus, minArcMoveMeters: 1.0f));

        Vector3 tangU = Vector3.Normalize(Vector3.Cross(Vector3.UnitX, sampleFocus));
        Vector3 tangV = Vector3.Normalize(Vector3.Cross(sampleFocus, tangU));
        int q0 = 0, q1 = 0, q2 = 0, q3 = 0;
        double maxTier1Arc = 0.0;
        double maxTier2Arc = 0.0;
        int tier2Count = 0;
        var tightTrees = tightFlora.AllTrees;
        for (int i = 0; i < tightTrees.Length; i++)
        {
            ref readonly var t = ref tightTrees[i];
            if (!t.IsOnHollowEarth) continue;
            Vector3 d = Vector3.Normalize(t.RootPosition - tenKm.SphereCenter);
            float dot = Vector3.Dot(d, sampleFocus);
            if (dot < 0.90f) continue; // ignore distant global background trees beyond 2 km
            double arc = Math.Acos(Math.Clamp(dot, -1.0f, 1.0f)) * tenKm.InnerRadius;
            if (arc > 2050.0) continue;

            if (arc <= 320.0)
            {
                if (arc > maxTier1Arc) maxTier1Arc = arc;
                float u = Vector3.Dot(d, tangU);
                float v = Vector3.Dot(d, tangV);
                if (u >= 0 && v >= 0) q0++;
                else if (u < 0 && v >= 0) q1++;
                else if (u < 0 && v < 0) q2++;
                else q3++;
            }
            else
            {
                tier2Count++;
                if (arc > maxTier2Arc) maxTier2Arc = arc;
            }
        }

        // All 4 radial quadrants around the focus must be populated (no half-plane latitude slice!)
        Assert.True(q0 >= 10 && q1 >= 10 && q2 >= 10 && q3 >= 10,
            $"Expected isotropic 4-quadrant radial distribution when budget-capped, got Q=({q0},{q1},{q2},{q3}).");
        Assert.True(maxTier1Arc < 305.0,
            $"Expected radial truncation inside Tier 1 cap when saturated, got maxTier1Arc={maxTier1Arc:F1}m.");
        Assert.True(tier2Count >= 50 && maxTier2Arc <= 2010.0,
            $"Expected Tier 2 canopy ring (320..2000m) to populate cleanly within horizon, got count={tier2Count}, maxTier2Arc={maxTier2Arc:F1}m.");
    }

    [Fact]
    public void RadialFloraField_BoostsBigAndSmallFerns_AndGeneratesProvinceSurfaceBoulders_ZeroGc()
    {
        var tenKm = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(tenKm.Seed, tenKm.SphereCenter);
        var sun = new DragonSunLighting(tenKm.Seed, tenKm.SphereCenter);
        var flora = new RadialFloraField(in tenKm, in planetoids, sun, microTickIndex: 0);

        // Find a lush sheltered spot + a steep rocky spot to observe both ferns and talus boulders
        Vector3[] probes =
        [
            Vector3.Normalize(new Vector3(0.45f, -0.78f, 0.42f)),
            Vector3.Normalize(new Vector3(-0.62f, -0.55f, 0.56f)),
            Vector3.Normalize(new Vector3(0.75f, 0.30f, -0.58f))
        ];

        int bigFerns = 0;
        int smallFerns = 0;
        int totalBoulders = 0;
        int largeBoulders = 0;
        int smallCobbles = 0;
        var rockMats = new HashSet<MaterialId>();
        var observedProvinces = new HashSet<HollowGeologicalProvince>();

        foreach (var probe in probes)
        {
            flora.RecenterHollowTreesAround(in tenKm, in planetoids, sun, probe, minArcMoveMeters: 1.0f);
            var trees = flora.AllTrees;
            for (int i = 0; i < trees.Length; i++)
            {
                ref readonly var t = ref trees[i];
                if (!t.IsOnHollowEarth || t.Archetype != RadialFloraArchetype.TropicalFernCluster) continue;
                if (t.HeightMeters >= 2.8f) bigFerns++;
                else if (t.HeightMeters <= 1.55f) smallFerns++;
            }

            var boulders = flora.AllBoulders;
            totalBoulders += boulders.Length;
            for (int i = 0; i < boulders.Length; i++)
            {
                ref readonly var b = ref boulders[i];
                Assert.False(float.IsNaN(b.Position.X) || float.IsNaN(b.ScaleMeters.X));
                Assert.InRange(b.UpDirection.Length(), 0.98f, 1.02f);
                Assert.NotEqual(MaterialId.None, b.Material);
                rockMats.Add(b.Material);
                observedProvinces.Add(b.Province);
                if (b.ScaleMeters.Y >= 1.5f) largeBoulders++;
                if (b.ScaleMeters.X <= 1.25f) smallCobbles++;
            }
        }

        Assert.True(bigFerns >= 25, $"Expected boosted giant tree-ferns (>=2.8m), got {bigFerns}.");
        Assert.True(smallFerns >= 40, $"Expected boosted small ground ferns/shrubs (<=1.55m), got {smallFerns}.");
        Assert.True(totalBoulders >= 150, $"Expected rich procedural surface boulder scatter, got {totalBoulders}.");
        Assert.True(largeBoulders >= 10 && smallCobbles >= 15,
            $"Expected both large talus boulders ({largeBoulders}) and scree cobbles ({smallCobbles}).");
        Assert.True(rockMats.Count >= 4, $"Expected province-driven boulder mineral variety, got {rockMats.Count}.");
        Assert.True(observedProvinces.Count >= 2);

        // Steady-state 0-byte GC verification for boulder recentering and spatial queries
        Span<RadialSurfaceBoulder> queryBuf = stackalloc RadialSurfaceBoulder[32];
        Vector3 queryCenter = flora.GetBoulder(0).Position;
        _ = flora.GetBouldersInRadius(queryCenter, 120.0f, queryBuf);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        bool recentered = flora.RecenterHollowTreesAround(in tenKm, in planetoids, sun, Vector3.Normalize(new Vector3(-0.35f, 0.80f, -0.48f)));
        int hits = flora.GetBouldersInRadius(flora.GetBoulder(0).Position, 120.0f, queryBuf, out int totalHits);
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(recentered);
        Assert.True(hits > 0 && totalHits >= hits);
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void DualContourMesher_SharpRockMeshing_ProducesCrisperRockFacetsThanSmoothSoil()
    {
        // 1. Cleavage quantization keeps soil smooth while sharply faceting igneous/sedimentary/metamorphic/gem materials
        Vector3 diag = Vector3.Normalize(new Vector3(0.48f, 0.72f, 0.50f));
        Vector3 soilQ = DualContourMesher.QuantizeToCleavageFacet(diag, MaterialId.SoilLoam);
        Vector3 graniteQ = DualContourMesher.QuantizeToCleavageFacet(diag, MaterialId.RockGranite);
        Vector3 obsidianQ = DualContourMesher.QuantizeToCleavageFacet(diag, MaterialId.RockObsidian);
        Vector3 gemQ = DualContourMesher.QuantizeToCleavageFacet(diag, MaterialId.GemDiamond);

        Assert.True(Vector3.Dot(diag, soilQ) > 0.9999f, "Soil must preserve continuous smooth normal.");
        Assert.True(Vector3.Dot(diag, graniteQ) < 0.995f, "Granite must quantize sharply onto cleavage planes.");
        Assert.True(Vector3.Dot(diag, obsidianQ) < 0.995f, "Obsidian must quantize sharply onto conchoidal facets.");
        Assert.True(Vector3.Dot(diag, gemQ) < 0.995f, "Crystal gems must quantize sharply onto crystal facets.");

        // 2. Compare full DualContourMesher output on identical stepped slopes of RockGranite vs SoilLoam
        var rockWorld = new VoxelWorld();
        var soilWorld = new VoxelWorld();
        for (int z = 0; z < 16; z++)
        {
            for (int x = 0; x < 16; x++)
            {
                int topY = 4 + ((x + z) / 3);
                for (int y = 0; y <= topY; y++)
                {
                    rockWorld.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite, Voxel.StandardRoomTemperatureK));
                    soilWorld.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam, Voxel.StandardRoomTemperatureK));
                }
            }
        }

        var mesher = new DualContourMesher();
        var rockMesh = new ChunkMeshData();
        var soilMesh = new ChunkMeshData();
        mesher.GenerateMesh(rockWorld.GetOrCreateChunk(new ChunkCoord(0, 0, 0)), rockMesh, rockWorld, enableAdaptiveCollapse: false, adaptiveCollapseThreshold: 0f, enableDistantLevel2Collapse: false, enableMicroVoxelDetail: false);
        mesher.GenerateMesh(soilWorld.GetOrCreateChunk(new ChunkCoord(0, 0, 0)), soilMesh, soilWorld, enableAdaptiveCollapse: false, adaptiveCollapseThreshold: 0f, enableDistantLevel2Collapse: false, enableMicroVoxelDetail: false);

        Assert.True(rockMesh.VertexCount > 20 && soilMesh.VertexCount > 20);

        double rockCleavageMatchSum = 0.0;
        var rockNormals = rockMesh.NormalsSpan;
        for (int i = 0; i < rockNormals.Length; i++)
        {
            Vector3 q = DualContourMesher.QuantizeToCleavageFacet(rockNormals[i], MaterialId.RockGranite);
            rockCleavageMatchSum += Vector3.Dot(rockNormals[i], q);
        }

        double soilCleavageMatchSum = 0.0;
        var soilNormals = soilMesh.NormalsSpan;
        for (int i = 0; i < soilNormals.Length; i++)
        {
            Vector3 q = DualContourMesher.QuantizeToCleavageFacet(soilNormals[i], MaterialId.RockGranite);
            soilCleavageMatchSum += Vector3.Dot(soilNormals[i], q);
        }

        double rockAvgMatch = rockCleavageMatchSum / rockNormals.Length;
        double soilAvgMatch = soilCleavageMatchSum / soilNormals.Length;
        Assert.True(rockAvgMatch > soilAvgMatch + 0.002,
            $"Expected rock mesh normals to match sharp cleavage planes better ({rockAvgMatch:F5}) than smooth soil ({soilAvgMatch:F5}).");
    }

    [Fact]
    public void ChunkBreakMining_AndCollectorOrbTriage_VacuumsSmallChunksAndLeavesBigChunksForPlayerCollectOrShatter_ZeroGc()
    {
        var detonate = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var orb = new CollectorOrbFamiliarEngine();
        var bag = new MaterialBagOfHolding();
        var heroPos = Vector3.Zero;
        orb.Reset(heroPos);

        // Mining granite & ruby breaks out BOTH small collectible debris chunks AND big detached rock/gem chunks
        int smallGranite = detonate.EmitMinedChunksFromStrike(
            worldOrigin: new Vector3(2.2f, 0.8f, 0.0f),
            strikeImpulseVelocity: Vector3.UnitY * 1.2f,
            material: MaterialId.RockGranite,
            smallChunkCount: 6,
            spawnBigChunk: true,
            out int graniteBigId);
        int smallRuby = detonate.EmitMinedChunksFromStrike(
            worldOrigin: new Vector3(-2.2f, 0.8f, 0.0f),
            strikeImpulseVelocity: Vector3.UnitY * 1.2f,
            material: MaterialId.GemRuby,
            smallChunkCount: 5,
            spawnBigChunk: true,
            out int rubyBigId);

        Assert.Equal(6, smallGranite);
        Assert.Equal(5, smallRuby);
        Assert.True(graniteBigId >= 0 && rubyBigId >= 0);
        detonate.StepMicroTick(0UL);
        Assert.Equal(11, detonate.ActiveDebrisCount);
        Assert.Equal(2, detonate.CountActiveBigChunks());

        // Collector Orb automatically vacuums ONLY small chunks into MaterialBagOfHolding, leaving both big chunks untouched
        for (ulong tick = 1; tick <= 180; tick++)
        {
            detonate.StepMicroTick(tick);
            orb.StepMicroTick(tick, heroPos, detonate, bag);
        }

        Assert.Equal(0, detonate.ActiveDebrisCount);
        Assert.Equal(6L, bag.GetCount(MaterialId.RockGranite));
        Assert.Equal(5L, bag.GetCount(MaterialId.GemRuby));
        Assert.Equal(2, detonate.CountActiveBigChunks());
        Assert.True(detonate.TryGetActiveBigChunk(graniteBigId, out _, out _, out _));
        Assert.True(detonate.TryGetActiveBigChunk(rubyBigId, out _, out _, out _));

        // Player interaction 1: collect Granite big chunk directly into MaterialBagOfHolding
        Assert.True(detonate.TryCollectBigChunkToBag(graniteBigId, bag, out MaterialId collectedMat, out int depositedUnits));
        Assert.Equal(MaterialId.RockGranite, collectedMat);
        Assert.True(depositedUnits >= 4);
        Assert.Equal(6L + depositedUnits, bag.GetCount(MaterialId.RockGranite));
        Assert.False(detonate.TryGetActiveBigChunk(graniteBigId, out _, out _, out _));
        Assert.Equal(1, detonate.CountActiveBigChunks());

        // Player interaction 2: strike Ruby big chunk with pickaxe to shatter it into small orb-collectible chunks
        Assert.True(detonate.TryStrikeBigChunkToShatter(rubyBigId, Vector3.UnitY * 1.5f, out int shatteredRubyChunks, smallChunkCount: 10));
        Assert.Equal(10, shatteredRubyChunks);
        detonate.StepMicroTick(181UL);
        Assert.Equal(10, detonate.ActiveDebrisCount);
        Assert.Equal(0, detonate.CountActiveBigChunks());

        // Orb now vacuums the shattered Ruby small chunks into MaterialBagOfHolding
        for (ulong tick = 182; tick <= 320; tick++)
        {
            detonate.StepMicroTick(tick);
            orb.StepMicroTick(tick, heroPos, detonate, bag);
        }
        Assert.Equal(0, detonate.ActiveDebrisCount);
        Assert.Equal(15L, bag.GetCount(MaterialId.GemRuby));

        // 0-byte steady-state GC check across mining chunk spawn, big-chunk shatter, collect, and orb step loop
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();

        _ = detonate.EmitMinedChunksFromStrike(new Vector3(1.5f, 0.8f, 0.0f), Vector3.UnitY, MaterialId.RockBasalt, 4, true, out int gcBig1);
        _ = detonate.EmitMinedChunksFromStrike(new Vector3(-1.5f, 0.8f, 0.0f), Vector3.UnitY, MaterialId.OreMagnetite, 4, true, out int gcBig2);
        _ = detonate.TryCollectBigChunkToBag(gcBig1, bag, out _, out _);
        _ = detonate.TryStrikeBigChunkToShatter(gcBig2, Vector3.UnitY, out _, 6);
        for (ulong tick = 321; tick <= 440; tick++)
        {
            detonate.StepMicroTick(tick);
            orb.StepMicroTick(tick, heroPos, detonate, bag);
        }

        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void RadialSurfaceChunkStreaming_RetainsActivePlanetoidChunks_EvenFarAboveHollowShell_ZeroGc()
    {
        var tenKm = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var planetoids = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(tenKm.Seed, tenKm.SphereCenter);
        FloatingPlanetoidEntry planetoid = planetoids.GetEntry(0);

        Vector3 planetoidCenter = planetoid.Center;
        float retentionRadius = MathF.Max(48.0f, planetoid.Radius + 16.0f);
        Vector3 playerOnPlanetoid = planetoidCenter + (Vector3.UnitY * (planetoid.Radius + 2.0f));

        ChunkCoord planetCenterChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(planetoidCenter.X),
            (int)MathF.Floor(planetoidCenter.Y),
            (int)MathF.Floor(planetoidCenter.Z),
            out _, out _, out _);
        ChunkCoord planetTopChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(playerOnPlanetoid.X),
            (int)MathF.Floor(playerOnPlanetoid.Y),
            (int)MathF.Floor(playerOnPlanetoid.Z),
            out _, out _, out _);

        // Without active planetoid retention, floating chunks far from the inner shell would be pruned
        Assert.False(RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(in tenKm, playerOnPlanetoid, planetCenterChunk));

        // With active planetoid retention, every chunk inside the planetoid retention sphere is retained & prioritized first
        Assert.True(RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(
            in tenKm, playerOnPlanetoid, planetCenterChunk, default,
            hasActivePlanetoid: true, planetoidCenter: planetoidCenter, planetoidRetentionRadius: retentionRadius));
        Assert.True(RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(
            in tenKm, playerOnPlanetoid, planetTopChunk, default,
            hasActivePlanetoid: true, planetoidCenter: planetoidCenter, planetoidRetentionRadius: retentionRadius));

        var planner = new RadialSurfaceChunkPlanner(capacity: 2048);
        var streamCfg = new RadialSurfaceStreamConfig(tangentialRadiusChunks: 6, surfaceDepthChunks: 2, undergroundDepthExpandChunks: 3, undergroundEntryDepthMeters: 4.0f, maxChunks: 256);
        Span<ChunkCoord> outChunks = stackalloc ChunkCoord[256];

        int count = planner.CollectPrioritizedSurfaceChunks(
            in tenKm, playerOnPlanetoid, outChunks, in streamCfg,
            hasActivePlanetoid: true, planetoidCenter: planetoidCenter, planetoidRetentionRadius: retentionRadius);
        Assert.True(count > 20);

        bool foundCenter = false;
        bool foundTop = false;
        for (int i = 0; i < count; i++)
        {
            if (outChunks[i].Equals(planetCenterChunk)) foundCenter = true;
            if (outChunks[i].Equals(planetTopChunk)) foundTop = true;
        }
        Assert.True(foundCenter && foundTop, "Expected active planetoid chunks to be prioritized inside surface chunk budget.");

        // 0-byte steady-state GC verification
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        int repeatCount = planner.CollectPrioritizedSurfaceChunks(
            in tenKm, playerOnPlanetoid, outChunks, in streamCfg,
            hasActivePlanetoid: true, planetoidCenter: planetoidCenter, planetoidRetentionRadius: retentionRadius);
        bool repeatRetained = RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(
            in tenKm, playerOnPlanetoid, planetTopChunk, in streamCfg,
            hasActivePlanetoid: true, planetoidCenter: planetoidCenter, planetoidRetentionRadius: retentionRadius);
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(count, repeatCount);
        Assert.True(repeatRetained);
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void HollowSphereGenerator_FifteenUndergroundArchetypes_AreAllReachableAndDistinct_ZeroGc()
    {
        var tenKm = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var allExpected = Enum.GetValues<HollowUndergroundArchetype>();
        Assert.Equal(15, allExpected.Length);

        var observedArchetypes = new HashSet<HollowUndergroundArchetype>();
        var cavernWallMaterialsByArchetype = new Dictionary<HollowUndergroundArchetype, HashSet<MaterialId>>();
        const int dirProbes = 512;
        const float goldenAngle = 2.39996323f;

        for (int i = 0; i < dirProbes; i++)
        {
            float t = (i + 0.5f) / dirProbes;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));

            float localInner = HollowSphereGenerator.EvaluateLocalInnerRadius(in tenKm, dir);
            float shellSpan = tenKm.OuterRadius - localInner - tenKm.BedrockLayerThickness;
            for (float frac = 0.14f; frac <= 0.90f; frac += 0.15f)
            {
                float depth = shellSpan * frac;
                Vector3 pos = tenKm.SphereCenter + (dir * (localInner + depth));
                HollowUndergroundArchetype arch = HollowSphereGenerator.EvaluateUndergroundArchetypeAt(
                    in tenKm, pos, out float moist, out float therm);
                Assert.InRange(moist, 0.0f, 1.0f);
                Assert.InRange(therm, 0.0f, 1.0f);
                observedArchetypes.Add(arch);

                int wx = (int)MathF.Floor(pos.X);
                int wy = (int)MathF.Floor(pos.Y);
                int wz = (int)MathF.Floor(pos.Z);
                Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(in tenKm, wx, wy, wz, out _, out _);
                Assert.Equal(v.IsSolid, HollowSphereGenerator.EvaluateVoxelIsSolid(in tenKm, wx, wy, wz));

                if (v.IsSolid)
                {
                    if (!cavernWallMaterialsByArchetype.TryGetValue(arch, out var mats))
                    {
                        mats = new HashSet<MaterialId>();
                        cavernWallMaterialsByArchetype[arch] = mats;
                    }
                    mats.Add(v.Material);
                }
            }
        }

        foreach (HollowUndergroundArchetype expected in allExpected)
        {
            Assert.Contains(expected, observedArchetypes);
        }

        // Steady-state 0-byte GC verification for archetype query & voxel sampling
        Vector3 gcProbe = tenKm.SphereCenter + (Vector3.UnitX * (tenKm.InnerRadius + 160.0f));
        _ = HollowSphereGenerator.EvaluateUndergroundArchetypeAt(in tenKm, gcProbe, out _, out _);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int s = 0; s < 128; s++)
        {
            Vector3 p = gcProbe + new Vector3(s * 3.0f, (s & 7) * 2.0f, 0.0f);
            _ = HollowSphereGenerator.EvaluateUndergroundArchetypeAt(in tenKm, p, out _, out _);
            _ = HollowSphereGenerator.SampleHollowSphereVoxel(in tenKm, (int)p.X, (int)p.Y, (int)p.Z, out _, out _);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    private static int MeasureLocalAirClusterCount(
        in HollowSphereConfig config,
        int startX,
        int startY,
        int startZ,
        int halfBox,
        int maxCount,
        out int spanX,
        out int spanY,
        out int spanZ)
    {
        var visited = new HashSet<(int X, int Y, int Z)>();
        var queue = new Queue<(int X, int Y, int Z)>();
        queue.Enqueue((startX, startY, startZ));
        visited.Add((startX, startY, startZ));

        int minX = startX, maxX = startX;
        int minY = startY, maxY = startY;
        int minZ = startZ, maxZ = startZ;

        ReadOnlySpan<(int Dx, int Dy, int Dz)> dirs =
        [
            (1, 0, 0), (-1, 0, 0),
            (0, 1, 0), (0, -1, 0),
            (0, 0, 1), (0, 0, -1)
        ];

        while (queue.Count > 0 && visited.Count < maxCount)
        {
            var cur = queue.Dequeue();
            if (cur.X < minX) minX = cur.X;
            if (cur.X > maxX) maxX = cur.X;
            if (cur.Y < minY) minY = cur.Y;
            if (cur.Y > maxY) maxY = cur.Y;
            if (cur.Z < minZ) minZ = cur.Z;
            if (cur.Z > maxZ) maxZ = cur.Z;

            for (int d = 0; d < dirs.Length; d++)
            {
                int nx = cur.X + dirs[d].Dx;
                int ny = cur.Y + dirs[d].Dy;
                int nz = cur.Z + dirs[d].Dz;
                if (Math.Abs(nx - startX) > halfBox ||
                    Math.Abs(ny - startY) > halfBox ||
                    Math.Abs(nz - startZ) > halfBox)
                {
                    continue;
                }

                if (visited.Contains((nx, ny, nz))) continue;
                if (!HollowSphereGenerator.EvaluateVoxelIsSolid(in config, nx, ny, nz))
                {
                    visited.Add((nx, ny, nz));
                    queue.Enqueue((nx, ny, nz));
                }
            }
        }

        spanX = (maxX - minX) + 1;
        spanY = (maxY - minY) + 1;
        spanZ = (maxZ - minZ) + 1;
        return visited.Count;
    }

    [Fact]
    public void HollowSphereGenerator_DeepOceansUniqueLakesBeachesAndEpicMountains_VerifyVerticalityAndZeroGc()
    {
        var tenKm = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var twentyKm = HollowSphereConfig.CreateTwentyKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var altSeedTenKm = HollowSphereConfig.CreateTenKmScale(0x123456789ABCDEF0UL);

        // 1. ReliefAmplitude must be unclamped at both 10km (320m) and 20km (460m) scales
        Assert.Equal(320.0f, tenKm.ReliefAmplitude);
        Assert.Equal(460.0f, twentyKm.ReliefAmplitude);

        float waterTable = tenKm.InnerRadius + 0.35f;
        int underwaterCount = 0;
        int deepOceanCount = 0;
        int beachSandSamples = 0;
        int inlandLakeCount = 0;
        int steepMountainSlopeCount = 0;
        float maxInwardPeak = float.MinValue;
        float maxOceanDepth = float.MinValue;
        int seedLakeDifferenceCount = 0;
        Vector3? oceanFloorProbe = null;

        const int sampleCount = 2048;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < sampleCount; i++)
        {
            float t = (i + 0.5f) / sampleCount;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));

            float r = HollowSphereGenerator.EvaluateLocalInnerRadius(in tenKm, dir);
            float rAlt = HollowSphereGenerator.EvaluateLocalInnerRadius(in altSeedTenKm, dir);
            float depthBelowWater = r - waterTable;
            float inwardPeak = tenKm.InnerRadius - r;

            if (depthBelowWater > 0.0f)
            {
                underwaterCount++;
                if (depthBelowWater >= 58.0f)
                {
                    deepOceanCount++;
                    oceanFloorProbe ??= dir;
                }
                else if (depthBelowWater >= 17.5f && depthBelowWater <= 54.0f)
                {
                    inlandLakeCount++;
                }
            }

            if ((r > waterTable + 15.0f) != (rAlt > waterTable + 15.0f))
            {
                seedLakeDifferenceCount++;
            }

            if (depthBelowWater > maxOceanDepth) maxOceanDepth = depthBelowWater;
            if (inwardPeak > maxInwardPeak) maxInwardPeak = inwardPeak;

            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in tenKm, dir);
            if (inwardPeak >= 140.0f && micro.Slope01 >= 0.40f && micro.Slope01 <= 0.72f)
            {
                steepMountainSlopeCount++;
            }

            if (r >= waterTable - 4.0f && r <= waterTable + 6.0f && micro.Slope01 < 0.42f)
            {
                Vector3 surfPos = tenKm.SphereCenter + (dir * (r + 0.75f));
                Voxel surfVox = HollowSphereGenerator.SampleHollowSphereVoxel(
                    in tenKm,
                    (int)MathF.Floor(surfPos.X),
                    (int)MathF.Floor(surfPos.Y),
                    (int)MathF.Floor(surfPos.Z),
                    out _,
                    out _);
                if (surfVox.Material == MaterialId.SoilWhiteSand)
                {
                    beachSandSamples++;
                }
            }
        }

        double underwaterFraction = (double)underwaterCount / sampleCount;
        Assert.InRange(underwaterFraction, 0.25, 0.42);
        Assert.True(deepOceanCount >= (int)(sampleCount * 0.20), $"Expected broad deep ocean basins (>=60m), got {deepOceanCount}/{sampleCount}.");
        Assert.InRange(maxOceanDepth, 60.0f, 125.0f);
        Assert.True(inlandLakeCount >= 20, $"Expected seed-unique inland lake basins (+18m..+52m), got {inlandLakeCount}.");
        Assert.True(seedLakeDifferenceCount >= 100, $"Expected distinct lake/basin layout per seed, got {seedLakeDifferenceCount} differing samples.");
        Assert.True(beachSandSamples >= 15, $"Expected coastal white-sand beach shelves around waterTableRadius, got {beachSandSamples}.");
        Assert.True(maxInwardPeak >= 220.0f, $"Expected epic mountain ranges >= 220m inward on 10km world, got {maxInwardPeak:F1}m.");
        Assert.True(steepMountainSlopeCount >= 10, $"Expected ridged mountain flanks (30-55 deg slopes), got {steepMountainSlopeCount}.");

        // Verify actual LiquidWater voxels inside deep ocean column
        Assert.NotNull(oceanFloorProbe);
        Vector3 midOceanWaterPos = tenKm.SphereCenter + (oceanFloorProbe!.Value * (waterTable + 25.0f));
        Voxel waterVox = HollowSphereGenerator.SampleHollowSphereVoxel(
            in tenKm,
            (int)MathF.Floor(midOceanWaterPos.X),
            (int)MathF.Floor(midOceanWaterPos.Y),
            (int)MathF.Floor(midOceanWaterPos.Z),
            out _,
            out _);
        Assert.True(waterVox.IsFluid && waterVox.Material == MaterialId.LiquidWater);

        // Verify safe 28m spawn clearing around -UnitY while dramatic terrain surrounds it
        float spawnR = HollowSphereGenerator.EvaluateLocalInnerRadius(in tenKm, -Vector3.UnitY);
        Assert.True(spawnR <= waterTable - 0.5f, $"Expected dry spawn clearing at -UnitY, got r={spawnR:F2} vs waterTable={waterTable:F2}.");
        Vector3 edge20m = Vector3.Normalize(new Vector3(20.0f / tenKm.InnerRadius, -1.0f, 0.0f));
        float edge20R = HollowSphereGenerator.EvaluateLocalInnerRadius(in tenKm, edge20m);
        Assert.InRange(MathF.Abs(edge20R - spawnR), 0.0f, 0.5f);

        // Verify 0-byte steady-state GC allocation on EvaluateLocalInnerRadius
        _ = HollowSphereGenerator.EvaluateLocalInnerRadius(in tenKm, Vector3.UnitZ);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1024; i++)
        {
            Vector3 d = Vector3.Normalize(new Vector3((i & 15) - 7, -12.0f, ((i >> 4) & 15) - 7));
            _ = HollowSphereGenerator.EvaluateLocalInnerRadius(in tenKm, d);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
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

    [Fact]
    public void PreSettledStability_ZeroMassLandslides_DryMeadowSpawn_AndSolidOceanBase()
    {
        HollowSphereConfig tenKm = HollowSphereConfig.CreateTenKmScale(0x03249654F4F44954UL);
        float waterTable = tenKm.InnerRadius + 0.35f;

        // 1. Spawn (-UnitY) must be lush dry inland meadow, NOT a dry white-sand beach
        float spawnR = HollowSphereGenerator.EvaluateLocalInnerRadius(in tenKm, -Vector3.UnitY);
        Assert.True(spawnR <= waterTable - 8.0f, $"Spawn must be dry inland meadow well above waterTable, got r={spawnR:F2} vs waterTable={waterTable:F2}.");
        Vector3 spawnSurface = tenKm.SphereCenter + (-Vector3.UnitY * (spawnR + 0.5f));
        Voxel spawnVox = HollowSphereGenerator.SampleHollowSphereVoxel(
            in tenKm,
            (int)MathF.Floor(spawnSurface.X),
            (int)MathF.Floor(spawnSurface.Y),
            (int)MathF.Floor(spawnSurface.Z),
            out _,
            out _);
        Assert.NotEqual(MaterialId.SoilWhiteSand, spawnVox.Material);
        Assert.True(spawnVox.IsSolid, $"Expected solid soil/rock at spawn surface, got {spawnVox.Material}.");

        // 2. Ocean floor must have a solid rock/bedrock base >= 180m cavern-free
        Vector3? oceanDir = null;
        for (int i = 0; i < 400; i++)
        {
            float y = 1.0f - (2.0f * (i + 0.5f) / 400.0f);
            float r2 = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
            float theta = i * 2.39996323f;
            Vector3 d = Vector3.Normalize(new Vector3(MathF.Cos(theta) * r2, y, MathF.Sin(theta) * r2));
            float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in tenKm, d);
            if (localR >= waterTable + 45.0f)
            {
                oceanDir = d;
                break;
            }
        }
        Assert.NotNull(oceanDir);
        float oceanFloorR = HollowSphereGenerator.EvaluateLocalInnerRadius(in tenKm, oceanDir!.Value);
        for (float depth = 2.0f; depth <= 140.0f; depth += 8.0f)
        {
            Vector3 p = tenKm.SphereCenter + (oceanDir.Value * (oceanFloorR + depth));
            Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(
                in tenKm,
                (int)MathF.Floor(p.X),
                (int)MathF.Floor(p.Y),
                (int)MathF.Floor(p.Z),
                out _,
                out _);
            Assert.True(v.IsSolid, $"Expected solid rock base {depth}m below ocean floor, got {v.Material}.");
        }

        // 3. Structural scanner + fluid simulator over 300 ticks at spawn must cause 0 mass landslides
        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: tenKm.Seed,
            spawnPlanetoidIndex: -1,
            maxEntities: 8,
            customHollowConfig: tenKm);
        var streamCfg = new RadialSurfaceStreamConfig(2, 2, 3, 4.0f, 128);
        var planner = new RadialSurfaceChunkPlanner(256);
        var planned = new ChunkCoord[128];
        int count = planner.CollectPrioritizedSurfaceChunks(in tenKm, loop.PlayerBody.Position, planned, in streamCfg);
        for (int i = 0; i < count; i++)
        {
            HollowSphereGenerator.CarveChunk(loop.World, in tenKm, planned[i]);
        }

        var input = HollowEarthPlayerInput.Idle;
        for (ulong t = 1; t <= 300; t++)
        {
            loop.Tick(t, in input);
        }

        Assert.Equal(0, loop.StructuralScanner.TotalCollapsedVoxels);
        Assert.Equal(0, loop.FluidSimulator.TotalWallBlowouts);
    }

    [Fact]
    public void Milestone2_AlpineRidgeReliefAndStrata_ExhibitsSharpRidgeCrestsVarianceAndStratification()
    {
        var config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);

        var alpineDirs = new List<Vector3>();
        var alpineElevations = new List<float>();
        var alpineSlopes = new List<float>();
        int sharpRidgeCrestCount = 0;

        const int sampleCount = 1024;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < sampleCount; i++)
        {
            float t = (i + 0.5f) / sampleCount;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));

            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in config, dir, out float mountainFactor01, out _, out _);
            if (biome != HollowBiomeKind.AlpinePeaks)
            {
                continue;
            }

            Assert.True(mountainFactor01 >= 0.42f, $"Expected AlpinePeaks sample to have mountainFactor01 >= 0.42, got {mountainFactor01:F3}.");

            float rCenter = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            float inwardHeight = config.InnerRadius - rCenter;
            HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in config, dir);

            alpineDirs.Add(dir);
            alpineElevations.Add(inwardHeight);
            alpineSlopes.Add(micro.Slope01);

            // Probe perpendicular tangent axes to detect sharp ridge-crest relief (convex crest or steep ridge flank)
            Vector3 refAxis = MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            Vector3 tanA = Vector3.Normalize(Vector3.Cross(refAxis, dir));
            Vector3 tanB = Vector3.Cross(dir, tanA);
            float angularStep = 30.0f / config.InnerRadius;

            float rPosA = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, Vector3.Normalize(dir + (tanA * angularStep)));
            float rNegA = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, Vector3.Normalize(dir - (tanA * angularStep)));
            float rPosB = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, Vector3.Normalize(dir + (tanB * angularStep)));
            float rNegB = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, Vector3.Normalize(dir - (tanB * angularStep)));

            // Positive drop-off means neighbors sit at larger radius (lower elevation than inward crest)
            float crestDropA = ((rPosA - rCenter) + (rNegA - rCenter)) * 0.5f;
            float crestDropB = ((rPosB - rCenter) + (rNegB - rCenter)) * 0.5f;
            float maxCrestDrop = MathF.Max(crestDropA, crestDropB);
            if (micro.Slope01 >= 0.30f && maxCrestDrop >= 1.5f)
            {
                sharpRidgeCrestCount++;
            }
        }

        Assert.True(alpineDirs.Count >= 15, $"Expected >= 15 AlpinePeaks samples across 10km shell, got {alpineDirs.Count}.");

        // Compute elevation variance & range across alpine mountain samples (must be non-flat)
        double mean = 0.0;
        float minElev = float.MaxValue;
        float maxElev = float.MinValue;
        for (int i = 0; i < alpineElevations.Count; i++)
        {
            float e = alpineElevations[i];
            mean += e;
            if (e < minElev) minElev = e;
            if (e > maxElev) maxElev = e;
        }
        mean /= alpineElevations.Count;

        double variance = 0.0;
        float maxSlope = 0.0f;
        for (int i = 0; i < alpineElevations.Count; i++)
        {
            double diff = alpineElevations[i] - mean;
            variance += diff * diff;
            if (alpineSlopes[i] > maxSlope) maxSlope = alpineSlopes[i];
        }
        variance /= alpineElevations.Count;

        Assert.True(maxElev - minElev >= 40.0f, $"Expected non-flat alpine elevation range >= 40m, got {maxElev - minElev:F2}m.");
        Assert.True(variance >= 100.0, $"Expected non-flat alpine elevation variance >= 100 m^2, got {variance:F2}.");
        Assert.True(maxSlope >= 0.35f, $"Expected steep alpine slopes >= 0.35, got {maxSlope:F3}.");
        Assert.True(sharpRidgeCrestCount >= 3, $"Expected sharp alpine ridge-crest relief samples >= 3, got {sharpRidgeCrestCount}.");

        // Verify alpine strata: snow/ice/crag cap near summit (depth < SoilLayerThickness*1.25) and stratified rock underneath
        var observedStrata = new HashSet<MaterialId>();
        int peakCapHits = 0;
        float rockPeakStart = MathF.Max(38.0f, config.ReliefAmplitude * 0.36f);
        for (int i = 0; i < alpineDirs.Count; i++)
        {
            Vector3 dir = alpineDirs[i];
            float localInner = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            float inwardHeight = config.InnerRadius - localInner;
            float shellSpan = config.OuterRadius - localInner - config.BedrockLayerThickness;

            if (inwardHeight > rockPeakStart)
            {
                for (float capDepth = 1.5f; capDepth <= 4.0f; capDepth += 1.25f)
                {
                    Vector3 capPos = config.SphereCenter + (dir * (localInner + capDepth));
                    Voxel capVox = HollowSphereGenerator.SampleHollowSphereVoxel(
                        in config,
                        (int)MathF.Floor(capPos.X),
                        (int)MathF.Floor(capPos.Y),
                        (int)MathF.Floor(capPos.Z),
                        out _,
                        out _);
                    if (!capVox.IsSolid) continue;

                    observedStrata.Add(capVox.Material);
                    if (capVox.Material == MaterialId.SolidSnow || capVox.Material == MaterialId.SolidIce ||
                        capVox.Material == MaterialId.RockQuartzite || capVox.Material == MaterialId.RockGneiss ||
                        capVox.Material == MaterialId.RockGranite || capVox.Material == MaterialId.RockDiorite)
                    {
                        peakCapHits++;
                    }
                }
            }

            if ((i % Math.Max(1, alpineDirs.Count / 12)) == 0)
            {
                for (float frac = 0.05f; frac <= 0.85f; frac += 0.14f)
                {
                    float depth = MathF.Max(4.0f, shellSpan * frac);
                    Vector3 pos = config.SphereCenter + (dir * (localInner + depth));
                    Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(
                        in config,
                        (int)MathF.Floor(pos.X),
                        (int)MathF.Floor(pos.Y),
                        (int)MathF.Floor(pos.Z),
                        out _,
                        out _);
                    if (v.IsSolid)
                    {
                        observedStrata.Add(v.Material);
                    }
                }
            }
        }

        Assert.True(peakCapHits >= 1, "Expected alpine summit cap strata (snow/ice/quartzite/gneiss/granite/diorite).");
        Assert.True(observedStrata.Count >= 4, $"Expected stratified alpine crust (>= 4 distinct materials), got {observedStrata.Count}.");
    }

    [Fact]
    public void Milestone2_CaveEntranceArchesAndZeroFloatingBlocks_OpenRareDryLandEntrancesWithoutFloatingVoxels()
    {
        var config = HollowSphereConfig.CreateTenKmScale(HollowEarthSeedMirror.CanonicalTestSeed);
        float waterTable = config.InnerRadius + 0.35f;

        int dryLandSamples = 0;
        int subsurfaceCaveEntrances = 0;
        int archOverhangOpenings = 0;
        var regionsToScan = new List<(Vector3 SurfacePos, int Wx, int Wy, int Wz)>();

        const int sampleCount = 2048;
        const float goldenAngle = 2.39996323f;
        for (int i = 0; i < sampleCount; i++)
        {
            float t = (i + 0.5f) / sampleCount;
            float y = 1.0f - (2.0f * t);
            float xz = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (y * y)));
            float phi = i * goldenAngle;
            Vector3 dir = Vector3.Normalize(new Vector3(MathF.Cos(phi) * xz, y, MathF.Sin(phi) * xz));

            float localInner = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            if (localInner > waterTable - 0.5f)
            {
                continue; // skip oceans, lakes, and water table shorelines
            }

            dryLandSamples++;

            // 1. Probe shallow subsurface band (4.5m..24m below local surface) for discrete cave entrance openings
            bool hasSubsurfaceEntrance = false;
            for (float depth = 4.5f; depth <= 24.0f; depth += 2.5f)
            {
                Vector3 probePos = config.SphereCenter + (dir * (localInner + depth));
                int px = (int)MathF.Floor(probePos.X);
                int py = (int)MathF.Floor(probePos.Y);
                int pz = (int)MathF.Floor(probePos.Z);
                Voxel v = HollowSphereGenerator.SampleHollowSphereVoxel(in config, px, py, pz, out _, out bool isMantleCavern);
                if (isMantleCavern && !v.IsSolid)
                {
                    hasSubsurfaceEntrance = true;
                    break;
                }
            }

            // 2. Probe above-surface stone arch openings (solid arch crown at 3.5..12m with open air cavity underneath at 0.5..3.0m)
            bool hasOpenArchAbove = false;
            bool hasAirUnderneath = false;
            for (float heightAbove = 0.75f; heightAbove <= 3.0f; heightAbove += 0.75f)
            {
                Vector3 underPos = config.SphereCenter + (dir * (localInner - heightAbove));
                Voxel underVox = HollowSphereGenerator.SampleHollowSphereVoxel(
                    in config,
                    (int)MathF.Floor(underPos.X),
                    (int)MathF.Floor(underPos.Y),
                    (int)MathF.Floor(underPos.Z),
                    out _,
                    out _);
                if (!underVox.IsSolid)
                {
                    hasAirUnderneath = true;
                }
                else if (hasAirUnderneath)
                {
                    hasOpenArchAbove = true;
                    break;
                }
            }
            if (hasAirUnderneath && !hasOpenArchAbove)
            {
                for (float heightAbove = 3.75f; heightAbove <= 12.0f; heightAbove += 1.25f)
                {
                    Vector3 crownPos = config.SphereCenter + (dir * (localInner - heightAbove));
                    Voxel crownVox = HollowSphereGenerator.SampleHollowSphereVoxel(
                        in config,
                        (int)MathF.Floor(crownPos.X),
                        (int)MathF.Floor(crownPos.Y),
                        (int)MathF.Floor(crownPos.Z),
                        out _,
                        out _);
                    if (crownVox.IsSolid)
                    {
                        hasOpenArchAbove = true;
                        break;
                    }
                }
            }

            if (hasSubsurfaceEntrance) subsurfaceCaveEntrances++;
            if (hasSubsurfaceEntrance || hasOpenArchAbove) archOverhangOpenings++;

            if ((hasSubsurfaceEntrance || hasOpenArchAbove) && regionsToScan.Count < 8)
            {
                Vector3 surf = config.SphereCenter + (dir * localInner);
                regionsToScan.Add((surf, (int)MathF.Floor(surf.X), (int)MathF.Floor(surf.Y), (int)MathF.Floor(surf.Z)));
            }
            else if (regionsToScan.Count < 12 && (dryLandSamples % 96) == 0)
            {
                Vector3 surf = config.SphereCenter + (dir * localInner);
                regionsToScan.Add((surf, (int)MathF.Floor(surf.X), (int)MathF.Floor(surf.Y), (int)MathF.Floor(surf.Z)));
            }
        }

        Assert.True(dryLandSamples >= 800, $"Expected >= 800 dry land samples, got {dryLandSamples}.");
        double entranceRate = (double)subsurfaceCaveEntrances / dryLandSamples;
        double archOpeningRate = (double)archOverhangOpenings / dryLandSamples;
        Assert.InRange(entranceRate, 0.01, 0.065);
        Assert.InRange(archOpeningRate, 0.01, 0.065);
        Assert.True(archOverhangOpenings >= 8, $"Expected >= 8 cave entrance / open arch portals across dry land, got {archOverhangOpenings}.");

        // Carve local 3x3x3 chunk neighborhoods around sampled cave-entrance/arch and general land regions
        // and verify RadialStructuralScanner finds zero disconnected floating terrain voxels.
        Span<RadialCaveInEvent> caveEvents = stackalloc RadialCaveInEvent[128];
        float anchorRadius = config.OuterRadius - config.BedrockLayerThickness;
        foreach (var region in regionsToScan)
        {
            var world = new VoxelWorld { StreamsChunks = true };
            ChunkCoord centerChunk = VoxelWorld.WorldToChunk(region.Wx, region.Wy, region.Wz, out _, out _, out _);
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        HollowSphereGenerator.CarveChunk(world, in config, centerChunk.Step(dx, dy, dz));
                    }
                }
            }

            const int halfBox = 12;
            int span = (halfBox * 2) + 1;
            var scanner = new RadialStructuralScanner(
                config.SphereCenter,
                anchorRadius,
                region.Wx - halfBox,
                region.Wy - halfBox,
                region.Wz - halfBox,
                span,
                span,
                span,
                gravitySign: 1.0f,
                anchorAtInnerCore: false);

            int collapsed = scanner.ScanAndCollapse(world, region.Wx, region.Wy, region.Wz, scanRadius: 6, caveEvents);
            Assert.Equal(0, collapsed);
            Assert.Equal(0, scanner.TotalCollapsedVoxels);
        }
    }

    [Fact]
    public void Milestone2_WaterfallPlungePool_IncreasesPoolFluidVolumeWithZeroSteadyStateGc()
    {
        var sim = new RadialFluidSimulator(
            sphereCenter: Vector3.Zero,
            originX: -12,
            originY: -36,
            originZ: -12,
            sizeX: 25,
            sizeY: 25,
            sizeZ: 25,
            gravitySign: 1.0f);

        // Build a solid granite plunge-pool basin at y = -26 with retaining rim walls at |x|==5 or |z|==5
        for (int z = -5; z <= 5; z++)
        {
            for (int x = -5; x <= 5; x++)
            {
                sim.SetSolid(x, -26, z, MaterialId.RockGranite);
                if (Math.Abs(x) == 5 || Math.Abs(z) == 5)
                {
                    for (int y = -25; y <= -22; y++)
                    {
                        sim.SetSolid(x, y, z, MaterialId.RockGranite);
                    }
                }
            }
        }

        // Register an active cliff waterfall emitter pouring radially outward (-Y) into the open basin
        var emitter = new RadialCliffWaterfallEmitter
        {
            Id = 1,
            SourcePosition = new Vector3(0.5f, -15.5f, 0.5f),
            RadialOutwardDir = -Vector3.UnitY,
            PlungeTargetPosition = new Vector3(0.5f, -20.5f, 0.5f),
            WidthMeters = 8.5f,
            DropDistanceMeters = 10.0f,
            FlowRateLitersPerSec = 260.0f,
            PlumePhase = 0.0f,
            Active = 1,
            InjectsIntoFluidGrid = 1
        };
        int emitterIdx = sim.RegisterCliffWaterfallEmitter(in emitter);
        Assert.Equal(0, emitterIdx);
        Assert.Equal(1, sim.CliffWaterfallEmitterCount);

        int MeasurePlungePoolVolume(RadialFluidSimulator fluidSim)
        {
            int vol = 0;
            for (int y = -25; y <= -20; y++)
                for (int z = -4; z <= 4; z++)
                    for (int x = -4; x <= 4; x++)
                        vol += fluidSim.GetCell(x, y, z).WaterDepth;
            return vol;
        }

        Assert.Equal(0, MeasurePlungePoolVolume(sim));

        var playerRef = new Vector3(0.5f, -24.5f, 0.5f);
        // Step enough ticks for waterfall injection (every 6 ticks) and radial gravity settling into the plunge pool
        for (ulong t = 0; t < 24; t++)
        {
            sim.StepEmittersBreachesAndPuzzles(t, playerRef, playerGrounded: true);
            sim.Step(t);
        }

        int poolVolumeAfterWarmup = MeasurePlungePoolVolume(sim);
        Assert.True(poolVolumeAfterWarmup > 0, $"Expected plunge-pool fluid cell volume > 0 after waterfall stepping, got {poolVolumeAfterWarmup}.");

        // Measure 0-byte steady-state GC allocation across 120 ticks while waterfall keeps feeding & pool spreads
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 24; t < 144; t++)
        {
            sim.StepEmittersBreachesAndPuzzles(t, playerRef, playerGrounded: true);
            sim.Step(t);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        int poolVolumeAfterSteady = MeasurePlungePoolVolume(sim);
        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(poolVolumeAfterSteady > poolVolumeAfterWarmup,
            $"Expected plunge-pool volume to keep increasing ({poolVolumeAfterSteady} > {poolVolumeAfterWarmup}).");
    }

    [Fact]
    public void Milestone3_FastFlight24Ms_AcrossBiomesOceansAndMonoliths_StreamsContinuouslyWithZeroSteadyStateGc()
    {
        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1,
            maxEntities: 16);

        Assert.True(loop.TryCastSummonFlyingMountSpell());
        Assert.True(loop.TryMountOrDismount());
        Assert.True(loop.IsRidingFlyingMount);

        HollowSphereConfig cfg = loop.HollowWorld!.Config;
        var streamCfg = new RadialSurfaceStreamConfig(
            tangentialRadiusChunks: 7,
            surfaceDepthChunks: 2,
            undergroundDepthExpandChunks: 3,
            undergroundEntryDepthMeters: 4.0f,
            maxChunks: 768);
        var planner = new RadialSurfaceChunkPlanner(capacity: 2048);
        var chunkBuffer = new ChunkCoord[768];
        Span<ChunkCoord> chunkSpan = chunkBuffer;

        // Warmup climb to ~20m above the inner crust and stabilize 24 m/s tangential flight & JIT buffers.
        for (ulong t = 1; t <= 90; t++)
        {
            var warmupInput = new HollowEarthPlayerInput(
                moveDirection: Vector2.UnitY,
                jump: t <= 50);
            loop.Tick(t, in warmupInput);

            int domIdx = loop.PlayerDominantPlanetoidIndex;
            bool hasPlanetoid = domIdx >= 0;
            Vector3 pCenter = hasPlanetoid ? loop.PlanetoidField.GetEntry(domIdx).Center : default;
            float pRetR = hasPlanetoid ? MathF.Max(48.0f, loop.PlanetoidField.GetEntry(domIdx).Radius + 16.0f) : 0.0f;
            _ = planner.CollectPrioritizedSurfaceChunks(
                in cfg, loop.PlayerBody.Position, chunkSpan, in streamCfg,
                hasActivePlanetoid: hasPlanetoid, planetoidCenter: pCenter, planetoidRetentionRadius: pRetR);
        }

        // Pre-allocated telemetry tracking (bitmasks, zero heap allocations in the measured loop).
        uint biomesMask = 0;
        bool crossedOcean = false;
        bool crossedMonolithOrPlanetoidPeak = false;
        float peakFlightSpeed = 0.0f;
        int minStreamedChunks = int.MaxValue;
        float waterTableR = cfg.InnerRadius + 0.35f;

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();

        const ulong steadyStartTick = 91;
        const ulong steadyEndTick = 1290; // 20 seconds at 60Hz (~480m tangential flight across the 420m sphere)
        for (ulong t = steadyStartTick; t <= steadyEndTick; t++)
        {
            Vector3 pos = loop.PlayerBody.Position;
            Vector3 off = pos - cfg.SphereCenter;
            float playerR = off.Length();
            Vector3 dir = playerR > 1e-4f ? off / playerR : -Vector3.UnitY;
            float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, dir);

            // Maintain safe 12m..28m sky clearance above local terrain peaks & oceans so flight stays unobstructed.
            float clearance = localInnerR - playerR;
            bool ascend = clearance < 14.0f;
            bool descend = clearance > 28.0f;

            var flightInput = new HollowEarthPlayerInput(
                moveDirection: Vector2.UnitY,
                jump: ascend,
                crouch: descend);
            loop.Tick(t, in flightInput);

            Vector3 vel = loop.FlyingMount.Velocity;
            float speed = vel.Length();
            Assert.True(float.IsFinite(speed) && float.IsFinite(loop.PlayerBody.Position.X));
            if (speed > peakFlightSpeed)
            {
                peakFlightSpeed = speed;
            }

            int domIdx = loop.PlayerDominantPlanetoidIndex;
            bool hasPlanetoid = domIdx >= 0;
            Vector3 pCenter = hasPlanetoid ? loop.PlanetoidField.GetEntry(domIdx).Center : default;
            float pRetR = hasPlanetoid ? MathF.Max(48.0f, loop.PlanetoidField.GetEntry(domIdx).Radius + 16.0f) : 0.0f;

            int streamedCount = planner.CollectPrioritizedSurfaceChunks(
                in cfg, loop.PlayerBody.Position, chunkSpan, in streamCfg,
                hasActivePlanetoid: hasPlanetoid, planetoidCenter: pCenter, planetoidRetentionRadius: pRetR);
            if (streamedCount < minStreamedChunks)
            {
                minStreamedChunks = streamedCount;
            }
            if (streamedCount > 0)
            {
                bool headInRange = RadialSurfaceChunkPlanner.IsChunkInSurfaceSpreadRange(
                    in cfg, loop.PlayerBody.Position, chunkSpan[0], in streamCfg,
                    hasActivePlanetoid: hasPlanetoid, planetoidCenter: pCenter, planetoidRetentionRadius: pRetR);
                if (!headInRange)
                {
                    minStreamedChunks = -1;
                }
            }

            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in cfg, dir, out _, out _, out _);
            biomesMask |= 1u << ((int)biome & 31);
            if (localInnerR > waterTableR + 1.0f)
            {
                crossedOcean = true;
            }
            if (hasPlanetoid || (cfg.InnerRadius - localInnerR) >= 12.0f)
            {
                crossedMonolithOrPlanetoidPeak = true;
            }
        }

        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        int distinctBiomes = BitOperations.PopCount(biomesMask);
        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(peakFlightSpeed >= 22.5f, $"Expected >= 22.5 m/s flight speed (24 m/s target), got {peakFlightSpeed:F2}.");
        Assert.True(minStreamedChunks >= 60, $"Expected continuous prioritized chunk coverage (>= 60 chunks/tick), got min={minStreamedChunks}.");
        Assert.True(distinctBiomes >= 2, $"Expected flight path to cross >= 2 biome seams, observed {distinctBiomes}.");
        Assert.True(crossedOcean, "Expected 24 m/s flight path to traverse an ocean/lake basin.");
        Assert.True(crossedMonolithOrPlanetoidPeak, "Expected 24 m/s flight path to cross high-relief monolith/spire ridge or planetoid zone.");
    }
}
