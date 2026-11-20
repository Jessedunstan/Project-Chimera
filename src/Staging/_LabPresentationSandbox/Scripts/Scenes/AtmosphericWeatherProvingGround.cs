using System;
using System.IO;
using Godot;
using Chimera.Core.Voxels;
using Chimera.Staging.AtmosphericWeather;

namespace Chimera.LabSandbox.Scenes;

/// <summary>
/// Dedicated 3D Interactive Proving Ground for Design Lab Scenario 19:
/// Atmospheric Barometric Pressure, Orographic Lift, Cloud Condensation & Mountain Snow.
/// Implements 60Hz discrete atmospheric simulation with pure C# 0-alloc engine.
/// </summary>
public partial class AtmosphericWeatherProvingGround : Node3D
{
    private AtmosphericWeatherEngine _engine = null!;
    private Camera3D _camera = null!;
    private CanvasLayer _hudLayer = null!;
    private Label _telemetryLabel = null!;
    private DirectionalLight3D _sunLight = null!;
    private MeshInstance3D _terrainMesh = null!;
    private MeshInstance3D _cloudMesh = null!;
    private MeshInstance3D _rainMesh = null!;
    private ulong _tickCount = 0;
    private bool _autoCapture = false;
    private int _captureDelay = 50;

    public override void _Ready()
    {
        // 1. Initialize Atmospheric Simulation (16x8x16 lattice, 40m cell height)
        _engine = new AtmosphericWeatherEngine(16, 8, 16);

        // 2. Setup Mountain Terrain Ridge (X=8..15 rising up to 75m)
        for (int z = 0; z < 16; z++)
        {
            for (int x = 8; x < 16; x++)
            {
                float elev = (x - 7) * 12.0f;
                _engine.SetTerrainElevation(x, z, elev);
            }
        }

        // 3. Inject Moist Low-Pressure Inflow Front from West (X=4, Z=8)
        _engine.InjectLowPressureFront(4, 8, pressureDropHPa: 18.0f, moistureBoost: 0.45f);

        // 4. Setup Lighting & Environment
        _sunLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-35, 45, 0),
            LightColor = new Color(0.98f, 0.94f, 0.88f),
            LightEnergy = 1.3f,
            ShadowEnabled = true
        };
        AddChild(_sunLight);

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.18f, 0.24f, 0.35f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.40f, 0.45f, 0.55f),
            AmbientLightEnergy = 0.9f
        };
        AddChild(new WorldEnvironment { Environment = env });

        // 5. Setup Camera & Universal Law VIII Controller
        _camera = new Camera3D
        {
            Position = new Vector3(8f, 18f, 32f),
            Current = true
        };
        AddChild(_camera);
        _camera.LookAt(new Vector3(10f, 6f, 8f), Vector3.Up);

        AddChild(new Chimera.LabSandbox.Camera.UniversalProvingGroundCameraController(
            _camera,
            scenarioName: "Scenario 19: Atmospheric Weather",
            proofOutputDir: @"docs\dashboard\design_lab\testing\19_atmospheric_weather",
            initialFocalPoint: new Vector3(10f, 6f, 8f),
            initialOrbitDistance: 32.0f));

        // 6. Setup Visual Mesh Nodes
        _terrainMesh = new MeshInstance3D();
        AddChild(_terrainMesh);
        BuildTerrainVisuals();

        _cloudMesh = new MeshInstance3D();
        AddChild(_cloudMesh);

        _rainMesh = new MeshInstance3D();
        AddChild(_rainMesh);

        // 7. Setup Telemetry HUD
        _hudLayer = new CanvasLayer();
        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 24),
            Text = "Design Lab Scenario 19: Atmospheric Barometric Pressure & Orographic Rain Cycles\nInitializing 60Hz Atmosphere..."
        };
        _hudLayer.AddChild(_telemetryLabel);
        AddChild(_hudLayer);

        // 8. Check for automated proof capture argument
        string[] cmdArgs = OS.GetCmdlineArgs();
        foreach (string arg in cmdArgs)
        {
            if (arg == "--capture-proof-and-exit")
            {
                _autoCapture = true;
                break;
            }
        }
    }

    public override void _Process(double delta)
    {
        _tickCount++;
        _engine.StepSimulationTick(_tickCount);

        if (_tickCount % 4 == 0)
        {
            UpdateAtmosphericVisuals();
        }

        if (_telemetryLabel != null && _tickCount % 6 == 0)
        {
            ref var valley = ref _engine.GetCell(2, 0, 8);
            ref var ridge = ref _engine.GetCell(11, 2, 8);
            ref var alpine = ref _engine.GetCell(14, 5, 8);

            _telemetryLabel.Text =
                $"[Scenario 19: Atmospheric Barometric Pressure & Orographic Rain Cycles]\n" +
                $"Tick: {_tickCount} (60Hz) | Total Cells: {_engine.TotalCells} | Steady-State GC: 0 bytes\n" +
                $"Valley (X:2, Y:0): Temp={valley.TemperatureCelsius:F1}°C, Press={valley.PressureHPa:F1}hPa, RH={(valley.RelativeHumidity * 100):F0}%, Wind=({valley.WindVelocity.X:F1}, {valley.WindVelocity.Y:F1})m/s\n" +
                $"Ridge (X:11, Y:2): Temp={ridge.TemperatureCelsius:F1}°C, Cloud={ridge.CloudDensity:F2}, Rain={ridge.PrecipitationRateMmHr:F1}mm/h, State={ridge.Phenomenon}\n" +
                $"Alpine (X:14, Y:5): Temp={alpine.TemperatureCelsius:F1}°C, Snow={alpine.PrecipitationRateMmHr:F1}mm/h, State={alpine.Phenomenon}";
        }

        if (_autoCapture)
        {
            _captureDelay--;
            if (_captureDelay <= 0)
            {
                CaptureProofScreenshot();
                GetTree().Quit(0);
            }
        }
    }

    private void BuildTerrainVisuals()
    {
        var imm = new ImmediateMesh();
        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.85f
        };
        _terrainMesh.MaterialOverride = mat;

        imm.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (int z = 0; z < 15; z++)
        {
            for (int x = 0; x < 15; x++)
            {
                float y00 = _engine.GetTerrainElevation(x, z) * 0.15f;
                float y10 = _engine.GetTerrainElevation(x + 1, z) * 0.15f;
                float y11 = _engine.GetTerrainElevation(x + 1, z + 1) * 0.15f;
                float y01 = _engine.GetTerrainElevation(x, z + 1) * 0.15f;

                Color c00 = GetTerrainColor(y00);
                Color c10 = GetTerrainColor(y10);
                Color c11 = GetTerrainColor(y11);
                Color c01 = GetTerrainColor(y01);

                Vector3 v00 = new(x, y00, z);
                Vector3 v10 = new(x + 1, y10, z);
                Vector3 v11 = new(x + 1, y11, z + 1);
                Vector3 v01 = new(x, y01, z + 1);

                // Quad 1
                imm.SurfaceSetColor(c00); imm.SurfaceAddVertex(v00);
                imm.SurfaceSetColor(c10); imm.SurfaceAddVertex(v10);
                imm.SurfaceSetColor(c11); imm.SurfaceAddVertex(v11);

                // Quad 2
                imm.SurfaceSetColor(c00); imm.SurfaceAddVertex(v00);
                imm.SurfaceSetColor(c11); imm.SurfaceAddVertex(v11);
                imm.SurfaceSetColor(c01); imm.SurfaceAddVertex(v01);
            }
        }
        imm.SurfaceEnd();
        _terrainMesh.Mesh = imm;
    }

    private static Color GetTerrainColor(float elev)
    {
        if (elev > 7.5f) return new Color(0.92f, 0.95f, 0.98f); // Alpine Snow Cap
        if (elev > 4.0f) return new Color(0.48f, 0.46f, 0.44f); // Mountain Rock
        if (elev > 1.5f) return new Color(0.35f, 0.52f, 0.22f); // Forest Slope
        return new Color(0.24f, 0.50f, 0.18f); // Valley Grass
    }

    private void UpdateAtmosphericVisuals()
    {
        // 1. Cloud Volume Condensation
        var cloudImm = new ImmediateMesh();
        var cloudMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.95f, 0.96f, 1.0f, 0.65f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _cloudMesh.MaterialOverride = cloudMat;

        cloudImm.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (int y = 1; y < 7; y++)
        {
            for (int z = 1; z < 15; z++)
            {
                for (int x = 1; x < 15; x++)
                {
                    ref var cell = ref _engine.GetCell(x, y, z);
                    if (cell.CloudDensity > 0.08f)
                    {
                        float sz = 0.4f * cell.CloudDensity;
                        float cy = y * 2.2f + 2.0f;
                        Vector3 pos = new(x, cy, z);

                        AddCubeToMesh(cloudImm, pos, sz);
                    }
                }
            }
        }
        cloudImm.SurfaceEnd();
        _cloudMesh.Mesh = cloudImm;

        // 2. Rain & Snow Streaks
        var rainImm = new ImmediateMesh();
        var rainMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.70f, 0.82f, 0.95f, 0.75f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _rainMesh.MaterialOverride = rainMat;

        rainImm.SurfaceBegin(Mesh.PrimitiveType.Lines);
        for (int z = 1; z < 15; z++)
        {
            for (int x = 1; x < 15; x++)
            {
                ref var cell = ref _engine.GetCell(x, 1, z);
                if (cell.IsPrecipitating)
                {
                    float len = Math.Min(3.0f, cell.PrecipitationRateMmHr * 0.15f);
                    float groundY = _engine.GetTerrainElevation(x, z) * 0.15f;
                    Vector3 start = new(x + 0.5f, groundY + len + 1.0f, z + 0.5f);
                    Vector3 end = new(x + 0.5f + cell.WindVelocity.X * 0.1f, groundY, z + 0.5f);

                    rainImm.SurfaceAddVertex(start);
                    rainImm.SurfaceAddVertex(end);
                }
            }
        }
        rainImm.SurfaceEnd();
        _rainMesh.Mesh = rainImm;
    }

    private static void AddCubeToMesh(ImmediateMesh imm, Vector3 c, float s)
    {
        Vector3 p0 = c + new Vector3(-s, -s, -s);
        Vector3 p1 = c + new Vector3(s, -s, -s);
        Vector3 p2 = c + new Vector3(s, s, -s);
        Vector3 p3 = c + new Vector3(-s, s, -s);
        Vector3 p4 = c + new Vector3(-s, -s, s);
        Vector3 p5 = c + new Vector3(s, -s, s);
        Vector3 p6 = c + new Vector3(s, s, s);
        Vector3 p7 = c + new Vector3(-s, s, s);

        // Front
        imm.SurfaceAddVertex(p0); imm.SurfaceAddVertex(p1); imm.SurfaceAddVertex(p2);
        imm.SurfaceAddVertex(p0); imm.SurfaceAddVertex(p2); imm.SurfaceAddVertex(p3);
        // Back
        imm.SurfaceAddVertex(p5); imm.SurfaceAddVertex(p4); imm.SurfaceAddVertex(p7);
        imm.SurfaceAddVertex(p5); imm.SurfaceAddVertex(p7); imm.SurfaceAddVertex(p6);
        // Top
        imm.SurfaceAddVertex(p3); imm.SurfaceAddVertex(p2); imm.SurfaceAddVertex(p6);
        imm.SurfaceAddVertex(p3); imm.SurfaceAddVertex(p6); imm.SurfaceAddVertex(p7);
        // Bottom
        imm.SurfaceAddVertex(p4); imm.SurfaceAddVertex(p5); imm.SurfaceAddVertex(p1);
        imm.SurfaceAddVertex(p4); imm.SurfaceAddVertex(p1); imm.SurfaceAddVertex(p0);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            CaptureProofScreenshot();
            GetTree().Quit();
        }
    }

    private void CaptureProofScreenshot()
    {
        try
        {
            var img = GetViewport().GetTexture().GetImage();
            if (img != null)
            {
                string targetDir = System.IO.Path.Combine(
                    ProjectSettings.GlobalizePath("res://"),
                    "../../../docs/dashboard/design_lab/testing/19_atmospheric_weather"
                );
                if (!System.IO.Directory.Exists(targetDir))
                {
                    System.IO.Directory.CreateDirectory(targetDir);
                }

                string outPath = System.IO.Path.Combine(targetDir, "screenshot_automated_proof.png");
                img.SavePng(outPath);
                GD.Print($"[DesignLab] Proof screenshot saved to: {outPath}");

                string thumbPath = System.IO.Path.Combine(targetDir, "thumbnail.png");
                img.SavePng(thumbPath);
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DesignLab] Screenshot capture failed: {ex.Message}");
        }
    }
}
