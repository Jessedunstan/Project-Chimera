using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests;

public sealed class DualContourHybridMesherTests
{
    [Fact]
    public void QefSolver_OrthogonalNormals_SolvesExact90DegreeCorner()
    {
        // 3 orthogonal intersection planes meeting at exact corner (0.7f, 0.7f, 0.7f)
        Vector3 targetCorner = new(0.7f, 0.7f, 0.7f);
        Vector3[] points = new Vector3[]
        {
            new(0.7f, 0.5f, 0.5f), // Plane x = 0.7 (normal = 1, 0, 0)
            new(0.5f, 0.7f, 0.5f), // Plane y = 0.7 (normal = 0, 1, 0)
            new(0.5f, 0.5f, 0.7f)  // Plane z = 0.7 (normal = 0, 0, 1)
        };

        Vector3[] normals = new Vector3[]
        {
            new(1.0f, 0.0f, 0.0f),
            new(0.0f, 1.0f, 0.0f),
            new(0.0f, 0.0f, 1.0f)
        };

        Vector3 cellMin = new(0f, 0f, 0f);

        // Architectural mode: lambda = 0.0001f enables exact right-angle intersection recovery
        Vector3 solvedArch = QefSolver.Solve(points, normals, 3, cellMin, cellSize: 1.0f, isArchitectural: true);

        // Damped organic mode: lambda = 0.005f biases solution toward mass centroid
        Vector3 solvedOrganic = QefSolver.Solve(points, normals, 3, cellMin, cellSize: 1.0f, isArchitectural: false);

        // Verify architectural mode achieves precision within 0.002
        Assert.True(MathF.Abs(solvedArch.X - targetCorner.X) < 0.002f, $"Arch X: {solvedArch.X} vs target {targetCorner.X}");
        Assert.True(MathF.Abs(solvedArch.Y - targetCorner.Y) < 0.002f, $"Arch Y: {solvedArch.Y} vs target {targetCorner.Y}");
        Assert.True(MathF.Abs(solvedArch.Z - targetCorner.Z) < 0.002f, $"Arch Z: {solvedArch.Z} vs target {targetCorner.Z}");

        // Organic mode should be more biased towards centroid (0.566, 0.566, 0.566)
        float distArch = Vector3.Distance(solvedArch, targetCorner);
        float distOrganic = Vector3.Distance(solvedOrganic, targetCorner);
        Assert.True(distArch < distOrganic, "Architectural mode must be closer to sharp corner than organic damped mode");
    }

    [Fact]
    public void DualContourMesher_ZeroAllocation_AcrossContinuousRemeshing()
    {
        var mesher = new DualContourMesher();
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var meshData = new ChunkMeshData(8192, 16384);

        // Create an organic terrain hill with worked granite masonry foundation
        for (int z = 2; z < 14; z++)
        {
            for (int y = 0; y < 8; y++)
            {
                for (int x = 2; x < 14; x++)
                {
                    MaterialId mat = (y < 4) ? MaterialId.RockGranite : MaterialId.SoilLoam;
                    chunk.SetVoxel(x, y, z, new Voxel(mat));
                }
            }
        }

        // Warm up internal vertex and index buffers
        mesher.GenerateMesh(chunk, meshData);
        Assert.True(meshData.VertexCount > 0);
        Assert.True(meshData.IndexCount > 0);

        // Measure steady-state allocations across 5,000 continuous remesh calls
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 5000; i++)
        {
            mesher.GenerateMesh(chunk, meshData);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        long allocated = gcAfter - gcBefore;
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void DualContourMesher_BoundarySeams_StitchesWatertightWithNeighborhood()
    {
        var mesher = new DualContourMesher();

        // Two adjacent chunks along X: chunkA at (0, 0, 0) and chunkB at (1, 0, 0)
        var chunkA = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var chunkB = new VoxelChunk(new ChunkCoord(1, 0, 0));

        // Continuous stone slab across the chunk boundary at x=15 (A) and x=0 (B)
        for (int z = 4; z < 12; z++)
        {
            for (int y = 0; y < 6; y++)
            {
                for (int x = 12; x < 16; x++)
                {
                    chunkA.SetVoxel(x, y, z, new Voxel(MaterialId.RockGranite));
                }
                for (int x = 0; x < 4; x++)
                {
                    chunkB.SetVoxel(x, y, z, new Voxel(MaterialId.RockGranite));
                }
            }
        }

        var neighborhoodA = new ChunkNeighborhood(chunkA, neighborPosX: chunkB);
        var neighborhoodB = new ChunkNeighborhood(chunkB, neighborNegX: chunkA);

        var meshA = new ChunkMeshData();
        var meshB = new ChunkMeshData();

        mesher.GenerateMesh(chunkA, meshA, neighborhoodA);
        mesher.GenerateMesh(chunkB, meshB, neighborhoodB);

        // Verify Chunk A produces vertices reaching boundary x >= 15
        bool chunkAHasBoundaryVertices = false;
        for (int i = 0; i < meshA.VertexCount; i++)
        {
            if (meshA.VerticesSpan[i].X >= 15.0f)
            {
                chunkAHasBoundaryVertices = true;
                break;
            }
        }

        // Verify Chunk B produces vertices starting at boundary x <= 1
        bool chunkBHasBoundaryVertices = false;
        for (int i = 0; i < meshB.VertexCount; i++)
        {
            if (meshB.VerticesSpan[i].X <= 1.0f)
            {
                chunkBHasBoundaryVertices = true;
                break;
            }
        }

        Assert.True(chunkAHasBoundaryVertices, "Chunk A must emit vertices at the +X chunk seam");
        Assert.True(chunkBHasBoundaryVertices, "Chunk B must emit vertices at the -X chunk seam");
    }

    [Fact]
    public void DualContourMesher_IsArchitectural_IdentifiesWorkedStoneAndTimber()
    {
        Assert.True(DualContourMesher.IsArchitectural(MaterialId.RockGranite));
        Assert.True(DualContourMesher.IsArchitectural(MaterialId.RockBasalt));
        Assert.True(DualContourMesher.IsArchitectural(MaterialId.RockLimestone));
        Assert.True(DualContourMesher.IsArchitectural(MaterialId.WoodOak));
        Assert.True(DualContourMesher.IsArchitectural(MaterialId.MetalIron));

        Assert.False(DualContourMesher.IsArchitectural(MaterialId.None));
        Assert.False(DualContourMesher.IsArchitectural(MaterialId.SoilLoam));
        Assert.False(DualContourMesher.IsArchitectural(MaterialId.SoilSand));
        Assert.False(DualContourMesher.IsArchitectural(MaterialId.SoilClay));
    }

    [Fact]
    public void DualContourMesher_CleavageFacets_SnapsGraniteToOrthogonalPlanes()
    {
        // Granite near-vertical normal (0.1, 0.9, 0.1) should snap to vertical (0, 1, 0)
        Vector3 rawNormal = Vector3.Normalize(new Vector3(0.1f, 0.95f, 0.1f));
        Vector3 snapped = DualContourMesher.QuantizeToCleavageFacet(rawNormal, MaterialId.RockGranite);
        Assert.Equal(new Vector3(0f, 1f, 0f), snapped);

        // Soil normal should remain smooth continuous without quantization
        Vector3 soilSnapped = DualContourMesher.QuantizeToCleavageFacet(rawNormal, MaterialId.SoilLoam);
        Assert.Equal(rawNormal, soilSnapped);
    }
}
