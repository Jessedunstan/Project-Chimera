using Godot;
using Chimera.Core.MathEngine;
using Chimera.Core.Presentation.Foveation;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Observer-driven mesh detail: reads the camera each frame into an <see cref="ObserverView"/>, publishes it to the
/// <see cref="FoveatedDetailMesher"/> when it is on, and the /fovea Command Chat command. Off by default (slider 910).
/// </summary>
public partial class MainWorld
{
    private const int FoveaMaxTargets = 4096; // buffer capacity: the most chunks that one selection scores

    private ContinuousParameterBank _foveaBank => _commandLineSliderBank;
    private FoveatedDetailMesher? _foveatedMesher;
    private ObserverMotionState _foveaMotion;
    private ObserverView _foveaView;
    private bool _foveaSettled = true;
    private bool _foveaHasView;
    private readonly ChunkCoord[] _foveaChunks = new ChunkCoord[FoveaMaxTargets];
    private readonly ChunkCoord[] _foveaChanged = new ChunkCoord[FoveaMaxTargets];
    private int _foveaChunkCount;
    private ChunkCoord _foveaScanCentre;
    private int _foveaScanNodeCount = -1;
    private ulong _foveaLastSelectTick;
    private FoveatedChunkSelector? _foveaSelector;

    // Triangles of the chunk meshes that the worker hands to the presentation (main thread only).
    private readonly System.Collections.Generic.Dictionary<ChunkCoord, int> _foveaChunkTriangles = new();
    private long _foveaTotalTriangles;
    private long _foveaTrianglesAtLastSelect;
    private int _foveaMeshesHandedOff;

    /// <summary>Frame hook: reads the camera into the observer state and publishes it to the foveated mesher.</summary>
    private void UpdateFoveaObserver()
    {
        Camera3D? cam = _cameraController?.Camera;
        if (cam == null || !IsInstanceValid(cam))
        {
            return;
        }

        FoveationSettings settings = FoveationSettings.FromBank(_foveaBank);
        Transform3D t = cam.GlobalTransform;
        Vector3 forward = -t.Basis.Z;
        var position = new SVector3(t.Origin.X, t.Origin.Y, t.Origin.Z);
        var gaze = new SVector3(forward.X, forward.Y, forward.Z);
        ulong tick = _snapshotBuffer?.Current?.MicroTickIndex ?? 0;

        _foveaSettled = _foveaMotion.Observe(position, gaze, tick, in settings);

        Vector2 screen = GetViewport().GetVisibleRect().Size;
        float verticalFovDeg = Mathf.Max(cam.Fov, 1f); // guard against a zero field of view
        float aspect = screen.Y > 0f ? screen.X / screen.Y : 1f;
        float tanHalfV = Mathf.Tan(Mathf.DegToRad(verticalFovDeg * 0.5f));
        float cornerHalfDeg = Mathf.RadToDeg(Mathf.Atan(tanHalfV * Mathf.Sqrt(1f + (aspect * aspect))));

        _foveaView = new ObserverView
        {
            Position = position,
            GazeDirection = gaze,
            LinearVelocity = _foveaMotion.LinearVelocity,
            AngularSpeedRadPerSec = _foveaMotion.AngularSpeedRadPerSec,
            ViewHalfAngleDeg = cornerHalfDeg,
            PixelsPerDegree = screen.Y / verticalFovDeg,
        };
        _foveaHasView = true;
        _voxelPresentation?.SetFoveaObserver(in _foveaView, _foveaSettled, in settings);
        _detonatePresenter?.UpdateDamagedBrickFoveation(in _foveaView, _foveaSettled, in settings);

        if (_foveatedMesher != null && ReferenceEquals(_mesher, _foveatedMesher))
        {
            _foveatedMesher.PublishObserver(in _foveaView, _foveaSettled);
            int interval = System.Math.Max(1, settings.ReselectIntervalTicks);
            if (tick >= _foveaLastSelectTick + (ulong)interval || tick < _foveaLastSelectTick)
            {
                _foveaLastSelectTick = tick;
                ReselectFoveatedChunks(in settings);
            }
        }
    }

