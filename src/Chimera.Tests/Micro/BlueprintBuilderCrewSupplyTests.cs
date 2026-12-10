using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Micro;

/// <summary>Commander Building Mode part 3: scaffolds, the quarry supply loop and the site status.</summary>
public class BlueprintBuilderCrewSupplyTests
{
    private const int FloorY = 10;
    private const float BackpackCarryKg = 80f;
    private const ulong FirstBuilderId = 301;
    private const int ScaffoldStock = 20;
    private static readonly Vector3 Tunic = new(0.8f, 0.5f, 0.2f);
    private static readonly Vector3 StockpileFeet = new(6.5f, FloorY + 1, 6.5f);

    private sealed class Scenario
    {
        public required VoxelWorld World;
        public required BlueprintConstructionSite Site;
        public required ColonyConstructionLedger Ledger;
        public required ConstructionMaterialStockpile Stockpile;
        public required BlueprintBuilderCrew Crew;
        public readonly BlueprintBuildStep[] Modified = new BlueprintBuildStep[BlueprintBuilderCrew.MaxBuilders];
        public ulong Tick;
    }

    private static VoxelWorld CreateFloorWorld(MaterialId floor)
    {
        var world = new VoxelWorld();
        for (int x = -4; x <= 48; x++)
        {
            for (int z = -4; z <= 48; z++)
            {
                world.SetVoxel(x, FloorY, z, Voxel.CreateSolid(floor));
            }
        }
        return world;
    }

    private static StructureBlueprint Box(string id, int sx, int sy, int sz)
    {
        var voxels = new List<BlueprintVoxel>();
        for (int y = 0; y < sy; y++)
        {
            for (int z = 0; z < sz; z++)
            {
                for (int x = 0; x < sx; x++)
                {
                    voxels.Add(new BlueprintVoxel(x, y, z, MaterialId.RockGranite));
                }
            }
        }
        return new StructureBlueprint(id, id, "Test", sx, sy, sz, "test", "test", voxels);
    }

    private static Scenario CreateScenario(VoxelWorld world, StructureBlueprint blueprint, int originX, int originZ, bool stock, BuilderCrewSettings settings)
    {
        var layout = BlueprintLayout.Resolve(blueprint);
        var site = BlueprintConstructionSite.Create(world, layout, originX, FloorY + 1, originZ);
        var ledger = new ColonyConstructionLedger();
        Assert.True(ledger.TryAddSite(site));

        var stockpile = new ConstructionMaterialStockpile { Position = StockpileFeet };
        if (stock) stockpile.DepositBillOfMaterials(layout);
        stockpile.Deposit(BlueprintBuilderCrew.ScaffoldMaterial, ScaffoldStock);

        var crew = new BlueprintBuilderCrew(BlueprintBuilderCrew.MaxBuilders, FirstBuilderId, BackpackCarryKg, Tunic) { Settings = settings };
        crew.Muster(world, StockpileFeet);
        return new Scenario { World = world, Site = site, Ledger = ledger, Stockpile = stockpile, Crew = crew };
    }

    // A wall 8 long and 6 high: with the default reach of 3 blocks, the top 2 layers need a scaffold.
    private static Scenario CreateWallScenario(bool scaffolds = true) =>
        CreateScenario(CreateFloorWorld(MaterialId.RockGranite), Box("test_wall_6_high", 8, 6, 1), 22, 22, stock: true, BuilderCrewSettings.Default.WithScaffolds(scaffolds));

