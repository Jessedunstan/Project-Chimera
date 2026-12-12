using System;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Economy;

/// <summary>The goods of the NPC economy. Each good is one real item kind (<see cref="MarketGoods.ArchetypeOf"/>).</summary>
public enum MarketGood : byte
{
    Grain = 0,
    Timber = 1,
    Stone = 2,
    Metal = 3,
    Gems = 4,
    Fish = 5,
    WaterGear = 6,
    /// <summary>Made only by wandering mages (<see cref="MerchantRecord.IsMage"/>); no land makes it and caravans do not carry it.</summary>
    RuneStone = 7
}

/// <summary>The kind of a market.</summary>
public enum MarketKind : byte
{
    /// <summary>The capital of a realm of the chronicle.</summary>
    RealmCapital = 0,
    /// <summary>The coast post of a realm: the people of the realm that live at the nearest shore.</summary>
    CoastPost = 1,
    /// <summary>The trade depot of the player colony (founded at the start of play).</summary>
    ColonyDepot = 2
}

/// <summary>Item data of the goods: item kind, production cost (the price floor and ceiling come from it) and unit mass.</summary>
public static class MarketGoods
{
    public const int Count = 8;
    /// <summary>
    /// The goods before this index come from the land: people make them, use them as an equal share of their consumption, and
    /// caravan merchants carry them. The goods from this index on are made by mages only.
    /// </summary>
    public const int LandGoodCount = 7;

    private static readonly float[] Costs = new float[Count];
    private static readonly float[] Masses = new float[Count];

    static MarketGoods()
    {
        for (int g = 0; g < Count; g++)
        {
            // The production cost is the item value that the trade depot already uses (material strength and wood rule).
            DwarvenTradeDepotStation.ResolveCommodityFromArchetype(ArchetypeOf((MarketGood)g), out float cost, out float mass, out _);
            Costs[g] = cost;
            Masses[g] = mass;
        }
    }

    public static SimItemArchetypeId ArchetypeOf(MarketGood good) => good switch
    {
        MarketGood.Grain => SimItemArchetypeId.CaveWheatSheaf,
        MarketGood.Timber => SimItemArchetypeId.TimberWoodLog,
        MarketGood.Stone => SimItemArchetypeId.GraniteVoxelBlock,
        MarketGood.Metal => SimItemArchetypeId.ForgedMetalIngot,
        MarketGood.Gems => SimItemArchetypeId.RoughGemstone,
        MarketGood.Fish => SimItemArchetypeId.DriedSeaFish,
        MarketGood.WaterGear => SimItemArchetypeId.DiverAirBladder,
        MarketGood.RuneStone => SimItemArchetypeId.RuneStone,
        _ => SimItemArchetypeId.None
    };

    public static bool TryFromArchetype(SimItemArchetypeId archetype, out MarketGood good)
    {
        for (int g = 0; g < Count; g++)
        {
            if (ArchetypeOf((MarketGood)g) != archetype) continue;
            good = (MarketGood)g;
            return true;
        }
        good = default;
        return false;
    }

    /// <summary>Parses a good name ("stone", "WaterGear", "watergear"). Case is ignored.</summary>
    public static bool TryParse(string text, out MarketGood good) =>
        Enum.TryParse(text, ignoreCase: true, out good) && (int)good < Count;

    public static float UnitCost(MarketGood good) => Costs[(int)good];
    public static float UnitMassKg(MarketGood good) => Masses[(int)good];
    public static bool IsSeaGood(MarketGood good) => good is MarketGood.Fish or MarketGood.WaterGear;
}

/// <summary>One market: a place with people, a stock of goods and a coin purse. Built at start-up; changed only by <see cref="MarketEconomy"/>.</summary>
public struct MarketRecord
{
    public MarketKind Kind;
    public bool Alive;
    public int X;
    public int Y;
    public int Z;
    public int LineageId;
    public FixedString64 Name;
    public float Population;
    /// <summary>The highest population so far. Coin is minted only for people above it.</summary>
    public float PeakPopulation;
    public double Coin;
    public ushort OpenedYear;
    public ushort ClosedYear;
}

/// <summary>One merchant agent: a skill (the goods it knows), a stock (its cargo), coin and store plots.</summary>
public struct MerchantRecord
{
    public bool Active;
    public int HomeMarket;
    /// <summary>The market where the merchant is, or the market that it left (while it travels).</summary>
    public int AtMarket;
    /// <summary>The market that it travels to; -1 when it does not travel.</summary>
    public int Destination;
    public ulong ArriveTick;
    public MarketGood Specialty;
    public bool HasSecondGood;
    public MarketGood SecondGood;
    public double Coin;
    public MarketGood CargoGood;
    public float CargoUnits;
    /// <summary>Coin paid for the cargo, the carriage included.</summary>
    public double CargoCost;
    public int Plots;
    /// <summary>Storeys built on its store where no free land was left near home; each adds capacity like a plot.</summary>
    public int Storeys;
    /// <summary>The last load was as large as the store allows: a reason to buy a plot and expand.</summary>
    public bool LastLoadFull;
    public int LossYearsInARow;
    public float YearClock;
    public double WorthAtYearMark;
    public double LifetimeProfit;
    public int Trips;
    public ushort OpenedYear;
    /// <summary>A wandering mage: it carves rune stones, sells them where it stays and walks a route from the seed (no caravan trade).</summary>
    public bool IsMage;
    /// <summary>Mage: the tick up to which its rune stones are carved (they go into its cargo).</summary>
    public ulong CarvedUntilTick;
}

