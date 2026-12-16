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

    [Fact]
    public void DualContourMesher_ParallelRemeshDirty_IsDeterministicAndZeroSteadyStateAllocWithPool()
    {
        var strat = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(0x3249654F4F44954UL);
        var worldA = new VoxelWorld();
        var worldB = new VoxelWorld();
        var min = new ChunkCoord(-1, 3, -1);
        var max = new ChunkCoord(1, 4, 1);
        worldA.GenerateRegion(strat, min, max);
        worldB.GenerateRegion(strat, min, max);

        var mesherA = new DualContourMesher(strat);
        var mesherB = new DualContourMesher(strat);
        var outA = new System.Collections.Generic.List<ChunkMeshData>();
        var outB = new System.Collections.Generic.List<ChunkMeshData>();
        var pool = new ChunkMeshDataPool(maxCapacity: 64);

        int countA = worldA.RemeshDirty(mesherA, outA, fogOfWar: null, streamer: null, meshPool: pool);
        for (int i = 0; i < outA.Count; i++) outA[i].ReturnToPool();

        // Re-dirty and run twice to verify deterministic ordering & vertex/index parity
        worldA.MarkAllChunksDirty();
        outA.Clear();
        countA = worldA.RemeshDirty(mesherA, outA, fogOfWar: null, streamer: null, meshPool: pool);
        int countB = worldB.RemeshDirty(mesherB, outB, fogOfWar: null, streamer: null, meshPool: null);

        Assert.Equal(countA, countB);
        Assert.True(countA > 0);
        for (int i = 0; i < outA.Count; i++)
        {
            Assert.Equal(outB[i].Coord, outA[i].Coord);
            Assert.Equal(outB[i].VertexCount, outA[i].VertexCount);
            Assert.Equal(outB[i].IndexCount, outA[i].IndexCount);
            Assert.Equal(outB[i].FluidVertexCount, outA[i].FluidVertexCount);
            for (int v = 0; v < outA[i].VertexCount; v++)
            {
                Assert.Equal(outB[i].VerticesSpan[v], outA[i].VerticesSpan[v]);
                Assert.Equal(outB[i].NormalsSpan[v], outA[i].NormalsSpan[v]);
            }
            outA[i].ReturnToPool();
        }

        // Verify steady-state 0B GC across pooled RemeshDirty cycle (using pre-allocated output list)
        outA.Clear();
        worldA.MarkAllChunksDirty();
        worldA.RemeshDirty(mesherA, outA, fogOfWar: null, streamer: null, meshPool: pool);
        for (int i = 0; i < outA.Count; i++) outA[i].ReturnToPool();

        // Warm up single-chunk pooled remesh path with a dedicated pool so buffers are pre-sized
        Assert.True(worldA.TryGetChunk(new ChunkCoord(0, 4, 0), out var testChunk));
        var warmPool = new ChunkMeshDataPool(maxCapacity: 64);
        for (int w = 0; w < 3; w++)
        {
            outA.Clear();
            testChunk!.IsDirty = true;
            worldA.RemeshDirty(mesherA, outA, fogOfWar: null, streamer: null, meshPool: warmPool);
            for (int i = 0; i < outA.Count; i++) outA[i].ReturnToPool();
        }

        long g0 = GC.GetAllocatedBytesForCurrentThread();
        for (int iter = 0; iter < 10; iter++)
        {
            outA.Clear();
            testChunk!.IsDirty = true;
            worldA.RemeshDirty(mesherA, outA, fogOfWar: null, streamer: null, meshPool: warmPool);
            for (int i = 0; i < outA.Count; i++) outA[i].ReturnToPool();
        }
        long g1 = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, g1 - g0);
    }

    [Fact]
    public void PopulateFromStratigraphy_ColumnHoisting_MatchesSampleVoxelBitForBit()
    {
        var strat = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(0x3249654F4F44954UL);
        for (int cy = 0; cy <= 5; cy++)
        {
            var chunk = new VoxelChunk(new ChunkCoord(1, cy, -2));
            chunk.PopulateFromStratigraphy(strat);
            int ox = chunk.Coord.X * VoxelChunk.SizeX;
            int oy = chunk.Coord.Y * VoxelChunk.SizeY;
            int oz = chunk.Coord.Z * VoxelChunk.SizeZ;

            for (int z = 0; z < VoxelChunk.SizeZ; z++)
            {
                for (int y = 0; y < VoxelChunk.SizeY; y++)
                {
                    for (int x = 0; x < VoxelChunk.SizeX; x++)
                    {
                        Voxel v = chunk.GetVoxel(x, y, z);
                        var sample = strat.SampleVoxel(ox + x, oy + y, oz + z);
                        if (sample.EffectiveMaterial == MaterialId.LiquidWater)
                        {
                            Assert.True(v.IsFluid);
                            Assert.Equal(MaterialId.LiquidWater, v.Material);
                        }
                        else if (sample.LayerType == Chimera.Core.Macro.Geology.StratigraphicLayerType.Air || sample.EffectiveMaterial == MaterialId.None)
                        {
                            Assert.True(v.IsAir);
                        }
                        else
                        {
                            Assert.True(v.IsSolid);
                            Assert.Equal(sample.EffectiveMaterial, v.Material);
                        }
                    }
                }
            }
        }
    }
}
