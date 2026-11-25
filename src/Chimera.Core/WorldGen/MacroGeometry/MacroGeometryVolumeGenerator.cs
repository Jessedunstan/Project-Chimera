using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.WorldGen.MacroGeometry;

/// <summary>
/// Continuous 3D Macro-Geometry Volume Synthesizer.
/// Coordinates ContinentalNoiseEngine, HydrologicalDrainageGraph, and LithologyTalusSolver
/// to generate discrete voxel volumes adhering strictly to:
/// - Law IV (Discrete authentic voxels with true MaterialId)
/// - Law V (Zero hardcoding, continuous noise & hydraulic physical derivations)
/// - Real-Seed Whole-World Invariant (No artificial boxed walls, Seed: 1337UL)
/// - 0-byte steady-state GC allocations during chunk generation
/// </summary>
public sealed class MacroGeometryVolumeGenerator
{
    public const float SeaLevelElevation = 40.0f;

    private readonly ulong _seed;
    private readonly ContinentalNoiseEngine _noiseEngine;
    private readonly LithologyTalusSolver _talusSolver;

    public ulong Seed => _seed;
    public ContinentalNoiseEngine NoiseEngine => _noiseEngine;
    public LithologyTalusSolver TalusSolver => _talusSolver;

    public MacroGeometryVolumeGenerator(ulong seed = 1337UL)
    {
        _seed = seed;
        _noiseEngine = new ContinentalNoiseEngine(seed);
        _talusSolver = new LithologyTalusSolver();
    }

    /// <summary>
    /// Generates and solves a hydrological drainage network across an [originX..originX+width, originZ..originZ+length] patch.
    /// </summary>
    public HydrologicalDrainageGraph CreateAndSolveDrainageGraph(int originX, int originZ, int width, int length)
    {
        var graph = new HydrologicalDrainageGraph(width, length);

        graph.InitializeElevations((lx, lz) =>
        {
            int wx = originX + lx;
            int wz = originZ + lz;
            MacroTerrainSample sample = _noiseEngine.SampleTerrainAt(wx, wz);
            return sample.SurfaceElevation;
        });

        graph.SolveHydrology();
        return graph;
    }

