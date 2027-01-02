using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// Deterministic geological stratigraphy and seeded mineral vein generator.
/// Enforces the Dwarf Fortress 4-tier geological hierarchy:
/// Surface Soil (0-5m) -> Sedimentary -> Metamorphic -> Igneous Intrusive / Extrusive -> Plutonic Core.
/// Zero heap allocations during sampling.
/// </summary>
public sealed class GeologicalStratigraphyGenerator
{
    public const int DefaultSeaLevelY = 56;
    public const float PrePlaySchaubergerYears = 2000.0f;
    private const float SoilAngleOfReposeSlope = 0.60f;      // ~31.0 deg dry soil angle of repose
    private const int ColumnCacheSize = 256;
    private readonly ulong _worldSeed;
    private readonly int _seaLevelY;
    private readonly float _thinSoilLineY;  // climate freezing level: thin soil above (SoilClimateSettings)
    private readonly float _bareRockLineY;  // climate frost line: no soil above (SoilClimateSettings)

    private struct ColumnCacheEntry
    {
        public ulong Seed;
        public int WorldX;
        public int WorldZ;
        public int SeaLevelY;
        public float BareRockLineY;
        public float ThinSoilLineY;
        public float ContSurfaceY;
        public float TropicalKarstMask;
        public int SurfaceY;
        public int SoilThickness;
        public byte HasSoil;
        public byte Valid;
    }

    // Lock-free per-thread direct-mapped 16x16 column cache: eliminates ~300x redundant elevation/slope
    // recomputations across vertical chunks (Y = -96..220) with 0 steady-state heap allocations.
    [ThreadStatic]
    private static ColumnCacheEntry[]? t_columnCache;

    public ulong WorldSeed => _worldSeed;
    public int SeaLevelY => _seaLevelY;

    public GeologicalStratigraphyGenerator(ulong worldSeed, int seaLevelY = DefaultSeaLevelY)
        : this(worldSeed, seaLevelY, SoilClimateSettings.Default)
    {
    }

    public GeologicalStratigraphyGenerator(ulong worldSeed, int seaLevelY, in SoilClimateSettings soilClimate)
    {
        _worldSeed = worldSeed;
        _seaLevelY = seaLevelY;
        _thinSoilLineY = soilClimate.ThinSoilLineWorldY(seaLevelY);
        _bareRockLineY = soilClimate.BareRockLineWorldY(seaLevelY);
        // Ensure static BiomeRegistry table is initialized before zero-GC steady-state loops
        _ = BiomeRegistry.Get(BiomeId.Plains);
    }

    /// <summary>World Y of the climate freezing level. Above it, the topsoil is thin.</summary>
    public float ThinSoilLineY => _thinSoilLineY;

    /// <summary>World Y of the climate frost line. Above it, frost strips all topsoil to bare rock.</summary>
    public float BareRockLineY => _bareRockLineY;

    private static ColumnCacheEntry[] GetThreadColumnCache()
    {
        return t_columnCache ??= new ColumnCacheEntry[ColumnCacheSize];
    }

    private ref ColumnCacheEntry GetOrComputeColumn(int worldX, int worldZ, bool needSoilThickness)
    {
        ColumnCacheEntry[] cache = GetThreadColumnCache();
        int slot = (worldX & 15) | ((worldZ & 15) << 4);
        ref ColumnCacheEntry entry = ref cache[slot];

        if (entry.Valid == 0 || entry.Seed != _worldSeed || entry.WorldX != worldX || entry.WorldZ != worldZ || entry.SeaLevelY != _seaLevelY
            || entry.BareRockLineY != _bareRockLineY || entry.ThinSoilLineY != _thinSoilLineY)
        {
            float contY = ComputeContinuousSurfaceElevationInternal(worldX, worldZ, out float tropicalKarstMask);
            entry.Seed = _worldSeed;
            entry.WorldX = worldX;
            entry.WorldZ = worldZ;
            entry.SeaLevelY = _seaLevelY;
            entry.BareRockLineY = _bareRockLineY;
            entry.ThinSoilLineY = _thinSoilLineY;
            entry.ContSurfaceY = contY;
            entry.TropicalKarstMask = tropicalKarstMask;
            entry.SurfaceY = Math.Clamp((int)MathF.Floor(contY), (int)ContinuousBiomeBlender.MinWorldElevationY, (int)ContinuousBiomeBlender.MaxWorldElevationY);
            entry.HasSoil = 0;
            entry.Valid = 1;
        }

        if (needSoilThickness && entry.HasSoil == 0)
        {
            entry.SoilThickness = ComputeSoilThicknessInternal(worldX, worldZ, entry.SurfaceY, entry.ContSurfaceY);
            entry.HasSoil = 1;
        }

        return ref entry;
    }

    /// <summary>
    /// Computes the exact continuous floating-point surface terrain elevation (meters) at (worldX, worldZ),
    /// including ~400% verticality Avatar-style tropical/jungle karst spires, towering cliffs, and stepped terraces.
    /// Used by Dual Contouring to eliminate 1m voxel staircase ripples on sweeping hillsides while preserving peaks.
    /// </summary>
    public float GetContinuousSurfaceElevation(float worldX, float worldZ)
    {
        return ComputeContinuousSurfaceElevationInternal(worldX, worldZ, out _);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }

    private float ComputeContinuousSurfaceElevationInternal(float worldX, float worldZ, out float tropicalKarstMask)
    {
        float baseH = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(_worldSeed, worldX, worldZ);
        float duneOffset = ComputeCoastalDuneOffset(worldX, worldZ, baseH);
        float coastalH = baseH + duneOffset;

        // Low-gradient alluvial floodplain benching along non-incised riverbanks [_seaLevelY .. _seaLevelY + 15.5]
        if (coastalH > _seaLevelY + 0.2f && coastalH < _seaLevelY + 15.5f)
        {
            float riverInland = SmoothStep(_seaLevelY - 4.0f, _seaLevelY + 6.0f, coastalH);
            float rc = ContinuousBiomeBlender.SampleRiverChannelFactor(_worldSeed, worldX, worldZ, riverInland);
            float bankW = SmoothStep(0.22f, 0.28f, rc) * (1.0f - SmoothStep(0.46f, 0.60f, rc));
            if (bankW > 0.001f)
            {
                float elevW = SmoothStep(_seaLevelY + 0.2f, _seaLevelY + 1.5f, coastalH) * (1.0f - SmoothStep(_seaLevelY + 8.5f, _seaLevelY + 15.5f, coastalH));
                float w = bankW * elevW * 0.90f;
                float targetH = _seaLevelY + 2.3f;
                coastalH += MathF.Max(-5.5f, (targetH - coastalH) * w);
            }
        }

        if (coastalH <= _seaLevelY + 0.5f)
        {
            tropicalKarstMask = 0.0f;
            return coastalH;
        }

        BiomeClimateParameters climate = ContinuousBiomeBlender.SampleClimate(_worldSeed, worldX, worldZ);
        float temp01 = Math.Clamp((climate.Temperature + 1.0f) * 0.5f, 0.0f, 1.0f);
        if (temp01 < 0.62f || BiomeRegistry.FindSurfaceBiome(in climate) == BiomeId.GiantRedwoodCanopyGrove)
        {
            tropicalKarstMask = 0.0f;
            return coastalH;
        }

        float tempT = SmoothStep(0.24f, 0.68f, climate.Temperature);
        float moistT = SmoothStep(0.28f, 0.74f, climate.Moisture);
        float landT = SmoothStep(-0.02f, 0.22f, climate.Continentalness);
        float elevT = SmoothStep(_seaLevelY + 0.5f, _seaLevelY + 11.0f, coastalH);
        float pandoraBoost = SmoothStep(0.75f, 0.90f, climate.Weirdness) * tempT * moistT * landT * elevT;

        tropicalKarstMask = Math.Clamp(MathF.Max(tempT * moistT * landT * elevT, pandoraBoost), 0.0f, 1.0f);
        if (tropicalKarstMask <= 0.001f)
        {
            return coastalH;
        }

        // Domain-warped coordinates for organic tropical karst spires, sheer cliff escarpments, and stepped terraces
        float warpX = DeterministicNoise3D.Noise2D(_worldSeed + 7103UL, worldX * 0.0065f, worldZ * 0.0065f) * 22.0f;
        float warpZ = DeterministicNoise3D.Noise2D(_worldSeed + 7109UL, worldX * 0.0065f, worldZ * 0.0065f) * 22.0f;
        float wx = worldX + warpX;
        float wz = worldZ + warpZ;

        // 1. 400% verticality amplification on upland jungle relief above valley floors
        float relAboveFloor = MathF.Max(0.0f, coastalH - (_seaLevelY + 4.0f));
        float h = coastalH + (relAboveFloor * 1.15f * tropicalKarstMask);

        // 2. Towering Avatar-style limestone karst spires & clustered pinnacles (+0..160m)
        float spireNoise1 = DeterministicNoise3D.Noise2D(_worldSeed + 7111UL, wx * 0.0115f, wz * 0.0115f);
        float spireNoise2 = DeterministicNoise3D.Noise2D(_worldSeed + 7129UL, wx * 0.0240f, wz * 0.0240f);
        float ridge1 = 1.0f - MathF.Abs(spireNoise1);
        float ridge2 = 1.0f - MathF.Abs(spireNoise2);
        float pinnacle1 = MathF.Pow(SmoothStep(0.40f, 0.96f, ridge1), 1.85f);
        float pinnacle2 = SmoothStep(0.54f, 0.96f, ridge2);
        h += ((pinnacle1 * 112.0f) + (pinnacle1 * pinnacle2 * 48.0f)) * tropicalKarstMask;

        // 3. Sheer towering cliff escarpments separating misty jungle basins from high karst plateaus (+0..88m)
        float scarpNoise = DeterministicNoise3D.Noise2D(_worldSeed + 7151UL, wx * 0.0052f, wz * 0.0052f);
        float cliffStep = SmoothStep(-0.18f, 0.22f, scarpNoise);
        h += cliffStep * (54.0f + (34.0f * SmoothStep(0.15f, 0.85f, pinnacle1))) * tropicalKarstMask;

        // 4. Stepped travertine & karst plateau terraces (9.5m treads with crisp risers)
        float terraceBand = DeterministicNoise3D.Noise2D(_worldSeed + 7177UL, wx * 0.0095f, wz * 0.0095f);
        float terraceWeight = SmoothStep(0.10f, 0.62f, terraceBand) * tropicalKarstMask;
        if (terraceWeight > 0.001f)
        {
            const float stepHeight = 9.5f;
            float u = h / stepHeight;
            float floorU = MathF.Floor(u);
            float frac = u - floorU;
            float steppedH = (floorU + SmoothStep(0.72f, 0.96f, frac)) * stepHeight;
            h += (steppedH - h) * (0.48f * terraceWeight);
        }

        return Math.Clamp(h, ContinuousBiomeBlender.MinWorldElevationY, ContinuousBiomeBlender.MaxWorldElevationY);
    }

