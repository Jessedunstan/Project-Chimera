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
    private const int FoveaMaxTargets = 4096; // buffer capacity for the /fovea level count

    private readonly ContinuousParameterBank _foveaBank = new();
    private FoveatedDetailMesher? _foveatedMesher;
    private ObserverMotionState _foveaMotion;
    private ObserverView _foveaView;
    private bool _foveaSettled = true;
    private bool _foveaHasView;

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

        if (_foveatedMesher != null && ReferenceEquals(_mesher, _foveatedMesher))
        {
            _foveatedMesher.PublishObserver(in _foveaView, _foveaSettled);
        }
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

            _mesher = _foveatedMesher;
        }
        else if (_foveatedMesher != null)
        {
            if (ReferenceEquals(_mesher, _foveatedMesher))
            {
                _mesher = _foveatedMesher.Inner;
            }

            _foveatedMesher = null;
        }

        _commandChat?.AddLogMessage($"[color=#00e5ff]Foveated mesh detail:[/color] {(on ? "ON" : "OFF")}. Chunks take the new detail when they are meshed again.");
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

        // Candidate targets: the chunk nodes of the presentation around the camera (read-only).
        var targets = new DetailTarget[FoveaMaxTargets];
        int count = 0;
        int radius = _config.UnloadDistanceChunks;
        ChunkCoord centre = VoxelWorld.WorldToChunk(
            Mathf.FloorToInt(_foveaView.Position.X), Mathf.FloorToInt(_foveaView.Position.Y), Mathf.FloorToInt(_foveaView.Position.Z), out _, out _, out _);
        for (int dx = -radius; dx <= radius && count < FoveaMaxTargets; dx++)
        {
            for (int dy = -radius; dy <= radius && count < FoveaMaxTargets; dy++)
            {
                for (int dz = -radius; dz <= radius && count < FoveaMaxTargets; dz++)
                {
                    var coord = new ChunkCoord(centre.X + dx, centre.Y + dy, centre.Z + dz);
                    if (_voxelPresentation != null && _voxelPresentation.HasChunkNode(coord))
                    {
                        targets[count++] = FoveatedDetailMesher.ChunkTarget(coord);
                    }
                }
            }
        }

        var levels = new byte[count];
        System.Array.Fill(levels, ObserverDetailScorer.NoLastLevel);
        var order = new int[count];
        var scratch = new ulong[count];
        ObserverDetailScorer.SelectBatch(in _foveaView, _foveaSettled, in settings, targets.AsSpan(0, count), levels, order, scratch);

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
            $"L0 {l0}, L1 {l1}, L2 {l2} (budgets {settings.Level0Budget}/{settings.Level1Budget}).{meshed}";
        _commandChat?.AddLogMessage($"[color=#00e5ff]{text}[/color]");
        GD.Print($"[MainWorld] {text}");
    }
}
