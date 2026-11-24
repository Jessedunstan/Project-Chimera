using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Economy;
using Xunit;

namespace Chimera.Tests;

public class DwarvenTradeDepotStationTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(12, Marshal.SizeOf<TradeDepotSlot>());
        Assert.Equal(236, Marshal.SizeOf<DwarvenTradeDepotState>());
    }

    [Fact]
    public void StepSimulation_GuaranteesZeroGcAlloc_Across1000Ticks()
    {
        var state = DwarvenTradeDepotStation.CreateDefault(new Vector3(10, 64, 10));
        DwarvenTradeDepotStation.ArriveCaravan(ref state, DfCaravanSeason.AutumnDwarves);
        DwarvenTradeDepotStation.DepositItem(ref state, (ushort)TradeCommodityKind.DwarvenAle, 20, 15.0f, 2.0f);

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            DwarvenTradeDepotStation.StepSimulation(ref state, 1.0f / 60.0f);
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            DwarvenTradeDepotStation.StepSimulation(ref state, 1.0f / 60.0f);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
    }

    [Fact]
    public void DepositItem_StacksExistingCommodity_AndCalculatesValuation()
    {
        var state = DwarvenTradeDepotStation.CreateDefault(new Vector3(5, 60, 5));
        
        bool dep1 = DwarvenTradeDepotStation.DepositItem(ref state, (ushort)TradeCommodityKind.MetalIngotBronze, 5, 20.0f, 8.8f);
        bool dep2 = DwarvenTradeDepotStation.DepositItem(ref state, (ushort)TradeCommodityKind.MetalIngotBronze, 10, 20.0f, 8.8f);

        Assert.True(dep1);
        Assert.True(dep2);

        var slot = state.GetDepotSlot(0);
        Assert.Equal(15, slot.Quantity);
        Assert.Equal((ushort)TradeCommodityKind.MetalIngotBronze, slot.CommodityKind);
        Assert.True(state.TotalDepotValue > 0.0f);
    }

    [Fact]
    public void AppraisalValue_ScalesWithBrokerSkill_AndSeasonalDemand()
    {
        // Autumn Dwarves crave Dwarven Ale
        float noviceAle = DwarvenTradeDepotStation.CalculateAppraisalValue(
            (ushort)TradeCommodityKind.DwarvenAle, 
            baseValue: 10.0f, 
            brokerSkill: 0, 
            season: DfCaravanSeason.AutumnDwarves);

        float masterAle = DwarvenTradeDepotStation.CalculateAppraisalValue(
            (ushort)TradeCommodityKind.DwarvenAle, 
            baseValue: 10.0f, 
            brokerSkill: 100, 
            season: DfCaravanSeason.AutumnDwarves);

        Assert.True(noviceAle > 10.0f); // Demand multiplier elevates base price
        Assert.True(masterAle > noviceAle); // Master broker extracts superior valuation
    }

    [Fact]
    public void BarterNegotiation_EnforcesMinimumProfitMargin_AndExecutesTrade()
    {
        var state = DwarvenTradeDepotStation.CreateDefault(new Vector3(0, 50, 0));
        DwarvenTradeDepotStation.ArriveCaravan(ref state, DfCaravanSeason.AutumnDwarves);

        // Offer 100 value for 100 value -> Margin is 1.0x, dwarf caravan requires 1.15x
        DwarvenTradeDepotStation.SetBarterOffer(ref state, offeredValue: 100.0f, requestedValue: 100.0f);
        bool canAccept1 = DwarvenTradeDepotStation.CanFinalizeTrade(ref state, out float margin1);
        Assert.False(canAccept1);
        Assert.True(margin1 < 1.15f);

        // Offer 130 value for 100 value -> Margin is 1.30x >= 1.15x -> Accepted!
        DwarvenTradeDepotStation.SetBarterOffer(ref state, offeredValue: 130.0f, requestedValue: 100.0f);
        bool canAccept2 = DwarvenTradeDepotStation.CanFinalizeTrade(ref state, out float margin2);
        Assert.True(canAccept2);
        Assert.True(margin2 >= 1.15f);

        bool success = DwarvenTradeDepotStation.ExecuteBarterTransaction(ref state, out float finalOffered, out float finalReq);
        Assert.True(success);
        Assert.Equal(130.0f, finalOffered);
        Assert.Equal(100.0f, finalReq);
        Assert.True((state.Flags & 0x2) != 0); // TradeFinalized
    }

    [Fact]
    public void CaravanTimers_TransitionToPackingUpAndDeparted()
    {
        var state = DwarvenTradeDepotStation.CreateDefault(Vector3.Zero);
        DwarvenTradeDepotStation.ArriveCaravan(ref state, DfCaravanSeason.SpringElves);
        Assert.Equal(TradeDepotCaravanStatus.Stationed, state.CaravanStatus);

        // Step past stay duration (DefaultStayDuration = 180s)
        DwarvenTradeDepotStation.StepSimulation(ref state, 185.0f);
        Assert.Equal(TradeDepotCaravanStatus.PackingUp, state.CaravanStatus);

        // Step past packing duration (+10s)
        DwarvenTradeDepotStation.StepSimulation(ref state, 15.0f);
        Assert.Equal(TradeDepotCaravanStatus.Departed, state.CaravanStatus);
    }
}
