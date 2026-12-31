using System;
using Chimera.Core.Macro.Geology;

namespace Chimera.Core.Macro.Biomes;

/// <summary>
/// Continuous deterministic 5D climate and biome blender for infinite voxel landscapes.
/// Evaluates Temperature, Moisture, Continentalness, Erosion, and Weirdness using multi-octave 2D/3D noise.
/// Derives continuous surface elevation, biome transitions, and atmospheric floating islands with zero heap allocations.
/// </summary>
public static class ContinuousBiomeBlender
{
    // Climate noise seeds
    private const ulong TemperatureSeedOffset = 1001UL;
    private const ulong MoistureSeedOffset = 2002UL;
    private const ulong ContinentalnessSeedOffset = 3003UL;
    private const ulong ErosionSeedOffset = 4004UL;
    private const ulong WeirdnessSeedOffset = 5005UL;
    private const ulong FloatingIslandSeedOffset = 7007UL;

    /// <summary>Gradient noise rarely reaches +/-1; contrast stretch lets extreme biomes (desert, frozen peaks, marsh) be reachable.</summary>
    private const float ClimateContrast = 1.6f;

    /// <summary>
    /// Samples continuous 5D climate coordinates at the given (worldX, worldZ) location.
    /// Zero heap allocations.
    /// </summary>
    public static BiomeClimateParameters SampleClimate(ulong worldSeed, int worldX, int worldZ)
        => SampleClimate(worldSeed, (float)worldX, (float)worldZ);

