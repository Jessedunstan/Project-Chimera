namespace Chimera.Tests;

using System;
using System.Numerics;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Physics;
using Xunit;

public class CollectorOrbAndMaterialBagTests
{
    [Theory]
    [InlineData(MaterialId.SoilLoam, true)]
    [InlineData(MaterialId.RockGranite, true)]
    [InlineData(MaterialId.OreHematite, true)]
    [InlineData(MaterialId.WoodOak, true)]
    [InlineData(MaterialId.None, false)]
    [InlineData(MaterialId.LiquidWater, false)]
    [InlineData(MaterialId.LiquidMagma, false)]
    public void MaterialBagOfHolding_CanAcceptMaterial_AcceptsSolidsAndRejectsNoneAndFluids(
        MaterialId material,
        bool expected)
    {
        Assert.Equal(expected, MaterialBagOfHolding.CanAcceptMaterial(material));
    }

    [Fact]
    public void MaterialBagOfHolding_CanAcceptMaterial_RejectsOutOfRangeMaterialId()
    {
        Assert.False(MaterialBagOfHolding.CanAcceptMaterial(unchecked((MaterialId)(-1))));
        Assert.False(MaterialBagOfHolding.CanAcceptMaterial((MaterialId)MaterialBagOfHolding.MaxMaterialSlots));
    }

    [Fact]
    public void MaterialBagOfHolding_TryDepositMaterial_SupportsLargeQuantitiesAndRejectsInvalidInputs()
    {
        var bag = new MaterialBagOfHolding();

        Assert.True(bag.IsEmpty);
        Assert.Equal(0L, bag.TotalMaterialUnits);
        Assert.Equal(0, bag.DistinctMaterialCount);

        Assert.False(bag.TryDepositMaterial(MaterialId.None, 10));
        Assert.False(bag.TryDepositMaterial(MaterialId.LiquidWater, 50));
        Assert.False(bag.TryDepositMaterial(MaterialId.LiquidMagma, 50));
        Assert.False(bag.TryDepositMaterial(MaterialId.SoilLoam, 0));
        Assert.False(bag.TryDepositMaterial(MaterialId.SoilLoam, -5));

        Assert.True(bag.IsEmpty);

        Assert.True(bag.TryDepositMaterial(MaterialId.RockGranite, 1_500_000L));
        Assert.True(bag.TryDepositMaterial(MaterialId.OreHematite, 2_250_000L));
        Assert.True(bag.TryDepositMaterial(MaterialId.SoilLoam, 500_000L));
        Assert.True(bag.TryDepositMaterial(MaterialId.RockGranite, 500_000L));

        Assert.False(bag.IsEmpty);
        Assert.Equal(2_000_000L, bag.GetCount(MaterialId.RockGranite));
        Assert.Equal(2_250_000L, bag.GetCount(MaterialId.OreHematite));
        Assert.Equal(500_000L, bag.GetCount(MaterialId.SoilLoam));
        Assert.Equal(0L, bag.GetCount(MaterialId.WoodOak));
        Assert.Equal(4_750_000L, bag.TotalMaterialUnits);
        Assert.Equal(3, bag.DistinctMaterialCount);
    }

    [Fact]
    public void MaterialBagOfHolding_TryWithdrawMaterial_DecrementsUpdatesDistinctCountAndRejectsInsufficient()
    {
        var bag = new MaterialBagOfHolding();
        Assert.True(bag.TryDepositMaterial(MaterialId.WoodOak, 100));
        Assert.True(bag.TryDepositMaterial(MaterialId.OreHematite, 25));

        Assert.False(bag.TryWithdrawMaterial(MaterialId.WoodOak, 0));
        Assert.False(bag.TryWithdrawMaterial(MaterialId.WoodOak, -1));
        Assert.False(bag.TryWithdrawMaterial(MaterialId.LiquidWater, 1));
        Assert.False(bag.TryWithdrawMaterial(MaterialId.OreHematite, 26));
        Assert.False(bag.TryWithdrawMaterial(MaterialId.SoilLoam, 1));

        Assert.True(bag.TryWithdrawMaterial(MaterialId.WoodOak, 40));
        Assert.Equal(60L, bag.GetCount(MaterialId.WoodOak));
        Assert.Equal(85L, bag.TotalMaterialUnits);
        Assert.Equal(2, bag.DistinctMaterialCount);

        Assert.True(bag.TryWithdrawMaterial(MaterialId.OreHematite, 25));
        Assert.Equal(0L, bag.GetCount(MaterialId.OreHematite));
        Assert.Equal(60L, bag.TotalMaterialUnits);
        Assert.Equal(1, bag.DistinctMaterialCount);

        Assert.False(bag.TryWithdrawMaterial(MaterialId.OreHematite, 1));

        Assert.True(bag.TryWithdrawMaterial(MaterialId.WoodOak, 60));
        Assert.Equal(0L, bag.GetCount(MaterialId.WoodOak));
        Assert.Equal(0L, bag.TotalMaterialUnits);
        Assert.Equal(0, bag.DistinctMaterialCount);
        Assert.True(bag.IsEmpty);
    }

