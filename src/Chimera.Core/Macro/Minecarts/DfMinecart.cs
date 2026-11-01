using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Physics;

namespace Chimera.Core.Macro.Minecarts;

/// <summary>
/// Unmanaged struct representing a physical Dwarf Fortress Minecart rigid body.
/// Zero heap allocations. Uses pure System.Numerics.Vector3 for Model-View decoupled kinematics.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfMinecart : IEquatable<DfMinecart>
{
    public ushort CartId;
    public ushort MaterialCode;
    public byte Flags; // Bit 0 = IsDerailed, Bit 1 = HasPayload, Bit 2 = IsOccupiedByRider

    public float EmptyMassKg;
    public float CargoMassKg;

    public Vector3 Position;
    public Vector3 Velocity;

    public bool IsDerailed
    {
        get => (Flags & 0x01) != 0;
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool HasPayload
    {
        get => (Flags & 0x02) != 0;
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public bool IsOccupiedByRider
    {
        get => (Flags & 0x04) != 0;
        set => Flags = value ? (byte)(Flags | 0x04) : (byte)(Flags & ~0x04);
    }

    public float TotalMassKg => EmptyMassKg + CargoMassKg;
    public float Speed => Velocity.Length();
    public float KineticEnergyJoules => 0.5f * TotalMassKg * Velocity.LengthSquared();
    public float Momentum => TotalMassKg * Speed;

    /// <summary>
    /// World-space AABB of the minecart at its current position (feet-center base).
    /// Dimensions: 0.9m width, 0.8m height, 0.9m length.
    /// </summary>
    public readonly Aabb Bounds => Aabb.FromFeetCenter(Position, new Vector3(0.45f, 0.4f, 0.45f));

    public DfMinecart(
        ushort cartId,
        ushort materialCode,
        float emptyMassKg,
        float cargoMassKg,
        Vector3 position,
        Vector3 velocity)
    {
        CartId = cartId;
        MaterialCode = materialCode;
        EmptyMassKg = MathF.Max(10.0f, emptyMassKg);
        CargoMassKg = MathF.Max(0.0f, cargoMassKg);
        Position = position;
        Velocity = velocity;
        Flags = cargoMassKg > 0.0f ? (byte)0x02 : (byte)0x00;
    }

    public readonly bool Equals(DfMinecart other) =>
        CartId == other.CartId &&
        MaterialCode == other.MaterialCode &&
        Flags == other.Flags &&
        EmptyMassKg.Equals(other.EmptyMassKg) &&
        CargoMassKg.Equals(other.CargoMassKg) &&
        Position.Equals(other.Position) &&
        Velocity.Equals(other.Velocity);

    public override readonly bool Equals(object? obj) => obj is DfMinecart other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(CartId, MaterialCode, Flags, Position, Velocity);
    public static bool operator ==(DfMinecart left, DfMinecart right) => left.Equals(right);
    public static bool operator !=(DfMinecart left, DfMinecart right) => !left.Equals(right);
}
