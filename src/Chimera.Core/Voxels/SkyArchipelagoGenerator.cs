using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;

namespace Chimera.Core.Voxels;

/// <summary>
/// Pure C# Procedural ATMOSFAR-Style Floating Sky Archipelago &amp; Deep Underground Malachor V Generator.
/// - Generates real 3D VoxelWorld floating islands (zero fake BoxMesh props) with pale white
///   <see cref="MaterialId.ShatteredSpireStone"/> cores, tapered rocky undersides, mossy crowns, and trailing <see cref="MaterialId.FloraVine"/> roots.
/// - Island equilibrium altitude Y_eq is derived physically from <see cref="ShatteredSpireBuoyancyEngine"/>
///   based on each island's Malachor V mass fraction vs. dirt/rock overburden.
/// - Also embeds small sparse trace bits of <see cref="MaterialId.ShatteredSpireStone"/> deep underground (Y &lt;= 24).
/// </summary>
public static class SkyArchipelagoGenerator
{
    public const int CellSpacingMeters = 64;
    public const int DeepTraceMaxWorldY = 24;

    /// <summary>
    /// Populates floating Malachor V sky islands (for high-altitude chunks) and deep underground
    /// trace Malachor V fragments (for deep subterranean chunks) inside <paramref name="chunk"/>.
    /// Zero heap allocations.
    /// </summary>
    public static void PopulateChunk(VoxelChunk chunk, ulong worldSeed)
    {
        ArgumentNullException.ThrowIfNull(chunk);

        int chunkWorldX = chunk.Coord.X * VoxelChunk.SizeX;
        int chunkWorldY = chunk.Coord.Y * VoxelChunk.SizeY;
        int chunkWorldZ = chunk.Coord.Z * VoxelChunk.SizeZ;

        // 1. Deep underground small Malachor V trace bits only (7 <= worldY <= 24)
        if (chunkWorldY >= 0 && chunkWorldY <= DeepTraceMaxWorldY)
        {
            PopulateDeepUndergroundTraceBits(chunk, worldSeed, chunkWorldX, chunkWorldY, chunkWorldZ);
        }

        // 2. High-altitude floating Malachor V sky islands (worldY >= 96 .. 224)
        if (chunkWorldY + VoxelChunk.SizeY < 92 || chunkWorldY > 230)
        {
            return;
        }

        int minGridX = FloorDiv(chunkWorldX - 28, CellSpacingMeters);
        int maxGridX = FloorDiv(chunkWorldX + VoxelChunk.SizeX + 28, CellSpacingMeters);
        int minGridZ = FloorDiv(chunkWorldZ - 28, CellSpacingMeters);
        int maxGridZ = FloorDiv(chunkWorldZ + VoxelChunk.SizeZ + 28, CellSpacingMeters);

        for (int gz = minGridZ; gz <= maxGridZ; gz++)
        {
            for (int gx = minGridX; gx <= maxGridX; gx++)
            {
                if (!TryGetAnchoredIsland(worldSeed, gx, gz, out SkyIslandShape island)) continue;

                // Vertical bounding rejection
                if (chunkWorldY + VoxelChunk.SizeY < island.TopY - island.SpireHeight - 10f || chunkWorldY > island.TopY + 12f)
                {
                    continue;
                }

                StampIslandIntoChunk(chunk, worldSeed, chunkWorldX, chunkWorldY, chunkWorldZ, in island, withHangingRoots: true);
            }
        }
    }

