namespace Chimera.Core.Voxels;

/// <summary>
/// The voxel write for a change that another thread asked for. The simulation worker is the only voxel writer:
/// the main thread reads a cell, computes the new voxel, and sends both to the worker. The worker writes the new
/// voxel only if the cell still holds the voxel that the main thread read, so a stale request never undoes a newer
/// change (for example a block that the worker mined in between).
/// </summary>
public static class VoxelCompareAndSet
{
    /// <summary>Writes <paramref name="exact"/> if the cell holds <paramref name="expected"/>. True if the cell changed.</summary>
    public static bool SetVoxelIfUnchanged(this VoxelWorld world, int x, int y, int z, in Voxel expected, in Voxel exact) =>
        world.GetVoxel(x, y, z) == expected && world.SetVoxel(x, y, z, exact);
}