    /// <summary>
    /// Computes the surface terrain elevation in voxel units (meters) at the given (worldX, worldZ) coordinates.
    /// Evaluates continuous multi-octave continentalness, erosion, and biome relief.
    /// </summary>
    public int GetSurfaceElevation(int worldX, int worldZ)
    {
        return GetOrComputeColumn(worldX, worldZ, needSoilThickness: false).SurfaceY;
    }

    /// <summary>
    /// Computes the local terrain slope gradient magnitude (rise / run) at (worldX, worldZ) via 4-tap
    /// central + steep-lip difference so cliffs facing any cardinal direction are detected. Zero heap allocations.
    /// </summary>
    public float GetSurfaceSlope(int worldX, int worldZ)
    {
        float h0 = GetContinuousSurfaceElevation(worldX, worldZ);
        return GetSurfaceSlopeFromKnown(worldX, worldZ, h0);
    }

    private float GetSurfaceSlopeFromKnown(int worldX, int worldZ, float h0)
    {
        float hx = GetContinuousSurfaceElevation(worldX + 2.0f, worldZ);
        float hz = GetContinuousSurfaceElevation(worldX, worldZ + 2.0f);

        float dx = (hx - h0) * 0.5f;
        float dz = (hz - h0) * 0.5f;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }

    /// <summary>
    /// Computes surface soil layer thickness (0 to 5 meters) adhering to DF specification and physical angle of repose.
    /// Steep cliffs, rocky outcrop ridges/bluffs, stony shores, and high alpine peaks strip soil to 0m in Core simulation
    /// so real bedrock (Granite, Limestone, Basalt, Sandstone, Shale) breaks authentically through the surface,
    /// while flat vegetated valleys retain >= 2m soil (eliminating 1m sub-surface contour stepping-stones).
    /// </summary>
    public int GetSoilThickness(int worldX, int worldZ, int surfaceElevation)
    {
        ref ColumnCacheEntry entry = ref GetOrComputeColumn(worldX, worldZ, needSoilThickness: false);
        if (entry.SurfaceY == surfaceElevation)
        {
            if (entry.HasSoil == 0)
            {
                entry.SoilThickness = ComputeSoilThicknessInternal(worldX, worldZ, surfaceElevation, entry.ContSurfaceY);
                entry.HasSoil = 1;
            }
            return entry.SoilThickness;
        }

        return ComputeSoilThicknessInternal(worldX, worldZ, surfaceElevation, entry.ContSurfaceY);
    }

    private int ComputeSoilThicknessInternal(int worldX, int worldZ, int surfaceElevation, float contSurfaceY)
    {
        // Above the climate frost line, frost strips the topsoil of high mountain peaks to bare bedrock
        if (surfaceElevation > _bareRockLineY)
        {
            return 0;
        }

        float rockyOutcrop = ContinuousBiomeBlender.SampleRockyOutcropIntensity(_worldSeed, worldX, worldZ);

        // Prominent elevated rocky outcrop crests & craggy upland massifs break cleanly through soil
        if (rockyOutcrop > 0.74f && surfaceElevation >= _seaLevelY + 6)
        {
            return 0;
        }

        // Stony coastal headlands: high-outcrop shorelines expose real bedrock ledges right down to water
        if (surfaceElevation <= _seaLevelY + 2 && surfaceElevation >= _seaLevelY - 2 && rockyOutcrop > 0.54f)
        {
            return 0;
        }

        float slope = GetSurfaceSlopeFromKnown(worldX, worldZ, contSurfaceY);

        // Sheer vertical cliffs & escarpments (above and below water) exceed soil angle of repose -> bare rock strata
        if (slope > SoilAngleOfReposeSlope)
        {
            return 0;
        }

        // Sample watershed & macro sediment/drainage context for riverbanks, stony beaches & colluvium
        MacroGeomorphologyTileCache.Sample(_worldSeed, worldX, worldZ, out _, out float drainageArea, out float sedimentDepth, out _);
        float riverValley = ContinuousBiomeBlender.SampleWatershedValleyFactor(_worldSeed, worldX, worldZ);
        float riverInland = SmoothStep(_seaLevelY - 4.0f, _seaLevelY + 6.0f, surfaceElevation);
        float riverChannel = ContinuousBiomeBlender.SampleRiverChannelFactor(_worldSeed, worldX, worldZ, riverInland);

        // Reinforce incised river channels & steep cutbanks with consolidated stone/bedrock to prevent river slide-ins
        if (riverChannel > 0.52f || (riverChannel > 0.28f && slope > 0.35f))
        {
            return 0;
        }

        // Carved river gorge walls expose stratified bedrock at steeper cutbanks (~23+ deg)
        if (surfaceElevation >= _seaLevelY + 2 && riverValley > 0.30f && slope > 0.44f)
        {
            return 0;
        }

        // Rocky upland flanks strip topsoil at moderate slopes without stripping flat valley floors or gentle alluvial floodplains
        if (surfaceElevation >= _seaLevelY + 3 && rockyOutcrop > 0.50f && slope > 0.32f
            && !(surfaceElevation <= _seaLevelY + 4 && riverChannel > 0.25f && slope <= 0.35f))
        {
            return 0;
        }

        // Steep crag shoulders expose bare fractured rock spurs where 3D crag fracture juts outward
        if (surfaceElevation >= _seaLevelY + 4 && slope > 0.45f && rockyOutcrop > 0.35f
            && ContinuousBiomeBlender.SampleRockCragFracture3D(_worldSeed, worldX, surfaceElevation, worldZ) > 0.22f)
        {
            return 0;
        }

        // Stony beaches near volcanic areas and high-energy river mouths: expose cobblestone/bedrock shingle bars
        float volcanicActivity = DeterministicNoise3D.Noise2D(_worldSeed + 404UL, worldX * 0.005f, worldZ * 0.005f);
        float shoreNoise = DeterministicNoise3D.Noise2D(_worldSeed + 509UL, worldX * 0.025f, worldZ * 0.025f);
        bool isShoreZone = surfaceElevation >= _seaLevelY - 2 && surfaceElevation <= _seaLevelY + 3;
        if (isShoreZone)
        {
            bool isVolcanicCoast = volcanicActivity > 0.35f;
            if (isVolcanicCoast && (shoreNoise > -0.15f || rockyOutcrop > 0.25f))
            {
                return 0; // Volcanic basalt/andesite/obsidian stony shingle beach
            }

            bool isRiverMouth = riverChannel > 0.28f;
            if (isRiverMouth && slope > 0.35f && (shoreNoise > 0.12f || rockyOutcrop > 0.32f))
            {
                return 0; // River-mouth cobblestone & gravel bar beach
            }
        }

        // Downslope colluvium / talus redistribution: sample 4 cardinal neighbors (5m span) to detect
        // upslope cliff shedding and concave toe-slope deposition so soil settles into smooth gradients.
        const float tapSpan = 5.0f;
        float hPx = GetContinuousSurfaceElevation(worldX + tapSpan, worldZ);
        float hNx = GetContinuousSurfaceElevation(worldX - tapSpan, worldZ);
        float hPz = GetContinuousSurfaceElevation(worldX, worldZ + tapSpan);
        float hNz = GetContinuousSurfaceElevation(worldX, worldZ - tapSpan);

        float avgNeighborY = 0.25f * (hPx + hNx + hPz + hNz);
        float curvature = avgNeighborY - contSurfaceY; // > 0 concave hollow/toe-slope, < 0 convex ridge crest
        float maxUpslopeRise = MathF.Max(
            MathF.Max(hPx - contSurfaceY, hNx - contSurfaceY),
            MathF.Max(hPz - contSurfaceY, hNz - contSurfaceY));
        float upslopeSlope = MathF.Max(0.0f, maxUpslopeRise) / tapSpan;

        // Colluvium/talus accumulates at gentler toes below steeper cliffs/escarpments
        float colluvialSupply = SmoothStep(0.36f, 0.72f, upslopeSlope) * (1.0f - SmoothStep(0.35f, 0.60f, slope));
        float hollowRetention = SmoothStep(0.15f, 1.40f, curvature) * 0.85f;
        float crestExposure = SmoothStep(-0.25f, -1.60f, curvature) * SmoothStep(0.18f, 0.52f, slope);

        float noise = DeterministicNoise3D.Noise2D(_worldSeed + 303UL, worldX * 0.03f, worldZ * 0.03f);
        float baseDepth = surfaceElevation > _thinSoilLineY
            ? 2.0f + ((noise + 1.0f) * 0.5f)  // High mountain shoulders above freezing: 2.0 to 3.0 m
            : 3.1f + ((noise + 1.0f) * 0.95f); // Plains, forests & valleys: 3.1 to 5.0 m

        // Smooth continuous attenuation across slopes and convex ridges instead of hard steps
        float slopeRetention = 1.0f - (0.85f * SmoothStep(0.24f, 0.60f, slope));
        float outcropThin = 1.0f - (0.55f * SmoothStep(0.32f, 0.72f, rockyOutcrop));
        float colluvialDeposit = (colluvialSupply * 1.45f) + hollowRetention + MathF.Min(1.15f, sedimentDepth * 0.38f);

        float continuousDepth = (baseDepth * slopeRetention * outcropThin) + colluvialDeposit - (crestExposure * 1.35f);

        // Gentle non-volcanic, non-stony beaches retain a smooth 1-3m sandy mantle sloping into the sea
        if (isShoreZone && slope <= 0.45f)
        {
            float beachDepth = 2.4f - (1.4f * SmoothStep(0.12f, 0.45f, slope));
            continuousDepth = MathF.Max(continuousDepth, beachDepth);
        }

        int maxCap = surfaceElevation > _thinSoilLineY ? 3 : 5;
        int thickness = Math.Clamp((int)MathF.Round(continuousDepth), 0, maxCap);

        // Low-gradient alluvial riverbanks emit a 1m SoilSilt/SoilSand veneer backed at depth >= 1 by consolidated stone
        if (thickness > 0 && surfaceElevation >= _seaLevelY && surfaceElevation <= _seaLevelY + 4 && riverChannel > 0.25f && slope <= 0.45f)
        {
            return 1;
        }

        return thickness;
    }

