using System;
using System.Collections.Generic;
using System.Diagnostics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>
/// Merchant stores as real voxels: the store plan (deterministic, inside its plot, a door and headroom, growth that adds
/// voxels and never floats), the registry that follows the economy and builds into a <see cref="VoxelWorld"/>, the economy
/// rules that give the TEST SEED stores at the present day, zero allocation and the history time budget.
/// </summary>
[Collection(PerfTestCollection.Name)] // wall-clock budget and allocation counts: run after the parallel tests
public sealed class MerchantStoreTests
{
    private const ulong TestSeed = 0x03249654F4F44954UL;
    private const int SeaLevel = 56;
    private const int Land = 70;
    private const double HistoryBudgetMs = 250.0; // the same budget as MarketEconomyTests

    private static readonly MerchantStoreSettings Settings = MerchantStoreSettings.Default;
    private readonly ITestOutputHelper _output;

    public MerchantStoreTests(ITestOutputHelper output) => _output = output;

    /// <summary>Uneven ground: 0 to 2 m of noise on a gentle slope.</summary>
    private static int Ground(int x, int z) => Land + (x / 12) + (((x * 7) + (z * 13)) & 3) / 2;

    private static MerchantStoreTraits Traits(int level, bool rich = false) => new(MarketGood.Stone, true, MarketGood.Metal, rich, level);

    private static MerchantStorePlan NewPlan(int level, bool rich = false, int plotX = 40, int plotZ = -20, int marketX = 0, int marketZ = 0)
    {
        var plan = new MerchantStorePlan(Settings);
        Assert.True(plan.Build(TestSeed, plotX, plotZ, marketX, marketZ, Traits(level, rich), Ground));
        return plan;
    }

    private static Dictionary<(int, int, int), MaterialId> CellMap(MerchantStorePlan plan)
    {
        var map = new Dictionary<(int, int, int), MaterialId>();
        foreach (var c in plan.Cells)
        {
            Assert.False(map.ContainsKey((c.X, c.Y, c.Z)), $"cell ({c.X},{c.Y},{c.Z}) is twice in the plan");
            map[(c.X, c.Y, c.Z)] = c.Material;
        }
        return map;
    }

    [Fact]
    public void Plan_SameInputs_SameCells()
    {
        var a = NewPlan(2);
        var b = NewPlan(2);
        Assert.Equal(a.Count, b.Count);
        for (int i = 0; i < a.Count; i++) Assert.Equal(a.Cells[i], b.Cells[i]);
        var other = NewPlan(2, plotX: 49);
        Assert.NotEqual(a.Cells[0].X, other.Cells[0].X);
    }