    /// <summary>
    /// Runs the budgeted selection over the loaded chunk nodes and marks the chunks with a new level dirty, so that the
    /// simulation worker meshes them again at that level. It changes no voxel.
    /// </summary>
    private void ReselectFoveatedChunks(in FoveationSettings settings)
    {
        if (_foveatedMesher == null || _voxelWorld == null)
        {
            return;
        }

        RefreshFoveaChunkList();
        _foveaSelector ??= new FoveatedChunkSelector(FoveaMaxTargets);
        _foveaTrianglesAtLastSelect = _foveaTotalTriangles;
        int changed = _foveaSelector.Select(in _foveaView, _foveaSettled, in settings,
            _foveaChunks.AsSpan(0, _foveaChunkCount), _foveatedMesher, _foveaChanged);
        for (int i = 0; i < changed; i++)
        {
            _voxelWorld.MarkChunkDirty(_foveaChanged[i]);
        }

        if (changed > 0)
        {
            // The worker meshes dirty chunks only after a remesh request. This runs on the main thread (frame hook);
            // RequestRemesh is an interlocked count plus a volatile flag, safe from any thread.
            RequestRemesh(RemeshWriter.Fovea);
        }
    }

    /// <summary>
    /// Fills the candidate list from the chunk nodes of the presentation around the camera (read-only). It scans again only
    /// when the camera chunk or the chunk node count changes.
    /// </summary>
    private void RefreshFoveaChunkList()
    {
        ChunkCoord centre = VoxelWorld.WorldToChunk(
            Mathf.FloorToInt(_foveaView.Position.X), Mathf.FloorToInt(_foveaView.Position.Y), Mathf.FloorToInt(_foveaView.Position.Z), out _, out _, out _);
        int nodeCount = _voxelPresentation?.ActiveChunkNodeCount ?? 0;
        if (nodeCount == _foveaScanNodeCount && centre.Equals(_foveaScanCentre))
        {
            return;
        }

        _foveaScanCentre = centre;
        _foveaScanNodeCount = nodeCount;
        _foveaChunkCount = 0;
        if (_voxelPresentation == null)
        {
            return;
        }

        int radius = _config.UnloadDistanceChunks;
        for (int dx = -radius; dx <= radius && _foveaChunkCount < FoveaMaxTargets; dx++)
        {
            for (int dy = -radius; dy <= radius && _foveaChunkCount < FoveaMaxTargets; dy++)
            {
                for (int dz = -radius; dz <= radius && _foveaChunkCount < FoveaMaxTargets; dz++)
                {
                    var coord = new ChunkCoord(centre.X + dx, centre.Y + dy, centre.Z + dz);
                    if (_voxelPresentation.HasChunkNode(coord))
                    {
                        _foveaChunks[_foveaChunkCount++] = coord;
                    }
                }
            }
        }

        if (_foveaSelector != null && _foveatedMesher != null)
        {
            _foveaSelector.RetainOnly(_foveaChunks.AsSpan(0, _foveaChunkCount), _foveatedMesher);
        }
    }

    /// <summary>Mesh handoff hook (main thread): keeps the triangle count of each chunk mesh that the presentation gets.</summary>
    private void TrackFoveaChunkMesh(ChunkMeshData mesh)
    {
        int triangles = mesh.TriangleCount;
        _foveaChunkTriangles.TryGetValue(mesh.Coord, out int old);
        _foveaChunkTriangles[mesh.Coord] = triangles;
        _foveaTotalTriangles += triangles - old;
        _foveaMeshesHandedOff++;
    }

    /// <summary>Chunk unload hook (main thread): removes the triangle count and the levels of the chunk.</summary>
    private void OnFoveaChunkUnloaded(ChunkCoord coord)
    {
        if (_foveaChunkTriangles.Remove(coord, out int old))
        {
            _foveaTotalTriangles -= old;
        }

        _foveaSelector?.Forget(coord);
        _foveatedMesher?.ForgetChunk(coord);
    }

    /// <summary>
    /// Mesher switch hook: <see cref="SwitchToMesher"/> makes a new mesher. When slider 910 is on and the new mesher is
    /// Dual Contouring, wrap it again so the foveated detail stays on.
    /// </summary>
    private void RewrapFoveatedMesherAfterSwitch()
    {
        _foveatedMesher = null;
        _foveaSelector = null;
        if (_foveaBank.GetSliderValue(SliderId.FoveaDetailEnabled) < 0.5f || _mesher is not DualContourMesher dc)
        {
            return;
        }

        FoveationSettings settings = FoveationSettings.FromBank(_foveaBank);
        _foveatedMesher = new FoveatedDetailMesher(dc, in settings);
        if (_foveaHasView)
        {
            _foveatedMesher.PublishObserver(in _foveaView, _foveaSettled);
        }

        _foveaScanNodeCount = -1;
        _mesher = _foveatedMesher;
    }

    /// <summary>/fovea [on|off]: prints the observer state and the detail level counts, or turns the foveated mesh detail on or off.</summary>
    private bool TryHandleFoveaCommand(string verb, string[] parts)
    {
        if (verb != "/fovea") return false;

        string arg = parts.Length > 1 ? parts[1].ToLowerInvariant() : string.Empty;
        if (arg == "on" || arg == "off")
        {
            SetFoveatedDetail(arg == "on");
            return true;
        }

        PrintFoveaState();
        return true;
    }

