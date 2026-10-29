using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Voxels;

/// <summary>
/// Subterranean mud silt depth deposited on floor voxels (bits 6..7 of <see cref="VoxelCustomData"/>).
/// Essential for subterranean farming (Plump Helmets, Pig Tails) and subterranean hydrology.
/// </summary>
public enum MudSiltDepth : byte
{
    CleanBedrock = 0,
    LightDust = 1,
    MoistSilt = 2,
    ArableSporeSoil = 3
}

/// <summary>
/// Zero-allocation 1-byte bit-packed struct replacing raw CustomData in <see cref="Voxel"/>.
/// Bit Layout:
/// - Bits 0..5 (6 bits, range 0..63): Residual micro-fissure plastic strain (~1.587% resolution per quantum).
/// - Bits 6..7 (2 bits, range 0..3): Subterranean mud silt depth (0 = CleanBedrock, 1 = LightDust, 2 = MoistSilt, 3 = ArableSporeSoil).
/// Fully unmanaged, blittable, and guaranteed 1 byte (Pack = 1).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct VoxelCustomData : IEquatable<VoxelCustomData>
{
    public const byte StrainMask = 0x3F;       // 0b0011_1111 (bits 0..5, max 63)
    public const byte MudSiltMask = 0xC0;      // 0b1100_0000 (bits 6..7)
    public const int MudSiltShift = 6;
    public const byte MaxStrainQuantum = 63;

    public static readonly VoxelCustomData Empty = new(0);

    public readonly byte RawValue;

    public VoxelCustomData(byte rawValue)
    {
        RawValue = rawValue;
    }

    public VoxelCustomData(byte strainQuantum6Bit, MudSiltDepth mudSilt)
    {
        byte strain = (byte)Math.Min((int)MaxStrainQuantum, (int)strainQuantum6Bit);
        byte silt = (byte)(((byte)mudSilt & 0x03) << MudSiltShift);
        RawValue = (byte)(strain | silt);
    }

    public VoxelCustomData(byte strainQuantum6Bit, byte mudSiltLevel)
    {
        byte strain = (byte)Math.Min((int)MaxStrainQuantum, (int)strainQuantum6Bit);
        byte silt = (byte)((Math.Clamp((int)mudSiltLevel, 0, 3)) << MudSiltShift);
        RawValue = (byte)(strain | silt);
    }

    /// <summary>
    /// Residual micro-fissure plastic strain discrete quantum [0..63] (bits 0..5).
    /// </summary>
    public byte StrainQuantum => (byte)(RawValue & StrainMask);

    /// <summary>
    /// Residual micro-fissure plastic strain normalized to [0.0..1.0].
    /// </summary>
    public float StrainNormalized => (float)StrainQuantum / MaxStrainQuantum;

    /// <summary>
    /// Subterranean mud silt depth enum (bits 6..7).
    /// </summary>
    public MudSiltDepth MudSilt => (MudSiltDepth)((RawValue & MudSiltMask) >> MudSiltShift);

    /// <summary>
    /// Subterranean mud silt level discrete integer [0..3] (bits 6..7).
    /// </summary>
    public byte MudSiltLevel => (byte)((RawValue & MudSiltMask) >> MudSiltShift);

    /// <summary>
    /// Returns a new <see cref="VoxelCustomData"/> with the updated strain quantum (0..63),
    /// strictly preserving bits 6..7 (mud silt depth).
    /// </summary>
    public VoxelCustomData WithStrainQuantum(byte strainQuantum6Bit)
    {
        byte clamped = (byte)Math.Min((int)MaxStrainQuantum, (int)strainQuantum6Bit);
        return new VoxelCustomData((byte)((RawValue & MudSiltMask) | clamped));
    }

    /// <summary>
    /// Returns a new <see cref="VoxelCustomData"/> with the updated normalized strain [0.0..1.0],
    /// strictly preserving bits 6..7 (mud silt depth).
    /// </summary>
    public VoxelCustomData WithStrainNormalized(float strain01)
    {
        float clamped = Math.Clamp(strain01, 0.0f, 1.0f);
        byte quantum = (byte)MathF.Round(clamped * MaxStrainQuantum);
        return WithStrainQuantum(quantum);
    }

    /// <summary>
    /// Returns a new <see cref="VoxelCustomData"/> with the updated mud silt depth,
    /// strictly preserving bits 0..5 (residual micro-fissure plastic strain).
    /// </summary>
    public VoxelCustomData WithMudSilt(MudSiltDepth depth)
    {
        byte siltBits = (byte)(((byte)depth & 0x03) << MudSiltShift);
        return new VoxelCustomData((byte)((RawValue & StrainMask) | siltBits));
    }

    /// <summary>
    /// Returns a new <see cref="VoxelCustomData"/> with the updated mud silt level [0..3],
    /// strictly preserving bits 0..5 (residual micro-fissure plastic strain).
    /// </summary>
    public VoxelCustomData WithMudSiltLevel(byte level)
    {
        byte clamped = (byte)Math.Clamp((int)level, 0, 3);
        return WithMudSilt((MudSiltDepth)clamped);
    }

    public static implicit operator byte(VoxelCustomData data) => data.RawValue;
    public static implicit operator VoxelCustomData(byte rawValue) => new(rawValue);

    public bool Equals(VoxelCustomData other) => RawValue == other.RawValue;
    public override bool Equals(object? obj) => obj is VoxelCustomData other && Equals(other);
    public override int GetHashCode() => RawValue.GetHashCode();

    public static bool operator ==(VoxelCustomData left, VoxelCustomData right) => left.RawValue == right.RawValue;
    public static bool operator !=(VoxelCustomData left, VoxelCustomData right) => left.RawValue != right.RawValue;

    public override string ToString() => $"Strain:{StrainQuantum}/{MaxStrainQuantum} ({StrainNormalized:P1}), Silt:{MudSilt} ({MudSiltLevel})";
}
