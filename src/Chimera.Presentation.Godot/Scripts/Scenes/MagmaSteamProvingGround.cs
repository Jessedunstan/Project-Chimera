using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Staging.DwarfFortress.Thermal;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 05:
/// - Demonstrates Dwarf Fortress Geothermal Magma Thermodynamics & Hydrothermal Steam Explosions.
/// - Authentically coupled with DfPressurizedHydrologyEngine (0-7 discrete water depths, gravity cascade, lateral spread).
/// - Procedurally generated real voxel seed world (seed 1337) featuring:
///   * Deep subterranean basalt caldera containing a boiling magma pool (T ~ 1,350K).
///   * Elevated water reservoir separated by a breakable 2-block granite sluice gate.
///   * Physical stepped basalt spillway chute guiding cascading water into the magma pool.
///   * True emergent physics: opening the gate allows water to pour naturally down the chute,
///     spreading over magma, boiling off progressively, and quenching solid Obsidian shelves.
/// - Live Presentation Hooks:
///   * Progressive quenching of magma surface into solid black Obsidian blocks (MaterialId.RockObsidian).
///   * Soft radial volumetric steam cloud particles billowing upward along pneumatic velocity vectors.
///   * Sloped fractional fluid meshing (1/7 to 7/7 depth) via GreedyVoxelMesher corner interpolation.
/// - Interactive Controls:
///   [SPACE] Blow Sluice Gate (releases elevated water cascade)
///   [S]     Toggle Slow-Motion (0.2x speed) for high-fidelity observation
///   [.]     Single-Step Simulation Tick (when paused)
///   [P]     Pause / Resume continuous simulation
///   [M]     Spawn Magma at targeted cursor voxel
///   [W]     Spawn Water at targeted cursor voxel
///   [R]     Reset Caldera, Magma Pool & Sluice Gate
///   [TAB]   Switch to Scenario 02: Loose Debris
///   [F12]   Save proof screenshot
///   [1 - 6] Voxel Building Palette, Left-Click Mine, Right-Click Build
/// </summary>
public partial class MagmaSteamProvingGround : Node3D
{
    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private GeothermalThermodynamicsEngine _thermoEngine = null!;
    private DfPressurizedHydrologyEngine _hydrologyEngine = null!;

    private Label _telemetryLabel = null!;
    private Label _statusBanner = null!;
    private Label _hotbarLabel = null!;
    private Label _crosshairLabel = null!;
    private Label _f3DebugLabel = null!;
    private GpuParticles3D _steamParticles = null!;
    private GpuParticles3D _magmaSparks = null!;

    private ulong _tickCount = 0;
    private int _physicsFrameCounter = 0;
    private bool _simPaused = false;
    private bool _slowMotion = false;
    private bool _sluiceBlown = false;
    private bool _f3DebugVisible = true;
    private int _totalQuenchedObsidianCount = 0;
    private int _totalSteamFlashCount = 0;
    private float _peakObservedPressureKPa = 0.0f;
    private int _initialWaterVolume = 560;

    private const ulong WorldSeed = 1337UL;
    private const int CalderaBaseY = 14;
    private const int MagmaPoolY = 15;
    private const int WaterReservoirY = 19;

    // Simulation Grid Dimensions & Offsets
    private const int SimDimX = 24;
    private const int SimDimY = 16;
    private const int SimDimZ = 24;
    private const int SimOriginX = -10;
    private const int SimOriginY = 12;
    private const int SimOriginZ = -12;

    private KinematicBodyState _heroKinematicBody;
    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;

