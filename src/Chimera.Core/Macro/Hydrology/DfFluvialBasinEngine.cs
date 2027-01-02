using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Sliders;

namespace Chimera.Core.Macro.Hydrology;

/// <summary>
/// Unmanaged cell representing elevation, water flow accumulation, channel depth,
/// and Schauberger fluvial geomorphology state (centripetal turbulence, pool-riffle
/// asymmetry, sediment bed sealing, and bedrock bank reinforcement).
/// </summary>
public struct DfFluvialCell
{
    public float Elevation;             // Terrain height in meters
    public float FlowAccumulation;      // Upstream drainage catchment area (cells)
    public float ChannelDepth;          // Incised canyon/thalweg depth from fluvial erosion
    public int DownhillDirection;       // D8 neighbor index (0-7, or -1 for local pit/sink)
    public bool IsRiver;                // True if flow accumulation exceeds river birth threshold

    // Schauberger fluvial geomorphology state
    public float MeanderCurvature;      // Signed centripetal bend curvature [-1..1]
    public float CentripetalTurbulence; // Helical double-spiral vortex intensity [0..2]
    public float PoolRiffleAsymmetry;   // >0 deep asymmetric outer-bend pool, <0 riffle/point-bar crest
    public float SedimentLoad;          // Suspended & bedload sediment flux
    public float BedSealing;            // [0..1] Colloidal silt/clay interstitial bed sealing & armor
    public float BankReinforcement;     // [0..1] Consolidated bedrock/stone bank stability against slide-ins
    public float RockHardness;          // Bedrock resistance multiplier (<=0 defaults to 1.0)
}

/// <summary>
/// Deterministic fluvial erosion and drainage basin engine for Dwarf Fortress worldgen
/// featuring exact topological D8 routing and 2,000-year equivalent Schauberger fluvial
/// geomorphology (boulder/meander centripetal turbulence, pool-riffle asymmetry,
/// sediment bed sealing, and consolidated bedrock bank reinforcement).
/// Zero steady-state heap allocations.
/// </summary>
public sealed class DfFluvialBasinEngine
{
    public const float DefaultPrePlaySchaubergerYears = 2000.0f;

    private static readonly int[] Dx = { 0, 1, 1, 1, 0, -1, -1, -1 };
    private static readonly int[] Dz = { -1, -1, 0, 1, 1, 1, 0, -1 };
    private static readonly float[] Dist = { 1.0f, 1.4142135f, 1.0f, 1.4142135f, 1.0f, 1.4142135f, 1.0f, 1.4142135f };

    public int Width { get; }
    public int Length { get; }
    public float SimulatedYears { get; private set; }

    private readonly DfFluvialCell[] _cells;
    private readonly int[] _topoOrder;
    private readonly int[] _sortStack;
    private readonly float[] _inFlowX;
    private readonly float[] _inFlowZ;
    private readonly float[] _inFlowWeight;
    private readonly float[] _nextSediment;
    private readonly float[] _boulderRoughness;
    private ulong _seededWorldSeed;
    private bool _hasSeededRoughness;

    public DfFluvialBasinEngine(int width, int length)
    {
        Width = width;
        Length = length;
        int count = width * length;
        _cells = new DfFluvialCell[count];
        _topoOrder = new int[count];
        _sortStack = new int[Math.Max(128, (int)MathF.Ceiling(MathF.Log2(Math.Max(2, count))) * 4 + 32)];
        _inFlowX = new float[count];
        _inFlowZ = new float[count];
        _inFlowWeight = new float[count];
        _nextSediment = new float[count];
        _boulderRoughness = new float[count];
    }

    public ref DfFluvialCell GetCell(int x, int z) => ref _cells[z * Width + x];

