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

    // Automated Debris Test Harness
    private bool _debrisTestMode = false;
    private int _debrisTestTick = 0;
    private int _initFrameDelay = 0;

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

        // 2. Camera setup - Positioned for optimal isometric view of the cantilever and debris landing zone
        _camera = new Camera3D
        {
            Position = new global::Godot.Vector3(7.5f, 13.0f, 19.5f)
        };
        AddChild(_camera);
        _camera.LookAt(new global::Godot.Vector3(6.5f, 4.5f, 5.5f), global::Godot.Vector3.Up);

        // 3. Materials
        _matGranite = new StandardMaterial3D { AlbedoColor = new Color(0.38f, 0.40f, 0.44f), Roughness = 0.85f };
        _matLimestone = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.82f, 0.72f), Roughness = 0.9f };
        _matBasalt = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.14f, 0.16f), Roughness = 0.95f };
        _matIce = new StandardMaterial3D { AlbedoColor = new Color(0.70f, 0.90f, 1.0f, 0.75f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.1f };
        _matMagma = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.35f, 0.05f), EmissionEnabled = true, Emission = new Color(1.0f, 0.35f, 0.05f) };
        _matWater = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.55f, 0.95f, 0.65f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.1f };
        _matRubble = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.55f, 0.22f), Roughness = 0.92f }; // Vibrant terracotta sandstone rubble

        _cubeMesh = new BoxMesh { Size = new global::Godot.Vector3(0.95f, 0.95f, 0.95f) };

        // 4. Mesh container
        _meshContainer = new Node3D();
        AddChild(_meshContainer);

        // 5. HUD Telemetry
        SetupHud();

        // 6. Reset & build scenario
        ResetScenario();

        // 7. Check for CLI arguments
        var args = OS.GetCmdlineUserArgs();
        if (args.Length == 0) args = OS.GetCmdlineArgs();
        foreach (var arg in args)
        {
            if (arg == "--test-debris" || arg == "--auto-capture-debris")
            {
                _debrisTestMode = true;
                _debrisTestTick = 0;
                _continuousPlay = false;
                GD.Print("[UnifiedPhysicsWorld] Automated Debris Test Mode Active! Will record sequence and exit.");
                break;
            }
        }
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
        // Solid Granite support pillar at x = 2
        for (int y = 1; y <= 7; y++)
        {
            _engine.SetCell(2, y, 4, new UniversalCellState(
                (ushort)MaterialId.RockGranite, UniversalCellPhase.Solid, 7, flags: CellFlags.BedrockSupport));
        }
        // Limestone Cantilever Beam at y = 7, x = 3..7 (5 blocks long, unsupported below)
        for (int x = 3; x <= 7; x++)
        {
            _engine.SetCell(x, 7, 4, new UniversalCellState(
                (ushort)MaterialId.RockLimestone, UniversalCellPhase.Solid, 7));
        }

        // C. Feature 2: Thermal Melting Core
        _engine.SetCell(3, 1, 12, new UniversalCellState(
            (ushort)MaterialId.LiquidMagma, UniversalCellPhase.Liquid, 7, temperatureK: 1200));

        _engine.SetCell(4, 1, 12, new UniversalCellState(
            (ushort)MaterialId.SolidIce, UniversalCellPhase.Solid, 7, temperatureK: 250));

        // D. Feature 3: Conservative Fluid Reservoir (x = 11..13, y = 5..9, z = 11..13)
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
        if (_debrisTestMode)
        {
            RunDebrisTestStep();
            return;
        }

        if (_continuousPlay)
        {
            StepSimulation();
        }
    }

    private void RunDebrisTestStep()
    {
        // Allow initial frames to render cleanly to the framebuffer
        if (_debrisTestTick == 0)
        {
            _initFrameDelay++;
            if (_initFrameDelay < 6) return;

            CaptureProofScreenshot("screenshot_debris_01_initial.png");
            GD.Print("[DebrisTest] Frame 01 (Initial Cantilever Arch) captured.");

            // Place heavy basalt load on the cantilever tip to exceed shear yield
            TriggerOverhangCollapse();
            _debrisTestTick = 1;
            return;
        }

        StepSimulation();
        _debrisTestTick++;

        if (_debrisTestTick == 4)
        {
            CaptureProofScreenshot("screenshot_debris_02_rupture.png");
            GD.Print("[DebrisTest] Frame 02 (Stress Rupture into Granular Rubble) captured.");
        }
        else if (_debrisTestTick == 12)
        {
            CaptureProofScreenshot("screenshot_debris_03_falling.png");
            GD.Print("[DebrisTest] Frame 03 (Debris Falling under Gravity) captured.");
        }
        else if (_debrisTestTick == 26)
        {
            CaptureProofScreenshot("screenshot_debris_04_impact.png");
            GD.Print("[DebrisTest] Frame 04 (Ground Impact & Angle-of-Repose Slide) captured.");
        }
        else if (_debrisTestTick == 60)
        {
            CaptureProofScreenshot("screenshot_debris_05_settled.png");
            GD.Print("[DebrisTest] Frame 05 (Settled Stable Talus Pile) captured.");

            int granularCount = 0;
            for (int y = 0; y < _engine.DimY; y++)
            {
                for (int z = 0; z < _engine.DimZ; z++)
                {
                    for (int x = 0; x < _engine.DimX; x++)
                    {
                        var cell = _engine.GetCell(x, y, z);
                        if (cell.IsGranular) granularCount++;
                    }
                }
            }
            GD.Print($"[DebrisTest] Sequence complete! Active Granular Rubble Chunks: {granularCount}, Conserved Mass: {_engine.CalculateTotalMass()}");
            GetTree().Quit(0);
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
                    CaptureProofScreenshot("screenshot_manual_f12.png");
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
        // Detach and clean up previous frame nodes immediately
        var children = _meshContainer.GetChildren();
        for (int i = 0; i < children.Count; i++)
        {
            var c = children[i];
            _meshContainer.RemoveChild(c);
            c.QueueFree();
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
                    // Scale granular rubble chunks based on fragmented mass quantity
                    else if (cell.IsGranular)
                    {
                        float scaleFactor = Math.Max(0.45f, cell.MassQuantity / 7.0f);
                        meshInst.Scale = new global::Godot.Vector3(0.92f * scaleFactor, 0.92f * scaleFactor, 0.92f * scaleFactor);
                        meshInst.Position = new global::Godot.Vector3(x, y - (0.5f * (1.0f - scaleFactor)), z);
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

    public void CaptureProofScreenshot(string filename = "screenshot_unified_physics_user.png")
    {
        var vp = GetViewport();
        var texture = vp?.GetTexture();
        if (texture == null)
        {
            GD.PrintErr("[UnifiedPhysicsWorld] Viewport texture is null!");
            return;
        }

        var image = texture.GetImage();
        if (image == null || image.IsEmpty())
        {
            GD.PrintErr("[UnifiedPhysicsWorld] Viewport image is null or empty!");
            return;
        }

        string globalRes = ProjectSettings.GlobalizePath("res://");
        string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/02_unified_lattice_physics"));
        if (!System.IO.Directory.Exists(targetDir))
        {
            System.IO.Directory.CreateDirectory(targetDir);
        }

        string fullPath = System.IO.Path.Combine(targetDir, filename);
        var err = image.SavePng(fullPath);
        if (err == Error.Ok)
        {
            GD.Print($"[UnifiedPhysicsWorld] Saved visual proof to: {fullPath}");
        }
        else
        {
            GD.PrintErr($"[UnifiedPhysicsWorld] Failed to save screenshot. Error: {err}");
        }
    }
}
