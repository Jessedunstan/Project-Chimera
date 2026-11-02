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
    public readonly VoxelCustomData CustomData;

    public const ushort StandardRoomTemperatureK = 293;

    public static readonly Voxel Air = new(MaterialId.None, StandardRoomTemperatureK, 0, VoxelFlags.Transparent, 0, default);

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
        VoxelCustomData customData = default)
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

    /// <summary>
    /// Creates a fluid voxel (e.g. subterranean water, magma) adhering to zero-allocation DoD principles.
    /// Fluids are transparent, non-solid for swept physics queries, and marked with <see cref="VoxelFlags.Fluid"/>.
    /// </summary>
    public static Voxel CreateFluid(MaterialId material, ushort temperatureK = StandardRoomTemperatureK, byte bioluminescence = 0, byte fluidDepth = 7)
    {
        VoxelFlags flags = VoxelFlags.Fluid | VoxelFlags.Transparent;
        if (bioluminescence > 0 || material == MaterialId.LiquidMagma || temperatureK > 500)
        {
            flags |= VoxelFlags.Emissive;
        }

        return new Voxel(material, temperatureK, bioluminescence, flags, lightLevel: 0, new VoxelCustomData((byte)Math.Clamp((int)fluidDepth, 1, 7)));
    }

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated <see cref="CustomData"/> (bitfield of strain and silt).
    /// </summary>
    public Voxel WithCustomData(VoxelCustomData customData) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, customData);

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated strain quantum (0..63) in bits 0..5,
    /// preserving bits 6..7 mud silt depth.
    /// </summary>
    public Voxel WithStrainQuantum(byte strainQuantum6Bit) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, CustomData.WithStrainQuantum(strainQuantum6Bit));

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated normalized strain [0.0..1.0] in bits 0..5,
    /// preserving bits 6..7 mud silt depth.
    /// </summary>
    public Voxel WithStrainNormalized(float strain01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, CustomData.WithStrainNormalized(strain01));

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated mud silt depth in bits 6..7,
    /// preserving bits 0..5 residual micro-fissure strain.
    /// </summary>
    public Voxel WithMudSilt(MudSiltDepth silt) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, CustomData.WithMudSilt(silt));

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated mud silt level [0..3] in bits 6..7,
    /// preserving bits 0..5 residual micro-fissure strain.
    /// </summary>
    public Voxel WithMudSiltLevel(byte level) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, CustomData.WithMudSiltLevel(level));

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
