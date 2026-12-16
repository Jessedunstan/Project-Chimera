using System.Runtime.CompilerServices;

namespace Chimera.Core.Voxels;

/// <summary>
/// Provides unified 3x3x3 (27-chunk) voxel sampling around a center chunk.
/// Enables watertight Dual Contouring seam stitching and boundary face culling
/// across all faces, edges, and 3D chunk corners with zero steady-state allocations.
/// </summary>
public sealed class ChunkNeighborhood : IVoxelVolume
{
    private readonly VoxelChunk?[] _chunks = new VoxelChunk?[27];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SlotIndex(int dx, int dy, int dz) => (dx + 1) + 3 * ((dy + 1) + 3 * (dz + 1));

    /// <summary>Creates an empty reusable neighborhood container.</summary>
    public ChunkNeighborhood()
    {
    }

    public ChunkNeighborhood(
        VoxelChunk center,
        VoxelChunk? neighborNegX = null,
        VoxelChunk? neighborPosX = null,
        VoxelChunk? neighborNegY = null,
        VoxelChunk? neighborPosY = null,
        VoxelChunk? neighborNegZ = null,
        VoxelChunk? neighborPosZ = null,
        VoxelChunk? neighborNegXNegZ = null,
        VoxelChunk? neighborPosXNegZ = null,
        VoxelChunk? neighborNegXPosZ = null,
        VoxelChunk? neighborPosXPosZ = null)
    {
        _chunks[SlotIndex(0, 0, 0)] = center;
        _chunks[SlotIndex(-1, 0, 0)] = neighborNegX;
        _chunks[SlotIndex(1, 0, 0)] = neighborPosX;
        _chunks[SlotIndex(0, -1, 0)] = neighborNegY;
        _chunks[SlotIndex(0, 1, 0)] = neighborPosY;
        _chunks[SlotIndex(0, 0, -1)] = neighborNegZ;
        _chunks[SlotIndex(0, 0, 1)] = neighborPosZ;
        _chunks[SlotIndex(-1, 0, -1)] = neighborNegXNegZ;
        _chunks[SlotIndex(1, 0, -1)] = neighborPosXNegZ;
        _chunks[SlotIndex(-1, 0, 1)] = neighborNegXPosZ;
        _chunks[SlotIndex(1, 0, 1)] = neighborPosXPosZ;
    }

    /// <summary>Assigns a chunk into one of the 27 neighborhood slots where dx, dy, dz are in [-1, +1].</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetNeighbor(int dx, int dy, int dz, VoxelChunk? chunk)
    {
        _chunks[SlotIndex(dx, dy, dz)] = chunk;
    }

    /// <summary>Clears all 27 neighborhood slot references so unloaded chunks are never pinned.</summary>
    public void Clear() => Array.Clear(_chunks);

