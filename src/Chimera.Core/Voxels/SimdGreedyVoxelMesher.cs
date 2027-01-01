using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Voxels;

public sealed class SimdGreedyVoxelMesher
{
    public const int ChunkSize = 16;
    public const int MaxQuadsPerChunk = 2048;

    /// <summary>
    /// Executes fast bitwise greedy quad meshing on a 16x16 2D face bitboard mask.
    /// Operates with ZERO heap allocations; writes directly into caller span.
    /// </summary>
    public static int MeshBinaryFaceSlice(
        Span<ushort> rowBitmasks, // 16 rows of 16-bit masks
        int sliceAxisCoordinate,
        byte normalAxis,
        ushort materialId,
        Span<GreedyVoxelQuad> outQuads)
    {
        if (rowBitmasks.Length < ChunkSize || outQuads.Length < 1)
            return 0;

        int quadCount = 0;

        for (int y = 0; y < ChunkSize; y++)
        {
            while (rowBitmasks[y] != 0 && quadCount < outQuads.Length)
            {
                // Find lowest set bit in current row
                int xStart = BitOperations.TrailingZeroCount(rowBitmasks[y]);

                // Determine width of contiguous set bits in this row in O(1) via TrailingZeroCount
                int maxW = ChunkSize - xStart;
                uint shiftedInv = ~(uint)(rowBitmasks[y] >> xStart);
                int width = Math.Min(maxW, BitOperations.TrailingZeroCount(shiftedInv));

                // Bitmask spanning this horizontal run: e.g. for width=3 at bit 2: (1<<3 - 1) << 2
                ushort runMask = (ushort)(((1 << width) - 1) << xStart);

                // Determine maximal height by testing subsequent rows
                int height = 1;
                while ((y + height) < ChunkSize && ((rowBitmasks[y + height] & runMask) == runMask))
                {
                    height++;
                }

                // Clear the merged bits from all rows spanned by this quad
                for (int dy = 0; dy < height; dy++)
                {
                    rowBitmasks[y + dy] = (ushort)(rowBitmasks[y + dy] & ~runMask);
                }

                // Emit greedy quad
                int minX = 0, minY = 0, minZ = 0;
                switch (normalAxis)
                {
                    case 0: // +X
                    case 1: // -X
                        minX = sliceAxisCoordinate;
                        minY = y;
                        minZ = xStart;
                        break;
                    case 2: // +Y
                    case 3: // -Y
                        minX = xStart;
                        minY = sliceAxisCoordinate;
                        minZ = y;
                        break;
                    case 4: // +Z
                    case 5: // -Z
                        minX = xStart;
                        minY = y;
                        minZ = sliceAxisCoordinate;
                        break;
                }

                outQuads[quadCount++] = new GreedyVoxelQuad
                {
                    MinX = minX,
                    MinY = minY,
                    MinZ = minZ,
                    Width = width,
                    Height = height,
                    NormalAxis = normalAxis,
                    MaterialCategory = 0,
                    MaterialId = materialId
                };
            }
        }

        return quadCount;
    }

    /// <summary>
    /// Measures polygon reduction ratio achieved by greedy meshing over raw unmerged faces.
    /// </summary>
    public static void ComputeReductionStats(
        ReadOnlySpan<GreedyVoxelQuad> quads,
        int quadCount,
        out MeshCompressionStats stats)
    {
        stats = default;
        stats.MergedQuadCount = quadCount;

        int rawFaces = 0;
        for (int i = 0; i < quadCount; i++)
        {
            rawFaces += quads[i].Area;
        }

        stats.RawFaceCount = rawFaces;
        if (rawFaces > 0)
        {
            stats.ReductionRatioPercent = (1.0f - ((float)quadCount / rawFaces)) * 100.0f;
        }
    }
}
