using System;

namespace Chimera.Core.Macro.Economy;

/// <summary>
/// The store plots of the merchants on real terrain. A plot is a square of <see cref="PlotSize"/> metres on a grid around
/// its market. A plot is valid only on dry land (all corners above the sea level), buildable (corners at most
/// <see cref="MaxCornerRise"/> metres apart: the store foundation levels that slope), outside every keep-out zone (ruins, the shelter) that exists in the year of the claim, and not on another plot.
/// Fixed capacity; a claim searches the grid rings from the market outward (deterministic order), with no heap allocation.
/// </summary>
public sealed class MarketPlotRegistry
{
    private readonly MarketPlot[] _plots;
    private readonly bool[] _used;
    private readonly PlotKeepOut[] _keepOut;
    private readonly int _keepOutCount;
    private readonly int _keepOutMargin;
    private readonly Func<int, int, int> _elevation;
    private readonly int _seaLevelY;
    private readonly int _maxCornerRise;
    private int _count;
    private const int TerrainCacheSize = 4096; // buffer capacity: remembered terrain tests (the terrain does not change)
    private readonly long[] _terrainKey = new long[TerrainCacheSize];
    private readonly sbyte[] _terrainResult = new sbyte[TerrainCacheSize]; // 0 unknown, 1 dry and standable, -1 not

    /// <param name="capacity">Buffer capacity: the most plots at the same time.</param>
    /// <param name="plotSize">Side of one plot, m (the game uses the smallest building of the world: 2 * RuinMinHalfSize + 1).</param>
    /// <param name="elevation">Surface elevation of a column (the terrain of the seed).</param>
    /// <param name="keepOut">Zones where no plot may lie. Copied.</param>
    /// <param name="keepOutMargin">Distance kept from each zone, m (the game uses RuinSiteMargin).</param>
    /// <param name="maxCornerRise">The largest height difference of the plot corners, m (the game uses MerchantPlotMaxRise).</param>
    public MarketPlotRegistry(int capacity, int plotSize, Func<int, int, int> elevation, int seaLevelY, ReadOnlySpan<PlotKeepOut> keepOut, int keepOutMargin, int maxCornerRise = 1)
    {
        _maxCornerRise = Math.Max(0, maxCornerRise);
        _plots = new MarketPlot[Math.Max(1, capacity)];
        _used = new bool[_plots.Length];
        _keepOut = keepOut.ToArray();
        _keepOutCount = _keepOut.Length;
        _keepOutMargin = Math.Max(0, keepOutMargin);
        _elevation = elevation ?? throw new ArgumentNullException(nameof(elevation));
        _seaLevelY = seaLevelY;
        PlotSize = Math.Max(1, plotSize);
    }

    public int PlotSize { get; }
    public int MaxCornerRise => _maxCornerRise;
    public int Capacity => _plots.Length;

    /// <summary>Number of claimed plots.</summary>
    public int Count => _count;

    public bool IsUsed(int index) => _used[index];
    public ref readonly MarketPlot Get(int index) => ref _plots[index];

    /// <summary>
    /// Claims the first valid plot on the grid rings around (<paramref name="centerX"/>, <paramref name="centerZ"/>) up to
    /// <paramref name="searchRadius"/>. Ring 0 (the market square) is never a plot.
    /// </summary>
    public bool TryClaim(int centerX, int centerZ, int searchRadius, int market, int merchant, int year, out int index)
    {
        index = -1;
        if (_count >= _plots.Length) return false;
        int rings = Math.Max(1, searchRadius / PlotSize);
        for (int r = 1; r <= rings; r++)
        {
            for (int i = -r; i <= r; i++)
            {
                for (int side = 0; side < 4; side++)
                {
                    int gx = side switch { 0 => i, 1 => i, 2 => -r, _ => r };
                    int gz = side switch { 0 => -r, 1 => r, 2 => i, _ => i };
                    if (side >= 2 && (i == -r || i == r)) continue; // the corners are on sides 0 and 1
                    int x = centerX + (gx * PlotSize);
                    int z = centerZ + (gz * PlotSize);
                    if (!IsValid(x, z, year)) continue;
                    for (int k = 0; k < _plots.Length; k++)
                    {
                        if (_used[k]) continue;
                        _plots[k] = new MarketPlot(x, _elevation(x, z), z, market, merchant);
                        _used[k] = true;
                        _count++;
                        index = k;
                        return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>True when a plot with its corner at (<paramref name="x"/>, <paramref name="z"/>) is dry, buildable and free.</summary>
    public bool IsValid(int x, int z, int year)
    {
        // The cheap rules first (taken land, keep-out zones); the terrain samples last.
        int e = PlotSize - 1;
        for (int k = 0, seen = 0; seen < _count; k++)
        {
            if (!_used[k]) continue;
            seen++;
            if (Math.Abs(_plots[k].X - x) < PlotSize && Math.Abs(_plots[k].Z - z) < PlotSize) return false;
        }
        float cx = x + (e * 0.5f), cz = z + (e * 0.5f);
        for (int i = 0; i < _keepOutCount; i++)
        {
            ref readonly var zone = ref _keepOut[i];
            if (zone.FromYear > year) continue;
            float dx = cx - zone.X, dz = cz - zone.Z;
            float reach = zone.Radius + _keepOutMargin + (PlotSize * 0.5f);
            if ((dx * dx) + (dz * dz) < reach * reach) return false;
        }
        long key = ((long)x << 32) ^ (uint)z;
        int slot = (int)((ulong)(key * unchecked((long)0x9E3779B97F4A7C15UL)) >> 52); // 12 bits: TerrainCacheSize
        if (_terrainResult[slot] != 0 && _terrainKey[slot] == key) return _terrainResult[slot] > 0;
        int y00 = _elevation(x, z), y10 = _elevation(x + e, z), y01 = _elevation(x, z + e), y11 = _elevation(x + e, z + e);
        int lo = Math.Min(Math.Min(y00, y10), Math.Min(y01, y11));
        int hi = Math.Max(Math.Max(y00, y10), Math.Max(y01, y11));
        bool dry = lo > _seaLevelY && hi - lo <= _maxCornerRise; // not water or shore; a foundation can level the slope
        _terrainKey[slot] = key;
        _terrainResult[slot] = (sbyte)(dry ? 1 : -1);
        if (!dry) return false;
        return true;
    }

    /// <summary>Frees all plots of a merchant (it closed).</summary>
    public void ReleaseAllOf(int merchant)
    {
        for (int k = 0; k < _plots.Length; k++)
        {
            if (!_used[k] || _plots[k].Merchant != merchant) continue;
            _used[k] = false;
            _count--;
        }
    }
}
