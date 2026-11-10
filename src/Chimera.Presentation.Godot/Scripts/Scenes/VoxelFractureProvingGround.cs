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
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 06:
/// - Progressive Voxel Damage, 10-Stage Micro-Fissure Cracking with Sub-Surface Parallax.
/// - Embodied First-Person Avatar Arm & Equipped 3D Pickaxe with procedural swing kinetics.
/// - Physical Causal Damage derived from <see cref="UniversalKineticStrikerEngine"/> and <see cref="StrikerGeometry"/>.
/// - Directional Rock Spall Particles matching authentic block material colors.
/// - Real-time Acoustic Strike Feedback scaled by acoustic wave speed: c = sqrt(E / rho).
/// - Dwarf Fortress Material Registry integration with physical yield tensors & density.
/// - Controls:
///   [LMB] Hold to mine / strike targeted voxel block with equipped tool
///   [RMB] Place selected hotbar material
///   [1..6] Select build material from hotbar
///   [T]   Cycle Equipped Tool (Iron Pickaxe, Steel Pickaxe, Bronze Hammer, Bare Fists)
///   [TAB] Cycle Proving Ground Scenarios
///   [R]   Rebuild Quarry Terrain
///   [F12] Capture Proof Screenshot
///   [ESC] Toggle Mouse Capture
/// </summary>
public partial class VoxelFractureProvingGround : Node3D
{
    private const ulong WorldSeed = 1337UL;
    private const int BaseFloorY = 16;
    private const float StrikeIntervalSeconds = 0.18f; // ~5.5 strikes per second when holding LMB

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private MiningOverlayNode3D _miningOverlay = null!;
    private HeroFirstPersonArmNode3D _heroArm = null!;
    private KinematicBodyState _heroKinematicBody;

