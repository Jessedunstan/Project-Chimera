using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Thermodynamics;

/// <summary>
/// Unmanaged 16-byte struct representing thermal energy, conduction parameters, and temperature in Degrees Urist.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfThermalCell : IEquatable<DfThermalCell>
{
    public float TemperatureUrist;    // Degrees Urist (10000 = 0 C, 10080 = 21.1 C, 12000 = Magma)
    public float SpecificHeat;         // J / (kg * K)
    public float ThermalConductivity;  // W / (m * K)
    public ushort MaterialCode;
    public byte Flags;                 // Bit 0 = IsSolid, Bit 1 = IsBurning, Bit 2 = IsInsulated
    public byte Padding;

    public bool IsSolid
    {
        get => (Flags & 0x01) != 0;
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool IsBurning
    {
        get => (Flags & 0x02) != 0;
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public bool IsInsulated
    {
        get => (Flags & 0x04) != 0;
        set => Flags = value ? (byte)(Flags | 0x04) : (byte)(Flags & ~0x04);
    }

    public float TemperatureKelvin => ((TemperatureUrist - 10000.0f) / 1.8f) + 273.15f;

    public bool Equals(DfThermalCell other) =>
        MathF.Abs(TemperatureUrist - other.TemperatureUrist) < 0.01f &&
        MaterialCode == other.MaterialCode &&
        Flags == other.Flags;

    public override bool Equals(object? obj) => obj is DfThermalCell other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(TemperatureUrist, MaterialCode, Flags);
}
