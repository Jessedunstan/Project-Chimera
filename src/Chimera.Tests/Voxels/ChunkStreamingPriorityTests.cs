using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

/// <summary>
/// Chunk streaming after a teleport: the load order after the center moves, the surface band order, and the
/// streaming remesh that meshes each new chunk one time and does not mesh chunks that unload.
/// </summary>
public sealed class ChunkStreamingPriorityTests
{
    private const int RenderDistance = 4;
    private const int HighAboveSurfaceChunkY = 9; // the player stands far above the surface (a teleport onto a tree)

    // A sloped test terrain: the surface chunk rises by one for each 3 chunks in X.
    private static int SlopedSurfaceChunkY(int chunkX, int chunkZ) => 2 + Math.Clamp(chunkX / 3, -2, 2);

    private static int Horizontal(ChunkCoord c, int centerX, int centerZ) =>
        ((c.X - centerX) * (c.X - centerX)) + ((c.Z - centerZ) * (c.Z - centerZ));

    [Fact]
    public void AfterTheCenterMoves_TheNextLoadsAreTheNearestChunksToTheNewCenter()
    {
        var streamer = new VoxelChunkStreamer(new WorldConfig(1337UL, "Test", renderDistanceChunks: RenderDistance));
        streamer.UpdateCenter(0, 0, minChunkY: 0, maxChunkY: 1);
        while (streamer.TryGetNextChunkToLoad(out var coord)) streamer.MarkChunkLoaded(coord);

        const int newX = 40;
        const int newZ = -25;
        streamer.UpdateCenter(newX, newZ, minChunkY: 0, maxChunkY: 1);

        // The old area is outside the unload distance: all of it unloads.
        Assert.True(streamer.PendingUnloadCount > 0);

        const int checkedLoads = 30;
        int lastPriority = -1;
        for (int i = 0; i < checkedLoads; i++)
        {
            Assert.True(streamer.TryGetNextChunkToLoad(out var next));
            int dy = next.Y - 3; // the 2D UpdateCenter puts the eye level at chunk Y 3
            int priority = Horizontal(next, newX, newZ) + (dy * dy * 3);
            Assert.True(priority >= lastPriority, $"load {i} at {next} has priority {priority} after {lastPriority}");
            Assert.True(Horizontal(next, newX, newZ) <= RenderDistance * RenderDistance);
            lastPriority = priority;
            if (i == 0) Assert.Equal((newX, newZ), (next.X, next.Z));
        }
    }

    [Fact]
    public void WithASurfaceSampler_TheSurfaceBandLoadsFirst_NearestColumnsFirst()
    {
        var streamer = new VoxelChunkStreamer(new WorldConfig(1337UL, "Test", renderDistanceChunks: RenderDistance));
        const int margin = 1;
        streamer.SetSurfaceChunkSampler(SlopedSurfaceChunkY, margin, offBandVerticalWeight: RenderDistance * RenderDistance * 2);
        streamer.UpdateCenter(0, HighAboveSurfaceChunkY, 0, minChunkY: -6, maxChunkY: 14);

        int lastHorizontal = -1;
        bool leftTheBand = false;
        int bandChunks = 0;
        while (streamer.TryGetNextChunkToLoad(out var next))
        {
            streamer.MarkChunkLoaded(next);
            int bandMin = int.MaxValue;
            int bandMax = int.MinValue;
            for (int nx = next.X - 1; nx <= next.X + 1; nx++)
            {
                for (int nz = next.Z - 1; nz <= next.Z + 1; nz++)
                {
                    bandMin = Math.Min(bandMin, SlopedSurfaceChunkY(nx, nz));
                    bandMax = Math.Max(bandMax, SlopedSurfaceChunkY(nx, nz));
                }
            }

            bool inBand = next.Y >= bandMin - margin && next.Y <= bandMax + margin;
            if (!inBand)
            {
                leftTheBand = true;
                continue;
            }

            // No band chunk loads after an off-band chunk, and the band loads ring by ring.
            Assert.False(leftTheBand, $"band chunk {next} loads after an off-band chunk");
            int horizontal = Horizontal(next, 0, 0);
            Assert.True(horizontal >= lastHorizontal, $"band chunk {next} at {horizontal} loads after {lastHorizontal}");
            lastHorizontal = horizontal;
            bandChunks++;
        }

        Assert.True(bandChunks > 0);
        Assert.True(leftTheBand);
    }

