using System;
using Chimera.Core.Macro.Settlements;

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

    /// <summary>
    /// Synchronizes an elven grove's live grievance, tree health, and population with an active
    /// <see cref="DfCaravanSeason.SpringElves"/> caravan and trade agreement (0-byte steady-state GC).
    /// </summary>
    public static void SyncElvenGroveCaravan(
        ElvenSettlementEngine grove,
        ref DfCaravanRecord caravan,
        ref DfTradeAgreement agreement,
        ref float externalFriction)
    {
        ArgumentNullException.ThrowIfNull(grove);
        float newGrievance = grove.DrainDiplomaticGrievance();
        if (newGrievance > 0.0f)
        {
            externalFriction += newGrievance;
        }

        if (caravan.Season != DfCaravanSeason.SpringElves || !caravan.IsActive)
        {
            return;
        }

        float totalFriction = externalFriction + caravan.DiplomaticFriction;
        if (grove.Population <= 0 || IsStateOfWar(totalFriction))
        {
            caravan.Flags |= 0x2; // Offended / hostile: caravan packs up
            return;
        }

        float health01 = grove.GetTelemetry().MeanTreeHealth01;
        float frictionRatio = Math.Clamp(totalFriction / WarThresholdFriction, 0.0f, 1.0f);
        agreement.ValueMultiplier = Math.Clamp(0.90f + (0.40f * health01) - (0.50f * frictionRatio), 0.50f, 1.50f);
    }

    /// <summary>
    /// Executes a caravan trade against a linked elven grove using the grove's slider-derived ethics
    /// (<see cref="ElvenSettlementEngine.Culture"/>) and feeds goodwill or taboo offense back into the grove.
    /// </summary>
    public static bool TryExecuteGroveCaravanTrade(
        ElvenSettlementEngine grove,
        ref DfCaravanRecord caravan,
        ref DfTradeAgreement agreement,
        ref float externalFriction,
        float itemBaseValue,
        float itemWeightKg,
        uint itemUnits,
        bool isWoodenGood)
    {
        ArgumentNullException.ThrowIfNull(grove);
        SyncElvenGroveCaravan(grove, ref caravan, ref agreement, ref externalFriction);

        float frictionBefore = caravan.DiplomaticFriction;
        bool ok = TryExecuteTrade(ref caravan, ref agreement, grove.Culture.Ethics, itemBaseValue, itemWeightKg, itemUnits, isWoodenGood);
        if (ok)
        {
            float demandMult = agreement.ValueMultiplier > 0.0f ? agreement.ValueMultiplier : 1.0f;
            float batchValue = CalculateCommodityPrice(itemBaseValue, 1.0f, demandMult) * itemUnits;
            grove.ApplyCaravanDiplomacyExchange(accepted: true, offended: false, batchValue);
            if (!IsStateOfWar(externalFriction))
            {
                externalFriction = MathF.Max(0.0f, externalFriction - MathF.Min(5.0f, batchValue * 0.02f));
            }
            return true;
        }

        if (caravan.IsOffended && isWoodenGood)
        {
            float frictionDelta = MathF.Max(0.0f, caravan.DiplomaticFriction - frictionBefore);
            externalFriction += frictionDelta;
            grove.ApplyCaravanDiplomacyExchange(accepted: false, offended: true, 0.0f);
            // Keep drain pointer synchronized so the offense spike isn't double-counted on the next sync.
            grove.DrainDiplomaticGrievance();
        }

        return false;
    }
}
