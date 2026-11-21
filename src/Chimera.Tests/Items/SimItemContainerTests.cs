using System;
using System.Numerics;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Items;

public class SimItemContainerTests
{
    [Fact]
    public void Container_PureCSharp_HasZeroGodotReferences()
    {
        var asm = typeof(SimItemContainer).Assembly;
        var refs = asm.GetReferencedAssemblies();
        foreach (var r in refs)
        {
            Assert.DoesNotContain("Godot", r.Name, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Container_InsertAndExtract_MaintainsExactItemData()
    {
        var container = new SimItemContainer(
            containerId: 501,
            name: new FixedString64("Colony Oak Crate"),
            capacity: 18,
            maxWeightKg: 100f,
            voxelX: 10, voxelY: 20, voxelZ: 30);

        var pickaxe = SimItemOwnershipEngine.CreateInstance(
            archetype: SimItemArchetypeId.IronPickaxe,
            material: MaterialId.MetalIron,
            crafterEntityId: 101,
            ownerEntityId: 201,
            quality: SimItemQuality.Masterwork,
            baseMassKg: 1.85f,
            baseSharpness: 1.0f,
            baseContactAreaMm2: 2.0f);

        Assert.True(container.IsEmpty);
        Assert.False(container.IsFull);
        Assert.Equal(0, container.ItemCount);
        Assert.Equal(0f, container.TotalMassKg);

        // Insert
        Assert.True(container.TryInsertItem(ref pickaxe, out int slot));
        Assert.Equal(0, slot);
        Assert.True(container.IsSlotOccupied(0));
        Assert.Equal(1, container.ItemCount);
        Assert.Equal(1.85f, container.TotalMassKg, 0.001f);
        Assert.Equal((ulong)501, pickaxe.ContainerInstanceId);
        Assert.Equal((byte)0, pickaxe.ContainerSlotIndex);
        Assert.Equal(ItemSpatialLocationKind.StoredInWorldContainer, pickaxe.Location);

        // Extract
        Assert.True(container.TryExtractItem(0, out var extracted));
        Assert.Equal(0, container.ItemCount);
        Assert.Equal(0f, container.TotalMassKg);
        Assert.False(container.IsSlotOccupied(0));
        Assert.Equal(pickaxe.InstanceId, extracted.InstanceId);
        Assert.Equal(pickaxe.Archetype, extracted.Archetype);
        Assert.Equal(pickaxe.Material, extracted.Material);
        Assert.Equal(pickaxe.MassKg, extracted.MassKg);
        Assert.Equal((ulong)0, extracted.ContainerInstanceId);
    }

    [Fact]
    public void Container_FullCapacity_RejectsExcessItems()
    {
        var smallContainer = new SimItemContainer(
            containerId: 102,
            name: new FixedString64("Small Pouch"),
            capacity: 3,
            maxWeightKg: 50f);

        for (int i = 0; i < 3; i++)
        {
            var item = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.HardtackDwarfBread, quality: SimItemQuality.Standard);
            Assert.True(smallContainer.TryInsertItem(ref item, out _));
        }

        Assert.True(smallContainer.IsFull);
        Assert.Equal(3, smallContainer.ItemCount);

        // Fourth item should fail
        var excessItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.HardtackDwarfBread, quality: SimItemQuality.Standard);
        Assert.False(smallContainer.TryInsertItem(ref excessItem, out int assignedSlot));
        Assert.Equal(-1, assignedSlot);
    }

    [Fact]
    public void Container_WeightLimit_Enforced()
    {
        var container = new SimItemContainer(
            containerId: 103,
            name: new FixedString64("Fragile Crate"),
            capacity: 10,
            maxWeightKg: 5.0f); // Max 5kg

        var heavyItem = SimItemOwnershipEngine.CreateInstance(
            archetype: SimItemArchetypeId.DwarvenWarhammer,
            material: MaterialId.MetalLead,
            crafterEntityId: 1,
            ownerEntityId: 1,
            quality: SimItemQuality.Standard,
            baseMassKg: 7.5f, // 7.5kg > 5.0kg!
            baseSharpness: 0.1f,
            baseContactAreaMm2: 50f);

        Assert.False(container.TryInsertItem(ref heavyItem, out _));
        Assert.Equal(0, container.ItemCount);
    }

    [Fact]
    public void Container_BiDirectionalTransfer_ZeroAllocationsInSteadyState()
    {
        var backpack = new SimItemContainer(
            containerId: 1,
            name: new FixedString64("Hero Backpack"),
            capacity: 18,
            maxWeightKg: 80f);

        var shelterCrate = new SimItemContainer(
            containerId: 2,
            name: new FixedString64("Colony Crate"),
            capacity: 18,
            maxWeightKg: 200f);

        // Populate backpack with 5 items
        for (int i = 0; i < 5; i++)
        {
            var item = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.IronPickaxe, quality: SimItemQuality.Standard);
            backpack.TryInsertItem(ref item, out _);
        }

        Assert.Equal(5, backpack.ItemCount);
        Assert.Equal(0, shelterCrate.ItemCount);

        // Transfer 1 item: Backpack -> Shelter Crate
        Assert.True(backpack.TryTransferItem(sourceSlot: 0, targetContainer: shelterCrate));
        Assert.Equal(4, backpack.ItemCount);
        Assert.Equal(1, shelterCrate.ItemCount);

        // Transfer back: Shelter Crate -> Backpack
        Assert.True(shelterCrate.TryTransferItem(sourceSlot: 0, targetContainer: backpack));
        Assert.Equal(5, backpack.ItemCount);
        Assert.Equal(0, shelterCrate.ItemCount);

        // Steady-State 0-Byte GC Allocation Verification across 500 bi-directional transfers
        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            backpack.TryTransferItem(sourceSlot: 1, targetContainer: shelterCrate);
            shelterCrate.TryTransferItem(sourceSlot: 0, targetContainer: backpack, targetSlot: 1);
        }
        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;

        Assert.Equal(0L, allocDelta);
    }

    [Fact]
    public void Container_TransactionalTransfer_RollsBackOnFailure()
    {
        var source = new SimItemContainer(containerId: 1, name: new FixedString64("Source"), capacity: 4);
        var targetFull = new SimItemContainer(containerId: 2, name: new FixedString64("Target"), capacity: 1);

        var item1 = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.GraniteVoxelBlock, quality: SimItemQuality.Standard);
        var item2 = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.BioluminescentSporePod, quality: SimItemQuality.Standard);

        source.TryInsertItem(ref item1, out _);
        targetFull.TryInsertItem(ref item2, out _);

        // Target is full, so transfer must fail
        Assert.False(source.TryTransferItem(sourceSlot: 0, targetContainer: targetFull));

        // Source must still hold item1
        Assert.Equal(1, source.ItemCount);
        Assert.True(source.IsSlotOccupied(0));
        Assert.Equal(item1.InstanceId, source.GetSlot(0).InstanceId);
    }
}
