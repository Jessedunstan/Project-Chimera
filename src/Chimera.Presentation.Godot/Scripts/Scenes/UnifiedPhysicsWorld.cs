using System;
using System.Diagnostics;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Staging.UnifiedPhysics;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Interactive 3D Proving Ground for Scenario 02:
/// The Unified Theory of Voxel Physics — Minimalist Conservative Lattice Engine.
/// 
/// Demonstrates simultaneous:
/// 1. Fluid Flow & Hydrostatic Leveling (Law I)
/// 2. Structural Cantilever Overhang Rupture into Falling Granular Rubble (Law II)
/// 3. Thermal Heat Conduction & Ice Melting into Flowing Liquid Water (Law II)
/// 
/// Controls:
/// [SPACE] Step 1 Discrete Tick (60Hz)
/// [T]     Toggle Continuous Realtime Play / Pause
/// [1]     Trigger Overhang Collapse (Add Basalt Overburden)
/// [2]     Ignite Magma Heat Core (Melt Ice)
/// [3]     Pour Fresh Water Reservoir
/// [R]     Reset Entire Proving Ground
/// [F12]   Capture Verification Screenshot
/// [ESC]   Return to Main Menu
/// </summary>
public partial class UnifiedPhysicsWorld : Node3D
{
    private UniversalPhysicsEngine _engine = null!;
    private Node3D _meshContainer = null!;
    private Label _telemetryLabel = null!;
    private Camera3D _camera = null!;
    private bool _continuousPlay = true;
    private readonly Stopwatch _tickTimer = new();
    private double _lastTickMicroseconds = 0.0;

    // Materials
    private StandardMaterial3D _matGranite = null!;
    private StandardMaterial3D _matLimestone = null!;
    private StandardMaterial3D _matBasalt = null!;
    private StandardMaterial3D _matIce = null!;
    private StandardMaterial3D _matMagma = null!;
    private StandardMaterial3D _matWater = null!;
    private StandardMaterial3D _matRubble = null!;

    private BoxMesh _cubeMesh = null!;

