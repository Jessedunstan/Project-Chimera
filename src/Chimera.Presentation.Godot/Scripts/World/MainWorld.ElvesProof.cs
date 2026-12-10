using System;
using Godot;
using Chimera.Core.Physics;
using Chimera.Presentation.Godot.Camera;
using SVector2 = System.Numerics.Vector2;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the Elven canopy settlement: <c>--capture-elven-canopy-proof</c>. Teleports the Hero to the
/// grove of the active seed, takes two pictures at the start (foundation), waits until the elves complete all
/// growth works, and takes two pictures of the grown settlement. Then the Hero stands at the foot of the stair and
/// walks up by real physics (scripted steering, swept AABB steps), with pictures from below, on the way and from the
/// talan. Last, a picture of an elf that speaks. All camera points come from the settlement plan.
/// </summary>
public partial class MainWorld
{
    private const int ElvenProofStableFrames = 240;   // frames with a constant chunk count before the first shot
    private const int ElvenProofSettleFrames = 150;   // frames for mesh upload after a camera move
    private const ulong ElvenProofTimeoutMs = 45UL * 60_000UL; // wall-clock bound of the capture run
    private const ulong ElvenProofLogIntervalMs = 30_000UL;
    private const ulong ElvenProofQuietWaitCapMs = 120_000UL;      // wall-clock bound of the wait for a quiet world
    private const ulong ElvenProofGrowthWaitCapMs = 20UL * 60_000UL; // bound of the wait for all works once the stair is grown
    private const ulong ElvenProofSpeechWaitCapMs = 120_000UL;     // bound of the wait for an elf to speak
    private bool _elvenProofQuietCapLogged;
    private ulong _elvenProofSpeechWaitStartMs;

    private bool _autoCaptureElvenCanopyProof;
    private int _elvenProofStep = -1;
    private int _elvenProofStableFrames;
    private int _elvenProofSettleFrames;
    private int _elvenProofLastLoadedChunks = -1;
    private ulong _elvenProofStartMs;
    private ulong _elvenProofLastLogMs;

    private const float ElvenProofArriveRadius = 0.15f;  // metres from a step centre that count as on the step
    private const int ElvenProofSpeechFrames = 20;       // frames between the start of a speech and its picture
    private bool _elvenProofWalkingStair;
    private int _elvenProofStairCursor;
    private int _elvenProofStairFoot;
    private int _elvenProofWalkFrames;
    private bool _elvenProofMidWalkShot;
    private int _elvenProofSpeechCount;
    private int _elvenProofSpeechFrame;
    private int _elvenProofSpeechElf = -1;

    private void ProcessMainWorldElvenCanopyProofCapture()
    {
        const int done = 8;
        if (_cameraController == null || _elvenProofStep >= done) return;
        if (_elvenProofStartMs == 0) _elvenProofStartMs = Time.GetTicksMsec();
        ulong elapsedMs = Time.GetTicksMsec() - _elvenProofStartMs;

        if (_elvenSettlement == null || elapsedMs > ElvenProofTimeoutMs)
        {
            GD.PrintErr(_elvenSettlement == null
                ? "[MainWorld] Elven canopy proof: this seed has no grove in range."
                : $"[MainWorld] Elven canopy proof timed out at step {_elvenProofStep}: {_elvenGrowthJobsDone}/{_elvenGrowthJobsTotal} works grown.");
            _elvenProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Automated Elven canopy proof capture stopped. Quitting.");
            return;
        }

        if (elapsedMs - _elvenProofLastLogMs >= ElvenProofLogIntervalMs)
        {
            _elvenProofLastLogMs = elapsedMs;
            GD.Print($"[MainWorld] Elven canopy proof {elapsedMs / 1000UL} s, step {_elvenProofStep}: {_elvenHudStatus}");
        }

        if (_elvenProofStep >= 4)
        {
            ProcessElvenStairAndSpeechProof();
            return;
        }

        if (_elvenProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            GD.Print($"[MainWorld] Compass at the start, before the teleport:{ElvenGroveCompassText(_cameraController.HeroPosition)}");
            TeleportHero(_elvenHeartTalanPos + new Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f));
            AimElvenProofView(wide: true);
            _elvenProofStep = 0;
            return;
        }

