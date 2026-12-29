using System;
using System.Threading;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Xunit;

namespace Chimera.Tests;

public class HeroInventoryCommandQueueTests
{
    private static SimItemContainer NewBackpack(int capacity = 18, float maxKg = 80f) =>
        new(101, new FixedString64("Test Backpack"), capacity, maxKg);

    private static SimItemInstanceRecord Item(SimItemArchetypeId archetype, float massKg)
    {
        var item = SimItemOwnershipEngine.CreateInstance(archetype, quality: SimItemQuality.Standard);
        item.MassKg = massKg;
        return item;
    }

    [Fact]
    public void Commands_AreAppliedInArrivalOrder_AndResultsComeBackInTheSameOrder()
    {
        var backpack = NewBackpack();
        var queue = new HeroInventoryCommandQueue();
        Assert.True(queue.EnqueueInsert(1, Item(SimItemArchetypeId.CaveWheatSheaf, 0.35f)));
        Assert.True(queue.EnqueueTakeFirstOf(2, SimItemArchetypeId.PlumpHelmetMushroom, SimItemArchetypeId.CaveWheatSheaf));
        Assert.True(queue.EnqueueTakeFirstOf(3, SimItemArchetypeId.CaveWheatSheaf));

        Assert.Equal(3, queue.Service(backpack));

        Assert.True(queue.TryDequeueResult(out var first));
        Assert.Equal((1, HeroInventoryCommandKind.Insert, true), (first.Tag, first.Kind, first.Done));
        Assert.True(queue.TryDequeueResult(out var second));
        Assert.Equal((2, true, SimItemArchetypeId.CaveWheatSheaf), (second.Tag, second.Done, second.Item.Archetype));
        Assert.True(queue.TryDequeueResult(out var third));
        Assert.Equal((3, false, HeroInventoryRefusal.NotFound), (third.Tag, third.Done, third.Reason));
        Assert.False(queue.TryDequeueResult(out _));
        Assert.Equal(0, backpack.ItemCount);
    }

    [Fact]
    public void Insert_IsRefused_WhenTheBackpackIsFull_OrTheMassLimitIsPassed()
    {
        var backpack = NewBackpack(capacity: 2, maxKg: 10f);
        var queue = new HeroInventoryCommandQueue();
        queue.EnqueueInsert(1, Item(SimItemArchetypeId.ShatteredSpireShard, 6f));
        queue.EnqueueInsert(2, Item(SimItemArchetypeId.ShatteredSpireShard, 6f)); // 12 kg > 10 kg
        queue.EnqueueInsert(3, Item(SimItemArchetypeId.CaveWheatSheaf, 1f));
        queue.EnqueueInsert(4, Item(SimItemArchetypeId.CaveWheatSheaf, 1f)); // no free slot
        queue.Service(backpack);

        bool[] done = new bool[4];
        for (int i = 0; i < 4; i++)
        {
            Assert.True(queue.TryDequeueResult(out var r));
            done[i] = r.Done;
            if (!r.Done) Assert.Equal(HeroInventoryRefusal.NoRoom, r.Reason);
        }
        Assert.Equal(new[] { true, false, true, false }, done);
        Assert.Equal(2, backpack.ItemCount);
        Assert.Equal(7f, backpack.TotalMassKg);
    }

    [Fact]
    public void Transfer_MovesOneSlot_AndIsRefusedWhenTheTargetHasNoRoom()
    {
        var backpack = NewBackpack();
        var crate = new SimItemContainer(102, new FixedString64("Crate"), capacity: 1, maxWeightKg: 100f, voxelX: 5, voxelY: 5, voxelZ: 5);
        var wheat = Item(SimItemArchetypeId.CaveWheatSheaf, 0.35f);
        var shard = Item(SimItemArchetypeId.ShatteredSpireShard, 2f);
        backpack.TryInsertItem(ref wheat, out int wheatSlot);
        backpack.TryInsertItem(ref shard, out int shardSlot);
        var queue = new HeroInventoryCommandQueue();
        queue.EnqueueTransfer(1, backpack, wheatSlot, crate, wheat.InstanceId);
        queue.EnqueueTransfer(2, backpack, shardSlot, crate, shard.InstanceId); // the crate has 1 slot
        queue.EnqueueTransfer(3, backpack, wheatSlot, crate, wheat.InstanceId); // the slot is empty now
        queue.Service(backpack);

        queue.TryDequeueResult(out var moved);
        queue.TryDequeueResult(out var full);
        queue.TryDequeueResult(out var empty);
        Assert.True(moved.Done);
        Assert.Equal(SimItemArchetypeId.CaveWheatSheaf, moved.Item.Archetype);
        Assert.Equal(HeroInventoryRefusal.NoRoom, full.Reason);
        Assert.Equal(HeroInventoryRefusal.NotFound, empty.Reason);
        Assert.Equal(1, crate.ItemCount);
        Assert.Equal(1, backpack.ItemCount);
    }

