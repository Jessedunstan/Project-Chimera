using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;

namespace Chimera.Core.Macro.Economy;

/// <summary>
/// Broad commodity class tracked by <see cref="MultiverseMarketLedgerEngine"/>.
/// Enchantments and relics carry heightened adaptive anti-exploit sensitivity.
/// </summary>
public enum MultiverseGoodCategory : byte
{
    Commodity = 0,
    Equipment = 1,
    Enchantment = 2,
    Relic = 3
}

/// <summary>
/// Unmanaged per-good telemetry synchronized across multiverse seeds.
/// Tracks global buy/sell flow, cross-seed exploit saturation, adaptive scarcity,
/// rapid sell-side market glut decay, and the immutable launch anti-nerf cost floor.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct MultiverseGoodTelemetry
{
    public ushort GoodId;
    public MultiverseGoodCategory Category;
    private byte _pad0;
    public float BaselineCostFloor;
    public float GlobalBuyVolume;
    public float GlobalSellVolume;
    public float ExploitSaturation01;
    public float AdaptiveScarcityMultiplier;
    public float MarketGlutDecay01;
    public float EffectiveCost;
    public float EffectiveSellPayout;
    public float RecentBuyVelocity;
    public float RecentSellVelocity;
    public uint DistinctSeedBuyMask;
    public ulong LastTradeMicroTick;
}

/// <summary>
/// Unmanaged record of a linked world server gate reachable by the wandering merchant
/// and cross-seed trade contracts.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PublicServerGateRecord
{
    public int GateId;
    private int _pad0;
    public ulong SeedHash;
    public FixedString64 WorldName;
    public bool IsPublicNotFriendsOnly;
    private byte _pad1;
    private byte _pad2;
    private byte _pad3;
    public float TariffRate01;
    public float LocalProsperity01;
    public float CumulativeTradeVolume;
    public ulong LastVisitedMicroTick;
}

/// <summary>
/// Unmanaged recurring trade contract linking a source seed to a target server gate.
/// Generates empire wealth and cross-tribe unity per wandering-merchant cycle.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct TradeDealContract
{
    public int ContractId;
    private int _pad0;
    public ulong SourceSeed;
    public int TargetGateId;
    public ushort GoodId;
    private ushort _pad1;
    public float VolumePerCycle;
    public float EmpireWealthGain;
    public float TribeUnityBonus01;
    public float AccumulatedEmpireWealth;
    public uint CyclesCompleted;
    public bool IsActive;
}

/// <summary>
/// Unmanaged state of the cross-seed wandering merchant caravan travelling between server gates.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct WanderingMerchantState
{
    public int MerchantId;
    public int CurrentGateId;
    public int NextGateId;
    public float RouteProgress01;
    public float TravelSpeedPerSecond;
    public float CarriedWealth;
    public ushort FeaturedGoodId;
    public ushort DemandGoodId;
    public uint HopsCompleted;
    public ulong LastArrivalMicroTick;
}

/// <summary>
/// Unmanaged summary snapshot published by <see cref="MultiverseMarketLedgerEngine"/> at 60 Hz.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct MultiverseMarketLedgerSnapshot
{
    public ulong MicroTickIndex;
    public ulong LocalSeedHash;
    public int GoodCount;
    public int GateCount;
    public int PublicGateCount;
    public int ActiveContractCount;
    public ushort MostExploitedGoodId;
    private ushort _pad0;
    public float TotalEmpireWealth;
    public float AggregateTribeUnity01;
    public float AverageScarcityMultiplier;
    public float AverageGlutDecay01;
    public float PeakExploitSaturation01;
    public WanderingMerchantState Merchant;
}

/// <summary>
/// Pure C# multiverse seed-synced adaptive economy, public server gate registry,
/// trade deal ledger, and wandering merchant simulation with 0-byte steady-state GC.
/// </summary>
public sealed class MultiverseMarketLedgerEngine
{
    public const int MaxGoods = 128;
    public const int MaxGates = 64;
    public const int MaxContracts = 128;
    public const int FastLookupCapacity = 2048;

