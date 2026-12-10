using System;
using System.Text;
using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Physics;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The NPC market economy in the game: one Core model (<see cref="MarketWorld"/>) for the 2,000-year history before play,
/// the background play and the trade depot. Start-up builds the markets from the chronicle and the terrain and runs the
/// history; the simulation worker steps the model once each second (whether or not the Hero is near); the trade depot is
/// the colony market (its board shows the real prices and stock); the Hero sells and buys real backpack items for coin
/// (<c>/market sell|buy</c>), and a storyteller caravan is a merchant agent of the model with its real cargo.
/// The model is shared by the worker and the main thread under <see cref="_economyLock"/> (steps take well under 2 ms).
/// </summary>
public partial class MainWorld
{
    private const int EconomyMerchantCapacity = 256; // buffer capacity: merchants alive at the same time
    private const int EconomyPlotCapacity = 256;     // buffer capacity: store plots at the same time
    private const int MaxMarketTradeUnits = SimItemContainer.MaxCapacity; // one backpack load

    private readonly object _economyLock = new();
    private MarketWorld? _marketWorld;
    private int _depotMarket = -1;
    private int _heroCoinAccount = -1;
    private string _economySummary = "not built";
    private double _economyStepWorstMs;
    private bool[] _economyInboundToDepot = Array.Empty<bool>();
    private int _economyCaravanArrivals;
    private volatile int _heroAirBladders; // worker counts them in the backpack; the physics step reads it

    private readonly record struct MarketTradeRequest(MarketGood Good, int Units, bool Buy);
    private readonly System.Collections.Concurrent.ConcurrentQueue<MarketTradeRequest> _pendingMarketTrades = new();
    private int _marketTradesDone; // main thread reads it (proof waits)

    /// <summary>Start-up, after the ruins: builds the markets, runs the history and founds the colony depot market.</summary>
    private void InitializeEconomy(int shelterX, int shelterZ)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var settings = MarketEconomySettings.FromBank(_commandLineSliderBank);
        var ruinSettings = HistoricalRuinSettings.Default;
        var sites = _chronicleGenerator.RuinSites;
        var zones = new PlotKeepOut[sites.Length + 1];
        for (int i = 0; i < sites.Length; i++) zones[i] = new PlotKeepOut(sites[i].X, sites[i].Z, ruinSettings.MaxHalfSize, sites[i].FallYear);
        zones[^1] = new PlotKeepOut(shelterX, shelterZ, 0, 0); // the colony land is never a merchant plot
        var world = MarketWorld.Build(settings, _chronicleGenerator, _stratigraphy, zones, (2 * ruinSettings.MinHalfSize) + 1, ruinSettings.SiteMargin,
            EconomyMerchantCapacity, EconomyPlotCapacity);
        world.RunHistory();

