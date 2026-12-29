using System;
using Godot;
using Chimera.Core.Voxels;
using Chimera.Voice;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: HandleChatCommand sends each chat command to its handler.
/// </summary>
public partial class MainWorld
{
    private readonly VoiceCommandParser _voiceCommandParser = new();
    private readonly char[] _voicePreParserBuffer = new char[VoiceTranscriptCleaner.DefaultBufferCapacity];
    /// <summary>
    /// Switches the active terrain mesher between DualContourMesher (smooth isosurfaces)
    /// and GreedyVoxelMesher (blocky 1m³), triggering an immediate remesh of all active chunks.
    /// Preserves 60Hz discrete voxel collisions and fluid meshes.
    /// </summary>
    public void SwitchToMesher(bool smooth)
    {
        _initialMesherSmooth = smooth;
        _mesher = smooth
            ? new Chimera.Core.Voxels.DualContouring.DualContourMesher(_stratigraphy)
            : new GreedyVoxelMesher(_stratigraphy);
        RewrapFoveatedMesherAfterSwitch();

        var remeshedChunks = new List<ChunkMeshData>();
        _voxelWorld.MarkAllChunksDirty();
        _voxelWorld.RemeshDirty(_mesher, remeshedChunks, _fogOfWar);

        for (int i = 0; i < remeshedChunks.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(remeshedChunks[i]);
        }

        string mesherName = smooth ? "Dual Contouring (Smooth Isosurfaces + QEF Corners)" : "Greedy Voxel Mesher (Blocky 1m³)";
        string colorTag = smooth ? "#00e676" : "#ff9800";
        Color bannerColor = smooth ? new Color(0.3f, 0.9f, 0.6f) : new Color(1.0f, 0.6f, 0.2f);

        _commandChat?.AddLogMessage($"[color={colorTag}]🌐 Geometry Mesher switched to:[/color] {mesherName}. Remeshed {remeshedChunks.Count} chunks.");
        TriggerAlertBanner($"🌐 Mesher: {mesherName} ({remeshedChunks.Count} Chunks)", 3.5f, bannerColor);
        GD.Print($"[MainWorld] Switched active mesher to {(smooth ? "DualContourMesher" : "GreedyVoxelMesher")}. Remeshed {remeshedChunks.Count} chunks.");
    }

    private void HandleChatCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        string cmd = command.Trim();
        bool isSlashCommand = cmd.StartsWith('/');
        string dispatchCmd = cmd;

        if (!isSlashCommand)
        {
            int cleanLen = _voiceCommandParser.CleanInto(cmd.AsSpan(), _voicePreParserBuffer);
            if (cleanLen == 0)
            {
                TryAnswerUnknownVoiceLine(cmd);
                return;
            }
            ReadOnlySpan<char> cleanedSpan = _voicePreParserBuffer.AsSpan(0, cleanLen);
            dispatchCmd = cleanedSpan.SequenceEqual(cmd.AsSpan()) ? cmd : new string(cleanedSpan);
        }

        string[] parts = dispatchCmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string verb = parts[0].ToLowerInvariant();

