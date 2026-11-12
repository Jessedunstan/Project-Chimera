using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.MicroSeismicAcoustics;

/// <summary>
/// Unmanaged 16-byte state record for subterranean micro-seismic acoustic wave propagation.
/// Tracks acoustic wave pressure (0..255), resonant frequency, rock micro-strain, and acoustic impedance.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 16)]
public struct AcousticVoxelState : IEquatable<AcousticVoxelState>
{
    [FieldOffset(0)] public ushort MaterialCode;
    [FieldOffset(2)] public byte AcousticPressureByte;    // 0..255 = 0..500 Pa acoustic wave amplitude
    [FieldOffset(3)] public byte AcousticFrequencyHz;      // 0..255 Hz dominant vibration frequency
    [FieldOffset(4)] public byte MicroStrainByte;          // 0..255 accumulated fissure strain
    [FieldOffset(5)] public byte SeismicResonanceByte;     // 0..255 structural collapse resonance
    [FieldOffset(6)] public ushort AcousticImpedanceKPaS;  // Z = rho * c in kPa*s/m
    [FieldOffset(8)] public ushort Flags;                  // bit 0: isSolid, bit 1: isEmitter, bit 2: isCavity
    [FieldOffset(10)] public ushort EnergyJoulesQuanta;    // Discrete seismic energy quanta
    [FieldOffset(12)] public uint UpdateTick;

    public float AcousticPressurePa => AcousticPressureByte * (500.0f / 255.0f);
    public float MicroStrain => MicroStrainByte / 255.0f;
    public float SeismicResonanceSlider => SeismicResonanceByte / 255.0f;
    public bool IsSolid => (Flags & 0x01) != 0;
    public bool IsEmitter => (Flags & 0x02) != 0;
    public bool IsCavity => (Flags & 0x04) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public AcousticVoxelState(ushort materialCode, byte acousticPressure = 0, byte frequencyHz = 0, byte microStrain = 0, byte resonance = 0, ushort impedance = 14500, bool isSolid = true, bool isEmitter = false, bool isCavity = false)
    {
        MaterialCode = materialCode;
        AcousticPressureByte = acousticPressure;
        AcousticFrequencyHz = frequencyHz;
        MicroStrainByte = microStrain;
        SeismicResonanceByte = resonance;
        AcousticImpedanceKPaS = impedance;
        ushort flags = 0;
        if (isSolid) flags |= 0x01;
        if (isEmitter) flags |= 0x02;
        if (isCavity) flags |= 0x04;
        Flags = flags;
        EnergyJoulesQuanta = 0;
        UpdateTick = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(AcousticVoxelState other) =>
        MaterialCode == other.MaterialCode &&
        AcousticPressureByte == other.AcousticPressureByte &&
        AcousticFrequencyHz == other.AcousticFrequencyHz &&
        MicroStrainByte == other.MicroStrainByte;

    public override bool Equals(object? obj) => obj is AcousticVoxelState other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(MaterialCode, AcousticPressureByte, AcousticFrequencyHz, MicroStrainByte);
}

/// <summary>
/// Unmanaged 32-byte Runic Micro-Seismic Resonator sensor record.
/// Anchored into stone voxels to measure acoustic strain waves and light up runic glyphs as warning signals.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct RunicResonatorSensor
{
    public Vector3 Position;              // 12 bytes
    public float MeasuredPressurePa;      // Current acoustic pressure amplitude
    public float MeasuredFrequencyHz;     // Frequency of vibration
    public float WarningRiskSlider;       // 0.0 Calm <-> 1.0 Imminent Cave-In
    public byte RunicGlowByte;            // 0..255 visual rune luminance
    public byte AlarmTriggered;           // 0 or 1
    public ushort Pad;
    public ulong PulsesDetected;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RunicResonatorSensor(Vector3 position)
    {
        Position = position;
        MeasuredPressurePa = 0f;
        MeasuredFrequencyHz = 0f;
        WarningRiskSlider = 0f;
        RunicGlowByte = 0;
        AlarmTriggered = 0;
        Pad = 0;
        PulsesDetected = 0;
    }
}

/// <summary>
/// Pure C# discrete 60Hz Subterranean Micro-Seismic Acoustics & Warning Signal Engine.
/// Simulates:
/// 1. 3D acoustic impedance wave propagation and attenuation through solid rock vs cavern air.
/// 2. Micro-fracturing acoustic emissions in over-stressed rock ceilings.
/// 3. Canary acoustic panic response scaling continuously in [0.0..1.0].
/// 4. Runic micro-seismic resonator early warning telemetry.
/// Strictly 0-byte steady-state GC allocation across inner loops.
/// </summary>
public sealed class MicroSeismicAcousticsEngine
{
    public const float DeltaTime = 1.0f / 60.0f; // Discrete 60Hz tick
    public const float AirImpedance = 415.0f;     // Pa*s/m (air)
    public const float GraniteImpedance = 16500.0f; // Pa*s/m (granite rock)
    public const float WaveDampingRock = 0.94f;   // Energy transmission factor per tick
    public const float PanicThresholdPa = 80.0f;  // Canary alarm threshold in Pa

