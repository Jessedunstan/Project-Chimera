using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.ContinuousVoxelSliders;

/// <summary>
/// Unmanaged 12-byte Continuous Voxel struct adhering to the 12-Byte Per-Voxel Packed Slider Vector architecture.
/// Combines Dwarf Fortress material, Kelvin thermal state, bioluminescence, 1-byte continuous fluid volume slider
/// (0..255 at 3.9mm precision), and 4-byte packed physical slider vector.
/// Pack = 1, exactly 12 bytes. Blittable, 0 GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 12)]
public readonly struct ContinuousVoxel : IEquatable<ContinuousVoxel>
{
    public readonly MaterialId Material;       // 2 bytes (FieldOffset 0)
    public readonly ushort TemperatureK;        // 2 bytes (FieldOffset 2)
    public readonly byte Bioluminescence;       // 1 byte  (FieldOffset 4)
    public readonly VoxelFlags Flags;           // 1 byte  (FieldOffset 5)
    public readonly byte LightLevel;            // 1 byte  (FieldOffset 6)
    public readonly byte FluidVolume;           // 1 byte  (FieldOffset 7) - 0..255 depth at 3.9mm resolution
    public readonly VoxelSliderVector Sliders;   // 4 bytes (FieldOffset 8..11)

    public const ushort StandardRoomTemperatureK = 293;

    public static readonly ContinuousVoxel Air = new(
        MaterialId.None,
        StandardRoomTemperatureK,
        0,
        VoxelFlags.Transparent,
        0,
        0,
        VoxelSliderVector.Default);

    public bool IsAir => Material == MaterialId.None;
    public bool IsSolid => Material != MaterialId.None && (Flags & VoxelFlags.Solid) != 0;
    public bool IsTransparent => (Flags & VoxelFlags.Transparent) != 0;
    public bool IsEmissive => (Flags & VoxelFlags.Emissive) != 0 || Bioluminescence > 0;
    public bool IsFluid => (Flags & VoxelFlags.Fluid) != 0;

    /// <summary>
    /// Continuous fluid volume depth normalized to [0.0..1.0] (255 = 1.0m full voxel depth, 1 = 3.92mm thin puddle).
    /// </summary>
    public float FluidSlider => FluidVolume / 255.0f;

    /// <summary>
    /// Dwarf Fortress backwards-compatible discrete fluid depth [0..7] mapped via continuous ceiling function:
    /// FluidDepth1To7 => FluidVolume == 0 ? 0 : (byte)Math.Clamp((int)Math.Ceiling(FluidSlider * 7.0f), 1, 7).
    /// </summary>
    public byte FluidDepth1To7 => FluidVolume == 0
        ? (byte)0
        : (byte)Math.Clamp((int)Math.Ceiling((FluidVolume / 255.0f) * 7.0f), 1, 7);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContinuousVoxel(
        MaterialId material,
        ushort temperatureK = StandardRoomTemperatureK,
        byte bioluminescence = 0,
        VoxelFlags flags = VoxelFlags.Solid,
        byte lightLevel = 0,
        byte fluidVolume = 0,
        VoxelSliderVector sliders = default)
    {
        Material = material;
        TemperatureK = temperatureK;
        Bioluminescence = bioluminescence;
        Flags = material == MaterialId.None ? VoxelFlags.Transparent : flags;
        LightLevel = lightLevel;
        FluidVolume = fluidVolume;
        Sliders = sliders;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ContinuousVoxel CreateSolid(
        MaterialId material,
        ushort temperatureK = StandardRoomTemperatureK,
        byte bioluminescence = 0,
        VoxelSliderVector sliders = default)
    {
        VoxelFlags flags = VoxelFlags.Solid;
        if (bioluminescence > 0)
        {
            flags |= VoxelFlags.Emissive;
        }

        return new ContinuousVoxel(material, temperatureK, bioluminescence, flags, 0, 0, sliders);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ContinuousVoxel CreateFluid(
        MaterialId material,
        byte fluidVolume = 255,
        ushort temperatureK = StandardRoomTemperatureK,
        byte bioluminescence = 0)
    {
        VoxelFlags flags = VoxelFlags.Fluid | VoxelFlags.Transparent;
        if (bioluminescence > 0 || material == MaterialId.LiquidMagma || temperatureK > 500)
        {
            flags |= VoxelFlags.Emissive;
        }

        return new ContinuousVoxel(
            material,
            temperatureK,
            bioluminescence,
            flags,
            lightLevel: 0,
            fluidVolume: fluidVolume,
            sliders: new VoxelSliderVector(1.0f, 0.0f, 0.0f));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContinuousVoxel WithFluidVolume(byte volume) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, volume, Sliders);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContinuousVoxel WithFluidSlider(float slider01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, (byte)Math.Clamp((int)MathF.Round(slider01 * 255.0f), 0, 255), Sliders);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContinuousVoxel WithSliders(VoxelSliderVector sliders) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, sliders);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContinuousVoxel WithMoisture(float moisture01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithMoisture(moisture01));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContinuousVoxel WithFloraTurfGrowth(float growth01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithFloraTurfGrowth(growth01));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContinuousVoxel WithAggregateGravel(float gravel01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithAggregateGravel(gravel01));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(ContinuousVoxel other) =>
        Material == other.Material &&
        TemperatureK == other.TemperatureK &&
        Bioluminescence == other.Bioluminescence &&
        Flags == other.Flags &&
        LightLevel == other.LightLevel &&
        FluidVolume == other.FluidVolume &&
        Sliders.Equals(other.Sliders);

    public override bool Equals(object? obj) => obj is ContinuousVoxel other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Material, TemperatureK, (byte)Flags, FluidVolume, Sliders.GetHashCode());
    public static bool operator ==(ContinuousVoxel left, ContinuousVoxel right) => left.Equals(right);
    public static bool operator !=(ContinuousVoxel left, ContinuousVoxel right) => !left.Equals(right);
}