    /// <summary>
    /// Copies the 20x20x20 voxel slab covering local coordinates [-1..18]^3 into <paramref name="dest"/>
    /// (indexed as <c>(x + 1) + 20 * ((y + 1) + 20 * (z + 1))</c>) using contiguous Span copies,
    /// eliminating virtual <see cref="GetVoxel"/> dispatch in Dual Contouring inner loops.
    /// </summary>
    public void CopySlab20(Span<Voxel> dest)
    {
        const int SlabStride = 20;
        if (dest.Length < SlabStride * SlabStride * SlabStride)
        {
            throw new ArgumentException("Destination span must hold at least 20^3 = 8000 voxels.", nameof(dest));
        }

        dest = dest.Slice(0, SlabStride * SlabStride * SlabStride);
        dest.Fill(Voxel.Air);

        // Iterate the 27 neighborhood slots in [0..2]^3 and copy only the sub-slice overlapping [-1..18]^3
        for (int sdz = 0; sdz < 3; sdz++)
        {
            int lzStart = sdz == 0 ? 15 : 0;
            int lzEnd = sdz == 0 ? 15 : (sdz == 1 ? 15 : 2);
            int dstZBase = sdz == 0 ? 0 : (sdz == 1 ? 1 : 17);

            for (int sdy = 0; sdy < 3; sdy++)
            {
                int lyStart = sdy == 0 ? 15 : 0;
                int lyEnd = sdy == 0 ? 15 : (sdy == 1 ? 15 : 2);
                int dstYBase = sdy == 0 ? 0 : (sdy == 1 ? 1 : 17);

                for (int sdx = 0; sdx < 3; sdx++)
                {
                    VoxelChunk? chunk = _chunks[sdx + 3 * (sdy + 3 * sdz)];
                    if (chunk == null || chunk.IsEmpty) continue;

                    int lxStart = sdx == 0 ? 15 : 0;
                    int countX = sdx == 0 ? 1 : (sdx == 1 ? 16 : 3);
                    int dstX = sdx == 0 ? 0 : (sdx == 1 ? 1 : 17);

                    ReadOnlySpan<Voxel> src = chunk.AsSpan();
                    for (int ly = lyStart; ly <= lyEnd; ly++)
                    {
                        int dstY = dstYBase + (ly - lyStart);
                        for (int lz = lzStart; lz <= lzEnd; lz++)
                        {
                            int dstZ = dstZBase + (lz - lzStart);
                            int srcIdx = VoxelChunk.GetIndex(lxStart, ly, lz);
                            int dstIdx = dstX + SlabStride * (dstY + SlabStride * dstZ);
                            src.Slice(srcIdx, countX).CopyTo(dest.Slice(dstIdx, countX));
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Returns true if the center chunk or any of its 7 positive-boundary neighbors
    /// (+X, +Y, +Z, +XY, +XZ, +YZ, +XYZ) contains non-air voxels.
    /// Prevents skipping boundary seam bridging when an air chunk borders a solid cliff or floor.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool HasAnyNonEmptyPositiveOctant()
    {
        for (int dz = 0; dz <= 1; dz++)
        {
            for (int dy = 0; dy <= 1; dy++)
            {
                for (int dx = 0; dx <= 1; dx++)
                {
                    VoxelChunk? c = _chunks[SlotIndex(dx, dy, dz)];
                    if (c != null && !c.IsEmpty)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>Returns true if the chunk slot containing local-relative coordinate (x, y, z) is loaded.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool HasChunkForVoxel(int x, int y, int z)
    {
        if ((uint)x < VoxelChunk.SizeX && (uint)y < VoxelChunk.SizeY && (uint)z < VoxelChunk.SizeZ)
        {
            return _chunks[13] != null;
        }
        int dx = x < 0 ? 0 : (x >= VoxelChunk.SizeX ? 2 : 1);
        int dy = y < 0 ? 0 : (y >= VoxelChunk.SizeY ? 2 : 1);
        int dz = z < 0 ? 0 : (z >= VoxelChunk.SizeZ ? 2 : 1);
        return _chunks[dx + 3 * (dy + 3 * dz)] != null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GetVoxel(int x, int y, int z)
    {
        // Fast path: inside center chunk bounds [0..15]
        if ((uint)x < VoxelChunk.SizeX && (uint)y < VoxelChunk.SizeY && (uint)z < VoxelChunk.SizeZ)
        {
            VoxelChunk? center = _chunks[13]; // SlotIndex(0, 0, 0)
            return center != null ? center.GetVoxel(x, y, z) : Voxel.Air;
        }

        int dx = x < 0 ? 0 : (x >= VoxelChunk.SizeX ? 2 : 1);
        int dy = y < 0 ? 0 : (y >= VoxelChunk.SizeY ? 2 : 1);
        int dz = z < 0 ? 0 : (z >= VoxelChunk.SizeZ ? 2 : 1);

        int lx = x - (dx - 1) * VoxelChunk.SizeX;
        int ly = y - (dy - 1) * VoxelChunk.SizeY;
        int lz = z - (dz - 1) * VoxelChunk.SizeZ;

        if ((uint)lx >= VoxelChunk.SizeX || (uint)ly >= VoxelChunk.SizeY || (uint)lz >= VoxelChunk.SizeZ)
        {
            return Voxel.Air;
        }

        VoxelChunk? target = _chunks[dx + 3 * (dy + 3 * dz)];
        return target != null ? target.GetVoxel(lx, ly, lz) : Voxel.Air;
    }
}
