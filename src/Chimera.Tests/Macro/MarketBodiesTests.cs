using System;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.History;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// The bodies of the market model: a storekeeper behind its counter while it is at home, gone while it travels; a mage at the
/// market where it stays, on the road while it walks (gone from the old market), and at the new market when it arrives.
/// </summary>
public sealed class MarketBodiesTests
{
    private const ulong Seed = 0x03249654F4F44954UL;
    private const int Land = 70;
    private const int SeaLevel = 56;
    private static readonly Func<int, int, int> Feet = (_, _) => Land + 1;
    private static readonly MerchantStoreSettings StoreSettings = MerchantStoreSettings.Default;

    private static MerchantRecord[] MerchantArray(MarketEconomy e) =>
        (MerchantRecord[])typeof(MarketEconomy).GetField("_merchants", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(e)!;

    private static MarketRecord[] MarketArray(MarketEconomy e) =>
        (MarketRecord[])typeof(MarketEconomy).GetField("_markets", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(e)!;

    /// <summary>Two linked towns; a stone merchant of the first owns a built store there.</summary>
    private static (MarketEconomy Economy, MerchantStoreRegistry Stores, int Merchant, int Store) TownWithStore()
    {
        var eco = MarketEconomySettings.Default with { PeoplePerMerchant = 100000f };
        var plots = new MarketPlotRegistry(8, StoreSettings.PlotSize, (_, _) => Land, SeaLevel, Array.Empty<PlotKeepOut>(), 0, StoreSettings.PlotMaxRise);
        var economy = new MarketEconomy(eco, 2, 4, plots);
        var shares = new float[MarketGoods.Count];
        shares[(int)MarketGood.Stone] = 1f;
        int a = economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("Town"), 1, shares);
        int b = economy.AddMarket(MarketKind.RealmCapital, 300, Land, 0, new FixedString64("Other Town"), 2, shares);
        economy.OpenMarket(a, 5000f, 1);
        economy.OpenMarket(b, 5000f, 1);
        int k = economy.OpenMerchant(a, MarketGood.Stone);
        double coin = (eco.PlotPrice * 2) + eco.MerchantStartCapital;
        MarketArray(economy)[a].Coin -= coin; // test set-up: coin moves from the town purse to the merchant (conserved)
        MerchantArray(economy)[k].Coin += coin;
        Assert.True(economy.TryBuyPlot(k));
        var stores = new MerchantStoreRegistry(plots.Capacity, StoreSettings);
        Assert.Equal(1, stores.Sync(economy, Seed, (_, _) => Land, buildInWorld: false));
        int store = -1;
        for (int i = 0; i < stores.Capacity; i++) if (stores.IsActive(i)) store = i;
        return (economy, stores, k, store);
    }

    [Fact]
    public void Storekeeper_StandsBehindTheCounter_WhileAtHome_AndIsGoneOnATrip()
    {
        var (economy, stores, k, store) = TownWithStore();
        Span<MarketBody> bodies = stackalloc MarketBody[8];
        int n = MarketBodies.Collect(economy, stores, 0, Feet, bodies);
        Assert.Equal(1, n);
        var b = bodies[0];
        var plan = stores.Plan(store);
        Assert.Equal(MarketBodyKind.Storekeeper, b.Kind);
        Assert.Equal(k, b.Merchant);
        Assert.Equal(store, b.Store);
        Assert.Equal(stores.MarketOf(store), b.Market); // a trade near the body goes to this market (the in-store rule)
        Assert.Equal(store, stores.StoreAt((int)MathF.Floor(b.X), (int)MathF.Floor(b.Z))); // inside its own store
        Assert.Equal(plan.FloorY + 1, b.Y);
        // Behind the counter: two cells from the customer's place, toward the back of the room (away from the door).
        float dx = b.X - (plan.CustomerX + 0.5f), dz = b.Z - (plan.CustomerZ + 0.5f);
        Assert.Equal(2f, MathF.Sqrt((dx * dx) + (dz * dz)), 3);
        Assert.Equal(-2f, (dx * plan.DoorOutX) + (dz * plan.DoorOutZ), 3);
        // The feet cell and the head cell are air in the plan (not the counter, a wall or a stair).
        foreach (var c in plan.Cells)
        {
            if (c.X == plan.KeeperX && c.Z == plan.KeeperZ && (c.Y == plan.FloorY + 1 || c.Y == plan.FloorY + 2)) Assert.True(c.Material == 0, $"keeper cell y {c.Y} holds {c.Material}");
        }

        MerchantArray(economy)[k].Destination = 1; // the merchant sets out on a trip
        MerchantArray(economy)[k].ArriveTick = 1000UL;
        Assert.Equal(0, MarketBodies.Collect(economy, stores, 0, Feet, bodies));
        MerchantArray(economy)[k].Destination = -1;
        MerchantArray(economy)[k].AtMarket = 1; // at the other town, not at home: the store stays empty
        Assert.Equal(0, MarketBodies.Collect(economy, stores, 0, Feet, bodies));
    }

    [Fact]
    public void Mage_StandsAtItsMarket_WalksTheRoad_AndArrivesAtTheNext()
    {
        var settings = MarketEconomySettings.Default with { PeoplePerMerchant = 100000f, MagePeoplePerMage = 5000f };
        var plots = new MarketPlotRegistry(8, 7, (_, _) => Land, SeaLevel, Array.Empty<PlotKeepOut>(), 0);
        var economy = new MarketEconomy(settings, 4, 8, plots) { RouteSeed = 1 };
        var shares = new float[MarketGoods.Count];
        shares[(int)MarketGood.Grain] = 1f;
        economy.AddMarket(MarketKind.RealmCapital, 0, Land, 0, new FixedString64("A"), 1, shares);
        economy.AddMarket(MarketKind.RealmCapital, 600, Land, 0, new FixedString64("B"), 2, shares);
        economy.AddMarket(MarketKind.CoastPost, 300, Land, 500, new FixedString64("C"), 2, shares);
        for (int m = 0; m < 3; m++) economy.OpenMarket(m, 3000f, 1);
        ulong tick = 0;
        economy.Step(tick);
        economy.Step(tick += 60);
        Span<MarketBody> bodies = stackalloc MarketBody[4];

        Assert.Equal(1, MarketBodies.Collect(economy, null, tick, Feet, bodies));
        var stay = bodies[0];
        int k = stay.Merchant;
        Assert.Equal(MarketBodyKind.Mage, stay.Kind);
        Assert.False(stay.Walking);
        int home = economy.Merchants[k].AtMarket;
        Assert.Equal(home, stay.Market);
        Assert.Equal(economy.Markets[home].X + 0.5f, stay.X);
        Assert.Equal(economy.Markets[home].Z + 0.5f, stay.Z);

        int guard = 0;
        while (economy.Merchants[k].Destination < 0 && guard++ < 100000) economy.Step(tick += 60); // the stay ends
        int to = economy.Merchants[k].Destination;
        for (int s = 0; s < 30; s++) economy.Step(tick += 60);
        Assert.Equal(1, MarketBodies.Collect(economy, null, tick, Feet, bodies));
        var road = bodies[0];
        Assert.True(road.Walking);
        Assert.Equal(to, road.Market);
        var a = economy.Markets[home];
        var c = economy.Markets[to];
        float fromOld = MathF.Sqrt(MathF.Pow(road.X - (a.X + 0.5f), 2) + MathF.Pow(road.Z - (a.Z + 0.5f), 2));
        float toNew = MathF.Sqrt(MathF.Pow(road.X - (c.X + 0.5f), 2) + MathF.Pow(road.Z - (c.Z + 0.5f), 2));
        float trip = economy.DistanceBetween(home, to);
        Assert.InRange(fromOld, 30f * settings.MerchantTravelSpeed * 0.9f, 31f * settings.MerchantTravelSpeed * 1.1f); // gone from the old market: 30 s of walking
        Assert.Equal(trip, fromOld + toNew, 0); // on the straight road

        guard = 0;
        while (economy.Merchants[k].Destination >= 0 && guard++ < 100000) economy.Step(tick += 60);
        Assert.Equal(1, MarketBodies.Collect(economy, null, tick, Feet, bodies));
        Assert.False(bodies[0].Walking);
        Assert.Equal(to, bodies[0].Market);
        Assert.Equal(c.X + 0.5f, bodies[0].X);
    }

    [Fact]
    public void Collect_HasZeroHeapAllocation()
    {
        var (economy, stores, _, _) = TownWithStore();
        var bodies = new MarketBody[8];
        MarketBodies.Collect(economy, stores, 0, Feet, bodies); // warm-up
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) MarketBodies.Collect(economy, stores, (ulong)i, Feet, bodies);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
