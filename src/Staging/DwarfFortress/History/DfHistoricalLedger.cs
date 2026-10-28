using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Chimera.Staging.DwarfFortress.History;

/// <summary>
/// Ultra-high-performance unmanaged historical event ledger backed by unmanaged native memory.
/// Thread-safe concurrent logging via Interlocked.Increment. Zero GC heap allocations.
/// </summary>
public sealed unsafe class DfHistoricalLedger : IDisposable
{
    private readonly int _capacity;
    private readonly DfHistoricalChronicleEntry* _buffer;
    private int _count;
    private bool _isDisposed;

    public int Capacity => _capacity;
    public int Count => Math.Min(_count, _capacity);

    public DfHistoricalLedger(int capacity = 65536)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;

        nuint byteSize = (nuint)capacity * (nuint)sizeof(DfHistoricalChronicleEntry);
        _buffer = (DfHistoricalChronicleEntry*)NativeMemory.AllocZeroed(byteSize);
        _count = 0;
    }

    /// <summary>
    /// Thread-safe lock-free event recording. Zero allocations.
    /// </summary>
    public bool TryRecordEvent(
        ulong microTick,
        DfHistoricalEventType eventType,
        ushort entity1,
        ushort entity2,
        string description,
        out ulong assignedEventId)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        int index = Interlocked.Increment(ref _count) - 1;
        if (index >= _capacity)
        {
            assignedEventId = 0;
            return false;
        }

        assignedEventId = (ulong)(index + 1);
        _buffer[index] = new DfHistoricalChronicleEntry(
            assignedEventId,
            microTick,
            eventType,
            entity1,
            entity2,
            description
        );
        return true;
    }

    /// <summary>
    /// Thread-safe lock-free event recording from character span. Zero heap allocations.
    /// </summary>
    public bool TryRecordEvent(
        ulong microTick,
        DfHistoricalEventType eventType,
        ushort entity1,
        ushort entity2,
        ReadOnlySpan<char> description,
        out ulong assignedEventId)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        int index = Interlocked.Increment(ref _count) - 1;
        if (index >= _capacity)
        {
            assignedEventId = 0;
            return false;
        }

        assignedEventId = (ulong)(index + 1);
        _buffer[index] = new DfHistoricalChronicleEntry(
            assignedEventId,
            microTick,
            eventType,
            entity1,
            entity2,
            description
        );
        return true;
    }

    /// <summary>
    /// Returns a direct unmanaged ReadOnlySpan over recorded historical events. Zero allocations.
    /// </summary>
    public ReadOnlySpan<DfHistoricalChronicleEntry> GetEventsSpan()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        int count = Count;
        return new ReadOnlySpan<DfHistoricalChronicleEntry>(_buffer, count);
    }

    /// <summary>
    /// Zero-allocation filter of events matching an entity ID written into target destination buffer.
    /// </summary>
    public int FilterByEntity(ushort entityId, Span<DfHistoricalChronicleEntry> destination)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        int total = Count;
        int written = 0;

        for (int i = 0; i < total && written < destination.Length; i++)
        {
            if (_buffer[i].EntityId1 == entityId || _buffer[i].EntityId2 == entityId)
            {
                destination[written++] = _buffer[i];
            }
        }

        return written;
    }

    public void Dispose()
    {
        if (!_isDisposed)
        {
            if (_buffer != null)
            {
                NativeMemory.Free(_buffer);
            }
            _isDisposed = true;
            GC.SuppressFinalize(this);
        }
    }

    ~DfHistoricalLedger()
    {
        Dispose();
    }
}
