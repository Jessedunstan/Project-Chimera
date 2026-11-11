using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.WorldGen.MacroGeometry;

/// <summary>
/// Unmanaged classification of lithology and sediment layer properties at a column.
/// Pack = 1, 0 heap allocations.
/// </summary>
public readonly struct LithologyProfile
{
    public readonly MaterialId BedrockMaterial; // Underlying geological stratum (Granite, Basalt, Sandstone, etc.)
    public readonly MaterialId SurfaceMaterial; // Top mantle (SoilLoam, SoilSilt, Sand, Scree, etc.)
    public readonly float SlopeAngleDegrees;    // Surface slope angle theta in [0, 90] degrees
    public readonly float SoilDepth;            // Thickness of regolith/alluvial soil mantle in meters
    public readonly float TalusScreeDepth;      // Thickness of broken rock talus apron in meters
    public readonly float Moisture;             // Surface moisture slider [0.0, 1.0]
    public readonly float GravelFraction;       // Coarse rock fragment ratio [0.0, 1.0]

    public LithologyProfile(
        MaterialId bedrockMaterial,
        MaterialId surfaceMaterial,
        float slopeAngleDegrees,
        float soilDepth,
        float talusScreeDepth,
        float moisture,
        float gravelFraction)
    {
        BedrockMaterial = bedrockMaterial;
        SurfaceMaterial = surfaceMaterial;
        SlopeAngleDegrees = slopeAngleDegrees;
        SoilDepth = soilDepth;
        TalusScreeDepth = talusScreeDepth;
        Moisture = moisture;
        GravelFraction = gravelFraction;
    }
}

/// <summary>
/// Geological Slope Transport & Lithology Talus Solver.
/// Evaluates:
/// - Angle of Repose theta_repose for hard rocks, sedimentary strata, talus scree, and alluvial soils.
/// - Slope-driven regolith transport: steep rock degradation rolling into gravel scree aprons at cliff feet.
/// - Fluvial alluvium deposition near active river corridors and lake basins.
/// </summary>
public sealed class LithologyTalusSolver
{
    // Characteristic angles of repose (Degrees)
    public const float ReposeGraniteBasaltSheer = 85.0f; // Sheer vertical rock face limit
    public const float ReposeSandstoneLimestone = 60.0f; // Stepped sedimentary cliff wall
    public const float ReposeTalusScreeMax = 38.0f;      // Coarse broken rock scree threshold
    public const float ReposeTalusScreeMin = 33.0f;      // Angle of repose for scree / gravel aprons
    public const float ReposeAlluvialSoil = 20.0f;       // Gentle depositional floodplains

    /// <summary>
    /// Computes local surface gradient and slope angle in degrees from elevation grid.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateSlopeAngle(float hC, float hL, float hR, float hU, float hD, float cellSpacing = 1.0f)
    {
        // Central finite difference
        float dzdx = (hR - hL) / (2.0f * cellSpacing);
        float dzdz = (hD - hU) / (2.0f * cellSpacing);
        float gradMag = MathF.Sqrt(dzdx * dzdx + dzdz * dzdz);

        // Angle theta = atan(gradMag)
        float thetaRad = MathF.Atan(gradMag);
        return thetaRad * (180.0f / MathF.PI);
    }

    /// <summary>
    /// Solves lithology profile for a terrain column.
    /// 0 heap allocations, fully deterministic.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LithologyProfile SolveColumnLithology(
        float surfaceElevation,
        float slopeAngleDegrees,
        float continentalness,
        float erosion,
        bool isRiver,
        bool isLake,
        float accumulatedFlow)
    {
        // 1. Bedrock determination by altitude and continental province
        MaterialId bedrock;
        if (surfaceElevation > 120.0f || continentalness > 0.70f)
        {
            // High alpine massif summit: Massive Granite or Basalt spires
            bedrock = (surfaceElevation > 145.0f) ? MaterialId.RockBasalt : MaterialId.RockGranite;
        }
        else if (surfaceElevation > 65.0f)
        {
            // Highland plateaus & canyon strata: Sandstone or Limestone
            bedrock = (erosion < 0.0f) ? MaterialId.RockSandstone : MaterialId.RockLimestone;
        }
        else
        {
            // Lowlands and valleys: Sedimentary Shale / Mudstone
            bedrock = MaterialId.RockShale;
        }

        // 2. Slope Transport & Regolith/Talus Deposition
        MaterialId surfaceMat;
        float soilDepth;
        float talusDepth;
        float gravelFraction;
        float moisture;

        if (isLake)
        {
            // Lacustrine sediment / fine silt bed
            surfaceMat = MaterialId.SoilSilt;
            soilDepth = 3.5f;
            talusDepth = 0.0f;
            gravelFraction = 0.05f;
            moisture = 1.0f;
        }
        else if (isRiver)
        {
            // River channel bed: Fluvially scoured coarse gravel and cobbles
            surfaceMat = MaterialId.SoilSand;
            soilDepth = 0.5f;
            talusDepth = 1.5f;
            gravelFraction = 0.85f;
            moisture = 0.95f;
        }
        else if (slopeAngleDegrees > 65.0f)
        {
            // Sheer cliff face: Bare exposed bedrock, zero soil retention
            surfaceMat = bedrock;
            soilDepth = 0.0f;
            talusDepth = 0.0f;
            gravelFraction = 0.90f;
            moisture = 0.15f;
        }
        else if (slopeAngleDegrees > ReposeTalusScreeMin && slopeAngleDegrees <= 65.0f)
        {
            // Talus slope / scree apron: Coarse angular gravel accumulated from cliff weathering
            surfaceMat = MaterialId.SoilSand; // Sandy gravel matrix
            soilDepth = 0.2f;
            talusDepth = Math.Clamp((65.0f - slopeAngleDegrees) * 0.15f, 0.5f, 3.5f);
            gravelFraction = 0.75f;
            moisture = 0.25f;
        }
        else if (slopeAngleDegrees <= ReposeAlluvialSoil)
        {
            // Flat plains & valley floors: Rich alluvial loam, thick soil mantle
            surfaceMat = MaterialId.SoilLoam;
            soilDepth = Math.Clamp(3.0f + erosion * 2.0f, 1.5f, 6.0f);
            talusDepth = 0.0f;
            gravelFraction = 0.10f;
            moisture = Math.Clamp(0.40f + (accumulatedFlow / 50.0f) * 0.40f, 0.30f, 0.85f);
        }
        else
        {
            // Moderate slopes (20 - 33 degrees): Transitional soil with scattered pebbles
            surfaceMat = MaterialId.SoilLoam;
            soilDepth = Math.Clamp((ReposeTalusScreeMin - slopeAngleDegrees) * 0.12f, 0.5f, 2.0f);
            talusDepth = 0.3f;
            gravelFraction = 0.35f;
            moisture = 0.35f;
        }

        return new LithologyProfile(
            bedrock,
            surfaceMat,
            slopeAngleDegrees,
            soilDepth,
            talusDepth,
            moisture,
            gravelFraction);
    }
}
