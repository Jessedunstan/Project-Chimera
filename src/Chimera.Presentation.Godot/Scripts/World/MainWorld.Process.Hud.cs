using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for the crosshair, inventory telemetry, hotbar label, compass and minimap.
/// </summary>
public partial class MainWorld
{
    private Label? _commanderPointerHudLabel;
    private StyleBoxFlat? _commanderPointerHudStyle;
    private string _lastCommanderPointerHudText = string.Empty;
    private byte _lastCommanderPointerHudAccent;

    private int _lastMinimalHotbarSlot = int.MinValue;
    private string? _lastMinimalHotbarActiveName;
    private string? _lastMinimalHotbarItemName;
    private string? _lastMinimalHotbarItemDesc;
    private bool _lastMinimalHotbarCreativeMode;

    private bool _lastCompassValid;
    private bool _lastCompassWasHollow;
    private int _lastCompassX;
    private int _lastCompassY;
    private int _lastCompassZ;
    private int _lastCompassElvenSector = int.MinValue;
    private int _lastCompassHollowSunCentis = int.MinValue;
    private byte _lastCompassHollowSunClass;
    private int _lastCompassHollowGrazers = -1;
    private int _lastCompassHollowPredators = -1;
    private int _lastCompassHollowWaterVol = -1;
    private bool _lastCompassHollowRidden;
    private bool _lastCompassHollowInWater;

    /// <summary>Shows or hides the crosshair and the architect menu.</summary>
    private void UpdateCrosshairAndArchitectMenu()
    {
        bool commanderOrbit = _cameraController != null && _cameraController.Mode == CameraMode.CommanderOrbit;

        if (_crosshairLabel != null && _cameraController != null)
        {
            _crosshairLabel.Visible = !commanderOrbit && !_thirdPersonSimBotFollow && !_possessionFollowOn && !(_creativeMenu?.IsOpen ?? false) && !(_heroInventoryMenu?.IsOpen ?? false) && !_isPaused;
        }

        if (_architectMenu != null && _cameraController != null)
        {
            bool showChronicle = _architectMenu.IsChronicleOpen;
            _architectMenu.Visible = (commanderOrbit || showChronicle) && !(_creativeMenu?.IsOpen ?? false) && !_isPaused;
            _architectMenu.SetCommanderDockVisible(commanderOrbit);
            if (_architectMenu.Visible)
            {
                SyncChoreCouncilHud();
                SyncChronicleBroadsheetHud();
            }
        }

        UpdateCommanderPointerAndFollowHud(commanderOrbit);
    }

