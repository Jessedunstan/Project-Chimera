using System;

namespace Chimera.Core.Voxels;

/// <summary>
/// Universal contract for voxel surface mesh generation algorithms.
/// Implementations extract polygon geometry from continuous or discrete voxel chunk data
/// into contiguous unmanaged <see cref="ChunkMeshData"/> buffers with 0 steady-state heap allocations.
/// </summary>
public interface IVoxelMesher
{
    /// <summary>
    /// Generates polygon mesh data for the specified <paramref name="chunk"/>.
    /// </summary>
    /// <param name="chunk">Target chunk to mesh.</param>
    /// <param name="outputMesh">Reusable destination buffer for vertices and indices.</param>
    /// <param name="volume">Optional neighborhood volume for seamless boundary face culling.</param>
    void GenerateMesh(VoxelChunk chunk, ChunkMeshData outputMesh, IVoxelVolume? volume = null);
}
