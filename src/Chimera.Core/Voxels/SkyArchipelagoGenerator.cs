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
///   <see cref="MaterialId.MalachorV"/> cores, tapered rocky undersides, mossy crowns, and trailing <see cref="MaterialId.FloraVine"/> roots.
/// - Island equilibrium altitude Y_eq is derived physically from <see cref="MalachorMagneticBuoyancyEngine"/>
///   based on each island's Malachor V mass fraction vs. dirt/rock overburden.
/// - Also embeds small sparse trace bits of <see cref="MaterialId.MalachorV"/> deep underground (Y &lt;= 24).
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
                ulong h = HashCell(worldSeed, gx, gz);
                // ~62% of 64x64 sky cells host a floating island spire
                if ((h & 0xFF) > 158) continue;

                float centerX = gx * CellSpacingMeters + 16f + ((h >> 8) & 31);
                float centerZ = gz * CellSpacingMeters + 16f + ((h >> 13) & 31);

                // Derive island radius [7..18m], aspect, and Malachor V purity [0.35..0.95] from seed
                float radius = 7.0f + ((h >> 18) & 15) * 0.72f;
                float malachorPurity = 0.35f + ((h >> 22) & 31) * (0.60f / 31.0f);
                float spireHeight = 14.0f + ((h >> 27) & 15) * 1.4f;

                // Physical equilibrium altitude from Malachor V magnetic force balance:
                // Heavy overburden (low purity) floats lower (~136m..150m); pure Malachor V floats higher (~165m..195m)
                float eqY = MalachorMagneticBuoyancyEngine.EvaluateEquilibriumAltitudeMeters(malachorPurity * 100f, 100f);
                if (eqY < 105f) eqY = 120f + malachorPurity * 28f;

                // Vertical bounding rejection
                if (chunkWorldY + VoxelChunk.SizeY < eqY - spireHeight - 10f || chunkWorldY > eqY + 12f)
                {
                    continue;
                }

                StampIslandIntoChunk(chunk, worldSeed, chunkWorldX, chunkWorldY, chunkWorldZ, centerX, eqY, centerZ, radius, spireHeight, malachorPurity);
            }
        }
    }

    private static void StampIslandIntoChunk(
        VoxelChunk chunk,
        ulong worldSeed,
        int chunkWorldX, int chunkWorldY, int chunkWorldZ,
        float cx, float topY, float cz,
        float radius, float spireHeight, float malachorPurity)
    {
        for (int lz = 0; lz < VoxelChunk.SizeZ; lz++)
        {
            float wz = chunkWorldZ + lz + 0.5f;
            float dz = wz - cz;
            if (MathF.Abs(dz) > radius + 3f) continue;

            for (int lx = 0; lx < VoxelChunk.SizeX; lx++)
            {
                float wx = chunkWorldX + lx + 0.5f;
                float dx = wx - cx;
                float distXZ = MathF.Sqrt(dx * dx + dz * dz);
                if (distXZ > radius + 3f) continue;

                // Craggy organic rim modulation
                float rimNoise = DeterministicNoise3D.Fbm3D(wx * 0.11f, 0f, wz * 0.11f, worldSeed ^ 0xA7705FA2UL, 2);
                float localRadius = radius * (0.82f + rimNoise * 0.36f);
                if (distXZ > localRadius) continue;

                float radialNorm = distXZ / MathF.Max(1.0f, localRadius);
                // Inverted conical spire underside (ATMOSFAR silhouette: flat-ish mossy crown, deep tapered rocky keel)
                float keelDepth = spireHeight * MathF.Pow(1.0f - radialNorm * radialNorm, 0.72f);
                float crownUndulation = DeterministicNoise3D.Fbm3D(wx * 0.08f, 17f, wz * 0.08f, worldSeed ^ 0x314159UL, 2) * 2.2f;

                int minSolidY = (int)MathF.Floor(topY - keelDepth);
                int maxSolidY = (int)MathF.Floor(topY + crownUndulation);

                for (int ly = 0; ly < VoxelChunk.SizeY; ly++)
                {
                    int wy = chunkWorldY + ly;
                    if (wy < minSolidY - 7 || wy > maxSolidY + 6) continue;

                    if (wy >= minSolidY && wy <= maxSolidY)
                    {
                        MaterialId mat;
                        if (wy >= maxSolidY - 1 && radialNorm < 0.88f)
                        {
                            // Mossy living crown soil (with less dirt on high-purity Malachor spires)
                            mat = malachorPurity > 0.78f && radialNorm > 0.55f ? MaterialId.MalachorV : MaterialId.SoilLoam;
                        }
                        else
                        {
                            // Pale white Malachor V core + weathered limestone/marble shell
                            float coreMask = DeterministicNoise3D.Fbm3D(wx * 0.16f, wy * 0.16f, wz * 0.16f, worldSeed ^ 0xBADC0FFEUL, 2);
                            bool isMalachorCore = radialNorm < (0.45f + malachorPurity * 0.45f) || coreMask < (malachorPurity - 0.15f);
                            mat = isMalachorCore ? MaterialId.MalachorV : MaterialId.RockLimestone;
                        }

                        chunk.SetVoxel(lx, ly, lz, Voxel.CreateSolid(mat));
                    }
                    else if (wy < minSolidY && wy >= minSolidY - 6 && radialNorm > 0.35f)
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
                                ulong treeHash = HashColumn(worldSeed ^ 0x77EEUL, wxInt + ox, wzInt + oz);
                                if ((treeHash & 127) != 0) continue;
                                float trunkCrown = DeterministicNoise3D.Fbm3D((wxInt + ox + 0.5f) * 0.08f, 17f, (wzInt + oz + 0.5f) * 0.08f, worldSeed ^ 0x314159UL, 2) * 2.2f;
                                int trunkTopY = (int)MathF.Floor(topY + trunkCrown);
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
            chunk.SetVoxel(lx, ly, lz, Voxel.CreateSolid(MaterialId.MalachorV));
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
