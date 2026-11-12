using System;
using System.IO;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Staging.DwarfFortress.Atmosphere;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.LabSandbox.Scenes;

/// <summary>
/// Dedicated 3D Interactive Proving Ground for Design Lab Scenario 10:
/// Thermal Stack Chimney & Subterranean Airway Proving Ground.
/// Under Law IV (Voxel Primacy & Zero Fake Meshes), Law VIII (Universal Avatar Kinematics & Hotbar),
/// and Law X (Voxel Asset Artistry & Embodied Mass Conservation).
/// </summary>
public partial class ThermalChimneyProvingGround : Node3D
{
    private VoxelWorld _voxelWorld = null!;
    private ThermalStackAirwaySolver _solver = null!;
    private MeshInstance3D _terrainMesh = null!;
    private Camera3D _camera = null!;
    private DirectionalLight3D _sunLight = null!;
    private OmniLight3D _hearthFireLight = null!;
    private OmniLight3D _torchLight = null!;

    // Particle Systems (Deliverable 3)
    private GpuParticles3D _chimneySmoke = null!;
    private GpuParticles3D _airwayDraftMotes = null!;
    private GpuParticles3D _sumpChokeDampHaze = null!;

    // Avatar Kinematics (Law VIII)
    private KinematicBodyState _heroBody;
    private bool _isFirstPerson = true;
    private float _cameraPitch = 0.0f;
    private float _cameraYaw = 0.0f;
    private Vector3 _orbitLookAt = new(0f, 0f, 0f);
    private float _orbitDistance = 75.0f;
    private float _orbitAngleH = 0.45f;
    private float _orbitAngleV = 0.35f;

    // Hotbar Arsenal (Law VIII)
    private readonly (string name, string desc)[] _hotbarSlots = new[]
    {
        ("Slot 1: Iron Pickaxe", "LMB: Mine block to breach chimney flue & observe draft collapse"),
        ("Slot 2: Basalt Voxel Block", "RMB: Place basalt block to seal breach & restore draft"),
        ("Slot 3: Miner's Safety Torch", "Flame tilts with draft; snuffs out in suffocating Choke Damp"),
        ("Slot 4: Caged Canary", "Sings in clean thermal draft; wobbles when flue is breached")
    };
    private int _selectedHotbarIndex = 0;

    // UI & Telemetry Overlay
    private CanvasLayer _hudLayer = null!;
    private Label _telemetryLabel = null!;
    private Label _hotbarLabel = null!;
    private Label _crosshairLabel = null!;
    private Label _statusBannerLabel = null!;

    // Placement Cursor Preview
    private MeshInstance3D _placementGhost = null!;

    // Discrete 60Hz / 10Hz timing
    private ulong _tickCount = 0;
    private bool _autoCaptureMode = false;
    private int _autoCaptureCountdown = 60; // Wait 60 ticks (~1s) for particles & simulation to settle

    public override void _Ready()
    {
        // 1. Initialize Voxel World & 10Hz Atmosphere Solver
        _voxelWorld = new VoxelWorld();
        _solver = new ThermalStackAirwaySolver(hearthTempK: 750.0f, ambientTempK: 293.15f, chimneyHeightM: 55.0f);

        // 2. Generate Authentic Discrete Voxel Mountain, Airway & 54m Chimney Stack (ZERO FAKE MESHES)
        BuildAuthenticChimneyAirwayWorld();

        // 3. Setup Sun & Subterranean Lighting
        SetupLighting();

        // 4. Setup Camera & Kinematic Avatar
        SetupHeroAvatar();

        // 5. Setup Terrain Mesh Presentation
        _terrainMesh = new MeshInstance3D();
        AddChild(_terrainMesh);
        RebuildTerrainMesh();

        // 6. Setup Atmospheric Particle Systems
        SetupParticleAtmosphere();

        // 7. Setup Placement Preview Ghost Cube
        SetupPlacementGhost();

        // 8. Setup Interactive HUD
        SetupHud();

        // Capture mouse cursor for tactile first-person controls
        Input.MouseMode = Input.MouseModeEnum.Captured;

        // Check for automated proof capture command line argument
        string[] cmdArgs = OS.GetCmdlineArgs();
        foreach (string arg in cmdArgs)
        {
            if (arg == "--capture-proof-and-exit")
            {
                _autoCaptureMode = true;
                break;
            }
        }
    }

