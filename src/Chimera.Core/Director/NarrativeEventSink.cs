using System;
using System.Threading;

namespace Chimera.Core.Director;

/// <summary>
/// Thread-safe, lock-free or lightweight-sync command sink receiving asynchronous directives
/// from the local Ollama Narrative Director and queueing them for deterministic micro-tick execution.
/// Inner draining loop operates on pre-allocated struct arrays with zero steady-state heap allocations.
/// </summary>
public sealed class NarrativeEventSink
{
    private const int MaxPendingDirectives = 64;
    private readonly NarrativeDirectiveRecord[] _buffer = new NarrativeDirectiveRecord[MaxPendingDirectives];
    private int _count = 0;
    private readonly object _sync = new();

    public int PendingCount
    {
        get
        {
            lock (_sync)
            {
                return _count;
            }
        }
    }

    /// <summary>
    /// Enqueues a narrative directive into the queue.
    /// Thread-safe: called from asynchronous Ollama background threads.
    /// </summary>
    public bool EnqueueDirective(in NarrativeDirectiveRecord directive)
    {
        lock (_sync)
        {
            if (_count >= MaxPendingDirectives)
            {
                return false; // Queue full; drop or backpressure
            }

            _buffer[_count++] = directive;
            return true;
        }
    }

    /// <summary>
    /// Drains all directives scheduled to execute at or before <paramref name="currentMicroTick"/>.
    /// Zero heap allocations: populates the caller-supplied <paramref name="outDirectives"/> buffer.
    /// Called synchronously on the 60Hz simulation worker thread.
    /// </summary>
    public int DrainDirectivesForTick(ulong currentMicroTick, Span<NarrativeDirectiveRecord> outDirectives)
    {
        lock (_sync)
        {
            if (_count == 0)
            {
                return 0;
            }

            int drained = 0;
            int remaining = 0;

            for (int i = 0; i < _count; i++)
            {
                ref readonly var item = ref _buffer[i];
                if (item.TargetMicroTick <= currentMicroTick && drained < outDirectives.Length)
                {
                    outDirectives[drained++] = item;
                }
                else
                {
                    _buffer[remaining++] = item;
                }
            }

            _count = remaining;
            return drained;
        }
    }

    /// <summary>
    /// Clears all pending directives.
    /// </summary>
    public void Clear()
    {
        lock (_sync)
        {
            _count = 0;
        }
    }
}
