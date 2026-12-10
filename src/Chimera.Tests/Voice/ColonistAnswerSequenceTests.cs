using System.Threading.Tasks;
using Chimera.Narrative;
using Xunit;

namespace Chimera.Tests.Voice;

public class ColonistAnswerSequenceTests
{
    [Fact]
    public void LatestQuestion_WithLivingSpeaker_IsCurrent()
    {
        var sequence = new ColonistAnswerSequence();
        int number = sequence.Begin();
        Assert.True(sequence.IsCurrent(number, speakerAlive: true));
    }

    [Fact]
    public void OlderAnswer_AfterANewerQuestion_IsDropped()
    {
        var sequence = new ColonistAnswerSequence();
        int first = sequence.Begin();
        int second = sequence.Begin();
        Assert.False(sequence.IsCurrent(first, speakerAlive: true));
        Assert.True(sequence.IsCurrent(second, speakerAlive: true));
    }

    [Fact]
    public void DeadSpeaker_DoesNotSpeak()
    {
        var sequence = new ColonistAnswerSequence();
        int number = sequence.Begin();
        Assert.False(sequence.IsCurrent(number, speakerAlive: false));
    }

    [Fact]
    public void QuestionsFromManyThreads_EachGetANewNumber()
    {
        var sequence = new ColonistAnswerSequence();
        var numbers = new System.Collections.Concurrent.ConcurrentBag<int>();
        Parallel.For(0, 1000, _ => numbers.Add(sequence.Begin()));
        Assert.Equal(1000, new System.Collections.Generic.HashSet<int>(numbers).Count);
        Assert.True(sequence.IsCurrent(1000, speakerAlive: true));
    }
}
