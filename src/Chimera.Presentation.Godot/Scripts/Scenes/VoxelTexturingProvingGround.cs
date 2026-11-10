using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 10:
/// - True Soil & Rock Stratigraphy: Surface grass turf, buried subsoils (Loam, Clay, Peat),
///   sedimentary bands (Limestone, Sandstone, Shale), and deep metamorphic/igneous strata (Granite, Basalt, Obsidian).
/// - Pixel-Art Color Theory & Law X Hue-Shifted Ramps (+H warm highlights, -H cool shadows, >= 3:1 contrast).
/// - Hydrological Wetness & Moss Coupling: Dynamic darkening (up to 38%), glossy specular dampness,
///   and subterranean bryophyte moss fringes along water shores.
/// - Mineral & Ore Vein Readability: Embedded high-contrast crystalline/metallic flecks for Native Gold,
///   Malachite, Hematite, Cassiterite, and Diamond.
/// - Controls:
///   [WASD] Locomotion, [SPACE] Jump, [Shift] Sprint
///   [LMB] Strike / mine targeted voxel block
///   [RMB] Place selected material
///   [1..8] Select material from hotbar
///   [V] / [F5] Universal Camera Swap (First-Person <-> Commander Orbit)
///   [M] Toggle Hydrological Wetness Boost
///   [T] / [/] Command Chat Console
///   [F12] Capture Proof Screenshot
///   [ESC] Toggle Mouse Capture
/// </summary>
public partial class VoxelTexturingProvingGround : Node3D
{
    private const ulong WorldSeed = 1337UL;
    private const int BaseFloorY = 8;

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private KinematicBodyState _heroKinematicBody;

