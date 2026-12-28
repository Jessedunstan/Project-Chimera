using System;
using System.Diagnostics;
using Godot;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Chunk streaming priority (surface band first, sliders 701 to 704), the teleport streaming watch and its proof capture
/// <c>--capture-teleport-streaming-proof</c>.
/// After each teleport, the watch logs the seconds until the streaming queue is empty and until the surface chunk
/// of each terrain column in each distance ring has a mesh in the scene (the player sees no hole there).
/// The capture teleports the Hero to two seed-derived places and takes a picture 10 s and 30 s after each teleport.
/// </summary>
public partial class MainWorld
{
    // Measurement ring bounds in metres (from the task: the 60 m to 96 m ring must be complete in less than 15 s).
    // The last ring ends at the render distance.
    private static readonly float[] TeleportWatchRingEdgesM = { 0.0f, 30.0f, 60.0f, 96.0f };
    private const int TeleportWatchCheckIntervalFrames = 10;     // full ring check cadence (UI cost bound)
    private const int TeleportInnerRingCheckIntervalFrames = 2;  // 0-60 m inner-ring completion check cadence
    private const int TeleportInnerRingGpuUploadBudget = 64;     // elevated per-frame GPU upload cap while inner rings warm
    private const double TeleportFrameFreezeGuardMs = 12.5;      // throttle GPU uploads back if frame time nears 16.6 ms
    private const double TeleportBurstExtendMaxSeconds = 15.0;   // max window to extend 60 Hz worker burst for inner rings
    private const double TeleportWatchTimeoutSeconds = 300.0;    // stop the watch after this wall-clock time
    private const double TeleportWatchLogIntervalSeconds = 5.0;   // progress log cadence

    private const int TeleportProofStableFrames = 240;     // frames with a constant chunk count before the first teleport
    private const double TeleportProofStartTimeoutSeconds = 180.0; // the proof fails when the streamer is not quiet after this time
    private static readonly double[] TeleportProofShotSeconds = { 10.0, 30.0 }; // picture times after each teleport
    private const float TeleportProofViewHeightM = 24.0f;  // camera height above the Hero for the pictures
    private const float TeleportProofViewDistanceM = 78.0f; // look-at distance: the middle of the 60 m to 96 m ring

    private volatile bool _teleportWatchRestart;
    private Vector3 _teleportWatchRequestedCenter;
    private long _teleportWatchRequestedTimestamp;
    private bool _teleportWatchActive;
    private Vector3 _teleportWatchCenter;
    private long _teleportWatchStartTimestamp;
    private double _teleportWatchLastLogSeconds;
    private double _teleportWatchQueueEmptySeconds = -1.0;
    private bool _teleportWatchQueueSeen;            // the load queue for the new destination was seen non-empty
    private bool _teleportWatchPrewarmLogged;
    private volatile int _teleportPrewarmWorkerMs;   // worker time of the last teleport prewarm (the Hero waits in place)
    private readonly double[] _teleportWatchRingSeconds = new double[4];
    private readonly int[] _teleportWatchRingMissing = new int[4];
    private readonly int[] _teleportWatchRingTotal = new int[4];
    private int _teleportWatchFrame;
    private int _teleportSavedMaxGpuUploads = -1;

    // Frame times after a teleport: the teleport frame (it holds the prewarm wait), the worst frame in the first second.
    private const double TeleportFrameFirstWindowSeconds = 1.0;
    private long _frameTimeLastTimestamp;
    private bool _teleportFrameFirstWindowOpen;
    private double _teleportFrameTeleportMs;
    private double _teleportFrameFirstWindowWorstMs;

    // Frame times in the 10 s after a teleport (streaming load): mean and worst, so the next reader has a number.
    private const double TeleportFrameStreamingWindowSeconds = 10.0;
    private bool _teleportFrameStreamingWindowOpen;
    private double _teleportFrameStreamingSumMs;
    private int _teleportFrameStreamingCount;
    private double _teleportFrameStreamingWorstMs;
    private double _lastMeshHandoffMs;              // main thread: time of the chunk mesh handoff in this frame
    private double _teleportHandoffStreamingSumMs;
    private double _teleportHandoffStreamingWorstMs;

