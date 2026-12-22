using System;
using Godot;
using Chimera.Core.Voxels.Mobile;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the giant crab: <c>--capture-crab-proof</c>. Spawns a crab near the Hero, takes a picture from
/// the ground, waits for 2 strides and logs each planted foot and the deck tilt, takes a side picture, puts the Hero
/// on the deck, waits while the crab walks 20 m and logs the Hero deck-local position, takes a first-person picture,
/// then places one block on the deck and logs the mass before and after. Every wait has a time limit.
/// </summary>
public partial class MainWorld
{
    private const int CrabProofStableFrames = 30;      // drawn frames for initial near-world rendering before the proof starts
    private const int CrabProofShotSettleFrames = 4;   // drawn frames after switching camera view before taking a screenshot
    private const ulong CrabProofStreamTimeoutMs = 4000;   // real time for near-chunk streaming to settle (far chunks/remesh keep running)
    private const ulong CrabProofStepTimeoutMs = 5000;    // real time for one walking step of the proof
    private const float CrabProofRideDistanceM = 20f;  // the crab walks this far with the Hero on the deck

    private bool _autoCaptureCrabProof;
    private int _crabProofStep = -1;
    private int _crabProofStableFrames;
    private int _crabProofLastLoadedChunks = -1;
    private int _crabProofLastCountedFrame = -1;
    private int _crabProofNextDrawnFrame;
    private ulong _crabProofWaitStartMs;
    private int _crabProofView;                        // 0 none, 1 ground, 2 side, 3 first person, 4 above the deck
    private SVector3 _crabProofStartBody;
    private SVector3 _crabProofHeroLocalStart;
    private float _crabProofMassBefore;

