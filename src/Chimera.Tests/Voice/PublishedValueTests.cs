using System.Threading;
using System.Threading.Tasks;
using Chimera.Narrative;
using Xunit;

namespace Chimera.Tests.Voice;

public class PublishedValueTests
{
    private readonly record struct Pair(long A, long B);

    [Fact]
    public void BeforeTheFirstPublish_ThereIsNoValue()
    {
        Assert.False(new PublishedValue<Pair>().TryRead(out _));
    }

    [Fact]
    public void Read_GivesTheLastPublishedValue()
    {
        var value = new PublishedValue<Pair>();
        value.Publish(new Pair(1, 1));
        value.Publish(new Pair(2, 2));
        Assert.True(value.TryRead(out var read));
        Assert.Equal(new Pair(2, 2), read);
    }

    [Fact]
    public void ReadsDuringPublishesFromAnotherThread_AreNeverHalfOldHalfNew()
    {
        var value = new PublishedValue<Pair>();
        value.Publish(new Pair(0, 0));
        using var stop = new CancellationTokenSource();
        var writer = Task.Run(() =>
        {
            for (long i = 1; !stop.IsCancellationRequested; i++) value.Publish(new Pair(i, i));
        });
        for (int r = 0; r < 200_000; r++)
        {
            Assert.True(value.TryRead(out var read));
            Assert.Equal(read.A, read.B);
        }
        stop.Cancel();
        writer.Wait();
    }
}
