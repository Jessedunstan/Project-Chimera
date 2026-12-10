using System;
using System.Runtime.CompilerServices;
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
    Emissive = 1 << 3,
    Architectural = 1 << 4,

    /// <summary>A solid that the player placed by hand. Builders never quarry it. Meshing and physics do not read it.</summary>
    PlayerBuilt = 1 << 5,

    /// <summary>
    /// A solid whose 1 m cell holds a partly carved 8x8x8 micro-voxel brick (a gouge in a tree trunk). The chunk mesher
    /// does not draw the cell; the brick presenter draws the micro-voxels that are left. Physics still read it as solid.
    /// </summary>
    MicroCarved = 1 << 6
}

/// <summary>
/// Unmanaged 12-byte Continuous Voxel struct adhering to the 12-Byte Per-Voxel Packed Slider Vector architecture.
/// Combines Dwarf Fortress material, Kelvin thermal state, bioluminescence, 1-byte continuous fluid volume slider
/// (0..255 at 3.9mm precision), and 4-byte packed physical slider vector (moisture, flora turf, gravel, strain/silt).
/// Pack = 1, Size = 12. Blittable, 0 GC allocations, pure C# Model-View isolated.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 12)]
public readonly struct Voxel : IEquatable<Voxel>
{
    public readonly MaterialId Material;       // 2 bytes (FieldOffset 0)
    public readonly ushort TemperatureK;        // 2 bytes (FieldOffset 2)
    public readonly byte Bioluminescence;       // 1 byte  (FieldOffset 4)
    public readonly VoxelFlags Flags;           // 1 byte  (FieldOffset 5)
    public readonly byte LightLevel;            // 1 byte  (FieldOffset 6)
    public readonly byte FluidVolume;           // 1 byte  (FieldOffset 7) - 0..255 depth at 3.9mm resolution
    public readonly VoxelSliderVector Sliders;   // 4 bytes (FieldOffset 8..11)

    public const ushort StandardRoomTemperatureK = 293;

    public static readonly Voxel Air = new(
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
    public bool IsArchitectural => (Flags & VoxelFlags.Architectural) != 0;
    public bool IsPlayerBuilt => (Flags & VoxelFlags.PlayerBuilt) != 0;
    public bool IsMicroCarved => (Flags & VoxelFlags.MicroCarved) != 0;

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

    /// <summary>
    /// Custom data accessor preserving 100% backward compatibility with <see cref="VoxelCustomData"/>.
    /// Extracts the bit-packed strain and silt depth from <see cref="VoxelSliderVector.StructuralStrainAndSiltByte"/>.
    /// </summary>
    public VoxelCustomData CustomData => new(Sliders.StructuralStrainAndSiltByte);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel(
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
    public Voxel(
        MaterialId material,
        ushort temperatureK,
        byte bioluminescence,
        VoxelFlags flags,
        byte lightLevel,
        VoxelCustomData customData)
        : this(
            material,
            temperatureK,
            bioluminescence,
            flags,
            lightLevel,
            fluidVolume: (flags & VoxelFlags.Fluid) != 0 ? (byte)Math.Clamp(customData.StrainQuantum * 36, 1, 255) : (byte)0,
            sliders: new VoxelSliderVector(
                moisture: (flags & VoxelFlags.Fluid) != 0 ? (byte)255 : (byte)0,
                floraTurfGrowth: 0,
                aggregateGravel: 0,
                strainAndSilt: customData.RawValue))
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Voxel CreateSolid(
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

        return new Voxel(material, temperatureK, bioluminescence, flags, 0, 0, sliders);
    }

    /// <summary>
    /// Creates a solid architectural voxel (buildings, walls, foundations, dams, bridges, player-placed masonry)
    /// tagged with <see cref="VoxelFlags.Architectural"/> so the hybrid mesher preserves razor-sharp 90-degree
    /// architectural geometry decoupled from smooth organic Dual Contouring terrain.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Voxel CreateArchitectural(
        MaterialId material,
        ushort temperatureK = StandardRoomTemperatureK,
        byte bioluminescence = 0,
        VoxelSliderVector sliders = default)
    {
        VoxelFlags flags = VoxelFlags.Solid | VoxelFlags.Architectural;
        if (bioluminescence > 0)
        {
            flags |= VoxelFlags.Emissive;
        }

        return new Voxel(material, temperatureK, bioluminescence, flags, 0, 0, sliders);
    }

    /// <summary>Marks a solid that the player placed by hand (<see cref="VoxelFlags.PlayerBuilt"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithPlayerBuilt() =>
        new(Material, TemperatureK, Bioluminescence, Flags | VoxelFlags.PlayerBuilt, LightLevel, FluidVolume, Sliders);

    /// <summary>Marks a solid whose cell holds a partly carved micro-voxel brick (<see cref="VoxelFlags.MicroCarved"/>).</summary>
    public Voxel WithMicroCarved() =>
        new(Material, TemperatureK, Bioluminescence, Flags | VoxelFlags.MicroCarved, LightLevel, FluidVolume, Sliders);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithArchitectural(bool isArchitectural = true)
    {
        VoxelFlags nextFlags = isArchitectural
            ? (Flags | VoxelFlags.Architectural)
            : (Flags & ~VoxelFlags.Architectural);
        return new(Material, TemperatureK, Bioluminescence, nextFlags, LightLevel, FluidVolume, Sliders);
    }

    /// <summary>
    /// Creates a fluid voxel (e.g. subterranean water, magma) adhering to zero-allocation DoD principles.
    /// Supports both legacy 1..7 depth and continuous 0..255 volume resolution (3.9mm precision).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Voxel CreateFluid(
        MaterialId material,
        ushort temperatureK = StandardRoomTemperatureK,
        byte bioluminescence = 0,
        byte fluidDepth = 7,
        byte fluidVolume = 0)
    {
        VoxelFlags flags = VoxelFlags.Fluid | VoxelFlags.Transparent;
        if (bioluminescence > 0 || material == MaterialId.LiquidMagma || temperatureK > 500)
        {
            flags |= VoxelFlags.Emissive;
        }

        byte clampedDepth = (byte)Math.Clamp((int)fluidDepth, 1, 7);
        // Floor, not round: FluidDepth1To7 takes the ceiling, so a rounded-up volume reads back one depth too deep.
        byte vol = fluidVolume > 0
            ? fluidVolume
            : (byte)Math.Clamp((int)MathF.Floor((clampedDepth / 7.0f) * 255.0f), 1, 255);

        return new Voxel(
            material,
            temperatureK,
            bioluminescence,
            flags,
            lightLevel: 0,
            fluidVolume: vol,
            sliders: new VoxelSliderVector(
                moisture: 255,
                floraTurfGrowth: 0,
                aggregateGravel: 0,
                strainAndSilt: clampedDepth));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithFluidVolume(byte volume) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, volume, Sliders);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithFluidSlider(float slider01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, (byte)Math.Clamp((int)MathF.Round(slider01 * 255.0f), 0, 255), Sliders);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithSliders(VoxelSliderVector sliders) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, sliders);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithMoisture(float moisture01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithMoisture(moisture01));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithFloraTurfGrowth(float growth01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithFloraTurfGrowth(growth01));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithAggregateGravel(float gravel01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithAggregateGravel(gravel01));

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated <see cref="CustomData"/> (bitfield of strain and silt).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithCustomData(VoxelCustomData customData) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithStrainAndSilt(customData.RawValue));

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated strain quantum (0..63) in bits 0..5,
    /// preserving bits 6..7 mud silt depth.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithStrainQuantum(byte strainQuantum6Bit) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithStrainQuantum(strainQuantum6Bit));

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated normalized strain [0.0..1.0] in bits 0..5,
    /// preserving bits 6..7 mud silt depth.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithStrainNormalized(float strain01) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithStrain(strain01));

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated mud silt depth in bits 6..7,
    /// preserving bits 0..5 residual micro-fissure strain.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithMudSilt(MudSiltDepth silt) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithSilt((byte)silt));

    /// <summary>
    /// Returns a copy of this <see cref="Voxel"/> with updated mud silt level [0..3] in bits 6..7,
    /// preserving bits 0..5 residual micro-fissure strain.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel WithMudSiltLevel(byte level) =>
        new(Material, TemperatureK, Bioluminescence, Flags, LightLevel, FluidVolume, Sliders.WithSilt(level));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Voxel other)
    {
        return Material == other.Material &&
               TemperatureK == other.TemperatureK &&
               Bioluminescence == other.Bioluminescence &&
               Flags == other.Flags &&
               LightLevel == other.LightLevel &&
               FluidVolume == other.FluidVolume &&
               Sliders.Equals(other.Sliders);
    }

    public override bool Equals(object? obj) => obj is Voxel other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Material, TemperatureK, Bioluminescence, (byte)Flags, FluidVolume, Sliders.GetHashCode());

    public static bool operator ==(Voxel left, Voxel right) => left.Equals(right);
    public static bool operator !=(Voxel left, Voxel right) => !left.Equals(right);
}
