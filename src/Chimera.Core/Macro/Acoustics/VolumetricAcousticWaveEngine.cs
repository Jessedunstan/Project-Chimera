// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Acoustics
// File: VolumetricAcousticWaveEngine.cs
// Purpose: 3D Finite-Difference Time-Domain (FDTD) wave equation solver
//          governing sound pressure propagation, barrier reflection, attenuation,
//          and barrier occlusion with 0-byte steady-state GC allocation.
// ============================================================================

using System;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Macro.Acoustics;

public sealed class VolumetricAcousticWaveEngine
{
    public const float SpeedOfSoundAirMs = 343.0f;
    public const float AirReferencePressurePa = 20e-6f; // 20 uPa (0 dB SPL)

    private readonly int _dimX;
    private readonly int _dimY;
    private readonly int _dimZ;
    private readonly float _cellSizeMeters;

    private readonly AcousticCellState[] _cells;
    private readonly float[] _nextPressureBuffer;

    public int DimX => _dimX;
    public int DimY => _dimY;
    public int DimZ => _dimZ;
    public float CellSizeMeters => _cellSizeMeters;

    public VolumetricAcousticWaveEngine(int dimX, int dimY, int dimZ, float cellSizeMeters = 1.0f)
    {
        _dimX = Math.Max(4, dimX);
        _dimY = Math.Max(4, dimY);
        _dimZ = Math.Max(4, dimZ);
        _cellSizeMeters = Math.Max(0.1f, cellSizeMeters);

        int total = _dimX * _dimY * _dimZ;
        _cells = new AcousticCellState[total];
        _nextPressureBuffer = new float[total];

        // Initialize default air medium
        for (int i = 0; i < total; i++)
        {
            _cells[i] = new AcousticCellState
            {
                Pressure = 0f,
                PreviousPressure = 0f,
                AbsorptionCoeff = 0.05f, // Air attenuation
                MediumType = 0,          // Air
                IsSolid = 0,
                MaterialId = 0
            };
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => (y * _dimZ + z) * _dimX + x;

    public void SetSolidObstacle(int x, int y, int z, byte mediumType, float absorptionCoeff, ushort materialId)
    {
        if (x < 0 || x >= _dimX || y < 0 || y >= _dimY || z < 0 || z >= _dimZ)
            return;

        int idx = GetIndex(x, y, z);
        _cells[idx].IsSolid = 1;
        _cells[idx].MediumType = mediumType;
        _cells[idx].AbsorptionCoeff = Math.Clamp(absorptionCoeff, 0.01f, 0.99f);
        _cells[idx].MaterialId = materialId;
        _cells[idx].Pressure = 0f;
        _cells[idx].PreviousPressure = 0f;
    }

    public void InjectImpulse(int x, int y, int z, float amplitudePa)
    {
        if (x < 0 || x >= _dimX || y < 0 || y >= _dimY || z < 0 || z >= _dimZ)
            return;

        int idx = GetIndex(x, y, z);
        _cells[idx].Pressure += amplitudePa;
    }

    /// <summary>
    /// Executes a discrete acoustic time-step solving the 3D finite-difference wave equation:
    /// p^{n+1} = 2*p^n - p^{n-1} + C^2 * Lap(p^n) - damping * p^n
    /// Operates with ZERO heap allocations.
    /// </summary>
    public void StepSimulation(float dtSeconds, float dampingFactor = 0.002f)
    {
        // Courant factor C = c * dt / dx <= 1 / sqrt(3) ~ 0.577 for numerical stability
        float c = SpeedOfSoundAirMs;
        float cSquaredDt2OverDx2 = (c * c * dtSeconds * dtSeconds) / (_cellSizeMeters * _cellSizeMeters);
        // Clamp to stable CFL limit
        cSquaredDt2OverDx2 = MathF.Min(0.333f, cSquaredDt2OverDx2);

        int strideZ = _dimX;
        int strideY = _dimX * _dimZ;

        for (int y = 1; y < _dimY - 1; y++)
        {
            int yOffset = y * strideY;
            for (int z = 1; z < _dimZ - 1; z++)
            {
                int zOffset = yOffset + z * strideZ;
                for (int x = 1; x < _dimX - 1; x++)
                {
                    int idx = zOffset + x;
                    ref readonly var cell = ref _cells[idx];

                    if (cell.IsSolid != 0)
                    {
                        // Highly attenuated inside solid boundaries
                        _nextPressureBuffer[idx] = cell.Pressure * 0.10f;
                        continue;
                    }

                    // 6-point 3D Laplacian
                    float laplacian =
                        _cells[idx + 1].Pressure + _cells[idx - 1].Pressure +
                        _cells[idx + strideZ].Pressure + _cells[idx - strideZ].Pressure +
                        _cells[idx + strideY].Pressure + _cells[idx - strideY].Pressure -
                        (6.0f * cell.Pressure);

                    // Wave equation with absorption
                    float effectiveDamping = dampingFactor + (cell.AbsorptionCoeff * 0.05f);
                    float nextP = (2.0f * cell.Pressure) - cell.PreviousPressure + (cSquaredDt2OverDx2 * laplacian) - (effectiveDamping * cell.Pressure);
                    _nextPressureBuffer[idx] = nextP;
                }
            }
        }

        // Swap buffers and commit
        int total = _dimX * _dimY * _dimZ;
        for (int i = 0; i < total; i++)
        {
            _cells[i].PreviousPressure = _cells[i].Pressure;
            _cells[i].Pressure = _nextPressureBuffer[i];
        }
    }

    /// <summary>
    /// Samples acoustic pressure at listener location and derives Sound Pressure Level (SPL dB) and Occlusion.
    /// Allocates ZERO heap memory.
    /// </summary>
    public void SampleListener(int listenerX, int listenerY, int listenerZ, int sourceX, int sourceY, int sourceZ, out AcousticListenerSample sample)
    {
        sample = default;
        if (listenerX < 0 || listenerX >= _dimX || listenerY < 0 || listenerY >= _dimY || listenerZ < 0 || listenerZ >= _dimZ)
            return;

        int idx = GetIndex(listenerX, listenerY, listenerZ);
        float p = MathF.Abs(_cells[idx].Pressure);
        sample.PerceivedAmplitudeRms = p * 0.7071f;

        // SPL dB = 20 * log10(p_rms / p_ref)
        if (sample.PerceivedAmplitudeRms > AirReferencePressurePa)
        {
            sample.PerceivedDecibelsSpl = 20.0f * MathF.Log10(sample.PerceivedAmplitudeRms / AirReferencePressurePa);
            sample.PerceivedDecibelsSpl = Math.Clamp(sample.PerceivedDecibelsSpl, 0f, 160f);
        }
        else
        {
            sample.PerceivedDecibelsSpl = 0f;
        }

        // Calculate line-of-sight barrier occlusion count
        int solidSteps = 0;
        int totalSteps = Math.Max(1, Math.Max(Math.Abs(listenerX - sourceX), Math.Max(Math.Abs(listenerY - sourceY), Math.Abs(listenerZ - sourceZ))));

        for (int step = 0; step <= totalSteps; step++)
        {
            float t = (float)step / totalSteps;
            int sx = (int)MathF.Round(sourceX + (listenerX - sourceX) * t);
            int sy = (int)MathF.Round(sourceY + (listenerY - sourceY) * t);
            int sz = (int)MathF.Round(sourceZ + (listenerZ - sourceZ) * t);

            if (sx >= 0 && sx < _dimX && sy >= 0 && sy < _dimY && sz >= 0 && sz < _dimZ)
            {
                if (_cells[GetIndex(sx, sy, sz)].IsSolid != 0)
                {
                    solidSteps++;
                }
            }
        }

        sample.OcclusionFactor = Math.Clamp((float)solidSteps / MathF.Max(1.0f, totalSteps * 0.35f), 0f, 1.0f);
        sample.ReverberationEnergy = p * p;
    }
}
