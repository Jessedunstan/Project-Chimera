using System;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Voxels;

/// <summary>
/// Authoritative continuous 3D voxel volume interface supporting 12-byte Voxel with packed sliders.
/// </summary>
public interface IContinuousVoxelVolume
{
    int DimX { get; }
    int DimY { get; }
    int DimZ { get; }

    Voxel GetVoxel(int x, int y, int z);
    void SetVoxel(int x, int y, int z, Voxel voxel);
    bool InBounds(int x, int y, int z);
}

/// <summary>
/// Unmanaged-backed 3D continuous voxel volume. Zero steady-state heap allocations.
/// </summary>
public sealed class ContinuousVoxelVolume : IContinuousVoxelVolume
{
    public int DimX { get; }
    public int DimY { get; }
    public int DimZ { get; }
    public int TotalCells { get; }

    private readonly Voxel[] _voxels;

    public ContinuousVoxelVolume(int dimX, int dimY, int dimZ)
    {
        if (dimX <= 0 || dimY <= 0 || dimZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        TotalCells = dimX * dimY * dimZ;
        _voxels = new Voxel[TotalCells];
        Array.Fill(_voxels, Voxel.Air);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => (y * DimZ + z) * DimX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)DimX && (uint)y < (uint)DimY && (uint)z < (uint)DimZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GetVoxel(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return Voxel.Air;
        return _voxels[GetIndex(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetVoxel(int x, int y, int z, Voxel voxel)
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
                if (InBounds(nx, cellY + 1, nz) && GetVoxel(nx, cellY + 1, nz).IsFluid)
                {
                    hasFluidAbove = true;
                }

                Voxel cur = GetVoxel(nx, cellY, nz);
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