    /// <summary>
    /// Deterministically seeds bedrock shear resistance and boulder/outcrop turbulence triggers
    /// from the Overworld seed and regional world coordinates. Zero heap allocations.
    /// </summary>
    public void SeedBoulderAndBedrockField(ulong worldSeed, int originX = 0, int originZ = 0, int cellStepMeters = 8)
    {
        _seededWorldSeed = worldSeed;
        _hasSeededRoughness = true;

        for (int z = 0; z < Length; z++)
        {
            int wz = originZ + (z * cellStepMeters);
            int row = z * Width;
            for (int x = 0; x < Width; x++)
            {
                int wx = originX + (x * cellStepMeters);
                int idx = row + x;
                ref var cell = ref _cells[idx];

                int sampleY = Math.Clamp((int)MathF.Floor(cell.Elevation) - 2, 6, 360);
                MaterialId rock = GeologicalStratigraphyGenerator.SampleWorldAnchoredRockStatic(worldSeed, wx, sampleY, wz);
                float erodibility = MacroGeomorphologyTileCache.ComputeErodibilityFromMaterial(rock);
                // Invert normalized erodibility (Limestone K=0.016 -> hardness ~1.0; Granite ~1.6; Shale ~0.62)
                cell.RockHardness = Math.Clamp(0.016f / MathF.Max(0.002f, erodibility), 0.35f, 2.50f);

                float boulderNoise = DeterministicNoise3D.Noise2D(worldSeed + 6601UL, wx * 0.085f, wz * 0.085f);
                float ridgeRough = 1.0f - MathF.Abs(DeterministicNoise3D.Noise2D(worldSeed + 6617UL, wx * 0.032f, wz * 0.032f));
                _boulderRoughness[idx] = Math.Clamp(((boulderNoise + 1.0f) * 0.30f) + (ridgeRough * 0.55f), 0.05f, 1.25f);
            }
        }
    }

    /// <summary>
    /// Runs deterministic 2,000-year equivalent pre-play Schauberger fluvial geomorphology erosion
    /// (centripetal meander/boulder turbulence, pool-riffle asymmetry, sediment bed sealing,
    /// and consolidated bedrock bank reinforcement). Zero steady-state heap allocations.
    /// </summary>
    public void RunPrePlaySchaubergerErosion(
        ulong worldSeed = 0x03249654F4F44954UL,
        float totalYears = DefaultPrePlaySchaubergerYears,
        float erosionSliderVal = 0.5f,
        float basinThresholdSliderVal = 0.5f,
        float dtPerStepYears = 100.0f)
    {
        if (!_hasSeededRoughness || _seededWorldSeed != worldSeed)
        {
            SeedBoulderAndBedrockField(worldSeed);
        }

        float safeTotalYears = MathF.Max(1.0f, totalYears);
        float safeStep = MathF.Max(1.0f, dtPerStepYears);
        int steps = Math.Max(1, (int)MathF.Round(safeTotalYears / safeStep));
        float actualDt = safeTotalYears / steps;

        for (int s = 0; s < steps; s++)
        {
            ComputeDrainageBasins(basinThresholdSliderVal);
            StepErosion(erosionSliderVal, actualDt);
        }
    }

    /// <summary>
    /// Computes D8 steepest descent flow directions, incoming vector tangents for centripetal curvature,
    /// and exact topological upstream catchment accumulation. Modulated by DrainageBasinThresholdSliderId.
    /// </summary>
    public void ComputeDrainageBasins(float basinThresholdSliderVal = 0.5f)
    {
        float thresholdMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.DrainageBasinThresholdSliderId, basinThresholdSliderVal);
        float riverThreshold = 10.0f * thresholdMult;

        int count = _cells.Length;