/// <summary>A store plot of a merchant on real terrain.</summary>
public readonly record struct MarketPlot(int X, int Y, int Z, int Market, int Merchant);

/// <summary>A round zone where no plot may lie (a ruin, the shelter), from a year on.</summary>
public readonly record struct PlotKeepOut(int X, int Z, int Radius, int FromYear);

/// <summary>
/// The NPC market economy: one model for the 2,000-year pre-play history, the background play and the trade depot.
/// Each market has a stock of each good. Its people make goods from its land and use goods each year.
/// The price of a good is its production cost * ((one year of need + 1) / (stock + 1)) ^ elasticity, between a floor and a
/// ceiling that are multiples of the production cost: scarcity raises the price, a glut lowers it.
/// Merchants buy where a good is cheap, carry it (load and travel time from the distance and their speed) and sell it where
/// it is dear, so the prices of linked markets come together, but not nearer than the carriage cost.
/// Coin is only minted when a market gains people (<see cref="TotalMinted"/>); every trade, upkeep and plot sale only moves it,
/// so the sum of all coin always equals <see cref="TotalMinted"/>.
/// Fixed ticks (<c>ulong</c>), deterministic from the seed, and no heap allocation in <see cref="Step"/>.
/// </summary>
public sealed partial class MarketEconomy
{
    private const int G = MarketGoods.Count;
    private const int BisectionSteps = 12; // resolution of the trade size search: 2^-12 of the largest load
    private const int MaxHopsPerStep = 4;  // arrivals and departures of one merchant in one step (a bound, not a rule)

    private readonly MarketEconomySettings _s;
    private readonly MarketRecord[] _markets;
    private readonly float[] _distance;     // [a * capacity + b], m
    private readonly int[] _alive;          // indices of the living markets
    private readonly int[] _merchantsAtHome; // active merchants of each home market
    private readonly bool[] _noFreePlot;     // a plot search around the market failed; cleared when one of its plots is freed
    private readonly float[] _stock;        // [market * G + good]
    private readonly float[] _inbound;      // cargo on the way to the market (merchants plan with it: no overshoot)
    private readonly float[] _landShare;    // share of the workers that make the good (from the land)
    private readonly float[] _production;   // units per year
    private readonly float[] _need;         // units per year
    private readonly float[] _price;        // price at the stock after the market update of the last step
    private readonly float[] _priceAverage; // price average over about one year (trend reference)
    private readonly MerchantRecord[] _merchants;
    private readonly double[] _accounts;    // player and test accounts
    private readonly double[] _produced = new double[G]; // units made, used and spoiled since the start (goods ledger)
    private readonly double[] _used = new double[G];
    private readonly double[] _spoiled = new double[G];
    private readonly double[] _external = new double[G]; // units sold in by accounts minus units bought out
    private readonly MarketPlotRegistry _plots;
    private int _marketCount;
    private int _aliveCount;
    private int _accountCount;
    private ulong _lastTick;
    private bool _started;
    private MerchantRecord _probe; // a merchant with the start capital, for the opening choice of a new merchant
    private readonly bool _linearPrice;
    private bool _lastRouteFull;   // the last sized route was limited by the store capacity

    public MarketEconomy(in MarketEconomySettings settings, int marketCapacity, int merchantCapacity, MarketPlotRegistry plots)
    {
        _s = settings;
        _linearPrice = settings.PriceElasticity == 1f;
        int capacity = Math.Max(1, marketCapacity);
        _markets = new MarketRecord[capacity];
        _distance = new float[capacity * capacity];
        _alive = new int[capacity];
        _merchantsAtHome = new int[capacity];
        _noFreePlot = new bool[capacity];
        _stock = new float[capacity * G];
        _inbound = new float[capacity * G];
        _production = new float[capacity * G];
        _need = new float[capacity * G];
        _price = new float[capacity * G];
        _priceAverage = new float[capacity * G];
        _landShare = new float[capacity * G];
        _merchants = new MerchantRecord[Math.Max(1, merchantCapacity)];
        _accounts = new double[8]; // buffer capacity: the player and the self-test
        _plots = plots ?? throw new ArgumentNullException(nameof(plots));
    }

    public ref readonly MarketEconomySettings Settings => ref _s;
    public int MarketCount => _marketCount;
    public ReadOnlySpan<MarketRecord> Markets => _markets.AsSpan(0, _marketCount);
    public ReadOnlySpan<MerchantRecord> Merchants => _merchants;
    public MarketPlotRegistry Plots => _plots;
    public double TotalMinted { get; private set; }
    public int CurrentYear { get; set; }
    public ulong LastTick => _lastTick;
    public long TradeCount { get; private set; }
    public int MerchantsOpened { get; private set; }
    public int MerchantsClosed { get; private set; }
    public int PlotsBought { get; private set; }
    public int StoresExpanded { get; private set; }
    public int StoreysBuilt { get; private set; }

    // ------------------------------------------------------------------ markets