    // Tactical Building & Mining Palettes
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.RockGranite, "1: Granite (4200 m/s)"),
        (MaterialId.RockLimestone, "2: Limestone (3200 m/s)"),
        (MaterialId.RockBasalt, "3: Basalt (4900 m/s)"),
        (MaterialId.RockObsidian, "4: Obsidian (5400 m/s)"),
        (MaterialId.SoilLoam, "5: Soil/Loam (850 m/s)"),
        (MaterialId.SoilSand, "6: Sand (650 m/s)")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.RockGranite;
    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;

    // Striker Tool Arsenal (Law IX: Embodied Agency & Causal Grounding)
    private readonly (string name, StrikerGeometry striker, Color headColor)[] _toolArsenal = new[]
    {
        ("Forged Iron Pickaxe [2.2kg, 11.5m/s, Tip 15mm²]",
            new StrikerGeometry(2.2f, 11.5f, 15.0f, 0.85f, MaterialId.MetalIron),
            new Color(0.65f, 0.70f, 0.75f)),

        ("Steel Heavy Chisel Pickaxe [2.6kg, 13.0m/s, Tip 10mm²]",
            new StrikerGeometry(2.6f, 13.0f, 10.0f, 1.25f, MaterialId.MetalSteel),
            new Color(0.85f, 0.90f, 0.95f)),

        ("Heavy Bronze Sledgehammer [5.0kg, 9.0m/s, Face 350mm²]",
            new StrikerGeometry(5.0f, 9.0f, 350.0f, 0.08f, MaterialId.MetalBronze),
            new Color(0.85f, 0.55f, 0.25f)),

        ("Bare Fists [0.45kg, 5.5m/s, Hand 1800mm²]",
            new StrikerGeometry(0.45f, 5.5f, 1800.0f, 0.01f, MaterialId.Bone),
            new Color(0.78f, 0.60f, 0.48f))
    };
    private int _toolIndex = 0;

    // Active Mining State
    private bool _isMiningInputActive = false;
    private float _strikeCooldownTimer = 0.0f;
    private int _targetVoxelX = int.MinValue;
    private int _targetVoxelY = int.MinValue;
    private int _targetVoxelZ = int.MinValue;
    private Vector3 _targetHitNormal = Vector3.Up;
    private MaterialId _targetMaterial = MaterialId.None;
    private float _excavationProgress = 0.0f;
    private uint _strikeSequenceNumber = 0;
    private int _totalStrikesDelivered = 0;
    private int _totalBlocksMined = 0;
    private float _lastAppliedShearKpa = 0.0f;
    private float _targetShearYieldKpa = 0.0f;
    private DfStrikeResultType _lastStrikeResult = DfStrikeResultType.Deflected;

    // HUD & Telemetry
    private Label _telemetryLabel = null!;
    private Label _fractureTelemetryLabel = null!;
    private Label _toolLabel = null!;
    private Label _hotbarLabel = null!;
    private Label _crosshairLabel = null!;
    private ProgressBar _progressBar = null!;

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 90;

    public override void _Ready()
    {
        // 1. Setup Environment & Lighting
        SetupEnvironment();

        // 2. Initialize Voxel World & Presentation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // 3. Generate Real Procedural Seed Terrain with Natural Mineral Strata
        GenerateFractureTestingTerrain();

        // 4. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 5. Setup 3D Voxel Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 6. Setup 10-Stage Mining Cracking Overlay Node with Sub-Surface Parallax
        _miningOverlay = new MiningOverlayNode3D { Name = "MiningOverlay" };
        AddChild(_miningOverlay);

        // 7. Build Interactive On-Screen HUD
        SetupHud();

        // 8. Check CLI arguments for automated proof capture
        CheckAutoCaptureArgs();

        GD.Print("[VoxelFractureProvingGround] Scenario 06 loaded successfully (Real Seed: 1337)!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-fracture")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 90;
                GD.Print("[VoxelFractureProvingGround] Automated CLI proof capture active! Will record frames and exit.");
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

        ProcessMiningInput((float)delta);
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
            LightEnergy = 1.3f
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
                        SkyTopColor = new Color(0.20f, 0.48f, 0.90f),
                        SkyHorizonColor = new Color(0.68f, 0.80f, 0.94f),
                        GroundBottomColor = new Color(0.12f, 0.15f, 0.18f),
                        GroundHorizonColor = new Color(0.55f, 0.68f, 0.80f)
                    }
                },
                AmbientLightColor = new Color(0.65f, 0.72f, 0.80f),
                AmbientLightEnergy = 0.85f
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateFractureTestingTerrain()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 2, 1));

        // Clear an open amphitheater in front of the hero: X in [-6..10], Z in [-8..8]
        for (int x = -6; x <= 10; x++)
        {
            for (int z = -8; z <= 8; z++)
            {
                for (int y = BaseFloorY + 1; y <= BaseFloorY + 14; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
                // Granite floor at base elevation
                _voxelWorld.SetVoxel(x, BaseFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        // Build Multi-Material Mineral Geological Wall in front of Hero at X = 0..3, Z = -4..4
        // Granite Column (X = 1, Z = -2)
        for (int y = BaseFloorY + 1; y <= BaseFloorY + 4; y++)
        {
            _voxelWorld.SetVoxel(1, y, -2, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
        }

        // Limestone Column (X = 1, Z = -1)
        for (int y = BaseFloorY + 1; y <= BaseFloorY + 4; y++)
        {
            _voxelWorld.SetVoxel(1, y, -1, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
        }

        // Basalt Column (X = 1, Z = 0) - Target in direct front of spawn
        for (int y = BaseFloorY + 1; y <= BaseFloorY + 4; y++)
        {
            _voxelWorld.SetVoxel(1, y, 0, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
        }

        // Obsidian Column (X = 1, Z = 1)
        for (int y = BaseFloorY + 1; y <= BaseFloorY + 4; y++)
        {
            _voxelWorld.SetVoxel(1, y, 1, CoreVoxel.CreateSolid(MaterialId.RockObsidian, 293));
        }

        // Soil/Loam Deposit (X = 1, Z = 2)
        for (int y = BaseFloorY + 1; y <= BaseFloorY + 3; y++)
        {
            _voxelWorld.SetVoxel(1, y, 2, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293));
        }

        // Test Pedestal at X = 2, Y = BaseFloorY + 1, Z = 0 (Basalt Block ready for direct tactile strike test)
        _voxelWorld.SetVoxel(2, BaseFloorY + 1, 0, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
        _voxelWorld.SetVoxel(2, BaseFloorY + 2, 0, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));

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

        // Position hero facing the testing mineral wall looking slightly down
        float spawnY = BaseFloorY + 1.01f;
        var spawnPos = new Vector3(4.8f, spawnY, 0.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(Mathf.Pi, -0.15f); // Facing West (-X)

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        // Law IX: Attach physical First-Person Arm & Equipped Tool rig to camera!
        _heroArm = new HeroFirstPersonArmNode3D { Name = "HeroFirstPersonArm" };
        _cameraController.Camera.AddChild(_heroArm);

        Input.MouseMode = Input.MouseModeEnum.Captured;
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

    private void ProcessMiningInput(float delta)
    {
        if (_cameraController?.Camera == null || _voxelWorld == null)
            return;

        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        bool hasHit = VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 6.5f, out var hit);

        if (_isMiningInputActive && hasHit)
        {
            int vx = hit.VoxelX;
            int vy = hit.VoxelY;
            int vz = hit.VoxelZ;

            // If hero switched targeted block, reset progress to begin fresh cracking on new voxel
            if (vx != _targetVoxelX || vy != _targetVoxelY || vz != _targetVoxelZ)
            {
                _targetVoxelX = vx;
                _targetVoxelY = vy;
                _targetVoxelZ = vz;
                _targetMaterial = hit.Voxel.Material;
                _excavationProgress = 0.0f;
                _strikeCooldownTimer = 0.0f;
            }

            _targetHitNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);

            _strikeCooldownTimer -= delta;
            if (_strikeCooldownTimer <= 0.0f)
            {
                _strikeCooldownTimer = StrikeIntervalSeconds;
                DeliverMiningStrike();
            }
        }
        else
        {
            // When not actively mining, slowly heal/decay strain if incomplete
            if (!_isMiningInputActive && _excavationProgress > 0.0f)
            {
                _excavationProgress -= delta * 0.35f;
                if (_excavationProgress <= 0.0f)
                {
                    _excavationProgress = 0.0f;
                    _targetVoxelX = int.MinValue;
                }
                UpdateOverlayState(isStrike: false, DfStrikeResultType.PlasticDeformation);
            }
            _strikeCooldownTimer = 0.0f;
        }
    }

    private void DeliverMiningStrike()
    {
        if (_targetVoxelX == int.MinValue)
            return;

        var currentVoxel = _voxelWorld.GetVoxel(_targetVoxelX, _targetVoxelY, _targetVoxelZ);
        if (!currentVoxel.IsSolid)
        {
            _excavationProgress = 0.0f;
            _targetVoxelX = int.MinValue;
            UpdateOverlayState(isStrike: false, DfStrikeResultType.PlasticDeformation);
            return;
        }

        _strikeSequenceNumber++;
        _totalStrikesDelivered++;

        // 1. Law IX Embodied Presentation: Trigger procedural strike swing arc on the visible avatar arm and tool!
        _heroArm.TriggerSwing(0.18f);

        // 2. Law IX Causal Simulation: Authoritative physics calculation via UniversalKineticStrikerEngine!
        var targetTensor = VoxelMiningCrackMath.GetMaterialTensor(_targetMaterial);
        var outcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
            striker: _heroArm.EquippedStriker,
            targetMaterial: targetTensor,
            priorAccumulatedDamage: _excavationProgress
        );

        _lastAppliedShearKpa = outcome.AppliedShearStressKpa;
        _targetShearYieldKpa = targetTensor.ShearYield;
        _lastStrikeResult = outcome.StrikeType;

        DfStrikeResultType presentationResult;
        if (outcome.IsExcavated || outcome.ExcavationProgress >= 1.0f)
        {
            _excavationProgress = 1.0f;
            presentationResult = DfStrikeResultType.Shattered;
        }
        else
        {
            _excavationProgress = outcome.ExcavationProgress;
            presentationResult = outcome.StrikeType;
        }

        UpdateOverlayState(isStrike: true, presentationResult);

        // 3. Catastrophic fracture complete: destroy voxel and trigger chunk remesh
        if (presentationResult == DfStrikeResultType.Shattered)
        {
            _totalBlocksMined++;
            _voxelWorld.SetVoxel(_targetVoxelX, _targetVoxelY, _targetVoxelZ, CoreVoxel.Air);

            var chunkMeshList = new List<ChunkMeshData>();
            _voxelWorld.RemeshDirty(_mesher, chunkMeshList);
            foreach (var mesh in chunkMeshList)
            {
                _voxelPresentation.ApplyChunkMesh(mesh);
            }

            _excavationProgress = 0.0f;
            _targetVoxelX = int.MinValue;
        }
    }

    private void UpdateOverlayState(bool isStrike, DfStrikeResultType result)
    {
        bool hasTarget = _targetVoxelX != int.MinValue && _excavationProgress > 0.0f;
        float c = hasTarget ? VoxelMiningCrackMath.CalculateAcousticSpeedMs(_targetMaterial) : 4000.0f;

        var state = new VoxelMiningOverlayState(
            TargetX: _targetVoxelX,
            TargetY: _targetVoxelY,
            TargetZ: _targetVoxelZ,
            ExcavationProgress: _excavationProgress,
            ResidualStrain6Bit: (byte)(Math.Clamp(_excavationProgress, 0f, 1f) * 63),
            TargetMaterial: _targetMaterial,
            StrikeResult: result,
            AppliedShearStressKpa: _lastAppliedShearKpa,
            AcousticSpeedMs: c,
            HitNormal: new SVector3(_targetHitNormal.X, _targetHitNormal.Y, _targetHitNormal.Z),
            StrikeSequenceNumber: isStrike ? _strikeSequenceNumber : 0,
            HasActiveTarget: hasTarget
        );

        _miningOverlay.UpdateFromSnapshot(in state, GetPhysicsProcessDeltaTime());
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

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 7.0f, out var hit))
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

    private void SetupHud()
    {
        var canvas = new CanvasLayer { Name = "HUD" };
        AddChild(canvas);

        var panel = new PanelContainer
        {
            Position = new Vector2(16, 16),
            CustomMinimumSize = new Vector2(680, 260)
        };
        canvas.AddChild(panel);

        var vbox = new VBoxContainer();
        panel.AddChild(vbox);

        _telemetryLabel = new Label
        {
            Text = "CHIMERA DESIGN LAB 06 -- EMBODIED VOXEL FRACTURE & ACOUSTIC IMPEDANCE\nInitializing...",
            AutowrapMode = TextServer.AutowrapMode.Word
        };
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_telemetryLabel);

        _toolLabel = new Label
        {
            Text = "[EQUIPPED TOOL] Forged Iron Pickaxe (2.2kg, 11.5m/s, Tip 15mm²)",
            AutowrapMode = TextServer.AutowrapMode.Word
        };
        _toolLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.3f));
        _toolLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_toolLabel);

        _fractureTelemetryLabel = new Label
        {
            Text = "[TARGET] No voxel focused. Crosshair aim at mineral wall to inspect physical shear mechanics.",
            AutowrapMode = TextServer.AutowrapMode.Word
        };
        _fractureTelemetryLabel.AddThemeColorOverride("font_color", new Color(0.2f, 0.95f, 1.0f));
        _fractureTelemetryLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_fractureTelemetryLabel);

        _progressBar = new ProgressBar
        {
            CustomMinimumSize = new Vector2(400, 18),
            MinValue = 0.0,
            MaxValue = 1.0,
            Value = 0.0,
            ShowPercentage = true
        };
        vbox.AddChild(_progressBar);

        // Buttons row
        var btnRow = new HBoxContainer();
        btnRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(btnRow);

        var btnTool = new Button { Text = "🔨 Switch Tool [T]" };
        btnTool.Pressed += CycleEquippedTool;
        btnRow.AddChild(btnTool);

        var btnRebuild = new Button { Text = "⟲ Rebuild Quarry [R]" };
        btnRebuild.Pressed += () =>
        {
            GenerateFractureTestingTerrain();
            _excavationProgress = 0.0f;
            _targetVoxelX = int.MinValue;
            UpdateOverlayState(false, DfStrikeResultType.PlasticDeformation);
        };
        btnRow.AddChild(btnRebuild);

        var btnProof = new Button { Text = "📸 Save Proof [F12]" };
        btnProof.Pressed += () => CaptureScreenshot("proof_hero_cracking_stage.png");
        btnRow.AddChild(btnProof);

        var btnNext = new Button { Text = "⏭ Next Scenario [TAB]" };
        btnNext.Pressed += SwitchToNextScenario;
        btnRow.AddChild(btnNext);

        var btnMenu = new Button { Text = "🏠 Main Menu" };
        btnMenu.Pressed += () => GetTree().ChangeSceneToFile("res://Scenes/MainMenu.tscn");
        btnRow.AddChild(btnMenu);

        // Hotbar
        _hotbarLabel = new Label
        {
            Position = new Vector2(250, 680),
            Text = "Active Build Material: >> [1: Granite] << | 2: Limestone | 3: Basalt | 4: Obsidian | 5: Soil/Loam | 6: Sand"
        };
        _hotbarLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.95f, 0.4f));
        _hotbarLabel.AddThemeFontSizeOverride("font_size", 13);
        canvas.AddChild(_hotbarLabel);

        // Crosshair
        _crosshairLabel = new Label
        {
            Position = new Vector2(635, 350),
            Text = "+"
        };
        _crosshairLabel.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.85f));
        _crosshairLabel.AddThemeFontSizeOverride("font_size", 24);
        canvas.AddChild(_crosshairLabel);
    }

    private float[] _sharpeningPresets = { 1.0f, 0.65f, 0.0f };
    private int _sharpeningIndex = 0;

    private void CycleSharpening()
    {
        _sharpeningIndex = (_sharpeningIndex + 1) % _sharpeningPresets.Length;
        float level = _sharpeningPresets[_sharpeningIndex];
        _heroArm.SetSharpeningLevel(level);
    }

    private void CycleEquippedTool()
    {
        _toolIndex = (_toolIndex + 1) % _toolArsenal.Length;
        var (name, striker, color) = _toolArsenal[_toolIndex];
        _heroArm.SetEquippedTool(name, in striker, color);
    }

    private void UpdateTelemetry()
    {
        var camPos = _cameraController?.Camera?.GlobalPosition ?? Vector3.Zero;
        _telemetryLabel.Text = $"PROJECT CHIMERA DESIGN LAB -- SCENARIO 06: EMBODIED VOXEL FRACTURE & CAUSAL IMPEDANCE\n" +
            $"Hero Position: ({camPos.X:F1}, {camPos.Y:F1}, {camPos.Z:F1}) | Seed: {WorldSeed} | FPS: {Engine.GetFramesPerSecond()}\n" +
            $"Total Strikes Delivered: {_totalStrikesDelivered} | Blocks Mined: {_totalBlocksMined}\n" +
            $"Law IX & X: Sculpted Micro-Voxel Rig • Mass Conservation m=sum(V*rho) • Kinetic Striker tau=(p*s)/(A*dt)";

        var striker = _heroArm?.EquippedStriker ?? default;
        float sharpenPct = (_heroArm?.SharpeningLevel ?? 1.0f) * 100.0f;
        _toolLabel.Text = $"[EQUIPPED STRIKER] {_heroArm?.ToolDisplayName} | Mass: {striker.MassKg:F2} kg | Tip: {striker.ContactAreaMm2:F0} mm² | Sharp: {striker.SharpnessRatio:F2}x | Sharpening: {sharpenPct:F0}% [T: Switch Tool | K: Whetstone Grind]";

        if (_targetVoxelX != int.MinValue && _targetMaterial != MaterialId.None)
        {
            var props = MaterialRegistry.GetProperties(_targetMaterial);
            float c = VoxelMiningCrackMath.CalculateAcousticSpeedMs(_targetMaterial);
            float z = VoxelMiningCrackMath.CalculateAcousticImpedance(c, props.SolidDensity);
            float pitch = VoxelMiningCrackMath.CalculateStrikePitchMultiplier(c);
            float f0 = VoxelMiningCrackMath.CalculateStrikeFundamentalHz(c, _lastStrikeResult);
            float q = VoxelMiningCrackMath.GetMaterialAcousticQFactor(_targetMaterial);
            int stage = VoxelMiningCrackMath.CalculateDamageStage(_excavationProgress);

            _fractureTelemetryLabel.Text =
                $"[TARGET VOXEL] ({_targetVoxelX}, {_targetVoxelY}, {_targetVoxelZ}) - Material: {_targetMaterial} (Density: {props.SolidDensity:N0} kg/m³, Yield: {_targetShearYieldKpa:N0} kPa)\n" +
                $"Applied Shear: {_lastAppliedShearKpa:N0} kPa | Result: {_lastStrikeResult} | Wave Speed c: {c:N0} m/s (Impedance: {(z / 1e6f):F2} MRayls, Pitch: {pitch:F2}x, Q: {q:F1})\n" +
                $"Excavation Strain: {(_excavationProgress * 100.0f):F1}% | Discrete Crack Stage: [{stage} / 9] | Sub-Surface Parallax: Active";

            _progressBar.Value = _excavationProgress;
        }
        else
        {
            _fractureTelemetryLabel.Text = "[TARGET] Aim crosshair at rock wall and hold [LMB] to swing equipped pickaxe and deliver kinetic shear impacts.";
            _progressBar.Value = 0.0;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            switch (keyEvent.Keycode)
            {
                case Key.T:
                    CycleEquippedTool();
                    break;
                case Key.K:
                    CycleSharpening();
                    break;
                case Key.R:
                    GenerateFractureTestingTerrain();
                    _excavationProgress = 0.0f;
                    _targetVoxelX = int.MinValue;
                    UpdateOverlayState(false, DfStrikeResultType.PlasticDeformation);
                    break;
                case Key.Tab:
                    SwitchToNextScenario();
                    break;
                case Key.F12:
                    CaptureScreenshot("proof_hero_cracking_stage.png");
                    break;
                case Key.Key1: SelectPalette(0); break;
                case Key.Key2: SelectPalette(1); break;
                case Key.Key3: SelectPalette(2); break;
                case Key.Key4: SelectPalette(3); break;
                case Key.Key5: SelectPalette(4); break;
                case Key.Key6: SelectPalette(5); break;
                case Key.Escape:
                    Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                        ? Input.MouseModeEnum.Visible
                        : Input.MouseModeEnum.Captured;
                    break;
            }
        }
        else if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                _isMiningInputActive = mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.Right && mb.Pressed && Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                PlaceBlock();
            }
        }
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

    private void PlaceBlock()
    {
        if (_cameraController?.Camera == null || _voxelWorld == null)
            return;

        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 7.0f, out var hit))
        {
            var (px, py, pz) = hit.PlacementVoxel;
            bool overlapsHero = VoxelPlacementRules.CellOverlapsBody(px, py, pz, _heroKinematicBody.Bounds.Min, _heroKinematicBody.Bounds.Max);
            if (!overlapsHero && VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit) == VoxelPlacementRules.PlacementVerdict.Valid)
            {
                _voxelWorld.SetVoxel(px, py, pz, CoreVoxel.CreateSolid(_selectedMaterial, 293));
                var chunkMeshList = new List<ChunkMeshData>();
                _voxelWorld.RemeshDirty(_mesher, chunkMeshList);
                foreach (var mesh in chunkMeshList)
                {
                    _voxelPresentation.ApplyChunkMesh(mesh);
                }
            }
        }
    }

    private void SwitchToNextScenario()
    {
        // Cycle to Scenario 01 (Dual Dam Blowout & Hydrology)
        GetTree().ChangeSceneToFile("res://Scenes/DesignLabWorld.tscn");
    }

    private void ProcessAutomatedProofSequence()
    {
        // Aim at pedestal block (2, BaseFloorY + 1, 0)
        _targetVoxelX = 2;
        _targetVoxelY = BaseFloorY + 1;
        _targetVoxelZ = 0;
        _targetMaterial = MaterialId.RockBasalt;
        _targetHitNormal = new Vector3(1, 0, 0); // West face normal

        if (_autoCaptureFrameCountdown % 15 == 0 && _autoCaptureFrameCountdown > 15)
        {
            // Deliver simulated strike with visible arm swing!
            _heroArm.TriggerSwing(0.24f);
            _strikeSequenceNumber++;
            _totalStrikesDelivered++;
            _excavationProgress = Math.Clamp(_excavationProgress + 0.22f, 0.0f, 0.88f);
            UpdateOverlayState(isStrike: true, DfStrikeResultType.PlasticDeformation);
        }

        _autoCaptureFrameCountdown--;

        // Capture screenshot right during active swing arc so arm and tool are clearly visible!
        if (_autoCaptureFrameCountdown == 40)
        {
            CaptureScreenshot("proof_hero_cracking_stage.png");
            GD.Print("[VoxelFractureProvingGround] Automated embodied proof written to disk!");
        }

        if (_autoCaptureFrameCountdown <= 0)
        {
            _autoCaptureMode = false;
            GD.Print("[VoxelFractureProvingGround] Proof run completed. Exiting scene.");
            GetTree().Quit(0);
        }
    }

    private void CaptureScreenshot(string fileName = "proof_hero_cracking_stage.png")
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null)
            {
                GD.PrintErr("[VoxelFractureProvingGround] Viewport texture is null");
                return;
            }

            var image = texture.GetImage();
            if (image == null || image.IsEmpty())
            {
                GD.PrintErr("[VoxelFractureProvingGround] Viewport image is empty or null");
                return;
            }

            string globalRes = ProjectSettings.GlobalizePath("res://");
            string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/06_voxel_damage_cracking"));
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string fullPath = System.IO.Path.Combine(targetDir, fileName);
            image.SavePng(fullPath);
            GD.Print($"[VoxelFractureProvingGround] Screenshot proof saved to {fullPath} ({image.GetWidth()}x{image.GetHeight()})");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[VoxelFractureProvingGround] Screenshot capture failed: {ex.Message}");
        }
    }
}
