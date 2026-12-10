using System.Threading;

namespace Chimera.Narrative;

/// <summary>
/// Decides if a late (humanized) answer is still current. Each question takes a new number. A background answer
/// may show only when no newer question came and the speaker is alive. Safe to call from any thread.
/// </summary>
public sealed class ColonistAnswerSequence
{
    private int _latest;

    /// <summary>Main thread: a new question. Returns its number.</summary>
    public int Begin() => Interlocked.Increment(ref _latest);

    /// <summary>Any thread: true when the answer to question <paramref name="number"/> may still show.</summary>
    public bool IsCurrent(int number, bool speakerAlive) => speakerAlive && Volatile.Read(ref _latest) == number;
}
