using System;
using Chimera.Core.Physics.Hydrology;
using Xunit;

namespace Chimera.Tests;

public class VoxelShipHullTests
{
    [Fact]
    public void VoxelShipHull_ZeroHeapAllocation_InStepLoop()
    {
        var ship = new VoxelShipHullEngine(0f, 68f, -565f);
        ship.Step(0.016f, 68f, 1.0, 16f, 1f, 0f, 24f, 260f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            ship.Step(0.016f, 68f, 1.0 + i * 0.016, 16f, 1f, 0f, 24f, 260f);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.False(ship.IsSinking);
    }

    [Fact]
    public void VoxelShipHull_WaterlineBreach_AdmitsFloodWaterAndSinks()
    {
        var ship = new VoxelShipHullEngine(0f, 68f, -565f);
        float initialMass = ship.HullMassKg;
        Assert.True(initialMass > 1000f);

        // Punch a hole on the starboard waterline (x = SizeX - 1, y = 1, z = 6)
        int destroyed = ship.ApplyCannonBreach(VoxelShipHullEngine.SizeX - 1, 1, 6, radiusCells: 1);
        Assert.True(destroyed > 0);
        Assert.True(ship.BreachedWaterlineCount > 0);

        for (int i = 0; i < 600; i++)
        {
            ship.Step(0.05f, 68f, i * 0.05, 18f, 1f, 0f, 24f, 260f);
        }

        Assert.True(ship.FloodWaterKg > initialMass * 0.65f);
        Assert.True(ship.IsSinking);
    }
}