    [Fact]
    public void Transfer_IsRefused_WhenAnotherItemFilledTheClickedSlot()
    {
        // Review A1: the player clicks the torch in slot 0; before the worker serves the click, the torch leaves and a
        // mined drop fills slot 0. The transfer must not move the drop, which the player never clicked.
        var backpack = NewBackpack();
        var crate = new SimItemContainer(102, new FixedString64("Crate"), capacity: 18, maxWeightKg: 100f, voxelX: 5, voxelY: 5, voxelZ: 5);
        var torch = Item(SimItemArchetypeId.MinersSafetyTorch, 1f);
        backpack.TryInsertItem(ref torch, out int slot);
        var queue = new HeroInventoryCommandQueue();
        queue.EnqueueTransfer(1, backpack, slot, crate, torch.InstanceId);
        queue.EnqueueTransfer(2, backpack, slot, crate, torch.InstanceId); // the double click
        queue.Service(backpack);
        var drop = Item(SimItemArchetypeId.ShatteredSpireShard, 2f);
        backpack.TryInsertItem(ref drop, out int dropSlot);
        Assert.Equal(slot, dropSlot);
        queue.EnqueueTransfer(3, backpack, slot, crate, torch.InstanceId); // a third click, sent before the redraw
        queue.Service(backpack);

        queue.TryDequeueResult(out var first);
        queue.TryDequeueResult(out var second);
        queue.TryDequeueResult(out var third);
        Assert.True(first.Done);
        Assert.Equal(HeroInventoryRefusal.NotFound, second.Reason);
        Assert.Equal(HeroInventoryRefusal.NotFound, third.Reason);
        Assert.Equal(SimItemArchetypeId.ShatteredSpireShard, backpack.GetSlot(slot).Archetype);
        Assert.Equal(1, crate.ItemCount);
    }

    [Fact]
    public void HasRoomFor_CountsTheWaitingCommands()
    {
        var queue = new HeroInventoryCommandQueue();
        for (int i = 0; i < HeroInventoryCommandQueue.Capacity - 3; i++) queue.EnqueueTakeFirstOf(i, SimItemArchetypeId.CaveWheatSheaf);
        Assert.True(queue.HasRoomFor(3));
        Assert.False(queue.HasRoomFor(4));
    }

    [Fact]
    public void PublishedCopy_ChangesVersion_OnlyWhenTheContentChanges()
    {
        var backpack = NewBackpack();
        var published = new PublishedContainerCopy(backpack);
        var view = published.CreateView();
        int seen = 0;
        published.Publish(backpack);
        Assert.False(published.CopyToIfChanged(view, ref seen));
        var wheat = Item(SimItemArchetypeId.CaveWheatSheaf, 0.35f);
        backpack.TryInsertItem(ref wheat, out _);
        published.Publish(backpack);
        Assert.True(published.CopyToIfChanged(view, ref seen));
        Assert.Equal(1, view.ItemCount);
        published.Publish(backpack);
        Assert.False(published.CopyToIfChanged(view, ref seen));
    }

    [Fact]
    public void EnqueueIsRefused_WhenTheQueueIsFull()
    {
        var queue = new HeroInventoryCommandQueue();
        for (int i = 0; i < HeroInventoryCommandQueue.Capacity; i++)
            Assert.True(queue.EnqueueTakeFirstOf(i, SimItemArchetypeId.CaveWheatSheaf));
        Assert.False(queue.EnqueueTakeFirstOf(-1, SimItemArchetypeId.CaveWheatSheaf));
    }