    private ChunkStreamingSettings _streamingSettings = ChunkStreamingSettings.Default; // command line overrides: MainWorld.SliderArgs.cs

    private bool _autoCaptureTeleportStreamingProof;
    private int _teleportProofStep = -1;
    private int _teleportProofStableFrames;
    private int _teleportProofLastLoadedChunks = -1;
    private int _teleportProofShotIndex;
    private long _teleportProofWaitStartTimestamp;
    private double _teleportProofLastWaitLogSeconds;
    private readonly Vector3[] _teleportProofTargets = new Vector3[2];

    // Picture pixels (1280 x 720) that the proof probes after the last picture of each leg: the lake shore band and the gorge.
    private static readonly Vector2[] TeleportProofProbePixels = { new(980.0f, 450.0f), new(1040.0f, 440.0f), new(640.0f, 660.0f) };
    private const float TeleportProofProbeMaxM = 400.0f;  // ray length
    private const float TeleportProofProbeStepM = 0.25f;  // ray step (a quarter voxel)

    /// <summary>
    /// At world start: the streamer loads the terrain surface band first (from the stratigraphy surface elevation),
    /// so the terrain around a teleport destination appears ring by ring.
    /// </summary>
    private void ConfigureChunkStreamingPriority()
    {
        var strat = _stratigraphy;
        if (strat == null || _streamer == null) return;
        _streamer.SetSurfaceChunkSampler(
            (chunkX, chunkZ) => (int)MathF.Floor(strat.GetSurfaceElevation((chunkX * VoxelChunk.SizeX) + (VoxelChunk.SizeX / 2), (chunkZ * VoxelChunk.SizeZ) + (VoxelChunk.SizeZ / 2)) / (float)VoxelChunk.SizeY),
            _streamingSettings.SurfaceBandMarginChunks,
            _streamingSettings.OffBandVerticalWeight);
    }

    /// <summary>Any thread: starts the streaming watch for a new teleport destination.</summary>
    private void BeginTeleportStreamingWatch(Vector3 target)
    {
        _teleportWatchRequestedCenter = target;
        _teleportWatchRequestedTimestamp = Stopwatch.GetTimestamp(); // before the prewarm: the player waits for it too
        _teleportWatchRestart = true;
    }

    private double TeleportWatchElapsedSeconds() =>
        (Stopwatch.GetTimestamp() - _teleportWatchStartTimestamp) / (double)Stopwatch.Frequency;

    /// <summary>Restores the baseline GPU mesh upload budget after post-teleport inner-ring warm-up.</summary>
    private void RestoreTeleportGpuUploadBudget()
    {
        if (_teleportSavedMaxGpuUploads > 0 && _voxelPresentation != null)
        {
            _voxelPresentation.MaxGpuUploadsPerFrame = _teleportSavedMaxGpuUploads;
        }
        _teleportSavedMaxGpuUploads = -1;
    }

