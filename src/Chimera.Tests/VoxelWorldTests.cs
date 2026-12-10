namespace Chimera.Tests;

using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

public class VoxelWorldTests
{
    [Fact]
    public void VoxelWorld_NegativeCoordinates_UseFloorDivision()
    {
        var world = new VoxelWorld();

        // World x = -1 -> Chunk x = -1, Local x = 15
        ChunkCoord c1 = VoxelWorld.WorldToChunk(-1, 0, 0, out int lx1, out int ly1, out int lz1);
        Assert.Equal(-1, c1.X);
        Assert.Equal(15, lx1);

        // World x = -16 -> Chunk x = -1, Local x = 0
        ChunkCoord c2 = VoxelWorld.WorldToChunk(-16, 0, 0, out int lx2, out _, out _);
        Assert.Equal(-1, c2.X);
        Assert.Equal(0, lx2);

        // World x = -17 -> Chunk x = -2, Local x = 15
        ChunkCoord c3 = VoxelWorld.WorldToChunk(-17, 0, 0, out int lx3, out _, out _);
        Assert.Equal(-2, c3.X);
        Assert.Equal(15, lx3);

        // Set and get across negative space
        world.SetVoxel(-5, -10, -20, Voxel.CreateSolid(MaterialId.RockLimestone));
        Voxel v = world.GetVoxel(-5, -10, -20);
        Assert.Equal(MaterialId.RockLimestone, v.Material);
    }

    [Fact]
    public void VoxelWorld_BorderEdit_MarksNeighborChunkDirty()
    {
        var world = new VoxelWorld();

        var centerCoord = new ChunkCoord(0, 0, 0);
        var leftCoord = new ChunkCoord(-1, 0, 0);

        var centerChunk = world.GetOrCreateChunk(centerCoord);
        var leftChunk = world.GetOrCreateChunk(leftCoord);

        centerChunk.IsDirty = false;
        leftChunk.IsDirty = false;

        // Edit at local x = 0 of center chunk (world x = 0)
        world.SetVoxel(0, 5, 5, Voxel.CreateSolid(MaterialId.RockBasalt));

        Assert.True(centerChunk.IsDirty);
        Assert.True(leftChunk.IsDirty); // Left neighbor should be dirtied because border face changes
    }

    [Fact]
    public void VoxelWorld_MineAndPlace_SemanticsAreEnforced()
    {
        var world = new VoxelWorld();

        // 1. Placing into empty Air succeeds
        bool placed = world.PlaceVoxel(5, 5, 5, MaterialId.RockGranite);
        Assert.True(placed);
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(5, 5, 5).Material);

