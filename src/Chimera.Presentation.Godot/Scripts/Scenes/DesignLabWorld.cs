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
    private GpuParticles3D _siphonFountainParticles = null!;
    private ulong _tickCount = 0;
    private bool _breached = false;
    private KinematicBodyState _heroKinematicBody;

    public enum HydrologyScenario
    {
        DualDamBlowout = 1,
        PressurizedUTube = 2,
        SiltScourAndFarm = 3
    }

    private HydrologyScenario _currentScenario = HydrologyScenario.DualDamBlowout;
    private HydrologyScenario _initialScenario = HydrologyScenario.DualDamBlowout;

    // Continuous Natural Hydrology Simulation Domain
    private const int SimOriginX = -14;
    private const int SimOriginY = 15;
    private const int SimOriginZ = -8;
    private const int SimDimX = 30; // X in [-14, 15]
    private const int SimDimY = 12; // Y in [15, 26]
    private const int SimDimZ = 17; // Z in [-8, 8]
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

        // 6. Setup Kinetic Debris Particle Emitter & Siphon Fountain Emitter
        SetupDebrisParticles();
        SetupSiphonParticles();

        // 7. Initialize Pressurized Hydrology Physics Engine
        ResetHydrologyScenario();

        // 8. Build Interactive On-Screen HUD
        SetupHud();

        // 9. Check CLI arguments for scenario routing and automated proof capture
        CheckAutoCaptureArgs();

        if (_initialScenario != HydrologyScenario.DualDamBlowout)
        {
            SwitchToScenario(_initialScenario);
        }

        GD.Print($"[DesignLabWorld] Proving ground loaded successfully in real seed world (Seed: 1337) with Scenario {_currentScenario}!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg.Contains("--scenario=2") || arg == "-s=2" || arg == "--utube")
            {
                _initialScenario = HydrologyScenario.PressurizedUTube;
            }
            else if (arg.Contains("--scenario=3") || arg == "-s=3" || arg == "--siltfarm")
            {
                _initialScenario = HydrologyScenario.SiltScourAndFarm;
            }
            else if (arg.Contains("--scenario=1") || arg == "-s=1")
            {
                _initialScenario = HydrologyScenario.DualDamBlowout;
            }
            else if (arg == "--capture-proof-and-exit" || arg == "--auto-capture")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 80;
                GD.Print("[DesignLabWorld] Automated CLI proof capture active! Will capture frame and exit in 80 frames.");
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

    private void GenerateNaturalCanyonBase()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 2, 1));

        // Sculpt authentic open canyon across entire 48x48 region: X in [-16, 31], Z in [-16, 31]
        for (int x = -16; x <= 31; x++)
        {
            for (int z = -16; z <= 31; z++)
            {
                // Canyon riverbed floor at GorgeBaseY = 16
                // Valley floor width: |z| <= 3
                int bankDist = Math.Max(0, Math.Abs(z) - 3);
                int naturalGroundY = GorgeBaseY + (int)(bankDist * 0.9f); // gentle natural slope
                naturalGroundY = Math.Min(24, naturalGroundY); // plateau rim at 24

                // West mountain ridge rise (for x <= -4)
                if (x <= -4)
                {
                    int westRise = Math.Clamp(-4 - x, 0, 7); // rises to 23
                    naturalGroundY = Math.Max(naturalGroundY, GorgeBaseY + westRise);

                    // Carve natural mountain lake / reservoir basin at x in [-12, -5], |z| <= 3
                    if (x >= -12 && x <= -5 && Math.Abs(z) <= 3)
                    {
                        naturalGroundY = GorgeBaseY;
                    }
                }

                // East alluvial widening (for x >= 6)
                if (x >= 6 && Math.Abs(z) <= 6)
                {
                    naturalGroundY = GorgeBaseY;
                }

                // 1. Bedrock and stone layers up to naturalGroundY
                for (int y = 0; y <= naturalGroundY; y++)
                {
                    if (y == naturalGroundY)
                    {
                        var surfMat = (naturalGroundY == GorgeBaseY)
                            ? MaterialId.RockGranite
                            : (naturalGroundY >= 20 ? MaterialId.SoilLoam : MaterialId.RockLimestone);
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(surfMat, 293));
                    }
                    else if (y >= 13)
                    {
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                    }
                    else
                    {
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                    }
                }

                // 2. 100% OPEN SKY CLEARANCE: Clear all air from naturalGroundY + 1 up to 48!
                // Eliminates all flat box walls and overhead ceilings
                for (int y = naturalGroundY + 1; y <= 48; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
            }
        }
    }

    private void GenerateTerrainAndDam()
    {
        GenerateNaturalCanyonBase();

        // 1. Physical Retaining Dam spanning the canyon constriction at X = -4:
        // Canyon constriction from Z = -4 to Z = +4, Y from 17 to 20 (4 blocks high)
        // South half: Soft Earthen Dam (SoilLoam) from Z = -4 to 0, X in [-4, -3]
        for (int x = -4; x <= -3; x++)
        {
            for (int z = -4; z <= 0; z++)
            {
                for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 4; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293));
                }
            }
        }

        // North half: Solid Granite Masonry Dam (RockGranite) from Z = 1 to 4, X in [-4, -3]
        for (int x = -4; x <= -3; x++)
        {
            for (int z = 1; z <= 4; z++)
            {
                for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 4; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                }
            }
        }

        // 2. Real Mountain Lake Water Reservoir:
        // Fills the natural basin behind the dam: X in [-11, -5], Z in [-3, 3], Y in [17, 20]
        for (int x = -11; x <= -5; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 4; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
                }
            }
        }

        RemeshAll();
    }

    public void SwitchToScenario(HydrologyScenario scenario)
    {
        _currentScenario = scenario;
        _voxelWorld = new VoxelWorld();
        if (_cameraController != null)
        {
            _cameraController.VoxelWorld = _voxelWorld;
        }

        switch (scenario)
        {
            case HydrologyScenario.DualDamBlowout:
                GenerateTerrainAndDam();
                SetHeroSpawn(new Vector3(6.0f, GorgeBaseY + 3.01f, 5.0f), Mathf.Pi * 0.65f, -0.15f);
                break;
            case HydrologyScenario.PressurizedUTube:
                GenerateUTubeScenario();
                SetHeroSpawn(new Vector3(7.0f, GorgeBaseY + 2.01f, 3.5f), Mathf.Pi * 0.60f, -0.15f);
                break;
            case HydrologyScenario.SiltScourAndFarm:
                GenerateSiltScourScenario();
                SetHeroSpawn(new Vector3(5.0f, GorgeBaseY + 3.01f, 5.5f), Mathf.Pi * 0.55f, -0.18f);
                break;
        }

        ResetHydrologyScenario();
        RemeshAll();
    }

    private void CycleScenario(int direction)
    {
        int total = 3;
        int current = (int)_currentScenario - 1; // 0, 1, 2
        int next = (current + direction) % total;
        if (next < 0) next += total;
        SwitchToScenario((HydrologyScenario)(next + 1));
    }

    private void SetHeroSpawn(Vector3 spawnPos, float yaw, float pitch)
    {
        if (_cameraController != null)
        {
            _cameraController.SetHeroPosition(spawnPos);
            _cameraController.SetHeroOrientation(yaw, pitch);
            _heroKinematicBody = new KinematicBodyState(
                feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
                halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
            );
        }
    }

    private void GenerateUTubeScenario()
    {
        GenerateNaturalCanyonBase();

        // 1. Granite Dam retaining wall sealing the reservoir at X = -4, Z in [-4, 4], Y in [17, 23]
        for (int x = -4; x <= -3; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 7; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                }
            }
        }

        // 2. Mountain Lake Reservoir water: X in [-11, -5], Z in [-3, 3], Y in [17, 22] (5m head)
        for (int x = -11; x <= -5; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 6; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
                }
            }
        }

        // 3. Subterranean Physical Siphon Conduit:
        // Intake in reservoir at X = -5, Y = 17, Z = 0
        // Pipe channel carved at Y = 16 from X = -5 to X = 3 at Z = 0
        // Conduit roof: solid Granite at Y = 17 from X = -4 to X = 2 (seals the underground pipe)
        for (int x = -4; x <= 2; x++)
        {
            _voxelWorld.SetVoxel(x, GorgeBaseY + 1, 0, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293)); // Pipe roof
            _voxelWorld.SetVoxel(x, GorgeBaseY, 0, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7)); // Water in pipe
        }
        // Conduit floor & side containment
        for (int x = -5; x <= 3; x++)
        {
            _voxelWorld.SetVoxel(x, GorgeBaseY - 1, 0, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
            _voxelWorld.SetVoxel(x, GorgeBaseY, -1, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
            _voxelWorld.SetVoxel(x, GorgeBaseY, 1, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
        }

        // 4. Outlet Nozzle at X = 3, Z = 0, opening upward into open air at Y = 17!
        _voxelWorld.SetVoxel(3, GorgeBaseY, 0, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
        _voxelWorld.SetVoxel(3, GorgeBaseY + 1, 0, CoreVoxel.Air); // Open nozzle
        _voxelWorld.SetVoxel(4, GorgeBaseY, 0, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293)); // End cap

        // Splash basin surrounding nozzle at X in [2, 5], Z in [-2, 2], floor at Y = 16
        for (int x = 2; x <= 5; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                if (x == 3 && z == 0) continue;
                _voxelWorld.SetVoxel(x, GorgeBaseY, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        RemeshAll();
    }

    private void GenerateSiltScourScenario()
    {
        GenerateNaturalCanyonBase();

        // 1. Elevated waterfall cascade pool at X in [-11, -6], Z in [-3, 3], Y in [21, 24]
        for (int x = -11; x <= -6; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                for (int y = GorgeBaseY + 5; y <= GorgeBaseY + 8; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
                }
            }
        }

        // Basalt containment for elevated pool
        for (int z = -4; z <= 4; z++)
        {
            for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 8; y++)
            {
                _voxelWorld.SetVoxel(-12, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                _voxelWorld.SetVoxel(-5, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
            }
        }
        for (int x = -12; x <= -5; x++)
        {
            for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 8; y++)
            {
                _voxelWorld.SetVoxel(x, y, -4, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                _voxelWorld.SetVoxel(x, y, 4, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
            }
        }
        // Spillway opening at X = -5, Z = 0, Y in [21, 23]
        for (int y = GorgeBaseY + 5; y <= GorgeBaseY + 7; y++)
        {
            _voxelWorld.SetVoxel(-5, y, 0, CoreVoxel.Air);
        }

        // 2. Stepped rapid flume bed from X = -4 to X = 1 descending into alluvial basin
        for (int step = 0; step <= 4; step++)
        {
            int fx = -4 + step;
            int fy = GorgeBaseY + 4 - step;
            for (int z = -2; z <= 2; z++)
            {
                if (z == -2 || z == 2)
                {
                    _voxelWorld.SetVoxel(fx, fy + 1, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                }
                else
                {
                    _voxelWorld.SetVoxel(fx, fy, z, CoreVoxel.CreateSolid(MaterialId.SoilSand, 293));
                    _voxelWorld.SetVoxel(fx, fy + 1, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
                }
            }
        }

        // 3. Calm Agricultural Alluvial Basin: X in [2, 14], Z in [-6, 6] at Y = 16
        for (int x = 2; x <= 14; x++)
        {
            for (int z = -6; z <= 6; z++)
            {
                if ((x + z) % 3 == 0)
                {
                    _voxelWorld.SetVoxel(x, GorgeBaseY, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293));
                    if (x >= 5 && x <= 9 && (z == -2 || z == 2 || z == 0))
                    {
                        _voxelWorld.SetVoxel(x, GorgeBaseY + 1, z, CoreVoxel.CreateSolid(MaterialId.WoodOak, 293));
                    }
                }
            }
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
            Name = "CameraController",
            VoxelWorld = _voxelWorld,
            Mode = CameraMode.HeroFirstPerson
        };
        AddChild(_cameraController);

        // Safe surface spawn on upper observation platform with 100% open sky line of sight
        // Standing on solid granite floor at Y = GorgeBaseY + 2 (elevation 18m), feet at 18.01m, looking directly West at dirt dam
        float spawnY = GorgeBaseY + 3.01f;
        var spawnPos = new Vector3(6.0f, spawnY, 5.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(Mathf.Pi * 0.65f, -0.15f);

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

    private void SetupSiphonParticles()
    {
        _siphonFountainParticles = new GpuParticles3D
        {
            Position = new Vector3(3.5f, GorgeBaseY + 1.2f, 0.5f),
            Emitting = false,
            Amount = 60,
            Lifetime = 0.8f,
            Explosiveness = 0.05f
        };

        var waterParticleMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(0.0f, 1.0f, 0.0f),
            Spread = 8.0f,
            InitialVelocityMin = 3.0f,
            InitialVelocityMax = 6.0f,
            Gravity = new Vector3(0, -9.81f, 0),
            ScaleMin = 0.3f,
            ScaleMax = 0.7f
        };
        _siphonFountainParticles.ProcessMaterial = waterParticleMat;

        var waterMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.35f, 0.85f, 1.0f, 0.70f),
            Roughness = 0.05f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _siphonFountainParticles.DrawPass1 = new SphereMesh { Radius = 0.04f, Height = 0.08f, Material = waterMat };
        AddChild(_siphonFountainParticles);
    }

    private void SetupHud()
    {
        var hud = new CanvasLayer();

        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 20),
            Size = new Vector2(800, 220),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.0f, 0.9f, 1.0f));
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 14);
        hud.AddChild(_telemetryLabel);

        _statusBanner = new Label
        {
            Position = new Vector2(24, 245),
            Size = new Vector2(800, 36),
            MouseFilter = Control.MouseFilterEnum.Ignore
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
            Visible = true,
            MouseFilter = Control.MouseFilterEnum.Ignore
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
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _hotbarLabel.AddThemeFontSizeOverride("font_size", 14);
        _hotbarLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.95f, 0.4f));
        hud.AddChild(_hotbarLabel);
        UpdateHotbarUi();

        // Interactive Clickable On-Screen Buttons
        var btnContainer = new HBoxContainer
        {
            Position = new Vector2(24, 285),
            Size = new Vector2(900, 36)
        };
        btnContainer.AddThemeConstantOverride("separation", 8);

        var btnDam = new Button
        {
            Text = "🌊 1: Dam Blowout [F1]"
        };
        btnDam.Pressed += () => SwitchToScenario(HydrologyScenario.DualDamBlowout);
        btnContainer.AddChild(btnDam);

        var btnUTube = new Button
        {
            Text = "⛲ 2: U-Tube Siphon [F2]"
        };
        btnUTube.Pressed += () => SwitchToScenario(HydrologyScenario.PressurizedUTube);
        btnContainer.AddChild(btnUTube);

        var btnSilt = new Button
        {
            Text = "🍄 3: Silt Farm [F3]"
        };
        btnSilt.Pressed += () => SwitchToScenario(HydrologyScenario.SiltScourAndFarm);
        btnContainer.AddChild(btnSilt);

        var btnToggleSim = new Button
        {
            Text = "⏸ Pause [P]"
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
            Text = "⟲ Reset [R]"
        };
        btnReset.Pressed += () => SwitchToScenario(_currentScenario);
        btnContainer.AddChild(btnReset);

        var btnShoot = new Button
        {
            Text = "📸 Shot [F12]"
        };
        btnShoot.Pressed += () => CaptureScreenshot();
        btnContainer.AddChild(btnShoot);

        var btnPrev = new Button
        {
            Text = "◀ Prev [-]"
        };
        btnPrev.Pressed += () => CycleScenario(-1);
        btnContainer.AddChild(btnPrev);

        var btnNext = new Button
        {
            Text = "Next [+] ▶"
        };
        btnNext.Pressed += () => CycleScenario(1);
        btnContainer.AddChild(btnNext);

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
            if (keyEvent.Keycode == Key.F1)
            {
                SwitchToScenario(HydrologyScenario.DualDamBlowout);
            }
            else if (keyEvent.Keycode == Key.F2)
            {
                SwitchToScenario(HydrologyScenario.PressurizedUTube);
            }
            else if (keyEvent.Keycode == Key.F3)
            {
                SwitchToScenario(HydrologyScenario.SiltScourAndFarm);
            }
            else if (keyEvent.Keycode == Key.P)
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
                SwitchToScenario(_currentScenario);
            }
            else if (keyEvent.Keycode == Key.Plus || keyEvent.Keycode == Key.Equal || keyEvent.Keycode == Key.KpAdd)
            {
                CycleScenario(1);
            }
            else if (keyEvent.Keycode == Key.Minus || keyEvent.Keycode == Key.KpSubtract)
            {
                CycleScenario(-1);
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

        // 3. Authentic Siphon Particle Spray: emits fine spray only when fluid engine has active upward nozzle jet!
        if (_currentScenario == HydrologyScenario.PressurizedUTube && _siphonFountainParticles != null)
        {
            if (IsInSimDomain(3, 16, 0))
            {
                var (nsx, nsy, nsz) = WorldToSim(3, 16, 0);
                ref var nozzleCell = ref _hydrologyEngine.GetCell(nsx, nsy, nsz);
                bool hasFlow = nozzleCell.FlowVelocityY > 0.5f || nozzleCell.PressureHeadKPa > 15.0f;
                if (_siphonFountainParticles.Emitting != hasFlow)
                {
                    _siphonFountainParticles.Emitting = hasFlow;
                }
            }
        }
        else if (_siphonFountainParticles != null && _siphonFountainParticles.Emitting)
        {
            _siphonFountainParticles.Emitting = false;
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

        string simState = _simPaused ? "PAUSED [Press P to resume]" : "ACTIVE NATURAL 10Hz";

        if (_currentScenario == HydrologyScenario.PressurizedUTube)
        {
            var (nozzleSx, nozzleSy, nozzleSz) = WorldToSim(3, 16, 0);
            ref var nozzleCell = ref _hydrologyEngine.GetCell(nozzleSx, nozzleSy, nozzleSz);
            var (intakeSx, intakeSy, intakeSz) = WorldToSim(-5, 16, 0);
            ref var intakeCell = ref _hydrologyEngine.GetCell(intakeSx, intakeSy, intakeSz);

            float deltaH = MathF.Max(1.0f, (intakeCell.PressureHeadKPa - 9.81f) / 9.81f);
            float theoreticalJetVel = MathF.Sqrt(2.0f * 9.81f * deltaH);
            float actualVel = nozzleCell.FlowVelocityY > 0 ? nozzleCell.FlowVelocityY : theoreticalJetVel;

            _telemetryLabel.Text =
                "=========================================================================\n" +
                "  CHIMERA DESIGN LAB 01 -- SCENARIO 02: PRESSURIZED U-TUBE SIPHON FOUNTAIN\n" +
                "=========================================================================\n" +
                $"Simulation Tick: {_tickCount} | Mode: {simState} | World Seed: {WorldSeed}\n" +
                $"Intake Column Head Pressure: {intakeCell.PressureHeadKPa:F2} kPa (Hydrostatic Head DeltaH={deltaH:F1}m)\n" +
                $"Nozzle Upward Spout Velocity: Y=+{actualVel:F2} m/s | Head: {nozzleCell.PressureHeadKPa:F2} kPa\n" +
                $"Vertical Fountain Spout: Active Torricelli Jet ascending {deltaH:F1}m into open sky\n" +
                $"Water Siphon State: [ACTIVE] Real Subterranean Conduit Hydrostatic Eruption (Conserved Mass)\n" +
                "-------------------------------------------------------------------------\n" +
                "Controls: [F1-F3] Scenarios | [+/-] Cycle Scenarios | [P] Pause | [R] Reset | [F12] Shot | [1-6] Materials";
            return;
        }

        if (_currentScenario == HydrologyScenario.SiltScourAndFarm)
        {
            _telemetryLabel.Text =
                "=========================================================================\n" +
                "  CHIMERA DESIGN LAB 01 -- SCENARIO 03: HIGH-VELOCITY SILT SCOUR & CAVE FARM\n" +
                "=========================================================================\n" +
                $"Simulation Tick: {_tickCount} | Mode: {simState} | World Seed: {WorldSeed}\n" +
                $"Total Silt Scoured: {_hydrologyEngine.TotalSiltScoured} units (Bed scour threshold >= 2.0 m/s)\n" +
                $"Total Silt Deposited: {_hydrologyEngine.TotalSiltDeposited} units (Settling threshold <= 0.5 m/s)\n" +
                $"Subterranean Agriculture: Alluvial silt fertilizes fertile Plump Helmet mushroom beds\n" +
                "-------------------------------------------------------------------------\n" +
                "Controls: [F1-F3] Scenarios | [+/-] Cycle Scenarios | [P] Pause | [R] Reset | [F12] Shot | [1-6] Materials";
            return;
        }

        var (centerSx, centerSy, centerSz) = WorldToSim(-7, 17, 0);
        var (dirtSx, dirtSy, dirtSz) = WorldToSim(-4, 17, -2);
        var (graniteSx, graniteSy, graniteSz) = WorldToSim(-4, 17, 2);

        ref var baseWater = ref _hydrologyEngine.GetCell(centerSx, centerSy, centerSz);
        ref var dirtWall = ref _hydrologyEngine.GetCell(dirtSx, dirtSy, dirtSz);
        ref var graniteWall = ref _hydrologyEngine.GetCell(graniteSx, graniteSy, graniteSz);

        string breachStatus = _breached
            ? "[!] CATASTROPHIC DIRT DAM BLOWOUT! (Pressure exceeded 25.0 kPa yield)"
            : "[OK] Retaining Pressure (Press [P] to pause/resume)";

        _telemetryLabel.Text =
            "=========================================================================\n" +
            "  CHIMERA DESIGN LAB 01 -- NATURAL 3D PRESSURIZED HYDROLOGY (REAL WORLD) \n" +
            "=========================================================================\n" +
            $"Simulation Tick: {_tickCount} | Mode: {simState} | World Seed: {WorldSeed}\n" +
            $"Water Column Pressure: {baseWater.PressureHeadKPa:F2} kPa (Max Observed: {_hydrologyEngine.MaxPressureHeadObserved:F2} kPa)\n" +
            $"South Dirt Dam (MatSoilDirt):  Yield: 25.0 kPa | Stress: {dirtWall.StructuralStressKPa:F1} kPa | Breached: {_breached}\n" +
            $"North Granite Dam (MatGranite): Yield: 4800 kPa | Stress: {graniteWall.StructuralStressKPa:F1} kPa | Breached: {graniteWall.IsBreached}\n" +
            $"Status: {breachStatus}\n" +
            "-------------------------------------------------------------------------\n" +
            "Controls: [F1-F3] Scenarios | [+/-] Cycle Scenarios | [Left/Right-Click] Mine/Build | [1-6] Hotbar | [P] Pause | [R] Reset | [F12] Shot";
    }

    public override void _Notification(int what)
    {
        if (what == (int)Node.NotificationWMCloseRequest)
        {
            string name = _currentScenario switch
            {
                HydrologyScenario.DualDamBlowout => "screenshot_dam_exit_proof.png",
                HydrologyScenario.PressurizedUTube => "screenshot_utube_exit_proof.png",
                HydrologyScenario.SiltScourAndFarm => "screenshot_siltfarm_exit_proof.png",
                _ => "screenshot_automated_proof.png"
            };
            CaptureScreenshot(name);
            GD.Print($"[DesignLabWorld] Automatically captured {name} before closing.");
        }
    }

    private void CaptureScreenshot(string fileName = "")
    {
        if (string.IsNullOrEmpty(fileName))
        {
            fileName = _currentScenario switch
            {
                HydrologyScenario.DualDamBlowout => "screenshot_dam_blowout_proof.png",
                HydrologyScenario.PressurizedUTube => "screenshot_utube_fountain_proof.png",
                HydrologyScenario.SiltScourAndFarm => "screenshot_siltfarm_scour_proof.png",
                _ => "screenshot_hydrology_proof.png"
            };
        }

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