    /// <summary>Main thread, each frame: checks the rings, warms inner-ring uploads safely, and logs the times.</summary>
    private void UpdateTeleportStreamingWatch()
    {
        long now = Stopwatch.GetTimestamp();
        double frameMs = _frameTimeLastTimestamp == 0 ? 0.0 : (now - _frameTimeLastTimestamp) * 1000.0 / Stopwatch.Frequency;
        _frameTimeLastTimestamp = now;

        if (_teleportWatchRestart)
        {
            _teleportWatchRestart = false;
            _teleportWatchCenter = _teleportWatchRequestedCenter;
            _teleportWatchStartTimestamp = _teleportWatchRequestedTimestamp;
            _teleportWatchActive = true;
            _teleportWatchLastLogSeconds = 0.0;
            _teleportWatchQueueEmptySeconds = -1.0;
            _teleportWatchQueueSeen = false;
            _teleportWatchPrewarmLogged = false;
            _teleportWatchFrame = 0;
            for (int i = 0; i < _teleportWatchRingSeconds.Length; i++) _teleportWatchRingSeconds[i] = -1.0;
            if (_voxelPresentation != null)
            {
                var destChunk = new ChunkCoord(
                    (int)MathF.Floor(_teleportWatchCenter.X / VoxelChunk.SizeX),
                    (int)MathF.Floor(_teleportWatchCenter.Y / VoxelChunk.SizeY),
                    (int)MathF.Floor(_teleportWatchCenter.Z / VoxelChunk.SizeZ));
                _voxelPresentation.SetStreamingCenter(destChunk);
                if (_teleportSavedMaxGpuUploads < 0)
                {
                    _teleportSavedMaxGpuUploads = _voxelPresentation.MaxGpuUploadsPerFrame;
                }
                _voxelPresentation.MaxGpuUploadsPerFrame = Math.Max(_teleportSavedMaxGpuUploads, TeleportInnerRingGpuUploadBudget);
            }
            GD.Print($"[MainWorld] Teleport streaming watch: start at {_teleportWatchCenter}, render distance {_config.RenderDistanceChunks * VoxelChunk.SizeX} m, prewarm and first frame {TeleportWatchElapsedSeconds():F1} s.");
            _teleportFrameFirstWindowOpen = true;
            _teleportFrameTeleportMs = frameMs;
            _teleportFrameFirstWindowWorstMs = frameMs;
            _teleportFrameStreamingWindowOpen = true;
            _teleportFrameStreamingSumMs = 0.0;
            _teleportFrameStreamingCount = 0;
            _teleportFrameStreamingWorstMs = 0.0;
            _teleportHandoffStreamingSumMs = 0.0;
            _teleportHandoffStreamingWorstMs = 0.0;
        }
        UpdateTeleportFrameTimes(frameMs);

        if (!_teleportWatchActive || _voxelPresentation == null || _stratigraphy == null)
        {
            RestoreTeleportGpuUploadBudget();
            return;
        }

        double t = TeleportWatchElapsedSeconds();
        bool innerRingsIncomplete = _teleportWatchRingSeconds[0] < 0.0 || _teleportWatchRingSeconds[1] < 0.0;

        // Frame-safe GPU mesh upload warming: prioritize destination inner rings (0-60 m) without stalling a frame.
        if (innerRingsIncomplete)
        {
            if (frameMs >= TeleportFrameFreezeGuardMs)
            {
                int safeCap = _teleportSavedMaxGpuUploads > 0 ? Math.Min(_teleportSavedMaxGpuUploads, 16) : 16;
                _voxelPresentation.MaxGpuUploadsPerFrame = safeCap;
            }
            else
            {
                int burstCap = Math.Max(_teleportSavedMaxGpuUploads > 0 ? _teleportSavedMaxGpuUploads : 24, TeleportInnerRingGpuUploadBudget);
                _voxelPresentation.MaxGpuUploadsPerFrame = burstCap;
                if (_voxelPresentation.PendingMeshUploadCount > 0 && frameMs < 10.0)
                {
                    _voxelPresentation.ProcessQueuedMeshUploads();
                }
            }

            if (t < TeleportBurstExtendMaxSeconds)
            {
                if (_pendingChunkLoadCount > 0 || (_voxelWorld != null && _voxelWorld.DeferredDirtyCount > 0))
                {
                    _postTeleportBurstTicks = Math.Max(_postTeleportBurstTicks, 30);
                }
                if (_voxelWorld != null && _voxelWorld.DeferredDirtyCount > 0 && _pendingChunkLoadCount == 0)
                {
                    RequestRemesh(RemeshWriter.ChunkStreaming);
                }
            }
        }
        else
        {
            RestoreTeleportGpuUploadBudget();
        }

        _teleportWatchFrame++;
        bool fullSweep = (_teleportWatchFrame % TeleportWatchCheckIntervalFrames) == 0;
        bool innerSweep = innerRingsIncomplete && (_teleportWatchFrame % TeleportInnerRingCheckIntervalFrames) == 0;
        if (!fullSweep && !innerSweep) return;

        if (!_teleportWatchPrewarmLogged && _teleportPrewarm.IsDone)
        {
            _teleportWatchPrewarmLogged = true;
            GD.Print($"[MainWorld] Teleport prewarm: collision chunks ready after {_teleportPrewarmWorkerMs} ms of worker time (the Hero waits in place until then).");
        }
        // The queue count belongs to the old place until the worker has done the prewarm and moved the streaming center.
        if (_teleportPrewarm.IsDone && _pendingChunkLoadCount > 0) _teleportWatchQueueSeen = true;
        if (_teleportWatchQueueEmptySeconds < 0.0 && _pendingChunkLoadCount == 0 && _teleportPrewarm.IsDone && (_teleportWatchQueueSeen || t > 5.0))
        {
            _teleportWatchQueueEmptySeconds = t;
            GD.Print($"[MainWorld] Teleport streaming: load queue empty after {t:F1} s ({_loadedChunkCount} chunks loaded).");
        }

        bool allRingsDone = true;
        float renderM = _config.RenderDistanceChunks * VoxelChunk.SizeX;
        int maxRingCheck = fullSweep ? _teleportWatchRingSeconds.Length : 2;
        for (int ring = 0; ring < _teleportWatchRingSeconds.Length; ring++)
        {
            if (_teleportWatchRingSeconds[ring] >= 0.0) continue;
            if (ring >= maxRingCheck)
            {
                allRingsDone = false;
                continue;
            }
            float inner = TeleportWatchRingEdgesM[ring];
            float outer = ring + 1 < TeleportWatchRingEdgesM.Length ? TeleportWatchRingEdgesM[ring + 1] : renderM;
            CountMissingSurfaceChunks(inner, outer, out int missing, out int total);
            _teleportWatchRingMissing[ring] = missing;
            _teleportWatchRingTotal[ring] = total;
            if (missing == 0)
            {
                _teleportWatchRingSeconds[ring] = t;
                GD.Print($"[MainWorld] Teleport streaming: ring {inner:F0}-{outer:F0} m complete after {t:F1} s ({total} columns).");
            }
            else
            {
                allRingsDone = false;
            }
        }
        if (_teleportWatchRingSeconds[0] >= 0.0 && _teleportWatchRingSeconds[1] >= 0.0)
        {
            RestoreTeleportGpuUploadBudget();
        }

        if (!fullSweep && !allRingsDone) return;

        if (t - _teleportWatchLastLogSeconds >= TeleportWatchLogIntervalSeconds)
        {
            _teleportWatchLastLogSeconds = t;
            GD.Print($"[MainWorld] Teleport streaming at {t:F0} s: loaded {_loadedChunkCount}, queue {_pendingChunkLoadCount}, mesh uploads waiting {_voxelPresentation.PendingMeshUploadCount}, deferred {_voxelWorld?.DeferredDirtyCount ?? 0}, " +
                     $"missing surface columns per ring {_teleportWatchRingMissing[0]}/{_teleportWatchRingTotal[0]}, {_teleportWatchRingMissing[1]}/{_teleportWatchRingTotal[1]}, " +
                     $"{_teleportWatchRingMissing[2]}/{_teleportWatchRingTotal[2]}, {_teleportWatchRingMissing[3]}/{_teleportWatchRingTotal[3]}, {Engine.GetFramesPerSecond():F0} frames/s.");
        }

        if ((allRingsDone && _teleportWatchQueueEmptySeconds >= 0.0) || t > TeleportWatchTimeoutSeconds)
        {
            _teleportWatchActive = false;
            RestoreTeleportGpuUploadBudget();
            if (!allRingsDone) LogMissingSurfaceColumns(0.0f, renderM);
            GD.Print($"[MainWorld] Teleport streaming result: rings 0-30 m {FormatWatchSeconds(0)}, 30-60 m {FormatWatchSeconds(1)}, 60-96 m {FormatWatchSeconds(2)}, " +
                     $"96-{renderM:F0} m {FormatWatchSeconds(3)}, load queue empty {(_teleportWatchQueueEmptySeconds >= 0.0 ? $"{_teleportWatchQueueEmptySeconds:F1} s" : "not reached")}.");
        }
    }

