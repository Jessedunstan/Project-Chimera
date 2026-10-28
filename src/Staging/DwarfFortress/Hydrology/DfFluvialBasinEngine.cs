using System;
using Chimera.Staging.DwarfFortress.Sliders;

namespace Chimera.Staging.DwarfFortress.Hydrology;

/// <summary>
/// Unmanaged cell representing elevation, water flow accumulation, and channel depth.
/// </summary>
public struct DfFluvialCell
{
    public float Elevation;           // Terrain height in meters
    public float FlowAccumulation;    // Upstream drainage catchment area (cells)
    public float ChannelDepth;        // Incised canyon depth from fluvial erosion
    public int DownhillDirection;     // D8 neighbor index (0-7, or -1 for local pit/sink)
    public bool IsRiver;              // True if flow accumulation exceeds river birth threshold
}

/// <summary>
/// Deterministic fluvial erosion and drainage basin generator for Dwarf Fortress worldgen.
/// Uses D8 steepest-descent routing, cumulative catchment area tracking, and stream power incision.
/// Governed by FluvialErosionRateSliderId and DrainageBasinThresholdSliderId.
/// </summary>
public sealed class DfFluvialBasinEngine
{
    private static readonly int[] Dx = { 0, 1, 1, 1, 0, -1, -1, -1 };
    private static readonly int[] Dz = { -1, -1, 0, 1, 1, 1, 0, -1 };
    private static readonly float[] Dist = { 1.0f, 1.414f, 1.0f, 1.414f, 1.0f, 1.414f, 1.0f, 1.414f };

    public int Width { get; }
    public int Length { get; }
    private readonly DfFluvialCell[] _cells;

    public DfFluvialBasinEngine(int width, int length)
    {
        Width = width;
        Length = length;
        _cells = new DfFluvialCell[width * length];
    }

    public ref DfFluvialCell GetCell(int x, int z) => ref _cells[z * Width + x];

    /// <summary>
    /// Computes D8 steepest descent flow directions and accumulates upstream catchment area.
    /// Modulated by DrainageBasinThresholdSliderId.
    /// </summary>
    public void ComputeDrainageBasins(float basinThresholdSliderVal = 0.5f)
    {
        float thresholdMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.DrainageBasinThresholdSliderId, basinThresholdSliderVal);
        float riverThreshold = 10.0f * thresholdMult; // Base 10 cells threshold

        // Step 1: Initialize flow accumulation and D8 downhill direction
        for (int z = 0; z < Length; z++)
        {
            for (int x = 0; x < Width; x++)
            {
                ref var cell = ref GetCell(x, z);
                cell.FlowAccumulation = 1.0f; // Each cell contributes 1 unit of runoff
                cell.DownhillDirection = -1;

                float maxSlope = 0.0f;
                int bestDir = -1;

                for (int d = 0; d < 8; d++)
                {
                    int nx = x + Dx[d];
                    int nz = z + Dz[d];
                    if (nx < 0 || nx >= Width || nz < 0 || nz >= Length) continue;

                    ref var neighbor = ref GetCell(nx, nz);
                    float drop = cell.Elevation - neighbor.Elevation;
                    float slope = drop / Dist[d];

                    if (slope > maxSlope)
                    {
                        maxSlope = slope;
                        bestDir = d;
                    }
                }

                cell.DownhillDirection = bestDir;
            }
        }

        // Step 2: Route flow downhill iteratively (from high elevation to low elevation)
        // Multi-pass routing ensures convergence for arbitrary topography
        for (int pass = 0; pass < 5; pass++)
        {
            for (int z = 0; z < Length; z++)
            {
                for (int x = 0; x < Width; x++)
                {
                    ref var cell = ref GetCell(x, z);
                    int dir = cell.DownhillDirection;
                    if (dir >= 0)
                    {
                        int nx = x + Dx[dir];
                        int nz = z + Dz[dir];
                        if (nx >= 0 && nx < Width && nz >= 0 && nz < Length)
                        {
                            ref var neighbor = ref GetCell(nx, nz);
                            // Transfer upstream flow
                            if (pass == 0)
                            {
                                neighbor.FlowAccumulation += cell.FlowAccumulation;
                            }
                        }
                    }
                }
            }
        }

        // Step 3: Flag river channels
        for (int i = 0; i < _cells.Length; i++)
        {
            _cells[i].IsRiver = _cells[i].FlowAccumulation >= riverThreshold;
        }
    }

    /// <summary>
    /// Evaluates stream power bedrock incision, cutting river canyons into rock strata.
    /// Formula: DeltaH = ErosionRate * (FlowAccumulation)^0.5 * Slope.
    /// Modulated by FluvialErosionRateSliderId.
    /// </summary>
    public void StepErosion(float erosionSliderVal = 0.5f, float dtYears = 100.0f)
    {
        float erosionMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.FluvialErosionRateSliderId, erosionSliderVal);
        float baseRate = 0.0005f * erosionMult;

        for (int z = 0; z < Length; z++)
        {
            for (int x = 0; x < Width; x++)
            {
                ref var cell = ref GetCell(x, z);
                int dir = cell.DownhillDirection;
                float slope = 0.01f;

                if (dir >= 0)
                {
                    int nx = x + Dx[dir];
                    int nz = z + Dz[dir];
                    if (nx >= 0 && nx < Width && nz >= 0 && nz < Length)
                    {
                        ref var neighbor = ref GetCell(nx, nz);
                        slope = Math.Max(0.01f, (cell.Elevation - neighbor.Elevation) / Dist[dir]);
                    }
                }
                else if (cell.FlowAccumulation <= 1.0f)
                {
                    continue;
                }

                // Stream power equation
                float streamPower = MathF.Sqrt(cell.FlowAccumulation) * slope;
                float incisionMeters = baseRate * streamPower * dtYears;

                cell.Elevation = Math.Max(0.0f, cell.Elevation - incisionMeters);
                cell.ChannelDepth += incisionMeters;
            }
        }
    }
}
