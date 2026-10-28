using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Hydrology;

public enum DfAquiferType : byte
{
    None = 0,
    Light = 1,
    Heavy = 2
}

/// <summary>
/// Unmanaged 8-byte cell representing Dwarf Fortress fluid levels, aquifers, and hydrostatic pressure.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct DfHydrologyCell : IEquatable<DfHydrologyCell>
{
    public byte WaterDepth;     // 0 to 7
    public byte MagmaDepth;     // 0 to 7
    public DfAquiferType Aquifer; // 0 = None, 1 = Light, 2 = Heavy
    public byte Flags;          // Bit 0 = IsSolid, Bit 1 = IsPressurized, Bit 2 = IsDamp
    public byte PressureHead;   // Hydrostatic pressure head level (0 to 255)
    public byte FlowDx;         // -1, 0, 1 (stored as signed sbyte / byte offset 128)
    public byte FlowDz;         // -1, 0, 1 (stored as signed sbyte / byte offset 128)
    public byte SeepageTimer;   // Tick countdown for aquifer replenishment
    public byte MudSiltLevel;   // 0 to 3 (silt deposition for subterranean farming)
    public byte SteamPressure;  // 0 to 255 (compressed steam expansion)

    public bool IsSolid
    {
        get => (Flags & 0x01) != 0;
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool IsPressurized
    {
        get => (Flags & 0x02) != 0;
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public bool IsDamp
    {
        get => (Flags & 0x04) != 0;
        set => Flags = value ? (byte)(Flags | 0x04) : (byte)(Flags & ~0x04);
    }

    public bool HasFluid => WaterDepth > 0 || MagmaDepth > 0;

    public bool Equals(DfHydrologyCell other) =>
        WaterDepth == other.WaterDepth &&
        MagmaDepth == other.MagmaDepth &&
        Aquifer == other.Aquifer &&
        Flags == other.Flags &&
        PressureHead == other.PressureHead;

    public override bool Equals(object? obj) => obj is DfHydrologyCell other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(WaterDepth, MagmaDepth, Aquifer, Flags, PressureHead);
}
