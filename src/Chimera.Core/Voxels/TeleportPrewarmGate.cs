using System.Threading;

namespace Chimera.Core.Voxels;

/// <summary>
/// The hand-off of a teleport prewarm from the main thread to the simulation worker.
/// Each request gets a new number. The worker marks the prewarm done only when no newer request came in
/// while it worked, so a second teleport keeps the Hero held until the prewarm of the second destination is done.
/// </summary>
public sealed class TeleportPrewarmGate
{
    private readonly object _sync = new();
    private readonly ManualResetEventSlim _done = new(true);
    private long _requestNumber;
    private volatile bool _requested;

    /// <summary>True when the prewarm of the newest request is done (or no request was made).</summary>
    public bool IsDone => _done.IsSet;

    /// <summary>Main thread: starts a new request. Write the destination before the call.</summary>
    public void Request()
    {
        lock (_sync)
        {
            _requestNumber++;
            _done.Reset();
        }
        _requested = true;
    }

    /// <summary>Main thread: waits at most <paramref name="milliseconds"/> for the newest request. Returns true when it is done.</summary>
    public bool Wait(int milliseconds) => _done.Wait(milliseconds);

    /// <summary>Worker: takes the open request, if there is one, and gives its number. Read the destination after the call.</summary>
    public bool TryTake(out long requestNumber)
    {
        if (!_requested)
        {
            requestNumber = 0;
            return false;
        }
        _requested = false;
        lock (_sync)
        {
            requestNumber = _requestNumber;
        }
        return true;
    }

    /// <summary>Worker: marks the request done only if it is still the newest. Returns false for a replaced request.</summary>
    public bool Complete(long requestNumber)
    {
        lock (_sync)
        {
            if (requestNumber != _requestNumber) return false;
            _done.Set();
            return true;
        }
    }
}