    public const ushort EnchantmentHasteRuneId = 1001;
    public const ushort EnchantmentLifestealSigilId = 1002;
    public const ushort EnchantmentDeepDelveWardId = 1003;
    public const ushort EnchantmentRunicOverchargeId = 1004;

    private const float MinMarketGlutDecay01 = 0.05f;
    private const float MaxScarcityMultiplier = 24.0f;
    private const float BaseSellPayoutRatio = 0.65f;
    private const float MaxArbitrageSellRatio = 0.80f;
    private const float DefaultMerchantSpeedPerSecond = 0.20f; // 1 hop per 5s at 60Hz

    private readonly MultiverseGoodTelemetry[] _goods = new MultiverseGoodTelemetry[MaxGoods];
    private readonly short[] _goodIndexById = new short[FastLookupCapacity];
    private readonly PublicServerGateRecord[] _gates = new PublicServerGateRecord[MaxGates];
    private readonly TradeDealContract[] _contracts = new TradeDealContract[MaxContracts];

    private int _goodCount;
    private int _gateCount;
    private int _contractCount;
    private int _nextGateId = 1;
    private int _nextContractId = 1;
    private ulong _localSeedHash;
    private ulong _rngState = 0x9E3779B97F4A7C15UL;
    private float _totalEmpireWealth;
    private float _aggregateTribeUnity01;
    private WanderingMerchantState _merchant;
    private MultiverseMarketLedgerSnapshot _latestSnapshot;

    public int GoodCount => _goodCount;
    public int GateCount => _gateCount;
    public int ContractCount => _contractCount;
    public float TotalEmpireWealth => _totalEmpireWealth;
    public float AggregateTribeUnity01 => _aggregateTribeUnity01;
    public WanderingMerchantState Merchant => _merchant;
    public MultiverseMarketLedgerSnapshot LatestSnapshot => _latestSnapshot;

    public ReadOnlySpan<MultiverseGoodTelemetry> GoodsSpan => _goods.AsSpan(0, _goodCount);
    public ReadOnlySpan<PublicServerGateRecord> GatesSpan => _gates.AsSpan(0, _gateCount);
    public ReadOnlySpan<TradeDealContract> ContractsSpan => _contracts.AsSpan(0, _contractCount);

    public MultiverseMarketLedgerEngine()
    {
        Array.Fill(_goodIndexById, (short)-1);
    }

    /// <summary>
    /// Initializes or resets the ledger for <paramref name="localSeedHash"/>, preserving or enforcing
    /// launch baseline cost floors so early progression never becomes cheaper later.
    /// </summary>
    public void Initialize(ulong localSeedHash)
    {
        _localSeedHash = localSeedHash == 0UL ? 0x3249654F4F44954UL : localSeedHash;
        _rngState = SplitMix64(_localSeedHash ^ 0xA0761D6478BD642FUL);

        _goodCount = 0;
        _gateCount = 0;
        _contractCount = 0;
        _nextGateId = 1;
        _nextContractId = 1;
        _totalEmpireWealth = 0.0f;
        _aggregateTribeUnity01 = 0.0f;
        Array.Fill(_goodIndexById, (short)-1);

        SeedDefaultCatalog();
        SeedDefaultServerGates();
        InitWanderingMerchant();
        UpdateSnapshot(0UL);
    }

    /// <summary>
    /// Registers a good with an immutable anti-nerf launch baseline floor.
    /// Repeated registration never lowers <see cref="MultiverseGoodTelemetry.BaselineCostFloor"/>.
    /// </summary>
    public int RegisterOrUpdateGood(ushort goodId, float launchBaselineCost, MultiverseGoodCategory category)
    {
        float safeFloor = MathF.Max(1.0f, float.IsFinite(launchBaselineCost) ? launchBaselineCost : 1.0f);
        int idx = FindGoodIndex(goodId);
        if (idx >= 0)
        {
            ref var existing = ref _goods[idx];
            // Anti-Nerf Floor: BaselineCostFloor never drops below launch baseline
            existing.BaselineCostFloor = MathF.Max(existing.BaselineCostFloor, safeFloor);
            RecomputePricing(ref existing);
            return idx;
        }

        if (_goodCount >= MaxGoods)
        {
            return -1;
        }

        idx = _goodCount++;
        ref var created = ref _goods[idx];
        created = new MultiverseGoodTelemetry
        {
            GoodId = goodId,
            Category = category,
            BaselineCostFloor = safeFloor,
            GlobalBuyVolume = 0.0f,
            GlobalSellVolume = 0.0f,
            ExploitSaturation01 = 0.0f,
            AdaptiveScarcityMultiplier = 1.0f,
            MarketGlutDecay01 = 1.0f,
            RecentBuyVelocity = 0.0f,
            RecentSellVelocity = 0.0f,
            DistinctSeedBuyMask = 0u,
            LastTradeMicroTick = 0UL
        };
        RecomputePricing(ref created);

        if (goodId < FastLookupCapacity)
        {
            _goodIndexById[goodId] = (short)idx;
        }

        return idx;
    }

