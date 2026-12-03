using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Xunit;

namespace Chimera.Tests;

public sealed class CavernExpeditionWaypointTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void CavernExpeditionWaypoint_ResolvesAllFourBiomesAndGuaranteesHeadroom(int biomeIdx)
    {
        var engine = new CavernBiomeTensorEngine(TestSeed);
        var world = new VoxelWorld();

        // Populate solid bedrock block around depth bands so fallback pocket carving is tested deterministically
        int surfaceY = 64;
        var anchor = engine.FindSafeExpeditionAnchor(world, 0, 0, surfaceY, biomeIdx, searchRadius: 12);

        Assert.Equal(biomeIdx, anchor.TargetBiomeIndex);
        Assert.True(anchor.BiomeAffinity > 0.0f, $"Expected positive Gaussian biome affinity for biome {biomeIdx}.");
        Assert.True(anchor.Y < surfaceY - 8, $"Expedition anchor Y={anchor.Y} must be subterranean below surfaceY={surfaceY}.");

        CavernBiomeTensorEngine.EnsureSafeExpeditionPocket(world, in anchor);

        // Verify Law IV solid footing and 2-block open-air headroom
        Assert.True(world.GetVoxel(anchor.X, anchor.Y - 1, anchor.Z).IsSolid, "Anchor must have solid footing.");
        Assert.False(world.GetVoxel(anchor.X, anchor.Y, anchor.Z).IsSolid, "Anchor feet voxel must be open air.");
        Assert.False(world.GetVoxel(anchor.X, anchor.Y + 1, anchor.Z).IsSolid, "Anchor head voxel must be open air.");
    }

    [Fact]
    public void CavernExpeditionWaypoint_PrefersExistingNaturalCavernPocketWhenPresent()
    {
        var engine = new CavernBiomeTensorEngine(TestSeed);
        var world = new VoxelWorld();

        // Create an authentic natural cavern pocket at (4, 38, 4) inside the Upper Silt depth band (surfaceY=64 -> [36..54])
        world.SetVoxel(4, 37, 4, new Voxel(MaterialId.RockLimestone, 255));
        world.SetVoxel(4, 38, 4, Voxel.Air);
        world.SetVoxel(4, 39, 4, Voxel.Air);

        var anchor = engine.FindSafeExpeditionAnchor(world, 0, 0, 64, targetBiomeIndex: 0, searchRadius: 8);

        Assert.False(anchor.RequiresPocketCarve, "Should select the pre-existing natural cavern pocket without carving.");
        Assert.Equal(4, anchor.X);
        Assert.Equal(38, anchor.Y);
        Assert.Equal(4, anchor.Z);
    }

    [Fact]
    public void CavernExpeditionWaypoint_ZeroSteadyStateGcAllocation()
    {
        var engine = new CavernBiomeTensorEngine(TestSeed);
        var world = new VoxelWorld();
        world.SetVoxel(0, 44, 0, new Voxel(MaterialId.RockLimestone, 255));

        // Warmup
        _ = engine.FindSafeExpeditionAnchor(world, 0, 0, 64, 0, searchRadius: 6);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var anchor = engine.FindSafeExpeditionAnchor(world, 0, 0, 64, 0, searchRadius: 6);
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, delta);
        Assert.Equal(0, anchor.TargetBiomeIndex);
    }
}
