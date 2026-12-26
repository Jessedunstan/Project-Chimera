using System;
using System.Globalization;
using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Presentation;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation worker bridge for the Multiverse Seed-Synced Adaptive Economy,
/// Public Server Gates, Cross-Seed Trade Deals, and the Wandering Merchant.
/// Guarantees 0-byte steady-state GC via pre-allocated ping-pong <see cref="DoubleBufferedSnapshot{T}"/>.
/// </summary>
public partial class MainWorld
{
    private sealed class MultiverseEconomySnapshotFrame
    {
        public MultiverseMarketLedgerSnapshot Summary;
        public readonly MultiverseGoodTelemetry[] Goods = new MultiverseGoodTelemetry[MultiverseMarketLedgerEngine.MaxGoods];
        public readonly PublicServerGateRecord[] Gates = new PublicServerGateRecord[MultiverseMarketLedgerEngine.MaxGates];
        public readonly TradeDealContract[] Contracts = new TradeDealContract[MultiverseMarketLedgerEngine.MaxContracts];
        public int GoodCount;
        public int GateCount;
        public int ContractCount;
        public bool Initialized;
    }

    private readonly object _multiverseEconomyLock = new();
    private readonly MultiverseMarketLedgerEngine _multiverseLedger = new();
    private readonly MultiverseEconomySnapshotFrame[] _multiverseSnapshotFrames =
    {
        new MultiverseEconomySnapshotFrame(),
        new MultiverseEconomySnapshotFrame()
    };
    private DoubleBufferedSnapshot<MultiverseEconomySnapshotFrame>? _multiverseSnapshotBuffer;
    private int _multiverseSnapshotBufIdx;
    private bool _multiverseEconomyInitialized;

    /// <summary>
    /// Initializes the multiverse market ledger, launch anti-nerf baselines, default server gates,
    /// initial cross-seed trade deals, and lock-free snapshot buffer.
    /// </summary>
    private void InitializeMultiverseEconomy()
    {
        _multiverseSnapshotBuffer ??= new DoubleBufferedSnapshot<MultiverseEconomySnapshotFrame>(_multiverseSnapshotFrames[0]);

        lock (_multiverseEconomyLock)
        {
            if (_multiverseEconomyInitialized) return;

            ulong seedHash = _config.Seed == 0UL ? 0x3249654F4F44954UL : _config.Seed;
            _multiverseLedger.Initialize(seedHash);
            PublishMultiverseSnapshotLocked();
            _multiverseEconomyInitialized = true;
        }

        var snap = _multiverseSnapshotBuffer.Current.Summary;
        GD.Print(
            $"[Chimera.MultiverseEconomy] Initialized seed={snap.LocalSeedHash:X}: " +
            $"{snap.GoodCount} goods, {snap.GateCount} gates ({snap.PublicGateCount} public), " +
            $"{snap.ActiveContractCount} trade deals, merchant at Gate #{snap.Merchant.CurrentGateId}.");
    }

    /// <summary>
    /// 60 Hz simulation worker hook: advances adaptive scarcity/glut dynamics, server gate prosperity,
    /// wandering merchant hops, and trade deal settlement with 0-byte steady-state GC.
    /// </summary>
    private void StepMultiverseEconomy(ulong microTickIndex)
    {
        if (!_multiverseEconomyInitialized)
        {
            InitializeMultiverseEconomy();
        }

        lock (_multiverseEconomyLock)
        {
            _multiverseLedger.StepTick(microTickIndex, 1.0f / 60.0f);
            PublishMultiverseSnapshotLocked();
        }
    }

    /// <summary>
    /// Command Chat router for <c>/multiverse</c>, <c>/gate</c>, and <c>/tradedeal</c>.
    /// </summary>
    private bool TryHandleMultiverseEconomyCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;

        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/multiverse" && verb != "/gate" && verb != "/tradedeal")
        {
            return false;
        }

        if (!_multiverseEconomyInitialized)
        {
            InitializeMultiverseEconomy();
        }

