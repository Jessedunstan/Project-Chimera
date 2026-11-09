using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Core.Physics.Hydrology;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab.
/// - Demonstrates Scenario 01: Dual Dam Blowout (4m Hydrostatic Head Pressure vs Dirt & Granite Retaining Walls).
/// - Procedurally generated real voxel seed world (seed 1337) with natural stratigraphy & terrain.
/// - Direct Hero Spawn: First-person avatar with authentic Minecraft Java kinematics (WASD, sprint, jump, mouse look).
/// - Instant Drop-In: Launches directly into 3D world with zero menus.
/// - Controls:
///   [SPACE] Step fluid pressure and trigger dam blowout
///   [R]     Reset reservoir and rebuild retaining dams
///   [F12]   Capture proof screenshot to testing folder
///   [F5]    Toggle First-Person Hero / Commander Orbit camera
///   [ESC]   Toggle mouse capture / release cursor
/// </summary>
public partial class DesignLabWorld : Node3D
{
    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private DfPressurizedHydrologyEngine _hydrologyEngine = null!;
    private Label _telemetryLabel = null!;
    private Label _statusBanner = null!;
    private GpuParticles3D _debrisParticles = null!;
    private ulong _tickCount = 0;
    private bool _breached = false;
    private KinematicBodyState _heroKinematicBody;

    // Continuous Natural Hydrology Simulation Domain
    private const int SimOriginX = -7;
    private const int SimOriginY = 16;
    private const int SimOriginZ = -9;
    private const int SimDimX = 26; // X in [-7, 18]
    private const int SimDimY = 14; // Y in [16, 29]
    private const int SimDimZ = 20; // Z in [-9, 10]
    private bool _simPaused = false;
    private int _physicsFrameCounter = 0;

    private bool IsInSimDomain(int wx, int wy, int wz) =>
        wx >= SimOriginX && wx < SimOriginX + SimDimX &&
        wy >= SimOriginY && wy < SimOriginY + SimDimY &&
        wz >= SimOriginZ && wz < SimOriginZ + SimDimZ;

    private (int sx, int sy, int sz) WorldToSim(int wx, int wy, int wz) =>
        (wx - SimOriginX, wy - SimOriginY, wz - SimOriginZ);

    private (int wx, int wy, int wz) SimToWorld(int sx, int sy, int sz) =>
        (sx + SimOriginX, sy + SimOriginY, sz + SimOriginZ);

    private ushort MapChimeraToDf(MaterialId mat)
    {
        return mat switch
        {
            MaterialId.RockGranite => DfMaterialManifest.MatGranite,
            MaterialId.SoilLoam or MaterialId.SoilClay or MaterialId.SoilSand => DfMaterialManifest.MatSoilDirt,
            MaterialId.RockBasalt => DfMaterialManifest.MatBasalt,
            MaterialId.RockLimestone => DfMaterialManifest.MatLimestone,
            MaterialId.WoodOak => DfMaterialManifest.MatWoodOak,
            _ => DfMaterialManifest.MatGranite
        };
    }

