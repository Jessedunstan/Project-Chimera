using System;
using Chimera.Core.Macro.Items;

namespace Chimera.Core.Micro.Social;

/// <summary>
/// Disposition of a subterranean Troglodyte tribe toward outsiders.
/// </summary>
public enum TroglodyteTribeDisposition : byte
{
    Hostile = 0,
    Timid = 1,
    Neutral = 2,
    Curious = 3,
    Allied = 4
}

/// <summary>
/// Unmanaged 32-byte record tracking the status, disposition, and trade reputation of a Cavern Layer 1 Troglodyte tribe.
/// Adheres to Law I (Pure C# Core; zero Godot references; 0-byte steady-state GC allocation).
/// </summary>
public struct TroglodyteTribeState
{
    public const float MaxReputation = 100.0f;
    public const float MinReputation = -100.0f;

    public uint TribeId;
    public float Reputation; // -100 (kill on sight) to +100 (revered blood-brothers)
    public TroglodyteTribeDisposition Disposition;
    public int SuccessfulTrades;
    public int RejectedTrades;
    public ulong LastTradeMicroTick;

    public static TroglodyteTribeState CreateDefault(uint tribeId = 1)
    {
        return new TroglodyteTribeState
        {
            TribeId = tribeId,
            Reputation = 0.0f,
            Disposition = TroglodyteTribeDisposition.Neutral,
            SuccessfulTrades = 0,
            RejectedTrades = 0,
            LastTradeMicroTick = 0
        };
    }

    public void ApplyReputationDelta(float delta)
    {
        Reputation = Math.Clamp(Reputation + delta, MinReputation, MaxReputation);

        // Dynamic disposition transitions based on reputation thresholds
        Disposition = Reputation switch
        {
            < -40.0f => TroglodyteTribeDisposition.Hostile,
            < 0.0f => TroglodyteTribeDisposition.Timid,
            < 35.0f => TroglodyteTribeDisposition.Neutral,
            < 70.0f => TroglodyteTribeDisposition.Curious,
            _ => TroglodyteTribeDisposition.Allied
        };
    }
}

/// <summary>
/// Result of an attempted barter exchange with a subterranean Troglodyte.
/// </summary>
public readonly struct BarterEvaluationResult
{
    public readonly bool IsAccepted;
    public readonly float OfferedTotalValue;
    public readonly float RequestedTotalValue;
    public readonly float ValueRatio;
    public readonly float ReputationDelta;
    public readonly SimItemArchetypeId CounterOfferItem;
    public readonly int CounterOfferQuantity;
    public readonly string TribalUtterance;
    public readonly DialogueDirectiveToken DirectiveToken;

    public BarterEvaluationResult(
        bool isAccepted,
        float offeredTotalValue,
        float requestedTotalValue,
        float valueRatio,
        float reputationDelta,
        SimItemArchetypeId counterOfferItem,
        int counterOfferQuantity,
        string tribalUtterance,
        DialogueDirectiveToken directiveToken)
    {
        IsAccepted = isAccepted;
        OfferedTotalValue = offeredTotalValue;
        RequestedTotalValue = requestedTotalValue;
        ValueRatio = valueRatio;
        ReputationDelta = reputationDelta;
        CounterOfferItem = counterOfferItem;
        CounterOfferQuantity = counterOfferQuantity;
        TribalUtterance = tribalUtterance;
        DirectiveToken = directiveToken;
    }
}

