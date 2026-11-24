using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests;

public class DwarvenAlembicStationTests
{
    [Fact]
    public void DwarvenAlembicStation_StructIsUnmanagedAndBlittable()
    {
        // Enforces Law I (0-byte GC alloc, unmanaged struct)
        Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<DwarvenAlembicStation>() == false,
            "DwarvenAlembicStation must be an unmanaged struct with zero managed references!");
    }

    [Fact]
    public void DwarvenAlembicStation_ZeroHeapAlloc_Across1000Ticks()
    {
        var station = DwarvenAlembicStation.CreateDefault(10, 20, 30);
        station.TryAddMash(SimItemArchetypeId.CaveWheatSheaf, units: 2);

        // Warm up JIT
        station.StepTick(0.016f);

        long memBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            station.StepTick(0.016f);
        }

        long memAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, memAfter - memBefore);
    }

    [Fact]
    public void CaveWheat_FermentsIntoHeartyDwarvenAle_PreservingSeedOneToOne()
    {
        var station = DwarvenAlembicStation.CreateDefault(0, 0, 0);
        bool loaded = station.TryAddMash(SimItemArchetypeId.CaveWheatSheaf, units: 3);
        Assert.True(loaded);
        Assert.Equal(AlembicStage.Fermenting, station.Stage);
        Assert.Equal(SimItemArchetypeId.HeartyDwarvenAle, station.OutputDrink);

        // Step until fermentation completes (~13 seconds)
        for (int i = 0; i < 900; i++)
        {
            station.StepTick(0.016f);
        }

        Assert.Equal(AlembicStage.ReadyToDraw, station.Stage);
        Assert.Equal(6, station.OutputDrinkUnits);
        Assert.Equal(3, station.OutputSeedUnits); // 1:1 seed conservation invariant

        bool drawn = station.TryDrawDrink(out var drink, out int drinkCount, out int seedCount);
        Assert.True(drawn);
        Assert.Equal(SimItemArchetypeId.HeartyDwarvenAle, drink);
        Assert.Equal(6, drinkCount);
        Assert.Equal(3, seedCount);
        Assert.Equal(AlembicStage.Idle, station.Stage);
    }

    [Fact]
    public void PlumpHelmet_UnderRunicHeat_DistillsIntoCinderTincture()
    {
        var station = DwarvenAlembicStation.CreateDefault(0, 0, 0);

        // Stoke hearth with runic embers
        station.StokeRunicHearth(fuelSeconds: 300.0f);
        Assert.True(station.TemperatureUrist >= 10200.0f);
        Assert.Equal(1, station.RunicEmpowerment);

        // Add Plump Helmet mash under hot distillation conditions
        bool loaded = station.TryAddMash(SimItemArchetypeId.PlumpHelmetMushroom, units: 2);
        Assert.True(loaded);
        Assert.Equal(AlembicStage.Distilling, station.Stage);
        Assert.Equal(SimItemArchetypeId.CinderTincture, station.OutputDrink);

        // Step until distillation completes (~10-14 seconds)
        for (int i = 0; i < 900; i++)
        {
            station.StepTick(0.016f);
        }

        Assert.Equal(AlembicStage.ReadyToDraw, station.Stage);
        Assert.Equal(4, station.OutputDrinkUnits);
        Assert.Equal(2, station.OutputSeedUnits); // 1:1 spore conservation invariant

        bool drawn = station.TryDrawDrink(out var drink, out int drinkCount, out int seedCount);
        Assert.True(drawn);
        Assert.Equal(SimItemArchetypeId.CinderTincture, drink);
        Assert.Equal(4, drinkCount);
        Assert.Equal(2, seedCount);
    }

    [Fact]
    public void TargetingChecks_CorrectlyIdentifyStationComponents()
    {
        int sx = 50, sy = 60, sz = 70;
        var station = DwarvenAlembicStation.CreateDefault(sx, sy, sz);

        Assert.True(station.IsTargetingRetort(sx - 3, sy + 1, sz + 1));
        Assert.True(station.IsTargetingRetort(sx + 1, sy + 1, sz + 3)); // Bronze Runic Alembic Workstation (Priority H)
        Assert.True(station.IsTargetingCondenser(sx - 2, sy + 1, sz + 1));
        Assert.True(station.IsTargetingFermentVat(sx - 1, sy + 1, sz + 1));
        Assert.True(station.IsTargetingHearth(sx - 3, sy + 1, sz + 2));

        // Miss check
        Assert.False(station.IsTargetingRetort(sx, sy, sz));
        Assert.False(station.IsTargetingCondenser(sx, sy, sz));
        Assert.False(station.IsTargetingFermentVat(sx, sy, sz));
        Assert.False(station.IsTargetingHearth(sx, sy, sz));
    }
}
