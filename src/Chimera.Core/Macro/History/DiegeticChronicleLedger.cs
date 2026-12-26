using System;

namespace Chimera.Core.Macro.History;

/// <summary>
/// Compact fixed-capacity diegetic chronicle ring buffer for in-world broadsheet / ledger reporting.
/// </summary>
public sealed class DiegeticChronicleLedger
{
    public readonly struct Entry
    {
        public readonly ulong MicroTick;
        public readonly string Category;
        public readonly string Summary;

        public Entry(ulong microTick, string category, string summary)
        {
            MicroTick = microTick;
            Category = category;
            Summary = summary;
        }
    }

    private readonly Entry[] _ring;
    private int _head;
    private int _count;

    public DiegeticChronicleLedger(int capacity = 32)
    {
        _ring = new Entry[Math.Max(4, capacity)];
    }

    public int Count => _count;

    public void Record(ulong microTick, string category, string summary)
    {
        _ring[_head] = new Entry(microTick, category, summary);
        _head = (_head + 1) % _ring.Length;
        if (_count < _ring.Length) _count++;
    }

    public int CopyRecent(Span<Entry> destination)
    {
        int toCopy = Math.Min(_count, destination.Length);
        for (int i = 0; i < toCopy; i++)
        {
            int idx = (_head - 1 - i + _ring.Length) % _ring.Length;
            destination[i] = _ring[idx];
        }
        return toCopy;
    }

    public string FormatBroadsheet(int maxEntries = 4)
    {
        if (_count == 0) return "CHRONICLE BROADSHEET: No recorded events yet.";
        int n = Math.Min(_count, Math.Min(maxEntries, 8));
        var sb = new System.Text.StringBuilder("CHRONICLE BROADSHEET: ");
        for (int i = 0; i < n; i++)
        {
            int idx = (_head - 1 - i + _ring.Length) % _ring.Length;
            ref readonly Entry e = ref _ring[idx];
            if (i > 0) sb.Append(" | ");
            sb.Append($"[T{e.MicroTick}:{e.Category}] {e.Summary}");
        }
        return sb.ToString();
    }
}
