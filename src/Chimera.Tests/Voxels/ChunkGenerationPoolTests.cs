using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.MacroGeometry;
using Xunit;

namespace Chimera.Tests.Voxels;

/// <summary>
/// Chunk generation on more than one thread must give a bit-identical world: the same voxels as the single-thread path
/// for the same requests, for any thread count and any completion order. Dropped requests must give their buffers back.
/// </summary>
public sealed class ChunkGenerationPoolTests
{
    private const string SeedText = "3249654f4f44954";
    private static readonly ulong Seed = WorldConfig.HashSeed(SeedText);
    private static readonly GeologicalStratigraphyGenerator Strat = new(Seed);
    private static readonly DfCavernStratigraphyGenerator CavernGen = new(worldSeed: Seed);
    private static readonly MacroGeometryVolumeGenerator MacroGen = new(Seed);

    // 200 chunks: 5x5 columns at the spawn shelter (455, 57, -343) and at the teleport leg 1 target (392, 130, -2972),
    // at the structure slice (Y = 0), the surface band and the redwood crowns. The order is the submission order.
    private static List<ChunkCoord> TestChunks()
    {
        var list = new List<ChunkCoord>();
        foreach (var (cx, cz) in new[] { (28, -22), (24, -186) })
            foreach (int cy in new[] { 0, 4, 5, 8 })
                for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 2; dz++)
                        list.Add(new ChunkCoord(cx + dx, cy, cz + dz));
        return list;
    }

    private static void Populate(VoxelChunk chunk) =>
        VoxelWorld.PopulateChunkTerrain(chunk, Strat, CavernGen, MacroGen, null, -256, -256);

    private static ulong Hash(VoxelWorld world, List<ChunkCoord> chunks)
    {
        ulong hash = 14695981039346656037UL;
        void Mix(ulong value)
        {
            hash ^= value;
            hash *= 1099511628211UL;
        }

        var columns = new HashSet<(int, int)>();
        foreach (var c in chunks) columns.Add((c.X, c.Z));
        var ordered = new List<(int X, int Z)>(columns);
        ordered.Sort();
        foreach (var (x, z) in ordered)
        {
            for (int y = -1; y <= 10; y++) // the structures write up to about 110 m above the surface
            {
                if (!world.TryGetChunk(new ChunkCoord(x, y, z), out var chunk))
                {
                    Mix(0xDEAD);
                    continue;
                }
                for (int ly = 0; ly < VoxelChunk.SizeY; ly++)
                    for (int lz = 0; lz < VoxelChunk.SizeZ; lz++)
                        for (int lx = 0; lx < VoxelChunk.SizeX; lx++)
                        {
                            Voxel v = chunk.GetVoxel(lx, ly, lz);
                            foreach (byte b in MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref v, 1))) Mix(b);
                        }
            }
        }
        Mix((ulong)world.ChunkCount);
        return hash;
    }

    private static VoxelWorld GenerateSingleThread(List<ChunkCoord> chunks)
    {
        var world = new VoxelWorld();
        foreach (var c in chunks) world.GenerateSingleChunk(Strat, CavernGen, c, MacroGen, null, -256, -256);
        return world;
    }

    private static VoxelWorld GenerateWithPool(List<ChunkCoord> chunks, int threads, int capacity)
    {
        var world = new VoxelWorld();
        using var pool = new ChunkGenerationPool(world, threads, capacity, Populate);
        int next = 0, inserted = 0;
        var timeout = Stopwatch.StartNew();
        while (inserted < chunks.Count)
        {
            while (next < chunks.Count && pool.TrySubmit(chunks[next])) next++;
            if (pool.TryTakeNext(out var chunk))
            {
                Assert.Equal(chunks[inserted], chunk.Coord); // taken in the submission order
                world.InsertGeneratedChunk(chunk, Strat);
                inserted++;
            }
            else
            {
                Thread.Yield();
            }
            Assert.True(timeout.Elapsed < TimeSpan.FromMinutes(5), "The pool did not finish the requests.");
        }
        return world;
    }

    [Fact]
    public void PoolOfOneThread_GivesTheSameWorld_AsTheSingleThreadPath()
    {
        var chunks = TestChunks();
        ulong expected = Hash(GenerateSingleThread(chunks), chunks);

        Assert.Equal(expected, Hash(GenerateWithPool(chunks, threads: 1, capacity: 16), chunks));
    }

    [Fact]
    public void EightThreads_TwentyRuns_GiveTheSameWorld_AsTheSingleThreadPath()
    {
        var chunks = TestChunks();
        ulong expected = Hash(GenerateSingleThread(chunks), chunks);

        for (int run = 0; run < 20; run++)
        {
            ulong actual = Hash(GenerateWithPool(chunks, threads: 8, capacity: 32 + run), chunks);
            Assert.True(expected == actual, $"run {run}: hash {actual:X16}, single thread {expected:X16}");
        }
    }

    [Fact]
    public void ATeleportDropsTheOldRequests_AndEveryBufferGoesBackToThePool()
    {
        var world = new VoxelWorld();
        // Fill the recycling pool with 40 buffers (Y = 2: no structures).
        for (int i = 0; i < 40; i++) world.GenerateSingleChunk(Strat, CavernGen, new ChunkCoord(1000 + i, 2, 0));
        for (int i = 0; i < 40; i++) world.UnloadChunk(new ChunkCoord(1000 + i, 2, 0));
        world.AdvanceReaderEpoch(); // unloaded chunks are reusable after two reader epochs (retire ring)
        world.AdvanceReaderEpoch();
        Assert.Equal(40, world.RecycledChunkCount);

        var streamer = new VoxelChunkStreamer(new WorldConfig(Seed, SeedText, renderDistanceChunks: 3));
        streamer.UpdateCenter(28, 4, -22, minChunkY: 3, maxChunkY: 5);
        using var pool = new ChunkGenerationPool(world, workerCount: 4, capacity: 40, Populate);
        while (pool.InFlightCount < pool.Capacity && streamer.TryGetNextChunkToLoad(out var coord)) Assert.True(pool.TrySubmit(coord));
        Assert.Equal(40, pool.InFlightCount);

        // The teleport: the center moves far away, so no request is wanted now.
        streamer.UpdateCenter(500, 4, 500, minChunkY: 3, maxChunkY: 5);
        Assert.Equal(40, pool.DropUnwanted(streamer));

        var timeout = Stopwatch.StartNew();
        while (pool.InFlightCount > 0)
        {
            Assert.False(pool.TryTakeNext(out _)); // a dropped request is never given to the owner
            Assert.True(timeout.Elapsed < TimeSpan.FromMinutes(2), "The dropped requests did not finish.");
            Thread.Yield();
        }

        Assert.Equal(40, world.RecycledChunkCount);
        Assert.Equal(0, world.ChunkCount);
    }

    [Fact]
    public void DisposeWithRequestsInFlight_GivesEveryBufferBack()
    {
        var world = new VoxelWorld();
        var pool = new ChunkGenerationPool(world, workerCount: 2, capacity: 8, Populate);
        for (int i = 0; i < 8; i++) Assert.True(pool.TrySubmit(new ChunkCoord(28 + i, 4, -22)));
        Assert.False(pool.TrySubmit(new ChunkCoord(0, 0, 0))); // the ring is full

        pool.Dispose();

        Assert.Equal(0, world.ChunkCount);
        Assert.True(world.RecycledChunkCount <= 8); // requests that never started did not take a buffer
    }

    [Fact]
    public void SteadyState_SubmitAndTake_DoNotAllocateOnTheOwnerThread()
    {
        var world = new VoxelWorld();
        var chunks = new List<ChunkCoord>();
        for (int i = 0; i < 16; i++) chunks.Add(new ChunkCoord(40 + i, 9, 40)); // sky chunks: fast to generate
        using var pool = new ChunkGenerationPool(world, workerCount: 2, capacity: 16, Populate);

        void Cycle()
        {
            foreach (var c in chunks) pool.TrySubmit(c);
            int taken = 0;
            while (taken < chunks.Count)
            {
                if (pool.TryTakeNext(out var chunk))
                {
                    world.ReturnDetachedChunk(chunk);
                    taken++;
                }
            }
        }

        Cycle(); // warm up: the first buffers are new
        // Warm up the recycling stack to its largest size too: hold all 16 buffers, then give them back together.
        // Without this, the stack array can grow in the measured cycle (88 bytes), when more buffers wait in it
        // than in the first cycle. That depends on the thread timing.
        var held = new VoxelChunk[chunks.Count];
        foreach (var c in chunks) pool.TrySubmit(c);
        for (int taken = 0; taken < held.Length;) if (pool.TryTakeNext(out var chunk)) held[taken++] = chunk;
        foreach (var chunk in held) world.ReturnDetachedChunk(chunk);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Cycle();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void ACancelledRequest_IsNeverGivenToTheOwner_EvenWhenItFinishesDuringTheTake()
    {
        // The race: DropUnwanted cancels the head; a pool thread finishes it between the release check and the take.
        // A streamer with no center awaits nothing, so DropUnwanted cancels every request.
        const int targetIterations = 200;
        TimeSpan safetyTimeout = TimeSpan.FromSeconds(10);
        var world = new VoxelWorld();
        var noCenter = new VoxelChunkStreamer(new WorldConfig(Seed, SeedText, renderDistanceChunks: 1));
        using var pool = new ChunkGenerationPool(world, workerCount: 1, capacity: 1, _ => { });
        var timeout = Stopwatch.StartNew();
        int iterations = 0;
        while (iterations < targetIterations && timeout.Elapsed < safetyTimeout)
        {
            Assert.True(pool.TrySubmit(new ChunkCoord(iterations % 7, 9, 0)));
            Assert.Equal(1, pool.DropUnwanted(noCenter));
            int spins = 0;
            while (pool.InFlightCount > 0 && timeout.Elapsed < safetyTimeout)
            {
                bool taken = pool.TryTakeNext(out var chunk);
                Assert.False(taken, $"iteration {iterations}: the owner got a cancelled request (chunk null: {chunk == null})");
                if (pool.InFlightCount > 0 && (++spins & 0x3F) == 0) Thread.Yield();
            }
            if (pool.InFlightCount > 0)
            {
                SpinWait.SpinUntil(() => pool.InFlightCount == 0, 1000);
            }
            Assert.Equal(0, pool.InFlightCount);
            iterations++;
        }
        Assert.True(iterations >= 30, $"only {iterations} iterations in {timeout.Elapsed.TotalSeconds:F2}s");
    }

    [Fact]
    public void AGenerationError_ReachesTheOwner_AndThePoolContinues()
    {
        var world = new VoxelWorld();
        var failing = new ChunkCoord(5, 9, 0);
        VoxelChunk? failedBuffer = null;
        using var pool = new ChunkGenerationPool(world, workerCount: 2, capacity: 4, chunk =>
        {
            if (chunk.Coord.Equals(failing))
            {
                Volatile.Write(ref failedBuffer, chunk);
                throw new InvalidDataException("test failure");
            }
        });
        Assert.True(pool.TrySubmit(failing));
        Assert.True(pool.TrySubmit(new ChunkCoord(6, 9, 0)));

        var timeout = Stopwatch.StartNew();
        InvalidOperationException? error = null;
        while (error == null && timeout.Elapsed < TimeSpan.FromSeconds(5))
        {
            try { pool.TryTakeNext(out _); }
            catch (InvalidOperationException ex) { error = ex; }
        }
        Assert.NotNull(error);
        Assert.IsType<InvalidDataException>(error!.InnerException);

        VoxelChunk? next = null;
        while (next == null && timeout.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (pool.TryTakeNext(out var chunk)) next = chunk;
        }
        Assert.NotNull(next);
        Assert.Equal(new ChunkCoord(6, 9, 0), next!.Coord);
        Assert.Equal(0, pool.InFlightCount);
        // The failed buffer went back to the recycling pool. The other pool thread can have rented it again for
        // the second request (then the count is 0), so the count alone depends on the thread order.
        VoxelChunk failed = Volatile.Read(ref failedBuffer)!;
        if (ReferenceEquals(next, failed))
        {
            Assert.Equal(0, world.RecycledChunkCount);
        }
        else
        {
            Assert.Equal(1, world.RecycledChunkCount);
            Assert.Same(failed, world.RentDetachedChunk(new ChunkCoord(7, 9, 0)));
        }
    }
}
