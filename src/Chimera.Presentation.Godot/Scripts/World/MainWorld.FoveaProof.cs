using System;
using System.Diagnostics;
using Godot;
using Chimera.Core.Presentation.Foveation;
using Chimera.Core.Voxels.DualContouring;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the foveated mesh detail: <c>--capture-fovea-proof</c>. At the seed spawn it looks toward the most open
/// terrain, measures the chunk mesh triangles and the frame time with the feature off and on, turns the camera slowly and fast,
/// and turns the feature off again. It logs the numbers and saves two pictures from the same camera.
/// </summary>
public partial class MainWorld
{
    private const int FoveaProofStableFrames = 240;       // frames with a constant chunk count before the first measure
    private const int FoveaProofQuietFrames = 120;        // frames with no dirty chunk and no mesh handoff before a measure
    private const int FoveaProofMeasureFrames = 120;      // frames in one frame-time measure
    private const ulong FoveaProofTimeoutMs = 15UL * 60_000UL; // wall-clock bound of the capture run
    private const ulong FoveaProofStepTimeoutMs = 120_000UL;   // bound of one wait for the meshes
    private const float FoveaProofSlowTurnDegPerSec = 30f;     // below the saccade slider (default 90)
    private const float FoveaProofFastTurnDegPerSec = 360f;    // above the saccade slider
    private const float FoveaProofPitchDeg = 12f;              // look down a little, to see the terrain
    private const float FoveaProofEyeRise = 4f;                // metres above the Hero eye, to see over the near ground

    private bool _autoCaptureFoveaProof;
    private int _foveaProofStep = -1;
    private int _foveaProofCounter;
    private int _foveaProofLastLoadedChunks = -1;
    private ulong _foveaProofStartMs;
    private ulong _foveaProofStepStartMs;
    private long _foveaProofLastStamp;
    private double _foveaProofSumMs;
    private double _foveaProofWorstMs;
    private int _foveaProofMeasured;
    private Vector3 _foveaProofEye;
    private float _foveaProofBaseYaw;
    private float _foveaProofYaw;
    private float _foveaProofTurned;
    private int _foveaProofMeshesAtStart;
    private long _foveaProofTrianglesOff;
    private bool _foveaProofSawUnsettled;
    private double _foveaProofSettledAgainMs = -1;
    private int _foveaProofMinLevel0 = int.MaxValue;
    private double _foveaProofLevel0BackMs = -1;
    private int _foveaProofLevel0Before;

    private void ProcessMainWorldFoveaProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _foveaProofStep >= done) return;
        ulong now = Time.GetTicksMsec();
        if (_foveaProofStartMs == 0) _foveaProofStartMs = now;

        long stamp = Stopwatch.GetTimestamp();
        double frameMs = _foveaProofLastStamp == 0 ? 0.0 : (stamp - _foveaProofLastStamp) * 1000.0 / Stopwatch.Frequency;
        _foveaProofLastStamp = stamp;

        if (now - _foveaProofStartMs > FoveaProofTimeoutMs)
        {
            GD.PrintErr($"[MainWorld] Fovea proof timed out at step {_foveaProofStep}.");
            _foveaProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Automated fovea proof capture stopped. Quitting.");
            return;
        }

        bool meshesQuiet = _voxelWorld.CountDirty() == 0 && _completedChunkMeshes.IsEmpty;
        double stepMs = now - _foveaProofStepStartMs;

        switch (_foveaProofStep)
        {
            case -1:
                if (_hudCanvas != null) _hudCanvas.Visible = false;
                _commandChat.Visible = false;
                if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
                if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
                if (_heroArm != null) _heroArm.Visible = false;
                if (_mesher is not DualContourMesher && _mesher is not FoveatedDetailMesher) SwitchToMesher(true);
                _foveaProofEye = _cameraController.HeroPosition + new Vector3(0f, CameraController.PlayerEyeHeight + FoveaProofEyeRise, 0f);
                _foveaProofBaseYaw = FindOpenTerrainYaw(_foveaProofEye);
                _foveaProofYaw = _foveaProofBaseYaw;
                AimFoveaProof();
                NextFoveaProofStep(0, now);
                return;

            case 0: // wait for stream-in, then send every chunk through the worker mesh handoff (so all triangles are counted)
                AimFoveaProof();
                if (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _foveaProofLastLoadedChunks)
                {
                    _foveaProofLastLoadedChunks = _loadedChunkCount;
                    _foveaProofCounter = 0;
                    return;
                }
                if (++_foveaProofCounter < FoveaProofStableFrames) return;
                _voxelWorld.MarkAllChunksDirty();
                RequestRemesh(RemeshWriter.Fovea);
                GD.Print($"[MainWorld] Fovea proof: stream-in settled ({_loadedChunkCount} chunks). All chunks meshed again with fovea off.");
                NextFoveaProofStep(1, now);
                return;

            case 1: // (a) fovea off: triangles and mean frame time
                AimFoveaProof();
                if (!WaitFoveaProofQuiet(meshesQuiet, stepMs, "a")) return;
                if (!MeasureFoveaProofFrames(frameMs)) return;
                _foveaProofTrianglesOff = _foveaTotalTriangles;
                GD.Print($"[MainWorld] Fovea proof (a) OFF: triangles {_foveaTotalTriangles} in {_foveaChunkTriangles.Count} chunk meshes, " +
                    $"mean frame {_foveaProofSumMs / _foveaProofMeasured:F2} ms, worst {_foveaProofWorstMs:F2} ms over {_foveaProofMeasured} frames.");
                SaveFoveaProofScreenshot("1_fovea_off.png");
                HandleChatCommand("/fovea on");
                NextFoveaProofStep(2, now);
                return;

            case 2: // (b) fovea on: wait until the selection has no pending remesh
                AimFoveaProof();
                bool selectionDone = _foveaSelector != null && _foveaSelector.PendingCount == 0 && _foveaSelector.LastChangedCount == 0;
                if (!WaitFoveaProofQuiet(meshesQuiet && selectionDone, stepMs, "b")) return;
                if (!MeasureFoveaProofFrames(frameMs)) return;
                long trianglesOn = _foveaTotalTriangles;
                int[] lc = _foveaSelector?.LevelCounts ?? new int[3];
                GD.Print($"[MainWorld] Fovea proof (b) ON: triangles {trianglesOn} ({(100.0 * trianglesOn / Math.Max(1L, _foveaProofTrianglesOff)):F1}% of off), " +
                    $"mean frame {_foveaProofSumMs / _foveaProofMeasured:F2} ms, worst {_foveaProofWorstMs:F2} ms. " +
                    $"Chunks at level 0/1/2: {lc[0]}/{lc[1]}/{lc[2]}. Meshed by level since on: {_foveatedMesher?.LevelCounts[0]}/{_foveatedMesher?.LevelCounts[1]}/{_foveatedMesher?.LevelCounts[2]}.");
                SaveFoveaProofScreenshot("2_fovea_on.png");
                _foveaProofTurned = 0f;
                _foveaProofWorstMs = 0.0;
                _foveaProofMeshesAtStart = _foveaMeshesHandedOff;
                NextFoveaProofStep(3, now);
                return;

            case 3: // (c) slow turn of 180 degrees
            {
                if (stepMs > 0 && frameMs > _foveaProofWorstMs) _foveaProofWorstMs = frameMs;
                float stepDeg = FoveaProofSlowTurnDegPerSec * (float)GetProcessDeltaTime();
                _foveaProofTurned += stepDeg;
                _foveaProofYaw += stepDeg;
                AimFoveaProof();
                if (_foveaProofTurned < 180f) return;
                double seconds = Math.Max(0.001, stepMs / 1000.0);
                int remeshes = _foveaMeshesHandedOff - _foveaProofMeshesAtStart;
                GD.Print($"[MainWorld] Fovea proof (c) slow turn 180 deg at {FoveaProofSlowTurnDegPerSec} deg/s in {seconds:F1} s: " +
                    $"{remeshes} chunk meshes ({remeshes / seconds:F1} per s), worst frame {_foveaProofWorstMs:F2} ms, settled {_foveaSettled}.");
                NextFoveaProofStep(4, now);
                return;
            }

            case 4: // steady gaze for 3 s, then the fast turn
                AimFoveaProof();
                if (stepMs < 3000.0) return;
                _foveaProofLevel0Before = _foveaSelector?.LevelCounts[0] ?? 0;
                _foveaProofTurned = 0f;
                _foveaProofSawUnsettled = false;
                _foveaProofMinLevel0 = int.MaxValue;
                _foveaProofSettledAgainMs = -1;
                _foveaProofLevel0BackMs = -1;
                NextFoveaProofStep(5, now);
                return;

            case 5: // (d) fast turn of 90 degrees
            {
                float stepDeg = Math.Min(FoveaProofFastTurnDegPerSec * (float)GetProcessDeltaTime(), 90f - _foveaProofTurned);
                _foveaProofTurned += stepDeg;
                _foveaProofYaw += stepDeg;
                AimFoveaProof();
                if (!_foveaSettled) _foveaProofSawUnsettled = true;
                if (_foveaProofTurned < 90f) return;
                GD.Print($"[MainWorld] Fovea proof (d) fast turn 90 deg at {FoveaProofFastTurnDegPerSec} deg/s in {stepMs:F0} ms: " +
                    $"turn speed seen {_foveaMotion.AngularSpeedRadPerSec * ObserverDetailScorer.RadToDeg:F0} deg/s, level 0 chunks before {_foveaProofLevel0Before}.");
                NextFoveaProofStep(6, now);
                return;
            }

            case 6: // after the fast turn: levels drop, then come back after the settle time
            {
                AimFoveaProof();
                if (!_foveaSettled) _foveaProofSawUnsettled = true;
                int level0 = _foveaSelector?.LevelCounts[0] ?? 0;
                if (!_foveaSettled || _foveaProofSettledAgainMs < 0) _foveaProofMinLevel0 = Math.Min(_foveaProofMinLevel0, level0);
                if (_foveaSettled && _foveaProofSettledAgainMs < 0) _foveaProofSettledAgainMs = stepMs;
                if (_foveaProofSettledAgainMs >= 0 && _foveaProofLevel0BackMs < 0 && level0 > _foveaProofMinLevel0) _foveaProofLevel0BackMs = stepMs;
                if (stepMs < 4000.0) return;
                FoveationSettings fs = FoveationSettings.FromBank(_foveaBank);
                GD.Print($"[MainWorld] Fovea proof (d) after the fast turn: unsettled seen {_foveaProofSawUnsettled}, settled again {_foveaProofSettledAgainMs:F0} ms after the turn " +
                    $"(settle slider {fs.SettleTimeSeconds * 1000f:F0} ms), lowest level 0 count while moving {(_foveaProofMinLevel0 == int.MaxValue ? -1 : _foveaProofMinLevel0)}, " +
                    $"level 0 count rose again {_foveaProofLevel0BackMs:F0} ms after the turn, level 0 now {level0}.");
                _foveaProofYaw = _foveaProofBaseYaw;
                AimFoveaProof();
                HandleChatCommand("/fovea off");
                NextFoveaProofStep(7, now);
                return;
            }

            case 7: // (e) fovea off again: the triangles must equal step (a); the worst frame shows the cost of the full remesh
                AimFoveaProof();
                if (frameMs > _foveaProofWorstMs) _foveaProofWorstMs = frameMs;
                if (!WaitFoveaProofQuiet(meshesQuiet, stepMs, "e")) return;
                long trianglesBack = _foveaTotalTriangles;
                GD.Print($"[MainWorld] Fovea proof (e) OFF again: triangles {trianglesBack}, step (a) {_foveaProofTrianglesOff}: " +
                    $"{(trianglesBack == _foveaProofTrianglesOff ? "EQUAL (exact round trip)" : $"DIFFERENT by {trianglesBack - _foveaProofTrianglesOff}")}. " +
                    $"Worst frame while all chunks were meshed again: {_foveaProofWorstMs:F2} ms.");
                SaveFoveaProofScreenshot("3_fovea_off_again.png");
                _foveaProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated fovea proof capture complete. Quitting.");
                return;
        }
    }

    private void NextFoveaProofStep(int step, ulong now)
    {
        _foveaProofStep = step;
        _foveaProofStepStartMs = now;
        _foveaProofCounter = 0;
        _foveaProofMeasured = 0;
        _foveaProofSumMs = 0.0;
        _foveaProofWorstMs = 0.0;
    }

    /// <summary>True after a run of quiet frames. Gives up (and goes on) after the step time limit, with a log line.</summary>
    private bool WaitFoveaProofQuiet(bool quiet, double stepMs, string label)
    {
        if (_foveaProofCounter >= FoveaProofQuietFrames) return true;
        if (!quiet)
        {
            _foveaProofCounter = 0;
            if (stepMs <= FoveaProofStepTimeoutMs) return false;
            GD.PrintErr($"[MainWorld] Fovea proof ({label}): meshes not quiet after {FoveaProofStepTimeoutMs / 1000UL} s (dirty {_voxelWorld.CountDirty()}, pending {_foveaSelector?.PendingCount}). Measuring anyway.");
            _foveaProofCounter = FoveaProofQuietFrames;
            return true;
        }

        _foveaProofCounter++;
        return _foveaProofCounter >= FoveaProofQuietFrames;
    }

    /// <summary>Adds one frame to the measure. True when the measure is complete.</summary>
    private bool MeasureFoveaProofFrames(double frameMs)
    {
        if (_foveaProofMeasured == 0 && _foveaProofSumMs == 0.0 && frameMs <= 0.0) return false;
        _foveaProofSumMs += frameMs;
        if (frameMs > _foveaProofWorstMs) _foveaProofWorstMs = frameMs;
        return ++_foveaProofMeasured >= FoveaProofMeasureFrames;
    }

    private void AimFoveaProof()
    {
        float yaw = Mathf.DegToRad(_foveaProofYaw);
        float pitch = Mathf.DegToRad(FoveaProofPitchDeg);
        var forward = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), -Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        _cameraController.SetExplicitCameraView(_foveaProofEye, _foveaProofEye + forward * 50f);
    }

    /// <summary>The yaw (degrees) of the 8 compass directions with the lowest highest ground within 128 m: the most open view.</summary>
    private float FindOpenTerrainYaw(Vector3 eye)
    {
        const int directions = 8;      // compass directions
        const int samples = 8;         // ground samples along one direction
        const float sampleStep = 16f;  // metres between samples (one chunk)
        float bestYaw = 0f;
        float bestHeight = float.MaxValue;
        for (int d = 0; d < directions; d++)
        {
            float yawDeg = d * (360f / directions);
            float yaw = Mathf.DegToRad(yawDeg);
            float highest = float.MinValue;
            for (int s = 1; s <= samples; s++)
            {
                int x = Mathf.FloorToInt(eye.X + (Mathf.Sin(yaw) * s * sampleStep));
                int z = Mathf.FloorToInt(eye.Z + (Mathf.Cos(yaw) * s * sampleStep));
                highest = Mathf.Max(highest, _stratigraphy.GetSurfaceElevation(x, z));
            }

            if (highest < bestHeight)
            {
                bestHeight = highest;
                bestYaw = yawDeg;
            }
        }

        GD.Print($"[MainWorld] Fovea proof view: eye {eye}, yaw {bestYaw} deg (highest ground ahead {bestHeight} m).");
        return bestYaw;
    }

    private void SaveFoveaProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[MainWorld] Fovea proof: no viewport image for {fileName}.");
            return;
        }

        string targetDir = ResolveProofOutputDirectory("58_foveated_detail");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[MainWorld] Fovea proof screenshot {targetFile}: {result}");
    }
}