        // 2. Placing into already solid block fails
        bool placedAgain = world.PlaceVoxel(5, 5, 5, MaterialId.RockMarble);
        Assert.False(placedAgain);
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(5, 5, 5).Material);

        // 3. Mining the block removes it and yields the material
        bool mined = world.MineVoxel(5, 5, 5, out MaterialId minedMat);
        Assert.True(mined);
        Assert.Equal(MaterialId.RockGranite, minedMat);
        Assert.True(world.GetVoxel(5, 5, 5).IsAir);

        // 4. Mining Air fails
        bool minedAir = world.MineVoxel(5, 5, 5, out MaterialId minedAirMat);
        Assert.False(minedAir);
        Assert.Equal(MaterialId.None, minedAirMat);
    }

    [Theory]
    [InlineData(MaterialId.SoilLoam)]        // soil and flora are not architectural: before the fix they had no mark
    [InlineData(MaterialId.FloraCaveWheat)]
    [InlineData(MaterialId.RockGranite)]
    public void PlaceOrSealVoxel_APlayerPlacement_MarksEveryMaterialPlayerBuilt_AndWorldGenerationDoesNot(MaterialId material)
    {
        var world = new VoxelWorld();
        Assert.True(world.PlaceOrSealVoxel(1, 1, 1, material, out _, playerBuilt: true));
        Assert.True(world.GetVoxel(1, 1, 1).IsPlayerBuilt, $"{material} placed by the player must carry the PlayerBuilt mark.");

        Assert.True(world.PlaceOrSealVoxel(3, 1, 1, material, out _)); // world generation and structure stamps
        Assert.False(world.GetVoxel(3, 1, 1).IsPlayerBuilt, $"{material} placed by world generation must not carry the mark.");
    }

    [Fact]
    public void VoxelWorld_RemeshDirty_MeshesInDeterministicOrderAndClearsDirtyFlags()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();
        var output = new List<ChunkMeshData>();

        world.SetVoxel(0, 0, 0, Voxel.CreateSolid(MaterialId.RockLimestone));
        world.SetVoxel(16, 0, 0, Voxel.CreateSolid(MaterialId.RockLimestone));

        int remeshed = world.RemeshDirty(mesher, output);
        Assert.True(remeshed >= 2);
        Assert.Equal(remeshed, output.Count);

        // After remesh, all chunks should be clean
        foreach (var (_, chunk) in world.Chunks)
        {
            Assert.False(chunk.IsDirty);
        }

        // Remeshing again with no edits produces zero
        output.Clear();
        int remeshedAgain = world.RemeshDirty(mesher, output);
        Assert.Equal(0, remeshedAgain);
        Assert.Empty(output);
    }

    [Fact]
    public void VoxelRaycast_HitsCorrectVoxelAndFaceNormal()
    {
        var world = new VoxelWorld();
        world.SetVoxel(5, 0, 0, Voxel.CreateSolid(MaterialId.RockLimestone));

        // Raycast from (0.5, 0.5, 0.5) along +X toward the block at x=5
        Vector3 origin = new(0.5f, 0.5f, 0.5f);
        Vector3 direction = Vector3.UnitX;

        bool hit = VoxelRaycast.Cast(world, origin, direction, maxDistance: 10f, out var result);

        Assert.True(hit);
        Assert.True(result.HasHit);
        Assert.Equal(5, result.VoxelX);
        Assert.Equal(0, result.VoxelY);
        Assert.Equal(0, result.VoxelZ);

        // Placement cell should be the adjacent air block at x=4
        Assert.Equal(4, result.PlaceX);
        Assert.Equal(0, result.PlaceY);
        Assert.Equal(0, result.PlaceZ);

        // Normal should face -X
        Assert.Equal(-Vector3.UnitX, result.Normal);
        Assert.True(result.Distance > 4.0f && result.Distance < 5.0f);
    }

    [Fact]
    public void VoxelRaycast_MissBeyondMaxDistance_ReturnsFalse()
    {
        var world = new VoxelWorld();
        world.SetVoxel(20, 0, 0, Voxel.CreateSolid(MaterialId.RockLimestone));

        Vector3 origin = new(0.5f, 0.5f, 0.5f);
        Vector3 direction = Vector3.UnitX;

        // Max distance is only 5m, target block is at 20m
        bool hit = VoxelRaycast.Cast(world, origin, direction, maxDistance: 5.0f, out var result);

        Assert.False(hit);
        Assert.False(result.HasHit);
    }

    [Fact]
    public void VoxelWorld_RegionGeneration_IsDeterministic()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: 777UL);

        var worldA = new VoxelWorld();
        var worldB = new VoxelWorld();

        var min = new ChunkCoord(-1, 2, -1);
        var max = new ChunkCoord(1, 4, 1);

        worldA.GenerateRegion(stratigraphy, min, max);
        worldB.GenerateRegion(stratigraphy, min, max);

        var mesher = new GreedyVoxelMesher();
        var meshesA = new List<ChunkMeshData>();
        var meshesB = new List<ChunkMeshData>();

        worldA.RemeshDirty(mesher, meshesA);
        worldB.RemeshDirty(mesher, meshesB);

        Assert.Equal(meshesA.Count, meshesB.Count);
        for (int i = 0; i < meshesA.Count; i++)
        {
            Assert.Equal(meshesA[i].Coord, meshesB[i].Coord);
            Assert.Equal(meshesA[i].VertexCount, meshesB[i].VertexCount);
            Assert.Equal(meshesA[i].IndexCount, meshesB[i].IndexCount);
        }
    }

    [Fact]
    public void VoxelWorld_RemeshDirty_WithFogOfWar_SkipsUndiscoveredChunksUntilRevealed()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();
        var fow = new SubterraneanFogOfWarEngine(world, maxRayRadius: 10);
        var output = new List<ChunkMeshData>();

        // Place a block deep subterranean at (0, -32, 0) in Chunk (0, -2, 0)
        world.SetVoxel(0, -32, 0, Voxel.CreateSolid(MaterialId.RockGranite));

        // Chunk (0, -2, 0) is 100% undiscovered. RemeshDirty with fow should SKIP it!
        int remeshed = world.RemeshDirty(mesher, output, fow);
        Assert.Equal(0, remeshed);
        Assert.Empty(output);

        // Now hero sight reaches near the block, discovering it
        fow.SetHeroSight(0, -30, 0, radius: 8);
        fow.UpdateLineOfSight();

        // Drain newly discovered chunks and mark them dirty in world
        var newlyDiscovered = new List<ChunkCoord>();
        int discoveredCount = fow.DrainNewlyDiscoveredChunks(newlyDiscovered);
        Assert.True(discoveredCount > 0);
        for (int i = 0; i < newlyDiscovered.Count; i++)
        {
            world.MarkChunkDirty(newlyDiscovered[i]);
        }

        // Now RemeshDirty with fow meshes the newly revealed chunk!
        output.Clear();
        remeshed = world.RemeshDirty(mesher, output, fow);
        Assert.True(remeshed >= 1);
        Assert.Contains(output, m => m.Coord == new ChunkCoord(0, -2, 0));
    }

    [Fact]
    public void VoxelWorld_IsUnderSolidRoof_DetectsOverheadCeilingAndOpenSky()
    {
        var world = new VoxelWorld();

        // Initially open air column
        Assert.False(world.IsUnderSolidRoof(10, 60, 10, maxScanDistance: 32));

        // Place a solid block 5 blocks overhead at Y = 65
        world.SetVoxel(10, 65, 10, Voxel.CreateSolid(MaterialId.WoodOak));

        // Now position (10, 60, 10) is shielded under solid roof
        Assert.True(world.IsUnderSolidRoof(10, 60, 10, maxScanDistance: 32));

        // Adjacent position (11, 60, 10) is still open to the sky
        Assert.False(world.IsUnderSolidRoof(11, 60, 10, maxScanDistance: 32));
    }

    [Fact]
    public void GeologicalStratigraphyGenerator_OceansFillWithLiquidWaterBelowSeaLevel()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: 1337UL, seaLevelY: 56);

        // Find a coordinate where surface elevation is below sea level (56)
        // Continentalness is low in deep ocean basins
        int oceanX = -92;
        int oceanZ = -231;
        int surfY = stratigraphy.GetSurfaceElevation(oceanX, oceanZ);

        if (surfY < 56)
        {
            // At surfaceY + 1, it should be LiquidWater
            var waterSample = stratigraphy.SampleVoxel(oceanX, surfY + 1, oceanZ);
            Assert.Equal(MaterialId.LiquidWater, waterSample.EffectiveMaterial);

            // Above sea level (57), it should be Air
            var airSample = stratigraphy.SampleVoxel(oceanX, 57, oceanZ);
            Assert.Equal(MaterialId.None, airSample.EffectiveMaterial);
        }
    }
}