    /// <summary>
    /// Attempts to read telemetry for <paramref name="goodId"/> without allocating.
    /// </summary>
    public bool TryGetGoodTelemetry(ushort goodId, out MultiverseGoodTelemetry telemetry)
    {
        int idx = FindGoodIndex(goodId);
        if (idx < 0)
        {
            telemetry = default;
            return false;
        }

        telemetry = _goods[idx];
        return true;
    }

    /// <summary>
    /// Records a cross-seed purchase for <paramref name="goodId"/>.
    /// Heavy cross-seed buying sharply spikes <see cref="MultiverseGoodTelemetry.AdaptiveScarcityMultiplier"/>
    /// across all seeds without ever removing the item from sale.
    /// </summary>
    public bool RecordGlobalBuy(ulong seedHash, ushort goodId, float volume, ulong microTickIndex, out MultiverseGoodTelemetry updated)
    {
        if (!float.IsFinite(volume) || volume <= 0.0f)
        {
            updated = default;
            return false;
        }

        int idx = FindGoodIndex(goodId);
        if (idx < 0)
        {
            idx = RegisterOrUpdateGood(goodId, 10.0f, MultiverseGoodCategory.Commodity);
            if (idx < 0)
            {
                updated = default;
                return false;
            }
        }

        ref var g = ref _goods[idx];
        uint seedBit = 1u << (int)(MixSeed32(seedHash) & 31u);
        g.DistinctSeedBuyMask |= seedBit;
        int distinctSeeds = BitOperations.PopCount(g.DistinctSeedBuyMask);

        float crossSeedAmplifier = 1.0f + (0.45f * MathF.Max(0, distinctSeeds - 1));
        float categorySensitivity = g.Category switch
        {
            MultiverseGoodCategory.Enchantment => 1.60f,
            MultiverseGoodCategory.Relic => 1.45f,
            MultiverseGoodCategory.Equipment => 1.15f,
            _ => 1.0f
        };

        float weightedVolume = volume * crossSeedAmplifier * categorySensitivity;
        g.GlobalBuyVolume += volume;
        g.RecentBuyVelocity += weightedVolume;
        g.LastTradeMicroTick = microTickIndex;

        float saturationScale = 24.0f + (g.BaselineCostFloor * 0.25f);
        float saturationImpulse = Math.Clamp(weightedVolume / saturationScale, 0.0f, 0.94f);
        g.ExploitSaturation01 = Math.Clamp(
            g.ExploitSaturation01 + ((1.0f - g.ExploitSaturation01) * saturationImpulse),
            0.0f,
            1.0f);

        // Buying also partially absorbs existing sell glut
        g.RecentSellVelocity = MathF.Max(0.0f, g.RecentSellVelocity - (volume * 0.25f));
        RecomputePricing(ref g);

        updated = g;
        return true;
    }

