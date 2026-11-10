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
using Chimera.Staging.FogOfWar;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 07:
/// - 3D Subterranean Fog of War, Line-of-Sight Raycasting & Anti-Cheat Cutaway Occlusion.
/// - Unmined Mountain Ridge (Seed 1337UL) occluding a subterranean cavern chamber with ancient relics and gold veins.
/// - Deep pitch-black cutaway stone (#08080A) preventing players from scouting hidden chambers via Z-slice peeling.
/// - Multi-Benefit Meshing Cull: 100% undiscovered chunks skip GPU meshing to preserve VRAM.
/// - Dynamic stationary torch placement [F] and pickaxe tunneling [LMB] to breach and illuminate the cavern.
/// - Controls:
///   [LMB] Mine voxel block / excavate tunnel into mountain
///   [RMB] Place selected hotbar block
///   [F]   Place stationary torch at targeted surface
///   [Q/E] Z-Slice cutaway plane down / up (Anti-Cheat proof)
///   [T]   Toggle Debug Full Reveal (inspect what mountain is hiding)
///   [R]   Reset world terrain and fog of war
///   [F12] Capture proof screenshot
///   [ESC] Toggle mouse cursor capture
/// </summary>
public partial class FogOfWarProvingGround : Node3D
{
    private const ulong WorldSeed = 1337UL;
    private const int BaseFloorY = 16;
    private const int MountainMinX = 1;
    private const int MountainMaxX = 24;
    private const int CavernMinX = 8;
    private const int CavernMaxX = 20;
    private const int CavernMinY = 17;
    private const int CavernMaxY = 24;
    private const int CavernMinZ = -6;
    private const int CavernMaxZ = 6;

    // 3D Fog volume bounding dimensions
    private const int FogDimX = 56;
    private const int FogDimY = 24;
    private const int FogDimZ = 56;
    private const int FogMinX = -24;
    private const int FogMinY = 12;
    private const int FogMinZ = -28;

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private SubterraneanFogOfWarEngine _fowEngine = null!;
    private KinematicBodyState _heroKinematicBody;

    // 3D Fog Texture & Shader Material
    private ImageTexture3D _fogTexture3D = null!;
    private ShaderMaterial _fogShaderMaterial = null!;
    private float _sliceY = 32.0f;
    private bool _debugRevealAll = false;
    private bool _cavernBreached = false;