    /// <summary>
    /// Precomputed per-(worldX, worldZ) column stratigraphy state so chunk generation hoists all
    /// 2D elevation, biome, soil, and strata-boundary noise lookups out of the 16-layer Y loop (16^3 -> 16^2).
    /// </summary>
    public readonly struct StratigraphyColumnContext
    {
        public readonly int WorldX;
        public readonly int WorldZ;
        public readonly int SurfaceY;
        public readonly int SoilThickness;
        public readonly MaterialId SoilMaterial;
        public readonly bool IsVolcanicRegion;
        public readonly int SedimentaryBottom;
        public readonly int MetamorphicBottom;
        public readonly float DistSqFromPipe;
        public readonly float TropicalKarstMask;
        public readonly float RiverChannelFactor;

        public StratigraphyColumnContext(
            int worldX,
            int worldZ,
            int surfaceY,
            int soilThickness,
            MaterialId soilMaterial,
            bool isVolcanicRegion,
            int sedimentaryBottom,
            int metamorphicBottom,
            float distSqFromPipe)
            : this(worldX, worldZ, surfaceY, soilThickness, soilMaterial, isVolcanicRegion, sedimentaryBottom, metamorphicBottom, distSqFromPipe, 0.0f, 0.0f)
        {
        }

        public StratigraphyColumnContext(
            int worldX,
            int worldZ,
            int surfaceY,
            int soilThickness,
            MaterialId soilMaterial,
            bool isVolcanicRegion,
            int sedimentaryBottom,
            int metamorphicBottom,
            float distSqFromPipe,
            float tropicalKarstMask)
            : this(worldX, worldZ, surfaceY, soilThickness, soilMaterial, isVolcanicRegion, sedimentaryBottom, metamorphicBottom, distSqFromPipe, tropicalKarstMask, 0.0f)
        {
        }

        public StratigraphyColumnContext(
            int worldX,
            int worldZ,
            int surfaceY,
            int soilThickness,
            MaterialId soilMaterial,
            bool isVolcanicRegion,
            int sedimentaryBottom,
            int metamorphicBottom,
            float distSqFromPipe,
            float tropicalKarstMask,
            float riverChannelFactor)
        {
            WorldX = worldX;
            WorldZ = worldZ;
            SurfaceY = surfaceY;
            SoilThickness = soilThickness;
            SoilMaterial = soilMaterial;
            IsVolcanicRegion = isVolcanicRegion;
            SedimentaryBottom = sedimentaryBottom;
            MetamorphicBottom = metamorphicBottom;
            DistSqFromPipe = distSqFromPipe;
            TropicalKarstMask = tropicalKarstMask;
            RiverChannelFactor = riverChannelFactor;
        }
    }

    /// <summary>
    /// Computes the per-(worldX, worldZ) column header once for a 16-voxel vertical column.
    /// Zero heap allocations.
    /// </summary>
    public StratigraphyColumnContext PrepareColumnContext(int worldX, int worldZ, int chunkOriginY, int chunkSizeY)
    {
        ref ColumnCacheEntry col = ref GetOrComputeColumn(worldX, worldZ, needSoilThickness: false);
        int surfaceY = col.SurfaceY;

        // If the entire chunk column is strictly above the terrain surface, only SurfaceY & SeaLevelY matter.
        if (chunkOriginY > surfaceY)
        {
            return new StratigraphyColumnContext(worldX, worldZ, surfaceY, 0, MaterialId.None, false, 0, 0, float.MaxValue);
        }

        if (col.HasSoil == 0)
        {
            col.SoilThickness = ComputeSoilThicknessInternal(worldX, worldZ, surfaceY, col.ContSurfaceY);
            col.HasSoil = 1;
        }
        int soilThickness = col.SoilThickness;

        int maxWorldY = chunkOriginY + chunkSizeY - 1;
        bool mayHitSoil = maxWorldY > surfaceY - soilThickness;
        MaterialId soilMat = mayHitSoil ? PickSoilMaterial(worldX, worldZ, surfaceY) : MaterialId.None;

        bool mayHitRock = chunkOriginY <= surfaceY - soilThickness;
        bool isVolcanicRegion = false;
        int sedimentaryBottom = 0;
        int metamorphicBottom = 0;
        float distSqFromPipe = float.MaxValue;
        float riverChannel = 0.0f;

        if (mayHitRock)
        {
            float kimberliteX = (worldX % 256) - 128;
            float kimberliteZ = (worldZ % 256) - 128;
            distSqFromPipe = (kimberliteX * kimberliteX) + (kimberliteZ * kimberliteZ);

            ComputeStrataBounds(_worldSeed, worldX, worldZ, out isVolcanicRegion, out sedimentaryBottom, out metamorphicBottom);
            riverChannel = SampleColumnRiverChannelFactor(worldX, worldZ, surfaceY);
        }

        return new StratigraphyColumnContext(
            worldX,
            worldZ,
            surfaceY,
            soilThickness,
            soilMat,
            isVolcanicRegion,
            sedimentaryBottom,
            metamorphicBottom,
            distSqFromPipe,
            col.TropicalKarstMask,
            riverChannel);
    }

