using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.WorldGen.MacroGeometry;

/// <summary>
/// Unmanaged data cell representing a single hydrological point in the drainage network.
/// </summary>
public struct DrainageCell
{
    public float BedrockElevation;     // Original terrain elevation (m)
    public float IncisedElevation;     // Elevation after stream power incision (m)
    public float WaterSurfaceElevation; // Top surface of standing/flowing water (m)
    public float AccumulatedFlow;      // A(x, z): Runoff catchment area (units of rainfall)
    public float SlopeGradient;        // Local slope |nabla z|
    public float IncisionDepth;        // Vertical canyon cut depth (m)
    public int DownhillIndex;          // Receiver cell index (-1 if local minimum or sink)
    public bool IsLake;                // Submerged in pooled depression lake
    public bool IsRiver;               // Active surface river channel
    public bool IsSpillway;            // Lake saddle breach outlet point
}

/// <summary>
/// Dwarf Fortress Fluvial Simulation & Drainage Network Graph.
/// Implements:
/// 1. D8 steepest-descent runoff routing & rainfall accumulation A(x, z).
/// 2. Stream Power Law canyon incision: E = K * A^m * |nabla z|^n.
/// 3. Tectonic depression & lake basin solver with saddle pass spillway breach.
/// Pre-allocates working buffers to guarantee 0-byte steady-state GC allocations during tick loops.
/// </summary>
public sealed class HydrologicalDrainageGraph
{
    private readonly int _width;
    private readonly int _length;
    private readonly int _totalCells;

    // Pre-allocated flat buffers for zero GC runtime execution
    private readonly DrainageCell[] _cells;
    private readonly int[] _sortedIndices;
    private readonly bool[] _visited;
    private readonly int[] _basinQueue;

    // Stream Power Law constants
    public float StreamPowerK { get; set; } = 0.14f;       // Erodibility coefficient
    public float StreamPowerM { get; set; } = 0.50f;       // Drainage area exponent
    public float StreamPowerN { get; set; } = 1.00f;       // Slope gradient exponent
    public float MaxIncisionDepth { get; set; } = 18.0f;   // Max canyon gorge cut
    public float RiverFlowThreshold { get; set; } = 14.0f; // Minimum accumulated flow to form visible river

    public int Width => _width;
    public int Length => _length;
    public int TotalCells => _totalCells;

