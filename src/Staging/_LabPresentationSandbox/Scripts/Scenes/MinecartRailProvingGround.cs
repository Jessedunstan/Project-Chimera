using System;
using System.IO;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Staging.MinecartRail;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.LabSandbox.Scenes;

/// <summary>
/// Dedicated 3D Interactive Proving Ground for Design Lab Scenario 17:
/// Dwarven Minecart Kinematics, Rail Trajectory & Kinetic Derailment Physics.
/// Features:
/// 1. 3D Track Network with straight rails, powered dwarven rollers, climbing slopes, and curves.
/// 2. Discrete Micro-Voxel Minecart with rotating flanged wheels and dynamic cargo payload.
/// 3. Authentic 60Hz physics: gravity slopes, rolling friction, powered rollers, and centrifugal derailment.
/// 4. Live telemetry HUD and automated headless screenshot proof capture.
/// </summary>
public partial class MinecartRailProvingGround : Node3D
{
    private MinecartRailPhysicsEngine _engine = null!;
    private int _cartIndex;
    private Camera3D _camera = null!;
    private DirectionalLight3D _sun = null!;
    private Node3D _cartVisualNode = null!;
    private Node3D _wheelsRoot = null!;
    private MeshInstance3D _cargoMesh = null!;
    private Label _telemetryLabel = null!;
    private ulong _tickCount = 0;
    private bool _cargoLoaded = false;
    private bool _brakeActive = false;