    /// <summary>
    /// Samples a single voxel at <paramref name="worldY"/> using a precomputed <see cref="StratigraphyColumnContext"/>,
    /// avoiding repeated 2D column/biome/soil lookups across the Y axis. Bit-for-bit identical to <see cref="SampleVoxel"/>.
    /// </summary>
    public StratumSample SampleVoxelInColumn(in StratigraphyColumnContext col, int worldY)
    {
        int worldX = col.WorldX;
        int worldZ = col.WorldZ;
        int surfaceY = col.SurfaceY;

        if (worldY > surfaceY)
        {
            if (worldY <= _seaLevelY)
            {
                var waterProps = MaterialRegistry.GetProperties(MaterialId.LiquidWater);
                return new StratumSample(
                    StratigraphicLayerType.Air,
                    MaterialId.LiquidWater,
                    MaterialId.None,
                    oreGrade: 0.0f,
                    isVein: false,
                    density: waterProps.SolidDensity,
                    compressiveYieldKpa: waterProps.CompressiveYield,
                    tensileYieldKpa: waterProps.TensileYield
                );
            }

            // Seed-driven spillway lake water table from Priority-Flood depression filling (parity with SampleVoxel)
            if (surfaceY >= _seaLevelY + 1)
            {
                MacroGeomorphologyTileCache.Sample(_worldSeed, worldX, worldZ, out _, out _, out _, out float spillwayLakeY);
                if (spillwayLakeY >= _seaLevelY + 3.0f && worldY <= spillwayLakeY && surfaceY < spillwayLakeY)
                {
                    var waterProps = MaterialRegistry.GetProperties(MaterialId.LiquidWater);
                    return new StratumSample(
                        StratigraphicLayerType.Air,
                        MaterialId.LiquidWater,
                        MaterialId.None,
                        oreGrade: 0.0f,
                        isVein: false,
                        density: waterProps.SolidDensity,
                        compressiveYieldKpa: waterProps.CompressiveYield,
                        tensileYieldKpa: waterProps.TensileYield
                    );
                }
            }

            // Seed-driven alpine tarn / mountain lake water (parity with SampleVoxel)
            float tarnBasin = ContinuousBiomeBlender.SampleAlpineTarnBasin(_worldSeed, worldX, worldZ, out int tarnWaterY);
            if (tarnBasin > 0.35f && worldY <= tarnWaterY && surfaceY < tarnWaterY)
            {
                var waterProps = MaterialRegistry.GetProperties(MaterialId.LiquidWater);
                return new StratumSample(
                    StratigraphicLayerType.Air,
                    MaterialId.LiquidWater,
                    MaterialId.None,
                    oreGrade: 0.0f,
                    isVein: false,
                    density: waterProps.SolidDensity,
                    compressiveYieldKpa: waterProps.CompressiveYield,
                    tensileYieldKpa: waterProps.TensileYield
                );
            }

            // Core-solid surface boulders in rocky outcrop zones (parity with SampleVoxel)
            if (worldY <= surfaceY + 2 && surfaceY > _seaLevelY + 1)
            {
                float rockyOutcrop = ContinuousBiomeBlender.SampleRockyOutcropIntensity(_worldSeed, worldX, worldZ);
                if (rockyOutcrop > 0.58f)
                {
                    float boulderNoise = DeterministicNoise3D.Noise3D(_worldSeed + 6601UL, worldX * 0.24f, worldY * 0.24f, worldZ * 0.24f);
                    if (boulderNoise > 0.84f)
                    {
                        MaterialId boulderMat = PickSedimentaryRock(worldX, worldY, worldZ);
                        var boulderProps = MaterialRegistry.GetProperties(boulderMat);
                        return new StratumSample(
                            StratigraphicLayerType.Sedimentary,
                            boulderMat,
                            MaterialId.None,
                            oreGrade: 0.0f,
                            isVein: false,
                            density: boulderProps.SolidDensity,
                            compressiveYieldKpa: boulderProps.CompressiveYield,
                            tensileYieldKpa: boulderProps.TensileYield
                        );
                    }
                }
            }

            return new StratumSample(
                StratigraphicLayerType.Air,
                MaterialId.None,
                MaterialId.None,
                oreGrade: 0.0f,
                isVein: false,
                density: 1.2f,
                compressiveYieldKpa: 0.0f,
                tensileYieldKpa: 0.0f
            );
        }

        int depthBelowSurface = surfaceY - worldY;
        int soilThickness = col.SoilThickness;

        if (depthBelowSurface < soilThickness)
        {
            MaterialId soilMat = col.SoilMaterial;
            var soilProps = MaterialRegistry.GetProperties(soilMat);

            return new StratumSample(
                StratigraphicLayerType.Soil,
                soilMat,
                MaterialId.None,
                oreGrade: 0.0f,
                isVein: false,
                density: soilProps.SolidDensity,
                compressiveYieldKpa: soilProps.CompressiveYield,
                tensileYieldKpa: soilProps.TensileYield
            );
        }

        if (depthBelowSurface >= 8 && worldY > 8 && worldY < _seaLevelY - 4)
        {
            float caveNoise = DeterministicNoise3D.Noise3D(_worldSeed + 888UL, worldX * 0.035f, worldY * 0.045f, worldZ * 0.035f);
            if (caveNoise > 0.42f)
            {
                return new StratumSample(
                    StratigraphicLayerType.Air,
                    MaterialId.None,
                    MaterialId.None,
                    oreGrade: 0.0f,
                    isVein: false,
                    density: 1.2f,
                    compressiveYieldKpa: 0.0f,
                    tensileYieldKpa: 0.0f
                );
            }
        }

        if (IsTropicalKarstArchVoid(_worldSeed, _seaLevelY, worldX, worldY, worldZ, surfaceY, depthBelowSurface, col.TropicalKarstMask))
        {
            return new StratumSample(
                StratigraphicLayerType.Air,
                MaterialId.None,
                MaterialId.None,
                oreGrade: 0.0f,
                isVein: false,
                density: 1.2f,
                compressiveYieldKpa: 0.0f,
                tensileYieldKpa: 0.0f
            );
        }

        if (worldY <= 5)
        {
            float adamantineNoise = DeterministicNoise3D.Noise2D(_worldSeed + 999UL, worldX * 0.05f, worldZ * 0.05f);
            if (adamantineNoise > 0.85f)
            {
                var adamantineProps = MaterialRegistry.GetProperties(MaterialId.MetalAdamantine);
                return new StratumSample(
                    StratigraphicLayerType.PlutonicCore,
                    MaterialId.MetalAdamantine,
                    MaterialId.MetalAdamantine,
                    oreGrade: 1.0f,
                    isVein: true,
                    density: adamantineProps.SolidDensity,
                    compressiveYieldKpa: adamantineProps.CompressiveYield,
                    tensileYieldKpa: adamantineProps.TensileYield
                );
            }

            var plutonicProps = MaterialRegistry.GetProperties(MaterialId.RockGabbro);
            return new StratumSample(
                StratigraphicLayerType.PlutonicCore,
                MaterialId.RockGabbro,
                MaterialId.None,
                oreGrade: 0.0f,
                isVein: false,
                density: plutonicProps.SolidDensity,
                compressiveYieldKpa: plutonicProps.CompressiveYield,
                tensileYieldKpa: plutonicProps.TensileYield
            );
        }

        if (col.DistSqFromPipe < 16.0f)
        {
            float diamondRoll = DeterministicNoise3D.Noise3D(_worldSeed + 777UL, worldX * 0.4f, worldY * 0.4f, worldZ * 0.4f);
            bool isDiamond = diamondRoll > 0.65f;
            MaterialId pipeMat = isDiamond ? MaterialId.GemDiamond : MaterialId.OreKimberlite;
            var props = MaterialRegistry.GetProperties(pipeMat);

            return new StratumSample(
                StratigraphicLayerType.IgneousIntrusive,
                MaterialId.OreKimberlite,
                pipeMat,
                oreGrade: isDiamond ? 0.95f : 0.3f,
                isVein: isDiamond,
                density: props.SolidDensity,
                compressiveYieldKpa: props.CompressiveYield,
                tensileYieldKpa: props.TensileYield
            );
        }

        ResolveHostRockStratum(
            worldX, worldY, worldZ,
            surfaceY,
            depthBelowSurface, soilThickness,
            col.IsVolcanicRegion, col.SedimentaryBottom, col.MetamorphicBottom,
            col.RiverChannelFactor,
            out StratigraphicLayerType currentLayer,
            out MaterialId hostRock);

        MaterialId veinMaterial = MaterialId.None;
        float oreGrade = 0.0f;
        bool hasVein = currentLayer != StratigraphicLayerType.Soil &&
            CheckMineralVein(currentLayer, hostRock, worldX, worldY, worldZ, out veinMaterial, out oreGrade);
        var effectiveProps = hasVein ? MaterialRegistry.GetProperties(veinMaterial) : MaterialRegistry.GetProperties(hostRock);

        return new StratumSample(
            currentLayer,
            hostRock,
            veinMaterial,
            oreGrade,
            hasVein,
            effectiveProps.SolidDensity,
            effectiveProps.CompressiveYield,
            effectiveProps.TensileYield
        );
    }

