using System;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// Fast 0-allocation procedural elevation, subterranean cavern sonar, and Fog-of-War RGBA radar buffer generator.
/// Follows Law I (Pure C# Core, zero engine coupling) and Law V (Procedural derivation from seed stratigraphy).
/// Multi-Benefit Synergy: Combines surface topographical biomes, Dwarf Fortress 3-tier subterranean cavern sonar,
/// and chunk-level Fog-of-War exploration tracking in a single zero-allocation span pass.
/// </summary>
public static class MiniMapElevationSampler
{
    public const int WaterSeaLevelY = 56;

    // Surface RGBA Palette (Pre-baked values for zero allocation)
    private static readonly (byte R, byte G, byte B, byte A) ColorDeepWater = (20, 68, 115, 230);
    private static readonly (byte R, byte G, byte B, byte A) ColorShallowWater = (27, 108, 168, 230);
    private static readonly (byte R, byte G, byte B, byte A) ColorShoreSand = (200, 179, 130, 235);
    private static readonly (byte R, byte G, byte B, byte A) ColorLowlandGrass = (56, 142, 60, 240);
    private static readonly (byte R, byte G, byte B, byte A) ColorHighlandForest = (46, 125, 50, 240);
    private static readonly (byte R, byte G, byte B, byte A) ColorSubalpineStone = (97, 97, 97, 245);
    private static readonly (byte R, byte G, byte B, byte A) ColorAlpineSnow = (236, 239, 241, 255);

    // Subterranean Cavern Sonar RGBA Palette
    private static readonly (byte R, byte G, byte B, byte A) ColorCavernSporeForest = (32, 185, 138, 235);
    private static readonly (byte R, byte G, byte B, byte A) ColorCavernSunkenSeaVoid = (38, 92, 148, 235);
    private static readonly (byte R, byte G, byte B, byte A) ColorCavernAbyssVoid = (138, 56, 195, 235);
    private static readonly (byte R, byte G, byte B, byte A) ColorCavernWater = (16, 128, 185, 240);
    private static readonly (byte R, byte G, byte B, byte A) ColorCavernMagma = (245, 98, 22, 245);
    private static readonly (byte R, byte G, byte B, byte A) ColorAdamantineSpire = (64, 235, 255, 255);
    private static readonly (byte R, byte G, byte B, byte A) ColorMineralVein = (212, 168, 54, 235);
    private static readonly (byte R, byte G, byte B, byte A) ColorSolidBedrock = (28, 33, 42, 240);

    // Fog of War Shroud Palette
    private static readonly (byte R, byte G, byte B, byte A) ColorUnexploredShroud = (13, 18, 27, 238);
    private static readonly (byte R, byte G, byte B, byte A) ColorUnexploredGrid = (20, 28, 42, 238);

    /// <summary>
    /// Samples a square grid centered at (centerWorldX, centerWorldZ) spanning radiusMeters,
    /// writing RGBA8 bytes directly into destinationRgba.
    /// Destination span must have length at least resolution * resolution * 4.
    /// </summary>
    public static void SampleRgbaBuffer(
        GeologicalStratigraphyGenerator stratigraphy,
        int centerWorldX,
        int centerWorldZ,
        int radiusMeters,
        int resolution,
        Span<byte> destinationRgba)
    {
        SampleMultiBiomeFogOfWarBuffer(
            stratigraphy,
            cavernGen: null,
            fogOfWar: null,
            centerWorldX: centerWorldX,
            centerWorldY: 200,
            centerWorldZ: centerWorldZ,
            radiusMeters: radiusMeters,
            resolution: resolution,
            enforceFogOfWar: false,
            destinationRgba: destinationRgba,
            out _,
            out _);
    }

