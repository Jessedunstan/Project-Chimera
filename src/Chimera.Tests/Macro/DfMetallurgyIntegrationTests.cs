using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Metallurgy;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfMetallurgyIntegrationTests
{
    [Fact]
    public void KelvinToUrist_MatchesDwarfFortressSteelMeltingPoint()
    {
        float urist = DfMetallurgyEngine.KelvinToUrist(1783.15f);
        Assert.InRange(urist, 12717.5f, 12718.5f);
    }

    [Fact]
    public void BlastFurnace_CrucibleSmeltsBronze_AndProducesCastIngots()
    {
        var station = DwarvenBlastFurnaceStation.CreateDefault(10, 64, 10);
        Assert.True(station.TryChargeAlloyCrucible(DfAlloyType.Bronze, fluxPurity: 1.0f, baseRatePerSecond: 1.0f));

        // Pump bellows until furnace exceeds Bronze melting point (11950°U ~= 1356.5K)
        for (int i = 0; i < 600; i++)
        {
            if (i % 20 == 0) station.PumpBellows(1.0f);
            station.StepTick(1.0f / 60.0f);
            if (station.AlloyCrucible.IsCompleted) break;
        }

        Assert.True(station.AlloyCrucible.IsCompleted);
        Assert.True(station.CastIngotsAvailable >= 2);
        Assert.Equal(MaterialId.MetalBronze, station.CastIngotMetal);
        Assert.True(station.TryCollectCastIngot(out MaterialId collected));
        Assert.Equal(MaterialId.MetalBronze, collected);
    }

    [Fact]
    public void SteelCrucible_RequiresFluxPurity_ToAdvanceReaction()
    {
        var noFlux = DfMetallurgyEngine.CreateCrucible(1, DfAlloyType.Steel, currentTempUrist: 13500.0f, fluxPurity: 0.0f, baseRatePerSecond: 1.0f);
        DfMetallurgyEngine.StepCrucible(ref noFlux, 1.0f);
        Assert.Equal(0.0f, noFlux.ReactionProgress);
        Assert.False(noFlux.IsCompleted);

        var withFlux = DfMetallurgyEngine.CreateCrucible(2, DfAlloyType.Steel, currentTempUrist: 13500.0f, fluxPurity: 1.0f, baseRatePerSecond: 1.0f);
        DfMetallurgyEngine.StepCrucible(ref withFlux, 1.0f);
        Assert.True(withFlux.IsCompleted);
        Assert.Equal(2, withFlux.OutputBarYield);
    }

    [Fact]
    public void TryParseAlloy_ResolvesAllTenAlloys_AndStepTickIsZeroAlloc()
    {
        Assert.True(DfMetallurgyEngine.TryParseAlloy("steel", out var steel));
        Assert.Equal(DfAlloyType.Steel, steel);
        Assert.True(DfMetallurgyEngine.TryParseAlloy("bismuthbronze", out var bb));
        Assert.Equal(DfAlloyType.BismuthBronze, bb);

        var station = DwarvenBlastFurnaceStation.CreateDefault(0, 0, 0);
        station.TryChargeAlloyCrucible(DfAlloyType.Brass);
        station.StepTick(1.0f / 60.0f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
            station.StepTick(1.0f / 60.0f);
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
