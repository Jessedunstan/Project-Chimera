using System;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Economy;

/// <summary>
/// Builds the markets of the NPC economy from the chronicle and the terrain of the seed, and runs them through the pre-play
/// history. Each reign of the chronicle whose capital stands on the ground is a market at its capital, open from the first to
/// the last year of the reign (a realm that falls leaves a dead market). Each realm also has a coast post at the shore nearest
/// to its capital (a share of its people live there). The land around a market gives its goods: water columns give fish and
/// water gear, the tree density of the biome gives timber, soil gives grain, rock gives stone, ore and gems below the surface
/// give metal and gems. Population comes from the century samples of the chronicle.
/// </summary>
public sealed class MarketWorld
{
    private const int G = MarketGoods.Count;

    private readonly int[] _eraOfMarket;     // index into _eras; -1 for the colony depot
    private readonly float[] _populationShare;
    private readonly CivilizationEraSummary[] _eras;
    private readonly CenturyPopulationSample[] _centuries;
    private readonly int _centuriesPerLineage;

    public MarketEconomy Economy { get; }
    public int SpanYears { get; }
    /// <summary>The economy tick at the end of the history: the start of play.</summary>
    public ulong HistoryEndTick => (ulong)SpanYears * ProceduralHistoricalChronicleGenerator.MicroTicksPerYear;
    /// <summary>Real time of the land sampling and the history run, ms.</summary>
    public double BuildMilliseconds { get; private set; }
    public double HistoryMilliseconds { get; private set; }
    public int CoastPostCount { get; private set; }

    private MarketWorld(MarketEconomy economy, int marketCapacity, ProceduralHistoricalChronicleGenerator chronicle)
    {
        Economy = economy;
        _eraOfMarket = new int[marketCapacity];
        _populationShare = new float[marketCapacity];
        _eras = chronicle.Eras.ToArray();
        _centuries = chronicle.CenturyPopulations.ToArray();
        _centuriesPerLineage = chronicle.CenturiesPerLineage;
        SpanYears = chronicle.SpanYears;
    }