    /// <summary>Adds a market (closed). <paramref name="landShares"/> holds the share of the workers of each good (from its land).</summary>
    public int AddMarket(MarketKind kind, int x, int y, int z, FixedString64 name, int lineageId, ReadOnlySpan<float> landShares)
    {
        if (_marketCount >= _markets.Length) return -1;
        int m = _marketCount++;
        _markets[m] = new MarketRecord { Kind = kind, X = x, Y = y, Z = z, Name = name, LineageId = lineageId };
        float sum = 0f;
        for (int g = 0; g < G && g < landShares.Length; g++) sum += MathF.Max(0f, landShares[g]);
        for (int g = 0; g < G; g++)
        {
            _landShare[(m * G) + g] = sum > 0f && g < landShares.Length ? MathF.Max(0f, landShares[g]) / sum : 0f;
        }
        for (int n = 0; n <= m; n++)
        {
            float dx = _markets[n].X - x, dz = _markets[n].Z - z;
            _distance[(m * _markets.Length) + n] = _distance[(n * _markets.Length) + m] = MathF.Sqrt((dx * dx) + (dz * dz));
        }
        return m;
    }

    /// <summary>The share of the workers of a market that make <paramref name="good"/> (0 to 1).</summary>
    public float LandShare(int market, MarketGood good) => _landShare[(market * G) + (int)good];

    /// <summary>Opens a market with its people. Their coin is minted.</summary>
    public void OpenMarket(int market, float population, int year)
    {
        ref var r = ref _markets[market];
        if (!r.Alive) _alive[_aliveCount++] = market;
        r.Alive = true;
        r.OpenedYear = (ushort)Math.Max(0, year);
        SetPopulation(market, population);
        for (int g = 0; g < G; g++) _price[(market * G) + g] = _priceAverage[(market * G) + g] = PriceForStock(market, g, _stock[(market * G) + g]);
    }

    /// <summary>Closes a market (its realm fell). Its stock and coin stay where they are.</summary>
    public void CloseMarket(int market, int year)
    {
        ref var r = ref _markets[market];
        if (!r.Alive) return;
        r.Alive = false;
        r.ClosedYear = (ushort)Math.Max(0, year);
        for (int i = 0; i < _aliveCount; i++)
        {
            if (_alive[i] != market) continue;
            _alive[i] = _alive[--_aliveCount];
            break;
        }
    }

    /// <summary>Sets the people of a market. New people above the old peak bring <see cref="MarketEconomySettings.CoinPerPerson"/> each.</summary>
    public void SetPopulation(int market, float population)
    {
        ref var r = ref _markets[market];
        r.Population = MathF.Max(0f, population);
        if (r.Population > r.PeakPopulation)
        {
            double minted = (r.Population - r.PeakPopulation) * (double)_s.CoinPerPerson;
            r.Coin += minted;
            TotalMinted += minted;
            r.PeakPopulation = r.Population;
        }
        for (int g = 0; g < G; g++)
        {
            float cost = MarketGoods.UnitCost((MarketGood)g);
            _production[(market * G) + g] = r.Population * _s.ProductionValuePerPerson * _landShare[(market * G) + g] / cost;
            float need = r.Population * _s.ConsumptionValuePerPerson / (MarketGoods.LandGoodCount * cost);
            if ((MarketGood)g == MarketGood.WaterGear) need *= _landShare[(market * G) + g] * MarketGoods.LandGoodCount; // divers live where there is water: no need inland
            if ((MarketGood)g == MarketGood.RuneStone) need = r.Population * _s.RuneStoneNeedPerPerson; // enchanters, not the common people
            _need[(market * G) + g] = need;
        }
    }

    public int AliveMarketCount => _aliveCount;
    public float Stock(int market, MarketGood good) => _stock[(market * G) + (int)good];
    public float Inbound(int market, MarketGood good) => _inbound[(market * G) + (int)good];
    public float ProductionPerYear(int market, MarketGood good) => _production[(market * G) + (int)good];
    public float NeedPerYear(int market, MarketGood good) => _need[(market * G) + (int)good];

    /// <summary>Units of a good made, used and spoiled in all markets since the start: stock and cargo = made - used - spoiled + <see cref="AccountNetUnits"/>.</summary>
    public double ProducedUnits(MarketGood good) => _produced[(int)good];
    public double UsedUnits(MarketGood good) => _used[(int)good];
    public double SpoiledUnits(MarketGood good) => _spoiled[(int)good];
    public double AccountNetUnits(MarketGood good) => _external[(int)good];

    /// <summary>The price that a market would ask at another stock.</summary>
    public float PriceAt(int market, MarketGood good, float stock) => PriceForStock(market, (int)good, stock);

    /// <summary>The price of one more unit at the current stock.</summary>
    public float Price(int market, MarketGood good) => PriceForStock(market, (int)good, _stock[(market * G) + (int)good]);

    /// <summary>The price average of about the last year (the trend reference).</summary>
    public float PriceAverage(int market, MarketGood good) => _priceAverage[(market * G) + (int)good];

    public float PriceFloor(MarketGood good) => MarketGoods.UnitCost(good) * _s.PriceFloorFactor;
    public float PriceCeiling(MarketGood good) => MarketGoods.UnitCost(good) * _s.PriceCeilingFactor;

    private float PriceForStock(int market, int good, float stock)
    {
        float cost = MarketGoods.UnitCost((MarketGood)good);
        float ratio = (_need[(market * G) + good] + 1f) / (MathF.Max(0f, stock) + 1f); // + 1 unit: finite for an empty stock
        float price = cost * (_linearPrice ? ratio : MathF.Pow(ratio, _s.PriceElasticity)); // the default elasticity 1 needs no power
        return Math.Clamp(price, cost * _s.PriceFloorFactor, cost * _s.PriceCeilingFactor);
    }

