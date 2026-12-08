using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Voxels;

/// <summary>
/// True isotropic micro-voxel occupancy grid (strictly cubic cells: sx == sy == sz == VoxelSizeMeters).
/// Eliminates stretched 8x8x8 proxy fakery: a 0.5m x 0.125m x 5.0m plank is genuinely composed of
/// 4 x 1 x 40 = 160 discrete 12.5cm (0.125m) isotropic micro-voxels; a 1m terrain cell is 8 x 8 x 8 = 512.
/// Inline unmanaged bitset (4,096 bits = 64 ulongs) guaranteeing 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct IsotropicMicroVoxelGrid
{
    public const float DefaultVoxelSizeMeters = 0.125f; // True 12.5 cm isotropic micro-voxel
    public const int MaxWords = 64;
    public const int MaxCells = MaxWords * 64; // 4,096 isotropic micro-voxels per body

    public ushort DimX;
    public ushort DimY;
    public ushort DimZ;
    public float VoxelSizeMeters; // Strictly identical along X, Y, and Z (sx == sy == sz)
    public fixed ulong Bits[MaxWords];

    public readonly int TotalCapacity => DimX * DimY * DimZ;

    /// <summary>
    /// Creates a full solid isotropic micro-voxel grid matching <paramref name="halfExtents"/>
    /// with strictly cubic cells (sx == sy == sz). Default cell size is 0.125m (12.5cm).
    /// </summary>
    public static IsotropicMicroVoxelGrid CreateFullForExtents(Vector3 halfExtents)
    {
        float size = DefaultVoxelSizeMeters;
        int dx = Math.Max(1, (int)MathF.Round((halfExtents.X * 2.0f) / size));
        int dy = Math.Max(1, (int)MathF.Round((halfExtents.Y * 2.0f) / size));
        int dz = Math.Max(1, (int)MathF.Round((halfExtents.Z * 2.0f) / size));

        // If a massive beam exceeds 4,096 cells at 12.5cm, scale isotropically across ALL 3 axes (never stretch!)
        while (dx * dy * dz > MaxCells)
        {
            size *= 2.0f;
            dx = Math.Max(1, (int)MathF.Round((halfExtents.X * 2.0f) / size));
            dy = Math.Max(1, (int)MathF.Round((halfExtents.Y * 2.0f) / size));
            dz = Math.Max(1, (int)MathF.Round((halfExtents.Z * 2.0f) / size));
        }

        var grid = new IsotropicMicroVoxelGrid
        {
            DimX = (ushort)dx,
            DimY = (ushort)dy,
            DimZ = (ushort)dz,
            VoxelSizeMeters = size
        };

        int total = dx * dy * dz;
        int fullWords = total >> 6;
        int remBits = total & 63;
        for (int w = 0; w < fullWords; w++) grid.Bits[w] = ulong.MaxValue;
        if (remBits > 0) grid.Bits[fullWords] = (1UL << remBits) - 1UL;
        return grid;
    }

    /// <summary>
    /// Creates an exact 8x8x8 (12.5cm) isotropic micro-voxel grid from a 1m Copy-on-Write terrain brick.
    /// </summary>
    public static IsotropicMicroVoxelGrid CreateFromBrick8x8x8(in MicroVoxelBrick8x8x8 brick)
    {
        var grid = new IsotropicMicroVoxelGrid
        {
            DimX = 8,
            DimY = 8,
            DimZ = 8,
            VoxelSizeMeters = DefaultVoxelSizeMeters
        };
        for (int y = 0; y < 8; y++)
            for (int z = 0; z < 8; z++)
                for (int x = 0; x < 8; x++)
                    if (brick.GetSubVoxel(x, y, z))
                        grid.SetVoxel(x, y, z, true);
        return grid;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly int CellIndex(int x, int y, int z) => x + DimX * (z + DimZ * y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool GetVoxel(int x, int y, int z)
    {
        if ((uint)x >= DimX || (uint)y >= DimY || (uint)z >= DimZ) return false;
        int idx = CellIndex(x, y, z);
        return (Bits[idx >> 6] & (1UL << (idx & 63))) != 0UL;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetVoxel(int x, int y, int z, bool solid)
    {
        if ((uint)x >= DimX || (uint)y >= DimY || (uint)z >= DimZ) return;
        int idx = CellIndex(x, y, z);
        ulong mask = 1UL << (idx & 63);
        if (solid) Bits[idx >> 6] |= mask;
        else Bits[idx >> 6] &= ~mask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly int PopCount()
    {
        int words = (TotalCapacity + 63) >> 6;
        int sum = 0;
        for (int w = 0; w < words; w++)
            sum += BitOperations.PopCount(Bits[w]);
        return sum;
    }

    public readonly float FillFraction => TotalCapacity > 0 ? PopCount() / (float)TotalCapacity : 0.0f;
    public readonly Vector3 WorldFullSize => new(DimX * VoxelSizeMeters, DimY * VoxelSizeMeters, DimZ * VoxelSizeMeters);

    /// <summary>
    /// Computes exact local Center-of-Mass offset in meters from occupied isotropic micro-voxels.
    /// </summary>
    public readonly Vector3 ComputeLocalCenterOfMass()
    {
        int total = 0;
        float sx = 0f, sy = 0f, sz = 0f;
        float s = VoxelSizeMeters;
        float ox = -DimX * s * 0.5f;
        float oy = -DimY * s * 0.5f;
        float oz = -DimZ * s * 0.5f;

        for (int y = 0; y < DimY; y++)
        {
            float py = oy + (y + 0.5f) * s;
            for (int z = 0; z < DimZ; z++)
            {
                float pz = oz + (z + 0.5f) * s;
                for (int x = 0; x < DimX; x++)
                {
                    if (!GetVoxel(x, y, z)) continue;
                    sx += ox + (x + 0.5f) * s;
                    sy += py;
                    sz += pz;
                    total++;
                }
            }
        }
        if (total == 0) return Vector3.Zero;
        float inv = 1.0f / total;
        return new Vector3(sx * inv, sy * inv, sz * inv);
    }

    /// <summary>
    /// Carves isotropic micro-voxels inside a true-metric sphere centered at <paramref name="localCenterMeters"/>.
    /// </summary>
    public int CarveSphereMeters(Vector3 localCenterMeters, float radiusMeters)
    {
        float rSq = radiusMeters * radiusMeters;
        float s = VoxelSizeMeters;
        float ox = -DimX * s * 0.5f;
        float oy = -DimY * s * 0.5f;
        float oz = -DimZ * s * 0.5f;
        int removed = 0;

        for (int y = 0; y < DimY; y++)
        {
            float dy = (oy + (y + 0.5f) * s) - localCenterMeters.Y;
            float dySq = dy * dy;
            if (dySq > rSq) continue;
            for (int z = 0; z < DimZ; z++)
            {
                float dz = (oz + (z + 0.5f) * s) - localCenterMeters.Z;
                float dyzSq = dySq + dz * dz;
                if (dyzSq > rSq) continue;
                for (int x = 0; x < DimX; x++)
                {
                    if (!GetVoxel(x, y, z)) continue;
                    float dx = (ox + (x + 0.5f) * s) - localCenterMeters.X;
                    if (dx * dx + dyzSq <= rSq)
                    {
                        SetVoxel(x, y, z, false);
                        removed++;
                    }
                }
            }
        }
        return removed;
    }

    /// <summary>
    /// Carves isotropic micro-voxels along a material grain/cleavage axis in true meters.
    /// </summary>
    public int CarveAnisotropicMeters(Vector3 localCenterMeters, Vector3 grainAxis, float radiusMeters, float anisotropyRatio)
    {
        Vector3 axis = grainAxis.LengthSquared() > 1e-6f ? Vector3.Normalize(grainAxis) : Vector3.UnitZ;
        float invStretch = 1.0f / Math.Clamp(anisotropyRatio, 0.25f, 5.0f);
        float rSq = radiusMeters * radiusMeters;
        float s = VoxelSizeMeters;
        float ox = -DimX * s * 0.5f;
        float oy = -DimY * s * 0.5f;
        float oz = -DimZ * s * 0.5f;
        int removed = 0;

        for (int y = 0; y < DimY; y++)
        {
            float py = oy + (y + 0.5f) * s;
            for (int z = 0; z < DimZ; z++)
            {
                float pz = oz + (z + 0.5f) * s;
                for (int x = 0; x < DimX; x++)
                {
                    if (!GetVoxel(x, y, z)) continue;
                    Vector3 delta = new Vector3(ox + (x + 0.5f) * s, py, pz) - localCenterMeters;
                    float along = Vector3.Dot(delta, axis);
                    Vector3 perp = delta - axis * along;
                    float scaledAlong = along * invStretch;
                    if (perp.LengthSquared() + scaledAlong * scaledAlong <= rSq)
                    {
                        SetVoxel(x, y, z, false);
                        removed++;
                    }
                }
            }
        }
        return removed;
    }

    /// <summary>
    /// Splits this isotropic micro-voxel grid cleanly at its midpoint along <paramref name="axis"/> (0=X, 1=Y, 2=Z),
    /// preserving every previously carved micro-voxel on both resulting halves!
    /// Example: a 4x1x40 (160-voxel) plank splits into two exact 4x1x20 (80-voxel) isotropic halves.
    /// </summary>
    public readonly bool SplitAtMidpoint(int axis, out IsotropicMicroVoxelGrid negHalf, out IsotropicMicroVoxelGrid posHalf)
    {
        int dim = axis == 0 ? DimX : (axis == 1 ? DimY : DimZ);
        if (dim < 2)
        {
            negHalf = default;
            posHalf = default;
            return false;
        }

        int splitIdx = dim / 2;
        int remDim = dim - splitIdx;

        negHalf = new IsotropicMicroVoxelGrid
        {
            DimX = (ushort)(axis == 0 ? splitIdx : DimX),
            DimY = (ushort)(axis == 1 ? splitIdx : DimY),
            DimZ = (ushort)(axis == 2 ? splitIdx : DimZ),
            VoxelSizeMeters = VoxelSizeMeters
        };
        posHalf = new IsotropicMicroVoxelGrid
        {
            DimX = (ushort)(axis == 0 ? remDim : DimX),
            DimY = (ushort)(axis == 1 ? remDim : DimY),
            DimZ = (ushort)(axis == 2 ? remDim : DimZ),
            VoxelSizeMeters = VoxelSizeMeters
        };

        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    if (!GetVoxel(x, y, z)) continue;
                    int c = axis == 0 ? x : (axis == 1 ? y : z);
                    if (c < splitIdx)
                    {
                        negHalf.SetVoxel(x, y, z, true);
                    }
                    else
                    {
                        int nx = axis == 0 ? x - splitIdx : x;
                        int ny = axis == 1 ? y - splitIdx : y;
                        int nz = axis == 2 ? z - splitIdx : z;
                        posHalf.SetVoxel(nx, ny, nz, true);
                    }
                }
            }
        }
        return true;
    }
}
