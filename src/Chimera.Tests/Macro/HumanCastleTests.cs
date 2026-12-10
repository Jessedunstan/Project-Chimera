using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

public sealed class HumanCastleTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;

    private readonly ITestOutputHelper _output;

    public HumanCastleTests(ITestOutputHelper output) => _output = output;

    private static HumanCastleSettings DefaultSettings() => HumanCastleSettings.FromBank(new ContinuousParameterBank());

    private static (GeologicalStratigraphyGenerator Strat, HumanCastlePlan Plan) PlanFor(ulong seed, HumanCastleSettings? settings = null)
    {
        var strat = new GeologicalStratigraphyGenerator(seed);
        HumanCastlePlan? plan = HumanCastlePlan.CreateNear(strat, settings ?? DefaultSettings(), 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty);
        Assert.NotNull(plan);
        return (strat, plan!);
    }

    // ---------------------------------------------------------------------------------------------------------
    // 1. Site
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Site_TestSeed_IsOnLandHigherThanItsRingOutsideTheShelterAndDeterministic()
    {
        var settings = DefaultSettings();
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        Assert.True(HumanCastleSiteLocator.TryLocate(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty, out HumanCastleSite a));
        Assert.True(HumanCastleSiteLocator.TryLocate(new GeologicalStratigraphyGenerator(TestSeed), settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty, out HumanCastleSite b));
        Assert.Equal(a, b);

        float dist = MathF.Sqrt((float)a.CenterX * a.CenterX + (float)a.CenterZ * a.CenterZ);
        Assert.InRange(dist, settings.SiteMinDistance, settings.SiteMinDistance + HumanCastleSiteLocator.SearchSpanMeters + settings.WardHalfWidth * 2);
        Assert.True(a.SurfaceY > strat.SeaLevelY, "The site must be on land.");
        Assert.True(a.HeightAboveRing > 0.0f, "The site must stand higher than the mean of its ring.");
        Assert.True(HumanCastleSiteLocator.IsBuildingStone(a.LocalRock), $"The local rock {a.LocalRock} must be building stone.");
    }

    [Fact]
    public void Site_AvoidsAnotherSettlement()
    {
        var settings = DefaultSettings();
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        Assert.True(HumanCastleSiteLocator.TryLocate(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty, out HumanCastleSite first));
        int[] ax = { first.CenterX }, az = { first.CenterZ };
        Assert.True(HumanCastleSiteLocator.TryLocate(strat, settings, 0, 0, ax, az, out HumanCastleSite second));
        float d = MathF.Sqrt(MathF.Pow(second.CenterX - first.CenterX, 2) + MathF.Pow(second.CenterZ - first.CenterZ, 2));
        Assert.True(d >= settings.SiteMinDistance, $"The castle must keep {settings.SiteMinDistance} m from the grove; it is {d} m.");
    }

    [Fact]
    public void Site_TenOtherSeeds_GiveASiteOrAClearNoSite()
    {
        var settings = DefaultSettings();
        int found = 0;
        for (ulong i = 1; i <= 10; i++)
        {
            ulong seed = TestSeed ^ (i * 0x9E3779B97F4A7C15UL);
            var strat = new GeologicalStratigraphyGenerator(seed);
            if (HumanCastleSiteLocator.TryLocate(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty, out HumanCastleSite site))
            {
                found++;
                Assert.True(site.SurfaceY > strat.SeaLevelY);
                Assert.True(site.HeightAboveRing > 0.0f);
            }
            else
            {
                Assert.Equal(default, site);
            }
        }
        Assert.True(found >= 5, $"Most worlds must have a castle site; {found} of 10 have one.");
    }

    // ---------------------------------------------------------------------------------------------------------
    // 2. Plan
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Plan_IsDeterministicBoundedAndScalesWithPopulation()
    {
        var (_, a) = PlanFor(TestSeed);
        var (_, b) = PlanFor(TestSeed);
        Assert.Equal(a.ComputePlanHash(), b.ComputePlanHash());
        Assert.False(a.IsTruncated);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var (_, timed) = PlanFor(TestSeed);
        _output.WriteLine($"Site and plan: {watch.ElapsedMilliseconds} ms. Centre ({timed.Site.CenterX}, {timed.Site.SurfaceY}, {timed.Site.CenterZ}), " +
            $"{timed.Site.HeightAboveRing:F1} m above ring, spread {timed.Site.FootprintStdDev:F2} m, water {timed.Site.WaterDistance} m, rock {timed.Stone}; " +
            $"{timed.JobCount} jobs, {timed.OpCount} ops, {timed.StoneVoxelCount} stone, {timed.TerrainVoxelsReplaced} terrain replaced; ward half {timed.WardHalf}, " +
            $"wall top {timed.WallTopY}, gate side {timed.GateSide}, keep half {timed.KeepHalf} floors {timed.KeepFloorCount}.");
        Assert.InRange(a.OpCount, 1, HumanCastlePlan.MaxVoxelOps);
        foreach (HumanCastleJob job in a.Jobs) Assert.InRange(job.OpCount, 1, HumanCastlePlan.MaxOpsPerJob);

        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.HumanCastlePopulation, 48);
        var big = HumanCastleSettings.FromBank(bank);
        Assert.True(big.WardHalfWidth > DefaultSettings().WardHalfWidth);
        Assert.True(big.KeepInnerSide > DefaultSettings().KeepInnerSide);
    }

    [Fact]
    public void Plan_JobsRunFoundationFirstThenUp_AndEachJobIsOneCourse()
    {
        var (_, plan) = PlanFor(TestSeed);
        HumanCastlePhase phase = HumanCastlePhase.Foundation;
        int lastY = int.MinValue;
        foreach (HumanCastleJob job in plan.Jobs)
        {
            Assert.True(job.Phase >= phase);
            if (job.Phase != phase) { phase = job.Phase; lastY = int.MinValue; }
            Assert.True(job.Y >= lastY, "Inside a phase, courses go up.");
            lastY = job.Y;
            for (int i = job.OpStart; i < job.OpStart + job.OpCount; i++)
            {
                Assert.Equal(job.Y, plan.Ops[i].Y);
                Assert.Equal(job.Phase, plan.Ops[i].Phase);
            }
        }
    }

    [Fact]
    public void Plan_ReplacesOnlyTerrainInFoundations_AndCountsIt()
    {
        var (_, plan) = PlanFor(TestSeed);
        var cells = new HashSet<(int, int, int)>();
        int replaced = 0;
        foreach (HumanCastleVoxelOp op in plan.Ops)
        {
            Assert.True(cells.Add((op.X, op.Y, op.Z)), $"Two ops write the cell ({op.X}, {op.Y}, {op.Z}).");
            bool inTerrain = op.Y <= plan.G(op.X, op.Z);
            Assert.Equal(inTerrain, op.ReplacesTerrain);
            if (inTerrain)
            {
                Assert.Equal(HumanCastlePhase.Foundation, op.Phase);
                replaced++;
            }
        }
        Assert.Equal(replaced, plan.TerrainVoxelsReplaced);
        Assert.True(replaced > 0);
    }

    [Fact]
    public void Plan_NothingFloats_EachVoxelRestsOnTerrainOrAnEarlierVoxel()
    {
        var (_, plan) = PlanFor(TestSeed);
        var placed = new HashSet<(int, int, int)>();
        var dug = new HashSet<(int, int, int)>();
        foreach (HumanCastleVoxelOp op in plan.Ops)
        {
            if (op.IsDig) dug.Add((op.X, op.Y, op.Z));
        }

        bool Solid(int x, int y, int z) => placed.Contains((x, y, z)) || (y <= plan.G(x, z) && !dug.Contains((x, y, z)));
        foreach (HumanCastleVoxelOp op in plan.Ops)
        {
            if (op.IsDig) continue;
            bool rests = Solid(op.X, op.Y - 1, op.Z) || Solid(op.X + 1, op.Y, op.Z) || Solid(op.X - 1, op.Y, op.Z)
                || Solid(op.X, op.Y, op.Z + 1) || Solid(op.X, op.Y, op.Z - 1) || Solid(op.X, op.Y + 1, op.Z);
            Assert.True(rests, $"The {op.Material} voxel at ({op.X}, {op.Y}, {op.Z}) in phase {op.Phase} floats.");
            placed.Add((op.X, op.Y, op.Z));
        }
    }

    [Fact]
    public void Plan_GateIsAtLeast2Wide3High_OnTheGentlestSide()
    {
        var (_, plan) = PlanFor(TestSeed);
        Assert.True(plan.GateWidth >= 2 && plan.GateHeight >= 3);
        for (int side = 0; side < 4; side++)
        {
            Assert.True(plan.GetApproachSlope(plan.GateSide) <= plan.GetApproachSlope(side));
        }

        var solid = SolidCells(plan);
        int open = 0;
        int cx = plan.Site.CenterX, cz = plan.Site.CenterZ;
        for (int dz = -plan.Reach; dz <= plan.Reach; dz++)
        {
            for (int dx = -plan.Reach; dx <= plan.Reach; dx++)
            {
                if (!plan.IsGateColumn(dx, dz)) continue;
                for (int y = plan.GateFloorY + 1; y <= plan.GateFloorY + plan.GateHeight; y++)
                {
                    Assert.False(solid.Contains((cx + dx, y, cz + dz)), "The gate passage must be open.");
                }
                Assert.True(solid.Contains((cx + dx, plan.GateFloorY + plan.GateHeight + 1, cz + dz)), "A lintel closes the top of the passage.");
                open++;
            }
        }
        Assert.Equal(plan.GateWidth * plan.WallThickness, open);
    }

    [Fact]
    public void Plan_WallIsClosed_TheWardIsReachableFromOutsideOnlyThroughTheGate()
    {
        var (_, plan) = PlanFor(TestSeed);
        var walker = new Walker(plan);
        (int gx, int gz) = plan.GateOutside;

        var withGate = walker.Flood(gx, gz, blockGate: false);
        Assert.True(CountWard(plan, withGate) > 0, "Through the gate, a walker must reach the ward.");

        var noGate = walker.Flood(gx, gz, blockGate: true);
        Assert.Equal(0, CountWard(plan, noGate));
    }

    [Fact]
    public void Plan_WallWalkIsConnectedAndReachableFromTheWardByTheStair()
    {
        var (_, plan) = PlanFor(TestSeed);
        Assert.True(plan.WallStairReachesGround);
        var walker = new Walker(plan);
        (int gx, int gz) = plan.GateOutside;
        var reached = walker.Flood(gx, gz, blockGate: false);

        int cx = plan.Site.CenterX, cz = plan.Site.CenterZ;
        int walkCells = 0;
        for (int dz = -plan.WardHalf; dz <= plan.WardHalf; dz++)
        {
            for (int dx = -plan.WardHalf; dx <= plan.WardHalf; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != plan.WardHalf) continue;
                walkCells++;
                Assert.True(reached.Contains((cx + dx, plan.WallTopY + 1, cz + dz)), $"Wall walk cell ({cx + dx}, {cz + dz}) is not reachable.");
            }
        }
        Assert.Equal(8 * plan.WardHalf, walkCells);
    }

    [Fact]
    public void Plan_KeepTopFloorIsReachableFromItsDoor_AndTheCisternHoldsWater()
    {
        var (_, plan) = PlanFor(TestSeed);
        Assert.True(plan.KeepTopFloorY > plan.KeepGroundY);
        var walker = new Walker(plan);
        var reached = walker.Flood(plan.KeepDoorX, plan.KeepDoorZ, blockGate: false, startY: plan.KeepGroundY + 1);
        bool top = false;
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                top |= reached.Contains((plan.KeepCenterX + dx, plan.KeepTopFloorY + 1, plan.KeepCenterZ + dz));
            }
        }
        Assert.True(top, "The top floor of the keep must be reachable from the door.");

        Assert.Contains(plan.Ops.ToArray(), op => op.Material == MaterialId.LiquidWater && op.X == plan.WellX && op.Z == plan.WellZ);
        Assert.True(Math.Max(Math.Abs(plan.WellX - plan.Site.CenterX), Math.Abs(plan.WellZ - plan.Site.CenterZ)) < plan.WardHalf);
    }

    private static int CountWard(HumanCastlePlan plan, HashSet<(int X, int Y, int Z)> reached)
    {
        int n = 0;
        foreach (var c in reached)
        {
            if (Math.Max(Math.Abs(c.X - plan.Site.CenterX), Math.Abs(c.Z - plan.Site.CenterZ)) < plan.WardHalf) n++;
        }
        return n;
    }

    private static HashSet<(int, int, int)> SolidCells(HumanCastlePlan plan)
    {
        var s = new HashSet<(int, int, int)>();
        foreach (HumanCastleVoxelOp op in plan.Ops)
        {
            if (!op.IsDig && op.Material != MaterialId.LiquidWater) s.Add((op.X, op.Y, op.Z));
        }
        return s;
    }

    /// <summary>Pathfinder standability rule: steps of at most 1 voxel, 2 voxels of head room (3 when it steps up).</summary>
    private sealed class Walker
    {
        private readonly HumanCastlePlan _plan;
        private readonly HashSet<(int, int, int)> _solid;
        private readonly HashSet<(int, int, int)> _dug = new();

        public Walker(HumanCastlePlan plan)
        {
            _plan = plan;
            _solid = SolidCells(plan);
            foreach (HumanCastleVoxelOp op in plan.Ops)
            {
                if (op.IsDig || op.Material == MaterialId.LiquidWater) _dug.Add((op.X, op.Y, op.Z));
            }
        }

        private bool Solid(int x, int y, int z, bool blockGate)
        {
            if (_solid.Contains((x, y, z))) return true;
            if (blockGate && _plan.IsGateColumn(x - _plan.Site.CenterX, z - _plan.Site.CenterZ)) return true;
            return y <= _plan.G(x, z) && !_dug.Contains((x, y, z));
        }

        private bool Standable(int x, int y, int z, bool blockGate) =>
            Solid(x, y - 1, z, blockGate) && !Solid(x, y, z, blockGate) && !Solid(x, y + 1, z, blockGate);

        public HashSet<(int X, int Y, int Z)> Flood(int sx, int sz, bool blockGate, int? startY = null)
        {
            int bound = _plan.Reach + 6;
            int cx = _plan.Site.CenterX, cz = _plan.Site.CenterZ;
            var seen = new HashSet<(int X, int Y, int Z)>();
            var queue = new Queue<(int X, int Y, int Z)>();
            int y0 = startY ?? StandY(sx, sz, blockGate);
            Assert.True(Standable(sx, y0, sz, blockGate), $"The start ({sx}, {y0}, {sz}) must be standable.");
            seen.Add((sx, y0, sz));
            queue.Enqueue((sx, y0, sz));
            Span<int> ddx = stackalloc int[] { 1, -1, 0, 0 };
            Span<int> ddz = stackalloc int[] { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                var (x, y, z) = queue.Dequeue();
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + ddx[d], nz = z + ddz[d];
                    if (Math.Abs(nx - cx) > bound || Math.Abs(nz - cz) > bound) continue;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int ny = y + dy;
                        if (dy == 1 && Solid(x, y + 2, z, blockGate)) continue;
                        if (dy == -1 && Solid(nx, y + 1, nz, blockGate)) continue;
                        if (!Standable(nx, ny, nz, blockGate) || !seen.Add((nx, ny, nz))) continue;
                        queue.Enqueue((nx, ny, nz));
                    }
                }
            }
            return seen;
        }

        private int StandY(int x, int z, bool blockGate)
        {
            int y = _plan.G(x, z) + 1;
            while (!Standable(x, y, z, blockGate) && y < _plan.TowerTopY + 4) y++;
            return y;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // 3. Engine
    // ---------------------------------------------------------------------------------------------------------

    private static HumanCastleSettings FastSettings(int population)
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.HumanCastlePopulation, population);
        bank.SetSliderValue(SliderId.HumanCastleMasonSecondsPerVoxel, 0.1f);
        bank.SetSliderValue(SliderId.HumanCastleWalkSpeed, 5.0f);
        bank.SetSliderValue(SliderId.HumanCastleCarryCapacity, 8.0f);
        return HumanCastleSettings.FromBank(bank);
    }

    /// <summary>A world with real terrain columns (stratigraphy materials) around the castle and its quarry band.</summary>
    private static VoxelWorld TerrainWorld(GeologicalStratigraphyGenerator strat, HumanCastlePlan plan, int depth = 30)
    {
        var world = new VoxelWorld();
        int r = plan.Reach + 14;
        int cx = plan.Site.CenterX, cz = plan.Site.CenterZ;
        int minY = int.MaxValue;
        for (int z = cz - r; z <= cz + r; z++)
        {
            for (int x = cx - r; x <= cx + r; x++)
            {
                int g = strat.GetSurfaceElevation(x, z);
                minY = Math.Min(minY, g - depth);
                for (int y = g - depth; y <= g; y++)
                {
                    StratumSample s = strat.SampleVoxel(x, y, z);
                    if (s.IsSolid) world.SetVoxel(x, y, z, Voxel.CreateSolid(s.EffectiveMaterial));
                }
            }
        }
        // Every chunk of the castle volume is resident, as the streamer makes it near the Hero.
        for (int y = minY; y <= plan.TowerTopY + 16; y += 16)
            for (int z = cz - r; z <= cz + r + 16; z += 16)
                for (int x = cx - r; x <= cx + r + 16; x += 16)
                    world.GetOrCreateChunk(VoxelWorld.WorldToChunk(x, y, z, out _, out _, out _));
        return world;
    }

    private static int CountStoneInQuarryBand(VoxelWorld world, HumanCastlePlan plan)
    {
        int n = 0;
        int cx = plan.Site.CenterX, cz = plan.Site.CenterZ;
        for (int dz = -(plan.Reach + 12); dz <= plan.Reach + 12; dz++)
        {
            for (int dx = -(plan.Reach + 12); dx <= plan.Reach + 12; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) < plan.Reach + 3) continue;
                int g = plan.G(cx + dx, cz + dz);
                for (int y = g - 30; y <= g + 1; y++)
                {
                    if (HumanCastleSiteLocator.IsBuildingStone(world.GetVoxel(cx + dx, y, cz + dz).Material)) n++;
                }
            }
        }
        return n;
    }

    [Fact]
    public void Engine_StoneIsConserved_CutEqualsCarriedPlusLaid_AndCoursesGrowInOrder()
    {
        var settings = FastSettings(6);
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var plan = HumanCastlePlan.CreateNear(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty)!;
        var world = TerrainWorld(strat, plan);
        int quarryStoneBefore = CountStoneInQuarryBand(world, plan);

        var engine = new HumanCastleSettlementEngine(plan, settings);
        ulong tick = 0;
        for (int i = 0; i < 30000; i++) engine.StepMicroTick(tick++, world);

        Assert.True(engine.HasQuarry || engine.StoneQuarried > 0);
        Assert.True(engine.StonePlaced > 0, "The builders must lay stone.");
        Assert.True(engine.JobsDone > 0, "At least one course must be done.");
        Assert.Equal(engine.StoneQuarried, engine.StonePlaced + engine.StoneInHands);
        Assert.Equal(engine.StoneQuarried, quarryStoneBefore - CountStoneInQuarryBand(world, plan));

        // Every op of a finished course is in the world (or was blocked by something that is not terrain).
        int laid = 0;
        for (int j = 0; j < engine.JobsDone; j++)
        {
            HumanCastleJob job = plan.Jobs[j];
            for (int i = job.OpStart; i < job.OpStart + job.OpCount; i++)
            {
                HumanCastleVoxelOp op = plan.Ops[i];
                if (op.IsDig) Assert.True(world.GetVoxel(op.X, op.Y, op.Z).IsAir);
                else if (world.GetVoxel(op.X, op.Y, op.Z).Material == op.Material) laid++;
            }
        }
        int doneOps = engine.OpsDone - InCurrentJob(engine);
        Assert.True(laid + CountDigs(plan, engine.JobsDone) + engine.BlockedOps >= doneOps, $"{laid} laid of {doneOps} ops in finished courses.");
    }

    [Fact]
    public void Engine_AfterTheStreamerRegeneratesTheSite_WritesTheCastleAndTheQuarryBack()
    {
        var settings = FastSettings(6);
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var plan = HumanCastlePlan.CreateNear(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty)!;
        var engine = new HumanCastleSettlementEngine(plan, settings);
        ulong tick = 0;
        var world = TerrainWorld(strat, plan);
        for (int i = 0; i < 8000; i++) engine.StepMicroTick(tick++, world);
        Assert.True(engine.StonePlaced > 0);
        int quarryAfterBuild = CountStoneInQuarryBand(world, plan);

        // The Hero walks away (the site unloads), then comes back: the streamer generates the chunks from the seed.
        var unloaded = new VoxelWorld();
        int round = (engine.TrackedChunks.Length / HumanCastleSettlementEngine.ChunksCheckedPerTick) + 1;
        for (int t = 0; t < round; t++) engine.StepMicroTick(tick++, unloaded);
        var regenerated = TerrainWorld(strat, plan);
        for (int t = 0; t < round; t++) engine.StepMicroTick(tick++, regenerated);
        Assert.True(engine.RestampedVoxels > 0);

        int missing = 0;
        for (int j = 0; j < engine.JobsDone; j++)
        {
            HumanCastleJob job = plan.Jobs[j];
            for (int i = job.OpStart; i < job.OpStart + job.OpCount; i++)
            {
                HumanCastleVoxelOp op = plan.Ops[i];
                Voxel v = regenerated.GetVoxel(op.X, op.Y, op.Z);
                if (op.IsDig ? !v.IsAir : v.Material != op.Material) missing++;
            }
        }
        Assert.True(missing <= engine.BlockedOps, $"{missing} voxels of finished courses are missing after the reload.");
        Assert.True(CountStoneInQuarryBand(regenerated, plan) <= quarryAfterBuild, "The quarry cuts must stay cut.");
    }

    [Fact]
    public void Engine_EachTouchedChunkReloaded_AtThreeStages_TheWorldEqualsTheLaidPlan_AndStoneIsConserved()
    {
        var settings = FastSettings(6);
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var plan = HumanCastlePlan.CreateNear(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty)!;
        var world = TerrainWorld(strat, plan);
        int quarryBefore = CountStoneInQuarryBand(world, plan);
        var engine = new HumanCastleSettlementEngine(plan, settings);
        ulong tick = 0;

        foreach (int stageTicks in new[] { 3000, 5000, 7000 })
        {
            for (int i = 0; i < stageTicks; i++) engine.StepMicroTick(tick++, world);
            Assert.True(engine.StonePlaced > 0);

            ChunkCoord[] chunks = engine.TrackedChunks.ToArray();
            Assert.True(chunks.Length > 4, "The castle spans many chunks.");
            foreach (ChunkCoord coord in chunks)
            {
                int placed = engine.StonePlaced;
                // The reload check visits ChunksCheckedPerTick chunks each tick, so one round needs this many ticks.
                int round = (chunks.Length / HumanCastleSettlementEngine.ChunksCheckedPerTick) + 1;
                int placedInRounds = 0;
                Assert.True(world.UnloadChunk(coord) || !world.TryGetChunk(coord, out _));
                for (int t = 0; t < round; t++) engine.StepMicroTick(tick++, world);   // the streamer holds no chunk here now
                RegenerateChunk(world, strat, plan, coord);                             // it loads the chunk again from the seed
                for (int t = 0; t < round; t++) engine.StepMicroTick(tick++, world);
                placedInRounds = engine.StonePlaced - placed;
                // A worker lays at most one block per 6 ticks (mason time 0.1 s); a restamp would add many more.
                Assert.True(placedInRounds <= (2 * round * settings.Population / 6) + settings.Population, "A restamp must not count as laid stone.");
                AssertWorldEqualsLaidPlan(engine, world, $"after the reload of {coord}");
            }

            Assert.Equal(engine.StoneQuarried, engine.StonePlaced + engine.StoneInHands);
            Assert.Equal(engine.StoneQuarried, quarryBefore - CountStoneInQuarryBand(world, plan));
        }
        Assert.True(engine.RestampedVoxels > 0);
    }

    [Fact]
    public void Plan_AtThePopulationSliderMaximum_FitsTheBuffersAndTheChunkTable()
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.HumanCastlePopulation, 64);
        var settings = HumanCastleSettings.FromBank(bank);
        Assert.Equal(64, settings.Population);
        var (_, plan) = PlanFor(TestSeed, settings);
        Assert.False(plan.IsTruncated);
        Assert.InRange(plan.OpCount, 1, HumanCastlePlan.MaxVoxelOps);
        var engine = new HumanCastleSettlementEngine(plan, settings);
        Assert.True(engine.TrackedChunks.Length > 0);
        _output.WriteLine($"Population 64: {plan.OpCount} ops, {plan.JobCount} jobs, ward half {plan.WardHalf}, {engine.TrackedChunks.Length} chunks.");
    }

    [Fact]
    public void Site_StaysInsideTheWorldBounds_AndAMinimumDistancePastThemGivesNoSite()
    {
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var settings = DefaultSettings();
        Assert.True(HumanCastleSiteLocator.TryLocate(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty, out HumanCastleSite site));
        float d = MathF.Sqrt((float)site.CenterX * site.CenterX + (float)site.CenterZ * site.CenterZ);
        Assert.True(d + settings.WardHalfWidth + settings.WallThickness + settings.TowerSize <= HumanCastleSiteLocator.MaxDistanceFromStart);

        var far = settings with { SiteMinDistance = 1000.0f };
        Assert.False(HumanCastleSiteLocator.TryLocate(strat, far, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty, out _));
    }

    [Fact]
    public void Engine_QuarryKeepsOffTheGateRoad_AndFootingsDoNotReplaceBuiltBlocks()
    {
        var settings = FastSettings(6);
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var plan = HumanCastlePlan.CreateNear(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty)!;
        var world = TerrainWorld(strat, plan);

        // A dwarf wall block sits in the first footing cell.
        HumanCastleVoxelOp first = plan.Ops[0];
        Assert.True(first.ReplacesTerrain);
        world.SetVoxel(first.X, first.Y, first.Z, Voxel.CreateArchitectural(MaterialId.RockGranite));

        var engine = new HumanCastleSettlementEngine(plan, settings);
        ulong tick = 0;
        for (int i = 0; i < 6000; i++)
        {
            engine.StepMicroTick(tick++, world);
            if (engine.HasQuarry) Assert.False(plan.IsInGateApproach(engine.QuarryColumn.X, engine.QuarryColumn.Z), "The quarry must not cut the gate road.");
        }
        Assert.True(engine.JobsDone > 0);
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(first.X, first.Y, first.Z).Material);
        Assert.True(engine.BlockedOps >= 1);
        Assert.False(engine.IsOpLaid(0));

        (int gx, int gz) = plan.GateOutside;
        Assert.True(plan.IsInGateApproach(gx, gz));
    }

    private static void AssertWorldEqualsLaidPlan(HumanCastleSettlementEngine engine, VoxelWorld world, string when)
    {
        for (int i = 0; i < engine.Plan.OpCount; i++)
        {
            if (!engine.IsOpLaid(i)) continue;
            HumanCastleVoxelOp op = engine.Plan.Ops[i];
            Voxel v = world.GetVoxel(op.X, op.Y, op.Z);
            Assert.True(op.IsDig ? v.IsAir : v.Material == op.Material, $"Laid {op.Material} at ({op.X}, {op.Y}, {op.Z}) is missing {when}.");
        }
    }

    /// <summary>What the streamer does on a load: a new chunk with the terrain of the seed (same depth band as <see cref="TerrainWorld"/>).</summary>
    private static void RegenerateChunk(VoxelWorld world, GeologicalStratigraphyGenerator strat, HumanCastlePlan plan, ChunkCoord coord, int depth = 30)
    {
        world.GetOrCreateChunk(coord);
        int r = plan.Reach + 14;
        for (int lz = 0; lz < VoxelChunk.SizeZ; lz++)
        {
            for (int lx = 0; lx < VoxelChunk.SizeX; lx++)
            {
                int x = (coord.X * VoxelChunk.SizeX) + lx, z = (coord.Z * VoxelChunk.SizeZ) + lz;
                if (Math.Abs(x - plan.Site.CenterX) > r || Math.Abs(z - plan.Site.CenterZ) > r) continue;
                int g = strat.GetSurfaceElevation(x, z);
                for (int ly = 0; ly < VoxelChunk.SizeY; ly++)
                {
                    int y = (coord.Y * VoxelChunk.SizeY) + ly;
                    if (y > g || y < g - depth) continue;
                    StratumSample s = strat.SampleVoxel(x, y, z);
                    if (s.IsSolid) world.SetVoxel(x, y, z, Voxel.CreateSolid(s.EffectiveMaterial));
                }
            }
        }
    }

    private static int CountDigs(HumanCastlePlan plan, int jobsDone)
    {
        int n = 0;
        for (int j = 0; j < jobsDone; j++)
            for (int i = plan.Jobs[j].OpStart; i < plan.Jobs[j].OpStart + plan.Jobs[j].OpCount; i++)
                n += plan.Ops[i].IsDig ? 1 : 0;
        return n;
    }

    private static int InCurrentJob(HumanCastleSettlementEngine engine)
    {
        int done = 0;
        for (int j = 0; j < engine.JobsDone; j++) done += engine.Plan.Jobs[j].OpCount;
        return engine.OpsDone - done;
    }

    [Fact]
    public void Engine_WaitsWithAReason_WhenThereAreNoWorkersOrNoStone()
    {
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var plan = HumanCastlePlan.CreateNear(strat, FastSettings(2), 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty)!;

        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.HumanCastlePopulation, 2);
        var none = HumanCastleSettings.FromBank(bank) with { Population = 0 };
        var idle = new HumanCastleSettlementEngine(plan, none);
        var world = TerrainWorld(strat, plan);
        idle.StepMicroTick(0, world);
        Assert.Equal(HumanCastleWaitReason.NoWorkers, idle.WaitReason);

        // A world with loaded chunks but no rock anywhere: the builders cannot find stone.
        var empty = new VoxelWorld();
        int cx = plan.Site.CenterX, cz = plan.Site.CenterZ;
        for (int y = plan.Site.SurfaceY - 32; y <= plan.TowerTopY + 16; y += 16)
            for (int z = cz - plan.Reach - 16; z <= cz + plan.Reach + 32; z += 16)
                for (int x = cx - plan.Reach - 16; x <= cx + plan.Reach + 32; x += 16)
                    empty.GetOrCreateChunk(VoxelWorld.WorldToChunk(x, y, z, out _, out _, out _));
        var stuck = new HumanCastleSettlementEngine(plan, FastSettings(2));
        for (ulong t = 0; t < 600; t++) stuck.StepMicroTick(t, empty);
        Assert.False(stuck.HasQuarry);
        Assert.Equal(HumanCastleWaitReason.NoReachableStone, stuck.WaitReason);
        Assert.Equal(0, stuck.StonePlaced);

        var far = new HumanCastleSettlementEngine(plan, FastSettings(2));
        far.StepMicroTick(0, new VoxelWorld());
        Assert.Equal(HumanCastleWaitReason.ChunksNotLoaded, far.WaitReason);
    }

    [Fact]
    public void Engine_StepAndRenderStates_DoNotAllocate()
    {
        var settings = FastSettings(8);
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var plan = HumanCastlePlan.CreateNear(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty)!;
        var world = TerrainWorld(strat, plan);
        var engine = new HumanCastleSettlementEngine(plan, settings);
        var states = new HumanCastleRenderState[HumanCastleSettlementEngine.MaxHumans];
        ulong tick = 0;
        int sink = 0;
        for (int i = 0; i < 3000; i++) { engine.StepMicroTick(tick++, world); sink += engine.ProjectRenderStates(states); }

        int placedBefore = engine.StonePlaced;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 6000; i++) { engine.StepMicroTick(tick++, world); sink += engine.ProjectRenderStates(states); }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(engine.StonePlaced > placedBefore, "The measured window must contain building.");
        Assert.True(sink > 0);
        Assert.Equal(0L, allocated);
    }
}
