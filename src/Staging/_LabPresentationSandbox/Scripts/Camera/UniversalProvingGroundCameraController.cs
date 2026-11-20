using System;
using System.IO;
using Godot;

namespace Chimera.LabSandbox.Camera;

/// <summary>
/// Universal Law VIII Proving Ground Camera Controller for Project Chimera & Isolated Design Labs.
/// Provides a consistent, unified input & navigation scheme across all 3D proving ground scenes:
/// - WASD + Space/Ctrl: Authoritative 6-DOF locomotion (Fly & Walk)
/// - Shift: Sprint boost (2.5x speed)
/// - Right-Click / Left-Click: Toggle mouse freelook capture
/// - V / F5: Toggle Hero First-Person vs Turntable Orbit mode
/// - P: Toggle simulation pause/unpause
/// - F12: Instant hardware proof screenshot capture
/// - Esc: Release mouse cursor
/// </summary>
public partial class UniversalProvingGroundCameraController : Node
{
    private Camera3D _camera = null!;
    private string _scenarioName = "Proving Ground";
    private string _proofOutputDir = "";

    // Camera Navigation State
    private bool _isOrbitMode = false;
    private Vector3 _focalPoint = Vector3.Zero;
    private float _orbitDistance = 45.0f;
    private float _cameraYaw = 0f;
    private float _cameraPitch = -0.20f;
    private bool _mouseCaptured = false;

    // Movement Parameters (Law VIII compliant)
    public float BaseMoveSpeed { get; set; } = 22.0f;
    public float SprintMultiplier { get; set; } = 2.5f;
    public float MouseSensitivity { get; set; } = 0.0025f;

    // Simulation State
    public bool IsSimulationPaused { get; private set; } = false;

    // UI Overlay
    private CanvasLayer? _hudLayer;
    private Label? _controlsLabel;

    public UniversalProvingGroundCameraController() { }

    public UniversalProvingGroundCameraController(
        Camera3D camera,
        string scenarioName = "Proving Ground",
        string proofOutputDir = "",
        Vector3? initialFocalPoint = null,
        float initialOrbitDistance = 45.0f)
    {
        _camera = camera;
        _scenarioName = scenarioName;
        _proofOutputDir = proofOutputDir;
        _focalPoint = initialFocalPoint ?? Vector3.Zero;
        _orbitDistance = initialOrbitDistance;
    }

    public override void _Ready()
    {
        if (_camera == null)
        {
            _camera = GetParent() as Camera3D ?? GetViewport().GetCamera3D();
        }

        if (_camera != null)
        {
            // Derive initial pitch and yaw from current camera rotation
            _cameraPitch = _camera.Rotation.X;
            _cameraYaw = _camera.Rotation.Y;
            if (_focalPoint == Vector3.Zero)
            {
                _focalPoint = _camera.GlobalPosition - _camera.GlobalTransform.Basis.Z * _orbitDistance;
            }
        }

        SetupControlsHud();
    }

    private void SetupControlsHud()
    {
        _hudLayer = new CanvasLayer();
        AddChild(_hudLayer);

        var panel = new Panel
        {
            Position = new Vector2(20, 20),
            Size = new Vector2(520, 68)
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.04f, 0.06f, 0.10f, 0.82f),
            BorderColor = new Color(0.0f, 0.85f, 1.0f, 0.75f),
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6
        };
        panel.AddThemeStyleboxOverride("panel", style);
        _hudLayer.AddChild(panel);

