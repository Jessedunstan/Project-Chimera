using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.GranularMechanics;

/// <summary>
/// 3D discrete continuum grid for quarry rubble, gravel avalanches, and talus mountains.
/// Implements mass-conserving Mohr-Coulomb shear yielding and kinetic sieving with 0 GC allocations.
/// </summary>
public sealed class GranularContinuumGrid
{
    private static readonly (int dx, int dz)[] Neighbors = new (int, int)[]
    {
        (-1, 0), (1, 0), (0, -1), (0, 1)
    };

    private readonly int _dimX;
    private readonly int _dimY;
    private readonly int _dimZ;
    private readonly int _totalCells;

    private readonly GranularCellState[] _cellsA;
    private readonly GranularCellState[] _cellsB;
    private bool _useBufferA = true;

    public int DimX => _dimX;
    public int DimY => _dimY;
    public int DimZ => _dimZ;
    public int TotalCells => _totalCells;

    public ReadOnlySpan<GranularCellState> CurrentCells => _useBufferA ? _cellsA : _cellsB;

    public GranularContinuumGrid(int dimX, int dimY, int dimZ)
    {
        if (dimX <= 0 || dimY <= 0 || dimZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        _dimX = dimX;
        _dimY = dimY;
        _dimZ = dimZ;
        _totalCells = dimX * dimY * dimZ;

        _cellsA = new GranularCellState[_totalCells];
        _cellsB = new GranularCellState[_totalCells];

        for (int i = 0; i < _totalCells; i++)
        {
            _cellsA[i] = GranularCellState.Air;
            _cellsB[i] = GranularCellState.Air;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => x + _dimX * (y + _dimY * z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        x >= 0 && x < _dimX && y >= 0 && y < _dimY && z >= 0 && z < _dimZ;

    public GranularCellState GetCell(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return GranularCellState.Air;
        return (_useBufferA ? _cellsA : _cellsB)[GetIndex(x, y, z)];
    }

    public void SetCell(int x, int y, int z, GranularCellState state)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        _cellsA[idx] = state;
        _cellsB[idx] = state;
    }

    /// <summary>
    /// Executes a single 60Hz discrete continuum simulation tick.
    /// Evaluates Mohr-Coulomb failure, angle-of-repose cascade, and optional vibrational sieving.
    /// Zero heap allocations.
    /// </summary>
    public void Tick(float dtSeconds, float vibrationalAccelMs2 = 0f)
    {
        GranularCellState[] readBuf = _useBufferA ? _cellsA : _cellsB;
        GranularCellState[] writeBuf = _useBufferA ? _cellsB : _cellsA;

        // Copy forward state
        Array.Copy(readBuf, writeBuf, _totalCells);

        // 1. Evaluate downward gravity and angle of repose lateral relaxation
        for (int y = 0; y < _dimY; y++)
        {
            for (int z = 0; z < _dimZ; z++)
            {
                for (int x = 0; x < _dimX; x++)
                {
                    int srcIdx = GetIndex(x, y, z);
                    ref GranularCellState cell = ref writeBuf[srcIdx];
                    if (cell.IsAir) continue;

                    // Check downward fall (free void below)
                    if (y > 0)
                    {
                        int belowIdx = GetIndex(x, y - 1, z);
                        if (writeBuf[belowIdx].IsAir)
                        {
                            writeBuf[belowIdx] = cell;
                            writeBuf[srcIdx] = GranularCellState.Air;
                            continue;
                        }
                    }

                    // Check lateral slope stability against angle of repose
                    for (int n = 0; n < Neighbors.Length; n++)
                    {
                        int nx = x + Neighbors[n].dx;
                        int nz = z + Neighbors[n].dz;

                        if (!InBounds(nx, y, nz)) continue;

                        int neighborIdx = GetIndex(nx, y, nz);
                        // If neighbor is air and space below neighbor is solid or boundary: check slope
                        if (writeBuf[neighborIdx].IsAir && y > 0)
                        {
                            int neighborBelowIdx = GetIndex(nx, y - 1, nz);
                            if (writeBuf[neighborBelowIdx].IsAir)
                            {
                                // Slope is >= 45 degrees (drop of 1 over distance 1)
                                bool unstable = MohrCoulombSolver.IsSlopeUnstable(
                                    heightDeltaMeters: 1.0f,
                                    horizontalDistanceMeters: 1.0f,
                                    reposeAngleDeg: cell.InternalFrictionAngleDeg);

                                if (unstable)
                                {
                                    // Cascade cell to neighbor below
                                    cell.Flags |= GranularCellFlags.Yielded;
                                    writeBuf[neighborBelowIdx] = cell;
                                    writeBuf[srcIdx] = GranularCellState.Air;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
        }

        // 2. Step kinetic sieving / Brazil nut segregation if vibrational excitation is active
        if (vibrationalAccelMs2 > KineticSievingKernel.GravitationalAccel)
        {
            Span<GranularCellState> col = stackalloc GranularCellState[_dimY];

            for (int z = 0; z < _dimZ; z++)
            {
                for (int x = 0; x < _dimX; x++)
                {
                    for (int y = 0; y < _dimY; y++)
                    {
                        col[y] = writeBuf[GetIndex(x, y, z)];
                    }

                    KineticSievingKernel.StepColumnSegregation(col, vibrationalAccelMs2, dtSeconds);

                    for (int y = 0; y < _dimY; y++)
                    {
                        writeBuf[GetIndex(x, y, z)] = col[y];
                    }
                }
            }
        }

        // Swap buffers
        _useBufferA = !_useBufferA;
    }
}
