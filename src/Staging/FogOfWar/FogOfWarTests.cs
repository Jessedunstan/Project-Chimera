using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Staging.FogOfWar;

public class FogOfWarTests
{
    [Fact]
    public void RaycastOcclusion_StopsAtSolidWall_HiddenCavernRemainsUndiscovered()
    {
        // 1. Create a voxel world with an open room (X: 0..4), solid wall at X: 5..6, and cavern at X: 7..10
        var world = new VoxelWorld();
        // Air in open room
        for (int x = 0; x <= 4; x++)
        {
            for (int y = 0; y <= 4; y++)
            {
                for (int z = 0; z <= 4; z++)
                {
                    world.SetVoxel(x, y, z, Voxel.Air);
                }
            }
        }

        // Solid Granite mountain wall at X: 5 and 6
        for (int y = 0; y <= 4; y++)
        {
            for (int z = 0; z <= 4; z++)
            {
                world.SetVoxel(5, y, z, new Voxel(MaterialId.RockGranite));
                world.SetVoxel(6, y, z, new Voxel(MaterialId.RockGranite));
            }
        }

        // Hidden Cavern behind wall at X: 7..10
        for (int x = 7; x <= 10; x++)
        {
            for (int y = 0; y <= 4; y++)
            {
                for (int z = 0; z <= 4; z++)
                {
                    world.SetVoxel(x, y, z, Voxel.Air);
                }
            }
        }

        var fow = new SubterraneanFogOfWarEngine(world, maxRayRadius: 12);
        fow.SetHeroSight(1, 2, 2, radius: 10);
        fow.UpdateLineOfSight();

        // 2. Open room voxels should be ActiveLineOfSight
        Assert.Equal(DiscoveryState.ActiveLineOfSight, fow.GetDiscoveryState(1, 2, 2));
        Assert.Equal(DiscoveryState.ActiveLineOfSight, fow.GetDiscoveryState(3, 2, 2));

        // 3. Front face of wall (X=5) should be illuminated/discovered
        Assert.Equal(DiscoveryState.ActiveLineOfSight, fow.GetDiscoveryState(5, 2, 2));

        // 4. Occluded voxels: back of wall (X=6) and cavern chamber behind wall (X=7..10) MUST remain completely Undiscovered!
        Assert.Equal(DiscoveryState.Undiscovered, fow.GetDiscoveryState(6, 2, 2));
        Assert.Equal(DiscoveryState.Undiscovered, fow.GetDiscoveryState(7, 2, 2));
        Assert.Equal(DiscoveryState.Undiscovered, fow.GetDiscoveryState(8, 2, 2));
        Assert.Equal(DiscoveryState.Undiscovered, fow.GetDiscoveryState(9, 2, 2));
    }

    [Fact]
    public void LineOfSight_TransitionsActiveToExploredFog_WhenPawnMoves()
    {
        var world = new VoxelWorld();
        // Clear air space from 0..30
        for (int x = 0; x <= 30; x++)
        {
            world.SetVoxel(x, 0, 0, Voxel.Air);
        }

        var fow = new SubterraneanFogOfWarEngine(world, maxRayRadius: 12);

        // Position 1: at X=2
        fow.SetHeroSight(2, 0, 0, radius: 5);
        fow.UpdateLineOfSight();

        Assert.Equal(DiscoveryState.ActiveLineOfSight, fow.GetDiscoveryState(2, 0, 0));
        Assert.Equal(DiscoveryState.ActiveLineOfSight, fow.GetDiscoveryState(4, 0, 0));

        // Position 2: Move hero far away to X=25
        fow.SetHeroSight(25, 0, 0, radius: 5);
        fow.UpdateLineOfSight();

        // Old position voxels MUST have transitioned to ExploredFog (history retention)
        Assert.Equal(DiscoveryState.ExploredFog, fow.GetDiscoveryState(2, 0, 0));
        Assert.Equal(DiscoveryState.ExploredFog, fow.GetDiscoveryState(4, 0, 0));

        // New position voxels MUST be ActiveLineOfSight
        Assert.Equal(DiscoveryState.ActiveLineOfSight, fow.GetDiscoveryState(25, 0, 0));
        Assert.Equal(DiscoveryState.ActiveLineOfSight, fow.GetDiscoveryState(27, 0, 0));
    }