    /// <summary>
    /// Samples only the climate temperature coordinate [-1..1]. The result is equal to
    /// <see cref="SampleClimate(ulong, float, float)"/>.Temperature, with 3 noise samples in place of 7.
    /// Zero heap allocations.
    /// </summary>
    public static float SampleTemperature(ulong worldSeed, float worldX, float worldZ)
    {
        float warpX = DeterministicNoise3D.Noise2D(worldSeed + 9991UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;
        float warpZ = DeterministicNoise3D.Noise2D(worldSeed + 9992UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;
        float temp = DeterministicNoise3D.Noise2D(worldSeed + TemperatureSeedOffset, (worldX + warpX) * 0.0008f, (worldZ + warpZ) * 0.0008f);
        return Math.Clamp(temp * ClimateContrast, -1.0f, 1.0f);
    }

    /// <summary>
    /// Samples continuous 5D climate coordinates at fractional (worldX, worldZ) coordinates.
    /// Zero heap allocations.
    /// </summary>
    public static BiomeClimateParameters SampleClimate(ulong worldSeed, float worldX, float worldZ)
    {
        // High-frequency domain warping on coordinate sampling produces natural wandering biome borders,
        // eliminating laser-straight artificial step transitions across integer coordinates.
        float warpX = DeterministicNoise3D.Noise2D(worldSeed + 9991UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;
        float warpZ = DeterministicNoise3D.Noise2D(worldSeed + 9992UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;

        float wx = worldX + warpX;
        float wz = worldZ + warpZ;

        // Low spatial frequencies (~0.0006f to 0.0015f) for realistic biome scale spanning 600-1500 meters
        float temp = DeterministicNoise3D.Noise2D(worldSeed + TemperatureSeedOffset, wx * 0.0008f, wz * 0.0008f);
        float moist = DeterministicNoise3D.Noise2D(worldSeed + MoistureSeedOffset, wx * 0.0010f, wz * 0.0010f);
        TectonicPlateSample plate = TectonicPlateField.SamplePlate(worldSeed, worldX, worldZ);
        // Single source of continentalness: the exact crustal factor CalculateTectonicBaseElevation uses for
        // bathymetry/land (same warp, same coastal detail), so ocean/shore biomes cannot sit on dry land or
        // land biomes 60m under the sea (biome <-> elevation coherence).
        float cont = SampleCrustalContinentalness(worldSeed, plate, wx, wz);
        float eros = DeterministicNoise3D.Noise2D(worldSeed + ErosionSeedOffset, wx * 0.0012f, wz * 0.0012f);
        float weird = DeterministicNoise3D.Noise2D(worldSeed + WeirdnessSeedOffset, wx * 0.0015f, wz * 0.0015f);

        // Leeward rain shadow behind convergent continental mountain arcs
        float shadowedMoist = Math.Clamp((moist * ClimateContrast) - (plate.RainShadow * 0.65f), -1.0f, 1.0f);

        return new BiomeClimateParameters(
            Math.Clamp(temp * ClimateContrast, -1.0f, 1.0f),
            shadowedMoist,
            cont,
            Math.Clamp(eros * ClimateContrast, -1.0f, 1.0f),
            Math.Clamp(weird, -1.0f, 1.0f)
        );
    }

    /// <summary>
    /// Evaluates the surface biome at (worldX, worldZ) with zero heap allocations.
    /// </summary>
    public static BiomeId GetBiomeAt(ulong worldSeed, int worldX, int worldZ)
    {
        var climate = SampleClimate(worldSeed, worldX, worldZ);
        return BiomeRegistry.FindSurfaceBiome(in climate);
    }

    /// <summary>
    /// Samples regional rocky outcrop, craggy knoll, and cliff escarpment intensity [0..1] at (worldX, worldZ).
    /// Drives both macro rocky provinces/cliff escarpments and localized lowland/upland stony outcrops
    /// with zero heap allocations and fast early-out in deep lush valleys.
    /// </summary>
    public static float SampleRockyOutcropIntensity(ulong worldSeed, float worldX, float worldZ)
    {
        float macroZone = DeterministicNoise3D.Noise2D(worldSeed + 6101UL, worldX * 0.0068f, worldZ * 0.0068f);
        if (macroZone < -0.32f)
        {
            return 0.0f; // Fast early-out across lush rolling valleys and deep meadows
        }

        float localNoise = DeterministicNoise3D.Noise2D(worldSeed + 6107UL, worldX * 0.023f, worldZ * 0.023f);
        float ridgeDetail = 1.0f - MathF.Abs(localNoise);

        // Broad rocky uplands & karst escarpment belts
        float macroRock = SmoothStep(0.06f, 0.56f, macroZone);
        // Sharp localized boulder-strewn crags & stony shoulders visible even in midland/coastal hills
        float localKnoll = SmoothStep(0.36f, 0.74f, localNoise) * SmoothStep(-0.32f, 0.14f, macroZone);
        // Ridged rock spine veins cutting across hillsides
        float ridgeVein = SmoothStep(0.56f, 0.90f, ridgeDetail) * SmoothStep(-0.12f, 0.34f, macroZone);

        return Math.Clamp(MathF.Max((macroRock * 0.85f) + (ridgeVein * 0.48f), localKnoll * 0.94f), 0.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates continuous 3D craggy geological rock fracture & strata-shelf micro-displacement in [-1..+1].
    /// Strictly deterministic across world coordinates so Dual Contouring 17x17x17 chunk boundaries
    /// stay bit-for-bit watertight while giving exposed bedrock angular shelves and jagged crags.
    /// Zero heap allocations.
    /// </summary>
    public static float SampleRockCragFracture3D(ulong worldSeed, float worldX, float worldY, float worldZ)
    {
        // Horizontal sedimentary bedding ledges + multi-scale oblique tectonic fracture cleavage
        float strataWarp = DeterministicNoise3D.Noise2D(worldSeed + 6301UL, worldX * 0.08f, worldZ * 0.08f) * 1.65f;
        float strataRaw = MathF.Sin((worldY + strataWarp) * 1.55f);
        float strataLedge = MathF.CopySign(MathF.Pow(MathF.Abs(strataRaw), 0.72f), strataRaw);
        float crag3D = DeterministicNoise3D.Noise3D(worldSeed + 6311UL, worldX * 0.17f, worldY * 0.14f, worldZ * 0.17f);
        float fineCrag3D = DeterministicNoise3D.Noise3D(worldSeed + 6323UL, worldX * 0.39f, worldY * 0.34f, worldZ * 0.39f);
        // Sharp angular ridge fold (1 - 2|n|) produces faceted rock juts and deep clefts rather than round bubbles
        float primaryFold = 1.0f - (2.0f * MathF.Abs(crag3D));
        float secondaryFold = 1.0f - (2.0f * MathF.Abs(fineCrag3D));
        float angularFold = (primaryFold * 0.70f) + (secondaryFold * 0.30f);
        return Math.Clamp((strataLedge * 0.36f) + (angularFold * 0.64f), -1.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates the continuous deterministic watershed valley corridor potential [0..1] at (worldX, worldZ)
    /// directly from the Priority-Flood + D8 watershed-routed drainage accumulation network, enhanced with
    /// multi-scale fractal meandering. Zero heap allocations.
    /// </summary>
    public static float SampleWatershedValleyFactor(ulong worldSeed, float worldX, float worldZ)
    {
        MacroGeomorphologyTileCache.Sample(worldSeed, worldX, worldZ, out _, out float drainageArea, out float sedimentDepth, out float lakeWaterY);
        return ComputeWatershedValleyFromDrainage(worldSeed, worldX, worldZ, drainageArea, sedimentDepth, lakeWaterY);
    }

    private static float ComputeWatershedValleyFromDrainage(
        ulong worldSeed,
        float worldX,
        float worldZ,
        float drainageArea,
        float sedimentDepth,
        float lakeWaterY)
    {
        float logArea = MathF.Log2(MathF.Max(1.0f, drainageArea));
        // Primary watershed valley corridors track real accumulated runoff (drainageArea >= ~10..36+)
        float trunkValley = SmoothStep(2.4f, 4.9f, logArea);

        // Sub-grid fractal meander modulation so 16m drainage cells flow into organic winding valleys
        float meander = DeterministicNoise3D.OctaveNoise2D(worldSeed + 6407UL, worldX * 0.0085f, worldZ * 0.0085f, 2, 0.5f);
        float valleyMod = 0.82f + (0.28f * meander);

        float alluvialBoost = SmoothStep(0.35f, 1.8f, sedimentDepth) * 0.35f;

        return Math.Clamp(MathF.Max(trunkValley * valleyMod, alluvialBoost), 0.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates a watershed-routed fractal branching river channel [0..1] derived from real D8 drainage
    /// accumulation in MacroGeomorphologyTileCache, fractal dendritic tributaries, and coastal estuary flare.
    /// Zero heap allocations.
    /// </summary>
    public static float SampleRiverChannelFactor(ulong worldSeed, float worldX, float worldZ, float inland)
    {
        MacroGeomorphologyTileCache.Sample(worldSeed, worldX, worldZ, out _, out float drainageArea, out float sedimentDepth, out float lakeWaterY);
        return ComputeWatershedRiverChannelFactor(worldSeed, worldX, worldZ, inland, drainageArea, sedimentDepth, lakeWaterY);
    }

    private static float ComputeWatershedRiverChannelFactor(
        ulong worldSeed,
        float worldX,
        float worldZ,
        float inland,
        float drainageArea,
        float sedimentDepth,
        float lakeWaterY)
    {
        float logArea = MathF.Log2(MathF.Max(1.0f, drainageArea));
        if (logArea < 1.15f && sedimentDepth < 0.25f)
        {
            return 0.0f;
        }

        // Multi-scale fractal domain warp for natural meandering sinuosity (no straight noise creases)
        float warpX = DeterministicNoise3D.OctaveNoise2D(worldSeed + 9991UL, worldX * 0.0075f, worldZ * 0.0075f, 2, 0.5f) * 26.0f;
        float warpZ = DeterministicNoise3D.OctaveNoise2D(worldSeed + 9992UL, worldX * 0.0075f, worldZ * 0.0075f, 2, 0.5f) * 26.0f;
        float wx = worldX + warpX;
        float wz = worldZ + warpZ;

        // Primary mainstem river channel driven directly by routed drainage area, flaring into coastal estuaries
        float estuaryFlare = 1.0f - SmoothStep(0.05f, 0.45f, inland);
        float trunkThresholdLow = 2.00f - (0.40f * estuaryFlare);
        float trunk = SmoothStep(trunkThresholdLow, 5.60f, logArea);

        // Fractal dendritic tributary network: organic branching streams emerging within real accumulating sub-basins
        float subBasin = SmoothStep(1.20f, 4.20f, logArea);
        float branchField1 = DeterministicNoise3D.OctaveNoise2D(worldSeed + 6419UL, wx * 0.0085f, wz * 0.0085f, 3, 0.50f);
        float branchField2 = DeterministicNoise3D.OctaveNoise2D(worldSeed + 6437UL, wx * 0.0185f, wz * 0.0185f, 2, 0.48f);
        // Smooth Gaussian filament around zero-mean dendritic contour (C1 continuous, slope-bounded)
        float filament1 = MathF.Exp(-branchField1 * branchField1 * 6.5f);
        float filament2 = MathF.Exp(-branchField2 * branchField2 * 8.0f);
        float dendritic = subBasin * MathF.Max(filament1 * 0.84f, filament1 * 0.45f + filament2 * 0.52f);

        // Alluvial sediment fans widen channels naturally
        float deltaChannel = SmoothStep(0.45f, 2.2f, sedimentDepth) * SmoothStep(1.6f, 3.4f, logArea) * 0.72f;

        return Math.Clamp(MathF.Max(MathF.Max(trunk, dendritic), deltaChannel), 0.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates enclosed high-altitude alpine tarn / mountain lake basins [0..1] at (worldX, worldZ)
    /// with a deterministic bank-clamped water level. Zero heap allocations.
    /// </summary>
    public static float SampleAlpineTarnBasin(ulong worldSeed, float worldX, float worldZ, out int tarnWaterLevelY)
    {
        tarnWaterLevelY = GeologicalStratigraphyGenerator.DefaultSeaLevelY;
        float tarnNoise = DeterministicNoise3D.Noise2D(worldSeed + 6503UL, worldX * 0.0052f, worldZ * 0.0052f);
        if (tarnNoise < 0.58f)
        {
            return 0.0f;
        }

        float basin = SmoothStep(0.58f, 0.86f, tarnNoise);
        float elevBand = DeterministicNoise3D.Noise2D(worldSeed + 6517UL, worldX * 0.0018f, worldZ * 0.0018f);
        tarnWaterLevelY = GeologicalStratigraphyGenerator.DefaultSeaLevelY + 16 + (int)(Math.Clamp((elevBand + 1.0f) * 0.5f, 0.0f, 1.0f) * 14.0f);
        return basin;
    }

    /// <summary>
    /// Fast elevation-only climate sampler extracting bit-exact Continentalness, Erosion,
    /// and the domain-warped tectonic shear vector without computing unused Temperature, Moisture, or Weirdness.
    /// </summary>
    private static void SampleElevationClimate(
        ulong worldSeed,
        float worldX,
        float worldZ,
        out float continentalness,
        out float erosion,
        out float warpX,
        out float warpZ)
    {
        warpX = DeterministicNoise3D.Noise2D(worldSeed + 9991UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;
        warpZ = DeterministicNoise3D.Noise2D(worldSeed + 9992UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;

        float wx = worldX + warpX;
        float wz = worldZ + warpZ;

        float cont = DeterministicNoise3D.OctaveNoise2D(worldSeed + ContinentalnessSeedOffset, wx * 0.0006f, wz * 0.0006f, 2, 0.5f);
        float eros = DeterministicNoise3D.Noise2D(worldSeed + ErosionSeedOffset, wx * 0.0012f, wz * 0.0012f);

        continentalness = Math.Clamp(cont * ClimateContrast, -1.0f, 1.0f);
        erosion = Math.Clamp(eros * ClimateContrast, -1.0f, 1.0f);
    }

    /// <summary>
    /// Computes the tectonic + ocean bathymetry + convergent orogeny base elevation (meters) in [-64..384]
    /// BEFORE macro stream-power fluvial erosion. Shared by MacroGeomorphologyTileCache and CalculateContinuousSurfaceElevation.
    /// Zero heap allocations.
    /// </summary>
    public static float CalculateTectonicBaseElevation(ulong worldSeed, float worldX, float worldZ, out TectonicPlateSample plate)
    {
        plate = TectonicPlateField.SamplePlate(worldSeed, worldX, worldZ);

        float warpX = DeterministicNoise3D.Noise2D(worldSeed + 9991UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;
        float warpZ = DeterministicNoise3D.Noise2D(worldSeed + 9992UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;
        float wx = worldX + warpX;
        float wz = worldZ + warpZ;

        // Bimodal crustal factor drives real ocean basins (~45-50%) vs continents (~50-55%)
        float c = SampleCrustalContinentalness(worldSeed, plate, wx, wz);
        float eros = Math.Clamp(DeterministicNoise3D.Noise2D(worldSeed + ErosionSeedOffset, wx * 0.0012f, wz * 0.0012f) * ClimateContrast, -1.0f, 1.0f);

        float inland = SmoothStep(-0.30f, 0.30f, c);
        float deepOceanT = SmoothStep(-0.18f, -0.78f, c);
        // Bathymetry: shelf at ~42-50m, abyssal plains at -22..-34m (78-90m below SeaLevel 56m)
        float oceanFloor = OceanShelfY - (OceanAbyssDrop * deepOceanT);
        // Subduction trenches on convergent oceanic boundaries drop down to ~-52m (108m below sea level)
        float trenchMask = SmoothStep(0.05f, -0.20f, c) * SmoothStep(0.12f, 0.35f, plate.Convergence);
        oceanFloor -= plate.BoundaryProximity * trenchMask * 28.0f;

        // Divergent mid-ocean ridges & volcanic island arcs
        float ridgeMask = SmoothStep(0.10f, -0.15f, c) * SmoothStep(-0.15f, -0.40f, plate.Convergence);
        if (ridgeMask > 0.001f)
        {
            float arcNoise = 1.0f - MathF.Abs(DeterministicNoise3D.Noise2D(worldSeed + 6701UL, wx * 0.004f, wz * 0.004f));
            oceanFloor += plate.BoundaryProximity * ridgeMask * 42.0f * (0.45f + (0.55f * arcNoise * arcNoise));
        }
        // Isolated volcanic oceanic archipelago islands (hotspot chains rising cleanly from deep ocean)
        float islandN = DeterministicNoise3D.Noise2D(worldSeed + 6733UL, wx * 0.0055f, wz * 0.0055f);
        float islandLift = SmoothStep(0.66f, 0.90f, islandN) * SmoothStep(-0.05f, -0.30f, c) * 95.0f;
        oceanFloor += islandLift;

        float landBase = LandBaseY + (LandInlandRise * Math.Clamp(c, 0.0f, 1.0f));
        float baseY = oceanFloor + ((landBase - oceanFloor) * inland);

        // Quilez Tectonic Domain-Warped & Elevation-Weighted Erosion fBm (3 inline octaves)
        float mwx = worldX + (warpX * 1.45f);
        float mwz = worldZ + (warpZ * 1.45f);
        float o0 = DeterministicNoise3D.Noise2D(worldSeed + 202UL, mwx * 0.0085f, mwz * 0.0085f);
        float uplandWeight = 0.45f + (0.55f * SmoothStep(-0.28f, 0.48f, o0));
        float o1 = DeterministicNoise3D.Noise2D(worldSeed + 211UL, (mwx + o0 * 14.0f) * 0.019f, (mwz - o0 * 14.0f) * 0.019f);
        float o2 = DeterministicNoise3D.Noise2D(worldSeed + 223UL, mwx * 0.041f, mwz * 0.041f);
        float mountains = (o0 * 0.62f) + (o1 * 0.27f * uplandWeight) + (o2 * 0.11f * uplandWeight * uplandWeight);

        float rugged = Math.Clamp((1.0f - eros) * 0.5f, 0.0f, 1.0f);
        float relief = mountains * (BaseRelief + (PeakRelief * rugged * rugged)) * inland;

        // Towering convergent plate orogeny: positive-definite uplift up to 310..365m on continental collision arcs
        // Uses inland*inland directly (no nested SmoothStep derivative amplification -> provably smooth <= 5m/m).
        float convFactor = SmoothStep(0.05f, 0.72f, plate.Convergence);
        float tectonicUplift = 0.0f;
        if (inland > 0.01f && convFactor > 0.001f)
        {
            float spineN = DeterministicNoise3D.Noise2D(worldSeed + 6719UL, mwx * 0.0038f, mwz * 0.0038f);
            float spineRidge = 1.0f - MathF.Abs(spineN);
            tectonicUplift = plate.BoundaryProximity * convFactor * inland * inland * (155.0f + (95.0f * spineRidge * spineRidge));
        }

        // Secondary alpine spine + rocky outcrops (directly scaled by inland with zero nested cliff steps)
        float rockMask = inland > 0.01f ? SampleRockyOutcropIntensity(worldSeed, mwx, mwz) * inland : 0.0f;
        float cragLift = 0.0f;
        float escarpmentDrop = 0.0f;
        if (rockMask > 0.01f || rugged > 0.30f || tectonicUplift > 1.0f)
        {
            float n1 = DeterministicNoise3D.Noise2D(worldSeed + 6113UL, mwx * 0.0115f, mwz * 0.0115f);
            float n2 = DeterministicNoise3D.Noise2D(worldSeed + 6121UL, mwx * 0.0285f, mwz * 0.0285f);
            float r1 = 1.0f - MathF.Abs(n1);
            float r2 = 1.0f - MathF.Abs(n2);
            float ridgedCrest = (r1 * r1 * 0.66f) + (r2 * r2 * (0.20f + 0.22f * r1));

            cragLift = ridgedCrest * ((16.5f * rockMask) + (38.0f * rugged * rugged) + (0.22f * tectonicUplift)) * inland;

            float faultStrength = MathF.Max(SmoothStep(0.14f, 0.42f, rockMask), SmoothStep(0.42f, 0.85f, rugged));
            if (faultStrength > 0.001f)
            {
                float scarpStep = SmoothStep(-0.15f, 0.15f, n1);
                float cragBluff = SmoothStep(0.38f, 0.66f, r2) * 5.2f * rockMask;
                escarpmentDrop = (((scarpStep - 0.5f) * 14.5f * faultStrength) + cragBluff) * inland;
            }
        }

        float h = baseY + relief + tectonicUplift + cragLift + escarpmentDrop;

        // Note: real watershed-routed rivers and valley incision are computed post-routing in
        // MacroGeomorphologyTileCache + CalculateContinuousSurfaceElevation so D8 routes cleanly over tectonic relief.
        float seaLevelF = GeologicalStratigraphyGenerator.DefaultSeaLevelY;

        // Seed-driven alpine tarn / glacial cirque lake basins
        if (inland > 0.30f && h > seaLevelF + 14.0f)
        {
            float tarnBasin = SampleAlpineTarnBasin(worldSeed, worldX, worldZ, out int tarnWaterY);
            if (tarnBasin > 0.05f && h > tarnWaterY - 3.5f)
            {
                float drop = MathF.Min(h - (tarnWaterY - 3.5f), 8.0f);
                h -= drop * tarnBasin * 0.85f;
            }
        }

        // Coastal sea-stack pillars rising out of rocky surf zones (smooth envelope)
        float stackZone = SmoothStep(-0.14f, -0.02f, inland) * (1.0f - SmoothStep(0.06f, 0.16f, inland));
        if (stackZone > 0.001f && rockMask > 0.42f)
        {
            float stackNoise = DeterministicNoise3D.Noise2D(worldSeed + 6619UL, mwx * 0.042f, mwz * 0.042f);
            h += SmoothStep(0.66f, 0.92f, stackNoise) * 10.5f * rockMask * stackZone;
        }

        // Arid flat-topped sandstone mesas & buttes in warm/dry inland provinces (smooth envelope)
        float mesaInland = SmoothStep(0.22f, 0.42f, inland);
        if (mesaInland > 0.001f && h > seaLevelF + 4.0f)
        {
            float temp = DeterministicNoise3D.Noise2D(worldSeed + TemperatureSeedOffset, wx * 0.0008f, wz * 0.0008f) * ClimateContrast;
            float moist = DeterministicNoise3D.Noise2D(worldSeed + MoistureSeedOffset, wx * 0.0010f, wz * 0.0010f) * ClimateContrast;
            float aridMask = SmoothStep(0.25f, 0.60f, temp) * SmoothStep(-0.25f, -0.60f, moist) * mesaInland;
            if (aridMask > 0.001f)
            {
                float mesaNoise = DeterministicNoise3D.Noise2D(worldSeed + 6637UL, mwx * 0.013f, mwz * 0.013f);
                h += SmoothStep(0.42f, 0.68f, mesaNoise) * 11.5f * aridMask;
            }
        }

        // Occasional localized natural sedimentary shelves / benches
        if (inland > 0.12f && h > seaLevelF + 7.0f)
        {
            float terraceRaw = DeterministicNoise3D.Noise2D(worldSeed + 6202UL, mwx * 0.011f, mwz * 0.011f);
            if (terraceRaw > 0.40f)
            {
                float terraceMask = SmoothStep(0.40f, 0.78f, terraceRaw) * inland;
                float phase = (h / 5.5f) * (MathF.PI * 2.0f);
                float shelfWave = MathF.Sin(phase) + (0.28f * MathF.Sin(phase * 2.0f));
                h -= shelfWave * (0.60f * terraceMask);
            }
        }

        return Math.Clamp(h, MinWorldElevationY, MaxWorldElevationY);
    }

    /// <summary>
    /// Computes exact continuous floating-point surface elevation (meters) combining Voronoi plate tectonics,
    /// bimodal ocean bathymetry, towering convergent mountain orogeny, infinite pooled Stream Power Law
    /// macro-tile fluvial erosion, watershed-routed fractal river channels, and spillway lake basins.
    /// Ranges between -64.0m and 384.0m with zero steady-state heap allocations.
    /// </summary>
    public static float CalculateContinuousSurfaceElevation(ulong worldSeed, float worldX, float worldZ)
    {
        float baseH = CalculateTectonicBaseElevation(worldSeed, worldX, worldZ, out TectonicPlateSample plate);
        MacroGeomorphologyTileCache.Sample(worldSeed, worldX, worldZ, out float erodedDelta, out float drainageArea, out float sedimentDepth, out float lakeWaterY);
        float h = baseH + erodedDelta;

        float seaLevelF = GeologicalStratigraphyGenerator.DefaultSeaLevelY;
        float warpX = DeterministicNoise3D.Noise2D(worldSeed + 9991UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;
        float warpZ = DeterministicNoise3D.Noise2D(worldSeed + 9992UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;
        float wx = worldX + warpX;
        float wz = worldZ + warpZ;
        float c = SampleCrustalContinentalness(worldSeed, plate, wx, wz);
        float inland = SmoothStep(-0.30f, 0.30f, c);

        // Wire real watershed-routed drainageArea & fractal branching into river channel & valley incision
        if (inland > 0.04f && h > seaLevelF - 3.5f)
        {
            float riverFactor = ComputeWatershedRiverChannelFactor(worldSeed, worldX, worldZ, inland, drainageArea, sedimentDepth, lakeWaterY);
            if (riverFactor > 0.01f)
            {
                float dischargeNorm = SmoothStep(1.4f, 6.2f, MathF.Log2(MathF.Max(1.0f, drainageArea)));
                float valleyScale = SmoothStep(seaLevelF - 1.5f, seaLevelF + 22.0f, h) * inland;
                h -= riverFactor * (4.5f + (5.5f * dischargeNorm)) * valleyScale;

                if (riverFactor > 0.36f && h > seaLevelF - 4.5f && h < seaLevelF + 22.0f)
                {
                    float rawMoist = DeterministicNoise3D.Noise2D(worldSeed + MoistureSeedOffset, wx * 0.0010f, wz * 0.0010f) * ClimateContrast;
                    float moisture = Math.Clamp(rawMoist - (plate.RainShadow * 0.65f), -1.0f, 1.0f);
                    float wetClimate = SmoothStep(-0.72f, -0.22f, moisture);
                    float lowlandEnvelope = 1.0f - SmoothStep(seaLevelF + 6.0f, seaLevelF + 22.0f, h);
                    float channelProfile = SmoothStep(0.36f, 0.88f, riverFactor);
                    float targetBedY = seaLevelF - 1.2f - (3.4f * channelProfile);
                    float bedBlend = channelProfile * MathF.Max(wetClimate, dischargeNorm * 0.65f) * SmoothStep(0.04f, 0.22f, inland) * lowlandEnvelope;
                    if (bedBlend > 0.001f && h > targetBedY)
                    {
                        float neededDrop = MathF.Min(h - targetBedY, 9.5f);
                        h -= neededDrop * bedBlend;
                    }
                }
            }
        }

        // Wire Priority-Flood spillway lake water tables (lakeWaterY) smoothly without cliff jumps
        if (float.IsFinite(lakeWaterY) && lakeWaterY >= seaLevelF + 4.0f && h < lakeWaterY)
        {
            float lakeDepth = lakeWaterY - h;
            float shoreTaper = SmoothStep(0.0f, 3.0f, lakeDepth) * (1.0f - SmoothStep(8.0f, 16.0f, lakeDepth));
            float basinFloor = lakeWaterY - 1.25f - MathF.Min(2.5f, lakeDepth * 0.75f);
            float delta = Math.Clamp(basinFloor - h, -2.0f, 1.0f);
            h += delta * shoreTaper * 0.5f;
        }

        // Gentle alluvial sediment aggradation along low-slope floodplains
        if (sedimentDepth > 0.25f && h > seaLevelF - 2.0f && h < seaLevelF + 18.0f)
        {
            float plainMask = 1.0f - SmoothStep(seaLevelF + 4.0f, seaLevelF + 18.0f, h);
            h += MathF.Min(1.2f, sedimentDepth * 0.22f) * plainMask;
        }

        return Math.Clamp(h, MinWorldElevationY, MaxWorldElevationY);
    }

    /// <summary>
    /// Computes discrete integer surface elevation influenced by plate tectonics, oceans, and Stream Power erosion.
    /// Ranges between -64m and 384m.
    /// </summary>
    public static int CalculateSurfaceElevation(ulong worldSeed, int worldX, int worldZ)
    {
        return Math.Clamp((int)MathF.Floor(CalculateContinuousSurfaceElevation(worldSeed, worldX, worldZ)), (int)MinWorldElevationY, (int)MaxWorldElevationY);
    }

    /// <summary>
    /// Shared continentalness in [-1..1]: tectonic crustal factor + domain-warped coastal detail.
    /// Used by both the climate/biome sampler and the elevation model. Zero heap allocations.
    /// </summary>
    private static float SampleCrustalContinentalness(ulong worldSeed, in TectonicPlateSample plate, float warpedX, float warpedZ)
    {
        float coastalDetail = DeterministicNoise3D.Noise2D(worldSeed + ContinentalnessSeedOffset, warpedX * 0.0014f, warpedZ * 0.0014f) * 0.14f;
        return Math.Clamp(plate.CrustalFactor + coastalDetail, -1.0f, 1.0f);
    }

    public const float MinWorldElevationY = -64.0f;
    public const float MaxWorldElevationY = 384.0f;
    private const float OceanShelfY = 50.0f;
    private const float OceanAbyssDrop = 76.0f;
    private const float LandBaseY = 60.0f;
    private const float LandInlandRise = 26.0f;
    private const float BaseRelief = 26.0f;
    private const float PeakRelief = 118.0f;

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }
    /// <summary>
    /// Evaluates whether the given coordinate (worldX, worldY, worldZ) resides within a Pandora Floating Sky Island.
    /// Floating islands spawn at altitudes Y = 130..210 when Weirdness >= 0.70.
    /// Generates inverted parabolic massifs using continuous 3D density noise. Zero allocations.
    /// </summary>
    public static bool IsFloatingIslandCell(ulong worldSeed, int worldX, int worldY, int worldZ, out bool isBottomVines, out bool isWaterfallSpring)
    {
        isBottomVines = false;
        isWaterfallSpring = false;

        if (worldY < 125 || worldY > 215)
        {
            return false;
        }

        // Weirdness gate for atmospheric sky islands
        float weirdness = DeterministicNoise3D.Noise2D(worldSeed + WeirdnessSeedOffset, worldX * 0.0015f, worldZ * 0.0015f);
        if (weirdness < 0.35f) // Floating islands form in regions with high weirdness
        {
            return false;
        }

        // Parabolic vertical envelope centered around Y = 168m
        float dy = (worldY - 168.0f) / 36.0f;
        float verticalFalloff = dy * dy; // 0.0 at center, 1.0 at edges (Y=132, Y=204)

        if (verticalFalloff >= 1.0f)
        {
            return false;
        }

        // 3D density noise carving the massifs, hollows, and overhangs
        float islandNoise = DeterministicNoise3D.Noise3D(
            worldSeed + FloatingIslandSeedOffset,
            worldX * 0.022f,
            worldY * 0.030f,
            worldZ * 0.022f
        );

        // Density threshold: positive inside solid island
        float density = islandNoise - (verticalFalloff * 0.75f);

        if (density > 0.15f)
        {
            // Cliff edge check for cascading waterfalls
            if (worldY >= 155 && worldY <= 175)
            {
                float springNoise = DeterministicNoise3D.Noise2D(worldSeed + 8008UL, worldX * 0.05f, worldZ * 0.05f);
                if (springNoise > 0.88f && density < 0.22f)
                {
                    isWaterfallSpring = true;
                }
            }

            return true;
        }

        // Hanging root & vine check: directly below island bottom (density between 0.02 and 0.15 at lower altitudes)
        if (worldY < 155 && density > 0.04f)
        {
            float vineNoise = DeterministicNoise3D.Noise3D(worldSeed + 9009UL, worldX * 0.12f, worldY * 0.15f, worldZ * 0.12f);
            if (vineNoise > 0.35f)
            {
                isBottomVines = true;
                return true;
            }
        }

        return false;
    }
}