    /// <summary>
    /// Records a merchant sell-dump for <paramref name="goodId"/>.
    /// Mass-selling rapidly crashes <see cref="MultiverseGoodTelemetry.MarketGlutDecay01"/>
    /// and its effective sell payout without removing the item.
    /// </summary>
    public bool RecordGlobalSell(ulong seedHash, ushort goodId, float volume, ulong microTickIndex, out MultiverseGoodTelemetry updated)
    {
        if (!float.IsFinite(volume) || volume <= 0.0f)
        {
            updated = default;
            return false;
        }

        int idx = FindGoodIndex(goodId);
        if (idx < 0)
        {
            idx = RegisterOrUpdateGood(goodId, 10.0f, MultiverseGoodCategory.Commodity);
            if (idx < 0)
            {
                updated = default;
                return false;
            }
        }

        ref var g = ref _goods[idx];
        _ = seedHash; // retained in signature for multi-seed auditing & symmetry
        g.GlobalSellVolume += volume;
        g.RecentSellVelocity += volume;
        g.LastTradeMicroTick = microTickIndex;

        // Rapid hyperbolic glut crash: mass dumps quickly drive MarketGlutDecay01 down toward 0.05f
        float glutPressure = g.RecentSellVelocity * 0.16f;
        g.MarketGlutDecay01 = Math.Clamp(
            1.0f / (1.0f + (glutPressure * glutPressure) + (0.65f * glutPressure)),
            MinMarketGlutDecay01,
            1.0f);

        RecomputePricing(ref g);
        updated = g;
        return true;
    }

    /// <summary>
    /// Registers or updates a linked server gate (<see cref="PublicServerGateRecord"/>) without allocating.
    /// </summary>
    public int RegisterOrUpdateGate(
        int gateId,
        ulong seedHash,
        ReadOnlySpan<char> worldName,
        bool isPublicNotFriendsOnly,
        float tariffRate01,
        float localProsperity01 = 0.25f)
    {
        float safeTariff = Math.Clamp(float.IsFinite(tariffRate01) ? tariffRate01 : 0.05f, 0.0f, 0.50f);
        float safeProsperity = Math.Clamp(float.IsFinite(localProsperity01) ? localProsperity01 : 0.25f, 0.0f, 1.0f);
        ulong safeSeed = seedHash == 0UL ? _localSeedHash : seedHash;

        if (gateId > 0)
        {
            int existingIdx = FindGateIndex(gateId);
            if (existingIdx >= 0)
            {
                ref var existing = ref _gates[existingIdx];
                existing.SeedHash = safeSeed;
                if (!worldName.IsEmpty)
                {
                    existing.WorldName = new FixedString64(worldName);
                }
                existing.IsPublicNotFriendsOnly = isPublicNotFriendsOnly;
                existing.TariffRate01 = safeTariff;
                existing.LocalProsperity01 = safeProsperity;
                return existing.GateId;
            }
        }

        if (_gateCount >= MaxGates)
        {
            return -1;
        }

        int assignedId = gateId > 0 ? gateId : _nextGateId++;
        if (assignedId >= _nextGateId)
        {
            _nextGateId = assignedId + 1;
        }

        ref var gate = ref _gates[_gateCount++];
        gate = new PublicServerGateRecord
        {
            GateId = assignedId,
            SeedHash = safeSeed,
            WorldName = worldName.IsEmpty ? new FixedString64("Seed-Gate") : new FixedString64(worldName),
            IsPublicNotFriendsOnly = isPublicNotFriendsOnly,
            TariffRate01 = safeTariff,
            LocalProsperity01 = safeProsperity,
            CumulativeTradeVolume = 0.0f,
            LastVisitedMicroTick = 0UL
        };

        return assignedId;
    }

    public bool TryGetGate(int gateId, out PublicServerGateRecord gate)
    {
        int idx = FindGateIndex(gateId);
        if (idx < 0)
        {
            gate = default;
            return false;
        }
        gate = _gates[idx];
        return true;
    }

    public bool TrySetGateVisibility(int gateId, bool isPublicNotFriendsOnly)
    {
        int idx = FindGateIndex(gateId);
        if (idx < 0) return false;
        _gates[idx].IsPublicNotFriendsOnly = isPublicNotFriendsOnly;
        return true;
    }

    public bool TrySetGateTariff(int gateId, float tariffRate01)
    {
        int idx = FindGateIndex(gateId);
        if (idx < 0) return false;
        _gates[idx].TariffRate01 = Math.Clamp(float.IsFinite(tariffRate01) ? tariffRate01 : 0.05f, 0.0f, 0.50f);
        return true;
    }