    /// <summary>
    /// Evaluates a single voxel at world coordinates (x, y, z) against solved drainage graph and lithology.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GenerateVoxelAt(
        int worldX,
        int worldY,
        int worldZ,
        HydrologicalDrainageGraph? graph,
        int graphOriginX,
        int graphOriginZ)
    {
        // 1. Bedrock base foundation (Y <= 1 is always solid rock foundation)
        if (worldY <= 1)
        {
            return Voxel.CreateSolid(MaterialId.RockGranite);
        }

        // 2. Macro noise sample at coordinate
        MacroTerrainSample macro = _noiseEngine.SampleTerrainAt(worldX, worldZ);

        // 3. Hydrological adjustments if within solved drainage graph
        float finalSurfaceY = macro.SurfaceElevation;
        float waterSurfaceY = float.MinValue;
        bool isLake = false;
        bool isRiver = false;
        float accumulatedFlow = 1.0f;
        float slopeAngle = 15.0f;

        if (graph != null)
        {
            int lx = worldX - graphOriginX;
            int lz = worldZ - graphOriginZ;

            if (lx >= 0 && lx < graph.Width && lz >= 0 && lz < graph.Length)
            {
                ref DrainageCell cell = ref graph.GetCell(lx, lz);
                finalSurfaceY = cell.IncisedElevation;
                waterSurfaceY = cell.WaterSurfaceElevation;
                isLake = cell.IsLake;
                isRiver = cell.IsRiver;
                accumulatedFlow = cell.AccumulatedFlow;

                // Local slope calculation using adjacent cells
                float hC = cell.IncisedElevation;
                float hL = (lx > 0) ? graph.GetCell(lx - 1, lz).IncisedElevation : hC;
                float hR = (lx < graph.Width - 1) ? graph.GetCell(lx + 1, lz).IncisedElevation : hC;
                float hU = (lz > 0) ? graph.GetCell(lx, lz - 1).IncisedElevation : hC;
                float hD = (lz < graph.Length - 1) ? graph.GetCell(lx, lz + 1).IncisedElevation : hC;
                slopeAngle = LithologyTalusSolver.CalculateSlopeAngle(hC, hL, hR, hU, hD);
            }
        }

        // 4. Lithology & sediment profile evaluation
        LithologyProfile lith = _talusSolver.SolveColumnLithology(
            finalSurfaceY,
            slopeAngle,
            macro.Continentalness,
            macro.Erosion,
            isRiver,
            isLake,
            accumulatedFlow);

        // 5. 3D Cavity, Arch and Overhang density evaluation
        float density3D = _noiseEngine.Sample3DDensity(worldX, worldY, worldZ, in macro);

        // 6. Solid vs Fluid vs Air determination
        if (density3D > 0.0f && worldY <= MathF.Ceiling(finalSurfaceY))
        {
            // Inside solid ground: determine material layer
            float depthBelowSurface = finalSurfaceY - worldY;

            MaterialId chosenMat;
            VoxelSliderVector sliders;

            if (depthBelowSurface <= lith.SoilDepth)
            {
                // Surface regolith / alluvium mantle
                chosenMat = lith.SurfaceMaterial;
                float turf = (worldY >= finalSurfaceY - 1.0f && !isLake && !isRiver && slopeAngle < 40.0f) ? 0.85f : 0.0f;
                sliders = new VoxelSliderVector(
                    moisture01: lith.Moisture,
                    floraGrowth01: turf,
                    aggregateGravel01: lith.GravelFraction);
            }
            else if (depthBelowSurface <= lith.SoilDepth + lith.TalusScreeDepth)
            {
                // Talus scree gravel apron
                chosenMat = MaterialId.SoilSand;
                sliders = new VoxelSliderVector(
                    moisture01: lith.Moisture * 0.5f,
                    floraGrowth01: 0.0f,
                    aggregateGravel01: 0.85f);
            }
            else
            {
                // Deep competent bedrock
                chosenMat = lith.BedrockMaterial;
                sliders = new VoxelSliderVector(0.05f, 0.0f, 0.95f);
            }

            return Voxel.CreateSolid(chosenMat, sliders: sliders);
        }
        else
        {
            // Above bedrock / cavity: Check for standing/flowing water
            if ((worldY <= MathF.Floor(waterSurfaceY) && (isLake || isRiver)) ||
                (worldY <= (int)SeaLevelElevation && finalSurfaceY < SeaLevelElevation))
            {
                // Authentic Liquid Water voxel (DF Fluvial simulation & Sea Level Basins)
                float targetWaterY = (isLake || isRiver) ? waterSurfaceY : SeaLevelElevation;
                byte fluidVolume = (byte)Math.Clamp((int)((targetWaterY - worldY) * 255.0f), 64, 255);
                return Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: fluidVolume);
            }

            return Voxel.Air;
        }
    }

    /// <summary>
    /// Evaluates the continuous Signed Distance Field (SDF) density value at continuous world coordinates (x, y, z).
    /// Positive = Solid substrate; Negative = Air cavity or carved river gorge; Zero = Exact smooth polygon isosurface.
    /// Directly consumable by Dual Contouring / smooth geometry extractors to render buttery-smooth
    /// organic river valleys without stepped cubic block ledges.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SampleContinuousDensityAt(
        float worldX,
        float worldY,
        float worldZ,
        HydrologicalDrainageGraph? graph,
        int graphOriginX,
        int graphOriginZ)
    {
        // 1. Foundation bedrock (Y <= 1m is always strictly solid foundation)
        if (worldY <= 1.0f)
        {
            return 10.0f;
        }

        // 2. Sample macro continuous geomorphology
        MacroTerrainSample macro = _noiseEngine.SampleTerrainAt(worldX, worldZ);
        float baseSurfaceY = macro.SurfaceElevation;

        // 3. Continuous river gorge incision evaluation
        float effectiveSurfaceY = baseSurfaceY;
        if (graph != null)
        {
            int cellX = (int)MathF.Floor(worldX - graphOriginX);
            int cellZ = (int)MathF.Floor(worldZ - graphOriginZ);

            if (cellX >= 0 && cellX < graph.Width && cellZ >= 0 && cellZ < graph.Length)
            {
                ref DrainageCell cell = ref graph.GetCell(cellX, cellZ);
                float incision = cell.IncisionDepth;

                if (incision > 0.0f)
                {
                    // Compute fractional offset within the 1m cell for smooth sub-voxel curvature
                    float fracX = (worldX - graphOriginX) - (cellX + 0.5f);
                    float fracZ = (worldZ - graphOriginZ) - (cellZ + 0.5f);
                    float distSq = fracX * fracX + fracZ * fracZ;

                    // Continuous parabolic river channel cross-section:
                    // Gorge half-width W = 1.8m * sqrt(AccumulatedFlow) clamped to [1.5m, 12m]
                    float halfWidth = Math.Clamp(1.8f * MathF.Sqrt(cell.AccumulatedFlow), 1.5f, 12.0f);
                    float halfWidthSq = halfWidth * halfWidth;

                    float gorgeIncision = incision * MathF.Max(0.0f, 1.0f - (distSq / halfWidthSq));
                    effectiveSurfaceY -= gorgeIncision;
                }
            }
        }

        // 4. Continuous 3D density evaluation with smooth surface distance
        float distFromSurface = effectiveSurfaceY - worldY;

        // Far above ground is void; deep bedrock is solid
        if (distFromSurface < -16.0f) return -10.0f;
        if (distFromSurface > 40.0f) return 10.0f;

        // Sample 3D density for natural overhangs & cavern hollows modulated by river incision
        return _noiseEngine.Sample3DDensity(worldX, worldY, worldZ, in macro) - (baseSurfaceY - effectiveSurfaceY);
    }
}
