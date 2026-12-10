using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.History;
using Xunit;

namespace Chimera.Tests.Items;

/// <summary>
/// The rules of a depot trade: a taboo item is offered only on purpose (/trade offer), and a trade takes the real item
/// from the backpack (none in the backpack: no trade).
/// </summary>
public class TradeOfferRulesTests
{
    [Fact]
    public void TabooItem_PlainRightClick_OnlyWarns_OfferOnPurpose_GoesToTheCaravan()
    {
        var elves = DfEntityEthicProfile.CreateElvenEthics();
        Assert.True(DfTradeAndDiplomacyEngine.IsTabooOffer(elves, isWoodenGood: true));
        Assert.True(DfTradeAndDiplomacyEngine.ShouldWarnInsteadOfOffering(elves, isWoodenGood: true, offeredOnPurpose: false));
        Assert.False(DfTradeAndDiplomacyEngine.ShouldWarnInsteadOfOffering(elves, isWoodenGood: true, offeredOnPurpose: true));
        Assert.False(DfTradeAndDiplomacyEngine.ShouldWarnInsteadOfOffering(elves, isWoodenGood: false, offeredOnPurpose: false));
        Assert.False(DfTradeAndDiplomacyEngine.ShouldWarnInsteadOfOffering(DfEntityEthicProfile.CreateDwarvenEthics(), isWoodenGood: true, offeredOnPurpose: false));
    }

    [Fact]
    public void TakeForTrade_WithNoItemOfThatKind_IsRefused_AndWithOne_TakesExactlyOne()
    {
        var backpack = new SimItemContainer(containerId: 9, name: new FixedString64("Backpack"), capacity: 18, maxWeightKg: 100f, voxelX: 0, voxelY: 0, voxelZ: 0);
        Assert.False(backpack.TryExtractFirstOf(SimItemArchetypeId.MinersSafetyTorch, out _));
        Assert.False(backpack.TryExtractFirstOf(SimItemArchetypeId.None, out _));

        var torch = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.MinersSafetyTorch);
        var pick = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.IronPickaxe);
        Assert.True(backpack.TryInsertItem(ref pick, out _));
        Assert.True(backpack.TryInsertItem(ref torch, out _));
        float massBefore = backpack.TotalMassKg;

        Assert.True(backpack.TryExtractFirstOf(SimItemArchetypeId.MinersSafetyTorch, out var taken));
        Assert.Equal(SimItemArchetypeId.MinersSafetyTorch, taken.Archetype);
        Assert.Equal(1, backpack.ItemCount);
        Assert.Equal(massBefore - taken.MassKg, backpack.TotalMassKg, 4);
        Assert.False(backpack.TryExtractFirstOf(SimItemArchetypeId.MinersSafetyTorch, out _)); // no second free torch
    }
}