        // Steps 0 and 2 wait for the world; steps 1 and 3 only wait for the camera move to settle.
        if (_elvenProofStep == 0)
        {
            // The world streamer and the growth of the elves can keep the world busy for a long time. After the cap,
            // the first picture waits only for the awake grove.
            bool busy = elapsedMs < ElvenProofQuietWaitCapMs &&
                        (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _elvenProofLastLoadedChunks);
            if (!busy && !_elvenProofQuietCapLogged && elapsedMs >= ElvenProofQuietWaitCapMs)
            {
                _elvenProofQuietCapLogged = true;
                GD.Print($"[MainWorld] Elven canopy proof: the world is still busy after {ElvenProofQuietWaitCapMs / 1000UL} s " +
                         $"(pending chunks {_pendingChunkLoadCount}, remesh {_needsRemesh}). The first picture does not wait for a quiet world.");
            }
            if (busy || !_elvenGroveAwake)
            {
                _elvenProofLastLoadedChunks = _loadedChunkCount;
                _elvenProofStableFrames = 0;
                _elvenProofSettleFrames = 0;
                return;
            }
            if (++_elvenProofStableFrames < ElvenProofStableFrames) return;
        }
        else if (_elvenProofStep == 2)
        {
            bool stairGrown = _elvenSettlement.StairJob >= 0 && _elvenSettlement.Jobs[_elvenSettlement.StairJob].IsDone;
            bool allGrown = _elvenGrowthJobsTotal > 0 && _elvenGrowthJobsDone >= _elvenGrowthJobsTotal;
            if (!allGrown && !(stairGrown && elapsedMs >= ElvenProofGrowthWaitCapMs))
            {
                _elvenProofSettleFrames = 0;
                return;
            }
            if (!allGrown && _elvenProofSettleFrames == 0)
            {
                GD.Print($"[MainWorld] Elven canopy proof: {_elvenGrowthJobsDone}/{_elvenGrowthJobsTotal} works after {elapsedMs / 1000UL} s. The stair is grown; the proof goes on without the rest.");
            }
        }
        if (++_elvenProofSettleFrames < ElvenProofSettleFrames) return;
        _elvenProofSettleFrames = 0;

