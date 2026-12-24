using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Frame hooks for the crosshair, inventory telemetry, hotbar label, compass and minimap.
/// </summary>
public partial class MainWorld
{
    /// <summary>Shows or hides the crosshair and the architect menu.</summary>
    private void UpdateCrosshairAndArchitectMenu()
    {
        if (_crosshairLabel != null && _cameraController != null)
        {
            _crosshairLabel.Visible = _cameraController.Mode != CameraMode.CommanderOrbit && !_thirdPersonSimBotFollow && !_possessionFollowOn && !(_creativeMenu?.IsOpen ?? false) && !(_heroInventoryMenu?.IsOpen ?? false) && !_isPaused;
        }

        if (_architectMenu != null && _cameraController != null)
        {
            bool commanderOrbit = _cameraController.Mode == CameraMode.CommanderOrbit;
            bool showChronicle = _architectMenu.IsChronicleOpen;
            _architectMenu.Visible = (commanderOrbit || showChronicle) && !(_creativeMenu?.IsOpen ?? false) && !_isPaused;
            _architectMenu.SetCommanderDockVisible(commanderOrbit);
            if (_architectMenu.Visible)
            {
                SyncChoreCouncilHud();
                SyncChronicleBroadsheetHud();
            }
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
            string healthTel = $"{BuildHeroBodyStatusText()}\nHolding: {activeName}\n\nCapacities:\n  Consciousness: {cons * 100:F0}%\n  Manipulation:  {manip * 100:F0}%\n  Moving:        {moving * 100:F0}%\n  Pain:          {healthCopy.Pain * 100:F0}% | Blood: {(1.0f - healthCopy.BloodLoss) * 100:F0}%";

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
        if (_minimalHotbarLabel != null)
        {
            string itemDesc = _tactileHotbarHud != null ? $"{_tactileHotbarHud.ActiveItem.Name} ({_tactileHotbarHud.ActiveItem.Description})" : activeName;
            string invPrompt = GameManager.IsCreativeMode ? "[E] Creative Palette" : "[E] Inventory";
            _minimalHotbarLabel.Text =
                $"Selected: [{_activeHotbarSlot}] {itemDesc} | [L-Click] Strike/Mine | [R-Click] Place/Use | {invPrompt} | [V/F5] Camera | [B] Beacons | [F4] Scenarios";
        }
    }

    /// <summary>Updates the landmark compass label.</summary>
    private void UpdateLandmarkCompass()
    {
        if (_isRadialHollowEarthMode) return;
        if (_landmarkCompassLabel != null && _cameraController != null)
        {
            Vector3 heroPos = _cameraController.HeroPosition;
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
