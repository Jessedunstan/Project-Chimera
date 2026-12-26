using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Navigation;
using Chimera.Core.Simulation;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// REQ-PRES-06: Non-interrupting Hero 3rd-person SimBot observer follow.
/// Tracks the active SimBot read-only without mutating or interrupting autonomous SimBotPlaytestHarness / LatentBotHarness
/// / AabbVoxelCollider.Step state. Player WASD, [V], or [F5] exits observer follow cleanly.
/// </summary>
public partial class MainWorld
{
    private const float SimBotObserverPivotHeight = 1.05f;
    private const float SimBotObserverCameraDistance = 4.2f;
    private const float SimBotObserverCameraHeight = 1.15f;
    private const float SimBotObserverMinDistance = 1.2f;
    private const long ObservatoryPeriodicSaveIntervalMs = 30_000;

    private bool _thirdPersonSimBotFollow;
    private int _observedSimBotIndex = -1;

    private readonly object _observatoryPersistGate = new();
    private ChimeraObservatoryEngine? _observatoryPersistentEngine;
    private bool _observatoryPersistenceStarted;
    private bool _observatoryExitHooked;
    private long _lastObservatorySaveUnixMs;
    private int _observatoryFrameCounter;

    /// <summary>True when Hero 3rd-person SimBot observer follow is active.</summary>
    public bool ThirdPersonSimBotFollow => _thirdPersonSimBotFollow;

    /// <summary>
    /// Enables or disables non-interrupting Hero 3rd-person SimBot observer follow.
    /// Auto-spawns a SimBot if none is active yet, and never modifies SimBot autonomous state.
    /// </summary>
    public void SetThirdPersonSimBotFollow(bool enabled)
    {
        if (enabled)
        {
            if (_simBotHarness == null && _simBotSquadHarnesses.Count == 0)
            {
                Vector3 anchor = _cameraController?.HeroPosition ?? _shelterCenterPos;
                InitializeSimBotExplorer(anchor);
            }

            if (Game.GameManager.FollowBotIndexOnStart >= 0)
            {
                _observedSimBotIndex = Game.GameManager.FollowBotIndexOnStart;
            }

            _thirdPersonSimBotFollow = true;
            _cameraController?.SetThirdPersonSimBotFollow(true);
            if (_heroArm != null) _heroArm.Visible = false;
            if (_crosshairLabel != null) _crosshairLabel.Visible = false;
            UpdateThirdPersonSimBotObserverFollow();
            return;
        }

        if (!_thirdPersonSimBotFollow && !(_cameraController?.IsThirdPersonSimBotFollowActive ?? false))
        {
            return;
        }

        _thirdPersonSimBotFollow = false;
        _cameraController?.SetThirdPersonSimBotFollow(false);
        if (_heroArm != null && _cameraController != null)
        {
            bool isArcane = _arcaneHotbarController?.IsArcaneModeActive ?? false;
            _heroArm.Visible = !isArcane && _cameraController.Mode == CameraMode.HeroFirstPerson && !_possessionFollowOn;
        }
        if (_crosshairLabel != null && _cameraController != null)
        {
            _crosshairLabel.Visible = _cameraController.Mode != CameraMode.CommanderOrbit && !_possessionFollowOn && !(_creativeMenu?.IsOpen ?? false) && !(_heroInventoryMenu?.IsOpen ?? false) && !_isPaused;
        }
    }

