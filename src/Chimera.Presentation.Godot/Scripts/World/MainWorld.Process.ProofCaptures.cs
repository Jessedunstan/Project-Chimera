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

        if (_autoSelfTest)
        {
            ProcessMainWorldSelfTest();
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
}