    [Theory]
    [InlineData(1, false, 0, 0)]
    [InlineData(2, false, 200, 0)]
    [InlineData(3, true, 40, 300)]
    [InlineData(3, true, -300, -20)]
    public void Plan_StaysInsideThePlot_AndHasADoorAndHeadroom(int level, bool rich, int marketX, int marketZ)
    {
        var plan = NewPlan(level, rich, marketX: marketX, marketZ: marketZ);
        var map = CellMap(plan);
        foreach (var c in plan.Cells)
        {
            Assert.InRange(c.X, plan.PlotX, plan.PlotX + plan.PlotSize - 1);
            Assert.InRange(c.Z, plan.PlotZ, plan.PlotZ + plan.PlotSize - 1);
        }

        bool Air(int x, int y, int z) => map.TryGetValue((x, y, z), out var m) && m == MaterialId.None;
        bool Solid(int x, int y, int z) => map.TryGetValue((x, y, z), out var m) && m != MaterialId.None;
        int f = plan.FloorY;

        // The door: 2 m of air in the front wall, a porch step outside it, the floor under it.
        Assert.True(Solid(plan.DoorX, f, plan.DoorZ) && Air(plan.DoorX, f + 1, plan.DoorZ) && Air(plan.DoorX, f + 2, plan.DoorZ), "door");
        int px = plan.DoorX + plan.DoorOutX, pz = plan.DoorZ + plan.DoorOutZ;
        Assert.True(Solid(px, f, pz) && Air(px, f + 1, pz) && Air(px, f + 2, pz), "porch");
        // The wall beside the door is solid (the door is an opening, not a missing wall).
        Assert.True(Solid(plan.DoorX + plan.DoorOutZ, f + 1, plan.DoorZ + plan.DoorOutX), "wall beside the door");

        // The way in: from the door to the customer's place before the counter, a floor and 2 m of headroom.
        int x = plan.DoorX, z = plan.DoorZ, steps = 0;
        while ((x, z) != (plan.CustomerX, plan.CustomerZ) && steps++ < plan.PlotSize)
        {
            x -= plan.DoorOutX;
            z -= plan.DoorOutZ;
            Assert.True(Solid(x, f, z) && Air(x, f + 1, z) && Air(x, f + 2, z), $"no floor or headroom at ({x},{z})");
        }
        Assert.Equal((plan.CustomerX, plan.CustomerZ), (x, z));
        // The counter is one cell further in.
        Assert.True(Solid(x - plan.DoorOutX, f + 1, z - plan.DoorOutZ), "counter before the customer");
        Assert.Equal(Math.Clamp(level, 1, Settings.MaxFloors), plan.Floors);
    }

    [Fact]
    public void Plan_ReadsAsABuilding_ManyMaterialsByWealthAndTrade()
    {
        var poor = new HashSet<MaterialId>();
        foreach (var c in NewPlan(1).Cells) if (c.Material != MaterialId.None) poor.Add(c.Material);
        var rich = new HashSet<MaterialId>();
        foreach (var c in NewPlan(1, rich: true).Cells) if (c.Material != MaterialId.None) rich.Add(c.Material);
        _output.WriteLine($"poor: {string.Join(", ", poor)}; rich: {string.Join(", ", rich)}");
        Assert.True(poor.Count >= 6, $"a poor store has {poor.Count} materials");
        Assert.True(rich.Count >= 6, $"a rich store has {rich.Count} materials");
        Assert.Contains(StoreMaterials.GoodsOf(MarketGood.Stone), poor); // the sign of the trade
        Assert.Contains(StoreMaterials.RichWallOf(MarketGood.Stone), rich);
        Assert.DoesNotContain(StoreMaterials.RichWallOf(MarketGood.Stone), poor);
    }

