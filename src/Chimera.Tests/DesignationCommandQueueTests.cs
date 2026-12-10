using Chimera.Core.Micro.AI;
using Xunit;

namespace Chimera.Tests;

public class DesignationCommandQueueTests
{
    [Fact]
    public void Cancel_RemovesAnOrderQueuedBeforeIt_AndKeepsAnOrderQueuedAfterIt()
    {
        var queue = new DesignationCommandQueue();
        var driver = new PawnJobDriver3D();
        queue.Enqueue(new ArchitectDesignationOrder(PawnJobKind.MineVoxel, 3, 5, 3)); // before the cancel, not applied yet
        queue.EnqueueCancel(0, 3, 0, 6, 7, 6);
        queue.Enqueue(new ArchitectDesignationOrder(PawnJobKind.MineVoxel, 4, 5, 4)); // after the cancel, same box

        int boxes = queue.ApplyTo(driver, out int cancelled);

        Assert.Equal(1, boxes);
        Assert.Equal(1, cancelled);
        Assert.Equal(1, driver.QueuedDesignationCount);
        Assert.True(driver.TryDequeueDesignation(out var kept));
        Assert.Equal((4, 5, 4), (kept.TargetX, kept.TargetY, kept.TargetZ));
    }
}