    /// <summary>
    /// Samples a single voxel at (worldX, worldY, worldZ) with zero heap allocations.
    /// Returns the exact stratum type, primary host rock, mineral vein intrusion (if any), and physical strength.
    /// Supports atmospheric floating islands (Pandora) and subterranean cavern chambers.
    /// </summary>
    public StratumSample SampleVoxel(int worldX, int worldY, int worldZ)
    {
        ref ColumnCacheEntry col = ref GetOrComputeColumn(worldX, worldZ, needSoilThickness: false);
        int surfaceY = col.SurfaceY;

        // Above surface -> Air (ATMOSFAR floating Malachor V islands are generated authoritatively by SkyArchipelagoGenerator)
        if (worldY > surfaceY)
        {
            // Natural surface water basin / ocean filling up to Sea Level (56m)
            if (worldY <= _seaLevelY)
            {
                var waterProps = MaterialRegistry.GetProperties(MaterialId.LiquidWater);
                return new StratumSample(
                    StratigraphicLayerType.Air,
                    MaterialId.LiquidWater,
                    MaterialId.None,
                    oreGrade: 0.0f,
                    isVein: false,
                    density: waterProps.SolidDensity,
                    compressiveYieldKpa: waterProps.CompressiveYield,
                    tensileYieldKpa: waterProps.TensileYield
                );
            }

            // Seed-driven spillway lake water table from Priority-Flood depression filling (MacroGeomorphologyTileCache)
            if (surfaceY >= _seaLevelY + 1)
            {
                MacroGeomorphologyTileCache.Sample(_worldSeed, worldX, worldZ, out _, out _, out _, out float spillwayLakeY);
                if (spillwayLakeY >= _seaLevelY + 3.0f && worldY <= spillwayLakeY && surfaceY < spillwayLakeY)
                {
                    var waterProps = MaterialRegistry.GetProperties(MaterialId.LiquidWater);
                    return new StratumSample(
                        StratigraphicLayerType.Air,
                        MaterialId.LiquidWater,
                        MaterialId.None,
                        oreGrade: 0.0f,
                        isVein: false,
                        density: waterProps.SolidDensity,
                        compressiveYieldKpa: waterProps.CompressiveYield,
                        tensileYieldKpa: waterProps.TensileYield
                    );
                }
            }

            // Seed-driven alpine tarn / mountain lake water (strictly bank-clamped: only where surfaceY < tarnWaterY)
            float tarnBasin = ContinuousBiomeBlender.SampleAlpineTarnBasin(_worldSeed, worldX, worldZ, out int tarnWaterY);
            if (tarnBasin > 0.35f && worldY <= tarnWaterY && surfaceY < tarnWaterY)
            {
                var waterProps = MaterialRegistry.GetProperties(MaterialId.LiquidWater);
                return new StratumSample(
                    StratigraphicLayerType.Air,
                    MaterialId.LiquidWater,
                    MaterialId.None,
                    oreGrade: 0.0f,
                    isVein: false,
                    density: waterProps.SolidDensity,
                    compressiveYieldKpa: waterProps.CompressiveYield,
                    tensileYieldKpa: waterProps.TensileYield
                );
            }

            // Core-solid surface boulders in rocky outcrop zones (Law XIII: Sim-First)
            if (worldY <= surfaceY + 2 && surfaceY > _seaLevelY + 1)
            {
                float rockyOutcrop = ContinuousBiomeBlender.SampleRockyOutcropIntensity(_worldSeed, worldX, worldZ);
                if (rockyOutcrop > 0.58f)
                {
                    float boulderNoise = DeterministicNoise3D.Noise3D(_worldSeed + 6601UL, worldX * 0.24f, worldY * 0.24f, worldZ * 0.24f);
                    if (boulderNoise > 0.84f)
                    {
                        MaterialId boulderMat = PickSedimentaryRock(worldX, worldY, worldZ);
                        var boulderProps = MaterialRegistry.GetProperties(boulderMat);
                        return new StratumSample(
                            StratigraphicLayerType.Sedimentary,
                            boulderMat,
                            MaterialId.None,
                            oreGrade: 0.0f,
                            isVein: false,
                            density: boulderProps.SolidDensity,
                            compressiveYieldKpa: boulderProps.CompressiveYield,
                            tensileYieldKpa: boulderProps.TensileYield
                        );
                    }
                }
            }

            return new StratumSample(
                StratigraphicLayerType.Air,
                MaterialId.None,
                MaterialId.None,
                oreGrade: 0.0f,
                isVein: false,
                density: 1.2f, // Air density
                compressiveYieldKpa: 0.0f,
                tensileYieldKpa: 0.0f
            );
        }

        int depthBelowSurface = surfaceY - worldY;
        int soilThickness = GetOrComputeColumn(worldX, worldZ, needSoilThickness: true).SoilThickness;

        // ----------------------------------------------------
        // TIER 1: SURFACE SOIL / SHORELINE SAND (0 to 5 meters)
        // ----------------------------------------------------
        if (depthBelowSurface < soilThickness)
        {
            MaterialId soilMat = PickSoilMaterial(worldX, worldZ, surfaceY);
            var soilProps = MaterialRegistry.GetProperties(soilMat);

            return new StratumSample(
                StratigraphicLayerType.Soil,
                soilMat,
                MaterialId.None,
                oreGrade: 0.0f,
                isVein: false,
                density: soilProps.SolidDensity,
                compressiveYieldKpa: soilProps.CompressiveYield,
                tensileYieldKpa: soilProps.TensileYield
            );
        }

        // ----------------------------------------------------
        // SUBTERRANEAN 3D CAVERNS (Single-Pass Density Noise)
        // Strict Invariant: Must be >= 8 meters below surface to preserve a solid mountain mantle and roof.
        // The cave band stops 4 m below sea level.
        // ----------------------------------------------------
        if (depthBelowSurface >= 8 && worldY > 8 && worldY < _seaLevelY - 4)
        {
            float caveNoise = DeterministicNoise3D.Noise3D(_worldSeed + 888UL, worldX * 0.035f, worldY * 0.045f, worldZ * 0.035f);
            if (caveNoise > 0.42f)
            {
                return new StratumSample(
                    StratigraphicLayerType.Air,
                    MaterialId.None,
                    MaterialId.None,
                    oreGrade: 0.0f,
                    isVein: false,
                    density: 1.2f,
                    compressiveYieldKpa: 0.0f,
                    tensileYieldKpa: 0.0f
                );
            }
        }

        if (IsTropicalKarstArchVoid(_worldSeed, _seaLevelY, worldX, worldY, worldZ, surfaceY, depthBelowSurface, col.TropicalKarstMask))
        {
            return new StratumSample(
                StratigraphicLayerType.Air,
                MaterialId.None,
                MaterialId.None,
                oreGrade: 0.0f,
                isVein: false,
                density: 1.2f,
                compressiveYieldKpa: 0.0f,
                tensileYieldKpa: 0.0f
            );
        }

        // Deep bedrock / plutonic threshold
        if (worldY <= 5)
        {
            // Check for deep raw adamantine spires
            float adamantineNoise = DeterministicNoise3D.Noise2D(_worldSeed + 999UL, worldX * 0.05f, worldZ * 0.05f);
            if (adamantineNoise > 0.85f)
            {
                var adamantineProps = MaterialRegistry.GetProperties(MaterialId.MetalAdamantine);
                return new StratumSample(
                    StratigraphicLayerType.PlutonicCore,
                    MaterialId.MetalAdamantine,
                    MaterialId.MetalAdamantine,
                    oreGrade: 1.0f,
                    isVein: true,
                    density: adamantineProps.SolidDensity,
                    compressiveYieldKpa: adamantineProps.CompressiveYield,
                    tensileYieldKpa: adamantineProps.TensileYield
                );
            }

            var plutonicProps = MaterialRegistry.GetProperties(MaterialId.RockGabbro);
            return new StratumSample(
                StratigraphicLayerType.PlutonicCore,
                MaterialId.RockGabbro,
                MaterialId.None,
                oreGrade: 0.0f,
                isVein: false,
                density: plutonicProps.SolidDensity,
                compressiveYieldKpa: plutonicProps.CompressiveYield,
                tensileYieldKpa: plutonicProps.TensileYield
            );
        }

        // Kimberlite Pipe check: vertical cylindrical diamond conduits cutting through the crust
        float kimberliteX = (worldX % 256) - 128;
        float kimberliteZ = (worldZ % 256) - 128;
        float distSqFromPipe = (kimberliteX * kimberliteX) + (kimberliteZ * kimberliteZ);
        if (distSqFromPipe < 16.0f) // 4-meter radius pipe
        {
            float diamondRoll = DeterministicNoise3D.Noise3D(_worldSeed + 777UL, worldX * 0.4f, worldY * 0.4f, worldZ * 0.4f);
            bool isDiamond = diamondRoll > 0.65f;
            MaterialId pipeMat = isDiamond ? MaterialId.GemDiamond : MaterialId.OreKimberlite;
            var props = MaterialRegistry.GetProperties(pipeMat);

            return new StratumSample(
                StratigraphicLayerType.IgneousIntrusive,
                MaterialId.OreKimberlite,
                pipeMat,
                oreGrade: isDiamond ? 0.95f : 0.3f,
                isVein: isDiamond,
                density: props.SolidDensity,
                compressiveYieldKpa: props.CompressiveYield,
                tensileYieldKpa: props.TensileYield
            );
        }

        // Determine geological strata thresholds (shared helper keeps SampleVoxel and SampleVoxelInColumn bit-identical)
        ComputeStrataBounds(_worldSeed, worldX, worldZ, out bool isVolcanicRegion, out int sedimentaryBottom, out int metamorphicBottom);
        float riverChannel = SampleColumnRiverChannelFactor(worldX, worldZ, surfaceY);

        ResolveHostRockStratum(
            worldX, worldY, worldZ,
            surfaceY,
            depthBelowSurface, soilThickness,
            isVolcanicRegion, sedimentaryBottom, metamorphicBottom,
            riverChannel,
            out StratigraphicLayerType currentLayer,
            out MaterialId hostRock);

        // ----------------------------------------------------
        // MINERAL VEINS & CLUSTERS (DF Rules)
        // ----------------------------------------------------
        MaterialId veinMaterial = MaterialId.None;
        float oreGrade = 0.0f;
        bool hasVein = currentLayer != StratigraphicLayerType.Soil &&
            CheckMineralVein(currentLayer, hostRock, worldX, worldY, worldZ, out veinMaterial, out oreGrade);

        var effectiveProps = hasVein ? MaterialRegistry.GetProperties(veinMaterial) : MaterialRegistry.GetProperties(hostRock);

        return new StratumSample(
            currentLayer,
            hostRock,
            veinMaterial,
            oreGrade,
            hasVein,
            effectiveProps.SolidDensity,
            effectiveProps.CompressiveYield,
            effectiveProps.TensileYield
        );
    }