    public override void _Ready()
    {
        // 1. Lighting & Environment
        SetupEnvironment();

        // 2. Camera setup
        _camera = new Camera3D
        {
            Position = new global::Godot.Vector3(8.0f, 14.0f, 22.0f)
        };
        AddChild(_camera);
        _camera.LookAt(new global::Godot.Vector3(8.0f, 5.0f, 8.0f), global::Godot.Vector3.Up);

        // 3. Materials
        _matGranite = new StandardMaterial3D { AlbedoColor = new Color(0.40f, 0.42f, 0.45f), Roughness = 0.8f };
        _matLimestone = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.80f, 0.72f), Roughness = 0.9f };
        _matBasalt = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.18f, 0.20f), Roughness = 0.95f };
        _matIce = new StandardMaterial3D { AlbedoColor = new Color(0.70f, 0.90f, 1.0f, 0.75f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.1f };
        _matMagma = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.35f, 0.05f), EmissionEnabled = true, Emission = new Color(1.0f, 0.35f, 0.05f) };
        _matWater = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.55f, 0.95f, 0.65f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.1f };
        _matRubble = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.45f, 0.35f), Roughness = 0.9f };

        _cubeMesh = new BoxMesh { Size = new global::Godot.Vector3(0.95f, 0.95f, 0.95f) };

        // 4. Mesh container
        _meshContainer = new Node3D();
        AddChild(_meshContainer);

        // 5. HUD Telemetry
        SetupHud();

        // 6. Reset & build scenario
        ResetScenario();
    }

    private void SetupEnvironment()
    {
        var dirLight = new DirectionalLight3D
        {
            Position = new global::Godot.Vector3(20, 30, 20),
            RotationDegrees = new global::Godot.Vector3(-50, 40, 0),
            ShadowEnabled = true
        };
        AddChild(dirLight);

        var worldEnv = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.06f, 0.08f, 0.12f),
                AmbientLightColor = new Color(0.4f, 0.45f, 0.55f),
                AmbientLightEnergy = 0.8f
            }
        };
        AddChild(worldEnv);
    }

    private void SetupHud()
    {
        var canvas = new CanvasLayer();
        AddChild(canvas);

        var panel = new PanelContainer
        {
            Position = new Vector2(16, 16),
            CustomMinimumSize = new Vector2(460, 240)
        };
        canvas.AddChild(panel);

        _telemetryLabel = new Label
        {
            Text = "Unified Theory of Voxel Physics Initializing...",
            AutowrapMode = TextServer.AutowrapMode.Word
        };
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 13);
        panel.AddChild(_telemetryLabel);
    }

    private void ResetScenario()
    {
        _engine = new UniversalPhysicsEngine(16, 16, 16);

        // A. Bedrock Floor (y = 0)
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                _engine.SetCell(x, 0, z, new UniversalCellState(
                    (ushort)MaterialId.RockGranite, UniversalCellPhase.Solid, 7, flags: CellFlags.BedrockSupport));
            }
        }

        // B. Feature 1: Cantilever Arch (x = 2..8, y = 7, z = 4)
        // Pillar at x = 2
        for (int y = 1; y <= 7; y++)
        {
            _engine.SetCell(2, y, 4, new UniversalCellState(
                (ushort)MaterialId.RockGranite, UniversalCellPhase.Solid, 7, flags: CellFlags.BedrockSupport));
        }
        // Beam at y = 7, x = 3..7
        for (int x = 3; x <= 7; x++)
        {
            _engine.SetCell(x, 7, 4, new UniversalCellState(
                (ushort)MaterialId.RockLimestone, UniversalCellPhase.Solid, 7));
        }

        // C. Feature 2: Thermal Melting Core
        // Bedrock containment basin at z = 11..14, x = 2..6
        _engine.SetCell(3, 1, 12, new UniversalCellState(
            (ushort)MaterialId.LiquidMagma, UniversalCellPhase.Liquid, 7, temperatureK: 1200));

        _engine.SetCell(4, 1, 12, new UniversalCellState(
            (ushort)MaterialId.SolidIce, UniversalCellPhase.Solid, 7, temperatureK: 250));

        // D. Feature 3: Conservative Fluid Reservoir (x = 10..13, y = 8..11, z = 10..13)
        for (int y = 5; y <= 9; y++)
        {
            for (int x = 11; x <= 13; x++)
            {
                for (int z = 11; z <= 13; z++)
                {
                    _engine.SetCell(x, y, z, new UniversalCellState(
                        (ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, 7));
                }
            }
        }

        RebuildMeshes();
        UpdateTelemetry();
    }

    public override void _Process(double delta)
    {
        if (_continuousPlay)
        {
            StepSimulation();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            switch (keyEvent.Keycode)
            {
                case Key.Space:
                    StepSimulation();
                    break;
                case Key.T:
                    _continuousPlay = !_continuousPlay;
                    UpdateTelemetry();
                    break;
                case Key.Key1:
                    TriggerOverhangCollapse();
                    break;
                case Key.Key2:
                    IgniteMagmaCore();
                    break;
                case Key.Key3:
                    PourWater();
                    break;
                case Key.R:
                    ResetScenario();
                    break;
                case Key.F12:
                    CaptureProofScreenshot();
                    break;
                case Key.Escape:
                    GetTree().ChangeSceneToFile("res://Scenes/MainMenu.tscn");
                    break;
            }
        }
    }

    private void StepSimulation()
    {
        _tickTimer.Restart();
        _engine.StepTick();
        _tickTimer.Stop();

        _lastTickMicroseconds = _tickTimer.Elapsed.TotalMilliseconds * 1000.0;

        RebuildMeshes();
        UpdateTelemetry();
    }

    private void TriggerOverhangCollapse()
    {
        // Add 3 heavy basalt blocks at tip of cantilever (x = 7, y = 8..10, z = 4)
        for (int y = 8; y <= 10; y++)
        {
            _engine.SetCell(7, y, 4, new UniversalCellState(
                (ushort)MaterialId.RockBasalt, UniversalCellPhase.Solid, 7));
        }
        StepSimulation();
    }

    private void IgniteMagmaCore()
    {
        _engine.SetCell(3, 1, 12, new UniversalCellState(
            (ushort)MaterialId.LiquidMagma, UniversalCellPhase.Liquid, 7, temperatureK: 1600));
        StepSimulation();
    }

    private void PourWater()
    {
        for (int y = 12; y <= 14; y++)
        {
            _engine.SetCell(12, y, 12, new UniversalCellState(
                (ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, 7));
        }
        StepSimulation();
    }

    private void RebuildMeshes()
    {
        // Clear old meshes
        foreach (var child in _meshContainer.GetChildren())
        {
            child.QueueFree();
        }

        // Render each active cell in 3D
        for (int y = 0; y < _engine.DimY; y++)
        {
            for (int z = 0; z < _engine.DimZ; z++)
            {
                for (int x = 0; x < _engine.DimX; x++)
                {
                    var cell = _engine.GetCell(x, y, z);
                    if (cell.IsEmpty) continue;

                    var meshInst = new MeshInstance3D
                    {
                        Mesh = _cubeMesh,
                        Position = new global::Godot.Vector3(x, y, z)
                    };

                    StandardMaterial3D mat = cell.PhaseState switch
                    {
                        UniversalCellPhase.Liquid when cell.MaterialCode == (ushort)MaterialId.LiquidMagma => _matMagma,
                        UniversalCellPhase.Liquid => _matWater,
                        UniversalCellPhase.Granular => _matRubble,
                        _ => (MaterialId)cell.MaterialCode switch
                        {
                            MaterialId.SolidIce => _matIce,
                            MaterialId.RockLimestone => _matLimestone,
                            MaterialId.RockBasalt => _matBasalt,
                            _ => _matGranite
                        }
                    };

                    // Scale liquid height by fractional MassQuantity (0..7)
                    if (cell.IsLiquid)
                    {
                        float heightScale = Math.Max(0.2f, cell.MassQuantity / 7.0f);
                        meshInst.Scale = new global::Godot.Vector3(0.95f, heightScale, 0.95f);
                        meshInst.Position = new global::Godot.Vector3(x, y - (0.5f * (1.0f - heightScale)), z);
                    }

                    meshInst.MaterialOverride = mat;
                    _meshContainer.AddChild(meshInst);
                }
            }
        }
    }

    private void UpdateTelemetry()
    {
        ulong totalMass = _engine.CalculateTotalMass();
        string playStatus = _continuousPlay ? "▶ REALTIME (60Hz)" : "⏸ PAUSED ([SPACE] to Step)";

        _telemetryLabel.Text =
            $"🔬 CHIMERA DESIGN LAB — SCENARIO 02\n" +
            $"Unified Theory of Voxel Physics (Conservative Lattice)\n" +
            $"------------------------------------------------------\n" +
            $"Status: {playStatus}\n" +
            $"Discrete Tick: {_engine.TotalTicksExecuted}\n" +
            $"Tick Latency: {_lastTickMicroseconds:F1} µs ({_lastTickMicroseconds / 1000.0:F3} ms) [Budget: < 1000 µs]\n" +
            $"Conserved Lattice Mass: {totalMass} units (Strict 0-Loss)\n" +
            $"Lattice Dimensions: 16 x 16 x 16 (4,096 cells)\n" +
            $"------------------------------------------------------\n" +
            $"[1] Overhang Load (Trigger Cave-In)\n" +
            $"[2] Ignite Magma Core (Melt Ice Monolith)\n" +
            $"[3] Pour Water Stream | [T] Play/Pause\n" +
            $"[SPACE] Step | [R] Reset | [F12] Screenshot | [ESC] Menu";
    }

    private void CaptureProofScreenshot()
    {
        var image = GetViewport().GetTexture().GetImage();
        string dir = ProjectSettings.GlobalizePath("res://../../docs/dashboard/design_lab/testing/02_unified_lattice_physics/");
        string path = System.IO.Path.Combine(dir, "screenshot_unified_physics_user.png");
        image.SavePng(path);
        GD.Print($"[DesignLab] Captured proof screenshot to: {path}");
    }
}