    [Fact]
    public void UnderTheSurface_TheChunksAroundThePlayerLoadFirst()
    {
        var streamer = new VoxelChunkStreamer(new WorldConfig(1337UL, "Test", renderDistanceChunks: RenderDistance));
        streamer.SetSurfaceChunkSampler(SlopedSurfaceChunkY, bandMarginChunks: 1, offBandVerticalWeight: 64);
        const int cavernChunkY = -4;
        streamer.UpdateCenter(0, cavernChunkY, 0, minChunkY: -6, maxChunkY: 0);

        Assert.True(streamer.TryGetNextChunkToLoad(out var first));
        Assert.Equal(new ChunkCoord(0, cavernChunkY, 0), first);
    }

    [Fact]
    public void SurfaceOrder_UpdateCenter_ZeroGCAllocationsInSteadyState()
    {
        var streamer = new VoxelChunkStreamer(new WorldConfig(1337UL, "Test", renderDistanceChunks: RenderDistance));
        streamer.SetSurfaceChunkSampler(SlopedSurfaceChunkY, bandMarginChunks: 1, offBandVerticalWeight: 64);
        streamer.UpdateCenter(0, HighAboveSurfaceChunkY, 0, -6, 14);
        while (streamer.TryGetNextChunkToLoad(out var coord)) streamer.MarkChunkLoaded(coord);
        streamer.UpdateCenter(1, HighAboveSurfaceChunkY, 0, -6, 14);

        long before = GC.GetAllocatedBytesForCurrentThread();
        streamer.UpdateCenter(2, HighAboveSurfaceChunkY, 0, -6, 14);
        streamer.UpdateCenter(2, HighAboveSurfaceChunkY + 1, 0, -6, 14);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void StreamingRemesh_MeshesEachLoadedChunkOneTime_ThePlainRemeshMeshesSomeChunksMoreOften()
    {
        Dictionary<ChunkCoord, int> streamingCounts = StreamAndCountMeshes(useStreamingRemesh: true, out int streamingLoaded);
        Dictionary<ChunkCoord, int> plainCounts = StreamAndCountMeshes(useStreamingRemesh: false, out _);

        Assert.Equal(streamingLoaded, streamingCounts.Count);
        foreach (var pair in streamingCounts)
        {
            Assert.True(pair.Value == 1, $"chunk {pair.Key} meshed {pair.Value} times");
        }

        int plainMeshes = 0;
        foreach (int n in plainCounts.Values) plainMeshes += n;
        Assert.True(plainMeshes > streamingLoaded, $"plain remesh: {plainMeshes} meshes for {streamingLoaded} chunks");
    }

    [Fact]
    public void StreamingRemesh_DoesNotMeshChunksThatTheStreamerRetires()
    {
        ulong seed = WorldConfig.HashSeed("3249654f4f44954");
        var strat = new GeologicalStratigraphyGenerator(seed);
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: seed);
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();
        var streamer = new VoxelChunkStreamer(new WorldConfig(seed, "3249654f4f44954", renderDistanceChunks: 3));
        var meshes = new List<ChunkMeshData>();

        streamer.UpdateCenter(0, 3, 0, minChunkY: 3, maxChunkY: 3);
        while (streamer.TryGetNextChunkToLoad(out var coord))
        {
            world.GenerateSingleChunk(strat, cavernGen, coord);
            streamer.MarkChunkLoaded(coord);
        }
        world.RemeshDirty(mesher, meshes, null, streamer);

        // A teleport: the whole area retires. Each unload dirties its resident neighbors.
        streamer.UpdateCenter(500, 3, 500, minChunkY: 3, maxChunkY: 3);
        for (int i = 0; i < 6 && streamer.TryGetNextChunkToUnload(out var unload); i++)
        {
            world.UnloadChunk(unload);
            streamer.MarkChunkUnloaded(unload);
        }
        Assert.True(world.CountDirty() > 0);

        meshes.Clear();
        int meshed = world.RemeshDirty(mesher, meshes, null, streamer);

        Assert.Equal(0, meshed);
        Assert.Equal(world.CountDirty(), world.DeferredDirtyCount); // retiring chunks keep their mark until they unload

        while (streamer.TryGetNextChunkToUnload(out var unload))
        {
            world.UnloadChunk(unload);
            streamer.MarkChunkUnloaded(unload);
        }
        Assert.Equal(0, world.CountDirty());
    }

