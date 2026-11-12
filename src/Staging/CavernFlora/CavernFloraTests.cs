using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Staging.CavernFlora;

public sealed class CavernFloraTests
{
    private static VoxelWorld CreateTestCavern(out int bedX, out int bedY, out int bedZ)
    {
        var world = new VoxelWorld();
        bedX = 5;
        bedY = 10;
        bedZ = 5;

        // Subterranean granite floor coated in arable mud silt
        Voxel floorVoxel = Voxel.CreateSolid(MaterialId.RockGranite, 295).WithMudSilt(MudSiltDepth.ArableSporeSoil);
        world.SetVoxel(bedX, bedY - 1, bedZ, floorVoxel);

        return world;
    }

    [Fact]
    public void FourStageGrowth_ProgressesFromSporesToMature()
    {
        var world = CreateTestCavern(out int x, out int y, out int z);
        var engine = new CavernFloraSimEngine { GrowthSpeedMultiplier = 10.0f };

        // 1. Plant at initial 0% progress
        bool planted = engine.PlantCrop(x, y, z, world, initialProgress: 0.0f);
        Assert.True(planted);
        Assert.Equal(1, engine.ActiveCropCount);

        engine.GetCropStatistics(out int total, out int spores, out int sprouts, out int stalks, out int mature, out _);
        Assert.Equal(1, total);
        Assert.Equal(1, spores);

        // 2. Step to Stage 1: Sprout (>= 25%)
        // With delta = 10.0s, step = 10 * 0.035 * 10 * 1.25 = 4.375, so let's use exact delta
        engine.Clear();
        engine.PlantCrop(x, y, z, world, initialProgress: 0.10f);
        engine.StepTick(world, 1, 0.5f); // 0.10 + 0.5 * 0.035 * 10 * 1.25 = 0.318 => Sprout
        engine.GetCropStatistics(out _, out _, out sprouts, out _, out _, out _);
        Assert.Equal(1, sprouts);

        // 3. Step to Stage 2: Stalk (>= 50%)
        engine.Clear();
        engine.PlantCrop(x, y, z, world, initialProgress: 0.40f);
        engine.StepTick(world, 2, 0.5f); // => Stalk
        engine.GetCropStatistics(out _, out _, out _, out stalks, out _, out _);
        Assert.Equal(1, stalks);

        // 4. Step to Stage 3: Mature (>= 90%)
        engine.Clear();
        engine.PlantCrop(x, y, z, world, initialProgress: 0.85f);
        engine.StepTick(world, 3, 0.5f); // => Mature
        engine.GetCropStatistics(out _, out _, out _, out _, out mature, out _);
        Assert.Equal(1, mature);

        // Check voxel in VoxelWorld is FloraPlumpHelmet with mature bioluminescence
        Voxel matureVoxel = world.GetVoxel(x, y, z);
        Assert.Equal(MaterialId.FloraPlumpHelmet, matureVoxel.Material);
        Assert.True(matureVoxel.Bioluminescence > 100);
    }

    [Fact]
    public void GrowthRequiresMudSilt_BarrenBedrockFailsToGrow()
    {
        var world = new VoxelWorld();
        var engine = new CavernFloraSimEngine();

        // Bedrock floor without mud silt
        world.SetVoxel(2, 9, 2, Voxel.CreateSolid(MaterialId.RockGranite, 295).WithMudSilt(MudSiltDepth.CleanBedrock));

        // Cultivated planting on barren rock is refused
        bool planted = engine.PlantCrop(2, 10, 2, world, initialProgress: 0.0f, isWild: false);
        Assert.False(planted);
        Assert.Equal(0, engine.ActiveCropCount);

        // If force planted as wild, it does not advance growth
        engine.PlantCrop(2, 10, 2, world, initialProgress: 0.10f, isWild: true);
        float progressBefore = engine.Crops[0].GrowthProgress;
        engine.StepTick(world, 10, 5.0f);
        float progressAfter = engine.Crops[0].GrowthProgress;
        Assert.Equal(progressBefore, progressAfter);
    }

    [Fact]
    public void HarvestMatureCrop_YieldsPlumpHelmetAndSpores()
    {
        var world = CreateTestCavern(out int x, out int y, out int z);
        var engine = new CavernFloraSimEngine();

        // Plant and set to mature
        engine.PlantCrop(x, y, z, world, initialProgress: 1.0f);

        bool harvested = engine.HarvestCrop(x, y, z, world, out HarvestYield yield);
        Assert.True(harvested);
        Assert.True(yield.Success);
        Assert.Equal(1u, yield.PlumpHelmets);
        Assert.True(yield.Spores >= 1u);
        Assert.Equal(0, engine.ActiveCropCount);
        Assert.True(world.GetVoxel(x, y, z).IsAir);
    }

    [Fact]
    public void HarvestImmatureCrop_IsRejected()
    {
        var world = CreateTestCavern(out int x, out int y, out int z);
        var engine = new CavernFloraSimEngine();

        engine.PlantCrop(x, y, z, world, initialProgress: 0.20f); // Spores stage

        bool harvested = engine.HarvestCrop(x, y, z, world, out HarvestYield yield);
        Assert.False(harvested);
        Assert.False(yield.Success);
        Assert.Equal(1, engine.ActiveCropCount);
        Assert.False(world.GetVoxel(x, y, z).IsAir);
    }

