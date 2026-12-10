using System;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels.Mobile;
using Chimera.Presentation.Godot.Camera;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the sailing sky island: <c>--capture-sailing-island-proof</c> on the TEST SEED. Finds the island,
/// takes a picture from the ground, boards it, takes the helm by contact, sets sail with the helm input, takes a picture
/// on deck under sail, steers a turn of at least 90 degrees, sails at least 200 m (speed against the model terminal speed
/// in the log), builds one block on the deck under way, logs the Hero drift on the deck, takes a picture of the helm,
/// lets go, walks off the side and takes a picture of the jump, and logs the landing. One PASS or FAIL line per step;
/// every wait has a time limit.
/// </summary>
public partial class MainWorld
{
    private const int IslandProofStableFrames = 240;        // frames with a constant chunk count before the proof starts
    private const int IslandProofSettleFrames = 20;         // drawn frames between two steps
    private const ulong IslandProofStreamTimeoutMs = 180000;
    private const ulong IslandProofStepTimeoutMs = 120000;  // real time for one waiting step
    private const ulong IslandProofSailTimeoutMs = 420000;  // real time for the whole sail of the proof distance
    private const float IslandProofSailDistanceM = 200f;
    private const float IslandProofTurnDegrees = 90f;
    private const float IslandProofFirstTurnDegrees = 45f; // first a turn to port, then the measured turn to starboard
    private const float IslandProofUnderSailSpeedMs = 1f;
    private const ulong IslandProofLogIntervalMs = 10000;
    private const float IslandProofGroundLensFov = 24f;     // degrees: the ground picture uses a long lens (the island is 100 m up)

    private bool _autoCaptureSkyIslandProof;
    private int _islandProofStep = -1;
    private int _islandProofStableFrames;
    private int _islandProofLastLoadedChunks = -1;
    private int _islandProofNextDrawnFrame;
    private ulong _islandProofWaitStartMs, _islandProofSailStartMs, _islandProofLastLogMs;
    private int _islandProofView;                    // 0 none, 1 from the ground, 2 on deck forward, 3 the helm, 4 the jump
    private int _islandProofPassed, _islandProofFailed;
    private SVector3 _islandProofHeroLocalStart, _islandProofLastCom, _islandProofLeavePoint;
    private float _islandProofDistance, _islandProofTurnStart, _islandProofHeadingStart, _islandProofMassBefore;
    private ulong _islandProofLeaveMs;
    private float _islandProofCameraFov;
    private int _islandProofBlockedFrames;                // drawn frames with an obstacle contact while under way
    private SVector3 _islandProofLeaveVelocity;
    private float _islandProofGravity;                         // the Hero gravity of the last intent (m/s2)
    private ulong _islandProofLastFallLogMs;
    private float _skyIslandProofThrottle, _skyIslandProofSteer; // helm input of the proof, added to the movement keys
    private SVector2 _skyIslandProofWalk;                       // world walk direction of the proof (zero: the player)

    /// <summary>Hero intent of the proof: a walk off the island side. Else the player intent.</summary>
    private KinematicInput SkyIslandProofIntent(KinematicInput playerIntent)
    {
        if (!_autoCaptureSkyIslandProof) return playerIntent;
        _islandProofGravity = playerIntent.Gravity;
        if (_skyIslandProofWalk == SVector2.Zero) return playerIntent;
        return new KinematicInput(_skyIslandProofWalk, false, false, KinematicInput.DefaultMoveSpeed, playerIntent.JumpVelocity, playerIntent.Gravity, playerIntent.TerminalVelocity);
    }

    private void IslandProofCheck(string step, bool pass, string detail)
    {
        if (pass) _islandProofPassed++; else _islandProofFailed++;
        GD.Print($"[IslandProof] {(pass ? "PASS" : "FAIL")} {step}: {detail}");
    }