/// <summary>
/// Autonomous barter economy and tribal transaction engine for Cavern Layer 1 troglodytes.
/// Evaluates item utility, tribal greed modifiers, gifts, and trade reputations with zero heap allocations.
/// Adheres to Law I (Pure C# Core) and Law XI (Authentic DF Subterranean Ecology & Culture).
/// </summary>
public static class SubterraneanBarterEngine
{
    /// <summary>
    /// Returns the subjective utility appraisal value of a simulated item archetype to troglodyte society.
    /// Troglodytes value high-utility forged metal, glowing bioluminescent light sources, and preserved rations.
    /// </summary>
    public static float GetTroglodyteItemAppraisal(SimItemArchetypeId item)
    {
        return item switch
        {
            // Forged Metal & Legendary Weapons (Highest Value)
            SimItemArchetypeId.AdamantineBlade => 150.0f,
            SimItemArchetypeId.AdamantineWafer => 140.0f,
            SimItemArchetypeId.SteelBattleaxe => 75.0f,
            SimItemArchetypeId.IronPickaxe => 60.0f,
            SimItemArchetypeId.GladiusSword => 55.0f,
            SimItemArchetypeId.DwarvenWarhammer => 50.0f,
            SimItemArchetypeId.IronSpear => 45.0f,
            SimItemArchetypeId.SmithingHammer => 40.0f,
            SimItemArchetypeId.CarvingDagger => 35.0f,
            SimItemArchetypeId.SurgicalScalpel => 30.0f,
            SimItemArchetypeId.ExcavationSpade => 30.0f,
            SimItemArchetypeId.RoundShield => 35.0f,
            SimItemArchetypeId.HuntingCrossbow => 45.0f,
            SimItemArchetypeId.QuiverOfBolts => 20.0f,
            SimItemArchetypeId.FishingRod => 25.0f,

            // Relics, Gems & Grafts
            SimItemArchetypeId.DragonEyeJewel => 120.0f,
            SimItemArchetypeId.MythrilRunicSpine => 90.0f,
            SimItemArchetypeId.ClockworkAutomatonCore => 70.0f,
            SimItemArchetypeId.RunicMoodResonator => 50.0f,

            // Light & Fire in the Dark (Valued Subterranean Utility)
            SimItemArchetypeId.SoulSoilLantern => 45.0f,
            SimItemArchetypeId.MinersSafetyTorch => 30.0f,
            SimItemArchetypeId.BioluminescentSporePod => 25.0f,

            // Food, Rations & Potions
            SimItemArchetypeId.HeartyDwarvenAle => 28.0f,
            SimItemArchetypeId.CaveMushroomStew => 24.0f,
            SimItemArchetypeId.HardtackDwarfBread => 20.0f,
            SimItemArchetypeId.BerserkerWarDraught => 35.0f,
            SimItemArchetypeId.HealrootHerbalPoultice => 25.0f,
            SimItemArchetypeId.CinderTincture => 30.0f,
            SimItemArchetypeId.SweetPodBulb => 16.0f,
            SimItemArchetypeId.CaveWheatSheaf => 15.0f,
            SimItemArchetypeId.PlumpHelmetMushroom => 12.0f,
            SimItemArchetypeId.RawFleshMorsel => 10.0f,

            // Animal Remains & Organic Materials
            SimItemArchetypeId.ExtractedCanineTooth => 14.0f,
            SimItemArchetypeId.AnimalTibiaBone => 8.0f,
            SimItemArchetypeId.PigTailTextileStalk => 10.0f,
            SimItemArchetypeId.WildHealrootSpecimen => 12.0f,

            // Containers & Utility
            SimItemArchetypeId.ExpeditionRucksack => 30.0f,
            SimItemArchetypeId.IronBandedWaterBucket => 22.0f,
            SimItemArchetypeId.VolcanicMagmaCrucible => 45.0f,

            // Common Minerals & Blocks (Little to No Value)
            SimItemArchetypeId.GraniteVoxelBlock => 1.0f,
            SimItemArchetypeId.BasaltVoxelBlock => 1.5f,
            SimItemArchetypeId.LimestoneVoxelBlock => 1.0f,

            _ => 0.5f
        };
    }

