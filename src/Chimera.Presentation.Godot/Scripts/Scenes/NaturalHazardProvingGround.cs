using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Staging.RainWorldEcology.Behavior;
using Chimera.Staging.RainWorldEcology.Hazards;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 03:
/// - Demonstrates Anti-Den Natural Hazard Sensing & Creature High-Ground Fleeing.
/// - Procedurally generated real voxel seed world (seed 1337) featuring:
///   * Low river wash basin (Y = 16) where floodwaters collect.
///   * Cantilever cliff overhang (Y = 23) susceptible to seismic collapse.
///   * High escape plateau (Y = 26) with stepped climbing ledges.
/// - Live autonomous creature agents evaluating environmental hazard gradients:
///   * Flash floods trigger +Y elevation ascent gradient fleeing to high plateaus.
///   * Seismic tremors trigger cantilever overhang evacuation to open sky.
///   * Zero artificial shelter dens, zero cyclic rain clocks.
/// - Interactive Controls:
///   [F]   Trigger Flash Flood (Water rises in river wash, animals scale plateaus)
///   [T]   Trigger Seismic Tremor (Overhang rumbles, animals flee out to open sky)
///   [R]   Reset Disasters & Reposition Animals
///   [TAB] Cycle Scenarios (Scenario 01 / Scenario 02 / Scenario 03)
///   [F12] Capture Proof Screenshot
///   [1-6] Voxel Building Palette, Left-Click Mine, Right-Click Build
/// </summary>
public partial class NaturalHazardProvingGround : Node3D
{
    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private NaturalDisasterEngine _disasterEngine = null!;

    private Label _telemetryLabel = null!;
    private Label _statusBanner = null!;
    private Label _hotbarLabel = null!;
    private Label _crosshairLabel = null!;
    private GpuParticles3D _dustParticles = null!;

    private ulong _tickCount = 0;
    private const ulong WorldSeed = 1337UL;
    private const int GorgeBaseY = 15;
    private const float BaselineWaterLevelY = 15.5f;
    private const float PeakFloodWaterLevelY = 20.0f;

    private KinematicBodyState _heroKinematicBody;
    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;

