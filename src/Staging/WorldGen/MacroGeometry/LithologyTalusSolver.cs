using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.WorldGen.MacroGeometry;

/// <summary>
/// Unmanaged classification of lithology, caprock stratigraphy, and sediment layer properties at a column.
/// Pack = 1, 0 heap allocations.
/// Fully coupled to authentic Dwarf Fortress geological strata and continuous yield tensors.
/// </summary>
public readonly struct LithologyProfile
{
    public readonly MaterialId BedrockMaterial;    // Primary bedrock material (backward compatible alias for Caprock)
    public readonly MaterialId CaprockMaterial;    // Impermeable resistant capstone (Granite, Basalt, Quartzite)
    public readonly MaterialId SubCaprockMaterial; // Permeable softer sedimentary layer (Sandstone, Limestone, Shale)
    public readonly MaterialId BasementMaterial;   // Deep crystalline plutonic foundation (Granite, Gabbro, Basalt)
    public readonly MaterialId SurfaceMaterial;    // Top mantle (SoilLoam, SoilSilt, Sand, Scree, etc.)
    public readonly float SlopeAngleDegrees;       // Surface slope angle theta in [0, 90] degrees
    public readonly float SoilDepth;               // Thickness of regolith/alluvial soil mantle in meters
    public readonly float TalusScreeDepth;         // Thickness of broken rock talus apron in meters
    public readonly float CaprockThickness;        // Thickness of impermeable caprock layer in meters
    public readonly float SubCaprockThickness;     // Thickness of softer sedimentary strata in meters
    public readonly float Moisture;                // Surface moisture slider [0.0, 1.0]
    public readonly float GravelFraction;          // Coarse rock fragment ratio [0.0, 1.0]
    public readonly bool IsCaprockImpermeable;      // True for crystalline caprock (guarantees siphon air-pocket seal)

    public LithologyProfile(
        MaterialId bedrockMaterial,
        MaterialId surfaceMaterial,
        float slopeAngleDegrees,
        float soilDepth,
        float talusScreeDepth,
        float moisture,
        float gravelFraction)
        : this(
            bedrockMaterial: bedrockMaterial,
            caprockMaterial: bedrockMaterial,
            subCaprockMaterial: (bedrockMaterial == MaterialId.RockBasalt || bedrockMaterial == MaterialId.RockGranite) ? MaterialId.RockSandstone : MaterialId.RockShale,
            basementMaterial: MaterialId.RockGranite,
            surfaceMaterial: surfaceMaterial,
            slopeAngleDegrees: slopeAngleDegrees,
            soilDepth: soilDepth,
            talusScreeDepth: talusScreeDepth,
            caprockThickness: 8.0f,
            subCaprockThickness: 24.0f,
            moisture: moisture,
            gravelFraction: gravelFraction,
            isCaprockImpermeable: bedrockMaterial == MaterialId.RockGranite || bedrockMaterial == MaterialId.RockBasalt || bedrockMaterial == MaterialId.RockQuartzite)
    {
    }

    public LithologyProfile(
        MaterialId bedrockMaterial,
        MaterialId caprockMaterial,
        MaterialId subCaprockMaterial,
        MaterialId basementMaterial,
        MaterialId surfaceMaterial,
        float slopeAngleDegrees,
        float soilDepth,
        float talusScreeDepth,
        float caprockThickness,
        float subCaprockThickness,
        float moisture,
        float gravelFraction,
        bool isCaprockImpermeable)
    {
        BedrockMaterial = bedrockMaterial;
        CaprockMaterial = caprockMaterial;
        SubCaprockMaterial = subCaprockMaterial;
        BasementMaterial = basementMaterial;
        SurfaceMaterial = surfaceMaterial;
        SlopeAngleDegrees = slopeAngleDegrees;
        SoilDepth = soilDepth;
        TalusScreeDepth = talusScreeDepth;
        CaprockThickness = caprockThickness;
        SubCaprockThickness = subCaprockThickness;
        Moisture = moisture;
        GravelFraction = gravelFraction;
        IsCaprockImpermeable = isCaprockImpermeable;
    }
}

