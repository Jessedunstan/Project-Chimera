using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class CoastalEcologyEngineTests
{
    private sealed class BeachTestVoxelVolume : IVoxelVolume
    {
        private readonly Voxel _sand = Voxel.CreateSolid(MaterialId.SoilWhiteSand);
        private readonly Voxel _rock = Voxel.CreateSolid(MaterialId.RockLimestone);
        private readonly Voxel _water = Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255);

        public bool PlaceWallAtX4 { get; set; }

        public Voxel GetVoxel(int x, int y, int z)
        {
            if (y <= 0)
            {
                return _sand;
            }

            if (PlaceWallAtX4 && x == 4 && y <= 3)
            {
                return _rock;
            }

            if (x <= -12 && y == 1)
            {
                return _water;
            }

            return Voxel.Air;
        }
    }

    [Fact]
    public void SoilWhiteSand_RegisteredInMaterialRegistryPaletteAndNoGrassTurf()
    {
        Assert.Equal((ushort)7, (ushort)MaterialId.SoilWhiteSand);
        Assert.True(MaterialRegistry.TryGetProperties(MaterialId.SoilWhiteSand, out RawMaterialProperties props));
        Assert.Equal(MaterialCategory.Soil, props.Category);
        Assert.True(props.SolidDensity > 1200f);
        Assert.True(props.CompressiveYield > 100f);
        Assert.Equal(SingleVoxelBreakShape.SandClump, props.BreakShape);

        Vector3 color = VoxelColorPalette.GetBaseColor(MaterialId.SoilWhiteSand);
        Assert.True(MathF.Abs(color.X - 0.96f) < 0.005f, $"Expected warm-white R ~0.96, got {color.X}");
        Assert.True(MathF.Abs(color.Y - 0.94f) < 0.005f, $"Expected warm-white G ~0.94, got {color.Y}");
        Assert.True(MathF.Abs(color.Z - 0.89f) < 0.005f, $"Expected warm-white B ~0.89, got {color.Z}");

        // Verify GreedyVoxelMesher produces zero grass turf on SoilWhiteSand
        var world = new VoxelWorld();
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                world.SetVoxel(x, 15, z, Voxel.CreateSolid(MaterialId.SoilWhiteSand));
            }
        }

        VoxelChunk chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData { Coord = new ChunkCoord(0, 0, 0) };
        mesher.GenerateMesh(chunk, mesh, world);
        Assert.True(mesh.VertexCount > 0, "Expected white-sand chunk to produce solid geometry.");
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            Assert.True(float.IsFinite(mesh.UVs[i].X) && float.IsFinite(mesh.UVs[i].Y));
            // GreedyVoxelMesher sets HasGrassTurf -> UV2.Y carries LookCode; white sand must have non-turf white-sand vertex color
            Assert.True(mesh.Colors[i].X > 0.85f && mesh.Colors[i].Y > 0.85f, $"Expected warm-white sand color, got {mesh.Colors[i]}");
        }

        // Verify DualContourMesher also handles SoilWhiteSand with coreTurfW == 0 (UV.Y == -2000f)
        var dcMesher = new DualContourMesher();
        var dcMesh = new ChunkMeshData { Coord = new ChunkCoord(0, 0, 0) };
        dcMesher.GenerateMesh(chunk, dcMesh, world);
        Assert.True(dcMesh.VertexCount > 0, "Expected DualContourMesher to mesh SoilWhiteSand.");
        for (int i = 0; i < dcMesh.VertexCount; i++)
        {
            Vector2 uv = dcMesh.UVs[i];
            if (uv.X <= -1999.0f)
            {
                Assert.True(uv.Y > -2000.01f, $"SoilWhiteSand must have zero grass turf weight, got UV={uv}");
            }
        }
    }

    [Fact]
    public void GeologicalStratigraphy_CoastalShorelineAndBeach_UsesWhiteSandWithWindDuneModulation()
    {
        var strat = new GeologicalStratigraphyGenerator(HollowEarthSeedMirror.CanonicalTestSeed);
        int whiteSandHits = 0;
        int sampledShoreColumns = 0;
        float minDuneDelta = float.MaxValue;
        float maxDuneDelta = float.MinValue;

        for (int z = -256; z <= 256; z += 8)
        {
            for (int x = -256; x <= 256; x += 8)
            {
                int surfY = strat.GetSurfaceElevation(x, z);
                BiomeId biome = ContinuousBiomeBlender.GetBiomeAt(HollowEarthSeedMirror.CanonicalTestSeed, x, z);
                if (biome == BiomeId.Beach || (surfY >= strat.SeaLevelY - 2 && surfY <= strat.SeaLevelY + 3))
                {
                    sampledShoreColumns++;
                    StratumSample sample = strat.SampleVoxel(x, surfY, z);
                    if (sample.LayerType == StratigraphicLayerType.Soil && sample.EffectiveMaterial == MaterialId.SoilWhiteSand)
                    {
                        whiteSandHits++;
                    }

                    float baseH = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(HollowEarthSeedMirror.CanonicalTestSeed, x, z);
                    float fullH = strat.GetContinuousSurfaceElevation(x, z);
                    float delta = fullH - baseH;
                    if (delta < minDuneDelta) minDuneDelta = delta;
                    if (delta > maxDuneDelta) maxDuneDelta = delta;
                }
            }
        }

        Assert.True(sampledShoreColumns > 0, "Expected to find coastal shoreline / Beach columns in +-256m scan.");
        Assert.True(whiteSandHits > 0, "Expected SoilWhiteSand along coastal shoreline / Beach columns.");
        Assert.True(maxDuneDelta > 0.05f, $"Expected positive wind-swept dune modulation along beaches, max delta={maxDuneDelta}");
        Assert.True(maxDuneDelta - minDuneDelta > 0.05f, "Expected spatial variation from wind-swept beach dunes.");
    }

    [Fact]
    public void HermitCrab_ScuttlesAndCollidesWithVoxelWorldAndTucksOnPlayerProximity()
    {
        var volume = new BeachTestVoxelVolume { PlaceWallAtX4 = true };
        var engine = new CoastalEcologyEngine();
        engine.ConfigureOverworld(HollowEarthSeedMirror.CanonicalTestSeed, seaLevelY: 0.0f);

        uint largeId = engine.SpawnCritter(
            CoastalCritterKind.HermitCrabLarge,
            new Vector3(2.0f, 1.0f, 2.0f),
            headingRad: 0.0f,
            patrolRadiusMeters: 16.0f);
        uint smallId = engine.SpawnCritter(
            CoastalCritterKind.HermitCrabSmall,
            new Vector3(2.2f, 1.0f, -2.0f),
            headingRad: 0.0f,
            patrolRadiusMeters: 16.0f);

        Assert.True(largeId != 0u && smallId != 0u);

        Vector3 farPlayer = new(25.0f, 1.0f, 25.0f);
        Vector3 initialLargePos = engine.Critters[0].Position;

        // Step 60 ticks (1 second) with player far away -> crab scuttles, stays grounded, never penetrates wall at x == 4
        for (ulong t = 1; t <= 60; t++)
        {
            engine.Step(t, farPlayer, volume);
            CoastalCritterState large = engine.Critters[0];
            Assert.True(large.Position.X < 4.0f, $"Hermit crab clipped into solid rock wall at X=4 (X={large.Position.X})");
        }

        Assert.True(engine.TryGetCritter(largeId, out CoastalCritterState movedLarge));
        Assert.True(engine.TryGetCritter(smallId, out CoastalCritterState movedSmall));
        Assert.Equal(0, movedLarge.IsTuckedInShell);
        Assert.Equal(0, movedSmall.IsTuckedInShell);
        Assert.True(Vector3.Distance(initialLargePos, movedLarge.Position) > 0.25f, "Large hermit crab should scuttle when player is far.");
        Assert.Equal(1, movedLarge.IsGrounded);
        Assert.True(movedLarge.Scale > movedSmall.Scale, "HermitCrabLarge must be larger than HermitCrabSmall.");

        // Move player within 2.5m of large crab -> crab retreats into spiral shell and stops horizontal motion
        Vector3 closePlayer = movedLarge.Position + new Vector3(1.5f, 0.0f, 0.0f);
        for (ulong t = 61; t <= 90; t++)
        {
            engine.Step(t, closePlayer, volume);
        }

        Assert.True(engine.TryGetCritter(largeId, out CoastalCritterState tuckedLarge));
        Assert.Equal(1, tuckedLarge.IsTuckedInShell);
        Assert.Equal(HermitCrabBehaviorState.TuckedInShell, tuckedLarge.BehaviorState);
        Assert.True(tuckedLarge.ShellTuck01 > 0.9f, $"Expected ShellTuck01 near 1.0 while tucked, got {tuckedLarge.ShellTuck01}");

        Vector3 tuckedSnapshotPos = tuckedLarge.Position;
        for (ulong t = 91; t <= 120; t++)
        {
            engine.Step(t, closePlayer, volume);
        }

        Assert.True(engine.TryGetCritter(largeId, out CoastalCritterState stillTucked));
        Assert.True(Vector3.Distance(tuckedSnapshotPos, stillTucked.Position) < 0.01f, "Tucked hermit crab must remain stationary in its shell.");

        // Player retreats beyond 2.5m -> crab emerges and resumes scuttling
        for (ulong t = 121; t <= 180; t++)
        {
            engine.Step(t, farPlayer, volume);
        }

        Assert.True(engine.TryGetCritter(largeId, out CoastalCritterState emergedLarge));
        Assert.Equal(0, emergedLarge.IsTuckedInShell);
        Assert.True(emergedLarge.ShellTuck01 < 0.1f, $"Expected crab to emerge after player departs, got ShellTuck01={emergedLarge.ShellTuck01}");
        Assert.True(Vector3.Distance(tuckedSnapshotPos, emergedLarge.Position) > 0.15f, "Emerged hermit crab should resume scuttling.");
    }

    [Fact]
    public void HermitCrab_CollidesWithHollowSphereSurface()
    {
        HollowSphereConfig cfg = HollowSphereConfig.Default;
        var engine = new CoastalEcologyEngine();
        engine.ConfigureHollowEarth(in cfg);

        Vector3 radialDir = Vector3.Normalize(new Vector3(1.0f, 0.35f, -0.45f));
        float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, radialDir);
        Vector3 spawnPos = cfg.SphereCenter + (radialDir * (innerR - 0.35f));

        uint crabId = engine.SpawnCritter(CoastalCritterKind.HermitCrabLarge, spawnPos, headingRad: 0.4f, patrolRadiusMeters: 10.0f);
        Assert.True(crabId != 0u);

        Vector3 farPlayer = cfg.SphereCenter;
        for (ulong t = 1; t <= 90; t++)
        {
            engine.Step(t, farPlayer);
        }

        Assert.True(engine.TryGetCritter(crabId, out CoastalCritterState after));
        Assert.Equal(CoastalRealmKind.HollowEarth, after.Realm);
        Assert.Equal(1, after.IsGrounded);
        Assert.True(Vector3.Distance(spawnPos, after.Position) > 0.2f, "Hollow Earth hermit crab should scuttle along interior surface.");

        Vector3 expectedUp = Vector3.Normalize(cfg.SphereCenter - after.Position);
        Assert.True(Vector3.Dot(expectedUp, after.UpDirection) > 0.98f, "Hollow Earth up direction must point radially inward toward Dragon Sun.");
    }

    [Fact]
    public void Starfish_SlowTidalCreepAndSinusoidalArmWave_NeverTucks()
    {
        var volume = new BeachTestVoxelVolume();
        var engine = new CoastalEcologyEngine();
        engine.ConfigureOverworld(HollowEarthSeedMirror.CanonicalTestSeed, seaLevelY: 0.0f);

        uint starfishId = engine.SpawnCritter(
            CoastalCritterKind.Starfish,
            new Vector3(0.0f, 1.0f, 0.0f),
            headingRad: 0.25f,
            patrolRadiusMeters: 4.0f);
        Assert.True(starfishId != 0u);

        CoastalCritterState initial = engine.Critters[0];
        float minAmp = float.MaxValue;
        float maxAmp = float.MinValue;

        // Place player right next to starfish (< 2.5m) to verify starfish never tucks into a shell
        Vector3 closePlayer = new(0.5f, 1.0f, 0.0f);
        for (ulong t = 1; t <= 240; t++)
        {
            engine.Step(t, closePlayer, volume);
            CoastalCritterState s = engine.Critters[0];
            Assert.Equal(0, s.IsTuckedInShell);
            if (s.ArmWaveAmplitude01 < minAmp) minAmp = s.ArmWaveAmplitude01;
            if (s.ArmWaveAmplitude01 > maxAmp) maxAmp = s.ArmWaveAmplitude01;
        }

        Assert.True(engine.TryGetCritter(starfishId, out CoastalCritterState final));
        float distMoved = Vector3.Distance(initial.Position, final.Position);
        Assert.True(distMoved > 0.05f && distMoved < 1.2f, $"Expected slow tidal creep for Starfish, moved {distMoved}m in 4s.");
        Assert.Equal((byte)5, final.ArmCount);
        Assert.True(maxAmp - minAmp > 0.15f, $"Expected sinusoidal arm-wave modulation, range [{minAmp}, {maxAmp}]");
    }

    [Fact]
    public void DeterministicCoastalProps_OverworldAndHollowEarth_SnapshotParity()
    {
        var strat = new GeologicalStratigraphyGenerator(HollowEarthSeedMirror.CanonicalTestSeed);

        // Locate a shoreline coordinate in Overworld around TEST SEED
        Vector3 shoreCenter = new(0.0f, strat.SeaLevelY, 0.0f);
        bool foundShore = false;
        for (int z = -512; z <= 512 && !foundShore; z += 16)
        {
            for (int x = -512; x <= 512 && !foundShore; x += 16)
            {
                float h = strat.GetContinuousSurfaceElevation(x, z);
                if (h >= strat.SeaLevelY + 0.3f && h <= strat.SeaLevelY + 2.2f)
                {
                    shoreCenter = new Vector3(x, h, z);
                    foundShore = true;
                }
            }
        }

        Assert.True(foundShore, "Expected to find a shoreline coordinate in +-512m.");

        var engineA = new CoastalEcologyEngine();
        var engineB = new CoastalEcologyEngine();
        engineA.PopulateOverworldBeachRegion(HollowEarthSeedMirror.CanonicalTestSeed, strat, shoreCenter, radiusMeters: 96.0f);
        engineB.PopulateOverworldBeachRegion(HollowEarthSeedMirror.CanonicalTestSeed, strat, shoreCenter, radiusMeters: 96.0f);

        Assert.Equal(engineA.PropCount, engineB.PropCount);
        Assert.Equal(engineA.CritterCount, engineB.CritterCount);
        Assert.True(engineA.PropCount > 0, "Expected deterministic coastal props on Overworld shoreline.");

        for (int i = 0; i < engineA.PropCount; i++)
        {
            Assert.Equal(engineA.Props[i].Kind, engineB.Props[i].Kind);
            Assert.Equal(engineA.Props[i].Position, engineB.Props[i].Position);
            Assert.Equal(engineA.Props[i].SeedHash, engineB.Props[i].SeedHash);
        }

        // Verify all 7 CoastalPropKind variants can be stored and published via DoubleBufferedSnapshot
        var propEngine = new CoastalEcologyEngine();
        CoastalPropKind[] allKinds =
        {
            CoastalPropKind.SeashellConch,
            CoastalPropKind.SeashellScallop,
            CoastalPropKind.Coconut,
            CoastalPropKind.PampasGrass,
            CoastalPropKind.PalmCoconutLeaning,
            CoastalPropKind.PalmTallFan,
            CoastalPropKind.PalmTwinIsland
        };
        for (int i = 0; i < allKinds.Length; i++)
        {
            uint pid = propEngine.SpawnProp(allKinds[i], new Vector3(i * 2.0f, 57.0f, 0.0f), Vector3.UnitY, i * 0.5f, 0.1f, 1.0f);
            Assert.True(pid != 0u);
        }

        propEngine.Step(1UL, new Vector3(100.0f, 57.0f, 100.0f));
        CoastalEcologySnapshot snap = propEngine.SnapshotBuffer.Current;
        Assert.True(snap.Initialized);
        Assert.Equal(allKinds.Length, snap.PropCount);
        Assert.Equal(3, snap.Summary.PalmPropCount);

        // Verify Hollow Earth deterministic population compiles and runs cleanly
        HollowSphereConfig hollowCfg = HollowSphereConfig.CreateFullScale(HollowEarthSeedMirror.CanonicalTestSeed);
        var hollowEngineA = new CoastalEcologyEngine();
        var hollowEngineB = new CoastalEcologyEngine();
        hollowEngineA.PopulateHollowEarthBeachRegion(in hollowCfg, Vector3.UnitX, arcRadiusMeters: 64.0f);
        hollowEngineB.PopulateHollowEarthBeachRegion(in hollowCfg, Vector3.UnitX, arcRadiusMeters: 64.0f);
        Assert.Equal(hollowEngineA.PropCount, hollowEngineB.PropCount);
        Assert.Equal(hollowEngineA.CritterCount, hollowEngineB.CritterCount);
    }

    [Fact]
    public void ThousandTickChaosFuzz_OverworldAndHollowEarth_ZeroSteadyStateGcAndZeroNaN()
    {
        var volume = new BeachTestVoxelVolume { PlaceWallAtX4 = true };
        var overworld = new CoastalEcologyEngine();
        overworld.ConfigureOverworld(HollowEarthSeedMirror.CanonicalTestSeed, seaLevelY: 0.0f);

        for (int i = 0; i < 16; i++)
        {
            CoastalCritterKind kind = (i % 3) switch
            {
                0 => CoastalCritterKind.HermitCrabLarge,
                1 => CoastalCritterKind.HermitCrabSmall,
                _ => CoastalCritterKind.Starfish
            };
            overworld.SpawnCritter(kind, new Vector3(-2.0f + (i * 0.25f), 1.0f, (i - 8) * 0.6f), i * 0.4f);
            overworld.SpawnProp((CoastalPropKind)(1 + (i % 7)), new Vector3(i * 1.5f, 1.0f, 3.0f), Vector3.UnitY, i * 0.3f);
        }

        // Warm up JIT / thread-static buffers
        for (ulong t = 1; t <= 20; t++)
        {
            overworld.Step(t, new Vector3(0.0f, 1.0f, 0.0f), volume);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBeforeOverworld = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 21; t <= 1020; t++)
        {
            // Chaos player positions: close proximity, far away, and non-finite NaN/Infinity inputs
            Vector3 chaosPlayer = (t % 17 == 0)
                ? new Vector3(float.NaN, float.PositiveInfinity, float.NegativeInfinity)
                : new Vector3(MathF.Sin(t * 0.13f) * 4.5f, 1.0f, MathF.Cos(t * 0.09f) * 4.5f);

            overworld.Step(t, chaosPlayer, volume);
        }
        long allocAfterOverworld = GC.GetAllocatedBytesForCurrentThread();
        long overworldDelta = allocAfterOverworld - allocBeforeOverworld;
        Assert.True(overworldDelta == 0L, $"Overworld 1,000-tick CoastalEcologyEngine.Step allocated {overworldDelta} bytes (expected 0).");

        CoastalEcologySnapshot ovSnap = overworld.SnapshotBuffer.Current;
        Assert.Equal(16, ovSnap.CritterCount);
        for (int i = 0; i < ovSnap.CritterCount; i++)
        {
            CoastalCritterState c = ovSnap.ActiveCritters[i];
            Assert.True(float.IsFinite(c.Position.X) && float.IsFinite(c.Position.Y) && float.IsFinite(c.Position.Z));
            Assert.True(float.IsFinite(c.Velocity.X) && float.IsFinite(c.Velocity.Y) && float.IsFinite(c.Velocity.Z));
            Assert.True(float.IsFinite(c.ShellTuck01) && float.IsFinite(c.GaitOrWavePhaseRad));
        }

        // Hollow Earth 1,000-tick 0B-GC chaos fuzz
        HollowSphereConfig hollowCfg = HollowSphereConfig.Default;
        var hollow = new CoastalEcologyEngine();
        hollow.ConfigureHollowEarth(in hollowCfg);

        for (int i = 0; i < 8; i++)
        {
            Vector3 dir = Vector3.Normalize(new Vector3(1.0f, (i - 4) * 0.12f, (i % 3) * 0.15f));
            float r = HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowCfg, dir);
            hollow.SpawnCritter((CoastalCritterKind)(1 + (i % 3)), hollowCfg.SphereCenter + (dir * (r - 0.35f)), i * 0.5f);
        }

        for (ulong t = 1; t <= 20; t++)
        {
            hollow.Step(t, hollowCfg.SphereCenter);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBeforeHollow = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 21; t <= 1020; t++)
        {
            Vector3 chaosPlayer = (t % 23 == 0)
                ? new Vector3(float.NaN, 0.0f, float.NegativeInfinity)
                : hollowCfg.SphereCenter + new Vector3(MathF.Cos(t * 0.11f) * 26.0f, 0.0f, MathF.Sin(t * 0.11f) * 26.0f);

            hollow.Step(t, chaosPlayer);
        }
        long allocAfterHollow = GC.GetAllocatedBytesForCurrentThread();
        long hollowDelta = allocAfterHollow - allocBeforeHollow;
        Assert.True(hollowDelta == 0L, $"Hollow Earth 1,000-tick CoastalEcologyEngine.Step allocated {hollowDelta} bytes (expected 0).");

        CoastalEcologySnapshot heSnap = hollow.SnapshotBuffer.Current;
        Assert.Equal(8, heSnap.CritterCount);
        for (int i = 0; i < heSnap.CritterCount; i++)
        {
            CoastalCritterState c = heSnap.ActiveCritters[i];
            Assert.True(float.IsFinite(c.Position.X) && float.IsFinite(c.Position.Y) && float.IsFinite(c.Position.Z));
            Assert.True(float.IsFinite(c.UpDirection.X) && float.IsFinite(c.UpDirection.Y) && float.IsFinite(c.UpDirection.Z));
        }
    }
}
