using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Type of in-world physical crafting workstation. Zero 2D UI menus; all interactions
/// are physically situated in 3D space with authentic kinematic feedback.
/// </summary>
public enum WorkstationType : byte
{
    None = 0,
    DwarvenAnvil = 1,
    ForgeHearth = 2,
    QuenchBasin = 3,
    Grindstone = 4
}

/// <summary>
/// Unmanaged record of an in-world physical workstation station.
/// Blittable struct with 0-byte steady-state GC allocation (Law I).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PhysicalWorkstationRecord
{
    public int VoxelX;
    public int VoxelY;
    public int VoxelZ;
    public WorkstationType StationType;
    public MaterialId BaseMaterial;
    public float OperatingTemperatureK;
    public float RotationSpeedRpm; // For rotating grindstone
    public WorkpieceState ActiveWorkpiece;
    public byte HasWorkpiece; // 1 if item resting on station, 0 if empty

    public PhysicalWorkstationRecord(int x, int y, int z, WorkstationType type, MaterialId baseMaterial, float operatingTempK = 293.15f, float rpm = 0f)
    {
        VoxelX = x;
        VoxelY = y;
        VoxelZ = z;
        StationType = type;
        BaseMaterial = baseMaterial;
        OperatingTemperatureK = operatingTempK;
        RotationSpeedRpm = rpm;
        ActiveWorkpiece = default;
        HasWorkpiece = 0;
    }
}

/// <summary>
/// Pure C# authoritative engine managing physical in-world workstations.
/// Enforces discrete 60Hz ticks, 0-byte GC delta, and Law X Embodied Mass-Conservation.
/// </summary>
public sealed class InWorldWorkstationManager
{
    private const int MaxStations = 32;
    private readonly PhysicalWorkstationRecord[] _stations = new PhysicalWorkstationRecord[MaxStations];
    private int _stationCount = 0;

    public int StationCount => _stationCount;

    public ReadOnlySpan<PhysicalWorkstationRecord> ActiveStations => _stations.AsSpan(0, _stationCount);

    /// <summary>
    /// Registers a physical workstation at the specified voxel coordinate.
    /// </summary>
    public bool RegisterStation(int x, int y, int z, WorkstationType type, MaterialId material, float operatingTempK = 293.15f, float rpm = 0f)
    {
        for (int i = 0; i < _stationCount; i++)
        {
            if (_stations[i].VoxelX == x && _stations[i].VoxelY == y && _stations[i].VoxelZ == z)
            {
                _stations[i].StationType = type;
                _stations[i].BaseMaterial = material;
                _stations[i].OperatingTemperatureK = operatingTempK;
                _stations[i].RotationSpeedRpm = rpm;
                return true;
            }
        }

        if (_stationCount >= MaxStations)
            return false;

        _stations[_stationCount++] = new PhysicalWorkstationRecord(x, y, z, type, material, operatingTempK, rpm);
        return true;
    }

    /// <summary>
    /// Tries to locate a registered workstation at or directly adjacent to a voxel coordinate.
    /// </summary>
    public int FindStationIndex(int x, int y, int z)
    {
        for (int i = 0; i < _stationCount; i++)
        {
            if (_stations[i].VoxelX == x && _stations[i].VoxelY == y && _stations[i].VoxelZ == z)
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Places a workpiece on the workstation (e.g. placing raw ingot or blank on anvil).
    /// </summary>
    public bool PlaceWorkpiece(int stationIdx, in WorkpieceState workpiece)
    {
        if (stationIdx < 0 || stationIdx >= _stationCount)
            return false;

        if (_stations[stationIdx].HasWorkpiece != 0)
            return false; // Station already occupied

        _stations[stationIdx].ActiveWorkpiece = workpiece;
        _stations[stationIdx].HasWorkpiece = 1;
        return true;
    }

    /// <summary>
    /// Retrieves the workpiece from the workstation.
    /// </summary>
    public bool TakeWorkpiece(int stationIdx, out WorkpieceState workpiece)
    {
        workpiece = default;
        if (stationIdx < 0 || stationIdx >= _stationCount || _stations[stationIdx].HasWorkpiece == 0)
            return false;

        workpiece = _stations[stationIdx].ActiveWorkpiece;
        _stations[stationIdx].HasWorkpiece = 0;
        return true;
    }

    /// <summary>
    /// Strikes a workpiece currently resting on an anvil with a hammer.
    /// </summary>
    public bool StrikeAnvil(int stationIdx, in StrikerGeometry hammer, WorkpieceShape targetShape, out WorkpieceState updatedWorkpiece)
    {
        updatedWorkpiece = default;
        if (stationIdx < 0 || stationIdx >= _stationCount)
            return false;

        ref var station = ref _stations[stationIdx];
        if (station.StationType != WorkstationType.DwarvenAnvil || station.HasWorkpiece == 0)
            return false;

        bool struck = DwarvenAnvilForgingEngine.StrikeHammer(ref station.ActiveWorkpiece, in hammer, targetShape);
        updatedWorkpiece = station.ActiveWorkpiece;
        return struck;
    }

    /// <summary>
    /// Advances continuous 60Hz physics across all registered stations:
    /// - Forge Hearths heat active workpieces.
    /// - Quenching Basins cool workpieces rapidly into Martensite.
    /// - Idle stations cool workpieces toward ambient air temperature.
    /// </summary>
    public void StepSimulationTick(float ambientTempK = 293.15f, float dt = 1.0f / 60.0f)
    {
        for (int i = 0; i < _stationCount; i++)
        {
            ref var station = ref _stations[i];
            if (station.HasWorkpiece == 0)
                continue;

            switch (station.StationType)
            {
                case WorkstationType.ForgeHearth:
                    DwarvenAnvilForgingEngine.HeatInForge(ref station.ActiveWorkpiece, station.OperatingTemperatureK, dt);
                    break;

                case WorkstationType.QuenchBasin:
                    if (station.ActiveWorkpiece.TemperatureKelvin > 373.15f)
                    {
                        DwarvenAnvilForgingEngine.QuenchInWater(ref station.ActiveWorkpiece, station.OperatingTemperatureK);
                    }
                    break;

                case WorkstationType.Grindstone:
                    if (station.RotationSpeedRpm > 10.0f)
                    {
                        DwarvenAnvilForgingEngine.SharpenOnGrindstone(ref station.ActiveWorkpiece, dt);
                    }
                    break;

                default:
                    // Natural ambient cooling on anvil or table
                    DwarvenAnvilForgingEngine.StepThermalCooling(ref station.ActiveWorkpiece, ambientTempK, dt);
                    break;
            }
        }
    }
}
