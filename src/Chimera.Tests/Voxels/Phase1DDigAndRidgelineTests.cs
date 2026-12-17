using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Voxels;

[Collection(PerfTestCollection.Name)]
public sealed class Phase1DDigAndRidgelineTests
{
    private readonly ITestOutputHelper _output;

    public Phase1DDigAndRidgelineTests(ITestOutputHelper output) => _output = output;

    private static VoxelWorld CreateFlatGroundWorld(int minX, int maxX, int minY, int topY, int minZ, int maxZ, MaterialId mat)
    {
        var world = new VoxelWorld();
        Voxel solid = Voxel.CreateSolid(mat);
        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= topY; y++)
                {
                    world.SetVoxel(x, y, z, in solid);
                }
            }
        }
        return world;
    }

    private static VoxelWorld Create45DegreeRampWorld(int minX, int maxX, int minZ, int maxZ)
    {
        var world = new VoxelWorld();
        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                int topY = Math.Max(0, x);
                for (int y = 0; y <= topY; y++)
                {
                    MaterialId mat = y == topY ? MaterialId.SoilLoam : MaterialId.RockGranite;
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(mat));
                }
            }
        }
        return world;
    }

    private static bool TrySampleMeshHeightAt(
        IReadOnlyList<ChunkMeshData> meshes,
        float worldX,
        float worldZ,
        float expectedY,
        out float meshY)
    {
        meshY = 0f;
        float bestDist = float.MaxValue;
        bool found = false;

        for (int m = 0; m < meshes.Count; m++)
        {
            ChunkMeshData mesh = meshes[m];
            int cx = mesh.Coord.X * VoxelChunk.SizeX;
            int cy = mesh.Coord.Y * VoxelChunk.SizeY;
            int cz = mesh.Coord.Z * VoxelChunk.SizeZ;

            if (worldX < cx - 0.5f || worldX > cx + VoxelChunk.SizeX + 0.5f ||
                worldZ < cz - 0.5f || worldZ > cz + VoxelChunk.SizeZ + 0.5f)
            {
                continue;
            }

            var verts = mesh.VerticesSpan;
            var indices = mesh.IndicesSpan;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                Vector3 a = verts[indices[i]];
                Vector3 b = verts[indices[i + 1]];
                Vector3 c = verts[indices[i + 2]];

                float ax = cx + a.X, az = cz + a.Z;
                float bx = cx + b.X, bz = cz + b.Z;
                float cxv = cx + c.X, czv = cz + c.Z;

                if (PointInTriangle2D(worldX, worldZ, ax, az, bx, bz, cxv, czv, out float u, out float v, out float w))
                {
                    float y = cy + (u * a.Y + v * b.Y + w * c.Y);
                    float dist = MathF.Abs(y - expectedY);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        meshY = y;
                        found = true;
                    }
                }
            }
        }

        return found;
    }

    private static bool PointInTriangle2D(
        float px, float pz,
        float ax, float az,
        float bx, float bz,
        float cx, float cz,
        out float u, out float v, out float w)
    {
        float v0x = bx - ax, v0z = bz - az;
        float v1x = cx - ax, v1z = cz - az;
        float v2x = px - ax, v2z = pz - az;

        float denom = (v0x * v1z) - (v1x * v0z);
        if (MathF.Abs(denom) < 1e-7f)
        {
            u = v = w = 0f;
            return false;
        }

        float invDenom = 1.0f / denom;
        v = ((v2x * v1z) - (v1x * v2z)) * invDenom;
        w = ((v0x * v2z) - (v2x * v0z)) * invDenom;
        u = 1.0f - v - w;

        const float eps = -1e-4f;
        return u >= eps && v >= eps && w >= eps;
    }

    [Theory]
    [InlineData(MaterialId.SoilLoam)]
    [InlineData(MaterialId.RockGranite)]
    public void DigSingleVoxel_FlatGround_ReachesBelowExcavatedCell_AndSlopesAll8Neighbors(MaterialId groundMat)
    {
        var world = CreateFlatGroundWorld(minX: 8, maxX: 24, minY: 24, topY: 32, minZ: 8, maxZ: 24, groundMat);

        // Undisturbed flat ground corner at y=32 has exact 0.50f density.
        float undisturbed = SmoothVoxelSdfEvaluator.Evaluate27TapCornerDensity(world, 16, 32, 16);
        Assert.InRange(undisturbed, 0.499f, 0.501f);

        // Dig single voxel (16, 32, 16) to Air.
        world.SetVoxel(16, 32, 16, Voxel.Air);

        // Excavated SDF center (16.0, 32.0, 16.0) & inside (16, 32, 16) just above y=32 must be air (< IsoLevel),
        // reaching down into (16, 31, 16) so the dug pit reaches y <= 32.0f.
        float dugCornerDensity = SmoothVoxelSdfEvaluator.SampleDensity(world, null, 16.0f, 32.0f, 16.0f);
        float justAboveBottomDensity = SmoothVoxelSdfEvaluator.SampleDensity(world, null, 16.0f, 32.05f, 16.0f);
        Assert.True(dugCornerDensity < SmoothVoxelSdfEvaluator.IsoLevel,
            $"Dug voxel center density ({dugCornerDensity:F4}) must be < IsoLevel.");
        Assert.True(justAboveBottomDensity < SmoothVoxelSdfEvaluator.IsoLevel,
            $"Density inside excavated cell at y=32.05 ({justAboveBottomDensity:F4}) must be < IsoLevel.");

        Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
            world, null, 16.0f, 16.0f, 29.0f, 35.0f, null, out float pitSdfY, out _));
        Assert.True(pitSdfY <= 32.0f && pitSdfY > 31.0f,
            $"Dug 1-voxel pit SDF surface must reach down into (16, 31, 16) with y <= 32.0f; got {pitSdfY:F4}.");

        // Mesh surface over the dug cell must drop to y <= 32.05f.
        var mesher = new DualContourMesher(stratigraphy: null) { EnableAdaptiveOctreeCollapse = false };
        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.True(TrySampleMeshHeightAt(meshes, 16.0f, 16.0f, pitSdfY, out float pitMeshY),
            "DualContourMesher must produce a surface sample above the dug pit.");
        Assert.True(pitMeshY <= 32.05f && pitMeshY > 31.0f,
            $"DualContourMesher pit surface must reach <= 32.05f; got {pitMeshY:F4}.");

        // Verify all 8 horizontal neighbors (16 +/- 1, 32, 16 +/- 1):
        // - Their own SDF corners remain solid (> 0) and strictly lower than undisturbed 0.50f
        // - Their outer corners remain solid (> 0, >= neighbor density)
        // - Density slopes smoothly inward toward excavated (16, 32, 16)
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;

                int nx = 16 + dx;
                int nz = 16 + dz;
                float neighborDensity = SmoothVoxelSdfEvaluator.Evaluate27TapCornerDensity(world, nx, 32, nz);
                float outerDensity = SmoothVoxelSdfEvaluator.Evaluate27TapCornerDensity(world, 16 + (2 * dx), 32, 16 + (2 * dz));

                Assert.True(neighborDensity > SmoothVoxelSdfEvaluator.IsoLevel,
                    $"Neighbor ({nx}, 32, {nz}) must remain solid; got {neighborDensity:F4}.");
                Assert.True(neighborDensity < 0.50f - 1e-4f,
                    $"Neighbor ({nx}, 32, {nz}) must slope below undisturbed 0.50f; got {neighborDensity:F4}.");
                Assert.True(outerDensity > neighborDensity && outerDensity >= 0.499f,
                    $"Outer corner for neighbor ({nx}, 32, {nz}) must be >= neighbor and ~0.50f (outer={outerDensity:F4}, neighbor={neighborDensity:F4}).");
                Assert.True(neighborDensity > dugCornerDensity,
                    $"Density must slope inward from neighbor ({neighborDensity:F4}) to dug cell ({dugCornerDensity:F4}).");
            }
        }

        _output.WriteLine($"{groundMat}: pitSdfY={pitSdfY:F4}, pitMeshY={pitMeshY:F4}, dugD={dugCornerDensity:F4}");
    }

    [Theory]
    [InlineData(MaterialId.SoilLoam)]
    [InlineData(MaterialId.SoilClay)]
    [InlineData(MaterialId.SoilSand)]
    [InlineData(MaterialId.SoilSilt)]
    public void PlaceSingleLooseVoxel_OnFlatGround_CreatesPeakAbove33(MaterialId looseMat)
    {
        var world = CreateFlatGroundWorld(minX: 8, maxX: 24, minY: 24, topY: 32, minZ: 8, maxZ: 24, MaterialId.SoilLoam);
        world.SetVoxel(16, 33, 16, Voxel.CreateSolid(looseMat));

        float peakDensity = SmoothVoxelSdfEvaluator.SampleDensity(world, null, 16.0f, 33.0f, 16.0f);
        Assert.True(peakDensity > SmoothVoxelSdfEvaluator.IsoLevel,
            $"Single loose {looseMat} voxel at (16, 33, 16) must stay solid in SDF; got {peakDensity:F4}.");
        Assert.True(peakDensity >= SmoothVoxelSdfEvaluator.SolidPeakMinDensity - 1e-5f,
            $"Expected peak density >= {SmoothVoxelSdfEvaluator.SolidPeakMinDensity:F2}; got {peakDensity:F4}.");

        Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
            world, null, 16.0f, 16.0f, 30.0f, 36.0f, null, out float peakSdfY, out _));
        Assert.True(peakSdfY > 33.0f,
            $"Single loose {looseMat} voxel SDF surface must peak above y=33.0f; got {peakSdfY:F4}.");

        var mesher = new DualContourMesher(stratigraphy: null) { EnableAdaptiveOctreeCollapse = false };
        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.True(TrySampleMeshHeightAt(meshes, 16.0f, 16.0f, peakSdfY, out float peakMeshY),
            $"DualContourMesher must emit a surface over placed loose {looseMat} voxel.");
        Assert.True(peakMeshY > 33.0f,
            $"DualContourMesher peak for {looseMat} must reach above y=33.0f (not erased); got {peakMeshY:F4}.");

        _output.WriteLine($"{looseMat}: peakD={peakDensity:F4}, peakSdfY={peakSdfY:F4}, peakMeshY={peakMeshY:F4}");
    }

    [Fact]
    public void PlaceAdjacentLooseVoxels_FormsContinuousRidgeline_And2x2FlatToppedMound()
    {
        // Part A: 2 adjacent loose SoilLoam voxels (16, 33, 16) and (17, 33, 16)
        var ridgeWorld = CreateFlatGroundWorld(minX: 8, maxX: 24, minY: 24, topY: 32, minZ: 8, maxZ: 24, MaterialId.SoilLoam);
        ridgeWorld.SetVoxel(16, 33, 16, Voxel.CreateSolid(MaterialId.SoilLoam));
        ridgeWorld.SetVoxel(17, 33, 16, Voxel.CreateSolid(MaterialId.SoilLoam));

        for (int i = 0; i <= 10; i++)
        {
            float x = 16.0f + (i * 0.1f);
            float d = SmoothVoxelSdfEvaluator.SampleDensity(ridgeWorld, null, x, 33.0f, 16.0f);
            Assert.True(d >= SmoothVoxelSdfEvaluator.IsoLevel,
                $"Ridgeline SDF between (16,33,16) and (17,33,16) must stay >= IsoLevel at x={x:F2}; got {d:F4}.");

            Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                ridgeWorld, null, x, 16.0f, 30.0f, 36.0f, null, out float surfY, out _));
            Assert.True(surfY > 33.0f,
                $"Ridgeline surface height at x={x:F2} must stay > 33.0f; got {surfY:F4}.");
        }

        var mesher = new DualContourMesher(stratigraphy: null) { EnableAdaptiveOctreeCollapse = false };
        var ridgeMeshes = new List<ChunkMeshData>();
        ridgeWorld.RemeshDirty(mesher, ridgeMeshes);
        Assert.True(TrySampleMeshHeightAt(ridgeMeshes, 16.5f, 16.0f, 33.2f, out float ridgeMidMeshY),
            "DualContourMesher must produce continuous ridge geometry at midpoint x=16.5.");
        Assert.True(ridgeMidMeshY > 33.0f,
            $"Ridgeline mesh midpoint height must be > 33.0f (no disconnected pimples); got {ridgeMidMeshY:F4}.");

        // Part B: 2x2 mound patch (16..17, 33, 16..17)
        var moundWorld = CreateFlatGroundWorld(minX: 8, maxX: 24, minY: 24, topY: 32, minZ: 8, maxZ: 24, MaterialId.SoilLoam);
        moundWorld.SetVoxel(16, 33, 16, Voxel.CreateSolid(MaterialId.SoilLoam));
        moundWorld.SetVoxel(17, 33, 16, Voxel.CreateSolid(MaterialId.SoilLoam));
        moundWorld.SetVoxel(16, 33, 17, Voxel.CreateSolid(MaterialId.SoilLoam));
        moundWorld.SetVoxel(17, 33, 17, Voxel.CreateSolid(MaterialId.SoilLoam));

        for (int iz = 0; iz <= 4; iz++)
        {
            for (int ix = 0; ix <= 4; ix++)
            {
                float x = 16.0f + (ix * 0.25f);
                float z = 16.0f + (iz * 0.25f);
                float d = SmoothVoxelSdfEvaluator.SampleDensity(moundWorld, null, x, 33.0f, z);
                Assert.True(d >= SmoothVoxelSdfEvaluator.IsoLevel,
                    $"2x2 mound top SDF must stay >= IsoLevel at ({x:F2}, 33.0, {z:F2}); got {d:F4}.");

                Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                    moundWorld, null, x, z, 30.0f, 36.0f, null, out float moundY, out _));
                Assert.True(moundY > 33.0f,
                    $"2x2 mound surface height at ({x:F2}, {z:F2}) must be > 33.0f; got {moundY:F4}.");
            }
        }

        var moundMeshes = new List<ChunkMeshData>();
        moundWorld.RemeshDirty(mesher, moundMeshes);
        Assert.True(TrySampleMeshHeightAt(moundMeshes, 16.5f, 16.5f, 33.2f, out float moundCenterMeshY));
        Assert.True(moundCenterMeshY > 33.0f,
            $"2x2 mound center mesh height must be > 33.0f; got {moundCenterMeshY:F4}.");

        _output.WriteLine($"ridgeMidMeshY={ridgeMidMeshY:F4}, moundCenterMeshY={moundCenterMeshY:F4}");
    }

    [Fact]
    public void Simd_Scalar_CellCorners_And_ColumnSurface_HaveBitLevelParity()
    {
        // Build flat ground spanning chunk (1, 2, 1) [16..31, 32..47, 16..31] and neighbors.
        var world = CreateFlatGroundWorld(minX: 10, maxX: 38, minY: 22, topY: 32, minZ: 10, maxZ: 38, MaterialId.SoilLoam);

        // Single dug pit inside chunk (1, 2, 1)
        world.SetVoxel(20, 32, 20, Voxel.Air);
        // Single loose mound
        world.SetVoxel(24, 33, 24, Voxel.CreateSolid(MaterialId.SoilClay));
        // Adjacent loose ridge
        world.SetVoxel(27, 33, 24, Voxel.CreateSolid(MaterialId.SoilLoam));
        world.SetVoxel(28, 33, 24, Voxel.CreateSolid(MaterialId.SoilLoam));
        // 2x2 loose mound
        world.SetVoxel(24, 33, 28, Voxel.CreateSolid(MaterialId.SoilSand));
        world.SetVoxel(25, 33, 28, Voxel.CreateSolid(MaterialId.SoilSand));
        world.SetVoxel(24, 33, 29, Voxel.CreateSolid(MaterialId.SoilSand));
        world.SetVoxel(25, 33, 29, Voxel.CreateSolid(MaterialId.SoilSand));

        const int originX = 16;
        const int originY = 32;
        const int originZ = 16;
        const int slabStride = VoxelChunk.SizeX + 4;   // 20
        const int cornerStride = VoxelChunk.SizeX + 2; // 18

        float[] raw = new float[slabStride * slabStride * slabStride];
        float[] tempX = new float[cornerStride * slabStride * slabStride];
        float[] tempXY = new float[cornerStride * cornerStride * slabStride];
        float[] simdCorners = new float[cornerStride * cornerStride * cornerStride];

        for (int lz = -1; lz <= VoxelChunk.SizeZ + 2; lz++)
        {
            for (int ly = -1; ly <= VoxelChunk.SizeY + 2; ly++)
            {
                for (int lx = -1; lx <= VoxelChunk.SizeX + 2; lx++)
                {
                    int idx = (lx + 1) + slabStride * ((ly + 1) + slabStride * (lz + 1));
                    raw[idx] = SmoothVoxelSdfEvaluator.EvaluateRawDensity(world, originX + lx, originY + ly, originZ + lz);
                }
            }
        }

        SmoothVoxelSdfEvaluator.Evaluate27TapDensitySimd(raw, tempX, tempXY, simdCorners);

        // 1. SIMD vs Evaluate27TapCornerDensity across all 18^3 = 5,832 corners
        float maxSimdVsScalar = 0f;
        for (int cz = 0; cz < cornerStride; cz++)
        {
            for (int cy = 0; cy < cornerStride; cy++)
            {
                for (int cx = 0; cx < cornerStride; cx++)
                {
                    float simd = simdCorners[cx + cornerStride * (cy + cornerStride * cz)];
                    float scalar = SmoothVoxelSdfEvaluator.Evaluate27TapCornerDensity(world, originX + cx, originY + cy, originZ + cz);
                    float diff = MathF.Abs(simd - scalar);
                    maxSimdVsScalar = MathF.Max(maxSimdVsScalar, diff);
                    Assert.True(diff <= 1e-5f,
                        $"SIMD vs Scalar mismatch at ({originX + cx},{originY + cy},{originZ + cz}): simd={simd:G9}, scalar={scalar:G9}");
                }
            }
        }

        // 2. EvaluateCellCorners vs SIMD across all 17^3 = 4,913 cells
        Span<float> cellCorners = stackalloc float[8];
        float maxCellVsSimd = 0f;
        for (int cz = 0; cz <= VoxelChunk.SizeZ; cz++)
        {
            for (int cy = 0; cy <= VoxelChunk.SizeY; cy++)
            {
                for (int cx = 0; cx <= VoxelChunk.SizeX; cx++)
                {
                    SmoothVoxelSdfEvaluator.EvaluateCellCorners(world, null, originX + cx, originY + cy, originZ + cz, cellCorners);
                    for (int oz = 0; oz < 2; oz++)
                    {
                        for (int oy = 0; oy < 2; oy++)
                        {
                            for (int ox = 0; ox < 2; ox++)
                            {
                                float cVal = cellCorners[ox + 2 * oy + 4 * oz];
                                float sVal = simdCorners[(cx + ox) + cornerStride * ((cy + oy) + cornerStride * (cz + oz))];
                                float diff = MathF.Abs(cVal - sVal);
                                maxCellVsSimd = MathF.Max(maxCellVsSimd, diff);
                                Assert.True(diff <= 1e-5f,
                                    $"EvaluateCellCorners vs SIMD mismatch at cell ({originX + cx},{originY + cy},{originZ + cz}) corner ({ox},{oy},{oz}): cell={cVal:G9}, simd={sVal:G9}");
                            }
                        }
                    }
                }
            }
        }

        // 3. TryFindSurfaceInColumn parity with SampleDensity / SampleDensityAndNormal / SIMD corners
        (float X, float Z)[] probePoints =
        {
            (20.00f, 20.00f), // dug pit center
            (20.35f, 20.25f), // dug pit wall
            (24.00f, 24.00f), // single mound peak
            (27.50f, 24.00f), // ridge midpoint
            (24.50f, 28.50f), // 2x2 mound center
            (18.25f, 18.75f), // undisturbed flat ground
        };

        float maxColumnDensityResidual = 0f;
        float maxNormalDelta = 0f;
        foreach (var (px, pz) in probePoints)
        {
            Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                world, null, px, pz, 29.0f, 36.0f, null, out float colY, out Vector3 colNorm),
                $"Expected column surface at ({px:F2}, {pz:F2}).");

            SmoothVoxelSdfEvaluator.SampleDensityAndNormal(world, null, px, colY, pz, out float densityAtCol, out Vector3 sampleNorm);
            float residual = MathF.Abs(densityAtCol - SmoothVoxelSdfEvaluator.IsoLevel);
            float normDelta = Vector3.Distance(colNorm, sampleNorm);
            maxColumnDensityResidual = MathF.Max(maxColumnDensityResidual, residual);
            maxNormalDelta = MathF.Max(maxNormalDelta, normDelta);

            Assert.True(residual <= 1e-5f,
                $"TryFindSurfaceInColumn Y={colY:F6} at ({px:F2},{pz:F2}) gave SampleDensity={densityAtCol:G9} != 0.");
            Assert.True(normDelta <= 1e-5f,
                $"TryFindSurfaceInColumn normal {colNorm} != SampleDensityAndNormal {sampleNorm} at ({px:F2},{pz:F2}).");
        }

        _output.WriteLine($"maxSimdVsScalar={maxSimdVsScalar:E2}, maxCellVsSimd={maxCellVsSimd:E2}, maxColResidual={maxColumnDensityResidual:E2}, maxNormDelta={maxNormalDelta:E2}");
    }

    [Fact]
    public void Phase1DEvaluators_ZeroSteadyStateGc_And_45DegreeRampPreserved()
    {
        // Part A: 0-byte steady-state GC allocation across all Phase 1D SDF evaluators
        var world = CreateFlatGroundWorld(minX: 8, maxX: 30, minY: 20, topY: 32, minZ: 8, maxZ: 30, MaterialId.SoilLoam);
        world.SetVoxel(16, 32, 16, Voxel.Air);
        world.SetVoxel(20, 33, 20, Voxel.CreateSolid(MaterialId.SoilClay));

        const int slabStride = VoxelChunk.SizeX + 4;
        const int cornerStride = VoxelChunk.SizeX + 2;
        float[] raw = new float[slabStride * slabStride * slabStride];
        float[] tempX = new float[cornerStride * slabStride * slabStride];
        float[] tempXY = new float[cornerStride * cornerStride * slabStride];
        float[] cornerDensities = new float[cornerStride * cornerStride * cornerStride];
        for (int i = 0; i < raw.Length; i++)
        {
            raw[i] = (i % 3 == 0) ? -1.0f : 1.0f;
        }
        Span<float> corners8 = stackalloc float[8];

        // JIT warmup
        for (int w = 0; w < 32; w++)
        {
            SmoothVoxelSdfEvaluator.Evaluate27TapDensitySimd(raw, tempX, tempXY, cornerDensities);
            _ = SmoothVoxelSdfEvaluator.SampleDensity(world, null, 16.0f, 32.05f, 16.0f);
            _ = SmoothVoxelSdfEvaluator.EvaluateCornerDensity(world, null, 20, 33, 20);
            SmoothVoxelSdfEvaluator.EvaluateCellCorners(world, null, 16, 32, 16, corners8);
            _ = SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(world, null, 16.0f, 16.0f, 29.0f, 35.0f, null, out _, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        float sink = 0f;
        for (int i = 0; i < 200; i++)
        {
            SmoothVoxelSdfEvaluator.Evaluate27TapDensitySimd(raw, tempX, tempXY, cornerDensities);
            sink += cornerDensities[0];
            sink += SmoothVoxelSdfEvaluator.SampleDensity(world, null, 16.0f, 32.05f, 16.0f);
            sink += SmoothVoxelSdfEvaluator.EvaluateCornerDensity(world, null, 20, 33, 20);
            SmoothVoxelSdfEvaluator.EvaluateCellCorners(world, null, 16, 32, 16, corners8);
            sink += corners8[0];
            if (SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(world, null, 20.0f, 20.0f, 29.0f, 35.0f, null, out float sy, out _))
            {
                sink += sy;
            }
        }

        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        Assert.Equal(0L, allocDelta);
        Assert.True(float.IsFinite(sink));

        // Part B: 45-degree ramp preservation (no stair-step flattening)
        var rampWorld = Create45DegreeRampWorld(minX: 2, maxX: 26, minZ: 4, maxZ: 20);
        var mesher = new DualContourMesher(stratigraphy: null) { EnableAdaptiveOctreeCollapse = false };
        var meshes = new List<ChunkMeshData>();
        rampWorld.RemeshDirty(mesher, meshes);

        float[] rampXs = { 10.25f, 10.50f, 10.75f, 11.25f, 11.50f, 11.75f };
        float prevSdfY = float.MinValue;
        float prevMeshY = float.MinValue;
        var heroHalf = new Vector3(0.29f, 0.775f, 0.29f);

        foreach (float rx in rampXs)
        {
            const float rz = 12.50f;
            Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                rampWorld, null, rx, rz, 4.0f, 20.0f, null, out float sdfY, out Vector3 sdfNormal));

            Assert.True(sdfY > prevSdfY + 0.15f,
                $"45-deg ramp SDF must rise smoothly without stair-step flattening (x={rx:F2}, prevY={prevSdfY:F4}, sdfY={sdfY:F4}).");
            Assert.True(sdfNormal.X < -0.45f && sdfNormal.Y > 0.45f,
                $"45-deg ramp normal must stay tilted (~45 deg), got {sdfNormal} at x={rx:F2}.");
            prevSdfY = sdfY;

            Assert.True(TrySampleMeshHeightAt(meshes, rx, rz, sdfY, out float meshY),
                $"Expected ramp mesh surface at x={rx:F2}, z={rz:F2}.");
            Assert.True(MathF.Abs(meshY - sdfY) < 0.08f,
                $"45-deg ramp mesh ({meshY:F4}) must match SmoothSDF ({sdfY:F4}) within 8cm at x={rx:F2}.");
            Assert.True(meshY > prevMeshY + 0.15f,
                $"45-deg ramp mesh must rise smoothly without stair-step flattening (x={rx:F2}, prevMeshY={prevMeshY:F4}, meshY={meshY:F4}).");
            prevMeshY = meshY;
        }

        // Collider parity on the 45-degree ramp
        Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
            rampWorld, null, 11.35f, 12.50f, 4.0f, 20.0f, null, out float targetSdfY, out _));
        var body = new KinematicBodyState(new Vector3(11.35f, targetSdfY + 1.5f, 12.50f), heroHalf);
        for (int t = 0; t < 120; t++)
        {
            AabbVoxelCollider.Step(rampWorld, ref body, KinematicInput.Idle, stratigraphy: null);
        }
        Assert.True(body.IsGrounded);
        Assert.True(MathF.Abs(body.Position.Y - targetSdfY) < 0.005f,
            $"45-deg ramp collider resting Y ({body.Position.Y:F4}) must match SmoothSDF ({targetSdfY:F4}) within 5mm.");

        _output.WriteLine($"allocDelta={allocDelta}B, rampEndSdfY={prevSdfY:F4}, rampEndMeshY={prevMeshY:F4}");
    }
}