    /// <summary>Main thread, each frame: collects the frame times after a teleport and logs them.</summary>
    private void UpdateTeleportFrameTimes(double frameMs)
    {
        double t = TeleportWatchElapsedSeconds();
        if (_teleportFrameFirstWindowOpen)
        {
            _teleportFrameFirstWindowWorstMs = Math.Max(_teleportFrameFirstWindowWorstMs, frameMs);
            if (t >= TeleportFrameFirstWindowSeconds)
            {
                _teleportFrameFirstWindowOpen = false;
                GD.Print($"[MainWorld] Teleport frame times: teleport frame {_teleportFrameTeleportMs:F1} ms, longest frame in the first {TeleportFrameFirstWindowSeconds:F0} s {_teleportFrameFirstWindowWorstMs:F1} ms.");
            }
        }

        if (!_teleportFrameStreamingWindowOpen) return;
        _teleportFrameStreamingSumMs += frameMs;
        _teleportFrameStreamingCount++;
        _teleportFrameStreamingWorstMs = Math.Max(_teleportFrameStreamingWorstMs, frameMs);
        _teleportHandoffStreamingSumMs += _lastMeshHandoffMs;
        _teleportHandoffStreamingWorstMs = Math.Max(_teleportHandoffStreamingWorstMs, _lastMeshHandoffMs);
        if (t >= TeleportFrameStreamingWindowSeconds)
        {
            _teleportFrameStreamingWindowOpen = false;
            GD.Print($"[MainWorld] Teleport frame times in the first {TeleportFrameStreamingWindowSeconds:F0} s: mean {_teleportFrameStreamingSumMs / _teleportFrameStreamingCount:F1} ms, " +
                     $"worst {_teleportFrameStreamingWorstMs:F1} ms ({_teleportFrameStreamingCount} frames, budget 16.7 ms); " +
                     $"chunk mesh handoff mean {_teleportHandoffStreamingSumMs / _teleportFrameStreamingCount:F1} ms, worst {_teleportHandoffStreamingWorstMs:F1} ms.");
        }
    }