    /// <summary>
    /// Evaluates a trade proposal from an outsider (player or colonist).
    /// Pure stack execution with zero steady-state heap allocations.
    /// </summary>
    public static BarterEvaluationResult EvaluateBarter(
        ref TroglodyteTribeState tribe,
        SimItemArchetypeId offeredItem,
        int offeredQuantity,
        SimItemArchetypeId requestedItem,
        int requestedQuantity)
    {
        offeredQuantity = Math.Max(1, offeredQuantity);
        requestedQuantity = Math.Max(1, requestedQuantity);

        float unitOfferedVal = GetTroglodyteItemAppraisal(offeredItem);
        float totalOfferedVal = unitOfferedVal * offeredQuantity;

        // Special Case: Pure Unconditional Gift (requestedItem == None)
        if (requestedItem == SimItemArchetypeId.None)
        {
            if (totalOfferedVal >= 20.0f)
            {
                float repBoost = Math.Clamp(totalOfferedVal * 0.20f, 4.0f, 25.0f);
                tribe.ApplyReputationDelta(repBoost);
                tribe.SuccessfulTrades++;

                return new BarterEvaluationResult(
                    isAccepted: true,
                    offeredTotalValue: totalOfferedVal,
                    requestedTotalValue: 0.0f,
                    valueRatio: float.PositiveInfinity,
                    reputationDelta: repBoost,
                    counterOfferItem: SimItemArchetypeId.BioluminescentSporePod,
                    counterOfferQuantity: 1,
                    tribalUtterance: "Grakka honors generous stranger! The tribe gives back glowing spore pod in fellowship.",
                    directiveToken: DialogueDirectiveToken.AidGranted);
            }
            else
            {
                float smallBoost = Math.Clamp(totalOfferedVal * 0.10f, 1.0f, 5.0f);
                tribe.ApplyReputationDelta(smallBoost);
                tribe.SuccessfulTrades++;

                return new BarterEvaluationResult(
                    isAccepted: true,
                    offeredTotalValue: totalOfferedVal,
                    requestedTotalValue: 0.0f,
                    valueRatio: float.PositiveInfinity,
                    reputationDelta: smallBoost,
                    counterOfferItem: SimItemArchetypeId.None,
                    counterOfferQuantity: 0,
                    tribalUtterance: "Troglodyte nods and hides the gift in woven pouch.",
                    directiveToken: DialogueDirectiveToken.ReservedGreeting);
            }
        }

        float unitRequestedVal = GetTroglodyteItemAppraisal(requestedItem);
        float totalRequestedVal = unitRequestedVal * requestedQuantity;

        // Disposition Expectation Multiplier (Hostile/Timid demands premium; Allied is generous)
        float expectedRatio = tribe.Disposition switch
        {
            TroglodyteTribeDisposition.Hostile => 2.50f, // Extreme markup if hostile
            TroglodyteTribeDisposition.Timid => 1.40f,   // Wary of strangers
            TroglodyteTribeDisposition.Neutral => 1.05f, // Fair standard exchange
            TroglodyteTribeDisposition.Curious => 0.90f, // Friendly discount
            TroglodyteTribeDisposition.Allied => 0.75f,  // Kinship discount
            _ => 1.05f
        };

        float ratio = totalRequestedVal > 0f ? (totalOfferedVal / totalRequestedVal) : 0f;

        // Trade Accepted
        if (ratio >= expectedRatio)
        {
            float bonusRatio = Math.Min(3.0f, ratio / expectedRatio);
            float repDelta = Math.Clamp((bonusRatio - 0.9f) * 4.0f, 1.0f, 12.0f);
            tribe.ApplyReputationDelta(repDelta);
            tribe.SuccessfulTrades++;

            string utterance = tribe.Disposition switch
            {
                TroglodyteTribeDisposition.Allied => "Brother of the deep rock! The tribe gladly exchanges with honor.",
                TroglodyteTribeDisposition.Curious => "Shiny! Good metal and food. Troglodyte takes trade!",
                _ => "Deal struck. Take goods and step carefully in our caverns."
            };

            return new BarterEvaluationResult(
                isAccepted: true,
                offeredTotalValue: totalOfferedVal,
                requestedTotalValue: totalRequestedVal,
                valueRatio: ratio,
                reputationDelta: repDelta,
                counterOfferItem: requestedItem,
                counterOfferQuantity: requestedQuantity,
                tribalUtterance: utterance,
                directiveToken: DialogueDirectiveToken.TradeOpened);
        }

        // Trade Rejected: Lowball offer
        tribe.RejectedTrades++;
        float insultPenalty = ratio < 0.4f ? -3.0f : -1.0f;
        tribe.ApplyReputationDelta(insultPenalty);

        string rejectUtterance = ratio switch
        {
            < 0.40f => "Hiss! Outsider brings common gravel and demands our sacred relics?! Begone!",
            < 0.75f => "Not enough! Troglodytes need iron tools, sweet pods, or bright lamps for that.",
            _ => "Almost fair, but the tribe requires a little more to seal the exchange."
        };

        var directive = ratio < 0.4f ? DialogueDirectiveToken.InsultRetaliated : DialogueDirectiveToken.AidRefused;

        // Suggest a counter offer item that the player could afford
        SimItemArchetypeId counterItem = totalOfferedVal >= 25.0f
            ? SimItemArchetypeId.BioluminescentSporePod
            : (totalOfferedVal >= 12.0f ? SimItemArchetypeId.ExtractedCanineTooth : SimItemArchetypeId.PlumpHelmetMushroom);

        return new BarterEvaluationResult(
            isAccepted: false,
            offeredTotalValue: totalOfferedVal,
            requestedTotalValue: totalRequestedVal,
            valueRatio: ratio,
            reputationDelta: insultPenalty,
            counterOfferItem: counterItem,
            counterOfferQuantity: 1,
            tribalUtterance: rejectUtterance,
            directiveToken: directive);
    }
}
