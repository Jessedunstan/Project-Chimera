using Godot;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command line arguments for automated proof captures, and the helpers that all proof captures share.
/// </summary>
public partial class MainWorld
{
    /// <summary>True when any --capture-* argument is given. Such a run does not load or save the player session.</summary>
    private bool _isAutomatedCaptureRun;

    /// <summary>Returns true when the arguments ask for an automated capture (any argument that starts with "--capture-").</summary>
    private static bool IsAutomatedCaptureRun(IReadOnlyList<string> args)
    {
        foreach (string arg in args)
        {
            if (arg.StartsWith("--capture-", StringComparison.Ordinal)) return true;
            if (arg == "--self-test") return true;
        }
        return false;
    }

    private void CheckMainWorldAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg.StartsWith("--quit-after=", StringComparison.OrdinalIgnoreCase) && int.TryParse(arg["--quit-after=".Length..], out int quitFrames))
            {
                _autoQuitSimulation = true;
                _autoQuitAfterFrames = quitFrames;
                _autoCaptureFrameCountdown = quitFrames;
                _ttsAudioEnabled = false;
                GD.Print($"[MainWorld] Automated headless simulation quit configured for {quitFrames} frames.");
            }
            if (arg == "--log-remesh-writers") _logRemeshWriters = true;
            if (arg == "--log-frame-sections") _logFrameSections = true;
            if (arg == "--audit-mesh-winding") { _ttsAudioEnabled = false; ScheduleMeshWindingAudit(); }
            if (arg.StartsWith("--capture-"))
            {
                _ttsAudioEnabled = false; // Suppress TTS speech during automated proof captures to prevent COM thread hangs
            }
            if (arg == "--capture-mainworld-fow-proof")
            {
                _autoCaptureFowProof = true;
                _autoCaptureFrameCountdown = 120;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Priority A Fog of War & Anti-Cheat Z-Slice proof capture active!");
                break;
            }
            if (arg == "--capture-microvoxel-proof")
            {
                _autoCaptureMicroVoxelProof = true;
                _autoCaptureFrameCountdown = 75;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Micro-Voxel Real Destruction & Detonate proof capture active!");
                break;
            }
            if (arg == "--capture-atmosfar-proof")
            {
                _autoCaptureAtmosfarProof = true;
                _autoCaptureFrameCountdown = 75;
                _debugOverlayVisible = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated ATMOSFAR Sky Archipelago proof capture active!");
                break;
            }
            if (arg == "--capture-horizon-proof")
            {
                _autoCaptureHorizonProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Far-LOD Horizon Mountain Impostor proof capture active!");
                break;
            }
            if (arg == "--capture-myth-workshop-proof")
            {
                _autoCaptureMythWorkshopProof = true;
                _autoCaptureFrameCountdown = 120;
                _debugOverlayVisible = true;
                GD.Print("[MainWorld] Automated Procedural Myth & Workshop proof capture active!");
                break;
            }
            if (arg == "--capture-ocean-proof")
            {
                _autoCaptureOceanProof = true;
                _autoCaptureFrameCountdown = 240;
                _debugOverlayVisible = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Ocean Waves, Vessels & Deep Abyss proof capture active!");
                break;
            }
            if (arg == "--capture-minimap-proof")
            {
                _autoCaptureMinimapProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Mini-Map HUD Radar proof capture active!");
                break;
            }
            if (arg == "--capture-hotbar-proof")
            {
                _autoCaptureHotbarProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 53 Micro-Voxel Hotbar Viewmodel proof capture active!");
                break;
            }
            if (arg == "--capture-matrix-relay-proof")
            {
                _autoCaptureMatrixRelayProof = true;
                _autoCaptureFrameCountdown = 120;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 3-Milestone Coverage Matrix DO ALL Relay proof capture active!");
                break;
            }
            if (arg == "--capture-history-proof" || arg == "--capture-camera-tour-proof")
            {
                _autoCaptureHistoryTourProof = true;
                _autoCaptureFrameCountdown = 240;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 4-Waypoint Camera Tour & Living History Proof capture active!");
                break;
            }
            if (arg == "--capture-container-proof")
            {
                _autoCaptureContainerProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Storage Container proof capture active!");
                break;
            }
            if (arg == "--capture-forge-proof")
            {
                _autoCaptureForgeProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Dwarven Forge Station proof capture active!");
                break;
            }
            if (arg == "--capture-smelting-proof")
            {
                _autoCaptureSmeltingProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Dwarven Blast Furnace proof capture active!");
                break;
            }
            if (arg == "--capture-alembic-proof")
            {
                _autoCaptureAlembicProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Runic Alembic Brewing proof capture active!");
                break;
            }
            if (arg == "--capture-pharmacokinetics-proof")
            {
                _autoCapturePharmacokineticsProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Pharmacokinetics & Intoxication proof capture active!");
                break;
            }
            if (arg == "--capture-spore-mask-proof")
            {
                _autoCaptureSporeMaskProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Spore Inhalation & Gas Mask Filtration proof capture active!");
                break;
            }
            if (arg == "--capture-sunken-sea-flow-proof")
            {
                _autoCaptureSunkenSeaFlowProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Cavern Layer 2 Sunken Sea Hydraulic Flow proof capture active!");
                break;
            }
            if (arg == "--capture-trade-depot-proof")
            {
                _autoCaptureTradeDepotProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Surface Colony Dwarven Trade Depot proof capture active!");
                break;
            }
            if (arg == "--capture-thermocouple-proof")
            {
                _autoCaptureThermocoupleProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Geothermal Thermocouple & Magma Crucible proof capture active!");
                break;
            }
            if (arg == "--capture-crossbow-proof")
            {
                _autoCaptureCrossbowProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dwarven Hunting Crossbow & Ballistic Bolt proof capture active!");
                break;
            }
            if (arg == "--capture-drainage-proof")
            {
                _autoCaptureDrainageProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Aquifer Drainage & Siphon Air Trap proof capture active!");
                break;
            }
            if (arg == "--capture-colonist-thought-proof")
            {
                _autoCaptureColonistThoughtProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Colonist 3D Thought Bubbles & Psychology proof capture active!");
                break;
            }
            if (arg == "--capture-lizard-proof")
            {
                _autoCaptureLizardProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Cavern Lizard Ecology & Predator Drag Kinematics proof capture active!");
                break;
            }
            if (arg == "--capture-framing-proof")
            {
                _autoCaptureFramingProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Structural Timber Framing & Stone Arch Masonry proof capture active!");
                break;
            }
            if (arg == "--capture-mechanisms-proof")
            {
                _autoCaptureMechanismsProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dwarven Runic Mechanical Networks & Traps proof capture active!");
                break;
            }
            if (arg == "--capture-spore-light-proof")
            {
                _autoCaptureSporeLightProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Spore Bioluminescence & Cave Lighting proof capture active!");
                break;
            }
            if (arg == "--capture-runesmithing-proof")
            {
                _autoCaptureRunesmithingProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dwarven Runic Anvil Inscription & Runesmithing proof capture active!");
                break;
            }
            if (arg == "--capture-minecart-switch-proof")
            {
                _autoCaptureMinecartSwitchProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Minecart Track Switching & Braking proof capture active!");
                break;
            }
            if (arg == "--capture-gear-assembly-proof")
            {
                _autoCaptureGearAssemblyProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dwarven Gear Assembly & Axle Torque Transmission proof capture active!");
                break;
            }
            if (arg == "--capture-steam-vent-proof")
            {
                _autoCaptureSteamVentProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Geothermal Steam Vent & Turbine Power proof capture active!");
                break;
            }
            if (arg == "--capture-acoustic-echo-proof")
            {
                _autoCaptureAcousticEchoProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Acoustic Resonance & Echo proof capture active!");
                break;
            }
            if (arg == "--capture-volumetric-acoustics-proof" || arg == "--capture-acoustic-wave-proof")
            {
                _autoCaptureVolumetricAcousticsProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 3D Volumetric Acoustic Wave Simulation proof capture active!");
                break;
            }
            if (arg == "--capture-weather-proof" || arg == "--capture-atmospheric-weather-proof" || arg == "--capture-orographic-weather-proof")
            {
                _autoCaptureWeatherProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 3D Orographic Atmospheric Weather proof capture active!");
                break;
            }
            if (arg == "--capture-cloud-proof" || arg == "--capture-volumetric-clouds-proof")
            {
                _autoCaptureCloudProof = true;
                _autoCaptureFrameCountdown = 30;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Volumetric Atmospheric Clouds & Seamless Terrain proof capture active!");
                break;
            }
            if (arg == "--capture-simbot-proof" || arg == "--capture-simbot-playtest-proof")
            {
                _autoCaptureSimBotProof = true;
                _autoCaptureFrameCountdown = 35;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Phase 11 SimBot Playtest Explorer proof capture active!");
                break;
            }
            if (arg == "--capture-landscape-proof")
            {
                _autoCaptureLandscapeProof = true;
                _autoCaptureFrameCountdown = 40;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Landscape & Crisp Buildings proof capture active!");
                break;
            }
            if (arg == "--capture-detonate-proof")
            {
                _autoCaptureDetonateProof = true;
                _autoCaptureFrameCountdown = 45;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Detonate x Teardown Micro-Voxel Blast proof capture active!");
                break;
            }
            if (arg == "--capture-tornado-proof")
            {
                _autoCaptureTornadoProof = true;
                _autoCaptureFrameCountdown = 45;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Commander Plank Deck & Tornado Vortex proof capture active!");
                break;
            }
            if (arg == "--capture-slurry-proof" || arg == "--capture-alluvial-erosion-proof" || arg == "--capture-fluid-slurry-proof")
            {
                _autoCaptureSlurryProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Fluvial Slurry & Alluvial Erosion proof capture active!");
                break;
            }
            if (arg == "--capture-cavern-reverb-proof" || arg == "--capture-reverb-impulse-proof" || arg == "--capture-rt60-proof")
            {
                _autoCaptureCavernReverbProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Cavern Acoustic Reverb (Sabine/Eyring RT60) proof capture active!");
                break;
            }
            if (arg == "--capture-geothermal-geyser-proof" || arg == "--capture-geyser-proof")
            {
                _autoCaptureGeothermalGeyserProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Geothermal Geysers & High-Pressure Steam Eruption proof capture active!");
                break;
            }
            if (arg == "--capture-cable-hoist-proof" || arg == "--capture-hoist-proof")
            {
                _autoCaptureCableHoistProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Minecart Cable Hoist & Winch Physics proof capture active!");
                break;
            }
            if (arg == "--capture-talus-avalanche-proof")
            {
                _autoCaptureTalusAvalancheProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Granular Debris Flow & Talus Avalanche proof capture active!");
                break;
            }
            if (arg == "--capture-dual-contour-proof")
            {
                _autoCaptureDualContourProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dual Contouring Smooth Geometry proof capture active!");
                break;
            }
            if (arg == "--capture-voice-proof")
            {
                _autoCaptureVoiceProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                break;
            }
            if (arg == "--capture-teleport-streaming-proof")
            {
                _autoCaptureTeleportStreamingProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                break;
            }
            if (arg == "--capture-cavern-ecology-proof")
            {
                _autoCaptureCavernEcologyProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                break;
            }
            if (arg == "--capture-haul-harvest-proof")
            {
                _autoCaptureHaulHarvestProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                GD.Print("[MainWorld] Automated haul and harvest proof capture active!");
                break;
            }
            if (arg == "--capture-combat-proof")
            {
                _autoCaptureCombatProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                break;
            }
            if (arg == "--capture-afterlife-proof") { _autoCaptureAfterlifeProof = true; _debugOverlayVisible = false; _ttsAudioEnabled = false; if (_hudLabel != null) _hudLabel.Visible = false; break; }
            if (arg == "--capture-afterlife-host-proof") { _autoCaptureAfterlifeHostProof = true; _debugOverlayVisible = false; _ttsAudioEnabled = false; if (_hudLabel != null) _hudLabel.Visible = false; break; }
            if (arg == "--capture-companions-proof") { _autoCaptureCompanionsProof = true; _debugOverlayVisible = false; _ttsAudioEnabled = false; if (_hudLabel != null) _hudLabel.Visible = false; break; }
            if (arg == "--capture-faith-proof")
            {
                _autoCaptureFaithProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                break;
            }
            if (arg == "--capture-elven-canopy-proof")
            {
                _autoCaptureElvenCanopyProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                break;
            }
            if (arg == "--capture-visual-parity-proof" || arg == "--capture-visual-parity-pass2-proof" || arg == "--capture-visual-parity-pass3-proof")
            {
                _autoCaptureVisualParityProof = true;
                if (arg == "--capture-visual-parity-pass2-proof") _visualParityProofFolder = "49_visual_parity_pass2";
                else if (arg == "--capture-visual-parity-pass3-proof") _visualParityProofFolder = "50_visual_parity_pass3";
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated P1-I visual parity (lake, summit, steppe) proof capture active!");
                break;
            }
            if (arg == "--capture-building-mode-proof" || arg == "--capture-builder-crew-proof")
            {
                _autoCaptureBuildingModeProof = true;
                _autoCaptureBuilderCrewProof = arg == "--capture-builder-crew-proof";
                // The self-assembly proof is the Creative mode path; the crew proof is the Survival path.
                GameManager.IsCreativeMode = !_autoCaptureBuilderCrewProof;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Commander Building Mode (blueprint hologram -> construction site -> real voxels) proof capture active!");
                break;
            }
            if (arg == "--capture-magic-sliders-proof")
            {
                _autoCaptureMagicSlidersProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Continuous Magic Sliders & Spellcrafting proof capture active!");
                break;
            }
            if (arg == "--self-test")
            {
                _autoSelfTest = true;
                _ttsAudioEnabled = false;
                GD.Print("[SelfTest] In-game self-test active: runtime checks on live objects, then quit with exit code 0 (all pass) or 1.");
                break;
            }
            if (arg == "--capture-possession-proof")
            {
                _autoCaptureCreaturePossessionProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated creature possession proof capture active!");
                break;
            }
            if (arg == "--capture-wall-walking-proof")
            {
                _autoCaptureWallWalkingProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated wall walking proof capture active!");
                break;
            }
            if (arg == "--capture-creature-flight-proof")
            {
                _autoCaptureCreatureFlightProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated creature flight proof capture active!");
                break;
            }
            if (arg == "--capture-creatures-round5-proof")
            {
                _autoCaptureCreaturesRound5Proof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated creatures round 5 proof capture active!");
                break;
            }

            if (arg == "--capture-economy-proof")
            {
                _autoCaptureEconomyProof = true;
                TakeEconomyProofCaravanAtPlayStart();
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated market economy proof capture active!");
                break;
            }

            if (arg == "--capture-mage-merchant-proof")
            {
                _autoCaptureMageMerchantProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated mage merchant proof capture active!");
                break;
            }

            if (arg == "--capture-economy-round4-proof")
            {
                _autoCaptureEconomyRound4Proof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated economy round 4 proof capture active!");
                break;
            }

            if (arg == "--capture-voxel-stores-proof")
            {
                _autoCaptureVoxelStoresProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated voxel stores proof capture active!");
                break;
            }

            if (arg == "--capture-tree-fall-proof")
            {
                _autoCaptureTreeFallProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[TreeProof] Automated tree fall proof capture active!");
                break;
            }
            if (arg == "--capture-tree-leaves-proof")
            {
                _autoCaptureTreeLeavesProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[LeavesProof] Automated surface tree leaves proof capture active!");
                break;
            }
            if (arg == "--capture-visual-audit-proof")
            {
                _autoCaptureVisualAuditProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[VisualAudit] Automated voxel surface look audit capture active!");
                break;
            }
            if (arg == "--capture-sailing-island-proof")
            {
                _autoCaptureSkyIslandProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[IslandProof] Automated sailing island proof capture active!");
                break;
            }
            if (arg == "--capture-crab-proof")
            {
                _autoCaptureCrabProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated giant crab proof capture active!");
                break;
            }
            if (arg == "--capture-scaffold-proof")
            {
                _autoCaptureScaffoldProof = true;
                GameManager.IsCreativeMode = false; // the builder crew works only in Survival
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated builder scaffold and quarry proof capture active!");
                break;
            }
            if (arg == "--capture-fovea-proof")
            {
                _autoCaptureFoveaProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated foveated mesh detail proof capture active!");
                break;
            }
            if (arg == "--capture-castle-proof")
            {
                _autoCaptureCastleProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                ApplyCastleProofSliders();
                SetupHumanCastle();
                GD.Print("[MainWorld] Automated Human Castle workers & masonry proof capture active!");
                break;
            }
            if (arg == "--capture-pillar7-proof")
            {
                _autoCapturePillar7Proof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Pillar 7 (Glider, Bounty/Mount, OBB Vehicle & Enterprise) proof capture active!");
                break;
            }
            if (arg == "--capture-evolution-proof")
            {
                _autoCaptureEvolutionProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[EvolutionProof] Automated LineageEvolutionEngine (/evolution) proof capture active!");
                break;
            }
            if (arg == "--radial-20km")
            {
                _isRadial20KmScale = true;
                continue;
            }
            if (arg == "--capture-radial-hollow-earth-proof")
            {
                _isRadialHollowEarthMode = true;
                _autoCaptureRadialHollowEarthProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[RadialHollowEarthProof] Automated Radial Hollow Earth floor/wall/ceiling proof capture active!");
                break;
            }
            if (arg == "--capture-radial-biome-proof")
            {
                _isRadialHollowEarthMode = true;
                _autoCaptureRadialHollowEarthProof = true;
                _autoCaptureRadialBiomeProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[RadialHollowEarthProof] Automated Radial Biome Landmark proof capture active!");
                break;
            }
            if (arg == "--capture-radial-flight-dig-proof")
            {
                _isRadialHollowEarthMode = true;
                _autoCaptureRadialHollowEarthProof = true;
                _autoCaptureRadialFlightDigProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[RadialHollowEarthProof] Automated Radial 25.8m/s Flight & Digging Grounding proof capture active!");
                break;
            }
        }

        // Process direct test scenario and spawn routing arguments
        for (int i = 0; i < allArgs.Count; i++)
        {
            string a = allArgs[i];
            if (a.StartsWith("--scenario=", StringComparison.OrdinalIgnoreCase))
            {
                string scen = a["--scenario=".Length..];
                var sp = ResolveTestScenarioSpawn(scen);
                if (sp.HasValue)
                {
                    TeleportHero(sp.Value);
                    if (scen.Equals("smooth", StringComparison.OrdinalIgnoreCase) ||
                        scen.Equals("dualcontour", StringComparison.OrdinalIgnoreCase) ||
                        scen.Equals("44", StringComparison.OrdinalIgnoreCase))
                    {
                        SwitchToMesher(true);
                    }
                    GD.Print($"[MainWorld.CommandLine] Spawned hero at scenario '{scen}' ({sp.Value.X:F1}, {sp.Value.Y:F1}, {sp.Value.Z:F1})");
                }
            }
            else if ((a.Equals("--scenario", StringComparison.OrdinalIgnoreCase) || a.Equals("--test", StringComparison.OrdinalIgnoreCase)) && i + 1 < allArgs.Count)
            {
                string scen = allArgs[++i];
                var sp = ResolveTestScenarioSpawn(scen);
                if (sp.HasValue)
                {
                    TeleportHero(sp.Value);
                    if (scen.Equals("smooth", StringComparison.OrdinalIgnoreCase) ||
                        scen.Equals("dualcontour", StringComparison.OrdinalIgnoreCase) ||
                        scen.Equals("44", StringComparison.OrdinalIgnoreCase))
                    {
                        SwitchToMesher(true);
                    }
                    GD.Print($"[MainWorld.CommandLine] Spawned hero at scenario '{scen}' ({sp.Value.X:F1}, {sp.Value.Y:F1}, {sp.Value.Z:F1})");
                }
            }
            else if (a.Equals("--smooth", StringComparison.OrdinalIgnoreCase) ||
                     a.Equals("--mesher=smooth", StringComparison.OrdinalIgnoreCase) ||
                     a.Equals("--dualcontour", StringComparison.OrdinalIgnoreCase))
            {
                SwitchToMesher(true);
            }
            else if (a.Equals("--blocky", StringComparison.OrdinalIgnoreCase) ||
                     a.Equals("--mesher=blocky", StringComparison.OrdinalIgnoreCase))
            {
                SwitchToMesher(false);
            }
            else if (a.StartsWith("--spawn=", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = a["--spawn=".Length..].Split(',');
                if (parts.Length == 3 && float.TryParse(parts[0], out float x) && float.TryParse(parts[1], out float y) && float.TryParse(parts[2], out float z))
                {
                    TeleportHero(new Vector3(x, y, z));
                    GD.Print($"[MainWorld.CommandLine] Spawned hero at coordinates ({x:F1}, {y:F1}, {z:F1})");
                }
            }
            else if (a.Equals("--follow-simbot", StringComparison.OrdinalIgnoreCase) ||
                     a.Equals("--follow_simbot", StringComparison.OrdinalIgnoreCase) ||
                     a.Equals("--follow-bot", StringComparison.OrdinalIgnoreCase))
            {
                SetThirdPersonSimBotFollow(true);
                GD.Print("[MainWorld.CommandLine] Hero 3rd-person SimBot observer follow active (--follow-simbot).");
            }
        }
    }

    private void SafeQuitAutomatedCapture(string message)
    {
        GD.Print(message);
        try
        {
            DisplayServer.TtsStop();
        }
        catch
        {
        }
        _isPaused = true;
        _simCts?.Cancel();
        try
        {
            _simTask?.Wait(200);
        }
        catch
        {
        }
        GetTree().Quit(0);
    }

    private static string ResolveProofOutputDirectory(string folderName)
    {
        string globalRes = ProjectSettings.GlobalizePath("res://");
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, $"../../TESTS/proofs/{folderName}"));
    }

    private void CaptureMainWorldProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("07_subterranean_fog_of_war");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Screenshot error: {ex.Message}");
        }
    }
}