    /// <summary>
    /// The island rule of one 64 m sky cell, from the seed: centre, crown height, radius, keel depth and Malachor V purity.
    /// Every cell has a shape; only some cells hold an anchored (static) island (<see cref="TryGetAnchoredIsland"/>).
    /// </summary>
    public static SkyIslandShape GetCellShape(ulong worldSeed, int gx, int gz)
    {
        ulong h = HashCell(worldSeed, gx, gz);
        float centerX = gx * CellSpacingMeters + 16f + ((h >> 8) & 31);
        float centerZ = gz * CellSpacingMeters + 16f + ((h >> 13) & 31);

        // Derive island radius [7..18m], aspect, and Malachor V purity [0.35..0.95] from seed
        float radius = 7.0f + ((h >> 18) & 15) * 0.72f;
        float malachorPurity = 0.35f + ((h >> 22) & 31) * (0.60f / 31.0f);
        float spireHeight = 14.0f + ((h >> 27) & 15) * 1.4f;

        // Physical equilibrium altitude from Malachor V magnetic force balance:
        // Heavy overburden (low purity) floats lower (~136m..150m); pure Malachor V floats higher (~165m..195m)
        float eqY = ShatteredSpireBuoyancyEngine.EvaluateEquilibriumAltitudeMeters(malachorPurity * 100f, 100f);
        if (eqY < 105f) eqY = 120f + malachorPurity * 28f;
        return new SkyIslandShape(centerX, eqY, centerZ, radius, spireHeight, malachorPurity);
    }

    /// <summary>True when the sky cell holds an anchored island (about 62% of the cells); outputs its shape.</summary>
    public static bool TryGetAnchoredIsland(ulong worldSeed, int gx, int gz, out SkyIslandShape shape)
    {
        // ~62% of 64x64 sky cells host a floating island spire
        if ((HashCell(worldSeed, gx, gz) & 0xFF) > 158)
        {
            shape = default;
            return false;
        }
        shape = GetCellShape(worldSeed, gx, gz);
        return true;
    }

    /// <summary>
    /// The solid span of an island in the world column whose voxel centre is (<paramref name="wx"/>, <paramref name="wz"/>):
    /// from <paramref name="minSolidY"/> (keel bottom) to <paramref name="maxSolidY"/> (crown top), both inclusive.
    /// False when the column is outside the craggy rim. Zero heap allocation.
    /// </summary>
    public static bool TryGetIslandColumn(ulong worldSeed, in SkyIslandShape island, float wx, float wz, out int minSolidY, out int maxSolidY, out float radialNorm)
    {
        minSolidY = maxSolidY = 0;
        radialNorm = 0f;
        float dx = wx - island.CenterX;
        float dz = wz - island.CenterZ;
        if (MathF.Abs(dz) > island.Radius + 3f) return false;
        float distXZ = MathF.Sqrt(dx * dx + dz * dz);
        if (distXZ > island.Radius + 3f) return false;

        // Craggy organic rim modulation
        float rimNoise = DeterministicNoise3D.Fbm3D(wx * 0.11f, 0f, wz * 0.11f, worldSeed ^ 0xA7705FA2UL, 2);
        float localRadius = island.Radius * (0.82f + rimNoise * 0.36f);
        if (distXZ > localRadius) return false;

        radialNorm = distXZ / MathF.Max(1.0f, localRadius);
        // Inverted conical spire underside (ATMOSFAR silhouette: flat-ish mossy crown, deep tapered rocky keel)
        float keelDepth = island.SpireHeight * MathF.Pow(1.0f - radialNorm * radialNorm, 0.72f);
        float crownUndulation = DeterministicNoise3D.Fbm3D(wx * 0.08f, 17f, wz * 0.08f, worldSeed ^ 0x314159UL, 2) * 2.2f;

        minSolidY = (int)MathF.Floor(island.TopY - keelDepth);
        maxSolidY = (int)MathF.Floor(island.TopY + crownUndulation);
        return true;
    }