    /// <summary>Coin for the units that move the stock from <paramref name="from"/> to <paramref name="to"/> (trapezoid of the marginal prices).</summary>
    private double BatchValue(int market, int good, float from, float to) =>
        Math.Abs(to - from) * 0.5 * (PriceForStock(market, good, from) + (double)PriceForStock(market, good, to));

    public int NearestMarket(float x, float z, bool aliveOnly)
    {
        int best = -1;
        float bestD = float.MaxValue;
        for (int m = 0; m < _marketCount; m++)
        {
            if (aliveOnly && !_markets[m].Alive) continue;
            float dx = _markets[m].X - x, dz = _markets[m].Z - z;
            float d = (dx * dx) + (dz * dz);
            if (d < bestD) { bestD = d; best = m; }
        }
        return best;
    }

    public float DistanceBetween(int a, int b) => _distance[(a * _markets.Length) + b];

    /// <summary>Carriage cost of one unit of a good between two markets.</summary>
    public float TransportCostPerUnit(int a, int b, MarketGood good) =>
        MarketGoods.UnitMassKg(good) * (DistanceBetween(a, b) / 1000f) * _s.TransportCostPerKgKm;

    private bool Linked(int a, int b) => a != b && _markets[b].Alive && DistanceBetween(a, b) <= _s.TradeRadius;

    // ------------------------------------------------------------------ accounts (player, self-test)

    /// <summary>Opens a trader account with <paramref name="coin"/> taken from the purse of <paramref name="fundingMarket"/>.</summary>
    public int OpenAccount(int fundingMarket, double coin)
    {
        if (_accountCount >= _accounts.Length) return -1;
        ref var r = ref _markets[fundingMarket];
        double moved = Math.Clamp(coin, 0.0, r.Coin);
        r.Coin -= moved;
        _accounts[_accountCount] = moved;
        return _accountCount++;
    }

    public double AccountCoin(int account) => _accounts[account];

    /// <summary>Sells units of a good from a trader account to a market, one unit at a time. Each unit lowers the price.</summary>
    public int SellToMarket(int account, int market, MarketGood good, int units, out double revenue)
    {
        revenue = 0.0;
        int sold = 0;
        ref var r = ref _markets[market];
        int i = (market * G) + (int)good;
        for (; sold < units; sold++)
        {
            double value = BatchValue(market, (int)good, _stock[i], _stock[i] + 1f);
            if (!r.Alive || r.Coin < value) break;
            r.Coin -= value;
            _accounts[account] += value;
            _stock[i] += 1f;
            _external[(int)good] += 1.0;
            revenue += value;
        }
        if (sold > 0) TradeCount++;
        return sold;
    }

    /// <summary>Buys units of a good from a market into a trader account, one unit at a time. Each unit raises the price.</summary>
    public int BuyFromMarket(int account, int market, MarketGood good, int units, out double cost)
    {
        cost = 0.0;
        int bought = 0;
        ref var r = ref _markets[market];
        int i = (market * G) + (int)good;
        for (; bought < units; bought++)
        {
            if (!r.Alive || _stock[i] < 1f) break;
            double value = BatchValue(market, (int)good, _stock[i], _stock[i] - 1f);
            if (_accounts[account] < value) break;
            _accounts[account] -= value;
            r.Coin += value;
            _stock[i] -= 1f;
            _external[(int)good] -= 1.0;
            cost += value;
        }
        if (bought > 0) TradeCount++;
        return bought;
    }

    /// <summary>The sum of the coin of all markets, merchants and accounts. Always equal to <see cref="TotalMinted"/> (within rounding).</summary>
    public double TotalCoin()
    {
        double sum = 0.0;
        for (int m = 0; m < _marketCount; m++) sum += _markets[m].Coin;
        for (int k = 0; k < _merchants.Length; k++) if (_merchants[k].Active) sum += _merchants[k].Coin;
        for (int a = 0; a < _accountCount; a++) sum += _accounts[a];
        return sum;
    }

    /// <summary>All units of a good in all stocks and cargo.</summary>
    public double TotalUnits(MarketGood good)
    {
        double sum = 0.0;
        for (int m = 0; m < _marketCount; m++) sum += _stock[(m * G) + (int)good];
        for (int k = 0; k < _merchants.Length; k++) if (_merchants[k].Active && _merchants[k].CargoGood == good) sum += _merchants[k].CargoUnits;
        return sum;
    }

    // ------------------------------------------------------------------ merchants

    /// <summary>Opens a merchant at a home market with the start capital from the market purse. -1 if no slot or no coin.</summary>
    public int OpenMerchant(int home, MarketGood specialty)
    {
        ref var market = ref _markets[home];
        if (!market.Alive || market.Coin < _s.MerchantStartCapital) return -1;
        for (int k = 0; k < _merchants.Length; k++)
        {
            if (_merchants[k].Active) continue;
            market.Coin -= _s.MerchantStartCapital;
            _merchants[k] = new MerchantRecord
            {
                Active = true, HomeMarket = home, AtMarket = home, Destination = -1, Specialty = specialty,
                Coin = _s.MerchantStartCapital, WorthAtYearMark = _s.MerchantStartCapital, OpenedYear = (ushort)Math.Max(0, CurrentYear),
            };
            _merchantsAtHome[home]++;
            MerchantsOpened++;
            return k;
        }
        return -1;
    }

    /// <summary>The goods load of a merchant: the carry capacity, plus one more for each store plot and each added storey.</summary>
    public float CapacityKg(in MerchantRecord merchant) => _s.MerchantCarryCapacityKg * (1 + merchant.Plots + merchant.Storeys);