    [Fact]
    public void Growth_AddsVoxels_AndNoVoxelFloats()
    {
        int previous = 0;
        for (int level = 1; level <= Settings.MaxFloors + 1; level++)
        {
            var plan = NewPlan(level);
            var map = CellMap(plan);
            if (level <= Settings.MaxFloors) Assert.True(plan.SolidCount > previous, $"level {level}: {plan.SolidCount} solids, not more than {previous}");
            else Assert.Equal(previous, plan.SolidCount); // past the most floors the store keeps its size
            previous = plan.SolidCount;

            // Every solid is connected (face to face) through solids to a voxel that stands on the ground.
            var solids = new HashSet<(int X, int Y, int Z)>();
            foreach (var kv in map) if (kv.Value != MaterialId.None) solids.Add(kv.Key);
            var queue = new Queue<(int X, int Y, int Z)>();
            var reached = new HashSet<(int X, int Y, int Z)>();
            foreach (var c in solids)
            {
                if (c.Y <= Ground(c.X, c.Z) + 1 && reached.Add(c)) queue.Enqueue(c);
            }
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var n in new[] { (c.X + 1, c.Y, c.Z), (c.X - 1, c.Y, c.Z), (c.X, c.Y + 1, c.Z), (c.X, c.Y - 1, c.Z), (c.X, c.Y, c.Z + 1), (c.X, c.Y, c.Z - 1) })
                {
                    if (solids.Contains(n) && reached.Add(n)) queue.Enqueue(n);
                }
            }
            Assert.True(reached.Count == solids.Count, $"level {level}: {solids.Count - reached.Count} of {solids.Count} solids float");
            _output.WriteLine($"level {level}: floors {plan.Floors}, {plan.SolidCount} solids, {plan.AirCount} air cells, floor y {plan.FloorY}, top {plan.MaxY}");
        }
    }

    [Fact]
    public void Plan_OverACliff_IsNotBuilt()
    {
        var plan = new MerchantStorePlan(Settings);
        Assert.False(plan.Build(TestSeed, 0, 0, 100, 0, Traits(1), (x, _) => x < 4 ? Land : Land + 40));
    }

    /// <summary>A flat world of real voxels around the market: one ground layer at <see cref="Land"/> in each column.</summary>
    private static VoxelWorld FlatWorld(int minX, int maxX, int minZ, int maxZ)
    {
        var world = new VoxelWorld();
        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                world.SetVoxel(x, Land, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                for (int y = Land + VoxelChunk.SizeY; y <= Land + (3 * VoxelChunk.SizeY); y += VoxelChunk.SizeY)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam)); // makes the chunks up to the roofs
                    world.SetVoxel(x, y, z, Voxel.Air);
                }
            }
        }
        return world;
    }

    [Fact]
    public void Registry_FollowsTheEconomy_StandsInTheWorld_AndGrowsOverTicks()
    {
        var eco = MarketEconomySettings.Default with { PeoplePerMerchant = 100000f };
        var plots = new MarketPlotRegistry(8, Settings.PlotSize, (_, _) => Land, SeaLevel, Array.Empty<PlotKeepOut>(), 0, Settings.PlotMaxRise);
        var economy = new MarketEconomy(eco, 2, 4, plots);
        var shares = new float[MarketGoods.Count];
        shares[(int)MarketGood.Stone] = 1f;
        int m = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Town"), 1, shares);
        economy.OpenMarket(m, 5000f, 1);
        int k = economy.OpenMerchant(m, MarketGood.Stone);
        Assert.True(k >= 0);
        Assert.False(economy.TryBuyPlot(k), "the start capital alone does not pay for a plot");
        GiveCoin(economy, k, (eco.PlotPrice * 2) + eco.MerchantStartCapital);
        Assert.True(economy.TryBuyPlot(k));

        var world = FlatWorld(-48, 48, -48, 48);
        var stores = new MerchantStoreRegistry(plots.Capacity, Settings);
        Assert.Equal(1, stores.Sync(economy, TestSeed, (_, _) => Land, buildInWorld: false));
        int store = -1;
        for (int i = 0; i < stores.Capacity; i++) if (stores.IsActive(i)) store = i;
        var plan = stores.Plan(store);
        stores.ApplyToExistingChunks(world);
        var (solids, airs) = stores.CountInWorld(world, store);
        Assert.Equal(plan.SolidCount, solids);
        Assert.Equal(plan.AirCount, airs);
        Assert.Equal(store, stores.StoreAt(plan.DoorX, plan.DoorZ));
        Assert.Equal(0, stores.Sync(economy, TestSeed, (_, _) => Land, buildInWorld: true)); // nothing changed: nothing to rebuild

        // The merchant buys a second plot: its store grows a storey (built over ticks) and a second store appears.
        int before = plan.SolidCount;
        Assert.True(economy.TryBuyPlot(k));
        Assert.Equal(2, stores.Sync(economy, TestSeed, (_, _) => Land, buildInWorld: true));
        Assert.True(stores.IsUnderConstruction(store));
        Assert.Equal(2, plan.Floors);
        int ticks = 0, budget = (int)MathF.Ceiling(Settings.BuildVoxelsPerSecond / 60f);
        while (stores.IsUnderConstruction(store) && ticks++ < 100000) stores.StepConstruction(world, budget);
        (solids, airs) = stores.CountInWorld(world, store);
        Assert.Equal(plan.SolidCount, solids);
        Assert.Equal(plan.AirCount, airs);
        Assert.True(solids > before, $"the store did not grow: {before} -> {solids} solids");
        Assert.True(ticks > 1, "the growth must take more than one tick");
        Assert.Equal(1, stores.StoresGrown);
        Assert.Equal(2, stores.StoresOpened);
        _output.WriteLine($"store {store}: {before} -> {solids} solid voxels in {ticks} ticks ({budget} voxels per tick)");

        // A store that the player damaged is not rebuilt while nothing changes (the registry builds only new plans).
        var c = plan.Cells[plan.Count - 1];
        world.SetVoxel(c.X, c.Y, c.Z, Voxel.Air);
        Assert.Equal(0, stores.Sync(economy, TestSeed, (_, _) => Land, buildInWorld: true));
        stores.StepConstruction(world, budget);
        Assert.True(world.GetVoxel(c.X, c.Y, c.Z).IsAir);
    }

    /// <summary>Test setup: moves coin from the purse of the merchant's home market to the merchant (the coin is conserved).</summary>
    private static void GiveCoin(MarketEconomy economy, int merchant, double coin)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var merchants = (MerchantRecord[])typeof(MarketEconomy).GetField("_merchants", flags)!.GetValue(economy)!;
        var markets = (MarketRecord[])typeof(MarketEconomy).GetField("_markets", flags)!.GetValue(economy)!;
        Assert.True(markets[merchants[merchant].HomeMarket].Coin >= coin);
        markets[merchants[merchant].HomeMarket].Coin -= coin;
        merchants[merchant].Coin += coin;
    }

    [Fact]
    public void MerchantWhoseHomeFell_LeavesItsPlot_AndBuysOneAtItsNewHome()
    {
        var eco = MarketEconomySettings.Default with { PeoplePerMerchant = 100000f, MerchantUpkeepPerYear = 0f };
        var plots = new MarketPlotRegistry(8, Settings.PlotSize, (_, _) => Land, SeaLevel, Array.Empty<PlotKeepOut>(), 0);
        var economy = new MarketEconomy(eco, 2, 4, plots);
        var shares = new float[MarketGoods.Count];
        shares[(int)MarketGood.Grain] = 1f;
        int a = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Old Town"), 1, shares);
        int b = economy.AddMarket(MarketKind.RealmCapital, 300, Land, 0, new FixedString64("New Town"), 2, shares);
        economy.OpenMarket(a, 5000f, 1);
        economy.OpenMarket(b, 5000f, 1);
        int k = economy.OpenMerchant(a, MarketGood.Grain);
        GiveCoin(economy, k, (eco.PlotPrice * 3) + eco.MerchantStartCapital);
        Assert.True(economy.TryBuyPlot(k));
        Assert.Equal(a, plots.Get(FirstPlot(plots)).Market);

        // The realm of Old Town falls while the merchant is at New Town.
        economy.CurrentYear = 2;
        economy.Step(0);
        MoveMerchant(economy, k, b);
        economy.CloseMarket(a, 2);
        economy.Step(ProceduralHistoricalChronicleGenerator.MicroTicksPerYear);
        var me = economy.Merchants[k];
        Assert.Equal(b, me.HomeMarket);
        Assert.Equal(1, plots.Count);
        Assert.Equal(1, me.Plots);
        Assert.Equal(b, plots.Get(FirstPlot(plots)).Market); // old code: the plot stayed at the dead market
        Assert.Equal(economy.TotalMinted, economy.TotalCoin(), 6);
    }

    [Fact]
    public void MerchantWithNoFreeLand_BuildsAStorey_AndItsStoreGrows()
    {
        // Only one dry plot near the market (water everywhere else): the second growth is a storey on the store.
        Func<int, int, int> island = (x, z) => x >= -9 && x < 0 && z >= -9 && z < 0 ? Land : SeaLevel - 10;
        var eco = MarketEconomySettings.Default with { PeoplePerMerchant = 100000f };
        var plots = new MarketPlotRegistry(8, Settings.PlotSize, island, SeaLevel, Array.Empty<PlotKeepOut>(), 0);
        var economy = new MarketEconomy(eco, 2, 4, plots);
        var shares = new float[MarketGoods.Count];
        shares[(int)MarketGood.Fish] = 1f;
        int m = economy.AddMarket(MarketKind.CoastPost, 0, Land, 0, new FixedString64("Isle"), 1, shares);
        economy.OpenMarket(m, 5000f, 1);
        int k = economy.OpenMerchant(m, MarketGood.Fish);
        GiveCoin(economy, k, (eco.PlotPrice * 2) + eco.MerchantStartCapital);
        double coinBefore = economy.TotalCoin();
        Assert.True(economy.TryGrowStore(k)); // the one plot
        Assert.Equal(1, economy.Merchants[k].Plots);
        var stores = new MerchantStoreRegistry(plots.Capacity, Settings);
        stores.Sync(economy, TestSeed, island, buildInWorld: false);
        int store = FirstPlot(plots);
        int solids = stores.Plan(store).SolidCount;

        Assert.True(economy.TryGrowStore(k)); // no free land: a storey
        var me = economy.Merchants[k];
        Assert.Equal(1, me.Plots);
        Assert.Equal(1, me.Storeys);
        Assert.Equal(1, economy.StoreysBuilt);
        Assert.Equal(eco.MerchantCarryCapacityKg * 3, economy.CapacityKg(me));
        Assert.Equal(coinBefore, economy.TotalCoin(), 6); // the price moved to the market purse
        Assert.Equal(1, stores.Sync(economy, TestSeed, island, buildInWorld: true));
        Assert.Equal(2, stores.Plan(store).Floors);
        Assert.True(stores.Plan(store).SolidCount > solids);
        Assert.False(economy.TryGrowStore(k), "too little coin left for a third growth");
    }

    private static int FirstPlot(MarketPlotRegistry plots)
    {
        for (int i = 0; i < plots.Capacity; i++) if (plots.IsUsed(i)) return i;
        return -1;
    }

    private static void MoveMerchant(MarketEconomy economy, int merchant, int market)
    {
        var field = typeof(MarketEconomy).GetField("_merchants", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var merchants = (MerchantRecord[])field.GetValue(economy)!;
        merchants[merchant].AtMarket = market;
    }

    [Fact]
    public void PlotRegistry_TakesASlopeThatTheFoundationLevels()
    {
        Func<int, int, int> slope = (x, _) => Land + (x / 4); // 2 m over a 9 m plot
        var strict = new MarketPlotRegistry(4, 9, slope, SeaLevel, Array.Empty<PlotKeepOut>(), 0);
        var levelled = new MarketPlotRegistry(4, 9, slope, SeaLevel, Array.Empty<PlotKeepOut>(), 0, maxCornerRise: 2);
        Assert.False(strict.IsValid(0, 0, 1));
        Assert.True(levelled.IsValid(0, 0, 1));
        var steep = new MarketPlotRegistry(4, 9, (x, _) => Land + (x / 2), SeaLevel, Array.Empty<PlotKeepOut>(), 0, maxCornerRise: 2);
        Assert.False(steep.IsValid(0, 0, 1)); // 4 m over the plot: more than the foundation levels
    }

    private static MarketWorld BuildTestSeedWorld(GeologicalStratigraphyGenerator terrain)
    {
        int spireX = (int)((long)(TestSeed % 65UL) - 32L) + 48;
        int spireZ = (int)((long)((TestSeed >> 8) % 65UL) - 32L) - 48;
        Span<GiantRedwoodSite> grove = stackalloc GiantRedwoodSite[1];
        int groves = GiantRedwoodLocator.FindNearestGrove(TestSeed, terrain, 0, 0, maxRadiusChunks: 32, grove);
        var chronicleTerrain = new ChronicleTerrainQuery(terrain.GetSurfaceElevation, terrain.SeaLevelY, groves > 0, grove[0].OriginX, grove[0].OriginZ);
        var chronicle = new ProceduralHistoricalChronicleGenerator();
        using var ledger = new HistoricalLedger(4096);
        chronicle.GenerateWorldHistory(ledger, TestSeed, ChronicleHistorySettings.Default, spireX, terrain.GetSurfaceElevation(spireX, spireZ), spireZ, chronicleTerrain);
        var ruins = HistoricalRuinSettings.Default;
        var zones = new PlotKeepOut[chronicle.RuinSites.Length + 1];
        for (int i = 0; i < chronicle.RuinSites.Length; i++) zones[i] = new PlotKeepOut(chronicle.RuinSites[i].X, chronicle.RuinSites[i].Z, ruins.MaxHalfSize, chronicle.RuinSites[i].FallYear);
        zones[^1] = new PlotKeepOut(453, -342, 0, 0); // the TEST SEED shelter
        return MarketWorld.Build(MarketEconomySettings.Default, chronicle, terrain, zones, Settings.PlotSize, ruins.SiteMargin, merchantCapacity: 256, plotCapacity: 256, Settings.PlotMaxRise);
    }

    [Fact]
    public void TestSeed_HasAStoreAtThePresentDay_ThatStandsWhenItsChunksGenerate_InsideTheHistoryBudget()
    {
        BuildTestSeedWorld(new GeologicalStratigraphyGenerator(TestSeed)).RunHistory(); // warm-up (JIT)
        var terrain = new GeologicalStratigraphyGenerator(TestSeed);
        var world = BuildTestSeedWorld(terrain);
        world.RunHistory();
        var economy = world.Economy;
        var stores = new MerchantStoreRegistry(economy.Plots.Capacity, Settings);
        var watch = Stopwatch.StartNew();
        stores.Sync(economy, TestSeed, terrain.GetSurfaceElevation, buildInWorld: false);
        double syncMs = watch.Elapsed.TotalMilliseconds;
        _output.WriteLine($"build {world.BuildMilliseconds:F1} ms + history {world.HistoryMilliseconds:F1} ms; {economy.AliveMarketCount} living markets; {economy.Plots.Count} plots held; {stores.Count} stores planned in {syncMs:F2} ms");
        Assert.True(world.BuildMilliseconds + world.HistoryMilliseconds < HistoryBudgetMs, $"market build + history {world.BuildMilliseconds + world.HistoryMilliseconds:F1} ms is over {HistoryBudgetMs} ms");
        Assert.True(stores.Count >= 1, $"no store at the present day ({economy.Plots.Count} plots held, {economy.PlotsBought} bought in history)");

        int store = -1;
        for (int i = 0; i < stores.Capacity; i++) if (stores.IsActive(i)) { store = i; break; }
        var plan = stores.Plan(store);
        var owner = economy.Merchants[stores.MerchantOf(store)];
        Assert.True(owner.Active && economy.Markets[owner.HomeMarket].Alive, "a store at the present day belongs to a living merchant of a living market");
        _output.WriteLine($"store {store}: plot ({plan.PlotX},{plan.FloorY},{plan.PlotZ}), merchant {stores.MerchantOf(store)} ({owner.Specialty}, {owner.Coin:F0} coin, {owner.Plots} plots) of {economy.Markets[owner.HomeMarket].Name}, {plan.Floors} floors, {plan.SolidCount} solids");

        // Chunk generation puts the store into the world (the game path for a store that comes into view).
        var voxels = new VoxelWorld();
        stores.AttachTo(voxels);
        var cavern = new DfCavernStratigraphyGenerator(TestSeed);
        var lo = VoxelWorld.WorldToChunk(plan.PlotX, plan.MinY, plan.PlotZ, out _, out _, out _);
        var hi = VoxelWorld.WorldToChunk(plan.PlotX + plan.PlotSize - 1, plan.MaxY, plan.PlotZ + plan.PlotSize - 1, out _, out _, out _);
        for (int cx = lo.X; cx <= hi.X; cx++)
        for (int cy = lo.Y; cy <= hi.Y; cy++)
        for (int cz = lo.Z; cz <= hi.Z; cz++)
        {
            voxels.GenerateSingleChunk(terrain, cavern, new ChunkCoord(cx, cy, cz));
        }
        var (solids, airs) = stores.CountInWorld(voxels, store);
        Assert.Equal(plan.SolidCount, solids);
        Assert.Equal(plan.AirCount, airs);

        // The cost of the store in chunk generation: all its cells applied again (they are in place: no change).
        watch.Restart();
        stores.ApplyToExistingChunks(voxels);
        _output.WriteLine($"applying the {plan.Count} cells of the store again: {watch.Elapsed.TotalMilliseconds:F3} ms");
    }

    [Fact]
    public void SteadyTick_AndPlanRebuild_HaveZeroHeapAllocation()
    {
        var eco = MarketEconomySettings.Default with { PeoplePerMerchant = 100000f };
        var plots = new MarketPlotRegistry(8, Settings.PlotSize, (_, _) => Land, SeaLevel, Array.Empty<PlotKeepOut>(), 0);
        var economy = new MarketEconomy(eco, 2, 4, plots);
        var shares = new float[MarketGoods.Count];
        shares[(int)MarketGood.Stone] = 1f;
        int m = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Town"), 1, shares);
        economy.OpenMarket(m, 5000f, 1);
        int k = economy.OpenMerchant(m, MarketGood.Stone);
        GiveCoin(economy, k, (eco.PlotPrice * 4) + eco.MerchantStartCapital);
        Assert.True(economy.TryBuyPlot(k));
        var world = FlatWorld(-40, 40, -40, 40);
        var stores = new MerchantStoreRegistry(plots.Capacity, Settings);
        Func<int, int, int> ground = (_, _) => Land;
        stores.Sync(economy, TestSeed, ground, buildInWorld: true);
        for (int i = 0; i < 1000; i++) stores.StepConstruction(world, 64); // warm-up: the store is complete
        Assert.False(stores.IsUnderConstruction(FirstPlot(plots)));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            stores.Sync(economy, TestSeed, ground, buildInWorld: true);
            stores.StepConstruction(world, 2);
        }
        long steady = GC.GetAllocatedBytesForCurrentThread() - before;

        before = GC.GetAllocatedBytesForCurrentThread();
        Assert.True(economy.TryBuyPlot(k)); // a growth event: the plans are built again in their fixed buffers
        Assert.True(stores.Sync(economy, TestSeed, ground, buildInWorld: true) > 0);
        long rebuild = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, steady);
        Assert.Equal(0, rebuild);
    }

    [Fact]
    public void StoreMaterials_FollowLocalSiteGeologyAndBiomeFlora_Deterministically()
    {
        var terrain = new GeologicalStratigraphyGenerator(TestSeed);
        var traits = Traits(1, rich: false);

        // Find real world coordinates covering distinct biome wood types and rock outcrops.
        var byWood = new Dictionary<MaterialId, (int X, int Z, BiomeId Biome)>();
        var foundations = new HashSet<MaterialId>();
        var floors = new HashSet<MaterialId>();

        for (int gx = -3200; gx <= 3200; gx += 160)
        {
            for (int gz = -3200; gz <= 3200; gz += 160)
            {
                BiomeId biome = ContinuousBiomeBlender.GetBiomeAt(TestSeed, gx, gz);
                ref readonly var def = ref BiomeRegistry.Get(biome);
                if (MaterialRegistry.IsWood(def.TreeWoodMaterial) && !byWood.ContainsKey(def.TreeWoodMaterial))
                {
                    byWood[def.TreeWoodMaterial] = (gx, gz, biome);
                }

                int sy = terrain.GetSurfaceElevation(gx, gz);
                var mats = StoreMaterials.For(traits, TestSeed, gx, gz, sy, terrain);
                foundations.Add(mats.Foundation);
                floors.Add(mats.Floor);
            }
        }

        _output.WriteLine($"Sampled foundations ({foundations.Count}): {string.Join(", ", foundations)}");
        _output.WriteLine($"Sampled floors ({floors.Count}): {string.Join(", ", floors)}");

        Assert.True(foundations.Count >= 4, $"Expected >= 4 distinct local foundation stones across sites, got {foundations.Count}");
        Assert.True(floors.Count >= 2, $"Expected >= 2 distinct local floor woods across sites, got {floors.Count}");

        // Verify each discovered wood biome produces a plan whose floor/post uses that biome's local timber and matches determinism.
        foreach (var (expectedWood, site) in byWood)
        {
            var planA = new MerchantStorePlan(Settings);
            var planB = new MerchantStorePlan(Settings);
            Func<int, int, int> flatAtSite = (_, _) => terrain.GetSurfaceElevation(site.X, site.Z);
            int plotX = site.X - (Settings.PlotSize / 2);
            int plotZ = site.Z - (Settings.PlotSize / 2);

            Assert.True(planA.Build(TestSeed, plotX, plotZ, site.X + 40, site.Z, traits, flatAtSite, terrain));
            Assert.True(planB.Build(TestSeed, plotX, plotZ, site.X + 40, site.Z, traits, flatAtSite, terrain));

            Assert.Equal(expectedWood, planA.Materials.Floor);
            Assert.Equal(expectedWood, planA.Materials.Post);
            Assert.Equal(planA.Materials, planB.Materials);
            Assert.Equal(planA.Count, planB.Count);
            for (int i = 0; i < planA.Count; i++) Assert.Equal(planA.Cells[i], planB.Cells[i]);

            bool hasFoundation = false, hasFloor = false, hasWall = false, hasRoof = false;
            foreach (var c in planA.Cells)
            {
                if (c.Material == planA.Materials.Foundation) hasFoundation = true;
                if (c.Material == planA.Materials.Floor) hasFloor = true;
                if (c.Material == planA.Materials.Wall) hasWall = true;
                if (c.Material == planA.Materials.Roof) hasRoof = true;
            }
            Assert.True(hasFoundation && hasFloor && hasWall && hasRoof, $"Plan at {site.Biome} missing expected derived materials");
            _output.WriteLine($"Biome {site.Biome} ({site.X},{site.Z}): {planA.Materials}");
        }

        // Verify rich metal/grain merchants also adapt their stone walls to local site geology.
        var richMetalA = StoreMaterials.For(new MerchantStoreTraits(MarketGood.Metal, false, MarketGood.Stone, Rich: true, Level: 1), TestSeed, 0, 0, terrain.GetSurfaceElevation(0, 0), terrain);
        var richMetalB = StoreMaterials.For(new MerchantStoreTraits(MarketGood.Metal, false, MarketGood.Stone, Rich: true, Level: 1), TestSeed, 1280, -960, terrain.GetSurfaceElevation(1280, -960), terrain);
        Assert.NotEqual(MaterialId.None, richMetalA.Wall);
        Assert.NotEqual(MaterialId.None, richMetalB.Wall);
        Assert.NotEqual(richMetalA.Foundation, richMetalA.Post);
        Assert.NotEqual(richMetalB.Foundation, richMetalB.Post);
    }
}
