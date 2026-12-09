using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Settlements;

/// <summary>
/// One giant redwood as the world generator places it: trunk centre column, ground level and trunk height.
/// Blittable value type.
/// </summary>
public readonly record struct GiantRedwoodSite(int OriginX, int SurfaceY, int OriginZ, int Height)
{
    /// <summary>Chunk column (X) that owns the tree origin.</summary>
    public int ChunkX => OriginX >> 4;

    /// <summary>Chunk column (Z) that owns the tree origin.</summary>
    public int ChunkZ => OriginZ >> 4;

    /// <summary>World Y of the highest trunk layer.</summary>
    public int TopY => SurfaceY + Height - 1;
}

/// <summary>
/// Pure, allocation-free query for the giant redwoods of a world seed.
/// <see cref="Structures.ProceduralStructurePlacer"/> calls the same functions when it generates the voxels,
/// so the query and the generated tree cannot diverge (Law V: positions derive from seed and noise).
/// The constants below are the generator's shape constants. They are the single source for both sides.
/// </summary>
public static class GiantRedwoodLocator
{
    /// <summary>Seed salt of the structure candidate grid ("STRUCTURE").</summary>
    public const ulong StructureSeedOffset = 0x5752554354555245UL;

    /// <summary>One structure candidate for each 3x3 chunk cell.</summary>
    public const int CandidateCellChunks = 3;

    /// <summary>Distance in voxels between two neighbour candidate origins.</summary>
    public const int CandidateCellSpacingVoxels = CandidateCellChunks * VoxelChunk.SizeX;

    /// <summary>A candidate cell holds a structure when its noise roll is at least this value.</summary>
    public const float CandidateRollThreshold = 0.20f;

    /// <summary>Offset of the structure origin inside its chunk.</summary>
    public const int OriginOffsetInChunk = 8;

    public const int MinTreeHeight = 70;
    public const float TreeHeightRollSpan = 40.0f;

    public const int TrunkBaseOuterRadius = 4;
    public const int TrunkBaseInnerRadius = 2;
    public const int TrunkMinOuterRadius = 2;
    public const int TrunkMinInnerRadius = 1;
    public const float TrunkTaperFraction = 0.35f;

    public const int CanopyTierCount = 4;
    public const float CanopyBranchBaseSpan = 10.0f;
    public const float CanopyBranchTaperFraction = 0.4f;

    /// <summary>Radius of the leaf ball on each branch arm. The ball centre is one voxel above the arm.</summary>
    public const int ArmLeafClusterRadius = 3;
    public const int ArmLeafClusterRise = 1;

    /// <summary>Radius of the leaf ball on the trunk axis of each tier. The ball centre is two voxels above the tier.</summary>
    public const int CrownLeafClusterRadius = 4;
    public const int CrownLeafClusterRise = 2;

