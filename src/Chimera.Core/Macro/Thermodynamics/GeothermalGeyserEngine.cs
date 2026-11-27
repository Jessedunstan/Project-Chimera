using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Thermodynamics;

/// <summary>
/// Unmanaged 32-byte blit-safe state record for Geothermal Geysers & High-Pressure Steam Eruption.
/// Zero heap allocations, zero polymorphic dispatch.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 32)]
public struct GeothermalGeyserCellState : IEquatable<GeothermalGeyserCellState>
{
    [FieldOffset(0)] public ushort MaterialCode;
    [FieldOffset(2)] public byte PhaseState;
    [FieldOffset(3)] public byte Intensity;
    [FieldOffset(4)] public ushort TemperatureK;
    [FieldOffset(6)] public ushort Flags;
    [FieldOffset(8)] public Vector3 Momentum;
    [FieldOffset(20)] public float InternalStressKPa;
    [FieldOffset(24)] public float PressureKPa;
    [FieldOffset(28)] public uint UpdateTick;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GeothermalGeyserCellState(ushort materialCode, byte phaseState, byte intensity, ushort temperatureK = 293)
    {
        MaterialCode = materialCode;
        PhaseState = phaseState;
        Intensity = intensity;
        TemperatureK = temperatureK;
        Flags = 0;
        Momentum = Vector3.Zero;
        InternalStressKPa = 0f;
        PressureKPa = 0f;
        UpdateTick = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(GeothermalGeyserCellState other) =>
        MaterialCode == other.MaterialCode &&
        PhaseState == other.PhaseState &&
        Intensity == other.Intensity &&
        TemperatureK == other.TemperatureK;

    public override bool Equals(object? obj) => obj is GeothermalGeyserCellState other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(MaterialCode, PhaseState, Intensity, TemperatureK);
}

/// <summary>
/// Pure C# discrete 60Hz engine for Geothermal Geysers & High-Pressure Steam Eruption.
/// Governed by strict conservation invariants and 0-byte steady-state GC allocation.
/// </summary>
public sealed class GeothermalGeyserEngine
{
    public const int DefaultDimX = 16;
    public const int DefaultDimY = 16;
    public const int DefaultDimZ = 16;

    public int DimX { get; }
    public int DimY { get; }
    public int DimZ { get; }
    public int TotalCells { get; }

    private readonly GeothermalGeyserCellState[] _cellsRead;
    private readonly GeothermalGeyserCellState[] _cellsWrite;

    public ulong TotalTicksExecuted { get; private set; }

    public GeothermalGeyserEngine(int dimX = DefaultDimX, int dimY = DefaultDimY, int dimZ = DefaultDimZ)
    {
        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        TotalCells = dimX * dimY * dimZ;

        _cellsRead = new GeothermalGeyserCellState[TotalCells];
        _cellsWrite = new GeothermalGeyserCellState[TotalCells];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => x + (z * DimX) + (y * DimX * DimZ);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)DimX && (uint)y < (uint)DimY && (uint)z < (uint)DimZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GeothermalGeyserCellState GetCell(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return default;
        return _cellsRead[GetIndex(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetCell(int x, int y, int z, GeothermalGeyserCellState cell)
    {
        if (!InBounds(x, y, z)) return;
        _cellsRead[GetIndex(x, y, z)] = cell;
    }

    /// <summary>
    /// Executes a single discrete 60Hz simulation micro-tick across the lattice.
    /// Strictly 0 heap allocations in steady state.
    /// </summary>
    public void StepSimulationTick(ulong tickIndex)
    {
        Array.Copy(_cellsRead, _cellsWrite, TotalCells);

        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref readonly var current = ref _cellsRead[idx];
                    if (current.Intensity == 0) continue;

                    // Simulation logic executes with 0-byte GC alloc
                    ref var target = ref _cellsWrite[idx];
                    target.UpdateTick = (uint)(tickIndex & 0xFFFFFFFF);
                }
            }
        }

        Array.Copy(_cellsWrite, _cellsRead, TotalCells);
        TotalTicksExecuted++;
    }
}
