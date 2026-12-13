using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Economy;

/// <summary>The sliders of the merchant stores (1117 - 1139).</summary>
public readonly struct MerchantStoreSettings
{
    /// <summary>Side of one store plot, m.</summary>
    public int PlotSize { get; init; }
    /// <summary>The largest height difference of the plot corners, m. The store foundation levels the slope.</summary>
    public int PlotMaxRise { get; init; }
    /// <summary>Clear height of one storey, m (a 2 m door and the sign above it: at least 3).</summary>
    public int StoreyHeight { get; init; }
    /// <summary>The most storeys of a store. A store has one storey for each plot and each storey its merchant bought, up to this.</summary>
    public int MaxFloors { get; init; }
    /// <summary>A merchant with this many plot prices of coin builds in stone, one metre taller.</summary>
    public float RichCoinPlots { get; init; }
    /// <summary>Voxels per second of a store that grows or appears while its chunks are loaded.</summary>
    public float BuildVoxelsPerSecond { get; init; }
    /// <summary>No tree grows this near a store plot, m.</summary>
    public int TreeClearance { get; init; }

    public static MerchantStoreSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static MerchantStoreSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new MerchantStoreSettings
        {
            PlotSize = (int)bank.GetSliderValue(SliderId.MerchantPlotSize),
            PlotMaxRise = (int)bank.GetSliderValue(SliderId.MerchantPlotMaxRise),
            StoreyHeight = (int)bank.GetSliderValue(SliderId.MerchantStoreStoreyHeight),
            MaxFloors = (int)bank.GetSliderValue(SliderId.MerchantStoreMaxFloors),
            RichCoinPlots = bank.GetSliderValue(SliderId.MerchantStoreRichCoinPlots),
            BuildVoxelsPerSecond = bank.GetSliderValue(SliderId.MerchantStoreBuildVoxelsPerSecond),
            TreeClearance = (int)bank.GetSliderValue(SliderId.MerchantStoreTreeClearance),
        };
    }
}

/// <summary>The merchant state that shapes its store: its goods, its wealth (at the last land purchase) and its land.</summary>
public readonly record struct MerchantStoreTraits(MarketGood Trade, bool HasSecondGood, MarketGood SecondGood, bool Rich, int Level)
{
    /// <summary>The traits of a merchant now: <see cref="Level"/> is the number of plots it holds plus the storeys it added (at least 1).</summary>
    public static MerchantStoreTraits Of(in MerchantRecord merchant, float plotPrice, in MerchantStoreSettings settings) =>
        new(merchant.Specialty, merchant.HasSecondGood, merchant.SecondGood, merchant.Coin >= settings.RichCoinPlots * (double)plotPrice, Math.Max(1, merchant.Plots + merchant.Storeys));
}

/// <summary>
/// The voxel plan of one merchant store on its plot. Deterministic from the seed, the plot, the market position and the
/// merchant state; every height comes from the terrain (<c>GetSurfaceElevation</c>) and every size from the sliders.
/// The store stands inside the plot: a levelled foundation (from the ground of each column up to the floor, so no voxel is
/// in the air), walls one metre in from the plot edge with posts at the corners and windows, a door of 2 m on the side that
/// faces the market with a porch step and a sign of the trade goods above it, a counter and a goods shelf inside, one
/// storey for each plot and bought storey of the merchant (up to the slider) with a stair, and a hipped roof whose eaves reach the plot edge.
/// The plan also clears the air of the plot above the floor (old roof, plants). The cells are
/// <see cref="BlueprintBuildStep"/>s in build order (bottom layer first; in a layer: air, then solids) and go into the world
/// through <see cref="BlueprintConstructionSite.ApplyStep"/>, the one rule for writing structure voxels.
/// Fixed buffers: <see cref="Build"/> makes no heap allocation.
/// </summary>
public sealed class MerchantStorePlan
{
    /// <summary>The walls stand this far in from the plot edge: the ring outside them holds the porch and the eaves.</summary>
    public const int WallInset = 1;
    private const int DoorHeight = 2;  // the Hero is about 1.8 m tall: 2 voxels of headroom
    private const int Unset = -1;      // grid cell that is not part of the plan

