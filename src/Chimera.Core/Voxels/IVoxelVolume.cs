namespace Chimera.Core.Voxels;

/// <summary>
/// Abstraction for a 3D queryable voxel volume.
/// </summary>
public interface IVoxelVolume
{
    Voxel GetVoxel(int x, int y, int z);
}
