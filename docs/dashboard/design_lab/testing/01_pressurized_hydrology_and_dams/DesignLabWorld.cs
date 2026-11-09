using System;
using Godot;
using Chimera.Staging.DwarfFortress.Hydrology;
using Chimera.Staging.DwarfFortress.Materials;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated 3D Interactive Proving Ground for the Chimera Design Lab.
/// Demonstrates Scenario 01: Dual Dam Blowout (4m Hydrostatic Head Pressure vs Dirt & Granite Retaining Walls).
/// Press SPACE to step the fluid simulation and trigger the live dam blowout in 3D!
/// Press F12 to capture a verification screenshot directly to the testing folder.
/// </summary>
public partial class DesignLabWorld : Node3D
{
    private DfPressurizedHydrologyEngine _engine = null!;
    private Label _telemetryLabel = null!;
    private Node3D _meshContainer = null!;
    private GpuParticles3D _debrisParticles = null!;
    private Camera3D _camera = null!;
    private ulong _tickCount = 0;
    private bool _breachTriggered = false;

    // Materials
    private StandardMaterial3D _graniteMat = null!;
    private StandardMaterial3D _dirtMat = null!;
    private StandardMaterial3D _waterMat = null!;
    private StandardMaterial3D _breachedMat = null!;

    public override void _Ready()
    {
        // 1. Setup Lighting & Environment
        SetupEnvironment();

        // 2. Setup Camera
        _camera = new Camera3D
        {
            Position = new Vector3(3.5f, 4.5f, 9.5f)
        };
        AddChild(_camera);
        _camera.LookAt(new Vector3(3.0f, 2.0f, 2.0f), Vector3.Up);

        // 3. Setup Materials
        _graniteMat = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.48f, 0.52f), Roughness = 0.8f };
        _dirtMat = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.28f, 0.18f), Roughness = 0.9f };
        _waterMat = new StandardMaterial3D { AlbedoColor = new Color(0.0f, 0.75f, 0.95f, 0.65f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.1f };
        _breachedMat = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.15f, 0.15f), EmissionEnabled = true, Emission = new Color(0.85f, 0.15f, 0.15f) };

        // 4. Initialize Mesh Container
        _meshContainer = new Node3D();
        AddChild(_meshContainer);

        // 5. Initialize Particles
        SetupDebrisParticles();

        // 6. Build UI HUD
        SetupHud();

        // 7. Initialize Simulation Engine with Scenario 01 (Dual Dam Reservoir)
        ResetScenario();
    }

    private void SetupEnvironment()
    {
        var dirLight = new DirectionalLight3D
        {
            Position = new Vector3(10, 15, 10),
            RotationDegrees = new Vector3(-45, 45, 0),
            ShadowEnabled = true
        };
        AddChild(dirLight);

        var worldEnv = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.05f, 0.07f, 0.10f),
                AmbientLightColor = new Color(0.35f, 0.38f, 0.45f),
                AmbientLightEnergy = 1.0f
            }
        };
        AddChild(worldEnv);
    }

    private void SetupDebrisParticles()
    {
        _debrisParticles = new GpuParticles3D
        {
            Position = new Vector3(3.0f, 1.0f, 2.0f),
            Emitting = false,
            OneShot = true,
            Explosiveness = 0.95f,
            Amount = 40,
            Lifetime = 1.5f
        };

        var particleMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(1.0f, 0.5f, 0.0f),
            Spread = 35.0f,
            InitialVelocityMin = 4.0f,
            InitialVelocityMax = 9.0f,
            Gravity = new Vector3(0, -9.81f, 0)
        };
        _debrisParticles.ProcessMaterial = particleMat;

        var boxMesh = new BoxMesh { Size = new Vector3(0.2f, 0.2f, 0.2f), Material = _dirtMat };
        _debrisParticles.DrawPass1 = boxMesh;
        AddChild(_debrisParticles);
    }

    private void SetupHud()
    {
        var hud = new CanvasLayer();
        _telemetryLabel = new Label
        {
            Position = new Vector2(20, 20),
            Size = new Vector2(650, 220)
        };
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.0f, 0.9f, 1.0f));
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 14);
        hud.AddChild(_telemetryLabel);
        AddChild(hud);
    }

    private void ResetScenario()
    {
        _tickCount = 0;
        _breachTriggered = false;
        _engine = new DfPressurizedHydrologyEngine(7, 6, 7);

        // Floor at y = 0
        for (int x = 0; x < 7; x++)
        {
            for (int z = 0; z < 7; z++)
            {
                _engine.SetSolid(x, 0, z, DfMaterialManifest.MatGranite);
            }
        }

        // Reservoir walls around (2, y, 2) from y = 1 to 4
        // North, South, West = Granite (Shear Yield = 4,800 kPa)
        for (int y = 1; y <= 4; y++)
        {
            _engine.SetSolid(1, y, 2, DfMaterialManifest.MatGranite);
            _engine.SetSolid(2, y, 1, DfMaterialManifest.MatGranite);
            _engine.SetSolid(2, y, 3, DfMaterialManifest.MatGranite);

            // East retaining wall = Soft Dirt Dam (Shear Yield = 25 kPa)
            _engine.SetSolid(3, y, 2, DfMaterialManifest.MatSoilDirt);
        }

        // Fill column (2, y, 2) with 4m water head
        _engine.AddWater(2, 1, 2, 7);
        _engine.AddWater(2, 2, 2, 7);
        _engine.AddWater(2, 3, 2, 7);
        _engine.AddWater(2, 4, 2, 7);

        RebuildVoxelMeshes();
        UpdateTelemetry();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            if (keyEvent.Keycode == Key.Space)
            {
                StepSimulation();
            }
            else if (keyEvent.Keycode == Key.R)
            {
                ResetScenario();
            }
            else if (keyEvent.Keycode == Key.F12)
            {
                CaptureScreenshot();
            }
            else if (keyEvent.Keycode == Key.Escape)
            {
                GetTree().ChangeSceneToFile("res://Scenes/MainMenu.tscn");
            }
        }
    }

    private void StepSimulation()
    {
        _tickCount++;
        _engine.Step(_tickCount);

        ref var dirtWall = ref _engine.GetCell(3, 1, 2);
        if (dirtWall.IsBreached && !_breachTriggered)
        {
            _breachTriggered = true;
            _debrisParticles.Restart();
            _debrisParticles.Emitting = true;
        }

        RebuildVoxelMeshes();
        UpdateTelemetry();
    }

    private void RebuildVoxelMeshes()
    {
        // Clear old meshes
        foreach (var child in _meshContainer.GetChildren())
        {
            child.QueueFree();
        }

        // Render 3D Voxels for Scenario
        for (int x = 0; x < _engine.SizeX; x++)
        {
            for (int y = 0; y < _engine.SizeY; y++)
            {
                for (int z = 0; z < _engine.SizeZ; z++)
                {
                    ref var cell = ref _engine.GetCell(x, y, z);

                    if (cell.IsSolid)
                    {
                        var mat = (cell.MaterialId == DfMaterialManifest.MatSoilDirt) ? _dirtMat : _graniteMat;
                        CreateVoxelMesh(new Vector3(x, y, z), mat, 1.0f);
                    }
                    else if (cell.WaterDepth > 0)
                    {
                        float height = cell.WaterDepth / 7.0f;
                        CreateVoxelMesh(new Vector3(x, y, z), _waterMat, height);
                    }
                }
            }
        }
    }

    private void CreateVoxelMesh(Vector3 pos, Material mat, float height)
    {
        var mi = new MeshInstance3D
        {
            Position = pos + new Vector3(0.5f, height * 0.5f, 0.5f),
            Mesh = new BoxMesh { Size = new Vector3(1.0f, height, 1.0f), Material = mat }
        };
        _meshContainer.AddChild(mi);
    }

    private void UpdateTelemetry()
    {
        ref var baseWater = ref _engine.GetCell(2, 1, 2);
        ref var dirtWall = ref _engine.GetCell(3, 1, 2);
        ref var graniteWall = ref _engine.GetCell(1, 1, 2);

        string breachStatus = dirtWall.IsBreached 
            ? "[!] CATASTROPHIC DIRT DAM BLOWOUT! (Pressure exceeded 25 kPa)" 
            : "[OK] Retaining Pressure (Press SPACE to step simulation)";

        _telemetryLabel.Text = 
            "===================================================================\n" +
            "  CHIMERA DESIGN LAB -- SCENARIO 01: DUAL DAM HYDROSTATIC BLOWOUT  \n" +
            "===================================================================\n" +
            $"Simulation Tick: {_tickCount} | Total Blowouts: {_engine.TotalWallBlowouts}\n" +
            $"Water Base Head Pressure: {baseWater.PressureHeadKPa:F2} kPa (Target: ~39.24 kPa)\n" +
            $"East Dirt Dam (MatSoilDirt):  Yield: 25.0 kPa | Stress: {dirtWall.StructuralStressKPa:F1} kPa | Breached: {dirtWall.IsBreached}\n" +
            $"West Granite Dam (MatGranite): Yield: 4800 kPa | Stress: {graniteWall.StructuralStressKPa:F1} kPa | Breached: {graniteWall.IsBreached}\n" +
            $"Status: {breachStatus}\n" +
            "-------------------------------------------------------------------\n" +
            "Controls: [SPACE] Step Fluid Sim  | [R] Reset | [F12] Screenshot | [ESC] Menu";
    }

    private void CaptureScreenshot()
    {
        var img = GetViewport().GetTexture().GetImage();
        string path = "docs/dashboard/design_lab/testing/01_pressurized_hydrology_and_dams/screenshot_blowout.png";
        img.SavePng(path);
        GD.Print($"[DesignLab] Proving ground screenshot saved to: {path}");
    }
}
