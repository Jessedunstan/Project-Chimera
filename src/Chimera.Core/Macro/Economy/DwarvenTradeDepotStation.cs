using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Economy;

/// <summary>
/// Status of the merchant caravan visiting the trade depot.
/// </summary>
public enum TradeDepotCaravanStatus : byte
{
    Absent = 0,
    Approaching = 1,
    Stationed = 2,
    PackingUp = 3,
    Departed = 4
}

/// <summary>
/// Canonical trade commodity category for Dwarf Fortress barter economics.
/// </summary>
public enum TradeCommodityKind : ushort
{
    None = 0,
    RawOreHematite = 1,
    RawOreCassiterite = 2,
    MetalIngotBronze = 3,
    MetalIngotIron = 4,
    MetalIngotGold = 5,
    MetalIngotSteel = 6,
    DwarvenAle = 7,
    PlumpHelmetCrop = 8,
    CaveWheatCrop = 9,
    SporeGasMask = 10,
    CutGemsSapphire = 11,
    ToolIronPickaxe = 12,
    HuntingCrossbow = 13,
    CrossbowBolts = 14,
    HerbalTincture = 15,
    MasterworkArtifact = 16,
    WoodenGoods = 17
}

/// <summary>
/// Unmanaged trade inventory slot (12 bytes, Pack = 4).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TradeDepotSlot
{
    public ushort CommodityKind;
    public ushort Quantity;
    public float UnitBaseValue;
    public float UnitWeightKg;

    public bool IsEmpty => Quantity == 0 || CommodityKind == 0;
    public float TotalValue => UnitBaseValue * Quantity;
    public float TotalWeight => UnitWeightKg * Quantity;

    public TradeDepotSlot(ushort commodityKind, ushort quantity, float unitBaseValue, float unitWeightKg)
    {
        CommodityKind = commodityKind;
        Quantity = quantity;
        UnitBaseValue = unitBaseValue;
        UnitWeightKg = unitWeightKg;
    }
}

/// <summary>
/// Unmanaged Trade Depot state tracking anchored position, seasonal caravan state, appraisal skill,
/// and discrete barter ledger (236 bytes, Pack = 4, 0-byte GC alloc).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DwarvenTradeDepotState
{
    public Vector3 AnchorPosition;
    public TradeDepotCaravanStatus CaravanStatus;
    public DfCaravanSeason ActiveSeason;
    public byte BrokerAppraisalSkill; // 0..100
    public byte Flags; // 0x1 = CaravanPresent, 0x2 = TradeFinalized, 0x4 = Offended

    public float CaravanTimerSeconds;
    public float CaravanStayDurationSeconds;
    public float MinimumProfitMargin; // e.g. 1.15f
    public float TotalDepotValue;
    public float TotalCaravanValue;
    public float TotalOfferedValue;
    public float TotalRequestedValue;

    // Fixed capacity: 8 colony depot inventory slots
    public TradeDepotSlot DepotSlot0;
    public TradeDepotSlot DepotSlot1;
    public TradeDepotSlot DepotSlot2;
    public TradeDepotSlot DepotSlot3;
    public TradeDepotSlot DepotSlot4;
    public TradeDepotSlot DepotSlot5;
    public TradeDepotSlot DepotSlot6;
    public TradeDepotSlot DepotSlot7;

    // Fixed capacity: 8 merchant caravan inventory slots
    public TradeDepotSlot CaravanSlot0;
    public TradeDepotSlot CaravanSlot1;
    public TradeDepotSlot CaravanSlot2;
    public TradeDepotSlot CaravanSlot3;
    public TradeDepotSlot CaravanSlot4;
    public TradeDepotSlot CaravanSlot5;
    public TradeDepotSlot CaravanSlot6;
    public TradeDepotSlot CaravanSlot7;

    public bool IsCaravanPresent => CaravanStatus == TradeDepotCaravanStatus.Stationed;
    public bool IsOffended => (Flags & 0x4) != 0;

    public TradeDepotSlot GetDepotSlot(int index) => index switch
    {
        0 => DepotSlot0,
        1 => DepotSlot1,
        2 => DepotSlot2,
        3 => DepotSlot3,
        4 => DepotSlot4,
        5 => DepotSlot5,
        6 => DepotSlot6,
        7 => DepotSlot7,
        _ => default
    };

    public void SetDepotSlot(int index, TradeDepotSlot slot)
    {
        switch (index)
        {
            case 0: DepotSlot0 = slot; break;
            case 1: DepotSlot1 = slot; break;
            case 2: DepotSlot2 = slot; break;
            case 3: DepotSlot3 = slot; break;
            case 4: DepotSlot4 = slot; break;
            case 5: DepotSlot5 = slot; break;
            case 6: DepotSlot6 = slot; break;
            case 7: DepotSlot7 = slot; break;
        }
    }

    public TradeDepotSlot GetCaravanSlot(int index) => index switch
    {
        0 => CaravanSlot0,
        1 => CaravanSlot1,
        2 => CaravanSlot2,
        3 => CaravanSlot3,
        4 => CaravanSlot4,
        5 => CaravanSlot5,
        6 => CaravanSlot6,
        7 => CaravanSlot7,
        _ => default
    };

    public void SetCaravanSlot(int index, TradeDepotSlot slot)
    {
        switch (index)
        {
            case 0: CaravanSlot0 = slot; break;
            case 1: CaravanSlot1 = slot; break;
            case 2: CaravanSlot2 = slot; break;
            case 3: CaravanSlot3 = slot; break;
            case 4: CaravanSlot4 = slot; break;
            case 5: CaravanSlot5 = slot; break;
            case 6: CaravanSlot6 = slot; break;
            case 7: CaravanSlot7 = slot; break;
        }
    }
}

