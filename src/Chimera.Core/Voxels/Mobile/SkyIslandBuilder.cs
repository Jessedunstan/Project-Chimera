using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>
/// Places of the built parts of a sailing island, in the local grid of its <see cref="MobileVoxelPlatform"/>.
/// Local +Z is the bow (the heading); the sail is a plane of constant Z in front of the mast.
/// </summary>
public readonly struct SkyIslandLayout
{
    public int MastX { get; init; }
    public int MastZ { get; init; }
    public int SailX0 { get; init; }
    public int SailX1 { get; init; }
    /// <summary>Lowest sail row (local Y).</summary>
    public int SailBottomY { get; init; }
    /// <summary>Top sail row (local Y). Rows are set from the top down.</summary>
    public int SailTopY { get; init; }
    public int SailZ { get; init; }
    /// <summary>The helm wheel cell (bronze, on an oak post). The Hero puts a hand on it to steer.</summary>
    public int HelmX { get; init; }
    public int HelmY { get; init; }
    public int HelmZ { get; init; }
    /// <summary>Boarding cell: the Hero feet stand at the bottom of this air cell, on the deck soil.</summary>
    public int DeckX { get; init; }
    public int DeckY { get; init; }
    public int DeckZ { get; init; }
    /// <summary>Keel length along the heading, m (the turning rule uses it).</summary>
    public float KeelLengthM { get; init; }

    public int SailWidth => SailX1 - SailX0 + 1;
    public int SailRowCount => SailTopY - SailBottomY + 1;

    public bool IsSailCell(int x, int y, int z) => z == SailZ && x >= SailX0 && x <= SailX1 && y >= SailBottomY && y <= SailTopY;
    public bool IsHelmCell(int x, int y, int z) => x == HelmX && z == HelmZ && (y == HelmY || y == HelmY - 1);
}

/// <summary>
/// Builds a free sailing island: the sky archipelago island rule (<see cref="SkyArchipelagoGenerator"/>) stamped with no
/// hanging roots into a local voxel grid, plus an oak mast, a woven vine sail (furled) and an oak and bronze helm.
/// Deterministic: the same seed and shape give the same grid on every thread.
/// </summary>
public static class SkyIslandBuilder
{
    // Rim noise of the island rule widens the crown to at most 1.18 radius (0.82 + 0.36), plus one voxel.
    private const float RimReachFactor = 1.18f;
    // The crown undulation of the island rule is at most 2.2 m, and a sky tree is at most 6 rows above it.
    private const int CrownReachRows = 3 + SkyArchipelagoGenerator.IslandFringeRows;

    private static readonly Voxel Oak = Voxel.CreateArchitectural(MaterialId.WoodOak);
    private static readonly Voxel Bronze = Voxel.CreateArchitectural(MaterialId.MetalBronze);
    private static readonly Voxel SailCloth = Voxel.CreateArchitectural(MaterialId.FloraVine);

    /// <summary>
    /// Builds the island grid. <paramref name="ruleOrigin"/> is the world point of local (0, 0, 0) where the island rule
    /// was cut (the materials depend on it); the sailer then floats the island at its own magnetic equilibrium.
    /// </summary>
    public static MobileVoxelPlatform Build(
        ulong worldSeed, in SkyIslandShape shape, in SkyIslandSettings settings, in MobilePlatformSettings platformSettings,
        out SkyIslandLayout layout, out Vector3 ruleOrigin)
    {
        float reach = (shape.Radius * RimReachFactor) + 1f;
        int ix0 = (int)MathF.Floor(shape.CenterX - reach), ix1 = (int)MathF.Ceiling(shape.CenterX + reach);
        int iz0 = (int)MathF.Floor(shape.CenterZ - reach), iz1 = (int)MathF.Ceiling(shape.CenterZ + reach);
        int nx = ix1 - ix0 + 1, nz = iz1 - iz0 + 1;

        // Column spans of the island rule: keel bottom and crown top of each world column.
        var lo = new int[nx * nz];
        var hi = new int[nx * nz];
        var has = new bool[nx * nz];
        int keelMin = int.MaxValue, crownMax = int.MinValue;
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                int i = (z * nx) + x;
                if (!SkyArchipelagoGenerator.TryGetIslandColumn(worldSeed, in shape, ix0 + x + 0.5f, iz0 + z + 0.5f, out lo[i], out hi[i], out _)) continue;
                has[i] = true;
                keelMin = Math.Min(keelMin, lo[i]);
                crownMax = Math.Max(crownMax, hi[i]);
            }
        if (keelMin == int.MaxValue)
            throw new ArgumentException("The island shape has no solid column. Give a larger radius.", nameof(shape));

