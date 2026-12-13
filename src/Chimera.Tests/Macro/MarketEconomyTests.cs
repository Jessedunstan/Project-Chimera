using System;
using System.Diagnostics;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Settlements;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>
/// NPC market economy: supply-and-demand prices, merchants, arbitrage, conservation of coin and goods, store growth and
/// closure, plots on real terrain, and the 2,000-year run on the TEST SEED.
/// </summary>
[Collection(PerfTestCollection.Name)] // wall-clock budgets: run after the parallel tests
public sealed class MarketEconomyTests
{
    private const ulong TestSeed = 0x03249654F4F44954UL;
    private const ulong Year = ProceduralHistoricalChronicleGenerator.MicroTicksPerYear;
    private const int SeaLevel = 56;
    private const int Land = 70;

    /// <summary>Real-time budget of the 2,000-year market run with the land sampling, ms (generous: shared, loaded build machine).</summary>
    private const double HistoryBudgetMs = 250.0;

    private readonly ITestOutputHelper _output;

    public MarketEconomyTests(ITestOutputHelper output) => _output = output;

    private static float[] Shares(params (MarketGood Good, float Share)[] goods)
    {
        var shares = new float[MarketGoods.Count];
        foreach (var (good, share) in goods) shares[(int)good] = share;
        return shares;
    }

    /// <summary>
    /// The mechanism tests use a small coin scale (1/40 of the game defaults for coin per person and the merchant purse)
    /// so that small towns and a 150 kg pack give clear, fast cases. The TEST SEED tests use the game defaults.
    /// </summary>
    private static MarketEconomySettings SmallScale => MarketEconomySettings.Default with
    {
        ProductionValuePerPerson = 12f, ConsumptionValuePerPerson = 10f, CoinPerPerson = 20f, MerchantStartCapital = 100f,
        TransportCostPerKgKm = 0.05f, MerchantUpkeepPerYear = 20f, PlotPrice = 300f,
    };

    private static MarketEconomySettings NoMerchants => SmallScale with { PeoplePerMerchant = 100000f };

    private static MarketEconomy NewEconomy(in MarketEconomySettings settings, int markets = 4, int merchants = 16, Func<int, int, int>? elevation = null, PlotKeepOut[]? keepOut = null)
    {
        var plots = new MarketPlotRegistry(32, 7, elevation ?? ((_, _) => Land), SeaLevel, keepOut ?? Array.Empty<PlotKeepOut>(), 0);
        return new MarketEconomy(settings, markets, merchants, plots);
    }

    private static void RunYears(MarketEconomy economy, int fromYear, int years, int stepsPerYear = 1, Action? afterStep = null)
    {
        for (int y = fromYear; y < fromYear + years; y++)
        {
            economy.CurrentYear = y;
            for (int s = 1; s <= stepsPerYear; s++)
            {
                economy.Step(((ulong)(y - 1) * Year) + (Year * (ulong)s / (ulong)stepsPerYear)); // year y ends at tick y * Year
                afterStep?.Invoke();
            }
        }
    }

    [Fact]
    public void RareGood_CostsMoreThanCommonGood_RelativeToItsCost()
    {
        var economy = NewEconomy(NoMerchants);
        int m = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Quarry Town"), 1, Shares((MarketGood.Stone, 1f), (MarketGood.Gems, 0.02f)));
        economy.OpenMarket(m, 2000f, 1);
        economy.Step(0);
        RunYears(economy, 1, 30);

        float stoneRatio = economy.Price(m, MarketGood.Stone) / MarketGoods.UnitCost(MarketGood.Stone);
        float gemRatio = economy.Price(m, MarketGood.Gems) / MarketGoods.UnitCost(MarketGood.Gems);
        _output.WriteLine($"stone {economy.Price(m, MarketGood.Stone):F2} (x{stoneRatio:F2} cost, stock {economy.Stock(m, MarketGood.Stone):F0}); gems {economy.Price(m, MarketGood.Gems):F2} (x{gemRatio:F2} cost, stock {economy.Stock(m, MarketGood.Gems):F0})");
        Assert.True(gemRatio > stoneRatio, $"rare gems x{gemRatio:F2} of cost must be above common stone x{stoneRatio:F2}");

        // The same good: dear where it is rare, cheap where it is common.
        int far = economy.AddMarket(MarketKind.RealmCapital, 5000, Land, 0, new FixedString64("Field Town"), 2, Shares((MarketGood.Grain, 1f), (MarketGood.Stone, 0.02f)));
        economy.OpenMarket(far, 2000f, 31);
        RunYears(economy, 31, 30);
        Assert.True(economy.Price(far, MarketGood.Stone) > economy.Price(m, MarketGood.Stone));
    }