    private ulong TravelTicks(int a, int b) =>
        (ulong)MathF.Ceiling(DistanceBetween(a, b) / MathF.Max(0.01f, _s.MerchantTravelSpeed) * FixedTimeStep.MicroTicksPerSimulationTick);

    // ------------------------------------------------------------------ step

    /// <summary>
    /// Advances the economy to <paramref name="tickIndex"/> (60 Hz ticks). The first call only sets the clock.
    /// Production, use, spoilage, merchant moves, upkeep, store growth and closures. No heap allocation.
    /// </summary>
    public void Step(ulong tickIndex)
    {
        if (!_started || tickIndex <= _lastTick)
        {
            _started = true;
            _lastTick = tickIndex;
            return;
        }
        ulong elapsed = tickIndex - _lastTick;
        _lastTick = tickIndex;
        float years = (float)((double)elapsed / ProceduralHistoricalChronicleGenerator.MicroTicksPerYear);
        float keep = MathF.Max(0f, 1f - (_s.SpoilagePerYear * years));
        float averageWeight = MathF.Min(1f, years); // the trend reference averages about one year

        for (int a = 0; a < _aliveCount; a++)
        {
            int m = _alive[a];
            for (int g = 0; g < G; g++)
            {
                int i = (m * G) + g;
                float made = _production[i] * years;
                float stock = _stock[i] + made;
                float used = MathF.Min(stock, _need[i] * years);
                stock -= used;
                _produced[g] += made;
                _used[g] += used;
                _spoiled[g] += stock * (1f - keep);
                _stock[i] = stock * keep;
                float p = PriceForStock(m, g, _stock[i]);
                _price[i] = p;
                _priceAverage[i] += (p - _priceAverage[i]) * averageWeight;
            }
        }

        for (int k = 0; k < _merchants.Length; k++)
        {
            if (!_merchants[k].Active) continue;
            if (_merchants[k].IsMage) StepMage(k, tickIndex, elapsed, years);
            else StepMerchant(k, tickIndex, elapsed, years);
        }

        for (int a = 0; a < _aliveCount; a++) OpenMerchantFor(_alive[a]);
        BalanceMages(tickIndex);
    }

    /// <summary>A market with fewer merchants than its people support opens one with the most profitable good (one in each step: no burst).</summary>
    private void OpenMerchantFor(int m)
    {
        ref var market = ref _markets[m];
        if (_merchantsAtHome[m] >= (int)(market.Population / MathF.Max(1f, _s.PeoplePerMerchant))) return;
        if (TryBestOpeningGood(m, out MarketGood good)) OpenMerchant(m, good); // only where a trade still earns: no churn
    }

    private void StepMerchant(int k, ulong now, ulong elapsed, float years)
    {
        ref var me = ref _merchants[k];

        // Living cost: paid to the market where the merchant is.
        double upkeep = Math.Min(me.Coin, _s.MerchantUpkeepPerYear * (double)years);
        me.Coin -= upkeep;
        _markets[me.AtMarket].Coin += upkeep;

        // Event loop: arrive, sell, go on. Inside one coarse step a merchant can arrive, sell and come home again.
        ulong clock = now;
        for (int hop = 0; hop < MaxHopsPerStep && me.Active; hop++)
        {
            if (me.Destination >= 0)
            {
                if (me.ArriveTick > now) break;
                clock = me.ArriveTick;
                me.AtMarket = me.Destination;
                me.Destination = -1;
                me.Trips++;
                if (me.CargoUnits > 0f) _inbound[(me.AtMarket * G) + (int)me.CargoGood] -= me.CargoUnits;
            }

            // A merchant whose home fell moves home to the market where it is, or to the nearest living market.
            if (!_markets[me.HomeMarket].Alive)
            {
                int newHome = _markets[me.AtMarket].Alive ? me.AtMarket : NearestLinked(me.AtMarket);
                if (newHome < 0) { CloseMerchant(k); return; }
                _merchantsAtHome[me.HomeMarket]--;
                _merchantsAtHome[newHome]++;
                me.HomeMarket = newHome;
                ReleasePlots(k); // its store land stays at the fallen market: no store of a living merchant stands at a dead market
            }

            int at = me.AtMarket;
            if (_markets[at].Alive && me.CargoUnits > 0f) SellCargo(ref me, at);

            if (me.CargoUnits > 0f || !_markets[at].Alive)
            {
                // Unsold cargo (or a dead market): go to the living market that pays most for the cargo.
                int to = me.CargoUnits > 0f ? BestSaleMarket(at, me.CargoGood) : NearestLinked(at);
                if (to < 0) { CloseMerchant(k); return; }
                if (to == at) break; // the market here pays most but has no coin now: wait
                Depart(ref me, at, to, clock);
                continue;
            }

            // Growth: a merchant at home with coin above the plot price and its working capital buys a plot next to its
            // market when the store can still grow usefully: a merchant without a store plot buys one, the first plot adds a
            // second good, later plots add capacity only when the last load filled the store.
            if (at == me.HomeMarket && (me.Plots == 0 || me.LastLoadFull || !me.HasSecondGood)) TryGrowStore(k);

            if (TryBestTrade(
at, (int)me.Specialty, me.HasSecondGood ? (int)me.SecondGood : -1, ref me, elapsed, out int good, out int to2, out float units, out double cost, out _))
            {
                Load(ref me, at, good, units, cost);
                Depart(ref me, at, to2, now); // a new load starts with the step
                break;
            }
            if (at == me.HomeMarket)
            {
                // Nothing to sell from home: travel empty to the market whose goods earn most at home, and fetch them.
                if (BestFetchMarket(at, ref me, out _) is int source and >= 0) Depart(ref me, at, source, clock);
                break;
            }
            // Home with a back-load: any good of this market that earns at home (coin flows back to the markets that bought).
            if (TryBackLoad(at, me.HomeMarket, ref me, out int backGood, out float backUnits, out double backCost)) Load(ref me, at, backGood, backUnits, backCost);
            Depart(ref me, at, me.HomeMarket, clock);
        }
        AccountYear(k, years);
    }

