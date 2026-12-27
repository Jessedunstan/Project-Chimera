using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Flora;

/// <summary>
/// Deterministic natural tree placement candidate synthesized from macro forest stand suitability,
/// stratified 4m x 4m jittered botanical cells, riparian boosts, and local <see cref="SoilFertilitySample"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct NaturalTreePlacement : IEquatable<NaturalTreePlacement>
{
    public float WorldX { get; }
    public float WorldZ { get; }
    public float ContinuousSurfaceY { get; }
    public float RootSeatY { get; }
    public float SlopeDeg { get; }
    public float StandSuitability01 { get; }
    public bool IsRiparianBoosted { get; }
    public SoilFertilitySample Soil { get; }
    public TreeGenomeParams Genome { get; }

    public NaturalTreePlacement(
        float worldX,
        float worldZ,
        float continuousSurfaceY,
        float rootSeatY,
        float slopeDeg,
        float standSuitability01,
        bool isRiparianBoosted,
        in SoilFertilitySample soil,
        in TreeGenomeParams genome)
    {
        WorldX = worldX;
        WorldZ = worldZ;
        ContinuousSurfaceY = continuousSurfaceY;
        RootSeatY = rootSeatY;
        SlopeDeg = slopeDeg;
        StandSuitability01 = standSuitability01;
        IsRiparianBoosted = isRiparianBoosted;
        Soil = soil;
        Genome = genome;
    }

    public bool Equals(NaturalTreePlacement other) =>
        WorldX == other.WorldX &&
        WorldZ == other.WorldZ &&
        ContinuousSurfaceY == other.ContinuousSurfaceY &&
        RootSeatY == other.RootSeatY &&
        Genome.Equals(other.Genome);

    public override bool Equals(object? obj) => obj is NaturalTreePlacement other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(WorldX, WorldZ, RootSeatY, Genome);
}