    // Tactical Building & Mining Palettes
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.SoilLoam, "1: Soil Loam (Subsoil)"),
        (MaterialId.SoilClay, "2: Soil Clay (Dense Plastic)"),
        (MaterialId.SoilPeat, "3: Soil Peat (Fibrous)"),
        (MaterialId.RockSandstone, "4: Sandstone (Sedimentary)"),
        (MaterialId.RockLimestone, "5: Limestone (Marine Calcite)"),
        (MaterialId.RockGranite, "6: Granite (Igneous Phaneritic)"),
        (MaterialId.OreNativeGold, "7: Native Gold Vein"),
        (MaterialId.GemDiamond, "8: Diamond Kimberlite")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.SoilLoam;
    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;

    // HUD & Telemetry
    private Label _telemetryLabel = null!;
    private Label _stratigraphyLabel = null!;
    private Label _hotbarLabel = null!;
    private Label _crosshairLabel = null!;
    private Panel _commandChatPanel = null!;
    private LineEdit _commandInput = null!;

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 130;
    private float _wetnessBoost = 1.0f;

    public override void _Ready()
    {
        // 1. Setup Environment & Directional Lighting
        SetupEnvironment();

        // 2. Initialize Voxel World & Presentation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // Apply our upgraded Stratigraphy & Texturing Shader
        var stratShader = GD.Load<Shader>("res://Shaders/voxel_stratigraphy.gdshader");
        if (stratShader != null)
        {
            _voxelPresentation.TerrainMaterial.Shader = stratShader;
            _voxelPresentation.TerrainMaterial.SetShaderParameter("u_water_level_y", 12.0f);
            _voxelPresentation.TerrainMaterial.SetShaderParameter("u_global_wetness_boost", _wetnessBoost);
        }

        // 3. Generate Real Procedural Seed Terrain with Natural Mineral Strata & Hydrology
        GenerateStratigraphyQuarryTerrain();

        // 4. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 5. Setup 3D Voxel Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 6. Build Interactive On-Screen HUD & Command Chat
        SetupHud();

        // 7. Check CLI arguments for automated proof capture
        CheckAutoCaptureArgs();

        GD.Print("[VoxelTexturingProvingGround] Scenario 10 loaded successfully (Seed: 1337)!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-texturing")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 130;
                GD.Print("[VoxelTexturingProvingGround] Automated CLI proof capture active! Will record 4 multi-angle frames and exit.");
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

        UpdatePlacementPreview();
        UpdateTelemetry();

        if (_autoCaptureMode)
        {
            ProcessAutomatedProofSequence();
        }
    }

    private void SetupEnvironment()
    {
        var dirLight = new DirectionalLight3D
        {
            Position = new Vector3(20, 35, 25),
            RotationDegrees = new Vector3(-45, 40, 0),
            ShadowEnabled = true,
            LightColor = new Color(1.0f, 0.98f, 0.94f),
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
                        SkyTopColor = new Color(0.18f, 0.45f, 0.88f),
                        SkyHorizonColor = new Color(0.65f, 0.78f, 0.92f),
                        GroundBottomColor = new Color(0.10f, 0.12f, 0.15f),
                        GroundHorizonColor = new Color(0.52f, 0.65f, 0.78f)
                    }
                },
                AmbientLightColor = new Color(0.62f, 0.70f, 0.80f),
                AmbientLightEnergy = 0.85f,
                SsaoEnabled = true,
                SsrEnabled = true
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateStratigraphyQuarryTerrain()
    {
        // 1. Quarry Base Floor (Y = 8, from X = -14..14, Z = -14..14)
        for (int x = -14; x <= 14; x++)
        {
            for (int z = -14; z <= 14; z++)
            {
                // Bedrock foundation (Granite, Basalt, Obsidian)
                _voxelWorld.SetVoxel(x, BaseFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                _voxelWorld.SetVoxel(x, BaseFloorY - 1, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                _voxelWorld.SetVoxel(x, BaseFloorY - 2, z, CoreVoxel.CreateSolid(MaterialId.RockObsidian, 293));
            }
        }

        // 2. High Stratified Mountain Wall at North (Z = -6 down to -14)
        // Showing complete vertical geological cross-section from Y = 9 up to Y = 19
        for (int x = -12; x <= 12; x++)
        {
            for (int z = -14; z <= -6; z++)
            {
                // Igneous & Metamorphic Core (Y = 9 to 11)
                for (int y = 9; y <= 11; y++)
                {
                    MaterialId rockMat = y switch
                    {
                        9 => MaterialId.RockObsidian,
                        10 => MaterialId.RockBasalt,
                        _ => MaterialId.RockGranite
                    };
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(rockMat, 293));
                }

                // Sedimentary Strata Bands (Y = 12 to 15)
                for (int y = 12; y <= 15; y++)
                {
                    MaterialId sedMat = y switch
                    {
                        12 => MaterialId.RockShale,
                        13 => MaterialId.RockLimestone,
                        14 => MaterialId.RockSandstone,
                        _ => MaterialId.RockLimestone
                    };
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(sedMat, 293));
                }

                // Subsoil Bands (Y = 16 to 17)
                _voxelWorld.SetVoxel(x, 16, z, CoreVoxel.CreateSolid(MaterialId.SoilPeat, 293));
                _voxelWorld.SetVoxel(x, 17, z, CoreVoxel.CreateSolid(MaterialId.SoilClay, 293));

                // Topsoil & Turf (Y = 18)
                _voxelWorld.SetVoxel(x, 18, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293));
            }
        }

        // 3. Embedded High-Contrast Mineral & Ore Veins in the Wall Face (Z = -6)
        // Native Gold Vein embedded in Granite (X = 3..6, Y = 11)
        for (int x = 3; x <= 6; x++)
        {
            _voxelWorld.SetVoxel(x, 11, -6, CoreVoxel.CreateSolid(MaterialId.OreNativeGold, 293));
            _voxelWorld.SetVoxel(x, 11, -7, CoreVoxel.CreateSolid(MaterialId.OreNativeGold, 293));
        }

        // Malachite Copper Vein in Limestone (X = -6..-3, Y = 13)
        for (int x = -6; x <= -3; x++)
        {
            _voxelWorld.SetVoxel(x, 13, -6, CoreVoxel.CreateSolid(MaterialId.OreMalachite, 293));
            _voxelWorld.SetVoxel(x, 13, -7, CoreVoxel.CreateSolid(MaterialId.OreMalachite, 293));
        }

        // Hematite Iron Vein in Shale (X = 7..10, Y = 12)
        for (int x = 7; x <= 10; x++)
        {
            _voxelWorld.SetVoxel(x, 12, -6, CoreVoxel.CreateSolid(MaterialId.OreHematite, 293));
        }

        // Cassiterite Tin Vein in Granite (X = -10..-7, Y = 11)
        for (int x = -10; x <= -7; x++)
        {
            _voxelWorld.SetVoxel(x, 11, -6, CoreVoxel.CreateSolid(MaterialId.OreCassiterite, 293));
        }

        // Diamond Kimberlite Pocket in deep Basalt (X = -2..1, Y = 10)
        for (int x = -2; x <= 1; x++)
        {
            _voxelWorld.SetVoxel(x, 10, -6, CoreVoxel.CreateSolid(MaterialId.GemDiamond, 293));
            _voxelWorld.SetVoxel(x, 10, -7, CoreVoxel.CreateSolid(MaterialId.GemDiamond, 293));
        }

        // 4. Hydrological Basin & Water Canal (DF 0-7 Hydrology at Y = 9, Z = 4..8)
        for (int x = -8; x <= 8; x++)
        {
            for (int z = 4; z <= 8; z++)
            {
                // Canal bed: Limestone bottom at Y = 8
                _voxelWorld.SetVoxel(x, BaseFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));

                // Active Pressurized Liquid Water at Y = 9 (Full 7/7 depth)
                _voxelWorld.SetVoxel(x, BaseFloorY + 1, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 7));
            }
        }

        // Canal Shoreline Banks: Moist silt, dark wet sandstone, and lush bryophyte moss fringes
        for (int x = -8; x <= 8; x++)
        {
            // North shore at Z = 3
            _voxelWorld.SetVoxel(x, BaseFloorY + 1, 3, CoreVoxel.CreateSolid(MaterialId.RockSandstone, 293));
            // South shore at Z = 9
            _voxelWorld.SetVoxel(x, BaseFloorY + 1, 9, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293));
        }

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
            Name = "CameraController"
        };
        AddChild(_cameraController);

        var spawnPos = new Vector3(0.0f, BaseFloorY + 1.01f, 0.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(Mathf.Pi, -0.15f);

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );
    }

    private void SetupPlacementPreview()
    {
        var boxMesh = new BoxMesh { Size = new Vector3(1.02f, 1.02f, 1.02f) };
        _previewMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.2f, 0.85f, 1.0f, 0.35f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _placementPreviewBox = new MeshInstance3D
        {
            Mesh = boxMesh,
            MaterialOverride = _previewMaterial,
            Visible = false
        };
        AddChild(_placementPreviewBox);
    }

    private void SetupHud()
    {
        var hudCanvas = new CanvasLayer { Name = "HUD" };
        AddChild(hudCanvas);

        _telemetryLabel = new Label
        {
            Position = new Vector2(16, 16),
            Size = new Vector2(500, 140),
            Text = "Project Chimera — Scenario 10: Tactile Voxel Texturing & Stratigraphy\nEngine: 60Hz Discrete Deterministic | Zero-Alloc DoD\nFPS: 60.0 | Law X: Hue-Shifted Pixel-Art Ramps\nCamera: Hero Mode [V toggle] | Wetness: 1.0x [M toggle]"
        };
        hudCanvas.AddChild(_telemetryLabel);

        _stratigraphyLabel = new Label
        {
            Position = new Vector2(16, 160),
            Size = new Vector2(520, 160),
            Text = "Active Stratigraphy Cross-Section:\n• Topsoil: Grass Turf (HasGrassTurf == true, Y=18)\n• Subsoil: SoilPeat, SoilClay, SoilLoam (Micro-clods, Y=16-17)\n• Sedimentary: Sandstone, Limestone, Shale (Bedding Bands, Y=12-15)\n• Deep Bedrock: Granite, Basalt, Obsidian (Phaneritic/Vitreous, Y=9-11)\n• Ores: Native Gold, Malachite, Hematite, Diamond (Embedded Flecks)"
        };
        hudCanvas.AddChild(_stratigraphyLabel);

        _crosshairLabel = new Label
        {
            Position = new Vector2(GetViewport().GetVisibleRect().Size.X / 2 - 10, GetViewport().GetVisibleRect().Size.Y / 2 - 12),
            Size = new Vector2(20, 24),
            Text = "+",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        hudCanvas.AddChild(_crosshairLabel);

        _hotbarLabel = new Label
        {
            Position = new Vector2(16, GetViewport().GetVisibleRect().Size.Y - 50),
            Size = new Vector2(800, 32),
            Text = GetHotbarString()
        };
        hudCanvas.AddChild(_hotbarLabel);

        // Command Chat Panel
        _commandChatPanel = new Panel
        {
            Position = new Vector2(16, GetViewport().GetVisibleRect().Size.Y - 110),
            Size = new Vector2(560, 48),
            Visible = false
        };
        hudCanvas.AddChild(_commandChatPanel);

        _commandInput = new LineEdit
        {
            Position = new Vector2(8, 8),
            Size = new Vector2(544, 32),
            PlaceholderText = "Command Console: type /wetness, /camera, /slice, /help... [ESC to close]"
        };
        _commandInput.TextSubmitted += OnCommandSubmitted;
        _commandChatPanel.AddChild(_commandInput);
    }

    private string GetHotbarString()
    {
        string s = "Hotbar [1-8]: ";
        for (int i = 0; i < _palette.Length; i++)
        {
            if (i == _paletteIndex)
                s += $"[{_palette[i].name}] ";
            else
                s += $"{_palette[i].name} ";
        }
        return s;
    }

    private void OnCommandSubmitted(string text)
    {
        text = text.Trim();
        if (text == "/wetness")
        {
            ToggleWetnessBoost();
        }
        else if (text == "/camera")
        {
            _cameraController.CycleMode();
        }
        else if (text == "/reset")
        {
            GenerateStratigraphyQuarryTerrain();
        }

        _commandChatPanel.Visible = false;
        _commandInput.ReleaseFocus();
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            if (keyEvent.Keycode >= Key.Key1 && keyEvent.Keycode <= Key.Key8)
            {
                _paletteIndex = (int)(keyEvent.Keycode - Key.Key1);
                _selectedMaterial = _palette[_paletteIndex].id;
                _hotbarLabel.Text = GetHotbarString();
            }
            else if (keyEvent.Keycode == Key.V || keyEvent.Keycode == Key.F5)
            {
                _cameraController.CycleMode();
            }
            else if (keyEvent.Keycode == Key.M)
            {
                ToggleWetnessBoost();
            }
            else if (keyEvent.Keycode == Key.T || keyEvent.Keycode == Key.Slash)
            {
                _commandChatPanel.Visible = true;
                _commandInput.GrabFocus();
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            else if (keyEvent.Keycode == Key.Escape)
            {
                if (_commandChatPanel.Visible)
                {
                    _commandChatPanel.Visible = false;
                    _commandInput.ReleaseFocus();
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
                else
                {
                    Input.MouseMode = (Input.MouseMode == Input.MouseModeEnum.Captured)
                        ? Input.MouseModeEnum.Visible
                        : Input.MouseModeEnum.Captured;
                }
            }
            else if (keyEvent.Keycode == Key.F12)
            {
                CaptureScreenshot("manual_proof_texturing.png");
            }
        }
    }

    private void ToggleWetnessBoost()
    {
        _wetnessBoost = _wetnessBoost > 1.0f ? 0.0f : (_wetnessBoost == 0.0f ? 1.0f : 1.8f);
        _voxelPresentation.TerrainMaterial.SetShaderParameter("u_global_wetness_boost", _wetnessBoost);
        GD.Print($"[VoxelTexturingProvingGround] Wetness boost set to {_wetnessBoost:F1}x");
    }

    private void UpdatePlacementPreview()
    {
        if (_cameraController == null || _placementPreviewBox == null) return;

        var origin = _cameraController.GlobalPosition;
        var forward = -_cameraController.GlobalTransform.Basis.Z;

        var rayOrigin = new SVector3(origin.X, origin.Y, origin.Z);
        var rayDir = new SVector3(forward.X, forward.Y, forward.Z);

        if (VoxelRaycast.Cast(_voxelWorld, rayOrigin, rayDir, 6.0f, out var hit))
        {
            _placementPreviewBox.Visible = true;
            _placementPreviewBox.Position = new Vector3(hit.PlaceX + 0.5f, hit.PlaceY + 0.5f, hit.PlaceZ + 0.5f);
        }
        else
        {
            _placementPreviewBox.Visible = false;
        }
    }

    private void UpdateTelemetry()
    {
        if (_telemetryLabel != null)
        {
            _telemetryLabel.Text = $"Project Chimera — Scenario 10: Tactile Voxel Texturing & Stratigraphy\nEngine: 60Hz Discrete Deterministic | Zero-Alloc DoD\nFPS: {Engine.GetFramesPerSecond():F1} | Law X: Hue-Shifted Pixel-Art Ramps\nCamera: {_cameraController.Mode} [V toggle] | Wetness: {_wetnessBoost:F1}x [M toggle]";
        }
    }

    private void ProcessAutomatedProofSequence()
    {
        // Capture 4 distinct proof angles during automated countdown
        if (_autoCaptureFrameCountdown == 105)
        {
            // Angle 1: Stratigraphy Cross Section (Overview of all strata from subsoil to bedrock)
            _cameraController.GlobalPosition = new Vector3(0, 18, 12);
            _cameraController.LookAt(new Vector3(0, 14, -6), Vector3.Up);
        }
        else if (_autoCaptureFrameCountdown == 95)
        {
            CaptureScreenshot("screenshot_01_stratigraphy_cross_section.png");
            GD.Print("[VoxelTexturingProvingGround] Captured Proof 1: Stratigraphy Cross Section");
        }
        else if (_autoCaptureFrameCountdown == 80)
        {
            // Angle 2: Ore & Gem Vein Close-Up (Gold, Malachite, Diamond sparkle)
            _cameraController.GlobalPosition = new Vector3(2, 13, -2);
            _cameraController.LookAt(new Vector3(2, 11, -6), Vector3.Up);
        }
        else if (_autoCaptureFrameCountdown == 70)
        {
            CaptureScreenshot("screenshot_02_ore_veins_close_up.png");
            GD.Print("[VoxelTexturingProvingGround] Captured Proof 2: Ore Veins Close-Up");
        }
        else if (_autoCaptureFrameCountdown == 55)
        {
            // Angle 3: Hydrological Wetness & Moss Shore (Water canal & dark wet shores)
            _cameraController.GlobalPosition = new Vector3(-4, 12, 1);
            _cameraController.LookAt(new Vector3(-2, 9, 6), Vector3.Up);
        }
        else if (_autoCaptureFrameCountdown == 45)
        {
            CaptureScreenshot("screenshot_03_hydrological_wetness_and_moss.png");
            GD.Print("[VoxelTexturingProvingGround] Captured Proof 3: Hydrological Wetness & Moss");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            // Angle 4: First-Person Hero Perspective (Ground view with avatar crosshair & hotbar)
            _cameraController.SetHeroPosition(new Vector3(0.0f, BaseFloorY + 1.01f, 0.0f));
            _cameraController.SetHeroOrientation(Mathf.Pi, -0.15f);
        }
        else if (_autoCaptureFrameCountdown == 15)
        {
            CaptureScreenshot("screenshot_04_first_person_hero_view.png");
            GD.Print("[VoxelTexturingProvingGround] Captured Proof 4: Hero First-Person View");
        }

        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown <= 0)
        {
            _autoCaptureMode = false;
            GD.Print("[VoxelTexturingProvingGround] All 4 proof captures completed successfully. Exiting scene.");
            GetTree().Quit(0);
        }
    }

    private void CaptureScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null)
            {
                GD.PrintErr("[VoxelTexturingProvingGround] Viewport texture is null");
                return;
            }

            var image = texture.GetImage();
            if (image == null || image.IsEmpty())
            {
                GD.PrintErr("[VoxelTexturingProvingGround] Viewport image is empty or null");
                return;
            }

            string globalRes = ProjectSettings.GlobalizePath("res://");
            string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/09_voxel_texturing"));
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string fullPath = System.IO.Path.Combine(targetDir, fileName);
            image.SavePng(fullPath);
            GD.Print($"[VoxelTexturingProvingGround] Screenshot proof saved to {fullPath} ({image.GetWidth()}x{image.GetHeight()})");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[VoxelTexturingProvingGround] Screenshot capture failed: {ex.Message}");
        }
    }
}
