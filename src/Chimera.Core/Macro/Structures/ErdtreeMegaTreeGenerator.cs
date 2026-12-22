using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Structures;

/// <summary>
/// Unmanaged far-LOD horizon descriptor for a rare Elden Ring-scale Mega-Tree (300m-600m+)
/// so it remains visible beyond RenderDistanceChunks without loading voxel chunks.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct ErdtreeLandmarkDescriptor
{
    public readonly int OriginX;
    public readonly int BaseY;
    public readonly int OriginZ;
    public readonly int HeightMeters;
    public readonly int TrunkRadiusMeters;
    public readonly int CanopyRadiusMeters;
    public readonly bool IsGoldenErdtree;

    public ErdtreeLandmarkDescriptor(
        int originX,
        int baseY,
        int originZ,
        int heightMeters,
        int trunkRadiusMeters,
        int canopyRadiusMeters,
        bool isGoldenErdtree)
    {
        OriginX = originX;
        BaseY = baseY;
        OriginZ = originZ;
        HeightMeters = heightMeters;
        TrunkRadiusMeters = trunkRadiusMeters;
        CanopyRadiusMeters = canopyRadiusMeters;
        IsGoldenErdtree = isGoldenErdtree;
    }
}

/// <summary>
/// Dedicated special-case botanical generator for rare Elden Ring-scale Mega-Trees (300m - 620m tall),
/// intentionally outside ProceduralTreeGenomeEngine's 512-node / 11.8m micro-voxel cap.
/// Giant Biome standard trees (~20x, 87m-236m) are owned by <see cref="Settlements.GiantRedwoodLocator"/>
/// (single source for height, trunk and canopy) so the Elven grove queries and the voxels cannot diverge.
/// Sites come only from <see cref="ErdtreeLandmarkLocator"/>. Rasterized as real VoxelWorld macro-voxels (Law IV):
/// buttress roots, hollow walkable trunk with arched doorways, thick cantilevered boughs carrying leaf clusters,
/// and a crown dome. Far-LOD silhouettes consume <see cref="ErdtreeLandmarkDescriptor"/>.
/// Pure C#, zero heap allocations.
/// </summary>
public static class ErdtreeMegaTreeGenerator
{
    public const int GiantTreeMinHeightMeters = 50;
    public const int GiantTreeMaxHeightMeters = 236;
    public const int ErdtreeMinHeightMeters = 300;
    public const int ErdtreeMaxHeightMeters = 620;

    /// <summary>Deterministic ~20x Giant Biome tree height (50m-236m, vs ProceduralTreeGenomeEngine 2.5m-11.8m).</summary>
    public static int ComputeGiantBiomeTreeHeight(ulong seed, int originX, int originZ)
    {
        uint h = MixHash(seed, originX, originZ);
        float t = (h & 0xFFFFu) / 65535.0f;
        return GiantTreeMinHeightMeters + (int)(t * (GiantTreeMaxHeightMeters - GiantTreeMinHeightMeters));
    }

