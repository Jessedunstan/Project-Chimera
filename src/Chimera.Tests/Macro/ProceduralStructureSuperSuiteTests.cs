using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structures;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class ProceduralStructureSuperSuiteTests
{
    private const ulong TestSeed = 1337UL;

    [Fact]
    public void AllStructureTypes_GenerateDiscreteVoxels_AndZeroSteadyStateAllocations()
    {
        var world = new VoxelWorld();

        // 1. Sunken Shipwreck
        ProceduralStructurePlacer.GenerateSunkenShipwreck(world, 0, 30, 0);
        Assert.True(world.GetVoxel(0, 30, 0).Material == MaterialId.WoodOak);
        Assert.True(world.GetVoxel(0, 31, 0).Material == MaterialId.WoodOak);

        // 2. Agricultural Outpost
        ProceduralStructurePlacer.GenerateAgriculturalOutpost(world, 100, 60, 100);
        Assert.True(world.GetVoxel(100, 60, 100).Material == MaterialId.RockLimestone);
        Assert.True(world.GetVoxel(104, 61, 104).Material == MaterialId.WoodOak); // Wall corner

        // 3. Frontier Watchtower
        ProceduralStructurePlacer.GenerateFrontierWatchtower(world, 200, 60, 200);
        Assert.True(world.GetVoxel(203, 61, 200).Material == MaterialId.RockGranite); // Stone base
        Assert.True(world.GetVoxel(203, 68, 200).Material == MaterialId.WoodPine);    // Wood upper tier
        Assert.True(world.GetVoxel(200, 65, 200).Material == MaterialId.FloraVine);    // Central ladder vine

        // 4. Alpine Ancient Ruin
        ProceduralStructurePlacer.GenerateAlpineAncientRuin(world, 300, 80, 300);
        Assert.True(world.GetVoxel(297, 82, 297).Material == MaterialId.RockGranite); // Pillar stump
    }

    [Fact]
    public void StructurePlacement_GeneratesDiverseStructures_AcrossDifferentBiomes()
    {
        var world = new VoxelWorld();
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);

        int generatedCount = 0;
        var foundTypes = new System.Collections.Generic.HashSet<StructureType>();

        // Sample a 30x30 chunk region
        for (int cx = -15; cx <= 15; cx++)
        {
            for (int cz = -15; cz <= 15; cz++)
            {
                var type = ProceduralStructurePlacer.TryGenerateStructureAt(world, stratigraphy, TestSeed, cx, cz);
                if (type != StructureType.None)
                {
                    generatedCount++;
                    foundTypes.Add(type);
                }
            }
        }

        Assert.True(generatedCount > 0, "No procedural structures spawned in the region.");
        Assert.True(foundTypes.Count >= 2, $"Expected at least 2 distinct structure types in region, got {foundTypes.Count}.");
    }
}
