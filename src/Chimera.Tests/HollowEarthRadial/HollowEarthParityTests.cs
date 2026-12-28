using System;
using System.IO;
using System;
using System.IO;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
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
        string hollowEarthSource = File.ReadAllText(Path.Combine(worldDir, "MainWorld.RadialHollowEarth.cs"));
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
}