    /// <summary>
    /// Multi-Biome &amp; Fog-of-War aware sampler. Automatically switches between Surface Topographical mode
    /// and Subterranean Cavern Sonar mode when centerWorldY descends below surface elevation - 4m,
    /// and applies chunk-level Fog-of-War discovery shrouding when enforceFogOfWar is enabled.
    /// Allocates 0 bytes on the managed heap.
    /// </summary>
    public static void SampleMultiBiomeFogOfWarBuffer(
        GeologicalStratigraphyGenerator stratigraphy,
        DfCavernStratigraphyGenerator? cavernGen,
        SubterraneanFogOfWarEngine? fogOfWar,
        int centerWorldX,
        int centerWorldY,
        int centerWorldZ,
        int radiusMeters,
        int resolution,
        bool enforceFogOfWar,
        Span<byte> destinationRgba,
        out bool isSubterraneanMode,
        out float exploredPercentage)
    {
        SampleMultiBiomeFogOfWarBuffer(
            stratigraphy,
            cavernGen,
            fogOfWar,
            colonyExploration: null,
            centerWorldX,
            centerWorldY,
            centerWorldZ,
            radiusMeters,
            resolution,
            enforceFogOfWar,
            destinationRgba,
            out isSubterraneanMode,
            out exploredPercentage);
    }

    /// <summary>
    /// Multi-Biome, 2D Colony Cartographic Exploration Bitmask &amp; Fog-of-War aware sampler.
    /// Supports both 2D colony exploration bitmask on the surface and 3D subterranean cavern sonar underground.
    /// Allocates 0 bytes on the managed heap.
    /// </summary>
    public static void SampleMultiBiomeFogOfWarBuffer(
        GeologicalStratigraphyGenerator stratigraphy,
        DfCavernStratigraphyGenerator? cavernGen,
        SubterraneanFogOfWarEngine? fogOfWar,
        ColonyExplorationBitmask? colonyExploration,
        int centerWorldX,
        int centerWorldY,
        int centerWorldZ,
        int radiusMeters,
        int resolution,
        bool enforceFogOfWar,
        Span<byte> destinationRgba,
        out bool isSubterraneanMode,
        out float exploredPercentage)
    {
        if (stratigraphy == null) throw new ArgumentNullException(nameof(stratigraphy));
        int requiredBytes = resolution * resolution * 4;
        if (destinationRgba.Length < requiredBytes)
        {
            throw new ArgumentException($"Destination span too small. Required: {requiredBytes}, Actual: {destinationRgba.Length}");
        }

        int centerSurfY = stratigraphy.GetSurfaceElevation(centerWorldX, centerWorldZ);
        isSubterraneanMode = cavernGen != null && centerWorldY < (centerSurfY - 4);
        int cavernSampleY = Math.Clamp(centerWorldY + CavernRegionCarver.DefaultCavernDepthOffset, 1, 140);

        float halfRes = resolution * 0.5f;
        float radiusSquared = halfRes * halfRes;
        float metersPerPixel = (radiusMeters * 2.0f) / resolution;

        int totalValidPixels = 0;
        int exploredPixels = 0;
        int byteIndex = 0;

        for (int py = 0; py < resolution; py++)
        {
            float dy = py - halfRes;
            float dySq = dy * dy;

            for (int px = 0; px < resolution; px++)
            {
                float dx = px - halfRes;
                float distSq = dx * dx + dySq;

                // Circular mask clipping
                if (distSq > radiusSquared)
                {
                    destinationRgba[byteIndex++] = 0;
                    destinationRgba[byteIndex++] = 0;
                    destinationRgba[byteIndex++] = 0;
                    destinationRgba[byteIndex++] = 0;
                    continue;
                }

                totalValidPixels++;
                int wx = centerWorldX + (int)(dx * metersPerPixel);
                int wz = centerWorldZ + (int)(dy * metersPerPixel);
                int surfaceY = stratigraphy.GetSurfaceElevation(wx, wz);

                // Check Fog-of-War or Colony Exploration discovery state if enabled
                bool isDiscovered = true;
                bool isActiveLos = true;

                if (enforceFogOfWar)
                {
                    if (colonyExploration != null && !isSubterraneanMode)
                    {
                        var colState = colonyExploration.GetState(wx, wz);
                        isDiscovered = colState != ColumnDiscoveryState.Undiscovered;
                        isActiveLos = colState == ColumnDiscoveryState.ActiveLineOfSight;
                    }
                    else if (fogOfWar != null)
                    {
                        int checkWorldY = isSubterraneanMode ? centerWorldY : surfaceY;
                        ChunkCoord cCoord = VoxelWorld.WorldToChunk(wx, checkWorldY, wz, out _, out _, out _);
                        // Also check adjacent vertical chunk for surface transition tolerance
                        isDiscovered = fogOfWar.ShouldMeshChunk(cCoord) ||
                                       (!isSubterraneanMode && fogOfWar.ShouldMeshChunk(new ChunkCoord(cCoord.X, cCoord.Y - 1, cCoord.Z)));

                        if (isDiscovered)
                        {
                            var dState = fogOfWar.GetDiscoveryState(wx, checkWorldY, wz);
                            isActiveLos = dState == DiscoveryState.ActiveLineOfSight;
                        }
                    }
                }

                (byte R, byte G, byte B, byte A) color;
                if (!isDiscovered)
                {
                    bool isChunkGridLine = ((wx & 15) == 0) || ((wz & 15) == 0);
                    color = isChunkGridLine ? ColorUnexploredGrid : ColorUnexploredShroud;
                }
                else
                {
                    exploredPixels++;
                    if (isSubterraneanMode && cavernGen != null)
                    {
                        var sample = cavernGen.SampleVoxel(wx, cavernSampleY, wz);
                        color = EvaluateSubterraneanSonarColor(in sample);
                    }
                    else
                    {
                        color = EvaluateElevationColor(surfaceY);
                    }

                    // Dim explored fog-of-war slightly outside active line-of-sight radius
                    if (enforceFogOfWar && !isActiveLos)
                    {
                        float distFromCenterMetersSq = (wx - centerWorldX) * (wx - centerWorldX) + (wz - centerWorldZ) * (wz - centerWorldZ);
                        if (distFromCenterMetersSq > 256.0f || colonyExploration != null)
                        {
                            color = (
                                (byte)(color.R * 0.72f),
                                (byte)(color.G * 0.72f),
                                (byte)(color.B * 0.76f),
                                color.A
                            );
                        }
                    }
                }

                // Subtle radial edge vignette / antialiasing
                byte alpha = color.A;
                float edgeDist = MathF.Sqrt(distSq) / halfRes;
                if (edgeDist > 0.90f)
                {
                    float fade = 1.0f - ((edgeDist - 0.90f) / 0.10f);
                    alpha = (byte)(alpha * Math.Clamp(fade, 0.0f, 1.0f));
                }

                destinationRgba[byteIndex++] = color.R;
                destinationRgba[byteIndex++] = color.G;
                destinationRgba[byteIndex++] = color.B;
                destinationRgba[byteIndex++] = alpha;
            }
        }

        exploredPercentage = totalValidPixels > 0
            ? (exploredPixels * 100.0f) / totalValidPixels
            : 100.0f;
    }