    private readonly MerchantStoreSettings _s;
    private readonly int _size;
    private readonly int _gridHeight;
    private readonly int[] _grid;      // [(y * size + v) * size + u]: Unset, 0 (air) or a MaterialId
    private readonly int[] _ground;    // [v * size + u]: surface elevation of the column
    private readonly BlueprintBuildStep[] _cells;
    private int _count;
    private int _baseY;
    private int _side;                 // the side of the door: 0 -z, 1 +x, 2 +z, 3 -x

    public MerchantStorePlan(in MerchantStoreSettings settings)
    {
        _s = settings;
        _size = Math.Max((2 * WallInset) + 5, settings.PlotSize); // the smallest store: walls around a 3 x 3 room
        int storey = Math.Max(DoorHeight + 1, settings.StoreyHeight) + 1;
        // Buffer capacity: the foundation (at most the plot side deep), the storeys (rich: one metre taller), the roof layers.
        _gridHeight = _size + (Math.Max(1, settings.MaxFloors) * (storey + 1)) + (_size / 2) + 2;
        _grid = new int[_size * _size * _gridHeight];
        _ground = new int[_size * _size];
        _cells = new BlueprintBuildStep[_grid.Length];
    }

    /// <summary>The cells in build order.</summary>
    public ReadOnlySpan<BlueprintBuildStep> Cells => _cells.AsSpan(0, _count);
    public int Count => _count;
    public bool IsBuilt { get; private set; }
    public MerchantStoreTraits Traits { get; private set; }
    public int Floors { get; private set; }
    public int StoreyHeight { get; private set; }
    public int PlotX { get; private set; }
    public int PlotZ { get; private set; }
    public int PlotSize => _size;
    /// <summary>World Y of the ground floor (the walking surface is FloorY + 1).</summary>
    public int FloorY { get; private set; }
    public int MinY { get; private set; }
    public int MaxY { get; private set; }
    /// <summary>The door column in the front wall, and the outward direction of the door (one unit along x or z).</summary>
    public int DoorX { get; private set; }
    public int DoorZ { get; private set; }
    public int DoorOutX { get; private set; }
    public int DoorOutZ { get; private set; }
    /// <summary>The cell in front of the counter (inside, on the ground floor) where a customer stands.</summary>
    public int CustomerX { get; private set; }
    public int CustomerZ { get; private set; }
    /// <summary>The cell behind the counter (inside, on the ground floor, before the goods wall) where the merchant stands.</summary>
    public int KeeperX { get; private set; }
    public int KeeperZ { get; private set; }
    public int SolidCount { get; private set; }
    public int AirCount { get; private set; }

    /// <summary>True when the column (<paramref name="x"/>, <paramref name="z"/>) is on the plot.</summary>
    public bool ContainsColumn(int x, int z) => IsBuilt && x >= PlotX && x < PlotX + _size && z >= PlotZ && z < PlotZ + _size;

