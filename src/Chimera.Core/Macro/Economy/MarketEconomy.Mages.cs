using System;
using Chimera.Core.Macro.History;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Economy;

/// <summary>
/// The wandering mages of the market economy. A mage is a <see cref="MerchantRecord"/> with <see cref="MerchantRecord.IsMage"/>:
/// the living markets support one mage for each <see cref="MarketEconomySettings.MagePeoplePerMage"/> people (their people
/// come from the chronicle), and a new mage starts at the most populous living market with the merchant start capital from
/// its purse. A mage carves <see cref="MarketGoods"/> rune stones (<see cref="MarketGood.RuneStone"/>) at a slider rate up to
/// the merchant load, stays <see cref="MarketEconomySettings.MageStaySeconds"/> at each market and walks on to a linked market
/// that the seed picks (the caravan travel time and trade radius). Where it stays it sells stones to the market while the
/// market pays at least the price floor, so a market that a mage visits has stock (about two years of its need and one
/// stone more) at a low price, and every other market has none (the price there is the ceiling). Mages are the only makers;
/// caravans do not carry rune stones.
/// </summary>
public sealed partial class MarketEconomy
{
    private int _mageCount;

    /// <summary>The seed of the mage routes (the world seed).</summary>
    public ulong RouteSeed { get; set; }
    public int MageCount => _mageCount;
    public int MagesOpened { get; private set; }
    public int MagesClosed { get; private set; }

    /// <summary>Opens a mage at <paramref name="market"/> with the merchant start capital from its purse. -1 if no slot or no coin.</summary>
    public int OpenMage(int market, ulong now)
    {
        ref var home = ref _markets[market];
        if (!home.Alive || home.Coin < _s.MerchantStartCapital) return -1;
        for (int k = 0; k < _merchants.Length; k++)
        {
            if (_merchants[k].Active) continue;
            home.Coin -= _s.MerchantStartCapital;
            _merchants[k] = new MerchantRecord
            {
                Active = true, IsMage = true, HomeMarket = market, AtMarket = market, Destination = -1, ArriveTick = now,
                CarvedUntilTick = now, Specialty = MarketGood.RuneStone, CargoGood = MarketGood.RuneStone,
                Coin = _s.MerchantStartCapital, WorthAtYearMark = _s.MerchantStartCapital, OpenedYear = (ushort)Math.Max(0, CurrentYear),
            };
            _mageCount++;
            MagesOpened++;
            return k;
        }
        return -1;
    }

    /// <summary>One mage more when the living people support it (at the most populous living market), one less when they do not.</summary>
    private void BalanceMages(ulong now)
    {
        float people = 0f;
        int largest = -1;
        for (int a = 0; a < _aliveCount; a++)
        {
            int m = _alive[a];
            people += _markets[m].Population;
            if (largest < 0 || _markets[m].Population > _markets[largest].Population) largest = m;
        }
        int supported = (int)(people / MathF.Max(1f, _s.MagePeoplePerMage));
        if (_mageCount < supported && largest >= 0)
        {
            OpenMage(largest, now);
            return;
        }
        if (_mageCount <= supported) return;
        for (int k = _merchants.Length - 1; k >= 0; k--)
        {
            if (!_merchants[k].Active || !_merchants[k].IsMage) continue;
            CloseMerchant(k); // the newest slot first; its coin and stones stay at its market
            return;
        }
    }

    private void StepMage(int k, ulong now, ulong elapsed, float years)
    {
        ref var me = ref _merchants[k];
        double upkeep = Math.Min(me.Coin, _s.MerchantUpkeepPerYear * (double)years); // the same living cost as a merchant
        me.Coin -= upkeep;
        _markets[me.AtMarket].Coin += upkeep;

        ulong stay = (ulong)(MathF.Max(0f, _s.MageStaySeconds) * FixedTimeStep.MicroTicksPerSimulationTick);
        for (int hop = 0; hop < MaxHopsPerStep; hop++)
        {
            if (me.Destination >= 0)
            {
                if (me.ArriveTick > now) break;
                Carve(ref me, me.ArriveTick);
                me.AtMarket = me.Destination;
                me.Destination = -1;
                me.Trips++;
            }
            int at = me.AtMarket;
            // A coarse step (the history) cannot hold every stop: the route goes on from the start of the step, so the
            // mage's clock never falls behind the economy by more than one step.
            ulong leave = Math.Max(me.ArriveTick + stay, now - elapsed);
            if (_markets[at].Alive)
            {
                Carve(ref me, Math.Min(now, leave));
                SellStones(ref me, at);
                if (leave > now) break; // it stays
            }
            else
            {
                leave = Math.Max(me.ArriveTick, now - elapsed); // a fallen market: it walks on at once
            }
            int to = NextMageStop(k, at);
            if (to < 0) break;
            me.Destination = to;
            me.ArriveTick = leave + TravelTicks(at, to);
        }
        Carve(ref me, now); // stones carved on the road wait in its pack for the next market
    }