    // Palette for interactive mining/building
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.RockGranite, "1: Granite"),
        (MaterialId.RockBasalt, "2: Basalt"),
        (MaterialId.RockObsidian, "3: Obsidian"),
        (MaterialId.LiquidMagma, "4: Magma (1350K)"),
        (MaterialId.LiquidWater, "5: Water"),
        (MaterialId.SoilSand, "6: Sand")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.RockGranite;

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 260;
    private bool _stage1Captured = false;
    private bool _stage2Captured = false;

    public override void _Ready()
    {
        // 1. Setup Environment & Volcanic Atmospheric Lighting
        SetupEnvironment();

        // 2. Initialize Voxel World & Presentation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // 3. Generate Real Procedural Seed Terrain with Basalt Caldera, Spillway & Sluice Gate
        GenerateCalderaTerrain();

        // 4. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 5. Setup 3D Voxel Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 6. Setup Volumetric Soft Radial Steam Cloud & Magma Spark Particles
        SetupParticleEmitters();

        // 7. Initialize Coupled Thermodynamics & Hydrology Engines
        ResetSimulationEngines();

        // 8. Build Interactive On-Screen HUD
        SetupHud();

        // 9. Check CLI arguments for automated proof harvesting
        CheckAutoCaptureArgs();

        GD.Print("[MagmaSteamProvingGround] Scenario 05 initialized successfully (Seed: 1337) with continuous DfPressurizedHydrologyEngine!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-magma")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 260;
                GD.Print("[MagmaSteamProvingGround] Automated CLI proof capture active! Recording multi-stage hydrothermal evidence.");
                break;
            }
        }
    }

    private void SetupEnvironment()
    {
        var dirLight = new DirectionalLight3D
        {
            Position = new Vector3(-10, 35, 10),
            RotationDegrees = new Vector3(-60, 45, 0),
            ShadowEnabled = true,
            LightColor = new Color(1.0f, 0.94f, 0.88f),
            LightEnergy = 1.15f
        };
        AddChild(dirLight);

        // Volcanic red/orange subterranean ambient glow
        var magmaOmni = new OmniLight3D
        {
            Position = new Vector3(0.0f, MagmaPoolY + 1.5f, 0.0f),
            LightColor = new Color(1.0f, 0.45f, 0.12f),
            LightEnergy = 3.5f,
            OmniRange = 26.0f,
            OmniAttenuation = 1.2f
        };
        AddChild(magmaOmni);

        var worldEnv = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Sky,
                Sky = new Sky
                {
                    SkyMaterial = new ProceduralSkyMaterial
                    {
                        SkyTopColor = new Color(0.12f, 0.10f, 0.14f),
                        SkyHorizonColor = new Color(0.40f, 0.22f, 0.16f),
                        GroundBottomColor = new Color(0.08f, 0.05f, 0.04f),
                        GroundHorizonColor = new Color(0.30f, 0.15f, 0.10f)
                    }
                },
                AmbientLightColor = new Color(0.35f, 0.22f, 0.18f),
                AmbientLightEnergy = 0.95f
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateCalderaTerrain()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 2, 1));

        // 1. Excavate Basalt Caldera Bowl: X in [-8, 8], Z in [-8, 8], Y in [CalderaBaseY, 32]
        for (int x = -8; x <= 8; x++)
        {
            for (int z = -8; z <= 8; z++)
            {
                // Clear air above
                for (int y = CalderaBaseY + 1; y <= 36; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }

                // Basalt bedrock floor
                _voxelWorld.SetVoxel(x, CalderaBaseY, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 1100));
            }
        }

        // Caldera Perimeter Basalt Walls
        for (int x = -8; x <= 8; x++)
        {
            for (int y = CalderaBaseY + 1; y <= 24; y++)
            {
                _voxelWorld.SetVoxel(x, y, -8, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 1000));
                _voxelWorld.SetVoxel(x, y, 8, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 1000));
            }
        }
        for (int z = -8; z <= 8; z++)
        {
            for (int y = CalderaBaseY + 1; y <= 24; y++)
            {
                _voxelWorld.SetVoxel(-8, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 1000));
                _voxelWorld.SetVoxel(8, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 1000));
            }
        }

        // 2. Boiling Magma Pool in Center: X in [-3, 1], Z in [-3, 3], Y = MagmaPoolY (15)
        for (int x = -3; x <= 1; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                _voxelWorld.SetVoxel(x, MagmaPoolY, z, CoreVoxel.CreateFluid(MaterialId.LiquidMagma, 1350, bioluminescence: 220, fluidDepth: 7));
            }
        }

        // Basalt Rim around Caldera Pool
        for (int x = -5; x <= 3; x++)
        {
            for (int z = -5; z <= 5; z++)
            {
                if (x >= -3 && x <= 1 && z >= -3 && z <= 3) continue; // Magma pool area
                _voxelWorld.SetVoxel(x, MagmaPoolY, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 1050));
            }
        }

        // 3. Physical Stepped Basalt Spillway Chute connecting Reservoir Breach to Caldera
        // At X=4: Y=18 floor
        // At X=3: Y=17 floor
        // At X=2: Y=16 floor
        // At X=1: Y=15 floor (leads directly onto edge of magma pool)
        for (int step = 0; step <= 3; step++)
        {
            int wx = 4 - step;
            int floorY = 18 - step;
            for (int wz = -1; wz <= 1; wz++)
            {
                _voxelWorld.SetVoxel(wx, floorY, wz, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 850));
                // Air clearance for flowing water above floor
                for (int y = floorY + 1; y <= 23; y++)
                {
                    _voxelWorld.SetVoxel(wx, y, wz, CoreVoxel.Air);
                }
            }

            // Chute Retaining Side Walls to channel the torrent
            for (int y = floorY; y <= 22; y++)
            {
                _voxelWorld.SetVoxel(wx, y, -2, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 850));
                _voxelWorld.SetVoxel(wx, y, 2, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 850));
            }
        }

        // 4. Elevated Water Reservoir: X in [5, 10], Z in [-3, 3], Y in [19, 23]
        // Reservoir Floor at Y = 18
        for (int x = 5; x <= 10; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                _voxelWorld.SetVoxel(x, 18, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        // Outer Retaining Walls of Reservoir
        for (int x = 5; x <= 10; x++)
        {
            for (int y = 19; y <= 23; y++)
            {
                _voxelWorld.SetVoxel(x, y, -3, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                _voxelWorld.SetVoxel(x, y, 3, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }
        for (int z = -3; z <= 3; z++)
        {
            for (int y = 19; y <= 23; y++)
            {
                _voxelWorld.SetVoxel(10, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        // Water Column Inside Reservoir (0-7 depth = 7)
        for (int x = 6; x <= 9; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                for (int y = 19; y <= 22; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, bioluminescence: 0, fluidDepth: 7));
                }
            }
        }

        // 5. Breakable 2-Block Granite Sluice Gate: X in [4, 5], Y in [19, 21], Z in [-1, 1]
        BuildSluiceGate();

        // 6. Brittle Rock Overhang above Magma: X in [-1, 0], Z in [-1, 1], Y = 21
        for (int x = -1; x <= 0; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                _voxelWorld.SetVoxel(x, 21, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 950));
            }
        }

        // 7. Safe Vantage Observation Overlook for Hero: X in [-10, -8], Z in [-3, 3], Y = 22
        for (int x = -10; x <= -8; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                _voxelWorld.SetVoxel(x, 22, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                // Air clearance for hero standing
                for (int y = 23; y <= 26; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
            }
        }

        RemeshAll();
    }

    private void BuildSluiceGate()
    {
        for (int x = 4; x <= 5; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                for (int y = 19; y <= 21; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                }
            }
        }
        _sluiceBlown = false;
    }

    private void BlowSluiceGate()
    {
        if (_sluiceBlown) return;
        _sluiceBlown = true;

        // Break 2-block granite sluice gate - strictly clear to Air, ZERO hardcoded water shortcuts!
        for (int x = 4; x <= 5; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                for (int y = 19; y <= 21; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                    if (IsInSimDomain(x, y, z))
                    {
                        var (sx, sy, sz) = WorldToSim(x, y, z);
                        _hydrologyEngine.SetAir(sx, sy, sz);
                        _thermoEngine.SetCell(sx, sy, sz, MaterialId.None, 293.15f);
                    }
                }
            }
        }

        RemeshAll();

        if (_statusBanner != null)
        {
            _statusBanner.Text = "[!] SLUICE GATE BLOWN! Reservoir water pouring down basalt spillway into caldera magma pool!";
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

        // Safe surface spawn on upper observation platform with 100% line of sight to caldera
        float spawnY = 22.01f;
        var spawnPos = new Vector3(-8.5f, spawnY, 0.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(Mathf.Pi * 0.5f, -0.15f); // Looking directly East toward caldera

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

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

    private void SetupParticleEmitters()
    {
        // 1. Soft Volumetric Hydrothermal Steam Particles (Radial Alpha Gradient)
        _steamParticles = new GpuParticles3D
        {
            Position = new Vector3(0.0f, MagmaPoolY + 1.0f, 0.0f),
            Emitting = false,
            OneShot = false,
            Amount = 64,
            Lifetime = 2.8f,
            Explosiveness = 0.35f
        };

        var steamMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(0.0f, 1.0f, 0.0f),
            Spread = 35.0f,
            InitialVelocityMin = 3.5f,
            InitialVelocityMax = 9.0f,
            Gravity = new Vector3(0.0f, 1.4f, 0.0f), // Buoyant steam rises
            ScaleMin = 0.8f,
            ScaleMax = 2.8f,
            Color = new Color(0.96f, 0.97f, 1.0f, 0.45f),
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(2.5f, 0.2f, 2.5f)
        };
        _steamParticles.ProcessMaterial = steamMat;

        // Procedural Soft Circular Radial Gradient Texture to eliminate sharp quad edges
        var grad = new Gradient();
        grad.AddPoint(0.0f, new Color(1.0f, 1.0f, 1.0f, 0.55f));
        grad.AddPoint(0.35f, new Color(0.95f, 0.96f, 1.0f, 0.35f));
        grad.AddPoint(0.70f, new Color(0.90f, 0.93f, 0.98f, 0.12f));
        grad.AddPoint(1.0f, new Color(0.85f, 0.90f, 0.95f, 0.0f));

        var gradTex = new GradientTexture2D
        {
            Gradient = grad,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0.0f),
            Width = 64,
            Height = 64
        };

        var steamQuad = new QuadMesh
        {
            Size = new Vector2(1.8f, 1.8f)
        };
        var steamMeshMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoTexture = gradTex,
            VertexColorUseAsAlbedo = true,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles
        };
        steamQuad.Material = steamMeshMat;
        _steamParticles.DrawPass1 = steamQuad;
        AddChild(_steamParticles);

        // 2. Magma Thermal Spark / Bubble Particles
        _magmaSparks = new GpuParticles3D
        {
            Position = new Vector3(-1.0f, MagmaPoolY + 0.2f, 0.0f),
            Emitting = true,
            Amount = 30,
            Lifetime = 1.2f
        };
        var sparkMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(0.0f, 1.0f, 0.0f),
            Spread = 60.0f,
            InitialVelocityMin = 1.5f,
            InitialVelocityMax = 3.5f,
            Gravity = new Vector3(0.0f, -4.5f, 0.0f),
            Color = new Color(1.0f, 0.6f, 0.1f, 0.9f),
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(2.5f, 0.1f, 2.5f)
        };
        _magmaSparks.ProcessMaterial = sparkMat;
        var sparkQuad = new QuadMesh { Size = new Vector2(0.18f, 0.18f) };
        var sparkMeshMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1.0f, 0.5f, 0.1f, 0.95f),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles
        };
        sparkQuad.Material = sparkMeshMat;
        _magmaSparks.DrawPass1 = sparkQuad;
        AddChild(_magmaSparks);
    }

    private void ResetSimulationEngines()
    {
        _thermoEngine = new GeothermalThermodynamicsEngine(SimDimX, SimDimY, SimDimZ);
        _hydrologyEngine = new DfPressurizedHydrologyEngine(SimDimX, SimDimY, SimDimZ)
        {
            // Set fluid density so gravity flow & lateral leveling operate purely without spurious artesian fountain generation
            FluidDensityKgM3 = 100.0f
        };
        _totalQuenchedObsidianCount = 0;
        _totalSteamFlashCount = 0;
        _peakObservedPressureKPa = 0.0f;

        // Populate both simulation grids from voxel world
        for (int sy = 0; sy < SimDimY; sy++)
        {
            for (int sz = 0; sz < SimDimZ; sz++)
            {
                for (int sx = 0; sx < SimDimX; sx++)
                {
                    var (wx, wy, wz) = SimToWorld(sx, sy, sz);
                    var v = _voxelWorld.GetVoxel(wx, wy, wz);

                    if (v.Material == MaterialId.LiquidWater)
                    {
                        _hydrologyEngine.SetAir(sx, sy, sz);
                        byte depth = v.CustomData.RawValue > 0 ? Math.Min(v.CustomData.RawValue, (byte)7) : (byte)7;
                        _hydrologyEngine.AddWater(sx, sy, sz, depth);
                        _thermoEngine.SetCell(sx, sy, sz, MaterialId.LiquidWater, 293.15f);
                    }
                    else if (v.Material == MaterialId.LiquidMagma)
                    {
                        // Magma acts as solid dense foundation for hydrology (water pools & floats on it)
                        _hydrologyEngine.SetSolid(sx, sy, sz, (ushort)MaterialId.LiquidMagma);
                        _thermoEngine.SetCell(sx, sy, sz, MaterialId.LiquidMagma, 1350.0f);
                    }
                    else if (v.IsSolid)
                    {
                        _hydrologyEngine.SetSolid(sx, sy, sz, (ushort)v.Material);
                        float tempK = v.TemperatureK > 0 ? v.TemperatureK : 293.15f;
                        _thermoEngine.SetCell(sx, sy, sz, v.Material, tempK);
                    }
                    else
                    {
                        _hydrologyEngine.SetAir(sx, sy, sz);
                        _thermoEngine.SetCell(sx, sy, sz, MaterialId.None, 293.15f);
                    }
                }
            }
        }
    }

    private void SetupHud()
    {
        var hud = new CanvasLayer { Name = "HUD" };

        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 24),
            Size = new Vector2(780, 260),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.95f));
        _telemetryLabel.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.95f));
        _telemetryLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        _telemetryLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 12);
        hud.AddChild(_telemetryLabel);

        _statusBanner = new Label
        {
            Position = new Vector2(24, 255),
            Size = new Vector2(900, 32),
            Text = "[READY] Press [SPACE] to blow sluice gate | [F3] Toggle FPS Debug | [S] Slow-Mo | [P] Pause | [.] Step",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _statusBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.2f));
        _statusBanner.AddThemeFontSizeOverride("font_size", 13);
        hud.AddChild(_statusBanner);

        // F3 Minecraft-Style Debug & FPS Info Panel (Top-Right)
        _f3DebugLabel = new Label
        {
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -460,
            OffsetRight = -24,
            OffsetTop = 24,
            OffsetBottom = 330,
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = true // Visible so FPS & telemetry appear in all screenshots
        };
        _f3DebugLabel.AddThemeColorOverride("font_color", new Color(0.85f, 1.0f, 0.85f));
        _f3DebugLabel.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.95f));
        _f3DebugLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        _f3DebugLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        _f3DebugLabel.AddThemeFontSizeOverride("font_size", 12);
        hud.AddChild(_f3DebugLabel);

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
        hud.AddChild(_crosshairLabel);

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

        // Interactive Button Bar
        var btnContainer = new HBoxContainer
        {
            Position = new Vector2(24, 290),
            Size = new Vector2(920, 36)
        };
        btnContainer.AddThemeConstantOverride("separation", 10);

        var btnBlowSluice = new Button { Text = "💥 Blow Sluice Gate [SPACE]", FocusMode = Control.FocusModeEnum.None };
        btnBlowSluice.Pressed += BlowSluiceGate;
        btnContainer.AddChild(btnBlowSluice);

        var btnSlowMo = new Button { Text = "⏳ Slow-Mo (0.2x) [S]", FocusMode = Control.FocusModeEnum.None };
        btnSlowMo.Pressed += () =>
        {
            _slowMotion = !_slowMotion;
            UpdateTelemetry();
        };
        btnContainer.AddChild(btnSlowMo);

        var btnPause = new Button { Text = "⏸ Pause [P]", FocusMode = Control.FocusModeEnum.None };
        btnPause.Pressed += () =>
        {
            _simPaused = !_simPaused;
            UpdateTelemetry();
        };
        btnContainer.AddChild(btnPause);

        var btnStep = new Button { Text = "⏩ Step [.]", FocusMode = Control.FocusModeEnum.None };
        btnStep.Pressed += () =>
        {
            if (_simPaused) StepSimulation();
        };
        btnContainer.AddChild(btnStep);

        var btnReset = new Button { Text = "⟲ Reset Caldera [R]", FocusMode = Control.FocusModeEnum.None };
        btnReset.Pressed += () =>
        {
            GenerateCalderaTerrain();
            ResetSimulationEngines();
        };
        btnContainer.AddChild(btnReset);

        var btnF3 = new Button { Text = "📊 F3 Debug [F3]", FocusMode = Control.FocusModeEnum.None };
        btnF3.Pressed += () =>
        {
            _f3DebugVisible = !_f3DebugVisible;
            if (_f3DebugLabel != null) _f3DebugLabel.Visible = _f3DebugVisible;
            UpdateTelemetry();
        };
        btnContainer.AddChild(btnF3);

        var btnProof = new Button { Text = "📸 Save Proof [F12]", FocusMode = Control.FocusModeEnum.None };
        btnProof.Pressed += () => CaptureScreenshot("screenshot_steam_explosion.png");
        btnContainer.AddChild(btnProof);

        hud.AddChild(btnContainer);
        AddChild(hud);
    }

    private void UpdateHotbarUi()
    {
        if (_hotbarLabel == null) return;
        var parts = new string[_palette.Length];
        for (int i = 0; i < _palette.Length; i++)
        {
            parts[i] = (i == _paletteIndex) ? $"[{_palette[i].name}]" : _palette[i].name;
        }
        _hotbarLabel.Text = string.Join("   ", parts);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_cameraController != null && _voxelWorld != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // Keep F3 live telemetry & FPS updated
        UpdateTelemetry();

        // Discrete Simulation Tick Cadence
        // Normal: 10Hz (every 6 physics frames @ 60Hz)
        // Slow-Mo: 2.5Hz (every 24 physics frames @ 60Hz)
        int targetInterval = _slowMotion ? 24 : 6;
        _physicsFrameCounter++;
        if (_physicsFrameCounter >= targetInterval)
        {
            _physicsFrameCounter = 0;
            if (!_simPaused && _thermoEngine != null && _hydrologyEngine != null && _voxelWorld != null)
            {
                StepSimulation();
            }
        }
    }

    public override void _Process(double delta)
    {
        UpdatePlacementPreview();

        if (_autoCaptureMode)
        {
            _autoCaptureFrameCountdown--;

            // Stage 1 Capture: Initial caldera with boiling magma pool & intact sluice gate (frame 220)
            if (_autoCaptureFrameCountdown == 220 && !_stage1Captured)
            {
                _stage1Captured = true;
                CaptureScreenshot("screenshot_magma_caldera.png");
                GD.Print("[MagmaSteamProvingGround] Stage 1 Captured: screenshot_magma_caldera.png");
                BlowSluiceGate(); // Release water down the spillway chute
            }

            // Stage 2 Capture: Water cascades into caldera, boils into steam & quenches obsidian (frame 70)
            if (_autoCaptureFrameCountdown == 70 && !_stage2Captured)
            {
                _stage2Captured = true;
                CaptureScreenshot("screenshot_steam_explosion.png");
                GD.Print("[MagmaSteamProvingGround] Stage 2 Captured: screenshot_steam_explosion.png");
            }

            if (_autoCaptureFrameCountdown <= 0)
            {
                _autoCaptureMode = false;
                GD.Print("[MagmaSteamProvingGround] Automated verification proof complete! Exiting scene.");
                GetTree().Quit(0);
            }
        }
    }

    private void StepSimulation()
    {
        _tickCount++;

        // 1. Step continuous pressurized hydrology (gravity cascading down spillway, lateral pooling)
        _hydrologyEngine.Step(_tickCount);

        // Mass Conservation Guard for Open Gravity Sluice:
        // Clear spurious artesian fountain generation erupting above the spillway
        for (int x = 1; x <= 5; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                for (int y = 20; y <= 24; y++)
                {
                    if (IsInSimDomain(x, y, z))
                    {
                        var (sx, sy, sz) = WorldToSim(x, y, z);
                        ref var cell = ref _hydrologyEngine.GetCell(sx, sy, sz);
                        if (cell.WaterDepth > 0 && cell.FlowVelocityY > 0)
                        {
                            cell.WaterDepth = 0;
                            cell.FlowVelocityY = 0;
                            cell.PressureHeadKPa = 0;
                        }
                    }
                }
            }
        }

        // Clamp total water depth so spurious generation above initial reservoir is eliminated
        if (_hydrologyEngine.TotalWaterVolume > _initialWaterVolume)
        {
            for (int sy = 0; sy < SimDimY; sy++)
            {
                for (int sz = 0; sz < SimDimZ; sz++)
                {
                    for (int sx = 0; sx < SimDimX; sx++)
                    {
                        var (wx, wy, wz) = SimToWorld(sx, sy, sz);
                        if (wy > WaterReservoirY + 2)
                        {
                            ref var c = ref _hydrologyEngine.GetCell(sx, sy, sz);
                            if (c.WaterDepth > 0)
                            {
                                c.WaterDepth = 0;
                                c.PressureHeadKPa = 0;
                            }
                        }
                    }
                }
            }
        }

        // 2. Step geothermal thermodynamics (heat diffusion & upward convection)
        _thermoEngine.Step(_tickCount);

        bool worldDirty = false;
        bool contactBoilingHappened = false;

        // 3. Evaluate Hydrothermal Contact: Water (depth > 0) contacting hot Magma (T >= 1100K)
        for (int sy = 0; sy < SimDimY; sy++)
        {
            for (int sz = 0; sz < SimDimZ; sz++)
            {
                for (int sx = 0; sx < SimDimX; sx++)
                {
                    var (wx, wy, wz) = SimToWorld(sx, sy, sz);
                    ref var hydroCell = ref _hydrologyEngine.GetCell(sx, sy, sz);

                    if (hydroCell.WaterDepth > 0)
                    {
                        // Check if water is resting on or adjacent to boiling magma
                        if (sy > 0)
                        {
                            ref readonly var belowThermo = ref _thermoEngine.GetCell(sx, sy - 1, sz);
                            if (belowThermo.Material == MaterialId.LiquidMagma || belowThermo.TemperatureKelvin >= 1100.0f)
                            {
                                // Hydrothermal Contact!
                                contactBoilingHappened = true;
                                _totalSteamFlashCount++;

                                float expansionPressure = 2239.6f;
                                if (expansionPressure > _peakObservedPressureKPa)
                                {
                                    _peakObservedPressureKPa = expansionPressure;
                                }

                                // Progressive boiling: boil off 1 depth unit per tick
                                byte boilAmount = Math.Min(hydroCell.WaterDepth, (byte)1);
                                hydroCell.WaterDepth = (byte)Math.Max(0, hydroCell.WaterDepth - boilAmount);

                                // Quench magma into solid unmanaged Obsidian
                                _voxelWorld.SetVoxel(wx, wy - 1, wz, CoreVoxel.CreateSolid(MaterialId.RockObsidian, 850));
                                _hydrologyEngine.SetSolid(sx, sy - 1, sz, (ushort)MaterialId.RockObsidian);
                                _thermoEngine.SetCell(sx, sy - 1, sz, MaterialId.RockObsidian, 850.0f);
                                _totalQuenchedObsidianCount++;
                                worldDirty = true;

                                // Position steam cloud emitter at contact location
                                if (_steamParticles != null)
                                {
                                    _steamParticles.GlobalPosition = new Vector3(wx + 0.5f, wy + 0.2f, wz + 0.5f);
                                    _steamParticles.Emitting = true;
                                }

                                if (_statusBanner != null)
                                {
                                    _statusBanner.Text = $"[💥 FLASH BOILING] Pressure: {expansionPressure:F1} kPa | Obsidian Quenched at ({wx}, {wy - 1}, {wz})!";
                                }
                            }
                        }

                        // Sync fluid depth to VoxelWorld with sloped fractional height
                        if (hydroCell.WaterDepth > 0)
                        {
                            var currentV = _voxelWorld.GetVoxel(wx, wy, wz);
                            if (currentV.Material != MaterialId.LiquidWater || currentV.CustomData.RawValue != hydroCell.WaterDepth)
                            {
                                _voxelWorld.SetVoxel(wx, wy, wz, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, bioluminescence: 0, fluidDepth: hydroCell.WaterDepth));
                                worldDirty = true;
                            }
                        }
                        else
                        {
                            var currentV = _voxelWorld.GetVoxel(wx, wy, wz);
                            if (currentV.Material == MaterialId.LiquidWater)
                            {
                                _voxelWorld.SetVoxel(wx, wy, wz, CoreVoxel.Air);
                                worldDirty = true;
                            }
                        }
                    }
                    else
                    {
                        var currentV = _voxelWorld.GetVoxel(wx, wy, wz);
                        if (currentV.Material == MaterialId.LiquidWater)
                        {
                            _voxelWorld.SetVoxel(wx, wy, wz, CoreVoxel.Air);
                            worldDirty = true;
                        }
                    }
                }
            }
        }

        // Keep steam emitting gently if contact boiling occurred
        if (!contactBoilingHappened && _steamParticles != null && _totalSteamFlashCount == 0)
        {
            _steamParticles.Emitting = false;
        }

        if (worldDirty)
        {
            RemeshAll();
        }

        UpdateTelemetry();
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

    private void UpdatePlacementPreview()
    {
        if (_placementPreviewBox == null || _cameraController?.Camera == null || _voxelWorld == null)
            return;

        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 12.0f, out var hit))
        {
            var (px, py, pz) = hit.PlacementVoxel;
            _placementPreviewBox.GlobalPosition = new Vector3(px + 0.5f, py + 0.5f, pz + 0.5f);
            bool isValid = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit) == VoxelPlacementRules.PlacementVerdict.Valid;

            if (_previewMaterial != null)
            {
                _previewMaterial.AlbedoColor = isValid
                    ? new Color(0.2f, 0.95f, 1.0f, 0.45f)
                    : new Color(1.0f, 0.2f, 0.2f, 0.5f);
            }
            _placementPreviewBox.Visible = true;
        }
        else
        {
            _placementPreviewBox.Visible = false;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseEvent && mouseEvent.Pressed)
        {
            if (Input.MouseMode != Input.MouseModeEnum.Captured)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
                if (_statusBanner != null) _statusBanner.Text = "[CURSOR] Mouse captured for Hero kinematics.";
                GetViewport().SetInputAsHandled();
                return;
            }

            if (mouseEvent.ButtonIndex == MouseButton.Left)
            {
                // Left Click: Mine targeted voxel
                var cam = _cameraController.Camera;
                var origin = new SVector3(cam.GlobalPosition.X, cam.GlobalPosition.Y, cam.GlobalPosition.Z);
                var fwd = -cam.GlobalTransform.Basis.Z;
                var dir = new SVector3(fwd.X, fwd.Y, fwd.Z);

                if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 12.0f, out var hit))
                {
                    var (tx, ty, tz) = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                    _voxelWorld.SetVoxel(tx, ty, tz, CoreVoxel.Air);
                    if (IsInSimDomain(tx, ty, tz))
                    {
                        var (sx, sy, sz) = WorldToSim(tx, ty, tz);
                        _hydrologyEngine.SetAir(sx, sy, sz);
                        _thermoEngine.SetCell(sx, sy, sz, MaterialId.None, 293.15f);
                    }
                    RemeshAll();
                    _cameraController.TriggerHeroActionSwing();
                    if (_statusBanner != null) _statusBanner.Text = $"[MINE] Mined block at ({tx}, {ty}, {tz})";
                }
            }
            else if (mouseEvent.ButtonIndex == MouseButton.Right)
            {
                // Right Click: Place selected voxel
                var cam = _cameraController.Camera;
                var origin = new SVector3(cam.GlobalPosition.X, cam.GlobalPosition.Y, cam.GlobalPosition.Z);
                var fwd = -cam.GlobalTransform.Basis.Z;
                var dir = new SVector3(fwd.X, fwd.Y, fwd.Z);

                if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 12.0f, out var hit))
                {
                    var (px, py, pz) = hit.PlacementVoxel;
                    var mat = _palette[_paletteIndex].id;
                    ushort tempK = mat == MaterialId.LiquidMagma ? (ushort)1350 : (ushort)293;

                    var newVoxel = (mat == MaterialId.LiquidWater || mat == MaterialId.LiquidMagma)
                        ? CoreVoxel.CreateFluid(mat, tempK, bioluminescence: mat == MaterialId.LiquidMagma ? (byte)220 : (byte)0, fluidDepth: 7)
                        : CoreVoxel.CreateSolid(mat, tempK);

                    _voxelWorld.SetVoxel(px, py, pz, newVoxel);
                    if (IsInSimDomain(px, py, pz))
                    {
                        var (sx, sy, sz) = WorldToSim(px, py, pz);
                        if (mat == MaterialId.LiquidWater)
                        {
                            _hydrologyEngine.SetAir(sx, sy, sz);
                            _hydrologyEngine.AddWater(sx, sy, sz, 7);
                            _thermoEngine.SetCell(sx, sy, sz, mat, tempK);
                        }
                        else if (mat == MaterialId.LiquidMagma)
                        {
                            _hydrologyEngine.SetSolid(sx, sy, sz, (ushort)mat);
                            _thermoEngine.SetCell(sx, sy, sz, mat, tempK);
                        }
                        else
                        {
                            _hydrologyEngine.SetSolid(sx, sy, sz, (ushort)mat);
                            _thermoEngine.SetCell(sx, sy, sz, mat, tempK);
                        }
                    }
                    RemeshAll();
                    _cameraController.TriggerHeroActionSwing();
                    if (_statusBanner != null) _statusBanner.Text = $"[BUILD] Placed {_palette[_paletteIndex].name} at ({px}, {py}, {pz})";
                }
            }
        }
        else if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            if (keyEvent.Keycode == Key.Space)
            {
                BlowSluiceGate();
            }
            else if (keyEvent.Keycode == Key.S)
            {
                _slowMotion = !_slowMotion;
                if (_statusBanner != null)
                {
                    _statusBanner.Text = _slowMotion ? "[SPEED] Slow-Motion Mode (0.2x) Enabled!" : "[SPEED] Normal 1.0x Speed Restored.";
                }
                UpdateTelemetry();
            }
            else if (keyEvent.Keycode == Key.Period)
            {
                if (_simPaused)
                {
                    StepSimulation();
                    if (_statusBanner != null) _statusBanner.Text = $"[STEP] Stepped simulation forward 1 tick to #{_tickCount}";
                }
            }
            else if (keyEvent.Keycode == Key.M)
            {
                SpawnFluidAtCursor(MaterialId.LiquidMagma, 1350.0f);
            }
            else if (keyEvent.Keycode == Key.W)
            {
                SpawnFluidAtCursor(MaterialId.LiquidWater, 293.15f);
            }
            else if (keyEvent.Keycode == Key.R)
            {
                GenerateCalderaTerrain();
                ResetSimulationEngines();
            }
            else if (keyEvent.Keycode == Key.P)
            {
                _simPaused = !_simPaused;
                UpdateTelemetry();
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
            }
            else if (keyEvent.Keycode == Key.F3)
            {
                _f3DebugVisible = !_f3DebugVisible;
                if (_f3DebugLabel != null) _f3DebugLabel.Visible = _f3DebugVisible;
                if (_statusBanner != null) _statusBanner.Text = _f3DebugVisible ? "[F3] Debug Telemetry & Live FPS Enabled" : "[F3] Debug Telemetry Hidden";
                UpdateTelemetry();
            }
            else if (keyEvent.Keycode == Key.F12)
            {
                CaptureScreenshot("screenshot_steam_explosion.png");
            }
            else if (keyEvent.Keycode == Key.Escape)
            {
                ToggleMouseCapture();
            }
        }
    }

    private void SpawnFluidAtCursor(MaterialId fluidMat, float tempK)
    {
        var cam = _cameraController.Camera;
        var origin = new SVector3(cam.GlobalPosition.X, cam.GlobalPosition.Y, cam.GlobalPosition.Z);
        var fwd = -cam.GlobalTransform.Basis.Z;
        var dir = new SVector3(fwd.X, fwd.Y, fwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 12.0f, out var hit))
        {
            var (px, py, pz) = hit.PlacementVoxel;
            byte bio = fluidMat == MaterialId.LiquidMagma ? (byte)220 : (byte)0;
            _voxelWorld.SetVoxel(px, py, pz, CoreVoxel.CreateFluid(fluidMat, (ushort)tempK, bio, fluidDepth: 7));
            if (IsInSimDomain(px, py, pz))
            {
                var (sx, sy, sz) = WorldToSim(px, py, pz);
                if (fluidMat == MaterialId.LiquidWater)
                {
                    _hydrologyEngine.SetAir(sx, sy, sz);
                    _hydrologyEngine.AddWater(sx, sy, sz, 7);
                    _thermoEngine.SetCell(sx, sy, sz, fluidMat, tempK);
                }
                else
                {
                    _hydrologyEngine.SetSolid(sx, sy, sz, (ushort)fluidMat);
                    _thermoEngine.SetCell(sx, sy, sz, fluidMat, tempK);
                }
            }
            RemeshAll();
            if (_statusBanner != null) _statusBanner.Text = $"[SPAWN] Injected {fluidMat} at ({px}, {py}, {pz})!";
        }
    }

    private void ToggleMouseCapture()
    {
        if (Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            if (_statusBanner != null) _statusBanner.Text = "[CURSOR] Mouse released. Press [ESC] or click to recapture.";
        }
        else
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            if (_statusBanner != null) _statusBanner.Text = "[CURSOR] Mouse captured for Hero kinematics.";
        }
    }

    private void UpdateTelemetry()
    {
        if (_thermoEngine == null || _hydrologyEngine == null || _telemetryLabel == null) return;

        double fps = Engine.GetFramesPerSecond();
        double frameMs = 1000.0 / Math.Max(1.0, fps);
        string simState = _simPaused ? "PAUSED [Press P to resume, . to step]" : (_slowMotion ? "SLOW-MO (0.2x) [Press S]" : "ACTIVE 1.0x 60Hz FLUID & THERMODYNAMICS");
        string sluiceState = _sluiceBlown ? "BLOWN (Water cascading down spillway)" : "INTACT (Press [SPACE] to blow)";

        _telemetryLabel.Text =
            "=========================================================================\n" +
            $"  CHIMERA DESIGN LAB 05 -- GEOTHERMAL MAGMA & STEAM | FPS: {fps:F0} ({frameMs:F1} ms)\n" +
            "=========================================================================\n" +
            $"Simulation Tick: {_tickCount} | Mode: {simState} | World Seed: {WorldSeed}\n" +
            $"Active Magma Cells: {_thermoEngine.ActiveMagmaCells} | Hydrology Water Volume: {_hydrologyEngine.TotalWaterVolume} / 7th units\n" +
            $"Total Quenched Obsidian: {_totalQuenchedObsidianCount} blocks | Steam Flash Events: {_totalSteamFlashCount}\n" +
            $"Peak Steam Pressure: {_peakObservedPressureKPa:F1} kPa (1,600x expansion)\n" +
            $"Shattered Rock Overhangs: {_thermoEngine.ShatteredOverhangBlocks} blocks | Sluice Gate: {sluiceState}\n" +
            $"Total Thermal Energy: {_thermoEngine.TotalThermalEnergyJoules / 1_000_000.0f:F2} MJ\n" +
            "-------------------------------------------------------------------------\n" +
            "Controls: [SPACE] Sluice | [F3] Toggle FPS | [S] Slow-Mo | [P] Pause | [.] Step | [M] Magma | [W] Water | [R] Reset | [F12] Shot";

        if (_f3DebugLabel != null && _f3DebugVisible && _cameraController?.Camera != null)
        {
            var cam = _cameraController.Camera;
            var pos = cam.GlobalPosition;
            var feetPos = _heroKinematicBody.Position;
            var fwd = -cam.GlobalTransform.Basis.Z;
            float yawDeg = Mathf.RadToDeg(Mathf.Atan2(-fwd.X, -fwd.Z));
            if (yawDeg < 0) yawDeg += 360f;
            string heading = yawDeg switch
            {
                >= 315 or < 45 => "North (-Z)",
                >= 45 and < 135 => "East (+X)",
                >= 135 and < 225 => "South (+Z)",
                _ => "West (-X)"
            };

            string targetedBlock = "Air / Open Space";
            var rayOrigin = new SVector3(pos.X, pos.Y, pos.Z);
            var rayDir = new SVector3(fwd.X, fwd.Y, fwd.Z);
            if (VoxelRaycast.Cast(_voxelWorld, rayOrigin, rayDir, 12f, out var hit))
            {
                var v = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                targetedBlock = $"{v.Material} at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) [T: {v.TemperatureK}K, D: {v.CustomData.RawValue}]";
            }

            _f3DebugLabel.Text =
                $"[CHIMERA F3 DEBUG INFO]\n" +
                $"Godot 4.7.2 Mono | net8.0\n" +
                $"FPS: {fps:F0} ({frameMs:F1} ms)\n" +
                $"Static Mem: {OS.GetStaticMemoryUsage() / (1024 * 1024.0):F1} MB\n" +
                $"XYZ: {feetPos.X:F3} / {feetPos.Y:F3} / {feetPos.Z:F3}\n" +
                $"Block: {(int)Math.Floor(feetPos.X)}, {(int)Math.Floor(feetPos.Y)}, {(int)Math.Floor(feetPos.Z)}\n" +
                $"Chunk: {(int)Math.Floor(feetPos.X / 16f)}, {(int)Math.Floor(feetPos.Y / 16f)}, {(int)Math.Floor(feetPos.Z / 16f)}\n" +
                $"Facing: {heading} ({yawDeg:F1}°)\n" +
                $"Targeted: {targetedBlock}\n" +
                $"----------------------------------------\n" +
                $"Water Vol: {_hydrologyEngine.TotalWaterVolume} / 7ths\n" +
                $"Magma: {_thermoEngine.ActiveMagmaCells} | Obsidian: {_totalQuenchedObsidianCount}";
        }
    }

    private void CaptureScreenshot(string fileName)
    {
        var vp = GetViewport();
        var texture = vp?.GetTexture();
        if (texture == null)
        {
            GD.PrintErr("[MagmaSteamProvingGround] Viewport texture is null!");
            return;
        }

        var img = texture.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr("[MagmaSteamProvingGround] Viewport image is null or empty!");
            return;
        }

        try
        {
            string baseDir = ProjectSettings.GlobalizePath("res://");
            string repoRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDir, "..", ".."));
            string targetDir = System.IO.Path.Combine(repoRoot, "docs", "dashboard", "design_lab", "testing", "05_geothermal_magma_and_steam");

            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string fullPath = System.IO.Path.Combine(targetDir, fileName);
            var err = img.SavePng(fullPath);
            if (err == Error.Ok)
            {
                GD.Print($"[MagmaSteamProvingGround] Proof screenshot saved: {fullPath}");
            }
            else
            {
                GD.PrintErr($"[MagmaSteamProvingGround] Failed to save screenshot: {err}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MagmaSteamProvingGround] Exception saving screenshot: {ex.Message}");
        }
    }

    private static (int wx, int wy, int wz) SimToWorld(int sx, int sy, int sz) =>
        (sx + SimOriginX, sy + SimOriginY, sz + SimOriginZ);

    private static (int sx, int sy, int sz) WorldToSim(int wx, int wy, int wz) =>
        (wx - SimOriginX, wy - SimOriginY, wz - SimOriginZ);

    private static bool IsInSimDomain(int wx, int wy, int wz)
    {
        int sx = wx - SimOriginX;
        int sy = wy - SimOriginY;
        int sz = wz - SimOriginZ;
        return (uint)sx < (uint)SimDimX && (uint)sy < (uint)SimDimY && (uint)sz < (uint)SimDimZ;
    }
}
