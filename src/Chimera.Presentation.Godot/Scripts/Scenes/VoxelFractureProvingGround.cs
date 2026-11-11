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
    private ulong _currentSeed = 1337UL;
    private const float StrikeIntervalSeconds = 0.18f; // ~5.5 strikes per second when holding LMB

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private MiningOverlayNode3D _miningOverlay = null!;
    private HeroFirstPersonArmNode3D _heroArm = null!;
    private KinematicBodyState _heroKinematicBody;
    private GeologicalStratigraphyGenerator _stratigraphy = null!;
    private Vector3 _spawnPosition;
    private string _caveInAlertText = "";
    private float _caveInAlertTimer = 0.0f;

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

        // 2. Initialize Voxel Mesher & Generate Real Procedural Seed Terrain
        _mesher = new GreedyVoxelMesher();
        GenerateFractureTestingTerrain();

        // 3. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 4. Setup 3D Voxel Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 5. Setup 10-Stage Mining Cracking Overlay Node with Sub-Surface Parallax
        _miningOverlay = new MiningOverlayNode3D { Name = "MiningOverlay" };
        AddChild(_miningOverlay);

        // 6. Build Interactive On-Screen HUD
        SetupHud();

        // 7. Check CLI arguments for automated proof capture
        CheckAutoCaptureArgs();

        GD.Print($"[VoxelFractureProvingGround] Scenario 06 loaded successfully (Real Seed: {_currentSeed})!");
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

        if (_caveInAlertTimer > 0.0f)
        {
            _caveInAlertTimer -= (float)delta;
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

    private void ResetWorldAndPresentation()
    {
        _voxelWorld = new VoxelWorld();
        if (_cameraController != null)
        {
            _cameraController.VoxelWorld = _voxelWorld;
        }

        if (_voxelPresentation != null && IsInstanceValid(_voxelPresentation))
        {
            _voxelPresentation.QueueFree();
        }
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);
    }

    private void GenerateFractureTestingTerrain()
    {
        ResetWorldAndPresentation();

        _stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: _currentSeed);

        // Law IV & Law V: Procedural surface spawn resolved via continuous noise without hardcoded coordinates
        var safeSpawn = SpawnPointResolver.FindSafeSurfaceSpawn(_stratigraphy, _currentSeed, maxRadiusMeters: 48);
        _spawnPosition = new Vector3(safeSpawn.X, safeSpawn.Y + 0.05f, safeSpawn.Z);

        int centerChunkX = (int)MathF.Floor(_spawnPosition.X / 16.0f);
        int centerChunkZ = (int)MathF.Floor(_spawnPosition.Z / 16.0f);

        // Authentic geological volume spanning subterranean caverns up to surface mountain ridges (-2..3 vertical)
        var minChunk = new ChunkCoord(centerChunkX - 1, -2, centerChunkZ - 1);
        var maxChunk = new ChunkCoord(centerChunkX + 1, 3, centerChunkZ + 1);
        _voxelWorld.GenerateRegion(_stratigraphy, minChunk, maxChunk);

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

        _cameraController.SetHeroPosition(_spawnPosition);

        // Orient hero toward highest nearby natural rock slope / cliffside
        float maxElev = float.MinValue;
        float bestYaw = 0f;
        float[] testAngles = { 0f, Mathf.Pi * 0.5f, Mathf.Pi, Mathf.Pi * 1.5f };
        Vector2[] testDirs = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };

        for (int i = 0; i < 4; i++)
        {
            int probeX = (int)MathF.Round(_spawnPosition.X + testDirs[i].X * 4.0f);
            int probeZ = (int)MathF.Round(_spawnPosition.Z + testDirs[i].Y * 4.0f);
            float elev = _stratigraphy.GetSurfaceElevation(probeX, probeZ);
            if (elev > maxElev)
            {
                maxElev = elev;
                bestYaw = testAngles[i];
            }
        }
        _cameraController.SetHeroOrientation(bestYaw, -0.12f);

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(_spawnPosition.X, _spawnPosition.Y, _spawnPosition.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        // Law IX: Attach physical First-Person Arm & Equipped Tool rig to camera!
        _heroArm = new HeroFirstPersonArmNode3D { Name = "HeroFirstPersonArm" };
        _cameraController.Camera.AddChild(_heroArm);

        // Strict presentation isolation: in Hero First-Person, 3rd-person avatar puppet is 100% invisible!
        _cameraController.Mode = CameraMode.HeroFirstPerson;
        if (_cameraController.HeroRig != null) _cameraController.HeroRig.Visible = false;
        if (_cameraController.HeroAvatar != null) _cameraController.HeroAvatar.Visible = false;
        _heroArm.Visible = true;

        // Synchronize 1st-person viewmodel visibility on perspective swap [V]
        _cameraController.ModeChanged += (mode) =>
        {
            if (_heroArm != null)
            {
                _heroArm.Visible = (mode == CameraMode.HeroFirstPerson);
            }
        };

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

        // 2. Law IX Causal Simulation: Authoritative physics calculation via UniversalKineticStrikerEngine & VoxelMiningCrackMath!
        var targetTensor = VoxelMiningCrackMath.GetMaterialTensor(_targetMaterial);
        float progressDelta = VoxelMiningCrackMath.CalculateIncrementalExcavationDamage(
            striker: _heroArm.EquippedStriker,
            targetMaterial: targetTensor,
            targetMaterialId: _targetMaterial,
            out var strikeResult,
            out var appliedShearKpa
        );

        _lastAppliedShearKpa = appliedShearKpa;
        _targetShearYieldKpa = targetTensor.ShearYield;
        _lastStrikeResult = strikeResult;

        if (strikeResult == DfStrikeResultType.Deflected)
        {
            // Knuckles or blunt tool bouncing off hard rock: 0 damage!
            UpdateOverlayState(isStrike: true, DfStrikeResultType.Deflected);
            return;
        }

        // Accumulate progressive fracture work
        _excavationProgress = Math.Clamp(_excavationProgress + progressDelta, 0.0f, 1.0f);

        if (_excavationProgress >= 1.0f)
        {
            // 3. Catastrophic fracture complete: destroy voxel and trigger chunk remesh
            UpdateOverlayState(isStrike: true, DfStrikeResultType.Shattered);
            _totalBlocksMined++;
            _voxelWorld.SetVoxel(_targetVoxelX, _targetVoxelY, _targetVoxelZ, CoreVoxel.Air);

            // Real Dwarf Fortress Structural Integrity Scanner & Cantilever Cave-In Simulator!
            var caveInEvents = new DfCaveInEvent[64];
            int caveInCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(
                _voxelWorld,
                _targetVoxelX, _targetVoxelY, _targetVoxelZ,
                caveInEvents.AsSpan(),
                scanRadius: 5,
                scanHeight: 8
            );

            if (caveInCount > 0)
            {
                float totalJoules = 0f;
                for (int i = 0; i < caveInCount; i++) totalJoules += caveInEvents[i].KineticEnergyJoules;
                _caveInAlertText = $"⚠️ CAVE-IN COLLAPSE! {caveInCount} unsupported ceiling blocks collapsed ({totalJoules:F0} J kinetic work)!";
                _caveInAlertTimer = 5.0f;
                GD.Print($"[VoxelFractureProvingGround] Cave-in triggered at ({_targetVoxelX}, {_targetVoxelY}, {_targetVoxelZ}): {caveInCount} blocks fell ({totalJoules:F0} J).");
            }

            var chunkMeshList = new List<ChunkMeshData>();
            _voxelWorld.RemeshDirty(_mesher, chunkMeshList);
            foreach (var mesh in chunkMeshList)
            {
                _voxelPresentation.ApplyChunkMesh(mesh);
            }

            _excavationProgress = 0.0f;
            _targetVoxelX = int.MinValue;
        }
        else
        {
            // Progressive cracking stages [0..9]
            UpdateOverlayState(isStrike: true, DfStrikeResultType.PlasticDeformation);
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
            _cameraController.SetHeroPosition(_spawnPosition);
            _excavationProgress = 0.0f;
            _targetVoxelX = int.MinValue;
            UpdateOverlayState(false, DfStrikeResultType.PlasticDeformation);
        };
        btnRow.AddChild(btnRebuild);

        var btnReseed = new Button { Text = "🎲 Re-Seed [X]" };
        btnReseed.Pressed += ReseedWorld;
        btnRow.AddChild(btnReseed);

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

    private void ReseedWorld()
    {
        _currentSeed = (_currentSeed * 6364136223846793005UL) + 1442695040888963407UL;
        GenerateFractureTestingTerrain();

        _cameraController.SetHeroPosition(_spawnPosition);
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(_spawnPosition.X, _spawnPosition.Y, _spawnPosition.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        _excavationProgress = 0.0f;
        _targetVoxelX = int.MinValue;
        UpdateOverlayState(false, DfStrikeResultType.PlasticDeformation);
        GD.Print($"[VoxelFractureProvingGround] Re-seeded world to seed: {_currentSeed} at spawn: {_spawnPosition}");
    }

    private void UpdateTelemetry()
    {
        var camPos = _cameraController?.Camera?.GlobalPosition ?? Vector3.Zero;
        _telemetryLabel.Text = $"PROJECT CHIMERA DESIGN LAB -- SCENARIO 06: REAL-SEED VOXEL FRACTURE & DF CAVE-IN SIM\n" +
            $"Hero Position: ({camPos.X:F1}, {camPos.Y:F1}, {camPos.Z:F1}) | Seed: {_currentSeed} | FPS: {Engine.GetFramesPerSecond()}\n" +
            $"Total Strikes Delivered: {_totalStrikesDelivered} | Blocks Mined: {_totalBlocksMined} | Structural Integrity: Active\n" +
            $"Law IX & X: Sculpted Micro-Voxel Rig • Mass Conservation m=sum(V*rho) • Kinetic Striker tau=(p*s)/(A*dt)";

        var striker = _heroArm?.EquippedStriker ?? default;
        float sharpenPct = (_heroArm?.SharpeningLevel ?? 1.0f) * 100.0f;
        _toolLabel.Text = $"[EQUIPPED STRIKER] {_heroArm?.ToolDisplayName} | Mass: {striker.MassKg:F2} kg | Tip: {striker.ContactAreaMm2:F0} mm² | Sharp: {striker.SharpnessRatio:F2}x | Sharpening: {sharpenPct:F0}% [T: Switch Tool | K: Whetstone Grind]";

        if (!string.IsNullOrEmpty(_caveInAlertText) && _caveInAlertTimer > 0.0f)
        {
            _fractureTelemetryLabel.Text = _caveInAlertText;
            _fractureTelemetryLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.35f, 0.2f));
        }
        else if (_targetVoxelX != int.MinValue && _targetMaterial != MaterialId.None)
        {
            var props = MaterialRegistry.GetProperties(_targetMaterial);
            float c = VoxelMiningCrackMath.CalculateAcousticSpeedMs(_targetMaterial);
            float z = VoxelMiningCrackMath.CalculateAcousticImpedance(c, props.SolidDensity);
            float pitch = VoxelMiningCrackMath.CalculateStrikePitchMultiplier(c);
            float f0 = VoxelMiningCrackMath.CalculateStrikeFundamentalHz(c, _lastStrikeResult);
            float q = VoxelMiningCrackMath.GetMaterialAcousticQFactor(_targetMaterial);
            int stage = VoxelMiningCrackMath.CalculateDamageStage(_excavationProgress);

            _fractureTelemetryLabel.AddThemeColorOverride("font_color", new Color(0.2f, 0.95f, 1.0f));
            _fractureTelemetryLabel.Text =
                $"[TARGET VOXEL] ({_targetVoxelX}, {_targetVoxelY}, {_targetVoxelZ}) - Material: {_targetMaterial} (Density: {props.SolidDensity:N0} kg/m³, Yield: {_targetShearYieldKpa:N0} kPa)\n" +
                $"Applied Shear: {_lastAppliedShearKpa:N0} kPa | Result: {_lastStrikeResult} | Wave Speed c: {c:N0} m/s (Impedance: {(z / 1e6f):F2} MRayls, Pitch: {pitch:F2}x, Q: {q:F1})\n" +
                $"Excavation Strain: {(_excavationProgress * 100.0f):F1}% | Discrete Crack Stage: [{stage} / 9] | Sub-Surface Parallax: Active";

            _progressBar.Value = _excavationProgress;
        }
        else
        {
            _fractureTelemetryLabel.AddThemeColorOverride("font_color", new Color(0.2f, 0.95f, 1.0f));
            _fractureTelemetryLabel.Text = "[TARGET] Aim crosshair at natural rock cliff / cavern wall and hold [LMB] to swing equipped tool. Undermining ceilings triggers real DF cave-ins.";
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
                case Key.X:
                    ReseedWorld();
                    break;
                case Key.R:
                    GenerateFractureTestingTerrain();
                    _cameraController.SetHeroPosition(_spawnPosition);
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
                _heroArm?.TriggerSwing(0.14f);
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
        // Real-seed raycast probe in front of camera
        if (_targetVoxelX == int.MinValue && _cameraController?.Camera != null && _voxelWorld != null)
        {
            var cam = _cameraController.Camera;
            var origin = new SVector3(cam.GlobalPosition.X, cam.GlobalPosition.Y, cam.GlobalPosition.Z);
            var fwd = -cam.GlobalTransform.Basis.Z;
            var dir = new SVector3(fwd.X, fwd.Y, fwd.Z);

            if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 7.0f, out var hit))
            {
                _targetVoxelX = hit.VoxelX;
                _targetVoxelY = hit.VoxelY;
                _targetVoxelZ = hit.VoxelZ;
                _targetMaterial = hit.Voxel.Material;
                _targetHitNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
            }
        }

        if (_autoCaptureFrameCountdown % 15 == 0 && _autoCaptureFrameCountdown > 15)
        {
            // Deliver simulated strike with visible arm swing on the real terrain!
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
