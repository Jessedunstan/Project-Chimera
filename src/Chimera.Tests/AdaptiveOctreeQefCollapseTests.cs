using System;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class AdaptiveOctreeQefCollapseTests
{
    [Fact]
    public void SmoothSlopedHillside_CollapsesOctant8To1_WithNearZeroResidualError()
    {
        Span<QefOctreeCell> children = stackalloc QefOctreeCell[8];
        Vector3 slopeNormal = Vector3.Normalize(new Vector3(0.25f, 1.0f, -0.15f));

        // 8 child cells lying smoothly on the same sloped hillside plane: n . p = 0
        for (int i = 0; i < 8; i++)
        {
            float x = (i & 1) * 1.0f;
            float z = ((i >> 1) & 1) * 1.0f;
            float y = -(slopeNormal.X * x + slopeNormal.Z * z) / slopeNormal.Y;
            children[i].AddPlane(new Vector3(x, y, z), in slopeNormal, isArchitectural: false);
        }

        bool collapsed = AdaptiveOctreeQefCollapser.TryCollapseOctant(
            children,
            maxResidualError: 0.01f,
            out var parent,
            out var vertex,
            out float residual);

        Assert.True(collapsed, $"Smooth hillside octant must collapse 8:1 (residual={residual:F6}).");
        Assert.Equal(8, parent.SampleCount);
        Assert.True(residual < 1e-4f, $"Planar hillside residual should be ~0, got {residual:F6}.");
        Assert.True(float.IsFinite(vertex.X) && float.IsFinite(vertex.Y) && float.IsFinite(vertex.Z));
    }

    [Fact]
    public void SharpCliffRidge_RefusesCollapse_PreservingCraggyFeature()
    {
        Span<QefOctreeCell> children = stackalloc QefOctreeCell[8];
        Vector3 leftFace = Vector3.Normalize(new Vector3(-1f, 0.2f, 0f));
        Vector3 rightFace = Vector3.Normalize(new Vector3(1f, 0.2f, 0f));

        // 4 cells on left sheer cliff face, 4 on right sheer cliff face separated by 2m
        for (int i = 0; i < 4; i++)
            children[i].AddPlane(new Vector3(0f, i * 0.5f, 0f), in leftFace);
        for (int i = 4; i < 8; i++)
            children[i].AddPlane(new Vector3(2f, (i - 4) * 0.5f, 0f), in rightFace);

        bool collapsed = AdaptiveOctreeQefCollapser.TryCollapseOctant(
            children,
            maxResidualError: 0.05f,
            out _,
            out _,
            out float residual);

        Assert.False(collapsed, $"Sharp opposing cliff ridge must NOT collapse (residual={residual:F4}).");
        Assert.True(residual > 0.5f);
    }

    [Fact]
    public void ArchitecturalMasonryWall_NeverCollapses_EvenWhenPerfectlyFlat()
    {
        Span<QefOctreeCell> children = stackalloc QefOctreeCell[8];
        Vector3 flatNormal = Vector3.UnitY;

        for (int i = 0; i < 8; i++)
            children[i].AddPlane(new Vector3(i & 1, 0f, (i >> 1) & 1), in flatNormal, isArchitectural: i == 3);

        bool collapsed = AdaptiveOctreeQefCollapser.TryCollapseOctant(
            children,
            maxResidualError: 100.0f,
            out var parent,
            out _,
            out _);

        Assert.False(collapsed, "Any octant containing an architectural cell must NEVER collapse.");
        Assert.Equal((byte)1, parent.IsArchitectural);
    }

    [Fact]
    public void AdaptiveOctreeQefCollapse_5000Octants_ZeroSteadyStateGcAllocationsAndSubFrameBudget()
    {
        Span<QefOctreeCell> children = stackalloc QefOctreeCell[8];
        Vector3 n = Vector3.Normalize(new Vector3(0.1f, 1.0f, 0.1f));
        for (int i = 0; i < 8; i++)
            children[i].AddPlane(new Vector3(i & 1, 0f, (i >> 1) & 1), in n);

        for (int i = 0; i < 100; i++)
            _ = AdaptiveOctreeQefCollapser.TryCollapseOctant(children, 0.01f, out _, out _, out _);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        int collapsedCount = 0;
        for (int i = 0; i < 5_000; i++)
        {
            if (AdaptiveOctreeQefCollapser.TryCollapseOctant(children, 0.05f, out _, out _, out _))
                collapsedCount++;
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(5_000, collapsedCount);
        Assert.Equal(0L, gcAfter - gcBefore);
        double elapsedMs = (tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency;
        Assert.True(elapsedMs < 5.0, $"5,000 QEF octant collapses must finish under 5ms (got {elapsedMs:F3}ms).");
    }

    [Fact]
    public void DualContourMesher_LiveAdaptiveOctreeCollapse_ReducesTrianglesOnSmoothTerrainWithZeroGc()
    {
        // Build a gently sloping smooth soil hillside passing through the interior of a 16x16x16 chunk (y = 6..10)
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        for (int z = 0; z < VoxelChunk.SizeZ; z++)
        {
            for (int x = 0; x < VoxelChunk.SizeX; x++)
            {
                int surfY = 7 + (x / 5);
                for (int y = 0; y <= surfY; y++)
                {
                    chunk.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                }
            }
        }

        var mesherUncollapsed = new DualContourMesher() { EnableAdaptiveOctreeCollapse = false };
        var mesherCollapsed = new DualContourMesher() { EnableAdaptiveOctreeCollapse = true };
        var meshRaw = new ChunkMeshData();
        var meshOpt = new ChunkMeshData();

        mesherUncollapsed.GenerateMesh(chunk, meshRaw);
        mesherCollapsed.GenerateMesh(chunk, meshOpt);

        Assert.True(mesherCollapsed.LastCollapsedOctants > 0, "Smooth terrain chunk must collapse at least one interior 2x2x2 octant.");
        Assert.True(mesherCollapsed.LastEliminatedTriangles > 0, "Collapsed octants must eliminate redundant triangles.");
        Assert.True(meshOpt.IndexCount < meshRaw.IndexCount,
            $"Adaptive QEF collapse must reduce triangle count (collapsed={meshOpt.IndexCount / 3}, raw={meshRaw.IndexCount / 3}).");

        // Verify 0-byte steady-state GC allocation on repeated GenerateMesh calls
        for (int i = 0; i < 5; i++) mesherCollapsed.GenerateMesh(chunk, meshOpt);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++) mesherCollapsed.GenerateMesh(chunk, meshOpt);
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void DualContourMesher_Level2Distant4x4x4Collapse_CompressesFurtherThanLevel1WithZeroGc()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        for (int z = 0; z < VoxelChunk.SizeZ; z++)
            for (int x = 0; x < VoxelChunk.SizeX; x++)
                for (int y = 0; y <= 7; y++)
                    chunk.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam));

        var mesherL1 = new DualContourMesher() { EnableAdaptiveOctreeCollapse = true, EnableDistantLevel2OctreeCollapse = false };
        var mesherL2 = new DualContourMesher() { EnableAdaptiveOctreeCollapse = true, EnableDistantLevel2OctreeCollapse = true };
        var meshL1 = new ChunkMeshData();
        var meshL2 = new ChunkMeshData();

        mesherL1.GenerateMesh(chunk, meshL1);
        mesherL2.GenerateMesh(chunk, meshL2);

        Assert.True(meshL2.IndexCount < meshL1.IndexCount,
            $"Level-2 4x4x4 QEF collapse ({meshL2.IndexCount / 3} tris) must compress further than Level-1 ({meshL1.IndexCount / 3} tris).");

        for (int i = 0; i < 5; i++) mesherL2.GenerateMesh(chunk, meshL2);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++) mesherL2.GenerateMesh(chunk, meshL2);
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }
}
