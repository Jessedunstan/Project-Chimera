using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

/// <summary>
/// The teleport prewarm hand-off: a second teleport during the prewarm of the first keeps the Hero held
/// until the worker finishes the prewarm of the second destination.
/// </summary>
public sealed class TeleportPrewarmGateTests
{
    [Fact]
    public void NoRequest_IsDone_AndTheWorkerHasNothingToTake()
    {
        var gate = new TeleportPrewarmGate();

        Assert.True(gate.IsDone);
        Assert.False(gate.TryTake(out _));
    }

    [Fact]
    public void OneRequest_IsDoneWhenTheWorkerCompletesIt()
    {
        var gate = new TeleportPrewarmGate();

        gate.Request();
        Assert.False(gate.IsDone);
        Assert.True(gate.TryTake(out long request));
        Assert.False(gate.Wait(0));

        Assert.True(gate.Complete(request));
        Assert.True(gate.IsDone);
        Assert.False(gate.TryTake(out _));
    }

    [Fact]
    public void SecondTeleportDuringThePrewarm_TheFirstCompletionDoesNotEndTheHold()
    {
        var gate = new TeleportPrewarmGate();

        gate.Request();                                   // teleport A
        Assert.True(gate.TryTake(out long requestA));     // the worker starts the prewarm of A
        gate.Request();                                   // teleport B, one frame later

        Assert.False(gate.Complete(requestA));            // the worker finishes A
        Assert.False(gate.IsDone);                        // the Hero stays held at B

        Assert.True(gate.TryTake(out long requestB));     // next tick: the worker serves B
        Assert.NotEqual(requestA, requestB);
        Assert.True(gate.Complete(requestB));
        Assert.True(gate.IsDone);
    }

    [Fact]
    public void SecondTeleportBeforeTheWorkerTakesTheFirst_OneCompletionEndsTheHold()
    {
        var gate = new TeleportPrewarmGate();

        gate.Request();
        gate.Request();

        Assert.True(gate.TryTake(out long request));
        Assert.True(gate.Complete(request));
        Assert.True(gate.IsDone);
        Assert.False(gate.TryTake(out _));
    }
}