    [Fact]
    public void ReturnTeleport_AChunkEditedWhileRetiring_IsMeshedWhenTheCenterComesBack()
    {
        ulong seed = WorldConfig.HashSeed("3249654f4f44954");
        var strat = new GeologicalStratigraphyGenerator(seed);
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: seed);
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();
        var streamer = new VoxelChunkStreamer(new WorldConfig(seed, "3249654f4f44954", renderDistanceChunks: 3));
        var meshes = new List<ChunkMeshData>();
        var home = new ChunkCoord(0, 3, 0);

        // Teleport A: the area loads and gets its meshes.
        streamer.UpdateCenter(home.X, home.Y, home.Z, minChunkY: 3, maxChunkY: 3);
        while (streamer.TryGetNextChunkToLoad(out var coord))
        {
            world.GenerateSingleChunk(strat, cavernGen, coord);
            streamer.MarkChunkLoaded(coord);
        }
        world.RemeshDirty(mesher, meshes, null, streamer);
        Assert.Contains(meshes, m => m.Coord.Equals(home));

        // Teleport B: the home chunk retires but the unload budget does not reach it. An edit changes it.
        streamer.UpdateCenter(500, 3, 500, minChunkY: 3, maxChunkY: 3);
        int x = home.X * VoxelChunk.SizeX, y = home.Y * VoxelChunk.SizeY, z = home.Z * VoxelChunk.SizeZ;
        bool wasSolid = world.GetVoxel(x + 8, y + 8, z + 8).IsSolid;
        world.SetVoxel(x + 8, y + 8, z + 8, wasSolid ? Voxel.Air : Voxel.CreateSolid(MaterialId.RockGranite));
        meshes.Clear();
        world.RemeshDirty(mesher, meshes, null, streamer);
        Assert.DoesNotContain(meshes, m => m.Coord.Equals(home));

