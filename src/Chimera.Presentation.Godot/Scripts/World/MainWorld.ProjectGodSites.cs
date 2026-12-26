using System;
using Chimera.Core.Director;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.History;
using Chimera.Core.Physics;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using Godot;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// PROJECT GOD Test Seed Sites &amp; Bot Ride-Along integration (`nature_foundry`, `bot_neuro_arena`,
/// `snow_test`, `geothermal_geyser`, `creature_bestiary`, `TestSeedSiteRegistry`, `TestSeedNavigatorOverlay`).
/// </summary>
public partial class MainWorld
{
    private TestSeedNatureFoundrySite? _natureFoundrySite;
    private TestSeedBotNeuroArenaSite? _botNeuroArenaSite;
    private TestSeedSnowTestSite? _snowTestSite;
    private TestSeedGeothermalGeyserSite? _geothermalGeyserSite;
    private TestSeedCreatureBestiarySite? _creatureBestiarySite;
    private TestSeedOceanWavesSite? _oceanWavesSite;
    private readonly DiegeticChronicleLedger _chronicleLedger = new(32);
    private TestSeedNavigatorOverlay? _testSeedOverlay;

    private string _activeProjectGodSiteId = string.Empty;
    private TestSiteDescriptor? _pendingProjectGodSiteBuild;

    private readonly object _projectGodLock = new();
    private BiologicalImperativeNeuroEngine? _projectGodFollowBotEngine;
    private volatile bool _projectGodFollowAiRequested;
    private volatile bool _projectGodForceSnowWeather;
    private SVector3 _projectGodHeroPosSnapshot;
    private SVector3 _projectGodHeroVelSnapshot;
    private byte _projectGodHeroGroundedSnapshot;
    private ulong _projectGodSeedSnapshot;
    private float _projectGodMoveSpeedSnapshot = 4.6f;
    private float _projectGodJumpVelSnapshot = 8.65f;
    private KinematicInput _projectGodFollowBotIntent = KinematicInput.Idle;