    /// <summary>
    /// Rasterizes a ~20x Giant Biome standard tree (50m-236m tall) directly into VoxelWorld macro-voxels
    /// (outside ProceduralTreeGenomeEngine's 512-node / 11.8m cap).
    /// </summary>
    public static int GenerateGiantBiomeTree(VoxelWorld world, int originX, int surfaceY, int originZ, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(world);
        int height = ComputeGiantBiomeTreeHeight(seed, originX, originZ);
        int baseRadius = Math.Clamp(height / 28, 3, 9);
        int canopyRadius = Math.Clamp(height / 7, 10, 32);
        int canopyStartY = surfaceY + (int)(height * 0.60f);
        Voxel bark = new(MaterialId.WoodRedwood, flags: VoxelFlags.Solid);
        Voxel leaves = new(MaterialId.FloraLeaves, flags: VoxelFlags.Solid);

        for (int dy = -3; dy < height; dy++)
        {
            int y = surfaceY + dy;
            float prog = Math.Clamp((float)dy / height, 0.0f, 1.0f);
            float r = MathF.Max(1.0f, baseRadius * (1.0f - (prog * 0.65f)));
            if (dy < 6) r += (6 - dy) * 0.35f;
            int ir = (int)MathF.Ceiling(r);
            float rSq = r * r;
            for (int dz = -ir; dz <= ir; dz++)
            {
                for (int dx = -ir; dx <= ir; dx++)
                {
                    if ((dx * dx) + (dz * dz) <= rSq)
                    {
                        world.SetVoxel(originX + dx, y, originZ + dz, bark);
                    }
                }
            }
        }

        const int tiers = 5;
        for (int tier = 0; tier < tiers; tier++)
        {
            int ty = canopyStartY + (int)((height - (canopyStartY - surfaceY)) * (tier / (float)tiers));
            int tr = Math.Max(4, (int)(canopyRadius * (1.0f - (tier * 0.16f))));
            int trSq = tr * tr;
            for (int dz = -tr; dz <= tr; dz++)
            {
                for (int dx = -tr; dx <= tr; dx++)
                {
                    int dSq = (dx * dx) + (dz * dz);
                    if (dSq <= trSq && dSq > 2)
                    {
                        world.SetVoxel(originX + dx, ty, originZ + dz, leaves);
                        if (dSq <= (tr - 2) * (tr - 2))
                        {
                            world.SetVoxel(originX + dx, ty + 1, originZ + dz, leaves);
                        }
                    }
                }
            }
        }

        return height;
    }

    /// <summary>Trunk wall thickness (voxels) of the hollow walkable trunk.</summary>
    public const int TrunkWallThickness = 3;

    /// <summary>Number of primary cantilevered boughs around the crown.</summary>
    public const int BoughCount = 8;

    /// <summary>
    /// Computes deterministic rare Elden Ring-scale Mega-Tree descriptor (300m-620m tall).
    /// </summary>
    public static ErdtreeLandmarkDescriptor BuildErdtreeDescriptor(
        ulong seed,
        int originX,
        int baseY,
        int originZ,
        bool isElvenColony = false)
    {
        uint h = MixHash(seed ^ 0xE1DE_471E_91A2_B3C4UL, originX, originZ);
        float t = (h & 0xFFFFu) / 65535.0f;
        int height = ErdtreeMinHeightMeters + (int)(t * (ErdtreeMaxHeightMeters - ErdtreeMinHeightMeters));
        int trunkRadius = Math.Clamp(height / 24, 12, 26);
        int canopyRadius = Math.Clamp(height / 5, 60, 124);
        bool isGolden = isElvenColony || ((h & 0x30000u) == 0);
        return new ErdtreeLandmarkDescriptor(originX, baseY, originZ, height, trunkRadius, canopyRadius, isGolden);
    }

