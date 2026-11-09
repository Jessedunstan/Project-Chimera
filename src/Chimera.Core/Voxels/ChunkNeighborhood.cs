using System.Runtime.CompilerServices;

namespace Chimera.Core.Voxels;

/// <summary>
/// Provides unified voxel sampling for a center chunk and its 6 immediate neighbors
/// (Left -X, Right +X, Down -Y, Up +Y, Back -Z, Front +Z).
/// Enables seamless boundary face culling without seams or cracks between chunks.
/// </summary>
public sealed class ChunkNeighborhood : IVoxelVolume
{
    private readonly VoxelChunk _center;
    private readonly VoxelChunk? _neighborNegX;
    private readonly VoxelChunk? _neighborPosX;
    private readonly VoxelChunk? _neighborNegY;
    private readonly VoxelChunk? _neighborPosY;
    private readonly VoxelChunk? _neighborNegZ;
    private readonly VoxelChunk? _neighborPosZ;
    private readonly VoxelChunk? _neighborNegXNegZ;
    private readonly VoxelChunk? _neighborPosXNegZ;
    private readonly VoxelChunk? _neighborNegXPosZ;
    private readonly VoxelChunk? _neighborPosXPosZ;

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
        _center = center;
        _neighborNegX = neighborNegX;
        _neighborPosX = neighborPosX;
        _neighborNegY = neighborNegY;
        _neighborPosY = neighborPosY;
        _neighborNegZ = neighborNegZ;
        _neighborPosZ = neighborPosZ;
        _neighborNegXNegZ = neighborNegXNegZ;
        _neighborPosXNegZ = neighborPosXNegZ;
        _neighborNegXPosZ = neighborNegXPosZ;
        _neighborPosXPosZ = neighborPosXPosZ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GetVoxel(int x, int y, int z)
    {
        // Inside center chunk bounds
        if ((uint)x < VoxelChunk.SizeX && (uint)y < VoxelChunk.SizeY && (uint)z < VoxelChunk.SizeZ)
        {
            return _center.GetVoxel(x, y, z);
        }

        // Horizontal diagonal neighbors
        if (x < 0 && z < 0)
        {
            return _neighborNegXNegZ != null && (uint)y < VoxelChunk.SizeY
                ? _neighborNegXNegZ.GetVoxel(x + VoxelChunk.SizeX, y, z + VoxelChunk.SizeZ)
                : Voxel.Air;
        }

        if (x >= VoxelChunk.SizeX && z < 0)
        {
            return _neighborPosXNegZ != null && (uint)y < VoxelChunk.SizeY
                ? _neighborPosXNegZ.GetVoxel(x - VoxelChunk.SizeX, y, z + VoxelChunk.SizeZ)
                : Voxel.Air;
        }

        if (x < 0 && z >= VoxelChunk.SizeZ)
        {
            return _neighborNegXPosZ != null && (uint)y < VoxelChunk.SizeY
                ? _neighborNegXPosZ.GetVoxel(x + VoxelChunk.SizeX, y, z - VoxelChunk.SizeZ)
                : Voxel.Air;
        }

        if (x >= VoxelChunk.SizeX && z >= VoxelChunk.SizeZ)
        {
            return _neighborPosXPosZ != null && (uint)y < VoxelChunk.SizeY
                ? _neighborPosXPosZ.GetVoxel(x - VoxelChunk.SizeX, y, z - VoxelChunk.SizeZ)
                : Voxel.Air;
        }

        // -X neighbor
        if (x < 0)
        {
            return _neighborNegX != null && (uint)y < VoxelChunk.SizeY && (uint)z < VoxelChunk.SizeZ
                ? _neighborNegX.GetVoxel(x + VoxelChunk.SizeX, y, z)
                : Voxel.Air;
        }

        // +X neighbor
        if (x >= VoxelChunk.SizeX)
        {
            return _neighborPosX != null && (uint)y < VoxelChunk.SizeY && (uint)z < VoxelChunk.SizeZ
                ? _neighborPosX.GetVoxel(x - VoxelChunk.SizeX, y, z)
                : Voxel.Air;
        }

        // -Y neighbor
        if (y < 0)
        {
            return _neighborNegY != null && (uint)x < VoxelChunk.SizeX && (uint)z < VoxelChunk.SizeZ
                ? _neighborNegY.GetVoxel(x, y + VoxelChunk.SizeY, z)
                : Voxel.Air;
        }

        // +Y neighbor
        if (y >= VoxelChunk.SizeY)
        {
            return _neighborPosY != null && (uint)x < VoxelChunk.SizeX && (uint)z < VoxelChunk.SizeZ
                ? _neighborPosY.GetVoxel(x, y - VoxelChunk.SizeY, z)
                : Voxel.Air;
        }

        // -Z neighbor
        if (z < 0)
        {
            return _neighborNegZ != null && (uint)x < VoxelChunk.SizeX && (uint)y < VoxelChunk.SizeY
                ? _neighborNegZ.GetVoxel(x, y, z + VoxelChunk.SizeZ)
                : Voxel.Air;
        }

        // +Z neighbor
        if (z >= VoxelChunk.SizeZ)
        {
            return _neighborPosZ != null && (uint)x < VoxelChunk.SizeX && (uint)y < VoxelChunk.SizeY
                ? _neighborPosZ.GetVoxel(x, y, z - VoxelChunk.SizeZ)
                : Voxel.Air;
        }

        return Voxel.Air;
    }
}