    /// <summary>
    /// Creates a cross-seed <see cref="TradeDealContract"/> targeting an existing gate.
    /// </summary>
    public int CreateTradeDeal(
        ulong sourceSeed,
        int targetGateId,
        ushort goodId,
        float volumePerCycle,
        out TradeDealContract contract)
    {
        int gateIdx = FindGateIndex(targetGateId);
        if (gateIdx < 0 || !float.IsFinite(volumePerCycle) || volumePerCycle <= 0.0f || _contractCount >= MaxContracts)
        {
            contract = default;
            return -1;
        }

        int goodIdx = FindGoodIndex(goodId);
        if (goodIdx < 0)
        {
            goodIdx = RegisterOrUpdateGood(goodId, 12.0f, MultiverseGoodCategory.Commodity);
            if (goodIdx < 0)
            {
                contract = default;
                return -1;
            }
        }

        ref readonly var gate = ref _gates[gateIdx];
        ref readonly var good = ref _goods[goodIdx];

        float netKeepRatio = 1.0f - gate.TariffRate01;
        float prosperityBoost = 1.0f + (0.50f * gate.LocalProsperity01);
        float wealthGain = volumePerCycle * good.BaselineCostFloor * 0.25f * netKeepRatio * prosperityBoost;
        float unityBonus = Math.Clamp(
            (gate.IsPublicNotFriendsOnly ? 0.025f : 0.008f) + (0.0005f * volumePerCycle),
            0.002f,
            0.12f);

        int id = _nextContractId++;
        ref var slot = ref _contracts[_contractCount++];
        slot = new TradeDealContract
        {
            ContractId = id,
            SourceSeed = sourceSeed == 0UL ? _localSeedHash : sourceSeed,
            TargetGateId = targetGateId,
            GoodId = goodId,
            VolumePerCycle = volumePerCycle,
            EmpireWealthGain = wealthGain,
            TribeUnityBonus01 = unityBonus,
            AccumulatedEmpireWealth = 0.0f,
            CyclesCompleted = 0u,
            IsActive = true
        };

        contract = slot;
        return id;
    }