    public readonly int DimX;
    public readonly int DimY;
    public readonly int DimZ;

    private readonly AcousticVoxelState[] _gridA;
    private readonly AcousticVoxelState[] _gridB;
    private bool _useGridA = true;

    private RunicResonatorSensor[] _sensors;
    private int _sensorCount = 0;

    public ulong SimulationTicks { get; private set; }
    public float CanaryPanicSlider { get; private set; } // 0.0 Calm <-> 1.0 Screeching Panic
    public bool CanaryAlarmActive => CanaryPanicSlider > 0.65f;

    public MicroSeismicAcousticsEngine(int dimX = 16, int dimY = 16, int dimZ = 16)
    {
        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;

        int totalCells = dimX * dimY * dimZ;
        _gridA = new AcousticVoxelState[totalCells];
        _gridB = new AcousticVoxelState[totalCells];
        _sensors = new RunicResonatorSensor[16];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Index(int x, int y, int z) => (y * DimZ + z) * DimX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref AcousticVoxelState GetVoxel(int x, int y, int z)
    {
        var current = _useGridA ? _gridA : _gridB;
        return ref current[Index(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetVoxel(int x, int y, int z, in AcousticVoxelState state)
    {
        var current = _useGridA ? _gridA : _gridB;
        current[Index(x, y, z)] = state;
    }

    public int AddSensor(in RunicResonatorSensor sensor)
    {
        if (_sensorCount >= _sensors.Length)
        {
            Array.Resize(ref _sensors, _sensors.Length * 2);
        }
        int id = _sensorCount++;
        _sensors[id] = sensor;
        return id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref RunicResonatorSensor GetSensor(int id)
    {
        return ref _sensors[id];
    }

    public int SensorCount => _sensorCount;

    /// <summary>
    /// Injects an acoustic micro-seismic stress pulse into a rock voxel (e.g. micro-cracking ceiling).
    /// </summary>
    public void InjectMicroSeismicPulse(int x, int y, int z, float pressurePa, byte frequencyHz)
    {
        ref var cell = ref GetVoxel(x, y, z);
        byte pressureByte = (byte)Math.Clamp((int)(pressurePa * (255.0f / 500.0f)), 0, 255);
        cell.AcousticPressureByte = Math.Max(cell.AcousticPressureByte, pressureByte);
        cell.AcousticFrequencyHz = frequencyHz;
        cell.Flags |= 0x02; // isEmitter
    }

    /// <summary>
    /// Executes a single discrete 60Hz tick of micro-seismic wave propagation and sensor detection.
    /// Strictly 0 heap allocations.
    /// </summary>
    public void StepSimulationTick(ulong microTickIndex)
    {
        SimulationTicks++;

        var readGrid = _useGridA ? _gridA : _gridB;
        var writeGrid = _useGridA ? _gridB : _gridA;

        Array.Copy(readGrid, writeGrid, readGrid.Length);

        float maxDetectedPressure = 0f;

        // 1. 3D Wave Attenuation & Impedance Coupling Across Cardinal Neighbors
        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int idx = Index(x, y, z);
                    ref var cell = ref writeGrid[idx];

                    if (cell.AcousticPressureByte == 0 && !cell.IsEmitter)
                        continue;

                    float pCurrent = cell.AcousticPressurePa;

                    // Wave dispersion to 6 cardinal neighbors
                    float propagatedPressure = pCurrent * (cell.IsSolid ? WaveDampingRock : 0.70f);

                    if (propagatedPressure > 2.0f)
                    {
                        PropagateToNeighbor(readGrid, writeGrid, x - 1, y, z, propagatedPressure, cell.AcousticFrequencyHz, cell.AcousticImpedanceKPaS);
                        PropagateToNeighbor(readGrid, writeGrid, x + 1, y, z, propagatedPressure, cell.AcousticFrequencyHz, cell.AcousticImpedanceKPaS);
                        PropagateToNeighbor(readGrid, writeGrid, x, y - 1, z, propagatedPressure, cell.AcousticFrequencyHz, cell.AcousticImpedanceKPaS);
                        PropagateToNeighbor(readGrid, writeGrid, x, y + 1, z, propagatedPressure, cell.AcousticFrequencyHz, cell.AcousticImpedanceKPaS);
                        PropagateToNeighbor(readGrid, writeGrid, x, y, z - 1, propagatedPressure, cell.AcousticFrequencyHz, cell.AcousticImpedanceKPaS);
                        PropagateToNeighbor(readGrid, writeGrid, x, y, z + 1, propagatedPressure, cell.AcousticFrequencyHz, cell.AcousticImpedanceKPaS);
                    }

                    // Attenuate current cell energy over time
                    cell.AcousticPressureByte = (byte)(cell.AcousticPressureByte * 0.88f);

                    // If under extreme cyclic pressure (>150 Pa), accumulate rock micro-strain
                    if (cell.IsSolid && pCurrent > 150.0f && cell.MicroStrainByte < 255)
                    {
                        cell.MicroStrainByte = (byte)Math.Min(255, cell.MicroStrainByte + 1);
                        cell.SeismicResonanceByte = (byte)Math.Min(255, (int)(cell.MicroStrain * 255.0f));
                    }
                }
            }
        }

        // 2. Sample Sensors (Runic Micro-Seismic Resonators)
        for (int i = 0; i < _sensorCount; i++)
        {
            ref var sensor = ref _sensors[i];

            int sx = Math.Clamp((int)sensor.Position.X, 0, DimX - 1);
            int sy = Math.Clamp((int)sensor.Position.Y, 0, DimY - 1);
            int sz = Math.Clamp((int)sensor.Position.Z, 0, DimZ - 1);

            ref var cell = ref writeGrid[Index(sx, sy, sz)];
            float pMeasured = cell.AcousticPressurePa;

            sensor.MeasuredPressurePa = MathF.Max(pMeasured, sensor.MeasuredPressurePa * 0.92f);
            sensor.MeasuredFrequencyHz = cell.AcousticFrequencyHz;

            // Warning Risk Slider: scales continuously from 0.0 (0 Pa) to 1.0 (200 Pa)
            float risk = Math.Clamp(sensor.MeasuredPressurePa / 200.0f, 0.0f, 1.0f);
            sensor.WarningRiskSlider = risk;
            sensor.RunicGlowByte = (byte)(risk * 255.0f);

            if (risk > 0.5f)
            {
                sensor.AlarmTriggered = 1;
                sensor.PulsesDetected++;
            }
            else
            {
                sensor.AlarmTriggered = 0;
            }

            if (sensor.MeasuredPressurePa > maxDetectedPressure)
            {
                maxDetectedPressure = sensor.MeasuredPressurePa;
            }
        }

        // 3. Canary Acoustic Panic Slider Continuous Scaling
        float targetCanaryPanic = Math.Clamp(maxDetectedPressure / PanicThresholdPa, 0.0f, 1.0f);
        if (targetCanaryPanic > CanaryPanicSlider)
        {
            // Rapid arousal on shockwave
            CanaryPanicSlider = MathF.Min(1.0f, CanaryPanicSlider + (targetCanaryPanic - CanaryPanicSlider) * 0.45f);
        }
        else
        {
            // Slow calming down
            CanaryPanicSlider = MathF.Max(0.0f, CanaryPanicSlider - (0.015f));
        }

        // Ping-pong buffer swap
        _useGridA = !_useGridA;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void PropagateToNeighbor(AcousticVoxelState[] readGrid, AcousticVoxelState[] writeGrid, int nx, int ny, int nz, float sourcePressure, byte frequencyHz, ushort sourceImpedance)
    {
        if (nx < 0 || nx >= DimX || ny < 0 || ny >= DimY || nz < 0 || nz >= DimZ)
            return;

        int nIdx = Index(nx, ny, nz);
        ref var neighbor = ref writeGrid[nIdx];

        // Acoustic transmission coefficient across impedance mismatch: T = 2*Z2 / (Z1 + Z2)
        float z1 = sourceImpedance;
        float z2 = neighbor.AcousticImpedanceKPaS;
        float transmission = (2.0f * z2) / (z1 + z2);
        transmission = Math.Clamp(transmission, 0.05f, 1.0f);

        float receivedPressure = sourcePressure * transmission * 0.22f; // Distributed to 6 directions
        byte receivedByte = (byte)Math.Clamp((int)(receivedPressure * (255.0f / 500.0f)), 0, 255);

        if (receivedByte > neighbor.AcousticPressureByte)
        {
            neighbor.AcousticPressureByte = receivedByte;
            neighbor.AcousticFrequencyHz = frequencyHz;
        }
    }
}