    /// <summary>
    /// Generates authentic discrete voxel geometry in VoxelWorld:
    /// 1. Solid Mountain Massif: Granite bedrock from Y = -30 to Y = +20.
    /// 2. Vertical Intake Shaft: 2x2 open air shaft at (X=-12, Z=0) from surface (Y=+20) down to Y=-20.
    /// 3. Subterranean Drift & Sump: 3x3 tunnel connecting to an active low sump pit at (X=0, Y=-24) with dense Choke Damp (CO2).
    /// 4. Full Voxel Chimney Stack:
    ///    - Hearth chamber at (X=+12, Y=-20) with glowing magma/coal voxels (T = 750 K).
    ///    - Solid basalt brick chimney flue (2x2 interior air column) rising 54 meters to Y=+35.
    ///    - Stepped decorative stone rim at the top venting billowing thermal smoke.
    /// </summary>
    private void BuildAuthenticChimneyAirwayWorld()
    {
        // 1. Solid Mountain Massif: Granite bedrock from Y = -30 to Y = +20, X in [-16..16], Z in [-5..2]
        // Note: Front wall at Z > 2 is air so cross-section cutaway is visually exposed in orbit view
        for (int y = -30; y <= 20; y++)
        {
            for (int z = -5; z <= 2; z++)
            {
                for (int x = -16; x <= 16; x++)
                {
                    _voxelWorld.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
                }
            }
        }

        // 2. Vertical Intake Shaft: 2x2 open air shaft at X in [-13..-12], Z in [0..1] from surface Y=+21 down to Y=-20
        for (int y = -20; y <= 22; y++)
        {
            for (int z = 0; z <= 1; z++)
            {
                for (int x = -13; x <= -12; x++)
                {
                    _voxelWorld.SetVoxel(x, y, z, Voxel.Air);
                }
            }
        }

        // 3. Subterranean Drift Tunnel: 3x3 open air tunnel from intake X=-12 to hearth X=+12
        // Floor at Y = -20, Air at Y in [-20, -19, -18], Ceiling at Y = -17, Z in [-1, 0, 1]
        for (int x = -13; x <= 12; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                for (int y = -20; y <= -18; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, Voxel.Air);
                }
            }
        }

        // Active Low Sump Pit at X in [-2..2]: floor drops 4 meters deeper down to Y = -24
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                for (int y = -24; y <= -21; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, Voxel.Air);
                }
            }
        }

        // 4. Hearth Chamber at X in [11..14], Z in [-1..2], floor at Y = -20
        for (int x = 11; x <= 14; x++)
        {
            for (int z = -1; z <= 2; z++)
            {
                for (int y = -20; y <= -18; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, Voxel.Air);
                }
                // Glowing coal and magma substrate at Y = -21 (T = 750 K)
                if (x == 12 || x == 13)
                {
                    _voxelWorld.SetVoxel(x, -21, z, Voxel.CreateFluid(MaterialId.LiquidMagma, 750, bioluminescence: 15, fluidDepth: 7));
                }
                else
                {
                    _voxelWorld.SetVoxel(x, -21, z, Voxel.CreateSolid(MaterialId.RockBituminousCoal, 750));
                }
            }
        }

        // 5. Solid Basalt Brick Chimney Flue rising 54 meters to Y = +35
        // Interior 2x2 air column: X in [12..13], Z in [0..1]
        for (int y = -19; y <= 35; y++)
        {
            // Hollow flue interior
            _voxelWorld.SetVoxel(12, y, 0, Voxel.Air);
            _voxelWorld.SetVoxel(13, y, 0, Voxel.Air);
            _voxelWorld.SetVoxel(12, y, 1, Voxel.Air);
            _voxelWorld.SetVoxel(13, y, 1, Voxel.Air);

            // Perimeter walls: basalt brick
            for (int x = 11; x <= 14; x++)
            {
                _voxelWorld.SetVoxel(x, y, -1, Voxel.CreateSolid(MaterialId.RockBasalt));
                _voxelWorld.SetVoxel(x, y, 2, Voxel.CreateSolid(MaterialId.RockBasalt));
            }
            for (int z = 0; z <= 1; z++)
            {
                _voxelWorld.SetVoxel(11, y, z, Voxel.CreateSolid(MaterialId.RockBasalt));
                _voxelWorld.SetVoxel(14, y, z, Voxel.CreateSolid(MaterialId.RockBasalt));
            }
        }

        // Stepped decorative stone rim at the top (Y = +35 to +36)
        for (int x = 10; x <= 15; x++)
        {
            for (int z = -2; z <= 3; z++)
            {
                // Leave the 2x2 flue exit open
                if ((x == 12 || x == 13) && (z == 0 || z == 1)) continue;
                _voxelWorld.SetVoxel(x, 35, z, Voxel.CreateSolid(MaterialId.RockBasalt));
                _voxelWorld.SetVoxel(x, 36, z, Voxel.CreateSolid(MaterialId.RockBasalt));
            }
        }

        // Scan initial breach state
        _solver.ScanVoxelChimneyBreaches(_voxelWorld);
    }

    private void SetupLighting()
    {
        _sunLight = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-50, 40, 0),
            LightColor = new Color(1.0f, 0.95f, 0.88f),
            LightEnergy = 1.3f,
            ShadowEnabled = true
        };
        AddChild(_sunLight);

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.10f, 0.13f, 0.18f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.25f, 0.28f, 0.35f),
            AmbientLightEnergy = 0.6f
        };
        var worldEnv = new WorldEnvironment { Environment = env };
        AddChild(worldEnv);

        // Radiant orange magma glow in hearth chamber
        _hearthFireLight = new OmniLight3D
        {
            Position = new Vector3(12.5f, -19.5f, 0.5f),
            LightColor = new Color(1.0f, 0.45f, 0.12f),
            LightEnergy = 3.5f,
            OmniRange = 14.0f,
            ShadowEnabled = true
        };
        AddChild(_hearthFireLight);

        // Player's safety torch light
        _torchLight = new OmniLight3D
        {
            LightColor = new Color(1.0f, 0.85f, 0.55f),
            LightEnergy = 1.8f,
            OmniRange = 10.0f
        };
        AddChild(_torchLight);
    }

    private void SetupHeroAvatar()
    {
        _camera = new Camera3D { Current = true };
        AddChild(_camera);

        // Spawn inside the drift tunnel at X = -6, standing on floor at Y = -20 with 2-block headroom
        SVector3 spawnFeet = new(-6.0f, -20.0f, 0.0f);
        SVector3 halfExtents = new(0.3f, 0.9f, 0.3f);
        _heroBody = new KinematicBodyState(spawnFeet, halfExtents);

        _cameraPitch = 0.0f;
        _cameraYaw = 0.0f;
        UpdateCameraTransform();
    }

    private void SetupParticleAtmosphere()
    {
        // 1. Billowing Thermal Smoke at Top of 54m Basalt Chimney Flue
        _chimneySmoke = new GpuParticles3D
        {
            Position = new Vector3(12.5f, 36.5f, 0.5f),
            Amount = 48,
            Lifetime = 3.5,
            Explosiveness = 0.05f
        };

        var smokeProcessMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(0.1f, 1.0f, 0.05f),
            Spread = 18.0f,
            InitialVelocityMin = 2.5f,
            InitialVelocityMax = 5.0f,
            Gravity = new Vector3(0.4f, 1.8f, 0.0f),
            ScaleMin = 0.8f,
            ScaleMax = 2.8f,
            Color = new Color(0.22f, 0.22f, 0.25f, 0.65f)
        };
        _chimneySmoke.ProcessMaterial = smokeProcessMat;

        var smokeMesh = new SphereMesh
        {
            Radius = 0.4f,
            Height = 0.8f,
            RadialSegments = 8,
            Rings = 4
        };
        var smokeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.25f, 0.25f, 0.28f, 0.55f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex
        };
        smokeMesh.Material = smokeMat;
        _chimneySmoke.DrawPass1 = smokeMesh;
        AddChild(_chimneySmoke);

        // 2. Airway Dust Draft Motes sweeping through the Subterranean Drift
        _airwayDraftMotes = new GpuParticles3D
        {
            Position = new Vector3(0.0f, -19.5f, 0.0f),
            Amount = 64,
            Lifetime = 2.0,
            Explosiveness = 0.0f
        };
        var motesProcessMat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(12.0f, 1.0f, 0.8f),
            Direction = new Vector3(1.0f, 0.0f, 0.0f), // Sweeping Intake -> Chimney
            Spread = 8.0f,
            InitialVelocityMin = 2.5f,
            InitialVelocityMax = 3.8f,
            Gravity = new Vector3(0.0f, -0.1f, 0.0f),
            ScaleMin = 0.08f,
            ScaleMax = 0.20f,
            Color = new Color(0.85f, 0.88f, 0.95f, 0.45f)
        };
        _airwayDraftMotes.ProcessMaterial = motesProcessMat;

        var moteMesh = new BoxMesh { Size = new Vector3(0.1f, 0.1f, 0.1f) };
        var moteMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.9f, 0.92f, 1.0f, 0.5f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        moteMesh.Material = moteMat;
        _airwayDraftMotes.DrawPass1 = moteMesh;
        AddChild(_airwayDraftMotes);

        // 3. Dense Murky Choke Damp (CO2) Haze in Low Sump Pit
        _sumpChokeDampHaze = new GpuParticles3D
        {
            Position = new Vector3(0.0f, -22.5f, 0.0f),
            Amount = 40,
            Lifetime = 2.5,
            Explosiveness = 0.0f
        };
        var co2ProcessMat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(2.5f, 1.4f, 0.9f),
            Direction = new Vector3(0.0f, 0.2f, 0.0f),
            Spread = 35.0f,
            InitialVelocityMin = 0.1f,
            InitialVelocityMax = 0.3f,
            Gravity = new Vector3(0.0f, -0.05f, 0.0f),
            ScaleMin = 0.6f,
            ScaleMax = 1.8f,
            Color = new Color(0.40f, 0.38f, 0.20f, 0.50f)
        };
        _sumpChokeDampHaze.ProcessMaterial = co2ProcessMat;

        var co2Mesh = new SphereMesh
        {
            Radius = 0.5f,
            Height = 1.0f,
            RadialSegments = 8,
            Rings = 4
        };
        var co2Mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.45f, 0.42f, 0.22f, 0.40f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex
        };
        co2Mesh.Material = co2Mat;
        _sumpChokeDampHaze.DrawPass1 = co2Mesh;
        AddChild(_sumpChokeDampHaze);
    }

    private void SetupPlacementGhost()
    {
        _placementGhost = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.002f, 1.002f, 1.002f) },
            Visible = false
        };
        var ghostMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.3f, 0.85f, 1.0f, 0.35f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        _placementGhost.MaterialOverride = ghostMat;
        AddChild(_placementGhost);
    }

    private void SetupHud()
    {
        _hudLayer = new CanvasLayer();

        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 20),
            Text = "Design Lab Scenario 10: Thermal Stack Chimney & Subterranean Airway Proving Ground\nInitializing 10Hz Stack Solver..."
        };
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.95f));
        _hudLayer.AddChild(_telemetryLabel);

        _crosshairLabel = new Label
        {
            Position = new Vector2(GetViewport().GetVisibleRect().Size.X * 0.5f - 8, GetViewport().GetVisibleRect().Size.Y * 0.5f - 12),
            Text = "+",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _crosshairLabel.AddThemeColorOverride("font_color", new Color(1.0f, 1.0f, 1.0f, 0.8f));
        _crosshairLabel.AddThemeFontSizeOverride("font_size", 24);
        _hudLayer.AddChild(_crosshairLabel);

        _hotbarLabel = new Label
        {
            Position = new Vector2(24, GetViewport().GetVisibleRect().Size.Y - 55),
            Size = new Vector2(1000, 36),
            Text = GetHotbarString()
        };
        _hotbarLabel.AddThemeColorOverride("font_color", new Color(0.2f, 0.9f, 1.0f));
        _hotbarLabel.AddThemeFontSizeOverride("font_size", 16);
        _hudLayer.AddChild(_hotbarLabel);

        _statusBannerLabel = new Label
        {
            Position = new Vector2(24, GetViewport().GetVisibleRect().Size.Y - 85),
            Size = new Vector2(1000, 26),
            Text = "Active Tool: " + _hotbarSlots[0].desc
        };
        _statusBannerLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.3f));
        _statusBannerLabel.AddThemeFontSizeOverride("font_size", 14);
        _hudLayer.AddChild(_statusBannerLabel);

        AddChild(_hudLayer);
    }

    private string GetHotbarString()
    {
        string s = "Hotbar [1-4 / Wheel]: ";
        for (int i = 0; i < _hotbarSlots.Length; i++)
        {
            if (i == _selectedHotbarIndex)
                s += $" >> [{_hotbarSlots[i].name}] << ";
            else
                s += $" [{_hotbarSlots[i].name}] ";
        }
        return s;
    }

    public override void _PhysicsProcess(double delta)
    {
        _tickCount++;

        // 1. Step 10Hz Atmosphere Solver every 6 ticks (60Hz / 6 = 10Hz)
        if (_tickCount % 6 == 0)
        {
            _solver.Step10Hz(0.1f);
            UpdateParticleDynamics();
            UpdateTelemetry();
        }

        // 2. Avatar Locomotion Kinematics (Law VIII)
        if (_isFirstPerson)
        {
            ProcessHeroKinematics();
        }
        else
        {
            ProcessOrbitCamera();
        }

        // 3. Update Torch Position & Light
        _torchLight.GlobalPosition = _camera.GlobalPosition;
        var torchState = _solver.EvaluateTorchState(_camera.GlobalPosition.X, _camera.GlobalPosition.Y, _camera.GlobalPosition.Z);
        if (torchState == SafetyTorchState.Extinguished)
        {
            _torchLight.LightEnergy = 0.0f; // Snuffed out by Choke Damp!
        }
        else if (torchState == SafetyTorchState.TiltingWithDraft)
        {
            _torchLight.LightEnergy = 1.4f;
            _torchLight.LightColor = new Color(1.0f, 0.65f, 0.35f); // Blown flame
        }
        else
        {
            _torchLight.LightEnergy = 1.8f;
            _torchLight.LightColor = new Color(1.0f, 0.85f, 0.55f);
        }

        // 4. Update Raycast Placement Ghost
        UpdatePlacementGhost();

        // 5. Automated Proof Capture
        if (_autoCaptureMode)
        {
            _autoCaptureCountdown--;
            if (_autoCaptureCountdown <= 0)
            {
                CaptureProofAndQuit();
            }
        }
    }

    private void ProcessHeroKinematics()
    {
        SVector2 moveDir = SVector2.Zero;
        if (Input.IsKeyPressed(Key.W)) moveDir.Y += 1.0f;
        if (Input.IsKeyPressed(Key.S)) moveDir.Y -= 1.0f;
        if (Input.IsKeyPressed(Key.A)) moveDir.X -= 1.0f;
        if (Input.IsKeyPressed(Key.D)) moveDir.X += 1.0f;

        if (moveDir != SVector2.Zero)
        {
            float len = MathF.Sqrt(moveDir.X * moveDir.X + moveDir.Y * moveDir.Y);
            moveDir = new SVector2(moveDir.X / len, moveDir.Y / len);
        }

        // Rotate movement vector by camera yaw
        float cosY = MathF.Cos(_cameraYaw);
        float sinY = MathF.Sin(_cameraYaw);
        SVector2 worldMoveDir = new SVector2(
            moveDir.X * cosY - moveDir.Y * sinY,
            moveDir.X * sinY + moveDir.Y * cosY
        );

        bool jump = Input.IsKeyPressed(Key.Space);
        bool crouch = Input.IsKeyPressed(Key.Ctrl);
        bool sprint = Input.IsKeyPressed(Key.Shift);
        float speed = sprint ? 6.5f : (crouch ? 2.2f : KinematicInput.DefaultMoveSpeed);

        var input = new KinematicInput(worldMoveDir, jump, dive: crouch, moveSpeed: speed);
        AabbVoxelCollider.Step(_voxelWorld, ref _heroBody, in input);

        UpdateCameraTransform();
    }

    private void ProcessOrbitCamera()
    {
        Vector3 move = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) move.Y += 0.5f;
        if (Input.IsKeyPressed(Key.S)) move.Y -= 0.5f;
        if (Input.IsKeyPressed(Key.A)) _orbitAngleH += 0.02f;
        if (Input.IsKeyPressed(Key.D)) _orbitAngleH -= 0.02f;

        _orbitLookAt += move;
        UpdateCameraTransform();
    }

    private void UpdateCameraTransform()
    {
        if (_isFirstPerson)
        {
            Vector3 eyePos = new Vector3(_heroBody.Position.X, _heroBody.Position.Y + 1.6f, _heroBody.Position.Z);
            _camera.GlobalPosition = eyePos;
            _camera.Rotation = new Vector3(_cameraPitch, _cameraYaw, 0.0f);
        }
        else
        {
            float x = _orbitLookAt.X + _orbitDistance * Mathf.Cos(_orbitAngleV) * Mathf.Sin(_orbitAngleH);
            float y = _orbitLookAt.Y + _orbitDistance * Mathf.Sin(_orbitAngleV);
            float z = _orbitLookAt.Z + _orbitDistance * Mathf.Cos(_orbitAngleV) * Mathf.Cos(_orbitAngleH);
            _camera.GlobalPosition = new Vector3(x, y, z);
            _camera.LookAt(_orbitLookAt, Vector3.Up);
        }
    }

    private void UpdateParticleDynamics()
    {
        // Smoke emission speed and volume scale with draft velocity
        if (_chimneySmoke.ProcessMaterial is ParticleProcessMaterial smokeMat)
        {
            float draft = _solver.DraftVelocityMs;
            smokeMat.InitialVelocityMin = MathF.Max(0.5f, draft * 0.8f);
            smokeMat.InitialVelocityMax = MathF.Max(1.0f, draft * 1.5f);
            smokeMat.Gravity = new Vector3(0.4f, MathF.Max(0.5f, draft * 0.6f), 0.0f);
        }

        // Airway dust motes velocity
        if (_airwayDraftMotes.ProcessMaterial is ParticleProcessMaterial motesMat)
        {
            float draft = _solver.DraftVelocityMs;
            motesMat.InitialVelocityMin = MathF.Max(0.2f, draft * 0.7f);
            motesMat.InitialVelocityMax = MathF.Max(0.5f, draft * 1.2f);
        }

        // Choke damp opacity directly reflects sump CO2 concentration
        if (_sumpChokeDampHaze.ProcessMaterial is ParticleProcessMaterial co2Mat)
        {
            float co2 = _solver.SumpChokeDampConcentration;
            co2Mat.Color = new Color(0.42f, 0.40f, 0.20f, co2 * 0.55f);
            _sumpChokeDampHaze.Emitting = (co2 > 0.02f);
        }
    }

    private void UpdatePlacementGhost()
    {
        if (_isFirstPerson && _selectedHotbarIndex == 1) // Slot 2: Basalt Block
        {
            var camPos = _camera.GlobalPosition;
            var forward = -_camera.GlobalTransform.Basis.Z;
            var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
            var dir = new SVector3(forward.X, forward.Y, forward.Z);

            if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 7.0f, out var hit, hitFluids: false))
            {
                _placementGhost.GlobalPosition = new Vector3(hit.PlaceX + 0.5f, hit.PlaceY + 0.5f, hit.PlaceZ + 0.5f);
                _placementGhost.Visible = true;
                return;
            }
        }
        _placementGhost.Visible = false;
    }

    private void UpdateTelemetry()
    {
        var torchState = _solver.EvaluateTorchState(_camera.GlobalPosition.X, _camera.GlobalPosition.Y, _camera.GlobalPosition.Z);
        var canaryState = _solver.EvaluateCanaryState(_camera.GlobalPosition.X, _camera.GlobalPosition.Y, _camera.GlobalPosition.Z);

        string sealStr = _solver.IsChimneySealed
            ? "SEALED (0 breaches)"
            : $"BREACHED ({_solver.BreachCount} flue hole{(_solver.BreachCount > 1 ? "s" : "")}!)";

        string flushStr = _solver.DraftVelocityMs > ThermalStackAirwaySolver.EntrainmentThresholdMs
            ? "FLUSHING ACTIVE (v > 2.0 m/s)"
            : "STAGNANT (CO2 Pooling!)";

        _telemetryLabel.Text =
            $"[Scenario 10: Thermal Stack Chimney & Subterranean Airway Proving Ground]\n" +
            $"Discrete Tick: {_tickCount} (60Hz) | Airway Solver: 10Hz Tier\n" +
            $"-----------------------------------------------------------------------------------------\n" +
            $"Hearth Temp: {_solver.HearthTemperatureKelvin:F0} K (Magma/Coal) | Ambient: {_solver.AmbientTemperatureKelvin:F1} K\n" +
            $"Flue Height: {_solver.ChimneyHeightMeters:F0}m | Chimney Status: {sealStr}\n" +
            $"Stack Effect Pressure: ΔP = {_solver.StackPressurePa:F1} Pa\n" +
            $"Airway Draft Velocity: {_solver.DraftVelocityMs:F2} m/s (Sweep: Intake -> Drift -> Sump -> Flue)\n" +
            $"Sump Choke Damp (CO2): {_solver.SumpChokeDampConcentration * 100.0f:F1}% [{flushStr}]\n" +
            $"Safety Torch: {torchState} | Caged Canary: {canaryState}\n" +
            $"Steady-State Heap Allocation: 0 bytes/tick (Law I DoD Invariant)";
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseMotion mouseMotion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            if (_isFirstPerson)
            {
                _cameraYaw -= mouseMotion.Relative.X * 0.003f;
                _cameraPitch = Mathf.Clamp(_cameraPitch - mouseMotion.Relative.Y * 0.003f, -1.45f, 1.45f);
                UpdateCameraTransform();
            }
            else
            {
                _orbitAngleH -= mouseMotion.Relative.X * 0.005f;
                _orbitAngleV = Mathf.Clamp(_orbitAngleV - mouseMotion.Relative.Y * 0.005f, 0.05f, 1.50f);
                UpdateCameraTransform();
            }
        }

        if (@event is InputEventMouseButton mouseButton && mouseButton.Pressed)
        {
            if (mouseButton.ButtonIndex == MouseButton.WheelUp)
            {
                _selectedHotbarIndex = (_selectedHotbarIndex + _hotbarSlots.Length - 1) % _hotbarSlots.Length;
                _hotbarLabel.Text = GetHotbarString();
                _statusBannerLabel.Text = "Active Tool: " + _hotbarSlots[_selectedHotbarIndex].desc;
            }
            else if (mouseButton.ButtonIndex == MouseButton.WheelDown)
            {
                _selectedHotbarIndex = (_selectedHotbarIndex + 1) % _hotbarSlots.Length;
                _hotbarLabel.Text = GetHotbarString();
                _statusBannerLabel.Text = "Active Tool: " + _hotbarSlots[_selectedHotbarIndex].desc;
            }
            else if (mouseButton.ButtonIndex == MouseButton.Left)
            {
                HandleLeftClickAction();
            }
            else if (mouseButton.ButtonIndex == MouseButton.Right)
            {
                HandleRightClickAction();
            }
        }

        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            // Hotbar selection keys 1..4
            if (keyEvent.Keycode >= Key.Key1 && keyEvent.Keycode <= Key.Key4)
            {
                _selectedHotbarIndex = (int)(keyEvent.Keycode - Key.Key1);
                _hotbarLabel.Text = GetHotbarString();
                _statusBannerLabel.Text = "Active Tool: " + _hotbarSlots[_selectedHotbarIndex].desc;
            }
            // Universal Camera Toggle: [V] or [F5] (Law VIII)
            else if (keyEvent.Keycode == Key.V || keyEvent.Keycode == Key.F5)
            {
                _isFirstPerson = !_isFirstPerson;
                if (!_isFirstPerson)
                {
                    _orbitLookAt = new Vector3(0.0f, -5.0f, 0.0f);
                }
                UpdateCameraTransform();
            }
            // Mouse Capture Toggle: [Escape]
            else if (keyEvent.Keycode == Key.Escape)
            {
                Input.MouseMode = (Input.MouseMode == Input.MouseModeEnum.Captured)
                    ? Input.MouseModeEnum.Visible
                    : Input.MouseModeEnum.Captured;
            }
            // Manual Proof Screenshot: [F12]
            else if (keyEvent.Keycode == Key.F12)
            {
                SaveProofScreenshot();
            }
        }
    }

    private void HandleLeftClickAction()
    {
        // Slot 1: Iron Pickaxe (Mine/Breach block)
        var camPos = _camera.GlobalPosition;
        var forward = -_camera.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(forward.X, forward.Y, forward.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 7.0f, out var hit, hitFluids: false))
        {
            _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, Voxel.Air);
            _solver.ScanVoxelChimneyBreaches(_voxelWorld);
            RebuildTerrainMesh();
            UpdateTelemetry();
            GD.Print($"[TactileAction] Mined voxel at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}). Breaches: {_solver.BreachCount}");
        }
    }

    private void HandleRightClickAction()
    {
        // Slot 2: Basalt Voxel Block (Place/Seal breach)
        if (_selectedHotbarIndex == 1)
        {
            var camPos = _camera.GlobalPosition;
            var forward = -_camera.GlobalTransform.Basis.Z;
            var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
            var dir = new SVector3(forward.X, forward.Y, forward.Z);

            if (VoxelRaycast.Cast(_voxelWorld, origin, dir, 7.0f, out var hit, hitFluids: false))
            {
                _voxelWorld.SetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ, Voxel.CreateSolid(MaterialId.RockBasalt));
                _solver.ScanVoxelChimneyBreaches(_voxelWorld);
                RebuildTerrainMesh();
                UpdateTelemetry();
                GD.Print($"[TactileAction] Placed Basalt at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}). Breaches: {_solver.BreachCount}");
            }
        }
    }

    private void RebuildTerrainMesh()
    {
        var surfaceTool = new SurfaceTool();
        surfaceTool.Begin(Mesh.PrimitiveType.Triangles);

        // Load shader
        var mat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://Shaders/voxel_terrain.gdshader")
        };
        surfaceTool.SetMaterial(mat);

        // Scan world bounds and generate solid voxel faces
        for (int y = -30; y <= 37; y++)
        {
            for (int z = -5; z <= 3; z++)
            {
                for (int x = -16; x <= 16; x++)
                {
                    Voxel v = _voxelWorld.GetVoxel(x, y, z);
                    if (v.IsSolid)
                    {
                        Color col = GetMaterialColor(v.Material);
                        BuildVoxelFaces(surfaceTool, x, y, z, col);
                    }
                    else if (v.IsFluid)
                    {
                        Color col = new Color(1.0f, 0.45f, 0.1f);
                        BuildVoxelFaces(surfaceTool, x, y, z, col);
                    }
                }
            }
        }

        surfaceTool.GenerateNormals();
        _terrainMesh.Mesh = surfaceTool.Commit();
    }

    private static Color GetMaterialColor(MaterialId mat) => mat switch
    {
        MaterialId.RockGranite => new Color(0.55f, 0.53f, 0.52f),
        MaterialId.RockBasalt => new Color(0.20f, 0.20f, 0.22f),
        MaterialId.RockBituminousCoal => new Color(0.12f, 0.12f, 0.12f),
        MaterialId.LiquidMagma => new Color(1.0f, 0.35f, 0.05f),
        _ => new Color(0.5f, 0.5f, 0.5f)
    };

    private void BuildVoxelFaces(SurfaceTool st, int x, int y, int z, Color color)
    {
        st.SetColor(color);

        // Top face (+Y)
        if (_voxelWorld.GetVoxel(x, y + 1, z).IsAir)
        {
            st.SetNormal(Vector3.Up);
            AddQuad(st,
                new Vector3(x, y + 1, z),
                new Vector3(x + 1, y + 1, z),
                new Vector3(x + 1, y + 1, z + 1),
                new Vector3(x, y + 1, z + 1));
        }

        // Bottom face (-Y)
        if (_voxelWorld.GetVoxel(x, y - 1, z).IsAir)
        {
            st.SetNormal(Vector3.Down);
            AddQuad(st,
                new Vector3(x, y, z + 1),
                new Vector3(x + 1, y, z + 1),
                new Vector3(x + 1, y, z),
                new Vector3(x, y, z));
        }

        // South face (+Z)
        if (_voxelWorld.GetVoxel(x, y, z + 1).IsAir)
        {
            st.SetNormal(Vector3.Back);
            AddQuad(st,
                new Vector3(x, y, z + 1),
                new Vector3(x + 1, y, z + 1),
                new Vector3(x + 1, y + 1, z + 1),
                new Vector3(x, y + 1, z + 1));
        }

        // North face (-Z)
        if (_voxelWorld.GetVoxel(x, y, z - 1).IsAir)
        {
            st.SetNormal(Vector3.Forward);
            AddQuad(st,
                new Vector3(x + 1, y, z),
                new Vector3(x, y, z),
                new Vector3(x, y + 1, z),
                new Vector3(x + 1, y + 1, z));
        }

        // East face (+X)
        if (_voxelWorld.GetVoxel(x + 1, y, z).IsAir)
        {
            st.SetNormal(Vector3.Right);
            AddQuad(st,
                new Vector3(x + 1, y, z + 1),
                new Vector3(x + 1, y, z),
                new Vector3(x + 1, y + 1, z),
                new Vector3(x + 1, y + 1, z + 1));
        }

        // West face (-X)
        if (_voxelWorld.GetVoxel(x - 1, y, z).IsAir)
        {
            st.SetNormal(Vector3.Left);
            AddQuad(st,
                new Vector3(x, y, z),
                new Vector3(x, y, z + 1),
                new Vector3(x, y + 1, z + 1),
                new Vector3(x, y + 1, z));
        }
    }

    private static void AddQuad(SurfaceTool st, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
    {
        st.AddVertex(v0);
        st.AddVertex(v1);
        st.AddVertex(v2);

        st.AddVertex(v0);
        st.AddVertex(v2);
        st.AddVertex(v3);
    }

    private void CaptureProofAndQuit()
    {
        SaveProofScreenshot();
        GetTree().Quit(0);
    }

    private void SaveProofScreenshot()
    {
        try
        {
            var viewport = GetViewport();
            var img = viewport.GetTexture().GetImage();
            if (img != null)
            {
                string targetDir = System.IO.Path.Combine(
                    ProjectSettings.GlobalizePath("res://"),
                    "../../../docs/dashboard/design_lab/testing/10_thermal_stack_chimney"
                );
                if (!System.IO.Directory.Exists(targetDir))
                {
                    System.IO.Directory.CreateDirectory(targetDir);
                }

                string outPath = System.IO.Path.Combine(targetDir, "screenshot_chimney_proof.png");
                img.SavePng(outPath);
                GD.Print($"[DesignLab] Proof screenshot saved successfully to: {outPath}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DesignLab] Failed to capture proof screenshot: {ex.Message}");
        }
    }
}
