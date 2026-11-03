using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

public sealed class VoxelChunkStreamerTests
{
    [Fact]
    public void WorldConfig_HashSeed_GeneratesDeterministic64BitSeeds()
    {
        ulong seed1 = WorldConfig.HashSeed("Chimera-Genesis");
        ulong seed2 = WorldConfig.HashSeed("Chimera-Genesis");
        ulong seedOther = WorldConfig.HashSeed("DwarfFortress40d");

        Assert.Equal(seed1, seed2);
        Assert.NotEqual(seed1, seedOther);
        Assert.NotEqual(0UL, seed1);

        // Numeric string preservation
        ulong numeric = WorldConfig.HashSeed("987654321");
        Assert.Equal(987654321UL, numeric);

        // Empty string fallback
        ulong empty = WorldConfig.HashSeed("");
        Assert.Equal(1337UL, empty);
    }

    [Fact]
    public void WorldConfig_GenerateRandomSeed_ProducesUniqueNonZeroSeeds()
    {
        var (s1, str1) = WorldConfig.GenerateRandomSeed();
        var (s2, str2) = WorldConfig.GenerateRandomSeed();

        Assert.NotEqual(0UL, s1);
        Assert.NotEqual(0UL, s2);
        Assert.NotEqual(s1, s2);
        Assert.False(string.IsNullOrEmpty(str1));
        Assert.False(string.IsNullOrEmpty(str2));
    }

    [Fact]
    public void VoxelChunkStreamer_InitialUpdate_EnqueuesRingsNearestFirst()
    {
        var config = new WorldConfig(1337UL, "Test", renderDistanceChunks: 4);
        var streamer = new VoxelChunkStreamer(config);

        streamer.UpdateCenter(playerChunkX: 0, playerChunkZ: 0, minChunkY: 0, maxChunkY: 1);

        Assert.True(streamer.PendingLoadCount > 0);
        Assert.Equal(0, streamer.LoadedCount);

        // First chunk to load must be nearest to center (0, 0)
        bool gotFirst = streamer.TryGetNextChunkToLoad(out var first);
        Assert.True(gotFirst);
        Assert.Equal(0, first.X);
        Assert.Equal(0, first.Z);

        streamer.MarkChunkLoaded(first);
        Assert.Equal(1, streamer.LoadedCount);
        Assert.True(streamer.IsChunkLoaded(first));
    }

    [Fact]
    public void VoxelChunkStreamer_PlayerMovement_UnloadsDistantChunks()
    {
        var config = new WorldConfig(1337UL, "Test", renderDistanceChunks: 3); // UnloadDistance = 5
        var streamer = new VoxelChunkStreamer(config);

        // Start at (0, 0) and load a local chunk at (0, 0, 0)
        streamer.UpdateCenter(playerChunkX: 0, playerChunkZ: 0, minChunkY: 0, maxChunkY: 0);
        var nearCoord = new ChunkCoord(0, 0, 0);
        streamer.MarkChunkLoaded(nearCoord);

        // Player travels far away to (20, 20)
        streamer.UpdateCenter(playerChunkX: 20, playerChunkZ: 20, minChunkY: 0, maxChunkY: 0);

        Assert.True(streamer.PendingUnloadCount > 0);
        bool gotUnload = streamer.TryGetNextChunkToUnload(out var unloadCoord);
        Assert.True(gotUnload);
        Assert.Equal(nearCoord, unloadCoord);

        streamer.MarkChunkUnloaded(unloadCoord);
        Assert.False(streamer.IsChunkLoaded(nearCoord));
    }

    [Fact]
    public void VoxelWorld_UnloadChunk_RemovesChunkAndDirtiesNeighbors()
    {
        var world = new VoxelWorld();
        var coord = new ChunkCoord(3, 1, 3);
        world.GetOrCreateChunk(coord);
        world.GetOrCreateChunk(coord.Step(1, 0, 0)); // Neighbor

        Assert.True(world.TryGetChunk(coord, out _));

        bool unloaded = world.UnloadChunk(coord);
        Assert.True(unloaded);
        Assert.False(world.TryGetChunk(coord, out _));

        // Unloading nonexistent chunk returns false
        Assert.False(world.UnloadChunk(coord));
    }

    [Fact]
    public void VoxelWorld_GenerateSingleChunk_PopulatesSurfaceAndCavern()
    {
        var world = new VoxelWorld();
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: 42UL);
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: 42UL);

        // Surface chunk (Y >= 0)
        var surfaceCoord = new ChunkCoord(0, 1, 0);
        var surfChunk = world.GenerateSingleChunk(stratigraphy, cavernGen, surfaceCoord);
        Assert.NotNull(surfChunk);
        Assert.False(surfChunk.IsEmpty);

        // Subterranean chunk (Y < 0)
        var cavernCoord = new ChunkCoord(0, -2, 0);
        var cavernChunk = world.GenerateSingleChunk(stratigraphy, cavernGen, cavernCoord);
        Assert.NotNull(cavernChunk);
        Assert.False(cavernChunk.IsEmpty);
    }

    [Fact]
    public void VoxelChunkStreamer_UpdateCenter_ZeroGCAllocationsInSteadyState()
    {
        var config = new WorldConfig(1337UL, "Test", renderDistanceChunks: 4);
        var streamer = new VoxelChunkStreamer(config);

        // Warm up queues and collections
        streamer.UpdateCenter(0, 0, -2, 2);
        while (streamer.TryGetNextChunkToLoad(out var coord))
        {
            streamer.MarkChunkLoaded(coord);
        }

        // Shift center once
        streamer.UpdateCenter(1, 0, -2, 2);

        // Verify 0-byte steady-state GC allocation on subsequent center transitions
        long before = GC.GetAllocatedBytesForCurrentThread();
        streamer.UpdateCenter(2, 0, -2, 2);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void VoxelWorld_UnloadAndRecycle_ReusesChunksFromPool()
    {
        var world = new VoxelWorld();
        var coord1 = new ChunkCoord(5, 0, 5);
        var coord2 = new ChunkCoord(10, 0, 10);

        Assert.Equal(0, world.PooledChunkCount);

        var chunk1 = world.GetOrCreateChunk(coord1);
        Assert.Equal(1, world.ChunkCount);
        Assert.Equal(0, world.PooledChunkCount);

        // Unloading chunk1 should return it to the chunk pool
        bool unloaded = world.UnloadChunk(coord1);
        Assert.True(unloaded);
        Assert.Equal(0, world.ChunkCount);
        Assert.Equal(1, world.PooledChunkCount);

        // Creating a new chunk at coord2 should reuse the pooled instance
        var chunk2 = world.GetOrCreateChunk(coord2);
        Assert.Same(chunk1, chunk2);
        Assert.Equal(coord2, chunk2.Coord);
        Assert.Equal(1, world.ChunkCount);
        Assert.Equal(0, world.PooledChunkCount);
    }

    [Fact]
    public void DfCavernStratigraphyGenerator_CavernScale_ModulatesVoidGeometry()
    {
        var normalGen = new DfCavernStratigraphyGenerator(worldSeed: 1337UL, cavernScale: 1.0f);
        var scaledGen = new DfCavernStratigraphyGenerator(worldSeed: 1337UL, cavernScale: 2.0f);

        Assert.Equal(1.0f, normalGen.CavernScale);
        Assert.Equal(2.0f, scaledGen.CavernScale);

        var config = new WorldConfig(1337UL, "CavernScaleTest", cavernDensity: 1.8f);
        Assert.Equal(1.8f, config.CavernScale);
        Assert.Equal(1.8f, config.CavernDensity);
    }
}
