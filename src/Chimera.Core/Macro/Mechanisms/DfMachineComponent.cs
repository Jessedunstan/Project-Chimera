using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Mechanisms;

public enum DfMachineComponentType : byte
{
    None = 0,
    Waterwheel = 1,
    Windmill = 2,
    HorizontalAxle = 3,
    VerticalAxle = 4,
    GearAssembly = 5,
    ScrewPump = 6,
    Millstone = 7,
    GeothermalThermocouple = 8
}

/// <summary>
/// Unmanaged struct representing a single machine node in a Dwarf Fortress mechanical power grid.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfMachineComponent : IEquatable<DfMachineComponent>
{
    public ushort ComponentId;
    public DfMachineComponentType Type;
    public byte Flags; // Bit 0 = IsDisengaged, Bit 1 = IsMagmaSafe, Bit 2 = IsInFlowingWater

    public int X;
    public int Y;
    public int Z;

    public int BasePowerProduced;
    public int BasePowerConsumed;

    public bool IsDisengaged
    {
        get => (Flags & 0x01) != 0;
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool IsMagmaSafe
    {
        get => (Flags & 0x02) != 0;
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public bool IsInFlowingWater
    {
        get => (Flags & 0x04) != 0;
        set => Flags = value ? (byte)(Flags | 0x04) : (byte)(Flags & ~0x04);
    }

    public DfMachineComponent(
        ushort id,
        DfMachineComponentType type,
        int x, int y, int z,
        bool isMagmaSafe = false)
    {
        ComponentId = id;
        Type = type;
        X = x;
        Y = y;
        Z = z;
        Flags = isMagmaSafe ? (byte)0x02 : (byte)0;

        BasePowerProduced = type switch
        {
            DfMachineComponentType.Waterwheel => 100, // 100 power in flowing river
            DfMachineComponentType.Windmill => 30,    // 30 power in standard wind
            _ => 0
        };

        BasePowerConsumed = type switch
        {
            DfMachineComponentType.HorizontalAxle => 1,
            DfMachineComponentType.VerticalAxle => 1,
            DfMachineComponentType.GearAssembly => 5,
            DfMachineComponentType.ScrewPump => 10,
            DfMachineComponentType.Millstone => 10,
            _ => 0
        };
    }

    public bool Equals(DfMachineComponent other) =>
        ComponentId == other.ComponentId &&
        Type == other.Type &&
        Flags == other.Flags &&
        X == other.X && Y == other.Y && Z == other.Z;

    public override bool Equals(object? obj) => obj is DfMachineComponent other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(ComponentId, Type, Flags, X, Y, Z);
}
