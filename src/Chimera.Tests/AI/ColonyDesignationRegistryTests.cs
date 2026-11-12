using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Xunit;

namespace Chimera.Tests.AI;

public sealed class ColonyDesignationRegistryTests
{
    [Fact]
    public void AddDesignation_StoresAndDeduplicatesOrders()
    {
        var registry = new ColonyDesignationRegistry();

        var order1 = ArchitectDesignationOrder.CreateMineVoxel(10, 5, 12);
        var order2 = ArchitectDesignationOrder.CreateMineVoxel(10, 5, 12); // Duplicate
        var order3 = ArchitectDesignationOrder.CreateFellFlora(15, 6, 8);

        Assert.True(registry.AddDesignation(in order1));
        Assert.False(registry.AddDesignation(in order2)); // Rejected duplicate
        Assert.True(registry.AddDesignation(in order3));

        Assert.Equal(2, registry.ActiveDesignationCount);
    }

    [Fact]
    public void DesignateVolume_AddsAllVoxelsInBox()
    {
        var registry = new ColonyDesignationRegistry();

        // 3 x 2 x 3 volume = 18 voxels
        int added = registry.DesignateVolume(0, 5, 0, 2, 6, 2, PawnJobKind.MineVoxel);
        Assert.Equal(18, added);
        Assert.Equal(18, registry.ActiveDesignationCount);
    }

    [Fact]
    public void CancelVolume_RemovesContainedOrders()
    {
        var registry = new ColonyDesignationRegistry();

        // Designate 4 x 4 = 16 voxels at Y = 10
        registry.DesignateVolume(0, 10, 0, 3, 10, 3, PawnJobKind.MineVoxel);
        Assert.Equal(16, registry.ActiveDesignationCount);

        // Cancel sub-volume 2 x 2 = 4 voxels at (0..1, 10, 0..1)
        int cancelled = registry.CancelVolume(0, 10, 0, 1, 10, 1);
        Assert.Equal(4, cancelled);
        Assert.Equal(12, registry.ActiveDesignationCount);
    }

    [Fact]
    public void TryClaimNearestOrder_FindsClosestMatchingTask()
    {
        var registry = new ColonyDesignationRegistry();

        // Order A at (10, 0, 0)
        registry.AddDesignation(ArchitectDesignationOrder.CreateMineVoxel(10, 0, 0));
        // Order B at (2, 0, 0)
        registry.AddDesignation(ArchitectDesignationOrder.CreateMineVoxel(2, 0, 0));
        // Order C at (30, 0, 0)
        registry.AddDesignation(ArchitectDesignationOrder.CreateMineVoxel(30, 0, 0));

        // Pawn stands at (0, 0, 0)
        var pawnPos = new Vector3(0, 0, 0);
        bool claimed = registry.TryClaimNearestOrder(pawnPos, pawnId: 1, maxRange: 15.0f, PawnJobKind.MineVoxel, out var claimedOrder);

        Assert.True(claimed);
        Assert.Equal(2, claimedOrder.TargetX); // Order B is closest
    }

    [Fact]
    public void ReleaseClaim_AllowsReassigningTask()
    {
        var registry = new ColonyDesignationRegistry();
        var order = ArchitectDesignationOrder.CreateFellFlora(5, 5, 5);
        registry.AddDesignation(in order);

        // Claim
        Assert.True(registry.TryClaimNearestOrder(new Vector3(5, 5, 5), pawnId: 2, maxRange: 10f, PawnJobKind.FellFlora, out var claimed));
        // Cannot claim again while claimed
        Assert.False(registry.TryClaimNearestOrder(new Vector3(5, 5, 5), pawnId: 3, maxRange: 10f, PawnJobKind.FellFlora, out _));

        // Release
        Assert.True(registry.ReleaseClaim(in claimed));

        // Second pawn can now claim it
        Assert.True(registry.TryClaimNearestOrder(new Vector3(5, 5, 5), pawnId: 3, maxRange: 10f, PawnJobKind.FellFlora, out var reclaimed));
        Assert.Equal(5, reclaimed.TargetX);
    }

    [Fact]
    public void ColonyZones_ManageBoundsAndContainment()
    {
        var registry = new ColonyDesignationRegistry();

        ushort farmId = registry.CreateZone(-5, 10, -5, 5, 10, 5, ColonyZoneKind.FarmPlotPlumpHelmet);
        ushort stockId = registry.CreateZone(10, 10, 10, 14, 12, 14, ColonyZoneKind.FoodStockpile);

        Assert.Equal(2, registry.ActiveZoneCount);

        ref readonly var farm = ref registry.Zones[0];
        Assert.True(farm.Contains(0, 10, 0));
        Assert.False(farm.Contains(20, 10, 20));

        ref readonly var stock = ref registry.Zones[1];
        Assert.True(stock.Contains(12, 11, 12));
        Assert.Equal(5 * 3 * 5, stock.Volume); // 5 x 3 x 5 = 75

        Assert.True(registry.RemoveZone(farmId));
        Assert.Equal(1, registry.ActiveZoneCount);
    }

    [Fact]
    public void ZeroSteadyStateGcAllocation_AcrossClaimAndDispatchLoops()
    {
        var registry = new ColonyDesignationRegistry();
        for (int i = 0; i < 20; i++)
        {
            registry.AddDesignation(ArchitectDesignationOrder.CreateMineVoxel(i, 10, 0));
        }

        // Warm up JIT
        var pPos = new Vector3(0, 10, 0);
        for (int i = 0; i < 10; i++)
        {
            if (registry.TryClaimNearestOrder(pPos, 1, 50f, PawnJobKind.MineVoxel, out var ord))
            {
                registry.ReleaseClaim(in ord);
            }
        }

        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 500; i++)
        {
            if (registry.TryClaimNearestOrder(pPos, 1, 50f, PawnJobKind.MineVoxel, out var ord))
            {
                registry.UpdateProgress(in ord, 0.5f);
                registry.ReleaseClaim(in ord);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }
}
