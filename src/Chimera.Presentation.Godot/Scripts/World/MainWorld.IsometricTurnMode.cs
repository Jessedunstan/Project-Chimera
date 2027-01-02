using Chimera.Core.Micro.Combat;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Godot 2D-sprite isometric Commander Turn-Mode &amp; Co-op Pause bridge (REQ-TURN-05).
/// Connects <see cref="IsometricTurnModeController"/> to MainWorld pause state and CommanderOrbit targeting.
/// </summary>
public partial class MainWorld
{
    private readonly IsometricTurnModeController _isometricTurnMode = new();

    public bool IsIsometricTurnPaused => _isometricTurnMode.IsTurnPaused;

    public bool CanManualPauseInCurrentSession() => _isometricTurnMode.CanManualPause;

    public void ConfigureTurnModeSession(SessionPauseAuthority authority, bool turnModeEnabled, float bubbleRadiusMeters = 36.0f)
    {
        _isometricTurnMode.Authority = authority;
        _isometricTurnMode.TurnModeEnabled = turnModeEnabled;
        _isometricTurnMode.CoopTurnBubbleRadiusMeters = bubbleRadiusMeters;
    }

    public void BeginIsometricTurn(int actorId, global::Godot.Vector3 actorPos, global::Godot.Vector3 hostPos, bool isPeerTurn, bool peerConnected = true)
    {
        _isometricTurnMode.BeginTurn(
            _currentSimMicroTick,
            actorId,
            new System.Numerics.Vector3(actorPos.X, actorPos.Y, actorPos.Z),
            new System.Numerics.Vector3(hostPos.X, hostPos.Y, hostPos.Z),
            isPeerTurn,
            peerConnected);

        if (_isometricTurnMode.IsTurnPaused && !_isPaused)
        {
            _isPaused = true;
        }
    }

    public bool TryExecuteIsometricTurnAction(
        int actorId,
        int actionId,
        global::Godot.Vector3 actorPos,
        global::Godot.Vector3 targetPos,
        float effectiveRangeMeters,
        out global::Godot.Vector3 approachStopPos,
        out bool needsApproach)
    {
        var intent = new TurnModeActionIntent
        {
            ActorId = actorId,
            ActionId = actionId,
            ActorPosition = new System.Numerics.Vector3(actorPos.X, actorPos.Y, actorPos.Z),
            TargetPosition = new System.Numerics.Vector3(targetPos.X, targetPos.Y, targetPos.Z),
            EffectiveRangeMeters = effectiveRangeMeters,
            IsValid = 1,
        };

        bool executed = _isometricTurnMode.AutoUnpauseOnAction(
            _currentSimMicroTick,
            in intent,
            out System.Numerics.Vector3 stopVec,
            out needsApproach);

        approachStopPos = new global::Godot.Vector3(stopVec.X, stopVec.Y, stopVec.Z);
        if (executed && _isPaused)
        {
            _isPaused = false;
        }

        return executed;
    }

    public bool HostForceUnpauseTurnMode()
    {
        bool unpaused = _isometricTurnMode.HostForceUnpause(_currentSimMicroTick);
        if (unpaused && _isPaused)
        {
            _isPaused = false;
        }

        return unpaused;
    }

    public bool CancelActionAndEvadeWithSpacebar(global::Godot.Vector3 wasdDir, int evadeTickCost = 18)
    {
        bool evaded = _isometricTurnMode.CancelActionAndTriggerEvade(
            _currentSimMicroTick,
            new System.Numerics.Vector3(wasdDir.X, wasdDir.Y, wasdDir.Z),
            evadeTickCost);

        if (evaded && _isPaused)
        {
            _isPaused = false;
        }

        return evaded;
    }

    public bool ConfirmPartyTurnSlot(int partySlot)
    {
        bool allReady = _isometricTurnMode.ConfirmPartyMemberTurn(_currentSimMicroTick, partySlot);
        if (allReady)
        {
            _isPaused = false;
            _isometricTurnMode.ConsumeRoundReadyCue();
        }

        return allReady;
    }

    private CanvasLayer? _isometricCelInkLayer;
    private ColorRect? _isometricCelInkRect;
    private ShaderMaterial? _isometricCelInkMaterial;
    private bool _isometricCelInkLastVisible;

    /// <summary>
    /// Lazily initializes and toggles the DuneCrawler-style ink-outline + 3-band cel shader overlay
    /// exclusively during locked 2.5D Isometric Commander Mode (Layer 0 so HUD Layer &gt;= 1 stays crisp).
    /// </summary>
    public void UpdateIsometricCelInkOverlay()
    {
        bool active = _cameraController?.IsIsometricDioramaActive == true;

        if (!active && _isometricCelInkLayer == null)
        {
            return;
        }

        if (_isometricCelInkLayer == null)
        {
            var shader = GD.Load<Shader>("res://Shaders/isometric_cel_ink.gdshader");
            if (shader == null)
            {
                return;
            }

            _isometricCelInkMaterial = new ShaderMaterial { Shader = shader };
            _isometricCelInkLayer = new CanvasLayer
            {
                Name = "IsometricCelInkLayer",
                Layer = 0,
                Visible = active
            };
            _isometricCelInkRect = new ColorRect
            {
                Name = "IsometricCelInkRect",
                Color = new Color(1.0f, 1.0f, 1.0f, 1.0f),
                Material = _isometricCelInkMaterial,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = active
            };
            _isometricCelInkRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _isometricCelInkLayer.AddChild(_isometricCelInkRect);
            AddChild(_isometricCelInkLayer);
            _isometricCelInkLastVisible = active;
            return;
        }

        if (_isometricCelInkLastVisible != active)
        {
            _isometricCelInkLastVisible = active;
            _isometricCelInkLayer.Visible = active;
            if (_isometricCelInkRect != null)
            {
                _isometricCelInkRect.Visible = active;
            }
        }
    }
}