    // Palette for interactive mining/building
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.RockGranite, "1: Granite"),
        (MaterialId.RockLimestone, "2: Limestone"),
        (MaterialId.RockBasalt, "3: Basalt"),
        (MaterialId.SoilSand, "4: Sand/Wash"),
        (MaterialId.SoilLoam, "5: Dirt/Grass"),
        (MaterialId.LiquidWater, "6: Water")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.RockGranite;

    // Simulated Animal Agent in the Proving Ground
    private sealed class SimulatedAnimal
    {
        public string Name { get; set; } = "";
        public string Role { get; set; } = "";
        public SVector3 Position;
        public SVector3 Velocity;
        public SVector3 InitialPosition;
        public RealizedBehaviorState State = RealizedBehaviorState.Idle;
        public CreatureHazardSensorState LastSensor;
        public float MoveSpeed = 3.8f;
        public Node3D VisualRoot = null!;
        public Label3D BillboardLabel = null!;
        public MeshInstance3D BodyMesh = null!;
    }

    private readonly List<SimulatedAnimal> _animals = new();

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 160;

    public override void _Ready()
    {
        // 1. Setup Environment & Lighting
        SetupEnvironment();

        // 2. Initialize Voxel World & Presentation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // 3. Generate Real Procedural Terrain with River Wash, Overhang & High Plateau
        GenerateHazardTerrain();

        // 4. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 5. Setup 3D Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 6. Setup Tremor Dust Particles
        SetupDustParticles();

        // 7. Initialize Natural Disaster Simulation Engine
        _disasterEngine = new NaturalDisasterEngine();

        // 8. Spawn Simulated Wildlife
        SpawnSimulatedCreatures();

        // 9. Build Interactive On-Screen HUD
        SetupHud();

        // 10. Check CLI arguments for automated headless proof harvesting
        CheckAutoCaptureArgs();

        GD.Print("[NaturalHazardProvingGround] Scenario 03 initialized successfully (Seed: 1337)!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-hazards")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 160;
                GD.Print("[NaturalHazardProvingGround] Automated CLI proof capture active! Recording multi-stage evidence.");
                break;
            }
        }
    }

    private void SetupEnvironment()
    {
        var dirLight = new DirectionalLight3D
        {
            Position = new Vector3(15, 35, 20),
            RotationDegrees = new Vector3(-55, 35, 0),
            ShadowEnabled = true,
            LightColor = new Color(1.0f, 0.98f, 0.93f),
            LightEnergy = 1.35f
        };
        AddChild(dirLight);

        var worldEnv = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Sky,
                Sky = new Sky
                {
                    SkyMaterial = new ProceduralSkyMaterial
                    {
                        SkyTopColor = new Color(0.20f, 0.50f, 0.90f),
                        SkyHorizonColor = new Color(0.70f, 0.82f, 0.96f),
                        GroundBottomColor = new Color(0.12f, 0.16f, 0.20f),
                        GroundHorizonColor = new Color(0.55f, 0.68f, 0.82f)
                    }
                },
                AmbientLightColor = new Color(0.68f, 0.74f, 0.82f),
                AmbientLightEnergy = 0.80f
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateHazardTerrain()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);

        // Generate baseline 48x48 region
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 2, 1));

        // 1. Carve River Wash Basin: X from -4 to 4, Z from -14 to 14
        // Riverbed floor at Y = 16 (GorgeBaseY + 1)
        for (int x = -4; x <= 4; x++)
        {
            for (int z = -14; z <= 14; z++)
            {
                for (int y = GorgeBaseY + 2; y <= GorgeBaseY + 16; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
                // River wash floor: Sand and Loam
                MaterialId mat = (Math.Abs(x) <= 2) ? MaterialId.SoilSand : MaterialId.SoilLoam;
                _voxelWorld.SetVoxel(x, GorgeBaseY + 1, z, CoreVoxel.CreateSolid(mat, 293));
                _voxelWorld.SetVoxel(x, GorgeBaseY, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
            }
        }

        // 2. Build High Escape Plateau on East (X from 5 to 18, Z from -14 to 14)
        // Stepped ledges at Y = 18, 21, 24, 26
        for (int x = 5; x <= 18; x++)
        {
            for (int z = -14; z <= 14; z++)
            {
                int targetTopY = GorgeBaseY + 11; // 26m
                if (x == 5) targetTopY = GorgeBaseY + 3; // 18m ledge
                else if (x == 6) targetTopY = GorgeBaseY + 6; // 21m ledge
                else if (x == 7) targetTopY = GorgeBaseY + 9; // 24m ledge

                for (int y = GorgeBaseY + 1; y <= targetTopY; y++)
                {
                    MaterialId rockMat = (y >= GorgeBaseY + 9) ? MaterialId.RockGranite : MaterialId.RockLimestone;
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(rockMat, 293));
                }

                // Clear headroom above plateau
                for (int y = targetTopY + 1; y <= GorgeBaseY + 18; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
            }
        }

        // 3. Build Cantilever Cliff Overhang on West (X from -14 to -3, Z from -14 to 14)
        // Solid supporting column at X <= -8
        for (int x = -16; x <= -8; x++)
        {
            for (int z = -14; z <= 14; z++)
            {
                for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 12; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                }
            }
        }

        // Cantilever rock shelf extending over canyon: X from -7 to -3 at Y = GorgeBaseY + 8..9 (23-24m)
        // With hollow open air underneath from Y = 17 to 22!
        for (int x = -7; x <= -3; x++)
        {
            for (int z = -12; z <= 12; z++)
            {
                // Clear hollow under-overhang cavern space
                for (int y = GorgeBaseY + 2; y <= GorgeBaseY + 7; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
                // Solid rock roof
                _voxelWorld.SetVoxel(x, GorgeBaseY + 8, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
                _voxelWorld.SetVoxel(x, GorgeBaseY + 9, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));

                // Clear open sky above shelf
                for (int y = GorgeBaseY + 10; y <= GorgeBaseY + 18; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
            }
        }

        // Mesh all generated chunks
        RemeshAll();
    }

    private void RemeshAll()
    {
        var meshList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, meshList);
        foreach (var mesh in meshList)
        {
            _voxelPresentation.ApplyChunkMesh(mesh);
        }
    }

    private void SetupHeroAvatar()
    {
        _cameraController = new CameraController
        {
            Name = "CameraController",
            VoxelWorld = _voxelWorld,
            Mode = CameraMode.HeroFirstPerson
        };
        AddChild(_cameraController);

        // Safe surface spawn on plateau observation platform looking down canyon
        float spawnY = GorgeBaseY + 11.01f; // Elevation 26.01m
        var spawnPos = new Vector3(8.0f, spawnY, -8.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(Mathf.Pi * 0.70f, -0.22f);

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void SetupDustParticles()
    {
        _dustParticles = new GpuParticles3D
        {
            Position = new Vector3(-5.0f, GorgeBaseY + 8.0f, 0.0f),
            Emitting = false,
            OneShot = false,
            Amount = 80,
            Lifetime = 1.5f
        };

        var particleMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(0.3f, -1.0f, 0.0f),
            Spread = 30.0f,
            InitialVelocityMin = 2.0f,
            InitialVelocityMax = 6.0f,
            Gravity = new Vector3(0, -7.0f, 0)
        };
        _dustParticles.ProcessMaterial = particleMat;

        var dustMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.75f, 0.70f, 0.60f, 0.65f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _dustParticles.DrawPass1 = new BoxMesh { Size = new Vector3(0.25f, 0.25f, 0.25f), Material = dustMat };
        AddChild(_dustParticles);
    }

    private void SpawnSimulatedCreatures()
    {
        // 4 Wildlife agents demonstrating distinct hazard responses:
        // 2 River Wash Grazers (Flood Inundation test)
        CreateAnimal("River Lizard #1", "River Wash Grazer", new SVector3(0.0f, GorgeBaseY + 2.0f, 2.0f), new Color(0.2f, 0.85f, 0.35f));
        CreateAnimal("River Lizard #2", "River Wash Grazer", new SVector3(1.5f, GorgeBaseY + 2.0f, -3.0f), new Color(0.25f, 0.75f, 0.45f));

        // 2 Overhang Dwellers (Seismic Tremor & Cantilever Overhang test)
        CreateAnimal("Cliff Stalker #1", "Cantilever Dweller", new SVector3(-5.5f, GorgeBaseY + 2.0f, 0.0f), new Color(0.95f, 0.55f, 0.20f));
        CreateAnimal("Cliff Stalker #2", "Cantilever Dweller", new SVector3(-6.0f, GorgeBaseY + 2.0f, 4.0f), new Color(0.85f, 0.45f, 0.25f));
    }

    private void CreateAnimal(string name, string role, SVector3 startPos, Color color)
    {
        var root = new Node3D { Position = new Vector3(startPos.X, startPos.Y, startPos.Z) };

        // Body Mesh
        var body = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.9f, 0.7f, 1.3f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.6f }
        };
        body.Position = new Vector3(0, 0.35f, 0);
        root.AddChild(body);

        // Head Accent
        var head = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.6f, 0.5f, 0.6f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color.Lightened(0.2f) }
        };
        head.Position = new Vector3(0, 0.5f, 0.75f);
        root.AddChild(head);

        // Overhead Billboard Label
        var label = new Label3D
        {
            Text = $"{name}\n[SAFE]",
            Position = new Vector3(0, 1.4f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 14,
            Modulate = Colors.White
        };
        root.AddChild(label);

        AddChild(root);

        var animal = new SimulatedAnimal
        {
            Name = name,
            Role = role,
            Position = startPos,
            InitialPosition = startPos,
            Velocity = SVector3.Zero,
            VisualRoot = root,
            BillboardLabel = label,
            BodyMesh = body
        };
        _animals.Add(animal);
    }

    private void SetupPlacementPreview()
    {
        _previewMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.2f, 0.9f, 1.0f, 0.45f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        _placementPreviewBox = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.02f, 1.02f, 1.02f) },
            MaterialOverride = _previewMaterial,
            Visible = false
        };
        AddChild(_placementPreviewBox);
    }

    private void SetupHud()
    {
        var canvas = new CanvasLayer { Name = "HUD" };
        AddChild(canvas);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(520, 270),
            Position = new Vector2(16, 16)
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.10f, 0.14f, 0.88f),
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 12,
            ContentMarginBottom = 12
        };
        panel.AddThemeStyleboxOverride("panel", style);
        canvas.AddChild(panel);

        var vbox = new VBoxContainer();
        panel.AddChild(vbox);

        var title = new Label
        {
            Text = "🔬 SCENARIO 03: NATURAL HAZARD SENSING & ANTI-DEN",
            Modulate = new Color(0.35f, 0.95f, 0.55f)
        };
        title.AddThemeFontSizeOverride("font_size", 14);
        vbox.AddChild(title);

        _statusBanner = new Label
        {
            Text = "STATUS: Normal Clear Weather (No Active Disasters)",
            Modulate = new Color(0.85f, 0.95f, 1.0f)
        };
        _statusBanner.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_statusBanner);

        _telemetryLabel = new Label
        {
            Text = "Evaluating wildlife sensory gradients...",
            Modulate = new Color(0.90f, 0.90f, 0.90f)
        };
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_telemetryLabel);

        // Buttons row
        var btnRow = new HBoxContainer();
        btnRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(btnRow);

        var btnFlood = new Button { Text = "🌊 Flood [F]" };
        btnFlood.Pressed += TriggerFlashFlood;
        btnRow.AddChild(btnFlood);

        var btnTremor = new Button { Text = "🌋 Tremor [T]" };
        btnTremor.Pressed += TriggerSeismicTremor;
        btnRow.AddChild(btnTremor);

        var btnReset = new Button { Text = "🔄 Reset [R]" };
        btnReset.Pressed += ResetScenario;
        btnRow.AddChild(btnReset);

        var btnSwitch = new Button
        {
            Text = "🔬 Switch Scene [TAB]"
        };
        btnSwitch.AddThemeColorOverride("font_color", new Color(0.9f, 0.4f, 1.0f));
        btnSwitch.Pressed += SwitchToScenario01;
        btnRow.AddChild(btnSwitch);

        var btnProof = new Button { Text = "📸 Proof [F12]" };
        btnProof.Pressed += () => CaptureScreenshot("screenshot_hazard_manual_proof.png");
        btnRow.AddChild(btnProof);

        // Hotbar & Crosshair
        _hotbarLabel = new Label
        {
            Position = new Vector2(16, GetViewport().GetVisibleRect().Size.Y - 42),
            Text = "Hotbar: [1] Granite  [2] Limestone  [3] Basalt  [4] Sand  [5] Dirt  [6] Water",
            Modulate = new Color(1f, 0.95f, 0.7f)
        };
        _hotbarLabel.AddThemeFontSizeOverride("font_size", 13);
        canvas.AddChild(_hotbarLabel);

        _crosshairLabel = new Label
        {
            Text = "+",
            Position = (GetViewport().GetVisibleRect().Size * 0.5f) - new Vector2(8, 14),
            Modulate = new Color(1, 1, 1, 0.85f)
        };
        _crosshairLabel.AddThemeFontSizeOverride("font_size", 22);
        canvas.AddChild(_crosshairLabel);
    }

    public override void _PhysicsProcess(double delta)
    {
        _tickCount++;

        // 1. Step Natural Disaster Engine
        _disasterEngine.StepMicroTick(_tickCount);

        // 2. Dynamic Disaster Effects (Water Level & Dust Particles)
        ApplyDisasterEffects();

        // 3. Step Simulated Animal Hazards & Evacuation Kinematics
        StepAnimals();

        // 4. Update Hero Kinematics via AabbVoxelCollider
        if (_cameraController != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // 5. Update Raycast Placement Preview
        UpdatePlacementPreview();

        // 6. Update HUD Telemetry
        UpdateTelemetry();

        // 7. Automated Headless Proof Harvesting
        if (_autoCaptureMode)
        {
            StepAutomatedHarvesting();
        }
    }

    private void ApplyDisasterEffects()
    {
        if (_disasterEngine.ActiveDisaster == EmergentDisasterType.FlashFlood)
        {
            float waterY = _disasterEngine.FloodWaterLevelY;
            // Dynamically flood the river wash with real water voxels
            int intWaterY = (int)MathF.Floor(waterY);
            bool remeshNeeded = false;

            for (int x = -4; x <= 4; x++)
            {
                for (int z = -14; z <= 14; z++)
                {
                    for (int y = GorgeBaseY + 2; y <= intWaterY; y++)
                    {
                        var cur = _voxelWorld.GetVoxel(x, y, z);
                        if (cur.IsAir)
                        {
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
                            remeshNeeded = true;
                        }
                    }
                }
            }

            if (remeshNeeded)
            {
                RemeshAll();
            }
        }
        else if (_disasterEngine.ActiveDisaster == EmergentDisasterType.SeismicTremor)
        {
            if (_dustParticles != null && !_dustParticles.Emitting)
            {
                _dustParticles.Emitting = true;
            }
        }
        else
        {
            if (_dustParticles != null && _dustParticles.Emitting)
            {
                _dustParticles.Emitting = false;
            }
        }
    }

    private void StepAnimals()
    {
        for (int i = 0; i < _animals.Count; i++)
        {
            var animal = _animals[i];

            // Evaluate dynamic sensory hazard gradient
            var sensor = CreatureHazardSensor.EvaluateHazard(animal.Position, _disasterEngine, _voxelWorld);
            animal.LastSensor = sensor;

            // Apply Anti-Den Evacuation Kinematics
            var vel = animal.Velocity;
            var state = animal.State;
            AntiDenDisasterBehavior.StepEvacuationKinematics(in sensor, ref vel, ref state, animal.MoveSpeed);
            animal.Velocity = vel;
            animal.State = state;

            // Integrate velocity into position
            animal.Position += animal.Velocity * (1.0f / 60.0f);

            // Ground clamping: ensure creature stays on surface
            int vx = (int)MathF.Floor(animal.Position.X);
            int vz = (int)MathF.Floor(animal.Position.Z);
            int groundY = FindSurfaceY(vx, vz, (int)animal.Position.Y + 3, GorgeBaseY);
            if (animal.Position.Y < groundY + 1.0f)
            {
                animal.Position.Y = groundY + 1.0f;
                if (animal.Velocity.Y < 0.0f) animal.Velocity.Y = 0.0f;
            }

            // Sync visual Godot node
            animal.VisualRoot.Position = new Vector3(animal.Position.X, animal.Position.Y, animal.Position.Z);

            // Update billboard badge
            if (sensor.IsInSafeZone || sensor.HazardUrgency <= 0.05f)
            {
                animal.BillboardLabel.Text = $"{animal.Name}\n[SAFE ON HIGH GROUND]";
                animal.BillboardLabel.Modulate = new Color(0.3f, 0.95f, 0.4f);
            }
            else
            {
                string action = (sensor.DetectedHazard == EmergentDisasterType.FlashFlood)
                    ? $"[FLEEING TO HIGH GROUND (+Y: {animal.Position.Y:F1}m)]"
                    : "[EVACUATING OVERHANG -> OPEN SKY]";
                animal.BillboardLabel.Text = $"{animal.Name}\n{action}\nUrgency: {sensor.HazardUrgency * 100:F0}%";
                animal.BillboardLabel.Modulate = new Color(1.0f, 0.35f, 0.25f);
            }
        }
    }

    private int FindSurfaceY(int x, int z, int startY, int minY)
    {
        for (int y = startY; y >= minY; y--)
        {
            var v = _voxelWorld.GetVoxel(x, y, z);
            if (v.IsSolid) return y;
        }
        return minY;
    }

    private void UpdatePlacementPreview()
    {
        if (_placementPreviewBox == null || _cameraController?.Camera == null || _voxelWorld == null)
            return;

        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
        {
            var (px, py, pz) = hit.PlacementVoxel;
            _placementPreviewBox.GlobalPosition = new Vector3(px + 0.5f, py + 0.5f, pz + 0.5f);

            bool overlapsHero = VoxelPlacementRules.CellOverlapsBody(px, py, pz, _heroKinematicBody.Bounds.Min, _heroKinematicBody.Bounds.Max);
            bool isValid = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit) == VoxelPlacementRules.PlacementVerdict.Valid;

            if (_previewMaterial != null)
            {
                _previewMaterial.AlbedoColor = (!isValid || overlapsHero)
                    ? new Color(1.0f, 0.2f, 0.2f, 0.5f)
                    : new Color(0.2f, 0.95f, 1.0f, 0.45f);
            }
            _placementPreviewBox.Visible = true;
        }
        else
        {
            _placementPreviewBox.Visible = false;
        }
    }

    private void UpdateTelemetry()
    {
        string disasterStatus = _disasterEngine.ActiveDisaster switch
        {
            EmergentDisasterType.FlashFlood => $"🌊 FLASH FLOOD ACTIVE | Water Y: {_disasterEngine.FloodWaterLevelY:F2}m (Peak: {PeakFloodWaterLevelY:F1}m)",
            EmergentDisasterType.SeismicTremor => $"🌋 SEISMIC TREMOR ACTIVE | Tremor Amp: {_disasterEngine.TremorAmplitude:F2}g (Overhang Risk)",
            _ => "☀️ CLEAR / IDLE | No active disasters (Press [F] or [T])"
        };
        _statusBanner.Text = disasterStatus;

        string tele = $"Discrete Tick: {_tickCount} | Seed: {WorldSeed}\n";
        for (int i = 0; i < _animals.Count; i++)
        {
            var a = _animals[i];
            string safeStr = a.LastSensor.IsInSafeZone ? "SAFE" : "EVACUATING";
            tele += $"• {a.Name} [{a.Role}]: Pos=({a.Position.X:F1}, {a.Position.Y:F1}, {a.Position.Z:F1}) | {safeStr} | Urgency={a.LastSensor.HazardUrgency * 100:F0}%\n";
        }
        tele += $"\nHotbar Selected: {_palette[_paletteIndex].name} | Controls: [F] Flood, [T] Tremor, [R] Reset, [TAB] Switch";
        _telemetryLabel.Text = tele;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            switch (keyEvent.Keycode)
            {
                case Key.F:
                    TriggerFlashFlood();
                    break;
                case Key.T:
                    TriggerSeismicTremor();
                    break;
                case Key.R:
                    ResetScenario();
                    break;
                case Key.Tab:
                    SwitchToScenario01();
                    break;
                case Key.F12:
                    CaptureScreenshot("screenshot_hazard_proof.png");
                    break;
                case Key.Key1: SelectPalette(0); break;
                case Key.Key2: SelectPalette(1); break;
                case Key.Key3: SelectPalette(2); break;
                case Key.Key4: SelectPalette(3); break;
                case Key.Key5: SelectPalette(4); break;
                case Key.Key6: SelectPalette(5); break;
                case Key.Escape:
                    Input.MouseMode = (Input.MouseMode == Input.MouseModeEnum.Captured)
                        ? Input.MouseModeEnum.Visible
                        : Input.MouseModeEnum.Captured;
                    break;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            HandleBlockInteraction(mb.ButtonIndex);
        }
    }

    public void TriggerFlashFlood()
    {
        GD.Print("[NaturalHazardProvingGround] Triggering emergent Flash Flood disaster!");
        _disasterEngine.TriggerDisaster(
            EmergentDisasterType.FlashFlood,
            intensity: 0.85f,
            durationSeconds: 45.0f,
            currentTick: _tickCount,
            baselineWaterY: BaselineWaterLevelY,
            peakWaterY: PeakFloodWaterLevelY);
    }

    public void TriggerSeismicTremor()
    {
        GD.Print("[NaturalHazardProvingGround] Triggering emergent Seismic Tremor disaster!");
        _disasterEngine.TriggerDisaster(
            EmergentDisasterType.SeismicTremor,
            intensity: 0.90f,
            durationSeconds: 35.0f,
            currentTick: _tickCount);
    }

    public void ResetScenario()
    {
        GD.Print("[NaturalHazardProvingGround] Resetting scenario & wildlife positions.");
        _disasterEngine = new NaturalDisasterEngine();

        // Clear flooded water voxels in wash
        for (int x = -4; x <= 4; x++)
        {
            for (int z = -14; z <= 14; z++)
            {
                for (int y = GorgeBaseY + 2; y <= GorgeBaseY + 10; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
            }
        }
        RemeshAll();

        // Reset animal positions & velocities
        for (int i = 0; i < _animals.Count; i++)
        {
            var a = _animals[i];
            a.Position = a.InitialPosition;
            a.Velocity = SVector3.Zero;
            a.State = RealizedBehaviorState.Idle;
            a.LastSensor = CreatureHazardSensorState.Safe;
            a.VisualRoot.Position = new Vector3(a.Position.X, a.Position.Y, a.Position.Z);
            a.BillboardLabel.Text = $"{a.Name}\n[SAFE]";
            a.BillboardLabel.Modulate = Colors.White;
        }
    }

    private void SwitchToScenario01()
    {
        GetTree().ChangeSceneToFile("res://Scenes/DesignLabWorld.tscn");
    }

    private void SelectPalette(int idx)
    {
        _paletteIndex = Math.Clamp(idx, 0, _palette.Length - 1);
        _selectedMaterial = _palette[_paletteIndex].id;

        var items = new List<string>();
        for (int i = 0; i < _palette.Length; i++)
        {
            if (i == _paletteIndex)
                items.Add($">> [{_palette[i].name}] <<");
            else
                items.Add(_palette[i].name);
        }
        _hotbarLabel.Text = "Active Build Material: " + string.Join(" | ", items);
    }

    private void HandleBlockInteraction(MouseButton button)
    {
        if (_cameraController?.Camera == null || _voxelWorld == null) return;

        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
        {
            if (button == MouseButton.Left)
            {
                // Delete / Mine Voxel
                var (mx, my, mz) = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                _voxelWorld.SetVoxel(mx, my, mz, CoreVoxel.Air);
                RemeshAll();
            }
            else if (button == MouseButton.Right)
            {
                // Build / Place Voxel
                var (px, py, pz) = hit.PlacementVoxel;
                bool overlapsHero = VoxelPlacementRules.CellOverlapsBody(px, py, pz, _heroKinematicBody.Bounds.Min, _heroKinematicBody.Bounds.Max);
                if (!overlapsHero)
                {
                    _voxelWorld.SetVoxel(px, py, pz, CoreVoxel.CreateSolid(_selectedMaterial, 293));
                    RemeshAll();
                }
            }
        }
    }

    private void StepAutomatedHarvesting()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 140)
        {
            // Initial clear baseline
            CaptureScreenshot("screenshot_hazard_01_initial.png");
            TriggerFlashFlood();
        }
        else if (_autoCaptureFrameCountdown == 85)
        {
            // Mid-flood: animals fleeing along +Y gradient to high ground
            CaptureScreenshot("screenshot_hazard_02_flood_evac.png");
            ResetScenario();
            TriggerSeismicTremor();
        }
        else if (_autoCaptureFrameCountdown == 25)
        {
            // Mid-tremor: animals under cantilever overhang evacuating to open sky
            CaptureScreenshot("screenshot_hazard_03_tremor_evac.png");
            CaptureScreenshot("screenshot_hazard_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            GD.Print("[NaturalHazardProvingGround] Proof harvest complete. Exiting cleanly.");
            GetTree().Quit(0);
        }
    }

    public void CaptureScreenshot(string fileName)
    {
        var vp = GetViewport();
        var texture = vp?.GetTexture();
        if (texture == null) return;

        var img = texture.GetImage();
        if (img == null || img.IsEmpty()) return;

        string globalRes = ProjectSettings.GlobalizePath("res://");
        string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/03_natural_hazard_sensing"));
        if (!System.IO.Directory.Exists(targetDir))
        {
            System.IO.Directory.CreateDirectory(targetDir);
        }

        string fullPath = System.IO.Path.Combine(targetDir, fileName);
        img.SavePng(fullPath);
        GD.Print($"[NaturalHazardProvingGround] Proof captured: {fullPath}");
    }
}
