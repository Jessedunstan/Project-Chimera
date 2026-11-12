using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Voxels;

/// <summary>
/// Packed 4-byte continuous simulation vector adhering to Project Chimera Continuous Slider Law.
/// Replaces discrete binary flags with normalized [0.0..1.0] physical continuous gradients.
/// Zero heap allocations, unmanaged and blittable.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 4)]
public readonly struct VoxelSliderVector : IEquatable<VoxelSliderVector>
{
    /// <summary>
    /// Moisture level [0..255] normalized to [0.0..1.0] (0.0 = Bone Dry, 1.0 = Saturated Mud).
    /// Driven by rainfall, proximity to fluid water, and subterranean seepage.
    /// Governs soil darkening, specular wetness, and pawn movement drag.
    /// </summary>
    public readonly byte MoistureByte;

    /// <summary>
    /// Flora turf growth level [0..255] normalized to [0.0..1.0] (0.0 = Bare Soil, 0.3 = Sprouts, 1.0 = Lush Turf / Moss).
    /// Grows continuously from moisture and light/air exposure; wears down smoothly under pawn footsteps and grazing.
    /// </summary>
    public readonly byte FloraTurfGrowthByte;

    /// <summary>
    /// Aggregate gravel ratio [0..255] normalized to [0.0..1.0] (0.0 = Pure Fine Loam/Clay, 1.0 = Coarse Gravel/Pebbles).
    /// Shifts dynamically under hydrological water erosion (washing away fine silt) and kinetic impacts;
    /// governs tool edge dulling in striker equations and shader texture blending.
    /// </summary>
    public readonly byte AggregateGravelByte;

    /// <summary>
    /// Bit-packed micro-fissure strain (bits 0..5, 0..63) and organic silt fertility depth (bits 6..7, 0..3).
    /// </summary>
    public readonly byte StructuralStrainAndSiltByte;

    public const byte StrainMask = 0x3F;  // 0b0011_1111 (bits 0..5)
    public const byte SiltMask = 0xC0;    // 0b1100_0000 (bits 6..7)
    public const int SiltShift = 6;
    public const byte MaxStrainQuantum = 63;

    public static readonly VoxelSliderVector Default = new(0, 0, 0, 0);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelSliderVector(byte moisture, byte floraTurfGrowth, byte aggregateGravel, byte strainAndSilt)
    {
        MoistureByte = moisture;
        FloraTurfGrowthByte = floraTurfGrowth;
        AggregateGravelByte = aggregateGravel;
        StructuralStrainAndSiltByte = strainAndSilt;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelSliderVector(float moisture01, float floraGrowth01, float aggregateGravel01, float strain01 = 0f, byte siltLevel03 = 0)
    {
        MoistureByte = (byte)Math.Clamp((int)MathF.Round(moisture01 * 255.0f), 0, 255);
        FloraTurfGrowthByte = (byte)Math.Clamp((int)MathF.Round(floraGrowth01 * 255.0f), 0, 255);
        AggregateGravelByte = (byte)Math.Clamp((int)MathF.Round(aggregateGravel01 * 255.0f), 0, 255);

        byte strain = (byte)Math.Clamp((int)MathF.Round(strain01 * MaxStrainQuantum), 0, MaxStrainQuantum);
        byte silt = (byte)((Math.Clamp((int)siltLevel03, 0, 3)) << SiltShift);
        StructuralStrainAndSiltByte = (byte)(strain | silt);
    }

    /// <summary>Normalized moisture slider [0.0..1.0].</summary>
    public float MoistureSlider => MoistureByte / 255.0f;

    /// <summary>Normalized flora turf growth slider [0.0..1.0].</summary>
    public float FloraTurfGrowthSlider => FloraTurfGrowthByte / 255.0f;

    /// <summary>Normalized aggregate gravel slider [0.0..1.0].</summary>
    public float AggregateGravelSlider => AggregateGravelByte / 255.0f;

    /// <summary>Residual micro-fissure plastic strain discrete quantum [0..63].</summary>
    public byte StrainQuantum => (byte)(StructuralStrainAndSiltByte & StrainMask);

    /// <summary>Residual micro-fissure plastic strain normalized [0.0..1.0].</summary>
    public float StrainNormalized => (float)StrainQuantum / MaxStrainQuantum;

    /// <summary>Subterranean mud silt level discrete integer [0..3].</summary>
    public byte MudSiltLevel => (byte)((StructuralStrainAndSiltByte & SiltMask) >> SiltShift);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelSliderVector WithMoisture(float moisture01)
    {
        byte m = (byte)Math.Clamp((int)MathF.Round(moisture01 * 255.0f), 0, 255);
        return new VoxelSliderVector(m, FloraTurfGrowthByte, AggregateGravelByte, StructuralStrainAndSiltByte);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelSliderVector WithFloraTurfGrowth(float growth01)
    {
        byte g = (byte)Math.Clamp((int)MathF.Round(growth01 * 255.0f), 0, 255);
        return new VoxelSliderVector(MoistureByte, g, AggregateGravelByte, StructuralStrainAndSiltByte);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelSliderVector WithAggregateGravel(float gravel01)
    {
        byte gr = (byte)Math.Clamp((int)MathF.Round(gravel01 * 255.0f), 0, 255);
        return new VoxelSliderVector(MoistureByte, FloraTurfGrowthByte, gr, StructuralStrainAndSiltByte);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelSliderVector WithStrain(float strain01)
    {
        byte strain = (byte)Math.Clamp((int)MathF.Round(strain01 * MaxStrainQuantum), 0, MaxStrainQuantum);
        byte raw = (byte)((StructuralStrainAndSiltByte & SiltMask) | strain);
        return new VoxelSliderVector(MoistureByte, FloraTurfGrowthByte, AggregateGravelByte, raw);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelSliderVector WithStrainQuantum(byte strainQuantum6Bit)
    {
        byte clamped = (byte)Math.Min((int)MaxStrainQuantum, (int)strainQuantum6Bit);
        byte raw = (byte)((StructuralStrainAndSiltByte & SiltMask) | clamped);
        return new VoxelSliderVector(MoistureByte, FloraTurfGrowthByte, AggregateGravelByte, raw);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelSliderVector WithSilt(byte silt03)
    {
        byte silt = (byte)((Math.Clamp((int)silt03, 0, 3)) << SiltShift);
        byte raw = (byte)((StructuralStrainAndSiltByte & StrainMask) | silt);
        return new VoxelSliderVector(MoistureByte, FloraTurfGrowthByte, AggregateGravelByte, raw);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public VoxelSliderVector WithStrainAndSilt(byte strainAndSiltByte)
    {
        return new VoxelSliderVector(MoistureByte, FloraTurfGrowthByte, AggregateGravelByte, strainAndSiltByte);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(VoxelSliderVector other) =>
        MoistureByte == other.MoistureByte &&
        FloraTurfGrowthByte == other.FloraTurfGrowthByte &&
        AggregateGravelByte == other.AggregateGravelByte &&
        StructuralStrainAndSiltByte == other.StructuralStrainAndSiltByte;

    public override bool Equals(object? obj) => obj is VoxelSliderVector other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(MoistureByte, FloraTurfGrowthByte, AggregateGravelByte, StructuralStrainAndSiltByte);
    public static bool operator ==(VoxelSliderVector left, VoxelSliderVector right) => left.Equals(right);
    public static bool operator !=(VoxelSliderVector left, VoxelSliderVector right) => !left.Equals(right);
}
