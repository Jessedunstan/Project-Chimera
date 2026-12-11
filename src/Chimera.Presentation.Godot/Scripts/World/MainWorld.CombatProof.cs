using Godot;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for anatomical combat damage: <c>--capture-combat-proof</c>. Shows the Hero rig from outside, lets the first Forgotten Beast strike (the /beast strike path) until the Hero rig loses a limb or the
/// Hero is dead, and takes a picture before and after. One more strike wounds the torso. The capture shows the /wounds list before and
/// after a /bandage (the bleed rate goes to 0) and after some seconds of healing (the torso health rises). Then the beast strikes until the
/// Hero is dead, and the capture shows the dead Hero lying on the ground and the Hero after the respawn at the shelter, standing.
/// </summary>
public partial class MainWorld
{
    private const int CombatProofStableFrames = 240; // frames with a constant chunk count before the first shot
    private const int CombatProofSettleFrames = 45;  // drawn frames between two strikes, and before a shot
    private const int CombatProofDeathShotFrames = 3; // drawn frames for the renderer to show the lost limbs of the dead Hero
    private const float CombatProofViewDistanceInEyeHeights = 1.8f; // camera distance for a full-body view
    private const ulong CombatProofHealingWaitMsec = 15000; // wall time of healing between two wound lists
    private const ulong CombatProofMaxTerrainWaitMsec = 120000; // wall time limit for the full chunk queue (far prewarm chunks are not in the view)

    private bool _autoCaptureCombatProof;
    private int _combatProofStep = -1;
    private int _combatProofStableFrames;
    private int _combatProofNextDrawnFrame; // the next step waits for this drawn frame (a hidden window draws no frames)
    private int _combatProofLastLoadedChunks = -1;
    private int _combatProofStrikes;
    private int _combatProofRespawnWaitSteps;
    private ulong _combatProofHealingStartMsec;
    private ulong _combatProofStartMsec;
    private float _combatProofTorsoHealthAtBandage;
    private float _combatProofBloodAtBandage;

    private void ProcessMainWorldCombatProofCapture()
    {
        const int done = 14;
        if (_cameraController == null || _combatProofStep >= done) return;

        // The Hero rig shows only in the Commander view. The proof uses the Hero view (no slice, no build dock)
        // and shows the rig for the picture.
        _cameraController.HeroAvatar.Visible = true;
        _cameraController.HeroRig.Visible = true;

        if (_combatProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            AimCombatProofView();
            _combatProofStartMsec = Time.GetTicksMsec();
            _combatProofStep = 0;
            return;
        }

        if (_combatProofStep == 0)
        {
            bool terrainWaitOver = Time.GetTicksMsec() - _combatProofStartMsec > CombatProofMaxTerrainWaitMsec;
            if (!terrainWaitOver && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _combatProofLastLoadedChunks))
            {
                _combatProofLastLoadedChunks = _loadedChunkCount;
                _combatProofStableFrames = 0;
                return;
            }
            if (++_combatProofStableFrames < CombatProofStableFrames) return;
            if (_combatProofStableFrames == CombatProofStableFrames)
            {
                if (terrainWaitOver) GD.Print($"[MainWorld] Combat proof: the chunk queue did not settle in {CombatProofMaxTerrainWaitMsec / 1000} s ({_loadedChunkCount} loaded, {_pendingChunkLoadCount} pending). The capture continues.");
                AimCombatProofView(); // the terrain is loaded now: find the open side again
            }
        }
        if (_combatProofStep == 10 && HeroHealthView().IsDead)
        {
            // Each frame: the shot of the dead Hero must be before the respawn, also at a low frame rate.
            AimCombatProofSideView();
            _combatProofNextDrawnFrame = Engine.GetFramesDrawn() + CombatProofDeathShotFrames;
            _combatProofStep = 11;
            return;
        }
        if (Engine.GetFramesDrawn() < _combatProofNextDrawnFrame) return;
        _combatProofNextDrawnFrame = Engine.GetFramesDrawn() + CombatProofSettleFrames;
        HideCombatProofWorldLabels();

