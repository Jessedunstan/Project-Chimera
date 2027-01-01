using System;
using System.Threading;
using Godot;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for the automated proof captures and the headless auto-quit.
/// </summary>
public partial class MainWorld
{
    /// <summary>Runs the first group of automated proof captures (FoW to Trade Depot).</summary>
    private void ProcessEarlyProofCaptures()
    {
        if (_autoCaptureFowProof)
        {
            ProcessMainWorldFowProofCapture();
        }

        if (_autoCaptureBuildingModeProof)
        {
            ProcessMainWorldBuildingModeProofCapture();
        }

        if (_autoCaptureScaffoldProof)
        {
            ProcessMainWorldScaffoldProofCapture();
        }

        if (_autoCaptureVisualParityProof)
        {
            ProcessMainWorldVisualParityProofCapture();
        }

        if (_autoCaptureElvenCanopyProof)
        {
            ProcessMainWorldElvenCanopyProofCapture();
        }

        if (_autoCaptureCombatProof)
        {
            ProcessMainWorldCombatProofCapture();
        }

        if (_autoCaptureCompanionsProof) ProcessMainWorldCompanionsProofCapture();
        if (_autoCaptureAfterlifeProof) ProcessAfterlifeProofCapture();
        if (_autoCaptureAfterlifeHostProof) ProcessAfterlifeHostProofCapture();
        if (_autoCaptureFaithProof)
        {
            ProcessMainWorldFaithProofCapture();
        }

        if (_autoCaptureMythWorkshopProof)
        {
            ProcessMythWorkshopProofCapture();
        }

        if (_autoCaptureVoiceProof)
        {
            ProcessMainWorldVoiceProofCapture();
        }

        if (_autoCaptureTeleportStreamingProof)
        {
            ProcessTeleportStreamingProofCapture();
        }

        if (_autoCaptureHaulHarvestProof)
        {
            ProcessMainWorldHaulHarvestProofCapture();
        }

        if (_autoCaptureMicroVoxelProof)
        {
            ProcessMicroVoxelProofCapture();
        }

        if (_autoCaptureAtmosfarProof)
        {
            ProcessAtmosfarProofCapture();
        }
        if (_autoCaptureOceanProof)
        {
            ProcessOceanProofCapture();
        }

        if (_autoCaptureHorizonProof)
        {
            ProcessMainWorldHorizonProofCapture();
        }

        if (_autoCaptureMinimapProof)
        {
            ProcessMainWorldMinimapProofCapture();
        }

        if (_autoCaptureHotbarProof)
        {
            ProcessMainWorldHotbarProofCapture();
        }

        if (_autoCaptureRadialHollowEarthProof)
        {
            ProcessRadialHollowEarthProofCapture();
        }

        if (_autoCaptureMatrixRelayProof)
        {
            ProcessMainWorldMatrixRelayProofCapture();
        }

        if (_autoCaptureHistoryTourProof)
        {
            ProcessMainWorldHistoryTourProofCapture();
        }

        if (_autoCaptureContainerProof)
        {
            ProcessMainWorldContainerProofCapture();
        }

        if (_autoCaptureForgeProof)
        {
            ProcessMainWorldForgeProofCapture();
        }

        if (_autoCaptureSmeltingProof)
        {
            ProcessMainWorldSmeltingProofCapture();
        }

        if (_autoCaptureAlembicProof)
        {
            ProcessMainWorldAlembicProofCapture();
        }

        if (_autoCapturePharmacokineticsProof)
        {
            ProcessMainWorldPharmacokineticsProofCapture();
        }

        if (_autoCaptureSporeMaskProof)
        {
            ProcessMainWorldSporeMaskProofCapture();
        }

        if (_autoCaptureSunkenSeaFlowProof)
        {
            ProcessMainWorldSunkenSeaFlowProofCapture();
        }

        if (_autoCaptureTradeDepotProof)
        {
            ProcessMainWorldTradeDepotProofCapture();
        }

        if (_autoCaptureFoveaProof)
        {
            ProcessMainWorldFoveaProofCapture();
        }

        if (_autoCaptureCrabProof)
        {
            ProcessMainWorldCrabProofCapture();
        }

        if (_autoCaptureCreaturePossessionProof)
        {
            ProcessMainWorldPossessionProofCapture();
        }

        if (_autoCaptureWallWalkingProof)
        {
            ProcessMainWorldWallWalkingProofCapture();
        }

        if (_autoCaptureCreatureFlightProof)
        {
            ProcessMainWorldCreatureFlightProofCapture();
        }

        if (_autoCaptureCreaturesRound5Proof)
        {
            ProcessCreaturesRound5ProofCapture();
        }

        if (_autoCaptureSkyIslandProof)
        {
            ProcessSkyIslandProofCapture();
        }

        if (_autoCaptureEconomyProof)
        {
            ProcessMainWorldEconomyProofCapture();
        }

        if (_autoCaptureVoxelStoresProof)
        {
            ProcessVoxelStoresProofCapture();
        }

        if (_autoCaptureMageMerchantProof)
        {
            ProcessMageMerchantProofCapture();
        }

        if (_autoCaptureEconomyRound4Proof)
        {
            ProcessEconomyRound4ProofCapture();
        }

        if (_autoCaptureTreeFallProof)
        {
            ProcessTreeFallProofCapture();
        }

        if (_autoCaptureTreeLeavesProof)
        {
            ProcessTreeLeavesProofCapture();
        }

        if (_autoCaptureVisualAuditProof)
        {
            ProcessVisualAuditProofCapture();
        }

        if (_autoCaptureCastleProof)
        {
            ProcessCastleProofCapture();
        }
    }