        _controlsLabel = new Label
        {
            Position = new Vector2(32, 26),
            Size = new Vector2(500, 56),
            Text = $"🎮 [{_scenarioName.ToUpperInvariant()}] LAW VIII STANDARD CONTROLS:\n" +
                   "[WASD] Move | [Shift] Sprint | [Space/Ctrl] Up/Down | [Right-Click] Freelook\n" +
                   "[V] Orbit/Hero Mode | [P] Pause Sim | [F12] Screenshot | [Esc] Free Cursor"
        };
        _controlsLabel.AddThemeColorOverride("font_color", new Color(0.85f, 0.95f, 1.0f));
        _controlsLabel.AddThemeFontSizeOverride("font_size", 11);
        _hudLayer.AddChild(_controlsLabel);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_camera == null) return;

        if (_isOrbitMode)
        {
            _cameraYaw += dt * 0.12f;
            UpdateCameraTransform();
            return;
        }

        Vector3 moveDir = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) moveDir += -_camera.GlobalTransform.Basis.Z;
        if (Input.IsKeyPressed(Key.S)) moveDir += _camera.GlobalTransform.Basis.Z;
        if (Input.IsKeyPressed(Key.A)) moveDir += -_camera.GlobalTransform.Basis.X;
        if (Input.IsKeyPressed(Key.D)) moveDir += _camera.GlobalTransform.Basis.X;
        if (Input.IsKeyPressed(Key.Space)) moveDir += Vector3.Up;
        if (Input.IsKeyPressed(Key.Ctrl)) moveDir += Vector3.Down;

        float speed = BaseMoveSpeed;
        if (Input.IsKeyPressed(Key.Shift)) speed *= SprintMultiplier;

        if (moveDir.LengthSquared() > 0.001f)
        {
            _camera.GlobalPosition += moveDir.Normalized() * speed * dt;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_camera == null) return;

        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            switch (keyEvent.Keycode)
            {
                case Key.V:
                case Key.F5:
                    _isOrbitMode = !_isOrbitMode;
                    if (_isOrbitMode)
                    {
                        _focalPoint = _camera.GlobalPosition - _camera.GlobalTransform.Basis.Z * _orbitDistance;
                    }
                    UpdateCameraTransform();
                    GD.Print($"[UniversalCamera] Orbit Mode: {_isOrbitMode}");
                    break;

                case Key.P:
                    IsSimulationPaused = !IsSimulationPaused;
                    GD.Print($"[UniversalCamera] Simulation Paused: {IsSimulationPaused}");
                    break;

                case Key.Escape:
                    _mouseCaptured = false;
                    Input.MouseMode = Input.MouseModeEnum.Visible;
                    break;

                case Key.F12:
                    CaptureProofScreenshot();
                    break;
            }
        }

        if (@event is InputEventMouseButton mouseBtn && mouseBtn.Pressed)
        {
            if (mouseBtn.ButtonIndex == MouseButton.Right || mouseBtn.ButtonIndex == MouseButton.Left)
            {
                _mouseCaptured = !_mouseCaptured;
                Input.MouseMode = _mouseCaptured ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
            }
        }

        if (@event is InputEventMouseMotion mouseMotion && _mouseCaptured && !_isOrbitMode)
        {
            _cameraYaw -= mouseMotion.Relative.X * MouseSensitivity;
            _cameraPitch = Math.Clamp(_cameraPitch - mouseMotion.Relative.Y * MouseSensitivity, -1.45f, 1.45f);
            UpdateCameraTransform();
        }
    }

    private void UpdateCameraTransform()
    {
        if (_isOrbitMode)
        {
            float x = MathF.Cos(_cameraYaw) * _orbitDistance;
            float z = MathF.Sin(_cameraYaw) * _orbitDistance;
            _camera.GlobalPosition = _focalPoint + new Vector3(x, _orbitDistance * 0.42f, z);
            _camera.LookAt(_focalPoint, Vector3.Up);
        }
        else
        {
            _camera.Rotation = new Vector3(_cameraPitch, _cameraYaw, 0f);
        }
    }

    public void CaptureProofScreenshot(string? customFilename = null)
    {
        try
        {
            string filename = customFilename ?? $"screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
            string outDir = string.IsNullOrWhiteSpace(_proofOutputDir)
                ? Path.Combine(OS.GetUserDataDir(), "proofs")
                : _proofOutputDir;

            Directory.CreateDirectory(outDir);
            string fullPath = Path.Combine(outDir, filename);

            var img = GetViewport().GetTexture().GetImage();
            if (img != null)
            {
                img.SavePng(fullPath);
                GD.Print($"[UniversalCamera] Hardware screenshot saved: {fullPath}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[UniversalCamera] Screenshot capture failed: {ex.Message}");
        }
    }
}