/// <summary>
/// Pure C# Natural Biome &amp; Soil-Fertility Forest Placement Engine.
/// Replaces uniform random scatter with:
/// 1) Macro Forest Stand Mask from <see cref="GeologicalStratigraphyGenerator"/> + canopy moisture/nitrogen noise + slope rejection;
/// 2) 4m x 4m stratified jittered botanical cells per 16x16 chunk (100% deterministic, zero cross-chunk mutation races);
/// 3) Riparian edge boosts (1..4m above water level) and minimum crown-radius spacing;
/// 4) Species &amp; form emergent from local <see cref="SoilFertilitySample"/> with roots seated firmly into sloped ground.
/// Strictly 0-byte steady-state GC allocation.
/// </summary>
public static class NaturalForestPlacementEngine
{
    public const int CellSizeMeters = 4;
    public const int CellsPerChunkAxis = VoxelChunk.SizeX / CellSizeMeters; // 4
    public const int MaxTreesPerChunk = CellsPerChunkAxis * CellsPerChunkAxis; // 16
    public const float MaxSlopeDegrees = 36.0f;
    public const float MinStandSuitability = 0.25f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Mix64(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Hash01(ulong state)
    {
        return (Mix64(state) >> 40) * (1.0f / 16777216.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong CellHash(ulong worldSeed, int cellX, int cellZ)
    {
        return Mix64(worldSeed ^ ((ulong)(uint)cellX * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)cellZ * 0xD1B54A32D192ED03UL));
    }

    /// <summary>
    /// Samples deterministic multi-octave canopy moisture, organic nitrogen, wind exposure, slope, and stand suitability
    /// at any world coordinate without heap allocation.
    /// </summary>
    public static SoilFertilitySample SampleStandConditions(
        GeologicalStratigraphyGenerator stratigraphy,
        float worldX,
        float worldZ,
        out float elev,
        out float slopeDeg,
        out float standSuitability,
        out bool isRiparian)
    {
        return SampleStandConditionsInternal(
            stratigraphy,
            worldX,
            worldZ,
            out elev,
            out slopeDeg,
            out standSuitability,
            out isRiparian,
            out _,
            out _);
    }

    private static SoilFertilitySample SampleStandConditionsInternal(
        GeologicalStratigraphyGenerator stratigraphy,
        float worldX,
        float worldZ,
        out float elev,
        out float slopeDeg,
        out float standSuitability,
        out bool isRiparian,
        out BiomeId biome,
        out float weirdness)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);

        ulong seed = stratigraphy.WorldSeed;
        int intX = (int)MathF.Floor(worldX);
        int intZ = (int)MathF.Floor(worldZ);

        elev = stratigraphy.GetContinuousSurfaceElevation(worldX, worldZ);
        int surfY = stratigraphy.GetSurfaceElevation(intX, intZ);
        float slopeGrad = stratigraphy.GetSurfaceSlope(intX, intZ);
        slopeDeg = MathF.Atan(slopeGrad) * (180.0f / MathF.PI);

        int soilThicknessM = stratigraphy.GetSoilThickness(intX, intZ, surfY);
        float soilDepth01 = Math.Clamp(soilThicknessM / 5.0f, 0.0f, 1.0f);

        var climate = ContinuousBiomeBlender.SampleClimate(seed, worldX, worldZ);
        biome = BiomeRegistry.FindSurfaceBiome(in climate);
        weirdness = climate.Weirdness;
        float climateMoist01 = Math.Clamp((climate.Moisture + 1.0f) * 0.5f, 0.0f, 1.0f);
        float climateTemp01 = Math.Clamp((climate.Temperature + 1.0f) * 0.5f, 0.0f, 1.0f);

        // Multi-octave local stand moisture & organic nitrogen variation (forest groves vs clearings)
        float standMoistNoise = (DeterministicNoise3D.OctaveNoise2D(seed + 4101UL, worldX * 0.0085f, worldZ * 0.0085f, 3, 0.5f) + 1.0f) * 0.5f;
        float nitrogenNoise = (DeterministicNoise3D.OctaveNoise2D(seed + 4201UL, worldX * 0.0110f, worldZ * 0.0110f, 3, 0.5f) + 1.0f) * 0.5f;

        float watershed = ContinuousBiomeBlender.SampleWatershedValleyFactor(seed, worldX, worldZ);
        float seaLevel = stratigraphy.SeaLevelY;
        isRiparian = (elev >= seaLevel + 1.0f && elev <= seaLevel + 4.0f)
                  || (watershed > 0.35f && elev > seaLevel && elev <= seaLevel + 6.5f);

        // Temperate warmth peaks organic nitrogen mineralization; freezing alpine or scorching desert suppresses it
        float tempNitrogenFactor = 1.0f - MathF.Abs((climateTemp01 - 0.52f) * 1.15f);
        tempNitrogenFactor = Math.Clamp(tempNitrogenFactor, 0.20f, 1.0f);

        float moisture01 = Math.Clamp((0.55f * climateMoist01) + (0.45f * standMoistNoise) + (isRiparian ? 0.22f : 0.0f), 0.0f, 1.0f);
        float organicNitrogen01 = Math.Clamp(((0.45f * nitrogenNoise) + (0.35f * soilDepth01) + (0.20f * climateMoist01)) * tempNitrogenFactor + (isRiparian ? 0.12f : 0.0f), 0.0f, 1.0f);

        float rockyOutcrop = ContinuousBiomeBlender.SampleRockyOutcropIntensity(seed, worldX, worldZ);
        float altFactor = Math.Clamp((elev - seaLevel) / 70.0f, 0.0f, 0.72f);
        float windNoise = (DeterministicNoise3D.Noise2D(seed + 4309UL, worldX * 0.014f, worldZ * 0.014f) + 1.0f) * 0.5f;
        float windExposure01 = Math.Clamp((altFactor * 0.65f) + (rockyOutcrop * 0.30f) + (Math.Clamp(slopeDeg / 45.0f, 0.0f, 1.0f) * 0.20f) + (windNoise * 0.15f), 0.0f, 1.0f);

        standSuitability = Math.Clamp(
            (0.45f * moisture01) + (0.45f * organicNitrogen01) + (0.10f * soilDepth01) - (0.35f * (slopeDeg / 45.0f)),
            0.0f,
            1.0f);

        float mineralDepthM = MathF.Max(0.10f, soilThicknessM > 0 ? soilThicknessM : (rockyOutcrop > 0.5f ? 0.25f : 0.45f));
        return new SoilFertilitySample(moisture01, organicNitrogen01, mineralDepthM, windExposure01, slopeDeg);
    }

