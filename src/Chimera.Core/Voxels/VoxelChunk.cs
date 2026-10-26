using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// 16x16x16 Voxel Chunk representing a discrete volume in the 3D world.
/// Stores contiguous unmanaged <see cref="Voxel"/> structs with zero per-voxel allocation overhead.
/// </summary>
public sealed class VoxelChunk : IVoxelVolume
{
    public const int SizeX = 16;
    public const int SizeY = 16;
    public const int SizeZ = 16;
    public const int TotalVoxels = SizeX * SizeY * SizeZ; // 4096

    private readonly Voxel[] _voxels;
    private int _nonAirCount;

    public ChunkCoord Coord { get; }
    public bool IsDirty { get; set; } = true;

    /// <summary>
    /// True if the chunk contains zero solid/non-air voxels (can skip meshing & rendering).
    /// </summary>
    public bool IsEmpty => _nonAirCount == 0;

    /// <summary>
    /// True if all 4096 voxels are solid non-air.
    /// </summary>
    public bool IsFullySolid => _nonAirCount == TotalVoxels;

    public int NonAirCount => _nonAirCount;

    public VoxelChunk(ChunkCoord coord)
    {
        Coord = coord;
        _voxels = new Voxel[TotalVoxels];
        Array.Fill(_voxels, Voxel.Air);
        _nonAirCount = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetIndex(int x, int y, int z)
    {
        return (y * SizeZ + z) * SizeX + x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsInBounds(int x, int y, int z)
    {
        return (uint)x < SizeX && (uint)y < SizeY && (uint)z < SizeZ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GetVoxel(int x, int y, int z)
    {
        if (!IsInBounds(x, y, z))
        {
            return Voxel.Air;
        }

        return _voxels[GetIndex(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool SetVoxel(int x, int y, int z, in Voxel voxel)
    {
        if (!IsInBounds(x, y, z))
        {
            return false;
        }

        int index = GetIndex(x, y, z);
        ref Voxel current = ref _voxels[index];

        if (current == voxel)
        {
            return false;
        }

        bool wasAir = current.IsAir;
        bool isAir = voxel.IsAir;

        if (wasAir && !isAir)
        {
            _nonAirCount++;
        }
        else if (!wasAir && isAir)
        {
            _nonAirCount--;
        }

        current = voxel;
        IsDirty = true;
        return true;
    }

    /// <summary>
    /// Fills the entire chunk with voxels sampled directly from the Dwarf Fortress 4-tier geological generator.
    /// Zero heap allocations during sampling.
    /// </summary>
    public void PopulateFromStratigraphy(GeologicalStratigraphyGenerator stratigraphy)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);

        int originX = Coord.X * SizeX;
        int originY = Coord.Y * SizeY;
        int originZ = Coord.Z * SizeZ;

        _nonAirCount = 0;

        for (int y = 0; y < SizeY; y++)
        {
            int worldY = originY + y;
            for (int z = 0; z < SizeZ; z++)
            {
                int worldZ = originZ + z;
                for (int x = 0; x < SizeX; x++)
                {
                    int worldX = originX + x;
                    int index = GetIndex(x, y, z);

                    StratumSample sample = stratigraphy.SampleVoxel(worldX, worldY, worldZ);
                    if (sample.LayerType == StratigraphicLayerType.Air || sample.EffectiveMaterial == MaterialId.None)
                    {
                        _voxels[index] = Voxel.Air;
                    }
                    else
                    {
                        // Geothermal gradient: ~25 K/km depth + base surface temperature
                        ushort tempK = (ushort)Math.Clamp(293 + Math.Max(0, 100 - worldY) / 2, 250, 1500);

                        // If volcanic or deep magma core, high temperature
                        if (sample.LayerType == StratigraphicLayerType.PlutonicCore)
                        {
                            tempK = 1350; // Magmatic glow
                        }

                        // Vein bioluminescent / metallic glow indicator
                        byte bioluminescence = 0;
                        if (sample.IsVein)
                        {
                            if (sample.VeinMaterial == MaterialId.OreNativeGold || sample.VeinMaterial == MaterialId.OreNativeSilver)
                            {
                                bioluminescence = 60; // Glimmer
                            }
                            else if (sample.VeinMaterial == MaterialId.RockObsidian)
                            {
                                bioluminescence = 40;
                            }
                        }

                        _voxels[index] = Voxel.CreateSolid(sample.EffectiveMaterial, tempK, bioluminescence);
                        _nonAirCount++;
                    }
                }
            }
        }

        IsDirty = true;
    }

    /// <summary>
    /// Direct read-only span access over the contiguous voxel memory.
    /// </summary>
    public ReadOnlySpan<Voxel> AsSpan() => _voxels.AsSpan();

    /// <summary>
    /// Clears the entire chunk back to Air.
    /// </summary>
    public void Clear()
    {
        Array.Fill(_voxels, Voxel.Air);
        _nonAirCount = 0;
        IsDirty = true;
    }
}
