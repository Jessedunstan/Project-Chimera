using System.Collections.Concurrent;
using System.Threading;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class VoxelSingleWriterStressTests
{
    private const int StressRounds = 200_000; // rounds for each thread: fewer rounds rarely overlap the two threads (10,000 never failed in 5 direct runs)
    private const int SeededSolids = 3;

    private readonly record struct ExactWrite(int X, int Y, int Z, Voxel Expected, Voxel Exact);

    /// <summary>
    /// One chunk. The worker mines and refills its own cell each round, then applies the main-thread requests.
    /// The main thread pours a solid into its own cell and clears it again each round (the Hero pour and harvest).
    /// Every round is net zero, so the chunk's non-air count must end at the seeded count.
    /// With <paramref name="directWrites"/> the main thread writes the world itself (the old defect).
    /// </summary>
    private static (int counted, int chunkCount, int applied) RunTwoThreads(bool directWrites)
    {
        var world = new VoxelWorld();
        var rock = Voxel.CreateSolid(MaterialId.RockGranite);
        var poured = Voxel.CreateSolid(MaterialId.RockObsidian, 320);
        for (int i = 0; i < SeededSolids; i++) world.SetVoxel(10 + i, 10, 10, rock);

        var requests = new ConcurrentQueue<ExactWrite>();
        int senderFinished = 0;
        int applied = 0;
        using var startGate = new Barrier(2); // both threads start their rounds at the same time

        var mainThread = new Thread(() =>
        {
            startGate.SignalAndWait();
            for (int round = 0; round < StressRounds; round++)
            {
                if (directWrites)
                {
                    if (world.SetVoxel(2, 2, 2, poured)) applied++;
                    if (world.SetVoxel(2, 2, 2, Voxel.Air)) applied++;
                }
                else
                {
                    requests.Enqueue(new ExactWrite(2, 2, 2, Voxel.Air, poured));
                    requests.Enqueue(new ExactWrite(2, 2, 2, poured, Voxel.Air));
                }
            }
            Volatile.Write(ref senderFinished, 1);
        });

        var worker = new Thread(() =>
        {
            startGate.SignalAndWait();
            int round = 0;
            while (round < StressRounds || Volatile.Read(ref senderFinished) == 0 || !requests.IsEmpty)
            {
                if (round < StressRounds)
                {
                    world.SetVoxel(3, 2, 2, rock);
                    world.SetVoxel(3, 2, 2, Voxel.Air);
                    round++;
                }
                while (requests.TryDequeue(out var w))
                {
                    if (world.SetVoxelIfUnchanged(w.X, w.Y, w.Z, w.Expected, w.Exact)) applied++;
                }
            }
        });

        mainThread.Start();
        worker.Start();
        mainThread.Join();
        worker.Join();

        Assert.True(world.TryGetChunk(new ChunkCoord(0, 0, 0), out var chunk));
        int counted = 0;
        for (int x = 0; x < VoxelChunk.SizeX; x++)
            for (int y = 0; y < VoxelChunk.SizeY; y++)
                for (int z = 0; z < VoxelChunk.SizeZ; z++)
                    if (!chunk.GetVoxel(x, y, z).IsAir) counted++;
        return (counted, chunk.NonAirCount, applied);
    }

    [Fact]
    public void MainThreadWrites_SentToTheWorker_KeepTheChunkCountExact_Over200000Rounds()
    {
        var (counted, chunkCount, applied) = RunTwoThreads(directWrites: false);

        Assert.Equal(SeededSolids, counted);
        Assert.Equal(SeededSolids, chunkCount); // the chunk's own count agrees with its cells
        Assert.Equal(2 * StressRounds, applied); // every pour and every clear was written
    }

    [Fact]
    public void SetVoxelIfUnchanged_KeepsANewerChange()
    {
        var world = new VoxelWorld();
        var rock = Voxel.CreateSolid(MaterialId.RockGranite);
        world.SetVoxel(1, 1, 1, rock);
        var wornRock = Voxel.CreateSolid(MaterialId.RockGranite, 300);

        world.SetVoxel(1, 1, 1, Voxel.Air); // the worker mined the block after the main thread read it

        Assert.False(world.SetVoxelIfUnchanged(1, 1, 1, rock, wornRock));
        Assert.True(world.GetVoxel(1, 1, 1).IsAir);
    }
}