    /// <summary>
    /// Rasterizes a rare Elden Ring-scale Mega-Tree (300m-620m tall) into VoxelWorld voxels.
    /// <paramref name="maxRasterHeightOverride"/> caps the rasterized height (e.g. for bounded test volumes); the
    /// returned descriptor always reports the full landmark height for the far-LOD silhouette.
    /// </summary>
    public static ErdtreeLandmarkDescriptor GenerateErdtreeMegaTree(
        VoxelWorld world,
        int originX,
        int surfaceY,
        int originZ,
        ulong seed,
        bool isElvenColony = false,
        int? maxRasterHeightOverride = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ErdtreeLandmarkDescriptor desc = BuildErdtreeDescriptor(seed, originX, surfaceY, originZ, isElvenColony);
        int rasterHeight = maxRasterHeightOverride.HasValue
            ? Math.Min(desc.HeightMeters, maxRasterHeightOverride.Value)
            : desc.HeightMeters;

        Voxel bark = new(MaterialId.WoodRedwood, flags: VoxelFlags.Solid);
        Voxel crownMat = new(MaterialId.FloraLeaves, bioluminescence: desc.IsGoldenErdtree ? (byte)200 : (byte)0, flags: VoxelFlags.Solid);

        int baseR = desc.TrunkRadiusMeters;
        int doorwayHeight = Math.Max(6, baseR / 2);
        // 1. Hollow walkable trunk wall + flaring buttress roots (Z-slicing works inside it above Y = 200m)
        for (int dy = -6; dy < rasterHeight; dy++)
        {
            int y = surfaceY + dy;
            float outerR = GetTrunkOuterRadius(in desc, dy);
            float innerR = (dy >= 0 && dy < rasterHeight - 40) ? MathF.Max(0.0f, outerR - TrunkWallThickness) : 0.0f;

            int ir = (int)MathF.Ceiling(outerR);
            float outerSq = outerR * outerR;
            float innerSq = innerR * innerR;

            for (int dz = -ir; dz <= ir; dz++)
            {
                for (int dx = -ir; dx <= ir; dx++)
                {
                    float dSq = (dx * dx) + (dz * dz);
                    if (dSq <= outerSq && dSq >= innerSq)
                    {
                        // Four cardinal arched sanctuary doorways at the base
                        if (dy >= 1 && dy <= doorwayHeight && (Math.Abs(dx) <= 2 || Math.Abs(dz) <= 2))
                        {
                            continue;
                        }
                        world.SetVoxel(originX + dx, y, originZ + dz, bark);
                    }
                }
            }
        }

        // 2. Thick cantilevered boughs rising outward, each carrying leaf clusters along its outer half
        int crownBaseRel = (int)(rasterHeight * 0.72f);
        int reach = desc.CanopyRadiusMeters;
        int clusterR = Math.Clamp(reach / 10, 5, 12);
        for (int b = 0; b < BoughCount; b++)
        {
            // Golden-angle spacing so boughs do not stack into a symmetric cross
            float angle = b * 2.39996323f;
            float ca = MathF.Cos(angle);
            float sa = MathF.Sin(angle);
            int boughBaseRel = crownBaseRel + (int)((b % 3) * (rasterHeight - crownBaseRel) * 0.18f);
            int boughThick = Math.Max(2, baseR / 6);
            for (int s = baseR / 2; s <= reach; s++)
            {
                float u = (float)s / reach;
                int bx = originX + (int)(ca * s);
                int bz = originZ + (int)(sa * s);
                int by = surfaceY + boughBaseRel + (int)(s * 0.35f);
                if (by - surfaceY >= rasterHeight + clusterR)
                {
                    break;
                }

                int thick = Math.Max(1, (int)(boughThick * (1.0f - (u * 0.7f))));
                FillSphere(world, bx, by, bz, thick, bark);
                if (u > 0.45f && (s % Math.Max(4, clusterR)) == 0)
                {
                    FillSphere(world, bx, by + (clusterR / 2), bz, clusterR, crownMat);
                }
            }
        }

        // 3. Crown dome capping the trunk
        int topY = surfaceY + rasterHeight;
        FillSphere(world, originX, topY, originZ, Math.Clamp(reach / 3, 12, 40), crownMat);

        return desc;
    }

    /// <summary>Outer trunk radius (m) at <paramref name="relY"/> above the base, including the buttress flare.</summary>
    public static float GetTrunkOuterRadius(in ErdtreeLandmarkDescriptor desc, int relY)
    {
        int baseR = desc.TrunkRadiusMeters;
        float t = Math.Clamp((float)relY / desc.HeightMeters, 0.0f, 1.0f);
        float outerR = MathF.Max(3.0f, baseR * (1.0f - (t * 0.58f)));
        if (relY < 24)
        {
            outerR += ((24 - relY) / 24.0f) * (baseR * 0.65f);
        }
        return outerR;
    }

    private static void FillSphere(VoxelWorld world, int cx, int cy, int cz, int r, Voxel v)
    {
        int rSq = r * r;
        for (int dy = -r; dy <= r; dy++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if ((dx * dx) + (dy * dy) + (dz * dz) <= rSq)
                    {
                        world.SetVoxel(cx + dx, cy + dy, cz + dz, v);
                    }
                }
            }
        }
    }

    private static uint MixHash(ulong seed, int x, int z)
    {
        ulong h = seed;
        h ^= unchecked((ulong)(uint)x) * 0x9E3779B97F4A7C15UL;
        h ^= unchecked((ulong)(uint)z) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
        return (uint)(h ^ (h >> 31));
    }
}