        switch (_elvenProofStep)
        {
            case 0:
                SaveElvenProofScreenshot("1_grove_at_the_start.png");
                AimElvenProofView(wide: false);
                break;
            case 1:
                SaveElvenProofScreenshot("2_elves_on_the_heart_talan.png");
                AimElvenProofView(wide: true);
                break;
            case 2:
                SaveElvenProofScreenshot("3_grove_fully_grown.png");
                AimElvenProofView(wide: false);
                break;
            case 3:
                SaveElvenProofScreenshot("4_elves_in_the_grown_grove.png");
                StartElvenStairProof();
                break;
        }
        _elvenProofStep++;
    }

    /// <summary>Main thread: the stair part of the proof (steps 4 to 7). Returns true when it handled the frame.</summary>
    private bool ProcessElvenStairAndSpeechProof()
    {
        var settlement = _elvenSettlement!;
        switch (_elvenProofStep)
        {
            case 4:
                if (++_elvenProofSettleFrames < ElvenProofSettleFrames) return true;
                _elvenProofSettleFrames = 0;
                SaveElvenProofScreenshot("5_stair_from_below.png");
                _cameraController.Mode = CameraMode.HeroFirstPerson;
                _elvenProofWalkingStair = true;
                _elvenProofStep = 5;
                return true;

            case 5:
            {
                var feet = _heroKinematicBody.Position;
                var next = settlement.GetStairStep(Math.Min(_elvenProofStairCursor, settlement.StairStepCount - 1));
                var eye = new Vector3(feet.X, feet.Y + CameraController.PlayerEyeHeight, feet.Z);
                var look = new Vector3(next.X + 0.5f, next.Y + 1.0f + CameraController.PlayerEyeHeight * 0.5f, next.Z + 0.5f);
                if (eye.DistanceSquaredTo(look) > 0.25f) _cameraController.SetExplicitCameraView(eye, look);

                _elvenProofWalkFrames++;
                if (_elvenProofWalkFrames % 60 == 0)
                {
                    GD.Print($"[MainWorld] Elven stair walk: frame {_elvenProofWalkFrames}, next step {_elvenProofStairCursor}/{settlement.StairStepCount}, feet ({feet.X:F2}, {feet.Y:F2}, {feet.Z:F2}), grounded {_heroKinematicBody.IsGrounded}.");
                }

                if (!_elvenProofMidWalkShot && _elvenProofStairCursor >= (_elvenProofStairFoot + settlement.StairStepCount) / 2)
                {
                    _elvenProofMidWalkShot = true;
                    SaveElvenProofScreenshot("6_climbing_the_stair.png");
                }

                var top = settlement.GetStairStep(settlement.StairStepCount - 1);
                bool atTop = _elvenProofStairCursor >= settlement.StairStepCount - 1 && _heroKinematicBody.IsGrounded &&
                             MathF.Abs(feet.X - (top.X + 0.5f)) <= ElvenProofArriveRadius && MathF.Abs(feet.Z - (top.Z + 0.5f)) <= ElvenProofArriveRadius;
                bool timedOut = _elvenProofWalkFrames > (settlement.StairStepCount - _elvenProofStairFoot) * 120; // two seconds per step at 60 fps
                if (!atTop && !timedOut) return true;

                _elvenProofWalkingStair = false;
                int floorY = settlement.GetTalanFloorY(settlement.HeartTreeIndex, 0);
                bool onTalanLevel = MathF.Abs(feet.Y - (floorY + 1)) < 0.05f;
                GD.Print($"[MainWorld] Elven stair walk {(atTop && onTalanLevel ? "PASSED" : "FAILED")}: from step {_elvenProofStairFoot} to step {_elvenProofStairCursor} of {settlement.StairStepCount} in {_elvenProofWalkFrames} frames. " +
                         $"Feet ({feet.X:F2}, {feet.Y:F2}, {feet.Z:F2}); talan floor top at {floorY + 1}.");
                AimElvenStairView(fromTalan: true);
                _elvenProofStep = 6;
                return true;
            }

            case 6:
                if (++_elvenProofSettleFrames < ElvenProofSettleFrames) return true;
                _elvenProofSettleFrames = 0;
                SaveElvenProofScreenshot("7_stair_from_the_talan.png");
                {
                    // Back to the eyes of the Hero on the top step, toward the trunk: the elves speak to this listener.
                    var heart = settlement.GetTree(settlement.HeartTreeIndex);
                    Vector3 heroEye = _cameraController.HeroPosition + new Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f);
                    _cameraController.SetExplicitCameraView(heroEye, new Vector3(heart.OriginX + 0.5f, heroEye.Y, heart.OriginZ + 0.5f));
                }
                _elvenProofSpeechCount = _elvenSpeechShown;
                _elvenProofStep = 7;
                return true;

            case 7:
                if (_elvenProofSpeechElf < 0)
                {
                    // Wait for the next line that an elf says to the Hero, then look at that elf.
                    if (_elvenProofSpeechWaitStartMs == 0) _elvenProofSpeechWaitStartMs = Time.GetTicksMsec();
                    if (_elvenSpeechShown == _elvenProofSpeechCount)
                    {
                        if (Time.GetTicksMsec() - _elvenProofSpeechWaitStartMs < ElvenProofSpeechWaitCapMs) return true;
                        GD.Print($"[MainWorld] Elven speech: no elf came within the speech range of the Hero in {ElvenProofSpeechWaitCapMs / 1000UL} s. No speech picture.");
                        GD.Print($"[MainWorld] Elven canopy proof end: {_elvenHudStatus}");
                        SafeQuitAutomatedCapture("[MainWorld] Automated Elven canopy proof capture complete (without speech). Quitting.");
                        _elvenProofStep = 8;
                        return true;
                    }
                    _elvenProofSpeechElf = _elvenLastSpeechElf;
                    var elf = _elfRenderBuffers[_elfRenderFrontIndex][_elvenProofSpeechElf].Position;
                    var elfPos = new Vector3(elf.X, elf.Y, elf.Z);
                    Vector3 toHero = _cameraController.HeroPosition - elfPos;
                    toHero.Y = 0.0f;
                    toHero = toHero.LengthSquared() > 0.01f ? toHero.Normalized() : Vector3.Right;
                    _cameraController.SetExplicitCameraView(elfPos + (toHero * 3.5f) + new Vector3(0.0f, 1.6f, 0.0f), elfPos + new Vector3(0.0f, 2.0f, 0.0f));
                    return true;
                }

                if (++_elvenProofSpeechFrame < ElvenProofSpeechFrames) return true;
                SaveElvenProofScreenshot("8_elf_speaks.png");
                GD.Print($"[MainWorld] Elven speech in the picture: {_elvenLastSpeech}");
                GD.Print($"[MainWorld] Elven canopy proof end: {_elvenHudStatus}");
                SafeQuitAutomatedCapture("[MainWorld] Automated Elven canopy proof capture complete. Quitting.");
                _elvenProofStep = 8;
                return true;
        }

        return false;
    }

    /// <summary>Puts the Hero on the lowest stair cell that is free to walk (not buried in the ground) and aims from below.</summary>
    private void StartElvenStairProof()
    {
        var settlement = _elvenSettlement!;
        int foot = 0;
        for (int i = 0; i < settlement.StairStepCount; i++)
        {
            var step = settlement.GetStairStep(i);
            bool free = _voxelWorld.GetVoxel(step.X, step.Y, step.Z).IsSolid;
            for (int h = 1; h <= settlement.StairClearanceVoxels && free; h++)
            {
                free = !_voxelWorld.GetVoxel(step.X, step.Y + h, step.Z).IsSolid;
            }
            if (free)
            {
                foot = i;
                break;
            }
        }

        _elvenProofStairFoot = foot;
        _elvenProofStairCursor = foot;
        var footCell = settlement.GetStairStep(foot);
        var heart = settlement.GetTree(settlement.HeartTreeIndex);
        GD.Print($"[MainWorld] Elven stair: {settlement.StairStepCount} cells, job {(settlement.Jobs[settlement.StairJob].IsDone ? "grown" : "not grown")}, " +
                 $"tree base y {heart.SurfaceY}, foot = step {foot} at ({footCell.X}, {footCell.Y}, {footCell.Z}), {settlement.StairConflicts} conflicts.");
        TeleportHero(new Vector3(footCell.X + 0.5f, footCell.Y + 1.0f, footCell.Z + 0.5f));
        AimElvenStairView(fromTalan: false);
    }

    /// <summary>From below: from the ground out from the stair foot, up at the trunk. From the talan: down along the stair.</summary>
    private void AimElvenStairView(bool fromTalan)
    {
        var settlement = _elvenSettlement!;
        var heart = settlement.GetTree(settlement.HeartTreeIndex);
        var axis = new Vector3(heart.OriginX + 0.5f, heart.SurfaceY, heart.OriginZ + 0.5f);
        int talanTop = settlement.GetTalanFloorY(settlement.HeartTreeIndex, 0) + 1;
        var foot = settlement.GetStairStep(_elvenProofStairFoot);
        var top = settlement.GetStairStep(settlement.StairStepCount - 1);
        var middle = settlement.GetStairStep((_elvenProofStairFoot + settlement.StairStepCount) / 2);

        Vector3 eye;
        Vector3 target;
        if (fromTalan)
        {
            Vector3 outward = new Vector3(top.X + 0.5f, 0.0f, top.Z + 0.5f) - new Vector3(axis.X, 0.0f, axis.Z);
            outward = outward.Normalized();
            eye = new Vector3(top.X + 0.5f, talanTop + 4.0f, top.Z + 0.5f) + (outward * 3.0f);
            target = new Vector3(middle.X + 0.5f, middle.Y + 1.0f, middle.Z + 0.5f);
        }
        else
        {
            Vector3 outward = new Vector3(foot.X + 0.5f, 0.0f, foot.Z + 0.5f) - new Vector3(axis.X, 0.0f, axis.Z);
            outward = outward.Normalized();
            eye = new Vector3(foot.X + 0.5f, foot.Y + 1.0f + CameraController.PlayerEyeHeight, foot.Z + 0.5f) + (outward * 14.0f);
            target = new Vector3(axis.X, heart.SurfaceY + ((talanTop - heart.SurfaceY) * 0.55f), axis.Z);
        }

        _cameraController.SetExplicitCameraView(eye, target);
        GD.Print($"[MainWorld] Elven stair proof view ({(fromTalan ? "from the talan" : "from below")}): eye {eye} -> target {target}.");
    }

    /// <summary>Hero physics (main thread): while the proof walks the stair, steering replaces the keys. Physics stay real.</summary>
    private KinematicInput ElvenProofStairIntent(KinematicInput playerIntent)
    {
        if (!_elvenProofWalkingStair || _elvenSettlement == null) return playerIntent;
        SVector2 direction = _elvenSettlement.SteerAlongStair(_heroKinematicBody.Position, ref _elvenProofStairCursor, ElvenProofArriveRadius);
        return new KinematicInput(direction, jump: false);
    }

    /// <summary>Wide: the whole grove from the side. Close: the heart talan from above.</summary>
    private void AimElvenProofView(bool wide)
    {
        var settlement = _elvenSettlement!;
        var heart = settlement.GetTree(settlement.HeartTreeIndex);
        var heartBase = new Vector3(heart.OriginX, heart.SurfaceY, heart.OriginZ);

        // Grove axis: from the heart tree to the tree farthest from it (east, if the grove has one tree).
        Vector3 farBase = heartBase;
        for (int t = 0; t < settlement.TreeCount; t++)
        {
            var tree = settlement.GetTree(t);
            var treeBase = new Vector3(tree.OriginX, tree.SurfaceY, tree.OriginZ);
            if (treeBase.DistanceSquaredTo(heartBase) > farBase.DistanceSquaredTo(heartBase)) farBase = treeBase;
        }
        Vector3 axis = farBase - heartBase;
        axis.Y = 0.0f;
        axis = axis.LengthSquared() > 0.0f ? axis.Normalized() : Vector3.Right;
        var side = new Vector3(-axis.Z, 0.0f, axis.X);
        Vector3 middle = (heartBase + farBase) * 0.5f;

        Vector3 eye;
        Vector3 target;
        if (wide)
        {
            // Far enough to the side to see the full height of the trees.
            target = new Vector3(middle.X, _elvenHeartTalanPos.Y, middle.Z);
            eye = target + (side * heart.Height);
        }
        else
        {
            float talanRadius = new Vector2(_elvenHeartTalanPos.X - heartBase.X, _elvenHeartTalanPos.Z - heartBase.Z).Length();
            // Eye level of a person on the talan, from the side, below the leaf tier.
            var eyeLevel = new Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f);
            target = _elvenHeartTalanPos + (eyeLevel * 0.5f);
            eye = _elvenHeartTalanPos + (side * talanRadius * 3.0f) + eyeLevel;
        }

        _cameraController.SetExplicitCameraView(eye, target);
        GD.Print($"[MainWorld] Elven canopy proof view ({(wide ? "wide" : "close")}): eye {eye} -> target {target}.");
    }

    private void SaveElvenProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[MainWorld] Elven canopy proof: no viewport image for {fileName}.");
            return;
        }

        string targetDir = ResolveProofOutputDirectory("47_elven_canopy_settlement");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[MainWorld] Elven canopy proof screenshot {targetFile}: {result} | {_elvenHudStatus}");
    }
}
