using System;
using System.Threading;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

/// <summary>
/// Review finding F2: a main-thread reader can hold a chunk reference (GetVoxel reads after the lock) while the worker
/// removes the chunk. The chunk must not be refilled for another coordinate until the reader epoch has passed.
/// </summary>
public class VoxelChunkRetireTests
{
    private static readonly ChunkCoord A = new(5, 0, 5);
    private static readonly ChunkCoord B = new(9, 0, 9);

    private static void FillSolid(VoxelWorld world, ChunkCoord coord, MaterialId material)
    {
        var chunk = world.GetOrCreateChunk(coord);
        for (int x = 0; x < VoxelChunk.SizeX; x++)
            for (int y = 0; y < VoxelChunk.SizeY; y++)
                for (int z = 0; z < VoxelChunk.SizeZ; z++)
                    chunk.SetVoxel(x, y, z, Voxel.CreateSolid(material));
    }

    [Fact]
    public void AReaderHoldingAChunk_NeverSeesAnotherCoordinatesVoxels_BeforeTheEpochAdvances()
    {
        var world = new VoxelWorld();
        FillSolid(world, A, MaterialId.RockGranite);
        Assert.True(world.TryGetChunk(A, out var held));

        bool sawOther = false;
        bool sawAir = false;
        using var unloaded = new ManualResetEventSlim();
        using var refilled = new ManualResetEventSlim();
        var reader = new Thread(() =>
        {
            unloaded.Wait();
            refilled.Wait();
            for (int i = 0; i < 10_000; i++)
            {
                Voxel v = held.GetVoxel(i & 15, (i >> 4) & 15, (i >> 8) & 15);
                if (v.Material == MaterialId.RockBasalt) sawOther = true;
                if (v.IsAir) sawAir = true;
            }
        });
        reader.Start();

        world.UnloadChunk(A);       // the worker unloads A while the reader holds it
        unloaded.Set();
        FillSolid(world, B, MaterialId.RockBasalt); // then it rents a buffer and fills B
        refilled.Set();
        reader.Join();

        Assert.False(sawOther, "The reader saw B's voxels through its reference to A.");
        Assert.False(sawAir, "The reader saw A cleared under its reference.");
        Assert.Equal(A, held.Coord);
        Assert.True(world.TryGetChunk(B, out var b));
        Assert.NotSame(held, b);
    }

    [Fact]
    public void ARemovedChunk_IsReused_OnlyAfterTwoEpochAdvances()
    {
        var world = new VoxelWorld();
        var a = world.GetOrCreateChunk(A);
        world.UnloadChunk(A);
        Assert.Equal(1, world.RetiredChunkCount);
        Assert.Equal(0, world.PooledChunkCount);

        world.AdvanceReaderEpoch();
        Assert.Equal(0, world.PooledChunkCount); // one advance: a reader of the old frame may still hold it

        world.AdvanceReaderEpoch();
        Assert.Equal(0, world.RetiredChunkCount);
        Assert.Equal(1, world.PooledChunkCount);
        Assert.Same(a, world.GetOrCreateChunk(B));
        Assert.Equal(B, a.Coord);
    }

    [Fact]
    public void AReplacedChunk_FromAGeneratedInsert_IsRetiredToo()
    {
        var world = new VoxelWorld();
        var strat = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(1234UL);
        var early = world.GetOrCreateChunk(new ChunkCoord(3, 2, 3)); // a structure write created it before generation
        var generated = world.RentDetachedChunk(new ChunkCoord(3, 2, 3));
        world.InsertGeneratedChunk(generated, strat);

        Assert.Equal(1, world.RetiredChunkCount);
        Assert.Equal(new ChunkCoord(3, 2, 3), early.Coord); // not reset while a reader may hold it
    }

    [Fact]
    public void AFullRetireRing_GivesTheOverflowToTheGarbageCollector_AndCountsIt()
    {
        var world = new VoxelWorld();
        for (int i = 0; i <= VoxelWorld.RetiredChunkCapacity; i++)
        {
            world.GetOrCreateChunk(new ChunkCoord(i, 0, 0));
            world.UnloadChunk(new ChunkCoord(i, 0, 0));
        }

        Assert.Equal(VoxelWorld.RetiredChunkCapacity, world.RetiredChunkCount);
        Assert.Equal(1, world.DroppedRetiredChunkCount);
    }

    [Fact]
    public void WithoutAnEpochCaller_NothingIsRecycled_AndChunksStillWork()
    {
        var world = new VoxelWorld();
        for (int i = 0; i < 20; i++)
        {
            FillSolid(world, new ChunkCoord(i, 0, 0), MaterialId.RockGranite);
            world.UnloadChunk(new ChunkCoord(i, 0, 0));
        }
        FillSolid(world, B, MaterialId.RockBasalt);

        Assert.Equal(0, world.PooledChunkCount);
        Assert.Equal(20, world.RetiredChunkCount);
        Assert.Equal(MaterialId.RockBasalt, world.GetVoxel(B.X * 16, 0, B.Z * 16).Material);
    }

    [Fact]
    public void SteadyState_UnloadRetireRecycle_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        void Round(int i)
        {
            var coord = new ChunkCoord(i & 7, 0, 0);
            world.GetOrCreateChunk(coord).SetVoxel(1, 1, 1, Voxel.CreateSolid(MaterialId.RockGranite));
            world.UnloadChunk(coord);
            world.AdvanceReaderEpoch();
        }
        for (int i = 0; i < 200; i++) Round(i);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2_000; i++) Round(i);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
        Assert.Equal(0L, world.DroppedRetiredChunkCount + world.DroppedPooledChunkCount);
    }
}
