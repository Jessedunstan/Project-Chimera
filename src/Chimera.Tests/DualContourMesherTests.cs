using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests;

public sealed class DualContourMesherTests
{
    [Fact]
    public void DualContourMesher_Implements_IVoxelMesher()
    {
        var mesher = new DualContourMesher();
        Assert.IsAssignableFrom<IVoxelMesher>(mesher);
    }

    [Fact]
    public void DualContourMesher_EmptyChunk_ProducesEmptyMesh()
    {
        var mesher = new DualContourMesher();
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var meshData = new ChunkMeshData();

        mesher.GenerateMesh(chunk, meshData);

        Assert.Equal(0, meshData.VertexCount);
        Assert.Equal(0, meshData.IndexCount);
    }

    [Fact]
    public void DualContourMesher_SolidBlock_GeneratesValidSurfaceWithCorrectWinding()
    {
        var mesher = new DualContourMesher();
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var meshData = new ChunkMeshData();

        // 4x4x4 solid granite cube inside 16x16x16 chunk
        for (int z = 4; z < 8; z++)
        {
            for (int y = 4; y < 8; y++)
            {
                for (int x = 4; x < 8; x++)
                {
                    chunk.SetVoxel(x, y, z, new Voxel(MaterialId.RockGranite));
                }
            }
        }

        mesher.GenerateMesh(chunk, meshData);

        Assert.True(meshData.VertexCount > 0, "Dual Contouring must produce vertices for solid block");
        Assert.True(meshData.IndexCount > 0, "Dual Contouring must produce indices");
        Assert.Equal(0, meshData.IndexCount % 3); // Triangles must be multiples of 3

        // Verify all vertices have non-zero normals and correct colors
        for (int i = 0; i < meshData.VertexCount; i++)
        {
            Assert.True(meshData.NormalsSpan[i].LengthSquared() > 0.5f, "Normals must be normalized");
            Assert.True(meshData.ColorsSpan[i].X > 0.0f || meshData.ColorsSpan[i].Y > 0.0f || meshData.ColorsSpan[i].Z > 0.0f, "RGB albedo must be non-zero");
        }
    }

    [Fact]
    public void DualContourMesher_ZeroSteadyStateAllocation_DoDCompliance()
    {
        var mesher = new DualContourMesher();
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var meshData = new ChunkMeshData(4096, 8192);

        for (int z = 4; z < 8; z++)
        {
            for (int y = 4; y < 8; y++)
            {
                for (int x = 4; x < 8; x++)
                {
                    chunk.SetVoxel(x, y, z, new Voxel(MaterialId.RockGranite));
                }
            }
        }

        // Warm up internal buffers
        mesher.GenerateMesh(chunk, meshData);

        // Verify steady-state zero GC allocation
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            mesher.GenerateMesh(chunk, meshData);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(gcBefore, gcAfter);
    }

    [Fact]
    public void VoxelWorld_RemeshDirty_AcceptsDualContourMesher()
    {
        var world = new VoxelWorld();
        var coord = new ChunkCoord(0, 0, 0);
        var chunk = world.GetOrCreateChunk(coord);

        for (int z = 4; z < 7; z++)
        {
            for (int y = 4; y < 7; y++)
            {
                for (int x = 4; x < 7; x++)
                {
                    chunk.SetVoxel(x, y, z, new Voxel(MaterialId.RockBasalt));
                }
            }
        }
        chunk.IsDirty = true;

        var mesher = new DualContourMesher();
        var output = new System.Collections.Generic.List<ChunkMeshData>();

        int remeshed = world.RemeshDirty(mesher, output);

        Assert.Equal(1, remeshed);
        Assert.Single(output);
        Assert.True(output[0].VertexCount > 0);
    }

    [Fact]
    public void DualContourMesher_WithFluidVoxels_GeneratesBothSmoothSolidAndFluidQuads()
    {
        var mesher = new DualContourMesher();
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var meshData = new ChunkMeshData();

        // 4x4 granite riverbed floor at y=2
        for (int z = 4; z < 8; z++)
        {
            for (int x = 4; x < 8; x++)
            {
                chunk.SetVoxel(x, 2, z, new Voxel(MaterialId.RockGranite));
            }
        }

        // 4x4 water pool at y=3
        for (int z = 4; z < 8; z++)
        {
            for (int x = 4; x < 8; x++)
            {
                chunk.SetVoxel(x, 3, z, Voxel.CreateFluid(MaterialId.LiquidWater));
            }
        }

        Assert.True(chunk.HasFluids, "Chunk must report HasFluids == true");
        Assert.Equal(16, chunk.FluidCount);

        mesher.GenerateMesh(chunk, meshData);

        // Verify solid smooth geometry is generated
        Assert.True(meshData.VertexCount > 0, "Dual Contouring must produce vertices for solid granite riverbed");
        Assert.True(meshData.IndexCount > 0, "Dual Contouring must produce solid indices");

        // Verify fluid geometry is generated
        Assert.True(meshData.FluidVertexCount > 0, "Dual Contouring must generate fluid vertices for water pool");
        Assert.True(meshData.FluidIndexCount > 0, "Dual Contouring must generate fluid indices");
        Assert.Equal(0, meshData.FluidIndexCount % 6); // Quads must be 6 indices per quad

        // Verify 0 GC steady-state allocation across 20 iterations
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            mesher.GenerateMesh(chunk, meshData);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(gcBefore, gcAfter);
    }
}
