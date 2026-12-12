using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Economy;

/// <summary>
/// The sliders of the NPC market economy (1030 - 1049) and of its wandering mages (1124 - 1127). Every number of <see cref="MarketEconomy"/> comes from here,
/// from the seed, from the terrain or from the item data.
/// </summary>
public readonly struct MarketEconomySettings
{
    /// <summary>Coin value of the goods that one person makes in one year.</summary>
    public float ProductionValuePerPerson { get; init; }
    /// <summary>Coin value of the goods that one person uses in one year, spread equally over all goods.</summary>
    public float ConsumptionValuePerPerson { get; init; }
    /// <summary>Exponent of the price curve: price = cost * ((need + 1) / (stock + 1)) ^ elasticity.</summary>
    public float PriceElasticity { get; init; }
    /// <summary>The lowest price, as a multiple of the production cost of the good.</summary>
    public float PriceFloorFactor { get; init; }
    /// <summary>The highest price, as a multiple of the production cost of the good.</summary>
    public float PriceCeilingFactor { get; init; }
    /// <summary>Fraction of the stock of a market that spoils or wears out in one year.</summary>
    public float SpoilagePerYear { get; init; }
    /// <summary>Coin that each new person brings into the economy (the only source of coin).</summary>
    public float CoinPerPerson { get; init; }
    /// <summary>A market supports one merchant for this many people.</summary>
    public float PeoplePerMerchant { get; init; }
    /// <summary>Markets nearer than this are linked: merchants trade between them.</summary>
    public float TradeRadius { get; init; }
    /// <summary>Radius of the land that feeds a market, and of the plot search around it.</summary>
    public int LandSampleRadius { get; init; }
    /// <summary>Depth of the mine samples below the surface (ore and gems).</summary>
    public int MineSampleDepth { get; init; }
    /// <summary>Coin that the home market gives a new merchant.</summary>
    public float MerchantStartCapital { get; init; }
    /// <summary>The load of one merchant without a store plot.</summary>
    public float MerchantCarryCapacityKg { get; init; }
    /// <summary>Travel speed of a loaded merchant.</summary>
    public float MerchantTravelSpeed { get; init; }
    /// <summary>Cost of the carriage (porters, fodder): coin per kg of goods per km.</summary>
    public float TransportCostPerKgKm { get; init; }
    /// <summary>The living cost of a merchant, paid to the market where it is.</summary>
    public float MerchantUpkeepPerYear { get; init; }
    /// <summary>Price of one store plot, paid to the home market.</summary>
    public float PlotPrice { get; init; }
    /// <summary>A merchant with a loss in this many years in a row closes.</summary>
    public float CloseAfterLossYears { get; init; }
    /// <summary>Market steps in each year of the pre-play history. 0 skips the history run (start-up time bound).</summary>
    public int HistoryStepsPerYear { get; init; }
    /// <summary>Fraction of the people of a realm that live at its coast post.</summary>
    public float CoastPostPopulationShare { get; init; }
    /// <summary>The living markets support one wandering mage for this many people (mages are few).</summary>
    public float MagePeoplePerMage { get; init; }
    /// <summary>Rune stones that one mage carves in a year.</summary>
    public float MageStonesPerYear { get; init; }
    /// <summary>Real seconds that a mage stays at each market of its route.</summary>
    public float MageStaySeconds { get; init; }
    /// <summary>Rune stones that one person of a market wants in a year.</summary>
    public float RuneStoneNeedPerPerson { get; init; }

    public static MarketEconomySettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static MarketEconomySettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new MarketEconomySettings
        {
            ProductionValuePerPerson = bank.GetSliderValue(SliderId.MarketProductionValuePerPerson),
            ConsumptionValuePerPerson = bank.GetSliderValue(SliderId.MarketConsumptionValuePerPerson),
            PriceElasticity = bank.GetSliderValue(SliderId.MarketPriceElasticity),
            PriceFloorFactor = bank.GetSliderValue(SliderId.MarketPriceFloorFactor),
            PriceCeilingFactor = bank.GetSliderValue(SliderId.MarketPriceCeilingFactor),
            SpoilagePerYear = bank.GetSliderValue(SliderId.MarketSpoilagePerYear),
            CoinPerPerson = bank.GetSliderValue(SliderId.MarketCoinPerPerson),
            PeoplePerMerchant = bank.GetSliderValue(SliderId.MarketPeoplePerMerchant),
            TradeRadius = bank.GetSliderValue(SliderId.MarketTradeRadius),
            LandSampleRadius = (int)bank.GetSliderValue(SliderId.MarketLandSampleRadius),
            MineSampleDepth = (int)bank.GetSliderValue(SliderId.MarketMineSampleDepth),
            MerchantStartCapital = bank.GetSliderValue(SliderId.MerchantStartCapital),
            MerchantCarryCapacityKg = bank.GetSliderValue(SliderId.MerchantCarryCapacityKg),
            MerchantTravelSpeed = bank.GetSliderValue(SliderId.MerchantTravelSpeed),
            TransportCostPerKgKm = bank.GetSliderValue(SliderId.MerchantTransportCostPerKgKm),
            MerchantUpkeepPerYear = bank.GetSliderValue(SliderId.MerchantUpkeepPerYear),
            PlotPrice = bank.GetSliderValue(SliderId.MerchantPlotPrice),
            CloseAfterLossYears = bank.GetSliderValue(SliderId.MerchantCloseAfterLossYears),
            HistoryStepsPerYear = (int)bank.GetSliderValue(SliderId.MarketHistoryStepsPerYear),
            CoastPostPopulationShare = bank.GetSliderValue(SliderId.MarketCoastPostPopulationShare),
            MagePeoplePerMage = bank.GetSliderValue(SliderId.MagePeoplePerMage),
            MageStonesPerYear = bank.GetSliderValue(SliderId.MageStonesPerYear),
            MageStaySeconds = bank.GetSliderValue(SliderId.MageStaySeconds),
            RuneStoneNeedPerPerson = bank.GetSliderValue(SliderId.RuneStoneNeedPerPerson),
        };
    }
}
