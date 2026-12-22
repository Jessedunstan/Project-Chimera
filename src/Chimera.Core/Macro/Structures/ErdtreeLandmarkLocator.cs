using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Structures;

/// <summary>
/// Pure, allocation-free seed query for the rare Elden Ring-scale mega-trees ("Erdtrees").
/// Single source of truth shared by:
/// <list type="bullet">
/// <item><see cref="ProceduralStructurePlacer"/> (rasterizes the tree when its owning chunk column generates),</item>
/// <item><see cref="GiantRedwoodLocator"/> (the Erdtree supersedes the redwood of its candidate cell),</item>
/// <item><see cref="ElvenCanopySettlement"/> (a grove beside an Erdtree is a major Elven colony),</item>
/// <item>the presentation far-LOD silhouette renderer (enumerates landmarks beyond loaded chunks).</item>
/// </list>
/// Rule (Law V, seed-derived): the structure-candidate grid is partitioned into square regions of
/// <see cref="RegionCandidateCells"/>^2 cells. Each region designates exactly one hashed cell; that cell hosts an
/// Erdtree only when it is a live structure candidate inside <see cref="BiomeId.GiantRedwoodCanopyGrove"/>.
/// Hence at most one Erdtree per region, and only in the Giant Biome — rare by construction.
/// </summary>
public static class ErdtreeLandmarkLocator
{
    /// <summary>Seed salt of the Erdtree region designation ("ERDTREE").</summary>
    public const ulong RegionSeedOffset = 0x0045524454524545UL;

    /// <summary>Region edge in structure-candidate cells (16 cells x 48m = 768m).</summary>
    public const int RegionCandidateCells = 16;

    /// <summary>Region edge in world voxels.</summary>
    public const int RegionSizeVoxels = RegionCandidateCells * GiantRedwoodLocator.CandidateCellSpacingVoxels;

    /// <summary>Offset from the cell's redwood origin so the Erdtree sits beside the grove without altering redwood voxels.</summary>
    public const int OffsetFromRedwoodX = 36;
    public const int OffsetFromRedwoodZ = 36;

    /// <summary>Max region radius a single <see cref="FindErdtreesNear"/> call scans around its centre region (bounds the work).</summary>
    public const int MaxRegionScanRadius = 24;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FloorDiv(int a, int b) => (a >= 0) ? a / b : ((a - b + 1) / b);

    /// <summary>The hashed candidate cell (cellX, cellZ) designated by region (regionX, regionZ).</summary>
    public static void GetDesignatedCell(ulong worldSeed, int regionX, int regionZ, out int cellX, out int cellZ)
    {
        ulong h = worldSeed ^ RegionSeedOffset;
        h ^= unchecked((ulong)(uint)regionX) * 0x9E3779B97F4A7C15UL;
        h ^= unchecked((ulong)(uint)regionZ) * 0xC2B2AE3D27D4EB4FUL;
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
        h ^= h >> 31;
        cellX = (regionX * RegionCandidateCells) + (int)(h % RegionCandidateCells);
        cellZ = (regionZ * RegionCandidateCells) + (int)((h >> 20) % RegionCandidateCells);
    }

    /// <summary>
    /// True when chunk column (chunkX, chunkZ) owns an Erdtree origin. Cheap: one hash, one candidate roll and one biome sample.
    /// </summary>
    public static bool IsErdtreeCandidateCell(ulong worldSeed, int chunkX, int chunkZ)
    {
        if (!GiantRedwoodLocator.TryGetStructureCandidate(worldSeed, chunkX, chunkZ, out _, out int originX, out int originZ))
        {
            return false;
        }

        int cellX = chunkX / GiantRedwoodLocator.CandidateCellChunks; // exact: candidate chunks are multiples of the cell size
        int cellZ = chunkZ / GiantRedwoodLocator.CandidateCellChunks;
        GetDesignatedCell(worldSeed, FloorDiv(cellX, RegionCandidateCells), FloorDiv(cellZ, RegionCandidateCells), out int dX, out int dZ);
        if (dX != cellX || dZ != cellZ)
        {
            return false;
        }

        return ContinuousBiomeBlender.GetBiomeAt(worldSeed, originX, originZ) == BiomeId.GiantRedwoodCanopyGrove;
    }

