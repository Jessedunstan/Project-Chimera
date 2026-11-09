using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.UnifiedPhysics;

/// <summary>
/// Discrete phase states for universal cellular automata.
/// </summary>
public static class UniversalCellPhase
{
    public const byte Solid = 0;          // Fixed lattice, carries shear/compression load
    public const byte Granular = 1;       // Rubble / gravel / powder obeying angle-of-repose momentum flux
    public const byte Liquid = 2;         // Newtonian fluid obeying Navier-Stokes / pressure gradient flux
    public const byte Gas = 3;            // Buoyant gas obeying inverse gravity and expansion flux
}

/// <summary>
/// Flags for individual cell behaviors and simulation state.
/// </summary>
[Flags]
public enum CellFlags : ushort
{
    None = 0,
    BedrockSupport = 1 << 0,  // Indestructible boundary / infinite shear resistance
    Sleeping = 1 << 1,        // Settled cell skipping active momentum updates
    Ignited = 1 << 2,         // Actively combusting and releasing heat
    Pressurized = 1 << 3      // Confined fluid under hydrostatic head pressure
}

/// <summary>
/// The Single Voxel State Struct: 32-byte unmanaged blit-safe record representing
/// the unified physical state of a single voxel in the universe.
/// Zero polymorphic dispatch, zero GC allocations.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 32)]
public struct UniversalCellState : IEquatable<UniversalCellState>
{
    public const byte MaxMass = 7;
    public const float MassScale = 1.0f / 7.0f;

    [FieldOffset(0)] public ushort MaterialCode;       // Index into MaterialRegistry for yield/thermal tensors
    [FieldOffset(2)] public byte PhaseState;           // 0: Solid, 1: Granular Rubble, 2: Liquid, 3: Gas
    [FieldOffset(3)] public byte MassQuantity;         // 0..7 discrete volume / density
    [FieldOffset(4)] public ushort TemperatureK;       // Kelvin (e.g. 293K = ~20 C)
    [FieldOffset(6)] public CellFlags Flags;           // Bitwise auxiliary flags
    [FieldOffset(8)] public Vector3 Velocity;          // 3 x float = 12 bytes momentum vector
    [FieldOffset(20)] public float InternalStressKPa;  // Current shear + compressive load
    [FieldOffset(24)] public float PressureKPa;        // Hydrostatic / dynamic pressure
    [FieldOffset(28)] public uint Auxiliary;           // Temporal parity / update marker

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UniversalCellState(
        ushort materialCode,
        byte phaseState,
        byte massQuantity,
        ushort temperatureK = 293,
        CellFlags flags = CellFlags.None,
        Vector3 velocity = default,
        float internalStressKPa = 0.0f,
        float pressureKPa = 0.0f,
        uint auxiliary = 0)
    {
        MaterialCode = materialCode;
        PhaseState = phaseState;
        MassQuantity = Math.Min(massQuantity, MaxMass);
        TemperatureK = temperatureK;
        Flags = flags;
        Velocity = velocity;
        InternalStressKPa = internalStressKPa;
        PressureKPa = pressureKPa;
        Auxiliary = auxiliary;
    }

    public static UniversalCellState Empty => default;

    public readonly bool IsEmpty => MassQuantity == 0;
    public readonly bool IsSolid => PhaseState == UniversalCellPhase.Solid && MassQuantity > 0;
    public readonly bool IsGranular => PhaseState == UniversalCellPhase.Granular && MassQuantity > 0;
    public readonly bool IsLiquid => PhaseState == UniversalCellPhase.Liquid && MassQuantity > 0;
    public readonly bool IsGas => PhaseState == UniversalCellPhase.Gas && MassQuantity > 0;
    public readonly bool IsMobile => PhaseState > UniversalCellPhase.Solid && MassQuantity > 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool HasFlag(CellFlags flag) => (Flags & flag) == flag;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UniversalCellState WithMass(byte mass)
    {
        var copy = this;
        copy.MassQuantity = Math.Min(mass, MaxMass);
        return copy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UniversalCellState WithPhase(byte phase)
    {
        var copy = this;
        copy.PhaseState = phase;
        return copy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UniversalCellState WithVelocity(Vector3 velocity)
    {
        var copy = this;
        copy.Velocity = velocity;
        return copy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UniversalCellState WithStress(float stressKPa)
    {
        var copy = this;
        copy.InternalStressKPa = stressKPa;
        return copy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UniversalCellState WithTemperature(ushort kelvin)
    {
        var copy = this;
        copy.TemperatureK = kelvin;
        return copy;
    }

    public readonly bool Equals(UniversalCellState other) =>
        MaterialCode == other.MaterialCode &&
        PhaseState == other.PhaseState &&
        MassQuantity == other.MassQuantity &&
        TemperatureK == other.TemperatureK &&
        Flags == other.Flags &&
        Velocity.Equals(other.Velocity) &&
        InternalStressKPa.Equals(other.InternalStressKPa) &&
        PressureKPa.Equals(other.PressureKPa) &&
        Auxiliary == other.Auxiliary;

    public override readonly bool Equals(object? obj) => obj is UniversalCellState other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(MaterialCode, PhaseState, MassQuantity, TemperatureK, (ushort)Flags, Velocity, InternalStressKPa, PressureKPa);

    public static bool operator ==(UniversalCellState left, UniversalCellState right) => left.Equals(right);
    public static bool operator !=(UniversalCellState left, UniversalCellState right) => !left.Equals(right);
}
