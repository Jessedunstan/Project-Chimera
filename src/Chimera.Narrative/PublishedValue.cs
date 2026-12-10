namespace Chimera.Narrative;

/// <summary>
/// One struct value that the simulation worker publishes and the main thread reads. A lock makes each read a whole
/// value from one publish (never half of an old value and half of a new one). No heap allocation after construction.
/// </summary>
public sealed class PublishedValue<T> where T : struct
{
    private readonly object _lock = new();
    private T _value;
    private bool _hasValue;

    /// <summary>Simulation worker: replaces the value.</summary>
    public void Publish(in T value)
    {
        lock (_lock)
        {
            _value = value;
            _hasValue = true;
        }
    }

    /// <summary>Any thread: the last published value. False before the first publish.</summary>
    public bool TryRead(out T value)
    {
        lock (_lock)
        {
            value = _value;
            return _hasValue;
        }
    }
}
