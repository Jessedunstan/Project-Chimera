using System;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class GpuVoxelPipelineCoreTests
{
    [Fact]
    public unsafe void GreedyVoxelQuad_StructLayout_IsExpectedSizeAndBlittable()
    {
        Assert.Equal(24, sizeof(GreedyVoxelQuad));
        Assert.Equal(24, Marshal.SizeOf<GreedyVoxelQuad>());
    }

    [Fact]
    public void SimdGreedyVoxelMesher_Full16x16Wall_MergesIntoSingleQuad()
    {
        Span<ushort> bitmasks = stackalloc ushort[16];
        bitmasks.Fill(0xFFFF); // Full 16x16 solid plane

        Span<GreedyVoxelQuad> quads = stackalloc GreedyVoxelQuad[16];
        int count = SimdGreedyVoxelMesher.MeshBinaryFaceSlice(
            bitmasks, sliceAxisCoordinate: 0, normalAxis: 2, materialId: 5, quads);

        Assert.Equal(1, count);
        Assert.Equal(16, quads[0].Width);
        Assert.Equal(16, quads[0].Height);
        Assert.Equal(256, quads[0].Area);

        SimdGreedyVoxelMesher.ComputeReductionStats(quads, count, out var stats);
        Assert.Equal(256, stats.RawFaceCount);
        Assert.Equal(1, stats.MergedQuadCount);
        Assert.True(stats.ReductionRatioPercent > 99.0f, "Full solid wall should achieve >99% face reduction");
    }

    [Fact]
    public void SimdGreedyVoxelMesher_IrregularRoomFloor_AchievesOver70PercentReduction()
    {
        Span<ushort> bitmasks = stackalloc ushort[16];
        // 12x12 room in center with 2-voxel door opening
        for (int y = 2; y < 14; y++)
        {
            bitmasks[y] = 0x3FFC; // Bits 2..13 set (12 width)
        }
        // Doorway gap
        bitmasks[7] &= 0x3C3C;

        Span<GreedyVoxelQuad> quads = stackalloc GreedyVoxelQuad[64];
        int count = SimdGreedyVoxelMesher.MeshBinaryFaceSlice(
            bitmasks, sliceAxisCoordinate: 5, normalAxis: 4, materialId: 12, quads);

        Assert.True(count > 1 && count <= 8);
        SimdGreedyVoxelMesher.ComputeReductionStats(quads, count, out var stats);

        Assert.True(stats.ReductionRatioPercent > 70.0f,
            $"Irregular floor achieved {stats.ReductionRatioPercent}% reduction, expected >70%");
    }

    [Fact]
    public void SimdGreedyVoxelMesher_SteadyStateExecution_ZeroAllocations()
    {
        Span<ushort> bitmasks = stackalloc ushort[16];
        Span<GreedyVoxelQuad> quads = stackalloc GreedyVoxelQuad[64];

        // Warm up JIT
        bitmasks.Fill(0x0FF0);
        SimdGreedyVoxelMesher.MeshBinaryFaceSlice(bitmasks, 0, 0, 1, quads);

        long memBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            bitmasks.Fill(0x0FF0);
            int count = SimdGreedyVoxelMesher.MeshBinaryFaceSlice(bitmasks, 0, 0, 1, quads);
            SimdGreedyVoxelMesher.ComputeReductionStats(quads, count, out _);
        }

        long memAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, memAfter - memBefore);
    }
}