    /// <summary>The mage carves stones up to <paramref name="until"/>, while its pack has room (the merchant carry load).</summary>
    private void Carve(ref MerchantRecord me, ulong until)
    {
        if (until <= me.CarvedUntilTick) return;
        float years = (float)((double)(until - me.CarvedUntilTick) / ProceduralHistoricalChronicleGenerator.MicroTicksPerYear);
        me.CarvedUntilTick = until;
        float room = MathF.Max(0f, (CapacityKg(me) / MarketGoods.UnitMassKg(MarketGood.RuneStone)) - me.CargoUnits);
        float made = MathF.Min(room, MathF.Max(0f, _s.MageStonesPerYear) * years);
        me.CargoUnits += made;
        _produced[(int)MarketGood.RuneStone] += made;
    }

    /// <summary>
    /// The mage sells stones to the market while the market still pays more than the price floor (a glut below it earns
    /// nothing); the rest stays in its pack for the next market. The market pays with the caravan sale rule.
    /// </summary>
    private void SellStones(ref MerchantRecord me, int at)
    {
        const int r = (int)MarketGood.RuneStone;
        float stock = _stock[(at * G) + r], floor = PriceFloor(MarketGood.RuneStone);
        float units = me.CargoUnits;
        if (units <= 0f || UnclampedRunePrice(at, stock) <= floor) return;
        if (UnclampedRunePrice(at, stock + units) <= floor)
        {
            float lo = 0f, hi = units;
            for (int s = 0; s < BisectionSteps; s++)
            {
                float mid = 0.5f * (lo + hi);
                if (UnclampedRunePrice(at, stock + mid) > floor) lo = mid; else hi = mid;
            }
            units = lo;
        }
        float kept = me.CargoUnits - units;
        me.CargoUnits = units;
        SellCargo(ref me, at); // the market pays what its purse allows; an unpaid part stays in the cargo
        me.CargoUnits += kept;
    }

    /// <summary>The rune stone price of the price rule before the floor clamp (the sale stops where it reaches the floor).</summary>
    private float UnclampedRunePrice(int market, float stock)
    {
        const int r = (int)MarketGood.RuneStone;
        float ratio = (_need[(market * G) + r] + 1f) / (MathF.Max(0f, stock) + 1f);
        return MarketGoods.UnitCost(MarketGood.RuneStone) * (_linearPrice ? ratio : MathF.Pow(ratio, _s.PriceElasticity));
    }

    /// <summary>The next market of a mage's route: a linked living market that the seed picks, or the nearest living market when none is linked.</summary>
    private int NextMageStop(int k, int at)
    {
        int linked = 0;
        for (int a = 0; a < _aliveCount; a++) if (Linked(at, _alive[a])) linked++;
        if (linked == 0)
        {
            int nearest = -1;
            for (int a = 0; a < _aliveCount; a++)
            {
                int n = _alive[a];
                if (n != at && (nearest < 0 || DistanceBetween(at, n) < DistanceBetween(at, nearest))) nearest = n;
            }
            return nearest;
        }
        ulong pick = SplitMix64(RouteSeed ^ ((ulong)(uint)k << 32) ^ (uint)_merchants[k].Trips) % (ulong)linked;
        for (int a = 0; a < _aliveCount; a++)
        {
            if (!Linked(at, _alive[a])) continue;
            if (pick-- == 0) return _alive[a];
        }
        return -1;
    }

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
