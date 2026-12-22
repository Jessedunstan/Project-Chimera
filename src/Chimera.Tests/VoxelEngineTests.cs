namespace Chimera.Tests;

using System.Numerics;
using System.Threading.Tasks;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

public class VoxelEngineTests
{
    [Fact]
    public void VoxelChunk_InitializationAndIndexing_StoresAndRetrievesCorrectly()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        Assert.True(chunk.IsEmpty);
        Assert.False(chunk.IsFullySolid);
        Assert.Equal(0, chunk.NonAirCount);

        // Place a single limestone voxel
        var stone = Voxel.CreateSolid(MaterialId.RockLimestone, 300, 0);
        bool set = chunk.SetVoxel(5, 7, 9, stone);

        Assert.True(set);
        Assert.False(chunk.IsEmpty);
        Assert.Equal(1, chunk.NonAirCount);

        var retrieved = chunk.GetVoxel(5, 7, 9);
        Assert.Equal(MaterialId.RockLimestone, retrieved.Material);
        Assert.Equal(300, retrieved.TemperatureK);
        Assert.True(retrieved.IsSolid);

        // Query outside bounds returns Air
        var oob = chunk.GetVoxel(-1, 0, 20);
        Assert.True(oob.IsAir);

        // Clear resets to Air
        chunk.Clear();
        Assert.True(chunk.IsEmpty);
        Assert.Equal(0, chunk.NonAirCount);
    }

    [Fact]
    public void GreedyMesher_SingleIsolatedBlock_Generates6Quads12Triangles()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        chunk.SetVoxel(4, 4, 4, Voxel.CreateSolid(MaterialId.RockGranite));

        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh);

        // A single 1x1x1 cube has 6 faces = 6 quads = 24 vertices, 36 indices (12 triangles)
        Assert.Equal(6, mesh.QuadCount);
        Assert.Equal(12, mesh.TriangleCount);
        Assert.Equal(24, mesh.VertexCount);
        Assert.Equal(36, mesh.IndexCount);
    }

    [Fact]
    public void GreedyMesher_2x2x2SolidCube_GreedyMergesInto6Quads()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));

        // Place a 2x2x2 block of contiguous granite (8 voxels total)
        for (int x = 2; x < 4; x++)
        {
            for (int y = 2; y < 4; y++)
            {
                for (int z = 2; z < 4; z++)
                {
                    chunk.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
                }
            }
        }

        Assert.Equal(8, chunk.NonAirCount);

        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh);

        // Without greedy meshing, 8 voxels with 3 exposed faces each = 24 quads (48 triangles).
        // WITH greedy meshing, the 6 outer faces each merge into ONE 2x2 quad!
        // Total quads MUST BE EXACTLY 6! (12 triangles)
        Assert.Equal(6, mesh.QuadCount);
        Assert.Equal(12, mesh.TriangleCount);
        Assert.Equal(24, mesh.VertexCount);
        Assert.Equal(36, mesh.IndexCount);
    }

    [Fact]
    public void GreedyMesher_DifferentMaterials_DoNotMergeAcrossMaterialBoundary()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));

        // Two adjacent voxels of DIFFERENT materials along X
        chunk.SetVoxel(2, 2, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        chunk.SetVoxel(3, 2, 2, Voxel.CreateSolid(MaterialId.RockBasalt));

        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh);

        // Top face (+Y) cannot merge across Limestone and Basalt: must produce 2 distinct quads
        // Bottom face (-Y) cannot merge: 2 distinct quads
        // North/South faces: 2 each
        // East (+X on Basalt) and West (-X on Limestone): 1 each
        // Internal shared face between (2,2,2) and (3,2,2) is culled!
        // Total quads = 2 (top) + 2 (bottom) + 2 (front) + 2 (back) + 1 (left) + 1 (right) = 10 quads
        Assert.Equal(10, mesh.QuadCount);
        Assert.Equal(20, mesh.TriangleCount);
    }

    [Fact]
    public void GreedyMesher_InternalFacesBetweenSolidBlocks_AreCompletelyCulled()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));

        // Two adjacent identical voxels: (1, 1, 1) and (2, 1, 1)
        chunk.SetVoxel(1, 1, 1, Voxel.CreateSolid(MaterialId.SoilLoam));
        chunk.SetVoxel(2, 1, 1, Voxel.CreateSolid(MaterialId.SoilLoam));

        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh);

        // Merged 2x1x1 block:
        // Top: 1 merged quad (2x1)
        // Bottom: 1 merged quad (2x1)
        // Front (+Z): 1 merged quad (2x1)
        // Back (-Z): 1 merged quad (2x1)
        // Left (-X): 1 quad (1x1)
        // Right (+X): 1 quad (1x1)
        // Total quads = 6! (12 triangles)
        Assert.Equal(6, mesh.QuadCount);
        Assert.Equal(12, mesh.TriangleCount);
    }

    [Fact]
    public void GreedyMesher_ChunkNeighborhood_CullsFacesAtChunkBorders()
    {
        var chunkLeft = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var chunkRight = new VoxelChunk(new ChunkCoord(1, 0, 0));

        // Place solid voxel at right edge of chunkLeft: x = 15
        chunkLeft.SetVoxel(15, 5, 5, Voxel.CreateSolid(MaterialId.RockDiorite));

        // Place solid voxel at left edge of chunkRight: x = 0
        chunkRight.SetVoxel(0, 5, 5, Voxel.CreateSolid(MaterialId.RockDiorite));

        var neighborhood = new ChunkNeighborhood(chunkLeft, neighborPosX: chunkRight);

        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();

        // Mesh chunkLeft with neighborhood awareness
        mesher.GenerateMesh(chunkLeft, mesh, neighborhood);

        // Without neighborhood, x=15 has an exposed face at +X (quad count = 6).
        // WITH neighborhood, the face at +X is occluded by chunkRight's solid voxel at x=0!
        // So face at +X is culled, leaving only 5 quads!
        Assert.Equal(5, mesh.QuadCount);
    }

    [Fact]
    public void GreedyMesher_AdjacentSolidNeighbor_DoesNotEmitNeighborFacesIntoCurrentChunk()
    {
        // Chunk A is empty except for one interior voxel, so it is not skipped by IsEmpty check.
        var chunkA = new VoxelChunk(new ChunkCoord(0, 0, 0));
        chunkA.SetVoxel(5, 5, 5, Voxel.CreateSolid(MaterialId.RockLimestone));

        // Chunk B is neighbor at +X (1, 0, 0) and has a wall of solid voxels at its local x = 0
        var chunkB = new VoxelChunk(new ChunkCoord(1, 0, 0));
        for (int y = 0; y < 16; y++)
        {
            for (int z = 0; z < 16; z++)
            {
                chunkB.SetVoxel(0, y, z, Voxel.CreateSolid(MaterialId.RockGabbro));
            }
        }

        var neighborhood = new ChunkNeighborhood(chunkA, neighborPosX: chunkB);
        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();

        mesher.GenerateMesh(chunkA, mesh, neighborhood);

        // Chunk A owns ONLY voxel (5, 5, 5), which has 6 quads.
        // It must NEVER emit faces for Chunk B's solid wall at x = 16!
        Assert.Equal(6, mesh.QuadCount);
    }

    [Fact]
    public void GreedyMesher_AllFaces_HaveConsistentGodotClockwiseFrontFacingWinding()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        chunk.SetVoxel(5, 5, 5, Voxel.CreateSolid(MaterialId.RockLimestone));

        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh);

        Assert.Equal(6, mesh.QuadCount);

        // For every triangle (i0, i1, i2), compute the geometric normal: (v1 - v0) x (v2 - v0)
        // In Godot ArrayMesh convention (empirically confirmed against Godot BoxMesh),
        // front-facing triangles have dot(cross, assignedNormal) == -1.0f (strictly negative).
        // This guarantees that cull_back renders exterior faces and discards interior faces!
        for (int t = 0; t < mesh.TriangleCount; t++)
        {
            int i0 = mesh.Indices[t * 3 + 0];
            int i1 = mesh.Indices[t * 3 + 1];
            int i2 = mesh.Indices[t * 3 + 2];

            Vector3 v0 = mesh.Vertices[i0];
            Vector3 v1 = mesh.Vertices[i1];
            Vector3 v2 = mesh.Vertices[i2];
            Vector3 assignedNormal = mesh.Normals[i0];

            Vector3 edge1 = v1 - v0;
            Vector3 edge2 = v2 - v0;
            Vector3 cross = Vector3.Cross(edge1, edge2);

            float dot = Vector3.Dot(cross, assignedNormal);
            Assert.True(dot < 0f, $"Triangle {t} on normal {assignedNormal} must have dot < 0 to match Godot BoxMesh winding! cross={cross}, dot={dot}");
        }
    }

    [Fact]
    public void VoxelColorPalette_EncodesThermalAndBioluminescence()
    {
        // Room temperature limestone
        Vector4 roomTempColor = VoxelColorPalette.GetVoxelVertexColor(MaterialId.RockLimestone, 293, 0);
        Assert.Equal(0.0f, roomTempColor.W); // Zero bioluminescence

        // Superheated 1200K rock (magmatic heat glow)
        Vector4 hotColor = VoxelColorPalette.GetVoxelVertexColor(MaterialId.RockBasalt, 1200, 0);
        // Thermal emission in alpha should be > 0 due to incandescence
        Assert.True(hotColor.W > 0.0f);
        // Red component should be dominant due to incandescent smolder
        Assert.True(hotColor.X > 0.4f);

        // Bioluminescent moss/ore
        Vector4 biolumColor = VoxelColorPalette.GetVoxelVertexColor(MaterialId.RockGranite, 293, 200);
        Assert.True(biolumColor.W > 0.7f); // High bioluminescent emission in alpha
    }

    [Fact]
    public void VoxelChunk_PopulateFromStratigraphy_GeneratesDwarfFortressStrata()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: 42UL);
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(stratigraphy, 42UL);
        int sx = (int)MathF.Floor(spawn.X); int sz = (int)MathF.Floor(spawn.Z);
        int surfaceY = stratigraphy.GetSurfaceElevation(sx, sz);
        var chunk = new VoxelChunk(new ChunkCoord(sx >> 4, surfaceY >> 4, sz >> 4)); // chunk straddling the biome-driven surface at this column

        chunk.PopulateFromStratigraphy(stratigraphy);

        // Chunk containing the surface column must hold both solid voxels and air voxels
        Assert.True(chunk.NonAirCount > 0);
        Assert.True(chunk.NonAirCount < VoxelChunk.TotalVoxels);

        // Meshing this natural terrain produces valid greedy quads
        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh);

        Assert.True(mesh.QuadCount > 0);
        Assert.True(mesh.VertexCount > 0);
        Assert.Equal(mesh.QuadCount * 4, mesh.VertexCount);
        Assert.Equal(mesh.QuadCount * 6, mesh.IndexCount);
    }

    [Fact]
    public void DoubleBufferedSnapshot_WorldRenderSnapshot_Exchange_IsThreadSafe()
    {
        var initial = new WorldRenderSnapshot(0, 0);
        var doubleBuffer = new DoubleBufferedSnapshot<WorldRenderSnapshot>(initial);

        Assert.Equal(0UL, doubleBuffer.Current.MicroTickIndex);

        // Concurrent simulation publish and render read
        Parallel.For(1, 500, i =>
        {
            var next = new WorldRenderSnapshot(
                (ulong)i,
                (ulong)(i / 60),
                environment: new EnvironmentalRenderState(
                    AmbientTemperatureK: 295.0f,
                    RainIntensity: 0.1f * (i % 10),
                    FloodWaterLevel: 0.0f,
                    TremorIntensity: 0.0f,
                    LethalCrushingRainActive: false,
                    HazardTimeRemainingSeconds: 500.0f));

            doubleBuffer.Publish(next);
            var current = doubleBuffer.Current;
            Assert.NotNull(current);
            Assert.True(current.MicroTickIndex >= 0);
        });
    }

    [Fact]
    public void PlaceBlock_InWorld_GeneratesBoundedMeshVertices()
    {
        var world = new VoxelWorld();
        var stratigraphy = new GeologicalStratigraphyGenerator(1337UL);
        world.GenerateRegion(stratigraphy, new ChunkCoord(-4, 0, -4), new ChunkCoord(4, 6, 4));

        var mesher = new GreedyVoxelMesher();
        var list = new System.Collections.Generic.List<ChunkMeshData>();
        world.RemeshDirty(mesher, list);

        // Find actual surface elevation at (-28, 19)
        int surfaceY = stratigraphy.GetSurfaceElevation(-28, 19);
        int targetY = surfaceY + 1; // Air block directly above ground
        int targetChunkY = targetY >> 4;
        bool placed = world.PlaceVoxel(-28, targetY, 19, MaterialId.RockLimestone);
        Assert.True(placed, $"Failed to place at Y={targetY}, surface is {surfaceY}, voxel is {world.GetVoxel(-28, targetY, 19).Material}");

        list.Clear();
        int remeshed = world.RemeshDirty(mesher, list);
        Assert.True(remeshed > 0);

        var mesh = list.Find(m => m.Coord == new ChunkCoord(-2, targetChunkY, 1));
        Assert.NotNull(mesh);
        
        // Check that all vertices in the chunk mesh are bounded within [0..16]
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var v = mesh.Vertices[i];
            Assert.InRange(v.X, 0f, 16f);
            Assert.InRange(v.Y, 0f, 16f);
            Assert.InRange(v.Z, 0f, 16f);
        }
    }
}