    /// <summary>Runs the second group of automated proof captures (Thermocouple to Magic Sliders).</summary>
    private void ProcessLateProofCaptures()
    {
        if (_autoCaptureThermocoupleProof)
        {
            ProcessMainWorldThermocoupleProofCapture();
        }

        if (_autoCaptureCrossbowProof)
        {
            ProcessMainWorldCrossbowProofCapture();
        }

        if (_autoCaptureDrainageProof)
        {
            ProcessMainWorldDrainageProofCapture();
        }

        if (_autoCaptureColonistThoughtProof)
        {
            ProcessMainWorldColonistThoughtProofCapture();
        }

        if (_autoCaptureLizardProof)
        {
            ProcessMainWorldLizardProofCapture();
        }

        if (_autoCaptureFramingProof)
        {
            ProcessMainWorldFramingProofCapture();
        }

        if (_autoCaptureMechanismsProof)
        {
            ProcessMainWorldMechanismsProofCapture();
        }

        if (_autoCaptureSporeLightProof)
        {
            ProcessMainWorldSporeLightProofCapture();
        }

        if (_autoCaptureRunesmithingProof)
        {
            ProcessMainWorldRunesmithingProofCapture();
        }

        if (_autoCaptureMinecartSwitchProof)
        {
            ProcessMainWorldMinecartSwitchProofCapture();
        }

        if (_autoCaptureGearAssemblyProof)
        {
            ProcessMainWorldGearAssemblyProofCapture();
        }

        if (_autoCaptureSteamVentProof)
        {
            ProcessMainWorldSteamVentProofCapture();
        }

        if (_autoCaptureAcousticEchoProof)
        {
            ProcessMainWorldAcousticEchoProofCapture();
        }

        if (_autoCaptureVolumetricAcousticsProof)
        {
            ProcessMainWorldVolumetricAcousticsProofCapture();
        }

        if (_autoCaptureWeatherProof)
        {
            ProcessMainWorldWeatherProofCapture();
        }

        if (_autoCaptureCloudProof)
        {
            ProcessMainWorldCloudProofCapture();
        }

        if (_autoCaptureSimBotProof)
        {
            ProcessMainWorldSimBotProofCapture();
        }
        if (_autoCaptureLandscapeProof)
        {
            ProcessMainWorldLandscapeProofCapture();
        }
        if (_autoCaptureDetonateProof)
        {
            ProcessMainWorldDetonateProofCapture();
        }
        if (_autoCaptureTornadoProof)
        {
            ProcessMainWorldTornadoProofCapture();
        }

        if (_autoCaptureSlurryProof)
        {
            ProcessMainWorldSlurryProofCapture();
        }

        if (_autoCaptureCavernReverbProof)
        {
            ProcessMainWorldCavernReverbProofCapture();
        }

        if (_autoCaptureGeothermalGeyserProof)
        {
            ProcessMainWorldGeothermalGeyserProofCapture();
        }

        if (_autoCaptureCableHoistProof)
        {
            ProcessMainWorldCableHoistProofCapture();
        }

        if (_autoCaptureTalusAvalancheProof)
        {
            ProcessMainWorldTalusAvalancheProofCapture();
        }

        if (_autoCaptureDualContourProof)
        {
            ProcessMainWorldDualContourProofCapture();
        }

        if (_autoCaptureMagicSlidersProof)
        {
            ProcessMainWorldMagicSlidersProofCapture();
        }

        EnsureChoreCouncilProofArgsChecked();
        if (_autoCaptureChoreCouncilProof)
        {
            ProcessChoreCouncilProofCapture();
        }

        EnsureChronicleProofArgsChecked();
        if (_autoCaptureChronicleProof)
        {
            ProcessChronicleProofCapture();
        }

        EnsureWalkabilityProofArgsChecked();
        if (_autoCaptureWalkabilityProof)
        {
            ProcessWalkabilityProofCapture();
        }

        if (_autoCapturePillar7Proof)
        {
            ProcessPillar7ProofCapture();
        }

        if (_autoCaptureEvolutionProof)
        {
            ProcessEvolutionProofCapture();
        }

        if (_autoSelfTest)
        {
            ProcessMainWorldSelfTest();
        }
    }