        // Step 1: Initialize flow accumulation, incoming vector accumulators, and D8 downhill direction
        for (int z = 0; z < Length; z++)
        {
            int row = z * Width;
            for (int x = 0; x < Width; x++)
            {
                int idx = row + x;
                ref var cell = ref _cells[idx];
                cell.FlowAccumulation = 1.0f;
                cell.DownhillDirection = -1;
                _inFlowX[idx] = 0.0f;
                _inFlowZ[idx] = 0.0f;
                _inFlowWeight[idx] = 0.0f;
                _topoOrder[idx] = idx;

                float maxSlope = 0.0f;
                int bestDir = -1;

                for (int d = 0; d < 8; d++)
                {
                    int nx = x + Dx[d];
                    int nz = z + Dz[d];
                    if ((uint)nx >= (uint)Width || (uint)nz >= (uint)Length) continue;

                    int nIdx = (nz * Width) + nx;
                    float drop = cell.Elevation - _cells[nIdx].Elevation;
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

        // Step 2: Sort cell indices descending by elevation in-place (zero heap allocations)
        if (count > 1)
        {
            SortIndicesDescendingByElevation(0, count - 1);
        }

        // Step 3: Exact single-pass topological flow & tangent vector accumulation (highest -> lowest)
        for (int i = 0; i < count; i++)
        {
            int idx = _topoOrder[i];
            ref readonly var cell = ref _cells[idx];
            int dir = cell.DownhillDirection;
            if (dir < 0) continue;

            int x = idx % Width;
            int z = idx / Width;
            int nx = x + Dx[dir];
            int nz = z + Dz[dir];
            if ((uint)nx >= (uint)Width || (uint)nz >= (uint)Length) continue;

            int nIdx = (nz * Width) + nx;
            float flow = cell.FlowAccumulation;
            _cells[nIdx].FlowAccumulation += flow;

            float invLen = 1.0f / Dist[dir];
            _inFlowX[nIdx] += Dx[dir] * invLen * flow;
            _inFlowZ[nIdx] += Dz[dir] * invLen * flow;
            _inFlowWeight[nIdx] += flow;
        }

        // Step 4: Flag river channels
        for (int i = 0; i < count; i++)
        {
            _cells[i].IsRiver = _cells[i].FlowAccumulation >= riverThreshold;
        }
    }

    /// <summary>
    /// Evaluates Schauberger fluvial geomorphology erosion: stream power incision modulated by
    /// boulder/meander centripetal helical turbulence, pool-riffle asymmetry, colloidal sediment
    /// bed sealing, and outer-bank bedrock reinforcement. Modulated by FluvialErosionRateSliderId.
    /// </summary>
    public void StepErosion(float erosionSliderVal = 0.5f, float dtYears = 100.0f)
    {
        float erosionMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.FluvialErosionRateSliderId, erosionSliderVal);
        float baseRate = 0.0005f * erosionMult;
        int count = _cells.Length;
        Array.Clear(_nextSediment, 0, count);

        for (int i = 0; i < count; i++)
        {
            int idx = _topoOrder[i];
            int x = idx % Width;
            int z = idx / Width;
            ref var cell = ref _cells[idx];

            int dir = cell.DownhillDirection;
            float slope = 0.01f;
            int nIdx = -1;
            float neighborElev = cell.Elevation;

            if (dir >= 0)
            {
                int nx = x + Dx[dir];
                int nz = z + Dz[dir];
                if ((uint)nx < (uint)Width && (uint)nz < (uint)Length)
                {
                    nIdx = (nz * Width) + nx;
                    neighborElev = _cells[nIdx].Elevation;
                    slope = MathF.Max(0.01f, (cell.Elevation - neighborElev) / Dist[dir]);
                }
            }
            else if (cell.FlowAccumulation <= 1.0f)
            {
                continue;
            }

            // 1. Meander & boulder centripetal turbulence
            float outX = dir >= 0 ? Dx[dir] / Dist[dir] : 0.0f;
            float outZ = dir >= 0 ? Dz[dir] / Dist[dir] : 1.0f;
            float inW = _inFlowWeight[idx];
            float kappa = 0.0f;
            float bendDeflection = 0.0f;

            if (inW > 0.001f)
            {
                float ix = _inFlowX[idx] / inW;
                float iz = _inFlowZ[idx] / inW;
                float iMag = MathF.Sqrt((ix * ix) + (iz * iz));
                if (iMag > 0.001f)
                {
                    ix /= iMag;
                    iz /= iMag;
                    kappa = Math.Clamp((ix * outZ) - (iz * outX), -1.0f, 1.0f);
                    float dot = Math.Clamp((ix * outX) + (iz * outZ), -1.0f, 1.0f);
                    bendDeflection = 0.5f * (1.0f - dot);
                }
            }

            float boulderRough = _hasSeededRoughness
                ? _boulderRoughness[idx]
                : (0.25f + (0.45f * MathF.Abs(MathF.Sin((x * 1.37f) + (z * 2.13f)))));
            float flowFactor = MathF.Min(1.5f, MathF.Sqrt(MathF.Max(1.0f, cell.FlowAccumulation)) * 0.28f);
            float boulderWake = boulderRough * flowFactor * MathF.Min(1.5f, 0.45f + (slope * 1.6f));

            cell.MeanderCurvature = kappa;
            cell.CentripetalTurbulence = Math.Clamp(
                (MathF.Abs(kappa) * 0.75f) + (bendDeflection * 0.50f) + (boulderWake * 0.45f),
                0.0f, 2.0f);

            // 2. Pool-riffle asymmetry (skewed longitudinal harmonic + bend vortex scour)
            float streamPhase = (x * 0.58f) + (z * 0.43f) + (cell.ChannelDepth * 0.35f) + (kappa * 1.45f) + (boulderWake * 1.85f);
            float asymWave = (MathF.Sin(streamPhase) + (0.36f * MathF.Sin((2.0f * streamPhase) - 0.65f))) * 0.80f;
            float poolRiffle = Math.Clamp((asymWave * 0.65f) + (MathF.Abs(kappa) * 0.55f) - 0.12f, -1.0f, 1.0f);
            cell.PoolRiffleAsymmetry = poolRiffle;

            float poolScourMult = poolRiffle >= 0.0f
                ? 1.0f + (0.45f * poolRiffle)
                : 1.0f - (0.28f * (-poolRiffle));

            // 3. Stream power incision damped by bedrock hardness & Schauberger colloidal bed sealing
            float effectiveHardness = cell.RockHardness > 0.05f ? cell.RockHardness : 1.0f;
            float bedSealArmor = 1.0f - (0.58f * Math.Clamp(cell.BedSealing, 0.0f, 1.0f));
            float vortexPowerMult = 1.0f + (0.38f * cell.CentripetalTurbulence);
            float streamPower = MathF.Sqrt(cell.FlowAccumulation) * slope * vortexPowerMult * poolScourMult;
            float incisionMeters = (baseRate * streamPower * dtYears * bedSealArmor) / effectiveHardness;

            // Keep drainage monotonic without inverting above downstream neighbor
            if (nIdx >= 0 && cell.Elevation > neighborElev)
            {
                float maxStableDrop = MathF.Max(0.01f, (cell.Elevation - neighborElev) * 0.72f);
                incisionMeters = MathF.Min(incisionMeters, maxStableDrop);
            }
            incisionMeters = MathF.Min(incisionMeters, cell.Elevation);

            cell.Elevation = MathF.Max(0.0f, cell.Elevation - incisionMeters);
            cell.ChannelDepth += incisionMeters;

            // 4. Sediment transport, colloidal bed sealing, inner point-bar aggradation & outer-bank reinforcement
            float incomingSed = cell.SedimentLoad + _nextSediment[idx] + (incisionMeters * 0.45f);
            float transportCapacity = 0.35f * MathF.Sqrt(cell.FlowAccumulation) * slope * (1.0f + (0.30f * cell.CentripetalTurbulence));
            float excessSed = MathF.Max(0.0f, incomingSed - transportCapacity);

            if (cell.IsRiver || cell.FlowAccumulation > 2.5f)
            {
                float fineRatio = MathF.Min(1.0f, (incomingSed + 0.08f) / MathF.Max(0.08f, transportCapacity + 0.12f));
                float sealGain = Math.Clamp(0.00055f * dtYears * (0.35f + fineRatio), 0.0f, 0.35f);
                cell.BedSealing = Math.Clamp(cell.BedSealing + (sealGain * (1.0f - cell.BedSealing)), 0.0f, 1.0f);

                // Incised river channels consolidate bedrock collars along their banks
                float bankGain = Math.Clamp(0.00065f * dtYears * (0.35f + MathF.Min(1.0f, cell.ChannelDepth * 0.45f)), 0.0f, 0.45f);
                cell.BankReinforcement = Math.Clamp(cell.BankReinforcement + (bankGain * (1.0f - cell.BankReinforcement)), 0.0f, 1.0f);
            }

            // Asymmetric lateral bank transfer at meander bends: outer cutbank reinforces, inner point bar receives silt
            if (dir >= 0 && MathF.Abs(kappa) > 0.10f)
            {
                int sign = kappa >= 0.0f ? 1 : -1;
                int outerDir = (dir + (2 * sign) + 8) & 7;
                int innerDir = (dir - (2 * sign) + 8) & 7;

                int ox = x + Dx[outerDir];
                int oz = z + Dz[outerDir];
                if ((uint)ox < (uint)Width && (uint)oz < (uint)Length)
                {
                    ref var outerBank = ref _cells[(oz * Width) + ox];
                    float outerArmorGain = Math.Clamp(0.0008f * dtYears * MathF.Abs(kappa), 0.0f, 0.5f);
                    outerBank.BankReinforcement = Math.Clamp(outerBank.BankReinforcement + (outerArmorGain * (1.0f - outerBank.BankReinforcement)), 0.0f, 1.0f);
                }

                int ix = x + Dx[innerDir];
                int iz = z + Dz[innerDir];
                if ((uint)ix < (uint)Width && (uint)iz < (uint)Length && excessSed > 0.001f)
                {
                    float pointBarDep = MathF.Min(0.18f, excessSed * 0.12f * MathF.Abs(kappa));
                    ref var innerBank = ref _cells[(iz * Width) + ix];
                    if (innerBank.Elevation >= cell.Elevation)
                    {
                        innerBank.Elevation += pointBarDep;
                        excessSed = MathF.Max(0.0f, excessSed - pointBarDep);
                    }
                }
            }

            float carriedSed = MathF.Max(0.0f, incomingSed - (excessSed * 0.45f));
            cell.SedimentLoad = carriedSed * 0.35f;
            if (nIdx >= 0)
            {
                _nextSediment[nIdx] += carriedSed * 0.65f;
            }
        }

        SimulatedYears += dtYears;
    }

    private void SortIndicesDescendingByElevation(int low, int high)
    {
        int top = 0;
        _sortStack[top++] = low;
        _sortStack[top++] = high;

        while (top > 0)
        {
            int h = _sortStack[--top];
            int l = _sortStack[--top];
            if (l >= h) continue;

            float pivot = _cells[_topoOrder[(l + h) >> 1]].Elevation;
            int i = l;
            int j = h;
            while (i <= j)
            {
                while (_cells[_topoOrder[i]].Elevation > pivot) i++;
                while (_cells[_topoOrder[j]].Elevation < pivot) j--;
                if (i <= j)
                {
                    (_topoOrder[i], _topoOrder[j]) = (_topoOrder[j], _topoOrder[i]);
                    i++;
                    j--;
                }
            }

            if (l < j && top + 2 <= _sortStack.Length)
            {
                _sortStack[top++] = l;
                _sortStack[top++] = j;
            }
            if (i < h && top + 2 <= _sortStack.Length)
            {
                _sortStack[top++] = i;
                _sortStack[top++] = h;
            }
        }
    }
}
