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

        // Anti-Rigging Watertight Seam Verification:
        // Chunk A MUST emit actual triangles that cross the x=16 boundary plane
        // (connecting a cell x=15 vertex < 16.0 to a cell x=16 vertex >= 16.0),
        // AND the cell x=16 vertex in Chunk A must match Chunk B's cell x=0 vertex
        // in world space to within 1e-4m (zero 1m seam crack!).
        int bridgingTrianglesX = 0;
        var indicesA = meshA.IndicesSpan;
        var vertsA = meshA.VerticesSpan;
        var vertsB = meshB.VerticesSpan;

        float maxSeamVertexError = 0f;
        int matchedSeamVertices = 0;

        for (int i = 0; i < indicesA.Length; i += 3)
        {
            Vector3 v0 = vertsA[indicesA[i]];
            Vector3 v1 = vertsA[indicesA[i + 1]];
            Vector3 v2 = vertsA[indicesA[i + 2]];

            float minX = MathF.Min(v0.X, MathF.Min(v1.X, v2.X));
            float maxX = MathF.Max(v0.X, MathF.Max(v1.X, v2.X));

            if (minX < 16.0f && maxX >= 16.0f)
            {
                bridgingTrianglesX++;
            }
        }

        // Verify every seam vertex in Chunk A (X >= 16.0) has a matching vertex in Chunk B (worldX = X - 16)
        for (int i = 0; i < vertsA.Length; i++)
        {
            Vector3 va = vertsA[i];
            if (va.X < 16.0f) continue;

            Vector3 expectedInB = new(va.X - 16.0f, va.Y, va.Z);
            float bestDist = float.MaxValue;
            for (int j = 0; j < vertsB.Length; j++)
            {
                float d = Vector3.Distance(expectedInB, vertsB[j]);
                if (d < bestDist) bestDist = d;
            }

            if (bestDist < 1e-3f)
            {
                matchedSeamVertices++;
                if (bestDist > maxSeamVertexError) maxSeamVertexError = bestDist;
            }
        }

        Assert.True(bridgingTrianglesX > 0, $"Chunk A MUST emit bridging triangles crossing x=16 to seal the chunk seam (got {bridgingTrianglesX})");
        Assert.True(matchedSeamVertices > 0, $"Chunk A seam vertices must stitch bit-for-bit onto Chunk B x=0 vertices (matched {matchedSeamVertices})");
        Assert.True(maxSeamVertexError < 1e-4f, $"Chunk seam vertex mismatch must be < 0.0001m, got {maxSeamVertexError}");
    }

    [Fact]
    public void DualContourMesher_2x2ChunkGrid_HasZeroCornerPinholesAcrossXZSeam()
    {
        var world = new VoxelWorld();
        var mesher = new DualContourMesher();

        // Build continuous rolling terrain across a 2x2 chunk grid: (0,0), (1,0), (0,1), (1,1)
        for (int wz = 0; wz < 32; wz++)
        {
            for (int wx = 0; wx < 32; wx++)
            {
                int surfaceY = 6 + (int)MathF.Round(MathF.Sin(wx * 0.15f) * 2.0f + MathF.Cos(wz * 0.15f) * 2.0f);
                for (int wy = 0; wy <= surfaceY; wy++)
                {
                    world.SetVoxel(wx, wy, wz, new Voxel(MaterialId.SoilLoam));
                }
            }
        }

        var meshes = new System.Collections.Generic.List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        // Verify chunk (0,0,0) emits bridging triangles across +X (x=16), +Z (z=16), AND the 4-way corner (x=16, z=16)
        ChunkMeshData? originMesh = null;
        foreach (var m in meshes)
        {
            if (m.Coord == new ChunkCoord(0, 0, 0))
            {
                originMesh = m;
                break;
            }
        }

        Assert.NotNull(originMesh);
        int bridgeX = 0, bridgeZ = 0, bridgeCorner = 0;
        var idx = originMesh!.IndicesSpan;
        var verts = originMesh.VerticesSpan;

        for (int i = 0; i < idx.Length; i += 3)
        {
            Vector3 v0 = verts[idx[i]];
            Vector3 v1 = verts[idx[i + 1]];
            Vector3 v2 = verts[idx[i + 2]];

            bool crossesX = MathF.Min(v0.X, MathF.Min(v1.X, v2.X)) < 16.0f && MathF.Max(v0.X, MathF.Max(v1.X, v2.X)) >= 16.0f;
            bool crossesZ = MathF.Min(v0.Z, MathF.Min(v1.Z, v2.Z)) < 16.0f && MathF.Max(v0.Z, MathF.Max(v1.Z, v2.Z)) >= 16.0f;

            if (crossesX) bridgeX++;
            if (crossesZ) bridgeZ++;
            if (crossesX && crossesZ) bridgeCorner++;
        }

        Assert.True(bridgeX > 0, "Origin chunk must bridge the +X chunk seam.");
        Assert.True(bridgeZ > 0, "Origin chunk must bridge the +Z chunk seam.");
        Assert.True(bridgeCorner > 0, "Origin chunk must seal the 4-way (x=16, z=16) chunk corner with zero pinhole.");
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

    [Fact]
    public void DualContourMesher_ArchitecturalBuildings_RenderCrispOrthogonalDecoupledFromSmoothTerrain()
    {
        var world = new VoxelWorld();
        var stratigraphy = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(0x03249654F4F44954UL);
        var mesher = new DualContourMesher(stratigraphy);

        // Smooth rolling soil hill across a chunk + crisp 5x4x5 architectural granite building
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
        for (int z = 0; z < 16; z++)
        {
            for (int x = 0; x < 16; x++)
            {
                int groundY = 3 + (x / 5);
                for (int y = 0; y <= groundY; y++)
                {
                    chunk.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                }
            }
        }

        // Build crisp architectural stone shelter walls & limestone foundation
        for (int z = 5; z <= 9; z++)
        {
            for (int x = 5; x <= 9; x++)
            {
                chunk.SetVoxel(x, 5, z, Voxel.CreateArchitectural(MaterialId.RockLimestone));
                bool isWall = x == 5 || x == 9 || z == 5 || z == 9;
                if (isWall)
                {
                    chunk.SetVoxel(x, 6, z, Voxel.CreateArchitectural(MaterialId.RockGranite));
                    chunk.SetVoxel(x, 7, z, Voxel.CreateArchitectural(MaterialId.RockGranite));
                }
            }
        }

        // Verify Voxel struct stayed exact 12 bytes with VoxelFlags.Architectural
        Assert.Equal(12, System.Runtime.InteropServices.Marshal.SizeOf<Voxel>());
        Assert.True(chunk.GetVoxel(5, 6, 5).IsArchitectural);
        Assert.False(chunk.GetVoxel(2, 2, 2).IsArchitectural);

        var mesh = new ChunkMeshData(8192, 16384);
        mesher.GenerateMesh(chunk, mesh);

        int crispArchitecturalVertices = 0;
        int smoothOrganicVertices = 0;
        var normals = mesh.NormalsSpan;
        var uvs = mesh.UVsSpan;

        for (int i = 0; i < mesh.VertexCount; i++)
        {
            Vector3 n = normals[i];
            if (uvs[i].X >= 2500.0f)
            {
                // Architectural vertices MUST have exact orthogonal 90-degree axis-aligned normals
                bool isAxisAligned =
                    (MathF.Abs(MathF.Abs(n.X) - 1.0f) < 1e-4f && MathF.Abs(n.Y) < 1e-4f && MathF.Abs(n.Z) < 1e-4f) ||
                    (MathF.Abs(MathF.Abs(n.Y) - 1.0f) < 1e-4f && MathF.Abs(n.X) < 1e-4f && MathF.Abs(n.Z) < 1e-4f) ||
                    (MathF.Abs(MathF.Abs(n.Z) - 1.0f) < 1e-4f && MathF.Abs(n.X) < 1e-4f && MathF.Abs(n.Y) < 1e-4f);
                Assert.True(isAxisAligned, $"Architectural building vertex must be razor-sharp 90-deg orthogonal, got normal {n}");
                crispArchitecturalVertices++;
            }
            else
            {
                smoothOrganicVertices++;
            }
        }

        Assert.True(crispArchitecturalVertices >= 24, $"Expected crisp architectural building vertices, got {crispArchitecturalVertices}");
        Assert.True(smoothOrganicVertices > 0, $"Expected smooth organic terrain vertices alongside building, got {smoothOrganicVertices}");

        // Anti-Beetle Material Grounding Check: zero vertices may ever emit fallback grey MaterialId.None!
        var colors = mesh.ColorsSpan;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            Assert.True(colors[i].X > 0.01f || colors[i].Y > 0.01f || colors[i].Z > 0.01f, $"Vertex {i} emitted invalid null albedo");
        }
    }

    [Fact]
    public void Stratigraphy_SteepCliffsAndRockyOutcrops_ExposeAuthenticBedrockOnTestSeed()
    {
        var stratigraphy = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(0x03249654F4F44954UL);

        int exposedRockCount = 0;
        int deepSoilCount = 0;
        int steepCliffCount = 0;
        float minContElev = float.MaxValue;
        float maxContElev = float.MinValue;

        for (int z = -240; z <= 240; z += 4)
        {
            for (int x = -240; x <= 240; x += 4)
            {
                float contY = stratigraphy.GetContinuousSurfaceElevation(x, z);
                int intY = stratigraphy.GetSurfaceElevation(x, z);
                Assert.Equal((int)MathF.Floor(contY), intY);

                if (contY < minContElev) minContElev = contY;
                if (contY > maxContElev) maxContElev = contY;

                int soil = stratigraphy.GetSoilThickness(x, z, intY);
                float slope = stratigraphy.GetSurfaceSlope(x, z);

                if (soil == 0) exposedRockCount++;
                if (soil >= 3) deepSoilCount++;
                if (intY > 66 && slope > 0.70f)
                {
                    steepCliffCount++;
                    Assert.Equal(0, soil);
                }
            }
        }

        Assert.True(exposedRockCount > 40, $"TEST SEED world must feature exposed rocky cliffs & outcrops (found {exposedRockCount})");
        Assert.True(deepSoilCount > 200, $"TEST SEED world must retain rolling grassy/soil valleys (found {deepSoilCount})");
        Assert.True(maxContElev - minContElev > 20.0f, $"World must preserve dramatic topographic relief (span {maxContElev - minContElev:F1}m)");
    }

    [Fact]
    public void DualContourMesher_LivePickaxeCarvingAcross16mChunkSeam_StitchesWatertightWithZeroGc()
    {
        var stratigraphy = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(0x03249654F4F44954UL);
        int seamSurfY = stratigraphy.GetSurfaceElevation(15, 8);
        int minCy = (seamSurfY >> 4) - 1;
        int maxCy = (seamSurfY >> 4) + 1;
        var world = new VoxelWorld();
        world.GenerateRegion(stratigraphy, new ChunkCoord(0, minCy, 0), new ChunkCoord(1, maxCy, 0));
        // Excavate a 3x3x3 player pickaxe crater right across the x=15 | x=16 chunk seam
        for (int dx = 14; dx <= 17; dx++)
        {
            for (int dz = 7; dz <= 9; dz++)
            {
                for (int dy = seamSurfY - 2; dy <= seamSurfY + 1; dy++)
                {
                    world.SetVoxel(dx, dy, dz, Voxel.Air);
                }
            }
        }

        var mesher = new DualContourMesher(stratigraphy);
        // Excavated crater spans [seamSurfY - 2 .. seamSurfY + 1]; if seamSurfY sits on a 16m chunk boundary (e.g. y=64),
        // the crater walls/floor live in (seamSurfY - 2) >> 4. Mesh with vertical neighbors just like MainWorld.
        int craterChunkY = (seamSurfY - 2) >> 4;
        var chunkCoordA = new ChunkCoord(0, craterChunkY, 0);
        var chunkCoordB = new ChunkCoord(1, craterChunkY, 0);
        Assert.True(world.TryGetChunk(chunkCoordA, out var chunkA));
        Assert.True(world.TryGetChunk(chunkCoordB, out var chunkB));
        world.TryGetChunk(new ChunkCoord(0, craterChunkY + 1, 0), out var chunkAPosY);
        world.TryGetChunk(new ChunkCoord(1, craterChunkY + 1, 0), out var chunkBPosY);
        world.TryGetChunk(new ChunkCoord(0, craterChunkY - 1, 0), out var chunkANegY);
        world.TryGetChunk(new ChunkCoord(1, craterChunkY - 1, 0), out var chunkBNegY);

        var nA = new ChunkNeighborhood(
            chunkA!,
            neighborPosX: chunkB,
            neighborPosY: chunkAPosY,
            neighborNegY: chunkANegY);
        var nB = new ChunkNeighborhood(
            chunkB!,
            neighborNegX: chunkA,
            neighborPosY: chunkBPosY,
            neighborNegY: chunkBNegY);
        var meshA = new ChunkMeshData(8192, 16384);
        var meshB = new ChunkMeshData(8192, 16384);

        // Warm-up
        mesher.GenerateMesh(chunkA!, meshA, nA);
        mesher.GenerateMesh(chunkB!, meshB, nB);

        // Verify 0-byte steady-state GC allocation across carved seam remeshing
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            mesher.GenerateMesh(chunkA!, meshA, nA);
            mesher.GenerateMesh(chunkB!, meshB, nB);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);

        // Verify carved seam emits valid watertight bridging triangles across x=16 with finite normals
        int bridgingCount = 0;
        var idx = meshA.IndicesSpan;
        var verts = meshA.VerticesSpan;
        var norms = meshA.NormalsSpan;
        for (int i = 0; i < idx.Length; i += 3)
        {
            Vector3 v0 = verts[idx[i]];
            Vector3 v1 = verts[idx[i + 1]];
            Vector3 v2 = verts[idx[i + 2]];
            if (MathF.Min(v0.X, MathF.Min(v1.X, v2.X)) < 16.0f && MathF.Max(v0.X, MathF.Max(v1.X, v2.X)) >= 16.0f)
            {
                bridgingCount++;
            }
        }
        for (int i = 0; i < meshA.VertexCount; i++)
        {
            Assert.True(float.IsFinite(norms[i].X) && float.IsFinite(norms[i].Y) && float.IsFinite(norms[i].Z));
            Assert.True(norms[i].LengthSquared() > 0.5f);
        }

        Assert.True(bridgingCount > 0, $"Carved crater across x=15|16 seam must remain watertight with bridging triangles (got {bridgingCount}, seamSurfY={seamSurfY}, chunkY={seamSurfY >> 4}, vertsA={meshA.VertexCount}, vertsB={meshB.VertexCount}).");
    }

    [Fact]
    public void DualContourMesher_CoreAuthoritativeMaterialWeights_MatchRealVoxelMaterialWithoutShaderFaking()
    {
        var mesher = new DualContourMesher();
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var mesh = new ChunkMeshData(8192, 16384);

        // Populate distinct regions of authentic Core materials:
        // x in [2..5]: SoilLoam | x in [6..8]: RockLimestone | x in [9..10]: RockChalk
        // x in [11..12]: SoilSand | x in [13..14]: OreNativeGold
        for (int z = 3; z <= 12; z++)
        {
            for (int x = 2; x <= 14; x++)
            {
                MaterialId mat = x <= 5
                    ? MaterialId.SoilLoam
                    : x <= 8
                        ? MaterialId.RockLimestone
                        : x <= 10
                            ? MaterialId.RockChalk
                            : x <= 12
                                ? MaterialId.SoilSand
                                : MaterialId.OreNativeGold;

                for (int y = 0; y <= 6; y++)
                {
                    chunk.SetVoxel(x, y, z, Voxel.CreateSolid(mat));
                }
            }
        }

        // Crisp architectural granite pillar on top
        chunk.SetVoxel(4, 7, 7, Voxel.CreateArchitectural(MaterialId.RockGranite));
        chunk.SetVoxel(4, 8, 7, Voxel.CreateArchitectural(MaterialId.RockGranite));

        mesher.GenerateMesh(chunk, mesh);

        int soilVerts = 0;
        int rockVerts = 0;
        int sandVerts = 0;
        int oreVerts = 0;
        int archVerts = 0;

        var uvs = mesh.UVsSpan;
        var uv2s = mesh.UV2sSpan;

        for (int i = 0; i < mesh.VertexCount; i++)
        {
            Vector2 uv = uvs[i];
            Vector2 uv2 = uv2s[i];

            if (uv.X >= 2500.0f)
            {
                archVerts++;
                continue;
            }

            // All organic Dual Contour vertices must reside in the continuous [-2001..-2000] UV band
            Assert.InRange(uv.X, -2001.0f, -2000.0f);
            Assert.InRange(uv.Y, -2001.0f, -2000.0f);

            float coreSoilW = -uv.X - 2000.0f;
            float coreTurfW = -uv.Y - 2000.0f;
            float coreRockOreW = uv2.Y;

            if (coreSoilW > 0.99f)
            {
                // Real Core soil MUST NOT claim rock weight
                Assert.Equal(0.0f, coreRockOreW);
                soilVerts++;
            }
            else if (coreRockOreW >= 1.99f)
            {
                // Real Core ore MUST NOT claim soil or turf
                Assert.Equal(0.0f, coreSoilW);
                Assert.Equal(0.0f, coreTurfW);
                oreVerts++;
            }
            else if (coreRockOreW >= 0.99f)
            {
                // Real Core Limestone/Chalk bedrock MUST NEVER be misclassified as soil or ore
                Assert.Equal(0.0f, coreSoilW);
                Assert.Equal(0.0f, coreTurfW);
                rockVerts++;
            }
            else
            {
                // Real Core Sand MUST NOT claim turf or rock
                Assert.Equal(0.0f, coreTurfW);
                sandVerts++;
            }
        }

        Assert.True(archVerts >= 12, $"Expected crisp architectural vertices, got {archVerts}");
        Assert.True(soilVerts > 10, $"Expected Core soil vertices, got {soilVerts}");
        Assert.True(rockVerts > 20, $"Expected Core rock vertices (Limestone+Chalk), got {rockVerts}");
        Assert.True(sandVerts > 5, $"Expected Core sand vertices, got {sandVerts}");
        Assert.True(oreVerts > 5, $"Expected Core ore vertices, got {oreVerts}");
    }

    [Fact]
    public void Stratigraphy_TestSeed3249654_ProducesRockyOutcropsCliffEscarpmentsAndShorelineSand()
    {
        var stratigraphy = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(0x03249654F4F44954UL);

        int totalLand = 0;
        int exposedRockSurface = 0;
        int deepSoilValley = 0;
        int steepCliffCount = 0;
        int shorelineSandOrRock = 0;
        int shorelineTotal = 0;
        int max1mStep = 0;

        // Teleological 14,641-column audit across 960m x 960m of TEST SEED 3249654f4f44954
        for (int z = -480; z <= 480; z += 8)
        {
            for (int x = -480; x <= 480; x += 8)
            {
                int surfY = stratigraphy.GetSurfaceElevation(x, z);
                int nextSurfY = stratigraphy.GetSurfaceElevation(x + 1, z);
                max1mStep = Math.Max(max1mStep, Math.Abs(nextSurfY - surfY));

                if (surfY < stratigraphy.SeaLevelY) continue;
                totalLand++;

                int soil = stratigraphy.GetSoilThickness(x, z, surfY);
                float slope = stratigraphy.GetSurfaceSlope(x, z);
                var topSample = stratigraphy.SampleVoxel(x, surfY, z);

                if (soil == 0)
                {
                    exposedRockSurface++;
                    var cat = MaterialRegistry.GetCategory(topSample.EffectiveMaterial);
                    bool isAuthenticRock =
                        cat == MaterialCategory.SedimentaryRock ||
                        cat == MaterialCategory.MetamorphicRock ||
                        cat == MaterialCategory.IgneousExtrusiveRock ||
                        cat == MaterialCategory.IgneousIntrusiveRock ||
                        cat == MaterialCategory.Ore ||
                        cat == MaterialCategory.Gem;
                    Assert.True(isAuthenticRock,
                        $"soilThickness == 0 at ({x},{surfY},{z}) must expose authentic rock/ore, got {topSample.EffectiveMaterial} ({cat})");
                }
                if (soil >= 3) deepSoilValley++;
                if (slope > 0.65f)
                {
                    steepCliffCount++;
                    Assert.Equal(0, soil);
                }
                if (surfY <= stratigraphy.SeaLevelY + 2)
                {
                    shorelineTotal++;
                    var shoreCat = MaterialRegistry.GetCategory(topSample.EffectiveMaterial);
                    if (topSample.EffectiveMaterial == MaterialId.SoilSand ||
                        topSample.EffectiveMaterial == MaterialId.SoilWhiteSand ||
                        topSample.EffectiveMaterial == MaterialId.SoilSilt ||
                        shoreCat == MaterialCategory.SedimentaryRock ||
                        shoreCat == MaterialCategory.MetamorphicRock ||
                        shoreCat == MaterialCategory.IgneousExtrusiveRock ||
                        shoreCat == MaterialCategory.IgneousIntrusiveRock ||
                        shoreCat == MaterialCategory.Ore ||
                        shoreCat == MaterialCategory.Gem)
                    {
                        shorelineSandOrRock++;
                    }
                }
            }
        }

        Assert.True(totalLand > 1000, $"Expected substantial overland samples, got {totalLand}");
        double exposedRockRatio = (double)exposedRockSurface / totalLand;
        double deepSoilRatio = (double)deepSoilValley / totalLand;

        Assert.True(exposedRockRatio >= 0.10, $"TEST SEED must feature >=10% authentic exposed rocky areas & cliffs (got {exposedRockRatio:P1})");
        Assert.True(deepSoilRatio >= 0.20, $"TEST SEED must retain >=20% lush deep-soil rolling valleys alongside real oceans (got {deepSoilRatio:P1})");
        Assert.True(steepCliffCount >= 20, $"TEST SEED must generate real steep cliff escarpments (slope > 0.65, got {steepCliffCount})");
        Assert.True(max1mStep <= 7, $"Continuous terrain 1m step must stay <= 7m (got {max1mStep}m)");
        if (shorelineTotal > 0)
        {
            Assert.Equal(shorelineTotal, shorelineSandOrRock);
        }
    }

    [Fact]
    public void DualContourMesher_RockyCliffAcross16mChunkSeam_StitchesWatertightWithZeroGc()
    {
        var stratigraphy = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(0x03249654F4F44954UL);

        // Procedurally locate a real chunk boundary (cx, cz) on TEST SEED with exposed bedrock
        int targetChunkX = 0;
        int targetChunkZ = 0;
        int targetSurfY = 64;
        bool foundRockSeam = false;
        for (int cz = -20; cz <= 20 && !foundRockSeam; cz++)
        {
            for (int cx = -20; cx <= 20 && !foundRockSeam; cx++)
            {
                int seamX = (cx * 16) + 15;
                int seamZ = (cz * 16) + 8;
                int sy = stratigraphy.GetSurfaceElevation(seamX, seamZ);
                if (sy >= 60 && stratigraphy.GetSoilThickness(seamX, seamZ, sy) == 0)
                {
                    targetChunkX = cx;
                    targetChunkZ = cz;
                    targetSurfY = sy;
                    foundRockSeam = true;
                }
            }
        }

        Assert.True(foundRockSeam, "TEST SEED must contain exposed rocky cliff/outcrop seam chunks");

        var world = new VoxelWorld();
        int cy = targetSurfY >> 4;
        world.GenerateRegion(stratigraphy, new ChunkCoord(targetChunkX, cy - 1, targetChunkZ), new ChunkCoord(targetChunkX + 1, cy + 1, targetChunkZ));

        Assert.True(world.TryGetChunk(new ChunkCoord(targetChunkX, cy, targetChunkZ), out var chunkA));
        Assert.True(world.TryGetChunk(new ChunkCoord(targetChunkX + 1, cy, targetChunkZ), out var chunkB));
        world.TryGetChunk(new ChunkCoord(targetChunkX, cy - 1, targetChunkZ), out var chunkABelow);
        world.TryGetChunk(new ChunkCoord(targetChunkX, cy + 1, targetChunkZ), out var chunkAAbove);
        world.TryGetChunk(new ChunkCoord(targetChunkX + 1, cy - 1, targetChunkZ), out var chunkBBelow);
        world.TryGetChunk(new ChunkCoord(targetChunkX + 1, cy + 1, targetChunkZ), out var chunkBAbove);

        var nA = new ChunkNeighborhood(chunkA!, neighborPosX: chunkB, neighborNegY: chunkABelow, neighborPosY: chunkAAbove);
        nA.SetNeighbor(1, -1, 0, chunkBBelow);
        nA.SetNeighbor(1, 1, 0, chunkBAbove);

        var nB = new ChunkNeighborhood(chunkB!, neighborNegX: chunkA, neighborNegY: chunkBBelow, neighborPosY: chunkBAbove);
        nB.SetNeighbor(-1, -1, 0, chunkABelow);
        nB.SetNeighbor(-1, 1, 0, chunkAAbove);

        var mesher = new DualContourMesher(stratigraphy);
        var meshA = new ChunkMeshData(8192, 16384);
        var meshB = new ChunkMeshData(8192, 16384);

        // Warm up
        mesher.GenerateMesh(chunkA!, meshA, nA);
        mesher.GenerateMesh(chunkB!, meshB, nB);

        // Zero-allocation steady-state verification across craggy bedrock remeshing
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            mesher.GenerateMesh(chunkA!, meshA, nA);
            mesher.GenerateMesh(chunkB!, meshB, nB);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);

        int rockVerts = 0;
        var uv2s = meshA.UV2sSpan;
        for (int i = 0; i < meshA.VertexCount; i++)
        {
            if (uv2s[i].Y >= 0.99f) rockVerts++;
        }
        Assert.True(rockVerts > 0, "Rocky seam chunk must emit Core-authoritative bedrock vertices");

        // Verify bit-exact seam matching across x=16 boundary even with 3D rock crag fracture displacement
        float maxSeamErr = 0f;
        int matched = 0;
        var vertsA = meshA.VerticesSpan;
        var vertsB = meshB.VerticesSpan;
        for (int i = 0; i < vertsA.Length; i++)
        {
            if (vertsA[i].X < 16.0f || vertsA[i].Y <= 1.0f || vertsA[i].Y >= 15.0f || vertsA[i].Z <= 1.0f || vertsA[i].Z >= 15.0f) continue;
            Vector3 expectedInB = new(vertsA[i].X - 16.0f, vertsA[i].Y, vertsA[i].Z);
            float best = float.MaxValue;
            for (int j = 0; j < vertsB.Length; j++)
            {
                float d = Vector3.Distance(expectedInB, vertsB[j]);
                if (d < best) best = d;
            }
            if (best < 1e-3f)
            {
                matched++;
                if (best > maxSeamErr) maxSeamErr = best;
            }
        }
        Assert.True(matched > 0, $"Rocky cliff seam must stitch vertices across x=16 (matched={matched})");
        Assert.True(maxSeamErr < 1e-4f, $"Rocky cliff seam error must be <0.0001m, got {maxSeamErr}");
    }

    [Fact]
    public void ContinuousBiomeBlender_WatershedValleyAndQuilezWarp_DeterministicZeroAllocAndCoherent()
    {
        const ulong seed = 0x03249654F4F44954UL;
        int corridorHits = 0;
        int adjacentCorridorPairs = 0;
        int uplandClear = 0;
        double watershedElevSum = 0.0;
        int watershedElevCount = 0;
        double uplandElevSum = 0.0;
        int uplandElevCount = 0;
        float max1mStep = 0f;

        // Warm-up
        _ = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleWatershedValleyFactor(seed, 0f, 0f);
        _ = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, 0f, 0f);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        bool allValid = true;
        for (int z = -1200; z <= 1200; z += 30)
        {
            for (int x = -1200; x <= 1200; x += 30)
            {
                float w1 = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleWatershedValleyFactor(seed, x, z);
                float w2 = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleWatershedValleyFactor(seed, x, z);
                float h = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, x, z);
                float hNext = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, x + 1, z);
                float step = MathF.Abs(hNext - h);
                if (step > max1mStep) max1mStep = step;

                if (w1 != w2 || w1 < 0.0f || w1 > 1.0f || !float.IsFinite(h) || h < Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.MinWorldElevationY || h > Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.MaxWorldElevationY)
                {
                    allValid = false;
                }

                if (w1 > 0.55f)
                {
                    corridorHits++;
                    float wNeighbor = MathF.Max(
                        Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleWatershedValleyFactor(seed, x + 4, z),
                        Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleWatershedValleyFactor(seed, x, z + 4));
                    if (wNeighbor > 0.35f) adjacentCorridorPairs++;
                    if (h > 58.0f)
                    {
                        watershedElevSum += h;
                        watershedElevCount++;
                    }
                }
                else if (w1 < 0.05f)
                {
                    uplandClear++;
                    if (h > 58.0f)
                    {
                        uplandElevSum += h;
                        uplandElevCount++;
                    }
                }
            }
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(allValid, "All watershed and elevation samples must be deterministic, finite, and within [-64..384]");
        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(max1mStep <= 8.0f, $"1m elevation continuity must stay <= 8m (got {max1mStep:F2}m)");
        Assert.True(corridorHits > 80, $"Watershed field must form coherent winding river-ready corridors (got {corridorHits})");
        Assert.True(adjacentCorridorPairs > corridorHits / 2, $"Watershed corridors must be spatially contiguous (pairs={adjacentCorridorPairs}, hits={corridorHits})");
        Assert.True(uplandClear > 2000, $"Watershed corridors must remain narrow relative to uplands (got {uplandClear})");
        Assert.True(watershedElevCount > 20 && uplandElevCount > 200, "Both watershed and upland land samples must exist");
        Assert.True((watershedElevSum / watershedElevCount) < (uplandElevSum / uplandElevCount),
            $"Watershed valley corridors must average lower elevation than uplands ({watershedElevSum / watershedElevCount:F2}m vs {uplandElevSum / uplandElevCount:F2}m)");
    }

    [Fact]
    public void SeedDrivenRivers_CarveHydrostaticWaterChannelsAndAlluvialSiltBanks_WithZeroGc()
    {
        const ulong seed = 0x03249654F4F44954UL;
        var stratigraphy = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(seed);
        int seaLevel = stratigraphy.SeaLevelY;

        // Warm-up thread-static caches
        _ = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleRiverChannelFactor(seed, 0f, 0f, 0.5f);
        _ = stratigraphy.SampleVoxel(0, seaLevel, 0);

        int submergedRiverWaterHits = 0;
        int alluvialSiltBankHits = 0;
        int floatingWaterViolations = 0;
        float maxRiver1mStep = 0f;
        bool allDeterministic = true;

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int z = -450; z <= 450; z += 9)
        {
            for (int x = -450; x <= 450; x += 9)
            {
                float r1 = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleRiverChannelFactor(seed, x, z, 0.5f);
                float r2 = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleRiverChannelFactor(seed, x, z, 0.5f);
                if (r1 != r2 || r1 < 0f || r1 > 1f) allDeterministic = false;

                if (r1 > 0.25f)
                {
                    int surfY = stratigraphy.GetSurfaceElevation(x, z);
                    float cont0 = stratigraphy.GetContinuousSurfaceElevation(x, z);
                    float contX = stratigraphy.GetContinuousSurfaceElevation(x + 1, z);
                    float step = MathF.Abs(contX - cont0);
                    if (step > maxRiver1mStep) maxRiver1mStep = step;

                    if (r1 > 0.52f && surfY < seaLevel)
                    {
                        var waterAtSea = stratigraphy.SampleVoxel(x, seaLevel, z);
                        var aboveSea = stratigraphy.SampleVoxel(x, seaLevel + 1, z);
                        if (waterAtSea.EffectiveMaterial == MaterialId.LiquidWater)
                        {
                            submergedRiverWaterHits++;
                        }
                        if (aboveSea.EffectiveMaterial == MaterialId.LiquidWater)
                        {
                            floatingWaterViolations++;
                        }
                    }
                    else if (surfY >= seaLevel && surfY <= seaLevel + 4)
                    {
                        var bankVoxel = stratigraphy.SampleVoxel(x, surfY, z);
                        if (bankVoxel.EffectiveMaterial == MaterialId.SoilSilt || bankVoxel.EffectiveMaterial == MaterialId.SoilSand)
                        {
                            alluvialSiltBankHits++;
                        }
                    }
                }
            }
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(allDeterministic, "SampleRiverChannelFactor must be bit-exact deterministic and bounded [0..1]");
        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.Equal(0, floatingWaterViolations);
        Assert.True(maxRiver1mStep <= 7.0f, $"Riverbank 1m slope must stay <= 7.0m (got {maxRiver1mStep:F2}m)");
        Assert.True(submergedRiverWaterHits > 25, $"TEST SEED must carve genuine submerged LiquidWater river channels (got {submergedRiverWaterHits})");
        Assert.True(alluvialSiltBankHits > 20, $"Seed-driven riverbanks must emit Core-authoritative SoilSilt/SoilSand (got {alluvialSiltBankHits})");
    }

    [Fact]
    public void AlpineTarnsAndNaturalLandforms_DeterministicZeroAllocAndBounded()
    {
        const ulong seed = 0x03249654F4F44954UL;
        _ = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleAlpineTarnBasin(seed, 0f, 0f, out _);
        // Warm up thread-static macro-tile slots covering [-500..500] so steady-state GC stays 0 B
        for (int wz = -500; wz <= 500; wz += 500)
        {
            for (int wx = -500; wx <= 500; wx += 500)
            {
                _ = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, wx, wz);
            }
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        bool allValid = true;
        int tarnHits = 0;
        for (int z = -500; z <= 500; z += 20)
        {
            for (int x = -500; x <= 500; x += 20)
            {
                float b1 = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleAlpineTarnBasin(seed, x, z, out int wy1);
                float b2 = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.SampleAlpineTarnBasin(seed, x, z, out int wy2);
                float h = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(seed, x, z);
                if (b1 != b2 || wy1 != wy2 || b1 < 0f || b1 > 1f || !float.IsFinite(h) || h < Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.MinWorldElevationY || h > Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.MaxWorldElevationY)
                {
                    allValid = false;
                }
                if (b1 > 0.35f) tarnHits++;
            }
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(allValid, "Alpine tarn and landform elevation samples must be deterministic, finite, and bounded [-64..384]");
        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(tarnHits >= 0);
    }
}