    public bool TryDeactivateTradeDeal(int contractId)
    {
        for (int i = 0; i < _contractCount; i++)
        {
            if (_contracts[i].ContractId == contractId)
            {
                _contracts[i].IsActive = false;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Advances the multiverse ledger, adaptive scarcity/glut relaxation, wandering merchant route,
    /// and trade deal settlement by one discrete simulation tick with 0-byte GC allocation.
    /// </summary>
    public void StepTick(ulong microTickIndex, float dtSeconds = 1.0f / 60.0f)
    {
        float safeDt = Math.Clamp(float.IsFinite(dtSeconds) ? dtSeconds : (1.0f / 60.0f), 0.0001f, 0.25f);

        // 1. Relax transient buy/sell velocity & glut decay, while upholding BaselineCostFloor
        float velDecay = MathF.Exp(-safeDt * 0.08f);
        float satDecay = MathF.Exp(-safeDt * 0.015f);
        float glutRecovery = 1.0f - MathF.Exp(-safeDt * 0.04f);

        for (int i = 0; i < _goodCount; i++)
        {
            ref var g = ref _goods[i];
            g.RecentBuyVelocity *= velDecay;
            g.RecentSellVelocity *= velDecay;
            g.ExploitSaturation01 = Math.Clamp(g.ExploitSaturation01 * satDecay, 0.0f, 1.0f);

            // Market glut recovers slowly toward 1.0 when dumping stops
            float targetGlut = Math.Clamp(
                1.0f / (1.0f + (g.RecentSellVelocity * g.RecentSellVelocity * 0.0256f) + (0.104f * g.RecentSellVelocity)),
                MinMarketGlutDecay01,
                1.0f);
            g.MarketGlutDecay01 = Math.Clamp(
                g.MarketGlutDecay01 + ((targetGlut - g.MarketGlutDecay01) * glutRecovery),
                MinMarketGlutDecay01,
                1.0f);

            RecomputePricing(ref g);
        }

        // 2. Gentle gate prosperity homeostasis
        float prosperityDecay = safeDt * 0.0005f;
        for (int i = 0; i < _gateCount; i++)
        {
            _gates[i].LocalProsperity01 = Math.Clamp(_gates[i].LocalProsperity01 - prosperityDecay, 0.05f, 1.0f);
        }

        // 3. Advance Wandering Merchant across linked Public Server Gates
        if (_gateCount > 0)
        {
            _merchant.RouteProgress01 += _merchant.TravelSpeedPerSecond * safeDt;
            if (_merchant.RouteProgress01 >= 1.0f)
            {
                _merchant.RouteProgress01 -= MathF.Floor(_merchant.RouteProgress01);
                ProcessWanderingMerchantArrival(microTickIndex);
            }
        }

        UpdateSnapshot(microTickIndex);
    }

    private void ProcessWanderingMerchantArrival(ulong microTickIndex)
    {
        int arrivalGateId = _merchant.NextGateId;
        int gateIdx = FindGateIndex(arrivalGateId);
        if (gateIdx < 0)
        {
            gateIdx = 0;
            arrivalGateId = _gates[0].GateId;
        }

        _merchant.CurrentGateId = arrivalGateId;
        _merchant.HopsCompleted++;
        _merchant.LastArrivalMicroTick = microTickIndex;

        ref var gate = ref _gates[gateIdx];
        gate.LastVisitedMicroTick = microTickIndex;

        // Execute all active TradeDealContracts bound to this gate
        for (int c = 0; c < _contractCount; c++)
        {
            ref var deal = ref _contracts[c];
            if (!deal.IsActive || deal.TargetGateId != arrivalGateId)
            {
                continue;
            }

            // Public gates execute full trade cycle; friends-only gates yield reduced public synergy
            float visibilityScale = gate.IsPublicNotFriendsOnly ? 1.0f : 0.40f;
            float cycleWealth = deal.EmpireWealthGain * visibilityScale * (1.0f + (0.25f * gate.LocalProsperity01));
            float cycleUnity = deal.TribeUnityBonus01 * visibilityScale;

            deal.AccumulatedEmpireWealth += cycleWealth;
            deal.CyclesCompleted++;

            _totalEmpireWealth += cycleWealth;
            _merchant.CarriedWealth += cycleWealth * 0.25f;
            _aggregateTribeUnity01 = Math.Clamp(_aggregateTribeUnity01 + cycleUnity, 0.0f, 1.0f);

            gate.LocalProsperity01 = Math.Clamp(gate.LocalProsperity01 + 0.025f, 0.05f, 1.0f);
            gate.CumulativeTradeVolume += deal.VolumePerCycle;
        }

        // Merchant ambiently arbitrages featured surplus vs scarce demand
        RefreshMerchantGoods();
        _merchant.NextGateId = SelectNextMerchantGate(arrivalGateId);
    }

    private void RefreshMerchantGoods()
    {
        if (_goodCount == 0) return;

        ushort bestSurplusId = _goods[0].GoodId;
        float lowestSaturation = float.MaxValue;
        ushort highestDemandId = _goods[0].GoodId;
        float highestScarcity = -1.0f;

        for (int i = 0; i < _goodCount; i++)
        {
            ref readonly var g = ref _goods[i];
            if (g.ExploitSaturation01 < lowestSaturation)
            {
                lowestSaturation = g.ExploitSaturation01;
                bestSurplusId = g.GoodId;
            }
            if (g.AdaptiveScarcityMultiplier > highestScarcity)
            {
                highestScarcity = g.AdaptiveScarcityMultiplier;
                highestDemandId = g.GoodId;
            }
        }

        _merchant.FeaturedGoodId = bestSurplusId;
        _merchant.DemandGoodId = highestDemandId;
    }

    private int SelectNextMerchantGate(int currentGateId)
    {
        if (_gateCount <= 1)
        {
            return _gateCount == 1 ? _gates[0].GateId : -1;
        }

        // Prioritize PublicServer gates over FriendsOnly gates
        int publicCount = 0;
        for (int i = 0; i < _gateCount; i++)
        {
            if (_gates[i].IsPublicNotFriendsOnly && _gates[i].GateId != currentGateId)
            {
                publicCount++;
            }
        }

        if (publicCount > 0)
        {
            int pick = (int)(NextRandomUInt64() % (uint)publicCount);
            for (int i = 0; i < _gateCount; i++)
            {
                if (_gates[i].IsPublicNotFriendsOnly && _gates[i].GateId != currentGateId)
                {
                    if (pick == 0) return _gates[i].GateId;
                    pick--;
                }
            }
        }

        int curIdx = FindGateIndex(currentGateId);
        int nextIdx = (curIdx + 1) % _gateCount;
        return _gates[nextIdx].GateId;
    }

    private void RecomputePricing(ref MultiverseGoodTelemetry g)
    {
        float sat = g.ExploitSaturation01;
        float velTerm = MathF.Min(8.0f, g.RecentBuyVelocity * 0.06f);
        g.AdaptiveScarcityMultiplier = Math.Clamp(
            1.0f + (16.0f * sat * sat) + (3.5f * sat) + velTerm,
            1.0f,
            MaxScarcityMultiplier);

        // Anti-Nerf Floor: EffectiveCost can NEVER drop below BaselineCostFloor
        g.EffectiveCost = MathF.Max(g.BaselineCostFloor, g.BaselineCostFloor * g.AdaptiveScarcityMultiplier);

        float baseSell = g.BaselineCostFloor * BaseSellPayoutRatio;
        float decayedSell = baseSell * g.MarketGlutDecay01;
        g.EffectiveSellPayout = MathF.Min(g.EffectiveCost * MaxArbitrageSellRatio, MathF.Max(0.01f, decayedSell));
    }

    private void SeedDefaultCatalog()
    {
        for (int i = 0; i < MarketGoods.Count; i++)
        {
            var mg = (MarketGood)i;
            ushort id = (ushort)MarketGoods.ArchetypeOf(mg);
            float floor = MathF.Max(2.0f, MarketGoods.UnitCost(mg));
            var cat = mg == MarketGood.RuneStone ? MultiverseGoodCategory.Enchantment : MultiverseGoodCategory.Commodity;
            RegisterOrUpdateGood(id, floor, cat);
        }

        RegisterOrUpdateGood((ushort)SimItemArchetypeId.IronPickaxe, 14.0f, MultiverseGoodCategory.Equipment);
        RegisterOrUpdateGood((ushort)SimItemArchetypeId.AdamantineBlade, 120.0f, MultiverseGoodCategory.Relic);
        RegisterOrUpdateGood((ushort)SimItemArchetypeId.RunicMoodResonator, 85.0f, MultiverseGoodCategory.Relic);
        RegisterOrUpdateGood((ushort)SimItemArchetypeId.EmberHeartAmulet, 160.0f, MultiverseGoodCategory.Relic);

        RegisterOrUpdateGood(EnchantmentHasteRuneId, 35.0f, MultiverseGoodCategory.Enchantment);
        RegisterOrUpdateGood(EnchantmentLifestealSigilId, 48.0f, MultiverseGoodCategory.Enchantment);
        RegisterOrUpdateGood(EnchantmentDeepDelveWardId, 28.0f, MultiverseGoodCategory.Enchantment);
        RegisterOrUpdateGood(EnchantmentRunicOverchargeId, 64.0f, MultiverseGoodCategory.Enchantment);
    }

    private void SeedDefaultServerGates()
    {
        int homeGate = RegisterOrUpdateGate(1, _localSeedHash, "Origin-Citadel", isPublicNotFriendsOnly: true, tariffRate01: 0.04f, localProsperity01: 0.55f);
        int freeportGate = RegisterOrUpdateGate(2, _localSeedHash ^ 0x51A7E221UL, "Basalt-Freeport", isPublicNotFriendsOnly: true, tariffRate01: 0.06f, localProsperity01: 0.45f);
        int sanctumGate = RegisterOrUpdateGate(3, _localSeedHash ^ 0x99F4C310UL, "Obsidian-Sanctum", isPublicNotFriendsOnly: false, tariffRate01: 0.02f, localProsperity01: 0.35f);

        if (homeGate > 0 && freeportGate > 0)
        {
            CreateTradeDeal(_localSeedHash, freeportGate, (ushort)SimItemArchetypeId.ForgedMetalIngot, 12.0f, out _);
            CreateTradeDeal(_localSeedHash, homeGate, (ushort)SimItemArchetypeId.GraniteVoxelBlock, 18.0f, out _);
            if (sanctumGate > 0)
            {
                CreateTradeDeal(_localSeedHash, sanctumGate, (ushort)SimItemArchetypeId.Runestone, 4.0f, out _);
            }
        }
    }

    private void InitWanderingMerchant()
    {
        int firstGate = _gateCount > 0 ? _gates[0].GateId : -1;
        int secondGate = _gateCount > 1 ? _gates[1].GateId : firstGate;
        _merchant = new WanderingMerchantState
        {
            MerchantId = 1,
            CurrentGateId = firstGate,
            NextGateId = secondGate,
            RouteProgress01 = 0.0f,
            TravelSpeedPerSecond = DefaultMerchantSpeedPerSecond,
            CarriedWealth = 100.0f,
            FeaturedGoodId = (ushort)SimItemArchetypeId.GraniteVoxelBlock,
            DemandGoodId = (ushort)SimItemArchetypeId.Runestone,
            HopsCompleted = 0u,
            LastArrivalMicroTick = 0UL
        };
    }

    private void UpdateSnapshot(ulong microTickIndex)
    {
        int publicGates = 0;
        for (int i = 0; i < _gateCount; i++)
        {
            if (_gates[i].IsPublicNotFriendsOnly) publicGates++;
        }

        int activeContracts = 0;
        for (int i = 0; i < _contractCount; i++)
        {
            if (_contracts[i].IsActive) activeContracts++;
        }

        float sumScarcity = 0.0f;
        float sumGlut = 0.0f;
        float peakSat = -1.0f;
        ushort mostExploited = 0;
        for (int i = 0; i < _goodCount; i++)
        {
            ref readonly var g = ref _goods[i];
            sumScarcity += g.AdaptiveScarcityMultiplier;
            sumGlut += g.MarketGlutDecay01;
            if (g.ExploitSaturation01 > peakSat)
            {
                peakSat = g.ExploitSaturation01;
                mostExploited = g.GoodId;
            }
        }

        float invGoods = _goodCount > 0 ? 1.0f / _goodCount : 1.0f;
        _latestSnapshot = new MultiverseMarketLedgerSnapshot
        {
            MicroTickIndex = microTickIndex,
            LocalSeedHash = _localSeedHash,
            GoodCount = _goodCount,
            GateCount = _gateCount,
            PublicGateCount = publicGates,
            ActiveContractCount = activeContracts,
            MostExploitedGoodId = mostExploited,
            TotalEmpireWealth = _totalEmpireWealth,
            AggregateTribeUnity01 = _aggregateTribeUnity01,
            AverageScarcityMultiplier = _goodCount > 0 ? sumScarcity * invGoods : 1.0f,
            AverageGlutDecay01 = _goodCount > 0 ? sumGlut * invGoods : 1.0f,
            PeakExploitSaturation01 = MathF.Max(0.0f, peakSat),
            Merchant = _merchant
        };
    }

    private int FindGoodIndex(ushort goodId)
    {
        if (goodId < FastLookupCapacity)
        {
            return _goodIndexById[goodId];
        }
        for (int i = 0; i < _goodCount; i++)
        {
            if (_goods[i].GoodId == goodId) return i;
        }
        return -1;
    }

    private int FindGateIndex(int gateId)
    {
        for (int i = 0; i < _gateCount; i++)
        {
            if (_gates[i].GateId == gateId) return i;
        }
        return -1;
    }

    private ulong NextRandomUInt64()
    {
        _rngState += 0x9E3779B97F4A7C15UL;
        return SplitMix64(_rngState);
    }

    private static ulong SplitMix64(ulong x)
    {
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    private static uint MixSeed32(ulong seed)
    {
        ulong mixed = SplitMix64(seed);
        return (uint)(mixed ^ (mixed >> 32));
    }
}
