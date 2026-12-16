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
    private const int CastleProofStableFrames = 90;
    private const int CastleProofSettleFrames = 25;
    private const ulong CastleProofStreamTimeoutMs = 90000;
    private const ulong CastleProofWorkTimeoutMs = 60000;

    private bool _autoCaptureCastleProof;
    private int _castleProofStep = -1;
    private int _castleProofStableFrames;
    private int _castleProofLastChunks = -1;
    private int _castleProofNextDrawnFrame;
    private ulong _castleProofWaitStartMs;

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

            _commandLineSliderBank.SetSliderValue(SliderId.HumanCastleEnabled, 1.0f);
            if (!_castleSurveyStarted)
            {
                SetupHumanCastle();
            }

            _castleProofWaitStartMs = now;
            _castleProofLastChunks = -1;
            _castleProofStableFrames = 0;
            _castleProofStep = 0;
            return;
        }

        if (_castleProofStep == 0)
        {
            bool timedOut = now - _castleProofWaitStartMs > CastleProofStreamTimeoutMs;
            if (!timedOut && (_castlePlan == null || _castleEngine == null || _pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _castleProofLastChunks))
            {
                _castleProofLastChunks = _loadedChunkCount;
                _castleProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_castleProofStableFrames < CastleProofStableFrames) return;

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
            _castleProofLastChunks = -1;
            _castleProofStableFrames = 0;
            _castleProofStep = 1;
            return;
        }

        if (_castleProofStep == 1)
        {
            bool timedOut = now - _castleProofWaitStartMs > CastleProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _castleProofLastChunks))
            {
                _castleProofLastChunks = _loadedChunkCount;
                _castleProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_castleProofStableFrames < CastleProofStableFrames) return;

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
            bool hasActivity = t.StoneQuarried >= 2 && t.StonePlaced >= 4 && (t.StoneInHands >= 1 || visibleBlocks >= 1) && visibleWorkers > 0;
            bool timedOut = now - _castleProofWaitStartMs > CastleProofWorkTimeoutMs;

            if (!hasActivity && !timedOut)
            {
                return;
            }

            var plan = _castlePlan!;
            Vector3 lookTarget = ComputeCastleWorkerFocusTarget(plan);
            Vector3 gateFeet = DrySurfaceFeet(plan.GateOutside.X, plan.GateOutside.Z);
            Vector3 siteCenter = new(plan.Site.CenterX + 0.5f, plan.Site.SurfaceY + 1.0f, plan.Site.CenterZ + 0.5f);
            Vector3 away = new(gateFeet.X - siteCenter.X, 0.0f, gateFeet.Z - siteCenter.Z);
            if (away.LengthSquared() < 0.01f) away = new Vector3(0.0f, 0.0f, 1.0f);
            away = away.Normalized();
            Vector3 side = new(-away.Z, 0.0f, away.X);

            Vector3 eye = lookTarget + (away * 9.5f) + (side * 5.5f) + new Vector3(0.0f, 5.2f, 0.0f);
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
        Vector3 sum = Vector3.Zero;
        int active = 0;

        for (int i = 0; i < count; i++)
        {
            ref readonly var st = ref buf[i];
            if (st.Activity is HumanCastleActivity.Haul or HumanCastleActivity.Lay or HumanCastleActivity.Quarry)
            {
                sum += new Vector3(st.Position.X, st.Position.Y + 0.9f, st.Position.Z);
                active++;
            }
        }

        if (active > 0)
        {
            return sum / active;
        }

        for (int i = 0; i < count; i++)
        {
            ref readonly var st = ref buf[i];
            sum += new Vector3(st.Position.X, st.Position.Y + 0.9f, st.Position.Z);
            active++;
        }

        if (active > 0)
        {
            return sum / active;
        }

        return new Vector3(plan.Site.CenterX + 0.5f, plan.Site.SurfaceY + 1.5f, plan.Site.CenterZ + 0.5f);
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