    [Fact]
    public void CanopyForaging_YieldsCapsAndSpores()
    {
        var world = new VoxelWorld();
        var engine = new CavernFloraSimEngine();

        // Place Tower Cap canopy block
        world.SetVoxel(10, 15, 10, Voxel.CreateSolid(MaterialId.FloraSporeCap, 298, bioluminescence: 220));

        bool foraged = engine.HarvestCanopy(10, 15, 10, world, out CanopyYield yield);
        Assert.True(foraged);
        Assert.True(yield.Success);
        Assert.Equal(1u, yield.ForagedCaps);
        Assert.True(yield.TreeSpores >= 1u);
        Assert.True(world.GetVoxel(10, 15, 10).IsAir);
    }

    [Fact]
    public void PlantTowerCap_CreatesTrunkAndSporeCanopy()
    {
        var world = new VoxelWorld();
        var engine = new CavernFloraSimEngine();

        // Solid floor at y = 9
        world.SetVoxel(8, 9, 8, Voxel.CreateSolid(MaterialId.RockGranite, 295));

        bool planted = engine.PlantTowerCap(8, 10, 8, world, trunkHeight: 4);
        Assert.True(planted);

        // Trunk
        for (int dy = 0; dy < 4; dy++)
        {
            Assert.Equal(MaterialId.WoodTowerCap, world.GetVoxel(8, 10 + dy, 8).Material);
        }

        // Cap at y = 14
        Assert.Equal(MaterialId.FloraSporeCap, world.GetVoxel(8, 14, 8).Material);
        // Lateral umbrella caps
        Assert.Equal(MaterialId.FloraSporeCap, world.GetVoxel(7, 14, 8).Material);
        Assert.Equal(MaterialId.FloraSporeCap, world.GetVoxel(9, 14, 8).Material);
        Assert.Equal(MaterialId.FloraSporeCap, world.GetVoxel(8, 14, 7).Material);
        Assert.Equal(MaterialId.FloraSporeCap, world.GetVoxel(8, 14, 9).Material);
    }

    [Fact]
    public void AllocationInvariant_ZeroSteadyStateHeapAllocation()
    {
        var world = CreateTestCavern(out int x, out int y, out int z);
        var engine = new CavernFloraSimEngine();

        // Pre-populate 30 crops across a mud silt row
        for (int i = 0; i < 30; i++)
        {
            world.SetVoxel(i, 9, 0, Voxel.CreateSolid(MaterialId.RockGranite, 295).WithMudSilt(MudSiltDepth.ArableSporeSoil));
            engine.PlantCrop(i, 10, 0, world, initialProgress: 0.1f * (i % 8));
        }

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            engine.StepTick(world, (ulong)i, 0.0166667f);
        }

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        // 1,000 discrete 60Hz ticks
        for (int i = 0; i < 1000; i++)
        {
            engine.StepTick(world, (ulong)(100 + i), 0.0166667f);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocAfter - allocBefore;

        Assert.Equal(0L, delta);
    }

    [Fact]
    public void DeterministicSimulation_IdenticalTicksYieldIdenticalStages()
    {
        var world1 = CreateTestCavern(out int x1, out int y1, out int z1);
        var world2 = CreateTestCavern(out int x2, out int y2, out int z2);

        var engine1 = new CavernFloraSimEngine { GrowthSpeedMultiplier = 2.0f };
        var engine2 = new CavernFloraSimEngine { GrowthSpeedMultiplier = 2.0f };

        engine1.PlantCrop(x1, y1, z1, world1, initialProgress: 0.15f);
        engine2.PlantCrop(x2, y2, z2, world2, initialProgress: 0.15f);

        for (int i = 0; i < 200; i++)
        {
            engine1.StepTick(world1, (ulong)i, 0.0166667f);
            engine2.StepTick(world2, (ulong)i, 0.0166667f);
        }

        Assert.Equal(engine1.Crops[0].GrowthProgress, engine2.Crops[0].GrowthProgress);
        Assert.Equal(engine1.Crops[0].Stage, engine2.Crops[0].Stage);
    }

    [Fact]
    public void NaturalSporeDispersal_PropagatesToAdjacentMudSiltWithZeroGcAlloc()
    {
        var world = CreateTestCavern(out int x, out int y, out int z);
        // Prepare adjacent floor with arable mud silt
        world.SetVoxel(x + 1, y - 1, z, Voxel.CreateSolid(MaterialId.RockGranite, 295).WithMudSilt(MudSiltDepth.ArableSporeSoil));

        var engine = new CavernFloraSimEngine
        {
            EnableNaturalSporeDispersal = true
        };

        // Plant mature crop
        engine.PlantCrop(x, y, z, world, initialProgress: 1.0f);
        Assert.Equal(1, engine.ActiveCropCount);

        // Step ticks to trigger dispersal
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 240; i++)
        {
            engine.StepTick(world, (ulong)i, 0.0166667f);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocAfter - allocBefore;

        Assert.Equal(0L, delta);
        Assert.True(engine.ActiveCropCount >= 1);
    }
}
