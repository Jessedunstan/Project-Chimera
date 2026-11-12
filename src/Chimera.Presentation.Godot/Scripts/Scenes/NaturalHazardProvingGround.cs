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
using Chimera.Staging.AssetStudio.SplattingAvatar;
using Chimera.Staging.RainWorldEcology.Behavior;
using Chimera.Staging.RainWorldEcology.Hazards;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 03:
/// - Demonstrates Anti-Den Natural Hazard Sensing, Dynamic High-Ground Fleeing & Vertical Wall Climbing.
/// - Procedurally generated high-verticality seed world (Seed 1337):
///   * Deep Canyon Chasm (Y = 8m) with low river wash.
///   * Two Sheer 19m Basalt Climbing Spires (Y = 8m to 27m) connected by a high natural stone arch.
///   * Sheer vertical cliff walls and high mesa plateaus (Y = 28m).
/// - Procedural Articulated Animal Rigs:
///   * 4-legged articulated quadruped lizards & grazers with hip, knee, and foot-claw joints.
///   * Procedural walking gaits (diagonal trot) and dynamic 90-degree wall-climbing splay postures.
///   * Lizards dynamically detect vertical solid rock and scale sheer vertical cliffs to escape floodwaters!
/// - Interactive Controls:
///   [F]   Trigger Flash Flood (Water rises to Y=19m, lizards scale vertical spires)
///   [T]   Trigger Seismic Tremor (Overhang rumbles, creatures evacuate to open sky)
///   [E]   Toggle Test Environment (Twin Spire Chasm vs Stepped Quarry Terraces)
///   [R]   Reset Disasters & Reposition Animals
///   [TAB] Cycle Scenarios (Scenario 01 / Scenario 02 / Scenario 03)
///   [F12] Capture Proof Screenshot
///   [1-6] Palette, Left-Click Mine, Right-Click Build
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
    private const int GorgeBaseY = 8;
    private const float BaselineWaterLevelY = 8.5f;
    private const float PeakFloodWaterLevelY = 19.0f;

    private KinematicBodyState _heroKinematicBody;
    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;

    private int _currentEnvironmentIndex = 0; // 0 = Twin Spire Canyon, 1 = Stepped Quarry Terraces
    private bool _isSimulationPaused = false;

    // Palette for interactive mining/building
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.RockGranite, "1: Granite"),
        (MaterialId.RockLimestone, "2: Limestone"),
        (MaterialId.RockBasalt, "3: Basalt Spire"),
        (MaterialId.SoilSand, "4: Sand/Wash"),
        (MaterialId.SoilLoam, "5: Dirt/Grass"),
        (MaterialId.LiquidWater, "6: Water")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.RockGranite;

    // Articulated Procedural Leg Component
    private sealed class ArticulatedLeg
    {
        public Node3D HipPivot = null!;
        public MeshInstance3D UpperLeg = null!;
        public Node3D KneePivot = null!;
        public MeshInstance3D LowerLeg = null!;
        public MeshInstance3D Foot = null!;
        public Vector3 RestHipOffset;
        public bool IsLeft;
        public bool IsFront;

        public void Animate(float walkPhase, float speed, bool isClimbing, Vector3 wallNormal)
        {
            float legPhase = walkPhase + (IsFront ? 0.0f : Mathf.Pi * 0.75f) + (IsLeft ? 0.0f : Mathf.Pi);

            if (isClimbing)
            {
                // Wall-climbing splay gait: legs spread wide and claw into vertical rock
                float lateralSplay = IsLeft ? -0.45f : 0.45f;
                float verticalClaw = Mathf.Sin(legPhase * 1.4f) * 0.35f;

                HipPivot.Position = RestHipOffset + new Vector3(lateralSplay, verticalClaw, (IsFront ? 0.25f : -0.25f));
                HipPivot.RotationDegrees = new Vector3(
                    Mathf.Sin(legPhase * 1.4f) * 25.0f,
                    IsLeft ? -35.0f : 35.0f,
                    IsLeft ? -25.0f : 25.0f
                );
                KneePivot.RotationDegrees = new Vector3(-20.0f + Mathf.Cos(legPhase * 1.4f) * 20.0f, 0, 0);
            }
            else if (speed > 0.1f)
            {
                // Ground quadruped trot gait
                float swing = Mathf.Sin(legPhase) * 0.32f;
                float lift = Mathf.Max(0.0f, Mathf.Cos(legPhase)) * 0.18f;

                HipPivot.Position = RestHipOffset + new Vector3(0, lift, swing * 0.4f);
                HipPivot.RotationDegrees = new Vector3(swing * 45.0f, 0, 0);
                KneePivot.RotationDegrees = new Vector3(Mathf.Max(0.0f, -swing * 55.0f), 0, 0);
            }
            else
            {
                // Idle rest stance
                HipPivot.Position = RestHipOffset;
                HipPivot.RotationDegrees = Vector3.Zero;
                KneePivot.RotationDegrees = Vector3.Zero;
            }
        }
    }

    // Simulated Animal with Procedural Multi-Leg Rig
    private sealed class SimulatedAnimal
    {
        public string Name { get; set; } = "";
        public string Role { get; set; } = "";
        public bool CanClimbWalls { get; set; } = false;
        public bool CanBurrow { get; set; } = false;
        public InvertedUBendBurrow ActiveBurrow = InvertedUBendBurrow.None;
        public SVector3 Position;
        public SVector3 Velocity;
        public SVector3 InitialPosition;
        public KinematicBodyState KinematicBody;
        public RealizedBehaviorState State = RealizedBehaviorState.Idle;
        public CreatureHazardSensorState LastSensor;
        public float MoveSpeed = 4.2f;

        public Node3D VisualRoot = null!;
        public Node3D BodyNode = null!;
        public Label3D BillboardLabel = null!;
        public MeshInstance3D TorsoMesh = null!;
        public MeshInstance3D HeadMesh = null!;
        public MeshInstance3D TailMesh = null!;
        public readonly List<ArticulatedLeg> Legs = new();
        public float WalkPhase = 0.0f;
    }

    private readonly List<SimulatedAnimal> _animals = new();
    private bool _isDamBreached = false;
    private int _fluidStepCountdown = 0;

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

        // 3. Generate Diverse Terrain (Twin Spire Canyon Chasm)
        GenerateActiveEnvironment();

        // 4. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 5. Setup 3D Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 6. Setup Tremor Dust Particles
        SetupDustParticles();

        // 7. Initialize Natural Disaster Simulation Engine
        _disasterEngine = new NaturalDisasterEngine();

        // 8. Spawn Simulated Articulated Wildlife (Lizards with Wall-Climbing Legs & Grazers)
        SpawnSimulatedCreatures();

        // 9. Build Interactive On-Screen HUD
        SetupHud();

        // 10. Check CLI arguments for automated proof harvesting
        CheckAutoCaptureArgs();

        GD.Print("[NaturalHazardProvingGround] Scenario 03 initialized with Articulated Leg Kinematics (Seed: 1337)!");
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
            Position = new Vector3(15, 45, 20),
            RotationDegrees = new Vector3(-55, 35, 0),
            ShadowEnabled = true,
            LightColor = new Color(1.0f, 0.98f, 0.93f),
            LightEnergy = 1.4f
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
                        SkyTopColor = new Color(0.18f, 0.48f, 0.92f),
                        SkyHorizonColor = new Color(0.68f, 0.80f, 0.95f),
                        GroundBottomColor = new Color(0.10f, 0.14f, 0.18f),
                        GroundHorizonColor = new Color(0.50f, 0.65f, 0.80f)
                    }
                },
                AmbientLightColor = new Color(0.70f, 0.76f, 0.85f),
                AmbientLightEnergy = 0.85f
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateActiveEnvironment()
    {
        if (_currentEnvironmentIndex == 0)
        {
            GenerateTwinSpireCanyon();
        }
        else
        {
            GenerateTerracedQuarryAmphitheater();
        }
    }

    /// <summary>
    /// Environment 1: Sinuous 40m Fluvial River Canyon with Two Sheer 19m Basalt Spires and High Arch.
    /// Carved organically through procedural stratigraphy (Seed: 1337UL).
    /// </summary>
    private void GenerateTwinSpireCanyon()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-2, 0, -2), new ChunkCoord(2, 2, 2));

        // 1. Organic Fluvial Canyon Carving through Seed 1337 terrain
        // Meandering centerline X_c(z) following natural valley fault line
        for (int z = -26; z <= 28; z++)
        {
            float centerF = MathF.Sin(z * 0.09f) * 4.0f + MathF.Cos(z * 0.22f) * 1.5f;
            int cx = (int)MathF.Round(centerF);
            float baseHalfWidth = (z <= -10) ? 5.5f : ((z >= 12) ? 10.5f : 7.5f);

            for (int x = -20; x <= 20; x++)
            {
                float distFromCenter = MathF.Abs(x - cx);

                // Natural parabolic river canyon profile:
                // Canyon bed at GorgeBaseY (8m), canyon walls slope upward with height and lateral distance
                float wallAscent = MathF.Pow(MathF.Max(0.0f, distFromCenter - 2.5f) / baseHalfWidth, 1.8f) * 16.0f;
                int naturalTerrainY = GorgeBaseY + (int)MathF.Round(wallAscent);
                naturalTerrainY = Math.Min(naturalTerrainY, GorgeBaseY + 22);

                int riverbedFloor = (z >= 14) ? GorgeBaseY - 1 : GorgeBaseY;
                int floorY = Math.Max(riverbedFloor, naturalTerrainY);

                // Open-air canyon atmosphere above the parabolic valley profile
                for (int y = floorY + 1; y <= GorgeBaseY + 24; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }

                // Riverbed floor materials:
                if (distFromCenter <= 3.2f)
                {
                    _voxelWorld.SetVoxel(x, floorY, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
                    _voxelWorld.SetVoxel(x, floorY + 1, z, CoreVoxel.CreateSolid(MaterialId.SoilSand, 293));
                }
                else
                {
                    MaterialId rockMat = (floorY <= GorgeBaseY + 6) ? MaterialId.RockLimestone : MaterialId.RockGranite;
                    _voxelWorld.SetVoxel(x, floorY, z, CoreVoxel.CreateSolid(rockMat, 293));
                }
            }
        }

        // 2. West Sheer Basalt Climbing Spire (Rough, jagged needle at X: -4, Z: 0 rising 19m)
        for (int x = -5; x <= -3; x++)
        {
            for (int z = -2; z <= 1; z++)
            {
                if (Math.Abs(x + 4) + Math.Abs(z) <= 2)
                {
                    for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 19; y++)
                    {
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                    }
                }
            }
        }

        // 3. East Sheer Basalt Climbing Spire (Rough, jagged needle at X: 4, Z: 1 rising 19m)
        for (int x = 3; x <= 5; x++)
        {
            for (int z = 0; z <= 3; z++)
            {
                if (Math.Abs(x - 4) + Math.Abs(z - 1) <= 2)
                {
                    for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 19; y++)
                    {
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                    }
                }
            }
        }

        // 4. Natural Granite Stone Arch Bridge connecting the spires at Y = GorgeBaseY + 16..17 (24-25m)
        for (int x = -3; x <= 3; x++)
        {
            for (int z = -1; z <= 1; z++)
            {
                _voxelWorld.SetVoxel(x, GorgeBaseY + 16, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                _voxelWorld.SetVoxel(x, GorgeBaseY + 17, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        // 5. Eastern Stepped Mesa Escarpment (X: 10..18, Z: -26..28) with natural terraced switchback ledges
        for (int x = 9; x <= 18; x++)
        {
            for (int z = -26; z <= 28; z++)
            {
                int topY = (x <= 11) ? GorgeBaseY + 6 : ((x <= 14) ? GorgeBaseY + 12 : GorgeBaseY + 18);
                for (int y = GorgeBaseY + 1; y <= topY; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
                }
            }
        }

        // 5b. Alluvial Earthen Bluff / Deep Diggable Soil Riverbank (X: 4..8, Z: 1..9)
        // Authentic DF-compliant substrate: 5m of deep diggable loam/clay surmounted by solid rock roof at Y=16..18
        for (int x = 4; x <= 8; x++)
        {
            for (int z = 1; z <= 9; z++)
            {
                int bankTopY = GorgeBaseY + 2 + (x - 4) * 2;
                bankTopY = Math.Min(bankTopY, GorgeBaseY + 7);
                for (int y = GorgeBaseY + 1; y <= bankTopY; y++)
                {
                    MaterialId soilType = (y <= GorgeBaseY + 2) ? MaterialId.SoilLoam :
                                          (y <= GorgeBaseY + 4) ? MaterialId.SoilClay : MaterialId.SoilHumus;
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(soilType, 293));
                }

                // Solid limestone/granite cave roof overhead at Y=15..17 sheltering the soil haven
                for (int y = GorgeBaseY + 8; y <= GorgeBaseY + 10; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
                }
            }
        }

        // 5c. South Scenic Overlook Terrace (X: -4..4, Z: 7..10) at Y = GorgeBaseY + 5 (13m)
        // Elevated vantage point perched directly on the southern rim overlooking the entire canyon vista
        for (int x = -4; x <= 4; x++)
        {
            for (int z = 7; z <= 10; z++)
            {
                for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 5; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockSandstone, 293));
                }
                // Air clearance for player viewpoint on south overlook
                for (int y = GorgeBaseY + 6; y <= GorgeBaseY + 14; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }
            }
        }


        // 6. Western Cantilever Cliff (X: -18..-10, Z: -26..28) with solid column and 4m jutting overhang at Y=23m
        for (int x = -18; x <= -10; x++)
        {
            for (int z = -26; z <= 28; z++)
            {
                int colY = (x <= -13) ? GorgeBaseY + 18 : GorgeBaseY + 15;
                for (int y = GorgeBaseY + 1; y <= colY; y++)
                {
                    // Leave hollow cavern space under cantilever overhang (X: -12..-10, Y: 10..14)
                    if (x >= -12 && y >= GorgeBaseY + 2 && y <= GorgeBaseY + 13)
                    {
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                    }
                    else
                    {
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                    }
                }
            }
        }

        // 7. Elevated Mountain Lake Reservoir & Breakable Retaining Dam (North Cliffs: X: -8..8, Z: -18..-10, Y: 15..26)
        // Authentic elevated water body held back by breakable sandstone/earthen retaining wall at Z = -10
        for (int x = -8; x <= 8; x++)
        {
            for (int z = -18; z <= -10; z++)
            {
                // Mountain basin bedrock floor at Y = GorgeBaseY + 7 (15m)
                _voxelWorld.SetVoxel(x, GorgeBaseY + 7, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));

                for (int y = GorgeBaseY + 8; y <= GorgeBaseY + 18; y++) // 16m to 26m
                {
                    if (z == -10 && Math.Abs(x) <= 4)
                    {
                        // Destructible Sandstone Retaining Dam Wall!
                        // Breakable by player pickaxe or hydraulic disaster trigger [F]
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockSandstone, 293));
                    }
                    else if (x == -8 || x == 8 || z == -18)
                    {
                        // Solid granite mountain retention walls
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                    }
                    else
                    {
                        // Genuine fluid water body stored in elevated mountain reservoir!
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
                    }
                }
            }
        }

        // 8. Spillway Flume: Sloping water channel from base of dam (Z = -9) into river wash (Z = 0)
        for (int z = -9; z <= -1; z++)
        {
            int flumeFloorY = GorgeBaseY + 1 + (int)((-z / 9.0f) * 6.0f); // 14m down to 8m
            for (int x = -3; x <= 3; x++)
            {
                _voxelWorld.SetVoxel(x, flumeFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                // Flume channel air clearance
                for (int cy = flumeFloorY + 1; cy <= flumeFloorY + 6; cy++)
                {
                    _voxelWorld.SetVoxel(x, cy, z, CoreVoxel.Air);
                }
            }
        }

        _isDamBreached = false;
        RemeshAll();
    }

    /// <summary>
    /// Environment 2: Stepped Quarry Amphitheater with vertical quarry cuts and stone columns.
    /// </summary>
    private void GenerateTerracedQuarryAmphitheater()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed + 999UL);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-2, 0, -2), new ChunkCoord(2, 2, 2));

        // Semicircular amphitheater bowl cut into procedural mountain
        for (int z = -20; z <= 24; z++)
        {
            for (int x = -20; x <= 20; x++)
            {
                if (x * x + z * z <= 20 * 20)
                {
                    for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 24; y++)
                    {
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                    }
                    _voxelWorld.SetVoxel(x, GorgeBaseY, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                    _voxelWorld.SetVoxel(x, GorgeBaseY + 1, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 293));
                }
            }
        }

        // Tiered concentric semicircular quarry ledges
        for (int tier = 1; tier <= 4; tier++)
        {
            int tierRadius = 6 + (tier * 3);
            int tierY = GorgeBaseY + (tier * 4);
            for (int x = -tierRadius; x <= tierRadius; x++)
            {
                for (int z = 0; z <= tierRadius; z++)
                {
                    if (x * x + z * z <= tierRadius * tierRadius && x * x + z * z >= (tierRadius - 3) * (tierRadius - 3))
                    {
                        for (int y = GorgeBaseY + 1; y <= tierY; y++)
                        {
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
                        }
                    }
                }
            }
        }

        // Central vertical observation monolith (X: -1..1, Z: -6..-4)
        for (int x = -1; x <= 1; x++)
        {
            for (int z = -6; z <= -4; z++)
            {
                for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 18; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                }
            }
        }

        // Alluvial Earthen Bluff / Diggable Soil Mound (X: 4..8, Z: 1..9)
        for (int x = 4; x <= 8; x++)
        {
            for (int z = 1; z <= 9; z++)
            {
                int bankTopY = GorgeBaseY + 2 + (x - 4) * 2;
                bankTopY = Math.Min(bankTopY, GorgeBaseY + 7);
                for (int y = GorgeBaseY + 1; y <= bankTopY; y++)
                {
                    MaterialId soilType = (y <= GorgeBaseY + 2) ? MaterialId.SoilLoam :
                                          (y <= GorgeBaseY + 4) ? MaterialId.SoilClay : MaterialId.SoilHumus;
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(soilType, 293));
                }
            }
        }

        // 7. Elevated Mountain Lake Reservoir & Breakable Retaining Dam (North Cliffs: X: -8..8, Z: -18..-10, Y: 15..26)
        // Authentic elevated water body held back by breakable sandstone/earthen retaining wall at Z = -10
        for (int x = -8; x <= 8; x++)
        {
            for (int z = -18; z <= -10; z++)
            {
                // Mountain basin bedrock floor at Y = GorgeBaseY + 7 (15m)
                _voxelWorld.SetVoxel(x, GorgeBaseY + 7, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));

                for (int y = GorgeBaseY + 8; y <= GorgeBaseY + 18; y++) // 16m to 26m
                {
                    if (z == -10 && Math.Abs(x) <= 4)
                    {
                        // Destructible Sandstone Retaining Dam Wall!
                        // Breakable by player pickaxe or hydraulic disaster trigger [F]
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockSandstone, 293));
                    }
                    else if (x == -8 || x == 8 || z == -18)
                    {
                        // Solid granite mountain retention walls
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                    }
                    else
                    {
                        // Genuine fluid water body stored in elevated mountain reservoir!
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
                    }
                }
            }
        }

        // 8. Spillway Flume: Sloping water channel from base of dam (Z = -9) into river wash (Z = 0)
        for (int z = -9; z <= -1; z++)
        {
            int flumeFloorY = GorgeBaseY + 1 + (int)((-z / 9.0f) * 6.0f); // 14m down to 8m
            for (int x = -3; x <= 3; x++)
            {
                _voxelWorld.SetVoxel(x, flumeFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                // Flume channel air clearance
                for (int cy = flumeFloorY + 1; cy <= flumeFloorY + 6; cy++)
                {
                    _voxelWorld.SetVoxel(x, cy, z, CoreVoxel.Air);
                }
            }
        }

        _isDamBreached = false;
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

        // Safe surface spawn on south scenic overlook looking north straight into the twin spires and gorge
        float spawnY = GorgeBaseY + 5.01f; // 13.01m (perched on edge of south overlook)
        var spawnPos = new Vector3(0.0f, spawnY, 7.5f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(0.0f, Mathf.DegToRad(-16.0f)); // Pitch -16 deg: panoramic view down into gorge wash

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
            Position = new Vector3(0.0f, GorgeBaseY + 17.0f, 0.0f),
            Emitting = false,
            OneShot = false,
            Amount = 100,
            Lifetime = 1.8f
        };

        var particleMat = new ParticleProcessMaterial
        {
            Direction = new Vector3(0.0f, -1.0f, 0.0f),
            Spread = 40.0f,
            InitialVelocityMin = 2.0f,
            InitialVelocityMax = 7.0f,
            Gravity = new Vector3(0, -6.0f, 0)
        };
        _dustParticles.ProcessMaterial = particleMat;

        var dustMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.72f, 0.68f, 0.58f, 0.65f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _dustParticles.DrawPass1 = new BoxMesh { Size = new Vector3(0.28f, 0.28f, 0.28f), Material = dustMat };
        AddChild(_dustParticles);
    }

    private void SpawnSimulatedCreatures()
    {
        _animals.Clear();

        // 2 Wall-Climbing Spire Lizards (Equipped with articulated climbing legs & wall adhesion)
        CreateArticulatedCreature(
            name: "Spire Lizard #1",
            role: "Vertical Wall Climber",
            canClimb: true,
            canBurrow: false,
            startPos: new SVector3(-4.0f, GorgeBaseY + 2.0f, -0.5f), // At base of West Spire
            skinColor: new Color(0.15f, 0.90f, 0.80f), // Bright Cyan Lizard
            moveSpeed: 4.5f
        );

        CreateArticulatedCreature(
            name: "Spire Lizard #2",
            role: "Vertical Wall Climber",
            canClimb: true,
            canBurrow: false,
            startPos: new SVector3(4.0f, GorgeBaseY + 2.0f, 0.5f), // At base of East Spire
            skinColor: new Color(0.95f, 0.25f, 0.85f), // Magenta Spire Lizard
            moveSpeed: 4.8f
        );

        // 1 Subterranean Burrowing Badger (Excavates Inverted U-Bend Diving Bell Air Pocket)
        CreateArticulatedCreature(
            name: "Canyon Badger #1",
            role: "U-Bend Siphon Burrower",
            canClimb: false,
            canBurrow: true,
            startPos: new SVector3(4.0f, GorgeBaseY + 3.0f, 4.0f), // On deep alluvial loam riverbank
            skinColor: new Color(0.55f, 0.38f, 0.24f), // Earth Brown Badger
            moveSpeed: 3.2f
        );

        // 1 Canyon Grazer (Herbivore with trotting legs, seeking ramps & plateaus)
        CreateArticulatedCreature(
            name: "Canyon Grazer #1",
            role: "Terrace Herbivore",
            canClimb: false,
            canBurrow: false,
            startPos: new SVector3(-1.5f, GorgeBaseY + 2.0f, -4.0f),
            skinColor: new Color(0.45f, 0.80f, 0.35f), // Green Grazer
            moveSpeed: 3.6f
        );
    }

    private void CreateArticulatedCreature(
        string name,
        string role,
        bool canClimb,
        bool canBurrow,
        SVector3 startPos,
        Color skinColor,
        float moveSpeed)
    {
        var root = new Node3D { Position = new Vector3(startPos.X, startPos.Y, startPos.Z) };

        var bodyNode = new Node3D();
        root.AddChild(bodyNode);

        var sharedVoxelMat = VoxelToolMeshBuilder.CreateMaterial();
        byte r = (byte)Mathf.Clamp((int)(skinColor.R * 255f), 25, 215);
        byte g = (byte)Mathf.Clamp((int)(skinColor.G * 255f), 25, 215);
        byte b = (byte)Mathf.Clamp((int)(skinColor.B * 255f), 25, 215);

        // 1. Sculpted Law X Micro-Voxel Quadruped Body
        var torso = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildCavernQuadruped(isPredator: canClimb)),
            MaterialOverride = sharedVoxelMat,
            Position = new Vector3(0, 0.05f, 0)
        };
        bodyNode.AddChild(torso);

        // 2. Sculpted Micro-Voxel Head & Snout Segment
        var head = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildArticulatedLimb(0.45f, 0.32f, 0.48f, r, g, b)),
            MaterialOverride = sharedVoxelMat,
            Position = new Vector3(0, 0.50f, 0.85f)
        };
        bodyNode.AddChild(head);

        // 3. Sculpted Micro-Voxel Tail Segment
        var tail = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildArticulatedLimb(0.28f, 0.22f, 0.80f, r, g, b)),
            MaterialOverride = sharedVoxelMat,
            Position = new Vector3(0, 0.35f, -0.95f)
        };
        bodyNode.AddChild(tail);

        // 4. Four Articulated Micro-Voxel Legs (Front-Left, Front-Right, Back-Left, Back-Right)
        var animal = new SimulatedAnimal
        {
            Name = name,
            Role = role,
            CanClimbWalls = canClimb,
            CanBurrow = canBurrow,
            Position = startPos,
            InitialPosition = startPos,
            KinematicBody = new KinematicBodyState(feetPosition: startPos, halfExtents: new SVector3(0.40f, 0.35f, 0.40f)),
            Velocity = SVector3.Zero,
            MoveSpeed = moveSpeed,
            VisualRoot = root,
            BodyNode = bodyNode,
            TorsoMesh = torso,
            HeadMesh = head,
            TailMesh = tail
        };

        // Create 4 distinct articulated micro-voxel legs
        animal.Legs.Add(BuildLeg(bodyNode, new Vector3(-0.42f, 0.35f, 0.45f), isLeft: true, isFront: true, r, g, b, sharedVoxelMat));
        animal.Legs.Add(BuildLeg(bodyNode, new Vector3(0.42f, 0.35f, 0.45f), isLeft: false, isFront: true, r, g, b, sharedVoxelMat));
        animal.Legs.Add(BuildLeg(bodyNode, new Vector3(-0.42f, 0.35f, -0.45f), isLeft: true, isFront: false, r, g, b, sharedVoxelMat));
        animal.Legs.Add(BuildLeg(bodyNode, new Vector3(0.42f, 0.35f, -0.45f), isLeft: false, isFront: false, r, g, b, sharedVoxelMat));

        // 5. Overhead Billboard Label
        var label = new Label3D
        {
            Text = $"{name}\n[SAFE]",
            Position = new Vector3(0, 1.5f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 14,
            Modulate = Colors.White
        };
        root.AddChild(label);
        animal.BillboardLabel = label;

        AddChild(root);
        _animals.Add(animal);
    }

    private ArticulatedLeg BuildLeg(
        Node3D parent,
        Vector3 hipOffset,
        bool isLeft,
        bool isFront,
        byte r,
        byte g,
        byte b,
        Material sharedVoxelMat)
    {
        var hip = new Node3D { Position = hipOffset };
        parent.AddChild(hip);

        // Upper Leg Segment (Micro-Voxels)
        var upper = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildArticulatedLimb(0.18f, 0.35f, 0.18f, r, g, b)),
            MaterialOverride = sharedVoxelMat,
            Position = new Vector3(0, -0.16f, 0)
        };
        hip.AddChild(upper);

        // Knee Pivot
        var knee = new Node3D { Position = new Vector3(0, -0.32f, 0) };
        hip.AddChild(knee);

        // Lower Leg Segment (Micro-Voxels)
        var lower = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildArticulatedLimb(0.14f, 0.32f, 0.14f, r, g, b)),
            MaterialOverride = sharedVoxelMat,
            Position = new Vector3(0, -0.14f, 0)
        };
        knee.AddChild(lower);

        // Foot / Claw (Micro-Voxels)
        var foot = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildArticulatedLimb(0.22f, 0.08f, 0.28f, r, g, b, hasClawTip: true)),
            MaterialOverride = sharedVoxelMat,
            Position = new Vector3(0, -0.28f, 0.08f)
        };
        knee.AddChild(foot);

        return new ArticulatedLeg
        {
            HipPivot = hip,
            UpperLeg = upper,
            KneePivot = knee,
            LowerLeg = lower,
            Foot = foot,
            RestHipOffset = hipOffset,
            IsLeft = isLeft,
            IsFront = isFront
        };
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
            CustomMinimumSize = new Vector2(480, 160),
            Position = new Vector2(16, 16)
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.12f, 0.80f),
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8
        };
        panel.AddThemeStyleboxOverride("panel", style);
        canvas.AddChild(panel);

        var vbox = new VBoxContainer();
        panel.AddChild(vbox);

        var title = new Label
        {
            Text = "🔬 SCENARIO 03: NATURAL HAZARDS, ANTI-DEN & WALL-CLIMBING RIG",
            Modulate = new Color(0.35f, 0.95f, 0.55f)
        };
        title.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(title);

        _statusBanner = new Label
        {
            Text = "STATUS: Normal Ambient Weather (No Disasters Active)",
            Modulate = new Color(0.85f, 0.95f, 1.0f)
        };
        _statusBanner.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_statusBanner);

        _telemetryLabel = new Label
        {
            Text = "Evaluating articulated animal kinematics & wall adhesion...",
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

        var btnPause = new Button { Text = "⏸️ Pause [P]" };
        btnPause.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.2f));
        btnPause.Pressed += () => { _isSimulationPaused = !_isSimulationPaused; };
        btnRow.AddChild(btnPause);

        var btnEnv = new Button { Text = "🗺️ Env Switch [E]" };
        btnEnv.AddThemeColorOverride("font_color", new Color(0.2f, 0.9f, 1.0f));
        btnEnv.Pressed += ToggleEnvironment;
        btnRow.AddChild(btnEnv);

        var btnReset = new Button { Text = "🔄 Reset [R]" };
        btnReset.Pressed += ResetScenario;
        btnRow.AddChild(btnReset);

        var btnSwitch = new Button { Text = "🔬 Switch Scene [TAB]" };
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
            Text = "Hotbar: [1] Granite  [2] Limestone  [3] Basalt Spire  [4] Sand  [5] Dirt  [6] Water",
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

        if (!_isSimulationPaused)
        {
            // 1. Step Natural Disaster Engine
            _disasterEngine.StepMicroTick(_tickCount);

            // 2. Dynamic Disaster Effects (Water Level & Particles)
            ApplyDisasterEffects();

            // 3. Step Articulated Animal Hazards, Kinematics & Leg Motion
            StepAnimals((float)delta);
        }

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
        if (_disasterEngine.ActiveDisaster == EmergentDisasterType.FlashFlood || _isDamBreached)
        {
            _fluidStepCountdown--;
            if (_fluidStepCountdown <= 0)
            {
                _fluidStepCountdown = 3; // Step fluid cellular dynamics every 3 frames (20 Hz)
                StepFluidHydrologySimulation();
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

    private static readonly (int dx, int dz)[] LateralFluidOffsets = new (int, int)[] { (0, 1), (1, 0), (-1, 0), (0, -1) };

    private void StepFluidHydrologySimulation()
    {
        bool remeshNeeded = false;

        // 1. If dam is breached, continuous physical discharge from mountain reservoir breach opening (Z = -9, Y = 14)
        if (_isDamBreached)
        {
            for (int x = -2; x <= 2; x++)
            {
                if (_voxelWorld.GetVoxel(x, GorgeBaseY + 7, -9).IsAir)
                {
                    _voxelWorld.SetVoxel(x, GorgeBaseY + 7, -9, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
                    remeshNeeded = true;
                }
            }
        }

        // 2. Cellular fluid flow: fluid drops down into Air or spreads laterally into lower Air neighbors
        // Wide authentic watershed: X in -24..24, Z in -24..24, Y in GorgeBaseY+1..GorgeBaseY+18
        // Respects authentic U-bend air pockets (fluid cannot enter unvented dome chamber)
        for (int y = GorgeBaseY + 1; y <= GorgeBaseY + 18; y++)
        {
            for (int z = -24; z <= 24; z++)
            {
                for (int x = -24; x <= 24; x++)
                {
                    var v = _voxelWorld.GetVoxel(x, y, z);
                    if (!v.IsFluid) continue;

                    // Gravity fall: if cell below is Air
                    var below = _voxelWorld.GetVoxel(x, y - 1, z);
                    if (below.IsAir)
                    {
                        _voxelWorld.SetVoxel(x, y - 1, z, v);
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                        remeshNeeded = true;
                        continue;
                    }

                    // Lateral spreading down slope / flume into canyon
                    if (y <= GorgeBaseY + 14)
                    {
                        for (int o = 0; o < LateralFluidOffsets.Length; o++)
                        {
                            var (dx, dz) = LateralFluidOffsets[o];
                            int nx = x + dx;
                            int nz = z + dz;
                            if (Math.Abs(nx) > 24 || Math.Abs(nz) > 24) continue;

                            var target = _voxelWorld.GetVoxel(nx, y, nz);
                            if (target.IsAir)
                            {
                                var targetBelow = _voxelWorld.GetVoxel(nx, y - 1, nz);
                                if (targetBelow.IsSolid || targetBelow.IsFluid)
                                {
                                    _voxelWorld.SetVoxel(nx, y, nz, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 4));
                                    remeshNeeded = true;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
        }

        if (remeshNeeded)
        {
            RemeshAll();
        }
    }

    private void StepAnimals(float delta)
    {
        for (int i = 0; i < _animals.Count; i++)
        {
            var animal = _animals[i];

            // 1. Subterranean U-Bend Diving Bell Burrow Excavation (DF TEST Standard)
            if (animal.CanBurrow)
            {
                bool isPeril = _isDamBreached || _disasterEngine.IsActive;
                if (isPeril)
                {
                    if (animal.ActiveBurrow.Phase == UBendBurrowPhase.Unexcavated)
                    {
                        animal.ActiveBurrow = InvertedUBendBurrow.CreatePlan(
                            new SVector3(animal.Position.X, animal.Position.Y, animal.Position.Z),
                            new SVector3(1, 0, 0)
                        );
                    }

                    if (animal.ActiveBurrow.Phase != UBendBurrowPhase.OccupyingAirPocket &&
                        animal.ActiveBurrow.Phase != UBendBurrowPhase.DeflectedByStone)
                    {
                        // DF TEST: Real claw kinetic striker evaluated against substrate shear strength
                        var claw = StrikerGeometry.CreateNaturalClaw(
                            massKg: 0.45f,
                            velocityMs: 14.0f,
                            tipAreaMm2: 2.0f,
                            sharpnessRatio: 0.90f
                        );

                        bool modified = animal.ActiveBurrow.StepExcavation(
                            _voxelWorld,
                            new SVector3(1, 0, 0),
                            in claw,
                            out bool blockFractured,
                            out var fracturedPos
                        );

                        if (blockFractured)
                        {
                            RemeshAll();
                        }

                        // Update badger locomotion: smoothly follow excavation into the burrow
                        // Advance safely into the most recently cleared voxel (Air), never into solid unexcavated earth
                        if (animal.ActiveBurrow.CurrentTargetIndex > 0)
                        {
                            var lastExcavated = InvertedUBendBurrow.GetBlueprintStepPos(
                                animal.ActiveBurrow.EntrancePos,
                                new SVector3(1, 0, 0),
                                animal.ActiveBurrow.CurrentTargetIndex - 1
                            );
                            var dirToExcavated = lastExcavated - animal.KinematicBody.Position;
                            if (dirToExcavated.Length() > 0.2f)
                            {
                                var stepVel = SVector3.Normalize(dirToExcavated) * 1.5f;
                                animal.KinematicBody.Position += stepVel * (1.0f / 60.0f);
                            }
                        }
                        animal.Position = animal.KinematicBody.Position;
                        animal.VisualRoot.Position = new Vector3(animal.Position.X, animal.Position.Y, animal.Position.Z);

                        // Vigorous claw digging leg animation & progress feedback
                        animal.WalkPhase += delta * 16.0f;
                        string phaseDesc = animal.ActiveBurrow.Phase switch
                        {
                            UBendBurrowPhase.DiggingEntranceShaft => "Digging Downward Entry Shaft",
                            UBendBurrowPhase.CarvingHorizontalCrawlway => "Carving Low Siphon Crawlway",
                            UBendBurrowPhase.AscendingChimney => "Ascending Upward Chimney",
                            UBendBurrowPhase.VaultingLivingChamber => "Vaulting 2x2 Dry Living Chamber",
                            _ => "Burrowing"
                        };
                        int pct = (int)(animal.ActiveBurrow.AccumulatedExcavationDamage * 100.0f);
                        animal.BillboardLabel.Text = $"{animal.Name}\n[{phaseDesc}]\nProgress: Step {animal.ActiveBurrow.CurrentTargetIndex + 1}/{InvertedUBendBurrow.BlueprintStepCount} ({pct}%)";
                        animal.BillboardLabel.Modulate = new Color(0.95f, 0.75f, 0.2f);
                        continue;
                    }

                    if (animal.ActiveBurrow.Phase == UBendBurrowPhase.DeflectedByStone)
                    {
                        animal.BillboardLabel.Text = $"{animal.Name}\n[STONE DEFLECTION - CANNOT DIG ROCK]\nDF TEST: Soil Substrate Required";
                        animal.BillboardLabel.Modulate = new Color(0.95f, 0.3f, 0.3f);
                    }
                    else if (animal.ActiveBurrow.Phase == UBendBurrowPhase.OccupyingAirPocket)
                    {
                        // Safely settled in the elevated, vaulted 2x2 living chamber with unvented solid roof!
                        animal.KinematicBody.Position = animal.ActiveBurrow.AirPocketDomePos;
                        animal.Position = animal.KinematicBody.Position;
                        animal.Velocity = SVector3.Zero;
                        animal.KinematicBody.Velocity = SVector3.Zero;
                        animal.VisualRoot.Position = new Vector3(animal.Position.X, animal.Position.Y, animal.Position.Z);
                        animal.BillboardLabel.Text = $"{animal.Name}\n[SAFE IN VAULTED LIVING CHAMBER]\nTrapped Air Seal Intact (Pascal Siphon)";
                        animal.BillboardLabel.Modulate = new Color(0.2f, 0.95f, 0.4f);
                        continue;
                    }
                }
            }

            // Evaluate dynamic sensory hazard gradient with wall-climbing capability
            bool isInAir = animal.CanBurrow && animal.ActiveBurrow.Phase == UBendBurrowPhase.OccupyingAirPocket;
            var sensor = CreatureHazardSensor.EvaluateHazard(
                animal.Position,
                _disasterEngine,
                _voxelWorld,
                canClimbWalls: animal.CanClimbWalls,
                canBurrow: animal.CanBurrow,
                isInAirPocket: isInAir
            );
            animal.LastSensor = sensor;

            // Apply Anti-Den Evacuation Kinematics
            var vel = animal.Velocity;
            var state = animal.State;
            AntiDenDisasterBehavior.StepEvacuationKinematics(in sensor, ref vel, ref state, animal.MoveSpeed);
            animal.Velocity = vel;
            animal.State = state;

            // Authoritative Swept Kinematics (Mandatory AabbVoxelCollider Invariant)
            var inputIntent = new KinematicInput(
                moveDirection: new System.Numerics.Vector2(vel.X, vel.Z),
                jump: false, // Swept kinematics automatically steps up 1m ledges
                dive: false,
                moveSpeed: animal.MoveSpeed,
                jumpVelocity: 4.5f,
                gravity: 18.0f // TRUE UNBREAKABLE GRAVITY ALWAYS ACTIVE
            );
            AabbVoxelCollider.Step(_voxelWorld, ref animal.KinematicBody, in inputIntent);

            // Controlled vertical wall climbing: only while touching wall and below spire crest (Y < 27.0m)
            if (sensor.IsClimbingWall && vel.Y > 0.1f && animal.KinematicBody.Position.Y < 27.0f)
            {
                animal.KinematicBody.Velocity.Y = Math.Clamp(vel.Y, 0.0f, 3.2f);
                animal.KinematicBody.Position.Y += animal.KinematicBody.Velocity.Y * (1.0f / 60.0f);
            }
            else if (animal.KinematicBody.Position.Y >= 27.0f)
            {
                // Reached spire crest / natural arch: zero upward velocity so animal lands firmly on top
                if (animal.KinematicBody.Velocity.Y > 0.0f)
                {
                    animal.KinematicBody.Velocity.Y = 0.0f;
                }
            }

            animal.Position = animal.KinematicBody.Position;
            animal.Velocity = animal.KinematicBody.Velocity;

            // Sync visual Godot node
            animal.VisualRoot.Position = new Vector3(animal.Position.X, animal.Position.Y, animal.Position.Z);

            // Animate 4 articulated legs & body orientation
            float currentSpeed = new Vector2(animal.Velocity.X, animal.Velocity.Z).Length();
            if (sensor.IsClimbingWall) currentSpeed = MathF.Abs(animal.Velocity.Y);

            animal.WalkPhase += delta * currentSpeed * 4.2f;

            if (sensor.IsClimbingWall)
            {
                // Pitch body upward along vertical wall face ($75^\circ$)
                animal.BodyNode.RotationDegrees = new Vector3(-75.0f, 0, 0);
            }
            else
            {
                // Align yaw with horizontal travel direction
                if (animal.Velocity.X * animal.Velocity.X + animal.Velocity.Z * animal.Velocity.Z > 0.04f)
                {
                    float targetYaw = Mathf.Atan2(animal.Velocity.X, animal.Velocity.Z);
                    animal.BodyNode.Rotation = new Vector3(0, targetYaw, 0);
                }
                else
                {
                    animal.BodyNode.RotationDegrees = Vector3.Zero;
                }
            }

            // Animate each of the 4 articulated legs
            for (int l = 0; l < animal.Legs.Count; l++)
            {
                animal.Legs[l].Animate(animal.WalkPhase, currentSpeed, sensor.IsClimbingWall, Vector3.Up);
            }

            // Tail sway
            animal.TailMesh.RotationDegrees = new Vector3(
                0,
                Mathf.Sin(animal.WalkPhase * 0.7f) * 18.0f,
                0
            );

            // Update billboard badge
            if (sensor.IsInSafeZone || sensor.HazardUrgency <= 0.05f)
            {
                animal.BillboardLabel.Text = $"{animal.Name}\n[SAFE ON HIGH SUMMIT]";
                animal.BillboardLabel.Modulate = new Color(0.3f, 0.95f, 0.4f);
            }
            else if (sensor.IsClimbingWall)
            {
                animal.BillboardLabel.Text = $"{animal.Name}\n[🧗 CLIMBING VERTICAL SPIRE FACE (+Y: {animal.Position.Y:F1}m)]\nUrgency: {sensor.HazardUrgency * 100:F0}%";
                animal.BillboardLabel.Modulate = new Color(0.15f, 0.95f, 1.0f);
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

        // Only show placement preview wireframe when holding right-click to place or actively building
        if (_autoCaptureMode || !Input.IsMouseButtonPressed(MouseButton.Right))
        {
            _placementPreviewBox.Visible = false;
            return;
        }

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
        string envName = _currentEnvironmentIndex == 0 ? "Twin Spire Canyon Chasm" : "Stepped Quarry Terraces";
        string pauseStr = _isSimulationPaused ? " | ⏸️ [PAUSED - Press P to Run]" : "";
        string disasterStatus = _disasterEngine.ActiveDisaster switch
        {
            EmergentDisasterType.FlashFlood => $"🌊 FLASH FLOOD ACTIVE | Water Y: {_disasterEngine.FloodWaterLevelY:F2}m (Peak: {PeakFloodWaterLevelY:F1}m){pauseStr}",
            EmergentDisasterType.SeismicTremor => $"🌋 SEISMIC TREMOR ACTIVE | Tremor Amp: {_disasterEngine.TremorAmplitude:F2}g (Overhang Risk){pauseStr}",
            _ => $"☀️ CLEAR / AMBIENT | Env: {envName}{pauseStr} (Press [F] Flood, [T] Tremor, [P] Pause)"
        };
        _statusBanner.Text = disasterStatus;

        string tele = $"Discrete Tick: {_tickCount} | Seed: {WorldSeed} | Env: {envName}\n";
        for (int i = 0; i < _animals.Count; i++)
        {
            var a = _animals[i];
            string safeStr = a.LastSensor.IsInSafeZone ? "SAFE" : (a.LastSensor.IsClimbingWall ? "🧗 CLIMBING WALL" : "EVACUATING");
            tele += $"• {a.Name} [{a.Role}]: Pos=({a.Position.X:F1}, {a.Position.Y:F1}, {a.Position.Z:F1}) | {safeStr} | Urgency={a.LastSensor.HazardUrgency * 100:F0}%\n";
        }
        tele += $"\nHotbar: {_palette[_paletteIndex].name} | Controls: [F] Flood, [T] Tremor, [P] Pause, [E] Env Switch, [R] Reset, [TAB] Scene";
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
                case Key.P:
                    _isSimulationPaused = !_isSimulationPaused;
                    GD.Print($"[NaturalHazardProvingGround] Simulation pause toggled: {_isSimulationPaused}");
                    break;
                case Key.E:
                    ToggleEnvironment();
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
        GD.Print("[NaturalHazardProvingGround] Triggering emergent Mountain Lake Dam Breach & Flood!");
        _disasterEngine.TriggerDisaster(
            EmergentDisasterType.FlashFlood,
            intensity: 0.95f,
            durationSeconds: 60.0f,
            currentTick: _tickCount,
            baselineWaterY: BaselineWaterLevelY,
            peakWaterY: PeakFloodWaterLevelY);

        BreachDamWall();
    }

    public void BreachDamWall()
    {
        _isDamBreached = true;
        // Rupture the central sandstone dam wall at Z = -10, X = -2..2, Y = 10..18
        for (int x = -2; x <= 2; x++)
        {
            for (int y = GorgeBaseY + 2; y <= GorgeBaseY + 10; y++)
            {
                _voxelWorld.SetVoxel(x, y, -10, CoreVoxel.Air);
            }
        }
        RemeshAll();
        GD.Print("[NaturalHazardProvingGround] DAM BREACHED! Elevated mountain reservoir releasing water into canyon flume!");
    }

    public void TriggerSeismicTremor()
    {
        GD.Print("[NaturalHazardProvingGround] Triggering emergent Seismic Tremor disaster!");
        _disasterEngine.TriggerDisaster(
            EmergentDisasterType.SeismicTremor,
            intensity: 0.92f,
            durationSeconds: 35.0f,
            currentTick: _tickCount);
    }

    public void ToggleEnvironment()
    {
        _currentEnvironmentIndex = (_currentEnvironmentIndex + 1) % 2;
        GD.Print($"[NaturalHazardProvingGround] Toggling environment to index {_currentEnvironmentIndex}!");
        ResetScenario();
        GenerateActiveEnvironment();
    }

    public void ResetScenario()
    {
        GD.Print("[NaturalHazardProvingGround] Resetting scenario & wildlife positions.");
        _disasterEngine = new NaturalDisasterEngine();
        _isDamBreached = false;
        GenerateActiveEnvironment();

        // Reset animal positions, velocities & leg gait
        for (int i = 0; i < _animals.Count; i++)
        {
            var a = _animals[i];
            a.Position = a.InitialPosition;
            a.Velocity = SVector3.Zero;
            a.KinematicBody = new KinematicBodyState(feetPosition: a.InitialPosition, halfExtents: new SVector3(0.40f, 0.35f, 0.40f));
            a.State = RealizedBehaviorState.Idle;
            a.LastSensor = CreatureHazardSensorState.Safe;
            a.ActiveBurrow = InvertedUBendBurrow.None;
            a.WalkPhase = 0.0f;
            a.VisualRoot.Position = new Vector3(a.Position.X, a.Position.Y, a.Position.Z);
            a.BodyNode.RotationDegrees = Vector3.Zero;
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

                // If user pickaxe ruptures the sandstone retaining dam at Z = -10
                if (mz == -10 && Math.Abs(mx) <= 4 && my >= GorgeBaseY + 2 && my <= GorgeBaseY + 18)
                {
                    _isDamBreached = true;
                    if (!_disasterEngine.IsActive)
                    {
                        TriggerFlashFlood();
                    }
                    GD.Print("[NaturalHazardProvingGround] DAM BREACHED BY PICKAXE! Water cascading down flume!");
                }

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
            // Mid-flood: lizards scaling sheer vertical basalt spires with articulated legs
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
            GD.Print("[NaturalHazardProvingGround] Multi-stage proof harvest complete. Exiting cleanly.");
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