    private void ProcessMainWorldCrabProofCapture()
    {
        const int done = 13;
        if (_cameraController == null || _crabProofStep >= done) return;

        if (_crabProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _crabProofStep = 0;
            return;
        }

        AimCrabProofView();

        if (_crabProofStep == 0)
        {
            if (_crabProofWaitStartMs == 0) _crabProofWaitStartMs = Time.GetTicksMsec();
            bool timedOut = Time.GetTicksMsec() - _crabProofWaitStartMs > CrabProofStreamTimeoutMs;
            int drawn = Engine.GetFramesDrawn();
            if (drawn != _crabProofLastCountedFrame)
            {
                _crabProofLastCountedFrame = drawn;
                // Near chunks around Hero are populated at startup; Director/far-chunk remeshes keep firing,
                // so count drawn frames once near chunks are loaded instead of waiting on _needsRemesh forever.
                if (_loadedChunkCount >= 200 || timedOut)
                {
                    _crabProofStableFrames++;
                }
                else if (_loadedChunkCount != _crabProofLastLoadedChunks)
                {
                    _crabProofLastLoadedChunks = _loadedChunkCount;
                    _crabProofStableFrames = 0;
                }
            }
            if (!timedOut && _crabProofStableFrames < CrabProofStableFrames) return;
            if (timedOut) GD.Print($"[MainWorld] Crab proof: proceeding after {CrabProofStreamTimeoutMs / 1000} s near-chunk wait (loaded={_loadedChunkCount}, pending={_pendingChunkLoadCount}).");
        }
        if (Engine.GetFramesDrawn() < _crabProofNextDrawnFrame) return;
        ulong now = Time.GetTicksMsec();
        GiantCrabPose pose = _crabLatestPose;

        switch (_crabProofStep)
        {
            case 0:
                HandleChatCommand("/crab");
                _crabProofWaitStartMs = now;
                _crabProofStep = 1;
                break;
            case 1:
                if (pose.Tick == 0)
                {
                    if (now - _crabProofWaitStartMs < CrabProofStepTimeoutMs) break;
                    FailCrabProof("the crab did not spawn");
                    break;
                }
                _crabProofStartBody = pose.BodyCenter;
                GD.Print($"[MainWorld] Crab proof: spawned. Body {pose.BodyCenter}, leg {pose.LegLength:F2} m, stride {pose.StrideLength:F2} m, speed {pose.Speed:F2} m/s, mass {pose.MassKg:F0} kg.");
                LogCrabProofFeet("spawn");
                _crabProofView = 1;
                _crabProofNextDrawnFrame = Engine.GetFramesDrawn() + CrabProofShotSettleFrames;
                _crabProofStep = 2;
                break;
            case 2:
                SaveCrabProofScreenshot("1_crab_from_ground.png");
                _crabProofWaitStartMs = now;
                _crabProofStep = 3;
                break;
            case 3:
            {
                float walked = Horizontal(pose.BodyCenter - _crabProofStartBody);
                if (walked < 2f * pose.StrideLength && now - _crabProofWaitStartMs < CrabProofStepTimeoutMs) break;
                GD.Print($"[MainWorld] Crab proof: walked {walked:F1} m ({walked / MathF.Max(0.01f, pose.StrideLength):F1} strides) in {(now - _crabProofWaitStartMs) / 1000f:F1} s.");
                LogCrabProofFeet("after 2 strides");
                GD.Print($"[MainWorld] Crab proof status: {CrabStatusLine()}");
                _crabProofView = 2;
                _crabProofNextDrawnFrame = Engine.GetFramesDrawn() + CrabProofShotSettleFrames;
                _crabProofStep = 4;
                break;
            }
            case 4:
                SaveCrabProofScreenshot("2_crab_side_walking.png");
                _crabProofStep = 5;
                break;
            case 5:
                _crabProofView = 0;
                _cameraController.IsCameraLocked = false;
                HandleChatCommand("/crab go");
                _crabProofWaitStartMs = now;
                _crabProofStep = 6;
                break;
            case 6:
            {
                bool grounded;
                lock (_heroInputLock) grounded = _heroKinematicBody.IsGrounded;
                if (!(_heroCrabRide.OnDeck && grounded) && now - _crabProofWaitStartMs < CrabProofStepTimeoutMs) break;
                _crabProofHeroLocalStart = HeroDeckLocal();
                _crabProofStartBody = pose.BodyCenter;
                GD.Print($"[MainWorld] Crab proof: Hero on the deck {_heroCrabRide.OnDeck}, grounded {grounded}, deck-local start {_crabProofHeroLocalStart}.");
                _crabProofWaitStartMs = now;
                _crabProofStep = 7;
                break;
            }
            case 7:
            {
                float walked = Horizontal(pose.BodyCenter - _crabProofStartBody);
                if (walked < CrabProofRideDistanceM && now - _crabProofWaitStartMs < CrabProofStepTimeoutMs) break;
                SVector3 end = HeroDeckLocal();
                SVector3 heroWorld;
                lock (_heroInputLock) heroWorld = _heroKinematicBody.Position;
                GD.Print($"[MainWorld] Crab proof: crab walked {walked:F1} m with the Hero. Hero deck-local start {_crabProofHeroLocalStart}, end {end}, drift {SVector3.Distance(end, _crabProofHeroLocalStart):F3} m. Hero world {heroWorld}, on deck {_heroCrabRide.OnDeck}. Tilt {pose.DeckTiltRadians * 180f / MathF.PI:F1} deg.");
                GD.Print($"[MainWorld] Crab proof status: {CrabStatusLine()}");
                _crabProofView = 3;
                _crabProofNextDrawnFrame = Engine.GetFramesDrawn() + CrabProofShotSettleFrames;
                _crabProofStep = 8;
                break;
            }
            case 8:
                SaveCrabProofScreenshot("3_first_person_on_deck.png");
                _crabProofStep = 9;
                break;
            case 9:
                _crabProofMassBefore = pose.MassKg;
                HandleChatCommand("/crab build");
                _crabProofWaitStartMs = now;
                _crabProofStep = 10;
                break;
            case 10:
                if (MathF.Abs(pose.MassKg - _crabProofMassBefore) < 1f && now - _crabProofWaitStartMs < 5000) break;
                GD.Print($"[MainWorld] Crab proof: deck mass before the block {_crabProofMassBefore:F0} kg, after {pose.MassKg:F0} kg (oak density {MobileVoxelPlatform.DensityOf(Chimera.Core.Macro.Materials.MaterialId.WoodOak):F0} kg/m3), deck edits {pose.DeckEditVersion}.");
                _crabProofView = 4;
                _crabProofNextDrawnFrame = Engine.GetFramesDrawn() + CrabProofShotSettleFrames;
                _crabProofStep = 11;
                break;
            case 11:
                SaveCrabProofScreenshot("4_block_built_on_deck.png");
                _crabProofStep = 12;
                break;
            case 12:
                GD.Print($"[MainWorld] Crab proof end: {CrabStatusLine()}");
                _crabProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated crab proof capture complete. Quitting.");
                break;
        }
    }