    /// <summary>
    /// Builds the plan of the store on the plot with its corner at (<paramref name="plotX"/>, <paramref name="plotZ"/>).
    /// Returns false (no plan) when the ground under the store drops more than the plot side (a cliff inside the plot).
    /// </summary>
    public bool Build(ulong seed, int plotX, int plotZ, int marketX, int marketZ, in MerchantStoreTraits traits, Func<int, int, int> elevation)
    {
        ArgumentNullException.ThrowIfNull(elevation);
        IsBuilt = false;
        _count = 0;
        int s = _size, w = WallInset;
        PlotX = plotX;
        PlotZ = plotZ;
        Traits = traits;
        bool rich = traits.Rich;
        int h = Math.Max(DoorHeight + 1, _s.StoreyHeight) + (rich ? 1 : 0);
        int interiorDepth = s - (2 * w) - 2;
        if (h + 1 > interiorDepth) h = Math.Max(DoorHeight + 1, interiorDepth - 1); // the stair must fit in the room
        int floors = Math.Clamp(traits.Level, 1, Math.Max(1, _s.MaxFloors));
        if (h + 1 > interiorDepth) floors = 1; // no room for a stair: one storey
        StoreyHeight = h;
        Floors = floors;

        // The door faces the market.
        float cx = plotX + ((s - 1) * 0.5f), cz = plotZ + ((s - 1) * 0.5f);
        float tx = marketX - cx, tz = marketZ - cz;
        _side = MathF.Abs(tx) >= MathF.Abs(tz) ? (tx >= 0f ? 1 : 3) : (tz >= 0f ? 2 : 0);
        ulong hash = SplitMix64(seed ^ ((ulong)(uint)plotX << 32) ^ (uint)plotZ);
        bool stairLeft = (hash & 1UL) == 0UL;
        int windowPhase = (int)((hash >> 1) & 1UL);

        // Ground: the floor is at the highest column of the walls and the porch, so no terrain stands in the room.
        int doorU = s / 2;
        int floorY = int.MinValue, minGround = int.MaxValue;
        for (int v = 0; v < s; v++)
        {
            for (int u = 0; u < s; u++)
            {
                ToWorld(u, v, out int x, out int z);
                int g = elevation(x, z);
                _ground[(v * s) + u] = g;
                bool footprint = (u >= w && u <= s - 1 - w && v >= w && v <= s - 1 - w) || (u == doorU && v == w - 1);
                if (!footprint) continue;
                floorY = Math.Max(floorY, g);
                minGround = Math.Min(minGround, g);
            }
        }
        if (floorY - minGround > s) return false;
        FloorY = floorY;
        _baseY = Math.Min(minGround + 1, floorY);
        int roofY = floorY + (floors * (h + 1));
        int roofLayers = (s + 1) / 2;
        int topY = roofY + roofLayers - 1;
        if (topY - _baseY + 1 > _gridHeight) return false;
        Array.Fill(_grid, Unset, 0, s * s * (topY - _baseY + 1));

        var m = StoreMaterials.For(traits);

        // Foundation and ground floor: each column filled from its ground up to the floor.
        for (int v = w; v <= s - 1 - w; v++)
        {
            for (int u = w; u <= s - 1 - w; u++)
            {
                int g = _ground[(v * s) + u];
                for (int y = g + 1; y < floorY; y++) Set(u, y, v, m.Foundation);
                bool edge = u == w || u == s - 1 - w || v == w || v == s - 1 - w;
                Set(u, floorY, v, edge ? m.Foundation : m.Floor);
            }
        }
        // The porch step in front of the door, at the floor level.
        int porchV = w - 1;
        for (int y = _ground[(porchV * s) + doorU] + 1; y < floorY; y++) Set(doorU, y, porchV, m.Foundation);
        Set(doorU, floorY, porchV, m.Foundation);

        // Clear the air of the whole plot above the floor up to the roof (plants, an old roof, terrain of the yard).
        for (int y = floorY + 1; y < roofY; y++)
        {
            for (int v = 0; v < s; v++)
            {
                for (int u = 0; u < s; u++) Set(u, y, v, 0);
            }
        }

        int firstRow = w + 1, lastRow = s - 2 - w;
        int stairU0 = stairLeft ? w + 1 : s - 2 - w, stairU1 = stairLeft ? s - 2 - w : w + 1;
        for (int f = 0; f < floors; f++)
        {
            int b = floorY + (f * (h + 1));
            // Walls, posts and windows.
            for (int y = b + 1; y <= b + h; y++)
            {
                for (int t = w; t <= s - 1 - w; t++)
                {
                    WallCell(t, w, y, b, f, 0, doorU, windowPhase, h, m);           // front (door) wall
                    WallCell(t, s - 1 - w, y, b, f, 2, doorU, windowPhase, h, m);   // back wall
                    if (t == w || t == s - 1 - w) continue;
                    WallCell(w, t, y, b, f, 3, doorU, windowPhase, h, m);           // side walls
                    WallCell(s - 1 - w, t, y, b, f, 1, doorU, windowPhase, h, m);
                }
            }
            if (f == floors - 1) continue;

            // The floor of the next storey: a beam band on the walls, planks inside.
            int slab = b + h + 1;
            for (int v = w; v <= s - 1 - w; v++)
            {
                for (int u = w; u <= s - 1 - w; u++)
                {
                    bool edge = u == w || u == s - 1 - w || v == w || v == s - 1 - w;
                    Set(u, slab, v, edge ? m.Post : m.Floor);
                }
            }
            // The stair: steps of 1 m along one side wall, each a solid block from the floor; the slab is open above it.
            int su = (f % 2 == 0) ? stairU0 : stairU1;
            for (int step = 1; step <= h + 1; step++)
            {
                int sv = firstRow + step - 1;
                for (int y = b + 1; y <= b + step; y++) Set(su, y, sv, m.Floor);
                if (step == h - 1 || step == h) Set(su, slab, sv, 0); // headroom: 2 m over every step
            }
        }

        // Inside the ground floor: a counter across the room (a gap at the far end for the merchant) and goods on the back wall.
        int counterV = lastRow - 1;
        int gapU = stairLeft ? s - 2 - w : w + 1;
        for (int u = w + 1; u <= s - 2 - w; u++)
        {
            if (u == stairU0 || u == gapU) continue;
            Set(u, floorY + 1, counterV, m.Counter);
        }
        for (int u = w + 1; u <= s - 2 - w; u++)
        {
            bool second = traits.HasSecondGood && u > doorU;
            Set(u, floorY + 2, s - 1 - w, StoreMaterials.GoodsOf(second ? traits.SecondGood : traits.Trade));
        }
        // The sign of the trade above the door (the second good at its ends).
        for (int du = -1; du <= 1; du++)
        {
            Set(doorU + du, floorY + h, w, StoreMaterials.GoodsOf(du != 0 && traits.HasSecondGood ? traits.SecondGood : traits.Trade));
        }

        // Hipped roof: a full slab with eaves to the plot edge, then smaller squares up to the ridge.
        for (int k = 0; k < roofLayers; k++)
        {
            for (int v = k; v <= s - 1 - k; v++)
            {
                for (int u = k; u <= s - 1 - k; u++) Set(u, roofY + k, v, m.Roof);
            }
        }

        // Fixed points for the game: the door, its outward direction, the customer's place before the counter and the merchant's behind it.
        ToWorld(doorU, w, out int dx, out int dz);
        DoorX = dx;
        DoorZ = dz;
        ToWorld(doorU, w - 1, out int ox, out int oz);
        DoorOutX = ox - dx;
        DoorOutZ = oz - dz;
        int customerU = doorU == stairU0 ? doorU + (stairLeft ? 1 : -1) : doorU;
        ToWorld(customerU, counterV - 1, out int qx, out int qz);
        CustomerX = qx;
        CustomerZ = qz;
        ToWorld(customerU, counterV + 1, out int kx, out int kz);
        KeeperX = kx;
        KeeperZ = kz;

        Emit(topY);
        IsBuilt = true;
        return true;
    }