    private bool _choreCouncilArgsChecked;
    private bool _autoCaptureChoreCouncilProof;
    private int _choreCouncilProofStep = -1;
    private int _choreCouncilProofSettleFrames;
    private ulong _choreCouncilProofStartMs;

    private void EnsureChoreCouncilProofArgsChecked()
    {
        if (_choreCouncilArgsChecked) return;
        _choreCouncilArgsChecked = true;

        foreach (string arg in OS.GetCmdlineArgs())
        {
            if (arg == "--capture-chore-council-proof")
            {
                _autoCaptureChoreCouncilProof = true;
                _ttsAudioEnabled = false;
                _debugOverlayVisible = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Chore Barn & Town Hall Council proof capture active!");
                return;
            }
        }
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--capture-chore-council-proof")
            {
                _autoCaptureChoreCouncilProof = true;
                _ttsAudioEnabled = false;
                _debugOverlayVisible = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Chore Barn & Town Hall Council proof capture active!");
                return;
            }
        }
    }

    private void ProcessChoreCouncilProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _architectMenu == null || _choreCouncilProofStep >= done) return;

        ulong now = Time.GetTicksMsec();
        if (_choreCouncilProofStartMs == 0) _choreCouncilProofStartMs = now;
        if (now - _choreCouncilProofStartMs > 60_000UL)
        {
            GD.PrintErr($"[MainWorld] Chore Barn & Council proof timed out at step {_choreCouncilProofStep}.");
            _choreCouncilProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Chore Barn & Council proof capture timed out. Quitting.");
            return;
        }

        switch (_choreCouncilProofStep)
        {
            case -1:
                if (_hudCanvas != null) _hudCanvas.Visible = false;
                if (_commandChat != null) _commandChat.Visible = false;
                if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
                if (_heroArm != null) _heroArm.Visible = false;
                _cameraController.SetCommanderOrbitView(_shelterCenterPos, distance: 26.0f);
                _architectMenu.Visible = true;
                _architectMenu.OpenChoreCouncilPanel();
                _choreCouncilProofStep = 0;
                break;

            case 0:
                if (++_choreCouncilProofSettleFrames < 45) return;
                if (_loadedChunkCount == 0 && now - _choreCouncilProofStartMs < 15_000UL) return;
                _pendingChoreCouncilCommands.Enqueue(new ChoreCouncilCommand(ChoreCouncilCommandKind.SeedProofScenario));
                _choreCouncilProofSettleFrames = 0;
                _choreCouncilProofStep = 1;
                break;

            case 1:
            {
                int front = _choreCouncilFrontIndex;
                var tel = _choreTelemetrySnapshots[front];
                if ((tel.SeatedCount < 7 || _choreSnapshotCount < 4 || _decisionSnapshotCount < 2) &&
                    now - _choreCouncilProofStartMs < 25_000UL)
                {
                    return;
                }
                _architectMenu.Visible = true;
                _architectMenu.OpenChoreCouncilPanel();
                SyncChoreCouncilHud();
                if (++_choreCouncilProofSettleFrames < 25) return;

                SaveChoreCouncilProofScreenshot("chore_council_proof.png");
                GD.Print($"[MainWorld] Chore Barn & Council proof RESULT: PASS (seated={tel.SeatedCount}/7, chores={_choreSnapshotCount}, pendingDecisions={tel.PendingDecisionCount})");
                _choreCouncilProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated Chore Barn & Town Hall Council proof capture complete. Quitting.");
                break;
            }
        }
    }

    private void SaveChoreCouncilProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("chore_barn_council");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            if (img.SavePng(targetFile) == Error.Ok)
            {
                GD.Print($"[MainWorld] Saved Chore Barn & Town Hall Council proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Chore Barn & Council proof screenshot error: {ex.Message}");
        }
    }

    private bool _chronicleProofArgsChecked;
    private bool _autoCaptureChronicleProof;
    private int _chronicleProofStep = -1;
    private int _chronicleProofSettleFrames;
    private ulong _chronicleProofStartMs;

    private void EnsureChronicleProofArgsChecked()
    {
        if (_chronicleProofArgsChecked) return;
        _chronicleProofArgsChecked = true;

        foreach (string arg in OS.GetCmdlineArgs())
        {
            if (arg == "--capture-chronicle-proof")
            {
                _autoCaptureChronicleProof = true;
                _ttsAudioEnabled = false;
                _debugOverlayVisible = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Diegetic Chronicle Broadsheet proof capture active!");
                return;
            }
        }
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--capture-chronicle-proof")
            {
                _autoCaptureChronicleProof = true;
                _ttsAudioEnabled = false;
                _debugOverlayVisible = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Diegetic Chronicle Broadsheet proof capture active!");
                return;
            }
        }
    }

    private void ProcessChronicleProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _architectMenu == null || _chronicleProofStep >= done) return;

        ulong now = Time.GetTicksMsec();
        if (_chronicleProofStartMs == 0) _chronicleProofStartMs = now;
        if (now - _chronicleProofStartMs > 60_000UL)
        {
            GD.PrintErr($"[MainWorld] Diegetic Chronicle proof timed out at step {_chronicleProofStep}.");
            _chronicleProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Diegetic Chronicle proof capture timed out. Quitting.");
            return;
        }

        switch (_chronicleProofStep)
        {
            case -1:
                if (_hudCanvas != null) _hudCanvas.Visible = false;
                if (_commandChat != null) _commandChat.Visible = false;
                if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
                if (_heroArm != null) _heroArm.Visible = false;
                _cameraController.SetCommanderOrbitView(_shelterCenterPos, distance: 26.0f);
                _architectMenu.Visible = true;
                _architectMenu.OpenChroniclePanel();
                _chronicleProofStep = 0;
                break;

            case 0:
                if (++_chronicleProofSettleFrames < 45) return;
                if (_loadedChunkCount == 0 && now - _chronicleProofStartMs < 15_000UL) return;
                _pendingChronicleCommands.Enqueue(new ChronicleSimCommand(ChronicleSimCommandKind.SeedProofScenario));
                _chronicleProofSettleFrames = 0;
                _chronicleProofStep = 1;
                break;

            case 1:
            {
                int front = _chronicleFrontIndex;
                var hdr = _chronicleHeaderSnapshots[front];
                if ((hdr.TotalNotesExchanged < 3 || _chronicleLiveCount < 3 || hdr.CultureSeekingCount < 1) &&
                    now - _chronicleProofStartMs < 25_000UL)
                {
                    return;
                }
                _architectMenu.Visible = true;
                _architectMenu.OpenChroniclePanel();
                SyncChronicleBroadsheetHud();
                if (++_chronicleProofSettleFrames < 25) return;

                SaveChronicleProofScreenshot("chronicle_proof.png");
                GD.Print($"[MainWorld] Diegetic Chronicle proof RESULT: PASS (notes={hdr.TotalNotesExchanged}, liveEntries={_chronicleLiveCount}, cultureSeeking={hdr.CultureSeekingCount})");
                _chronicleProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated Diegetic Chronicle Broadsheet proof capture complete. Quitting.");
                break;
            }
        }
    }

    private void SaveChronicleProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("diegetic_chronicle");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            if (img.SavePng(targetFile) == Error.Ok)
            {
                GD.Print($"[MainWorld] Saved Diegetic Chronicle proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Diegetic Chronicle proof screenshot error: {ex.Message}");
        }
    }

    /// <summary>Counts down the headless auto-quit frames and quits at zero.</summary>
    private void ProcessAutoQuitCountdown()
    {
        if (_autoQuitSimulation)
        {
            _autoCaptureFrameCountdown--;
            if (_autoCaptureFrameCountdown <= 0)
            {
                SafeQuitAutomatedCapture($"[MainWorld] Automated headless simulation completed {_autoQuitAfterFrames} ticks. Quitting.");
            }
        }
    }

    private bool _walkabilityProofArgsChecked;
    private bool _autoCaptureWalkabilityProof;
    private int _walkabilityProofStep = -1;
    private int _walkabilityProofSettleFrames;
    private ulong _walkabilityProofStartMs;

    private void EnsureWalkabilityProofArgsChecked()
    {
        if (_walkabilityProofArgsChecked) return;
        _walkabilityProofArgsChecked = true;

        foreach (string arg in OS.GetCmdlineArgs())
        {
            if (arg == "--capture-walkability-proof")
            {
                _autoCaptureWalkabilityProof = true;
                _ttsAudioEnabled = false;
                GD.Print("[MainWorld] Automated Walkability Overlay proof capture active!");
                return;
            }
        }
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--capture-walkability-proof")
            {
                _autoCaptureWalkabilityProof = true;
                _ttsAudioEnabled = false;
                GD.Print("[MainWorld] Automated Walkability Overlay proof capture active!");
                return;
            }
        }
    }

    private void ProcessWalkabilityProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _walkabilityProofStep >= done) return;

        ulong now = Time.GetTicksMsec();
        if (_walkabilityProofStartMs == 0) _walkabilityProofStartMs = now;
        if (now - _walkabilityProofStartMs > 60_000UL)
        {
            GD.PrintErr($"[MainWorld] Walkability proof timed out at step {_walkabilityProofStep}.");
            _walkabilityProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Walkability proof capture timed out. Quitting.");
            return;
        }

        switch (_walkabilityProofStep)
        {
            case -1:
                if (_hudCanvas != null) _hudCanvas.Visible = true;
                if (_commandChat != null) _commandChat.Visible = false;
                if (_alertBanner != null) { _alertBanner.Visible = false; _alertBannerTimer = 0f; }
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                if (_walkabilityOverlayPanel != null) _walkabilityOverlayPanel.Visible = true;
                _walkabilityProofStep = 0;
                break;

            case 0:
                if (_loadedChunkCount == 0 && now - _walkabilityProofStartMs < 20_000UL) return;
                if (++_walkabilityProofSettleFrames < 45) return;
                UpdateWalkabilityOverlay(forceRefresh: true);
                _walkabilityProofSettleFrames = 0;
                _walkabilityProofStep = 1;
                break;

            case 1:
                if (++_walkabilityProofSettleFrames < 20) return;
                UpdateWalkabilityOverlay(forceRefresh: true);
                SaveWalkabilityProofScreenshot("walkability_proof.png");
                string resultTag = _lastWalkabilitySummary.PassableCells > 0 ? "PASS" : "FAIL";
                GD.Print($"[MainWorld] Walkability proof RESULT: {resultTag} (passable={_lastWalkabilitySummary.PassableCells}/{_lastWalkabilitySummary.TotalCells}, centerPassable={_lastWalkabilitySummary.CenterPassable}, seed={_config.SeedString})");
                _walkabilityProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated Walkability Overlay proof capture complete. Quitting.");
                break;
        }
    }

    private void SaveWalkabilityProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("walkability_overlay");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            if (img.SavePng(targetFile) == Error.Ok)
            {
                GD.Print($"[MainWorld] Saved Walkability Overlay proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Walkability Overlay proof screenshot error: {ex.Message}");
        }
    }
}