    /// <summary>
    /// Startup hook (`_Ready` in `MainWorld.Startup.cs`): instantiates PROJECT GOD showcase sites,
    /// the [F6] `TestSeedNavigatorOverlay`, and the pure-C# bot ride-along engine.
    /// Skipped when `--radial-hollow-earth` is active.
    /// </summary>
    public void InitProjectGodSites()
    {
        if (_isRadialHollowEarthMode) return;

        _natureFoundrySite = new TestSeedNatureFoundrySite { Name = "TestSeedNatureFoundrySite" };
        AddChild(_natureFoundrySite);

        _botNeuroArenaSite = new TestSeedBotNeuroArenaSite { Name = "TestSeedBotNeuroArenaSite" };
        AddChild(_botNeuroArenaSite);

        _snowTestSite = new TestSeedSnowTestSite { Name = "TestSeedSnowTestSite" };
        AddChild(_snowTestSite);

        _geothermalGeyserSite = new TestSeedGeothermalGeyserSite { Name = "TestSeedGeothermalGeyserSite" };
        AddChild(_geothermalGeyserSite);

        _creatureBestiarySite = new TestSeedCreatureBestiarySite { Name = "TestSeedCreatureBestiarySite" };
        AddChild(_creatureBestiarySite);

        _oceanWavesSite = new TestSeedOceanWavesSite { Name = "TestSeedOceanWavesSite" };
        AddChild(_oceanWavesSite);

        _testSeedOverlay = new TestSeedNavigatorOverlay { Name = "TestSeedNavigatorOverlay" };
        _testSeedOverlay.OnTeleportRequested += TeleportToProjectGodSite;
        _testSeedOverlay.OnChatCommandSubmitted += HandleChatCommand;
        _testSeedOverlay.OnModalStateChanged += (isOpen) =>
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = isOpen || _isPaused;
                if (!isOpen && _cameraController.Mode != CameraMode.CommanderOrbit && !_isPaused)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
            }
        };
        AddChild(_testSeedOverlay);

        lock (_projectGodLock)
        {
            _projectGodSeedSnapshot = _config.Seed != 0 ? _config.Seed : TestSeedSiteRegistry.CanonicalTestSeedHash;
            _projectGodHeroPosSnapshot = _heroKinematicBody.Position;
            _projectGodFollowBotEngine = new BiologicalImperativeNeuroEngine(maxAgents: 2, maxObjects: 0);
            _projectGodFollowBotEngine.SpawnAgent(
                SpeciesArchetype.Humanoid,
                BiologicalSex.Male,
                25.0f,
                _heroKinematicBody.Position,
                _projectGodSeedSnapshot ^ 0xB071UL,
                familyId: 99);
        }
    }

    /// <summary>
    /// Simulation worker hook (`StartSimulationWorker` in `MainWorld.SimulationWorker.cs`):
    /// steps the pure-C# bot ride-along brain at 60Hz with zero SceneTree access.
    /// </summary>
    public void StepProjectGodSites(ulong microTick)
    {
        if (_isRadialHollowEarthMode) return;

        if (_projectGodForceSnowWeather && _weatherEngine != null)
        {
            ref var snowCell = ref _weatherEngine.GetCell(8, 8);
            snowCell.Precipitation = DfPrecipitationType.Snow;
            snowCell.PrecipitationIntensity = 0.95f;
        }

        if (!_projectGodFollowAiRequested) return;

        lock (_projectGodLock)
        {
            if (_projectGodFollowBotEngine == null || _projectGodFollowBotEngine.AgentCount == 0)
            {
                _projectGodFollowBotIntent = KinematicInput.Idle;
                return;
            }

            var botAgent = _projectGodFollowBotEngine.GetAgent(0);
            botAgent.Position = _projectGodHeroPosSnapshot;
            var goalPos = new SVector3(
                _projectGodHeroPosSnapshot.X + MathF.Cos(microTick * 0.015f) * 8.0f,
                _projectGodHeroPosSnapshot.Y,
                _projectGodHeroPosSnapshot.Z + MathF.Sin(microTick * 0.015f) * 8.0f);
            var hazardPos = new SVector3(
                _projectGodHeroPosSnapshot.X - 24.0f,
                _projectGodHeroPosSnapshot.Y - 10.0f,
                _projectGodHeroPosSnapshot.Z - 24.0f);

            _projectGodFollowBotEngine.StepMicroTick(microTick, hazardPos, 290.0f, goalPos, _projectGodSeedSnapshot);
            var bv = botAgent.Velocity;
            float bLen = MathF.Sqrt(bv.X * bv.X + bv.Z * bv.Z);
            var bDir = bLen > 0.05f ? new SVector2(bv.X / bLen, bv.Z / bLen) : SVector2.Zero;
            float actualHorizSq = (_projectGodHeroVelSnapshot.X * _projectGodHeroVelSnapshot.X)
                                + (_projectGodHeroVelSnapshot.Z * _projectGodHeroVelSnapshot.Z);
            bool botJump = _projectGodHeroGroundedSnapshot != 0 && bLen > 0.25f && actualHorizSq < 0.08f;

            _projectGodFollowBotIntent = new KinematicInput(
                moveDirection: bDir,
                jump: botJump,
                dive: false,
                moveSpeed: _projectGodMoveSpeedSnapshot,
                jumpVelocity: _projectGodJumpVelSnapshot,
                gravity: CameraController.DefaultGravity);
        }
    }

    /// <summary>
    /// Frame presentation hook (`_Process` in `MainWorld.Process.cs`):
    /// builds pending sites on arrival, steps active Godot site visual presenters, and updates telemetry.
    /// </summary>
    public void RenderProjectGodSites()
    {
        if (_isRadialHollowEarthMode) return;

        bool followActive = _cameraController?.FollowingAI ?? false;
        _projectGodFollowAiRequested = followActive;
        _projectGodForceSnowWeather = _activeProjectGodSiteId == "snow_test";

        lock (_projectGodLock)
        {
            _projectGodHeroPosSnapshot = _heroKinematicBody.Position;
            _projectGodHeroVelSnapshot = _heroKinematicBody.Velocity;
            _projectGodHeroGroundedSnapshot = (byte)(_heroKinematicBody.IsGrounded ? 1 : 0);
            if (_cameraController != null)
            {
                _projectGodMoveSpeedSnapshot = _cameraController.HeroMoveSpeed;
                _projectGodJumpVelSnapshot = _cameraController.HeroJumpVelocity;
            }
        }

        if (_pendingProjectGodSiteBuild != null && _teleportPrewarm.IsDone && _voxelWorld != null && _stratigraphy != null)
        {
            var pending = _pendingProjectGodSiteBuild;
            _pendingProjectGodSiteBuild = null;
            EnsureProjectGodSiteStamped(pending);
        }

        float dt = (float)GetProcessDeltaTime();
        string siteSummary = string.Empty;

        if (_natureFoundrySite != null && _activeProjectGodSiteId == "nature_foundry")
        {
            _natureFoundrySite.UpdateFrame(dt);
            siteSummary = _natureFoundrySite.LastStatusSummary;
        }

        if (_botNeuroArenaSite != null && _cameraController != null &&
            (_activeProjectGodSiteId == "bot_neuro_arena" ||
             (TestSeedSiteRegistry.TryGetSite(_activeProjectGodSiteId, out var activeSite) && activeSite.IsObsidianCubeArena && _activeProjectGodSiteId != "creature_bestiary")))
        {
            _botNeuroArenaSite.UpdateFrame(dt, _cameraController.HeroPosition, _cameraController.HeroVelocity);
            if (!string.IsNullOrEmpty(_botNeuroArenaSite.TelemetrySummary))
            {
                siteSummary = _botNeuroArenaSite.TelemetrySummary;
                _lastMiningFeedback = siteSummary;
            }
        }

        if (_snowTestSite != null && _activeProjectGodSiteId == "snow_test")
        {
            _snowTestSite.UpdateFrame(dt);
            if (!string.IsNullOrEmpty(_snowTestSite.TelemetrySummary))
            {
                siteSummary = _snowTestSite.TelemetrySummary;
                _lastMiningFeedback = siteSummary;
            }
        }

        if (_geothermalGeyserSite != null && _activeProjectGodSiteId == "geothermal_geyser")
        {
            _geothermalGeyserSite.UpdateFrame(dt);
            if (!string.IsNullOrEmpty(_geothermalGeyserSite.TelemetrySummary))
            {
                siteSummary = _geothermalGeyserSite.TelemetrySummary;
                _lastMiningFeedback = siteSummary;
            }
        }

        if (_creatureBestiarySite != null && _activeProjectGodSiteId == "creature_bestiary")
        {
            _creatureBestiarySite.UpdateFrame(dt);
            if (!string.IsNullOrEmpty(_creatureBestiarySite.TelemetrySummary))
            {
                siteSummary = _creatureBestiarySite.TelemetrySummary;
                _lastMiningFeedback = siteSummary;
            }
        }

        if (_oceanWavesSite != null && _activeProjectGodSiteId == "ocean_waves" &&
            TestSeedSiteRegistry.TryGetSite("ocean_waves", out var oceanSite))
        {
            _oceanWavesSite.UpdateFrame(dt, oceanSite);
            if (!string.IsNullOrEmpty(_oceanWavesSite.TelemetrySummary))
            {
                siteSummary = _oceanWavesSite.TelemetrySummary;
                _lastMiningFeedback = siteSummary;
            }
        }

        if (_testSeedOverlay != null && _testSeedOverlay.IsTelemetryVisible && _cameraController != null)
        {
            var heldProf = _heroArm?.HeldProfile ?? default;
            var ragdoll = _heroArm?.LatestRagdollSnapshot ?? default;
            string heldName = _heroArm?.ToolDisplayName ?? string.Empty;
            _testSeedOverlay.UpdateTelemetry(
                (int)Engine.GetFramesPerSecond(),
                _cameraController.HeroPosition,
                string.IsNullOrEmpty(_activeProjectGodSiteId) ? "spawn" : _activeProjectGodSiteId,
                siteSummary,
                _config.SeedString,
                heldName,
                in heldProf,
                in ragdoll);
        }
    }

    /// <summary>
    /// Supplies AI ride-along locomotion intent during `_PhysicsProcess` when `FollowingAI` is active
    /// and the player is not manually steering.
    /// </summary>
    private KinematicInput ApplyProjectGodFollowBotIntent(KinematicInput intent)
    {
        if (_isRadialHollowEarthMode || _cameraController == null || !_cameraController.FollowingAI)
        {
            return intent;
        }
        if (intent.MoveDirection != SVector2.Zero || intent.Jump || intent.Dive)
        {
            return intent;
        }

        lock (_projectGodLock)
        {
            return _projectGodFollowBotIntent;
        }
    }

    /// <summary>
    /// Routes [LMB] physical axe swings onto swaying Nature Foundry micro-voxel trees when active.
    /// </summary>
    private bool TryApplyProjectGodAxeSwing(Vector3 camPos, Vector3 camFwd, float workSpeed, out float cooldownSeconds)
    {
        cooldownSeconds = 0.22f;
        if (_isRadialHollowEarthMode || _activeProjectGodSiteId != "nature_foundry" || _natureFoundrySite == null)
        {
            return false;
        }

        var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
        float tipVel = MathF.Max(toolStriker.VelocityMs, _heroArm?.LatestRagdollSnapshot.LiveTipVelocityMs ?? toolStriker.VelocityMs);
        float qualityFactor = _heroArm?.HeldProfile.QualityFactor ?? 1.0f;

        if (_natureFoundrySite.TryApplyPhysicalAxeSwing(
            camPos,
            camFwd,
            tipVel,
            qualityFactor,
            out string treeFeedback,
            out float woodHardness01))
        {
            _cameraController?.TriggerHeroActionSwing();
            _heroArm?.TriggerSwing(0.18f);
            _heroArm?.ApplyPhysicalImpactRecoil(woodHardness01, tipVel);
            _placementAudioPlayer?.Play();
            _lastMiningFeedback = treeFeedback;
            cooldownSeconds = Math.Max(0.10f, 0.22f / Math.Max(0.5f, workSpeed));
            return true;
        }
        return false;
    }

    /// <summary>
    /// Handles PROJECT GOD site &amp; bot commands (`/follow_bot`, `/erupt`, `/snowman_test`, `/sites`,
    /// `/chop`, `/tree_wind`, `/tree_regrow`, `/spawn_bot`, `/record_demo`, `/distill_policy`, `/neuro_stats`,
    /// and `/test &lt;project_god_site_id&gt;`).
    /// </summary>
    public bool TryHandleProjectGodSitesCommand(string verb, string[] parts)
    {
        if (_isRadialHollowEarthMode) return false;

        switch (verb)
        {
            case "/follow_bot":
            case "follow_bot":
                if (_cameraController != null)
                {
                    bool next = parts.Length > 1
                        ? !parts[1].Equals("off", StringComparison.OrdinalIgnoreCase) && !parts[1].Equals("false", StringComparison.OrdinalIgnoreCase)
                        : !_cameraController.FollowingAI;
                    _cameraController.SetBotRideAlong(next);
                    _projectGodFollowAiRequested = next;
                    string status = $"Hero Bot Ride-Along: {(next ? "ACTIVE (Mouse-look & camera mode switches preserved)" : "PAUSED (Manual Control)")}";
                    _lastMiningFeedback = status;
                    _testSeedOverlay?.SetChatStatus(status);
                    _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 {status}[/color]");
                    TriggerAlertBanner(status, 3.0f, new Color(0.2f, 0.88f, 1.0f));
                }
                return true;

            case "/sites":
            case "sites":
                if (parts.Length > 1 && parts[1].Equals("hud", StringComparison.OrdinalIgnoreCase))
                {
                    if (_testSeedOverlay != null)
                    {
                        bool nextHud = !_testSeedOverlay.IsTelemetryVisible;
                        _testSeedOverlay.SetTelemetryVisible(nextHud);
                        _commandChat?.AddLogMessage($"[color=#00e5ff]📊 Project God Telemetry HUD: {(nextHud ? "Visible" : "Hidden")}[/color]");
                    }
                    return true;
                }
                if (parts.Length > 1 && parts[1].Equals("list", StringComparison.OrdinalIgnoreCase))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]PROJECT GOD Test Sites (/test <id> or [F6]):[/color] nature_foundry, bot_neuro_arena, snow_test, geothermal_geyser, creature_bestiary, ocean_waves");
                    return true;
                }
                _testSeedOverlay?.ToggleNavigatorModal();
                _commandChat?.AddLogMessage("[color=#00e5ff]🧭 Opening Project God Test Sites Navigator [F6]...[/color]");
                return true;

            case "/erupt":
            case "erupt":
                if (_geothermalGeyserSite != null)
                {
                    string geyserMsg = _geothermalGeyserSite.ExecuteCommand("/erupt");
                    _lastMiningFeedback = geyserMsg;
                    _testSeedOverlay?.SetChatStatus(geyserMsg);
                    _commandChat?.AddLogMessage($"[color=#ff7043]♨️ {geyserMsg}[/color]");
                }
                return true;

            case "/snowman_test":
            case "snowman_test":
                if (_snowTestSite != null)
                {
                    string snowMsg = _snowTestSite.ExecuteCommand("/snowman_test");
                    _lastMiningFeedback = snowMsg;
                    _testSeedOverlay?.SetChatStatus(snowMsg);
                    _commandChat?.AddLogMessage($"[color=#80d8ff]❄️ {snowMsg}[/color]");
                }
                return true;

            case "/chop":
            case "chop":
            case "/tree_wind":
            case "tree_wind":
            case "/tree_regrow":
            case "tree_regrow":
                if (_natureFoundrySite != null && _cameraController != null)
                {
                    string fullCmd = string.Join(' ', parts);
                    if (!fullCmd.StartsWith('/')) fullCmd = "/" + fullCmd;
                    Vector3 aimFwd = _cameraController.Camera != null ? -_cameraController.Camera.GlobalTransform.Basis.Z : Vector3.Forward;
                    string natureMsg = _natureFoundrySite.ExecuteNatureCommand(fullCmd, _cameraController.HeroPosition, aimFwd);
                    _lastMiningFeedback = natureMsg;
                    _testSeedOverlay?.SetChatStatus(natureMsg);
                    _commandChat?.AddLogMessage($"[color=#69f0ae]🌲 {natureMsg}[/color]");
                }
                return true;

            case "/spawn_bot":
            case "spawn_bot":
            case "/record_demo":
            case "record_demo":
            case "/distill_policy":
            case "distill_policy":
            case "/neuro_stats":
            case "neuro_stats":
                if (_botNeuroArenaSite != null && _cameraController != null)
                {
                    string fullCmd = string.Join(' ', parts);
                    if (!fullCmd.StartsWith('/')) fullCmd = "/" + fullCmd;
                    string neuroMsg = _botNeuroArenaSite.ExecuteCommand(fullCmd, _cameraController.HeroPosition);
                    if (!string.IsNullOrEmpty(neuroMsg))
                    {
                        _lastMiningFeedback = neuroMsg;
                        _testSeedOverlay?.SetChatStatus(neuroMsg);
                        _commandChat?.AddLogMessage($"[color=#80d8ff]🧠 {neuroMsg}[/color]");
                    }
                }
                return true;

            case "/test":
            case "test":
                if (parts.Length > 1 && IsProjectGodDirectSiteTarget(parts[1]) && TestSeedSiteRegistry.TryGetSite(parts[1], out var targetSite))
                {
                    TeleportToProjectGodSite(targetSite.Id);
                    return true;
                }
                return false;

            case "/ocean_storm":
            case "ocean_storm":
            case "/ocean_calm":
            case "ocean_calm":
            case "/ship_breach":
            case "ship_breach":
            case "/ship_repair":
            case "ship_repair":
                if (_oceanWavesSite != null)
                {
                    string oceanCmd = verb.StartsWith('/') ? verb : "/" + verb;
                    string oceanMsg = _oceanWavesSite.ExecuteCommand(oceanCmd);
                    if (!string.IsNullOrEmpty(oceanMsg))
                    {
                        _chronicleLedger.Record(_simBotTick, "OCEAN", oceanMsg);
                        _lastMiningFeedback = oceanMsg;
                        _testSeedOverlay?.SetChatStatus(oceanMsg);
                        _commandChat?.AddLogMessage($"[color=#4fc3f7]🌊 {oceanMsg}[/color]");
                        return true;
                    }
                }
                return false;

            case "/council_summon":
            case "council_summon":
                {
                    var heroPos = _heroKinematicBody.Position;
                    string briefing;
                    lock (_choreBarnLock)
                    {
                        briefing = _choreBarnEngine.SummonCouncil(heroPos.X, heroPos.Y, heroPos.Z);
                    }
                    _chronicleLedger.Record(_simBotTick, "COUNCIL", "Summoned 7 pledged companions");
                    _lastMiningFeedback = briefing;
                    _testSeedOverlay?.SetChatStatus(briefing);
                    _commandChat?.AddLogMessage($"[color=#ffd54f]⛺ {briefing}[/color]");
                    return true;
                }

            case "/chore_barn":
            case "chore_barn":
                {
                    string briefing;
                    lock (_choreBarnLock)
                    {
                        briefing = _choreBarnEngine.FormatBriefing();
                    }
                    _lastMiningFeedback = briefing;
                    _testSeedOverlay?.SetChatStatus(briefing);
                    _commandChat?.AddLogMessage($"[color=#ffd54f]🌾 {briefing}[/color]");
                    return true;
                }

            case "/chore":
            case "chore":
                if (parts.Length >= 3 && int.TryParse(parts[1], out int choreIdx) && Enum.TryParse<CompanionChoreType>(parts[2], true, out var choreType))
                {
                    bool assigned;
                    string msg = string.Empty;
                    lock (_choreBarnLock)
                    {
                        assigned = _choreBarnEngine.AssignChore(choreIdx, choreType);
                        if (assigned)
                        {
                            msg = $"Chore Barn: Companion #{choreIdx} ({_choreBarnEngine.Slots[choreIdx].Name}) assigned to {choreType}.";
                        }
                    }
                    if (assigned)
                    {
                        _chronicleLedger.Record(_simBotTick, "CHORE", msg);
                        _lastMiningFeedback = msg;
                        _testSeedOverlay?.SetChatStatus(msg);
                        _commandChat?.AddLogMessage($"[color=#aed581]✅ {msg}[/color]");
                        return true;
                    }
                }
                return false;

            case "/parry":
            case "parry":
                TriggerPhaseEHeroParry();
                if (_heroArm?.RagdollEngine != null)
                {
                    bool raised = _heroArm.RagdollEngine.BeginParryGuard();
                    float staggerSec = 0.0f;
                    bool parried = raised && _heroArm.RagdollEngine.EvaluateIncomingStrikeParry(14.0f, out staggerSec, out _);
                    string msg = parried
                        ? $"PARRY DEFLECTED! Enemy staggered {staggerSec:F2}s | RiposteReady={_heroArm.RagdollEngine.RiposteReady}"
                        : "Parry guard failed (insufficient stamina or guard capacity).";
                    _chronicleLedger.Record(_simBotTick, "COMBAT", msg);
                    _lastMiningFeedback = msg;
                    _testSeedOverlay?.SetChatStatus(msg);
                    _commandChat?.AddLogMessage($"[color=#ffca28]🛡️ {msg}[/color]");
                    return true;
                }
                _commandChat?.AddLogMessage("[color=#80deea]🛡️ Phase E1 Parry:[/color] Hero parry window triggered.");
                return true;

            case "/finisher":
            case "finisher":
                {
                    bool phaseEHit = ExecutePhaseEHeroCounterOrFinisher();
                    bool ragdollFired = _heroArm?.RagdollEngine?.TriggerFinisherStrike(
                        targetStaggered: phaseEHit || PhaseEHeroTraversalCombatTelemetry.BossFinisherVulnerable != 0) ?? false;
                    bool fired = phaseEHit || ragdollFired;
                    string msg = fired
                        ? $"ACTIVE-RAGDOLL FINISHER! High-torque PD strike unleashed (PhaseE={phaseEHit}, Ragdoll={ragdollFired})."
                        : "Finisher unavailable (parry or stagger target first).";
                    _chronicleLedger.Record(_simBotTick, "COMBAT", msg);
                    _lastMiningFeedback = msg;
                    _testSeedOverlay?.SetChatStatus(msg);
                    _commandChat?.AddLogMessage($"[color=#ef5350]⚔️ {msg}[/color]");
                    return true;
                }

            case "/chronicle":
            case "chronicle":
                {
                    string sheet = _chronicleLedger.FormatBroadsheet(4);
                    _lastMiningFeedback = sheet;
                    _testSeedOverlay?.SetChatStatus(sheet);
                    _commandChat?.AddLogMessage($"[color=#fff59d]📜 {sheet}[/color]");
                    return true;
                }

            case "/voice":
            case "voice":
                if (parts.Length > 1)
                {
                    string rawSpeech = string.Join(' ', parts, 1, parts.Length - 1);
                    var parsed = _voiceCommandParser.Parse(rawSpeech);
                    if (parsed.IsRecognized)
                    {
                        if (!TryHandleVoiceAudioCommand(in parsed) &&
                            _voiceCommandParser.TryTranslateToDirective(parsed, _simBotTick, out var directive))
                        {
                            _narrativeEventSink?.EnqueueDirective(in directive);
                        }
                    }
                    else
                    {
                        TryHandleVoiceDirective(rawSpeech);
                    }
                    string voiceMsg = $"Voice->Sim: {parsed.Action} target=({parsed.TargetX},{parsed.TargetY},{parsed.TargetZ}) conf={parsed.Confidence:F2}";
                    _chronicleLedger.Record(_simBotTick, "VOICE", voiceMsg);
                    _lastMiningFeedback = voiceMsg;
                    _testSeedOverlay?.SetChatStatus(voiceMsg);
                    _commandChat?.AddLogMessage($"[color=#80deea]🎙️ {voiceMsg}[/color]");
                    return true;
                }
                return false;

            default:
                return false;
        }
    }

    private static bool IsProjectGodDirectSiteTarget(string arg)
    {
        string lower = arg.Trim().ToLowerInvariant();
        if (lower.StartsWith("custom_bot_", StringComparison.Ordinal)) return true;
        return lower is "nature_foundry" or "foundry" or "nature"
            or "bot_neuro_arena" or "neuro" or "arena" or "imperatives"
            or "snow_test" or "snowman_test"
            or "geothermal_geyser" or "geothermal" or "geyser_site"
            or "creature_bestiary" or "bestiary"
            or "ocean_waves";
    }

    private void TeleportToProjectGodSite(string siteId)
    {
        if (_stratigraphy == null || _voxelWorld == null) return;
        if (!TestSeedSiteRegistry.TryGetSite(siteId, out var site)) return;

        ulong seed = _config.Seed != 0 ? _config.Seed : TestSeedSiteRegistry.CanonicalTestSeedHash;
        var spawnS = TestSeedSiteRegistry.ResolveSafeSiteSpawnPosition(site, _stratigraphy, seed);
        var destPos = new Vector3(spawnS.X, spawnS.Y, spawnS.Z);

        // If the site matches a Chimera native proving ground without a custom PROJECT GOD site node, honor that too
        if (site.Id != "nature_foundry" && site.Id != "bot_neuro_arena" && site.Id != "snow_test"
            && site.Id != "geothermal_geyser" && site.Id != "creature_bestiary" && site.Id != "ocean_waves" && !site.IsObsidianCubeArena)
        {
            var chimeraSpawn = ResolveTestScenarioSpawn(site.Id);
            if (chimeraSpawn.HasValue) destPos = chimeraSpawn.Value;
        }

        _activeProjectGodSiteId = site.Id;
        _pendingProjectGodSiteBuild = site;
        TeleportHero(destPos);

        if (_cameraController != null)
        {
            _cameraController.SetHeroOrientation(
                Mathf.DegToRad(site.DefaultLookYawDeg),
                Mathf.DegToRad(site.DefaultLookPitchDeg));
        }

        _currentSliceY = site.SliceUndergroundOnArrive
            ? MathF.Floor(destPos.Y) + 3.0f
            : VoxelSliceCapRenderer.SliceDisabledSentinel;
        _voxelPresentation?.SetSliceY(_currentSliceY, destPos);
        _voxelPresentation?.UpdateSliceCap(_currentSliceY, destPos);

        // Stamp immediately if prewarm already completed synchronously
        if (_teleportPrewarm.IsDone)
        {
            _pendingProjectGodSiteBuild = null;
            EnsureProjectGodSiteStamped(site);
        }

        _testSeedOverlay?.SetTelemetryVisible(true);
        string msg = $"Teleported to PROJECT GOD site '/test {site.Id}' ({destPos.X:F0}, {destPos.Y:F0}, {destPos.Z:F0})";
        _chronicleLedger.Record(_simBotTick, "SITE", msg);
        _lastMiningFeedback = msg;
        _testSeedOverlay?.SetChatStatus(msg);
        _commandChat?.AddLogMessage($"[color=#00e676]★ {msg}[/color]");
        TriggerAlertBanner($"★ {site.DisplayName}", 3.5f, new Color(0.18f, 0.88f, 1.0f));
    }

    private void EnsureProjectGodSiteStamped(TestSiteDescriptor site)
    {
        if (_voxelWorld == null || _stratigraphy == null) return;

        bool stamped = false;
        if (site.Id == "nature_foundry" && _natureFoundrySite != null)
        {
            stamped = _natureFoundrySite.EnsureSiteBuilt(site, _voxelWorld, _stratigraphy);
        }
        else if ((site.Id == "bot_neuro_arena" || (site.IsObsidianCubeArena && site.Id != "creature_bestiary")) && _botNeuroArenaSite != null)
        {
            stamped = _botNeuroArenaSite.EnsureSiteBuilt(site, _voxelWorld, _stratigraphy);
        }
        else if (site.Id == "snow_test" && _snowTestSite != null)
        {
            stamped = _snowTestSite.EnsureSiteBuilt(site, _voxelWorld, _stratigraphy);
        }
        else if (site.Id == "geothermal_geyser" && _geothermalGeyserSite != null)
        {
            stamped = _geothermalGeyserSite.EnsureSiteBuilt(site, _voxelWorld, _stratigraphy);
        }
        else if (site.Id == "creature_bestiary" && _creatureBestiarySite != null)
        {
            stamped = _creatureBestiarySite.EnsureSiteBuilt(site, _voxelWorld, _stratigraphy);
        }
        else if (site.Id == "ocean_waves" && _oceanWavesSite != null)
        {
            stamped = _oceanWavesSite.EnsureSiteBuilt(site, _voxelWorld, _stratigraphy);
        }

        if (stamped)
        {
            _needsRemesh = true;
            RequestRemesh(RemeshWriter.ChunkStreaming);
        }
    }
}