        // Mast at the column nearest the centre that has rock; sail one row in front of it, centred on it.
        int mastWx = (int)MathF.Floor(shape.CenterX), mastWz = (int)MathF.Floor(shape.CenterZ);
        int sailWidth = settings.SailWidth;
        int sailWx0 = mastWx - (sailWidth / 2), sailWx1 = sailWx0 + sailWidth - 1;
        int sailWz = mastWz + 1;
        int underSail = int.MinValue;
        for (int wx = sailWx0; wx <= sailWx1; wx++)
            for (int wz = mastWz; wz <= sailWz; wz++)
            {
                int x = wx - ix0, z = wz - iz0;
                if (x < 0 || x >= nx || z < 0 || z >= nz || !has[(z * nx) + x]) continue;
                underSail = Math.Max(underSail, hi[(z * nx) + x]);
            }
        if (underSail == int.MinValue) underSail = crownMax;
        int sailBottomWy = underSail + 1 + settings.SailHeadroom;
        int sailTopWy = sailBottomWy + settings.SailHeight - 1;
        int mastTopWy = sailTopWy + 1;

        // Grid bounds: the island, the sail (it may be wider than the island) and the tree reach above the crown.
        int gx0 = Math.Min(ix0, sailWx0 - 1), gx1 = Math.Max(ix1, sailWx1 + 1);
        int gy0 = keelMin, gy1 = Math.Max(mastTopWy, crownMax + CrownReachRows);
        int gz0 = iz0, gz1 = iz1;
        var platform = new MobileVoxelPlatform(gx1 - gx0 + 1, gy1 - gy0 + 1, gz1 - gz0 + 1, in platformSettings);
        ruleOrigin = new Vector3(gx0, gy0, gz0);

        // Stamp the island rule (no hanging roots) into world-aligned scratch chunks and copy the solid voxels.
        int cx0 = FloorDiv(ix0 - 1, VoxelChunk.SizeX), cx1 = FloorDiv(ix1 + 1, VoxelChunk.SizeX);
        int cy0 = FloorDiv(keelMin, VoxelChunk.SizeY), cy1 = FloorDiv(crownMax + CrownReachRows, VoxelChunk.SizeY);
        int cz0 = FloorDiv(iz0 - 1, VoxelChunk.SizeZ), cz1 = FloorDiv(iz1 + 1, VoxelChunk.SizeZ);
        for (int cy = cy0; cy <= cy1; cy++)
            for (int cz = cz0; cz <= cz1; cz++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    var scratch = new VoxelChunk(new ChunkCoord(cx, cy, cz));
                    SkyArchipelagoGenerator.StampIsland(scratch, worldSeed, in shape, withHangingRoots: false);
                    for (int y = 0; y < VoxelChunk.SizeY; y++)
                        for (int z = 0; z < VoxelChunk.SizeZ; z++)
                            for (int x = 0; x < VoxelChunk.SizeX; x++)
                            {
                                Voxel v = scratch.GetVoxel(x, y, z);
                                if (!v.IsSolid) continue;
                                platform.SetVoxel((cx * VoxelChunk.SizeX) + x - gx0, (cy * VoxelChunk.SizeY) + y - gy0, (cz * VoxelChunk.SizeZ) + z - gz0, in v);
                            }
                }

        // Clear the sail slab above the crown (sky trees there would tear the sail).
        for (int wx = sailWx0 - 1; wx <= sailWx1 + 1; wx++)
            for (int wz = mastWz; wz <= sailWz; wz++)
                for (int wy = sailBottomWy - settings.SailHeadroom; wy <= gy1; wy++)
                {
                    int x = wx - ix0, z = wz - iz0;
                    bool rock = x >= 0 && x < nx && z >= 0 && z < nz && has[(z * nx) + x] && wy <= hi[(z * nx) + x];
                    if (!rock) platform.SetVoxel(wx - gx0, wy - gy0, wz - gz0, Voxel.Air);
                }