    private float SampleColumnRiverChannelFactor(int worldX, int worldZ, int surfaceY)
    {
        if (surfaceY < _seaLevelY - 8)
        {
            return 0.0f;
        }
        float inland = SmoothStep(_seaLevelY - 4.0f, _seaLevelY + 6.0f, surfaceY);
        return ContinuousBiomeBlender.SampleRiverChannelFactor(_worldSeed, worldX, worldZ, inland);
    }

    /// <summary>
    /// Shared deterministic bedrock & river-bank reinforcement / igneous sill / multi-layer stratum resolver.
    /// Guarantees bit-for-bit parity between SampleVoxel and SampleVoxelInColumn. Zero heap allocations.
    /// </summary>
    private void ResolveHostRockStratum(
        int worldX,
        int worldY,
        int worldZ,
        int surfaceY,
        int depthBelowSurface,
        int soilThickness,
        bool isVolcanicRegion,
        int sedimentaryBottom,
        int metamorphicBottom,
        float riverChannel,
        out StratigraphicLayerType currentLayer,
        out MaterialId hostRock)
    {
        // Consolidated stone river-bank reinforcement & Schauberger sealed sub-bed horizon (stops slide-ins & seepage)
        if (riverChannel > 0.22f && depthBelowSurface >= soilThickness && depthBelowSurface <= soilThickness + 3 && worldY >= _seaLevelY - 8)
        {
            if (isVolcanicRegion)
            {
                currentLayer = StratigraphicLayerType.IgneousExtrusive;
                hostRock = MaterialId.RockBasalt;
                return;
            }

            float sealNoise = DeterministicNoise3D.Noise3D(_worldSeed + 691UL, worldX * 0.04f, worldY * 0.12f, worldZ * 0.04f);
            if (worldY <= metamorphicBottom)
            {
                currentLayer = StratigraphicLayerType.IgneousIntrusive;
                hostRock = sealNoise > 0.0f ? MaterialId.RockGranite : MaterialId.RockDiorite;
                return;
            }
            if (worldY <= sedimentaryBottom)
            {
                currentLayer = StratigraphicLayerType.Metamorphic;
                hostRock = sealNoise > 0.1f ? MaterialId.RockSlate : MaterialId.RockQuartzite;
                return;
            }

            currentLayer = StratigraphicLayerType.Sedimentary;
            // Inner sealed riverbed pavement uses dense low-permeability Mudstone/Shale; banks use consolidated Limestone/Sandstone
            hostRock = riverChannel > 0.34f
                ? (sealNoise > 0.0f ? MaterialId.RockMudstone : MaterialId.RockShale)
                : (sealNoise > 0.0f ? MaterialId.RockLimestone : MaterialId.RockSandstone);
            return;
        }

        // Deep folded igneous intrusive sills / laccoliths cutting across deep strata (strictly below 36m & roof)
        if (depthBelowSurface >= 36 && worldY > 8 && worldY < sedimentaryBottom)
        {
            float sillWarp = DeterministicNoise3D.Noise2D(_worldSeed + 853UL, worldX * 0.008f, worldZ * 0.008f) * 10.0f;
            float sillField = DeterministicNoise3D.Noise3D(_worldSeed + 859UL, worldX * 0.016f, (worldY + sillWarp) * 0.085f, worldZ * 0.016f);
            if (sillField > 0.86f)
            {
                currentLayer = isVolcanicRegion ? StratigraphicLayerType.IgneousExtrusive : StratigraphicLayerType.IgneousIntrusive;
                hostRock = isVolcanicRegion ? PickExtrusiveRock(worldX, worldY, worldZ) : PickIntrusiveRock(worldX, worldY, worldZ);
                return;
            }
        }

        if (isVolcanicRegion && depthBelowSurface < (soilThickness + 12))
        {
            currentLayer = StratigraphicLayerType.IgneousExtrusive;
            hostRock = PickExtrusiveRock(worldX, worldY, worldZ);
        }
        else if (worldY > sedimentaryBottom)
        {
            currentLayer = StratigraphicLayerType.Sedimentary;
            hostRock = PickSedimentaryRock(worldX, worldY, worldZ);
        }
        else if (worldY > metamorphicBottom)
        {
            currentLayer = StratigraphicLayerType.Metamorphic;
            hostRock = PickMetamorphicRock(worldX, worldY, worldZ);
        }
        else
        {
            currentLayer = StratigraphicLayerType.IgneousIntrusive;
            hostRock = PickIntrusiveRock(worldX, worldY, worldZ);
        }
    }

    /// <summary>
    /// Carves dramatic 3D tropical karst arches, sky-bridges, and overhanging cliff recesses through
    /// tall spires and escarpments strictly below the >= 8m solid mountain roof invariant. Zero heap allocations.
    /// </summary>
    private static bool IsTropicalKarstArchVoid(
        ulong worldSeed,
        int seaLevelY,
        int worldX,
        int worldY,
        int worldZ,
        int surfaceY,
        int depthBelowSurface,
        float tropicalKarstMask)
    {
        if (depthBelowSurface < 8 || tropicalKarstMask <= 0.18f || surfaceY < seaLevelY + 22 || worldY <= seaLevelY + 3)
        {
            return false;
        }

        float spireSpan = MathF.Max(16.0f, surfaceY - (seaLevelY + 4));
        float heightFrac = (worldY - (seaLevelY + 4)) / spireSpan;
        if (heightFrac < 0.08f || heightFrac > 0.82f)
        {
            return false;
        }

        float archPlane = DeterministicNoise3D.Noise3D(worldSeed + 7207UL, worldX * 0.022f, worldY * 0.017f, worldZ * 0.022f);
        float archTunnel = DeterministicNoise3D.Noise3D(worldSeed + 7219UL, worldX * 0.036f, worldY * 0.028f, worldZ * 0.036f);
        float archScore = (0.34f - MathF.Abs(archPlane)) + (archTunnel * 0.22f) + ((tropicalKarstMask - 0.18f) * 0.14f);
        return archScore > 0.30f;
    }

    /// <summary>
    /// Evaluates world-Y-anchored strata bounds (volcanic flag, sedimentary bottom, metamorphic bottom)
    /// with deterministic tectonic folding and craggy orogenic uplift. Zero heap allocations.
    /// </summary>
    private static void ComputeStrataBounds(
        ulong worldSeed,
        int worldX,
        int worldZ,
        out bool isVolcanicRegion,
        out int sedimentaryBottom,
        out int metamorphicBottom)
    {
        float volcanicActivity = DeterministicNoise3D.Noise2D(worldSeed + 404UL, worldX * 0.005f, worldZ * 0.005f);
        isVolcanicRegion = volcanicActivity > 0.45f;

        int foldOffset = (int)(DeterministicNoise3D.Noise2D(worldSeed + 419UL, worldX * 0.0025f, worldZ * 0.0025f) * 20.0f);
        float rockyOutcrop = ContinuousBiomeBlender.SampleRockyOutcropIntensity(worldSeed, worldX, worldZ);
        int orogenicUplift = 0;
        if (rockyOutcrop > 0.30f)
        {
            float orogenyRidge = 1.0f - MathF.Abs(DeterministicNoise3D.Noise2D(worldSeed + 431UL, worldX * 0.006f, worldZ * 0.006f));
            orogenicUplift = (int)(((rockyOutcrop - 0.30f) / 0.70f) * (24.0f + (orogenyRidge * 32.0f)));
        }

        sedimentaryBottom = (isVolcanicRegion ? 42 : 18) + foldOffset + orogenicUplift;
        metamorphicBottom = sedimentaryBottom - 36;
    }

    /// <summary>
    /// Samples the world-Y-anchored host rock material (strictly independent of surfaceY) for
    /// Stream Power differential erosion and weathering calculations. Zero heap allocations.
    /// Uses the canonical macro lithology distribution so Overworld macro terrain elevation remains seed-invariant.
    /// </summary>
    public static MaterialId SampleWorldAnchoredRockStatic(ulong worldSeed, int worldX, int worldY, int worldZ)
    {
        ComputeStrataBounds(worldSeed, worldX, worldZ, out bool isVolcanicRegion, out int sedBottom, out int metBottom);
        if (isVolcanicRegion)
        {
            return PickExtrusiveRockMacroStatic(worldSeed, worldX, worldY, worldZ);
        }
        if (worldY > sedBottom)
        {
            return PickSedimentaryRockMacroStatic(worldSeed, worldX, worldY, worldZ);
        }
        if (worldY > metBottom)
        {
            return PickMetamorphicRockMacroStatic(worldSeed, worldX, worldY, worldZ);
        }
        return PickIntrusiveRockStatic(worldSeed, worldX, worldY, worldZ);
    }