    /// <summary>
    /// The merchant grows its store when it can pay the plot price and keep its working capital (the start capital): it buys
    /// the next free plot around its home market, or, where no free land is left, it builds one more storey on its store for
    /// the same price. Returns false when it cannot pay, or it has no store and no land is free. The growth rule of the step
    /// calls it; a chat test command calls it directly (it skips the reason to grow, not the price or the land).
    /// </summary>
    public bool TryGrowStore(int k)
    {
        if (TryBuyPlot(k)) return true;
        ref var me = ref _merchants[k];
        int home = me.HomeMarket;
        if (!me.Active || me.Plots == 0 || !_markets[home].Alive || me.Coin < _s.PlotPrice + _s.MerchantStartCapital) return false;
        me.Coin -= _s.PlotPrice; // the builders and the timber are paid at the home market
        _markets[home].Coin += _s.PlotPrice;
        me.Storeys++;
        me.LastLoadFull = false;
        StoreysBuilt++;
        return true;
    }

    /// <summary>The merchant buys the next free plot around its home market (see <see cref="TryGrowStore"/>).</summary>
    public bool TryBuyPlot(int k)
    {
        ref var me = ref _merchants[k];
        int home = me.HomeMarket;
        if (!me.Active || !_markets[home].Alive || _noFreePlot[home] || me.Coin < _s.PlotPrice + _s.MerchantStartCapital) return false;
        if (!_plots.TryClaim(_markets[home].X, _markets[home].Z, _s.LandSampleRadius, home, k, CurrentYear, out _))
        {
            _noFreePlot[home] = true;
            return false;
        }
        Expand(ref me, home);
        return true;
    }

    private void Expand(ref MerchantRecord me, int at)
    {
        me.Coin -= _s.PlotPrice;
        _markets[at].Coin += _s.PlotPrice;
        me.Plots++;
        me.LastLoadFull = false;
        PlotsBought++;
        if (me.HasSecondGood) return;
        me.HasSecondGood = true;
        me.SecondGood = BestOtherGood(at, me.Specialty);
        StoresExpanded++;
    }

    private void Load(ref MerchantRecord me, int at, int good, float units, double cost)
    {
        me.Coin -= cost;
        _markets[at].Coin += cost; // the goods and the carriage are paid to the market where they are bought
        _stock[(at * G) + good] -= units;
        me.CargoGood = (MarketGood)good;
        me.CargoUnits = units;
        me.CargoCost = cost;
        TradeCount++;
    }

    private void Depart(ref MerchantRecord me, int from, int to, ulong time)
    {
        if (me.CargoUnits > 0f) _inbound[(to * G) + (int)me.CargoGood] += me.CargoUnits; // planners see the cargo on its way
        me.Destination = to;
        me.ArriveTick = time + TravelTicks(from, to);
    }

    private void SellCargo(ref MerchantRecord me, int at)
    {
        int i = (at * G) + (int)me.CargoGood;
        ref var market = ref _markets[at];
        float units = me.CargoUnits;
        double value = BatchValue(at, (int)me.CargoGood, _stock[i], _stock[i] + units);
        if (value > market.Coin)
        {
            // The market cannot pay for all: sell the part that it can pay (bisection on the unit count).
            float lo = 0f, hi = units;
            for (int s = 0; s < BisectionSteps; s++)
            {
                float mid = 0.5f * (lo + hi);
                if (BatchValue(at, (int)me.CargoGood, _stock[i], _stock[i] + mid) <= market.Coin) lo = mid; else hi = mid;
            }
            units = lo;
            value = BatchValue(at, (int)me.CargoGood, _stock[i], _stock[i] + units);
        }
        if (units <= 0f) return;
        double costShare = me.CargoCost * (units / me.CargoUnits);
        market.Coin -= value;
        me.Coin += value;
        _stock[i] += units;
        me.LifetimeProfit += value - costShare;
        me.CargoCost -= costShare;
        me.CargoUnits -= units;
        if (me.CargoUnits < 1e-3f) { _stock[i] += me.CargoUnits; me.CargoUnits = 0f; me.CargoCost = 0.0; } // a crumb stays at the market
        TradeCount++;
    }

    /// <summary>Counts the years with a loss in a row; a merchant with too many closes.</summary>
    private void AccountYear(int k, float years)
    {
        ref var me = ref _merchants[k];
        if (!me.Active) return;
        me.YearClock += years;
        int wholeYears = (int)me.YearClock;
        if (wholeYears <= 0) return;
        me.YearClock -= wholeYears;
        double worth = me.Coin + me.CargoCost + ((me.Plots + me.Storeys) * (double)_s.PlotPrice);
        me.LossYearsInARow = worth < me.WorthAtYearMark ? me.LossYearsInARow + wholeYears : 0; // a step of many years counts them all
        me.WorthAtYearMark = worth;
        if (me.LossYearsInARow >= _s.CloseAfterLossYears) CloseMerchant(k);
    }

