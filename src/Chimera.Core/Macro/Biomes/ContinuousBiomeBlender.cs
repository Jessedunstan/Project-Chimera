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
        float cont = DeterministicNoise3D.OctaveNoise2D(worldSeed + ContinentalnessSeedOffset, wx * 0.0006f, wz * 0.0006f, 2, 0.5f);
        float eros = DeterministicNoise3D.Noise2D(worldSeed + ErosionSeedOffset, wx * 0.0012f, wz * 0.0012f);
        float weird = DeterministicNoise3D.Noise2D(worldSeed + WeirdnessSeedOffset, wx * 0.0015f, wz * 0.0015f);

        return new BiomeClimateParameters(
            Math.Clamp(temp * ClimateContrast, -1.0f, 1.0f),
            Math.Clamp(moist * ClimateContrast, -1.0f, 1.0f),
            Math.Clamp(cont * ClimateContrast, -1.0f, 1.0f),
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
    /// Samples regional rocky outcrop and craggy cliff intensity [0..1] at (worldX, worldZ).
    /// Drives both rocky escarpment relief and bedrock exposure through surface topsoil (~18-22% upland coverage).
    /// Zero heap allocations.
    /// </summary>
    public static float SampleRockyOutcropIntensity(ulong worldSeed, float worldX, float worldZ)
    {
        float macroZone = DeterministicNoise3D.Noise2D(worldSeed + 6101UL, worldX * 0.0085f, worldZ * 0.0085f);
        if (macroZone < 0.05f) return 0.0f; // Fast early-out across rolling valleys/meadows
        float ridgeDetail = 1.0f - MathF.Abs(DeterministicNoise3D.Noise2D(worldSeed + 6107UL, worldX * 0.024f, worldZ * 0.024f));
        float combined = (macroZone * 0.65f) + ((ridgeDetail * ridgeDetail) * 0.55f);
        return SmoothStep(0.42f, 0.86f, combined);
    }

    /// <summary>
    /// Fast elevation-only climate sampler extracting bit-exact Continentalness and Erosion
    /// without computing unused Temperature, Moisture, or Weirdness noise octaves.
    /// </summary>
    private static void SampleElevationClimate(ulong worldSeed, float worldX, float worldZ, out float continentalness, out float erosion)
    {
        float warpX = DeterministicNoise3D.Noise2D(worldSeed + 9991UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;
        float warpZ = DeterministicNoise3D.Noise2D(worldSeed + 9992UL, worldX * 0.035f, worldZ * 0.035f) * 16.0f;

        float wx = worldX + warpX;
        float wz = worldZ + warpZ;

        float cont = DeterministicNoise3D.OctaveNoise2D(worldSeed + ContinentalnessSeedOffset, wx * 0.0006f, wz * 0.0006f, 2, 0.5f);
        float eros = DeterministicNoise3D.Noise2D(worldSeed + ErosionSeedOffset, wx * 0.0012f, wz * 0.0012f);

        continentalness = Math.Clamp(cont * ClimateContrast, -1.0f, 1.0f);
        erosion = Math.Clamp(eros * ClimateContrast, -1.0f, 1.0f);
    }

    /// <summary>
    /// Computes exact continuous floating-point surface elevation (meters) without integer quantization.
    /// Combines rolling continental relief, sharp ridged mountain crests (preserving peak character),
    /// localized rocky crag escarpments, and occasional natural sedimentary shelves (~15% of hillsides).
    /// Ranges between 16.0m and 220.0m with zero heap allocations.
    /// </summary>
    public static float CalculateContinuousSurfaceElevation(ulong worldSeed, float worldX, float worldZ)
    {
        // Elevation is driven by the same continuous climate fields that select biomes, so oceans are
        // genuinely low, plains sit on gentle lowland, and frozen/jagged peaks rise where erosion is low.
        SampleElevationClimate(worldSeed, worldX, worldZ, out float c, out float erosion);
        float mountains = DeterministicNoise3D.OctaveNoise2D(worldSeed + 202UL, worldX * 0.01f, worldZ * 0.01f, 4, 0.45f);

        float inland = SmoothStep(-0.45f, 0.15f, c);
        float oceanDepth = Math.Clamp((-0.45f - c) / 0.55f, 0.0f, 1.0f);
        float oceanFloor = OceanShelfY - (OceanAbyssDrop * oceanDepth);
        float landBase = LandBaseY + (LandInlandRise * Math.Clamp(c, 0.0f, 1.0f));
        float baseY = oceanFloor + ((landBase - oceanFloor) * inland);

        float rugged = Math.Clamp((1.0f - erosion) * 0.5f, 0.0f, 1.0f);
        float relief = mountains * (BaseRelief + (PeakRelief * rugged * rugged)) * inland;

        // Ridged multifractal mountain spine & craggy rocky outcrops:
        // Preserves sharp mountain peak character and creates natural cliff drops & stony areas.
        float rockMask = inland > 0.05f ? SampleRockyOutcropIntensity(worldSeed, worldX, worldZ) : 0.0f;
        float cragLift = 0.0f;
        if (rockMask > 0.001f || rugged > 0.35f)
        {
            float r1 = 1.0f - MathF.Abs(DeterministicNoise3D.Noise2D(worldSeed + 6113UL, worldX * 0.014f, worldZ * 0.014f));
            float r2 = 1.0f - MathF.Abs(DeterministicNoise3D.Noise2D(worldSeed + 6121UL, worldX * 0.032f, worldZ * 0.032f));
            float ridgedCrest = (r1 * r1 * 0.72f) + (r2 * r2 * 0.28f);
            cragLift = (ridgedCrest * ridgedCrest) * (18.0f * rockMask + 18.0f * rugged * rugged) * inland;
        }

        float h = baseY + relief + cragLift;

        // Occasional natural geological terraces (~15% of inland hillsides, spaced every ~4.5m vertically)
        // instead of uniform 1m voxel staircase ripples across every mountain.
        if (inland > 0.1f)
        {
            float terraceRaw = DeterministicNoise3D.Noise2D(worldSeed + 6202UL, worldX * 0.011f, worldZ * 0.011f);
            if (terraceRaw > 0.46f)
            {
                float terraceMask = SmoothStep(0.46f, 0.80f, terraceRaw) * inland;
                float phase = (h / 4.5f) * (MathF.PI * 2.0f);
                h -= MathF.Sin(phase) * (0.42f * terraceMask);
            }
        }

        return Math.Clamp(h, 16.0f, 220.0f);
    }

    /// <summary>
    /// Computes discrete integer surface elevation influenced by continentalness and mountain relief.
    /// Bit-exact with Dwarf Fortress 4-tier stratigraphy and formation scanner. Ranges between 16m and 220m.
    /// </summary>
    public static int CalculateSurfaceElevation(ulong worldSeed, int worldX, int worldZ)
    {
        return Math.Clamp((int)MathF.Floor(CalculateContinuousSurfaceElevation(worldSeed, worldX, worldZ)), 16, 220);
    }

    private const float OceanShelfY = 52.0f;
    private const float OceanAbyssDrop = 34.0f;
    private const float LandBaseY = 60.0f;
    private const float LandInlandRise = 26.0f;
    private const float BaseRelief = 24.0f;
    private const float PeakRelief = 110.0f;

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
