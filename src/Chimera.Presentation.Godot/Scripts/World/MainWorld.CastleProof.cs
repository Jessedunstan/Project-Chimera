using System;
using Godot;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the Human Castle builders: <c>--capture-castle-proof</c> on TEST SEED <c>3249654f4f44954</c>.
/// Enables the Human Castle settlement, warps to the castle site, waits for builders to quarry, carry blocks, and
/// lay real castle voxels, frames the active workers + carried blocks + masonry, and saves
/// <c>TESTS/proofs/72_castle_workers/castle_workers.png</c>.
/// </summary>
public partial class MainWorld
{
    private const int CastleProofStableFrames = 6;
    private const int CastleProofSettleFrames = 4;
    private const ulong CastleProofStreamTimeoutMs = 4000;
    private const ulong CastleProofWorkTimeoutMs = 15000;
    private const float CastleProofWalkSpeedMs = 5.0f;            // proof only (default 1.3 m/s) so quarry/haul/lay cycle completes <25s
    private const float CastleProofCarryCapacity = 4.0f;          // proof only (default 2) so multiple blocks are hauled and laid in one trip
    private const float CastleProofMasonSecondsPerVoxel = 0.1f;   // proof only (default 3.0 s) so first masonry courses appear <25s

    private bool _autoCaptureCastleProof;
    private int _castleProofStep = -1;
    private int _castleProofStableFrames;
    private int _castleProofLastCountedFrame = -1;
    private int _castleProofNextDrawnFrame;
    private ulong _castleProofWaitStartMs;

    private void ApplyCastleProofSliders()
    {
        if (!_isAutomatedCaptureRun && !_autoCaptureCastleProof) return;
        _commandLineSliderBank.SetSliderValue(SliderId.HumanCastleEnabled, 1.0f);
        _commandLineSliderBank.SetSliderValue(SliderId.HumanCastleWalkSpeed, CastleProofWalkSpeedMs);
        _commandLineSliderBank.SetSliderValue(SliderId.HumanCastleCarryCapacity, CastleProofCarryCapacity);
        _commandLineSliderBank.SetSliderValue(SliderId.HumanCastleMasonSecondsPerVoxel, CastleProofMasonSecondsPerVoxel);
    }

    private void ProcessCastleProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _castleProofStep >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_castleProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;

            ApplyCastleProofSliders();
            if (!_castleSurveyStarted)
            {
                SetupHumanCastle();
            }

