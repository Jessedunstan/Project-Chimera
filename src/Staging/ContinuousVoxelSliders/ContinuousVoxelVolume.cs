using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Voxels;

namespace Chimera.Staging.ContinuousVoxelSliders;

/// <summary>
/// Authoritative continuous 3D voxel volume interface supporting 12-byte ContinuousVoxel.
/// </summary>
public interface IContinuousVoxelVolume
{
    int DimX { get; }
    int DimY { get; }
    int DimZ { get; }

    ContinuousVoxel GetContinuousVoxel(int x, int y, int z);
    void SetContinuousVoxel(int x, int y, int z, ContinuousVoxel voxel);
    bool InBounds(int x, int y, int z);
}

/// <summary>
/// Unmanaged-backed 3D continuous voxel chunk volume. Zero steady-state heap allocations.
/// </summary>
public sealed class ContinuousVoxelVolume : IContinuousVoxelVolume
{
    public int DimX { get; }
    public int DimY { get; }
    public int DimZ { get; }
    public int TotalCells { get; }

    private readonly ContinuousVoxel[] _voxels;

    public ContinuousVoxelVolume(int dimX, int dimY, int dimZ)
    {
        if (dimX <= 0 || dimY <= 0 || dimZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        TotalCells = dimX * dimY * dimZ;
        _voxels = new ContinuousVoxel[TotalCells];
        Array.Fill(_voxels, ContinuousVoxel.Air);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => (y * DimZ + z) * DimX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)DimX && (uint)y < (uint)DimY && (uint)z < (uint)DimZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContinuousVoxel GetContinuousVoxel(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return ContinuousVoxel.Air;
        return _voxels[GetIndex(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetContinuousVoxel(int x, int y, int z, ContinuousVoxel voxel)
    {
        if (!InBounds(x, y, z)) return;
        _voxels[GetIndex(x, y, z)] = voxel;
    }

    /// <summary>
    /// Computes smooth corner elevation for fluid top surface at grid corner (cornerX, cornerZ) at elevation cellY.
    /// Uses continuous [0.0..1.0] fluid depth (3.9mm resolution) averaged across adjacent fluid columns.
    /// </summary>
    public float GetFluidCornerElevation(int cornerX, int cellY, int cornerZ)
    {
        int fluidCount = 0;
        float depthSum = 0f;
        bool hasFluidAbove = false;

        for (int dz = -1; dz <= 0; dz++)
        {
            for (int dx = -1; dx <= 0; dx++)
            {
                int nx = cornerX + dx;
                int nz = cornerZ + dz;

                if (!InBounds(nx, cellY, nz)) continue;

                // If submerged by fluid above, top of this cell is fully submerged (1.0)
                if (InBounds(nx, cellY + 1, nz) && GetContinuousVoxel(nx, cellY + 1, nz).IsFluid)
                {
                    hasFluidAbove = true;
                }

                ContinuousVoxel cur = GetContinuousVoxel(nx, cellY, nz);
                if (cur.IsFluid)
                {
                    depthSum += cur.FluidSlider;
                    fluidCount++;
                }
            }
        }

        if (hasFluidAbove) return cellY + 1.0f;
        if (fluidCount == 0) return cellY + 1.0f;

        return cellY + (depthSum / fluidCount);
    }
}