    [Fact]
    public void SecondSeller_LowersThePrice_AndABuyerRaisesIt()
    {
        var economy = NewEconomy(NoMerchants);
        int m = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Town"), 1, Shares((MarketGood.Grain, 1f)));
        economy.OpenMarket(m, 1000f, 1);
        int sellerA = economy.OpenAccount(m, 500.0);
        int sellerB = economy.OpenAccount(m, 500.0);

        float p0 = economy.Price(m, MarketGood.Stone);
        Assert.Equal(40, economy.SellToMarket(sellerA, m, MarketGood.Stone, 40, out _));
        float p1 = economy.Price(m, MarketGood.Stone);
        Assert.Equal(40, economy.SellToMarket(sellerB, m, MarketGood.Stone, 40, out _));
        float p2 = economy.Price(m, MarketGood.Stone);
        Assert.Equal(5, economy.BuyFromMarket(sellerA, m, MarketGood.Stone, 5, out _));
        float p3 = economy.Price(m, MarketGood.Stone);
        _output.WriteLine($"stone price: empty {p0:F2}, one seller {p1:F2}, two sellers {p2:F2}, after a buyer {p3:F2}");
        Assert.True(p1 < p0);
        Assert.True(p2 < p1, "a second seller of the same good must lower the price");
        Assert.True(p3 > p2, "a buyer must raise the price");
    }

    [Fact]
    public void MoreMerchants_SellingInto_AMarket_LowerItsPrice()
    {
        float PriceWith(float peoplePerMerchant)
        {
            var settings = SmallScale with { PeoplePerMerchant = peoplePerMerchant };
            var economy = NewEconomy(settings, merchants: 8);
            int quarry = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Quarry"), 1, Shares((MarketGood.Stone, 1f)));
            int fields = economy.AddMarket(MarketKind.RealmCapital, 600, Land, 0, new FixedString64("Fields"), 2, Shares((MarketGood.Grain, 1f)));
            economy.OpenMarket(quarry, 3000f, 1);
            economy.OpenMarket(fields, 3000f, 1);
            economy.Step(0);
            RunYears(economy, 1, 40);
            float sum = 0f;
            RunYears(economy, 41, 20, afterStep: () => sum += economy.Price(fields, MarketGood.Stone));
            int active = 0;
            double coin = 0;
            for (int k = 0; k < economy.Merchants.Length; k++) if (economy.Merchants[k].Active) { active++; coin += economy.Merchants[k].Coin; }
            _output.WriteLine($"people per merchant {peoplePerMerchant}: active {active}, opened {economy.MerchantsOpened}, trades {economy.TradeCount}, merchant coin {coin:F0}, fields stock {economy.Stock(fields, MarketGood.Stone):F1}, need {economy.NeedPerYear(fields, MarketGood.Stone):F1}/yr");
            return sum / 20f; // the mean price of the last 20 years
        }

        float oneMerchant = PriceWith(3000f);  // the quarry supports one merchant
        float twoMerchants = PriceWith(1500f); // the quarry supports two
        _output.WriteLine($"stone at the fields: one merchant {oneMerchant:F2}, two merchants {twoMerchants:F2}");
        Assert.True(twoMerchants < oneMerchant, "two sellers must make stone cheaper than one");
    }

