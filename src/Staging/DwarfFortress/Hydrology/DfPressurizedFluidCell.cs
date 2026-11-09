using System;
using System.Runtime.InteropServices;
using System.Numerics;

namespace Chimera.Staging.DwarfFortress.Hydrology;

/// <summary>
/// Unmanaged 32-byte memory layout representing a 3D voxel cell with hydrostatic head pressure,
/// dynamic velocity vectors, wall shear stress, and silt transport.
/// Zero GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfPressurizedFluidCell : IEquatable<DfPressurizedFluidCell>
{
    public byte WaterDepth;           // 0 to 7 discrete fluid depth (7 = full 1m³ voxel)
    public byte MudSilt;              // 0 to 3 agricultural mud silt
    public byte Flags;                // Bit 0 = IsSolid, Bit 1 = IsBreached, Bit 2 = IsConfined
    public byte SuspendedSilt;        // Silt actively carried in suspension by high velocity flow
    public ushort MaterialId;         // If IsSolid, the material tensor code (e.g. MatSoilDirt, MatGranite)
    public ushort Padding;            // 4-byte struct alignment padding

    public float PressureHeadKPa;     // Hydrostatic pressure head in kPa (P = rho * g * DeltaH)
    public float FlowVelocityX;       // 3D fluid velocity X (m/s)
    public float FlowVelocityY;       // 3D fluid velocity Y (m/s)
    public float FlowVelocityZ;       // 3D fluid velocity Z (m/s)
    public float StructuralStressKPa; // Lateral shear stress exerted on this solid wall by adjacent water

    public bool IsSolid
    {
        readonly get => (Flags & 0x01) != 0;
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool IsBreached
    {
        readonly get => (Flags & 0x02) != 0;
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public bool IsConfined
    {
        readonly get => (Flags & 0x04) != 0;
        set => Flags = value ? (byte)(Flags | 0x04) : (byte)(Flags & ~0x04);
    }

    public readonly bool HasFluid => WaterDepth > 0;
    public readonly bool IsFull => WaterDepth >= 7;

    public readonly Vector3 Velocity => new(FlowVelocityX, FlowVelocityY, FlowVelocityZ);
    public readonly float VelocityMagnitude => MathF.Sqrt(FlowVelocityX * FlowVelocityX + FlowVelocityY * FlowVelocityY + FlowVelocityZ * FlowVelocityZ);

    public readonly bool Equals(DfPressurizedFluidCell other) =>
        WaterDepth == other.WaterDepth &&
        MudSilt == other.MudSilt &&
        Flags == other.Flags &&
        MaterialId == other.MaterialId &&
        MathF.Abs(PressureHeadKPa - other.PressureHeadKPa) < 0.001f;

    public override readonly bool Equals(object? obj) => obj is DfPressurizedFluidCell other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(WaterDepth, MudSilt, Flags, MaterialId, PressureHeadKPa);
}