/// <summary>
/// Geological Slope Transport & Lithology Talus Solver.
/// Evaluates:
/// - Impermeable Solid Caprock Stratigraphy (Granite / Basalt / Quartzite over Sandstone / Limestone / Shale).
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
    /// Resolves the specific geological material stratum at a given depth below surface and world elevation.
    /// Follows Law I (Zero-allocation pure C#), Law IV (Authentic MaterialId), and Law XI (Impermeable Capstone Siphon Seal).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static MaterialId ResolveStratumMaterial(in LithologyProfile lith, float depthBelowSurface, float worldY)
    {
        if (depthBelowSurface <= lith.SoilDepth)
        {
            return lith.SurfaceMaterial;
        }

        if (depthBelowSurface <= lith.SoilDepth + lith.TalusScreeDepth)
        {
            return MaterialId.SoilSand;
        }

        float rockDepth = depthBelowSurface - (lith.SoilDepth + lith.TalusScreeDepth);

        // 1. Caprock Stratum (Impermeable Crystalline Roof)
        if (rockDepth <= lith.CaprockThickness)
        {
            return lith.CaprockMaterial;
        }

        // 2. Sub-Caprock Sedimentary Formation (Differential Weathering Horizon)
        if (rockDepth <= lith.CaprockThickness + lith.SubCaprockThickness)
        {
            return lith.SubCaprockMaterial;
        }

        // 3. Deep Plutonic Basement Rock (Granite / Gabbro / Basalt)
        return lith.BasementMaterial;
    }

    /// <summary>
    /// Solves lithology profile and caprock stratigraphy for a terrain column.
    /// 0 heap allocations, fully deterministic across discrete microticks.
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
        // 1. Stratigraphic Bedrock Determination by Altitude and Continental Province
        MaterialId caprock;
        MaterialId subCaprock;
        MaterialId basement = MaterialId.RockGranite;
        float caprockThickness;
        float subCaprockThickness;
        bool isImpermeable;

        if (surfaceElevation > 120.0f || continentalness > 0.70f)
        {
            // High Alpine Massif Summit: Impermeable massive Basalt or Granite capstone over Quartzite
            caprock = (surfaceElevation > 145.0f) ? MaterialId.RockBasalt : MaterialId.RockGranite;
            subCaprock = MaterialId.RockQuartzite;
            basement = MaterialId.RockGranite;
            caprockThickness = Math.Clamp(12.0f - erosion * 4.0f, 6.0f, 16.0f);
            subCaprockThickness = 28.0f;
            isImpermeable = true;
        }
        else if (surfaceElevation > 65.0f)
        {
            // Highland Plateaus, Mesas & Canyons: Hard Basalt/Granite Caprock over Soft Sandstone/Limestone
            caprock = (continentalness > 0.45f) ? MaterialId.RockBasalt : MaterialId.RockGranite;
            subCaprock = (erosion < 0.0f) ? MaterialId.RockSandstone : MaterialId.RockLimestone;
            basement = MaterialId.RockGranite;
            caprockThickness = Math.Clamp(8.0f - erosion * 3.0f, 4.0f, 12.0f);
            subCaprockThickness = 24.0f;
            isImpermeable = true;
        }
        else
        {
            // Lowlands, River Valleys & Coastal Basins: Sedimentary Limestone/Sandstone over Shale
            caprock = (erosion < 0.2f) ? MaterialId.RockSandstone : MaterialId.RockLimestone;
            subCaprock = MaterialId.RockShale;
            basement = MaterialId.RockGranite;
            caprockThickness = 5.0f;
            subCaprockThickness = 18.0f;
            isImpermeable = false; // Porous sedimentary cap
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
            // Sheer cliff face: Bare exposed caprock bedrock, zero soil retention
            surfaceMat = caprock;
            soilDepth = 0.0f;
            talusDepth = 0.0f;
            gravelFraction = 0.90f;
            moisture = 0.15f;
        }
        else if (slopeAngleDegrees > ReposeTalusScreeMin && slopeAngleDegrees <= 65.0f)
        {
            // Talus slope / scree apron: Coarse angular gravel accumulated from cliff weathering
            surfaceMat = MaterialId.SoilSand;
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
            bedrockMaterial: caprock,
            caprockMaterial: caprock,
            subCaprockMaterial: subCaprock,
            basementMaterial: basement,
            surfaceMaterial: surfaceMat,
            slopeAngleDegrees: slopeAngleDegrees,
            soilDepth: soilDepth,
            talusScreeDepth: talusDepth,
            caprockThickness: caprockThickness,
            subCaprockThickness: subCaprockThickness,
            moisture: moisture,
            gravelFraction: gravelFraction,
            isCaprockImpermeable: isImpermeable);
    }
}