    [Fact]
    public void Arbitrage_NarrowsThePriceGap_ButNotBelowTheCarriageCost()
    {
        (float Gap, float Carriage) Run(bool merchants)
        {
            var settings = SmallScale with { PeoplePerMerchant = merchants ? 3000f : 100000f }; // one merchant at the quarry
            var economy = NewEconomy(settings);
            int quarry = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Quarry"), 1, Shares((MarketGood.Stone, 1f)));
            int fields = economy.AddMarket(MarketKind.RealmCapital, 800, Land, 0, new FixedString64("Fields"), 2, Shares((MarketGood.Grain, 1f)));
            economy.OpenMarket(quarry, 3000f, 1);
            economy.OpenMarket(fields, 2000f, 1); // fewer people than one merchant needs
            float carriage = economy.TransportCostPerUnit(quarry, fields, MarketGood.Stone);
            float gapSum = 0f;
            int samples = 0;
            economy.Step(0);
            RunYears(economy, 1, 60, afterStep: () =>
            {
                // At each decision: the last unit bought still pays its carriage at the prices after the trade.
                foreach (var me in economy.Merchants)
                {
                    if (!me.Active || me.Destination < 0 || me.CargoUnits <= 0f) continue;
                    float after = economy.PriceAt(me.Destination, me.CargoGood, economy.Stock(me.Destination, me.CargoGood) + me.CargoUnits)
                                  - economy.Price(me.AtMarket, me.CargoGood);
                    Assert.True(after >= economy.TransportCostPerUnit(me.AtMarket, me.Destination, me.CargoGood) * 0.999f,
                        $"a trade went below the carriage cost: gap after {after:F4}");
                }
                if (economy.CurrentYear > 40) { gapSum += economy.Price(fields, MarketGood.Stone) - economy.Price(quarry, MarketGood.Stone); samples++; }
            });
            return (gapSum / samples, carriage); // the mean gap of the last 20 years
        }

        var without = Run(merchants: false);
        var with = Run(merchants: true);
        _output.WriteLine($"stone gap fields - quarry: no merchants {without.Gap:F2}, merchants {with.Gap:F2}, carriage {with.Carriage:F2}");
        Assert.True(with.Gap < without.Gap, "merchants must narrow the price gap");
        Assert.True(with.Gap >= with.Carriage * 0.999f, "the mean gap must stay at or above the carriage cost");
    }

    [Fact]
    public void EveryTradeAndStep_ConservesCoinAndGoods()
    {
        var economy = NewEconomy(SmallScale with { PeoplePerMerchant = 300f }, markets: 4, merchants: 64);
        int a = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("A"), 1, Shares((MarketGood.Stone, 1f), (MarketGood.Metal, 0.5f)));
        int b = economy.AddMarket(MarketKind.RealmCapital, 700, Land, 0, new FixedString64("B"), 2, Shares((MarketGood.Grain, 1f), (MarketGood.Timber, 1f)));
        int c = economy.AddMarket(MarketKind.CoastPost, 300, Land, 500, new FixedString64("C"), 2, Shares((MarketGood.Fish, 1f), (MarketGood.WaterGear, 1f)));
        economy.OpenMarket(a, 4000f, 1);
        economy.OpenMarket(b, 3000f, 1);
        economy.OpenMarket(c, 1500f, 1);
        int player = economy.OpenAccount(c, 200.0);

