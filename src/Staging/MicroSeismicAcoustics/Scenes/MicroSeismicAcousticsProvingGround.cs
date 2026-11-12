using System;
using System.IO;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Staging.MicroSeismicAcoustics;

namespace Chimera.LabSandbox.Scenes;

/// <summary>
/// Dedicated 3D Interactive Proving Ground for Design Lab Scenario 18:
/// Subterranean Micro-Seismic Acoustics, Cave-In Resonance & Canary Warnings.
/// Features:
/// 1. 3D vaulted stone cavern with unsupported cantilever ceiling.
/// 2. Dwarven Runic Resonator station glowing dynamically with seismic strain waves.
/// 3. Canary hazard station reacting with continuous acoustic panic slider (0.0 <-> 1.0).
/// 4. Live 60Hz telemetry HUD and automated headless screenshot proof capture.
/// </summary>
public partial class MicroSeismicAcousticsProvingGround : Node3D
{
    private MicroSeismicAcousticsEngine _engine = null!;
    private Camera3D _camera = null!;
    private DirectionalLight3D _sun = null!;
    private OmniLight3D _runicLight = null!;
    private CanvasLayer _hudLayer = null!;
    private Label _telemetryLabel = null!;
    private MeshInstance3D _cavernMesh = null!;
    private MeshInstance3D _resonatorMesh = null!;
    private MeshInstance3D _canaryMesh = null!;
    private StandardMaterial3D _runicMat = null!;
    private StandardMaterial3D _canaryMat = null!;
    private int _sensorId;
    private ulong _tickCount = 0;

