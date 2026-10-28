using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Ecology;

/// <summary>
/// Unmanaged struct representing a single subterranean flora organism (crop or spore tree).
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfSubterraneanFloraCell : IEquatable<DfSubterraneanFloraCell>
{
    public DfSubterraneanFloraType FloraType;
    public byte Flags; // Bit 0 = IsMature, Bit 1 = IsTree, Bit 2 = IsNetherCapChilled

    public float GrowthProgress; // 0.0 to 1.0
    public float GrowthRate;     // Progress per second
    public float FixedTemperatureUrist;

    public bool IsMature
    {
        get => (Flags & 0x01) != 0;
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool IsTree
    {
        get => (Flags & 0x02) != 0;
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public bool IsNetherCapChilled
    {
        get => (Flags & 0x04) != 0;
        set => Flags = value ? (byte)(Flags | 0x04) : (byte)(Flags & ~0x04);
    }

    public DfSubterraneanFloraCell(DfSubterraneanFloraType type)
    {
        FloraType = type;
        GrowthProgress = 0.0f;
        Flags = 0;

        bool isTreeType = type >= DfSubterraneanFloraType.TowerCap;
        if (isTreeType) Flags |= 0x02;

        if (type == DfSubterraneanFloraType.NetherCap)
        {
            Flags |= 0x04;
            FixedTemperatureUrist = 10000.0f; // Fixed freezing point (0 C)
        }
        else
        {
            FixedTemperatureUrist = 0.0f;
        }

        GrowthRate = isTreeType ? 0.005f : 0.05f; // Crops mature much faster than spore trees
    }

    public bool Equals(DfSubterraneanFloraCell other) =>
        FloraType == other.FloraType &&
        Flags == other.Flags &&
        MathF.Abs(GrowthProgress - other.GrowthProgress) < 0.001f;

    public override bool Equals(object? obj) => obj is DfSubterraneanFloraCell other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(FloraType, Flags, GrowthProgress);
}
