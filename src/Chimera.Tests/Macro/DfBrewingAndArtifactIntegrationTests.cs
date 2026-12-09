using System;
using Chimera.Core.Macro.Brewing;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfBrewingAndArtifactIntegrationTests
{
    [Fact]
    public void DfBrewingEngine_All4Beverages_MapToRegisteredArchetypes_AndModulateWorkSpeed()
    {
        Assert.Equal(SimItemArchetypeId.DwarvenWine, DfBrewingEngine.MapBeverageToArchetype(DfBeverageType.DwarvenWine));
        Assert.Equal(SimItemArchetypeId.DwarvenBeer, DfBrewingEngine.MapBeverageToArchetype(DfBeverageType.DwarvenBeer));
        Assert.Equal(SimItemArchetypeId.HeartyDwarvenAle, DfBrewingEngine.MapBeverageToArchetype(DfBeverageType.DwarvenAle));
        Assert.Equal(SimItemArchetypeId.DwarvenRum, DfBrewingEngine.MapBeverageToArchetype(DfBeverageType.DwarvenRum));

        float buzzMod = DfBrewingEngine.CalculateDwarvenWorkModifier(0.05f, 10.0f, 0.5f);
        float soberMod = DfBrewingEngine.CalculateDwarvenWorkModifier(0.0f, 100.0f, 0.5f);
        float withdrawMod = DfBrewingEngine.CalculateDwarvenWorkModifier(0.0f, 5400.0f, 0.8f);
        float drunkMod = DfBrewingEngine.CalculateDwarvenWorkModifier(0.28f, 5.0f, 0.5f);

        Assert.Equal(1.10f, buzzMod, 3);
        Assert.Equal(1.00f, soberMod, 3);
        Assert.True(withdrawMod < 1.0f);
        Assert.True(drunkMod < 1.0f);
    }

    [Fact]
    public void DfArtifactWorkshopEngine_ResolvesRealMaterialId_NeverSoilPeat_AndTradeDepotStoresUniqueArtifacts()
    {
        var moods = new DfStrangeMoodState[1];
        moods[0] = new DfStrangeMoodState(201u, DfStrangeMoodType.Fey, DfCraftingDemandFlags.MetalBars | DfCraftingDemandFlags.CutGems, startMicroTick: 100);
        moods[0].DemandsSatisfied = moods[0].DemandsRequired;

        var artifacts = new DfArtifactRecord[2];
        int count = 0;
        DfArtifactWorkshopEngine.Step(moods, artifacts, ref count, currentMicroTick: 120);

        Assert.Equal(1, count);
        Assert.Equal((ushort)MaterialId.MetalAdamantine, artifacts[0].PrimaryMaterialId);
        Assert.NotEqual((ushort)MaterialId.SoilPeat, artifacts[0].PrimaryMaterialId);
        Assert.True(DfArtifactWorkshopEngine.TryGetDemandArchetype(DfCraftingDemandFlags.CutGems, out var gemArch));
        Assert.Equal(SimItemArchetypeId.CutGemstone, gemArch);

        // Trade depot must NOT stack distinct MasterworkArtifacts
        var depot = DwarvenTradeDepotStation.CreateDefault(System.Numerics.Vector3.Zero);
        Assert.True(DwarvenTradeDepotStation.DepositItem(ref depot, (ushort)TradeCommodityKind.MasterworkArtifact, 1, 5000f, 3.2f));
        Assert.True(DwarvenTradeDepotStation.DepositItem(ref depot, (ushort)TradeCommodityKind.MasterworkArtifact, 1, 9500f, 3.2f));
        Assert.Equal(14500f, depot.TotalDepotValue, 1);
    }

    [Fact]
    public void DfBrewingAndArtifactEngines_ZeroSteadyStateGcAllocations()
    {
        Span<DfFermentationVat> vats = stackalloc DfFermentationVat[4];
        vats[0] = DfBrewingEngine.CreateVat(1, DfBeverageType.DwarvenWine);
        vats[1] = DfBrewingEngine.CreateVat(2, DfBeverageType.DwarvenBeer);
        vats[2] = DfBrewingEngine.CreateVat(3, DfBeverageType.DwarvenAle);
        vats[3] = DfBrewingEngine.CreateVat(4, DfBeverageType.DwarvenRum);

        Span<DfStrangeMoodState> moods = stackalloc DfStrangeMoodState[2];
        Span<DfArtifactRecord> artifacts = stackalloc DfArtifactRecord[4];
        int artCount = 0;

        for (int w = 0; w < 64; w++)
        {
            DfBrewingEngine.StepVat(ref vats[0], 1f / 60f);
            DfArtifactWorkshopEngine.Step(moods, artifacts, ref artCount, (ulong)w);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 64; t < 1064; t++)
        {
            for (int i = 0; i < vats.Length; i++)
                DfBrewingEngine.StepVat(ref vats[i], 1f / 60f);
            DfArtifactWorkshopEngine.Step(moods, artifacts, ref artCount, (ulong)t);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