        // Teleport A again: the home chunk is in range again and must get a new mesh with the edit.
        streamer.UpdateCenter(home.X, home.Y, home.Z, minChunkY: 3, maxChunkY: 3);
        meshes.Clear();
        world.RemeshDirty(mesher, meshes, null, streamer);
        Assert.Contains(meshes, m => m.Coord.Equals(home));
    }

    [Fact]
    public void TeleportPrewarm_ChunksLoadedBeforeTheCenterMoves_AreMeshedAfterTheCenterMoves()
    {
        ulong seed = WorldConfig.HashSeed("3249654f4f44954");
        var strat = new GeologicalStratigraphyGenerator(seed);
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: seed);
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();
        var streamer = new VoxelChunkStreamer(new WorldConfig(seed, "3249654f4f44954", renderDistanceChunks: 3));
        var meshes = new List<ChunkMeshData>();
        streamer.UpdateCenter(0, 3, 0, minChunkY: 2, maxChunkY: 4);

        // The prewarm loads the 3x3x3 collision chunks at the destination while the streamer center is still the old place.
        var destination = new ChunkCoord(500, 3, 500);
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var coord = destination.Step(dx, dy, dz);
                    world.GenerateSingleChunk(strat, cavernGen, coord);
                    streamer.MarkChunkLoaded(coord);
                }
        world.RemeshDirty(mesher, meshes, null, streamer);
        Assert.DoesNotContain(meshes, m => m.Coord.Equals(destination));

        // The center moves to the destination: the destination chunk (all neighbors loaded) must now get its mesh.
        streamer.UpdateCenter(destination.X, destination.Y, destination.Z, minChunkY: 2, maxChunkY: 4);
        meshes.Clear();
        world.RemeshDirty(mesher, meshes, null, streamer);
        Assert.Contains(meshes, m => m.Coord.Equals(destination));
    }

    [Fact]
    public void StreamingSettings_DefaultsComeFromTheSliders()
    {
        var bank = new ContinuousParameterBank();
        var settings = ChunkStreamingSettings.FromBank(bank);

        Assert.Equal((int)bank.GetSliderValue(SliderId.StreamingChunkLoadsPerTick), settings.ChunkLoadsPerTick);
        Assert.Equal((int)bank.GetSliderValue(SliderId.StreamingChunkUnloadsPerTick), settings.ChunkUnloadsPerTick);
        Assert.Equal((int)bank.GetSliderValue(SliderId.StreamingSurfaceBandMargin), settings.SurfaceBandMarginChunks);
        Assert.Equal((int)bank.GetSliderValue(SliderId.StreamingOffBandVerticalWeight), settings.OffBandVerticalWeight);
        Assert.True(settings.ChunkLoadsPerTick > 0 && settings.ChunkUnloadsPerTick > 0);
        Assert.Equal(ChunkStreamingSettings.ResolveGenerationThreads((int)bank.GetSliderValue(SliderId.StreamingGenerationThreads), Environment.ProcessorCount), settings.GenerationThreads);
        // The default is the single-thread path: the pool can read a reused chunk (F2) and load order changes structure overlaps (F4).
        Assert.Equal(1f, bank.GetSliderValue(SliderId.StreamingGenerationThreads));
        Assert.Equal(1, settings.GenerationThreads);
    }

    [Fact]
    public void GenerationThreads_ZeroMeansHalfTheProcessors_FromOneToTheCap_AndAnyOtherValueIsUsed()
    {
        Assert.Equal(1, ChunkStreamingSettings.ResolveGenerationThreads(0, 1));
        Assert.Equal(1, ChunkStreamingSettings.ResolveGenerationThreads(0, 2));
        Assert.Equal(3, ChunkStreamingSettings.ResolveGenerationThreads(0, 6));
        Assert.Equal(ChunkStreamingSettings.MaxAutoGenerationThreads, ChunkStreamingSettings.ResolveGenerationThreads(0, 64));
        Assert.Equal(1, ChunkStreamingSettings.ResolveGenerationThreads(1, 64)); // 1 is the single-thread path
        Assert.Equal(6, ChunkStreamingSettings.ResolveGenerationThreads(6, 2));
    }

    /// <summary>Streams a small TEST SEED area (4 chunks for each tick) and counts the meshes of each chunk.</summary>
    private static Dictionary<ChunkCoord, int> StreamAndCountMeshes(bool useStreamingRemesh, out int loaded)
    {
        ulong seed = WorldConfig.HashSeed("3249654f4f44954");
        var strat = new GeologicalStratigraphyGenerator(seed);
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: seed);
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();
        var streamer = new VoxelChunkStreamer(new WorldConfig(seed, "3249654f4f44954", renderDistanceChunks: 3));
        var counts = new Dictionary<ChunkCoord, int>();
        var meshes = new List<ChunkMeshData>();
        const int loadsPerTick = 4;

        streamer.UpdateCenter(0, 3, 0, minChunkY: 3, maxChunkY: 4);
        loaded = 0;
        bool more = true;
        while (more)
        {
            int loads = 0;
            while (loads < loadsPerTick && (more = streamer.TryGetNextChunkToLoad(out var coord)))
            {
                world.GenerateSingleChunk(strat, cavernGen, coord);
                streamer.MarkChunkLoaded(coord);
                loads++;
                loaded++;
            }

            meshes.Clear();
            if (useStreamingRemesh) world.RemeshDirty(mesher, meshes, null, streamer);
            else world.RemeshDirty(mesher, meshes, null);
            foreach (var mesh in meshes)
            {
                counts.TryGetValue(mesh.Coord, out int n);
                counts[mesh.Coord] = n + 1;
            }
        }

        return counts;
    }
}
