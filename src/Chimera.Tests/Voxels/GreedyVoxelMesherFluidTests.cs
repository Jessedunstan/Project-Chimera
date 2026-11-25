using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

public class GreedyVoxelMesherFluidTests
{
    [Fact]
    public void GreedyVoxelMesher_FluidVoxelSurroundedByAir_EmitsFluidQuads_AndZeroSolidQuads()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        // Place a single water voxel at (5, 5, 5)
        world.SetVoxel(5, 5, 5, Voxel.CreateFluid(MaterialId.LiquidWater));

        var meshes = new List<ChunkMeshData>();
        int remeshed = world.RemeshDirty(mesher, meshes);

        Assert.Equal(1, remeshed);
        Assert.Single(meshes);

        var chunkMesh = meshes[0];
        // 6 faces on a single cube
        Assert.Equal(6, chunkMesh.FluidQuadCount);
        Assert.Equal(24, chunkMesh.FluidVertexCount);
        Assert.Equal(36, chunkMesh.FluidIndexCount);

        // Zero solid quads
        Assert.Equal(0, chunkMesh.QuadCount);
        Assert.Equal(0, chunkMesh.VertexCount);
        Assert.Equal(0, chunkMesh.IndexCount);
    }

    [Fact]
    public void GreedyVoxelMesher_InternalFluidBoundaries_AreCulled()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        // Place a 2x2x2 cube of water voxels from (2, 2, 2) to (3, 3, 3)
        for (int x = 2; x <= 3; x++)
        for (int y = 2; y <= 3; y++)
        for (int z = 2; z <= 3; z++)
        {
            world.SetVoxel(x, y, z, Voxel.CreateFluid(MaterialId.LiquidWater));
        }

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.Single(meshes);
        var chunkMesh = meshes[0];

        // Greedy mesher should merge each 2x2 side into 1 quad per face (6 quads total)
        Assert.Equal(6, chunkMesh.FluidQuadCount);
        Assert.Equal(24, chunkMesh.FluidVertexCount);
        Assert.Equal(36, chunkMesh.FluidIndexCount);
        Assert.Equal(0, chunkMesh.QuadCount);
    }

    [Fact]
    public void GreedyVoxelMesher_SolidBasinContainingFluid_EmitsBothSolidAndFluidQuads()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        // Build a stone floor at Y=1, and put water at Y=2
        world.SetVoxel(5, 1, 5, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(5, 2, 5, Voxel.CreateFluid(MaterialId.LiquidWater));

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.Single(meshes);
        var chunkMesh = meshes[0];

        // Solid rock must produce quads
        Assert.True(chunkMesh.QuadCount > 0, "Solid granite must produce solid terrain quads.");
        // Fluid water must produce fluid quads
        Assert.True(chunkMesh.FluidQuadCount > 0, "Liquid water must produce fluid quads.");

        // Top face of water (at Y=2 pointing +Y to air) must be in fluid buffer
        bool hasUpwardFluidQuad = false;
        var fluidNormals = chunkMesh.FluidNormalsSpan;
        for (int i = 0; i < fluidNormals.Length; i++)
        {
            if (fluidNormals[i] == Vector3.UnitY)
            {
                hasUpwardFluidQuad = true;
                break;
            }
        }
        Assert.True(hasUpwardFluidQuad, "Top surface of fluid bordering air must have +Y normal in fluid buffer.");
    }

    [Fact]
    public void GreedyVoxelMesher_MagmaFluidVoxel_GeneratesFluidBufferWithDistinctColor()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        world.SetVoxel(8, 8, 8, Voxel.CreateFluid(MaterialId.LiquidMagma, temperatureK: 1500));

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.Single(meshes);
        var chunkMesh = meshes[0];

        Assert.Equal(6, chunkMesh.FluidQuadCount);
        Assert.True(chunkMesh.FluidColorsSpan.Length > 0);

        // Magma color should have high red component
        Vector4 sampleColor = chunkMesh.FluidColorsSpan[0];
        Assert.True(sampleColor.X > 0.7f, "Magma vertex color red component must be high.");
    }

    [Fact]
    public void GreedyVoxelMesher_FractionalFluidDepth_RendersPartialHeightTopQuadAndSideQuads()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        // Place a shallow film of water with depth 2 (2/7 ~= 0.2857m) at (5, 5, 5)
        world.SetVoxel(5, 5, 5, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 2));

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.Single(meshes);
        var chunkMesh = meshes[0];

        Assert.Equal(6, chunkMesh.FluidQuadCount);

        var verts = chunkMesh.FluidVerticesSpan;
        var normals = chunkMesh.FluidNormalsSpan;

        float expectedFraction = 2.0f / 7.0f;
        float expectedTopY = 5.0f + expectedFraction;

        // Inspect upward-facing quad vertices
        bool foundTopFace = false;
        for (int i = 0; i < chunkMesh.FluidIndexCount; i += 6)
        {
            int idx0 = chunkMesh.FluidIndicesSpan[i];
            Vector3 norm = normals[idx0];
            if (norm.Y > 0.9f)
            {
                foundTopFace = true;
                for (int v = 0; v < 4; v++)
                {
                    Vector3 pt = verts[idx0 + v];
                    Assert.InRange(pt.Y, expectedTopY - 0.001f, expectedTopY + 0.001f);
                }
            }
        }
        Assert.True(foundTopFace, "Fractional fluid must produce an upward-facing top quad.");

        // Inspect side quads: they must NOT extend up to 6.0m (full block height)
        for (int i = 0; i < chunkMesh.FluidVertexCount; i++)
        {
            Assert.True(verts[i].Y <= expectedTopY + 0.001f,
                $"No fluid vertex should exceed topY ({expectedTopY}), found {verts[i].Y}");
        }
    }

    [Fact]
    public void GreedyVoxelMesher_AdjacentFluidDifferentDepths_SlopesSharedVerticesContinuously()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        // Voxel A at (5, 5, 5) depth 6 (6/7), Voxel B at (6, 5, 5) depth 2 (2/7)
        world.SetVoxel(5, 5, 5, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 6));
        world.SetVoxel(6, 5, 5, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 2));

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.Single(meshes);
        var chunkMesh = meshes[0];

        var verts = chunkMesh.FluidVerticesSpan;
        var normals = chunkMesh.FluidNormalsSpan;

        // Expected shared boundary elevation at X = 6:
        // Average of 6/7 and 2/7 = 4/7
        float expectedSharedY = 5.0f + (4.0f / 7.0f);

        // Find vertices on the top surface at X = 6.0
        int sharedCount = 0;
        for (int i = 0; i < chunkMesh.FluidIndexCount; i += 6)
        {
            int idx0 = chunkMesh.FluidIndicesSpan[i];
            if (normals[idx0].Y > 0.5f)
            {
                for (int v = 0; v < 4; v++)
                {
                    Vector3 pt = verts[idx0 + v];
                    if (Math.Abs(pt.X - 6.0f) < 0.001f)
                    {
                        Assert.InRange(pt.Y, expectedSharedY - 0.001f, expectedSharedY + 0.001f);
                        sharedCount++;
                    }
                }
            }
        }

        Assert.True(sharedCount >= 4, $"Both sloped quads must share identical sloped elevations at boundary (found {sharedCount} matching vertices).");
    }

    [Fact]
    public void GreedyVoxelMesher_SteadyStateRemeshing_AllocatesZeroBytesGC()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        // Fill chunk with fluid film
        for (int x = 0; x < 16; x++)
        for (int z = 0; z < 16; z++)
        {
            chunk.SetVoxel(x, 2, z, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: (byte)((x % 7) + 1)));
        }

        var mesher = new GreedyVoxelMesher();
        var meshData = new ChunkMeshData();

        // Warm up / preallocate internal buffers and compile JIT
        for (int i = 0; i < 50; i++)
        {
            mesher.GenerateMesh(chunk, meshData, chunk);
        }

        // Measure steady-state GC allocations
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int iter = 0; iter < 10; iter++)
        {
            mesher.GenerateMesh(chunk, meshData, chunk);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, gcAfter - gcBefore);
    }
}
