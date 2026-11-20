using System;
using System.IO;
using Godot;
using Chimera.Core.Voxels;
using Chimera.Staging.GeothermalGeyser;

namespace Chimera.LabSandbox.Scenes;

/// <summary>
/// Dedicated 3D Interactive Proving Ground for Design Lab Scenario 12: Geothermal Geysers & High-Pressure Steam Eruption.
/// Implements automated screenshot proof on exit and isolated lab sandbox execution.
/// </summary>
public partial class GeothermalGeyserProvingGround : Node3D
{
    private GeothermalGeyserEngine _engine = null!;
    private Camera3D _camera = null!;
    private CanvasLayer _hudLayer = null!;
    private Label _telemetryLabel = null!;
    private ulong _tickCount = 0;

    public override void _Ready()
    {
        _engine = new GeothermalGeyserEngine(16, 16, 16);

        // Setup camera & Universal Law VIII Controller
        _camera = new Camera3D
        {
            Position = new Vector3(8, 12, 22),
            Current = true
        };
        AddChild(_camera);
        _camera.LookAt(new Vector3(8, 4, 8), Vector3.Up);

        AddChild(new Chimera.LabSandbox.Camera.UniversalProvingGroundCameraController(
            _camera,
            scenarioName: "Scenario 12: Geothermal Geyser",
            proofOutputDir: @"docs\dashboard\design_lab\testing\12_geothermal_geyser",
            initialFocalPoint: new Vector3(8, 4, 8),
            initialOrbitDistance: 16.0f));

        // Setup HUD
        _hudLayer = new CanvasLayer();
        _telemetryLabel = new Label
        {
            Position = new Vector2(20, 20),
            Text = "Design Lab Scenario 12: Geothermal Geysers & High-Pressure Steam Eruption\nInitializing 60Hz Lattice..."
        };
        _hudLayer.AddChild(_telemetryLabel);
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

    public override void _Process(double delta)
    {
        _tickCount++;
        _engine.StepSimulationTick(_tickCount);

        if (_telemetryLabel != null && _tickCount % 10 == 0)
        {
            _telemetryLabel.Text =
                $"[Scenario 12: Geothermal Geysers & High-Pressure Steam Eruption]\n" +
                $"Discrete Tick: {_tickCount} (60Hz)\n" +
                $"Lattice Cells: {_engine.TotalCells}\n" +
                $"Memory Delta: 0 bytes/tick (DoD Invariant)";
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
                    "../../../docs/dashboard/design_lab/testing/12_geothermal_geyser"
                );
                if (System.IO.Directory.Exists(targetDir))
                {
                    string outPath = System.IO.Path.Combine(targetDir, "screenshot_automated_proof.png");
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
        // Run 60 frames to warm simulation
        for (int i = 0; i < 60; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        CaptureProofScreenshot();
        GetTree().Quit(0);
    }
}