    /// <summary>Closes a merchant: its coin and cargo stay at the market where it is; its plots are free again.</summary>
    public void CloseMerchant(int k)
    {
        ref var me = ref _merchants[k];
        int at = me.Destination >= 0 ? me.Destination : me.AtMarket;
        int i = (at * G) + (int)me.CargoGood;
        if (me.Destination >= 0 && !me.IsMage) _inbound[i] = MathF.Max(0f, _inbound[i] - me.CargoUnits); // a mage's stones are never inbound
        _markets[at].Coin += me.Coin;
        _stock[i] += me.CargoUnits;
        me.Coin = 0.0;
        me.CargoUnits = 0f;
        me.Active = false;
        if (me.IsMage) { _mageCount--; MagesClosed++; return; } // a mage has no home slot and no plots
        _merchantsAtHome[me.HomeMarket]--;
        ReleasePlots(k);
        MerchantsClosed++;
    }

    /// <summary>Frees the store plots of a merchant (no coin moves: the land is left, not sold).</summary>
    private void ReleasePlots(int k)
    {
        if (_merchants[k].Plots == 0) return;
        _plots.ReleaseAllOf(k);
        _merchants[k].Plots = 0;
        _merchants[k].Storeys = 0; // the storeys stood on the plots
        for (int m = 0; m < _marketCount; m++) _noFreePlot[m] = false; // freed land: search again
    }

    private int NearestLinked(int from)
    {
        int best = -1;
        float bestD = float.MaxValue;
        for (int a = 0; a < _aliveCount; a++)
        {
            int n = _alive[a];
            if (!Linked(from, n)) continue;
            float d = DistanceBetween(from, n);
            if (d < bestD) { bestD = d; best = n; }
        }
        return best;
    }

    private int BestSaleMarket(int from, MarketGood good)
    {
        int best = -1;
        float bestNet = float.MinValue;
        for (int a = 0; a < _aliveCount; a++)
        {
            int n = _alive[a];
            if (n != from && (!Linked(from, n) || _markets[n].Coin <= 0.0)) continue;
            float net = _price[(n * G) + (int)good] - (n == from ? 0f : TransportCostPerUnit(from, n, good));
            if (net > bestNet) { bestNet = net; best = n; }
        }
        return best;
    }

    private MarketGood BestOtherGood(int at, MarketGood not)
    {
        MarketGood best = not;
        float bestScore = float.MinValue;
        for (int g = 0; g < G; g++)
        {
            if (g == (int)not || g >= MarketGoods.LandGoodCount) continue;
            float score = 0f;
            for (int a = 0; a < _aliveCount; a++)
            {
                int n = _alive[a];
                if (!Linked(at, n)) continue;
                score = MathF.Max(score, _price[(n * G) + g] - _price[(at * G) + g] - TransportCostPerUnit(at, n, (MarketGood)g));
            }
            score /= MarketGoods.UnitCost((MarketGood)g);
            if (score > bestScore) { bestScore = score; best = (MarketGood)g; }
        }
        return best;
    }

    /// <summary>The good with the most profitable single trip for a new merchant with the start capital.</summary>
    private bool TryBestOpeningGood(int at, out MarketGood good)
    {
        _probe = new MerchantRecord { Active = true, HomeMarket = at, AtMarket = at, Coin = _s.MerchantStartCapital };
        good = default;
        double bestProfit = 0.0;
        bool any = false;
        for (int g = 0; g < MarketGoods.LandGoodCount; g++)
        {
            if (!TryBestTrade(at, g, -1, ref _probe, elapsed: 0, out _, out _, out _, out _, out double profit) || profit <= bestProfit) continue;
            bestProfit = profit; any = true; good = (MarketGood)g;
        }
        return any || BestFetchMarket(at, ref _probe, out good) >= 0; // or a good to fetch from another market
    }

    /// <summary>The linked market with the most profitable load to bring home (the merchant travels there empty). -1 if none.</summary>
    private int BestFetchMarket(int home, ref MerchantRecord me, out MarketGood good)
    {
        int best = -1;
        good = default;
        double bestProfit = 0.0;
        for (int a = 0; a < _aliveCount; a++)
        {
            int n = _alive[a];
            if (!Linked(home, n)) continue;
            for (int g = 0; g < MarketGoods.LandGoodCount; g++)
            {
                if (!TryRoute(n, home, g, ref me, 1f, out _, out _, out double profit) || profit <= bestProfit) continue;
                bestProfit = profit; best = n; good = (MarketGood)g;
            }
        }
        return best;
    }

