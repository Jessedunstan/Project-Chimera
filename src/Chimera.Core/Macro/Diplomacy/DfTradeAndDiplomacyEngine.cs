using System;

namespace Chimera.Core.Macro.Diplomacy;

/// <summary>
/// Unmanaged trade economics, cultural ethics, and diplomatic friction engine for Dwarf Fortress.
/// Pure C#, zero steady-state heap allocations.
/// </summary>
public static class DfTradeAndDiplomacyEngine
{
    public const float WarThresholdFriction = 100.0f;

    /// <summary>
    /// Calculates commodity transaction valuation: V = Base * Quality * Demand * Tariff.
    /// </summary>
    public static float CalculateCommodityPrice(
        float baseValue,
        float qualityMultiplier = 1.0f,
        float demandMultiplier = 1.0f,
        float tariffMultiplier = 1.0f)
    {
        return MathF.Max(0.01f, baseValue * MathF.Max(0.1f, qualityMultiplier) * MathF.Max(0.5f, demandMultiplier) * MathF.Max(0.1f, tariffMultiplier));
    }

    /// <summary>
    /// Processes a trade transaction with an active caravan.
    /// Rejects trade if weight exceeds remaining wagon capacity or if merchant is gravely offended.
    /// </summary>
    /// <summary>True when the offer breaks the taboo of the merchant: a wooden good to a people that holds nature sacred.</summary>
    public static bool IsTabooOffer(DfEntityEthicProfile merchantEthics, bool isWoodenGood)
        => isWoodenGood && merchantEthics.NatureSanctity > 0.50f;

    /// <summary>
    /// A taboo offer goes to the caravan only when the player offers it on purpose (the /trade offer command).
    /// A plain right-click on the depot with a taboo item only warns.
    /// </summary>
    public static bool ShouldWarnInsteadOfOffering(DfEntityEthicProfile merchantEthics, bool isWoodenGood, bool offeredOnPurpose)
        => IsTabooOffer(merchantEthics, isWoodenGood) && !offeredOnPurpose;

    public static bool TryExecuteTrade(
        ref DfCaravanRecord caravan,
        ref DfTradeAgreement agreement,
        DfEntityEthicProfile merchantEthics,
        float itemBaseValue,
        float itemWeightKg,
        uint itemUnits,
        bool isWoodenGood)
    {
        if (!caravan.IsActive || caravan.IsOffended || caravan.HasDeparted)
            return false;

        // Check Elven / Nature taboo: offering clear-cut wooden items to high Nature Sanctity entities
        if (IsTabooOffer(merchantEthics, isWoodenGood))
        {
            caravan.Flags |= 0x2; // Offended!
            caravan.DiplomaticFriction += 45.0f; // Massive friction spike
            return false;
        }

        float totalWeight = itemWeightKg * itemUnits;
        if (totalWeight > caravan.RemainingCapacityKg)
            return false; // Wagon overload

        // Determine demand multiplier from agreement
        float demandMult = agreement.ValueMultiplier > 0.0f ? agreement.ValueMultiplier : 1.0f;
        float unitPrice = CalculateCommodityPrice(itemBaseValue, 1.0f, demandMult);
        float batchValue = unitPrice * itemUnits;

        caravan.CurrentCarriedWeightKg += totalWeight;
        caravan.AccumulatedTradeValue += batchValue;
        agreement.DeliveredUnits += itemUnits;

        return true;
    }

    /// <summary>
    /// Evaluates environmental friction from logging / tree harvesting.
    /// High NatureSanctity entities accumulate severe diplomatic tension when trees exceed quota.
    /// </summary>
    public static void AccumulateLoggingFriction(
        ref float currentFriction,
        DfEntityEthicProfile neighborEthics,
        int felledTreesCount,
        int allowedTreeQuota = 20)
    {
        if (neighborEthics.NatureSanctity <= 0.0f)
            return; // Dwarves/Humans don't care about felled trees

        int excessTrees = Math.Max(0, felledTreesCount - allowedTreeQuota);
        if (excessTrees > 0)
        {
            float rate = neighborEthics.NatureSanctity * 2.5f; // Friction per excess tree
            currentFriction += excessTrees * rate;
        }
    }

    /// <summary>
    /// Incremental logging friction: applies friction ONLY for newly felled trees above quota
    /// between <paramref name="prevFelledTrees"/> and <paramref name="newFelledTrees"/> (zero quadratic compounding).
    /// </summary>
    public static void AccumulateIncrementalLoggingFriction(
        ref float currentFriction,
        DfEntityEthicProfile neighborEthics,
        int prevFelledTrees,
        int newFelledTrees,
        int allowedTreeQuota = 20)
    {
        if (neighborEthics.NatureSanctity <= 0.0f || newFelledTrees <= prevFelledTrees)
            return;

        int prevExcess = Math.Max(0, prevFelledTrees - allowedTreeQuota);
        int newExcess = Math.Max(0, newFelledTrees - allowedTreeQuota);
        int deltaExcess = newExcess - prevExcess;
        if (deltaExcess > 0)
        {
            currentFriction += deltaExcess * (neighborEthics.NatureSanctity * 2.5f);
        }
    }

    /// <summary>
    /// Returns true if diplomatic tension has crossed into active warfare.
    /// </summary>
    public static bool IsStateOfWar(float diplomaticFriction)
    {
        return diplomaticFriction >= WarThresholdFriction;
    }
}
