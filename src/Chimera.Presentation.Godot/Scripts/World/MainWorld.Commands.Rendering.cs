using Godot;
using Chimera.Presentation.Godot.Camera;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: the mesher, Z-slice, camera, speed, wireframe and beacons.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for the mesher, Z-slice, camera, speed, wireframe and beacons. Returns true when the verb was one of them.</summary>
    private bool TryHandleRenderingCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/beacons":
            case "beacons":
                if (_beaconManager != null)
                {
                    _beaconManager.BeaconsVisible = !_beaconManager.BeaconsVisible;
                    string stateStr = _beaconManager.BeaconsVisible ? "Visible" : "Hidden";
                    _commandChat?.AddLogMessage($"[color=#00e5ff]📍 Waypoint Beacons:[/color] {stateStr} (Press [B] to toggle).");
                    TriggerAlertBanner($"📍 Waypoint Beacons: {stateStr}", 2.0f, new Color(0.2f, 0.9f, 1.0f));
                }
                break;

            case "/mesher":
            case "mesher":
                if (parts.Length > 1 && parts[1].Equals("smooth", StringComparison.OrdinalIgnoreCase))
                {
                    SwitchToMesher(true);
                }
                else if (parts.Length > 1 && parts[1].Equals("blocky", StringComparison.OrdinalIgnoreCase))
                {
                    SwitchToMesher(false);
                }
                else
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /mesher smooth | /mesher blocky");
                }
                break;

            case "/wireframe":
            case "wireframe":
                _debugOverlayVisible = !_debugOverlayVisible;
                _commandChat?.AddLogMessage($"[System] Diagnostic Wireframe: {_debugOverlayVisible}");
                break;

            case "/speed":
            case "speed":
                if (parts.Length >= 2 && float.TryParse(parts[1], out float spd))
                {
                    if (_cameraController != null)
                    {
                        float clamped = Math.Clamp(spd, 0.2f, 10.0f);
                        _cameraController.HeroMoveSpeed = 4.6f * clamped;
                        _cameraController.HeroSprintSpeed = 6.2f * clamped;
                        _commandChat?.AddLogMessage($"[color=#00e676]Locomotion speed set to {clamped:F2}x[/color]");
                    }
                }
                break;

            case "/slice":
            case "slice":
                if (parts.Length >= 2 && int.TryParse(parts[1], out int sl))
                {
                    _currentSliceY = Mathf.Clamp(sl, -96.0f, 256.0f);
                    _voxelPresentation?.SetSliceY(_currentSliceY);
                    _miningOverlay?.SetSliceY(_currentSliceY);
                    if (_currentSliceY < 200.0f && _cameraController != null)
                    {
                        var capAnchor = _cameraController.Mode == CameraMode.CommanderOrbit
                            ? _cameraController.CommanderTarget
                            : _cameraController.HeroPosition;
                        _voxelPresentation?.UpdateSliceCap(_currentSliceY, capAnchor);
                    }
                    _commandChat?.AddLogMessage($"[color=#00e676]Z-slice plane set to Y={sl}[/color]");
                }
                break;

            case "/camera":
            case "camera":
                if (_cameraController != null)
                {
                    _cameraController.CycleMode();
                    _commandChat?.AddLogMessage($"[color=#00e676]Camera mode toggled to {_cameraController.Mode}[/color]");
                }
                break;

            default:
                return false;
        }

        return true;
    }
}
