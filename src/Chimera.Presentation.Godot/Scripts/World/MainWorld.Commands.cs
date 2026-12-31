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
        _overworldGrassDirty = true;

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
        if (IsRadialHollowEarthActive && TryHandleRadialHollowEarthCommand(verb, parts)) return;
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
        if (TryHandleHospitalCommand(cmd)) return;
        if (TryHandleWorkOrdersClimateCommand(cmd)) return;
        if (TryHandleEcologyBridgeCommand(cmd)) return;
        if (TryHandleMindBridgeCommand(cmd)) return;
        if (TryHandleClusterCollapseCommand(cmd)) return;
        if (TryHandlePerspectiveGroundedCommand(cmd)) return;
        if (TryHandleMultiverseEconomyCommand(cmd)) return;
        if (TryHandlePlanetaryCollisionCommand(cmd)) return;
        if (verb == "/airshipcrew" && HandleCoopAirshipCommand(parts)) return;
        if (verb == "/gatesync" && HandleGateSyncCommand(parts)) return;
        if (verb == "/skymirror" && HandleSkyMirrorBeaconCommand(parts)) return;
        if (verb == "/earthloom" && HandleTectonicSeismicCommand(parts)) return;
        if (verb == "/lodestonerail" && HandleLodestoneMinecartRailCommand(parts)) return;
        if (verb == "/soundinghorn" && HandleAbyssalSoundingHornCommand(parts)) return;
        if (verb == "/ventwheel" && HandleMagmaVentPressureWheelsCommand(parts)) return;
        if (verb == "/whispervine" && HandleSporeWhisperVineCommand(parts)) return;
        if (verb == "/frostline" && HandleFrostLineBrineConduitsCommand(parts)) return;
        if (verb == "/quartz" && HandleSingingQuartzResonatorsCommand(parts)) return;
        if (verb == "/sootward" && HandleSootWardRunesCommand(parts)) return;
        if (verb == "/echohorn" && HandleStoneEchoHornCommand(parts)) return;
        if (verb == "/frostrune" && HandleFrostRuneChillersCommand(parts)) return;
        if ((verb == "/sporelantern" || verb == "/sporelanterns") && HandleBioluminescentSporeLanternsCommand(parts)) return;
        if (verb == "/siphon" && HandleLodestoneBrineSiphonsCommand(parts)) return;
        if ((verb == "/whistle" || verb == "/barowhistle") && HandleBarometricCavernWhistlesCommand(parts)) return;
        if (verb == "/levitate" &&
            parts.Length >= 2 &&
            parts[1].ToLowerInvariant() is "status" or "place" or "load" or "quench" or "reset" or "inspect" &&
            HandleAetherLevitationAnchorCommand(parts)) return;
        if (TryHandleElementalMagicCommand(verb, parts, out var magicFeedback))
        {
            if (!string.IsNullOrEmpty(magicFeedback))
            {
                _commandChat?.AddLogMessage($"[color=#64ffda]✨ Elemental Magic:[/color] {magicFeedback}");
            }
            return;
        }
        if (verb == "/crystallize" && HandleAlchemicalBrineCrystallizersCommand(parts)) return;
        if (verb == "/chillwheel" && HandleLodestoneChillWheelsCommand(parts)) return;
        if (verb == "/frictionrune" && HandleFrictionRuneHarvestersCommand(parts)) return;
        if (verb == "/frostchime" && HandleResonantFrostChimesCommand(parts)) return;
        if (verb == "/pillarward" && HandleLodestonePillarWardsCommand(parts)) return;
        if (verb == "/gasket" && HandleQuicksilverRuneGasketsCommand(parts)) return;
        if (verb == "/embercell" && HandleEmberBrineRuneCellsCommand(parts)) return;
        if (verb == "/singpump" && HandleSingingLodestonePumpsCommand(parts)) return;
        if (verb == "/conduit" && HandleGlacialAetherConduitsCommand(parts)) return;
        if (verb == "/stormsail" && HandleAetherStormSailsCommand(parts)) return;
        if (verb == "/heatvalve" && HandleLodestoneHeatValvesCommand(parts)) return;
        if (verb == "/leyline" && HandleRunicLeylineAccumulatorsCommand(parts)) return;
        if (verb == "/tideclock" && HandleAstralTideChronometersCommand(parts)) return;
        if (verb == "/wyrmfire" && HandleWyrmfireBellowsForgeCommand(parts)) return;
        if (verb == "/starbeacon" && HandleStarlightPrismaticBeaconCommand(parts)) return;
        if (verb == "/aqueduct" && HandleMithrilAqueductSiphonsCommand(parts)) return;
        if (verb == "/amberres" && HandleSylvanAmberResonatorCommand(parts)) return;
        if (verb == "/prismgate" && HandleObsidianPrismGateCommand(parts)) return;
        if (verb == "/brinewheel" && HandleGlacierBrineWaterwheelCommand(parts)) return;
        if (verb == "/bellowsorgan" && TryHandleBasaltBellowsCommand(parts)) return;
        if (verb == "/moonstone" && TryHandleMoonstoneDewCommand(parts)) return;
        if (verb == "/cinderkiln" && TryHandleCinderCrucibleCommand(parts)) return;
        if (verb == "/astrolabe" && TryHandleStarIronAstrolabeCommand(parts)) return;
        if (verb == "/tideweir" && TryHandleRunestoneTideWeirCommand(parts)) return;
        if (verb == "/alembic" && TryHandleAmberFumeAlembicCommand(parts)) return;
        if (verb == "/pendulumclock" && TryHandleQuicksilverPendulumClockCommand(parts)) return;
        if (verb == "/slaggranulator" && TryHandleBasaltSlagGranulatorCommand(parts)) return;
        if (verb == "/tuningmonolith" && HandleObsidianTuningMonolithCommand(parts)) return;
        if (verb == "/bellowspump" && HandleMithrilBellowsPumpCommand(parts)) return;
        if (TryHandleGlitchPatrolCommand(verb, parts)) return;
        if (TryHandleRuneforgeSteamHammerCommand(dispatchCmd)) return;
        if (TryHandleGlacialBrineSluiceCommand(dispatchCmd)) return;
        if ((verb == "/kiln" || verb == "/retort") && HandleAetherKilnRetortCommand(parts)) return;
        if ((verb == "/vane" || verb == "/updraft") && HandleBasaltUpdraftVaneCommand(parts)) return;
        if ((verb == "/siphon" || verb == "/magmawheel") && HandleMagmaSiphonWheelCommand(parts)) return;
        if ((verb == "/runebell" || verb == "/wardchime") && TryHandleRunestoneResonanceBellCommand(dispatchCmd)) return;
        if ((verb == "/melee" || verb == "/throw" || verb == "/kick") && TryHandleDirectionalMeleeCommand(verb, parts)) return;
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
