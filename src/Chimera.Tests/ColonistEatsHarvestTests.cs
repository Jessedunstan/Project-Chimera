using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>A hungry colonist eats a harvested Plump Helmet from the colony stockpile (the SeekFood job).</summary>
public class ColonistEatsHarvestTests
{
    private static (float FoodAfter, int StockAfter, Vector3 Pawn, PawnJobKind InitialJobAfterStart, int TotalFoodConsumed) RunSeekFood(
        int plumpHelmets,
        bool attachStockpile = true,
        bool spawnWildPlumpHelmet = false)
    {
        var world = new VoxelWorld();
        for (int x = -2; x <= 14; x++)
            for (int z = -2; z <= 14; z++)
                world.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockGranite));
        if (spawnWildPlumpHelmet)
            world.SetVoxel(5, 5, 5, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));

        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(10.5f, 5.0f, 10.5f) };
        if (plumpHelmets > 0)
            stockpile.Deposit(MaterialId.FloraPlumpHelmet, plumpHelmets);

        var driver = new PawnJobDriver3D { Stockpile = attachStockpile ? stockpile : null };
        var needs = new PawnNeedTracker(201) { FoodSaturation = 0.10f }; // hungry
        var health = PawnHealthSet.CreateFresh();
        Vector3 pawnPos = new(1.5f, 5.0f, 1.5f), velocity = Vector3.Zero, diningTable = new(1.5f, 5.0f, 8.5f);
        Assert.True(driver.StartJob(PawnJobKind.SeekFood, diningTable, new VoxelPathfinder(), world, pawnPos, 1));
        PawnJobKind initialJobAfterStart = driver.CurrentJob;
        for (ulong tick = 1; tick <= 1200 && driver.CurrentJob != PawnJobKind.Idle; tick++)
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
        return (needs.FoodSaturation, stockpile.GetUnits(MaterialId.FloraPlumpHelmet), pawnPos, initialJobAfterStart, driver.TotalFoodConsumed);
    }

    [Fact]
    public void HungryColonist_EatsOnePlumpHelmetFromTheStockpile()
    {
        var (food, stock, pawn, initialJob, consumed) = RunSeekFood(plumpHelmets: 2);
        Assert.Equal(PawnJobKind.SeekFood, initialJob);
        Assert.Equal(1, stock); // one unit eaten
        Assert.Equal(1, consumed);
        Assert.True(food > 0.10f, $"The food need must rise (now {food}).");
        Assert.True(Vector3.Distance(pawn, new Vector3(10.5f, 5.0f, 10.5f)) <= 1.25f, "The colonist walks to the stockpile to take it.");
    }

    [Fact]
    public void HungryColonist_WithNoPlumpHelmet_TransitionsToForageFood_AndDoesNotRestoreFoodWithoutFood()
    {
        var (emptyFood, emptyStock, _, emptyInitialJob, emptyConsumed) = RunSeekFood(plumpHelmets: 0, attachStockpile: true, spawnWildPlumpHelmet: false);
        Assert.Equal(PawnJobKind.ForageFood, emptyInitialJob);
        Assert.Equal(0, emptyStock);
        Assert.Equal(0, emptyConsumed);
        Assert.True(emptyFood <= 0.10f, $"Empty stockpile with no PlumpHelmet must not magically restore food (now {emptyFood}).");

        // A standalone stocked pantry (no attached stockpile) or a wild/stocked PlumpHelmet DOES restore food.
        var (pantryFood, _, pantryPawn, pantryJob, pantryConsumed) = RunSeekFood(plumpHelmets: 0, attachStockpile: false);
        Assert.Equal(PawnJobKind.SeekFood, pantryJob);
        Assert.Equal(1, pantryConsumed);
        Assert.True(pantryFood > 0.10f, $"Standalone pantry/table must feed the colonist (now {pantryFood}).");
        Assert.True(Vector3.Distance(pantryPawn, new Vector3(1.5f, 5.0f, 8.5f)) <= 1.25f, "The colonist goes to the dining table.");

        var (foragedFood, _, _, foragedJob, foragedConsumed) = RunSeekFood(plumpHelmets: 0, attachStockpile: true, spawnWildPlumpHelmet: true);
        Assert.Equal(PawnJobKind.ForageFood, foragedJob);
        Assert.Equal(1, foragedConsumed);
        Assert.True(foragedFood > 0.10f, $"Foraging a wild PlumpHelmet must feed the colonist (now {foragedFood}).");
    }
}
