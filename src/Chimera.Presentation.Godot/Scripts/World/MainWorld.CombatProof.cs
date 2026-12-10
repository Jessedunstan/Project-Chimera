using Godot;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for anatomical combat damage: <c>--capture-combat-proof</c>. Shows the Hero rig from outside, lets the first Forgotten Beast strike (the /beast strike path) until the Hero rig loses a limb or the
/// Hero is dead, and takes a picture before and after. Then the beast strikes until the Hero is dead, and the capture shows the dead Hero
/// and the Hero after the respawn at the shelter.
/// </summary>
public partial class MainWorld
{
    private const int CombatProofStableFrames = 240; // frames with a constant chunk count before the first shot
    private const int CombatProofSettleFrames = 45;  // drawn frames between two strikes, and before a shot
    private const int CombatProofDeathShotFrames = 3; // drawn frames for the renderer to show the lost limbs of the dead Hero
    private const float CombatProofViewDistanceInEyeHeights = 1.8f; // camera distance for a full-body view

    private bool _autoCaptureCombatProof;
    private int _combatProofStep = -1;
    private int _combatProofStableFrames;
    private int _combatProofNextDrawnFrame; // the next step waits for this drawn frame (a hidden window draws no frames)
    private int _combatProofLastLoadedChunks = -1;
    private int _combatProofStrikes;
    private int _combatProofRespawnWaitSteps;

    private void ProcessMainWorldCombatProofCapture()
    {
        const int done = 7;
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
            _combatProofStep = 0;
            return;
        }

        if (_combatProofStep == 0)
        {
            if (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _combatProofLastLoadedChunks)
            {
                _combatProofLastLoadedChunks = _loadedChunkCount;
                _combatProofStableFrames = 0;
                return;
            }
            if (++_combatProofStableFrames < CombatProofStableFrames) return;
            if (_combatProofStableFrames == CombatProofStableFrames) AimCombatProofView(); // the terrain is loaded now: find the open side again
        }
        if (_combatProofStep == 3 && _heroHealth.IsDead)
        {
            // Each frame: the shot of the dead Hero must be before the respawn, also at a low frame rate.
            _combatProofNextDrawnFrame = Engine.GetFramesDrawn() + CombatProofDeathShotFrames;
            _combatProofStep = 4;
            return;
        }
        if (Engine.GetFramesDrawn() < _combatProofNextDrawnFrame) return;
        _combatProofNextDrawnFrame = Engine.GetFramesDrawn() + CombatProofSettleFrames;

        switch (_combatProofStep)
        {
            case 0:
                SaveCombatProofScreenshot("1_hero_before_the_strike.png");
                _combatProofStep = 1;
                break;
            case 1:
                if (_combatProofStrikes > 0) GD.Print($"[MainWorld] Combat proof strike {_combatProofStrikes}: {_lastMiningFeedback}");
                if (_heroRigLimbsLost > 0 || _heroHealth.IsDead || _activeBeastCount == 0 || _combatProofStrikes >= MaxCommandedStrikes)
                {
                    _combatProofStep = 2;
                    break;
                }
                _combatProofStrikes++;
                HandleBeastStrikeCommand(new[] { "/beast", "strike", "1", FindSeedOfAnArmStrike().ToString() });
                break;
            case 2:
                SaveCombatProofScreenshot("2_hero_after_the_strike.png");
                GD.Print($"[MainWorld] Combat proof: {_combatProofStrikes} strikes, rig limbs lost {_heroRigLimbsLost}, Hero dead {_heroHealth.IsDead}, health {_heroHealth.GetOverallHealthFraction():P0}.");
                _combatProofStep = 3;
                break;
            case 3:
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
            case 4:
                SaveCombatProofScreenshot("3_hero_dead.png");
                GD.Print($"[MainWorld] Combat proof: Hero dead {_heroHealth.IsDead} at {_cameraController.HeroPosition}, rig limbs lost {_heroRigLimbsLost}, respawn delay {_combatSettings.RespawnDelaySeconds:F0} s, {Engine.GetFramesPerSecond():F0} frames/s.");
                _combatProofStep = 5;
                break;
            case 5:
                if (_heroHealth.IsDead || _heroRespawnPending)
                {
                    if (++_combatProofRespawnWaitSteps > MaxCommandedStrikes)
                    {
                        GD.PrintErr("[MainWorld] Combat proof: the Hero did not respawn.");
                        _combatProofStep = done;
                        SafeQuitAutomatedCapture("[MainWorld] Automated combat proof capture failed. Quitting.");
                    }
                    break;
                }
                AimCombatProofView(); // the Hero is at the shelter now
                _combatProofStep = 6;
                break;
            case 6:
                SaveCombatProofScreenshot("4_hero_respawned_at_the_shelter.png");
                GD.Print($"[MainWorld] Combat proof respawn: Hero at {_cameraController.HeroPosition}, {_cameraController.HeroPosition.DistanceTo(_shelterCenterPos):F1} m from the shelter centre, health {_heroHealth.GetOverallHealthFraction():P0}, rig limbs lost {_heroRigLimbsLost}, dead {_heroHealth.IsDead}.");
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
            var zone = Chimera.Core.Macro.Anatomy.AnatomicalCombatResolver.SelectStrikeZone((ulong)seed, in _heroHealth);
            if (zone is Chimera.Core.Micro.Anatomy.PawnBodyPartIndex.LeftArm or Chimera.Core.Micro.Anatomy.PawnBodyPartIndex.RightArm) return seed;
        }
        return 0;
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