/// <summary>
/// High-throughput Data-Oriented Design (DoD) engine for the Dwarven Trade Depot Station.
/// Simulates seasonal arrivals, broker appraisal valuation tensors, and discrete barter mechanics
/// with 0-byte steady-state GC allocation across 60Hz ticks.
/// </summary>
public static class DwarvenTradeDepotStation
{
    public const int MaxSlots = 8;
    public const float DefaultStayDuration = 180.0f; // 3 minutes real-time caravan visit
    public const float BaseDwarfProfitMargin = 1.15f; // 15% minimum margin required by Mountain Dwarves

    public static DwarvenTradeDepotState CreateDefault(Vector3 anchorPosition)
    {
        var state = new DwarvenTradeDepotState
        {
            AnchorPosition = anchorPosition,
            CaravanStatus = TradeDepotCaravanStatus.Absent,
            ActiveSeason = DfCaravanSeason.AutumnDwarves,
            BrokerAppraisalSkill = 50, // Competent appraiser
            Flags = 0,
            CaravanTimerSeconds = 0.0f,
            CaravanStayDurationSeconds = DefaultStayDuration,
            MinimumProfitMargin = BaseDwarfProfitMargin,
            TotalDepotValue = 0.0f,
            TotalCaravanValue = 0.0f,
            TotalOfferedValue = 0.0f,
            TotalRequestedValue = 0.0f
        };

        return state;
    }

    /// <summary>
    /// Executes discrete 60Hz tick simulation: updates caravan stay timers, departure transitions,
    /// and maintains cached inventory valuation.
    /// </summary>
    public static void StepSimulation(ref DwarvenTradeDepotState state, float deltaSeconds)
    {
        if (state.CaravanStatus == TradeDepotCaravanStatus.Stationed)
        {
            state.CaravanTimerSeconds += deltaSeconds;
            if (state.CaravanTimerSeconds >= state.CaravanStayDurationSeconds)
            {
                // Packing up
                state.CaravanStatus = TradeDepotCaravanStatus.PackingUp;
                state.Flags &= 0xFE; // Clear CaravanPresent
            }
        }
        else if (state.CaravanStatus == TradeDepotCaravanStatus.PackingUp)
        {
            state.CaravanTimerSeconds += deltaSeconds;
            if (state.CaravanTimerSeconds >= state.CaravanStayDurationSeconds + 10.0f)
            {
                // Departed
                state.CaravanStatus = TradeDepotCaravanStatus.Departed;
            }
        }

        // Recalculate cached total valuations
        RecalculateValuations(ref state);
    }