    [Fact]
    public void TorchPlacement_ExpandsActiveLOSDynamically()
    {
        var world = new VoxelWorld();
        for (int x = 0; x <= 20; x++)
        {
            world.SetVoxel(x, 0, 0, Voxel.Air);
        }

        var fow = new SubterraneanFogOfWarEngine(world, maxRayRadius: 12);
        // Hero at X=0 with small radius 2
        fow.SetHeroSight(0, 0, 0, radius: 2);
        fow.UpdateLineOfSight();

        // X=15 is outside hero sight
        Assert.Equal(DiscoveryState.Undiscovered, fow.GetDiscoveryState(15, 0, 0));

        // Place torch at X=15
        fow.AddTorch(15, 0, 0, radius: 4);
        fow.UpdateLineOfSight();

        // Now X=15 is illuminated
        Assert.Equal(DiscoveryState.ActiveLineOfSight, fow.GetDiscoveryState(15, 0, 0));
        Assert.Equal(DiscoveryState.ActiveLineOfSight, fow.GetDiscoveryState(17, 0, 0));

        // Remove torch and hero still at X=0
        fow.RemoveTorch(15, 0, 0);
        fow.UpdateLineOfSight();

        // Torch area demotes to ExploredFog
        Assert.Equal(DiscoveryState.ExploredFog, fow.GetDiscoveryState(15, 0, 0));
    }

    [Fact]
    public void MesherSynergy_Skips100PercentUndiscoveredChunks()
    {
        var world = new VoxelWorld();
        var fow = new SubterraneanFogOfWarEngine(world, maxRayRadius: 12);

        ChunkCoord chunkOrigin = new ChunkCoord(0, 0, 0);
        ChunkCoord distantChunk = new ChunkCoord(5, 5, 5);

        // Neither chunk has any discovery mask yet
        Assert.False(fow.ShouldMeshChunk(chunkOrigin));
        Assert.False(fow.ShouldMeshChunk(distantChunk));

        // Illuminate 1 voxel in chunkOrigin
        fow.SetHeroSight(2, 2, 2, radius: 3);
        fow.UpdateLineOfSight();

        // chunkOrigin is now discovered, so mesher should build geometry for it
        Assert.True(fow.ShouldMeshChunk(chunkOrigin));

        // distantChunk remains 100% undiscovered, mesher will skip it and save GPU memory!
        Assert.False(fow.ShouldMeshChunk(distantChunk));
    }

    [Fact]
    public void SteadyStateLOS_ZeroHeapAllocations()
    {
        var world = new VoxelWorld();
        for (int x = -15; x <= 15; x++)
        {
            for (int y = -15; y <= 15; y++)
            {
                for (int z = -15; z <= 15; z++)
                {
                    world.SetVoxel(x, y, z, Voxel.Air);
                }
            }
        }

        var fow = new SubterraneanFogOfWarEngine(world, maxRayRadius: 12);
        fow.SetHeroSight(0, 0, 0, radius: 12);
        fow.AddTorch(5, 0, 5, radius: 8);

        // Warm up runs
        for (int i = 0; i < 5; i++)
        {
            fow.UpdateLineOfSight();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        // Run 50 ticks of steady-state 10Hz LOS updates
        for (int i = 0; i < 50; i++)
        {
            fow.UpdateLineOfSight();
        }

        long deltaAlloc = GC.GetAllocatedBytesForCurrentThread() - startAlloc;

        Assert.True(deltaAlloc == 0, $"Steady-state LOS update must allocate 0 bytes on GC heap, but allocated {deltaAlloc} bytes.");
    }
}