        if (!isSlashCommand && TryHandleOrbNaturalLanguageQuery(cmd)) return;
        if (!isSlashCommand && TryHandleVoiceDirective(dispatchCmd)) return;
        if (TryHandleEcologyCommand(verb, parts)) return;
        if (TryHandleEvolutionCommand(verb, parts)) return;
        if (TryHandleHistoryCommand(verb, parts)) return;
        if (TryHandleDialogueCommand(verb, parts)) return;
        if (TryHandlePawnMindCommand(verb, parts)) return;
        if (TryHandlePhysicsAndMathCommand(verb, parts)) return;
        if (TryHandleProjectGodSitesCommand(verb, parts)) return;
        if (TryHandleTeleportCommand(verb, parts)) return;
        if (TryHandleWorldCommand(verb, parts)) return;
        if (TryHandlePressurizedHydrologyCommand(verb, parts)) return;
        if (TryHandlePhysicsCommand(verb, parts)) return;
        if (TryHandleRenderingCommand(verb, parts)) return;
        if (TryHandleColonyCommand(verb, parts)) return;
        if (TryHandleCreatureCommand(verb, parts)) return;
        if (TryHandleItemCommand(verb, parts)) return;
        if (TryHandleSiegeCommand(verb, parts)) return;
        if (TryHandleFoveaCommand(verb, parts)) return;
        if (TryHandleMachineCommand(verb, parts)) return;
        if (TryHandleAudioCommand(verb, parts)) return;
        if (TryHandleDebugCommand(verb, parts)) return;
        if (TryHandleFaithCommand(verb, parts)) return;
        if (TryHandleCombatCommand(verb, parts)) return;
        if (TryHandleFateCommand(verb, parts)) return;
        if (TryHandleCompanionCommand(verb, parts)) return;
        if (TryHandleGrappleCommand(verb, parts)) return;
        if (TryHandleCastleCommand(verb, parts)) return;
        if (TryHandleCrabCommand(verb, parts)) return;
        if (TryHandlePossessionCommand(verb, parts)) return;
        if (TryHandleSimBotObserverCommand(verb, parts)) return;
        if (TryHandleSkyIslandCommand(verb, parts)) return;
        if (TryHandleOceanCommand(verb, parts)) return;
        if (TryHandlePhase4Command(verb, parts)) return;
        if (TryHandleCollectorOrbCommand(verb, parts)) return;
        if (TryHandlePhaseEMobileMountsCommand(verb, parts)) return;
        if (TryHandlePhaseEFoveatedLodCommand(verb, parts)) return;
        if (TryHandleOrbProgressionCommand(verb, parts)) return;
        if (TryHandleTimelineAndHostLockCommand(verb, parts)) return;
        if (TryHandleCodexAndConspiracyCommand(verb, parts)) return;
        if (TryHandlePortalsAndGuildCommand(verb, parts)) return;
        if (TryHandleCampfireAndAbyssCommand(verb, parts)) return;
        if (TryHandleManaBossArenaCommand(verb, parts)) return;
        if (TryHandleHollowEarthDimensionCommand(verb, parts)) return;
        if (TryHandleCd5To10AndOceanCommand(verb, parts)) return;
        if (TryHandleHollowPortalBridgeCommand(verb, parts)) return;
        if (TryHandleRadialHollowEarthCommand(verb, parts)) return;
        if (TryHandleHospitalCommand(cmd)) return;
        if (TryHandleWorkOrdersHvacCommand(cmd)) return;
        if (TryHandleEcologyBridgeCommand(cmd)) return;
        if (TryHandleMindBridgeCommand(cmd)) return;
        if (TryHandleClusterCollapseCommand(cmd)) return;
        if (TryHandlePerspectiveGroundedCommand(cmd)) return;
        if (TryHandleMultiverseEconomyCommand(cmd)) return;
        if (TryHandlePlanetaryCollisionCommand(cmd)) return;
        if (verb == "/airshipcrew" && HandleCoopAirshipCommand(parts)) return;
        if (verb == "/gatesync" && HandleGateSyncCommand(parts)) return;
        if (verb == "/beacon" && HandleOrbitalBeaconCommand(parts)) return;
        if (verb == "/seismic" && HandleTectonicSeismicCommand(parts)) return;
        if (verb == "/monorail" && HandleMagneticMonorailCommand(parts)) return;
        if (verb == "/sonar" && HandleAbyssalSonarCommand(parts)) return;
        if (verb == "/turbine" && HandleGeothermalTurbinesCommand(parts)) return;
        if (verb == "/mycelium" && HandleMyceliumTelegraphCommand(parts)) return;
        if (verb == "/cryopipe" && HandleCryogenicBrinePipesCommand(parts)) return;
        if (verb == "/piezo" && HandlePiezoResonatorsCommand(parts)) return;
        if (verb == "/precipitator" && HandleElectrostaticPrecipitatorsCommand(parts)) return;
        if ((verb == "/cavesonar" || verb == "/acousticsonar") && HandleAcousticCavernSonarCommand(parts)) return;
        if (verb == "/peltier" && HandleThermoelectricPeltierCoolersCommand(parts)) return;
        if ((verb == "/sporelantern" || verb == "/sporelanterns") && HandleBioluminescentSporeLanternsCommand(parts)) return;
        if (verb == "/mhdpump" && HandleMagnetohydrodynamicBrinePumpsCommand(parts)) return;
        if ((verb == "/whistle" || verb == "/barowhistle") && HandleBarometricCavernWhistlesCommand(parts)) return;
        if (verb == "/maglev" && HandleSuperconductingFluxLevitationCommand(parts)) return;
        if (verb == "/precipitate" && HandleGeochemicalMineralPrecipitatorsCommand(parts)) return;
        if (verb == "/magnetocaloric" && HandleMagnetocaloricCryoRegeneratorsCommand(parts)) return;
        if (verb == "/tribo" && HandleTriboelectricDustHarvestersCommand(parts)) return;
        if (verb == "/thermoacoustic" && HandleThermoacousticCryocoolersCommand(parts)) return;
        if (verb == "/piezodamper" && HandlePiezomagneticStrainDampersCommand(parts)) return;
        if (verb == "/mrarrestor" && HandleMagnetorheologicalShockArrestorsCommand(parts)) return;
        if (verb == "/thermogalvanic" && HandleThermogalvanicBrineCellsCommand(parts)) return;
        if (verb == "/magnetopump" && HandleMagnetostrictiveAcousticPumpsCommand(parts)) return;
        if (verb == "/superfluid" && HandleCryogenicSuperfluidHeatpipesCommand(parts)) return;
        if (HandleMultiplayerPortalCommand(parts)) return;
        if (!isSlashCommand && TryHandleVoiceCommandFallback(dispatchCmd)) return;
        if (TryAnswerUnknownVoiceLine(cmd)) return;

        _commandChat?.AddLogMessage($"[color=#888888]Command '{verb}' dispatched. Type /help for directory.[/color]");
    }

    private bool TryHandleVoiceCommandFallback(string cleanedCmd)
    {
        ParsedVoiceCommand parsed = _voiceCommandParser.Parse(cleanedCmd);
        if (!parsed.IsRecognized) return false;

        if (TryHandleVoiceAudioCommand(in parsed)) return true;

        switch (parsed.Action)
        {
            case VoiceCommandAction.OrderRetreatToShelter:
                HandleChatCommand("/teleport shelter");
                return true;

            case VoiceCommandAction.RequestTacticalReport:
                HandleChatCommand("/logistics");
                return true;

            case VoiceCommandAction.SetStorytellerPacing:
                HandleChatCommand("/storyteller");
                return true;

            default:
            {
                ulong microTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
                if (_voiceCommandParser.TryTranslateToDirective(parsed, microTick, out var directive))
                {
                    _narrativeEventSink?.EnqueueDirective(in directive);
                }
                _commandChat?.AddLogMessage($"[color=#b388ff]🗣 Voice Command:[/color] {parsed.IntentKey} ({parsed.Action}) <- \"{cleanedCmd}\"");
                return true;
            }
        }
    }
}
