using System;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Physics;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>
/// Wandering mage merchants and rune stones: the mage count follows the people, the route comes from the seed, the rune
/// stone price follows its stock through the market price rule, and a rune stone set into a Diver Air Bladder makes the
/// breath longer through the breath rule of <see cref="FluidSubmersionState"/>.
/// </summary>
[Collection(PerfTestCollection.Name)] // the TEST SEED history run
public sealed class MageMerchantTests
{
    private const ulong TestSeed = 0x03249654F4F44954UL;
    private const ulong Year = ProceduralHistoricalChronicleGenerator.MicroTicksPerYear;
    private const int Land = 70;

    private readonly ITestOutputHelper _output;

    public MageMerchantTests(ITestOutputHelper output) => _output = output;

    private static MarketEconomySettings Settings => MarketEconomySettings.Default with
    {
        PeoplePerMerchant = 100000f, // no caravans: the cases show the mage alone
        MagePeoplePerMage = 5000f,
    };

    /// <summary>Three linked markets (a triangle inside the trade radius), open with <paramref name="people"/> each.</summary>
    private static MarketEconomy NewEconomy(in MarketEconomySettings settings, ulong routeSeed, float people = 3000f)
    {
        var plots = new MarketPlotRegistry(8, 7, (_, _) => Land, 56, Array.Empty<PlotKeepOut>(), 0);
        var economy = new MarketEconomy(settings, 4, 8, plots) { RouteSeed = routeSeed };
        var shares = new float[MarketGoods.Count];
        shares[(int)MarketGood.Grain] = 1f;
        economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("A"), 1, shares);
        economy.AddMarket(MarketKind.RealmCapital, 600, Land, 0, new FixedString64("B"), 2, shares);
        economy.AddMarket(MarketKind.CoastPost, 300, Land, 500, new FixedString64("C"), 2, shares);
        for (int m = 0; m < 3; m++) economy.OpenMarket(m, people, 1);
        return economy;
    }

    /// <summary>Steps at the play rate (one step each second) for <paramref name="seconds"/>; returns the markets the mage stood at, in order.</summary>
    private static string Walk(MarketEconomy economy, ref ulong tick, int seconds, int mage)
    {
        var path = new System.Text.StringBuilder();
        int last = -1;
        for (int s = 0; s < seconds; s++)
        {
            economy.Step(tick += 60);
            var me = economy.Merchants[mage];
            if (me.Destination < 0 && me.AtMarket != last) { path.Append(me.AtMarket); last = me.AtMarket; }
        }
        return path.ToString();
    }

    [Fact]
    public void MageCount_FollowsThePeople_AndTheMageStartsAtTheLargestMarket()
    {
        var economy = NewEconomy(Settings, routeSeed: 1);
        economy.SetPopulation(1, 4000f); // B is the largest: 3000 + 4000 + 3000 = 10000 people -> 2 mages at 5000 each
        ulong tick = 0;
        economy.Step(tick);
        economy.Step(tick += 60);
        economy.Step(tick += 60);
        Assert.Equal(2, economy.MageCount);
        foreach (var me in economy.Merchants) if (me.Active) Assert.True(me.IsMage && me.HomeMarket == 1 && me.CargoGood == MarketGood.RuneStone);

        economy.SetPopulation(0, 1000f); // 8000 people -> 1 mage: one closes, its coin stays in the economy
        economy.Step(tick += 60);
        Assert.Equal(1, economy.MageCount);
        Assert.Equal(1, economy.MagesClosed);
        Assert.True(Math.Abs(economy.TotalCoin() - economy.TotalMinted) <= 1e-6 * economy.TotalMinted);
    }

    [Fact]
    public void MageRoute_ComesFromTheSeed_SameSeedSameRoute()
    {
        ulong t1 = 0, t2 = 0, t3 = 0;
        var a = NewEconomy(Settings with { MageStaySeconds = 60f }, routeSeed: 7);
        var b = NewEconomy(Settings with { MageStaySeconds = 60f }, routeSeed: 7);
        var c = NewEconomy(Settings with { MageStaySeconds = 60f }, routeSeed: 8);
        foreach (var e in new[] { a, b, c }) e.Step(0);
        a.Step(t1 += 60); b.Step(t2 += 60); c.Step(t3 += 60); // the mage opens
        int mage = Array.FindIndex(a.Merchants.ToArray(), m => m.IsMage);
        Assert.True(mage >= 0);
        const int seconds = 4 * 3600; // about 12 trips of 400 to 600 m at the caravan speed
        string pathA = Walk(a, ref t1, seconds, mage), pathB = Walk(b, ref t2, seconds, mage), pathC = Walk(c, ref t3, seconds, mage);
        _output.WriteLine($"seed 7: {pathA}; seed 7 again: {pathB}; seed 8: {pathC}");
        Assert.Equal(pathA, pathB);
        Assert.NotEqual(pathA, pathC);
        Assert.True(pathA.Length >= 8, $"the mage made only {pathA.Length} stops in {seconds} s");
        Assert.True(a.Merchants[mage].Trips == b.Merchants[mage].Trips);
    }

    [Fact]
    public void RuneStonePrice_FollowsItsStock_MageMarketCheap_OtherMarketsAtTheCeiling()
    {
        var economy = NewEconomy(Settings with { MageStaySeconds = 43200f }, routeSeed: 3); // the mage stays at its first market
        ulong tick = 0;
        economy.Step(tick);
        int player = economy.OpenAccount(0, 5000.0);
        const MarketGood rune = MarketGood.RuneStone;
        float ceiling = economy.PriceCeiling(rune), cost = MarketGoods.UnitCost(rune);
        Assert.Equal(ceiling, economy.Price(0, rune));        // no stone anywhere: rare and dear
        Assert.Equal(0f, economy.ProductionPerYear(0, rune)); // no land makes it

        for (int s = 0; s < 3 * 3600; s++) economy.Step(tick += 60); // three hours: the mage carves and sells where it stays
        int mageMarket = -1, other = -1;
        foreach (var me in economy.Merchants) if (me.Active && me.IsMage) mageMarket = me.AtMarket;
        Assert.True(mageMarket >= 0);
        other = (mageMarket + 1) % 3;
        float stock = economy.Stock(mageMarket, rune), price = economy.Price(mageMarket, rune);
        _output.WriteLine($"cost {cost:F1}, ceiling {ceiling:F1}; mage market {mageMarket} stock {stock:F2} price {price:F1}; market {other} {economy.Price(other, rune):F1}");
        Assert.True(stock >= 1f, $"the mage market holds {stock:F2} stones");
        Assert.True(price < ceiling && price >= economy.PriceFloor(rune) * 0.999f, $"price {price} at the mage market (cost {cost}): lower where a mage sells");
        Assert.Equal(ceiling, economy.Price(other, rune)); // the mage never went there

        // A buyer takes one stone: the stock falls, the price rises, the coin moves to the market.
        double coinBefore = economy.AccountCoin(player), total = economy.TotalCoin();
        int bought = economy.BuyFromMarket(player, mageMarket, rune, 1, out double paid);
        Assert.Equal(1, bought);
        Assert.True(economy.Stock(mageMarket, rune) < stock && economy.Price(mageMarket, rune) > price);
        Assert.Equal(coinBefore - paid, economy.AccountCoin(player), 6);
        Assert.Equal(total, economy.TotalCoin(), 6);

        // The goods ledger holds for the stones too: stock + packs = carved - used - spoiled + bought out.
        double expected = economy.ProducedUnits(rune) - economy.UsedUnits(rune) - economy.SpoiledUnits(rune) + economy.AccountNetUnits(rune);
        Assert.True(Math.Abs(economy.TotalUnits(rune) - expected) <= 1e-3 * Math.Max(1.0, economy.ProducedUnits(rune)), $"{economy.TotalUnits(rune)} stones, ledger {expected}");
    }

    [Fact]
    public void CaravanMerchants_DoNotCarryRuneStones()
    {
        var economy = NewEconomy(Settings with { PeoplePerMerchant = 300f, MageStaySeconds = 43200f }, routeSeed: 3);
        ulong tick = 0;
        economy.Step(tick);
        for (int s = 0; s < 3600; s++) economy.Step(tick += 60);
        foreach (var me in economy.Merchants)
        {
            if (!me.Active || me.IsMage) continue;
            Assert.NotEqual(MarketGood.RuneStone, me.Specialty);
            Assert.True(me.CargoGood != MarketGood.RuneStone || me.CargoUnits == 0f);
        }
    }

    [Fact]
    public void TestSeed_PresentDay_HasALiveMage_WithStonesOnSale()
    {
        var (world, _) = MarketEconomyTests.BuildTestSeedWorld(new GeologicalStratigraphyGenerator(TestSeed));
        world.RunHistory();
        var e = world.Economy;
        e.Step(world.HistoryEndTick + 60); // the first play step
        float people = 0f;
        for (int m = 0; m < e.MarketCount; m++) if (e.Markets[m].Alive) people += e.Markets[m].Population;
        _output.WriteLine($"living people {people:F0}; mages {e.MageCount} (opened {e.MagesOpened}, closed {e.MagesClosed} in history); rune cost {MarketGoods.UnitCost(MarketGood.RuneStone):F1}, ceiling {e.PriceCeiling(MarketGood.RuneStone):F1}");
        int onSale = 0;
        for (int k = 0; k < e.Merchants.Length; k++)
        {
            var me = e.Merchants[k];
            if (!me.Active || !me.IsMage) continue;
            var at = e.Markets[me.AtMarket];
            float stock = e.Stock(me.AtMarket, MarketGood.RuneStone);
            _output.WriteLine($"  mage #{k}: {(me.Destination >= 0 ? "walks from" : "at")} {at.Name} ({at.Kind}, {at.Population:F0} people, alive {at.Alive}) -> {(me.Destination >= 0 ? e.Markets[me.Destination].Name.ToString() : "-")}; pack {me.CargoUnits:F1} stones, coin {me.Coin:F0}, trips {me.Trips}; arrives in {(me.Destination >= 0 ? ((double)me.ArriveTick - (world.HistoryEndTick + 60)) / 60.0 : 0):F0} s; stones there {stock:F2} at {e.Price(me.AtMarket, MarketGood.RuneStone):F1}, need {e.NeedPerYear(me.AtMarket, MarketGood.RuneStone):F1}/yr; water gear {e.Stock(me.AtMarket, MarketGood.WaterGear):F0}");
            if (at.Alive && stock >= 1f && e.Price(me.AtMarket, MarketGood.RuneStone) < e.PriceCeiling(MarketGood.RuneStone)) onSale++;
        }
        Assert.True(e.MageCount >= 1, "no live mage at the present day");
        Assert.True(onSale >= 1, "no mage market has a rune stone on sale below the ceiling");
    }

    // ------------------------------------------------------------------ enchanting

    private static SimItemContainer Bag(params SimItemArchetypeId[] items)
    {
        var bag = new SimItemContainer(1UL, new FixedString64("Backpack"), SimItemContainer.DefaultCapacity);
        foreach (var id in items)
        {
            var item = SimItemOwnershipEngine.CreateInstance(id, quality: SimItemQuality.Standard);
            Assert.True(bag.TryInsertItem(ref item, out _));
        }
        return bag;
    }

    private static int Count(SimItemContainer bag, SimItemArchetypeId id)
    {
        int n = 0;
        for (int i = 0; i < bag.Capacity; i++) if (bag.IsSlotOccupied(i) && bag.GetSlot(i).Archetype == id) n++;
        return n;
    }

    /// <summary>Seconds under water until the breath is gone, through the breath rule of the submersion step.</summary>
    private static float SecondsOfAir(float extraBreaths)
    {
        var state = FluidSubmersionState.CreateDefault();
        state.ApplyBreathingAids(extraBreaths);
        state.BreathRemainingSeconds = state.MaxBreathSeconds; // filled in open air
        var head = new KinematicBodyState { Flags = KinematicCollisionFlags.HeadSubmerged | KinematicCollisionFlags.InFluid };
        int ticks = 0;
        while (!state.IsDrowning && ticks < 60 * 3600)
        {
            state.ApplyBreathingAids(extraBreaths); // each physics step, like the game
            state.Step(in head);
            ticks++;
        }
        return ticks * FluidSubmersionState.FixedDt;
    }

    [Fact]
    public void NoRuneStone_NoEnchant_AndTheBagDoesNotChange()
    {
        var bag = Bag(SimItemArchetypeId.DiverAirBladder);
        Assert.False(RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.DiverAirBladder, out _));
        Assert.Equal(RuneEnchantment.None, bag.GetSlot(0).Enchantment);

        var noTarget = Bag(SimItemArchetypeId.RuneStone);
        Assert.False(RuneEnchanting.TryEnchant(noTarget, SimItemArchetypeId.DiverAirBladder, out _));
        Assert.Equal(1, Count(noTarget, SimItemArchetypeId.RuneStone)); // the stone is not used

        var cannotTake = Bag(SimItemArchetypeId.RuneStone, SimItemArchetypeId.TimberWoodLog);
        Assert.False(RuneEnchanting.TryEnchant(cannotTake, SimItemArchetypeId.TimberWoodLog, out _));
        Assert.Equal(1, Count(cannotTake, SimItemArchetypeId.RuneStone));
    }

    [Fact]
    public void RuneStone_EnchantsTheBladder_AndTheBreathLastsLongerByTheSliderFactor()
    {
        float factor = RuneEnchantSettings.Default.DeepBreathFactor;
        var bag = Bag(SimItemArchetypeId.DiverAirBladder, SimItemArchetypeId.RuneStone);
        float plainBreaths = RuneEnchanting.ExtraBreaths(bag, factor);
        float plainSeconds = SecondsOfAir(plainBreaths);

        Assert.True(RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.DiverAirBladder, out int slot));
        Assert.Equal(RuneEnchantment.DeepBreath, bag.GetSlot(slot).Enchantment);
        Assert.Equal(0, Count(bag, SimItemArchetypeId.RuneStone)); // the stone is used up
        Assert.False(RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.DiverAirBladder, out _)); // one rune for each item

        float enchantedSeconds = SecondsOfAir(RuneEnchanting.ExtraBreaths(bag, factor));
        float bare = SecondsOfAir(0f);
        _output.WriteLine($"no bladder {bare:F2} s, plain bladder {plainSeconds:F2} s, deep-breath bladder {enchantedSeconds:F2} s (factor {factor})");
        Assert.Equal(1f, plainBreaths);
        Assert.Equal(FluidSubmersionState.DefaultMaxBreathSeconds * 2f, plainSeconds, 1);
        // The bonus of the enchanted bladder is the slider factor times the bonus of the plain bladder.
        Assert.Equal(factor * (plainSeconds - bare), enchantedSeconds - bare, 1);
        Assert.True(enchantedSeconds > plainSeconds);
    }

    [Fact]
    public void TheRuneIsPartOfTheItem_SoTheMainThreadCopyOfTheBackpackShowsIt()
    {
        var bag = Bag(SimItemArchetypeId.DiverAirBladder, SimItemArchetypeId.RuneStone);
        var published = new PublishedContainerCopy(bag);
        var view = published.CreateView();
        Assert.True(RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.DiverAirBladder, out int slot));
        published.Publish(bag);
        int version = 0;
        published.CopyToIfChanged(view, ref version);
        Assert.Equal(RuneEnchantment.DeepBreath, view.GetSlot(slot).Enchantment);
        Assert.Equal(1, view.ItemCount);
    }

    [Fact]
    public void Enchant_AndBreathCount_HaveZeroHeapAllocation()
    {
        var bag = Bag(SimItemArchetypeId.DiverAirBladder, SimItemArchetypeId.DiverAirBladder, SimItemArchetypeId.RuneStone);
        RuneEnchanting.ExtraBreaths(bag, 3f); // warm-up
        long before = GC.GetAllocatedBytesForCurrentThread();
        bool done = RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.DiverAirBladder, out _);
        float breaths = 0f;
        for (int i = 0; i < 1000; i++) breaths += RuneEnchanting.ExtraBreaths(bag, 3f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(done);
        Assert.Equal(4000f, breaths); // one plain (1) and one deep-breath (3) bladder
    }
}
