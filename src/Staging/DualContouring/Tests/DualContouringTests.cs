using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Staging.DualContouring.Tests;

public sealed class DualContouringTests
{
    [Fact]
    public unsafe void DualContourVertex_StructLayout_Is40BytesBlittable()
    {
        Assert.Equal(40, sizeof(DualContourVertex));
        Assert.Equal(40, Marshal.SizeOf<DualContourVertex>());
    }

    [Fact]
    public void QefSolver_FlatSurface_ConvergesToCentroid()
    {
        // 4 points on a horizontal plane Y = 2.0 with upward normal (0, 1, 0)
        Span<Vector3> points = stackalloc Vector3[]
        {
            new(2.2f, 2.0f, 2.2f),
            new(2.8f, 2.0f, 2.2f),
            new(2.2f, 2.0f, 2.8f),
            new(2.8f, 2.0f, 2.8f)
        };

        Span<Vector3> normals = stackalloc Vector3[]
        {
            Vector3.UnitY,
            Vector3.UnitY,
            Vector3.UnitY,
            Vector3.UnitY
        };

        Vector3 cellMin = new(2.0f, 1.5f, 2.0f);
        Vector3 result = QefSolver.Solve(points, normals, 4, cellMin, cellSize: 1.0f);

        // Optimal Y must be exactly on the plane Y = 2.0
        Assert.Equal(2.0f, result.Y, precision: 2);
        // X and Z should be centered at the mass centroid (2.5, 2.5)
        Assert.Equal(2.5f, result.X, precision: 2);
        Assert.Equal(2.5f, result.Z, precision: 2);
    }

    [Fact]
    public void QefSolver_SharpCorner_PreservesExactIntersection()
    {
        // 3 orthogonal plane constraints intersecting at (3.5, 3.5, 3.5)
        // Plane 1: X = 3.5, normal (1, 0, 0)
        // Plane 2: Y = 3.5, normal (0, 1, 0)
        // Plane 3: Z = 3.5, normal (0, 0, 1)
        Span<Vector3> points = stackalloc Vector3[]
        {
            new(3.5f, 3.2f, 3.8f),
            new(3.1f, 3.5f, 3.3f),
            new(3.7f, 3.9f, 3.5f)
        };

        Span<Vector3> normals = stackalloc Vector3[]
        {
            Vector3.UnitX,
            Vector3.UnitY,
            Vector3.UnitZ
        };

        Vector3 cellMin = new(3.0f, 3.0f, 3.0f);
        Vector3 corner = QefSolver.Solve(points, normals, 3, cellMin, cellSize: 1.0f);

        // QEF must converge directly to the sharp feature intersection (3.5, 3.5, 3.5)
        Assert.Equal(3.5f, corner.X, precision: 1);
        Assert.Equal(3.5f, corner.Y, precision: 1);
        Assert.Equal(3.5f, corner.Z, precision: 1);
    }

    [Fact]
    public void EvaluateDensity_ModulatesWithStrainAndFluid()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));

        // Air voxel
        chunk.SetVoxel(1, 1, 1, Voxel.Air);
        float airDensity = DualContourMesher.EvaluateDensity(chunk, 1, 1, 1);
        Assert.True(airDensity < 0.0f, "Air must have negative density");

        // Solid rock voxel
        chunk.SetVoxel(2, 2, 2, new Voxel(MaterialId.RockGranite));
        float solidDensity = DualContourMesher.EvaluateDensity(chunk, 2, 2, 2);
        Assert.True(solidDensity > 0.0f, "Solid rock must have positive density");

        // Damaged rock with plastic strain
        var strainedSliders = new VoxelSliderVector(0f, 0f, 0f, strain01: 0.8f);
        chunk.SetVoxel(3, 3, 3, new Voxel(MaterialId.RockGranite, sliders: strainedSliders));
        float strainedDensity = DualContourMesher.EvaluateDensity(chunk, 3, 3, 3);
        Assert.True(strainedDensity < solidDensity, "Plastic strain must reduce density");

        // Fluid voxel (half depth = 128)
        chunk.SetVoxel(4, 4, 4, new Voxel(
            MaterialId.LiquidWater,
            flags: VoxelFlags.Fluid,
            fluidVolume: 128));
        float fluidDensity = DualContourMesher.EvaluateDensity(chunk, 4, 4, 4);
        Assert.True(fluidDensity < 0.0f && fluidDensity > -1.0f, "Partial fluid must be fractional");
    }

    [Fact]
    public void DualContourMesher_GeneratesValidMeshFromSolidBlock()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));

        // Fill a 4x4x4 solid block inside a 16x16x16 chunk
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

        var mesher = new DualContourMesher();
        var mesh = mesher.GenerateMesh(chunk);

        Assert.True(mesh.VertexCount > 0, "Dual contouring must generate vertices");
        Assert.True(mesh.IndexCount > 0, "Dual contouring must generate indices");
        Assert.Equal(0, mesh.IndexCount % 3); // Triangles must be multiples of 3

        // Verify all generated vertices carry the RockGranite material identity
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            Assert.Equal((ushort)MaterialId.RockGranite, mesh.VertexSpan[i].MaterialId);
        }
    }
}
