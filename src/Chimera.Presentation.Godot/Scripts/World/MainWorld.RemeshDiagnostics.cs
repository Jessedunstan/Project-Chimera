using System;
using System.Diagnostics;
using System.Threading;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Diagnostic for the remesh flag: counts the requests of each world system and the chunk meshes.
/// With <c>--log-remesh-writers</c>, the log shows the counts for each 10 s window.
/// </summary>
public partial class MainWorld
{
    private enum RemeshWriter
    {
        ChunkStreaming,
        StreamingCenterMove,
        HeroTurfTrampling,
        FogOfWarDiscovery,
        ScrewPumps,
        HydrologySync,
        PressurizedHydrology,
        MudSiltSync,
        Detonate,
        Flume,
        Colonist,
        Elves,
        Drawbridge,
        SiegeImpact,
        Construction,
        Castle,
        Fovea,
        MerchantStores,
        Spells,
        Count // buffer capacity of the counters
    }

    private const double RemeshLogWindowSeconds = 10.0; // log window of the diagnostic

    private readonly int[] _remeshWriterCounts = new int[(int)RemeshWriter.Count];
    private int _remeshChunkMeshCount;
    private bool _logRemeshWriters;
    private long _remeshLogWindowStart;

    /// <summary>Any thread: a world system changed voxels and asks for a remesh of the dirty chunks.</summary>
    private void RequestRemesh(RemeshWriter writer)
    {
        Interlocked.Increment(ref _remeshWriterCounts[(int)writer]);
        _needsRemesh = true;
    }

    /// <summary>Simulation worker: counts the chunk meshes of one remesh.</summary>
    private void CountRemeshedChunks(int count) => Interlocked.Add(ref _remeshChunkMeshCount, count);

    /// <summary>Main thread, each frame: logs the counts of each window when <c>--log-remesh-writers</c> is on.</summary>
    private void UpdateRemeshWriterLog()
    {
        if (!_logRemeshWriters) return;
        long now = Stopwatch.GetTimestamp();
        if (_remeshLogWindowStart == 0) _remeshLogWindowStart = now;
        double seconds = (now - _remeshLogWindowStart) / (double)Stopwatch.Frequency;
        if (seconds < RemeshLogWindowSeconds) return;
        _remeshLogWindowStart = now;

        var text = new System.Text.StringBuilder();
        for (int i = 0; i < _remeshWriterCounts.Length; i++)
        {
            int n = Interlocked.Exchange(ref _remeshWriterCounts[i], 0);
            if (n > 0) text.Append($" {(RemeshWriter)i}={n}");
        }
        int meshes = Interlocked.Exchange(ref _remeshChunkMeshCount, 0);
        GD.Print($"[MainWorld] Remesh writers in {seconds:F0} s:{(text.Length == 0 ? " none" : text.ToString())}; chunk meshes {meshes} ({meshes / seconds:F1}/s), load queue {_pendingChunkLoadCount}.");
    }
}
