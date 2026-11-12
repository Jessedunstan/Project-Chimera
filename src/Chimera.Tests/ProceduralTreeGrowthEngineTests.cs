using System;
using Xunit;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Tests;

public class ProceduralTreeGrowthEngineTests
{
    [Fact]
    public void GenerateTree_All22Species_GenerateDiscreteVoxels()
    {
        var world = new VoxelWorld();

        for (byte s = 1; s <= 22; s++)
        {
            var species = (UniversalTreeSpeciesId)s;
            int placed = ProceduralTreeGrowthEngine.GenerateTree(
                world,
                s * 20, 10, 0,
                species,
                TreeGrowthStage.Mature,
                worldSeed: 1337
            );

            Assert.True(placed > 0, $"Tree species {species} must generate at least 1 voxel block");

            // Trunk block at base must be solid
            var trunk = world.GetVoxel(s * 20, 10, 0);
            Assert.True(trunk.IsSolid, $"Tree {species} base at ({s * 20}, 10, 0) must be solid");
        }
    }

    [Fact]
    public void EvaluateSoilConditions_SiltAndWater_BoostGrowthRates()
    {
        var world = new VoxelWorld();

        // 1. Fertile Silt + Water nearby
        world.SetVoxel(0, 9, 0, Voxel.CreateSolid(MaterialId.SoilSilt));
        world.SetVoxel(1, 9, 0, Voxel.CreateSolid(MaterialId.LiquidWater));

        ProceduralTreeGrowthEngine.EvaluateSoilConditions(world, 0, 10, 0, out float fertileSilt, out float wetMoist);
        Assert.True(fertileSilt >= 1.5f, "Muddy silt must provide >= 1.5x fertility boost");
        Assert.True(wetMoist >= 0.9f, "Proximity to liquid water must provide >= 0.9 moisture");

        // 2. Hard Stone substrate
        world.SetVoxel(100, 9, 100, Voxel.CreateSolid(MaterialId.RockGranite));

        ProceduralTreeGrowthEngine.EvaluateSoilConditions(world, 100, 10, 100, out float stoneFertility, out float dryMoist);
        Assert.True(stoneFertility <= 0.3f, "Hard granite rock must stunt tree fertility (<= 0.3x)");
    }

    [Fact]
    public void TickGrowth_AdvancesThroughGrowthStages()
    {
        var world = new VoxelWorld();
        world.SetVoxel(0, 9, 0, Voxel.CreateSolid(MaterialId.SoilSilt));

        var sapling = ProceduralTreeGrowthEngine.PlantSapling(world, 0, 10, 0, UniversalTreeSpeciesId.TowerCap, currentTick: 0);
        Assert.Equal(TreeGrowthStage.Sapling, sapling.Stage);

        // Advance 2000 ticks under fertile conditions
        bool stageUpgraded = ProceduralTreeGrowthEngine.TickGrowth(world, ref sapling, currentTick: 2000, worldSeed: 42);
        Assert.True(stageUpgraded, "Fertile sapling must advance to next growth stage");
        Assert.Equal(TreeGrowthStage.Sprout, sapling.Stage);
    }
}