    [Fact]
    public void MaterialBagOfHolding_CopyTopEntries_ReturnsEntriesSortedDescendingByCount()
    {
        var bag = new MaterialBagOfHolding();
        Span<MaterialBagEntry> emptyCheck = stackalloc MaterialBagEntry[4];
        Assert.Equal(0, bag.CopyTopEntries(emptyCheck));

        Assert.True(bag.TryDepositMaterial(MaterialId.SoilLoam, 120));
        Assert.True(bag.TryDepositMaterial(MaterialId.RockGranite, 5_000_000));
        Assert.True(bag.TryDepositMaterial(MaterialId.OreHematite, 42_000));
        Assert.True(bag.TryDepositMaterial(MaterialId.WoodOak, 900));

        Assert.Equal(0, bag.CopyTopEntries(Span<MaterialBagEntry>.Empty));

        Span<MaterialBagEntry> allEntries = stackalloc MaterialBagEntry[8];
        int writtenAll = bag.CopyTopEntries(allEntries);
        Assert.Equal(4, writtenAll);
        Assert.Equal(new MaterialBagEntry(MaterialId.RockGranite, 5_000_000), allEntries[0]);
        Assert.Equal(new MaterialBagEntry(MaterialId.OreHematite, 42_000), allEntries[1]);
        Assert.Equal(new MaterialBagEntry(MaterialId.WoodOak, 900), allEntries[2]);
        Assert.Equal(new MaterialBagEntry(MaterialId.SoilLoam, 120), allEntries[3]);

        Span<MaterialBagEntry> topTwo = stackalloc MaterialBagEntry[2];
        int writtenTopTwo = bag.CopyTopEntries(topTwo);
        Assert.Equal(2, writtenTopTwo);
        Assert.Equal(new MaterialBagEntry(MaterialId.RockGranite, 5_000_000), topTwo[0]);
        Assert.Equal(new MaterialBagEntry(MaterialId.OreHematite, 42_000), topTwo[1]);
    }

    [Fact]
    public void CollectorOrb_WhenIdle_OrbitsNearHero()
    {
        var orb = new CollectorOrbFamiliarEngine();
        var detonateEngine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var bag = new MaterialBagOfHolding();
        var heroPosition = new Vector3(10.0f, 2.0f, -4.0f);

        orb.Reset(heroPosition);

        for (ulong tick = 1; tick <= 120; tick++)
        {
            orb.StepMicroTick(tick, heroPosition, detonateEngine, bag);
            Assert.Equal(CollectorOrbState.OrbitingHero, orb.State);
            float distToHero = Vector3.Distance(orb.Position, heroPosition);
            Assert.InRange(distToHero, 0.2f, 4.0f);
        }

        CollectorOrbSnapshot snapshot = orb.CreateSnapshot(120UL, bag);
        Assert.Equal(CollectorOrbState.OrbitingHero, snapshot.State);
        Assert.True(snapshot.IsEnabled);
        Assert.False(snapshot.HasTarget);
        Assert.Equal(0L, snapshot.TotalCollectedUnits);
        Assert.Equal(0, snapshot.DistinctMaterialsCount);
    }