    /// <summary>Returns the Erdtree of region (regionX, regionZ), if the region has one. Zero heap allocations.</summary>
    public static bool TryGetErdtreeInRegion(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        int regionX,
        int regionZ,
        out ErdtreeLandmarkDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        descriptor = default;
        GetDesignatedCell(worldSeed, regionX, regionZ, out int cellX, out int cellZ);
        int chunkX = cellX * GiantRedwoodLocator.CandidateCellChunks;
        int chunkZ = cellZ * GiantRedwoodLocator.CandidateCellChunks;
        if (!IsErdtreeCandidateCell(worldSeed, chunkX, chunkZ))
        {
            return false;
        }

        GiantRedwoodLocator.TryGetStructureCandidate(worldSeed, chunkX, chunkZ, out _, out int originX, out int originZ);
        int erdX = originX + OffsetFromRedwoodX;
        int erdZ = originZ + OffsetFromRedwoodZ;
        int surfaceY = stratigraphy.GetSurfaceElevation(erdX, erdZ);
        descriptor = ErdtreeMegaTreeGenerator.BuildErdtreeDescriptor(worldSeed, erdX, surfaceY, erdZ, isElvenColony: false);
        return true;
    }

    /// <summary>
    /// Writes every Erdtree whose trunk axis lies within <paramref name="radiusMeters"/> of (x, z) into
    /// <paramref name="output"/> (nearest-region order is not guaranteed) and returns the count. Zero heap allocations.
    /// </summary>
    public static int FindErdtreesNear(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        float x,
        float z,
        float radiusMeters,
        Span<ErdtreeLandmarkDescriptor> output)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        if (output.IsEmpty || radiusMeters <= 0.0f)
        {
            return 0;
        }

        int r = Math.Min(MaxRegionScanRadius, (int)MathF.Ceiling(radiusMeters / RegionSizeVoxels) + 1);
        int crx = FloorDiv((int)MathF.Floor(x), RegionSizeVoxels);
        int crz = FloorDiv((int)MathF.Floor(z), RegionSizeVoxels);
        float rSq = radiusMeters * radiusMeters;
        int count = 0;

        for (int rz = crz - r; rz <= crz + r; rz++)
        {
            for (int rx = crx - r; rx <= crx + r; rx++)
            {
                if (!TryGetErdtreeInRegion(worldSeed, stratigraphy, rx, rz, out ErdtreeLandmarkDescriptor d))
                {
                    continue;
                }

                float dx = d.OriginX - x;
                float dz = d.OriginZ - z;
                if ((dx * dx) + (dz * dz) > rSq)
                {
                    continue;
                }

                output[count++] = d;
                if (count == output.Length)
                {
                    return count;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// Finds the Erdtree nearest to (x, z) within <paramref name="radiusMeters"/>. Used by Elven colonies:
    /// a grove whose heart lies within reach of an Erdtree settles it as its major colony.
    /// </summary>
    public static bool TryFindNearestErdtree(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        float x,
        float z,
        float radiusMeters,
        out ErdtreeLandmarkDescriptor nearest)
    {
        Span<ErdtreeLandmarkDescriptor> buf = stackalloc ErdtreeLandmarkDescriptor[16];
        int n = FindErdtreesNear(worldSeed, stratigraphy, x, z, radiusMeters, buf);
        nearest = default;
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            float dx = buf[i].OriginX - x;
            float dz = buf[i].OriginZ - z;
            float dSq = (dx * dx) + (dz * dz);
            if (dSq < best)
            {
                best = dSq;
                nearest = buf[i];
            }
        }

        return n > 0;
    }
}