        // Mast: oak from the crown up to the yard above the top sail row.
        int mastBase = ColumnTop(mastWx, mastWz, ix0, iz0, nx, nz, has, hi, underSail) + 1;
        for (int wy = mastBase; wy <= mastTopWy; wy++) platform.SetVoxel(mastWx - gx0, wy - gy0, mastWz - gz0, in Oak);

        // Helm: half a radius aft of the mast, on the nearest rock column; an oak post with a bronze wheel on it.
        int helmWz = (int)MathF.Floor(shape.CenterZ - (0.5f * shape.Radius));
        while (helmWz < mastWz - 1 && !Has(mastWx, helmWz, ix0, iz0, nx, nz, has)) helmWz++;
        int helmFloor = ColumnTop(mastWx, helmWz, ix0, iz0, nx, nz, has, hi, underSail) + 1;
        ClearAbove(platform, mastWx - gx0, helmFloor - gy0, helmWz - gz0, 3);
        platform.SetVoxel(mastWx - gx0, helmFloor - gy0, helmWz - gz0, in Oak);
        platform.SetVoxel(mastWx - gx0, helmFloor + 1 - gy0, helmWz - gz0, in Bronze);

        // Boarding cell: between the helm and the mast, with head room cleared.
        int deckWz = helmWz + Math.Max(1, (mastWz - helmWz) / 2);
        if (deckWz >= mastWz) deckWz = mastWz - 1;
        int deckWx = mastWx;
        if (deckWz <= helmWz) { deckWz = helmWz; deckWx = mastWx + 1; }
        int deckFloor = ColumnTop(deckWx, deckWz, ix0, iz0, nx, nz, has, hi, underSail) + 1;
        ClearAbove(platform, deckWx - gx0, deckFloor - gy0, deckWz - gz0, 3);

        layout = new SkyIslandLayout
        {
            MastX = mastWx - gx0,
            MastZ = mastWz - gz0,
            SailX0 = sailWx0 - gx0,
            SailX1 = sailWx1 - gx0,
            SailBottomY = sailBottomWy - gy0,
            SailTopY = sailTopWy - gy0,
            SailZ = sailWz - gz0,
            HelmX = mastWx - gx0,
            HelmY = helmFloor + 1 - gy0,
            HelmZ = helmWz - gz0,
            DeckX = deckWx - gx0,
            DeckY = deckFloor - gy0,
            DeckZ = deckWz - gz0,
            KeelLengthM = nz,
        };
        return platform;
    }

    /// <summary>Number of sail rows for a sail setting (0 furled, 1 all rows set).</summary>
    public static int SailRowsFor(float sail01, in SkyIslandLayout layout)
        => (int)MathF.Round(Math.Clamp(sail01, 0f, 1f) * layout.SailRowCount);

    /// <summary>Sets the top <paramref name="rows"/> sail rows to woven vine and the rest to air. Returns the cells changed.</summary>
    public static int ApplySailRows(MobileVoxelPlatform platform, in SkyIslandLayout layout, int rows)
    {
        ArgumentNullException.ThrowIfNull(platform);
        int changed = 0;
        for (int i = 0; i < layout.SailRowCount; i++)
        {
            int y = layout.SailTopY - i;
            Voxel v = i < rows ? SailCloth : Voxel.Air;
            for (int x = layout.SailX0; x <= layout.SailX1; x++)
                if (platform.SetVoxel(x, y, layout.SailZ, in v)) changed++;
        }
        return changed;
    }

    private static bool Has(int wx, int wz, int ix0, int iz0, int nx, int nz, bool[] has)
    {
        int x = wx - ix0, z = wz - iz0;
        return x >= 0 && x < nx && z >= 0 && z < nz && has[(z * nx) + x];
    }

    private static int ColumnTop(int wx, int wz, int ix0, int iz0, int nx, int nz, bool[] has, int[] hi, int fallback)
        => Has(wx, wz, ix0, iz0, nx, nz, has) ? hi[((wz - iz0) * nx) + (wx - ix0)] : fallback;

    private static void ClearAbove(MobileVoxelPlatform platform, int x, int y, int z, int rows)
    {
        for (int k = 0; k < rows; k++) platform.SetVoxel(x, y + k, z, Voxel.Air);
    }

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : ((a - b + 1) / b);
}
