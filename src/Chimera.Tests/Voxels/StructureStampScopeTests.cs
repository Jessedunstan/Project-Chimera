using System;
using System.Threading;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

/// <summary>
/// <see cref="VoxelWorld.BeginStructureStamp"/> marks the chunks that a stamp creates before their terrain
/// (<see cref="VoxelChunk.IsAwaitingTerrain"/>). The scope belongs to one thread: stamps on other threads at the same
/// time, and writes outside a scope, must not change the mark.
/// </summary>
public sealed class StructureStampScopeTests
{
    private const int StampThreads = 4;
    private static readonly Voxel Wood = Voxel.CreateSolid(MaterialId.WoodRedwood);

    /// <summary>Each thread writes the center voxel of its own chunks: chunk X = thread slot, chunk Y = step, chunk Z = 0.</summary>
    private static void Write(VoxelWorld world, int slot, int step) =>
        world.SetVoxel((slot * VoxelChunk.SizeX) + 8, (step * VoxelChunk.SizeY) + 8, 8, Wood);

    [Fact]
    public void Scope_MarksTheChunksOfEveryStampingThread_AndNoOtherChunk()
    {
        var world = new VoxelWorld();
        int outsider = StampThreads; // the slot of the thread that never opens a scope
        using var barrier = new Barrier(StampThreads + 1);
        var marked = new bool[StampThreads + 1, 4];
        var threads = new Thread[StampThreads + 1];
        Exception? failure = null;

        for (int t = 0; t <= StampThreads; t++)
        {
            int slot = t;
            threads[t] = new Thread(() =>
            {
                try
                {
                    bool stamps = slot != outsider;
                    // 1. Every stamping thread opens its scope before any thread writes (the scopes overlap).
                    VoxelWorld.StructureStampScope scope = stamps ? world.BeginStructureStamp() : default;
                    barrier.SignalAndWait();
                    // 2. All threads create a chunk at the same time.
                    Write(world, slot, 0);
                    barrier.SignalAndWait();
                    // 3. Thread 0 closes its scope first; the other scopes stay open.
                    if (slot == 0) scope.Dispose();
                    barrier.SignalAndWait();
                    // 4. All threads create a second chunk.
                    Write(world, slot, 1);
                    barrier.SignalAndWait();
                    // 5. The other scopes close; then no write of any thread may mark a chunk.
                    if (slot != 0) scope.Dispose();
                    barrier.SignalAndWait();
                    Write(world, slot, 2);
                }
                catch (Exception e)
                {
                    failure = e;
                    barrier.Dispose();
                }
            });
            threads[t].Start();
        }

        foreach (Thread thread in threads) thread.Join();
        Assert.Null(failure);

        for (int slot = 0; slot <= StampThreads; slot++)
        {
            for (int step = 0; step <= 2; step++)
            {
                Assert.True(world.TryGetChunk(new ChunkCoord(slot, step, 0), out VoxelChunk? chunk));
                bool inScope = slot != outsider && (step == 0 || (step == 1 && slot != 0));
                Assert.True(inScope == chunk.IsAwaitingTerrain, $"slot {slot} step {step}: expected IsAwaitingTerrain {inScope}");
            }
        }
    }

    [Fact]
    public void Scope_MarksOnlyItsOwnWorld()
    {
        var stamped = new VoxelWorld();
        var other = new VoxelWorld();
        using (stamped.BeginStructureStamp())
        {
            Write(stamped, 0, 0);
            Write(other, 0, 0);
        }

        Assert.True(stamped.TryGetChunk(new ChunkCoord(0, 0, 0), out VoxelChunk? inScope));
        Assert.True(inScope.IsAwaitingTerrain);
        Assert.True(other.TryGetChunk(new ChunkCoord(0, 0, 0), out VoxelChunk? otherWorld));
        Assert.False(otherWorld.IsAwaitingTerrain);
    }

    [Fact]
    public void Scope_AllocatesZeroBytes()
    {
        var world = new VoxelWorld();
        Write(world, 0, 0); // the chunk exists: the stamp writes below change a voxel of it
        StampLoop(world, 2); // warm up the thread-static field

        long before = GC.GetAllocatedBytesForCurrentThread();
        StampLoop(world, 1000);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }

    private static void StampLoop(VoxelWorld world, int count)
    {
        for (int i = 0; i < count; i++)
        {
            using (world.BeginStructureStamp())
            {
                world.SetVoxel(8, 8, 8, (i & 1) == 0 ? Voxel.Air : Wood);
            }
        }
    }
}