    /// <summary>
    /// The best trade of a merchant at market <paramref name="at"/> with its goods (one or two): for each good, the linked
    /// market with the highest margin per kg after carriage is sized (<see cref="TryRoute"/>); the more profitable one wins.
    /// </summary>
    private bool TryBestTrade(int at, int goodA, int goodB, ref MerchantRecord me, ulong elapsed,
        out int good, out int to, out float units, out double cost, out double bestProfit)
    {
        good = -1; to = -1; units = 0f; cost = 0.0; bestProfit = 0.0;
        bool full = false;
        for (int pass = 0; pass < 2; pass++)
        {
            int g = pass == 0 ? goodA : goodB;
            if (g < 0 || (pass == 1 && goodA == goodB)) continue;
            int si = (at * G) + g;
            if (_stock[si] < 1f) continue;
            int bestN = -1;
            float bestMargin = 0f;
            for (int a = 0; a < _aliveCount; a++)
            {
                int n = _alive[a];
                if (!Linked(at, n)) continue;
                float margin = PriceForStock(n, g, _stock[(n * G) + g] + _inbound[(n * G) + g]) - _price[si] - TransportCostPerUnit(at, n, (MarketGood)g);
                if (margin > bestMargin) { bestMargin = margin; bestN = n; }
            }
            if (bestN < 0) continue;
            float roundTrips = MathF.Max(1f, MathF.Floor(elapsed / (2f * MathF.Max(1f, TravelTicks(at, bestN)))));
            if (!TryRoute(at, bestN, g, ref me, roundTrips, out float u, out double c, out double profit) || profit <= bestProfit) continue;
            bestProfit = profit; good = g; to = bestN; units = u; cost = c; full = _lastRouteFull;
        }
        me.LastLoadFull = good >= 0 && full;
        return good >= 0;
    }

    /// <summary>
    /// One route: the largest unit count where the last unit still earns more than its carriage (the cargo already on the way
    /// to the market counts as its stock), the merchant can pay and the buying market has the coin. The load is the capacity
    /// times the round trips that the step allows.
    /// </summary>
    private bool TryRoute(int at, int n, int g, ref MerchantRecord me, float roundTrips, out float units, out double cost, out double profit)
    {
        units = 0f; cost = 0.0; profit = 0.0;
        _lastRouteFull = false;
        int si = (at * G) + g, ni = (n * G) + g;
        if (!Linked(at, n) || _stock[si] < 1f) return false;
        float tc = TransportCostPerUnit(at, n, (MarketGood)g);
        float srcStock = _stock[si], dstStock = _stock[ni] + _inbound[ni];
        float srcPrice = PriceForStock(at, g, srcStock), dstPrice = PriceForStock(n, g, dstStock);
        if (dstPrice - srcPrice - tc <= 0f) return false; // the first unit already loses
        float capacityUnits = CapacityKg(me) * roundTrips / MarketGoods.UnitMassKg((MarketGood)g);
        float lo = 0f, hi = MathF.Min(MathF.Min(srcStock, capacityUnits), (float)(me.Coin / MathF.Max(1e-3f, srcPrice + tc))); // the purse bounds the load too
        double loBuy = 0.0, loSale = 0.0;
        for (int s = 0; s < BisectionSteps; s++)
        {
            float mid = 0.5f * (lo + hi);
            float pSrc = PriceForStock(at, g, srcStock - mid), pDst = PriceForStock(n, g, dstStock + mid);
            double buy = (mid * 0.5 * (srcPrice + (double)pSrc)) + (mid * (double)tc);
            double sale = mid * 0.5 * (dstPrice + (double)pDst);
            if (pDst - pSrc >= tc && buy <= me.Coin && sale <= _markets[n].Coin) { lo = mid; loBuy = buy; loSale = sale; }
            else hi = mid;
        }
        if (lo < 1f) return false; // less than one unit is not a trade
        _lastRouteFull = capacityUnits - lo < 1f;
        units = lo;
        cost = loBuy;
        profit = loSale - loBuy;
        return profit > 0.0;
    }

    /// <summary>The most profitable load of any good from <paramref name="at"/> to the home market (one trip).</summary>
    private bool TryBackLoad(int at, int home, ref MerchantRecord me, out int good, out float units, out double cost)
    {
        good = -1; units = 0f; cost = 0.0;
        double bestProfit = 0.0;
        for (int g = 0; g < MarketGoods.LandGoodCount; g++)
        {
            if (!TryRoute(at, home, g, ref me, 1f, out float u, out double c, out double profit) || profit <= bestProfit) continue;
            bestProfit = profit; good = g; units = u; cost = c;
        }
        return good >= 0;
    }

    /// <summary>
    /// The trade caravan of the storyteller: the idle merchant with the best load for market <paramref name="target"/> buys it
    /// where it is and sets out for the target now (travel time from the distance). -1 when no merchant can earn on it.
    /// </summary>
    public int SummonCaravan(int target, ulong now, bool seaGoodsOnly)
    {
        int best = -1, bestGood = 0;
        double bestProfit = 0.0, bestCost = 0.0;
        float bestUnits = 0f;
        for (int k = 0; k < _merchants.Length; k++)
        {
            ref var me = ref _merchants[k];
            if (!me.Active || me.IsMage || me.Destination >= 0 || me.CargoUnits > 0f || me.AtMarket == target || !_markets[me.AtMarket].Alive) continue;
            if (seaGoodsOnly && !MarketGoods.IsSeaGood(me.Specialty)) continue;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1 && !me.HasSecondGood) continue;
                int g = pass == 0 ? (int)me.Specialty : (int)me.SecondGood;
                if (TryRoute(me.AtMarket, target, g, ref me, 1f, out float u, out double c, out double profit) && profit > bestProfit)
                {
                    bestProfit = profit; best = k; bestGood = g; bestUnits = u; bestCost = c;
                }
            }
        }
        if (best < 0) return -1;
        ref var m = ref _merchants[best];
        int at = m.AtMarket;
        Load(ref m, at, bestGood, bestUnits, bestCost);
        Depart(ref m, at, target, now);
        return best;
    }
}