    /// <summary>
    /// Evaluates the seeded structure candidate of a chunk column. Returns false when the chunk holds no candidate.
    /// The structure placer uses the same roll to select and size every structure type.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryGetStructureCandidate(
        ulong worldSeed,
        int chunkX,
        int chunkZ,
        out float roll,
        out int originX,
        out int originZ)
    {
        roll = 0.0f;
        originX = 0;
        originZ = 0;

        int cellX = Math.DivRem(chunkX, CandidateCellChunks, out int modX);
        int cellZ = Math.DivRem(chunkZ, CandidateCellChunks, out int modZ);
        if (modX != 0 || modZ != 0)
        {
            return false;
        }

        ulong cellSeed = worldSeed ^ StructureSeedOffset ^ ((ulong)(uint)cellX * 73856093UL) ^ ((ulong)(uint)cellZ * 19349663UL);
        roll = DeterministicNoise3D.Noise2D(cellSeed, cellX * 0.1f, cellZ * 0.1f);
        if (roll < CandidateRollThreshold)
        {
            return false;
        }

        originX = (chunkX * VoxelChunk.SizeX) + OriginOffsetInChunk;
        originZ = (chunkZ * VoxelChunk.SizeZ) + OriginOffsetInChunk;
        return true;
    }

    /// <summary>Trunk height in voxels for a candidate roll (78 to 110 for rolls that pass the threshold).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetTreeHeightForRoll(float roll) => MinTreeHeight + (int)(Math.Abs(roll) * TreeHeightRollSpan);

    /// <summary>
    /// Returns the giant redwood that the generator places for this chunk column, if there is one.
    /// Pure function of the seed. Zero heap allocations.
    /// </summary>
    public static bool TryGetGiantRedwoodAt(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        int chunkX,
        int chunkZ,
        out GiantRedwoodSite site)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        site = default;

        if (!TryGetStructureCandidate(worldSeed, chunkX, chunkZ, out float roll, out int originX, out int originZ))
        {
            return false;
        }

        if (ContinuousBiomeBlender.GetBiomeAt(worldSeed, originX, originZ) != BiomeId.GiantRedwoodCanopyGrove)
        {
            return false;
        }

        int surfaceY = stratigraphy.GetSurfaceElevation(originX, originZ);
        site = new GiantRedwoodSite(originX, surfaceY, originZ, GetTreeHeightForRoll(roll));
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetTrunkTaper(int relY, int height) => 1.0f - ((float)relY / height * TrunkTaperFraction);

    /// <summary>
    /// Outer trunk radius at <paramref name="relY"/> voxels above the tree base.
    /// Note: the generator places the leaf ball of a canopy tier before the trunk layers above that tier, so the
    /// few layers inside the ball (tier + 1 to tier + CrownLeafClusterRise + CrownLeafClusterRadius) hold leaves
    /// where this formula gives wood.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetTrunkOuterRadius(int relY, int height) =>
        Math.Max(TrunkMinOuterRadius, (int)(TrunkBaseOuterRadius * GetTrunkTaper(relY, height)));

    /// <summary>Radius of the hollow core at <paramref name="relY"/> voxels above the tree base.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetTrunkInnerRadius(int relY, int height) =>
        Math.Max(TrunkMinInnerRadius, (int)(TrunkBaseInnerRadius * GetTrunkTaper(relY, height)));

    /// <summary>True when the offset (dx, dz) from the trunk axis is a trunk wall voxel at <paramref name="relY"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsTrunkWall(int dx, int dz, int relY, int height)
    {
        int distSq = (dx * dx) + (dz * dz);
        int outer = GetTrunkOuterRadius(relY, height);
        int inner = GetTrunkInnerRadius(relY, height);
        return distSq <= outer * outer && distSq > inner * inner;
    }

    /// <summary>Height above the tree base of canopy tier 0..3 (50 %, 70 %, 90 % and the top layer).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetCanopyTierRelY(int tierIndex, int height) => tierIndex switch
    {
        0 => (int)(height * 0.5f),
        1 => (int)(height * 0.7f),
        2 => (int)(height * 0.9f),
        _ => height - 1
    };

    /// <summary>True when the trunk layer <paramref name="relY"/> carries a canopy tier.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsCanopyTierRelY(int relY, int height) =>
        relY == (int)(height * 0.5f) || relY == (int)(height * 0.7f) || relY == (int)(height * 0.9f) || relY == height - 1;

    /// <summary>Length in voxels of the four branch arms of a tier at <paramref name="relY"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetCanopyBranchSpan(int relY, int height) =>
        (int)(CanopyBranchBaseSpan * (1.0f - ((float)relY / height * CanopyBranchTaperFraction)));

    /// <summary>
    /// Finds the redwood grove nearest to (<paramref name="fromX"/>, <paramref name="fromZ"/>): the nearest redwood
    /// plus all redwoods joined to it through neighbour candidate cells (at most <paramref name="linkCells"/> cells apart).
    /// Writes the sites into <paramref name="output"/>, nearest first, and returns the count.
    /// Returns 0 when no redwood lies within <paramref name="maxRadiusChunks"/>. Zero heap allocations.
    /// </summary>
    public static int FindNearestGrove(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        int fromX,
        int fromZ,
        int maxRadiusChunks,
        Span<GiantRedwoodSite> output,
        int linkCells = 1)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        if (output.Length == 0 || maxRadiusChunks < 0)
        {
            return 0;
        }

        int fromCellX = FloorDiv(fromX >> 4, CandidateCellChunks);
        int fromCellZ = FloorDiv(fromZ >> 4, CandidateCellChunks);
        int maxRing = (maxRadiusChunks / CandidateCellChunks) + 1;
        long maxDistSq = (long)maxRadiusChunks * VoxelChunk.SizeX * maxRadiusChunks * VoxelChunk.SizeX;

        bool found = false;
        long bestDistSq = long.MaxValue;
        GiantRedwoodSite best = default;

        for (int ring = 0; ring <= maxRing; ring++)
        {
            // A cell on ring r has its origin at least (r - 1) cells away. Stop when no nearer tree can remain.
            if (found)
            {
                long ringMin = (long)Math.Max(0, ring - 1) * CandidateCellSpacingVoxels;
                if (ringMin * ringMin > bestDistSq)
                {
                    break;
                }
            }

            for (int dz = -ring; dz <= ring; dz++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring)
                    {
                        continue;
                    }

                    int chunkX = (fromCellX + dx) * CandidateCellChunks;
                    int chunkZ = (fromCellZ + dz) * CandidateCellChunks;
                    if (!TryGetGiantRedwoodAt(worldSeed, stratigraphy, chunkX, chunkZ, out GiantRedwoodSite candidate))
                    {
                        continue;
                    }

                    long distSq = DistanceSq(candidate, fromX, fromZ);
                    if (distSq > maxDistSq)
                    {
                        continue;
                    }

                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        best = candidate;
                        found = true;
                    }
                }
            }
        }

        if (!found)
        {
            return 0;
        }

        // Flood fill through neighbour candidate cells. The output span is the queue.
        int count = 0;
        output[count++] = best;
        int link = Math.Max(1, linkCells);
        for (int head = 0; head < count && count < output.Length; head++)
        {
            GiantRedwoodSite current = output[head];
            for (int dz = -link; dz <= link && count < output.Length; dz++)
            {
                for (int dx = -link; dx <= link && count < output.Length; dx++)
                {
                    if (dx == 0 && dz == 0)
                    {
                        continue;
                    }

                    int chunkX = current.ChunkX + (dx * CandidateCellChunks);
                    int chunkZ = current.ChunkZ + (dz * CandidateCellChunks);
                    if (!TryGetGiantRedwoodAt(worldSeed, stratigraphy, chunkX, chunkZ, out GiantRedwoodSite neighbour))
                    {
                        continue;
                    }

                    bool known = false;
                    for (int i = 0; i < count; i++)
                    {
                        if (output[i].OriginX == neighbour.OriginX && output[i].OriginZ == neighbour.OriginZ)
                        {
                            known = true;
                            break;
                        }
                    }

                    if (!known)
                    {
                        output[count++] = neighbour;
                    }
                }
            }
        }

        // Insertion sort, nearest first. Ties resolve by X then Z so the order is deterministic.
        for (int i = 1; i < count; i++)
        {
            GiantRedwoodSite item = output[i];
            int j = i - 1;
            while (j >= 0 && IsNearer(item, output[j], fromX, fromZ))
            {
                output[j + 1] = output[j];
                j--;
            }
            output[j + 1] = item;
        }

        return count;
    }

    /// <summary>
    /// Tree origins lie on a grid of <see cref="CandidateCellSpacingVoxels"/>, so groves whose nearest trees differ
    /// in distance by less than one grid step are equally near. Among those groves this returns the one with the
    /// most trees (first found wins a tie), sorted nearest first. Returns the tree count, 0 when no tree is in range.
    /// Zero heap allocations.
    /// </summary>
    public static int FindLargestGroveAmongNearest(
        ulong worldSeed,
        GeologicalStratigraphyGenerator stratigraphy,
        int fromX,
        int fromZ,
        int maxRadiusChunks,
        Span<GiantRedwoodSite> output,
        int linkCells = 1)
    {
        int bestCount = FindNearestGrove(worldSeed, stratigraphy, fromX, fromZ, maxRadiusChunks, output, linkCells);
        if (bestCount == 0)
        {
            return 0;
        }

        double nearestDist = Math.Sqrt(DistanceSq(output[0], fromX, fromZ));
        double limit = Math.Min(nearestDist + CandidateCellSpacingVoxels, (double)maxRadiusChunks * VoxelChunk.SizeX);
        long limitSq = (long)(limit * limit);

        // A tree in a cell on ring r is between (r - 1) and (r + 1) * sqrt(2) grid steps away.
        int fromCellX = FloorDiv(fromX >> 4, CandidateCellChunks);
        int fromCellZ = FloorDiv(fromZ >> 4, CandidateCellChunks);
        int minRing = Math.Max(0, (int)(nearestDist / (CandidateCellSpacingVoxels * Math.Sqrt(2.0))) - 1);
        int maxRing = (int)(limit / CandidateCellSpacingVoxels) + 2;

        Span<GiantRedwoodSite> scratch = stackalloc GiantRedwoodSite[Math.Min(output.Length, 64)];
        for (int ring = minRing; ring <= maxRing; ring++)
        {
            for (int dz = -ring; dz <= ring; dz++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring)
                    {
                        continue;
                    }

                    int chunkX = (fromCellX + dx) * CandidateCellChunks;
                    int chunkZ = (fromCellZ + dz) * CandidateCellChunks;
                    if (!TryGetGiantRedwoodAt(worldSeed, stratigraphy, chunkX, chunkZ, out GiantRedwoodSite candidate)
                        || DistanceSq(candidate, fromX, fromZ) > limitSq)
                    {
                        continue;
                    }

                    bool known = false;
                    for (int i = 0; i < bestCount; i++)
                    {
                        known |= output[i].OriginX == candidate.OriginX && output[i].OriginZ == candidate.OriginZ;
                    }
                    if (known)
                    {
                        continue;
                    }

                    int count = FindNearestGrove(worldSeed, stratigraphy, candidate.OriginX, candidate.OriginZ, 1, scratch, linkCells);
                    if (count > bestCount)
                    {
                        scratch[..count].CopyTo(output);
                        bestCount = count;
                    }
                }
            }
        }

        for (int i = 1; i < bestCount; i++)
        {
            GiantRedwoodSite item = output[i];
            int j = i - 1;
            while (j >= 0 && IsNearer(item, output[j], fromX, fromZ))
            {
                output[j + 1] = output[j];
                j--;
            }
            output[j + 1] = item;
        }

        return bestCount;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long DistanceSq(in GiantRedwoodSite site, int fromX, int fromZ)
    {
        long dx = site.OriginX - (long)fromX;
        long dz = site.OriginZ - (long)fromZ;
        return (dx * dx) + (dz * dz);
    }

    private static bool IsNearer(in GiantRedwoodSite a, in GiantRedwoodSite b, int fromX, int fromZ)
    {
        long da = DistanceSq(a, fromX, fromZ);
        long db = DistanceSq(b, fromX, fromZ);
        if (da != db)
        {
            return da < db;
        }

        return a.OriginX != b.OriginX ? a.OriginX < b.OriginX : a.OriginZ < b.OriginZ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FloorDiv(int value, int divisor)
    {
        int q = Math.DivRem(value, divisor, out int rem);
        return rem < 0 ? q - 1 : q;
    }
}