        switch (_combatProofStep)
        {
            case 0:
                SaveCombatProofScreenshot("1_hero_before_the_strike.png");
                _combatProofStep = 1;
                break;
            case 1:
                if (_combatProofStrikes > 0) GD.Print($"[MainWorld] Combat proof strike {_combatProofStrikes}: {_lastMiningFeedback}");
                if (_heroRigLimbsLost > 0 || HeroHealthView().IsDead || _activeBeastCount == 0 || _combatProofStrikes >= MaxCommandedStrikes)
                {
                    _combatProofStep = 2;
                    break;
                }
                _combatProofStrikes++;
                HandleBeastStrikeCommand(new[] { "/beast", "strike", "1", FindSeedOfAnArmStrike().ToString(), "pinned" }); // pinned: full energy, the arm is severed
                break;
            case 2:
                // One strike on the torso: the trunk cannot be severed, so this wound can heal.
                if (!HeroHealthView().IsDead && _activeBeastCount > 0)
                {
                    _combatProofStrikes++;
                    HandleBeastStrikeCommand(new[] { "/beast", "strike", "1", FindSeedOfAStrikeOn(Chimera.Core.Micro.Anatomy.PawnBodyPartIndex.Torso).ToString() });
                }
                _combatProofStep = 3;
                break;
            case 3:
                if (_combatProofStrikes > 0) GD.Print($"[MainWorld] Combat proof strike {_combatProofStrikes}: {_lastMiningFeedback}");
                SaveCombatProofScreenshot("2_hero_after_the_strike.png");
                GD.Print($"[MainWorld] Combat proof: {_combatProofStrikes} strikes, rig limbs lost {_heroRigLimbsLost}, Hero dead {HeroHealthView().IsDead}, health {HeroHealthView().GetOverallHealthFraction():P0}.");
                _combatProofStep = 4;
                break;
            case 4:
                ShowCombatProofWoundList("before the bandage"); // the next drawn frames show the list
                _combatProofStep = 5;
                break;
            case 5:
                SaveCombatProofScreenshot("2a_wounds_before_the_bandage.png");
                HandleChatCommand("/bandage");
                _combatProofStep = 6;
                break;
            case 6:
                ShowCombatProofWoundList("after the bandage");
                _combatProofTorsoHealthAtBandage = HeroHealthView().GetPartEfficiency(Chimera.Core.Micro.Anatomy.PawnBodyPartIndex.Torso);
                _combatProofBloodAtBandage = 1.0f - HeroHealthView().BloodLoss;
                _combatProofHealingStartMsec = Time.GetTicksMsec();
                _combatProofStep = 7;
                break;
            case 7:
                SaveCombatProofScreenshot("2b_wounds_after_the_bandage.png");
                _combatProofStep = 8;
                break;
            case 8:
                if (!HeroHealthView().IsDead && Time.GetTicksMsec() - _combatProofHealingStartMsec < CombatProofHealingWaitMsec) break;
                ShowCombatProofWoundList("after healing");
                GD.Print($"[MainWorld] Combat proof healing over {(Time.GetTicksMsec() - _combatProofHealingStartMsec) / 1000.0f:F1} s: torso health {_combatProofTorsoHealthAtBandage:P1} -> {HeroHealthView().GetPartEfficiency(Chimera.Core.Micro.Anatomy.PawnBodyPartIndex.Torso):P1}, blood {_combatProofBloodAtBandage:P1} -> {1.0f - HeroHealthView().BloodLoss:P1}, bleed rate {_heroCombatAnatomy.ActiveBleedMlPerTick * 60f:F1} ml/s.");
                _combatProofStep = 9;
                break;
            case 9:
                SaveCombatProofScreenshot("2c_wounds_after_healing.png");
                _commandChat.Visible = false;
                _combatProofStep = 10;
                break;
            case 10:
                if (_activeBeastCount == 0 || _combatProofStrikes >= MaxCommandedStrikes * MaxCommandedStrikes)
                {
                    GD.PrintErr($"[MainWorld] Combat proof: the Hero is not dead after {_combatProofStrikes} strikes.");
                    _combatProofStep = done;
                    SafeQuitAutomatedCapture("[MainWorld] Automated combat proof capture failed. Quitting.");
                    break;
                }
                _combatProofStrikes += MaxCommandedStrikes;
                HandleBeastStrikeCommand(new[] { "/beast", "strike", MaxCommandedStrikes.ToString() });
                break;
            case 11:
                SaveCombatProofScreenshot("3_hero_dead.png");
                GD.Print($"[MainWorld] Combat proof: Hero dead {HeroHealthView().IsDead} at {_cameraController.HeroPosition}, rig limbs lost {_heroRigLimbsLost}, rig lying {_cameraController.HeroRig.IsLyingDead} (rig pitch {Mathf.RadToDeg(_cameraController.HeroRig.Rotation.X):F0} deg), respawn delay {_combatSettings.RespawnDelaySeconds:F0} s, {Engine.GetFramesPerSecond():F0} frames/s.");
                _combatProofStep = 12;
                break;
            case 12:
                if (HeroHealthView().IsDead || _heroRespawnPending)
                {
                    // The fate of the Hero holds a mortal wound: this proof lets go when the Forge speaks, so the old respawn follows.
                    if (ReadFateView().State == Chimera.Core.Micro.Fantasy.HeroFateState.Encounter) HandleChatCommand("/fate rest");
                    if (++_combatProofRespawnWaitSteps > MaxCommandedStrikes)
                    {
                        GD.PrintErr("[MainWorld] Combat proof: the Hero did not respawn.");
                        _combatProofStep = done;
                        SafeQuitAutomatedCapture("[MainWorld] Automated combat proof capture failed. Quitting.");
                    }
                    break;
                }
                AimCombatProofView(); // the Hero is at the shelter now
                _combatProofStep = 13;
                break;
            case 13:
                SaveCombatProofScreenshot("4_hero_respawned_at_the_shelter.png");
                GD.Print($"[MainWorld] Combat proof respawn: Hero at {_cameraController.HeroPosition}, {_cameraController.HeroPosition.DistanceTo(_shelterCenterPos):F1} m from the shelter centre, health {HeroHealthView().GetOverallHealthFraction():P0}, rig limbs lost {_heroRigLimbsLost}, dead {HeroHealthView().IsDead}, rig lying {_cameraController.HeroRig.IsLyingDead} (rig pitch {Mathf.RadToDeg(_cameraController.HeroRig.Rotation.X):F0} deg).");
                _combatProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated combat proof capture complete. Quitting.");
                break;
        }
    }

    /// <summary>The first strike seed that hits an arm of the Hero (the same search as a player can do with /beast strike 1 seed).</summary>
    private long FindSeedOfAnArmStrike()
    {
        for (long seed = 0; seed < MaxCommandedStrikes * MaxCommandedStrikes; seed++)
        {
            var zone = Chimera.Core.Macro.Anatomy.AnatomicalCombatResolver.SelectStrikeZone((ulong)seed, HeroHealthView());
            if (zone is Chimera.Core.Micro.Anatomy.PawnBodyPartIndex.LeftArm or Chimera.Core.Micro.Anatomy.PawnBodyPartIndex.RightArm) return seed;
        }
        return 0;
    }

    /// <summary>Hides the 3D text labels of other systems (thought bubbles, banners) for the proof pictures. Capture only.</summary>
    private void HideCombatProofWorldLabels()
    {
        foreach (Node node in GetTree().Root.FindChildren("*", "Label3D", true, false))
        {
            if (node is Label3D label) label.Visible = false;
        }
    }

    /// <summary>Puts the camera at the side of the lying Hero rig, so that the full length of the body shows.</summary>
    private void AimCombatProofSideView()
    {
        var rig = _cameraController.HeroRig;
        Basis basis = rig.GlobalTransform.Basis;
        // The body axis: the rig Y axis when the rig lies already, else the axis that the death pose turns it to (-Z).
        Vector3 bodyAxis = (Mathf.Abs(basis.Y.Normalized().Y) < 0.5f ? basis.Y : -basis.Z).Normalized();
        Vector3 bodyCentre = rig.GlobalPosition + (bodyAxis * CameraController.PlayerEyeHeight * 0.5f);
        Vector3 side = basis.X.Normalized();
        float distance = CameraController.PlayerEyeHeight * CombatProofViewDistanceInEyeHeights;
        var lift = new Vector3(0.0f, CameraController.PlayerEyeHeight * 0.6f, 0.0f);
        Vector3 eye = bodyCentre + (side * distance) + lift;
        if (_voxelWorld != null && !_voxelWorld.GetVoxel(Mathf.FloorToInt(eye.X), Mathf.FloorToInt(eye.Y), Mathf.FloorToInt(eye.Z)).IsAir)
        {
            eye = bodyCentre - (side * distance) + lift; // the other side has free air
        }
        _cameraController.SetExplicitCameraView(eye, bodyCentre);
        GD.Print($"[MainWorld] Combat proof side view: eye {eye}, body centre {bodyCentre}, first-person dead view {_cameraController.IsHeroDeadView}.");
    }

    /// <summary>The first strike seed that hits the given body part of the Hero.</summary>
    private long FindSeedOfAStrikeOn(Chimera.Core.Micro.Anatomy.PawnBodyPartIndex part)
    {
        for (long seed = 0; seed < MaxCommandedStrikes * MaxCommandedStrikes; seed++)
        {
            if (Chimera.Core.Macro.Anatomy.AnatomicalCombatResolver.SelectStrikeZone((ulong)seed, HeroHealthView()) == part) return seed;
        }
        return 0;
    }

    /// <summary>Shows the Command Chat with the /wounds list for the next picture, and prints the list into the log.</summary>
    private void ShowCombatProofWoundList(string moment)
    {
        _commandChat.Visible = true;
        _commandChat.ClearLog(); // the log shows its first lines: start with an empty log so the list is in the picture
        HandleChatCommand("/wounds");
        GD.Print($"[MainWorld] Combat proof wounds {moment}: {BuildHeroWoundReport().Replace("\n", " | ")}");
    }

    /// <summary>Puts the camera in front of the Hero, on the side with the most free air (from the real voxels).</summary>
    private void AimCombatProofView()
    {
        Vector3 feet = _cameraController.HeroPosition;
        float distance = CameraController.PlayerEyeHeight * CombatProofViewDistanceInEyeHeights;
        var eyeOffset = new Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f);

        const int compassDirections = 8;
        Vector3 bestDir = Vector3.Back;
        float bestFree = -1.0f;
        for (int d = 0; d < compassDirections; d++)
        {
            float angle = d * Mathf.Tau / compassDirections;
            var dir = new Vector3(Mathf.Sin(angle), 0.0f, Mathf.Cos(angle));
            float free = 0.0f;
            while (free < distance)
            {
                Vector3 p = feet + eyeOffset + (dir * (free + 1.0f));
                if (_voxelWorld == null || !_voxelWorld.GetVoxel(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z)).IsAir) break;
                free += 1.0f;
            }
            if (free > bestFree)
            {
                bestFree = free;
                bestDir = dir;
            }
        }

        Vector3 eye = feet + eyeOffset + (bestDir * Mathf.Max(bestFree, 1.0f));
        _cameraController.SetExplicitCameraView(eye, feet + (eyeOffset * 0.6f));
        GD.Print($"[MainWorld] Combat proof view: eye {eye}, free air {bestFree:F0} m.");
    }

    private void SaveCombatProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[MainWorld] Combat proof: no viewport image for {fileName}.");
            return;
        }

        string targetDir = ResolveProofOutputDirectory("48_anatomical_combat");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[MainWorld] Combat proof screenshot {targetFile}: {result}");
    }
}
