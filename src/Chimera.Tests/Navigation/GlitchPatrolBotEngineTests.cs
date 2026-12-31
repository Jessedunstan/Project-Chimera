using System;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Navigation;

public sealed class GlitchPatrolBotEngineTests
{
    private const ulong CanonicalTestSeed = 0x3249654F4F44954UL;

    private static VoxelWorld BuildFlatOverworld(int minX, int maxX, int minZ, int maxZ, int groundY)
    {
        var world = new VoxelWorld();
        var granite = Voxel.CreateSolid(MaterialId.RockGranite, 293);
        var loam = Voxel.CreateSolid(MaterialId.SoilLoam, 293);

        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                world.SetVoxel(x, groundY - 2, z, granite);
                world.SetVoxel(x, groundY - 1, z, granite);
                world.SetVoxel(x, groundY, z, loam);
            }
        }

        return world;
    }

    private static VoxelWorld BuildHollowEarthShell(in HollowSphereConfig config)
    {
        var world = new VoxelWorld();
        var granite = Voxel.CreateSolid(MaterialId.RockGranite, 293);
        int rBound = (int)MathF.Ceiling(config.OuterRadius) + 2;

        for (int y = -rBound; y <= -16; y++)
        {
            for (int z = -28; z <= 28; z++)
            {
                for (int x = -28; x <= 28; x++)
                {
                    float dist = MathF.Sqrt((x * x) + (y * y) + (z * z));
                    if (dist >= config.InnerRadius && dist <= config.OuterRadius)
                    {
                        world.SetVoxel(x, y, z, granite);
                    }
                }
            }
        }

        return world;
    }

    [Fact]
    public void InitializeSquad_TestSeed_SpawnsClearGroundedBotsAndPublishesSnapshot()
    {
        var world = BuildFlatOverworld(-48, 48, -48, 48, groundY: 20);
        var engine = new GlitchPatrolBotEngine();

        engine.InitializeSquad(
            GlitchPatrolDimension.TestSeed,
            worldSeed: 0UL, // Verifies canonical fallback seed 0x3249654F4F44954UL
            anchorPos: new Vector3(0.5f, 21.0f, 0.5f),
            world: world,
            stratigraphy: null,
            squadCount: 4);

        Assert.True(engine.IsInitialized);
        Assert.Equal(GlitchPatrolDimension.TestSeed, engine.Dimension);
        Assert.Equal(4, engine.ActiveBotCount);

        GlitchPatrolSnapshotFrame snap = engine.LatestSnapshot;
        Assert.True(snap.Initialized);
        Assert.Equal(CanonicalTestSeed, snap.WorldSeed);
        Assert.Equal(GlitchPatrolDimension.TestSeed, snap.Dimension);
        Assert.Equal(4, snap.ActiveBotCount);
        Assert.Equal(1U, snap.MaxGeneration);

        for (int i = 0; i < 4; i++)
        {
            GlitchPatrolBotSnapshotItem bot = snap.Bots[i];
            Assert.Equal(1, bot.Active);
            Assert.Equal(i, bot.BotIndex);
            Assert.Equal(1U, bot.Generation);
            Assert.True(float.IsFinite(bot.Position.X) && float.IsFinite(bot.Position.Y) && float.IsFinite(bot.Position.Z));
            Assert.Equal(Vector3.UnitY, bot.Up);

            int bx = (int)MathF.Floor(bot.Position.X);
            int by = (int)MathF.Floor(bot.Position.Y + 0.1f);
            int bz = (int)MathF.Floor(bot.Position.Z);
            Assert.False(world.GetVoxel(bx, by, bz).IsSolid);
            Assert.False(world.GetVoxel(bx, by + 1, bz).IsSolid);

            for (int j = i + 1; j < 4; j++)
            {
                Assert.True(Vector3.Distance(bot.Position, snap.Bots[j].Position) > 0.5f);
            }
        }
    }

    [Fact]
    public void StepMicroTick_TestSeed_AdvancesBotsDistillsPolicyAndEvolvesLaggingBot()
    {
        var world = BuildFlatOverworld(-64, 64, -64, 64, groundY: 20);
        var engine = new GlitchPatrolBotEngine();

        engine.InitializeSquad(
            GlitchPatrolDimension.TestSeed,
            CanonicalTestSeed,
            new Vector3(0.5f, 21.0f, 0.5f),
            world,
            stratigraphy: null,
            squadCount: 4);

        // Box in bot 0 with solid granite walls so it gets penalized and lags behind the free-roaming squad
        Vector3 bot0Pos = engine.LatestSnapshot.Bots[0].Position;
        int b0x = (int)MathF.Floor(bot0Pos.X);
        int b0y = (int)MathF.Floor(bot0Pos.Y);
        int b0z = (int)MathF.Floor(bot0Pos.Z);
        var wall = Voxel.CreateSolid(MaterialId.RockGranite, 293);
        for (int dy = 0; dy <= 2; dy++)
        {
            world.SetVoxel(b0x + 1, b0y + dy, b0z, wall);
            world.SetVoxel(b0x - 1, b0y + dy, b0z, wall);
            world.SetVoxel(b0x, b0y + dy, b0z + 1, wall);
            world.SetVoxel(b0x, b0y + dy, b0z - 1, wall);
        }

        // Step 220 ticks (> EvolutionIntervalTicks = 180)
        for (ulong t = 1; t <= 220; t++)
        {
            engine.StepMicroTick(t, world);
        }

        GlitchPatrolSnapshotFrame snap = engine.LatestSnapshot;
        Assert.Equal(220UL, snap.TickIndex);

        // Free-roaming bots (1..3) should traverse meaningful distance and distill policy samples
        float maxFreeDist = 0.0f;
        for (int i = 1; i < 4; i++)
        {
            Assert.True(snap.Bots[i].TotalDistanceMeters > 5.0f, $"Bot {i} traversed only {snap.Bots[i].TotalDistanceMeters}m.");
            Assert.True(snap.Bots[i].WalkCyclePhase > 0.0f);
            Assert.True(snap.Bots[i].DistilledSamples >= 10U);
            if (snap.Bots[i].TotalDistanceMeters > maxFreeDist)
            {
                maxFreeDist = snap.Bots[i].TotalDistanceMeters;
            }
        }

        // Trapped bot 0 has lower fitness and should have crossed over with the leader at tick 180
        Assert.True(snap.Bots[0].FitnessScore < snap.Bots[1].FitnessScore);
        Assert.True(snap.MaxGeneration >= 2U);
        Assert.True(snap.Bots[0].Generation >= 2U);
        Assert.True(maxFreeDist > snap.Bots[0].TotalDistanceMeters);
    }

    [Fact]
    public void AnomalyRing_EmitsAllFourAnomalyKinds_RespectsCooldown_AndClearsCleanly()
    {
        // 1. WindingBackfaceHole via ReportExternalAnomaly + cooldown verification
        var world = BuildFlatOverworld(-32, 32, -32, 32, groundY: 20);
        var engine = new GlitchPatrolBotEngine();
        engine.InitializeSquad(
            GlitchPatrolDimension.TestSeed,
            CanonicalTestSeed,
            new Vector3(8.5f, 21.0f, 8.5f),
            world,
            squadCount: 2);

        engine.StepMicroTick(10UL, world);
        bool firstReported = engine.ReportExternalAnomaly(
            0,
            GlitchAnomalyKind.WindingBackfaceHole,
            new Vector3(8.5f, 20.5f, 9.5f),
            Vector3.UnitZ,
            severity01: 0.92f,
            detailCode: 101);
        Assert.True(firstReported);

        // Duplicate within 240-tick cooldown must be rejected
        engine.StepMicroTick(50UL, world);
        bool suppressed = engine.ReportExternalAnomaly(
            0,
            GlitchAnomalyKind.WindingBackfaceHole,
            new Vector3(8.5f, 20.5f, 9.5f),
            Vector3.UnitZ,
            severity01: 0.92f,
            detailCode: 102);
        Assert.False(suppressed);

        // After 240-tick cooldown, same kind can be emitted again
        engine.StepMicroTick(260UL, world);
        bool reReported = engine.ReportExternalAnomaly(
            0,
            GlitchAnomalyKind.WindingBackfaceHole,
            new Vector3(8.5f, 20.5f, 9.5f),
            Vector3.UnitZ,
            severity01: 0.88f,
            detailCode: 103);
        Assert.True(reReported);

        // 2. FluidDiscOverlap: solid voxel with FluidVolume > 0 in a 7x7 ground patch under bot 1
        Vector3 bot1Pos = engine.LatestSnapshot.Bots[1].Position;
        int fbx = (int)MathF.Floor(bot1Pos.X);
        int fby = (int)MathF.Floor(bot1Pos.Y);
        int fbz = (int)MathF.Floor(bot1Pos.Z);
        var overlapVoxel = new Voxel(MaterialId.RockGranite, 293, 0, VoxelFlags.Solid, 0, fluidVolume: 140);
        for (int oz = -3; oz <= 3; oz++)
        {
            for (int ox = -3; ox <= 3; ox++)
            {
                world.SetVoxel(fbx + ox, fby - 1, fbz + oz, overlapVoxel);
            }
        }

        // 3. StuckOrClipping: entomb bot 0 in solid granite (foot & head solid)
        Vector3 bot0Pos = engine.LatestSnapshot.Bots[0].Position;
        int sbx = (int)MathF.Floor(bot0Pos.X);
        int sby = (int)MathF.Floor(bot0Pos.Y + 0.15f);
        int sbz = (int)MathF.Floor(bot0Pos.Z);
        var solid = Voxel.CreateSolid(MaterialId.RockGranite, 293);
        world.SetVoxel(sbx, sby, sbz, solid);
        world.SetVoxel(sbx, sby + 1, sbz, solid);

        // 4. TerrainTearOrGap: single isolated chunk edge with missing neighbor chunk
        var tearWorld = new VoxelWorld();
        for (int z = 0; z < 16; z++)
        {
            for (int x = 0; x < 16; x++)
            {
                tearWorld.SetVoxel(x, 20, z, Voxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }
        var tearEngine = new GlitchPatrolBotEngine();
        tearEngine.InitializeSquad(
            GlitchPatrolDimension.TestSeed,
            CanonicalTestSeed,
            new Vector3(14.5f, 21.0f, 8.5f),
            tearWorld,
            squadCount: 2);

        // Advance both engines through ticks covering % 15 and % 20 checks
        for (ulong t = 261; t <= 310; t++)
        {
            engine.StepMicroTick(t, world);
        }
        for (ulong t = 1; t <= 60; t++)
        {
            tearEngine.StepMicroTick(t, tearWorld);
        }

        bool sawWinding = false;
        bool sawFluidOverlap = false;
        bool sawStuckOrClip = false;
        GlitchPatrolSnapshotFrame mainSnap = engine.LatestSnapshot;
        for (int a = 0; a < mainSnap.AnomalyCount; a++)
        {
            switch (mainSnap.Anomalies[a].Kind)
            {
                case GlitchAnomalyKind.WindingBackfaceHole: sawWinding = true; break;
                case GlitchAnomalyKind.FluidDiscOverlap: sawFluidOverlap = true; break;
                case GlitchAnomalyKind.StuckOrClipping: sawStuckOrClip = true; break;
            }
        }

        bool sawTerrainTear = false;
        GlitchPatrolSnapshotFrame tearSnap = tearEngine.LatestSnapshot;
        for (int a = 0; a < tearSnap.AnomalyCount; a++)
        {
            if (tearSnap.Anomalies[a].Kind == GlitchAnomalyKind.TerrainTearOrGap)
            {
                sawTerrainTear = true;
                break;
            }
        }

        Assert.True(sawWinding, "Expected WindingBackfaceHole anomaly in ring.");
        Assert.True(sawFluidOverlap, "Expected FluidDiscOverlap anomaly in ring.");
        Assert.True(sawStuckOrClip, "Expected StuckOrClipping anomaly in ring.");
        Assert.True(sawTerrainTear, "Expected TerrainTearOrGap anomaly in ring.");

        engine.ClearAnomalies();
        Assert.Equal(0, engine.TotalAnomaliesDetected);
        Assert.Equal(0, engine.LatestSnapshot.AnomalyCount);
        for (int i = 0; i < engine.ActiveBotCount; i++)
        {
            Assert.Equal(GlitchAnomalyKind.None, engine.LatestSnapshot.Bots[i].LastAnomalyKind);
        }
    }

    [Fact]
    public void HollowEarth_SphericalGravity_AlignsUpTowardCenterAndTraversesInteriorShell()
    {
        var hollowConfig = new HollowSphereConfig(
            seed: CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 26.0f,
            outerRadius: 34.0f,
            reliefAmplitude: 0.0f);

        var world = BuildHollowEarthShell(in hollowConfig);
        var engine = new GlitchPatrolBotEngine();

        Vector3 southPoleAnchor = new(0.0f, -(hollowConfig.InnerRadius - 2.0f), 0.0f);
        engine.InitializeSquad(
            GlitchPatrolDimension.HollowEarth,
            CanonicalTestSeed,
            southPoleAnchor,
            world,
            stratigraphy: null,
            hollowConfig: in hollowConfig,
            squadCount: 4);

        Assert.Equal(GlitchPatrolDimension.HollowEarth, engine.Dimension);
        Assert.Equal(4, engine.ActiveBotCount);

        for (ulong t = 1; t <= 180; t++)
        {
            engine.StepMicroTick(t, world, stratigraphy: null, hollowConfig: in hollowConfig);
        }

        GlitchPatrolSnapshotFrame snap = engine.LatestSnapshot;
        Assert.Equal(GlitchPatrolDimension.HollowEarth, snap.Dimension);
        Assert.Equal(180UL, snap.TickIndex);

        for (int i = 0; i < 4; i++)
        {
            GlitchPatrolBotSnapshotItem bot = snap.Bots[i];
            Assert.Equal(1, bot.Active);
            Assert.True(float.IsFinite(bot.Position.X) && float.IsFinite(bot.Position.Y) && float.IsFinite(bot.Position.Z));
            Assert.True(bot.TotalDistanceMeters > 2.0f, $"HollowEarth bot {i} did not traverse enough: {bot.TotalDistanceMeters}m.");

            // In Hollow Earth, Up points radially inward toward SphereCenter
            Vector3 expectedInwardUp = Vector3.Normalize(hollowConfig.SphereCenter - bot.Position);
            float alignment = Vector3.Dot(Vector3.Normalize(bot.Up), expectedInwardUp);
            Assert.True(alignment > 0.90f, $"Expected radial Up alignment > 0.90, got {alignment}.");

            // Forward and Right must remain orthogonal to Up
            float ortho = MathF.Abs(Vector3.Dot(bot.Up, bot.Forward));
            Assert.True(ortho < 0.05f, $"Expected Up perpendicular to Forward, dot={ortho}.");
        }
    }

    [Fact]
    public void SteadyState1000Ticks_OverworldAndHollowEarth_ZeroHeapAllocation()
    {
        var overworld = BuildFlatOverworld(-64, 64, -64, 64, groundY: 20);
        var stratigraphy = new GeologicalStratigraphyGenerator(CanonicalTestSeed);
        var engine = new GlitchPatrolBotEngine();

        engine.InitializeSquad(
            GlitchPatrolDimension.TestSeed,
            CanonicalTestSeed,
            new Vector3(0.5f, 21.0f, 0.5f),
            overworld,
            stratigraphy,
            squadCount: 4);

        // Warmup JIT & chunk caches
        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepMicroTick(t, overworld, stratigraphy);
            _ = engine.LatestSnapshot;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBeforeOverworld = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 1120; t++)
        {
            engine.StepMicroTick(t, overworld, stratigraphy);
            GlitchPatrolSnapshotFrame snap = engine.LatestSnapshot;
            Assert.True(snap.Initialized);
            Assert.True(snap.TickIndex == t);
            Assert.True(float.IsFinite(snap.AverageFitness));
        }

        long allocAfterOverworld = GC.GetAllocatedBytesForCurrentThread();
        long overworldDelta = allocAfterOverworld - allocBeforeOverworld;
        Assert.True(overworldDelta == 0L, $"Overworld 1,000-tick GC delta was {overworldDelta} bytes.");

        // Also verify 1,000 ticks in HollowEarth spherical gravity mode allocate 0 bytes
        var hollowConfig = new HollowSphereConfig(
            seed: CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 26.0f,
            outerRadius: 34.0f,
            reliefAmplitude: 0.0f);
        var hollowWorld = BuildHollowEarthShell(in hollowConfig);

        engine.InitializeSquad(
            GlitchPatrolDimension.HollowEarth,
            CanonicalTestSeed,
            new Vector3(0.0f, -24.0f, 0.0f),
            hollowWorld,
            stratigraphy: null,
            hollowConfig: in hollowConfig,
            squadCount: 4);

        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepMicroTick(t, hollowWorld, stratigraphy: null, hollowConfig: in hollowConfig);
            _ = engine.LatestSnapshot;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBeforeHollow = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 121; t <= 1120; t++)
        {
            engine.StepMicroTick(t, hollowWorld, stratigraphy: null, hollowConfig: in hollowConfig);
            GlitchPatrolSnapshotFrame snap = engine.LatestSnapshot;
            Assert.True(snap.Initialized);
            Assert.True(snap.TickIndex == t);
            Assert.True(float.IsFinite(snap.AverageFitness));
        }

        long allocAfterHollow = GC.GetAllocatedBytesForCurrentThread();
        long hollowDelta = allocAfterHollow - allocBeforeHollow;
        Assert.True(hollowDelta == 0L, $"HollowEarth 1,000-tick GC delta was {hollowDelta} bytes.");
    }
}
