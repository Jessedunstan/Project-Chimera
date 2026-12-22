using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Macro.Structures;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class ErdtreeAndCavernHallTests
{
    private static readonly ulong TestSeed = WorldConfig.HashSeed("3249654f4f44954");

    [Fact]
    public void ErdtreeLandmarkLocator_FindsRareMegaTrees_ZeroAlloc_AndMatchesDescriptors()
    {
        var strata = new GeologicalStratigraphyGenerator(TestSeed);
        Span<ErdtreeLandmarkDescriptor> buf = stackalloc ErdtreeLandmarkDescriptor[16];

        // Search around the known GiantRedwoodCanopyGrove at (344, -2968)
        _ = ErdtreeLandmarkLocator.FindErdtreesNear(TestSeed, strata, 344f, -2968f, 12000f, buf);

        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = ErdtreeLandmarkLocator.FindErdtreesNear(TestSeed, strata, 344f, -2968f, 12000f, buf);
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, alloc);
        Assert.True(count >= 1, "Expected at least one rare Erdtree within 12km of TEST SEED GiantRedwoodCanopyGrove.");
        for (int i = 0; i < count; i++)
        {
            Assert.InRange(buf[i].HeightMeters, ErdtreeMegaTreeGenerator.ErdtreeMinHeightMeters, ErdtreeMegaTreeGenerator.ErdtreeMaxHeightMeters);
            Assert.True(buf[i].TrunkRadiusMeters >= 12);
            Assert.True(buf[i].CanopyRadiusMeters >= 60);
        }
    }

    [Fact]
    public void ErdtreeMegaTreeGenerator_BuildsHollowWalkableTrunk_AndBioluminescentCrown()
    {
        var world = new VoxelWorld();
        var desc = ErdtreeMegaTreeGenerator.GenerateErdtreeMegaTree(world, 0, 60, 0, TestSeed, isElvenColony: true, maxRasterHeightOverride: 160);

        Assert.InRange(desc.HeightMeters, 300, 620);
        Assert.True(desc.IsGoldenErdtree);
        // Sanctuary interior at base is walkable air, perimeter is WoodRedwood
        Assert.True(world.GetVoxel(0, 64, 0).IsAir);
        int outerR = (int)MathF.Floor(ErdtreeMegaTreeGenerator.GetTrunkOuterRadius(in desc, 20));
        Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(outerR - 1, 80, 0).Material);
        // Crown top has FloraLeaves
        Assert.Equal(MaterialId.FloraLeaves, world.GetVoxel(0, 60 + 160, 0).Material);
    }

    [Fact]
    public void GiantBiomeStandardTrees_ScaleToTwentyX_OutsideGenomeCap()
    {
        int height = ErdtreeMegaTreeGenerator.ComputeGiantBiomeTreeHeight(TestSeed, 0, 0);
        Assert.InRange(height, ErdtreeMegaTreeGenerator.GiantTreeMinHeightMeters, ErdtreeMegaTreeGenerator.GiantTreeMaxHeightMeters);
        Assert.True(height >= 50);

        var world = new VoxelWorld();
        int placedHeight = ErdtreeMegaTreeGenerator.GenerateGiantBiomeTree(world, 0, 60, 0, TestSeed);
        Assert.Equal(height, placedHeight);
        Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(0, 60 + height - 1, 0).Material);
    }

    [Fact]
    public void ProceduralStructurePlacer_DefaultCavernHall_UsesRealArchitecturalVoxels()
    {
        var world = new VoxelWorld();
        ProceduralStructurePlacer.GenerateDefaultCavernHall(world, 0, 60, 0);

        Assert.True(world.GetVoxel(0, 60, 0).IsArchitectural);
        Assert.Equal(MaterialId.RockLimestone, world.GetVoxel(0, 60, 0).Material);
        // Doorway & interior air
        Assert.True(world.GetVoxel(0, 62, 0).IsAir);
        Assert.True(world.GetVoxel(0, 62, -7).IsAir);
        // Vaulted ceiling
        Assert.True(world.GetVoxel(0, 60 + 6 + 2, 0).IsSolid);
    }
}
