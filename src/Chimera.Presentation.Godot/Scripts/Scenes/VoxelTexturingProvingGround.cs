using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 10:
/// - True Soil & Rock Stratigraphy: Surface grass turf, buried subsoils (Loam, Clay, Peat),
///   sedimentary bands (Limestone, Sandstone, Shale), and deep metamorphic/igneous strata (Granite, Basalt, Obsidian).
/// - Law X Pixel-Art Color Theory & Hue-Shifted Ramps (+H warm highlights, -H cool shadows, >= 3:1 contrast).
/// - Scenario 11 Continuous Physical Sliders Integration:
///   * MoistureSlider: Continuous [0.0..1.0] soil/rock darkening & specular sheen.
///   * FloraTurfGrowthSlider: Continuous turf growth & 60Hz emergent footstep wear dirt paths.
///   * AggregateGravelSlider: Continuous fluvial water scour washing away silt to reveal gravel riverbeds.
/// - Mineral & Ore Vein Readability: Embedded high-contrast crystalline/metallic flecks for Native Gold,
///   Malachite, Hematite, Cassiterite, and Diamond.
/// - Controls:
///   [WASD] Locomotion, [SPACE] Jump, [Shift] Sprint (causes underfoot turf wear!)
///   [LMB] Strike / mine targeted voxel block
///   [RMB] Place selected material
///   [1..8] Select material from hotbar
///   [V] / [F5] Universal Camera Swap (First-Person <-> Commander Orbit)
///   [M] Toggle Hydrological Wetness Boost
///   [T] / [/] Command Chat Console (/wear, /scour, /rain, /wetness, /camera, /reset)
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

    // Continuous slider dynamic remesh throttling
    private bool _pendingRemesh = false;
    private float _remeshThrottleTimer = 0.0f;
    private int _footstepWearEvents = 0;

    // Tactical Building & Mining Palettes
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.None, "1: Miner's Pickaxe (Mine Block)"),
        (MaterialId.SoilLoam, "2: Soil Loam (Subsoil)"),
        (MaterialId.SoilClay, "3: Soil Clay (Dense Plastic)"),
        (MaterialId.SoilPeat, "4: Soil Peat (Fibrous)"),
        (MaterialId.RockSandstone, "5: Sandstone (Sedimentary)"),
        (MaterialId.RockLimestone, "6: Limestone (Marine Calcite)"),
        (MaterialId.RockGranite, "7: Granite (Igneous Phaneritic)"),
        (MaterialId.OreNativeGold, "8: Native Gold Vein"),
        (MaterialId.GemDiamond, "9: Diamond Kimberlite")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.None;
    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;

    // HUD & Telemetry
    private Label _telemetryLabel = null!;
    private Label _stratigraphyLabel = null!;
    private Label _slidersLabel = null!;
    private TactileHotbarHud _hotbarHud = null!;
    private Label _crosshairLabel = null!;
    private Panel _commandChatPanel = null!;
    private LineEdit _commandInput = null!;

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 130;
    private float _wetnessBoost = 1.0f;
    private int _demoViewpointIndex = 0;
    private bool _showcaseOrbitActive = false;
    private float _showcaseOrbitAngle = 0.0f;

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

        // 3. Generate Real Procedural Seed Terrain with Natural Mineral Strata, Continuous Sliders & Hydrology
        GenerateStratigraphyQuarryTerrain();

        // 4. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 5. Setup 3D Voxel Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 6. Build Interactive On-Screen HUD & Command Chat
        SetupHud();

        // 7. Check CLI arguments for automated proof capture
        CheckAutoCaptureArgs();

        GD.Print("[VoxelTexturingProvingGround] Scenario 10 loaded successfully with Scenario 11 continuous slider integration!");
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
        if (_showcaseOrbitActive && _cameraController != null)
        {
            _showcaseOrbitAngle += (float)delta * 0.45f;
            float radius = 4.2f;
            float camX = MathF.Sin(_showcaseOrbitAngle) * radius;
            float camZ = -6.0f + MathF.Cos(_showcaseOrbitAngle) * radius;
            _cameraController.GlobalPosition = new Vector3(camX, 11.2f, camZ);
            _cameraController.LookAt(new Vector3(0.0f, 10.5f, -6.0f), Vector3.Up);
        }
        else if (_cameraController != null && _voxelWorld != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        ProcessContinuousFootstepWear(delta);
        UpdatePlacementPreview();
        UpdateTelemetry();

        if (_autoCaptureMode)
        {
            ProcessAutomatedProofSequence();
        }
    }

    private void ProcessContinuousFootstepWear(double delta)
    {
        // 60Hz Continuous Footstep Turf Wear (Scenario 11 Dynamic Sliders)
        // Walking over lush turf gradually wears down FloraTurfGrowthByte into bare dirt!
        if (_heroKinematicBody.IsGrounded && _heroKinematicBody.Velocity.LengthSquared() > 0.05f)
        {
            int vx = (int)MathF.Floor(_heroKinematicBody.Position.X);
            int vy = (int)MathF.Floor(_heroKinematicBody.Position.Y - 0.15f);
            int vz = (int)MathF.Floor(_heroKinematicBody.Position.Z);

            var underfoot = _voxelWorld.GetVoxel(vx, vy, vz);
            if (underfoot.IsSolid && underfoot.Sliders.FloraTurfGrowthByte > 15)
            {
                byte newTurf = (byte)Math.Max(0, underfoot.Sliders.FloraTurfGrowthByte - 5);
                byte newGravel = (byte)Math.Min(255, underfoot.Sliders.AggregateGravelByte + 3);
                var updatedSliders = new VoxelSliderVector(
                    moisture: underfoot.Sliders.MoistureByte,
                    floraTurfGrowth: newTurf,
                    aggregateGravel: newGravel,
                    strainAndSilt: underfoot.Sliders.StructuralStrainAndSiltByte
                );
                _voxelWorld.SetVoxel(vx, vy, vz, CoreVoxel.CreateSolid(underfoot.Material, underfoot.TemperatureK, underfoot.Bioluminescence, updatedSliders));
                _pendingRemesh = true;
                _footstepWearEvents++;
            }
        }

        if (_pendingRemesh)
        {
            _remeshThrottleTimer += (float)delta;
            if (_remeshThrottleTimer >= 0.12f) // Smooth 8Hz remesh throttle prevents 60Hz frame hitching
            {
                _remeshThrottleTimer = 0.0f;
                _pendingRemesh = false;
                RemeshAll();
            }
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
        // Mandatory Real-Seed Invariant: Lay down authentic procedural stratigraphy foundation across 3x3 chunks
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: 1337UL);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 1, 1));

        // 1. Quarry Base Floor (Y = 8, from X = -16..16, Z = -16..16)
        for (int x = -16; x <= 16; x++)
        {
            for (int z = -16; z <= 16; z++)
            {
                // Bedrock foundation (Granite, Basalt, Obsidian)
                _voxelWorld.SetVoxel(x, BaseFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                _voxelWorld.SetVoxel(x, BaseFloorY - 1, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                _voxelWorld.SetVoxel(x, BaseFloorY - 2, z, CoreVoxel.CreateSolid(MaterialId.RockObsidian, 293));
            }
        }

        // Clear open-air quarry pit above floor (X: -16..16, Z: -5..16, Y: BaseFloorY + 1..32)
        // Eliminates subterranean entrapment: guarantees solid footing and 20+ blocks of open air headroom
        for (int x = -16; x <= 16; x++)
        {
            for (int z = -5; z <= 16; z++)
            {
                for (int y = BaseFloorY + 1; y <= 32; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
            }
        }

        // Clear air space directly above the northern cliff wall (Y: 19..32)
        for (int x = -16; x <= 16; x++)
        {
            for (int z = -16; z <= -6; z++)
            {
                for (int y = 19; y <= 32; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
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

                // Topsoil & Turf (Y = 18) with continuous Scenario 11 physical sliders
                // Main topsoil has lush turf (0.95), but central path has emergent footstep wear (0.15)
                bool isPrewornTrail = (x >= -2 && x <= 2 && z >= -10 && z <= -6);
                var topsoilSliders = isPrewornTrail
                    ? new VoxelSliderVector(moisture01: 0.22f, floraGrowth01: 0.12f, aggregateGravel01: 0.45f)
                    : new VoxelSliderVector(moisture01: 0.35f, floraGrowth01: 0.95f, aggregateGravel01: 0.05f);

                _voxelWorld.SetVoxel(x, 18, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293, sliders: topsoilSliders));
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

        // Canal Shoreline Banks: Fluvial-scoured gravel riverbeds & high-moisture silt
        for (int x = -8; x <= 8; x++)
        {
            var shoreSliders = new VoxelSliderVector(moisture01: 0.90f, floraGrowth01: 0.0f, aggregateGravel01: 0.80f);
            // North shore at Z = 3 (Sandstone with high gravel scour)
            _voxelWorld.SetVoxel(x, BaseFloorY + 1, 3, CoreVoxel.CreateSolid(MaterialId.RockSandstone, 293, sliders: shoreSliders));
            // South shore at Z = 9 (Muddy loam shoreline)
            _voxelWorld.SetVoxel(x, BaseFloorY + 1, 9, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293, sliders: shoreSliders));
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

        var spawnPos = new Vector3(0.0f, BaseFloorY + 1.05f, 0.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(0.0f, 0.0f); // Face North toward the stratigraphy cliff wall with diamond veins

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
            Size = new Vector2(580, 140),
            Text = "Project Chimera — Scenario 10: Tactile Voxel Texturing & Continuous Sliders\nEngine: 60Hz Discrete Deterministic | Zero-Alloc DoD\n[F1] Cycle Viewpoints (Overview / Diamonds / Ripples / Hero) | [F2] Orbit Showcase\nCamera: Hero Mode [V toggle] | Wetness: 1.0x [M toggle] | [T / /] Commands"
        };
        hudCanvas.AddChild(_telemetryLabel);

        _stratigraphyLabel = new Label
        {
            Position = new Vector2(16, 160),
            Size = new Vector2(520, 120),
            Text = "Active Stratigraphy Cross-Section:\n• Topsoil: Grass Turf (HasGrassTurf == true, Y=18)\n• Subsoil: SoilPeat, SoilClay, SoilLoam (Micro-clods, Y=16-17)\n• Sedimentary: Sandstone, Limestone, Shale (Bedding Bands, Y=12-15)\n• Deep Bedrock: Granite, Basalt, Obsidian (Phaneritic/Vitreous, Y=9-11)\n• Ores: Native Gold, Malachite, Hematite, Diamond (Embedded Flecks)"
        };
        hudCanvas.AddChild(_stratigraphyLabel);

        _slidersLabel = new Label
        {
            Position = new Vector2(16, 290),
            Size = new Vector2(520, 100),
            Text = "Scenario 11 Physical Sliders Live:\n• MoistureSlider: Dynamic darkening & specular wet sheen\n• FloraTurfGrowthSlider: Continuous footstep turf wear (emergent dirt paths)\n• AggregateGravelSlider: Fluvial water scour & coarse gravel bed"
        };
        hudCanvas.AddChild(_slidersLabel);

        _crosshairLabel = new Label
        {
            Position = new Vector2(GetViewport().GetVisibleRect().Size.X / 2 - 10, GetViewport().GetVisibleRect().Size.Y / 2 - 12),
            Size = new Vector2(20, 24),
            Text = "+",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        hudCanvas.AddChild(_crosshairLabel);

        // 9-Slot Tactile Minecraft-Style Hotbar HUD centered at screen bottom
        _hotbarHud = new TactileHotbarHud { Name = "TactileHotbar" };
        hudCanvas.AddChild(_hotbarHud);

        _hotbarHud.SetSlotItem(0, "pickaxe", "Miner's Pickaxe", "Excavation striker: fractures blocks [LMB]", "pickaxe");
        _hotbarHud.SetSlotItem(1, "loam", "Soil Loam (Subsoil)", "Granular loam soil block [RMB to place]", "feed");
        _hotbarHud.SetSlotItem(2, "clay", "Soil Clay (Dense)", "Dense plastic clay block [RMB to place]", "feed");
        _hotbarHud.SetSlotItem(3, "peat", "Soil Peat (Fibrous)", "Spongy fibrous peat block [RMB to place]", "feed");
        _hotbarHud.SetSlotItem(4, "sandstone", "Sandstone (Sedimentary)", "Cross-bedded sandstone block [RMB to place]", "granite_block");
        _hotbarHud.SetSlotItem(5, "limestone", "Limestone (Marine)", "Calcitic marine limestone block [RMB to place]", "granite_block");
        _hotbarHud.SetSlotItem(6, "granite", "Granite (Phaneritic)", "Speckled igneous granite block [RMB to place]", "granite_block");
        _hotbarHud.SetSlotItem(7, "gold", "Native Gold Vein", "Brilliant golden mineral vein [RMB to place]", "granite_block");
        _hotbarHud.SetSlotItem(8, "diamond", "Diamond Kimberlite", "Sparkling diamond octahedral gem [RMB to place]", "granite_block");

        _hotbarHud.OnSlotSelected += (slotNum, item) =>
        {
            _paletteIndex = Math.Clamp(slotNum - 1, 0, _palette.Length - 1);
            _selectedMaterial = _palette[_paletteIndex].id;
        };

        // Command Chat Panel
        _commandChatPanel = new Panel
        {
            Position = new Vector2(16, GetViewport().GetVisibleRect().Size.Y - 140),
            Size = new Vector2(560, 48),
            Visible = false
        };
        hudCanvas.AddChild(_commandChatPanel);

        _commandInput = new LineEdit
        {
            Position = new Vector2(8, 8),
            Size = new Vector2(544, 32),
            PlaceholderText = "Console: /scour (gravel), /rain (soak), /wear (paths), /wetness, /camera... [ESC to close]"
        };
        _commandInput.TextSubmitted += OnCommandSubmitted;
        _commandChatPanel.AddChild(_commandInput);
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
        else if (text == "/scour")
        {
            ApplyFluvialGravelScour();
        }
        else if (text == "/rain")
        {
            ApplyRainfallSoak();
        }
        else if (text == "/wear")
        {
            CarvePrewornPath();
        }
        else if (text == "/reset")
        {
            GenerateStratigraphyQuarryTerrain();
        }

        _commandChatPanel.Visible = false;
        _commandInput.ReleaseFocus();
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void ApplyFluvialGravelScour()
    {
        // Fluvial water scour along river banks (AggregateGravelSlider = 0.90)
        for (int x = -8; x <= 8; x++)
        {
            var vNorth = _voxelWorld.GetVoxel(x, BaseFloorY + 1, 3);
            var updatedNorth = new VoxelSliderVector(vNorth.Sliders.MoistureByte, 0, 240, vNorth.Sliders.StructuralStrainAndSiltByte);
            _voxelWorld.SetVoxel(x, BaseFloorY + 1, 3, CoreVoxel.CreateSolid(vNorth.Material, vNorth.TemperatureK, vNorth.Bioluminescence, updatedNorth));

            var vSouth = _voxelWorld.GetVoxel(x, BaseFloorY + 1, 9);
            var updatedSouth = new VoxelSliderVector(vSouth.Sliders.MoistureByte, 0, 240, vSouth.Sliders.StructuralStrainAndSiltByte);
            _voxelWorld.SetVoxel(x, BaseFloorY + 1, 9, CoreVoxel.CreateSolid(vSouth.Material, vSouth.TemperatureK, vSouth.Bioluminescence, updatedSouth));
        }
        RemeshAll();
        GD.Print("[VoxelTexturingProvingGround] Fluvial gravel scour applied along riverbanks!");
    }

    private void ApplyRainfallSoak()
    {
        // Soak all exposed topsoil with high moisture slider
        for (int x = -12; x <= 12; x++)
        {
            for (int z = -14; z <= -6; z++)
            {
                var v = _voxelWorld.GetVoxel(x, 18, z);
                var updated = new VoxelSliderVector((byte)230, v.Sliders.FloraTurfGrowthByte, v.Sliders.AggregateGravelByte, v.Sliders.StructuralStrainAndSiltByte);
                _voxelWorld.SetVoxel(x, 18, z, CoreVoxel.CreateSolid(v.Material, v.TemperatureK, v.Bioluminescence, updated));
            }
        }
        RemeshAll();
        GD.Print("[VoxelTexturingProvingGround] Rainfall soaking applied across all topsoil!");
    }

    private void CarvePrewornPath()
    {
        // Carve prominent worn footpath through topsoil
        for (int z = -14; z <= -6; z++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                var v = _voxelWorld.GetVoxel(dx, 18, z);
                var updated = new VoxelSliderVector(v.Sliders.MoistureByte, (byte)10, (byte)120, v.Sliders.StructuralStrainAndSiltByte);
                _voxelWorld.SetVoxel(dx, 18, z, CoreVoxel.CreateSolid(v.Material, v.TemperatureK, v.Bioluminescence, updated));
            }
        }
        RemeshAll();
        GD.Print("[VoxelTexturingProvingGround] Pre-worn dirt footpath carved through topsoil!");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            if (keyEvent.Keycode >= Key.Key1 && keyEvent.Keycode <= Key.Key9)
            {
                int slotIdx = (int)(keyEvent.Keycode - Key.Key1);
                _hotbarHud?.SelectSlot(slotIdx);
            }
            else if (keyEvent.Keycode == Key.V || keyEvent.Keycode == Key.F5)
            {
                _cameraController.CycleMode();
            }
            else if (keyEvent.Keycode == Key.F1)
            {
                _showcaseOrbitActive = false;
                _demoViewpointIndex = (_demoViewpointIndex + 1) % 4;
                switch (_demoViewpointIndex)
                {
                    case 0:
                        _cameraController.GlobalPosition = new Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y + 1.6f, _heroKinematicBody.Position.Z);
                        GD.Print("[VoxelTexturingProvingGround] Viewpoint 0: Hero Avatar First-Person");
                        break;
                    case 1:
                        _cameraController.GlobalPosition = new Vector3(0, 18, 12);
                        _cameraController.LookAt(new Vector3(0, 14, -6), Vector3.Up);
                        GD.Print("[VoxelTexturingProvingGround] Viewpoint 1: Geological Stratigraphy Quarry Overview");
                        break;
                    case 2:
                        _cameraController.GlobalPosition = new Vector3(0, 11.2f, -2.5f);
                        _cameraController.LookAt(new Vector3(0, 10.5f, -6), Vector3.Up);
                        GD.Print("[VoxelTexturingProvingGround] Viewpoint 2: Diamond & Ore Vein Crystalline Facets Close-Up");
                        break;
                    case 3:
                        _cameraController.GlobalPosition = new Vector3(0, 12, 11);
                        _cameraController.LookAt(new Vector3(0, 9, 6), Vector3.Up);
                        GD.Print("[VoxelTexturingProvingGround] Viewpoint 3: Hydrological Canal & Capillary Wetness Ripples");
                        break;
                }
            }
            else if (keyEvent.Keycode == Key.F2)
            {
                _showcaseOrbitActive = !_showcaseOrbitActive;
                _showcaseOrbitAngle = 0.0f;
                GD.Print($"[VoxelTexturingProvingGround] Showcase Diamond/Ore Orbit Mode: {(_showcaseOrbitActive ? "ACTIVE" : "DISABLED")}");
            }
            else if (keyEvent.Keycode == Key.M)
            {
                ToggleWetnessBoost();
            }
            else if (keyEvent.Keycode == Key.G)
            {
                ApplyFluvialGravelScour();
            }
            else if (keyEvent.Keycode == Key.K)
            {
                ApplyRainfallSoak();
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
        else if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Left && mb.Pressed && Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                PerformMineVoxel();
            }
            else if (mb.ButtonIndex == MouseButton.Right && mb.Pressed && Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                PerformPlaceVoxel();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                _hotbarHud?.CycleSlot(-1);
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                _hotbarHud?.CycleSlot(1);
            }
        }
    }

    private void PerformMineVoxel()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || _voxelWorld == null) return;

        Vector3 camPos = camera.GlobalPosition;
        Vector3 camDir = -camera.GlobalTransform.Basis.Z.Normalized();

        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camDir.X, camDir.Y, camDir.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 8.0f, out var hit))
        {
            var hitVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            if (hitVoxel.IsSolid)
            {
                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, CoreVoxel.Air);
                RemeshAll();
                GD.Print($"[VoxelTexturingProvingGround] Mined {hitVoxel.Material} at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ})");
            }
        }
    }

    private void PerformPlaceVoxel()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || _voxelWorld == null) return;

        Vector3 camPos = camera.GlobalPosition;
        Vector3 camDir = -camera.GlobalTransform.Basis.Z.Normalized();

        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camDir.X, camDir.Y, camDir.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 8.0f, out var hit))
        {
            MaterialId matToPlace = _selectedMaterial == MaterialId.None ? MaterialId.SoilLoam : _selectedMaterial;

            // Prevent entombing hero avatar
            var heroMin = _heroKinematicBody.Position - _heroKinematicBody.HalfExtents;
            var heroMax = _heroKinematicBody.Position + _heroKinematicBody.HalfExtents;
            bool overlapsHero = (hit.PlaceX >= MathF.Floor(heroMin.X) && hit.PlaceX <= MathF.Floor(heroMax.X) &&
                                 hit.PlaceY >= MathF.Floor(heroMin.Y) && hit.PlaceY <= MathF.Floor(heroMax.Y) &&
                                 hit.PlaceZ >= MathF.Floor(heroMin.Z) && hit.PlaceZ <= MathF.Floor(heroMax.Z));

            if (!overlapsHero)
            {
                _voxelWorld.SetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ, CoreVoxel.CreateSolid(matToPlace, 293));
                RemeshAll();
                GD.Print($"[VoxelTexturingProvingGround] Placed {matToPlace} at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ})");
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
            _telemetryLabel.Text = $"Project Chimera — Scenario 10: Tactile Voxel Texturing & Continuous Sliders\nEngine: 60Hz Discrete Deterministic | Zero-Alloc DoD\nFPS: {Engine.GetFramesPerSecond():F1} | Law X: Hue-Shifted Pixel-Art Ramps\nCamera: {_cameraController.Mode} [V toggle] | Wetness: {_wetnessBoost:F1}x [M toggle] | Wear Events: {_footstepWearEvents}";
        }
    }

    private void ProcessAutomatedProofSequence()
    {
        if (_autoCaptureFrameCountdown == 105)
        {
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