    /// <summary>
    /// Pure color classifier mapping surface elevation into biome colors.
    /// </summary>
    public static (byte R, byte G, byte B, byte A) EvaluateElevationColor(int elevation)
    {
        if (elevation < WaterSeaLevelY - 4) return ColorDeepWater;
        if (elevation < WaterSeaLevelY) return ColorShallowWater;
        if (elevation <= WaterSeaLevelY + 2) return ColorShoreSand;
        if (elevation < 85) return ColorLowlandGrass;
        if (elevation < 110) return ColorHighlandForest;
        if (elevation < 140) return ColorSubalpineStone;
        return ColorAlpineSnow;
    }

    /// <summary>
    /// Pure color classifier mapping Dwarf Fortress subterranean cavern samples into sonar radar colors.
    /// </summary>
    public static (byte R, byte G, byte B, byte A) EvaluateSubterraneanSonarColor(in DfStratumSample sample)
    {
        if (sample.IsAdamantineSpire) return ColorAdamantineSpire;
        if (sample.IsMagma) return ColorCavernMagma;
        if (sample.IsWater) return ColorCavernWater;
        if (sample.IsCavernVoid)
        {
            return sample.Layer switch
            {
                DfStratumLayerType.Cavern1 => ColorCavernSporeForest,
                DfStratumLayerType.Cavern2 => ColorCavernSunkenSeaVoid,
                DfStratumLayerType.Cavern3 => ColorCavernAbyssVoid,
                _ => ColorCavernSunkenSeaVoid
            };
        }
        if (sample.IsVein) return ColorMineralVein;
        return ColorSolidBedrock;
    }
}