    /// <summary>
    /// Builds the markets (closed) of all ground reigns of <paramref name="chronicle"/> and their coast posts, plus one free
    /// slot for the colony depot.
    /// </summary>
    public static MarketWorld Build(
        in MarketEconomySettings settings,
        ProceduralHistoricalChronicleGenerator chronicle,
        GeologicalStratigraphyGenerator terrain,
        ReadOnlySpan<PlotKeepOut> keepOut,
        int plotSize,
        int keepOutMargin,
        int merchantCapacity,
        int plotCapacity,
        int plotMaxCornerRise = 1)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int reigns = 0;
        foreach (ref readonly var e in chronicle.Eras) if (e.Kind == ChronicleEraKind.Reign) reigns++;
        int marketCapacity = (2 * reigns) + 1; // buffer capacity: a capital and a coast post for each reign, and the colony depot
        var plots = new MarketPlotRegistry(plotCapacity, plotSize, terrain.GetSurfaceElevation, terrain.SeaLevelY, keepOut, keepOutMargin, plotMaxCornerRise);
        var world = new MarketWorld(new MarketEconomy(settings, marketCapacity, merchantCapacity, plots), marketCapacity, chronicle);
        Span<float> shares = stackalloc float[G];
        ulong seed = terrain.WorldSeed;
        world.Economy.RouteSeed = seed; // the mage routes
        for (int i = 0; i < world._eras.Length; i++)
        {
            ref readonly var era = ref world._eras[i];
            if (era.Kind != ChronicleEraKind.Reign) continue;
            if (era.CapitalY > terrain.GetSurfaceElevation(era.CapitalX, era.CapitalZ) + 1) continue; // a sky capital: no ground market
            SampleLand(seed, terrain, era.CapitalX, era.CapitalZ, settings.LandSampleRadius, settings.MineSampleDepth, shares);
            int m = world.Economy.AddMarket(MarketKind.RealmCapital, era.CapitalX, era.CapitalY, era.CapitalZ, era.Name, era.LineageId, shares);
            world._eraOfMarket[m] = i;
            world._populationShare[m] = 1f - settings.CoastPostPopulationShare;
            if (settings.CoastPostPopulationShare <= 0f || !TryFindShore(terrain, era.CapitalX, era.CapitalZ, (int)settings.TradeRadius, out int sx, out int sz)) continue;
            SampleLand(seed, terrain, sx, sz, settings.LandSampleRadius, settings.MineSampleDepth, shares);
            int post = world.Economy.AddMarket(MarketKind.CoastPost, sx, terrain.GetSurfaceElevation(sx, sz), sz, era.Name, era.LineageId, shares);
            world._eraOfMarket[post] = i;
            world._populationShare[post] = settings.CoastPostPopulationShare;
            world.CoastPostCount++;
        }
        world.BuildMilliseconds = watch.Elapsed.TotalMilliseconds;
        return world;
    }

    /// <summary>
    /// Runs the economy through the whole chronicle: <see cref="MarketEconomySettings.HistoryStepsPerYear"/> steps per year.
    /// Markets open and close with their reigns; their people follow the century samples.
    /// </summary>
    public void RunHistory()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int steps = Economy.Settings.HistoryStepsPerYear;
        ulong ticksPerYear = ProceduralHistoricalChronicleGenerator.MicroTicksPerYear;
        Economy.Step(0UL);
        for (int year = 1; year <= SpanYears && steps > 0; year++)
        {
            Economy.CurrentYear = year;
            UpdateMarketsForYear(year);
            for (int s = 1; s <= steps; s++) Economy.Step(((ulong)(year - 1) * ticksPerYear) + (ticksPerYear * (ulong)s / (ulong)steps));
        }
        if (steps <= 0)
        {
            Economy.CurrentYear = SpanYears;
            UpdateMarketsForYear(SpanYears); // no history run: the living markets open with their present people
            Economy.Step(HistoryEndTick);
        }
        HistoryMilliseconds = watch.Elapsed.TotalMilliseconds;
    }

    private void UpdateMarketsForYear(int year)
    {
        for (int m = 0; m < Economy.MarketCount; m++)
        {
            int e = _eraOfMarket[m];
            if (e < 0) continue;
            ref readonly var era = ref _eras[e];
            bool reigns = year >= era.StartYear && year <= era.EndYear;
            var market = Economy.Markets[m];
            if (reigns)
            {
                float people = LineagePopulation(era, year) * _populationShare[m];
                if (!market.Alive) Economy.OpenMarket(m, people, year);
                else Economy.SetPopulation(m, people);
            }
            else if (market.Alive)
            {
                Economy.CloseMarket(m, year);
            }
        }
    }

    /// <summary>The people of the realm of <paramref name="era"/> in <paramref name="year"/>: the century samples, linear between them.</summary>
    private float LineagePopulation(in CivilizationEraSummary era, int year)
    {
        int lineage = era.LineageId - 1;
        if (lineage < 0 || _centuriesPerLineage == 0) return era.FoundingPopulation;
        int c0 = year / 100; // the century that ends at or before the year
        float p0 = c0 == 0 ? era.FoundingPopulation : _centuries[(lineage * _centuriesPerLineage) + Math.Min(c0, _centuriesPerLineage) - 1].EndPopulation;
        int c1 = Math.Min(c0 + 1, _centuriesPerLineage);
        float p1 = _centuries[(lineage * _centuriesPerLineage) + c1 - 1].EndPopulation;
        float t = (year - (c0 * 100)) / 100f;
        float people = p0 + ((p1 - p0) * t);
        return Math.Clamp(people, era.FoundingPopulation > 0 ? MathF.Min(era.FoundingPopulation, era.PeakPopulation) : 0f, era.PeakPopulation);
    }

    /// <summary>Founds the colony trade depot at the start of play. Returns the market, or -1 when there is no slot.</summary>
    public int FoundColonyDepot(ulong seed, GeologicalStratigraphyGenerator terrain, int x, int y, int z, float population, FixedString64 name)
    {
        Span<float> shares = stackalloc float[G];
        SampleLand(seed, terrain, x, z, Economy.Settings.LandSampleRadius, Economy.Settings.MineSampleDepth, shares);
        int m = Economy.AddMarket(MarketKind.ColonyDepot, x, y, z, name, 0, shares);
        if (m < 0) return -1;
        _eraOfMarket[m] = -1;
        Economy.OpenMarket(m, population, SpanYears);
        return m;
    }

    /// <summary>
    /// The goods that the land around (<paramref name="x"/>, <paramref name="z"/>) gives: one column for each chunk cell
    /// inside the radius. Water columns: fish and water gear. Land columns: the tree density of the biome is timber, the rest
    /// is grain on a soil top or stone on a rock top. Columns with ore or gems down to the mine depth: metal and gems.
    /// </summary>
    public static void SampleLand(ulong seed, GeologicalStratigraphyGenerator terrain, int x, int z, int radius, int mineDepth, Span<float> shares)
    {
        shares.Clear();
        int step = VoxelChunk.SizeX;
        int cells = Math.Max(0, radius / step);
        for (int i = -cells; i <= cells; i++)
        {
            for (int j = -cells; j <= cells; j++)
            {
                if ((i * i) + (j * j) > cells * cells) continue;
                int cx = x + (i * step), cz = z + (j * step);
                int top = terrain.GetSurfaceElevation(cx, cz);
                if (top < terrain.SeaLevelY)
                {
                    shares[(int)MarketGood.Fish] += 1f;
                    shares[(int)MarketGood.WaterGear] += 1f;
                    continue;
                }
                float trees = Math.Clamp(BiomeRegistry.Get(ContinuousBiomeBlender.GetBiomeAt(seed, cx, cz)).TreeDensity, 0f, 1f);
                shares[(int)MarketGood.Timber] += trees;
                bool soil = MaterialRegistry.GetCategory(terrain.SampleVoxel(cx, top, cz).EffectiveMaterial) == MaterialCategory.Soil;
                shares[(int)(soil ? MarketGood.Grain : MarketGood.Stone)] += 1f - trees;
                bool ore = false, gem = false;
                for (int d = 1; d <= mineDepth && !(ore && gem); d++)
                {
                    var category = MaterialRegistry.GetCategory(terrain.SampleVoxel(cx, top - d, cz).EffectiveMaterial);
                    ore |= category is MaterialCategory.Ore or MaterialCategory.Metal;
                    gem |= category == MaterialCategory.Gem;
                }
                if (ore) shares[(int)MarketGood.Metal] += 1f;
                if (gem) shares[(int)MarketGood.Gems] += 1f;
            }
        }
    }

    /// <summary>The nearest dry column next to a water column (one chunk cell apart), searched in rings of chunk cells.</summary>
    public static bool TryFindShore(GeologicalStratigraphyGenerator terrain, int x, int z, int maxRadius, out int shoreX, out int shoreZ)
    {
        int step = VoxelChunk.SizeX;
        int sea = terrain.SeaLevelY;
        for (int r = 1; r * step <= maxRadius; r++)
        {
            for (int i = -r; i <= r; i++)
            {
                for (int side = 0; side < 4; side++)
                {
                    if (side >= 2 && (i == -r || i == r)) continue;
                    int cx = x + (step * (side switch { 0 => i, 1 => i, 2 => -r, _ => r }));
                    int cz = z + (step * (side switch { 0 => -r, 1 => r, 2 => i, _ => i }));
                    if (terrain.GetSurfaceElevation(cx, cz) < sea) continue;
                    if (terrain.GetSurfaceElevation(cx + step, cz) < sea || terrain.GetSurfaceElevation(cx - step, cz) < sea
                        || terrain.GetSurfaceElevation(cx, cz + step) < sea || terrain.GetSurfaceElevation(cx, cz - step) < sea)
                    {
                        shoreX = cx;
                        shoreZ = cz;
                        return true;
                    }
                }
            }
        }
        shoreX = x;
        shoreZ = z;
        return false;
    }
}
