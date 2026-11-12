using System;
using System.Numerics;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Items;

public class SimItemOwnershipTests
{
    [Fact]
    public void SimItem_UniqueInstances_HaveDistinctIdsAndOwners()
    {
        // Two daggers forged by the same smith
        ulong smithId = 501;
        ulong heroId = 1;
        ulong dwarfUristId = 1002;

        var heroDagger = SimItemOwnershipEngine.CreateInstance(
            archetype: SimItemArchetypeId.CarvingDagger,
            material: MaterialId.MetalSteel,
            crafterEntityId: smithId,
            ownerEntityId: heroId,
            quality: SimItemQuality.Standard,
            baseMassKg: 0.45f,
            baseSharpness: 0.95f,
            baseContactAreaMm2: 8.0f
        );

        var dwarfDagger = SimItemOwnershipEngine.CreateInstance(
            archetype: SimItemArchetypeId.CarvingDagger,
            material: MaterialId.MetalSteel,
            crafterEntityId: smithId,
            ownerEntityId: dwarfUristId,
            quality: SimItemQuality.Standard,
            baseMassKg: 0.45f,
            baseSharpness: 0.95f,
            baseContactAreaMm2: 8.0f
        );

        Assert.NotEqual(heroDagger.InstanceId, dwarfDagger.InstanceId);
        Assert.Equal(heroId, heroDagger.OwnerEntityId);
        Assert.Equal(dwarfUristId, dwarfDagger.OwnerEntityId);
        Assert.False(SimItemOwnershipEngine.IsStolen(heroDagger, heroId));
        Assert.False(SimItemOwnershipEngine.IsStolen(dwarfDagger, dwarfUristId));
    }

    [Fact]
    public void SimItem_TheftDetection_IdentifiesStolenPossession()
    {
        ulong heroId = 1;
        ulong thiefGoblinId = 666;

        var dagger = SimItemOwnershipEngine.CreateInstance(
            archetype: SimItemArchetypeId.CarvingDagger,
            material: MaterialId.MetalSteel,
            crafterEntityId: heroId,
            ownerEntityId: heroId,
            quality: SimItemQuality.Masterwork,
            baseMassKg: 0.45f,
            baseSharpness: 1.0f,
            baseContactAreaMm2: 6.0f
        );

        // Thief picks up hero's dagger
        SimItemOwnershipEngine.PickUpItem(ref dagger, thiefGoblinId);

        Assert.Equal(heroId, dagger.OwnerEntityId);
        Assert.Equal(thiefGoblinId, dagger.HolderEntityId);
        Assert.True(SimItemOwnershipEngine.IsStolen(dagger, thiefGoblinId));

        // When returned to hero, theft flag clears
        SimItemOwnershipEngine.PickUpItem(ref dagger, heroId);
        Assert.False(SimItemOwnershipEngine.IsStolen(dagger, heroId));
    }

    [Fact]
    public void SimItem_KineticStrikeWear_ExpandsContactAreaAndDulls()
    {
        var pickaxe = SimItemOwnershipEngine.CreateInstance(
            archetype: SimItemArchetypeId.IronPickaxe,
            material: MaterialId.MetalIron,
            crafterEntityId: 10,
            ownerEntityId: 1,
            quality: SimItemQuality.Standard,
            baseMassKg: 2.45f,
            baseSharpness: 0.85f,
            baseContactAreaMm2: 18.0f
        );

        float initialArea = pickaxe.ContactAreaMm2;
        float initialSharpness = pickaxe.SharpnessRatio;

        // Strike solid granite (4800 kPa) with 30 kg·m/s momentum for 100 swings
        for (int i = 0; i < 100; i++)
        {
            SimItemOwnershipEngine.ApplyStrikeWear(ref pickaxe, strikeMomentum: 30.0f, targetHardnessKpa: 4800.0f);
        }

        Assert.True(pickaxe.ContactAreaMm2 > initialArea, "Contact area must expand as edge dulls");
        Assert.True(pickaxe.SharpnessRatio < initialSharpness, "Sharpness must degrade from repeated granite strikes");
        Assert.True(pickaxe.WearAccumulated > 0.0f);
    }

    [Fact]
    public void SimItem_GrindstoneSharpening_RestoresSharpnessAndConservesMass()
    {
        var blade = SimItemOwnershipEngine.CreateInstance(
            archetype: SimItemArchetypeId.GladiusSword,
            material: MaterialId.MetalSteel,
            crafterEntityId: 10,
            ownerEntityId: 1,
            quality: SimItemQuality.Fine,
            baseMassKg: 1.40f,
            baseSharpness: 0.90f,
            baseContactAreaMm2: 22.0f
        );

        // Simulate dulling
        for (int i = 0; i < 50; i++)
        {
            SimItemOwnershipEngine.ApplyStrikeWear(ref blade, strikeMomentum: 20.0f, targetHardnessKpa: 5200.0f);
        }

        float dulledArea = blade.ContactAreaMm2;
        float preSharpenMass = blade.MassKg;

        // Sharpen at grindstone
        SimItemOwnershipEngine.SharpenItem(ref blade, grindRatio: 0.005f);

        Assert.True(blade.ContactAreaMm2 < dulledArea, "Grindstone must concentrate contact area");
        Assert.True(blade.MassKg < preSharpenMass, "Grindstone must remove microscopic mass (Law X: Mass Conservation)");
        Assert.Equal(0.0f, blade.WearAccumulated);
    }

    [Fact]
    public void SimItem_Contamination_TracksSurfaceBloodAndCleansInWater()
    {
        var sword = SimItemOwnershipEngine.CreateInstance(
            archetype: SimItemArchetypeId.GladiusSword,
            material: MaterialId.MetalSteel,
            crafterEntityId: 1,
            ownerEntityId: 1,
            quality: SimItemQuality.Standard,
            baseMassKg: 1.40f,
            baseSharpness: 0.90f,
            baseContactAreaMm2: 22.0f
        );

        Assert.Equal(MaterialId.None, sword.Contaminant);

        // Pierce troglodyte tissue
        SimItemOwnershipEngine.Contaminate(ref sword, MaterialId.Bone);
        Assert.Equal(MaterialId.Bone, sword.Contaminant);

        // Wash in cavern water basin
        SimItemOwnershipEngine.CleanBlade(ref sword);
        Assert.Equal(MaterialId.None, sword.Contaminant);
    }

    [Fact]
    public void SimItem_ZeroHeapAlloc_DuringTickLoop()
    {
        var item = SimItemOwnershipEngine.CreateInstance(
            archetype: SimItemArchetypeId.IronPickaxe,
            material: MaterialId.MetalIron,
            crafterEntityId: 1,
            ownerEntityId: 1,
            quality: SimItemQuality.Standard,
            baseMassKg: 2.45f,
            baseSharpness: 0.85f,
            baseContactAreaMm2: 18.0f
        );

        // Warm up JIT
        for (int i = 0; i < 10; i++)
        {
            SimItemOwnershipEngine.ApplyStrikeWear(ref item, 10.0f, 4000.0f);
            var striker = item.ToStrikerGeometry();
            _ = striker.Momentum;
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            SimItemOwnershipEngine.ApplyStrikeWear(ref item, 10.0f, 4000.0f);
            var striker = item.ToStrikerGeometry();
            _ = striker.Momentum;
            _ = SimItemOwnershipEngine.IsStolen(item, 1);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;
        Assert.Equal(0, delta);
    }
}