    // Tactical Building & Mining
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.RockGranite, "1: Granite"),
        (MaterialId.SoilLoam, "2: Dirt"),
        (MaterialId.WoodOak, "3: Wood"),
        (MaterialId.RockBasalt, "4: Basalt"),
        (MaterialId.RockLimestone, "5: Limestone"),
        (MaterialId.LiquidWater, "6: Water")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.RockGranite;
    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;
    private Label _hotbarLabel = null!;
    private Label _crosshairLabel = null!;

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 80;

    // Gorge & Reservoir Dimensions
    private const int GorgeBaseY = 16;
    private const ulong WorldSeed = 1337UL;

    public override void _Ready()
    {
        // 1. Setup Environment & Lighting
        SetupEnvironment();

        // 2. Initialize Voxel World & Presentation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // 3. Generate Real Procedural Seed Terrain with Natural Gorge Dam
        GenerateTerrainAndDam();

        // 4. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 5. Setup 3D Voxel Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 6. Setup Kinetic Debris Particle Emitter
        SetupDebrisParticles();

        // 7. Initialize Pressurized Hydrology Physics Engine
        ResetHydrologyScenario();

        // 8. Build Interactive On-Screen HUD
        SetupHud();

        // 9. Check CLI arguments for automated proof capture
        CheckAutoCaptureArgs();

        GD.Print("[DesignLabWorld] Proving ground loaded successfully in real seed world (Seed: 1337)!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 80;
                GD.Print("[DesignLabWorld] Automated CLI proof capture active! Will capture frame and exit in 80 frames.");
                break;
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_cameraController != null && _voxelWorld != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // Continuous 10Hz Natural Hydrology Tick (every 6 physics frames @ 60Hz)
        _physicsFrameCounter++;
        if (_physicsFrameCounter >= 6)
        {
            _physicsFrameCounter = 0;
            if (!_simPaused && _hydrologyEngine != null && _voxelWorld != null)
            {
                StepContinuousHydrology();
            }
        }
    }

    public override void _Process(double delta)
    {
        UpdatePlacementPreview();

        if (_autoCaptureMode)
        {
            _autoCaptureFrameCountdown--;
            if (_autoCaptureFrameCountdown <= 0)
            {
                _autoCaptureMode = false;
                CaptureScreenshot("screenshot_automated_proof.png");
                GD.Print("[DesignLabWorld] Automated proof successfully written to disk. Exiting scene.");
                GetTree().Quit(0);
            }
        }
    }

    private void SetupPlacementPreview()
    {
        var boxMesh = new BoxMesh
        {
            Size = new Vector3(1.02f, 1.02f, 1.02f)
        };
        _previewMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.2f, 0.95f, 1.0f, 0.40f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        _placementPreviewBox = new MeshInstance3D
        {
            Name = "PlacementPreviewBox",
            Mesh = boxMesh,
            MaterialOverride = _previewMaterial,
            Visible = false
        };
        AddChild(_placementPreviewBox);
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
                    ? new Color(1.0f, 0.2f, 0.2f, 0.5f) // Crimson: blocked
                    : new Color(0.2f, 0.95f, 1.0f, 0.45f); // Cyan: valid placement
            }
            _placementPreviewBox.Visible = true;
        }
        else
        {
            _placementPreviewBox.Visible = false;
        }
    }

    private void SetupEnvironment()
    {
        var dirLight = new DirectionalLight3D
        {
            Position = new Vector3(15, 30, 20),
            RotationDegrees = new Vector3(-50, 40, 0),
            ShadowEnabled = true,
            LightColor = new Color(1.0f, 0.98f, 0.92f),
            LightEnergy = 1.2f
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
                        SkyTopColor = new Color(0.25f, 0.55f, 0.95f),
                        SkyHorizonColor = new Color(0.70f, 0.82f, 0.95f),
                        GroundBottomColor = new Color(0.12f, 0.16f, 0.20f),
                        GroundHorizonColor = new Color(0.60f, 0.72f, 0.85f)
                    }
                },
                AmbientLightColor = new Color(0.65f, 0.72f, 0.80f),
                AmbientLightEnergy = 0.8f
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateTerrainAndDam()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);

        // Generate a 48x48 block real terrain region around origin (-1 to +1 chunks)
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 2, 1));

        // Carve Gorge Reservoir & Flood Valley into an Open-Sky Canyon: X in [-6, 16], Z in [-8, 8]
        for (int x = -6; x <= 16; x++)
        {
            for (int z = -8; z <= 8; z++)
            {
                // Clear 100% open air clearance directly to the skybox above floor
                for (int y = GorgeBaseY + 1; y <= 48; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }

                // Solid Granite gorge bedrock floor
                _voxelWorld.SetVoxel(x, GorgeBaseY, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        // Build Gorge Retaining Dams:
        // West Dam (Granite Masonry): X = -4, Y in [17, 20], Z in [-3, 3]
        for (int z = -3; z <= 3; z++)
        {
            for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 4; y++)
            {
                _voxelWorld.SetVoxel(-4, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        // East Dam (Soft Dirt Wall): X = 4, Y in [17, 20], Z in [-3, 3]
        for (int z = -3; z <= 3; z++)
        {
            for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 4; y++)
            {
                _voxelWorld.SetVoxel(4, y, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293));
            }
        }

        // North & South Gorge Rock Retaining Walls
        for (int x = -4; x <= 4; x++)
        {
            for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 5; y++)
            {
                _voxelWorld.SetVoxel(x, y, -4, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                _voxelWorld.SetVoxel(x, y, 4, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        // Water Column Inside Reservoir: X in [-3, 3], Z in [-3, 3], Y in [17, 20]
        for (int x = -3; x <= 3; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 4; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, bioluminescence: 0));
                }
            }
        }

        // Build Elevated Open-Sky Observation Overlook Platform: X in [8, 14], Z in [-5, 5]
        // Step 1: Lower terrace at Y = GorgeBaseY + 1
        for (int x = 8; x <= 14; x++)
        {
            for (int z = -5; z <= 5; z++)
            {
                _voxelWorld.SetVoxel(x, GorgeBaseY + 1, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293));
            }
        }

        // Step 2: Upper viewing platform at Y = GorgeBaseY + 2
        for (int x = 10; x <= 14; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                _voxelWorld.SetVoxel(x, GorgeBaseY + 2, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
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

        // Safe surface spawn on upper observation platform with 100% open sky line of sight
        // Standing on solid granite floor at Y = GorgeBaseY + 2 (elevation 18m), feet at 18.01m, looking directly West at dirt dam
        float spawnY = GorgeBaseY + 2.01f;
        var spawnPos = new Vector3(11.5f, spawnY, 0.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(Mathf.Pi * 0.5f, -0.12f);

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void SetupDebrisParticles()
    {
        _debrisParticles = new GpuParticles3D
        {
            Position = new Vector3(4.5f, GorgeBaseY + 2.0f, 0.0f),
            Emitting = false,
            OneShot = true,
            Explosiveness = 0.95f,
            Amount = 40,
            Lifetime = 1.8f
        };

        var particleMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(1.0f, 0.35f, 0.0f),
            Spread = 35.0f,
            InitialVelocityMin = 5.0f,
            InitialVelocityMax = 11.0f,
            Gravity = new Vector3(0, -9.81f, 0)
        };
        _debrisParticles.ProcessMaterial = particleMat;

        var dirtMaterial = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.28f, 0.18f), Roughness = 0.9f };
        _debrisParticles.DrawPass1 = new BoxMesh { Size = new Vector3(0.35f, 0.35f, 0.35f), Material = dirtMaterial };
        AddChild(_debrisParticles);
    }

    private void SetupHud()
    {
        var hud = new CanvasLayer();

        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 20),
            Size = new Vector2(800, 220)
        };
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.0f, 0.9f, 1.0f));
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 14);
        hud.AddChild(_telemetryLabel);

        _statusBanner = new Label
        {
            Position = new Vector2(24, 245),
            Size = new Vector2(800, 36)
        };
        _statusBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.2f));
        _statusBanner.AddThemeFontSizeOverride("font_size", 13);
        hud.AddChild(_statusBanner);

        // Center Crosshair for Aiming & Mining
        _crosshairLabel = new Label
        {
            Text = "+",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AnchorLeft = 0.5f,
            AnchorTop = 0.5f,
            AnchorRight = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -12,
            OffsetTop = -14,
            OffsetRight = 12,
            OffsetBottom = 14,
            Visible = true
        };
        _crosshairLabel.AddThemeFontSizeOverride("font_size", 24);
        _crosshairLabel.AddThemeColorOverride("font_color", new Color(1.0f, 1.0f, 1.0f, 0.9f));
        hud.AddChild(_crosshairLabel);

        // Bottom Hotbar for Block Placement
        _hotbarLabel = new Label
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -380,
            OffsetRight = 380,
            OffsetTop = -50,
            OffsetBottom = -14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _hotbarLabel.AddThemeFontSizeOverride("font_size", 14);
        _hotbarLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.95f, 0.4f));
        hud.AddChild(_hotbarLabel);
        UpdateHotbarUi();

        // Interactive Clickable On-Screen Buttons
        var btnContainer = new HBoxContainer
        {
            Position = new Vector2(24, 285),
            Size = new Vector2(800, 36)
        };
        btnContainer.AddThemeConstantOverride("separation", 10);

        var btnToggleSim = new Button
        {
            Text = "⏸ Pause / Resume [P]"
        };
        btnToggleSim.Pressed += () =>
        {
            _simPaused = !_simPaused;
            if (_statusBanner != null)
            {
                _statusBanner.Text = _simPaused ? "[SIM PAUSED] Hydrology frozen. Press [P] to resume." : "[SIM ACTIVE] Hydrology ticking naturally at 10Hz.";
            }
            UpdateTelemetry();
        };
        btnContainer.AddChild(btnToggleSim);

        var btnReset = new Button
        {
            Text = "⟲ Rebuild Dam [R]"
        };
        btnReset.Pressed += () =>
        {
            GenerateTerrainAndDam();
            ResetHydrologyScenario();
        };
        btnContainer.AddChild(btnReset);

        var btnShoot = new Button
        {
            Text = "📸 Save Proof [F12]"
        };
        btnShoot.Pressed += () => CaptureScreenshot();
        btnContainer.AddChild(btnShoot);

        var btnSwitchScenario = new Button
        {
            Text = "⏩ Jump to Scenario 02: Loose Debris [TAB]"
        };
        btnSwitchScenario.AddThemeColorOverride("font_color", new Color(0.2f, 0.95f, 1.0f));
        btnSwitchScenario.Pressed += () => GetTree().ChangeSceneToFile("res://Scenes/DebrisProvingGround.tscn");
        btnContainer.AddChild(btnSwitchScenario);

        var btnReturnMenu = new Button
        {
            Text = "🏠 Main Menu"
        };
        btnReturnMenu.Pressed += () => GetTree().ChangeSceneToFile("res://Scenes/MainMenu.tscn");
        btnContainer.AddChild(btnReturnMenu);

        hud.AddChild(btnContainer);
        AddChild(hud);
    }

    private void UpdateHotbarUi()
    {
        if (_hotbarLabel == null) return;
        var parts = new string[_palette.Length];
        for (int i = 0; i < _palette.Length; i++)
        {
            if (i == _paletteIndex)
                parts[i] = $">> [{_palette[i].name}] <<";
            else
                parts[i] = _palette[i].name;
        }
        _hotbarLabel.Text = "Active Build Material: " + string.Join("   |   ", parts);
    }

    private void ResetHydrologyScenario()
    {
        _tickCount = 0;
        _breached = false;
        _hydrologyEngine = new DfPressurizedHydrologyEngine(SimDimX, SimDimY, SimDimZ);

        SyncSimFromVoxelWorld();

        if (_statusBanner != null)
        {
            _statusBanner.Text = "[NATURAL SIMULATION] Continuous 10Hz fluid dynamics active. Digging releases water naturally!";
        }
        UpdateTelemetry();
    }

    private void SyncSimFromVoxelWorld()
    {
        for (int sy = 0; sy < SimDimY; sy++)
        {
            for (int sz = 0; sz < SimDimZ; sz++)
            {
                for (int sx = 0; sx < SimDimX; sx++)
                {
                    var (wx, wy, wz) = SimToWorld(sx, sy, sz);
                    var v = _voxelWorld.GetVoxel(wx, wy, wz);
                    if (v.IsSolid)
                    {
                        ushort dfMat = MapChimeraToDf(v.Material);
                        _hydrologyEngine.SetSolid(sx, sy, sz, dfMat);
                    }
                    else if (v.IsFluid)
                    {
                        _hydrologyEngine.SetAir(sx, sy, sz);
                        byte depth = v.CustomData.RawValue > 0 ? v.CustomData.RawValue : (byte)7;
                        _hydrologyEngine.AddWater(sx, sy, sz, depth);
                    }
                    else
                    {
                        _hydrologyEngine.SetAir(sx, sy, sz);
                    }
                }
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseEvent && mouseEvent.Pressed)
        {
            if (Input.MouseMode == Input.MouseModeEnum.Visible)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }

            if (_cameraController?.Camera != null && _voxelWorld != null)
            {
                var cam = _cameraController.Camera;
                var camPos = cam.GlobalPosition;
                var camFwd = -cam.GlobalTransform.Basis.Z;
                var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
                var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

                if (mouseEvent.ButtonIndex == MouseButton.Left)
                {
                    // Mine / Delete targeted voxel
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
                    {
                        _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, CoreVoxel.Air);
                        if (IsInSimDomain(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            var (sx, sy, sz) = WorldToSim(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                            _hydrologyEngine.SetAir(sx, sy, sz);
                        }
                        RemeshAll();
                        _cameraController.TriggerHeroActionSwing();
                        if (_statusBanner != null)
                        {
                            _statusBanner.Text = $"[MINE] Dug block at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) - void opened for water flow!";
                        }
                    }
                }
                else if (mouseEvent.ButtonIndex == MouseButton.Right)
                {
                    // Build / Place targeted voxel
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
                    {
                        var verdict = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit);
                        if (verdict != VoxelPlacementRules.PlacementVerdict.Valid)
                        {
                            if (_statusBanner != null) _statusBanner.Text = $"[BLOCKED] Cannot place block: target cell is {verdict}.";
                            return;
                        }

                        if (VoxelPlacementRules.CellOverlapsBody(hit.PlaceX, hit.PlaceY, hit.PlaceZ, _heroKinematicBody.Bounds.Min, _heroKinematicBody.Bounds.Max))
                        {
                            if (_statusBanner != null) _statusBanner.Text = $"[BLOCKED] Cannot place block at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}): blocked by hero body!";
                            return;
                        }

                        var (px, py, pz) = hit.PlacementVoxel;
                        var mat = _palette[_paletteIndex].id;
                        var newVoxel = mat == MaterialId.LiquidWater
                            ? CoreVoxel.CreateFluid(mat, 293, 0, 7)
                            : CoreVoxel.CreateSolid(mat, 293);

                        _voxelWorld.SetVoxel(px, py, pz, newVoxel);
                        if (IsInSimDomain(px, py, pz))
                        {
                            var (sx, sy, sz) = WorldToSim(px, py, pz);
                            if (mat == MaterialId.LiquidWater)
                            {
                                _hydrologyEngine.SetAir(sx, sy, sz);
                                _hydrologyEngine.AddWater(sx, sy, sz, 7);
                            }
                            else
                            {
                                _hydrologyEngine.SetSolid(sx, sy, sz, MapChimeraToDf(mat));
                            }
                        }
                        RemeshAll();
                        _cameraController.TriggerHeroActionSwing();
                        if (_statusBanner != null)
                        {
                            _statusBanner.Text = $"[BUILD] Placed {_palette[_paletteIndex].name} at ({px}, {py}, {pz})";
                        }
                    }
                }
            }
        }
        else if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.P)
            {
                _simPaused = !_simPaused;
                if (_statusBanner != null)
                {
                    _statusBanner.Text = _simPaused ? "[SIM PAUSED] Hydrology ticks frozen. Press [P] to resume." : "[SIM ACTIVE] Hydrology ticking naturally at 10Hz.";
                }
                UpdateTelemetry();
            }
            else if (keyEvent.Keycode == Key.B)
            {
                // Instant step pulse
                StepContinuousHydrology();
            }
            else if (keyEvent.Keycode == Key.R)
            {
                GenerateTerrainAndDam();
                ResetHydrologyScenario();
            }
            else if (keyEvent.Keycode == Key.Tab)
            {
                GetTree().ChangeSceneToFile("res://Scenes/DebrisProvingGround.tscn");
            }
            else if (keyEvent.Keycode >= Key.Key1 && keyEvent.Keycode <= Key.Key6)
            {
                _paletteIndex = (int)(keyEvent.Keycode - Key.Key1);
                _selectedMaterial = _palette[_paletteIndex].id;
                UpdateHotbarUi();
                if (_statusBanner != null)
                {
                    _statusBanner.Text = $"[ACTIVE MATERIAL] Selected {_palette[_paletteIndex].name}";
                }
            }
            else if (keyEvent.Keycode == Key.F12)
            {
                CaptureScreenshot();
            }
            else if (keyEvent.Keycode == Key.F5)
            {
                ToggleCameraMode();
            }
            else if (keyEvent.Keycode == Key.Escape)
            {
                ToggleMouseCapture();
            }
        }
    }

    private void StepContinuousHydrology()
    {
        _tickCount++;
        _hydrologyEngine.Step(_tickCount);

        bool worldDirty = false;

        for (int sy = 0; sy < SimDimY; sy++)
        {
            for (int sz = 0; sz < SimDimZ; sz++)
            {
                for (int sx = 0; sx < SimDimX; sx++)
                {
                    var (wx, wy, wz) = SimToWorld(sx, sy, sz);
                    ref var cell = ref _hydrologyEngine.GetCell(sx, sy, sz);
                    var currentVoxel = _voxelWorld.GetVoxel(wx, wy, wz);

                    // 1. Structural breach / dam blowout under hydrostatic pressure
                    if (cell.IsBreached && currentVoxel.IsSolid)
                    {
                        _voxelWorld.SetVoxel(wx, wy, wz, CoreVoxel.Air);
                        worldDirty = true;
                        _breached = true;

                        if (_debrisParticles != null)
                        {
                            _debrisParticles.GlobalPosition = new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                            _debrisParticles.Restart();
                            _debrisParticles.Emitting = true;
                        }

                        if (_statusBanner != null)
                        {
                            _statusBanner.Text = $"[!] CATASTROPHIC BREACH at ({wx}, {wy}, {wz})! Water pressure exceeded wall yield strength!";
                        }
                    }

                    // 2. Continuous fluid depth propagation
                    if (cell.WaterDepth > 0 && !cell.IsSolid)
                    {
                        if (!currentVoxel.IsFluid || currentVoxel.CustomData.RawValue != cell.WaterDepth)
                        {
                            _voxelWorld.SetVoxel(wx, wy, wz, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, cell.WaterDepth));
                            worldDirty = true;
                        }
                    }
                    else if (cell.WaterDepth == 0 && currentVoxel.IsFluid)
                    {
                        _voxelWorld.SetVoxel(wx, wy, wz, CoreVoxel.Air);
                        worldDirty = true;
                    }
                }
            }
        }

        if (worldDirty)
        {
            RemeshAll();
        }

        UpdateTelemetry();
    }

    private void ToggleCameraMode()
    {
        if (_cameraController.Mode == CameraMode.HeroFirstPerson)
        {
            _cameraController.Mode = CameraMode.CommanderOrbit;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            if (_crosshairLabel != null) _crosshairLabel.Visible = false;
            _statusBanner.Text = "[CAMERA] Swapped to Commander Orbit mode (WASD to pan, Q/E to slice).";
        }
        else
        {
            _cameraController.Mode = CameraMode.HeroFirstPerson;
            Input.MouseMode = Input.MouseModeEnum.Captured;
            if (_crosshairLabel != null) _crosshairLabel.Visible = true;
            _statusBanner.Text = "[CAMERA] Swapped to First-Person Hero mode (Mouse look, WASD walk, Space jump).";
        }
    }

    private void ToggleMouseCapture()
    {
        if (Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _statusBanner.Text = "[CURSOR] Mouse released. Click game window or press [ESC] to recapture.";
        }
        else
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            _statusBanner.Text = "[CURSOR] Mouse captured for First-Person Hero mode.";
        }
    }

    private void UpdateTelemetry()
    {
        if (_hydrologyEngine == null || _telemetryLabel == null) return;

        var (centerSx, centerSy, centerSz) = WorldToSim(0, 17, 0);
        var (dirtSx, dirtSy, dirtSz) = WorldToSim(4, 17, 0);
        var (graniteSx, graniteSy, graniteSz) = WorldToSim(-4, 17, 0);

        ref var baseWater = ref _hydrologyEngine.GetCell(centerSx, centerSy, centerSz);
        ref var dirtWall = ref _hydrologyEngine.GetCell(dirtSx, dirtSy, dirtSz);
        ref var graniteWall = ref _hydrologyEngine.GetCell(graniteSx, graniteSy, graniteSz);

        string simState = _simPaused ? "PAUSED [Press P to resume]" : "ACTIVE NATURAL 10Hz";
        string breachStatus = _breached
            ? "[!] CATASTROPHIC DIRT DAM BLOWOUT! (Pressure exceeded 25.0 kPa yield)"
            : "[OK] Retaining Pressure (Press [P] to pause/resume)";

        _telemetryLabel.Text =
            "=========================================================================\n" +
            "  CHIMERA DESIGN LAB 01 -- NATURAL 3D PRESSURIZED HYDROLOGY (REAL WORLD) \n" +
            "=========================================================================\n" +
            $"Simulation Tick: {_tickCount} | Mode: {simState} | World Seed: {WorldSeed}\n" +
            $"Water Column Pressure: {baseWater.PressureHeadKPa:F2} kPa (Max Observed: {_hydrologyEngine.MaxPressureHeadObserved:F2} kPa)\n" +
            $"East Dirt Dam (MatSoilDirt):  Yield: 25.0 kPa | Stress: {dirtWall.StructuralStressKPa:F1} kPa | Breached: {_breached}\n" +
            $"West Granite Dam (MatGranite): Yield: 4800 kPa | Stress: {graniteWall.StructuralStressKPa:F1} kPa | Breached: {graniteWall.IsBreached}\n" +
            $"Status: {breachStatus}\n" +
            "-------------------------------------------------------------------------\n" +
            "Controls: [TAB] Jump to Scenario 02 | [Left-Click] Mine | [Right-Click] Place | [1-6] Palette | [P] Pause | [R] Reset | [WASD] Move | [F12] Shot | [ESC] Cursor";
    }

    private void CaptureScreenshot(string fileName = "screenshot_blowout.png")
    {
        var vp = GetViewport();
        var texture = vp?.GetTexture();
        if (texture == null)
        {
            GD.PrintErr("[DesignLabWorld] Viewport texture is null!");
            return;
        }

        var img = texture.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr("[DesignLabWorld] Viewport image is null or empty!");
            return;
        }

        try
        {
            string baseDir = ProjectSettings.GlobalizePath("res://");
            string repoRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDir, "..", ".."));
            string targetDir = System.IO.Path.Combine(repoRoot, "docs", "dashboard", "design_lab", "testing", "01_pressurized_hydrology_and_dams");
            
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[DesignLabWorld] Screenshot successfully saved to: {targetFile}");
            if (_statusBanner != null) _statusBanner.Text = $"[SCREENSHOT] Saved proof screenshot to {targetFile}!";
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DesignLabWorld] Failed to save screenshot: {ex.Message}");
            if (_statusBanner != null) _statusBanner.Text = $"[SCREENSHOT ERROR] {ex.Message}";
        }
    }
}
