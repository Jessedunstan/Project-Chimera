using System;
using Chimera.Core.Macro.Items;
using Chimera.Core.Micro.Social;
using Xunit;

namespace Chimera.Tests.Micro;

public class SubterraneanBarterTests
{
    [Fact]
    public void BarterEngine_ItemAppraisal_MetalWeaponsAndRelicsHaveHighestValue()
    {
        float adamantineVal = SubterraneanBarterEngine.GetTroglodyteItemAppraisal(SimItemArchetypeId.AdamantineBlade);
        float ironPickVal = SubterraneanBarterEngine.GetTroglodyteItemAppraisal(SimItemArchetypeId.IronPickaxe);
        float gemVal = SubterraneanBarterEngine.GetTroglodyteItemAppraisal(SimItemArchetypeId.DragonEyeJewel);
        float sporeVal = SubterraneanBarterEngine.GetTroglodyteItemAppraisal(SimItemArchetypeId.BioluminescentSporePod);
        float stoneVal = SubterraneanBarterEngine.GetTroglodyteItemAppraisal(SimItemArchetypeId.GraniteVoxelBlock);

        Assert.True(adamantineVal > ironPickVal);
        Assert.True(gemVal > sporeVal);
        Assert.True(sporeVal > stoneVal);
        Assert.Equal(1.0f, stoneVal);
        Assert.Equal(60.0f, ironPickVal);
        Assert.Equal(120.0f, gemVal);
    }

    [Fact]
    public void BarterEngine_FairTradeWithNeutralTribe_SucceedsAndIncreasesReputation()
    {
        var tribe = TroglodyteTribeState.CreateDefault(1);
        Assert.Equal(TroglodyteTribeDisposition.Neutral, tribe.Disposition);
        Assert.Equal(0.0f, tribe.Reputation);

        // Offer: 1 Iron Pickaxe (60) for 2 Bioluminescent Spore Pods (25 x 2 = 50)
        // Ratio = 60 / 50 = 1.20 >= 1.05
        var result = SubterraneanBarterEngine.EvaluateBarter(
            ref tribe,
            offeredItem: SimItemArchetypeId.IronPickaxe,
            offeredQuantity: 1,
            requestedItem: SimItemArchetypeId.BioluminescentSporePod,
            requestedQuantity: 2);

        Assert.True(result.IsAccepted);
        Assert.True(result.ReputationDelta > 0f);
        Assert.Equal(1, tribe.SuccessfulTrades);
        Assert.True(tribe.Reputation > 0.0f);
        Assert.Equal(DialogueDirectiveToken.TradeOpened, result.DirectiveToken);
        Assert.Contains("Deal struck", result.TribalUtterance);
    }

    [Fact]
    public void BarterEngine_LowballOffer_RejectedWithInsultPenalty()
    {
        var tribe = TroglodyteTribeState.CreateDefault(1);

        // Offer: 1 Granite Block (1.0) for 1 Dragon Eye Jewel (120.0)
        // Ratio = 1.0 / 120.0 = 0.0083 << 1.05
        var result = SubterraneanBarterEngine.EvaluateBarter(
            ref tribe,
            offeredItem: SimItemArchetypeId.GraniteVoxelBlock,
            offeredQuantity: 1,
            requestedItem: SimItemArchetypeId.DragonEyeJewel,
            requestedQuantity: 1);

        Assert.False(result.IsAccepted);
        Assert.True(result.ReputationDelta < 0f);
        Assert.Equal(1, tribe.RejectedTrades);
        Assert.True(tribe.Reputation < 0.0f);
        Assert.Equal(DialogueDirectiveToken.InsultRetaliated, result.DirectiveToken);
        Assert.Contains("Hiss!", result.TribalUtterance);
    }

    [Fact]
    public void BarterEngine_PureGift_IncreasesReputationAndReturnsSporePod()
    {
        var tribe = TroglodyteTribeState.CreateDefault(1);

        // Gift: 1 Dwarven Ale (28.0) with requestedItem = None
        var result = SubterraneanBarterEngine.EvaluateBarter(
            ref tribe,
            offeredItem: SimItemArchetypeId.HeartyDwarvenAle,
            offeredQuantity: 1,
            requestedItem: SimItemArchetypeId.None,
            requestedQuantity: 0);

        Assert.True(result.IsAccepted);
        Assert.True(result.ReputationDelta >= 5.0f);
        Assert.Equal(SimItemArchetypeId.BioluminescentSporePod, result.CounterOfferItem);
        Assert.Contains("honors generous stranger", result.TribalUtterance);
    }

    [Fact]
    public void BarterEngine_ReputationTransitions_AccuratelyModifiesTribeDisposition()
    {
        var tribe = TroglodyteTribeState.CreateDefault(1);
        Assert.Equal(TroglodyteTribeDisposition.Neutral, tribe.Disposition);

        // Drop reputation to Hostile
        tribe.ApplyReputationDelta(-50.0f);
        Assert.Equal(TroglodyteTribeDisposition.Hostile, tribe.Disposition);

        // Raise reputation to Curious
        tribe.ApplyReputationDelta(95.0f); // -50 + 95 = 45 -> Curious
        Assert.Equal(TroglodyteTribeDisposition.Curious, tribe.Disposition);

        // Raise reputation to Allied
        tribe.ApplyReputationDelta(35.0f); // 45 + 35 = 80 -> Allied
        Assert.Equal(TroglodyteTribeDisposition.Allied, tribe.Disposition);
    }

    [Fact]
    public void BarterEngine_AlliedTribe_GrantsKinshipDiscount()
    {
        var tribe = TroglodyteTribeState.CreateDefault(1);
        tribe.ApplyReputationDelta(85.0f);
        Assert.Equal(TroglodyteTribeDisposition.Allied, tribe.Disposition);

        // Requested: 1 Spore Pod (25.0)
        // Allied discount expects ratio >= 0.75 (so offer of >= 18.75 accepted)
        // Offer: 1 Hardtack Bread (20.0) -> Ratio = 20 / 25 = 0.80 >= 0.75
        var result = SubterraneanBarterEngine.EvaluateBarter(
            ref tribe,
            offeredItem: SimItemArchetypeId.HardtackDwarfBread,
            offeredQuantity: 1,
            requestedItem: SimItemArchetypeId.BioluminescentSporePod,
            requestedQuantity: 1);

        Assert.True(result.IsAccepted);
        Assert.Contains("Brother of the deep rock", result.TribalUtterance);
    }

    [Fact]
    public void BarterEngine_ZeroSteadyStateHeapAllocation()
    {
        var tribe = TroglodyteTribeState.CreateDefault(1);

        // JIT warm up
        for (int i = 0; i < 16; i++)
        {
            _ = SubterraneanBarterEngine.EvaluateBarter(
                ref tribe,
                SimItemArchetypeId.IronPickaxe,
                1,
                SimItemArchetypeId.BioluminescentSporePod,
                1);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            _ = SubterraneanBarterEngine.EvaluateBarter(
                ref tribe,
                SimItemArchetypeId.IronPickaxe,
                1,
                SimItemArchetypeId.BioluminescentSporePod,
                1);
        }

        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        Assert.Equal(0, allocDelta);
    }
}
