using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Micro;

public class BlueprintBuilderCrewTests
{
    private const int FloorY = 10;
    private const float BackpackCarryKg = 80f;
    private const ulong FirstBuilderId = 301;
    private static readonly Vector3 Tunic = new(0.8f, 0.5f, 0.2f);
    private static readonly Vector3 StockpileFeet = new(6.5f, FloorY + 1, 6.5f);

    private sealed class Scenario
    {
        public required VoxelWorld World;
        public required BlueprintLayout Layout;
        public required BlueprintConstructionSite Site;
        public required ColonyConstructionLedger Ledger;
        public required ConstructionMaterialStockpile Stockpile;
        public required BlueprintBuilderCrew Crew;
        public readonly BlueprintBuildStep[] Modified = new BlueprintBuildStep[BlueprintBuilderCrew.MaxBuilders];
        public ulong Tick;
    }

    private static VoxelWorld CreateFlatFloorWorld()
    {
        var world = new VoxelWorld();
        for (int x = -4; x <= 48; x++)
        {
            for (int z = -4; z <= 48; z++)
            {
                world.SetVoxel(x, FloorY, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        return world;
    }

    private static Scenario CreateScenario(string blueprintId = "dwarven_bunker_shelter", int builders = BlueprintBuilderCrew.MaxBuilders, float carryKg = BackpackCarryKg, bool stock = true)
    {
        var world = CreateFlatFloorWorld();
        var layout = BlueprintLayout.Resolve(BlueprintCatalog.Get(blueprintId)!);
        var site = BlueprintConstructionSite.Create(world, layout, 22, FloorY + 1, 22);
        var ledger = new ColonyConstructionLedger();
        Assert.True(ledger.TryAddSite(site));

        var stockpile = new ConstructionMaterialStockpile { Position = StockpileFeet };
        if (stock) stockpile.DepositBillOfMaterials(layout);

        var crew = new BlueprintBuilderCrew(builders, FirstBuilderId, carryKg, Tunic);
        crew.Muster(world, StockpileFeet);

        return new Scenario { World = world, Layout = layout, Site = site, Ledger = ledger, Stockpile = stockpile, Crew = crew };
    }

    private static int Step(Scenario s) =>
        s.Crew.StepMicroTick(++s.Tick, s.World, s.Ledger, s.Stockpile, s.Modified);

    private static void RunUntilComplete(Scenario s, int maxTicks = 60_000)
    {
        while (!s.Site.IsComplete && maxTicks-- > 0)
        {
            Step(s);
        }
        Assert.True(s.Site.IsComplete, $"Site not complete: {s.Site.CompletedSteps}/{s.Site.TotalSteps} steps, missing {s.Crew.MissingMaterial}, abandoned trips {s.Crew.TripsAbandoned}.");
    }

    private static int CountMaterialSteps(BlueprintConstructionSite site)
    {
        int count = 0;
        foreach (var step in site.Steps)
        {
            if (step.Action != BlueprintBuildAction.ClearToAir) count++;
        }
        return count;
    }

    [Fact]
    public void Stockpile_DepositWithdrawAndUnitMass_FollowTheItemRegistry()
    {
        var stockpile = new ConstructionMaterialStockpile();
        stockpile.Deposit(MaterialId.RockGranite, 5);
        stockpile.Deposit(MaterialId.WoodOak, 2);
        stockpile.Deposit(MaterialId.None, 9);

        Assert.Equal(7, stockpile.TotalUnits);
        Assert.Equal(3, stockpile.Withdraw(MaterialId.RockGranite, 3));
        Assert.Equal(2, stockpile.Withdraw(MaterialId.RockGranite, 10));
        Assert.Equal(0, stockpile.Withdraw(MaterialId.RockGranite, 1));
        Assert.Equal(2, stockpile.TotalUnits);
        Assert.Equal(5, stockpile.TotalUnitsWithdrawn);

        Span<BlueprintMaterialRequirement> lines = stackalloc BlueprintMaterialRequirement[4];
        Assert.Equal(1, stockpile.CopyStock(lines));
        Assert.Equal(new BlueprintMaterialRequirement(MaterialId.WoodOak, 2), lines[0]);

        // One granite unit has the mass of the Granite Voxel Block item (27 kg). Lighter materials have lighter units.
        Assert.Equal(27.0f, ConstructionMaterialStockpile.GetUnitMassKg(MaterialId.RockGranite), 3);
        Assert.True(ConstructionMaterialStockpile.GetUnitMassKg(MaterialId.WoodOak) < 27.0f);

        stockpile.IsUnlimited = true;
        Assert.Equal(40, stockpile.Withdraw(MaterialId.RockGranite, 40));
        Assert.Equal(2, stockpile.TotalUnits);
    }

    [Fact]
    public void Site_ClaimsAndOutOfOrderSteps_KeepTheLowestIncompleteLayerRule()
    {
        var world = CreateFlatFloorWorld();
        var layout = BlueprintLayout.Resolve(BlueprintCatalog.Get("dwarven_bunker_shelter")!);
        var site = BlueprintConstructionSite.Create(world, layout, 22, FloorY + 1, 22);

        int layerY = site.ActiveLayerY;
        int last = site.TotalSteps - 1;
        Assert.True(site.Steps[last].Y > layerY);
        Assert.True(site.IsStepPlaceable(0));
        Assert.False(site.IsStepPlaceable(last));

        Assert.True(site.TryClaimStep(1, builderId: 3));
        Assert.False(site.TryClaimStep(1, builderId: 4));
        Assert.Equal(3, site.GetClaimOwner(1));

        // Step 1 before step 0: the lowest pending index stays at 0 until step 0 is done.
        Assert.True(site.ExecuteStep(world, 1, out _));
        Assert.False(site.ExecuteStep(world, 1, out _));
        Assert.Equal(0, site.NextStepIndex);
        Assert.Equal(BlueprintConstructionSite.NoClaim, site.GetClaimOwner(1));
        Assert.True(site.ExecuteStep(world, 0, out _));
        Assert.Equal(2, site.NextStepIndex);
        Assert.Equal(2, site.CompletedSteps);

        var ledger = new ColonyConstructionLedger();
        ledger.TryAddSite(site);
        Assert.Equal(0, ledger.RetireCompletedSites());
        while (!site.IsComplete) site.ExecuteNextStep(world, out _);
        Assert.Equal(1, ledger.RetireCompletedSites());
        Assert.Equal(0, ledger.ActiveSiteCount);
        Assert.Same(site, ledger.LastCompletedSite);
    }

    [Fact]
    public void Crew_HaulsMaterialsAndBuildsTheBlueprint_SameVoxelsAsDirectAssembly()
    {
        var s = CreateScenario();
        int materialSteps = CountMaterialSteps(s.Site);
        Assert.Equal(materialSteps, s.Stockpile.TotalUnits);

        RunUntilComplete(s);

        // Reference: the same site assembled directly.
        var reference = CreateFlatFloorWorld();
        var referenceSite = BlueprintConstructionSite.Create(reference, s.Layout, 22, FloorY + 1, 22);
        while (!referenceSite.IsComplete) referenceSite.ExecuteNextStep(reference, out _);

        foreach (var step in s.Site.Steps)
        {
            Voxel expected = reference.GetVoxel(step.X, step.Y, step.Z);
            Voxel actual = s.World.GetVoxel(step.X, step.Y, step.Z);
            Assert.Equal(expected.Material, actual.Material);
            Assert.Equal(expected.IsSolid, actual.IsSolid);
            Assert.Equal(expected.IsFluid, actual.IsFluid);
        }

        // Each unit of the bill of materials left the stock and went into the structure.
        Assert.Equal(0, s.Stockpile.TotalUnits);
        Assert.Equal(materialSteps, s.Stockpile.TotalUnitsWithdrawn);
        Assert.Equal(materialSteps, s.Crew.UnitsPlaced);
        Assert.True(s.Crew.TripsCompleted >= materialSteps / BlueprintBuilderCrew.MaxClaimsPerTrip);
        Assert.Equal(0, s.Crew.TripsAbandoned);
        Assert.Equal(0, s.Ledger.ActiveSiteCount);
        Assert.Equal(1, s.Ledger.CompletedSiteCount);

        // With no work, the builders go back to the stockpile.
        for (int i = 0; i < 1200; i++) Step(s);
        for (int b = 0; b < s.Crew.BuilderCount; b++)
        {
            Assert.Equal(BuilderActivity.Idle, s.Crew.GetActivity(b));
            Assert.True(Vector3.Distance(s.Crew.GetPosition(b), StockpileFeet) < 6f, $"Builder {b} did not go back to the stockpile.");
        }
    }

    [Fact]
    public void Crew_WalksToTheSite_PlacesNoVoxelFromTheStockpile_AndBuildsBottomUp()
    {
        var s = CreateScenario();
        int previousY = int.MinValue;
        int firstPlacementTick = -1;

        for (int tick = 0; tick < 60_000 && !s.Site.IsComplete; tick++)
        {
            int changed = Step(s);
            for (int i = 0; i < Math.Min(changed, s.Modified.Length); i++)
            {
                if (firstPlacementTick < 0) firstPlacementTick = tick;
                Assert.True(s.Modified[i].Y >= previousY, "A voxel was placed below a layer that was in work before.");
                previousY = s.Modified[i].Y;
            }

            // A builder that places must be at the site, not at the stockpile.
            for (int b = 0; b < s.Crew.BuilderCount; b++)
            {
                if (s.Crew.GetActivity(b) == BuilderActivity.Placing)
                {
                    var p = s.Crew.GetPosition(b);
                    bool nearSite = p.X >= 20 && p.X <= 22 + s.Layout.DimX + 2 && p.Z >= 20 && p.Z <= 22 + s.Layout.DimZ + 2;
                    Assert.True(nearSite, $"Builder {b} places from ({p.X:F1}, {p.Z:F1}), which is not at the site.");
                }
            }
        }

        Assert.True(s.Site.IsComplete);
        // The first block needs a load cycle and a walk of more than 15 m: it cannot be there in the first second.
        Assert.True(firstPlacementTick > 60, $"First placement at tick {firstPlacementTick}: the builders did not walk.");
    }

    [Fact]
    public void Crew_CarryCapacity_LimitsTheUnitsOfOneTrip()
    {
        // 27 kg: one granite unit for each trip.
        var s = CreateScenario(carryKg: 27f);
        int maxCarried = 0;
        for (int tick = 0; tick < 6000; tick++)
        {
            Step(s);
            for (int b = 0; b < s.Crew.BuilderCount; b++)
            {
                maxCarried = Math.Max(maxCarried, s.Crew.GetCarriedUnits(b));
            }
        }

        Assert.True(maxCarried >= 1);
        int lightestUnitsFor27Kg = 1;
        foreach (var step in s.Site.Steps)
        {
            if (step.Action == BlueprintBuildAction.ClearToAir) continue;
            lightestUnitsFor27Kg = Math.Max(lightestUnitsFor27Kg, (int)MathF.Floor(27f / ConstructionMaterialStockpile.GetUnitMassKg(step.Material)));
        }
        Assert.True(maxCarried <= Math.Max(1, lightestUnitsFor27Kg), $"A builder carried {maxCarried} units with a 27 kg limit.");
    }

    [Fact]
    public void Crew_WithNoStock_WaitsAndReportsTheMissingMaterial_ThenBuildsWhenStockArrives()
    {
        var s = CreateScenario(stock: false);
        for (int tick = 0; tick < 1200; tick++) Step(s);

        Assert.False(s.Site.IsComplete);
        Assert.Equal(0, s.Crew.UnitsPlaced);
        Assert.NotEqual(MaterialId.None, s.Crew.MissingMaterial);
        foreach (var step in s.Site.Steps)
        {
            if (step.Action != BlueprintBuildAction.ClearToAir)
            {
                Assert.False(s.World.GetVoxel(step.X, step.Y, step.Z).IsSolid && step.Y > FloorY, "A voxel was placed with no material in stock.");
            }
        }

        s.Stockpile.DepositBillOfMaterials(s.Layout);
        RunUntilComplete(s);
        Assert.Equal(0, s.Stockpile.TotalUnits);
    }

    [Fact]
    public void Crew_WorkCellWithNoPath_IsAbandonedAndBlocked_AndTheSiteStillCompletes()
    {
        var s = CreateScenario();

        // A ledge 3 voxels above the ground along one side of the site ring. Its top is a valid place to stand,
        // and it is the nearest work cell for the steps on that side, but no path goes up to it.
        int ringX = 22 - 1;
        for (int z = 22 - 1; z <= 22 + s.Layout.DimZ; z++)
        {
            s.World.SetVoxel(ringX, FloorY + 3, z, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        RunUntilComplete(s, maxTicks: 200_000);

        Assert.True(s.Crew.TripsAbandoned > 0, "No trip was abandoned: the ledge cells were not selected, so the test does not prove the recovery.");
        Assert.Equal(CountMaterialSteps(s.Site), s.Crew.UnitsPlaced);
        // The materials of the abandoned trips went back to the stock and were used: nothing is lost or made.
        Assert.Equal(0, s.Stockpile.TotalUnits);
    }

    [Fact]
    public void Crew_WithUnlimitedStockpile_BuildsWithEmptyStock()
    {
        var s = CreateScenario(stock: false);
        s.Stockpile.IsUnlimited = true;
        RunUntilComplete(s);
        Assert.Equal(0, s.Stockpile.TotalUnits);
        Assert.Equal(CountMaterialSteps(s.Site), s.Crew.UnitsPlaced);
    }

    [Fact]
    public void Crew_SameInputs_GiveTheSamePlacementSequence()
    {
        static List<(ulong Tick, int X, int Y, int Z)> Run()
        {
            var s = CreateScenario(builders: 3);
            var log = new List<(ulong, int, int, int)>();
            for (int tick = 0; tick < 60_000 && !s.Site.IsComplete; tick++)
            {
                int changed = Step(s);
                for (int i = 0; i < Math.Min(changed, s.Modified.Length); i++)
                {
                    log.Add((s.Tick, s.Modified[i].X, s.Modified[i].Y, s.Modified[i].Z));
                }
            }
            Assert.True(s.Site.IsComplete);
            return log;
        }

        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Crew_ProjectsHumanoidPawns_AndTheCarriedBlock()
    {
        var s = CreateScenario();
        var pawns = new PawnRenderState[16];
        var carry = new BuilderCarryRenderState[BlueprintBuilderCrew.MaxBuilders];
        bool sawCarriedBlock = false;

        for (int tick = 0; tick < 3000 && !sawCarriedBlock; tick++)
        {
            Step(s);
            int count = s.Crew.ProjectCarryStates(carry);
            for (int i = 0; i < count; i++)
            {
                if (carry[i].Activity == BuilderActivity.HaulingToSite && carry[i].CarriedUnits > 0)
                {
                    Assert.NotEqual(MaterialId.None, carry[i].Material);
                    sawCarriedBlock = true;
                }
            }
        }
        Assert.True(sawCarriedBlock, "No builder carried a block to the site.");

        s.Crew.ProjectRenderStates(pawns, startIndex: 4, out int written);
        Assert.Equal(s.Crew.BuilderCount, written);
        for (int i = 0; i < written; i++)
        {
            Assert.Equal(FirstBuilderId + (ulong)i, pawns[4 + i].EntityId);
            Assert.True(pawns[4 + i].IsHumanoid);
            Assert.Equal(s.Crew.GetPosition(i), pawns[4 + i].Position);
        }
    }

    [Fact]
    public void Crew_StepMicroTick_MakesZeroHeapAllocations()
    {
        // Warm-up: one full build (paths, loads, placements, retire) so that all code paths are compiled.
        var warm = CreateScenario();
        RunUntilComplete(warm);

        var s = CreateScenario();
        for (int tick = 0; tick < 400; tick++) Step(s);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 2000; tick++)
        {
            s.Crew.StepMicroTick(++s.Tick, s.World, s.Ledger, s.Stockpile, s.Modified);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(s.Crew.UnitsPlaced > 0);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void Crew_HorizontalReachLimit_NeverPlacesOutOfReach_AndWalksCloserToPlace()
    {
        // A 12-block long, 1-high wall: a single builder cannot place the whole row from one spot;
        // every placed voxel must have the builder within Settings.ReachHorizontalMeters horizontally.
        var voxels = new List<BlueprintVoxel>();
        for (int x = 0; x < 12; x++) voxels.Add(new BlueprintVoxel(x, 0, 0, MaterialId.RockGranite));
        var blueprint = new StructureBlueprint("test_long_row_12", "Long Row", "Test", 12, 1, 1, "test", "test", voxels);

        var world = CreateFlatFloorWorld();
        var layout = BlueprintLayout.Resolve(blueprint);
        var site = BlueprintConstructionSite.Create(world, layout, 20, FloorY + 1, 22);
        var ledger = new ColonyConstructionLedger();
        Assert.True(ledger.TryAddSite(site));

        var stockpile = new ConstructionMaterialStockpile { Position = StockpileFeet };
        stockpile.DepositBillOfMaterials(layout);

        var crew = new BlueprintBuilderCrew(1, FirstBuilderId, BackpackCarryKg * 4f, Tunic);
        crew.Muster(world, StockpileFeet);
        float maxReach = crew.Settings.ReachHorizontalMeters;
        var modified = new BlueprintBuildStep[BlueprintBuilderCrew.MaxBuilders];

        for (int tick = 1; tick <= 60_000 && !site.IsComplete; tick++)
        {
            int changed = crew.StepMicroTick((ulong)tick, world, ledger, stockpile, modified);
            for (int i = 0; i < changed; i++)
            {
                var m = modified[i];
                var p = crew.GetPosition(0);
                float dx = p.X - (m.X + 0.5f);
                float dz = p.Z - (m.Z + 0.5f);
                float horiz = MathF.Sqrt((dx * dx) + (dz * dz));
                Assert.True(horiz <= maxReach + 1e-3f, $"Placed ({m.X},{m.Y},{m.Z}) from {horiz:F2}m > reach {maxReach:F2}m.");
            }
        }

        Assert.True(site.IsComplete);

        // If every stand cell in horizontal reach of a target is removed (chasm around an island voxel),
        // the builder does not place across the chasm even though vertical reach matches.
        var chasmWorld = new VoxelWorld();
        for (int x = -4; x <= 48; x++)
        {
            for (int z = -4; z <= 48; z++)
            {
                if (x >= 20 && x <= 26 && z >= 20 && z <= 26) continue; // 7x7 pit around (23, FloorY, 23)
                chasmWorld.SetVoxel(x, FloorY, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        var islandBp = new StructureBlueprint("test_island", "Island", "Test", 1, 1, 1, "test", "test", new List<BlueprintVoxel> { new(0, 0, 0, MaterialId.RockGranite) });
        var islandLayout = BlueprintLayout.Resolve(islandBp);
        var islandSite = BlueprintConstructionSite.Create(chasmWorld, islandLayout, 23, FloorY + 1, 23);
        var islandLedger = new ColonyConstructionLedger();
        islandLedger.TryAddSite(islandSite);
        var islandStock = new ConstructionMaterialStockpile { Position = StockpileFeet };
        islandStock.DepositBillOfMaterials(islandLayout);
        var islandCrew = new BlueprintBuilderCrew(1, FirstBuilderId, BackpackCarryKg, Tunic);
        islandCrew.Muster(chasmWorld, StockpileFeet);

        for (int tick = 1; tick <= 2000; tick++)
        {
            islandCrew.StepMicroTick((ulong)tick, chasmWorld, islandLedger, islandStock, modified);
        }

        Assert.False(islandSite.IsComplete);
        Assert.Equal(0, islandCrew.UnitsPlaced);
    }
}
