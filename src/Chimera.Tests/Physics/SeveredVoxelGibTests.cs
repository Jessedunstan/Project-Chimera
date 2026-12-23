using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class SeveredVoxelGibTests
{
    private static VoxelWorld CreateArenaWorld()
    {
        var world = new VoxelWorld();
        for (int x = -4; x <= 4; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        // Wall at x = 3
        for (int y = 1; y <= 4; y++)
        {
            for (int z = -4; z <= 4; z++)
            {
                world.SetVoxel(3, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        return world;
    }

    [Fact]
    public void LimbGib_BouncesOffWallAndFloor_SettlesAndShedsBlood()
    {
        var world = CreateArenaWorld();
        var gib = SeveredVoxelGibEntity.CreateLimbGib(
            formerOwnerId: 42UL,
            partId: 2,
            position: new Vector3(1.5f, 3.0f, 0.5f),
            initialVelocity: new Vector3(6.0f, 2.0f, 0.0f),
            spawnedTick: 100UL);

        float totalBloodShed = 0f;
        for (int tick = 0; tick < 600; tick++)
        {
            totalBloodShed += gib.StepPhysics(world);
        }

        Assert.Equal(1, gib.IsSettled);
        Assert.True(gib.Position.X < 3.0f, $"Gib must bounce off x=3 wall, got X={gib.Position.X}");
        Assert.True(gib.Position.Y >= 1.0f, $"Gib must rest above y=0 floor, got Y={gib.Position.Y}");
        Assert.True(totalBloodShed > 0f);
        Assert.True(gib.RemainingBloodMl < 350.0f);
    }

    [Fact]
    public void StepPhysics_SteadyStateLoop_ZeroGcAllocations()
    {
        var world = CreateArenaWorld();
        var gib = SeveredVoxelGibEntity.CreateEarGib(
            formerOwnerId: 7UL,
            partId: 6,
            position: new Vector3(0.0f, 5.0f, 0.0f),
            initialVelocity: new Vector3(1.0f, 0.0f, 0.5f),
            spawnedTick: 1UL);

        gib.StepPhysics(world);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 1000; tick++)
        {
            gib.StepPhysics(world);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