    private void ProcessSkyIslandProofCapture()
    {
        const int done = 30;
        if (_cameraController == null || _islandProofStep >= done) return;

        if (_islandProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _islandProofStep = 0;
            return;
        }

        AimSkyIslandProofView();
        ulong now = Time.GetTicksMsec();
        SkyIslandPose pose = _skyIslandLatestPose;
        if (pose.Tick != 0 && _islandProofSailStartMs != 0)
        {
            SVector3 d = pose.CenterOfMass - _islandProofLastCom;
            _islandProofDistance += Horizontal(d);
            _islandProofLastCom = pose.CenterOfMass;
            if (pose.AgroundTicks > 0)
            {
                if (_islandProofBlockedFrames == 0) GD.Print($"[IslandProof] First obstacle contact under way: {pose.Flags} on {(pose.LastBlockOnTerrain ? "the terrain" : "an anchored island")} at {pose.CenterOfMass}, speed {pose.HorizontalSpeed:F2} m/s.");
                _islandProofBlockedFrames++;
            }
        }

        if (_islandProofStep == 0)
        {
            if (_islandProofWaitStartMs == 0) _islandProofWaitStartMs = now;
            bool timedOut = now - _islandProofWaitStartMs > IslandProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _islandProofLastLoadedChunks))
            {
                _islandProofLastLoadedChunks = _loadedChunkCount;
                _islandProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_islandProofStableFrames < IslandProofStableFrames) return;
            if (timedOut) GD.Print($"[IslandProof] Chunk streaming did not settle in {IslandProofStreamTimeoutMs / 1000} s. The proof goes on.");
        }
        if (Engine.GetFramesDrawn() < _islandProofNextDrawnFrame) return;
        _islandProofNextDrawnFrame = Engine.GetFramesDrawn() + IslandProofSettleFrames;
        bool late = now - _islandProofWaitStartMs > IslandProofStepTimeoutMs;
        bool grounded;
        lock (_heroInputLock) grounded = _heroKinematicBody.IsGrounded;

        switch (_islandProofStep)
        {
            case 0:
                HandleChatCommand("/island");
                _islandProofWaitStartMs = now;
                _islandProofStep = 1;
                break;
            case 1:
            {
                if (pose.Tick == 0 && !late) break;
                if (pose.Tick == 0) { FailSkyIslandProof("find", "no island pose in time"); break; }
                int vines = CountReplicaMaterial(MaterialId.FloraVine);
                IslandProofCheck("find", vines == 0 && pose.EquilibriumAltitudeM > 0f,
                    $"island at {pose.CenterOfMass}, mass {pose.MassKg:F0} kg, Malachor V {pose.MalachorKg:F0} kg, float height {pose.EquilibriumAltitudeM:F1} m (centre of mass at {pose.CenterOfMass.Y:F1} m), hanging roots {vines}, grid {_skyIslandReplica!.Body.SizeX}x{_skyIslandReplica.Body.SizeY}x{_skyIslandReplica.Body.SizeZ}, {_skyIslandReplica.Body.SolidVoxelCount} voxels");
                _islandProofView = 1;
                _islandProofCameraFov = _cameraController.Camera?.Fov ?? 0f;
                if (_cameraController.Camera != null) _cameraController.Camera.Fov = IslandProofGroundLensFov; // a long lens from the ground
                _islandProofStep = 2;
                break;
            }
            case 2:
                SaveSkyIslandProofScreenshot("1_island_from_ground.png");
                if (_cameraController.Camera != null) _cameraController.Camera.Fov = _islandProofCameraFov;
                _islandProofView = 0;
                _cameraController.IsCameraLocked = false;
                HandleChatCommand("/island board");
                _islandProofWaitStartMs = now;
                _islandProofStep = 3;
                break;
            case 3:
                if (!(_heroIslandRide.OnDeck && grounded) && !late) break;
                _islandProofHeroLocalStart = HeroIslandLocal();
                IslandProofCheck("board", _heroIslandRide.OnDeck && grounded, $"Hero on deck {_heroIslandRide.OnDeck}, grounded {grounded}, deck-local {_islandProofHeroLocalStart}, after {(now - _islandProofWaitStartMs) / 1000f:F1} s");
                _islandProofStep = 4;
                break;
            case 4:
            {
                float reach;
                lock (_heroInputLock) reach = HeroDistanceToHelm();
                bool took = TryToggleHelm();
                IslandProofCheck("helm_by_contact", took && _heroAtHelm, $"Hero {reach:F2} m from the helm (reach {SkyIslandSettingsNow.HelmReachM:F1} m)");
                if (!took) { FailSkyIslandProof("helm_by_contact", "the Hero could not take the helm"); break; }
                _skyIslandProofThrottle = 1f; // W held at the helm: the sail goes up
                _islandProofSailStartMs = now;
                _islandProofLastLogMs = now;
                _islandProofLastCom = pose.CenterOfMass;
                _islandProofHeadingStart = pose.HeadingRad;
                _islandProofWaitStartMs = now;
                _islandProofStep = 5;
                break;
            }
            case 5:
                LogSkyIslandProofSpeed(now);
                if ((pose.Sail01 < 0.999f || pose.HorizontalSpeed < IslandProofUnderSailSpeedMs) && !late) break;
                _skyIslandProofThrottle = 0f;
                IslandProofCheck("set_sail", pose.Sail01 >= 0.999f && pose.HorizontalSpeed >= IslandProofUnderSailSpeedMs,
                    $"sail {pose.Sail01:F2} ({pose.SailRows} rows, {pose.SailAreaM2:F0} m2), speed {pose.HorizontalSpeed:F2} m/s after {(now - _islandProofWaitStartMs) / 1000f:F1} s, wind {pose.Wind} ({pose.Wind.Length():F1} m/s)");
                _islandProofView = 2;
                _islandProofStep = 6;
                break;
            case 6:
                SaveSkyIslandProofScreenshot("2_on_deck_under_sail.png");
                _islandProofView = 0;
                _cameraController.IsCameraLocked = false;
                _skyIslandProofSteer = -1f; // A held: turn to port first
                _islandProofTurnStart = pose.HeadingRad;
                _islandProofWaitStartMs = now;
                _islandProofStep = 7;
                break;
            case 7:
            {
                LogSkyIslandProofSpeed(now);
                float turned = AngleDegrees(pose.HeadingRad - _islandProofTurnStart);
                if (turned < IslandProofFirstTurnDegrees && !late) break;
                GD.Print($"[IslandProof] First turn to port: {turned:F1} deg in {(now - _islandProofWaitStartMs) / 1000f:F1} s.");
                _skyIslandProofSteer = 1f; // D held: the measured turn to starboard
                _islandProofTurnStart = pose.HeadingRad;
                _islandProofWaitStartMs = now;
                _islandProofStep = 8;
                break;
            }
            case 8:
            {
                LogSkyIslandProofSpeed(now);
                float turned = -AngleDegrees(pose.HeadingRad - _islandProofTurnStart);
                if (turned < IslandProofTurnDegrees && !late) break;
                _skyIslandProofSteer = 0f;
                IslandProofCheck("turn", turned >= IslandProofTurnDegrees, $"turned {turned:F1} deg to starboard in {(now - _islandProofWaitStartMs) / 1000f:F1} s at {pose.HorizontalSpeed:F2} m/s");
                _islandProofMassBefore = pose.MassKg;
                HandleChatCommand("/island build");
                _islandProofWaitStartMs = now;
                _islandProofStep = 9;
                break;
            }
            case 9:
                LogSkyIslandProofSpeed(now);
                if (MathF.Abs(pose.MassKg - _islandProofMassBefore) < 1f && now - _islandProofWaitStartMs < 10000) break;
                IslandProofCheck("build_under_way", MathF.Abs(pose.MassKg - _islandProofMassBefore) >= 1f,
                    $"deck mass {_islandProofMassBefore:F0} -> {pose.MassKg:F0} kg (oak {MobileVoxelPlatform.DensityOf(MaterialId.WoodOak):F0} kg/m3) at {pose.HorizontalSpeed:F2} m/s; float height {pose.EquilibriumAltitudeM:F2} m");
                _islandProofWaitStartMs = now;
                _islandProofStep = 10;
                break;
            case 10:
            {
                LogSkyIslandProofSpeed(now);
                bool far = _islandProofDistance >= IslandProofSailDistanceM;
                if (!far && now - _islandProofSailStartMs < IslandProofSailTimeoutMs) break;
                IslandProofCheck("sail_distance", far, $"{_islandProofDistance:F1} m in {(now - _islandProofSailStartMs) / 1000f:F0} s");
                float v = pose.HorizontalSpeed, vt = pose.TerminalSpeedMs;
                IslandProofCheck("speed_vs_terminal", v <= vt * 1.02f && v >= 0.6f * vt, $"speed {v:F2} m/s, model terminal speed {vt:F2} m/s on this heading ({v / MathF.Max(0.01f, vt) * 100f:F0}%)");
                SVector3 local = HeroIslandLocal();
                float drift = SVector3.Distance(local, _islandProofHeroLocalStart);
                IslandProofCheck("hero_drift_on_deck", drift < SkyIslandSettingsNow.RideDriftBoundM && _heroIslandRide.OnDeck,
                    $"deck-local start {_islandProofHeroLocalStart}, now {local}, drift {drift:F3} m over {_islandProofDistance:F0} m (bound {SkyIslandSettingsNow.RideDriftBoundM:F2} m)");
                GD.Print($"[IslandProof] Status: {SkyIslandStatusLine()}");
                _islandProofView = 3;
                _islandProofStep = 11;
                break;
            }
            case 11:
                SaveSkyIslandProofScreenshot("3_the_helm.png");
                _islandProofView = 0;
                _cameraController.IsCameraLocked = false;
                _islandProofWaitStartMs = now;
                _islandProofStep = 15;
                break;
            case 15:
            {
                // Sail on until the predicted landing point (island velocity x free-fall time) is dry land, not sea.
                LogSkyIslandProofSpeed(now);
                SVector3 hero;
                lock (_heroInputLock) hero = _heroKinematicBody.Position;
                SVector3 iv = pose.Velocity;
                int gx = (int)MathF.Floor(hero.X), gz = (int)MathF.Floor(hero.Z);
                float drop = MathF.Max(0f, hero.Y - _stratigraphy.GetSurfaceElevation(gx, gz));
                float fallS = MathF.Sqrt(2f * drop / MathF.Max(_islandProofGravity, 1f));
                int lx = (int)MathF.Floor(hero.X + (iv.X * fallS)), lz = (int)MathF.Floor(hero.Z + (iv.Z * fallS));
                bool dry = _stratigraphy.GetSurfaceElevation(lx, lz) > _stratigraphy.SeaLevelY;
                if (!dry && !late) break;
                GD.Print($"[IslandProof] Jump point: predicted landing ({lx}, {lz}) after {fallS:F1} s of fall, surface {_stratigraphy.GetSurfaceElevation(lx, lz)} m, sea level {_stratigraphy.SeaLevelY} m, dry land {dry}.");
                TryToggleHelm(); // let go
                float h = pose.HeadingRad;
                _skyIslandProofWalk = new SVector2(-MathF.Cos(h), MathF.Sin(h)); // starboard
                _islandProofWaitStartMs = now;
                _islandProofStep = 12;
                break;
            }
            case 12:
                if (!_heroIslandRide.Left && !late) break;
                _skyIslandProofWalk = SVector2.Zero;
                if (!_heroIslandRide.Left) { FailSkyIslandProof("jump_off", "the Hero did not leave the island"); break; }
                lock (_heroInputLock) _islandProofLeavePoint = _heroKinematicBody.Position;
                _islandProofLeaveVelocity = _heroIslandRide.LeaveVelocity;
                _islandProofLeaveMs = now;
                IslandProofCheck("jump_off", true, $"left the island at {_islandProofLeavePoint} with the island velocity {_islandProofLeaveVelocity} ({Horizontal(_islandProofLeaveVelocity):F2} m/s); island speed {pose.HorizontalSpeed:F2} m/s");
                _islandProofView = 4;
                _islandProofStep = 13;
                break;
            case 13:
                SaveSkyIslandProofScreenshot("4_the_jump.png");
                _islandProofView = 0;
                _cameraController.IsCameraLocked = false;
                _islandProofWaitStartMs = now;
                _islandProofStep = 14;
                break;
            case 14:
            {
                SVector3 at;
                bool inWater;
                lock (_heroInputLock) { at = _heroKinematicBody.Position; inWater = _heroKinematicBody.InFluid; }
                bool landed = (grounded || inWater) && !_heroIslandRide.Carried;
                if (now - _islandProofLastFallLogMs >= 1000 && !landed)
                {
                    _islandProofLastFallLogMs = now;
                    GD.Print($"[IslandProof] Falling: {(now - _islandProofLeaveMs) / 1000f:F1} s, at {at}, carried {_heroIslandRide.Carried}, on deck {_heroIslandRide.OnDeck}");
                }
                if (!landed && !late) break;
                float fall = (now - _islandProofLeaveMs) / 1000f;
                SVector3 moved = at - _islandProofLeavePoint;
                SVector2 carry = new(_islandProofLeaveVelocity.X, _islandProofLeaveVelocity.Z);
                float along = carry.LengthSquared() > 1e-6f ? SVector2.Dot(new SVector2(moved.X, moved.Z), SVector2.Normalize(carry)) : 0f;
                var below = _voxelWorld.GetVoxel((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y - 0.1f), (int)MathF.Floor(at.Z));
                IslandProofCheck("land", landed,
                    $"landed at {at} {(inWater ? "in water" : "on")} {below.Material} after {fall:F1} s (real time), fell {_islandProofLeavePoint.Y - at.Y:F1} m; moved {along:F1} m along the island course (island velocity x time {carry.Length() * fall:F1} m); no fall damage rule exists in the game");
                GD.Print($"[IslandProof] Status: {SkyIslandStatusLine()}");
                GD.Print($"[IslandProof] SUMMARY {_islandProofPassed} passed, {_islandProofFailed} failed.");
                _islandProofStep = done;
                SafeQuitAutomatedCapture("[IslandProof] Automated sailing island proof capture complete. Quitting.");
                break;
            }
        }
    }

    private void FailSkyIslandProof(string step, string reason)
    {
        IslandProofCheck(step, false, reason);
        GD.Print($"[IslandProof] Status: {SkyIslandStatusLine()}");
        GD.Print($"[IslandProof] SUMMARY {_islandProofPassed} passed, {_islandProofFailed} failed.");
        _islandProofStep = 30;
        _skyIslandProofThrottle = _skyIslandProofSteer = 0f;
        _skyIslandProofWalk = SVector2.Zero;
        SafeQuitAutomatedCapture("[IslandProof] Automated sailing island proof capture failed. Quitting.");
    }

    private void LogSkyIslandProofSpeed(ulong now)
    {
        if (now - _islandProofLastLogMs < IslandProofLogIntervalMs) return;
        _islandProofLastLogMs = now;
        SkyIslandPose p = _skyIslandLatestPose;
        GD.Print($"[IslandProof] t {(now - _islandProofSailStartMs) / 1000f:F0} s: speed {p.HorizontalSpeed:F2} m/s, terminal {p.TerminalSpeedMs:F2} m/s, heading {p.HeadingRad * 180f / MathF.PI:F0} deg, rudder {p.RudderRad * 180f / MathF.PI:F0} deg, sail {p.Sail01:F2}, distance {_islandProofDistance:F0} m, height {p.CenterOfMass.Y:F1} m (float {p.EquilibriumAltitudeM:F1}), Hero on deck {_heroIslandRide.OnDeck}, {p.Flags}, frames with obstacle contact {_islandProofBlockedFrames}");
    }

    /// <summary>Signed angle in degrees, wrapped to [-180, 180).</summary>
    private static float AngleDegrees(float radians)
    {
        float d = radians * 180f / MathF.PI;
        d %= 360f;
        if (d >= 180f) d -= 360f;
        if (d < -180f) d += 360f;
        return d;
    }

    private int CountReplicaMaterial(MaterialId material)
    {
        var body = _skyIslandReplica?.Body;
        if (body == null) return 0;
        int n = 0;
        for (int y = 0; y < body.SizeY; y++)
            for (int z = 0; z < body.SizeZ; z++)
                for (int x = 0; x < body.SizeX; x++)
                {
                    var v = body.GetVoxel(x, y, z);
                    if (v.IsSolid && v.Material == material) n++;
                }
        return n;
    }

    private SVector3 HeroIslandLocal()
    {
        SVector3 p;
        lock (_heroInputLock) p = _heroKinematicBody.Position;
        return _skyIslandReplica?.Body.WorldToLocal(p) ?? p;
    }

    /// <summary>Re-aims the proof camera each frame, so the view follows the moving island.</summary>
    private void AimSkyIslandProofView()
    {
        var replica = _skyIslandReplica;
        if (_islandProofView == 0 || replica == null || _skyIslandLatestPose.Tick == 0) return;
        MobileVoxelPlatform body = replica.Body;
        SkyIslandLayout l = replica.Layout;
        SVector3 com = body.CenterOfMassWorld;
        SVector3 forward = body.LocalDirectionToWorld(SVector3.UnitZ);
        SVector3 right = body.LocalDirectionToWorld(-SVector3.UnitX);
        SVector3 hero;
        lock (_heroInputLock) hero = _heroKinematicBody.Position;
        SVector3 eye, target;
        switch (_islandProofView)
        {
            case 1: // from the ground between the Hero and the island, looking up at it
            {
                SVector3 toHero = new(hero.X - com.X, 0f, hero.Z - com.Z);
                float d = toHero.Length();
                SVector3 dir = d > 1e-3f ? toHero / d : SVector3.UnitX;
                eye = com + (dir * MathF.Min(d, 45f));
                eye.Y = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z)) + 3f;
                target = com;
                break;
            }
            case 2: // on deck at the stern, looking forward over the deck, the mast and the sail to the horizon
                eye = body.LocalToWorld(new SVector3(l.HelmX + 0.5f, l.DeckY + CameraController.PlayerEyeHeight + 1f, 0.5f)) + (right * 2f);
                target = body.LocalToWorld(new SVector3(l.MastX + 0.5f, l.DeckY + 5f, l.SailZ + 25f));
                break;
            case 3: // the helm, from the side and above
                target = body.LocalToWorld(new SVector3(l.HelmX + 0.5f, l.HelmY + 0.5f, l.HelmZ + 0.5f));
                eye = target + (right * 4f) - (forward * 3f) + new SVector3(0f, 2.5f, 0f);
                break;
            default: // the jump: from beside the falling Hero, looking up at the island
                eye = hero + (right * 6f) + new SVector3(0f, -2f, 0f);
                target = com;
                break;
        }
        _cameraController.SetExplicitCameraView(new Vector3(eye.X, eye.Y, eye.Z), new Vector3(target.X, target.Y, target.Z));
    }

    private void SaveSkyIslandProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[IslandProof] No viewport image for {fileName}.");
            return;
        }

        string targetDir = ResolveProofOutputDirectory("60_sailing_island");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[IslandProof] Screenshot {targetFile}: {result}");
    }
}