    // Tactical Building & Mining
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.RockGranite, "1: Granite (Mountain)"),
        (MaterialId.RockLimestone, "2: Limestone"),
        (MaterialId.RockBasalt, "3: Basalt"),
        (MaterialId.MetalGold, "4: Gold Ore (Hidden)"),
        (MaterialId.MetalAdamantine, "5: Adamantine (Hidden)"),
        (MaterialId.SoilLoam, "6: Loam")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.RockGranite;
    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;

    // HUD & Telemetry
    private Label _telemetryLabel = null!;
    private Label _statusBanner = null!;
    private Label _hotbarLabel = null!;
    private Label _crosshairLabel = null!;

    // 10Hz LOS Update Timer
    private float _losTimer = 0.0f;
    private const float LosInterval = 0.10f; // 10Hz

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 100;

    public override void _Ready()
    {
        // 1. Setup Environment & Lighting
        SetupEnvironment();

        // 2. Initialize Voxel World & Presentation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation
        {
            VoxelWorldVolume = _voxelWorld
        };
        AddChild(_voxelPresentation);

        // 3. Initialize Fog of War Engine
        _fowEngine = new SubterraneanFogOfWarEngine(_voxelWorld, maxRayRadius: 14);
        _voxelPresentation.FogOfWarEngine = _fowEngine;

        // 4. Generate Procedural Mountain with Hidden Subterranean Cavern
        GenerateMountainAndSecretCavern();

        // 5. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 6. Setup 3D Fog of War Shader & 3D Texture
        SetupFogOfWarShader();

        // 7. Setup 3D Voxel Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 8. Build Interactive On-Screen HUD
        SetupHud();

        // 9. Initial LOS step & chunk meshing
        UpdateLineOfSightAndTexture();
        RemeshWorldWithFilter();

        // 10. Check CLI arguments for automated proof capture
        CheckAutoCaptureArgs();

        GD.Print("[FogOfWarProvingGround] Scenario 07 loaded successfully (Real Seed: 1337)!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-fow")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 100;
                GD.Print("[FogOfWarProvingGround] Automated CLI proof capture active! Will record frames and exit.");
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

        // Run 10Hz Line of Sight & 3D Fog texture refresh
        _losTimer += (float)delta;
        if (_losTimer >= LosInterval)
        {
            _losTimer = 0.0f;
            UpdateLineOfSightAndTexture();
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
            Position = new Vector3(15, 30, 20),
            RotationDegrees = new Vector3(-45, 45, 0),
            ShadowEnabled = true,
            LightColor = new Color(1.0f, 0.98f, 0.94f),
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
                        SkyTopColor = new Color(0.18f, 0.42f, 0.85f),
                        SkyHorizonColor = new Color(0.65f, 0.75f, 0.90f),
                        GroundBottomColor = new Color(0.10f, 0.12f, 0.15f),
                        GroundHorizonColor = new Color(0.50f, 0.60f, 0.72f)
                    }
                },
                AmbientLightColor = new Color(0.40f, 0.45f, 0.55f),
                AmbientLightEnergy = 0.75f
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateMountainAndSecretCavern()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 2, 1));

        // 1. Clear Western valley floor (Hero spawn area) from X: -20 to 0, Z: -16 to 16
        for (int x = -20; x <= 0; x++)
        {
            for (int z = -16; z <= 16; z++)
            {
                for (int y = BaseFloorY + 1; y <= BaseFloorY + 16; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
                _voxelWorld.SetVoxel(x, BaseFloorY, z, new CoreVoxel(MaterialId.RockGranite));
            }
        }

        // 2. Build Solid Mountain Wall from X: 1 to 24, Y: 17 to 28, Z: -16 to 16
        for (int x = MountainMinX; x <= MountainMaxX; x++)
        {
            for (int z = -16; z <= 16; z++)
            {
                for (int y = BaseFloorY + 1; y <= BaseFloorY + 12; y++)
                {
                    MaterialId mat = (x % 3 == 0) ? MaterialId.RockBasalt : MaterialId.RockGranite;
                    _voxelWorld.SetVoxel(x, y, z, new CoreVoxel(mat));
                }
            }
        }

        // 3. Hollow out the Secret Subterranean Cavern deep inside the mountain
        for (int x = CavernMinX; x <= CavernMaxX; x++)
        {
            for (int z = CavernMinZ; z <= CavernMaxZ; z++)
            {
                for (int y = CavernMinY; y <= CavernMaxY; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
            }
        }

        // 4. Construct ancient stone pillars and rich ore veins inside the cavern
        // Central Gold Vein
        for (int y = CavernMinY; y <= CavernMinY + 4; y++)
        {
            _voxelWorld.SetVoxel(14, y, 0, new CoreVoxel(MaterialId.MetalGold));
            _voxelWorld.SetVoxel(14, y, 1, new CoreVoxel(MaterialId.MetalGold));
        }

        // Adamantine vein in rear alcove
        for (int y = CavernMinY; y <= CavernMinY + 3; y++)
        {
            _voxelWorld.SetVoxel(19, y, -2, new CoreVoxel(MaterialId.MetalAdamantine));
            _voxelWorld.SetVoxel(19, y, -3, new CoreVoxel(MaterialId.MetalAdamantine));
        }

        // Ancient Basalt Pillar
        for (int y = CavernMinY; y <= CavernMaxY; y++)
        {
            _voxelWorld.SetVoxel(10, y, -4, new CoreVoxel(MaterialId.RockBasalt));
            _voxelWorld.SetVoxel(10, y, 4, new CoreVoxel(MaterialId.RockBasalt));
        }

        _cavernBreached = false;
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

        // Spawn Hero in Western Valley, facing East towards the unmined mountain
        float spawnY = BaseFloorY + 1.01f;
        Vector3 spawnPos = new Vector3(-8.5f, spawnY, 0.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(-MathF.PI * 0.5f, -0.05f); // Yaw -90 deg faces East (+X) towards the mountain!

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        _fowEngine.SetHeroSight((int)spawnPos.X, (int)spawnPos.Y + 1, (int)spawnPos.Z, radius: 14);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void SetupFogOfWarShader()
    {
        var shader = GD.Load<Shader>("res://Shaders/subterranean_fog_of_war.gdshader");
        _fogShaderMaterial = new ShaderMaterial
        {
            Shader = shader
        };

        _fogShaderMaterial.SetShaderParameter("u_slice_y", _sliceY);
        _fogShaderMaterial.SetShaderParameter("u_slice_cap_darkness", 0.38f);
        _fogShaderMaterial.SetShaderParameter("u_fog_world_min", new Vector3(FogMinX, FogMinY, FogMinZ));
        _fogShaderMaterial.SetShaderParameter("u_fog_world_max", new Vector3(FogMinX + FogDimX, FogMinY + FogDimY, FogMinZ + FogDimZ));
        _fogShaderMaterial.SetShaderParameter("u_fog_enabled", true);
        _fogShaderMaterial.SetShaderParameter("u_debug_reveal_all", _debugRevealAll);

        // Pre-create 3D Fog texture
        _fogTexture3D = new ImageTexture3D();
        var images = new global::Godot.Collections.Array<Image>();
        for (int z = 0; z < FogDimZ; z++)
        {
            byte[] layerBytes = new byte[FogDimX * FogDimY];
            var img = Image.CreateFromData(FogDimX, FogDimY, false, Image.Format.R8, layerBytes);
            images.Add(img);
        }
        _fogTexture3D.Create(Image.Format.R8, FogDimX, FogDimY, FogDimZ, false, images);
        _fogShaderMaterial.SetShaderParameter("u_fog_mask", _fogTexture3D);
    }

    private void UpdateLineOfSightAndTexture()
    {
        if (_cameraController?.Camera == null) return;

        Vector3 heroPos = _cameraController.Camera.GlobalPosition;
        _fowEngine.SetHeroSight((int)MathF.Round(heroPos.X), (int)MathF.Round(heroPos.Y), (int)MathF.Round(heroPos.Z), radius: 14);
        _fowEngine.UpdateLineOfSight();

        // Check if cavern chamber has been breached by LOS
        if (!_cavernBreached)
        {
            if (_fowEngine.GetDiscoveryState(14, CavernMinY + 1, 0) == DiscoveryState.ActiveLineOfSight)
            {
                _cavernBreached = true;
                if (_statusBanner != null)
                {
                    _statusBanner.Text = "[!] CAVERN BREACHED! Line-of-sight penetrated mountain into secret subterranean chamber!";
                }
            }
        }

        // Refresh 3D Texture
        UpdateFogTexture3D();
    }

    private void UpdateFogTexture3D()
    {
        var images = new global::Godot.Collections.Array<Image>();
        int sliceArea = FogDimX * FogDimY;

        for (int lz = 0; lz < FogDimZ; lz++)
        {
            byte[] layerBytes = new byte[sliceArea];
            int wz = FogMinZ + lz;

            for (int ly = 0; ly < FogDimY; ly++)
            {
                int wy = FogMinY + ly;
                int rowOffset = ly * FogDimX;

                for (int lx = 0; lx < FogDimX; lx++)
                {
                    int wx = FogMinX + lx;
                    DiscoveryState state = _fowEngine.GetDiscoveryState(wx, wy, wz);

                    // 0 = Undiscovered (0), 1 = ExploredFog (128), 2 = ActiveLOS (255)
                    byte val = state switch
                    {
                        DiscoveryState.ActiveLineOfSight => 255,
                        DiscoveryState.ExploredFog => 128,
                        _ => 0
                    };
                    layerBytes[rowOffset + lx] = val;
                }
            }

            var img = Image.CreateFromData(FogDimX, FogDimY, false, Image.Format.R8, layerBytes);
            images.Add(img);
        }

        _fogTexture3D.Update(images);
    }

    /// <summary>
    /// Remeshes the world while applying the Multi-Benefit Greedy Mesher Filter:
    /// Chunks that are 100% undiscovered are completely skipped, preserving GPU VRAM!
    /// </summary>
    private void RemeshWorldWithFilter()
    {
        var chunkMeshes = new List<ChunkMeshData>(64);
        _voxelWorld.RemeshDirty(_mesher, chunkMeshes);

        foreach (var meshData in chunkMeshes)
        {
            // Multi-benefit check: skip 100% undiscovered chunks unless debug reveal is active
            if (!_debugRevealAll && !_fowEngine.ShouldMeshChunk(meshData.Coord))
            {
                continue;
            }

            _voxelPresentation.ApplyChunkMesh(meshData, _fogShaderMaterial);
        }
        _voxelPresentation.InvalidateSliceCap();
        if (_sliceY < 200.0f && _cameraController != null)
        {
            _voxelPresentation.UpdateSliceCap(_sliceY, _cameraController.HeroPosition);
        }
    }

    private void SetupPlacementPreview()
    {
        var boxMesh = new BoxMesh { Size = new Vector3(1.02f, 1.02f, 1.02f) };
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

    private void SetupHud()
    {
        var canvas = new CanvasLayer { Name = "HUD" };
        AddChild(canvas);

        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 20),
            Size = new Vector2(850, 180),
            ThemeTypeVariation = "HeaderSmall"
        };
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.95f, 1.0f));
        _telemetryLabel.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.9f));
        _telemetryLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        _telemetryLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        canvas.AddChild(_telemetryLabel);

        _statusBanner = new Label
        {
            Position = new Vector2(24, 245),
            Size = new Vector2(850, 40)
        };
        _statusBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.2f));
        _statusBanner.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.9f));
        canvas.AddChild(_statusBanner);

        _hotbarLabel = new Label
        {
            Position = new Vector2(24, 660),
            Size = new Vector2(900, 36)
        };
        _hotbarLabel.AddThemeColorOverride("font_color", new Color(0.4f, 1.0f, 0.7f));
        _hotbarLabel.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.9f));
        canvas.AddChild(_hotbarLabel);

        _crosshairLabel = new Label
        {
            Position = new Vector2(635, 350),
            Text = "+"
        };
        _crosshairLabel.AddThemeColorOverride("font_color", new Color(1.0f, 1.0f, 1.0f, 0.8f));
        canvas.AddChild(_crosshairLabel);
    }

    private void UpdateTelemetry()
    {
        string antiCheatStatus = _cavernBreached
            ? "[!] BREACHED: Subterranean chamber uncovered & illuminated"
            : "[OK] ACTIVE OCCLUSION: Hidden cavern occluded by mountain (#08080A)";

        string debugMode = _debugRevealAll ? "ON (Full Reveal)" : "OFF (Strict Anti-Cheat)";

        _telemetryLabel.Text =
            "=========================================================================\n" +
            "  CHIMERA DESIGN LAB -- SCENARIO 07: 3D SUBTERRANEAN FOG OF WAR & OCCLUSION\n" +
            "=========================================================================\n" +
            $"Status: {antiCheatStatus}\n" +
            $"Active LOS Voxels: {_fowEngine.ActiveVoxelCount} | Discovered Chunks: {_fowEngine.DiscoveredChunkCount} | Torches: {_fowEngine.PlacedTorchCount}\n" +
            $"Z-Slice Cutaway: Y={_sliceY:F1} | Debug Reveal [T]: {debugMode}\n" +
            $"Multi-Benefit Synergy: 100% undiscovered chunks skip GPU meshing (0 VRAM allocation)\n" +
            "-------------------------------------------------------------------------\n" +
            "Controls: [LMB] Mine Tunnel | [RMB] Build | [F] Place Torch | [Q/E] Z-Slice | [T] Debug Reveal | [R] Reset | [F12] Shot";

        _hotbarLabel.Text = $"Selected Block: {_palette[_paletteIndex].name}  [Hotkeys: 1-6] | [F] Torch Station";
    }

    private void UpdatePlacementPreview()
    {
        if (_cameraController?.Camera == null || _placementPreviewBox == null) return;

        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 6.5f, out var hit))
        {
            _placementPreviewBox.Visible = true;
            _placementPreviewBox.Position = new Vector3(
                hit.PlaceX + 0.5f,
                hit.PlaceY + 0.5f,
                hit.PlaceZ + 0.5f
            );
        }
        else
        {
            _placementPreviewBox.Visible = false;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            if (keyEvent.Keycode == Key.Key1) { _paletteIndex = 0; _selectedMaterial = _palette[0].id; }
            else if (keyEvent.Keycode == Key.Key2) { _paletteIndex = 1; _selectedMaterial = _palette[1].id; }
            else if (keyEvent.Keycode == Key.Key3) { _paletteIndex = 2; _selectedMaterial = _palette[2].id; }
            else if (keyEvent.Keycode == Key.Key4) { _paletteIndex = 3; _selectedMaterial = _palette[3].id; }
            else if (keyEvent.Keycode == Key.Key5) { _paletteIndex = 4; _selectedMaterial = _palette[4].id; }
            else if (keyEvent.Keycode == Key.Key6) { _paletteIndex = 5; _selectedMaterial = _palette[5].id; }
            else if (keyEvent.Keycode == Key.F)
            {
                PlaceTorchAtTarget();
            }
            else if (keyEvent.Keycode == Key.Q)
            {
                _sliceY = Mathf.Clamp(_sliceY - 1.0f, 15.0f, 32.0f);
                _fogShaderMaterial.SetShaderParameter("u_slice_y", _sliceY);
                _voxelPresentation.SetSliceY(_sliceY);
                if (_statusBanner != null) _statusBanner.Text = $"[Z-SLICE] Cutaway plane lowered to Y={_sliceY:F1}";
            }
            else if (keyEvent.Keycode == Key.E)
            {
                _sliceY = Mathf.Clamp(_sliceY + 1.0f, 15.0f, 32.0f);
                _fogShaderMaterial.SetShaderParameter("u_slice_y", _sliceY);
                _voxelPresentation.SetSliceY(_sliceY);
                if (_statusBanner != null) _statusBanner.Text = $"[Z-SLICE] Cutaway plane raised to Y={_sliceY:F1}";
            }
            else if (keyEvent.Keycode == Key.T)
            {
                _debugRevealAll = !_debugRevealAll;
                _fogShaderMaterial.SetShaderParameter("u_debug_reveal_all", _debugRevealAll);
                RemeshWorldWithFilter();
                if (_statusBanner != null) _statusBanner.Text = _debugRevealAll ? "[DEBUG] Full Reveal ACTIVE (Inspecting mountain interior)" : "[DEBUG] Strict Fog of War restored";
            }
            else if (keyEvent.Keycode == Key.R)
            {
                ResetProvingGround();
            }
            else if (keyEvent.Keycode == Key.F12)
            {
                CaptureScreenshot("screenshot_manual_fow.png");
            }
            else if (keyEvent.Keycode == Key.Escape)
            {
                Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                    ? Input.MouseModeEnum.Visible
                    : Input.MouseModeEnum.Captured;
            }
        }
        else if (@event is InputEventMouseButton mouseEvent && mouseEvent.Pressed)
        {
            if (mouseEvent.ButtonIndex == MouseButton.Left)
            {
                MineTargetedBlock();
            }
            else if (mouseEvent.ButtonIndex == MouseButton.Right)
            {
                PlaceSelectedBlock();
            }
        }
    }

    private void MineTargetedBlock()
    {
        if (_cameraController?.Camera == null) return;
        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 6.5f, out var hit))
        {
            _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, CoreVoxel.Air);
            UpdateLineOfSightAndTexture();
            RemeshWorldWithFilter();
        }
    }

    private void PlaceSelectedBlock()
    {
        if (_cameraController?.Camera == null) return;
        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 6.5f, out var hit))
        {
            _voxelWorld.SetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ, new CoreVoxel(_selectedMaterial));
            UpdateLineOfSightAndTexture();
            RemeshWorldWithFilter();
        }
    }

    private void PlaceTorchAtTarget()
    {
        if (_cameraController?.Camera == null) return;
        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 6.5f, out var hit))
        {
            _fowEngine.AddTorch(hit.PlaceX, hit.PlaceY, hit.PlaceZ, radius: 10);
            UpdateLineOfSightAndTexture();
            RemeshWorldWithFilter();

            if (_statusBanner != null) _statusBanner.Text = $"[TORCH PLACED] Stationary torch illuminated at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ})!";
        }
    }

    private void ResetProvingGround()
    {
        _fowEngine.ResetAll();
        _fowEngine.ClearTorches();
        GenerateMountainAndSecretCavern();
        _sliceY = 32.0f;
        _fogShaderMaterial.SetShaderParameter("u_slice_y", _sliceY);
        _voxelPresentation.SetSliceY(_sliceY);
        _debugRevealAll = false;
        _fogShaderMaterial.SetShaderParameter("u_debug_reveal_all", false);
        UpdateLineOfSightAndTexture();
        RemeshWorldWithFilter();

        if (_statusBanner != null) _statusBanner.Text = "[RESET] Mountain ridge restored and fog of war cleared.";
    }

    private void ProcessAutomatedProofSequence()
    {
        _autoCaptureFrameCountdown--;

        // Frame 70: Capture Before screenshot (Undiscovered Mountain occluding cavern)
        if (_autoCaptureFrameCountdown == 70)
        {
            CaptureScreenshot("screenshot_01_undiscovered_mountain.png");
        }
        // Frame 50: Excavate tunnel into subterranean chamber
        else if (_autoCaptureFrameCountdown == 50)
        {
            for (int x = MountainMinX; x <= CavernMinX; x++)
            {
                _voxelWorld.SetVoxel(x, BaseFloorY + 1, 0, CoreVoxel.Air);
                _voxelWorld.SetVoxel(x, BaseFloorY + 2, 0, CoreVoxel.Air);
            }
            // Place torch inside cavern chamber
            _fowEngine.AddTorch(14, CavernMinY + 1, 0, radius: 12);
            UpdateLineOfSightAndTexture();
            RemeshWorldWithFilter();
        }
        // Frame 35: Capture After screenshot (Cavern Illuminated)
        else if (_autoCaptureFrameCountdown == 35)
        {
            CaptureScreenshot("screenshot_02_illuminated_cavern.png");
        }
        // Frame 18: Slice Z down to Y=20 and switch to Commander Orbit looking down at the mountain cutaway
        else if (_autoCaptureFrameCountdown == 22)
        {
            _sliceY = 20.0f;
            _cameraController.Mode = CameraMode.CommanderOrbit;
            _fogShaderMaterial.SetShaderParameter("u_slice_y", _sliceY);
            _voxelPresentation.SetSliceY(_sliceY, new Vector3(10.0f, 18.0f, 0.0f));
            _voxelPresentation.InvalidateSliceCap();
            _voxelPresentation.UpdateSliceCap(_sliceY, new Vector3(10.0f, 18.0f, 0.0f));
        }
        else if (_autoCaptureFrameCountdown == 15)
        {
            CaptureScreenshot("screenshot_03_cutaway_anticheat_proof.png");
        }
        // Frame 0: Exit
        else if (_autoCaptureFrameCountdown <= 0)
        {
            GD.Print("[FogOfWarProvingGround] Automated proof sequence completed successfully!");
            GetTree().Quit(0);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            CaptureScreenshot("screenshot_exit_fow_proof.png");
        }
    }

    private void CaptureScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string globalRes = ProjectSettings.GlobalizePath("res://");
            string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/07_subterranean_fog_of_war"));

            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[FogOfWarProvingGround] Proof screenshot saved: {targetFile}");
            if (_statusBanner != null) _statusBanner.Text = $"[SCREENSHOT] Saved to {fileName}!";
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[FogOfWarProvingGround] Failed to save screenshot: {ex.Message}");
        }
    }
}