    /// <summary>
    /// Main thread, proof only: marches a ray from the camera through a picture pixel and logs the first solid or fluid voxel,
    /// its chunk state (loaded, empty, mesh node) and each chunk on the way that is loaded with voxels but has no mesh node.
    /// </summary>
    private void ProbeTeleportProofPixel(Vector2 pixel)
    {
        var camera = _cameraController?.Camera;
        if (camera == null || _voxelWorld == null || _voxelPresentation == null) return;
        Vector2 size = GetViewport().GetVisibleRect().Size;
        Vector2 screen = new(pixel.X / 1280.0f * size.X, pixel.Y / 720.0f * size.Y);
        Vector3 origin = camera.ProjectRayOrigin(screen);
        Vector3 dir = camera.ProjectRayNormal(screen);
        var lastChunk = new ChunkCoord(int.MinValue, int.MinValue, int.MinValue);
        var report = new System.Text.StringBuilder();
        bool belowSurfaceLogged = false;
        for (float d = 0.0f; d < TeleportProofProbeMaxM; d += TeleportProofProbeStepM)
        {
            Vector3 p = origin + (dir * d);
            int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z);
            ChunkCoord coord = VoxelWorld.WorldToChunk(x, y, z, out _, out _, out _);
            bool loaded = _voxelWorld.TryGetChunk(coord, out var chunk);
            if (!coord.Equals(lastChunk))
            {
                lastChunk = coord;
                if (loaded && !chunk!.IsEmpty && !_voxelPresentation.HasChunkNode(coord))
                    report.Append($" passes chunk {coord} with voxels and no mesh node at {d:F0} m;");
            }
            if (!belowSurfaceLogged && y < _stratigraphy.GetSurfaceElevation(x, z))
            {
                belowSurfaceLogged = true;
                float horizontal = new Vector2(x - _teleportWatchCenter.X, z - _teleportWatchCenter.Z).Length();
                report.Append($" goes below the stratigraphy surface at ({x}, {y}, {z}), {d:F0} m, {horizontal:F0} m from the Hero, chunk {coord} " +
                              $"(in world {loaded}, streamer loaded {_streamer.IsChunkLoaded(coord)}, awaiting load {_streamer.IsAwaitingLoad(coord)}, retiring {_streamer.IsRetiring(coord)});");
            }
            var v = _voxelWorld.GetVoxel(x, y, z);
            if (v.IsSolid || v.IsFluid)
            {
                GD.Print($"[MainWorld] Proof pixel probe {pixel}: first {(v.IsFluid ? "fluid" : "solid")} voxel {v.Material} at ({x}, {y}, {z}), {d:F0} m, chunk {coord} " +
                         $"(streamer loaded {_streamer.IsChunkLoaded(coord)}, mesh node {_voxelPresentation.HasChunkNode(coord)}, surface y {_stratigraphy.GetSurfaceElevation(x, z)});{report}");
                return;
            }
        }
        GD.Print($"[MainWorld] Proof pixel probe {pixel}: no solid or fluid voxel in {TeleportProofProbeMaxM:F0} m from {origin} along {dir};{report}");
    }

    /// <summary>Logs each surface column of a ring that has no mesh node: its chunk, load state and voxel content.</summary>
    private void LogMissingSurfaceColumns(float innerM, float outerM)
    {
        int centerChunkX = (int)MathF.Floor(_teleportWatchCenter.X / VoxelChunk.SizeX);
        int centerChunkZ = (int)MathF.Floor(_teleportWatchCenter.Z / VoxelChunk.SizeZ);
        int r = (int)MathF.Ceiling(outerM / VoxelChunk.SizeX) + 1;
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                int columnX = ((centerChunkX + dx) * VoxelChunk.SizeX) + (VoxelChunk.SizeX / 2);
                int columnZ = ((centerChunkZ + dz) * VoxelChunk.SizeZ) + (VoxelChunk.SizeZ / 2);
                float distance = new Vector2(columnX - _teleportWatchCenter.X, columnZ - _teleportWatchCenter.Z).Length();
                if (distance < innerM || distance >= outerM) continue;
                int surfaceY = _stratigraphy.GetSurfaceElevation(columnX, columnZ);
                var surfaceChunk = new ChunkCoord(centerChunkX + dx, (int)MathF.Floor(surfaceY / (float)VoxelChunk.SizeY), centerChunkZ + dz);
                if (_voxelPresentation.HasChunkNode(surfaceChunk)) continue;
                bool inWorld = _voxelWorld.TryGetChunk(surfaceChunk, out var chunk);
                int topSolidY = int.MinValue;
                for (int y = surfaceY + 8; y >= surfaceY - 40 && topSolidY == int.MinValue; y--)
                    if (_voxelWorld.GetVoxel(columnX, y, columnZ).IsSolid) topSolidY = y;
                GD.Print($"[MainWorld] Teleport watch: column ({columnX}, {columnZ}) surface chunk {surfaceChunk} has no mesh node: streamer loaded {_streamer.IsChunkLoaded(surfaceChunk)}, " +
                         $"in world {inWorld}, empty {(inWorld ? chunk!.IsEmpty.ToString() : "-")}, stratigraphy surface y {surfaceY}, top solid voxel y {(topSolidY == int.MinValue ? "none in 48 m" : topSolidY.ToString())}.");
            }
        }
    }

    private string FormatWatchSeconds(int ring) =>
        _teleportWatchRingSeconds[ring] >= 0.0 ? $"{_teleportWatchRingSeconds[ring]:F1} s" : $"not complete ({_teleportWatchRingMissing[ring]} of {_teleportWatchRingTotal[ring]} columns missing)";

    /// <summary>Counts the terrain columns in a ring whose surface chunk has no mesh node yet.</summary>
    private void CountMissingSurfaceChunks(float innerM, float outerM, out int missing, out int total)
    {
        missing = 0;
        total = 0;
        int centerChunkX = (int)MathF.Floor(_teleportWatchCenter.X / VoxelChunk.SizeX);
        int centerChunkZ = (int)MathF.Floor(_teleportWatchCenter.Z / VoxelChunk.SizeZ);
        int r = (int)MathF.Ceiling(outerM / VoxelChunk.SizeX) + 1;
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                int columnX = ((centerChunkX + dx) * VoxelChunk.SizeX) + (VoxelChunk.SizeX / 2);
                int columnZ = ((centerChunkZ + dz) * VoxelChunk.SizeZ) + (VoxelChunk.SizeZ / 2);
                float distance = new Vector2(columnX - _teleportWatchCenter.X, columnZ - _teleportWatchCenter.Z).Length();
                if (distance < innerM || distance >= outerM) continue;

                // The chunk must also be in the streamed disc (the streamer loads columns with dx*dx + dz*dz <= r*r).
                int renderChunks = _config.RenderDistanceChunks;
                if ((dx * dx) + (dz * dz) > renderChunks * renderChunks) continue;

                int surfaceY = _stratigraphy.GetSurfaceElevation(columnX, columnZ);
                var surfaceChunk = new ChunkCoord(centerChunkX + dx, (int)MathF.Floor(surfaceY / (float)VoxelChunk.SizeY), centerChunkZ + dz);
                total++;
                if (!_voxelPresentation.HasChunkNode(surfaceChunk)) missing++;
            }
        }
    }

    /// <summary>Main thread: the proof capture state machine.</summary>
    private void ProcessTeleportStreamingProofCapture()
    {
        const int done = 4;
        if (_cameraController == null || _teleportProofStep >= done) return;

        if (_teleportProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            ResolveTeleportProofTargets();
            _teleportProofWaitStartTimestamp = Stopwatch.GetTimestamp();
            _teleportProofStep = 0;
            return;
        }

        switch (_teleportProofStep)
        {
            case 0:
                // Wait until the start area is loaded, so that the first measurement starts from a quiet streamer.
                double waited = (Stopwatch.GetTimestamp() - _teleportProofWaitStartTimestamp) / (double)Stopwatch.Frequency;
                if (waited - _teleportProofLastWaitLogSeconds >= TeleportWatchLogIntervalSeconds * 6.0)
                {
                    _teleportProofLastWaitLogSeconds = waited;
                    GD.Print($"[MainWorld] Teleport streaming proof: waiting {waited:F0} s for a quiet streamer: queue {_pendingChunkLoadCount}, remesh flag {_needsRemesh}, " +
                             $"deferred chunks {_voxelWorld.DeferredDirtyCount}, loaded {_loadedChunkCount}, stable frames {_teleportProofStableFrames}.");
                }
                if (waited > TeleportProofStartTimeoutSeconds)
                {
                    // The streamer and the remesh flag must come to rest when nothing moves: if they do not, a system remeshes without a voxel change.
                    GD.PushError($"[MainWorld] Teleport streaming proof FAILED: the streamer is not quiet after {waited:F0} s. Run with --log-remesh-writers to find the writer.");
                    GetTree().Quit(1);
                    _teleportProofStep = done;
                    return;
                }
                if (_pendingChunkLoadCount > 0 || (_voxelPresentation?.PendingMeshUploadCount ?? 0) > 0 || _voxelWorld.DeferredDirtyCount > 0 || _loadedChunkCount != _teleportProofLastLoadedChunks)
                {
                    _teleportProofLastLoadedChunks = _loadedChunkCount;
                    _teleportProofStableFrames = 0;
                    return;
                }
                if (++_teleportProofStableFrames < TeleportProofStableFrames) return;
                StartTeleportProofLeg(0);
                break;
            case 1:
            case 2:
                int leg = _teleportProofStep - 1;
                if (_teleportWatchRestart) return; // the watch clock starts in the next frame update
                if (_teleportProofShotIndex < TeleportProofShotSeconds.Length)
                {
                    if (TeleportWatchElapsedSeconds() < TeleportProofShotSeconds[_teleportProofShotIndex]) return;
                    AimTeleportProofView(_teleportProofTargets[leg]);
                    SaveTeleportProofScreenshot($"{leg + 1}_teleport_{leg + 1}_after_{TeleportProofShotSeconds[_teleportProofShotIndex]:F0}s.png");
                    if (_teleportProofShotIndex == TeleportProofShotSeconds.Length - 1)
                    {
                        for (int p = 0; p < TeleportProofProbePixels.Length; p++) ProbeTeleportProofPixel(TeleportProofProbePixels[p]);
                    }
                    _teleportProofShotIndex++;
                    return;
                }
                if (_teleportWatchActive || _teleportWatchRestart) return;
                if (leg == 0)
                {
                    StartTeleportProofLeg(1);
                }
                else
                {
                    _teleportProofStep = done;
                    SafeQuitAutomatedCapture("[MainWorld] Automated teleport streaming proof capture complete. Quitting.");
                }
                break;
        }
    }

    private void StartTeleportProofLeg(int leg)
    {
        Vector3 target = _teleportProofTargets[leg];
        GD.Print($"[MainWorld] Teleport streaming proof: teleport {leg + 1} to {target}.");
        TeleportHero(target);
        AimTeleportProofView(target);
        _teleportProofShotIndex = 0;
        _teleportProofStep = leg + 1;
    }

    /// <summary>
    /// Target 1: the heart talan of the Elven grove (seed-derived). Target 2: the same distance on the far side of the shelter.
    /// Without a grove, target 1 is the shelter mirror of the render distance (so both targets stay seed-derived).
    /// </summary>
    private void ResolveTeleportProofTargets()
    {
        Vector3 shelter = _shelterCenterPos;
        Vector3 first = _elvenSettlement != null
            ? _elvenHeartTalanPos
            : shelter + new Vector3(_config.RenderDistanceChunks * VoxelChunk.SizeX * 4.0f, 0.0f, 0.0f);
        Vector3 mirror = shelter + (shelter - first);
        _teleportProofTargets[0] = SurfaceStandPoint(first, _elvenSettlement != null);
        _teleportProofTargets[1] = SurfaceStandPoint(mirror, false);
        GD.Print($"[MainWorld] Teleport streaming proof targets: {_teleportProofTargets[0]} and {_teleportProofTargets[1]} (shelter {shelter}).");
    }

    private Vector3 SurfaceStandPoint(Vector3 p, bool keepY)
    {
        float y = keepY ? p.Y : _stratigraphy.GetSurfaceElevation((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)) + 1.0f;
        return new Vector3(p.X, y + CameraController.PlayerEyeHeight, p.Z);
    }

    /// <summary>Looks from above the Hero toward the 60 m to 96 m ring, away from the shelter.</summary>
    private void AimTeleportProofView(Vector3 target)
    {
        var away = new Vector3(target.X - _shelterCenterPos.X, 0.0f, target.Z - _shelterCenterPos.Z);
        if (away.LengthSquared() < 1.0f) away = Vector3.Forward;
        away = away.Normalized();
        Vector3 lookAt = target + (away * TeleportProofViewDistanceM);
        lookAt.Y = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(lookAt.X), (int)MathF.Floor(lookAt.Z));
        Vector3 eye = target + new Vector3(0.0f, TeleportProofViewHeightM, 0.0f) - (away * TeleportProofViewHeightM);
        _cameraController.SetExplicitCameraView(eye, lookAt);
    }

    private void SaveTeleportProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[MainWorld] Teleport streaming proof: no viewport image for {fileName}.");
            return;
        }

        string targetDir = ResolveProofOutputDirectory("50_teleport_streaming");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[MainWorld] Teleport streaming proof screenshot {targetFile} at {TeleportWatchElapsedSeconds():F1} s: {result}");
    }
}