    /// <summary>Material of the island voxel at world row <paramref name="wy"/> inside the column span.</summary>
    public static MaterialId IslandMaterialAt(ulong worldSeed, in SkyIslandShape island, float wx, int wy, float wz, int maxSolidY, float radialNorm)
    {
        if (wy >= maxSolidY - 1 && radialNorm < 0.88f)
        {
            // Mossy living crown soil (with less dirt on high-purity Malachor spires)
            return island.MalachorPurity > 0.78f && radialNorm > 0.55f ? MaterialId.ShatteredSpireStone : MaterialId.SoilLoam;
        }

        // Pale white Malachor V core + weathered limestone/marble shell
        float coreMask = DeterministicNoise3D.Fbm3D(wx * 0.16f, wy * 0.16f, wz * 0.16f, worldSeed ^ 0xBADC0FFEUL, 2);
        bool isMalachorCore = radialNorm < (0.45f + island.MalachorPurity * 0.45f) || coreMask < (island.MalachorPurity - 0.15f);
        return isMalachorCore ? MaterialId.ShatteredSpireStone : MaterialId.RockLimestone;
    }

    /// <summary>True when a sky tree of the island rule stands at the column (one column in 128).</summary>
    public static bool IsSkyTreeColumn(ulong worldSeed, int wx, int wz) => (HashColumn(worldSeed ^ 0x77EEUL, wx, wz) & 127) == 0;

    /// <summary>Crown top row of a sky tree trunk at the column (the trunk stands on the rows above it).</summary>
    public static int SkyTreeCrownY(ulong worldSeed, in SkyIslandShape island, int wx, int wz)
    {
        float trunkCrown = DeterministicNoise3D.Fbm3D((wx + 0.5f) * 0.08f, 17f, (wz + 0.5f) * 0.08f, worldSeed ^ 0x314159UL, 2) * 2.2f;
        return (int)MathF.Floor(island.TopY + trunkCrown);
    }

    /// <summary>
    /// True when an anchored island of the seed occupies a cell of the world column (<paramref name="x"/>, <paramref name="z"/>)
    /// between <paramref name="yLo"/> and <paramref name="yHi"/> (inclusive). The span includes the hanging roots and the
    /// sky trees (up to <see cref="IslandFringeRows"/> rows below and above the rock). Broad test for moving bodies; it reads
    /// the seed rule, so it does not need loaded chunks. Zero heap allocation.
    /// </summary>
    public static bool AnchoredIslandOverlapsColumn(ulong worldSeed, int x, int z, int yLo, int yHi)
    {
        float wx = x + 0.5f, wz = z + 0.5f;
        int gx0 = FloorDiv(x - 28, CellSpacingMeters), gx1 = FloorDiv(x + 28, CellSpacingMeters);
        int gz0 = FloorDiv(z - 28, CellSpacingMeters), gz1 = FloorDiv(z + 28, CellSpacingMeters);
        for (int gz = gz0; gz <= gz1; gz++)
            for (int gx = gx0; gx <= gx1; gx++)
            {
                if (!TryGetAnchoredIsland(worldSeed, gx, gz, out SkyIslandShape island)) continue;
                if (yHi < island.TopY - island.SpireHeight - IslandFringeRows - 1f || yLo > island.TopY + 3f + IslandFringeRows) continue;
                if (!TryGetIslandColumn(worldSeed, in island, wx, wz, out int lo, out int hi, out _)) continue;
                if (yHi >= lo - IslandFringeRows && yLo <= hi + IslandFringeRows) return true;
            }
        return false;
    }

