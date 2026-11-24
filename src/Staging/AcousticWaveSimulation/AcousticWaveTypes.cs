using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.AcousticWaveSimulation;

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

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcousticListenerSample
{
    public float PerceivedAmplitudeRms;
    public float PerceivedDecibelsSpl;
    public float OcclusionFactor; // 0.0 = direct line of sight, 1.0 = fully muffled
    public float ReverberationEnergy;
}