    private void EnsureCommanderPointerHudBuilt()
    {
        if (_commanderPointerHudLabel != null) return;
        Node? parent = _landmarkCompassLabel?.GetParent() ?? _minimalHotbarLabel?.GetParent();
        if (parent == null) return;

        _commanderPointerHudStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.067f, 0.075f, 0.098f, 0.88f),
            BorderColor = new Color(0.24f, 0.82f, 0.96f, 0.90f),
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthLeft = 2,
            BorderWidthRight = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 6,
            ContentMarginBottom = 6
        };

        _commanderPointerHudLabel = new Label
        {
            Name = "CommanderPointerFollowHudLabel",
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -460,
            OffsetRight = -16,
            OffsetTop = -84,
            OffsetBottom = -16,
            GrowHorizontal = Control.GrowDirection.Begin,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _commanderPointerHudLabel.AddThemeFontSizeOverride("font_size", 13);
        _commanderPointerHudLabel.AddThemeColorOverride("font_color", new Color(0.94f, 0.96f, 0.98f));
        _commanderPointerHudLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.03f, 0.06f, 0.95f));
        _commanderPointerHudLabel.AddThemeConstantOverride("outline_size", 2);
        _commanderPointerHudLabel.AddThemeStyleboxOverride("normal", _commanderPointerHudStyle);
        parent.AddChild(_commanderPointerHudLabel);
    }

    private void UpdateCommanderPointerAndFollowHud(bool commanderOrbit)
    {
        EnsureCommanderPointerHudBuilt();
        if (_commanderPointerHudLabel == null) return;

        bool show = commanderOrbit && !(_creativeMenu?.IsOpen ?? false) && !_isPaused;
        _commanderPointerHudLabel.Visible = show;
        if (!show) return;

        bool isFollowing = (_cameraController?.IsCommanderFollowActive ?? false) && _commanderFollowTarget.Kind != CommanderEntityKind.None;
        bool isHovering = _hoveredCommanderEntity.Kind != CommanderEntityKind.None;

        string text;
        byte accent;
        if (isFollowing && isHovering)
        {
            text = $"🎯 Following: {_commanderFollowTarget.DisplayName} (WASD/Esc to release)\n👆 Hover: {_hoveredCommanderEntity.DisplayName} ({_hoveredCommanderEntity.Detail}) · Click to Follow";
            accent = 2;
        }
        else if (isFollowing)
        {
            text = $"🎯 Following: {_commanderFollowTarget.DisplayName} (WASD/Esc to release)";
            accent = 2;
        }
        else if (isHovering)
        {
            text = $"👆 Hover: {_hoveredCommanderEntity.DisplayName} ({_hoveredCommanderEntity.Detail}) · Click to Follow";
            accent = 1;
        }
        else
        {
            text = "📍 Commander Pointer · Click any unit to Follow";
            accent = 0;
        }

        if (!string.Equals(_lastCommanderPointerHudText, text, StringComparison.Ordinal))
        {
            _lastCommanderPointerHudText = text;
            _commanderPointerHudLabel.Text = text;
        }

        if (_lastCommanderPointerHudAccent != accent && _commanderPointerHudStyle != null)
        {
            _lastCommanderPointerHudAccent = accent;
            Color border = accent switch
            {
                2 => new Color(1.00f, 0.84f, 0.20f, 0.98f),
                1 => new Color(1.00f, 0.78f, 0.28f, 0.92f),
                _ => new Color(0.24f, 0.82f, 0.96f, 0.85f)
            };
            Color fontCol = accent == 0
                ? new Color(0.86f, 0.93f, 0.98f)
                : new Color(1.00f, 0.93f, 0.66f);
            _commanderPointerHudStyle.BorderColor = border;
            _commanderPointerHudLabel.AddThemeColorOverride("font_color", fontCol);
        }
    }

    /// <summary>Updates the telemetry text of the open hero inventory menu.</summary>
    private void UpdateInventoryTelemetry(string activeName, StrikerGeometry activeStriker, float condPct, float pristineSharpness, float massPct, float cons, float manip)
    {
        if (_heroInventoryMenu != null && _heroInventoryMenu.IsOpen)
        {
            string toolTel = $"Active Tool: [{_activeHotbarSlot}] {activeName} ({activeStriker.MassKg:F2}kg, {massPct:F1}%)\nEdge: {condPct:F1}% (S={activeStriker.SharpnessRatio:F2}/{pristineSharpness:F2}) | Tip: {activeStriker.ContactAreaMm2:F1}mm²\nMom: {activeStriker.MassKg * activeStriker.VelocityMs:F1} N·s | E_k: {0.5f * activeStriker.MassKg * activeStriker.VelocityMs * activeStriker.VelocityMs:F1} J";

            var healthCopy = HeroHealthView(); // the copy that the simulation worker published
            healthCopy.CalculateCapacities(out _, out float moving, out _, out _, out _, out _, out _, out _);
            var heroSomatic = _snapshotBuffer?.Current?.HeroSomaticSummary ?? UnifiedSomaticState.CreateDefault();
            string healthTel = $"{BuildHeroBodyStatusText()}\nHolding: {activeName}\n\nCapacities:\n  Consciousness: {cons * 100:F0}%\n  Manipulation:  {manip * 100:F0}%\n  Moving:        {moving * 100:F0}%\n  Pain:          {healthCopy.Pain * 100:F0}% | Blood: {(1.0f - healthCopy.BloodLoss) * 100:F0}%\n  Somatic Mood:  {heroSomatic.Mood01 * 100:F0}% | Dopamine: {heroSomatic.DopamineLevel01 * 100:F0}%";

            float hunger = _colonistNeeds?.FoodSaturation ?? 0.8f;
            float rest = _colonistNeeds?.RestEnergy ?? 0.9f;
            float joy = _colonistNeeds?.JoyLevel ?? 0.7f;
            float mood = _colonistCurrentMood;
            string breakText = _colonistMental != null && _colonistMental.IsInMentalBreak ? _colonistMental.CurrentDirective.Kind.ToString() : "None";
            string needsTel = $"Needs:\n  Food / Hunger: {hunger * 100:F0}%\n  Rest / Energy: {rest * 100:F0}%\n  Recreation:    {joy * 100:F0}%\n  Mood:          {mood * 100:F0}%\n  Mental Break:  {breakText}\n\nSkills:\n  Mining:        Level 8 (Skilled Striker)\n  Masonry:       Level 6 (Fortification Builder)\n  Blacksmithing: Level 5 (Anvil Reforging)\n  Agriculture:   Level 4 (Spore Cultivator)";

            _heroInventoryMenu.UpdateTelemetry(toolTel, healthTel, needsTel, BuildMaterialBagSummaryText());
        }
    }

    /// <summary>Updates the minimal hotbar label.</summary>
    private void UpdateMinimalHotbarLabel(string activeName)
    {
        if (_minimalHotbarLabel == null) return;

        bool creative = GameManager.IsCreativeMode;
        string? hudItemName = _tactileHotbarHud?.ActiveItem.Name;
        string? hudItemDesc = _tactileHotbarHud?.ActiveItem.Description;
        if (_activeHotbarSlot == _lastMinimalHotbarSlot &&
            creative == _lastMinimalHotbarCreativeMode &&
            string.Equals(activeName, _lastMinimalHotbarActiveName, StringComparison.Ordinal) &&
            string.Equals(hudItemName, _lastMinimalHotbarItemName, StringComparison.Ordinal) &&
            string.Equals(hudItemDesc, _lastMinimalHotbarItemDesc, StringComparison.Ordinal))
        {
            return;
        }

        _lastMinimalHotbarSlot = _activeHotbarSlot;
        _lastMinimalHotbarCreativeMode = creative;
        _lastMinimalHotbarActiveName = activeName;
        _lastMinimalHotbarItemName = hudItemName;
        _lastMinimalHotbarItemDesc = hudItemDesc;

        string itemDesc = _tactileHotbarHud != null ? $"{hudItemName} ({hudItemDesc})" : activeName;
        string invPrompt = creative ? "[E] Creative Palette" : "[E] Inventory";
        _minimalHotbarLabel.Text =
            $"Selected: [{_activeHotbarSlot}] {itemDesc} | [L-Click] Strike/Mine | [R-Click] Place/Use | {invPrompt} | [V/F5] Camera | [B] Beacons | [F4] Scenarios";
    }

    /// <summary>Updates the landmark compass label across both Overworld and Hollow Earth.</summary>
    private void UpdateLandmarkCompass()
    {
        if (_landmarkCompassLabel == null || _cameraController == null) return;

        if (IsRadialHollowEarthActive)
        {
            RadialHollowSnapshotState snap;
            lock (_radialSnapshotLock)
            {
                snap = _radialHollowSnapshot;
            }
            var p = snap.PlayerBody.Position;
            int px = (int)MathF.Round(MathF.Abs(p.X) < 0.5f ? 0f : p.X);
            int py = (int)MathF.Round(MathF.Abs(p.Y) < 0.5f ? 0f : p.Y);
            int pz = (int)MathF.Round(MathF.Abs(p.Z) < 0.5f ? 0f : p.Z);
            int sunCentis = (int)MathF.Round(snap.PlayerSun.SunDot * 100f);
            byte sunClass = (byte)snap.Summary.PlayerSunClassification;
            int grazers = snap.Summary.AliveGrazers;
            int predators = snap.Summary.AlivePredators;
            int waterVol = snap.Summary.TotalWaterVolume;
            bool ridden = _radialFlyingMountSnapshot.IsRidden;
            bool inWater = snap.PlayerBody.IsInWater;

            if (_lastCompassValid &&
                _lastCompassWasHollow &&
                px == _lastCompassX &&
                py == _lastCompassY &&
                pz == _lastCompassZ &&
                sunCentis == _lastCompassHollowSunCentis &&
                sunClass == _lastCompassHollowSunClass &&
                grazers == _lastCompassHollowGrazers &&
                predators == _lastCompassHollowPredators &&
                waterVol == _lastCompassHollowWaterVol &&
                ridden == _lastCompassHollowRidden &&
                inWater == _lastCompassHollowInWater)
            {
                return;
            }

            _lastCompassValid = true;
            _lastCompassWasHollow = true;
            _lastCompassX = px;
            _lastCompassY = py;
            _lastCompassZ = pz;
            _lastCompassHollowSunCentis = sunCentis;
            _lastCompassHollowSunClass = sunClass;
            _lastCompassHollowGrazers = grazers;
            _lastCompassHollowPredators = predators;
            _lastCompassHollowWaterVol = waterVol;
            _lastCompassHollowRidden = ridden;
            _lastCompassHollowInWater = inWater;
            _landmarkCompassLabel.Text = FormatRadialHollowCompassText(in snap);
            return;
        }

        Vector3 heroPos = _cameraController.HeroPosition;
        int hx = (int)MathF.Round(heroPos.X);
        int hy = (int)MathF.Round(heroPos.Y);
        int hz = (int)MathF.Round(heroPos.Z);
        int elvenSector = -1;
        if (_elvenSettlement != null && _cameraController.Camera != null)
        {
            Vector3 to = _elvenHeartTalanPos - heroPos;
            to.Y = 0.0f;
            Vector3 forward = -_cameraController.Camera.GlobalTransform.Basis.Z;
            forward.Y = 0.0f;
            if (to.LengthSquared() < 1.0f || forward.LengthSquared() < 1e-6f)
            {
                elvenSector = 8;
            }
            else
            {
                float angle = MathF.Atan2((forward.X * to.Z) - (forward.Z * to.X), forward.Dot(to));
                elvenSector = ((int)MathF.Round(angle / (MathF.PI / 4.0f)) + 8) % 8;
            }
        }

        if (_lastCompassValid &&
            !_lastCompassWasHollow &&
            hx == _lastCompassX &&
            hy == _lastCompassY &&
            hz == _lastCompassZ &&
            elvenSector == _lastCompassElvenSector)
        {
            return;
        }

        _lastCompassValid = true;
        _lastCompassWasHollow = false;
        _lastCompassX = hx;
        _lastCompassY = hy;
        _lastCompassZ = hz;
        _lastCompassElvenSector = elvenSector;

        Vector3 shelterTarget = _shelterCenterPos;
        Vector3 damTarget = ResolveTestScenarioSpawn("dam") ?? _shelterCenterPos;
        Vector3 talusTarget = ResolveTestScenarioSpawn("talus") ?? _shelterCenterPos;
        Vector3 forgeTarget = ResolveTestScenarioSpawn("forge") ?? _shelterCenterPos;
        Vector3 shaftTarget = ResolveTestScenarioSpawn("shaft") ?? _shelterCenterPos;
        float distDam = heroPos.DistanceTo(damTarget);
        float distTalus = heroPos.DistanceTo(talusTarget);
        float distShelter = heroPos.DistanceTo(shelterTarget);
        float distForge = heroPos.DistanceTo(forgeTarget);
        float distShaft = heroPos.DistanceTo(shaftTarget);
        _landmarkCompassLabel.Text = $"🧭 Pos: ({heroPos.X:F0}, {heroPos.Y:F0}, {heroPos.Z:F0}) | 🏠 Shelter: {distShelter:F0}m | 🌊 Dam: {distDam:F0}m | 🏔️ Talus: {distTalus:F0}m | ⚒️ Forge: {distForge:F0}m | 🕳️ Shaft: {distShaft:F0}m{ElvenGroveCompassText(heroPos)} | [F4] Scenarios";
    }

    /// <summary>Reveals the vision circles and updates the minimap.</summary>
    private void UpdateMiniMapVision()
    {
        if (_cameraController != null && _miniMapHud != null)
        {
            float cameraYaw = _cameraController.Camera?.Rotation.Y ?? 0f;
            Vector3 heroPos = _cameraController.HeroPosition;

            if (_colonyExploration != null)
            {
                _activeVisionCircleCount = 0;
                // 1. Hero avatar vision circle (16m radius)
                _activeVisionCircles[_activeVisionCircleCount++] = new UnitVisionCircle(
                    (int)MathF.Floor(heroPos.X),
                    (int)MathF.Floor(heroPos.Z),
                    16,
                    0);

                // 2. Colonist pawn vision circle (14m radius)
                if (_creatureAgents != null && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
                {
                    _activeVisionCircles[_activeVisionCircleCount++] = new UnitVisionCircle(
                        (int)MathF.Floor(_creatureAgents[4].Position.X),
                        (int)MathF.Floor(_creatureAgents[4].Position.Z),
                        14,
                        1);
                }

                // Batch reveal across 2D colony exploration bitmask
                _colonyExploration.RevealVisionCircles(
                    _activeVisionCircles.AsSpan(0, _activeVisionCircleCount),
                    demotePreviousActive: true);

                _activeVisionCircleCount = AppendVisibleLizardBlips(_activeVisionCircles, _activeVisionCircleCount);
                _miniMapHud.UpdateUnitVisionCircles(_activeVisionCircles.AsSpan(0, _activeVisionCircleCount));
            }

            _miniMapHud.UpdatePlayerTracking(heroPos, cameraYaw);
        }
    }
}
