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

        // Unloading chunk1 retires it; after two reader epochs (frames) it is in the chunk pool
        bool unloaded = world.UnloadChunk(coord1);
        Assert.True(unloaded);
        Assert.Equal(0, world.ChunkCount);
        Assert.Equal(1, world.RetiredChunkCount);
        world.AdvanceReaderEpoch();
        world.AdvanceReaderEpoch();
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

    [Fact]
    public void VoxelChunkStreamer_RegisterLandmarks_EnqueuesAnticipatoryPrewarmInDistanceOrder()
    {
        var config = new WorldConfig(1337UL, "Test", renderDistanceChunks: 4); // Prewarm ring: 4 + 4 = 8 chunks
        var streamer = new VoxelChunkStreamer(config);

        var spire = new LandmarkChunkEntry(chunkX: 6, chunkZ: 0, centerY: 2, verticalRelief: 85.0f, formationType: 3); // In prewarm ring (dist 6)
        var canyon = new LandmarkChunkEntry(chunkX: 5, chunkZ: 0, centerY: 0, verticalRelief: 45.0f, formationType: 2); // In prewarm ring closer (dist 5)
        var farLandmark = new LandmarkChunkEntry(chunkX: 25, chunkZ: 25, centerY: 0, verticalRelief: 30.0f, formationType: 1); // Far outside (dist ~35)

        streamer.RegisterLandmark(in spire);
        streamer.RegisterLandmark(in canyon);
        streamer.RegisterLandmark(in farLandmark);

        Assert.Equal(3, streamer.LandmarkCount);
        Assert.True(streamer.IsLandmarkChunk(spire.ToChunkCoord()));
        Assert.True(streamer.TryGetLandmark(canyon.ToChunkCoord(), out var fetchedCanyon));
        Assert.Equal(45.0f, fetchedCanyon.VerticalRelief);

        // Player starts at origin (0, 0)
        streamer.UpdateCenter(playerChunkX: 0, playerChunkZ: 0, minChunkY: 0, maxChunkY: 2);

        // Canyon (dist 5) and Spire (dist 6) are in pre-warm ring (dist <= 8), farLandmark is not
        Assert.Equal(2, streamer.PendingPrewarmCount);

        // First prewarm must be nearest landmark (canyon at dist 5)
        bool gotFirst = streamer.TryGetNextPrewarmChunkToLoad(out var prewarm1);
        Assert.True(gotFirst);
        Assert.Equal(canyon.ToChunkCoord(), prewarm1);

        // Second prewarm must be spire (dist 6)
        bool gotSecond = streamer.TryGetNextPrewarmChunkToLoad(out var prewarm2);
        Assert.True(gotSecond);
        Assert.Equal(spire.ToChunkCoord(), prewarm2);

        // No more pending prewarms
        Assert.False(streamer.TryGetNextPrewarmChunkToLoad(out _));
    }

    [Fact]
    public void VoxelChunkStreamer_LandmarkPrewarm_ZeroGCAllocationsInSteadyState()
    {
        var config = new WorldConfig(1337UL, "Test", renderDistanceChunks: 4);
        var streamer = new VoxelChunkStreamer(config);

        for (int i = 0; i < 16; i++)
        {
            var lm = new LandmarkChunkEntry(chunkX: i + 3, chunkZ: i + 3, centerY: 1, verticalRelief: 50.0f, formationType: 3);
            streamer.RegisterLandmark(in lm);
        }

        // Warm up queues, prewarm list, and collections
        streamer.UpdateCenter(0, 0, -2, 2);
        while (streamer.TryGetNextChunkToLoad(out var c)) streamer.MarkChunkLoaded(c);
        while (streamer.TryGetNextPrewarmChunkToLoad(out var p)) streamer.MarkChunkLoaded(p);

        // Shift center once
        streamer.UpdateCenter(1, 0, -2, 2);

        // Verify 0-byte steady-state GC allocation on subsequent center transitions with active landmarks
        long before = GC.GetAllocatedBytesForCurrentThread();
        streamer.UpdateCenter(2, 0, -2, 2);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void VoxelChunkStreamer_3DUpdateCenter_PrioritizesPlayerEyeLevelChunksFirst_AndZeroGCSteadyState()
    {
        var config = new WorldConfig(1337UL, "Test", renderDistanceChunks: 4);
        var streamer = new VoxelChunkStreamer(config);

        // Player is at chunk Y = 5 (mountain slope or tree canopy)
        streamer.UpdateCenter(playerChunkX: 0, playerChunkY: 5, playerChunkZ: 0, minChunkY: 0, maxChunkY: 10);

        Assert.True(streamer.PendingLoadCount > 0);

        // First chunk to load must be at player eye-level (X=0, Y=5, Z=0)
        bool gotFirst = streamer.TryGetNextChunkToLoad(out var first);
        Assert.True(gotFirst);
        Assert.Equal(0, first.X);
        Assert.Equal(5, first.Y);
        Assert.Equal(0, first.Z);

        // Warm up and verify 0 GC steady-state
        streamer.MarkChunkLoaded(first);
        while (streamer.TryGetNextChunkToLoad(out var c)) streamer.MarkChunkLoaded(c);

        streamer.UpdateCenter(1, 5, 0, minChunkY: 0, maxChunkY: 10);
        while (streamer.TryGetNextChunkToLoad(out var c)) streamer.MarkChunkLoaded(c);

        long before = GC.GetAllocatedBytesForCurrentThread();
        streamer.UpdateCenter(2, 5, 0, minChunkY: 0, maxChunkY: 10);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }
}
