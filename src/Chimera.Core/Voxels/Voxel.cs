using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// Bit flags for voxel properties and render states.
/// </summary>
[Flags]
public enum VoxelFlags : byte
{
    None = 0,
    Solid = 1 << 0,
    Transparent = 1 << 1,
    Fluid = 1 << 2,
    Emissive = 1 << 3
}

/// <summary>
/// Unmanaged 8-byte voxel struct adhering to zero-allocation DoD principles.
/// Encapsulates Dwarf Fortress material, Kelvin thermal state, bioluminescence, and simulation flags.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct Voxel : IEquatable<Voxel>
{
    public readonly MaterialId Material;
    public readonly ushort TemperatureK;
    public readonly byte Bioluminescence;
    public readonly VoxelFlags Flags;
    public readonly byte LightLevel;
    public readonly byte CustomData;

    public const ushort StandardRoomTemperatureK = 293;

    public static readonly Voxel Air = new(MaterialId.None, StandardRoomTemperatureK, 0, VoxelFlags.Transparent, 0, 0);

    public bool IsAir => Material == MaterialId.None;
    public bool IsSolid => Material != MaterialId.None && (Flags & VoxelFlags.Solid) != 0;
    public bool IsTransparent => (Flags & VoxelFlags.Transparent) != 0;
    public bool IsEmissive => (Flags & VoxelFlags.Emissive) != 0 || Bioluminescence > 0;
    public bool IsFluid => (Flags & VoxelFlags.Fluid) != 0;

    public Voxel(
        MaterialId material,
        ushort temperatureK = StandardRoomTemperatureK,
        byte bioluminescence = 0,
        VoxelFlags flags = VoxelFlags.Solid,
        byte lightLevel = 0,
        byte customData = 0)
    {
        Material = material;
        TemperatureK = temperatureK;
        Bioluminescence = bioluminescence;
        Flags = material == MaterialId.None ? VoxelFlags.Transparent : flags;
        LightLevel = lightLevel;
        CustomData = customData;
    }

    public static Voxel CreateSolid(MaterialId material, ushort temperatureK = StandardRoomTemperatureK, byte bioluminescence = 0)
    {
        VoxelFlags flags = VoxelFlags.Solid;
        if (bioluminescence > 0)
        {
            flags |= VoxelFlags.Emissive;
        }

        return new Voxel(material, temperatureK, bioluminescence, flags);
    }

    public bool Equals(Voxel other)
    {
        return Material == other.Material &&
               TemperatureK == other.TemperatureK &&
               Bioluminescence == other.Bioluminescence &&
               Flags == other.Flags &&
               LightLevel == other.LightLevel &&
               CustomData == other.CustomData;
    }

    public override bool Equals(object? obj) => obj is Voxel other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Material, TemperatureK, Bioluminescence, (byte)Flags);

    public static bool operator ==(Voxel left, Voxel right) => left.Equals(right);
    public static bool operator !=(Voxel left, Voxel right) => !left.Equals(right);
}
