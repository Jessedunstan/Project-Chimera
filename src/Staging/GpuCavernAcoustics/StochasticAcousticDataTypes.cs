using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.GpuCavernAcoustics;

/// <summary>
/// Unmanaged descriptor of an acoustic sound particle / ray during stochastic tracing.
/// Pack = 4, exactly 32 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcousticRay
{
    public Vector3 Origin;         // 12 bytes
    public Vector3 Direction;      // 12 bytes
    public float RemainingEnergy;  // 4 bytes: 1.0 -> 0.0
    public float DistanceTraveled; // 4 bytes: cumulative path length (m)
}

/// <summary>
/// Output spatial audio binaural DSP parameters feeding presentation 3D listener bus.
/// Pack = 4, exactly 32 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BinauralSpatialAudioProfile
{
    public float LeftEarGain;            // 0.0 -> 1.5 linear amplitude
    public float RightEarGain;           // 0.0 -> 1.5 linear amplitude
    public float InterauralDelayMs;      // Time difference between ears (-0.7ms to +0.7ms)
    public float DominantAzimuthDeg;     // -180 to +180 deg (horizontal arrival angle)
    public float DiffuseEnergyRatio;     // Fraction of energy arriving as late diffuse wash
    public float MeanFreePathMeters;     // Characteristic acoustic cavern dimension (4V/A)
    public float ReverberantClarityC80;  // 4 bytes: C80 early-to-late energy ratio (dB)
    public byte ReflectionRayCount;      // Number of traced reflection paths
    public byte PrimaryArrivalOctant;    // 0..7 octant index
    public ushort Reserved;              // Alignment padding to 32 bytes
}