    public override void _Ready()
    {
        _engine = new MinecartRailPhysicsEngine();

        // 1. Build Rail Network Track Circuit
        // Straight North-South run with powered rollers from z=5 to z=-5
        for (int z = 6; z >= -5; z--)
        {
            if (z >= 0 && z <= 3)
            {
                // Powered dwarven roller track
                _engine.AddTrack(RailTrackPiece.CreateRoller(0, 2, z, TrackDirection.NorthSouth, maxSpeed: 14.0f, accel: 8.0f));
            }
            else
            {
                _engine.AddTrack(RailTrackPiece.CreateStandard(0, 2, z, TrackDirection.NorthSouth));
            }
        }

        // Climbing slope from (0, 2, -6) to (0, 4, -8)
        _engine.AddTrack(RailTrackPiece.CreateStandard(0, 2, -6, TrackDirection.SlopeSouthUp));
        _engine.AddTrack(RailTrackPiece.CreateStandard(0, 3, -7, TrackDirection.SlopeSouthUp));

        // Upper elevated trestle track at y=4
        _engine.AddTrack(RailTrackPiece.CreateStandard(0, 4, -8, TrackDirection.NorthSouth));
        _engine.AddTrack(RailTrackPiece.CreateStandard(0, 4, -9, TrackDirection.CurveNorthEast));

        // East run at y=4
        _engine.AddTrack(RailTrackPiece.CreateStandard(1, 4, -9, TrackDirection.EastWest));
        _engine.AddTrack(RailTrackPiece.CreateStandard(2, 4, -9, TrackDirection.EastWest));
        _engine.AddTrack(RailTrackPiece.CreateStandard(3, 4, -9, TrackDirection.CurveSouthWest));

        // Descending slope south
        _engine.AddTrack(RailTrackPiece.CreateStandard(3, 4, -8, TrackDirection.NorthSouth));
        _engine.AddTrack(RailTrackPiece.CreateStandard(3, 3, -7, TrackDirection.SlopeNorthUp));
        _engine.AddTrack(RailTrackPiece.CreateStandard(3, 2, -6, TrackDirection.SlopeNorthUp));

        // South return run with Bumper Buffer at (3, 2, 6)
        for (int z = -5; z <= 5; z++)
        {
            _engine.AddTrack(RailTrackPiece.CreateStandard(3, 2, z, TrackDirection.NorthSouth));
        }
        _engine.AddTrack(RailTrackPiece.CreateStandard(3, 2, 6, TrackDirection.BumperBuffer));

        // 2. Register Minecart at starting line (0.5, 2.2, 5.5)
        _cartIndex = _engine.RegisterCart(new SVector3(0.5f, 2.2f, 5.5f), baseMassKg: 160.0f);

        // Initial push forward
        _engine.ApplyImpulse(_cartIndex, new SVector3(0f, 0f, -400.0f));

        // 3. Setup Camera & Lighting
        _camera = new Camera3D
        {
            Position = new Vector3(8.0f, 7.5f, 4.0f),
            Current = true
        };
        AddChild(_camera);
        _camera.LookAt(new Vector3(1.5f, 3.0f, -2.0f), Vector3.Up);

        _sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-55, 35, 0),
            LightColor = new Color(0.95f, 0.92f, 0.85f),
            LightEnergy = 1.2f,
            ShadowEnabled = true
        };
        AddChild(_sun);

        // 4. Construct 3D Visual Track & Environment Meshes
        BuildVisualRailsAndEnvironment();

        // 5. Construct 3D Minecart Visual Node
        BuildMinecartVisuals();

        // 6. Setup Telemetry HUD
        SetupHud();

        // Check commandline arguments for headless proof capture
        string[] args = OS.GetCmdlineArgs();
        foreach (string arg in args)
        {
            if (arg == "--capture-proof-and-exit")
            {
                CaptureProofAndQuit();
                break;
            }
        }
    }

    private void SetupHud()
    {
        var hudLayer = new CanvasLayer();
        var panel = new Panel
        {
            Position = new Vector2(16, 16),
            Size = new Vector2(620, 260)
        };
        _telemetryLabel = new Label
        {
            Position = new Vector2(14, 12),
            Size = new Vector2(590, 236)
        };
        panel.AddChild(_telemetryLabel);
        hudLayer.AddChild(panel);
        AddChild(hudLayer);
    }

    private void BuildVisualRailsAndEnvironment()
    {
        // Ground stone floor
        var floorMesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(20, 0.5f, 24) }
        };
        floorMesh.Position = new Vector3(1.5f, 1.75f, 0f);
        var floorMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.28f, 0.30f, 0.34f),
            Roughness = 0.85f
        };
        floorMesh.MaterialOverride = floorMat;
        AddChild(floorMesh);

        // Elevated stone trestle piers beneath climbing tracks
        for (int y = 2; y <= 3; y++)
        {
            var pier1 = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.2f, y - 1.5f, 1.2f) },
                Position = new Vector3(0.5f, 1.5f + (y - 1.5f) * 0.5f, -7.5f)
            };
            AddChild(pier1);
            var pier2 = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.2f, y - 1.5f, 1.2f) },
                Position = new Vector3(3.5f, 1.5f + (y - 1.5f) * 0.5f, -7.5f)
            };
            AddChild(pier2);
        }

        // Trestle bridge platform at y=4
        var bridgeMesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(5, 0.4f, 3) },
            Position = new Vector3(1.5f, 3.8f, -8.5f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.18f, 0.14f) }
        };
        AddChild(bridgeMesh);

        // Visual Rail Sleepers (Ties) and Steel Rails along the circuit
        var railMeshNode = new Node3D();
        AddChild(railMeshNode);

        var steelMat = new StandardMaterial3D { AlbedoColor = new Color(0.7f, 0.72f, 0.76f), Metallic = 0.8f, Roughness = 0.25f };
        var rollerMat = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.75f, 0.15f), Metallic = 0.9f, EmissionEnabled = true, Emission = new Color(0.95f, 0.65f, 0.1f), EmissionEnergyMultiplier = 1.5f };
        var woodMat = new StandardMaterial3D { AlbedoColor = new Color(0.40f, 0.28f, 0.18f), Roughness = 0.9f };

        for (int z = 6; z >= -5; z--)
        {
            // Wood tie
            var tie = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.0f, 0.08f, 0.24f) },
                Position = new Vector3(0.5f, 2.04f, z + 0.5f),
                MaterialOverride = woodMat
            };
            railMeshNode.AddChild(tie);

            // Left & Right Steel Rails
            bool isRoller = (z >= 0 && z <= 3);
            var leftRail = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.12f, 1.0f) },
                Position = new Vector3(0.18f, 2.12f, z + 0.5f),
                MaterialOverride = isRoller ? rollerMat : steelMat
            };
            railMeshNode.AddChild(leftRail);

            var rightRail = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.12f, 1.0f) },
                Position = new Vector3(0.82f, 2.12f, z + 0.5f),
                MaterialOverride = isRoller ? rollerMat : steelMat
            };
            railMeshNode.AddChild(rightRail);
        }
    }

    private void BuildMinecartVisuals()
    {
        _cartVisualNode = new Node3D();
        AddChild(_cartVisualNode);

        // Iron Chassis Tub
        var tubMesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.85f, 0.48f, 1.15f) },
            Position = new Vector3(0, 0.28f, 0)
        };
        var ironMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.35f, 0.38f, 0.42f),
            Metallic = 0.65f,
            Roughness = 0.4f
        };
        tubMesh.MaterialOverride = ironMat;
        _cartVisualNode.AddChild(tubMesh);

        // Flanged Wheels Root
        _wheelsRoot = new Node3D();
        _cartVisualNode.AddChild(_wheelsRoot);

        var wheelMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.65f, 0.68f, 0.72f),
            Metallic = 0.9f,
            Roughness = 0.2f
        };

        float[] wheelX = { -0.38f, 0.38f };
        float[] wheelZ = { -0.35f, 0.35f };
        foreach (float wx in wheelX)
        {
            foreach (float wz in wheelZ)
            {
                var wheel = new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.08f },
                    RotationDegrees = new Vector3(0, 0, 90),
                    Position = new Vector3(wx, 0.12f, wz),
                    MaterialOverride = wheelMat
                };
                _wheelsRoot.AddChild(wheel);
            }
        }

        // Basalt / Ore Cargo Payload
        _cargoMesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.72f, 0.32f, 0.95f) },
            Position = new Vector3(0, 0.45f, 0),
            Visible = false
        };
        _cargoMesh.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.14f, 0.15f, 0.17f),
            Roughness = 0.95f
        };
        _cartVisualNode.AddChild(_cargoMesh);
    }

    public override void _PhysicsProcess(double delta)
    {
        _engine.StepSimulation();
        _tickCount++;

        ref var cart = ref _engine.GetCart(_cartIndex);

        // Update 3D Visual Position and Rotation
        _cartVisualNode.Position = new Vector3(cart.Position.X, cart.Position.Y, cart.Position.Z);
        _cartVisualNode.Rotation = new Vector3(cart.PitchRad, cart.YawRad, 0f);

        // Rotate wheels based on velocity
        float wheelAngle = cart.Speed * 4.0f * (float)delta;
        foreach (Node child in _wheelsRoot.GetChildren())
        {
            if (child is Node3D wheelNode)
            {
                wheelNode.RotateX(wheelAngle);
            }
        }

        // Update Telemetry HUD
        UpdateTelemetry(cart);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            if (keyEvent.Keycode == Key.Space || keyEvent.Keycode == Key.E)
            {
                // Apply forward kinetic impulse
                _engine.ApplyImpulse(_cartIndex, new SVector3(0f, 0f, -800.0f));
            }
            else if (keyEvent.Keycode == Key.C)
            {
                // Toggle heavy cargo
                _cargoLoaded = !_cargoLoaded;
                if (_cargoLoaded)
                {
                    _engine.LoadCargo(_cartIndex, MaterialId.RockBasalt, 60, 3000.0f);
                    _cargoMesh.Visible = true;
                }
                else
                {
                    _engine.LoadCargo(_cartIndex, MaterialId.None, 0);
                    _cargoMesh.Visible = false;
                }
            }
            else if (keyEvent.Keycode == Key.B)
            {
                // Toggle mechanical brake
                _brakeActive = !_brakeActive;
                ref var cart = ref _engine.GetCart(_cartIndex);
                cart.IsBraked = (byte)(_brakeActive ? 1 : 0);
            }
            else if (keyEvent.Keycode == Key.R)
            {
                // Reset cart to start line
                ref var cart = ref _engine.GetCart(_cartIndex);
                cart.Position = new SVector3(0.5f, 2.2f, 5.5f);
                cart.Velocity = SVector3.Zero;
                cart.IsOnRail = 1;
                cart.DerailmentRisk = 0f;
                _engine.ApplyImpulse(_cartIndex, new SVector3(0f, 0f, -400.0f));
            }
            else if (keyEvent.Keycode == Key.F12)
            {
                CaptureProofScreenshot();
            }
        }
    }

    private void UpdateTelemetry(in MinecartState cart)
    {
        float speedKmh = cart.Speed * 3.6f;
        _telemetryLabel.Text =
            $"PROJECT CHIMERA DESIGN LAB -- SCENARIO 17: MINECART KINEMATICS & RAIL NETWORK\n" +
            $"----------------------------------------------------------------------------------------\n" +
            $"Cart ID: #{cart.CartId} | Mass: {cart.TotalMassKg:F0} kg (Base: {cart.BaseMassKg:F0}kg + Cargo: {cart.CargoMassKg:F0}kg)\n" +
            $"Position: ({cart.Position.X:F2}, {cart.Position.Y:F2}, {cart.Position.Z:F2}) | Velocity: ({cart.Velocity.X:F2}, {cart.Velocity.Y:F2}, {cart.Velocity.Z:F2})\n" +
            $"Speed: {cart.Speed:F2} m/s ({speedKmh:F1} km/h) | Kinetic Energy: {cart.KineticEnergyJ:F0} Joules\n" +
            $"Track State: {(cart.IsOnRail == 1 ? "🟢 TRACKING (ON RAIL)" : "🚨 DERAILED / BALLISTIC")}\n" +
            $"Derailment Risk Slider: {cart.DerailmentRisk * 100f:F1}% | Pitch: {cart.PitchRad * 57.3f:F1}°\n" +
            $"Cargo Payload: {(cart.CargoVoxelCount > 0 ? $"{cart.CargoMaterial} ({cart.CargoVoxelCount} voxels, +{cart.CargoMassKg:F0}kg)" : "Empty")}\n" +
            $"----------------------------------------------------------------------------------------\n" +
            $"[SPACE] Apply Push Impulse | [C] Load/Dump Cargo | [B] Mechanical Brake: {(_brakeActive ? "ON" : "OFF")}\n" +
            $"[R] Reset Circuit | [F12] Save Proof Screenshot";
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
                    "../../../docs/dashboard/design_lab/testing/17_minecart_rail_network"
                );
                if (!System.IO.Directory.Exists(targetDir))
                {
                    System.IO.Directory.CreateDirectory(targetDir);
                }
                string outPath = System.IO.Path.Combine(targetDir, "screenshot_minecart_proof.png");
                img.SavePng(outPath);
                GD.Print($"[DesignLab] Proof screenshot saved to: {outPath}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DesignLab] Screenshot capture failed: {ex.Message}");
        }
    }

    private async void CaptureProofAndQuit()
    {
        // Step 75 frames of simulation to let the cart reach full rolling speed across rollers
        for (int i = 0; i < 75; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        CaptureProofScreenshot();
        GetTree().Quit(0);
    }
}
