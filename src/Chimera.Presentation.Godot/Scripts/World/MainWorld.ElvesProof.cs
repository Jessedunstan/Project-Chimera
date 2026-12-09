using System;
using Godot;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the Elven canopy settlement: <c>--capture-elven-canopy-proof</c>. Teleports the Hero to the
/// grove of the active seed, takes two pictures at the start (foundation), waits until the elves complete all
/// growth works, and takes two pictures of the grown settlement. All camera points come from the settlement plan.
/// </summary>
public partial class MainWorld
{
    private const int ElvenProofStableFrames = 240;   // frames with a constant chunk count before the first shot
    private const int ElvenProofSettleFrames = 150;   // frames for mesh upload after a camera move
    private const ulong ElvenProofTimeoutMs = 30UL * 60_000UL; // wall-clock bound of the capture run
    private const ulong ElvenProofLogIntervalMs = 30_000UL;

    private bool _autoCaptureElvenCanopyProof;
    private int _elvenProofStep = -1;
    private int _elvenProofStableFrames;
    private int _elvenProofSettleFrames;
    private int _elvenProofLastLoadedChunks = -1;
    private ulong _elvenProofStartMs;
    private ulong _elvenProofLastLogMs;

    private void ProcessMainWorldElvenCanopyProofCapture()
    {
        const int done = 5;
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

        if (_elvenProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            TeleportHero(_elvenHeartTalanPos + new Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f));
            AimElvenProofView(wide: true);
            _elvenProofStep = 0;
            return;
        }

        // Steps 0 and 2 wait for the world; steps 1 and 3 only wait for the camera move to settle.
        if (_elvenProofStep == 0)
        {
            if (_pendingChunkLoadCount > 0 || _needsRemesh || !_elvenGroveAwake || _loadedChunkCount != _elvenProofLastLoadedChunks)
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
            if (_elvenGrowthJobsTotal == 0 || _elvenGrowthJobsDone < _elvenGrowthJobsTotal)
            {
                _elvenProofSettleFrames = 0;
                return;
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
                SafeQuitAutomatedCapture("[MainWorld] Automated Elven canopy proof capture complete. Quitting.");
                _elvenProofStep = done;
                return;
        }
        _elvenProofStep++;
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