    public HydrologicalDrainageGraph(int width, int length)
    {
        if (width <= 0 || length <= 0)
            throw new ArgumentOutOfRangeException("Width and length must be positive.");

        _width = width;
        _length = length;
        _totalCells = width * length;

        _cells = new DrainageCell[_totalCells];
        _sortedIndices = new int[_totalCells];
        _visited = new bool[_totalCells];
        _basinQueue = new int[_totalCells];

        for (int i = 0; i < _totalCells; i++)
        {
            _sortedIndices[i] = i;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int ToIndex(int x, int z) => z * _width + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (int X, int Z) FromIndex(int index) => (index % _width, index / _width);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref DrainageCell GetCell(int x, int z) => ref _cells[ToIndex(x, z)];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref DrainageCell GetCellByIndex(int index) => ref _cells[index];

    /// <summary>
    /// Initializes elevation field from a custom height generator function without allocating heap objects.
    /// </summary>
    public void InitializeElevations(Func<int, int, float> elevationProvider)
    {
        for (int z = 0; z < _length; z++)
        {
            for (int x = 0; x < _width; x++)
            {
                int idx = ToIndex(x, z);
                float h = elevationProvider(x, z);
                _cells[idx].BedrockElevation = h;
                _cells[idx].IncisedElevation = h;
                _cells[idx].WaterSurfaceElevation = h;
                _cells[idx].AccumulatedFlow = 1.0f; // Base uniform rainfall
                _cells[idx].SlopeGradient = 0.0f;
                _cells[idx].IncisionDepth = 0.0f;
                _cells[idx].DownhillIndex = -1;
                _cells[idx].IsLake = false;
                _cells[idx].IsRiver = false;
                _cells[idx].IsSpillway = false;
            }
        }
    }

    /// <summary>
    /// Executes the complete 3-stage fluvial geomorphology simulation:
    /// Stage 1: D8 steepest-descent routing & flow accumulation.
    /// Stage 2: Depression lake detection & lowest saddle spillway breach.
    /// Stage 3: Stream Power Law canyon gorge incision.
    /// </summary>
    public void SolveHydrology()
    {
        // 1. Compute D8 steepest downhill receiver for each cell
        ComputeSteepestDescentNeighbors();

        // 2. Sort cells by elevation descending to route runoff without cycles
        SortCellsByElevationDescending();

        // 3. Accumulate drainage flow from summits to sinks
        AccumulateRunoffFlow();

        // 4. Solve depression lakes and saddle spillways
        ResolveDepressionLakesAndSpillways();

        // 5. Apply Stream Power Law canyon incision
        ApplyStreamPowerIncision();
    }

    private void ComputeSteepestDescentNeighbors()
    {
        // 8-neighborhood offsets
        Span<int> dx = stackalloc int[8] { -1,  0,  1, -1, 1, -1, 0, 1 };
        Span<int> dz = stackalloc int[8] { -1, -1, -1,  0, 0,  1, 1, 1 };
        Span<float> dist = stackalloc float[8] { 1.4142f, 1.0f, 1.4142f, 1.0f, 1.0f, 1.4142f, 1.0f, 1.4142f };

        for (int z = 0; z < _length; z++)
        {
            for (int x = 0; x < _width; x++)
            {
                int currIdx = ToIndex(x, z);
                float currElev = _cells[currIdx].BedrockElevation;

                int bestTarget = -1;
                float maxSlope = 0.0f;

                for (int n = 0; n < 8; n++)
                {
                    int nx = x + dx[n];
                    int nz = z + dz[n];

                    if (nx >= 0 && nx < _width && nz >= 0 && nz < _length)
                    {
                        int neighborIdx = ToIndex(nx, nz);
                        float nElev = _cells[neighborIdx].BedrockElevation;
                        float drop = currElev - nElev;

                        if (drop > 0.0f)
                        {
                            float slope = drop / dist[n];
                            if (slope > maxSlope)
                            {
                                maxSlope = slope;
                                bestTarget = neighborIdx;
                            }
                        }
                    }
                }

                _cells[currIdx].DownhillIndex = bestTarget;
                _cells[currIdx].SlopeGradient = maxSlope;
            }
        }
    }

    private void SortCellsByElevationDescending()
    {
        // Array.Sort using pre-allocated indices and struct comparison
        // In-place sorting of indices by BedrockElevation descending
        Array.Sort(_sortedIndices, (a, b) =>
        {
            float ea = _cells[a].BedrockElevation;
            float eb = _cells[b].BedrockElevation;
            return eb.CompareTo(ea); // Descending
        });
    }

    private void AccumulateRunoffFlow()
    {
        // Reset flows to 1.0 (uniform rain)
        for (int i = 0; i < _totalCells; i++)
        {
            _cells[i].AccumulatedFlow = 1.0f;
        }

        // Propagate flow downstream from highest elevation to lowest
        for (int i = 0; i < _totalCells; i++)
        {
            int sourceIdx = _sortedIndices[i];
            int targetIdx = _cells[sourceIdx].DownhillIndex;

            if (targetIdx >= 0 && targetIdx < _totalCells)
            {
                _cells[targetIdx].AccumulatedFlow += _cells[sourceIdx].AccumulatedFlow;
            }
        }
    }

    private void ResolveDepressionLakesAndSpillways()
    {
        Array.Clear(_visited, 0, _totalCells);

        // Scan for local depressions (cells with no downhill outlet: DownhillIndex == -1, excluding borders)
        for (int z = 1; z < _length - 1; z++)
        {
            for (int x = 1; x < _width - 1; x++)
            {
                int pitIdx = ToIndex(x, z);

                if (_cells[pitIdx].DownhillIndex == -1 && !_visited[pitIdx])
                {
                    // Found an unvisited tectonic sink / local depression
                    FloodFillDepressionBasin(pitIdx);
                }
            }
        }
    }

    private void FloodFillDepressionBasin(int pitIdx)
    {
        int basinCount = 0;
        _basinQueue[basinCount++] = pitIdx;
        _visited[pitIdx] = true;

        float pitElevation = _cells[pitIdx].BedrockElevation;
        float minSaddleElevation = float.MaxValue;
        int bestSaddleIdx = -1;

        // BFS flood fill outward to discover basin bounds and lowest rim spillway
        int queueHead = 0;
        Span<int> dx = stackalloc int[4] { -1, 1, 0, 0 };
        Span<int> dz = stackalloc int[4] { 0, 0, -1, 1 };

        while (queueHead < basinCount)
        {
            int curr = _basinQueue[queueHead++];
            (int cx, int cz) = FromIndex(curr);

            for (int i = 0; i < 4; i++)
            {
                int nx = cx + dx[i];
                int nz = cz + dz[i];

                if (nx < 0 || nx >= _width || nz < 0 || nz >= _length)
                {
                    // Hit boundary - can serve as spillway out of bounds
                    if (_cells[curr].BedrockElevation < minSaddleElevation)
                    {
                        minSaddleElevation = _cells[curr].BedrockElevation;
                        bestSaddleIdx = curr;
                    }
                    continue;
                }

                int nIdx = ToIndex(nx, nz);
                float nElev = _cells[nIdx].BedrockElevation;

                // If neighbor is higher than pit, it could be rim/saddle
                if (nElev > pitElevation)
                {
                    if (nElev < minSaddleElevation)
                    {
                        minSaddleElevation = nElev;
                        bestSaddleIdx = nIdx;
                    }
                }

                // If neighbor has downhill outlet to somewhere lower than pit, it's a pass
                if (_cells[nIdx].DownhillIndex >= 0 &&
                    _cells[_cells[nIdx].DownhillIndex].BedrockElevation < pitElevation)
                {
                    if (nElev < minSaddleElevation)
                    {
                        minSaddleElevation = nElev;
                        bestSaddleIdx = nIdx;
                    }
                }
                else if (!_visited[nIdx] && nElev <= pitElevation + 10.0f && basinCount < _basinQueue.Length)
                {
                    _visited[nIdx] = true;
                    _basinQueue[basinCount++] = nIdx;
                }
            }
        }

        // If a valid saddle spillway was identified, pool water up to spillway height
        if (bestSaddleIdx >= 0 && minSaddleElevation > pitElevation && minSaddleElevation < float.MaxValue)
        {
            _cells[bestSaddleIdx].IsSpillway = true;

            for (int i = 0; i < basinCount; i++)
            {
                int bIdx = _basinQueue[i];
                if (_cells[bIdx].BedrockElevation < minSaddleElevation)
                {
                    _cells[bIdx].IsLake = true;
                    _cells[bIdx].WaterSurfaceElevation = minSaddleElevation;
                }
            }
        }
    }

    private void ApplyStreamPowerIncision()
    {
        for (int i = 0; i < _totalCells; i++)
        {
            ref DrainageCell cell = ref _cells[i];

            // Only incise subaerial non-lake cells
            if (!cell.IsLake && cell.AccumulatedFlow >= RiverFlowThreshold)
            {
                cell.IsRiver = true;

                // Stream Power Law: E = K * A^m * S^n
                float areaTerm = MathF.Pow(cell.AccumulatedFlow, StreamPowerM);
                float slopeTerm = MathF.Pow(MathF.Max(cell.SlopeGradient, 0.01f), StreamPowerN);
                float incision = StreamPowerK * areaTerm * slopeTerm;

                cell.IncisionDepth = Math.Clamp(incision, 0.0f, MaxIncisionDepth);
                cell.IncisedElevation = cell.BedrockElevation - cell.IncisionDepth;

                // Water depth in active river channel: scales with A^0.35
                float riverDepth = Math.Clamp(0.25f * MathF.Pow(cell.AccumulatedFlow, 0.35f), 0.4f, 3.5f);
                cell.WaterSurfaceElevation = cell.IncisedElevation + riverDepth;
            }
            else if (!cell.IsLake)
            {
                cell.IncisedElevation = cell.BedrockElevation;
                cell.WaterSurfaceElevation = cell.BedrockElevation;
            }
        }
    }
}
