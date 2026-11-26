// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Acoustics
// File: AcousticWaveTypes.cs
// Purpose: Unmanaged data types and structs for 3D finite-difference wave equation
//          volumetric sound propagation, barrier absorption, and occlusion.
// ============================================================================

using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Acoustics;

/// <summary>
/// Unmanaged 16-byte state of an individual acoustic grid cell.
/// Pack = 4, 16 bytes exact.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcousticCellState
{
    public float Pressure;
    public float PreviousPressure;
    public float AbsorptionCoeff; // 0.0 (reflective stone) to 1.0 (dead acoustic chamber)
    public byte MediumType;       // 0: Air, 1: Rock, 2: Water, 3: Soil, 4: Timber
    public byte IsSolid;          // 0: Air/Fluid passable, 1: Solid obstacle
    public ushort MaterialId;
}

/// <summary>
/// Point impulse source generating acoustic pressure waves in the grid.
/// Pack = 4, 24 bytes exact.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcousticImpulseSource
{
    public int GridX;
    public int GridY;
    public int GridZ;
    public float FrequencyHz;
    public float PeakAmplitude;
    public float RemainingSeconds;
}

/// <summary>
/// Evaluated acoustic listener sample at an avatar ear coordinate.
/// Pack = 4, 16 bytes exact.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcousticListenerSample
{
    public float PerceivedAmplitudeRms;
    public float PerceivedDecibelsSpl;
    public float OcclusionFactor; // 0.0 = direct line of sight, 1.0 = fully muffled
    public float ReverberationEnergy;
}