    private static MaterialId PickSedimentaryRockMacroStatic(ulong worldSeed, int worldX, int worldY, int worldZ)
    {
        float dipWarp = DeterministicNoise3D.Noise2D(worldSeed + 613UL, worldX * 0.009f, worldZ * 0.009f) * 14.0f;
        float strataY = worldY + dipWarp;
        float baseNoise = DeterministicNoise3D.Noise3D(worldSeed + 606UL, worldX * 0.018f, strataY * 0.055f, worldZ * 0.018f);
        float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(worldSeed, worldX, worldY, worldZ);
        float bedPulse = MathF.Sin((strataY * 0.38f) + (baseNoise * 2.2f)) * 0.14f;
        float noise = baseNoise + (crag * 0.22f) + bedPulse;
        if (noise > 0.35f) return MaterialId.RockLimestone;
        if (noise > 0.02f) return MaterialId.RockSandstone;
        if (noise > -0.32f) return MaterialId.RockShale;
        if (noise > -0.68f) return MaterialId.RockDolomite;
        return MaterialId.RockChalk;
    }

    private static MaterialId PickMetamorphicRockMacroStatic(ulong worldSeed, int worldX, int worldY, int worldZ)
    {
        float dipWarp = DeterministicNoise3D.Noise2D(worldSeed + 719UL, worldX * 0.011f, worldZ * 0.011f) * 16.0f;
        float strataY = worldY + dipWarp;
        float baseNoise = DeterministicNoise3D.Noise3D(worldSeed + 707UL, worldX * 0.02f, strataY * 0.05f, worldZ * 0.02f);
        float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(worldSeed, worldX, worldY, worldZ);
        float foliation = MathF.Sin((strataY * 0.44f) + (baseNoise * 2.4f)) * 0.12f;
        float noise = baseNoise + (crag * 0.18f) + foliation;
        if (noise > 0.35f) return MaterialId.RockMarble;
        if (noise > 0.1f) return MaterialId.RockQuartzite;
        if (noise > -0.2f) return MaterialId.RockSlate;
        if (noise > -0.5f) return MaterialId.RockGneiss;
        return MaterialId.RockSchist;
    }

    private static MaterialId PickExtrusiveRockMacroStatic(ulong worldSeed, int worldX, int worldY, int worldZ)
    {
        float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(worldSeed, worldX, worldY, worldZ);
        float noise = DeterministicNoise3D.Noise3D(worldSeed + 808UL, worldX * 0.03f, worldY * 0.05f, worldZ * 0.03f) + (crag * 0.16f);
        if (noise > 0.3f) return MaterialId.RockObsidian;
        if (noise > 0.0f) return MaterialId.RockBasalt;
        if (noise > -0.3f) return MaterialId.RockAndesite;
        return MaterialId.RockDacite;
    }

    /// <summary>
    /// Returns fluvial erodibility K(M) inversely proportional to MaterialRegistry.ShearFracture
    /// of the world-Y-anchored rock at (worldX, worldY, worldZ). Zero heap allocations.
    /// </summary>
    public float SampleBedrockErodibility(int worldX, int worldY, int worldZ)
    {
        MaterialId rock = SampleWorldAnchoredRockStatic(_worldSeed, worldX, worldY, worldZ);
        return MacroGeomorphologyTileCache.ComputeErodibilityFromMaterial(rock);
    }

    private float ComputeCoastalDuneOffset(float worldX, float worldZ, float baseH)
    {
        if (baseH < _seaLevelY - 0.25f || baseH > _seaLevelY + 4.5f)
        {
            return 0.0f;
        }

        float rockMask = ContinuousBiomeBlender.SampleRockyOutcropIntensity(_worldSeed, worldX, worldZ);
        float notRocky = 1.0f - SmoothStep(0.30f, 0.60f, rockMask);
        if (notRocky <= 0.001f)
        {
            return 0.0f;
        }

        float riverChannel = ContinuousBiomeBlender.SampleRiverChannelFactor(_worldSeed, worldX, worldZ, inland: 0.25f);
        float notRiver = 1.0f - SmoothStep(0.18f, 0.42f, riverChannel);
        if (notRiver <= 0.001f)
        {
            return 0.0f;
        }

        float beachBand = SmoothStep(_seaLevelY - 0.25f, _seaLevelY + 0.85f, baseH)
                        * (1.0f - SmoothStep(_seaLevelY + 2.6f, _seaLevelY + 4.5f, baseH));
        if (beachBand <= 0.001f)
        {
            return 0.0f;
        }

        // Wind-swept aeolian coastal dune crests + fine ripple ridges aligned with prevailing onshore breeze
        float warp = DeterministicNoise3D.Noise2D(_worldSeed + 521UL, worldX * 0.018f, worldZ * 0.018f) * 3.2f;
        float windAxis = (worldX * 0.78f) + (worldZ * 0.62f) + warp;
        float crossAxis = (worldZ * 0.78f) - (worldX * 0.62f);
        float duneWave = 0.5f + (0.5f * MathF.Sin((windAxis * 0.145f) + (0.35f * MathF.Sin(crossAxis * 0.06f))));
        float duneMound = 0.5f + (0.5f * DeterministicNoise3D.Noise2D(_worldSeed + 523UL, worldX * 0.032f, worldZ * 0.032f));
        float ripple = 0.5f + (0.5f * MathF.Sin(windAxis * 0.52f));

        float duneHeightMeters = (duneMound * 0.75f) + (duneWave * 0.48f) + (ripple * 0.12f);
        return duneHeightMeters * beachBand * notRocky * notRiver;
    }

    private MaterialId PickSoilMaterial(int worldX, int worldZ, int surfaceY)
    {
        BiomeId biome = ContinuousBiomeBlender.GetBiomeAt(_worldSeed, worldX, worldZ);
        float shoreNoise = DeterministicNoise3D.Noise2D(_worldSeed + 509UL, worldX * 0.025f, worldZ * 0.025f);
        float riverChannel = ContinuousBiomeBlender.SampleRiverChannelFactor(_worldSeed, worldX, worldZ, inland: 0.5f);
        float volcanicActivity = DeterministicNoise3D.Noise2D(_worldSeed + 404UL, worldX * 0.005f, worldZ * 0.005f);
        MacroGeomorphologyTileCache.Sample(_worldSeed, worldX, worldZ, out _, out float drainageArea, out float sedimentDepth, out _);

        // Low-gradient alluvial riverbanks emit SoilSilt or SoilSand veneer (checked before Beach white sand / deep-channel SoilClay)
        if (surfaceY >= _seaLevelY && surfaceY <= _seaLevelY + 4 && riverChannel > 0.25f)
        {
            return shoreNoise > 0.05f ? MaterialId.SoilSand : MaterialId.SoilSilt;
        }

        // Volcanic beaches & river-mouth pockets emit coarse dark/tan SoilSand or SoilSilt alongside exposed stone bars
        if (surfaceY <= _seaLevelY + 3 && surfaceY >= _seaLevelY - 2)
        {
            if (volcanicActivity > 0.35f)
            {
                return MaterialId.SoilSand;
            }
            if (riverChannel > 0.25f || drainageArea > 12.0f)
            {
                return shoreNoise > 0.05f ? MaterialId.SoilSand : MaterialId.SoilSilt;
            }
            return MaterialId.SoilWhiteSand;
        }

        // Authentic white-sand coastal dunes & beaches (BiomeId.Beach up to _seaLevelY + 6)
        if (biome == BiomeId.Beach && surfaceY >= _seaLevelY - 3 && surfaceY <= _seaLevelY + 6)
        {
            return volcanicActivity > 0.35f ? MaterialId.SoilSand : MaterialId.SoilWhiteSand;
        }

        if (sedimentDepth > 0.35f)
        {
            return shoreNoise > 0.38f ? MaterialId.SoilSand : MaterialId.SoilSilt;
        }

        // Authentic fluvial riverbeds & fertile alluvial silt floodplains along watershed-routed river corridors
        if (riverChannel > 0.22f)
        {
            if (surfaceY <= _seaLevelY + 1 && riverChannel > 0.30f)
            {
                // Schauberger colloidal clay bed sealing & sorted point-bar gravel/sand
                if (shoreNoise > 0.45f) return MaterialId.SoilSand;
                if (shoreNoise < 0.05f) return MaterialId.SoilClay;
                return MaterialId.SoilSilt;
            }

            // Alluvial riverbanks & floodplains: rich SoilSilt with sandy inner-bend point bars
            return shoreNoise > 0.42f ? MaterialId.SoilSand : MaterialId.SoilSilt;
        }

        // Submerged coastal seabed below foreshore
        if (surfaceY <= _seaLevelY + 3)
        {
            if (surfaceY <= _seaLevelY - 3)
            {
                return shoreNoise > 0.1f ? MaterialId.SoilWhiteSand : MaterialId.SoilSilt;
            }
            return shoreNoise > -0.35f ? MaterialId.SoilWhiteSand : MaterialId.SoilSilt;
        }

        ref readonly var def = ref BiomeRegistry.Get(biome);
        if (def.SurfaceSoilMaterial != MaterialId.None)
        {
            return def.SurfaceSoilMaterial;
        }

        float moisture = DeterministicNoise3D.Noise2D(_worldSeed + 505UL, worldX * 0.015f, worldZ * 0.015f);
        if (moisture > 0.4f) return MaterialId.SoilPeat;
        if (moisture > 0.1f) return MaterialId.SoilClay;
        if (moisture > -0.2f) return MaterialId.SoilLoam;
        if (moisture > -0.5f) return MaterialId.SoilSilt;
        return MaterialId.SoilSand;
    }