    [Fact]
    public void SteadyState_AllocatesZeroBytes()
    {
        var backpack = NewBackpack();
        var crate = new SimItemContainer(102, new FixedString64("Crate"), capacity: 18, maxWeightKg: 100f, voxelX: 5, voxelY: 5, voxelZ: 5);
        var queue = new HeroInventoryCommandQueue();
        var published = new PublishedContainerCopy(backpack);
        var view = published.CreateView();
        var wheat = Item(SimItemArchetypeId.CaveWheatSheaf, 0.35f);
        void Round()
        {
            queue.EnqueueInsert(1, wheat);
            queue.Service(backpack);
            queue.EnqueueTransfer(2, backpack, 0, crate, wheat.InstanceId);
            queue.EnqueueTransfer(3, crate, 0, backpack, wheat.InstanceId);
            queue.EnqueueTakeFirstOf(4, SimItemArchetypeId.CaveWheatSheaf);
            queue.Service(backpack);
            published.Publish(backpack);
            published.CopyTo(view);
            while (queue.TryDequeueResult(out _)) { }
        }
        for (int i = 0; i < 100; i++) Round();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) Round();
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.Equal(0, backpack.ItemCount);
    }

    [Fact]
    public void PublishedCopy_ShowsTheStateAtPublish_NotLaterChanges()
    {
        var backpack = NewBackpack();
        var published = new PublishedContainerCopy(backpack);
        var wheat = Item(SimItemArchetypeId.CaveWheatSheaf, 0.35f);
        backpack.TryInsertItem(ref wheat, out _);
        published.Publish(backpack);
        backpack.TryExtractItem(0, out _);

        var view = published.CreateView();
        Assert.Equal(1, view.ItemCount);
        Assert.Equal(SimItemArchetypeId.CaveWheatSheaf, view.GetSlot(0).Archetype);
        Assert.Equal(backpack.Capacity, view.Capacity);
    }

    private const int StressRounds = 10_000; // rounds for each of the two threads
    private const int SeededItems = 2;

    /// <summary>
    /// The worker inserts a mined stone and takes it out again each round, then services the queue. The second thread
    /// sends "insert a gem" then "take a gem" each round. Every round is net zero, so the end state is exact.
    /// With <paramref name="directWrites"/> the second thread writes the backpack itself (the old defect).
    /// </summary>
    private static (int count, float mass, int occupied, int doneResults) RunTwoThreads(bool directWrites)
    {
        var backpack = NewBackpack(capacity: SimItemContainer.MaxCapacity, maxKg: 1_000f);
        for (int i = 0; i < SeededItems; i++)
        {
            var seed = Item(SimItemArchetypeId.MinersSafetyTorch, 1f);
            backpack.TryInsertItem(ref seed, out _);
        }
        var queue = new HeroInventoryCommandQueue();
        var stone = Item(SimItemArchetypeId.CaveWheatSheaf, 1f);
        var gem = Item(SimItemArchetypeId.ShatteredSpireShard, 0.5f);
        int senderFinished = 0;
        int doneResults = 0;
        using var startGate = new Barrier(2); // both threads start their rounds at the same time

        var sender = new Thread(() =>
        {
            startGate.SignalAndWait();
            for (int round = 0; round < StressRounds; round++)
            {
                if (directWrites)
                {
                    var g = gem;
                    if (backpack.TryInsertItem(ref g, out _)) doneResults++;
                    for (int s = 0; s < backpack.Capacity; s++)
                    {
                        if (backpack.IsSlotOccupied(s) && backpack.GetSlot(s).Archetype == SimItemArchetypeId.ShatteredSpireShard)
                        {
                            if (backpack.TryExtractItem(s, out _)) doneResults++;
                            break;
                        }
                    }
                }
                else
                {
                    while (!queue.EnqueueInsert(round, gem)) Thread.Yield();
                    while (!queue.EnqueueTakeFirstOf(round, SimItemArchetypeId.ShatteredSpireShard)) Thread.Yield();
                }
                while (queue.TryDequeueResult(out var r)) if (r.Done) doneResults++;
            }
            Volatile.Write(ref senderFinished, 1);
        });

        var worker = new Thread(() =>
        {
            startGate.SignalAndWait();
            int round = 0;
            while (round < StressRounds || Volatile.Read(ref senderFinished) == 0)
            {
                if (round < StressRounds)
                {
                    var s = stone;
                    if (backpack.TryInsertItem(ref s, out int slot)) backpack.TryExtractItem(slot, out _);
                    round++;
                }
                queue.Service(backpack);
            }
            queue.Service(backpack);
        });

        sender.Start();
        worker.Start();
        sender.Join();
        worker.Join();
        // Service stops while Capacity results wait unread, and the sender no longer reads them here.
        // So finish as the game does: read the results, then service, until no command is left.
        do
        {
            while (queue.TryDequeueResult(out var last)) if (last.Done) doneResults++;
        }
        while (queue.Service(backpack) > 0);

        int occupied = 0;
        for (int s = 0; s < backpack.Capacity; s++) if (backpack.IsSlotOccupied(s)) occupied++;
        return (backpack.ItemCount, backpack.TotalMassKg, occupied, doneResults);
    }

    [Fact]
    public void TwoThreads_10000Rounds_EndWithTheExactItemCountAndMass()
    {
        var (count, mass, occupied, doneResults) = RunTwoThreads(directWrites: false);

        Assert.Equal(SeededItems, count);
        Assert.Equal(SeededItems, occupied);
        Assert.Equal(SeededItems * 1f, mass);
        Assert.Equal(2 * StressRounds, doneResults); // every insert and every take was done
    }
}