    /// <summary>
    /// Main thread, each frame in _Process: updates the Hero 3rd-person camera to track the active SimBot read-only,
    /// or exits cleanly when player presses WASD / [V] / [F5].
    /// </summary>
    public void UpdateThirdPersonSimBotObserverFollow()
    {
        EnsureObservatoryPersistenceInitialized();
        StepAndPeriodicSaveObservatoryPersistence();

        if (!_thirdPersonSimBotFollow) return;
        if (_cameraController == null)
        {
            _thirdPersonSimBotFollow = false;
            return;
        }

        bool wasdPressed = !_cameraController.IsUiModalOpen && !_isPaused && (
            Input.IsKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.W) ||
            Input.IsKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.A) ||
            Input.IsKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.S) ||
            Input.IsKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.D) ||
            Input.IsKeyPressed(Key.Up) || Input.IsKeyPressed(Key.Down) ||
            Input.IsKeyPressed(Key.Left) || Input.IsKeyPressed(Key.Right));

        if (wasdPressed || _cameraController.Mode != CameraMode.HeroFirstPerson || !_cameraController.IsThirdPersonSimBotFollowActive)
        {
            SetThirdPersonSimBotFollow(false);
            return;
        }

        SimBotPlaytestHarness? bot = ResolveObservedSimBot();
        if (bot == null)
        {
            SetThirdPersonSimBotFollow(false);
            return;
        }

        if (_heroArm != null) _heroArm.Visible = false;
        if (_crosshairLabel != null) _crosshairLabel.Visible = false;

        // Strictly read-only observation of bot.Position (never mutates SimBotPlaytestHarness / AabbVoxelCollider.Step state).
        SVector3 botPos = bot.Position;
        SVector3 pivot = botPos + new SVector3(0f, SimBotObserverPivotHeight, 0f);
        SVector3 preferred = (-_cameraController.LookDirection * SimBotObserverCameraDistance) + (SVector3.UnitY * SimBotObserverCameraHeight);

        SVector3 offset = preferred;
        if (_voxelWorld != null)
        {
            PossessionCameraBoom.ResolveView(_voxelWorld, pivot, preferred, SimBotObserverMinDistance, PossessionCameraClearance(), out offset);
        }

        ulong tick = _simBotTick == 0 ? 1UL : _simBotTick;
        _cameraController.SetThirdPersonSimBotFollowTarget(
            new Vector3(pivot.X, pivot.Y, pivot.Z),
            tick,
            new Vector3(offset.X, offset.Y, offset.Z));
    }

    private SimBotPlaytestHarness? ResolveObservedSimBot()
    {
        if (_observedSimBotIndex >= 0 && _observedSimBotIndex < _simBotSquadHarnesses.Count)
        {
            return _simBotSquadHarnesses[_observedSimBotIndex];
        }
        if (_simBotHarness != null)
        {
            return _simBotHarness;
        }
        return _simBotSquadHarnesses.Count > 0 ? _simBotSquadHarnesses[0] : null;
    }

    private bool TryGetObservedSimBotPosition(out Vector3 position)
    {
        SimBotPlaytestHarness? bot = ResolveObservedSimBot();
        if (bot == null)
        {
            position = Vector3.Zero;
            return false;
        }
        SVector3 p = bot.Position;
        position = new Vector3(p.X, p.Y, p.Z);
        return true;
    }

    private bool TryGetSimBotObserverStreamingAnchor(out Vector3 anchor)
    {
        if (_thirdPersonSimBotFollow && TryGetObservedSimBotPosition(out anchor))
        {
            return true;
        }
        anchor = Vector3.Zero;
        return false;
    }

    private void HandleSimBotObserverExitOnMovementInput(InputEvent @event)
    {
        if (!_thirdPersonSimBotFollow) return;
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right)
            {
                SetThirdPersonSimBotFollow(false);
            }
        }
    }

    private void ReportSimBotObserverChatStatus(bool active)
    {
        if (active)
        {
            SimBotPlaytestHarness? bot = ResolveObservedSimBot();
            SVector3 p = bot?.Position ?? SVector3.Zero;
            string label = _observedSimBotIndex >= 0 ? $"Squad Bot #{_observedSimBotIndex + 1}" : "SimBot Scout";
            _commandChat?.AddLogMessage($"[color=#00e676]🎥 Hero 3rd-Person SimBot Observer ON:[/color] Following {label} at ({p.X:F1}, {p.Y:F1}, {p.Z:F1}) [read-only; WASD / V / F5 to exit].");
            TriggerAlertBanner($"🎥 Following {label} (WASD/V/F5 to exit)", 3.5f, new Color(0.18f, 0.92f, 1.0f));
        }
        else
        {
            _commandChat?.AddLogMessage("[color=#b0bec5]🎥 Hero 3rd-Person SimBot Observer OFF:[/color] Returned control to Hero view.");
        }
    }

    private bool TryHandleSimBotObserverCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/follow_bot":
            case "follow_bot":
            case "/follow-bot":
            case "follow-bot":
            case "/follow_simbot":
            case "follow_simbot":
            case "/follow-simbot":
            case "follow-simbot":
            case "/followsimbot":
            {
                if (parts.Length > 1)
                {
                    string arg = parts[1].ToLowerInvariant();
                    if (arg is "off" or "stop" or "false")
                    {
                        _observedSimBotIndex = -1;
                        SetThirdPersonSimBotFollow(false);
                        ReportSimBotObserverChatStatus(false);
                        return true;
                    }
                    if (arg is "status")
                    {
                        ReportSimBotObserverChatStatus(_thirdPersonSimBotFollow);
                        return true;
                    }
                    if (arg is "on" or "start" or "true")
                    {
                        _observedSimBotIndex = -1;
                        SetThirdPersonSimBotFollow(true);
                        ReportSimBotObserverChatStatus(true);
                        return true;
                    }
                    if (int.TryParse(arg, out int idx))
                    {
                        if (_simBotSquadHarnesses.Count == 0 && idx > 0)
                        {
                            SpawnLiveSimBotSquad(Math.Max(1, idx));
                        }
                        _observedSimBotIndex = (idx >= 1 && idx <= _simBotSquadHarnesses.Count) ? idx - 1 : -1;
                        SetThirdPersonSimBotFollow(true);
                        ReportSimBotObserverChatStatus(true);
                        return true;
                    }
                }

                bool nextState = !_thirdPersonSimBotFollow;
                if (!nextState) _observedSimBotIndex = -1;
                SetThirdPersonSimBotFollow(nextState);
                ReportSimBotObserverChatStatus(nextState);
                return true;
            }

            case "/observatory_save":
            case "observatory_save":
            {
                EnsureObservatoryPersistenceInitialized();
                bool saved = SaveObservatoryPersistentState();
                _commandChat?.AddLogMessage(saved
                    ? $"[color=#00e676]💾 Observatory persistent state saved to {ResolveObservatoryMemoryPath()}[/color]"
                    : "[color=#ffb74d]⏳ Observatory persistent host is still initializing; try again shortly.[/color]");
                return true;
            }

            case "/observatory_status":
            case "observatory_status":
            {
                EnsureObservatoryPersistenceInitialized();
                lock (_observatoryPersistGate)
                {
                    if (_observatoryPersistentEngine == null)
                    {
                        _commandChat?.AddLogMessage("[color=#ffb74d]⏳ Observatory persistent host initializing...[/color]");
                    }
                    else
                    {
                        var eng = _observatoryPersistentEngine;
                        _commandChat?.AddLogMessage(
                            $"[color=#00e5ff]🔭 Observatory Persistence:[/color] tick={eng.CurrentTick}, bots={eng.ActiveBotCount}, " +
                            $"memories={eng.PersistentMemoryCount}, policies={eng.DistilledPolicyCount}, " +
                            $"scripts={eng.TotalLockedConceptScripts}/{eng.TotalConceptScripts}.");
                    }
                }
                return true;
            }

            default:
                return false;
        }
    }

    private string ResolveObservatoryMemoryPath()
    {
        return ProjectSettings.GlobalizePath("user://observatory_bot_memory.json");
    }

    private void EnsureObservatoryPersistenceInitialized()
    {
        if (!_observatoryExitHooked)
        {
            _observatoryExitHooked = true;
            TreeExiting += OnObservatorySimBotTreeExiting;
        }

        if (_observatoryPersistenceStarted) return;
        _observatoryPersistenceStarted = true;
        _lastObservatorySaveUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        ulong seed = _config.Seed != 0 ? _config.Seed : ChimeraObservatoryEngine.DefaultTestSeed;
        int anchorX = (int)MathF.Floor(_shelterCenterPos.X);
        int anchorZ = (int)MathF.Floor(_shelterCenterPos.Z);
        string savePath = ResolveObservatoryMemoryPath();

        _ = Task.Run(() =>
        {
            try
            {
                var engine = new ChimeraObservatoryEngine(seed, anchorX, anchorZ, initialBots: 4);
                if (File.Exists(savePath))
                {
                    string json = File.ReadAllText(savePath, Encoding.UTF8);
                    engine.ImportPersistentState(json);
                }
                lock (_observatoryPersistGate)
                {
                    _observatoryPersistentEngine = engine;
                }
            }
            catch
            {
                // Non-fatal: never interrupt Godot main loop on optional persistent memory load failure
            }
        });
    }

    private void StepAndPeriodicSaveObservatoryPersistence()
    {
        _observatoryFrameCounter++;
        bool stepped = false;
        if ((_observatoryFrameCounter & 3) == 0 && Monitor.TryEnter(_observatoryPersistGate))
        {
            try
            {
                if (_observatoryPersistentEngine != null)
                {
                    _observatoryPersistentEngine.StepSingleSimTick();
                    stepped = true;
                }
            }
            finally
            {
                Monitor.Exit(_observatoryPersistGate);
            }
        }

        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (stepped && nowMs - _lastObservatorySaveUnixMs >= ObservatoryPeriodicSaveIntervalMs)
        {
            _lastObservatorySaveUnixMs = nowMs;
            SaveObservatoryPersistentState();
        }
    }

    private bool SaveObservatoryPersistentState()
    {
        string json;
        lock (_observatoryPersistGate)
        {
            if (_observatoryPersistentEngine == null) return false;
            json = _observatoryPersistentEngine.ExportPersistentState();
        }

        try
        {
            string path = ResolveObservatoryMemoryPath();
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json, Encoding.UTF8);
            File.Move(tmp, path, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void OnObservatorySimBotTreeExiting()
    {
        SaveObservatoryPersistentState();
    }
}