    /// <summary>
    /// Resolves a safe Hero arrival feet position on the top surface of the nearest anchored sky island
    /// (with at least 2-block air headroom and zero tree-trunk obstruction).
    /// Prioritizes an island directly overhead if (<paramref name="nearX"/>, <paramref name="nearZ"/>) is beneath its footprint.
    /// Zero heap allocation.
    /// </summary>
    public static bool TryResolveSafeDeckArrival(
        ulong worldSeed,
        float nearX,
        float nearZ,
        out Vector3 feetWorldPos,
        VoxelWorld? loadedWorld = null,
        int maxCellRing = 4)
    {
        feetWorldPos = default;
        int hx = FloorDiv((int)MathF.Floor(nearX), CellSpacingMeters);
        int hz = FloorDiv((int)MathF.Floor(nearZ), CellSpacingMeters);

        SkyIslandShape bestIsland = default;
        bool foundOverhead = false;
        float bestOverheadDistSq = float.MaxValue;
        bool foundAny = false;
        float bestDistSq = float.MaxValue;

        for (int ring = 0; ring <= maxCellRing; ring++)
        {
            for (int dz = -ring; dz <= ring; dz++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (ring > 0 && Math.Abs(dx) != ring && Math.Abs(dz) != ring) continue;
                    if (!TryGetAnchoredIsland(worldSeed, hx + dx, hz + dz, out SkyIslandShape candidate)) continue;

                    float cdx = candidate.CenterX - nearX;
                    float cdz = candidate.CenterZ - nearZ;
                    float distSq = (cdx * cdx) + (cdz * cdz);

                    bool isOverhead = TryGetIslandColumn(worldSeed, in candidate, nearX, nearZ, out _, out _, out _) ||
                                      distSq <= (candidate.Radius + 2.0f) * (candidate.Radius + 2.0f);
                    if (isOverhead)
                    {
                        if (!foundOverhead || distSq < bestOverheadDistSq)
                        {
                            foundOverhead = true;
                            bestOverheadDistSq = distSq;
                            bestIsland = candidate;
                        }
                    }
                    else if (!foundOverhead && (!foundAny || distSq < bestDistSq))
                    {
                        foundAny = true;
                        bestDistSq = distSq;
                        bestIsland = candidate;
                    }
                }
            }

            if (foundOverhead) break;
        }

        if (!foundOverhead && !foundAny) return false;

        int centerX = (int)MathF.Floor(bestIsland.CenterX);
        int centerZ = (int)MathF.Floor(bestIsland.CenterZ);