        var depot = _tradeDepotState.AnchorPosition;
        int people = (_companionRoster?.Count ?? 0) + 1; // the pledged companions and the Hero
        int market = world.FoundColonyDepot(_config.Seed, _stratigraphy, (int)depot.X, (int)depot.Y, (int)depot.Z, people, new FixedString64("Colony Trade Depot"));
        var economy = world.Economy;
        _heroCoinAccount = market >= 0 ? economy.OpenAccount(market, settings.CoinPerPerson) : -1; // the Hero's own share of the colony coin
        _economyInboundToDepot = new bool[economy.Merchants.Length];
        lock (_economyLock)
        {
            _marketWorld = world;
            _depotMarket = market;
        }
        watch.Stop();
        _economySummary = BuildEconomySummary(world);
        GD.Print($"[Chimera.Economy] Built {economy.MarketCount} markets ({world.CoastPostCount} coast posts) in {world.BuildMilliseconds:F1} ms and ran {world.SpanYears} years ({settings.HistoryStepsPerYear} steps a year) in {world.HistoryMilliseconds:F1} ms; start-up total {watch.Elapsed.TotalMilliseconds:F1} ms.");
        GD.Print($"[Chimera.Economy] History summary: {_economySummary}");
        GD.Print($"[Chimera.Economy] Colony depot market {market} at ({(int)depot.X}, {(int)depot.Z}) for {people} people; Hero coin {(_heroCoinAccount >= 0 ? economy.AccountCoin(_heroCoinAccount) : 0):F0}.");
    }

    /// <summary>Markets alive and dead, the richest merchant, and the price range of 3 goods over the living markets.</summary>
    private static string BuildEconomySummary(MarketWorld world)
    {
        var e = world.Economy;
        int alive = 0, dead = 0, merchants = 0, richest = -1, richestMarket = -1;
        for (int m = 0; m < e.MarketCount; m++)
        {
            if (e.Markets[m].Alive) alive++; else dead++;
            if (richestMarket < 0 || e.Markets[m].Coin > e.Markets[richestMarket].Coin) richestMarket = m;
        }
        for (int k = 0; k < e.Merchants.Length; k++)
        {
            if (!e.Merchants[k].Active) continue;
            merchants++;
            if (richest < 0 || e.Merchants[k].Coin > e.Merchants[richest].Coin) richest = k;
        }
        var text = new StringBuilder();
        text.Append($"{alive} markets alive, {dead} dead (fallen realms); {merchants} merchants active ({e.MerchantsOpened} opened, {e.MerchantsClosed} closed in history); {e.PlotsBought} plots bought ({e.Plots.Count} held), {e.StoresExpanded} stores expanded; {e.TradeCount} trades.");
        if (richestMarket >= 0) text.Append($" Richest market: {e.Markets[richestMarket].Name} ({(e.Markets[richestMarket].Alive ? "alive" : "dead")}, {e.Markets[richestMarket].Coin:F0} coin).");
        if (richest >= 0)
        {
            var r = e.Merchants[richest];
            text.Append($" Richest merchant: #{richest} of {e.Markets[r.HomeMarket].Name}, {r.Specialty}{(r.HasSecondGood ? "+" + r.SecondGood : "")}, {r.Coin:F0} coin, {r.Plots} plots, since year {r.OpenedYear}.");
        }
        foreach (var good in new[] { MarketGood.Grain, MarketGood.Stone, MarketGood.Fish })
        {
            float lo = float.MaxValue, hi = 0f;
            for (int m = 0; m < e.MarketCount; m++)
            {
                if (!e.Markets[m].Alive) continue;
                lo = MathF.Min(lo, e.Price(m, good));
                hi = MathF.Max(hi, e.Price(m, good));
            }
            if (hi > 0f) text.Append($" {good} {lo:F1}-{hi:F1}.");
        }
        return text.ToString();
    }

    /// <summary>Simulation worker, once each second: steps the economy and reports caravans that reach the depot.</summary>
    private void StepEconomyWorker(ulong microTick)
    {
        if (_marketWorld == null) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        lock (_economyLock)
        {
            var economy = _marketWorld.Economy;
            var merchants = economy.Merchants;
            for (int k = 0; k < merchants.Length; k++) _economyInboundToDepot[k] = merchants[k].Active && merchants[k].Destination == _depotMarket;
            economy.Step(_marketWorld.HistoryEndTick + microTick);
            for (int k = 0; k < merchants.Length; k++)
            {
                if (!_economyInboundToDepot[k] || merchants[k].Destination == _depotMarket) continue;
                _economyCaravanArrivals++;
                var me = merchants[k];
                _commandChat?.AddLogMessage($"[color=#ffd54f]🐫 A caravan reached the depot:[/color] merchant #{k} of {economy.Markets[me.HomeMarket].Name} ({me.Specialty}). {DescribeMarketGood(economy, _depotMarket, me.Specialty)}");
                GD.Print($"[Chimera.Economy] Caravan of merchant {k} ({me.Specialty}) from {economy.Markets[me.HomeMarket].Name} reached the depot at tick {microTick}; depot stock {me.Specialty} {economy.Stock(_depotMarket, me.Specialty):F1}, price {economy.Price(_depotMarket, me.Specialty):F1}.");
            }
        }
        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (ms > _economyStepWorstMs) _economyStepWorstMs = ms;
        CountHeroAirBladders();
    }

    /// <summary>Simulation worker: the Hero carries one more lungful of air for each air bladder in the backpack.</summary>
    private void CountHeroAirBladders()
    {
        if (_heroBackpack == null) return;
        int n = 0;
        for (int i = 0; i < _heroBackpack.Capacity; i++)
        {
            if (_heroBackpack.IsSlotOccupied(i) && _heroBackpack.GetSlot(i).Archetype == SimItemArchetypeId.DiverAirBladder) n++;
        }
        _heroAirBladders = n;
    }

    /// <summary>Physics step, before the submersion step: an air bladder holds one more full breath.</summary>
    private void ApplyHeroBreathingAids()
    {
        _heroSubmersion.MaxBreathSeconds = FluidSubmersionState.DefaultMaxBreathSeconds * (1 + _heroAirBladders);
        _heroSubmersion.BreathRemainingSeconds = MathF.Min(_heroSubmersion.BreathRemainingSeconds, _heroSubmersion.MaxBreathSeconds);
    }

    /// <summary>Simulation worker: the Hero's market trades at the depot move real backpack items and coin.</summary>
    private void StepHeroMarketTrades()
    {
        while (_pendingMarketTrades.TryDequeue(out var request))
        {
            if (_marketWorld == null || _depotMarket < 0 || _heroBackpack == null) continue;
            if (request.Buy) BuyForHero(request); else SellForHero(request);
            System.Threading.Interlocked.Increment(ref _marketTradesDone);
        }
    }

    private void SellForHero(MarketTradeRequest request)
    {
        var archetype = MarketGoods.ArchetypeOf(request.Good);
        int taken = 0;
        while (taken < request.Units && _heroBackpack!.TryExtractFirstOf(archetype, out _)) taken++;
        if (taken == 0)
        {
            _commandChat?.AddLogMessage($"[color=#ffcc80]⚖ Market:[/color] Your backpack holds no {request.Good} ({archetype}).");
            return;
        }
        int sold;
        double revenue;
        float before, after;
        lock (_economyLock)
        {
            var e = _marketWorld!.Economy;
            before = e.Price(_depotMarket, request.Good);
            sold = e.SellToMarket(_heroCoinAccount, _depotMarket, request.Good, taken, out revenue);
            after = e.Price(_depotMarket, request.Good);
        }
        for (int i = sold; i < taken; i++)
        {
            var back = SimItemOwnershipEngine.CreateInstance(archetype, quality: SimItemQuality.Standard); // the depot had no coin for these
            _heroBackpack!.TryInsertItem(ref back, out _);
        }
        string line = $"Sold {sold} {request.Good} for {revenue:F1} coin. Price {before:F1} -> {after:F1}. Your coin {HeroCoin():F1}.{(sold < taken ? $" The depot had no coin for {taken - sold}: they stay in your backpack." : "")}";
        _commandChat?.AddLogMessage($"[color=#81c784]⚖ Market:[/color] {line}");
        GD.Print($"[Chimera.Economy] Hero sale: {line}");
    }

    private void BuyForHero(MarketTradeRequest request)
    {
        var archetype = MarketGoods.ArchetypeOf(request.Good);
        float massKg = SimItemArchetypeRegistry.GetDefinition(archetype).BaseMassKg;
        int room = Math.Min(_heroBackpack!.Capacity - _heroBackpack.ItemCount, (int)((_heroBackpack.MaxWeightCapacityKg - _heroBackpack.TotalMassKg) / MathF.Max(0.01f, massKg)));
        int wanted = Math.Min(request.Units, Math.Max(0, room));
        int bought = 0;
        double cost = 0.0;
        float before, after;
        lock (_economyLock)
        {
            var e = _marketWorld!.Economy;
            before = e.Price(_depotMarket, request.Good);
            if (wanted > 0) bought = e.BuyFromMarket(_heroCoinAccount, _depotMarket, request.Good, wanted, out cost);
            after = e.Price(_depotMarket, request.Good);
        }
        for (int i = 0; i < bought; i++)
        {
            var item = SimItemOwnershipEngine.CreateInstance(archetype, quality: SimItemQuality.Standard);
            _heroBackpack.TryInsertItem(ref item, out _); // room was checked above
        }
        string why = bought == request.Units ? "" : wanted < request.Units ? " Your backpack has no room for more." : " The depot has no more stock, or you have too little coin.";
        string line = $"Bought {bought} {request.Good} for {cost:F1} coin. Price {before:F1} -> {after:F1}. Your coin {HeroCoin():F1}.{why}";
        _commandChat?.AddLogMessage($"[color=#81c784]⚖ Market:[/color] {line}");
        GD.Print($"[Chimera.Economy] Hero purchase: {line}");
        CountHeroAirBladders();
    }

    private double HeroCoin()
    {
        lock (_economyLock) return _marketWorld != null && _heroCoinAccount >= 0 ? _marketWorld.Economy.AccountCoin(_heroCoinAccount) : 0.0;
    }

    private static string DescribeMarketGood(MarketEconomy e, int m, MarketGood good)
    {
        float price = e.Price(m, good), average = e.PriceAverage(m, good);
        string trend = price > average * 1.02f ? "▲" : price < average * 0.98f ? "▼" : "▬";
        return $"{good} {price:F1} {trend} (stock {e.Stock(m, good):F0}, cost {MarketGoods.UnitCost(good):F0})";
    }

    /// <summary>The board of one market: prices, trend and stock of each good (the trade depot shows it).</summary>
    private string MarketBoard(int m)
    {
        lock (_economyLock)
        {
            if (_marketWorld == null || m < 0) return "No market.";
            var e = _marketWorld.Economy;
            var r = e.Markets[m];
            var hero = _cameraController?.HeroPosition ?? Vector3.Zero;
            float d = new Vector2(r.X - hero.X, r.Z - hero.Z).Length();
            var text = new StringBuilder($"[b]{r.Name}[/b] ({r.Kind}, {(r.Alive ? "open" : $"dead since year {r.ClosedYear}")}, {d:F0} m away, {r.Population:F0} people, {r.Coin:F0} coin):");
            for (int g = 0; g < MarketGoods.Count; g++) text.Append(' ').Append(DescribeMarketGood(e, m, (MarketGood)g)).Append(';');
            if (_heroCoinAccount >= 0) text.Append($" Your coin {e.AccountCoin(_heroCoinAccount):F1}.");
            return text.ToString();
        }
    }

    /// <summary>The trade depot (right click): the board of the colony market.</summary>
    private void ShowDepotMarketBoard() =>
        _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Market board:[/color] {MarketBoard(_depotMarket)} Sell or buy: /market sell|buy <good> [count].");

    /// <summary>/market [all | sell &lt;good&gt; [n] | buy &lt;good&gt; [n] | caravan [sea]].</summary>
    private void HandleMarketCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "";
        if (_marketWorld == null)
        {
            _commandChat?.AddLogMessage("[color=#ff5252]⚖ Market:[/color] The economy is not built.");
            return;
        }
        switch (sub)
        {
            case "all":
            {
                var text = new StringBuilder();
                int dead = 0;
                lock (_economyLock)
                {
                    var e = _marketWorld.Economy;
                    var hero = _cameraController?.HeroPosition ?? Vector3.Zero;
                    for (int m = 0; m < e.MarketCount; m++)
                    {
                        var r = e.Markets[m];
                        if (!r.Alive) { dead++; continue; }
                        float d = new Vector2(r.X - hero.X, r.Z - hero.Z).Length();
                        text.Append($"\n  {r.Name} ({r.Kind}) {d:F0} m, {r.Population:F0} people, {r.Coin:F0} coin; {DescribeMarketGood(e, m, MarketGood.Grain)}, {DescribeMarketGood(e, m, MarketGood.Fish)}");
                    }
                }
                _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Known markets:[/color]{text}\n  {dead} dead markets of fallen realms. History: {_economySummary}");
                return;
            }
            case "sell":
            case "buy":
            {
                if (parts.Length < 3 || !MarketGoods.TryParse(parts[2], out var good))
                {
                    _commandChat?.AddLogMessage($"[color=#ffcc80]⚖ Market:[/color] Name a good: {string.Join(", ", Enum.GetNames<MarketGood>())}.");
                    return;
                }
                int units = parts.Length >= 4 && int.TryParse(parts[3], out int n) ? Math.Clamp(n, 1, MaxMarketTradeUnits) : 1;
                _pendingMarketTrades.Enqueue(new MarketTradeRequest(good, units, sub == "buy"));
                return;
            }
            case "caravan":
            {
                bool sea = parts.Length >= 3 && parts[2].Equals("sea", StringComparison.OrdinalIgnoreCase);
                _commandChat?.AddLogMessage($"[color=#ffd54f]🐫 Caravan:[/color] {SummonDepotCaravan(sea)}");
                return;
            }
            default:
            {
                int m;
                lock (_economyLock)
                {
                    var hero = _cameraController?.HeroPosition ?? Vector3.Zero;
                    m = _marketWorld.Economy.NearestMarket(hero.X, hero.Z, aliveOnly: true);
                }
                _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Nearest market:[/color] {MarketBoard(m)}");
                _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /market [all | sell <good> [n] | buy <good> [n] | caravan [sea]][/color]");
                return;
            }
        }
    }

    /// <summary>The storyteller caravan (and /market caravan): the model sends its merchant with the best load for the depot.</summary>
    private string SummonDepotCaravan(bool seaGoodsOnly)
    {
        lock (_economyLock)
        {
            if (_marketWorld == null || _depotMarket < 0) return "No depot market.";
            var e = _marketWorld.Economy;
            int k = e.SummonCaravan(_depotMarket, e.LastTick, seaGoodsOnly);
            if (k < 0) return seaGoodsOnly ? "No sea merchant is free with a load that earns at the depot now." : "No merchant is free with a load that earns at the depot now.";
            var me = e.Merchants[k];
            float seconds = e.DistanceBetween(me.AtMarket, _depotMarket) / MathF.Max(0.01f, e.Settings.MerchantTravelSpeed);
            string line = $"Merchant #{k} of {e.Markets[me.HomeMarket].Name} sets out from {e.Markets[me.AtMarket].Name} with {me.CargoUnits:F1} {me.CargoGood} ({me.CargoCost:F0} coin paid); arrival in {seconds:F0} s ({e.DistanceBetween(me.AtMarket, _depotMarket):F0} m).";
            GD.Print($"[Chimera.Economy] Caravan summoned: {line}");
            return line;
        }
    }
}
