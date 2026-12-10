using System;
using System.Collections.Concurrent;
using System.Threading;

namespace Chimera.Core.Voxels;

/// <summary>
/// A small fixed pool of chunk generation threads. The owner (the simulation worker) submits chunk coordinates in the
/// streamer's priority order. A pool thread takes a chunk buffer from the world's recycling pool and runs the pure
/// per-chunk terrain generation on it. The owner takes the finished chunks back in the submission order only, so the
/// world after a set of loads does not depend on which thread finished first. The owner then inserts each chunk and
/// does all cross-chunk writes (structures, dirty marks) on its own thread, as before.
/// Hand-over: a fixed slot ring (no allocation in the steady state) and a concurrent queue of slot indices. There is
/// no lock inside the per-voxel loops.
/// </summary>
public sealed class ChunkGenerationPool : IDisposable
{
    private const int StateQueued = 0;
    private const int StateDone = 1;

    private sealed class Slot
    {
        public ChunkCoord Coord;
        public VoxelChunk? Chunk;
        public Exception? Error;
        public int State;
        public volatile bool Cancelled;
    }

    private readonly VoxelWorld _world;
    private readonly Action<VoxelChunk> _populate;
    private readonly Slot[] _slots;
    private readonly ConcurrentQueue<int> _work = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread[] _threads;
    private int _head;  // owner thread only: the oldest submitted slot
    private int _count; // owner thread only: submitted slots not taken back yet
    private bool _disposed;

    /// <param name="world">The world whose chunk recycling pool gives and takes the chunk buffers.</param>
    /// <param name="workerCount">Generation threads (at least 1).</param>
    /// <param name="capacity">Most requests in flight (the slot ring size).</param>
    /// <param name="populate">Pure per-chunk generation; it must read only immutable or per-thread state.</param>
    public ChunkGenerationPool(VoxelWorld world, int workerCount, int capacity, Action<VoxelChunk> populate)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(populate);
        ArgumentOutOfRangeException.ThrowIfLessThan(workerCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);

        _world = world;
        _populate = populate;
        _slots = new Slot[capacity];
        for (int i = 0; i < capacity; i++) _slots[i] = new Slot { State = StateDone };

        _threads = new Thread[workerCount];
        for (int i = 0; i < workerCount; i++)
        {
            _threads[i] = new Thread(WorkerLoop) { IsBackground = true, Name = $"ChunkGeneration{i}" };
            _threads[i].Start();
        }
    }

    public int WorkerCount => _threads.Length;
    public int Capacity => _slots.Length;

    /// <summary>Owner thread: requests submitted and not taken back yet (dropped ones included until they finish).</summary>
    public int InFlightCount => _count;

    /// <summary>Owner thread: true when a request for the chunk is in flight and not dropped.</summary>
    public bool Contains(ChunkCoord coord)
    {
        for (int i = 0; i < _count; i++)
        {
            Slot slot = _slots[(_head + i) % _slots.Length];
            if (!slot.Cancelled && slot.Coord.Equals(coord)) return true;
        }
        return false;
    }

    /// <summary>Owner thread: submits a chunk request. Returns false when all slots are in flight.</summary>
    public bool TrySubmit(ChunkCoord coord)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_count == _slots.Length) return false;

        int index = (_head + _count) % _slots.Length;
        Slot slot = _slots[index];
        slot.Coord = coord;
        slot.Chunk = null;
        slot.Error = null;
        slot.Cancelled = false;
        Volatile.Write(ref slot.State, StateQueued);
        _count++;
        _work.Enqueue(index);
        _signal.Release();
        return true;
    }

    /// <summary>
    /// Owner thread: drops the requests that the streamer no longer wants (a teleport or a center move). A dropped request
    /// gives its chunk buffer back to the recycling pool when it reaches the head.
    /// </summary>
    public int DropUnwanted(VoxelChunkStreamer streamer)
    {
        ArgumentNullException.ThrowIfNull(streamer);
        int dropped = 0;
        for (int i = 0; i < _count; i++)
        {
            Slot slot = _slots[(_head + i) % _slots.Length];
            if (!slot.Cancelled && !streamer.IsAwaitingLoad(slot.Coord))
            {
                slot.Cancelled = true;
                dropped++;
            }
        }
        ReleaseFinishedHead();
        return dropped;
    }

    /// <summary>
    /// Owner thread: takes the oldest request when it is finished. Returns false when there is none, or when the oldest
    /// is not finished yet (later requests wait for it, so the insert order is the submission order).
    /// </summary>
    public bool TryTakeNext(out VoxelChunk chunk)
    {
        // One state read for each head slot: a cancelled request that finishes at any moment is released here and is
        // never given to the owner.
        while (_count > 0)
        {
            Slot slot = _slots[_head];
            if (Volatile.Read(ref slot.State) != StateDone) break;

            if (slot.Cancelled)
            {
                if (slot.Chunk != null) _world.ReturnDetachedChunk(slot.Chunk);
                slot.Chunk = null;
                slot.Error = null;
                Advance();
                continue;
            }

            if (slot.Error != null)
            {
                Exception error = slot.Error;
                slot.Error = null;
                Advance();
                throw new InvalidOperationException($"Chunk generation failed for {slot.Coord}. See the inner exception.", error);
            }

            chunk = slot.Chunk!;
            slot.Chunk = null;
            Advance();
            return true;
        }
        chunk = null!;
        return false;
    }

    // Gives back the buffers of dropped requests at the head that are finished.
    private void ReleaseFinishedHead()
    {
        while (_count > 0)
        {
            Slot slot = _slots[_head];
            if (!slot.Cancelled || Volatile.Read(ref slot.State) != StateDone) return;
            if (slot.Chunk != null) _world.ReturnDetachedChunk(slot.Chunk);
            slot.Chunk = null;
            slot.Error = null;
            Advance();
        }
    }

    private void Advance()
    {
        _head = (_head + 1) % _slots.Length;
        _count--;
    }

    private void WorkerLoop()
    {
        CancellationToken token = _stop.Token;
        try
        {
            while (true)
            {
                _signal.Wait(token);
                if (!_work.TryDequeue(out int index)) continue;
                Slot slot = _slots[index];
                if (!slot.Cancelled)
                {
                    // The rent is inside the try: an exception on this thread must not end the process, and the slot
                    // must always reach StateDone so that the in-order take does not wait for ever.
                    VoxelChunk? chunk = null;
                    try
                    {
                        chunk = _world.RentDetachedChunk(slot.Coord);
                        _populate(chunk);
                        slot.Chunk = chunk;
                    }
                    catch (Exception ex)
                    {
                        // The owner rethrows it at TryTakeNext, on its own thread.
                        if (chunk != null) _world.ReturnDetachedChunk(chunk);
                        slot.Error = ex;
                    }
                }
                Volatile.Write(ref slot.State, StateDone);
            }
        }
        catch (OperationCanceledException)
        {
            // Dispose stops the pool.
        }
    }

    /// <summary>Owner thread: stops the threads and gives every buffer in flight back to the recycling pool.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        foreach (Thread thread in _threads) thread.Join();
        for (int i = 0; i < _count; i++)
        {
            Slot slot = _slots[(_head + i) % _slots.Length];
            if (slot.Chunk != null) _world.ReturnDetachedChunk(slot.Chunk);
            slot.Chunk = null;
        }
        _count = 0;
        _stop.Dispose();
        _signal.Dispose();
    }
}