    // A row of 20 granite blocks on a limestone floor, with no granite in stock. A granite slab (8 x 4) stands 15 blocks
    // from the stockpile. With architectural = true, the slab is a built structure.
    private static Scenario CreateQuarryScenario(bool architecturalSlab = false)
    {
        var world = CreateFloorWorld(MaterialId.RockLimestone);
        for (int z = 2; z <= 9; z++)
        {
            for (int y = FloorY + 1; y <= FloorY + 4; y++)
            {
                world.SetVoxel(SlabX, y, z, architecturalSlab ? Voxel.CreateArchitectural(MaterialId.RockGranite) : Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        return CreateScenario(world, Box("test_row_20", 20, 1, 1), 2, 16, stock: false, BuilderCrewSettings.Default);
    }

    private const int SlabX = 21;

    private static int Step(Scenario s) => s.Crew.StepMicroTick(++s.Tick, s.World, s.Ledger, s.Stockpile, s.Modified);

    private static int CountMaterial(VoxelWorld world, MaterialId material, int minX, int maxX, int minY, int maxY, int minZ, int maxZ)
    {
        int count = 0;
        for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
                for (int z = minZ; z <= maxZ; z++)
                    if (world.GetVoxel(x, y, z).IsSolid && world.GetVoxel(x, y, z).Material == material) count++;
        return count;
    }

    private static bool AllBuildersIdleAtHome(Scenario s)
    {
        for (int b = 0; b < s.Crew.BuilderCount; b++)
        {
            if (s.Crew.GetActivity(b) != BuilderActivity.Idle || s.Crew.GetCarriedUnits(b) != 0) return false;
        }
        var carry = new BuilderCarryRenderState[BlueprintBuilderCrew.MaxBuilders];
        int n = s.Crew.ProjectCarryStates(carry);
        for (int i = 0; i < n; i++)
        {
            if (carry[i].CarriedUnits != 0) return false;
        }
        return true;
    }

    [Fact]
    public void Wall6High_IsCompletedWithAScaffold_UsedFromStandableCells_ThenRemovedWithAllUnitsBack()
    {
        var s = CreateWallScenario();
        int reach = s.Crew.Settings.ReachAboveFeetVoxels;
        bool placedFromScaffold = false;

        for (int tick = 0; tick < 80_000 && !s.Site.IsComplete; tick++)
        {
            int changed = Step(s);
            for (int b = 0; b < s.Crew.BuilderCount; b++)
            {
                var p = s.Crew.GetPosition(b);
                int fx = (int)MathF.Floor(p.X), fy = (int)MathF.Floor(p.Y), fz = (int)MathF.Floor(p.Z);
                bool onScaffold = s.Crew.IsScaffoldCell(fx, fy - 1, fz) && s.World.GetVoxel(fx, fy - 1, fz).IsSolid;
                var activity = s.Crew.GetActivity(b);
                if (onScaffold && (activity == BuilderActivity.Placing || activity == BuilderActivity.Dismantling))
                {
                    Assert.True(VoxelPathfinder.IsValidStandPosition(s.World, fx, fy - 1, fz), $"Builder {b} works from a scaffold cell that is not standable.");
                }
            }

            for (int i = 0; i < Math.Min(changed, s.Modified.Length); i++)
            {
                var m = s.Modified[i];
                if (m.Material == BlueprintBuilderCrew.ScaffoldMaterial) continue;

                // A builder at the site (its trip can end in this tick) has the voxel in reach.
                bool inReach = false;
                for (int b = 0; b < s.Crew.BuilderCount; b++)
                {
                    var p = s.Crew.GetPosition(b);
                    float horizontal = MathF.Sqrt(((p.X - m.X - 0.5f) * (p.X - m.X - 0.5f)) + ((p.Z - m.Z - 0.5f) * (p.Z - m.Z - 0.5f)));
                    if (horizontal < 10f && m.Y <= (int)MathF.Floor(p.Y + 0.01f) + reach)
                    {
                        inReach = true;
                        int fx = (int)MathF.Floor(p.X), fy = (int)MathF.Floor(p.Y + 0.01f), fz = (int)MathF.Floor(p.Z);
                        if (s.Crew.IsScaffoldCell(fx, fy - 1, fz)) placedFromScaffold = true;
                    }
                }
                if (!inReach)
                {
                    var where = new System.Text.StringBuilder();
                    for (int b = 0; b < s.Crew.BuilderCount; b++) where.Append($" [{s.Crew.GetPosition(b)} {s.Crew.GetActivity(b)}]");
                    Assert.Fail($"Voxel ({m.X},{m.Y},{m.Z}) was placed with no builder in reach:{where}");
                }
            }
        }

        Assert.True(s.Site.IsComplete, $"Wall not complete: {s.Site.CompletedSteps}/{s.Site.TotalSteps}, reason {s.Crew.WaitingReason} {s.Crew.WaitingMaterial}, abandoned {s.Crew.TripsAbandoned}.");
        Assert.True(s.Crew.ScaffoldUnitsPlaced > 0, "The wall was completed with no scaffold.");
        Assert.True(placedFromScaffold, "No wall voxel was placed by a builder on the scaffold.");

        // After completion the crew removes the scaffold top down and carries the units back.
        for (int tick = 0; tick < 30_000 && !(s.Crew.ScaffoldVoxelsUp == 0 && AllBuildersIdleAtHome(s)); tick++) Step(s);

        Assert.Equal(0, s.Crew.ScaffoldVoxelsUp);
        Assert.Equal(0, CountMaterial(s.World, BlueprintBuilderCrew.ScaffoldMaterial, 10, 40, FloorY - 8, FloorY + 12, 10, 40));
        Assert.Equal(s.Crew.ScaffoldUnitsPlaced, s.Crew.ScaffoldUnitsReturned);
        Assert.Equal(ScaffoldStock, s.Stockpile.GetUnits(BlueprintBuilderCrew.ScaffoldMaterial));
        Assert.Equal(0, s.Stockpile.GetUnits(MaterialId.RockGranite));
        Assert.Equal(8 * 6, CountMaterial(s.World, MaterialId.RockGranite, 22, 29, FloorY + 1, FloorY + 6, 22, 22));
    }

    [Fact]
    public void Wall6High_WithScaffoldsOff_StopsAtTheReachHeight_WithTheReason()
    {
        var s = CreateWallScenario(scaffolds: false);
        int reach = s.Crew.Settings.ReachAboveFeetVoxels;
        for (int tick = 0; tick < 25_000; tick++) Step(s);

        Assert.False(s.Site.IsComplete);
        Assert.Equal(BuildWaitReason.ScaffoldsOff, s.Crew.WaitingReason);
        Assert.Equal(BuildWaitReason.ScaffoldsOff, s.Crew.GetSiteStatus(s.Site, s.Stockpile).Reason);
        Assert.Equal(0, s.Crew.ScaffoldUnitsPlaced);

        int groundFeetY = FloorY + 1;
        for (int y = groundFeetY; y <= FloorY + 6; y++)
        {
            int expected = y <= groundFeetY + reach ? 8 : 0;
            Assert.Equal(expected, CountMaterial(s.World, MaterialId.RockGranite, 22, 29, y, y, 22, 22));
        }
    }

    [Fact]
    public void Quarry_With0GraniteInStock_Quarries20FromAFace15BlocksAway_AndCompletesTheRow()
    {
        var s = CreateQuarryScenario();
        int slabBefore = CountMaterial(s.World, MaterialId.RockGranite, SlabX, SlabX, FloorY + 1, FloorY + 4, 2, 9);
        Assert.Equal(32, slabBefore);
        Assert.Equal(15, SlabX - (int)MathF.Floor(StockpileFeet.X));

        bool sawQuarrier = false;
        for (int tick = 0; tick < 80_000 && !s.Site.IsComplete; tick++)
        {
            Step(s);
            if (s.Crew.QuarriersAtWork > 0)
            {
                sawQuarrier = true;
                var status = s.Crew.GetSiteStatus(s.Site, s.Stockpile);
                Assert.True(status.QuarriersAtWork > 0);
            }
        }

        Assert.True(s.Site.IsComplete, $"Row not complete: {s.Site.CompletedSteps}/{s.Site.TotalSteps}, reason {s.Crew.WaitingReason} {s.Crew.WaitingMaterial}, quarried {s.Crew.UnitsQuarried}.");
        Assert.True(sawQuarrier);
        Assert.Equal(20, s.Crew.UnitsQuarried);
        Assert.Equal(slabBefore - 20, CountMaterial(s.World, MaterialId.RockGranite, SlabX, SlabX, FloorY + 1, FloorY + 4, 2, 9));
        Assert.Equal(20, CountMaterial(s.World, MaterialId.RockGranite, 2, 21, FloorY + 1, FloorY + 1, 16, 16));
        Assert.Equal(0, s.Stockpile.GetUnits(MaterialId.RockGranite));

        var done = s.Crew.GetSiteStatus(s.Site, s.Stockpile);
        Assert.Equal(done.TotalSteps, done.BuiltSteps);
    }

    [Fact]
    public void Quarry_RefusesArchitecturalVoxels_ReportsNoSourceOnce_AndMakesNoBusyLoop()
    {
        var s = CreateQuarryScenario(architecturalSlab: true);
        const int ticks = 20_000;
        for (int tick = 0; tick < ticks; tick++) Step(s);

        Assert.Equal(32, CountMaterial(s.World, MaterialId.RockGranite, SlabX, SlabX, FloorY + 1, FloorY + 4, 2, 9));
        Assert.Equal(0, s.Crew.UnitsQuarried);
        Assert.Equal(0, s.Site.CompletedSteps);
        Assert.Equal(BuildWaitReason.NoSourceInRange, s.Crew.WaitingReason);
        Assert.Equal(MaterialId.RockGranite, s.Crew.WaitingMaterial);
        Assert.Equal(1, s.Crew.NoSourceReports);

        var status = s.Crew.GetSiteStatus(s.Site, s.Stockpile);
        Assert.Equal(BuildWaitReason.NoSourceInRange, status.Reason);
        Assert.Equal(MaterialId.RockGranite, status.MissingMaterial);
        Assert.Equal(20, status.MissingUnits);

        // A failed search waits for the retry time: the number of searches and path requests stays small.
        int retryTicks = BlueprintBuilderCrew.WorkCycleTicks * s.Crew.Settings.NoSourceRetryWorkCycles;
        Assert.True(s.Crew.QuarrySearches <= (ticks / retryTicks) + 1, $"{s.Crew.QuarrySearches} quarry searches in {ticks} ticks.");
        Assert.True(s.Crew.PathRequests <= BlueprintBuilderCrew.MaxBuilders, $"{s.Crew.PathRequests} path requests with no work.");
    }

    [Fact]
    public void ScaffoldAndQuarry_SameInputs_GiveTheSameSequence()
    {
        static List<(ulong, int, int, int, MaterialId)> Run(Func<Scenario> create)
        {
            var s = create();
            var log = new List<(ulong, int, int, int, MaterialId)>();
            for (int tick = 0; tick < 40_000 && !s.Site.IsComplete; tick++)
            {
                int changed = Step(s);
                for (int i = 0; i < Math.Min(changed, s.Modified.Length); i++)
                {
                    log.Add((s.Tick, s.Modified[i].X, s.Modified[i].Y, s.Modified[i].Z, s.Modified[i].Material));
                }
            }
            Assert.True(s.Site.IsComplete);
            return log;
        }

        Assert.Equal(Run(() => CreateWallScenario()), Run(() => CreateWallScenario()));
        Assert.Equal(Run(() => CreateQuarryScenario()), Run(() => CreateQuarryScenario()));
    }

    [Fact]
    public void ScaffoldAndQuarryWork_StepMicroTick_MakesZeroHeapAllocations()
    {
        // Warm-up: one full run of each scenario, so that all code paths are compiled.
        var warmWall = CreateWallScenario();
        for (int i = 0; i < 80_000 && !(warmWall.Site.IsComplete && warmWall.Crew.ScaffoldVoxelsUp == 0); i++) Step(warmWall);
        var warmQuarry = CreateQuarryScenario();
        for (int i = 0; i < 80_000 && !warmQuarry.Site.IsComplete; i++) Step(warmQuarry);

        var scenarios = new[] { CreateWallScenario(), CreateQuarryScenario() };
        for (int n = 0; n < scenarios.Length; n++)
        {
            var s = scenarios[n];

            // The top of the wall is in the next voxel chunk (16 voxels high). The world allocates that chunk on the
            // first write; that is world growth, not the crew step. Write it before the measurement.
            s.World.SetVoxel(31, 31, 31, Voxel.CreateSolid(MaterialId.RockLimestone));
            s.World.SetVoxel(31, 31, 31, Voxel.Air);

            for (int tick = 0; tick < 400; tick++) Step(s);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < 6000; tick++)
            {
                s.Crew.StepMicroTick(++s.Tick, s.World, s.Ledger, s.Stockpile, s.Modified);
                s.Crew.GetSiteStatus(s.Site, s.Stockpile);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(allocated == 0, $"Scenario {n} allocated {allocated} bytes.");
        }
    }
}