    /// <summary>
    /// Recalculates total values in depot and caravan based on appraisal skill and season.
    /// </summary>
    public static void RecalculateValuations(ref DwarvenTradeDepotState state)
    {
        float depotSum = 0.0f;
        for (int i = 0; i < MaxSlots; i++)
        {
            var slot = state.GetDepotSlot(i);
            if (!slot.IsEmpty)
            {
                float appraised = CalculateAppraisalValue(slot.CommodityKind, slot.UnitBaseValue, state.BrokerAppraisalSkill, state.ActiveSeason);
                depotSum += appraised * slot.Quantity;
            }
        }
        state.TotalDepotValue = depotSum;

        float caravanSum = 0.0f;
        for (int i = 0; i < MaxSlots; i++)
        {
            var slot = state.GetCaravanSlot(i);
            if (!slot.IsEmpty)
            {
                float appraised = CalculateAppraisalValue(slot.CommodityKind, slot.UnitBaseValue, state.BrokerAppraisalSkill, state.ActiveSeason);
                caravanSum += appraised * slot.Quantity;
            }
        }
        state.TotalCaravanValue = caravanSum;
    }

    /// <summary>
    /// Evaluates commodity valuation under appraisal tensors and seasonal demand factors.
    /// Broker skill scales from novice (0.75x perceived accuracy) to legendary (1.25x advantageous appraisal).
    /// </summary>
    public static float CalculateAppraisalValue(ushort commodityKind, float baseValue, byte brokerSkill, DfCaravanSeason season)
    {
        if (baseValue <= 0.0f) return 0.0f;

        // Seasonal supply/demand multiplier
        float seasonDemand = 1.0f;
        var kind = (TradeCommodityKind)commodityKind;

        switch (season)
        {
            case DfCaravanSeason.AutumnDwarves:
                // Dwarves prize craft beer, steel ingots, and gem crafts; high supply of ores and gold
                if (kind == TradeCommodityKind.DwarvenAle) seasonDemand = 1.6f;
                else if (kind == TradeCommodityKind.MetalIngotSteel) seasonDemand = 1.4f;
                else if (kind == TradeCommodityKind.SporeGasMask) seasonDemand = 1.5f;
                else if (kind == TradeCommodityKind.CutGemsSapphire) seasonDemand = 1.3f;
                break;

            case DfCaravanSeason.SpringElves:
                // Elves prize herbal tinctures, crops, and gems; ban wood (0x value / taboo) and hate steel
                if (kind == TradeCommodityKind.HerbalTincture) seasonDemand = 1.8f;
                else if (kind == TradeCommodityKind.PlumpHelmetCrop) seasonDemand = 1.3f;
                else if (kind == TradeCommodityKind.CaveWheatCrop) seasonDemand = 1.3f;
                else if (kind == TradeCommodityKind.WoodenGoods) return 0.0f;
                break;

            case DfCaravanSeason.SummerNomads:
            case DfCaravanSeason.WinterHumans:
                // Humans and nomads prize metal tools, bronze/iron ingots, and food rations
                if (kind == TradeCommodityKind.ToolIronPickaxe) seasonDemand = 1.5f;
                else if (kind == TradeCommodityKind.MetalIngotBronze) seasonDemand = 1.4f;
                else if (kind == TradeCommodityKind.PlumpHelmetCrop) seasonDemand = 1.2f;
                break;
        }

        // Skill appraisal efficiency: skill 0 = 0.8f, skill 50 = 1.0f, skill 100 = 1.2f
        float skillFactor = 0.8f + (brokerSkill / 100.0f) * 0.4f;

        return MathF.Round(baseValue * seasonDemand * skillFactor, 2);
    }

