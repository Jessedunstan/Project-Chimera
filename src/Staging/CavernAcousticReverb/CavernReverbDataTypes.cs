using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.CavernAcousticReverb;

/// <summary>
/// Unmanaged spatial acoustic geometric sample extracted from local voxel cavern topology.
/// Pack = 4, exactly 32 bytes for zero-allocation cache-line residency.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CavernAcousticSampleRecord
{
    public float AirVolumeCubicMeters;
    public float ExposedSurfaceAreaSqMeters;
    public float MeanAbsorptionCoefficient; // Alpha bar: 0.01 (stone) -> 0.35 (fungal moss)
    public float MeanWallDistanceMeters;
    public MaterialId DominantBoundaryMaterial;
    public byte BoundaryFaceCount;
    public byte HasWaterFloor;
    public byte Padding;
    public float AirTemperatureKelvin;

    public static CavernAcousticSampleRecord Create(
        float volume,
        float surfaceArea,
        float meanAlpha,
        float meanWallDist,
        MaterialId dominantMaterial,
        byte faceCount,
        bool hasWater = false,
        float tempK = 288.15f)
    {
        return new CavernAcousticSampleRecord
        {
            AirVolumeCubicMeters = volume,
            ExposedSurfaceAreaSqMeters = surfaceArea,
            MeanAbsorptionCoefficient = Math.Clamp(meanAlpha, 0.005f, 0.95f),
            MeanWallDistanceMeters = Math.Max(0.5f, meanWallDist),
            DominantBoundaryMaterial = dominantMaterial,
            BoundaryFaceCount = faceCount,
            HasWaterFloor = (byte)(hasWater ? 1 : 0),
            Padding = 0,
            AirTemperatureKelvin = tempK
        };
    }
}

/// <summary>
/// Output audio DSP reverb parameters feeding presentation spatial audio buses.
/// Pack = 4, exactly 24 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CavernReverbParameters
{
    public float ReverberationTimeRt60Sec; // T60: time for SPL to decay by 60 dB
    public float EarlyReflectionDelayMs;    // Initial time delay gap (ITDG)
    public float WetMixRatio;               // 0.0 (dry) -> 1.0 (fully wet echo)
    public float LowPassCutoffHz;           // High-frequency absorption damping
    public float ClarityIndexC80Db;         // C80: ratio of early to late acoustic energy
    public byte IsValid;
    public byte IsEyringModelUsed;          // 0 = Sabine, 1 = Eyring-Norris
    public ushort Padding;

    public readonly bool Valid => IsValid != 0;
}