    private void WallCell(int u, int v, int y, int b, int floor, int side, int doorU, int windowPhase, int h, in StoreMaterials m)
    {
        int s = _size, w = WallInset;
        bool corner = (u == w || u == s - 1 - w) && (v == w || v == s - 1 - w);
        if (corner)
        {
            Set(u, y, v, m.Post);
            return;
        }
        int along = side is 0 or 2 ? u : v;
        int level = y - b;
        if (floor == 0 && side == 0 && along == doorU && level <= DoorHeight)
        {
            Set(u, y, v, 0); // the door
            return;
        }
        bool nearDoor = floor == 0 && side == 0 && Math.Abs(along - doorU) <= 1;
        bool window = level == DoorHeight && !nearDoor && ((along + windowPhase) % 2 == 0) && along > w + 0 && along < s - 1 - w;
        if (window && !(floor == 0 && side == 2)) // the ground floor back wall holds the goods shelf
        {
            Set(u, y, v, 0);
            return;
        }
        Set(u, y, v, level == h ? m.Post : m.Wall); // a beam course under the next floor or the roof
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Set(int u, int y, int v, MaterialId material) => Set(u, y, v, (int)material);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Set(int u, int y, int v, int value) => _grid[((((y - _baseY) * _size) + v) * _size) + u] = value;

    /// <summary>The canonical frame has the door on the v = WallInset side; the door side turns it into world columns.</summary>
    private void ToWorld(int u, int v, out int x, out int z)
    {
        int s1 = _size - 1;
        switch (_side)
        {
            case 1: x = PlotX + s1 - v; z = PlotZ + u; break;
            case 2: x = PlotX + s1 - u; z = PlotZ + s1 - v; break;
            case 3: x = PlotX + v; z = PlotZ + s1 - u; break;
            default: x = PlotX + u; z = PlotZ + v; break;
        }
    }

    private void Emit(int topY)
    {
        int s = _size;
        int solids = 0, airs = 0;
        MinY = int.MaxValue;
        MaxY = int.MinValue;
        for (int y = _baseY; y <= topY; y++)
        {
            for (int pass = 0; pass < 2; pass++) // air first, then solids (the layer order of BlueprintLayout)
            {
                for (int v = 0; v < s; v++)
                {
                    for (int u = 0; u < s; u++)
                    {
                        int value = _grid[((((y - _baseY) * s) + v) * s) + u];
                        if (value == Unset || (value == 0) != (pass == 0)) continue;
                        ToWorld(u, v, out int x, out int z);
                        var material = (MaterialId)value;
                        _cells[_count++] = new BlueprintBuildStep(x, y, z, material, BlueprintLayout.ClassifyAction(material));
                        if (value == 0) airs++; else solids++;
                        MinY = Math.Min(MinY, y);
                        MaxY = Math.Max(MaxY, y);
                    }
                }
            }
        }
        SolidCount = solids;
        AirCount = airs;
    }

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}

/// <summary>The materials of a store from its merchant: timber for a poor merchant; stone of its trade and a copper roof for a rich one.</summary>
public readonly record struct StoreMaterials(MaterialId Foundation, MaterialId Floor, MaterialId Wall, MaterialId Post, MaterialId Roof, MaterialId Counter)
{
    public static StoreMaterials For(in MerchantStoreTraits traits) => traits.Rich
        ? new StoreMaterials(MaterialId.RockGranite, MaterialId.WoodOak, RichWallOf(traits.Trade), MaterialId.RockBasalt, MaterialId.MetalCopper, MaterialId.MetalBrass)
        : new StoreMaterials(MaterialId.RockLimestone, MaterialId.WoodOak, MaterialId.WoodPine, MaterialId.WoodOak, MaterialId.WoodRedwood, MaterialId.WoodOak);

    /// <summary>The wall of a rich merchant: a stone that its trade brings.</summary>
    public static MaterialId RichWallOf(MarketGood trade) => trade switch
    {
        MarketGood.Timber => MaterialId.WoodRedwood,
        MarketGood.Stone or MarketGood.Gems => MaterialId.RockMarble,
        MarketGood.Metal => MaterialId.RockGranite,
        MarketGood.Grain => MaterialId.RockSandstone,
        _ => MaterialId.RockLimestone,
    };

    /// <summary>The voxel that shows a good on the sign and the shelf.</summary>
    public static MaterialId GoodsOf(MarketGood good) => good switch
    {
        MarketGood.Grain => MaterialId.FloraCaveWheat,
        MarketGood.Timber => MaterialId.WoodTowerCap,
        MarketGood.Stone => MaterialId.RockSlate,
        MarketGood.Metal => MaterialId.MetalGold,
        MarketGood.Gems => MaterialId.GemAmethyst,
        MarketGood.Fish => MaterialId.GemLapisLazuli,
        _ => MaterialId.MetalBronze,
    };
}
