using System;
using System.Runtime.InteropServices;
using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Physics.Hydrology;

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
    public ushort MaterialId;         // If IsSolid, the DfMaterialManifest code (e.g. MatSoilDirt, MatGranite)
    public ushort VoxelMaterialId;    // Optional Chimera.Core.Macro.Materials.MaterialId for direct VoxelWorld shear lookup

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

    public bool IsWetSoil
    {
        readonly get => (Flags & 0x08) != 0;
        set => Flags = value ? (byte)(Flags | 0x08) : (byte)(Flags & ~0x08);
    }

    public bool IsCapillaryFilm
    {
        readonly get => (Flags & 0x10) != 0;
        set => Flags = value ? (byte)(Flags | 0x10) : (byte)(Flags & ~0x10);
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

/// <summary>
/// Unmanaged 32-byte event emitted by <see cref="DfPressurizedHydrologyEngine"/> when hydrostatic head pressure
/// exceeds a solid retaining wall's material shear yield strength and blows out the block.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfHydrologyBreachEvent
{
    public readonly int X;
    public readonly int Y;
    public readonly int Z;
    public readonly ushort DfMaterialCode;
    public readonly ushort VoxelMaterialId;
    public readonly float PressureHeadKPa;
    public readonly float MaterialShearYieldKPa;
    public readonly float BurstSpeedMps;
    public readonly byte ResultingWaterDepth;

    public DfHydrologyBreachEvent(
        int x,
        int y,
        int z,
        ushort dfMaterialCode,
        ushort voxelMaterialId,
        float pressureHeadKPa,
        float materialShearYieldKPa,
        float burstSpeedMps,
        byte resultingWaterDepth)
    {
        X = x;
        Y = y;
        Z = z;
        DfMaterialCode = dfMaterialCode;
        VoxelMaterialId = voxelMaterialId;
        PressureHeadKPa = pressureHeadKPa;
        MaterialShearYieldKPa = materialShearYieldKPa;
        BurstSpeedMps = burstSpeedMps;
        ResultingWaterDepth = resultingWaterDepth;
    }
}

/// <summary>
/// Unmanaged telemetry snapshot projected from <see cref="DfPressurizedHydrologyEngine"/> through
/// <see cref="Chimera.Core.Presentation.WorldRenderSnapshot"/> with zero steady-state heap allocations.
/// </summary>
public readonly record struct DfPressurizedHydrologyTelemetry(
    float MaxPressureHeadKPa,
    int TotalWallBlowouts,
    int TotalSiltScoured,
    int TotalSiltDeposited,
    int TotalWaterVolume,
    int WindowOriginX,
    int WindowOriginY,
    int WindowOriginZ,
    int LastBreachWorldX,
    int LastBreachWorldY,
    int LastBreachWorldZ,
    float LastBreachPressureKPa,
    float LastBreachShearYieldKPa,
    float LastBreachBurstSpeedMps,
    MaterialId LastBreachMaterial,
    ulong LastBreachTick);