            _castleProofWaitStartMs = now;
            _castleProofLastCountedFrame = -1;
            _castleProofStableFrames = 0;
            _castleProofStep = 0;
            return;
        }

        if (_castleProofStep == 0)
        {
            bool timedOut = now - _castleProofWaitStartMs > CastleProofStreamTimeoutMs;
            if (!timedOut && (_castlePlan == null || _castleEngine == null || _loadedChunkCount == 0))
            {
                return;
            }

            var plan = _castlePlan;
            if (plan == null || _castleEngine == null)
            {
                GD.PrintErr($"[CastleProof] FAIL: castle plan or engine unavailable ({_castleStatus}).");
                _castleProofStep = done;
                SafeQuitAutomatedCapture("[CastleProof] Automated castle proof capture failed (no plan). Quitting.");
                return;
            }

            (int gx, int gz) = plan.GateOutside;
            Vector3 feet = DrySurfaceFeet(gx, gz);
            TeleportHero(feet + new Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f));
            GD.Print($"[CastleProof] Teleported to castle gate outside ({gx}, {gz}) | site ({plan.Site.CenterX}, {plan.Site.SurfaceY}, {plan.Site.CenterZ}).");

            _castleProofWaitStartMs = now;
            _castleProofLastCountedFrame = -1;
            _castleProofStableFrames = 0;
            _castleProofStep = 1;
            return;
        }

        if (_castleProofStep == 1)
        {
            bool timedOut = now - _castleProofWaitStartMs > CastleProofStreamTimeoutMs;
            int drawn = Engine.GetFramesDrawn();
            if (drawn != _castleProofLastCountedFrame)
            {
                _castleProofLastCountedFrame = drawn;
                var telemetry = _castleEngine?.GetTelemetry() ?? default;
                // Far-chunk streaming and castle voxel edits keep setting _needsRemesh, so wait only for
                // teleport prewarm + castle-site chunk residency + a short drawn-frame settle window.
                if (timedOut || (_teleportPrewarm.IsDone && _loadedChunkCount >= 200 && telemetry.WaitReason != HumanCastleWaitReason.ChunksNotLoaded))
                {
                    _castleProofStableFrames++;
                }
            }
            if (!timedOut && _castleProofStableFrames < CastleProofStableFrames) return;
            if (timedOut) GD.Print($"[CastleProof] Proceeding after {CastleProofStreamTimeoutMs / 1000} s near-chunk wait (loaded={_loadedChunkCount}, pending={_pendingChunkLoadCount}).");

            _castleProofWaitStartMs = now;
            _castleProofStep = 2;
            return;
        }

        if (_castleProofStep == 2)
        {
            var engine = _castleEngine;
            if (engine == null)
            {
                _castleProofStep = done;
                SafeQuitAutomatedCapture("[CastleProof] Castle engine missing. Quitting.");
                return;
            }

            var t = engine.GetTelemetry();
            int visibleWorkers = _castlePresenter?.VisibleWorkerCount ?? 0;
            int visibleBlocks = _castlePresenter?.VisibleCarriedBlockCount ?? 0;
            bool hasActivity = t.StoneQuarried >= 4 && t.StonePlaced >= 6 && (t.StoneInHands >= 1 || visibleBlocks >= 1) && visibleWorkers > 0;
            bool timedOut = now - _castleProofWaitStartMs > CastleProofWorkTimeoutMs;

            if (!hasActivity && !timedOut)
            {
                return;
            }
            if (!hasActivity)
            {
                GD.PrintErr($"[CastleProof] FAIL: timed out waiting for castle builder activity (workers={visibleWorkers}, carried={visibleBlocks}, quarried={t.StoneQuarried}, placed={t.StonePlaced}, inHands={t.StoneInHands}, wait={t.WaitReason}).");
                _castleProofStep = done;
                SafeQuitAutomatedCapture("[CastleProof] Automated castle proof capture failed (no activity). Quitting.");
                return;
            }

            var plan = _castlePlan!;
            Vector3 lookTarget = ComputeCastleWorkerFocusTarget(plan);
            Vector3 siteCenter = new(plan.Site.CenterX + 0.5f, plan.Site.SurfaceY + 1.0f, plan.Site.CenterZ + 0.5f);
            Vector3 away = new(lookTarget.X - siteCenter.X, 0.0f, lookTarget.Z - siteCenter.Z);
            if (away.LengthSquared() < 0.01f)
            {
                Vector3 gateFeet = DrySurfaceFeet(plan.GateOutside.X, plan.GateOutside.Z);
                away = new Vector3(gateFeet.X - siteCenter.X, 0.0f, gateFeet.Z - siteCenter.Z);
            }
            if (away.LengthSquared() < 0.01f) away = new Vector3(0.0f, 0.0f, 1.0f);
            away = away.Normalized();
            Vector3 side = new(-away.Z, 0.0f, away.X);

            Vector3 eye = lookTarget + (away * 6.0f) + (side * 3.0f) + new Vector3(0.0f, 3.6f, 0.0f);
            eye = EnsureAirCameraEye(eye, lookTarget);
            _cameraController.SetExplicitCameraView(eye, lookTarget);

            GD.Print($"[CastleProof] Framing castle workers: eye {eye}, target {lookTarget}, workers={visibleWorkers}, carried={visibleBlocks}, quarried={t.StoneQuarried}, placed={t.StonePlaced}, inHands={t.StoneInHands}.");
            _castleProofNextDrawnFrame = Engine.GetFramesDrawn() + CastleProofSettleFrames;
            _castleProofStep = 3;
            return;
        }

        if (Engine.GetFramesDrawn() < _castleProofNextDrawnFrame) return;

        if (_castleProofStep == 3)
        {
            var t = _castleEngine!.GetTelemetry();
            int visibleWorkers = _castlePresenter?.VisibleWorkerCount ?? 0;
            int visibleBlocks = _castlePresenter?.VisibleCarriedBlockCount ?? 0;
            SaveCastleProofScreenshot("castle_workers.png");
            GD.Print($"[CastleProof] PASS: workers={visibleWorkers}, carriedBlocks={visibleBlocks}, stoneQuarried={t.StoneQuarried}, stonePlaced={t.StonePlaced}, jobs={t.JobsDone}/{t.JobsTotal}, ops={t.OpsDone}/{t.OpsTotal}.");
            _castleProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Automated castle proof capture complete. Quitting.");
        }
    }

    private Vector3 ComputeCastleWorkerFocusTarget(HumanCastlePlan plan)
    {
        var buf = _castleRenderBuffers[_castleRenderFrontIndex];
        int count = Math.Min(_castleRenderCount, buf.Length);
        if (count <= 0)
        {
            return new Vector3(plan.Site.CenterX + 0.5f, plan.Site.SurfaceY + 1.5f, plan.Site.CenterZ + 0.5f);
        }

        // Pick the medoid active worker (Haul/Lay/Quarry) so an outlier worker never pulls the camera onto empty ground.
        int bestIndex = -1;
        float bestDistSum = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            ref readonly var a = ref buf[i];
            if (a.Activity is not (HumanCastleActivity.Haul or HumanCastleActivity.Lay or HumanCastleActivity.Quarry)) continue;
            float sum = 0.0f;
            for (int j = 0; j < count; j++)
            {
                ref readonly var b = ref buf[j];
                if (b.Activity is not (HumanCastleActivity.Haul or HumanCastleActivity.Lay or HumanCastleActivity.Quarry)) continue;
                float dx = a.Position.X - b.Position.X;
                float dy = a.Position.Y - b.Position.Y;
                float dz = a.Position.Z - b.Position.Z;
                sum += MathF.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            }
            if (sum < bestDistSum)
            {
                bestDistSum = sum;
                bestIndex = i;
            }
        }

        if (bestIndex >= 0)
        {
            ref readonly var best = ref buf[bestIndex];
            return new Vector3(best.Position.X, best.Position.Y + 0.9f, best.Position.Z);
        }

        ref readonly var first = ref buf[0];
        return new Vector3(first.Position.X, first.Position.Y + 0.9f, first.Position.Z);
    }

    private Vector3 EnsureAirCameraEye(Vector3 desiredEye, Vector3 target)
    {
        if (_voxelWorld == null) return desiredEye;
        for (int lift = 0; lift <= 6; lift++)
        {
            Vector3 candidate = desiredEye + new Vector3(0.0f, lift * 1.2f, 0.0f);
            int ix = Mathf.FloorToInt(candidate.X);
            int iy = Mathf.FloorToInt(candidate.Y);
            int iz = Mathf.FloorToInt(candidate.Z);
            if (_voxelWorld.GetVoxel(ix, iy, iz).IsAir && _voxelWorld.GetVoxel(ix, iy - 1, iz).IsAir)
            {
                return candidate;
            }
        }
        return target.Lerp(desiredEye, 0.5f) + new Vector3(0.0f, 3.0f, 0.0f);
    }

    private void SaveCastleProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[CastleProof] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("72_castle_workers");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[CastleProof] Screenshot {targetFile}: {result}");
    }
}
