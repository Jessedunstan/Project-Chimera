namespace Chimera.Core.Voxels;

/// <summary>
/// Abstraction for a 3D queryable and mutable voxel volume.
/// </summary>
public interface IVoxelVolume
{
    Voxel GetVoxel(int x, int y, int z);

    bool SetVoxel(int x, int y, int z, in Voxel voxel) => false;
}