        void AssertLedgers()
        {
            double coin = economy.TotalCoin();
            Assert.True(Math.Abs(coin - economy.TotalMinted) <= 1e-6 * economy.TotalMinted, $"coin {coin} != minted {economy.TotalMinted}");
            for (int g = 0; g < MarketGoods.Count; g++)
            {
                var good = (MarketGood)g;
                double expected = economy.ProducedUnits(good) - economy.UsedUnits(good) - economy.SpoiledUnits(good) + economy.AccountNetUnits(good);
                double have = economy.TotalUnits(good);
                Assert.True(Math.Abs(have - expected) <= 1e-3 * Math.Max(1.0, economy.ProducedUnits(good)), $"{good}: {have} units, ledger {expected}");
            }
            foreach (var me in economy.Merchants) if (me.Active) Assert.True(me.Coin >= -1e-9 && me.CargoUnits >= 0f);
            foreach (var m in economy.Markets) Assert.True(m.Coin >= -1e-9);
        }

        economy.Step(0);
        RunYears(economy, 1, 100, stepsPerYear: 2, afterStep: () =>
        {
            AssertLedgers();
            // A player trade only moves coin and goods between the player and the market.
            double before = economy.TotalCoin();
            economy.SellToMarket(player, c, MarketGood.Fish, 1, out double revenue);
            economy.BuyFromMarket(player, c, MarketGood.Fish, 1, out double paid);
            Assert.Equal(before, economy.TotalCoin(), 6);
            AssertLedgers();
        });
        _output.WriteLine($"trades {economy.TradeCount}, merchants opened {economy.MerchantsOpened}, closed {economy.MerchantsClosed}, minted {economy.TotalMinted:F0}");
        Assert.True(economy.TradeCount > 0);
    }

    [Fact]
    public void RichMerchant_BuysAPlotOnDryFreeLand_AndExpandsItsStore()
    {
        // Water west of x = 0; a ruin zone just east of the market; the first ring of plots is wet or in the ruin.
        Func<int, int, int> elevation = (x, _) => x < 0 ? 40 : Land;
        var ruin = new PlotKeepOut(10, 0, 4, FromYear: 1);
        var settings = SmallScale with { PeoplePerMerchant = 3000f, PlotPrice = 150f, MerchantStartCapital = 100f };
        var economy = NewEconomy(settings, elevation: elevation, keepOut: new[] { ruin });
        int quarry = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Quarry"), 1, Shares((MarketGood.Stone, 1f), (MarketGood.Metal, 1f)));
        int fields = economy.AddMarket(MarketKind.RealmCapital, 600, Land, 0, new FixedString64("Fields"), 2, Shares((MarketGood.Grain, 1f)));
        economy.OpenMarket(quarry, 3000f, 1);
        economy.OpenMarket(fields, 6000f, 1);
        economy.Step(0);
        RunYears(economy, 1, 80);

        int owner = -1;
        for (int k = 0; k < economy.Merchants.Length; k++) if (economy.Merchants[k].Active && economy.Merchants[k].Plots > 0) { owner = k; break; }
        Assert.True(owner >= 0, $"no merchant bought a plot; plots bought {economy.PlotsBought}");
        var me = economy.Merchants[owner];
        Assert.True(me.HasSecondGood && me.SecondGood != me.Specialty, "the expanded store must trade a second good");
        Assert.Equal(settings.MerchantCarryCapacityKg * (1 + me.Plots), economy.CapacityKg(me));
        var plots = economy.Plots;
        for (int i = 0; i < plots.Capacity; i++)
        {
            if (!plots.IsUsed(i)) continue;
            var p = plots.Get(i);
            Assert.True(p.X >= 0 && p.X + plots.PlotSize - 1 >= 0, $"plot at {p.X},{p.Z} is in the water");
            float cx = p.X + ((plots.PlotSize - 1) * 0.5f) - ruin.X, cz = p.Z + ((plots.PlotSize - 1) * 0.5f) - ruin.Z;
            Assert.True(MathF.Sqrt((cx * cx) + (cz * cz)) >= ruin.Radius + (plots.PlotSize * 0.5f), $"plot at {p.X},{p.Z} is on the ruin");
            Assert.True(p.Y > SeaLevel);
        }
        _output.WriteLine($"merchant {owner}: plots {me.Plots}, goods {me.Specialty} + {me.SecondGood}, coin {me.Coin:F0}, profit {me.LifetimeProfit:F0}, trips {me.Trips}");
    }

    [Fact]
    public void MerchantWhoLosesMoney_ClosesAndItsCoinStaysInTheEconomy()
    {
        var settings = SmallScale with { PeoplePerMerchant = 100000f, MerchantUpkeepPerYear = 30f, CloseAfterLossYears = 3f };
        var economy = NewEconomy(settings);
        int m = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Lonely Town"), 1, Shares((MarketGood.Grain, 1f)));
        economy.OpenMarket(m, 1000f, 1);
        int k = economy.OpenMerchant(m, MarketGood.Grain); // no other market: no trade, only upkeep
        Assert.True(k >= 0);
        economy.Step(0);
        RunYears(economy, 1, 2);
        Assert.True(economy.Merchants[k].Active, "two years of loss must not close it yet");
        RunYears(economy, 3, 2);
        Assert.False(economy.Merchants[k].Active, "three years of loss in a row must close it");
        Assert.Equal(1, economy.MerchantsClosed);
        Assert.Equal(economy.TotalMinted, economy.TotalCoin(), 6);
    }

    [Fact]
    public void PlotRegistry_RejectsWaterSteepRuinShelterAndTakenLand()
    {
        Func<int, int, int> elevation = (x, z) => x < 0 ? 40 : (z > 100 ? Land + (x / 2) : Land); // a slope of 1 m in 2 m north of z = 100
        var zones = new[] { new PlotKeepOut(50, 50, 5, 0), new PlotKeepOut(-200, -200, 5, 900) };
        var plots = new MarketPlotRegistry(4, 7, elevation, SeaLevel, zones, 2);
        Assert.False(plots.IsValid(-10, 0, 1), "water");
        Assert.False(plots.IsValid(10, 101, 1), "steep");
        Assert.False(plots.IsValid(48, 48, 1), "keep-out (ruin or shelter)");
        Assert.True(plots.IsValid(10, 10, 1));
        Assert.True(plots.TryClaim(10, 10, 32, 0, 0, 1, out int first));
        var p = plots.Get(first);
        Assert.False(plots.IsValid(p.X + 1, p.Z + 1, 1), "another plot");
        plots.ReleaseAllOf(0);
        Assert.True(plots.IsValid(p.X + 1, p.Z + 1, 1));
    }

    internal static (MarketWorld World, ProceduralHistoricalChronicleGenerator Chronicle) BuildTestSeedWorld(GeologicalStratigraphyGenerator terrain)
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
        var world = MarketWorld.Build(MarketEconomySettings.Default, chronicle, terrain, zones, (2 * ruins.MinHalfSize) + 1, ruins.SiteMargin, merchantCapacity: 256, plotCapacity: 256);
        return (world, chronicle);
    }

    [Fact]
    public void TestSeed_TwoThousandYears_RunInsideBudget_AndEndSane()
    {
        // Warm-up (JIT), then the measured run on a fresh terrain cache like the game start.
        BuildTestSeedWorld(new GeologicalStratigraphyGenerator(TestSeed)).World.RunHistory();
        var terrain = new GeologicalStratigraphyGenerator(TestSeed);
        var watch = Stopwatch.StartNew();
        var (world, chronicle) = BuildTestSeedWorld(terrain);
        double chronicleAndBuild = watch.Elapsed.TotalMilliseconds;
        world.RunHistory();
        watch.Stop();
        var economy = world.Economy;
        _output.WriteLine($"markets {economy.MarketCount} ({world.CoastPostCount} coast posts), land sampling {world.BuildMilliseconds:F1} ms, history run {world.HistoryMilliseconds:F1} ms, total with chronicle {watch.Elapsed.TotalMilliseconds:F1} ms (chronicle + build {chronicleAndBuild:F1} ms)");

        // Invariants (the cobra-effect guard):
        // 1. coin is conserved: the sum of all purses equals the coin minted for new people; no purse is negative;
        Assert.True(Math.Abs(economy.TotalCoin() - economy.TotalMinted) <= 1e-6 * economy.TotalMinted);
        // 2. every price is finite and between the floor and the ceiling of its good; every stock is finite and not negative;
        // 3. the stock of a good is not above what the land made in total (no goods from nothing);
        int alive = 0, dead = 0;
        for (int m = 0; m < economy.MarketCount; m++)
        {
            var market = economy.Markets[m];
            Assert.True(market.Coin >= 0.0 && double.IsFinite(market.Coin));
            if (market.Alive) alive++; else dead++;
            for (int g = 0; g < MarketGoods.Count; g++)
            {
                var good = (MarketGood)g;
                float price = economy.Price(m, good), stock = economy.Stock(m, good);
                Assert.True(float.IsFinite(price) && price >= economy.PriceFloor(good) * 0.999f && price <= economy.PriceCeiling(good) * 1.001f, $"{market.Name} {good} price {price}");
                Assert.True(float.IsFinite(stock) && stock >= 0f && stock <= economy.ProducedUnits(good) + 1f, $"{market.Name} {good} stock {stock}");
            }
        }
        // 4. no collapse: living markets and merchants remain at the end, and realms that fell left dead markets.
        int merchants = 0, richest = -1;
        for (int k = 0; k < economy.Merchants.Length; k++)
        {
            var me = economy.Merchants[k];
            if (!me.Active) continue;
            merchants++;
            Assert.True(me.Coin >= 0.0 && double.IsFinite(me.Coin));
            if (richest < 0 || me.Coin > economy.Merchants[richest].Coin) richest = k;
        }
        Assert.True(alive > 0, "no living market at the end");
        Assert.True(dead > 0, "realms fell, so dead markets must exist");
        Assert.True(merchants > 0, "no merchant at the end");
        Assert.True(economy.TradeCount > 0);

        for (int m = 0; m < economy.MarketCount; m++)
        {
            var r = economy.Markets[m];
            if (!r.Alive && r.ClosedYear < chronicle.SpanYears - 300) continue;
            _output.WriteLine($"  {r.Kind} {r.Name} alive {r.Alive} {r.OpenedYear}-{r.ClosedYear} people {r.Population:F0} coin {r.Coin:F0} | stone {economy.Price(m, MarketGood.Stone):F1} grain {economy.Price(m, MarketGood.Grain):F1} fish {economy.Price(m, MarketGood.Fish):F1} gear {economy.Price(m, MarketGood.WaterGear):F1} gems {economy.Price(m, MarketGood.Gems):F1}");
        }
        var rich = economy.Merchants[richest];
        _output.WriteLine($"merchants active {merchants}, opened {economy.MerchantsOpened}, closed {economy.MerchantsClosed}, plots bought {economy.PlotsBought} (held {economy.Plots.Count}), stores expanded {economy.StoresExpanded}, trades {economy.TradeCount}");
        _output.WriteLine($"richest merchant {richest}: {rich.Specialty}{(rich.HasSecondGood ? "+" + rich.SecondGood : "")} at {economy.Markets[rich.HomeMarket].Name}, coin {rich.Coin:F0}, plots {rich.Plots}, profit {rich.LifetimeProfit:F0}, since year {rich.OpenedYear}");
        Assert.True(world.BuildMilliseconds + world.HistoryMilliseconds < HistoryBudgetMs,
            $"market build {world.BuildMilliseconds:F1} ms + history {world.HistoryMilliseconds:F1} ms is over the {HistoryBudgetMs} ms budget");
    }

    [Fact]
    public void TestSeed_SameSeed_SameEconomy()
    {
        var a = BuildTestSeedWorld(new GeologicalStratigraphyGenerator(TestSeed)).World;
        var b = BuildTestSeedWorld(new GeologicalStratigraphyGenerator(TestSeed)).World;
        a.RunHistory();
        b.RunHistory();
        Assert.Equal(a.Economy.MarketCount, b.Economy.MarketCount);
        Assert.Equal(a.Economy.TradeCount, b.Economy.TradeCount);
        for (int m = 0; m < a.Economy.MarketCount; m++)
        {
            Assert.Equal(a.Economy.Markets[m].Coin, b.Economy.Markets[m].Coin);
            for (int g = 0; g < MarketGoods.Count; g++) Assert.Equal(a.Economy.Stock(m, (MarketGood)g), b.Economy.Stock(m, (MarketGood)g));
        }
    }

    [Fact]
    public void Step_SteadyState_HasZeroHeapAllocation()
    {
        var terrain = new GeologicalStratigraphyGenerator(TestSeed);
        var world = BuildTestSeedWorld(terrain).World;
        world.RunHistory();
        var economy = world.Economy;
        int depot = world.FoundColonyDepot(TestSeed, terrain, 453, 60, -342, 12f, new FixedString64("Colony Depot"));
        Assert.True(depot >= 0);
        ulong tick = world.HistoryEndTick;
        for (int i = 0; i < 200; i++) economy.Step(tick += 60); // warm-up: the play rate (one step each second)

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++) economy.Step(tick += 60);
        for (int i = 0; i < 20; i++) economy.Step(tick += Year); // coarse history steps too
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void PlayStep_IsUnderTwoMilliseconds()
    {
        var terrain = new GeologicalStratigraphyGenerator(TestSeed);
        var world = BuildTestSeedWorld(terrain).World;
        world.RunHistory();
        world.FoundColonyDepot(TestSeed, terrain, 453, 60, -342, 12f, new FixedString64("Colony Depot"));
        ulong tick = world.HistoryEndTick;
        for (int i = 0; i < 100; i++) world.Economy.Step(tick += 60);
        double worst = 0.0;
        var watch = new Stopwatch();
        for (int i = 0; i < 600; i++)
        {
            watch.Restart();
            world.Economy.Step(tick += 60);
            worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds);
        }
        _output.WriteLine($"worst play step of 600: {worst:F3} ms");
        Assert.True(worst < 2.0, $"a play step took {worst:F3} ms (budget 2 ms)");
    }

    /// <summary>
    /// The cause of the flaky economy proof step caravan_merchant_sets_out: a summon finds a merchant only while the new
    /// depot has demand that no merchant answers yet. At the start of play a merchant is free with a load that earns at the
    /// depot; a few seconds later the merchants' own loads are on the way and the summon correctly finds none.
    /// </summary>
    [Fact]
    public void CaravanSummon_EarnsOnlyBeforeTheMerchantsAnswerTheNewDepot()
    {
        var terrain = new GeologicalStratigraphyGenerator(TestSeed);
        var world = BuildTestSeedWorld(terrain).World;
        world.RunHistory();
        var e = world.Economy;
        int depot = world.FoundColonyDepot(TestSeed, terrain, 461, terrain.GetSurfaceElevation(461, -341), -341, 8f, new FixedString64("Colony Trade Depot"));
        ulong tick = world.HistoryEndTick;
        e.Step(tick); // the first play step only sets the clock

        int k = e.SummonCaravan(depot, e.LastTick, seaGoodsOnly: false);
        Assert.True(k >= 0, "at the start of play a free merchant has a load that earns at the new depot");
        Assert.Equal(depot, e.Merchants[k].Destination);
        Assert.True(e.Merchants[k].CargoUnits > 0f);

        for (int s = 0; s < 10; s++) e.Step(tick += 60); // 10 s of play: the merchants send their own loads
        Assert.Equal(-1, e.SummonCaravan(depot, e.LastTick, seaGoodsOnly: false));
    }
}