    private void SetFoveatedDetail(bool on)
    {
        _foveaBank.SetSliderValue(SliderId.FoveaDetailEnabled, on ? 1f : 0f);
        FoveationSettings settings = FoveationSettings.FromBank(_foveaBank);

        if (on)
        {
            if (_mesher is FoveatedDetailMesher)
            {
                _commandChat?.AddLogMessage("[color=#00e5ff]Foveated mesh detail:[/color] already ON.");
                return;
            }

            if (_mesher is not DualContourMesher dc)
            {
                _commandChat?.AddLogMessage("[color=#ff9800]/fovea on:[/color] the terrain mesher is not Dual Contouring. Switch to the smooth mesher first.");
                return;
            }

            _foveatedMesher = new FoveatedDetailMesher(dc, in settings);
            if (_foveaHasView)
            {
                _foveatedMesher.PublishObserver(in _foveaView, _foveaSettled);
            }

            _foveaSelector = null; // a new mesher has no assigned levels: start the selection again
            _foveaScanNodeCount = -1;
            _mesher = _foveatedMesher;
        }
        else if (_foveatedMesher != null)
        {
            if (ReferenceEquals(_mesher, _foveatedMesher))
            {
                _mesher = _foveatedMesher.Inner;
            }

            _foveatedMesher = null;
            _foveaSelector = null;

            // Coarse chunks get the mesh of today again.
            _voxelWorld?.MarkAllChunksDirty();
            RequestRemesh(RemeshWriter.Fovea);
        }

        _commandChat?.AddLogMessage($"[color=#00e5ff]Foveated mesh detail:[/color] {(on ? "ON: chunks change level a few at a time." : "OFF: all chunks get the full mesh again.")}");
        GD.Print($"[MainWorld] Foveated mesh detail {(on ? "on" : "off")}.");
    }

    private void PrintFoveaState()
    {
        if (!_foveaHasView)
        {
            _commandChat?.AddLogMessage("[color=#ff9800]/fovea:[/color] no camera sample yet.");
            return;
        }

        FoveationSettings settings = FoveationSettings.FromBank(_foveaBank);
        SVector3 g = _foveaView.GazeDirection;
        float degPerSec = _foveaMotion.AngularSpeedRadPerSec * ObserverDetailScorer.RadToDeg;
        bool active = _foveatedMesher != null && ReferenceEquals(_mesher, _foveatedMesher);

        // A preview: the budgeted selection now, without the hysteresis and the remesh limit of the live selection.
        RefreshFoveaChunkList();
        int count = _foveaChunkCount;
        var targets = new DetailTarget[count];
        for (int i = 0; i < count; i++)
        {
            targets[i] = FoveatedDetailMesher.ChunkTarget(_foveaChunks[i]);
        }

        var levels = new byte[count];
        System.Array.Fill(levels, ObserverDetailScorer.NoLastLevel);
        ObserverDetailScorer.SelectBatch(in _foveaView, _foveaSettled, in settings, targets, levels, new int[count], new ulong[count]);
        int l0 = 0, l1 = 0, l2 = 0;
        for (int i = 0; i < count; i++)
        {
            if (levels[i] == 0) l0++;
            else if (levels[i] == 1) l1++;
            else l2++;
        }

        string meshed = _foveatedMesher != null
            ? $" Meshed so far: L0 {_foveatedMesher.LevelCounts[0]}, L1 {_foveatedMesher.LevelCounts[1]}, L2 {_foveatedMesher.LevelCounts[2]}."
            : string.Empty;
        string text =
            $"Fovea {(active ? "ON" : "OFF")}: gaze ({g.X:F2}, {g.Y:F2}, {g.Z:F2}), turn {degPerSec:F0} deg/s, travel {_foveaMotion.LinearSpeedMetersPerSec:F1} m/s, " +
            $"{(_foveaSettled ? "settled" : "moving (detail lowered)")}. Chunk nodes {count} of {_voxelPresentation?.ActiveChunkNodeCount ?? 0}: " +
            $"L0 {l0}, L1 {l1}, L2 {l2} (budgets {settings.Level0Budget}/{settings.Level1Budget}).{meshed} " +
            $"Triangles of handed-off chunk meshes: now {_foveaTotalTriangles}, at the last selection {_foveaTrianglesAtLastSelect}.";
        _commandChat?.AddLogMessage($"[color=#00e5ff]{text}[/color]");
        GD.Print($"[MainWorld] {text}");
    }
}
