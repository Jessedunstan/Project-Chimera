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
    private static (float FoodAfter, int StockAfter, Vector3 Pawn) RunSeekFood(int plumpHelmets)
    {
        var world = new VoxelWorld();
        for (int x = -2; x <= 14; x++)
            for (int z = -2; z <= 14; z++)
                world.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockGranite));
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(10.5f, 5.0f, 10.5f) };
        stockpile.Deposit(MaterialId.FloraPlumpHelmet, plumpHelmets);
        var driver = new PawnJobDriver3D { Stockpile = stockpile };
        var needs = new PawnNeedTracker(201) { FoodSaturation = 0.10f }; // hungry
        var health = PawnHealthSet.CreateFresh();
        Vector3 pawnPos = new(1.5f, 5.0f, 1.5f), velocity = Vector3.Zero, diningTable = new(1.5f, 5.0f, 8.5f);
        Assert.True(driver.StartJob(PawnJobKind.SeekFood, diningTable, new VoxelPathfinder(), world, pawnPos, 1));
        for (ulong tick = 1; tick <= 1200 && driver.CurrentJob != PawnJobKind.Idle; tick++)
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
        return (needs.FoodSaturation, stockpile.GetUnits(MaterialId.FloraPlumpHelmet), pawnPos);
    }

    [Fact]
    public void HungryColonist_EatsOnePlumpHelmetFromTheStockpile()
    {
        var (food, stock, pawn) = RunSeekFood(plumpHelmets: 2);
        Assert.Equal(1, stock); // one unit eaten
        Assert.True(food > 0.10f, $"The food need must rise (now {food}).");
        Assert.True(Vector3.Distance(pawn, new Vector3(10.5f, 5.0f, 10.5f)) <= 1.25f, "The colonist walks to the stockpile to take it.");
    }

    [Fact]
    public void HungryColonist_WithNoPlumpHelmet_EatsAtTheDiningTable_AsBefore()
    {
        var (food, stock, pawn) = RunSeekFood(plumpHelmets: 0);
        Assert.Equal(0, stock);
        Assert.True(food > 0.10f, $"The meal at the table still feeds the colonist (now {food}).");
        Assert.True(Vector3.Distance(pawn, new Vector3(1.5f, 5.0f, 8.5f)) <= 1.25f, "The colonist goes to the dining table.");
    }
}