    [Fact]
    public void CollectorOrb_SeeksVacuumsAndDepositsEmittedTerrainMicroDebris()
    {
        var orb = new CollectorOrbFamiliarEngine();
        var detonateEngine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var bag = new MaterialBagOfHolding();
        var heroPosition = Vector3.Zero;

        orb.Reset(heroPosition);

        const int emittedCount = 8;
        detonateEngine.EmitTerrainMicroDebris(
            worldOrigin: new Vector3(3.5f, 0.5f, 0.0f),
            impulseVelocity: Vector3.Zero,
            material: MaterialId.RockGranite,
            count: emittedCount);
        detonateEngine.StepMicroTick(0UL);
        Assert.Equal(emittedCount, detonateEngine.ActiveDebrisCount);

        bool sawSeeking = false;
        bool sawVacuuming = false;

        for (ulong tick = 1; tick <= 120; tick++)
        {
            detonateEngine.StepMicroTick(tick);
            orb.StepMicroTick(tick, heroPosition, detonateEngine, bag);

            if (orb.State == CollectorOrbState.SeekingDebris)
            {
                sawSeeking = true;
            }
            else if (orb.State == CollectorOrbState.Vacuuming)
            {
                sawVacuuming = true;
            }
        }

        Assert.True(sawSeeking, "Orb should transition to SeekingDebris when micro-debris is within pickup radius.");
        Assert.True(sawVacuuming, "Orb should transition to Vacuuming when collecting micro-debris.");
        Assert.Equal(0, detonateEngine.ActiveDebrisCount);
        Assert.Equal(emittedCount, bag.GetCount(MaterialId.RockGranite));
        Assert.Equal(emittedCount, bag.TotalMaterialUnits);
        Assert.Equal(1, bag.DistinctMaterialCount);

        CollectorOrbSnapshot snapshot = orb.CreateSnapshot(120UL, bag);
        Assert.Equal(CollectorOrbState.OrbitingHero, snapshot.State);
        Assert.Equal(MaterialId.RockGranite, snapshot.LastCollectedMaterial);
        Assert.Equal(emittedCount, snapshot.TotalCollectedUnits);
        Assert.Equal(1, snapshot.DistinctMaterialsCount);
    }

    [Fact]
    public void CollectorOrb_WhenDisabled_EntersDisabledStateAndDoesNotConsumeDebris()
    {
        var orb = new CollectorOrbFamiliarEngine();
        var detonateEngine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var bag = new MaterialBagOfHolding();
        var heroPosition = Vector3.Zero;

        orb.Reset(heroPosition);

        const int emittedCount = 6;
        detonateEngine.EmitTerrainMicroDebris(
            worldOrigin: new Vector3(0.5f, 1.0f, 0.0f),
            impulseVelocity: Vector3.Zero,
            material: MaterialId.OreHematite,
            count: emittedCount);
        detonateEngine.StepMicroTick(0UL);
        Assert.Equal(emittedCount, detonateEngine.ActiveDebrisCount);

        orb.IsEnabled = false;

        for (ulong tick = 1; tick <= 60; tick++)
        {
            detonateEngine.StepMicroTick(tick);
            orb.StepMicroTick(tick, heroPosition, detonateEngine, bag);
            Assert.Equal(CollectorOrbState.Disabled, orb.State);
        }

        Assert.Equal(emittedCount, detonateEngine.ActiveDebrisCount);
        Assert.Equal(0L, bag.GetCount(MaterialId.OreHematite));
        Assert.Equal(0L, bag.TotalMaterialUnits);

        CollectorOrbSnapshot snapshot = orb.CreateSnapshot(60UL, bag);
        Assert.Equal(CollectorOrbState.Disabled, snapshot.State);
        Assert.False(snapshot.IsEnabled);
        Assert.False(snapshot.HasTarget);
    }

    [Fact]
    public void CollectorOrb_StepMicroTickAndCreateSnapshot_SteadyStateZeroHeapAllocations()
    {
        var orb = new CollectorOrbFamiliarEngine();
        var detonateEngine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var bag = new MaterialBagOfHolding();
        var heroPosition = Vector3.Zero;

        orb.Reset(heroPosition);

        // Warm up both orbiting and debris collection paths before measuring
        detonateEngine.EmitTerrainMicroDebris(
            worldOrigin: new Vector3(2.0f, 0.5f, 0.0f),
            impulseVelocity: Vector3.Zero,
            material: MaterialId.SoilLoam,
            count: 6);
        for (ulong tick = 1; tick <= 120; tick++)
        {
            orb.StepMicroTick(tick, heroPosition, detonateEngine, bag);
            _ = orb.CreateSnapshot(tick, bag);
        }

        // Seed fresh debris so the measured window covers SeekingDebris, Vacuuming, and OrbitingHero
        detonateEngine.EmitTerrainMicroDebris(
            worldOrigin: new Vector3(2.5f, 0.5f, 0.0f),
            impulseVelocity: Vector3.Zero,
            material: MaterialId.RockGranite,
            count: 6);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        long accumulator = 0;

        for (ulong tick = 121; tick <= 420; tick++)
        {
            orb.StepMicroTick(tick, heroPosition, detonateEngine, bag);
            CollectorOrbSnapshot snapshot = orb.CreateSnapshot(tick, bag);
            accumulator += snapshot.TotalCollectedUnits + (long)snapshot.State;
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long allocatedDelta = allocAfter - allocBefore;

        Assert.Equal(0L, allocatedDelta);
        Assert.True(accumulator > 0L);
    }
}