    /// <summary>
    /// Adds an item to the colony's trade depot inventory.
    /// </summary>
    public static bool DepositItem(ref DwarvenTradeDepotState state, ushort commodityKind, ushort quantity, float unitBaseValue, float unitWeightKg)
    {
        if (quantity == 0 || commodityKind == 0) return false;

        // Try to stack with existing slot (unique MasterworkArtifacts never stack)
        if (commodityKind != (ushort)TradeCommodityKind.MasterworkArtifact)
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                var slot = state.GetDepotSlot(i);
                if (!slot.IsEmpty && slot.CommodityKind == commodityKind)
                {
                    slot.Quantity += quantity;
                    state.SetDepotSlot(i, slot);
                    RecalculateValuations(ref state);
                    return true;
                }
            }
        }

        // Find empty slot
        for (int i = 0; i < MaxSlots; i++)
        {
            var slot = state.GetDepotSlot(i);
            if (slot.IsEmpty)
            {
                state.SetDepotSlot(i, new TradeDepotSlot(commodityKind, quantity, unitBaseValue, unitWeightKg));
                RecalculateValuations(ref state);
                return true;
            }
        }

        return false; // Depot full
    }

    /// <summary>
    /// Sets an offered valuation and requested valuation for pending barter exchange.
    /// </summary>
    public static void SetBarterOffer(ref DwarvenTradeDepotState state, float offeredValue, float requestedValue)
    {
        state.TotalOfferedValue = MathF.Max(0.0f, offeredValue);
        state.TotalRequestedValue = MathF.Max(0.0f, requestedValue);
    }

    /// <summary>
    /// Evaluates whether the merchant caravan will accept the barter deal.
    /// Requires offeredValue >= requestedValue * MinimumProfitMargin.
    /// </summary>
    public static bool CanFinalizeTrade(ref DwarvenTradeDepotState state, out float currentProfitMargin)
    {
        currentProfitMargin = 0.0f;
        if (!state.IsCaravanPresent || state.IsOffended) return false;
        if (state.TotalRequestedValue <= 0.001f)
        {
            currentProfitMargin = state.TotalOfferedValue > 0.0f ? 999.0f : 1.0f;
            return state.TotalOfferedValue > 0.0f;
        }

        currentProfitMargin = state.TotalOfferedValue / state.TotalRequestedValue;
        return currentProfitMargin >= state.MinimumProfitMargin;
    }

    /// <summary>
    /// Executes the barter transaction: transfers agreed goods, marks trade finalized,
    /// and resets offer buffers.
    /// </summary>
    public static bool ExecuteBarterTransaction(ref DwarvenTradeDepotState state, out float finalizedOffered, out float finalizedRequested)
    {
        finalizedOffered = 0.0f;
        finalizedRequested = 0.0f;

        if (!CanFinalizeTrade(ref state, out _))
            return false;

        finalizedOffered = state.TotalOfferedValue;
        finalizedRequested = state.TotalRequestedValue;

        state.Flags |= 0x2; // TradeFinalized
        state.TotalOfferedValue = 0.0f;
        state.TotalRequestedValue = 0.0f;

        RecalculateValuations(ref state);
        return true;
    }

    /// <summary>
    /// Manually triggers a seasonal caravan arrival at the depot.
    /// Populates merchant inventory with cultural trade goods.
    /// </summary>
    public static void ArriveCaravan(ref DwarvenTradeDepotState state, DfCaravanSeason season)
    {
        state.ActiveSeason = season;
        state.CaravanStatus = TradeDepotCaravanStatus.Stationed;
        state.Flags = 0x1; // CaravanPresent
        state.CaravanTimerSeconds = 0.0f;
        state.CaravanStayDurationSeconds = DefaultStayDuration;

        // Clear previous caravan goods
        for (int i = 0; i < MaxSlots; i++)
        {
            state.SetCaravanSlot(i, default);
        }

        // Stock seasonal goods
        switch (season)
        {
            case DfCaravanSeason.AutumnDwarves:
                state.MinimumProfitMargin = BaseDwarfProfitMargin;
                state.SetCaravanSlot(0, new TradeDepotSlot((ushort)TradeCommodityKind.MetalIngotSteel, 12, 45.0f, 15.0f));
                state.SetCaravanSlot(1, new TradeDepotSlot((ushort)TradeCommodityKind.MetalIngotGold, 6, 90.0f, 19.3f));
                state.SetCaravanSlot(2, new TradeDepotSlot((ushort)TradeCommodityKind.CutGemsSapphire, 4, 120.0f, 2.0f));
                state.SetCaravanSlot(3, new TradeDepotSlot((ushort)TradeCommodityKind.CrossbowBolts, 40, 3.5f, 0.2f));
                state.SetCaravanSlot(4, new TradeDepotSlot((ushort)TradeCommodityKind.ToolIronPickaxe, 3, 35.0f, 8.0f));
                break;

            case DfCaravanSeason.SpringElves:
                state.MinimumProfitMargin = 1.30f; // Elves are demanding
                state.SetCaravanSlot(0, new TradeDepotSlot((ushort)TradeCommodityKind.HerbalTincture, 15, 25.0f, 1.0f));
                state.SetCaravanSlot(1, new TradeDepotSlot((ushort)TradeCommodityKind.PlumpHelmetCrop, 30, 8.0f, 0.5f));
                state.SetCaravanSlot(2, new TradeDepotSlot((ushort)TradeCommodityKind.CutGemsSapphire, 2, 110.0f, 1.8f));
                break;

            default:
                state.MinimumProfitMargin = 1.20f;
                state.SetCaravanSlot(0, new TradeDepotSlot((ushort)TradeCommodityKind.MetalIngotBronze, 10, 28.0f, 8.8f));
                state.SetCaravanSlot(1, new TradeDepotSlot((ushort)TradeCommodityKind.CaveWheatCrop, 25, 6.0f, 0.4f));
                break;
        }

        RecalculateValuations(ref state);
    }

    public static TradeCommodityKind ResolveCommodityFromArchetype(
        SimItemArchetypeId archetype,
        out float baseValue,
        out float unitWeightKg,
        out bool isWoodenGood)
    {
        var def = SimItemArchetypeRegistry.GetDefinition(archetype);
        unitWeightKg = MathF.Max(0.1f, def.BaseMassKg);
        isWoodenGood = MaterialRegistry.IsWood(def.DefaultMaterial);
        float shearKPa = MaterialRegistry.TryGetProperties(def.DefaultMaterial, out var matProps) ? matProps.ShearFracture : 2500.0f;
        baseValue = isWoodenGood ? 14.0f : (shearKPa * 0.004f + 12.0f);

        if (isWoodenGood) return TradeCommodityKind.WoodenGoods;
        return archetype switch
        {
            SimItemArchetypeId.HeartyDwarvenAle or SimItemArchetypeId.DwarvenWine or SimItemArchetypeId.DwarvenBeer or SimItemArchetypeId.DwarvenRum => TradeCommodityKind.DwarvenAle,
            SimItemArchetypeId.PlumpHelmetMushroom => TradeCommodityKind.PlumpHelmetCrop,
            SimItemArchetypeId.CaveWheatSheaf => TradeCommodityKind.CaveWheatCrop,
            SimItemArchetypeId.SporeFilterGasMask => TradeCommodityKind.SporeGasMask,
            SimItemArchetypeId.CutGemstone or SimItemArchetypeId.RoughGemstone or SimItemArchetypeId.DragonEyeJewel => TradeCommodityKind.CutGemsSapphire,
            SimItemArchetypeId.IronPickaxe => TradeCommodityKind.ToolIronPickaxe,
            SimItemArchetypeId.QuiverOfBolts => TradeCommodityKind.CrossbowBolts,
            SimItemArchetypeId.CinderTincture or SimItemArchetypeId.HealrootHerbalPoultice => TradeCommodityKind.HerbalTincture,
            SimItemArchetypeId.CraftedArtifact => TradeCommodityKind.MasterworkArtifact,
            SimItemArchetypeId.ForgedMetalIngot => TradeCommodityKind.MetalIngotSteel,
            _ => TradeCommodityKind.MetalIngotBronze
        };
    }

    public static void SyncWithDiplomacy(
        ref DwarvenTradeDepotState state,
        in DfCaravanRecord caravan,
        in DfTradeAgreement agreement,
        float externalFriction)
    {
        if (caravan.IsOffended || DfTradeAndDiplomacyEngine.IsStateOfWar(caravan.DiplomaticFriction + externalFriction))
        {
            state.Flags |= 0x4; // Offended
            state.Flags &= unchecked((byte)~0x1); // CaravanPresent = false
            if (state.CaravanStatus == TradeDepotCaravanStatus.Stationed || state.CaravanStatus == TradeDepotCaravanStatus.Approaching)
            {
                state.CaravanStatus = TradeDepotCaravanStatus.PackingUp;
            }
        }
        else if (agreement.ValueMultiplier > 0.0f && state.CaravanStatus == TradeDepotCaravanStatus.Stationed)
        {
            state.MinimumProfitMargin = Math.Clamp(1.25f / agreement.ValueMultiplier, 0.75f, 1.80f);
        }
    }

    /// <summary>
    /// Computes authoritative colony wealth across physical items, artifacts, and depot inventory (0B GC).
    /// </summary>
    public static float CalculateColonyWealth(
        ReadOnlySpan<SimItemInstanceRecord> items,
        ReadOnlySpan<DfArtifactRecord> artifacts,
        in DwarvenTradeDepotState depotState)
    {
        float total = MathF.Max(0.0f, depotState.TotalDepotValue);
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i].InstanceId == 0 || items[i].Archetype == SimItemArchetypeId.None) continue;
            ResolveCommodityFromArchetype(items[i].Archetype, out float baseValue, out _, out _);
            total += baseValue;
        }
        for (int i = 0; i < artifacts.Length; i++)
        {
            if (artifacts[i].ArtifactId != 0)
            {
                total += MathF.Max(150.0f, artifacts[i].TotalValue);
            }
        }
        return total;
    }
}