        return verb switch
        {
            "/multiverse" => HandleMultiverseCommand(parts),
            "/gate" => HandleGateCommand(parts),
            "/tradedeal" => HandleTradeDealCommand(parts),
            _ => false
        };
    }

    private bool HandleMultiverseCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "buy":
            {
                ushort goodId = parts.Length >= 3 ? ParseMultiverseGoodId(parts[2]) : (ushort)SimItemArchetypeId.Runestone;
                float units = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float u) ? u : 15.0f;
                ulong seedHash = parts.Length >= 5 ? ParseSeedToken(parts[4]) : _config.Seed ^ 0xA5A5F00DUL;

                MultiverseGoodTelemetry before, after;
                bool ok;
                lock (_multiverseEconomyLock)
                {
                    _multiverseLedger.TryGetGoodTelemetry(goodId, out before);
                    ok = _multiverseLedger.RecordGlobalBuy(seedHash, goodId, units, _multiverseLedger.LatestSnapshot.MicroTickIndex, out after);
                    PublishMultiverseSnapshotLocked();
                }

                if (!ok)
                {
                    _commandChat?.AddLogMessage("[color=#ff8a80]⚠ /multiverse buy:[/color] Invalid volume or good capacity full.");
                    return true;
                }

                _commandChat?.AddLogMessage(
                    $"[color=#ffd54f]📈 /multiverse buy:[/color] {FormatGoodName(goodId)} x{units:F0} (seed={seedHash:X}) | " +
                    $"Sat {before.ExploitSaturation01:F2}->{after.ExploitSaturation01:F2} | " +
                    $"Scarcity x{before.AdaptiveScarcityMultiplier:F2}->x{after.AdaptiveScarcityMultiplier:F2} | " +
                    $"Cost {after.EffectiveCost:F1} (Floor={after.BaselineCostFloor:F1}).");
                return true;
            }

            case "sell":
            {
                ushort goodId = parts.Length >= 3 ? ParseMultiverseGoodId(parts[2]) : (ushort)SimItemArchetypeId.GraniteVoxelBlock;
                float units = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float u) ? u : 30.0f;
                ulong seedHash = parts.Length >= 5 ? ParseSeedToken(parts[4]) : _config.Seed;

                MultiverseGoodTelemetry before, after;
                bool ok;
                lock (_multiverseEconomyLock)
                {
                    _multiverseLedger.TryGetGoodTelemetry(goodId, out before);
                    ok = _multiverseLedger.RecordGlobalSell(seedHash, goodId, units, _multiverseLedger.LatestSnapshot.MicroTickIndex, out after);
                    PublishMultiverseSnapshotLocked();
                }

                if (!ok)
                {
                    _commandChat?.AddLogMessage("[color=#ff8a80]⚠ /multiverse sell:[/color] Invalid volume or good capacity full.");
                    return true;
                }

                _commandChat?.AddLogMessage(
                    $"[color=#ffab91]📉 /multiverse sell:[/color] {FormatGoodName(goodId)} x{units:F0} | " +
                    $"GlutDecay {before.MarketGlutDecay01:F2}->{after.MarketGlutDecay01:F2} | " +
                    $"SellPayout {before.EffectiveSellPayout:F2}->{after.EffectiveSellPayout:F2} " +
                    $"(Floor={after.BaselineCostFloor:F1}).");
                return true;
            }

            case "good":
            {
                ushort goodId = parts.Length >= 3 ? ParseMultiverseGoodId(parts[2]) : (ushort)SimItemArchetypeId.Runestone;
                MultiverseGoodTelemetry t;
                bool found;
                lock (_multiverseEconomyLock)
                {
                    found = _multiverseLedger.TryGetGoodTelemetry(goodId, out t);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a80]⚠ /multiverse good:[/color] Good #{goodId} not registered.");
                    return true;
                }

                _commandChat?.AddLogMessage(
                    $"[color=#80deea]⚖ {FormatGoodName(goodId)} (#{goodId}, {t.Category}):[/color] " +
                    $"BuyVol={t.GlobalBuyVolume:F0}, SellVol={t.GlobalSellVolume:F0}, Sat={t.ExploitSaturation01:F2}, " +
                    $"Scarcity=x{t.AdaptiveScarcityMultiplier:F2}, GlutDecay={t.MarketGlutDecay01:F2}, " +
                    $"Cost={t.EffectiveCost:F1} >= Floor={t.BaselineCostFloor:F1}, SellPayout={t.EffectiveSellPayout:F2}.");
                return true;
            }

            case "merchant":
            {
                var snap = _multiverseSnapshotBuffer!.Current.Summary;
                var m = snap.Merchant;
                _commandChat?.AddLogMessage(
                    $"[color=#ce93d8]🐪 Wandering Merchant #{m.MerchantId}:[/color] " +
                    $"Gate #{m.CurrentGateId} -> #{m.NextGateId} ({m.RouteProgress01 * 100.0f:F0}%), " +
                    $"Hops={m.HopsCompleted}, Wealth={m.CarriedWealth:F1}, " +
                    $"Featured={FormatGoodName(m.FeaturedGoodId)}, Demand={FormatGoodName(m.DemandGoodId)}.");
                return true;
            }

            case "step":
            {
                int ticks = parts.Length >= 3 && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int t)
                    ? Math.Clamp(t, 1, 3600)
                    : 60;
                lock (_multiverseEconomyLock)
                {
                    ulong tickBase = _multiverseLedger.LatestSnapshot.MicroTickIndex;
                    for (int i = 1; i <= ticks; i++)
                    {
                        _multiverseLedger.StepTick(tickBase + (ulong)i, 1.0f / 60.0f);
                    }
                    PublishMultiverseSnapshotLocked();
                }

                var snap = _multiverseSnapshotBuffer!.Current.Summary;
                _commandChat?.AddLogMessage(
                    $"[color=#a5d6a7]⏩ /multiverse step:[/color] +{ticks} ticks | Wealth={snap.TotalEmpireWealth:F1}, " +
                    $"Unity={snap.AggregateTribeUnity01 * 100.0f:F1}%, Hops={snap.Merchant.HopsCompleted}.");
                return true;
            }

            default:
            {
                var frame = _multiverseSnapshotBuffer!.Current;
                var s = frame.Summary;
                _commandChat?.AddLogMessage(
                    $"[color=#81d4fa]🌐 Multiverse Ledger (Seed {s.LocalSeedHash:X}):[/color] " +
                    $"Goods={s.GoodCount}, Gates={s.GateCount} ({s.PublicGateCount} public), Deals={s.ActiveContractCount} | " +
                    $"EmpireWealth={s.TotalEmpireWealth:F1}, TribeUnity={s.AggregateTribeUnity01 * 100.0f:F1}% | " +
                    $"AvgScarcity=x{s.AverageScarcityMultiplier:F2}, AvgGlutDecay={s.AverageGlutDecay01:F2}, " +
                    $"PeakSat={s.PeakExploitSaturation01:F2} ({FormatGoodName(s.MostExploitedGoodId)}).");
                return true;
            }
        }
    }

    private bool HandleGateCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "list";

        switch (sub)
        {
            case "add":
            {
                string worldName = parts.Length >= 3 ? parts[2] : "Frontier-Gate";
                ulong seedHash = parts.Length >= 4 ? ParseSeedToken(parts[3]) : (_config.Seed ^ (ulong)(worldName.GetHashCode() & 0xFFFF));
                bool isPublic = parts.Length < 5 || !parts[4].Equals("friends", StringComparison.OrdinalIgnoreCase);
                float tariff = parts.Length >= 6 && float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float tr)
                    ? tr
                    : 0.05f;

                int gateId;
                lock (_multiverseEconomyLock)
                {
                    gateId = _multiverseLedger.RegisterOrUpdateGate(0, seedHash, worldName.AsSpan(), isPublic, tariff, 0.35f);
                    PublishMultiverseSnapshotLocked();
                }

                if (gateId < 0)
                {
                    _commandChat?.AddLogMessage("[color=#ff8a80]⚠ /gate add:[/color] Gate registry full.");
                    return true;
                }

                _commandChat?.AddLogMessage(
                    $"[color=#80cbc4]⛩ /gate add:[/color] Gate #{gateId} '{worldName}' (seed={seedHash:X}, " +
                    $"scope={(isPublic ? "Public" : "FriendsOnly")}, tariff={tariff * 100.0f:F1}%).");
                return true;
            }

            case "public":
            case "friends":
            case "visibility":
            {
                int gateId = parts.Length >= 3 && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gid) ? gid : 1;
                bool isPublic = sub == "public" ||
                                (sub == "visibility" && (parts.Length < 4 || !parts[3].Equals("friends", StringComparison.OrdinalIgnoreCase)));
                bool ok;
                lock (_multiverseEconomyLock)
                {
                    ok = _multiverseLedger.TrySetGateVisibility(gateId, isPublic);
                    PublishMultiverseSnapshotLocked();
                }

                _commandChat?.AddLogMessage(ok
                    ? $"[color=#80deea]⛩ /gate visibility:[/color] Gate #{gateId} -> {(isPublic ? "PublicServer" : "FriendsOnly")}."
                    : $"[color=#ff8a80]⚠ /gate:[/color] Gate #{gateId} not found.");
                return true;
            }

            case "tariff":
            {
                int gateId = parts.Length >= 3 && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gid) ? gid : 1;
                float tariff = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float tr) ? tr : 0.05f;
                bool ok;
                lock (_multiverseEconomyLock)
                {
                    ok = _multiverseLedger.TrySetGateTariff(gateId, tariff);
                    PublishMultiverseSnapshotLocked();
                }

                _commandChat?.AddLogMessage(ok
                    ? $"[color=#ffd54f]⛩ /gate tariff:[/color] Gate #{gateId} tariff set to {Math.Clamp(tariff, 0.0f, 0.50f) * 100.0f:F1}%."
                    : $"[color=#ff8a80]⚠ /gate:[/color] Gate #{gateId} not found.");
                return true;
            }

            default:
            {
                var frame = _multiverseSnapshotBuffer!.Current;
                _commandChat?.AddLogMessage($"[color=#80cbc4]⛩ Server Gates ({frame.GateCount}):[/color]");
                int shown = Math.Min(frame.GateCount, 8);
                for (int i = 0; i < shown; i++)
                {
                    ref readonly var g = ref frame.Gates[i];
                    _commandChat?.AddLogMessage(
                        $"  • Gate #{g.GateId} '{g.WorldName}' | {(g.IsPublicNotFriendsOnly ? "Public" : "FriendsOnly")} | " +
                        $"Tariff={g.TariffRate01 * 100.0f:F1}% | Prosperity={g.LocalProsperity01 * 100.0f:F0}% | Vol={g.CumulativeTradeVolume:F0}");
                }
                return true;
            }
        }
    }

    private bool HandleTradeDealCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "list";

        switch (sub)
        {
            case "create":
            {
                int targetGateId = parts.Length >= 3 && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gid) ? gid : 2;
                ushort goodId = parts.Length >= 4 ? ParseMultiverseGoodId(parts[3]) : (ushort)SimItemArchetypeId.ForgedMetalIngot;
                float vol = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 10.0f;
                ulong sourceSeed = parts.Length >= 6 ? ParseSeedToken(parts[5]) : _config.Seed;

                int dealId;
                TradeDealContract deal;
                lock (_multiverseEconomyLock)
                {
                    dealId = _multiverseLedger.CreateTradeDeal(sourceSeed, targetGateId, goodId, vol, out deal);
                    PublishMultiverseSnapshotLocked();
                }

                if (dealId < 0)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a80]⚠ /tradedeal create:[/color] Unknown gate #{targetGateId} or invalid volume.");
                    return true;
                }

                _commandChat?.AddLogMessage(
                    $"[color=#aed581]🤝 /tradedeal create:[/color] Deal #{deal.ContractId} -> Gate #{deal.TargetGateId} " +
                    $"({FormatGoodName(deal.GoodId)} x{deal.VolumePerCycle:F0}/cycle, +{deal.EmpireWealthGain:F1} wealth, " +
                    $"+{deal.TribeUnityBonus01 * 100.0f:F2}% unity).");
                return true;
            }

            case "cancel":
            {
                int dealId = parts.Length >= 3 && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int did) ? did : 1;
                bool ok;
                lock (_multiverseEconomyLock)
                {
                    ok = _multiverseLedger.TryDeactivateTradeDeal(dealId);
                    PublishMultiverseSnapshotLocked();
                }

                _commandChat?.AddLogMessage(ok
                    ? $"[color=#ffab91]🤝 /tradedeal cancel:[/color] Deactivated Deal #{dealId}."
                    : $"[color=#ff8a80]⚠ /tradedeal:[/color] Deal #{dealId} not found.");
                return true;
            }

            default:
            {
                var frame = _multiverseSnapshotBuffer!.Current;
                _commandChat?.AddLogMessage($"[color=#aed581]🤝 Trade Deal Contracts ({frame.ContractCount}):[/color]");
                int shown = Math.Min(frame.ContractCount, 8);
                for (int i = 0; i < shown; i++)
                {
                    ref readonly var d = ref frame.Contracts[i];
                    _commandChat?.AddLogMessage(
                        $"  • Deal #{d.ContractId} [{(d.IsActive ? "ACTIVE" : "PAUSED")}] -> Gate #{d.TargetGateId} | " +
                        $"{FormatGoodName(d.GoodId)} x{d.VolumePerCycle:F0} | +{d.EmpireWealthGain:F1}/cyc | " +
                        $"Cycles={d.CyclesCompleted} | Earned={d.AccumulatedEmpireWealth:F1}");
                }
                return true;
            }
        }
    }

    private void PublishMultiverseSnapshotLocked()
    {
        if (_multiverseSnapshotBuffer == null) return;

        _multiverseSnapshotBufIdx = 1 - _multiverseSnapshotBufIdx;
        MultiverseEconomySnapshotFrame frame = _multiverseSnapshotFrames[_multiverseSnapshotBufIdx];

        frame.Summary = _multiverseLedger.LatestSnapshot;

        var goods = _multiverseLedger.GoodsSpan;
        frame.GoodCount = goods.Length;
        goods.CopyTo(frame.Goods);

        var gates = _multiverseLedger.GatesSpan;
        frame.GateCount = gates.Length;
        gates.CopyTo(frame.Gates);

        var contracts = _multiverseLedger.ContractsSpan;
        frame.ContractCount = contracts.Length;
        contracts.CopyTo(frame.Contracts);

        frame.Initialized = true;
        _multiverseSnapshotBuffer.Publish(frame);
    }

    private static ushort ParseMultiverseGoodId(string token)
    {
        if (ushort.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort numeric))
        {
            return numeric;
        }

        string norm = token.Trim().ToLowerInvariant();
        return norm switch
        {
            "grain" or "wheat" => (ushort)SimItemArchetypeId.CaveWheatSheaf,
            "timber" or "wood" => (ushort)SimItemArchetypeId.TimberWoodLog,
            "stone" or "granite" => (ushort)SimItemArchetypeId.GraniteVoxelBlock,
            "metal" or "ingot" => (ushort)SimItemArchetypeId.ForgedMetalIngot,
            "gems" or "gem" => (ushort)SimItemArchetypeId.RoughGemstone,
            "fish" => (ushort)SimItemArchetypeId.DriedSeaFish,
            "watergear" or "bladder" => (ushort)SimItemArchetypeId.DiverAirBladder,
            "runestone" or "rune" => (ushort)SimItemArchetypeId.Runestone,
            "pickaxe" => (ushort)SimItemArchetypeId.IronPickaxe,
            "adamantine" or "blade" => (ushort)SimItemArchetypeId.AdamantineBlade,
            "resonator" => (ushort)SimItemArchetypeId.RunicMoodResonator,
            "amulet" => (ushort)SimItemArchetypeId.EmberHeartAmulet,
            "haste" => MultiverseMarketLedgerEngine.EnchantmentHasteRuneId,
            "lifesteal" => MultiverseMarketLedgerEngine.EnchantmentLifestealSigilId,
            "ward" => MultiverseMarketLedgerEngine.EnchantmentDeepDelveWardId,
            "overcharge" => MultiverseMarketLedgerEngine.EnchantmentRunicOverchargeId,
            _ => Enum.TryParse<SimItemArchetypeId>(token, ignoreCase: true, out var arch)
                ? (ushort)arch
                : (ushort)SimItemArchetypeId.Runestone
        };
    }

    private static ulong ParseSeedToken(string token)
    {
        if (ulong.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong hex))
        {
            return hex == 0UL ? 1UL : hex;
        }
        if (ulong.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong dec))
        {
            return dec == 0UL ? 1UL : dec;
        }
        return (ulong)Math.Abs(token.GetHashCode()) + 1UL;
    }

    private static string FormatGoodName(ushort goodId)
    {
        return goodId switch
        {
            MultiverseMarketLedgerEngine.EnchantmentHasteRuneId => "Enchant:HasteRune",
            MultiverseMarketLedgerEngine.EnchantmentLifestealSigilId => "Enchant:LifestealSigil",
            MultiverseMarketLedgerEngine.EnchantmentDeepDelveWardId => "Enchant:DeepDelveWard",
            MultiverseMarketLedgerEngine.EnchantmentRunicOverchargeId => "Enchant:RunicOvercharge",
            _ => Enum.IsDefined(typeof(SimItemArchetypeId), goodId)
                ? ((SimItemArchetypeId)goodId).ToString()
                : $"Good#{goodId}"
        };
    }
}