        // Two passes: prefer columns clear of any 3x3 sky-tree canopy, then fall back to any trunk-free solid column.
        for (int pass = 0; pass < 2; pass++)
        {
            bool requireCanopyClear = pass == 0;
            for (int r = 0; r <= 6; r++)
            {
                for (int oz = -r; oz <= r; oz++)
                {
                    for (int ox = -r; ox <= r; ox++)
                    {
                        if (r > 0 && Math.Abs(ox) != r && Math.Abs(oz) != r) continue;
                        int wx = centerX + ox;
                        int wz = centerZ + oz;

                        if (!TryGetIslandColumn(worldSeed, in bestIsland, wx + 0.5f, wz + 0.5f, out _, out int maxSolidY, out _)) continue;
                        if (IsSkyTreeColumn(worldSeed, wx, wz)) continue;

                        if (requireCanopyClear)
                        {
                            bool nearTree = false;
                            for (int tz = -1; tz <= 1 && !nearTree; tz++)
                            {
                                for (int tx = -1; tx <= 1; tx++)
                                {
                                    if (IsSkyTreeColumn(worldSeed, wx + tx, wz + tz))
                                    {
                                        nearTree = true;
                                        break;
                                    }
                                }
                            }
                            if (nearTree) continue;
                        }

                        if (loadedWorld != null && IsColumnLoadedAt(loadedWorld, wx, maxSolidY, wz))
                        {
                            if (!TryFindLoadedSurfaceInColumn(loadedWorld, wx, maxSolidY, wz, out int surfaceY)) continue;
                            feetWorldPos = new Vector3(wx + 0.5f, surfaceY + 1.05f, wz + 0.5f);
                            return true;
                        }

                        feetWorldPos = new Vector3(wx + 0.5f, maxSolidY + 1.05f, wz + 0.5f);
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool IsColumnLoadedAt(VoxelWorld world, int wx, int wy, int wz)
    {
        ChunkCoord c0 = VoxelWorld.WorldToChunk(wx, wy, wz, out _, out _, out _);
        ChunkCoord c1 = VoxelWorld.WorldToChunk(wx, wy + 2, wz, out _, out _, out _);
        return world.TryGetChunk(c0, out _) && world.TryGetChunk(c1, out _);
    }

    private static bool TryFindLoadedSurfaceInColumn(VoxelWorld world, int wx, int expectedTopY, int wz, out int surfaceY)
    {
        for (int dy = 2; dy >= -4; dy--)
        {
            int y = expectedTopY + dy;
            if (world.GetVoxel(wx, y, wz).IsSolid &&
                world.GetVoxel(wx, y + 1, wz).IsAir &&
                world.GetVoxel(wx, y + 2, wz).IsAir)
            {
                surfaceY = y;
                return true;
            }
        }

        surfaceY = 0;
        return false;
    }

    /// <summary>Rows of hanging roots below and sky-tree canopy above the island rock (the stamp rule's reach).</summary>
    public const int IslandFringeRows = 6;

    /// <summary>
    /// Stamps one island of the island rule into <paramref name="chunk"/> (world chunk coordinates). A free island
    /// (<c>withHangingRoots: false</c>) gets no hanging roots, so nothing ties it to the ground below.
    /// </summary>
    public static void StampIsland(VoxelChunk chunk, ulong worldSeed, in SkyIslandShape island, bool withHangingRoots)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        StampIslandIntoChunk(chunk, worldSeed, chunk.Coord.X * VoxelChunk.SizeX, chunk.Coord.Y * VoxelChunk.SizeY, chunk.Coord.Z * VoxelChunk.SizeZ, in island, withHangingRoots);
    }

    private static void StampIslandIntoChunk(
        VoxelChunk chunk,
        ulong worldSeed,
        int chunkWorldX, int chunkWorldY, int chunkWorldZ,
        in SkyIslandShape island,
        bool withHangingRoots)
    {
        for (int lz = 0; lz < VoxelChunk.SizeZ; lz++)
        {
            float wz = chunkWorldZ + lz + 0.5f;
            for (int lx = 0; lx < VoxelChunk.SizeX; lx++)
            {
                float wx = chunkWorldX + lx + 0.5f;
                if (!TryGetIslandColumn(worldSeed, in island, wx, wz, out int minSolidY, out int maxSolidY, out float radialNorm)) continue;

                for (int ly = 0; ly < VoxelChunk.SizeY; ly++)
                {
                    int wy = chunkWorldY + ly;
                    if (wy < minSolidY - 7 || wy > maxSolidY + 6) continue;

                    if (wy >= minSolidY && wy <= maxSolidY)
                    {
                        chunk.SetVoxel(lx, ly, lz, Voxel.CreateSolid(IslandMaterialAt(worldSeed, in island, wx, wy, wz, maxSolidY, radialNorm)));
                    }
                    else if (withHangingRoots && wy < minSolidY && wy >= minSolidY - 6 && radialNorm > 0.35f)
                    {
                        // Trailing aerial roots / hanging vines beneath floating island underside
                        ulong vineHash = HashColumn(worldSeed, (int)MathF.Floor(wx), (int)MathF.Floor(wz));
                        if ((vineHash & 31) == 0 && (wy >= minSolidY - (int)(2 + (vineHash >> 5) % 5)))
                        {
                            chunk.SetVoxel(lx, ly, lz, Voxel.CreateSolid(MaterialId.FloraVine));
                        }
                    }
                    else if (wy > maxSolidY && wy <= maxSolidY + 6 && radialNorm < 0.68f)
                    {
                        // Multi-block flat-topped bonsai sky-tree canopy aligned to the trunk's crown Y
                        int wxInt = (int)MathF.Floor(wx);
                        int wzInt = (int)MathF.Floor(wz);
                        bool placedTree = false;
                        for (int ox = -1; ox <= 1 && !placedTree; ox++)
                        {
                            for (int oz = -1; oz <= 1 && !placedTree; oz++)
                            {
                                if (!IsSkyTreeColumn(worldSeed, wxInt + ox, wzInt + oz)) continue;
                                int trunkTopY = SkyTreeCrownY(worldSeed, in island, wxInt + ox, wzInt + oz);
                                if (ox == 0 && oz == 0 && wy > trunkTopY && wy <= trunkTopY + 3)
                                {
                                    chunk.SetVoxel(lx, ly, lz, Voxel.CreateSolid(MaterialId.WoodOak));
                                    placedTree = true;
                                }
                                else if (wy >= trunkTopY + 3 && wy <= trunkTopY + 4)
                                {
                                    chunk.SetVoxel(lx, ly, lz, Voxel.CreateSolid(MaterialId.FloraLeaves));
                                    placedTree = true;
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    private static void PopulateDeepUndergroundTraceBits(
        VoxelChunk chunk,
        ulong worldSeed,
        int chunkWorldX, int chunkWorldY, int chunkWorldZ)
    {
        // Fast O(1)-per-chunk check: only ~25% of deep subterranean chunks host a sparse 1-2 voxel Malachor V trace nodule (Y <= 24)
        ulong ch = HashVoxel(worldSeed ^ 0xD339UL, chunk.Coord.X, chunk.Coord.Y, chunk.Coord.Z);
        if ((ch & 3) != 0) return;

        int lx = 2 + (int)((ch >> 4) % 12);
        int ly = chunk.Coord.Y == 0 ? 7 + (int)((ch >> 8) % 8) : 2 + (int)((ch >> 8) % 12);
        int lz = 2 + (int)((ch >> 12) % 12);
        int wy = chunkWorldY + ly;
        if (wy > DeepTraceMaxWorldY) return;

        Voxel existing = chunk.GetVoxel(lx, ly, lz);
        if (existing.IsSolid && existing.Material != MaterialId.RockSlade)
        {
            chunk.SetVoxel(lx, ly, lz, Voxel.CreateSolid(MaterialId.ShatteredSpireStone));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FloorDiv(int a, int b) => (a >= 0) ? (a / b) : ((a - b + 1) / b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashCell(ulong seed, int x, int z)
    {
        ulong v = seed ^ ((ulong)(uint)x * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)z * 0xBF58476D1CE4E5B9UL);
        v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9UL;
        v = (v ^ (v >> 27)) * 0x94D049BB133111EBUL;
        return v ^ (v >> 31);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashColumn(ulong seed, int x, int z) => HashCell(seed ^ 0x517CC1B727220A95UL, x, z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashVoxel(ulong seed, int x, int y, int z)
    {
        ulong v = HashCell(seed, x, z) ^ ((ulong)(uint)y * 0x94D049BB133111EBUL);
        v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9UL;
        return v ^ (v >> 31);
    }
}

/// <summary>The island rule of one sky cell (see <see cref="SkyArchipelagoGenerator.GetCellShape"/>).</summary>
public readonly struct SkyIslandShape
{
    public readonly float CenterX;
    /// <summary>Crown height of the island rule (the magnetic equilibrium of its purity), m.</summary>
    public readonly float TopY;
    public readonly float CenterZ;
    public readonly float Radius;
    /// <summary>Keel depth below the crown at the centre, m.</summary>
    public readonly float SpireHeight;
    public readonly float MalachorPurity;

    public SkyIslandShape(float centerX, float topY, float centerZ, float radius, float spireHeight, float malachorPurity)
    {
        CenterX = centerX;
        TopY = topY;
        CenterZ = centerZ;
        Radius = radius;
        SpireHeight = spireHeight;
        MalachorPurity = malachorPurity;
    }

    /// <summary>The same rule at another place, height and size (a free island cut to a small size).</summary>
    public SkyIslandShape With(float centerX, float topY, float centerZ, float radius, float spireHeight)
        => new(centerX, topY, centerZ, radius, spireHeight, MalachorPurity);
}