    private void FailCrabProof(string reason)
    {
        GD.PrintErr($"[MainWorld] Crab proof: {reason}.");
        _crabProofStep = 13;
        SafeQuitAutomatedCapture("[MainWorld] Automated crab proof capture failed. Quitting.");
    }

    private static float Horizontal(SVector3 v) => MathF.Sqrt((v.X * v.X) + (v.Z * v.Z));

    private SVector3 HeroDeckLocal()
    {
        SVector3 p;
        lock (_heroInputLock) p = _heroKinematicBody.Position;
        return _crabDeckReplica?.WorldToLocal(p) ?? p;
    }

    /// <summary>Logs each planted foot: the voxel under it must be solid and the voxel at it must not be solid.</summary>
    private void LogCrabProofFeet(string when)
    {
        GiantCrabPose pose = _crabLatestPose;
        int planted = 0, onSolid = 0;
        for (int i = 0; i < pose.LegCount; i++)
        {
            if (!pose.IsPlanted(i)) continue;
            planted++;
            SVector3 f = pose.Feet[i];
            int x = (int)MathF.Floor(f.X), y = (int)MathF.Round(f.Y), z = (int)MathF.Floor(f.Z);
            var below = _voxelWorld.GetVoxel(x, y - 1, z);
            var at = _voxelWorld.GetVoxel(x, y, z);
            bool ok = below.IsSolid && !at.IsSolid;
            if (ok) onSolid++;
            GD.Print($"[MainWorld] Crab proof foot {i} ({when}): ({f.X:F2}, {f.Y:F2}, {f.Z:F2}) on {below.Material} solid {below.IsSolid}, cell {at.Material} -> {(ok ? "OK" : "NOT ON SOLID")}");
        }
        GD.Print($"[MainWorld] Crab proof ({when}): {onSolid}/{planted} planted feet on a solid voxel top, deck tilt {pose.DeckTiltRadians * 180f / MathF.PI:F1} deg, gait phase {pose.GaitPhase01:F2}.");
    }

    /// <summary>Re-aims the proof camera each frame, so the view follows the walking crab.</summary>
    private void AimCrabProofView()
    {
        var deck = _crabDeckReplica;
        if (_crabProofView == 0 || deck == null || _crabLatestPose.Tick == 0) return;
        GiantCrabPose pose = _crabLatestPose;
        SVector3 center = pose.BodyCenter;
        SVector3 forward = deck.LocalDirectionToWorld(SVector3.UnitZ);
        SVector3 right = deck.LocalDirectionToWorld(SVector3.UnitX);
        float size = deck.SizeX + pose.LegLength;
        SVector3 eye, target;
        switch (_crabProofView)
        {
            case 1: // from the ground, front and to one side
            {
                SVector3 dir = SVector3.Normalize(forward + right);
                eye = center + (dir * (1.6f * size));
                eye.Y = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z)) + 2.5f;
                target = center - new SVector3(0f, 0.4f * pose.LegLength, 0f);
                break;
            }
            case 2: // from the side, a little above the ground
                eye = center + (right * (1.5f * size));
                eye.Y = MathF.Max(_stratigraphy.GetSurfaceElevation((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z)) + 3f, center.Y - (0.3f * pose.LegLength));
                target = center - new SVector3(0f, 0.3f * pose.LegLength, 0f);
                break;
            case 3: // first person from the deck, looking forward and down
            {
                SVector3 hero;
                lock (_heroInputLock) hero = _heroKinematicBody.Position;
                eye = hero + new SVector3(0f, CameraController.PlayerEyeHeight, 0f);
                target = eye + (forward * 10f) - new SVector3(0f, 5f, 0f);
                break;
            }
            default: // above the deck, to see the new block
                eye = center + new SVector3(0f, 14f, 0f) - (forward * 12f);
                target = center;
                break;
        }
        _cameraController.SetExplicitCameraView(new Vector3(eye.X, eye.Y, eye.Z), new Vector3(target.X, target.Y, target.Z));
    }

    private void SaveCrabProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[MainWorld] Crab proof: no viewport image for {fileName}.");
            return;
        }

        string targetDir = ResolveProofOutputDirectory("55_giant_crab");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[MainWorld] Crab proof screenshot {targetFile}: {result}");
    }
}