    /// <summary>
    /// Evaluates a single 4m x 4m botanical cell for tree candidacy before neighbor spacing suppression.
    /// Returns false if rejected by slope (&gt; 36 deg), underwater basin (&lt;= seaLevel), low stand suitability (&lt; 0.25),
    /// or deterministic density roll.
    /// </summary>
    public static bool TryEvaluateCellCandidate(
        GeologicalStratigraphyGenerator stratigraphy,
        int cellX,
        int cellZ,
        out NaturalTreePlacement candidate)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);

        ulong seed = stratigraphy.WorldSeed;
        ulong cellSeed = CellHash(seed, cellX, cellZ);

        // Stratified jitter inside the 4m x 4m cell [0.5 .. 3.5] to avoid grid-edge clipping
        float jitterX = 0.5f + (Hash01(cellSeed ^ 0xA1UL) * 3.0f);
        float jitterZ = 0.5f + (Hash01(cellSeed ^ 0xB2UL) * 3.0f);
        float worldX = (cellX * CellSizeMeters) + jitterX;
        float worldZ = (cellZ * CellSizeMeters) + jitterZ;

        SoilFertilitySample soil = SampleStandConditionsInternal(
            stratigraphy,
            worldX,
            worldZ,
            out float elev,
            out float slopeDeg,
            out float standSuitability,
            out bool isRiparian,
            out BiomeId biome,
            out float weirdness);

        if (elev <= stratigraphy.SeaLevelY || slopeDeg > MaxSlopeDegrees || standSuitability < MinStandSuitability)
        {
            candidate = default;
            return false;
        }

        // Above the bare-rock frost line, only hardy wind-pruned krummholz with sufficient suitability survive
        if (elev > stratigraphy.BareRockLineY && soil.WindExposure01 <= 0.68f)
        {
            candidate = default;
            return false;
        }

        float spawnChance = Math.Clamp((standSuitability * 0.65f) + (isRiparian ? 0.18f : 0.0f), 0.0f, 0.92f);
        float spawnRoll = Hash01(cellSeed ^ 0xC3UL);
        if (spawnRoll >= spawnChance)
        {
            candidate = default;
            return false;
        }

        int rootIntX = (int)MathF.Floor(worldX);
        int rootIntZ = (int)MathF.Floor(worldZ);
        bool allowGiant = (cellX & 3) == 0 && (cellZ & 3) == 0;
        TreeGenomeParams genome = ProceduralTreeGenomeEngine.GenerateGenome(
            seed, rootIntX, rootIntZ, in soil, biome, weirdness, allowGiant);

        // Seat roots firmly into sloped ground (9-point footprint probe scaled by root spread so downhill roots never float)
        float probeR = MathF.Max(0.5f, genome.RootSpreadMeters * 0.75f);
        float minCorner = TerrainGroundingUtility.SampleMinFootprintElevation(stratigraphy, worldX, worldZ, probeR);
        float maxSeatDrop = MathF.Max(1.5f, genome.RootSpreadMeters * 1.75f);
        float seatDrop = Math.Clamp((elev - minCorner) + 0.15f, 0.125f, maxSeatDrop);
        float rootSeatY = elev - seatDrop;

        candidate = new NaturalTreePlacement(worldX, worldZ, elev, rootSeatY, slopeDeg, standSuitability, isRiparian, in soil, in genome);
        return true;
    }

    /// <summary>
    /// Generates all surviving natural micro-voxel trees inside chunk (<paramref name="chunkX"/>, <paramref name="chunkZ"/>),
    /// enforcing minimum crown-radius spacing against neighboring cells via deterministic priority tie-breaking.
    /// Zero heap allocations.
    /// </summary>
    public static int GenerateChunkPlacements(
        GeologicalStratigraphyGenerator stratigraphy,
        int chunkX,
        int chunkZ,
        Span<NaturalTreePlacement> outPlacements)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        if (outPlacements.IsEmpty) return 0;

        ulong seed = stratigraphy.WorldSeed;
        int baseCellX = chunkX * CellsPerChunkAxis;
        int baseCellZ = chunkZ * CellsPerChunkAxis;
        int count = 0;

        for (int cz = 0; cz < CellsPerChunkAxis; cz++)
        {
            int cellZ = baseCellZ + cz;
            for (int cx = 0; cx < CellsPerChunkAxis; cx++)
            {
                if (count >= outPlacements.Length) return count;

                int cellX = baseCellX + cx;
                if (!TryEvaluateCellCandidate(stratigraphy, cellX, cellZ, out NaturalTreePlacement candidate))
                    continue;

                ulong myPriority = Mix64(CellHash(seed, cellX, cellZ) ^ 0xD4UL);
                bool isCandidateGiant = candidate.Genome.TrunkRadiusMeters > 1.25f || candidate.Genome.RootSpreadMeters > 3.0f;
                bool suppressedByNeighbor = false;

                // Check surrounding 4m x 4m botanical cells symmetrically for crown/trunk overlap:
                // - Normal trees check 3x3 ([-1..1]) plus coarse giant grid cells ((nx&3)==0 && (nz&3)==0) within [-5..5]
                // - Giant trees check [-5..5] for normal understory spacing plus coarse giant grid cells within [-8..8]
                int scanR = isCandidateGiant ? 5 : 1;
                for (int dz = -scanR; dz <= scanR && !suppressedByNeighbor; dz++)
                {
                    for (int dx = -scanR; dx <= scanR; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = cellX + dx;
                        int nz = cellZ + dz;
                        if (!TryEvaluateCellCandidate(stratigraphy, nx, nz, out NaturalTreePlacement neighbor))
                            continue;

                        if (ShouldSuppressCandidate(seed, cellX, cellZ, myPriority, in candidate, nx, nz, in neighbor))
                        {
                            suppressedByNeighbor = true;
                            break;
                        }
                    }
                }

                // Also check coarse giant cells ((nx&3)==0 && (nz&3)==0) in extended ring so Giant-Normal and Giant-Giant remain symmetric
                if (!suppressedByNeighbor)
                {
                    int giantScanR = isCandidateGiant ? 8 : 5;
                    for (int dz = -giantScanR; dz <= giantScanR && !suppressedByNeighbor; dz++)
                    {
                        int nz = cellZ + dz;
                        if ((nz & 3) != 0) continue;
                        for (int dx = -giantScanR; dx <= giantScanR; dx++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            if (Math.Abs(dx) <= scanR && Math.Abs(dz) <= scanR) continue;
                            int nx = cellX + dx;
                            if ((nx & 3) != 0) continue;

                            if (!TryEvaluateCellCandidate(stratigraphy, nx, nz, out NaturalTreePlacement neighbor))
                                continue;

                            if (ShouldSuppressCandidate(seed, cellX, cellZ, myPriority, in candidate, nx, nz, in neighbor))
                            {
                                suppressedByNeighbor = true;
                                break;
                            }
                        }
                    }
                }

                if (!suppressedByNeighbor)
                {
                    outPlacements[count++] = candidate;
                }
            }
        }

        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ShouldSuppressCandidate(
        ulong seed,
        int cellX,
        int cellZ,
        ulong myPriority,
        in NaturalTreePlacement candidate,
        int nx,
        int nz,
        in NaturalTreePlacement neighbor)
    {
        float ddx = candidate.WorldX - neighbor.WorldX;
        float ddz = candidate.WorldZ - neighbor.WorldZ;

        bool candGiant = candidate.Genome.TrunkRadiusMeters > 1.25f || candidate.Genome.RootSpreadMeters > 3.0f;
        bool neighGiant = neighbor.Genome.TrunkRadiusMeters > 1.25f || neighbor.Genome.RootSpreadMeters > 3.0f;

        float rootSpacing = candidate.Genome.RootSpreadMeters + neighbor.Genome.RootSpreadMeters + 0.75f;
        float canopySpacing = (candidate.Genome.CanopyRadiusMeters + neighbor.Genome.CanopyRadiusMeters) * 0.58f;
        float minSpacing = (candGiant != neighGiant)
            ? MathF.Max(candidate.Genome.TrunkRadiusMeters + neighbor.Genome.TrunkRadiusMeters + 1.5f, MathF.Min(16.0f, rootSpacing))
            : (candGiant && neighGiant)
                ? MathF.Max(rootSpacing, MathF.Min(26.0f, canopySpacing))
                : MathF.Max(rootSpacing, canopySpacing);

        if ((ddx * ddx) + (ddz * ddz) >= (minSpacing * minSpacing))
            return false;

        ulong neighborPriority = Mix64(CellHash(seed, nx, nz) ^ 0xD4UL);
        return neighborPriority > myPriority || (neighborPriority == myPriority && (nx < cellX || (nx == cellX && nz < cellZ)));
    }
}
