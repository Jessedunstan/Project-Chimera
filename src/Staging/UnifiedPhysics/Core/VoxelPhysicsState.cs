using System;
using System.Runtime.InteropServices;
using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.UnifiedPhysics.Core;

/// <summary>
/// Universal phase state for voxel matter.
/// Eliminates special cases by treating all matter (gas, fluid, granular rubble, solid)
/// under unified conservation and constitutive laws.
/// </summary>
public enum VoxelPhase : byte
{
    Gas = 0,    // Void / Air (zero density, zero shear yield)
    Fluid = 1,  // Zero shear yield (tau_y = 0), flows to minimize hydrostatic pressure gradients
    Rubble = 2, // Granular sediment with angle of repose friction (tau_y > 0, rest angle tan > 0)
    Solid = 3   // Rigid cohesive matter with structural yield limit
}

/// <summary>
/// Bitwise flags for voxel cellular state.
/// </summary>
[Flags]
public enum VoxelCellFlags : byte
{
    None = 0,
    Active = 1 << 0,     // Cell has non-zero velocity, stress, or fluid flux
    Confined = 1 << 1,   // Cell is pressurized in a closed conduit
    Sleeping = 1 << 2    // Settled cell skipping redundant computations
}

/// <summary>
/// Unmanaged 32-byte memory layout representing the complete physical state of any voxel.
/// Adheres strictly to zero-allocation Data-Oriented Design (DoD).
/// Aligned to 32 bytes (2 cells per 64-byte L1 CPU cache line).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct VoxelPhysicsState : IEquatable<VoxelPhysicsState>
{
    public ushort MaterialId;        // 2 bytes - Dwarf Fortress material identifier
    public VoxelPhase Phase;         // 1 byte  - Gas, Fluid, Rubble, Solid
    public byte Depth;              // 1 byte  - 0..7 fractional depth (0 = empty, 7 = full 1m³ block)
    public VoxelCellFlags Flags;     // 1 byte  - Active, Confined, Sleeping
    public byte Padding1;           // 1 byte  - Alignment padding
    public ushort TemperatureK;     // 2 bytes - Temperature in Kelvin (0 - 65,535 K)

    public float MassKg;            // 4 bytes - Conserved mass (kg)
    public float VelocityX;         // 4 bytes - Dynamic velocity X (m/s)
    public float VelocityY;         // 4 bytes - Dynamic velocity Y (m/s)
    public float VelocityZ;         // 4 bytes - Dynamic velocity Z (m/s)
    public float PressureKPa;       // 4 bytes - Hydrostatic + pneumatic + overburden pressure
    public float StressKPa;         // 4 bytes - Shear and compressive stress

    public const ushort StandardRoomTemperatureK = 293;
    public const byte MaxDepth = 7;

    public static readonly VoxelPhysicsState Air = new()
    {
        MaterialId = (ushort)Chimera.Core.Macro.Materials.MaterialId.None,
        Phase = VoxelPhase.Gas,
        Depth = 0,
        Flags = VoxelCellFlags.None,
        TemperatureK = StandardRoomTemperatureK,
        MassKg = 0f,
        VelocityX = 0f,
        VelocityY = 0f,
        VelocityZ = 0f,
        PressureKPa = 0f,
        StressKPa = 0f
    };

    public readonly bool IsAir => Phase == VoxelPhase.Gas || MassKg <= 0.0001f;
    public readonly bool IsSolid => Phase == VoxelPhase.Solid;
    public readonly bool IsFluid => Phase == VoxelPhase.Fluid;
    public readonly bool IsRubble => Phase == VoxelPhase.Rubble;
    public readonly bool IsMobile => Phase == VoxelPhase.Fluid || Phase == VoxelPhase.Rubble;

    public readonly Vector3 Velocity => new(VelocityX, VelocityY, VelocityZ);
    public readonly Vector3 Momentum => new(VelocityX * MassKg, VelocityY * MassKg, VelocityZ * MassKg);
    public readonly float Speed => MathF.Sqrt(VelocityX * VelocityX + VelocityY * VelocityY + VelocityZ * VelocityZ);

    public static VoxelPhysicsState CreateSolid(MaterialId material, float massKg, ushort tempK = StandardRoomTemperatureK)
    {
        return new VoxelPhysicsState
        {
            MaterialId = (ushort)material,
            Phase = VoxelPhase.Solid,
            Depth = MaxDepth,
            Flags = VoxelCellFlags.Active,
            TemperatureK = tempK,
            MassKg = massKg,
            VelocityX = 0f,
            VelocityY = 0f,
            VelocityZ = 0f,
            PressureKPa = 0f,
            StressKPa = 0f
        };
    }

    public static VoxelPhysicsState CreateFluid(MaterialId material, byte depth, float massKg, ushort tempK = StandardRoomTemperatureK)
    {
        return new VoxelPhysicsState
        {
            MaterialId = (ushort)material,
            Phase = VoxelPhase.Fluid,
            Depth = Math.Clamp(depth, (byte)0, MaxDepth),
            Flags = VoxelCellFlags.Active,
            TemperatureK = tempK,
            MassKg = massKg,
            VelocityX = 0f,
            VelocityY = 0f,
            VelocityZ = 0f,
            PressureKPa = 0f,
            StressKPa = 0f
        };
    }

    public static VoxelPhysicsState CreateRubble(MaterialId material, byte depth, float massKg, ushort tempK = StandardRoomTemperatureK)
    {
        return new VoxelPhysicsState
        {
            MaterialId = (ushort)material,
            Phase = VoxelPhase.Rubble,
            Depth = Math.Clamp(depth, (byte)0, MaxDepth),
            Flags = VoxelCellFlags.Active,
            TemperatureK = tempK,
            MassKg = massKg,
            VelocityX = 0f,
            VelocityY = 0f,
            VelocityZ = 0f,
            PressureKPa = 0f,
            StressKPa = 0f
        };
    }

    public readonly bool Equals(VoxelPhysicsState other) =>
        MaterialId == other.MaterialId &&
        Phase == other.Phase &&
        Depth == other.Depth &&
        Flags == other.Flags &&
        TemperatureK == other.TemperatureK &&
        MathF.Abs(MassKg - other.MassKg) < 0.0001f &&
        MathF.Abs(VelocityX - other.VelocityX) < 0.001f &&
        MathF.Abs(VelocityY - other.VelocityY) < 0.001f &&
        MathF.Abs(VelocityZ - other.VelocityZ) < 0.001f &&
        MathF.Abs(PressureKPa - other.PressureKPa) < 0.001f &&
        MathF.Abs(StressKPa - other.StressKPa) < 0.001f;

    public override readonly bool Equals(object? obj) => obj is VoxelPhysicsState other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(MaterialId, (byte)Phase, Depth, TemperatureK, MassKg);
}