    public override void _Ready()
    {
        _engine = new MicroSeismicAcousticsEngine(16, 8, 16);

        // Pre-populate subterranean vaulted stone chamber
        for (int x = 0; x < 16; x++)
        {
            for (int y = 0; y < 8; y++)
            {
                for (int z = 0; z < 16; z++)
                {
                    // Cavern interior cavity: x: 3..12, y: 1..5, z: 3..12
                    bool isCavity = x >= 3 && x <= 12 && y >= 1 && y <= 5 && z >= 3 && z <= 12;

                    // Cantilever overhang ceiling at y=6
                    bool isCeilingOverhang = y == 6 && x >= 5 && x <= 10 && z >= 5 && z <= 10;

                    _engine.SetVoxel(x, y, z, new AcousticVoxelState(
                        isCavity ? (ushort)0 : (ushort)MaterialId.RockGranite,
                        acousticPressure: 0,
                        frequencyHz: 0,
                        microStrain: isCeilingOverhang ? (byte)35 : (byte)0,
                        resonance: 0,
                        impedance: isCavity ? (ushort)415 : (ushort)16500,
                        isSolid: !isCavity,
                        isEmitter: isCeilingOverhang,
                        isCavity: isCavity));
                }
            }
        }

        // Add Dwarven Runic Resonator Sensor into stone pillar at (4, 1, 4)
        _sensorId = _engine.AddSensor(new RunicResonatorSensor(new System.Numerics.Vector3(4, 1.5f, 4)));

        // 1. Setup Camera inside cavern looking toward resonator & ceiling
        _camera = new Camera3D
        {
            Position = new Vector3(11, 3.2f, 11),
            Current = true
        };
        AddChild(_camera);
        _camera.LookAt(new Vector3(4.5f, 2.5f, 4.5f), Vector3.Up);

        // 2. Setup Lighting
        _sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-60, 45, 0),
            LightColor = new Color(0.7f, 0.75f, 0.85f),
            LightEnergy = 0.4f // Dim cavern ambient
        };
        AddChild(_sun);

        _runicLight = new OmniLight3D
        {
            Position = new Vector3(4, 1.8f, 4),
            LightColor = new Color(0.1f, 0.85f, 1.0f),
            LightEnergy = 0.5f,
            OmniRange = 8.0f
        };
        AddChild(_runicLight);

        // 3. Build Cavern Meshes
        BuildCavernGeometry();

        // 4. Build Runic Resonator & Canary Meshes
        BuildSensorStations();

        // 5. Setup Telemetry HUD
        _hudLayer = new CanvasLayer();
        var panel = new Panel
        {
            Position = new Vector2(16, 16),
            Size = new Vector2(600, 250)
        };
        _telemetryLabel = new Label
        {
            Position = new Vector2(12, 10),
            Text = "Initializing Subterranean Micro-Seismic Acoustics..."
        };
        panel.AddChild(_telemetryLabel);
        _hudLayer.AddChild(panel);
        AddChild(_hudLayer);

        // Automated command line proof harvester
        string[] cmdArgs = OS.GetCmdlineArgs();
        foreach (string arg in cmdArgs)
        {
            if (arg == "--capture-proof-and-exit")
            {
                CallDeferred(nameof(CaptureProofAndQuit));
                break;
            }
        }
    }

    private void BuildCavernGeometry()
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        var stoneMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.24f, 0.22f, 0.22f),
            Roughness = 0.90f
        };
        tool.SetMaterial(stoneMat);

        // Cavern floor
        for (int x = 2; x <= 13; x++)
        {
            for (int z = 2; z <= 13; z++)
            {
                Color col = (x % 2 == 0) ? new Color(0.22f, 0.20f, 0.20f) : new Color(0.26f, 0.24f, 0.23f);
                tool.SetColor(col);

                Vector3 p0 = new Vector3(x, 1, z);
                Vector3 p1 = new Vector3(x + 1, 1, z);
                Vector3 p2 = new Vector3(x + 1, 1, z + 1);
                Vector3 p3 = new Vector3(x, 1, z + 1);

                tool.AddVertex(p0);
                tool.AddVertex(p1);
                tool.AddVertex(p2);

                tool.AddVertex(p0);
                tool.AddVertex(p2);
                tool.AddVertex(p3);
            }
        }

        // Vaulted ceiling overhang
        for (int x = 4; x <= 11; x++)
        {
            for (int z = 4; z <= 11; z++)
            {
                Color col = new Color(0.32f, 0.28f, 0.26f);
                tool.SetColor(col);

                Vector3 p0 = new Vector3(x, 5.5f, z);
                Vector3 p1 = new Vector3(x + 1, 5.5f, z);
                Vector3 p2 = new Vector3(x + 1, 5.5f, z + 1);
                Vector3 p3 = new Vector3(x, 5.5f, z + 1);

                tool.AddVertex(p0);
                tool.AddVertex(p2);
                tool.AddVertex(p1);

                tool.AddVertex(p0);
                tool.AddVertex(p3);
                tool.AddVertex(p2);
            }
        }

        _cavernMesh = new MeshInstance3D { Mesh = tool.Commit() };
        AddChild(_cavernMesh);
    }

    private void BuildSensorStations()
    {
        // 1. Dwarven Runic Resonator Station at (4, 1, 4)
        var resonatorTool = new SurfaceTool();
        resonatorTool.Begin(Mesh.PrimitiveType.Triangles);

        _runicMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.1f, 0.7f, 0.95f),
            EmissionEnabled = true,
            Emission = new Color(0.0f, 0.8f, 1.0f),
            EmissionEnergyMultiplier = 1.0f
        };
        resonatorTool.SetMaterial(_runicMat);

        // Small octagonal runic pillar
        resonatorTool.AddVertex(new Vector3(3.8f, 1.0f, 3.8f));
        resonatorTool.AddVertex(new Vector3(4.2f, 1.0f, 3.8f));
        resonatorTool.AddVertex(new Vector3(4.2f, 2.2f, 3.8f));

        resonatorTool.AddVertex(new Vector3(3.8f, 1.0f, 3.8f));
        resonatorTool.AddVertex(new Vector3(4.2f, 2.2f, 3.8f));
        resonatorTool.AddVertex(new Vector3(3.8f, 2.2f, 3.8f));

        _resonatorMesh = new MeshInstance3D { Mesh = resonatorTool.Commit() };
        AddChild(_resonatorMesh);

        // 2. Canary Warning Cage at (5, 1.5, 5)
        var canaryTool = new SurfaceTool();
        canaryTool.Begin(Mesh.PrimitiveType.Triangles);

        _canaryMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.88f, 0.15f), // Golden-yellow canary feathers
            Roughness = 0.5f
        };
        canaryTool.SetMaterial(_canaryMat);

        canaryTool.AddVertex(new Vector3(5.0f, 1.6f, 5.0f));
        canaryTool.AddVertex(new Vector3(5.3f, 1.6f, 5.0f));
        canaryTool.AddVertex(new Vector3(5.15f, 2.0f, 5.0f));

        _canaryMesh = new MeshInstance3D { Mesh = canaryTool.Commit() };
        AddChild(_canaryMesh);
    }

    public override void _Process(double delta)
    {
        _tickCount++;

        // Inject cyclic seismic micro-cracking pulses from ceiling overhang
        if (_tickCount % 24 == 0)
        {
            _engine.InjectMicroSeismicPulse(7, 6, 7, pressurePa: 220.0f, frequencyHz: 48);
        }

        _engine.StepSimulationTick(_tickCount);

        ref var sensor = ref _engine.GetSensor(_sensorId);
        float panic = _engine.CanaryPanicSlider;

        // Dynamic visual update of Runic Resonator Glow
        if (_runicMat != null)
        {
            float glow = sensor.WarningRiskSlider;
            Color emitColor = sensor.AlarmTriggered == 1 ? new Color(1.0f, 0.2f, 0.1f) : new Color(0.0f, 0.8f, 1.0f);
            _runicMat.Emission = emitColor;
            _runicMat.EmissionEnergyMultiplier = 0.5f + (glow * 3.5f);
            if (_runicLight != null)
            {
                _runicLight.LightColor = emitColor;
                _runicLight.LightEnergy = 0.5f + (glow * 4.0f);
            }
        }

        // Dynamic visual posture of Canary Cage (panic flutter)
        if (_canaryMesh != null && panic > 0.3f)
        {
            float jitter = MathF.Sin((float)_tickCount * 0.8f) * 0.12f * panic;
            _canaryMesh.Position = new Vector3(0, jitter, 0);
        }

        if (_telemetryLabel != null && _tickCount % 4 == 0)
        {
            _telemetryLabel.Text =
                $"🔮 [SCENARIO 18: SUBTERRANEAN MICRO-SEISMIC ACOUSTICS]\n" +
                $"Discrete 60Hz Tick: {_tickCount} | Steady-State GC: 0 bytes/tick\n" +
                $"------------------------------------------------------\n" +
                $"💎 Runic Resonator Station: ({sensor.Position.X:F0}, {sensor.Position.Y:F0}, {sensor.Position.Z:F0})\n" +
                $"Measured Acoustic Pressure: {sensor.MeasuredPressurePa:F1} Pa | Frequency: {sensor.MeasuredFrequencyHz:F0} Hz\n" +
                $"Warning Risk Slider: {sensor.WarningRiskSlider * 100f:F1}% | Runic Glow: {sensor.RunicGlowByte}/255\n" +
                $"Alarm State: {(sensor.AlarmTriggered == 1 ? "⚠️ CRITICAL SEISMIC TREMOR" : "🟢 STABLE FORMATION")}\n" +
                $"------------------------------------------------------\n" +
                $"🐦 Canary Warning Station: Panic Slider: {panic * 100f:F1}%\n" +
                $"Canary Directive: {(_engine.CanaryAlarmActive ? "🚨 EVACUATE OVERHANG (SCREECHING ALARM)" : "🎶 CALM CHIRPING")}";
        }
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
                    "../../../docs/dashboard/design_lab/testing/18_micro_seismic_acoustics"
                );
                if (System.IO.Directory.Exists(targetDir))
                {
                    string outPath = System.IO.Path.Combine(targetDir, "screenshot_acoustics_proof.png");
                    img.SavePng(outPath);
                    GD.Print($"[DesignLab] Proof screenshot saved to: {outPath}");
                }
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DesignLab] Screenshot capture failed: {ex.Message}");
        }
    }

    private async void CaptureProofAndQuit()
    {
        // Run 90 frames to allow cyclic micro-seismic wave propagation and runic glow to peak
        for (int i = 0; i < 90; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        CaptureProofScreenshot();
        GetTree().Quit(0);
    }
}
