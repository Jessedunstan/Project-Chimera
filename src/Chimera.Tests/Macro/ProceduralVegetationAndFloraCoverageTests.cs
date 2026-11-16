using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class ProceduralVegetationAndFloraCoverageTests
{
    private const ulong TestSeed = 1337UL;

    [Theory]
    [InlineData(BiomeId.Forest, UniversalTreeSpeciesId.Oak)]
    [InlineData(BiomeId.BirchForest, UniversalTreeSpeciesId.Birch)]
    [InlineData(BiomeId.Taiga, UniversalTreeSpeciesId.Spruce)]
    [InlineData(BiomeId.Desert, UniversalTreeSpeciesId.SaguaroCactus)]
    [InlineData(BiomeId.DfTowerCapForest, UniversalTreeSpeciesId.TowerCap)]
    [InlineData(BiomeId.PandoraFloatingIslands, UniversalTreeSpeciesId.AnimaTree)]
    public void BiomeVegetation_MapsToAuthenticSpecies(BiomeId biome, UniversalTreeSpeciesId expectedSpecies)
    {
        var resolved = ProceduralTreeGrowthEngine.GetTreeSpeciesForBiome(biome);
        Assert.Equal(expectedSpecies, resolved);
    }

    [Fact]
    public void TryGenerateBiomeVegetationAt_GeneratesTreeOnSolidGround()
    {
        var world = new VoxelWorld();

        // Prepare solid ground at (32, 64, 32)
        world.PlaceVoxel(32, 64, 32, Chimera.Core.Macro.Materials.MaterialId.SoilLoam);

        // Find a coordinate with high Poisson roll to ensure generation
        bool planted = false;
        for (int offset = 0; offset < 50; offset++)
        {
            int testX = 32 + (offset * 16);
            int testZ = 32 + (offset * 16);
            world.PlaceVoxel(testX, 64, testZ, Chimera.Core.Macro.Materials.MaterialId.SoilLoam);
            if (ProceduralTreeGrowthEngine.TryGenerateBiomeVegetationAt(world, TestSeed, testX, 64, testZ, BiomeId.DarkForest))
            {
                planted = true;
                // Verify wood or leaves spawned directly above
                var aboveVoxel = world.GetVoxel(testX, 65, testZ);
                Assert.False(aboveVoxel.IsAir);
                break;
            }
        }

        Assert.True(planted, "Failed to plant procedural vegetation across test candidates.");
    }
}