    private MaterialId PickSedimentaryRock(int worldX, int worldY, int worldZ) =>
        PickSedimentaryRockStatic(_worldSeed, worldX, worldY, worldZ);

    private MaterialId PickMetamorphicRock(int worldX, int worldY, int worldZ) =>
        PickMetamorphicRockStatic(_worldSeed, worldX, worldY, worldZ);

    private MaterialId PickExtrusiveRock(int worldX, int worldY, int worldZ) =>
        PickExtrusiveRockStatic(_worldSeed, worldX, worldY, worldZ);

    private MaterialId PickIntrusiveRock(int worldX, int worldY, int worldZ) =>
        PickIntrusiveRockStatic(_worldSeed, worldX, worldY, worldZ);

    private static MaterialId PickSedimentaryRockStatic(ulong worldSeed, int worldX, int worldY, int worldZ)
    {
        float dipWarp = DeterministicNoise3D.Noise2D(worldSeed + 613UL, worldX * 0.008f, worldZ * 0.008f) * 16.0f;
        float foldHarmonic = DeterministicNoise3D.Noise2D(worldSeed + 617UL, worldX * 0.0028f, worldZ * 0.0028f) * 10.0f;
        float strataY = worldY + dipWarp + foldHarmonic;

        float regionalFacies = DeterministicNoise3D.Noise3D(worldSeed + 606UL, worldX * 0.012f, strataY * 0.028f, worldZ * 0.012f);
        float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(worldSeed, worldX, worldY, worldZ);
        // Distinct 4-8m geological beds + fine 2-3m interbeds visible along cliffs & deep shafts
        float majorBed = MathF.Sin((strataY * 0.42f) + (regionalFacies * 1.85f)) * 0.42f;
        float fineBed = MathF.Sin((strataY * 1.05f) + (crag * 1.4f)) * 0.16f;
        float noise = (regionalFacies * 0.55f) + majorBed + fineBed + (crag * 0.18f);

        if (noise > 0.58f) return MaterialId.RockLimestone;
        if (noise > 0.30f) return MaterialId.RockSandstone;
        if (noise > 0.04f) return MaterialId.RockDolomite;
        if (noise > -0.22f) return MaterialId.RockShale;
        if (noise > -0.48f) return MaterialId.RockMudstone;
        if (noise > -0.72f) return MaterialId.RockChert;
        if (noise > -0.92f) return MaterialId.RockChalk;
        return MaterialId.RockLignite;
    }

    private static MaterialId PickMetamorphicRockStatic(ulong worldSeed, int worldX, int worldY, int worldZ)
    {
        float dipWarp = DeterministicNoise3D.Noise2D(worldSeed + 719UL, worldX * 0.010f, worldZ * 0.010f) * 18.0f;
        float strataY = worldY + dipWarp;
        float baseNoise = DeterministicNoise3D.Noise3D(worldSeed + 707UL, worldX * 0.016f, strataY * 0.042f, worldZ * 0.016f);
        float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(worldSeed, worldX, worldY, worldZ);
        float foliation = MathF.Sin((strataY * 0.52f) + (baseNoise * 2.2f)) * 0.36f;
        float noise = (baseNoise * 0.58f) + foliation + (crag * 0.16f);

        if (noise > 0.48f) return MaterialId.RockMarble;
        if (noise > 0.22f) return MaterialId.RockQuartzite;
        if (noise > -0.05f) return MaterialId.RockSlate;
        if (noise > -0.32f) return MaterialId.RockPhyllite;
        if (noise > -0.58f) return MaterialId.RockGneiss;
        return MaterialId.RockSchist;
    }

    private static MaterialId PickExtrusiveRockStatic(ulong worldSeed, int worldX, int worldY, int worldZ)
    {
        float flowWarp = DeterministicNoise3D.Noise2D(worldSeed + 811UL, worldX * 0.012f, worldZ * 0.012f) * 9.0f;
        float strataY = worldY + flowWarp;
        float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(worldSeed, worldX, worldY, worldZ);
        float baseNoise = DeterministicNoise3D.Noise3D(worldSeed + 808UL, worldX * 0.024f, strataY * 0.048f, worldZ * 0.024f);
        float flowBand = MathF.Sin((strataY * 0.46f) + (baseNoise * 1.9f)) * 0.30f;
        float noise = (baseNoise * 0.65f) + flowBand + (crag * 0.16f);

        if (noise > 0.52f) return MaterialId.RockObsidian;
        if (noise > 0.15f) return MaterialId.RockBasalt;
        if (noise > -0.22f) return MaterialId.RockAndesite;
        if (noise > -0.55f) return MaterialId.RockDacite;
        return MaterialId.RockRhyolite;
    }

    private static MaterialId PickIntrusiveRockStatic(ulong worldSeed, int worldX, int worldY, int worldZ)
    {
        float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(worldSeed, worldX, worldY, worldZ);
        float noise = DeterministicNoise3D.Noise3D(worldSeed + 909UL, worldX * 0.02f, worldY * 0.05f, worldZ * 0.02f) + (crag * 0.18f);

        if (noise > 0.2f) return MaterialId.RockGranite;
        if (noise > -0.2f) return MaterialId.RockDiorite;
        return MaterialId.RockGabbro;
    }

    private bool CheckMineralVein(
        StratigraphicLayerType layer,
        MaterialId hostRock,
        int x, int y, int z,
        out MaterialId veinMaterial,
        out float oreGrade)
    {
        veinMaterial = MaterialId.None;
        oreGrade = 0.0f;

        // 3D tubular/ridge noise for veins
        float veinNoise = MathF.Abs(DeterministicNoise3D.Noise3D(_worldSeed + 1212UL, x * 0.06f, y * 0.06f, z * 0.06f));

        // Dwarf Fortress rule: Coal and Sedimentary Iron (Hematite/Limonite) ONLY occur in Sedimentary rock
        if (layer == StratigraphicLayerType.Sedimentary)
        {
            if (veinNoise < 0.045f) // Thin planar/tubular vein cut
            {
                float typeRoll = DeterministicNoise3D.Noise3D(_worldSeed + 1313UL, x * 0.02f, y * 0.02f, z * 0.02f);
                if (typeRoll > 0.2f)
                {
                    veinMaterial = MaterialId.RockBituminousCoal;
                    oreGrade = 0.85f;
                    return true;
                }
                if (typeRoll > -0.2f)
                {
                    veinMaterial = MaterialId.OreHematite;
                    oreGrade = 0.75f;
                    return true;
                }
                veinMaterial = MaterialId.OreLimonite;
                oreGrade = 0.60f;
                return true;
            }
        }
        else if (layer == StratigraphicLayerType.Metamorphic)
        {
            // Metamorphic hosts Quartzite veins, Native Gold, Native Silver, and Gems
            if (veinNoise < 0.035f)
            {
                float typeRoll = DeterministicNoise3D.Noise3D(_worldSeed + 1414UL, x * 0.03f, y * 0.03f, z * 0.03f);
                if (typeRoll > 0.4f)
                {
                    veinMaterial = MaterialId.MetalGold;
                    oreGrade = 0.90f;
                    return true;
                }
                if (typeRoll > 0.1f)
                {
                    veinMaterial = MaterialId.MetalSilver;
                    oreGrade = 0.80f;
                    return true;
                }
                if (typeRoll < -0.3f)
                {
                    veinMaterial = MaterialId.GemRuby;
                    oreGrade = 0.95f;
                    return true;
                }
            }
        }
        else if (layer == StratigraphicLayerType.IgneousIntrusive)
        {
            // Gabbro specifically hosts Magnetite and Native Platinum in DF
            if (hostRock == MaterialId.RockGabbro && veinNoise < 0.040f)
            {
                float typeRoll = DeterministicNoise3D.Noise3D(_worldSeed + 1515UL, x * 0.03f, y * 0.03f, z * 0.03f);
                if (typeRoll > 0.3f)
                {
                    veinMaterial = MaterialId.OreMagnetite;
                    oreGrade = 0.80f;
                    return true;
                }
                if (typeRoll > 0.0f)
                {
                    veinMaterial = MaterialId.MetalPlatinum;
                    oreGrade = 0.70f;
                    return true;
                }
            }
            else if (hostRock == MaterialId.RockGranite && veinNoise < 0.035f)
            {
                veinMaterial = MaterialId.OreMalachite;
                oreGrade = 0.65f;
                return true;
            }
        }

        return false;
    }
}
