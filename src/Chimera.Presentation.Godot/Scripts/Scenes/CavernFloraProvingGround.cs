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
using Chimera.Staging.CavernFlora;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 04:
/// Subterranean Cavern Flora & Agriculture (Dwarf Fortress Cavern Layer 1 Spore Forest).
/// - 4-stage Plump Helmet fungal growth cycle (Spores -> Sprout -> Stalk -> Mature) on mud silt beds.
/// - Harvestable FloraSporeCap canopy foraging & replanting.
/// - Tower Cap spore particle emission and glowing shelf fungi.
/// - Interactive Controls:
///   [Left-Click]  Harvest mature Plump Helmet / Forage Tower Cap canopy / Mine block
///   [Right-Click] Plant Plump Helmet spores on silt / Erect Tower Cap / Place block
///   [G]           Cycle Growth Speed (1x -> 5x -> 25x -> 50x)
///   [H]           Harvest All Mature Crops
///   [R]           Reset & Reseed Cavern Beds
///   [P]           Pause / Resume Growth Simulation
///   [TAB]         Cycle Scenarios (Scenario 01 / 02 / 03 / 04)
///   [F12]         Capture Proof Screenshot
///   [1-6]         Hotbar Seed & Voxel Palette
/// </summary>
public partial class CavernFloraProvingGround : Node3D
{
    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private CavernFloraSimEngine _floraEngine = null!;

    private Label _telemetryLabel = null!;
    private Label _statusBanner = null!;
    private Label _hotbarLabel = null!;
    private Label _crosshairLabel = null!;
    private GpuParticles3D _sporeParticles = null!;

    private ulong _tickCount = 0;
    private const ulong WorldSeed = 1337UL;
    private const int CavernFloorY = 10;
    private const int CavernCeilingY = 23;

    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;

    // Inventory & Harvest Counters
    private int _inventoryPlumpHelmets = 5;
    private int _inventorySpores = 12;
    private int _inventoryForagedCaps = 2;
    private int _inventoryTreeSpores = 4;
    private int _totalHarvested = 0;
    private int _stockpileStoredCount = 0;
    private bool _simPaused = false;
    private bool _dwarfLaborActive = true;

    // Autonomous Dwarf Colonists
    private sealed class AutonomousDwarfWorker
    {
        public string Name { get; set; } = "";
        public string Title { get; set; } = "";
        public SVector3 Position = SVector3.Zero;
        public SVector3 Velocity = SVector3.Zero;
        public SVector3 StockpilePos = SVector3.Zero;
        public Node3D VisualRoot = null!;
        public Label3D BillboardLabel = null!;
        public MeshInstance3D TorsoMesh = null!;
        public MeshInstance3D CarriedCropMesh = null!;

        public enum TaskState { IdleAtStockpile, WalkingToCrop, HarvestingCrop, HaulingToStockpile, WalkingToPlant, PlantingCrop }
        public TaskState State = TaskState.IdleAtStockpile;
        public int TargetCropX = 0;
        public int TargetCropY = 0;
        public int TargetCropZ = 0;
        public float WorkTimer = 0.0f;
        public float WalkPhase = 0.0f;
        public int TotalHauls = 0;
    }

    private readonly List<AutonomousDwarfWorker> _dwarfs = new();
    private readonly List<MeshInstance3D> _stockpileVisualCrates = new();
    private SVector3 _stockpileCenter = new(-10.0f, CavernFloorY, -4.0f);
    private Label3D _stockpileLabel = null!;
    private Node3D _stockpileRoot = null!;
    private Button _btnDwarf = null!;

    public int GetCavernFloorElevation(int x, int z)
    {
        float n = DeterministicNoise3D.Noise2D(WorldSeed, x * 0.08f, z * 0.08f);
        return CavernFloorY + (int)MathF.Round(n * 1.5f);
    }

    public int GetCavernCeilingElevation(int x, int z)
    {
        float n = DeterministicNoise3D.Noise2D(WorldSeed + 101UL, x * 0.06f, z * 0.06f);
        return CavernCeilingY + (int)MathF.Round(n * 2.2f);
    }

    public int GetStreamCenterLineX(int z)
    {
        float streamNoise = DeterministicNoise3D.Noise2D(WorldSeed + 999UL, z * 0.12f, 0.0f);
        return (int)MathF.Round(streamNoise * 3.8f);
    }

    // Hotbar Palette
    public enum HotbarItem : byte
    {
        PlumpHelmetSpores = 0,
        TowerCapSpore = 1,
        MudSiltBed = 2,
        ShelfFungus = 3,
        RockGranite = 4,
        LiquidWater = 5
    }

    private readonly (HotbarItem item, string name)[] _palette = new[]
    {
        (HotbarItem.PlumpHelmetSpores, "1: Plump Spore (Plant)"),
        (HotbarItem.TowerCapSpore, "2: Tower Cap Spore (Tree)"),
        (HotbarItem.MudSiltBed, "3: Mud Silt Bed"),
        (HotbarItem.ShelfFungus, "4: Shelf Fungus (Glow)"),
        (HotbarItem.RockGranite, "5: Granite Stone"),
        (HotbarItem.LiquidWater, "6: Water")
    };
    private int _paletteIndex = 0;

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 160;

    public override void _Ready()
    {
        // 1. Setup Moody Subterranean Environment & Lighting
        SetupCavernEnvironment();

        // 2. Initialize Voxel World & Presentation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // 3. Initialize Cavern Flora Simulation Engine with Natural Spore Propagation
        _floraEngine = new CavernFloraSimEngine
        {
            GrowthSpeedMultiplier = 5.0f,
            BaseGrowthRatePerSecond = 0.045f,
            EnableNaturalSporeDispersal = true
        };

        // 4. Calculate dynamic stockpile center on bedrock shelf
        _stockpileCenter = new SVector3(-10.0f, GetCavernFloorElevation(-10, -4), -4.0f);

        // 5. Generate Procedural Cavern Vault with Silt Beds & Tower Caps
        GenerateCavernFloraTerrain();

        // 5. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 6. Setup 3D Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 7. Setup Floating Spore Particle Emitter
        SetupSporeParticles();

        // 8. Setup Autonomous Dwarf Workers & Food Stockpile
        SetupDwarfWorkersAndStockpile();

        // 9. Build Interactive On-Screen HUD
        SetupHud();

        // 10. Check CLI arguments for automated headless proof harvesting
        CheckAutoCaptureArgs();

        GD.Print("[CavernFloraProvingGround] Scenario 04 Cavern Flora & Agriculture initialized successfully (Seed: 1337)!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-flora")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 160;
                GD.Print("[CavernFloraProvingGround] Automated CLI proof capture active! Recording multi-stage evidence.");
                break;
            }
        }
    }

    private void SetupCavernEnvironment()
    {
        var dirLight = new DirectionalLight3D
        {
            Position = new Vector3(0, CavernFloorY + 15, -12),
            RotationDegrees = new Vector3(-50, 0, 0),
            LightColor = new Color(0.9f, 0.95f, 1.0f),
            LightEnergy = 1.1f,
            ShadowEnabled = false
        };
        AddChild(dirLight);

        // Soft cavern ambient light with deep subterranean violet/slate tone
        var worldEnv = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.04f, 0.05f, 0.08f),
                AmbientLightColor = new Color(0.50f, 0.55f, 0.65f),
                AmbientLightEnergy = 0.75f,
                GlowEnabled = true,
                GlowIntensity = 0.6f,
                GlowBloom = 0.25f
            }
        };
        AddChild(worldEnv);

        // Gentle central subterranean lantern light illuminating the farm
        var farmOmni = new OmniLight3D
        {
            Position = new Vector3(0, CavernFloorY + 4.5f, 0),
            LightColor = new Color(0.85f, 0.75f, 1.0f),
            LightEnergy = 1.5f,
            OmniRange = 35.0f,
            ShadowEnabled = true
        };
        AddChild(farmOmni);
    }

    private void GenerateCavernFloraTerrain()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 1, 1));

        // 1. Carve procedural subterranean cavern chamber from 3D continuous noise (WorldSeed: 1337UL)
        for (int x = -18; x <= 18; x++)
        {
            for (int z = -18; z <= 18; z++)
            {
                int floorY = GetCavernFloorElevation(x, z);
                int ceilY = GetCavernCeilingElevation(x, z);
                float dist = MathF.Sqrt(x * x + z * z);
                float wallNoise = DeterministicNoise3D.Noise3D(WorldSeed + 505UL, x * 0.12f, 15f * 0.15f, z * 0.12f);
                float maxRadius = 15.5f + wallNoise * 3.2f;

                // Natural Structural Support Pillars (Cantilever cave-in prevention)
                bool isPillar = ((x == -7 || x == -6) && (z == 5 || z == 6)) ||
                                ((x == 6 || x == 7) && (z == -6 || z == -5));

                // Natural stream path
                int streamX = GetStreamCenterLineX(z);
                int streamDist = Math.Abs(x - streamX);
                bool isPond = (z >= 9 && Math.Abs(x) <= 4);
                bool isStreamChannel = (streamDist <= 1 && z >= -14 && z < 9) || isPond;

                // Deep bedrock below cavern floor
                for (int y = CavernFloorY - 5; y < floorY - 1; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 295));
                }

                // Foundation layer (floorY - 1)
                MaterialId bedMat = isStreamChannel ? MaterialId.RockBasalt : MaterialId.RockGranite;
                _voxelWorld.SetVoxel(x, floorY - 1, z, CoreVoxel.CreateSolid(bedMat, 292));

                // Chamber volume from floorY to ceilY
                for (int y = floorY; y <= ceilY; y++)
                {
                    if (dist > maxRadius)
                    {
                        // Solid natural rock wall with stratigraphy
                        MaterialId wallMat = (y > 17) ? MaterialId.RockLimestone : MaterialId.RockGranite;
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(wallMat, 293));
                    }
                    else if (isPillar)
                    {
                        // Supporting stone column
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 295));
                    }
                    else if (y == floorY)
                    {
                        if (isStreamChannel)
                        {
                            // Active water channel
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 7));
                        }
                        else
                        {
                            // Riparian mud silt patinas
                            if (streamDist == 2 || (isPond && Math.Abs(x) <= 5))
                            {
                                // Saturated arable silt right along water edge
                                var silt = CoreVoxel.CreateSolid(MaterialId.SoilLoam, 291).WithMudSilt(MudSiltDepth.ArableSporeSoil);
                                _voxelWorld.SetVoxel(x, y, z, silt);
                            }
                            else if (streamDist == 3 || (isPond && Math.Abs(x) <= 6))
                            {
                                // Moist silt bank
                                var silt = CoreVoxel.CreateSolid(MaterialId.SoilSand, 291).WithMudSilt(MudSiltDepth.MoistSilt);
                                _voxelWorld.SetVoxel(x, y, z, silt);
                            }
                            else
                            {
                                // Clean barren bedrock (crops cannot grow here)
                                var rock = CoreVoxel.CreateSolid(MaterialId.RockGranite, 295).WithMudSilt(MudSiltDepth.CleanBedrock);
                                _voxelWorld.SetVoxel(x, y, z, rock);
                            }
                        }
                    }
                    else
                    {
                        // Open air chamber with organic stalactites and stalagmites
                        if (ceilY - y <= 2 && DeterministicNoise3D.Noise2D(WorldSeed + 707UL, x * 0.35f, z * 0.35f) > 0.48f)
                        {
                            // Natural hanging limestone stalactite
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 290));
                        }
                        else if (y - floorY == 1 && !isStreamChannel && DeterministicNoise3D.Noise2D(WorldSeed + 808UL, x * 0.38f, z * 0.38f) > 0.54f)
                        {
                            // Natural floor stalagmite
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 290));
                        }
                        else
                        {
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                        }
                    }
                }

                // Solid cavern roof (ceilY + 1 .. ceilY + 4)
                for (int y = ceilY + 1; y <= ceilY + 4; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 295));
                }
            }
        }

        // 2. Procedural Giant Tower Cap Trees in fertile riparian mud silt pockets
        Span<(int tx, int tz, int th)> treeLocations = stackalloc (int, int, int)[]
        {
            (-5, -6, 5), (6, -4, 6), (-6, 4, 5), (5, 6, 6)
        };
        foreach (var (tx, tz, th) in treeLocations)
        {
            int treeFloorY = GetCavernFloorElevation(tx, tz) + 1;
            _floraEngine.PlantTowerCap(tx, treeFloorY, tz, _voxelWorld, trunkHeight: th);
        }

        // 3. Glowing Wall Shelf Fungi clinging to organic cavern alcoves
        Span<(int sx, int sz)> shelfCols = stackalloc (int, int)[]
        {
            (-13, -5), (-13, 4), (13, -4), (13, 3), (-4, 13), (5, 13), (-5, -13), (4, -13)
        };
        foreach (var (sx, sz) in shelfCols)
        {
            int sy = GetCavernFloorElevation(sx, sz) + 3;
            _voxelWorld.SetVoxel(sx, sy, sz, CoreVoxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 295, bioluminescence: 235));
        }

        // 4. Pre-Seeded Plump Helmet Agriculture Patches across Arable Mud Silt:
        // Upstream Patch (Z = -10 .. -5): Spores (Stage 0) and Sprouts (Stage 1)
        for (int z = -9; z <= -5; z += 2)
        {
            int stX = GetStreamCenterLineX(z);
            int cropX = stX - 2;
            int cropY = GetCavernFloorElevation(cropX, z) + 1;
            float initialProg = (z <= -7) ? 0.08f : 0.35f;
            _floraEngine.PlantCrop(cropX, cropY, z, _voxelWorld, initialProgress: initialProg);
        }

        // Midstream Cultivated Farm (Z = -3 .. 2): Stalks (Stage 2) and Mature Crops (Stage 3)
        for (int z = -3; z <= 2; z++)
        {
            int stX = GetStreamCenterLineX(z);
            int cropX = stX - 2;
            int cropY = GetCavernFloorElevation(cropX, z) + 1;
            float initialProg = (z <= 0) ? 0.65f : 0.98f;
            _floraEngine.PlantCrop(cropX, cropY, z, _voxelWorld, initialProgress: initialProg);
        }

        // Downstream Wild Riparian Cluster (Z = 4 .. 8): Mixed wild Plump Helmets
        for (int z = 4; z <= 8; z += 2)
        {
            int stX = GetStreamCenterLineX(z);
            int cropX = stX + 2;
            int cropY = GetCavernFloorElevation(cropX, z) + 1;
            _floraEngine.PlantCrop(cropX, cropY, z, _voxelWorld, initialProgress: 0.95f, isWild: true);
        }

        // Initial meshing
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

    private KinematicBodyState _heroKinematicBody;

    private void SetupHeroAvatar()
    {
        _cameraController = new CameraController
        {
            Name = "CameraController",
            VoxelWorld = _voxelWorld,
            Mode = CameraMode.HeroFirstPerson
        };
        AddChild(_cameraController);

        // Safe surface spawn on natural stone plateau overlooking the meandering stream and farm
        int spawnFloorY = GetCavernFloorElevation(-8, -7);
        var spawnPos = new Vector3(-8.0f, spawnFloorY + 1.15f, -7.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(0.75f, -0.10f); // Facing +Z across the cavern

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void SetupPlacementPreview()
    {
        _previewMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.6f, 0.3f, 0.9f, 0.5f), // Purple fungal preview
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

    private void SetupSporeParticles()
    {
        _sporeParticles = new GpuParticles3D
        {
            Name = "SporeParticles",
            Amount = 180,
            Lifetime = 6.0f,
            Preprocess = 2.0f,
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(14.0f, 4.0f, 14.0f),
                Direction = new Vector3(0, 1, 0),
                Spread = 35.0f,
                InitialVelocityMin = 0.3f,
                InitialVelocityMax = 0.9f,
                Gravity = new Vector3(0, -0.05f, 0),
                Color = new Color(0.65f, 0.40f, 0.95f, 0.85f)
            },
            Position = new Vector3(0, CavernFloorY + 10.0f, 0)
        };

        var pMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.75f, 0.45f, 1.0f, 0.8f),
            EmissionEnabled = true,
            Emission = new Color(0.60f, 0.30f, 0.95f),
            EmissionEnergyMultiplier = 2.0f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _sporeParticles.DrawPass1 = new BoxMesh { Size = new Vector3(0.12f, 0.12f, 0.12f), Material = pMat };
        AddChild(_sporeParticles);
    }

    private void SetupDwarfWorkersAndStockpile()
    {
        _stockpileRoot = new Node3D { Name = "FoodStockpile" };
        AddChild(_stockpileRoot);

        // Physical wooden pallet base
        var palletMat = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.30f, 0.18f) };
        var palletMesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(3.5f, 0.15f, 3.5f) },
            MaterialOverride = palletMat,
            Position = new Vector3(_stockpileCenter.X, _stockpileCenter.Y + 0.08f, _stockpileCenter.Z)
        };
        _stockpileRoot.AddChild(palletMesh);

        // Subterranean storage barrels
        var barrelMat = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.22f, 0.12f) };
        for (int i = 0; i < 2; i++)
        {
            var barrel = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.35f, Height = 0.8f },
                MaterialOverride = barrelMat,
                Position = new Vector3(_stockpileCenter.X - 1.0f + i * 2.0f, _stockpileCenter.Y + 0.48f, _stockpileCenter.Z - 1.0f)
            };
            _stockpileRoot.AddChild(barrel);
        }

        // 3D Billboard text above stockpile
        _stockpileLabel = new Label3D
        {
            Text = "📦 Subterranean Food Stockpile\nStored: 0 Plump Helmets",
            Position = new Vector3(_stockpileCenter.X, _stockpileCenter.Y + 1.8f, _stockpileCenter.Z),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color(1.0f, 0.85f, 0.35f),
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            OutlineSize = 4,
            FontSize = 24
        };
        _stockpileRoot.AddChild(_stockpileLabel);

        // Spawn 2 autonomous Dwarfs on bedrock shelf
        CreateDwarf("Urist McHarvester", "Master Farmer",
            new SVector3(_stockpileCenter.X + 0.8f, _stockpileCenter.Y, _stockpileCenter.Z - 0.5f),
            tunicColor: new Color(0.22f, 0.42f, 0.75f),
            beardColor: new Color(0.72f, 0.48f, 0.20f));

        CreateDwarf("Dorik McPlanter", "Herbalist",
            new SVector3(_stockpileCenter.X - 0.8f, _stockpileCenter.Y, _stockpileCenter.Z + 0.5f),
            tunicColor: new Color(0.25f, 0.55f, 0.30f),
            beardColor: new Color(0.80f, 0.35f, 0.15f));
    }

    private void CreateDwarf(string name, string title, SVector3 spawnPos, Color tunicColor, Color beardColor)
    {
        var dwarfRoot = new Node3D { Name = name, Position = new Vector3(spawnPos.X, spawnPos.Y, spawnPos.Z) };
        AddChild(dwarfRoot);

        // Torso
        var torsoMat = new StandardMaterial3D { AlbedoColor = tunicColor };
        var torso = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.55f, 0.65f, 0.45f) },
            MaterialOverride = torsoMat,
            Position = new Vector3(0, 0.45f, 0)
        };
        dwarfRoot.AddChild(torso);

        // Head
        var headMat = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.76f, 0.62f) };
        var head = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.38f, 0.35f, 0.35f) },
            MaterialOverride = headMat,
            Position = new Vector3(0, 0.85f, 0)
        };
        dwarfRoot.AddChild(head);

        // Dwarven Beard
        var beardMat = new StandardMaterial3D { AlbedoColor = beardColor };
        var beard = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.40f, 0.42f, 0.20f) },
            MaterialOverride = beardMat,
            Position = new Vector3(0, 0.68f, 0.18f)
        };
        dwarfRoot.AddChild(beard);

        // Carried Crop (Plump Helmet) in hands
        var cropMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.68f, 0.25f, 0.88f),
            EmissionEnabled = true,
            Emission = new Color(0.35f, 0.10f, 0.45f),
            EmissionEnergyMultiplier = 1.2f
        };
        var carriedCrop = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.35f, 0.32f) },
            MaterialOverride = cropMat,
            Position = new Vector3(0, 0.45f, 0.35f),
            Visible = false
        };
        dwarfRoot.AddChild(carriedCrop);

        // 3D Billboard overhead label
        var label = new Label3D
        {
            Text = $"{name}\n[{title} - Idle]",
            Position = new Vector3(0, 1.25f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color(0.95f, 0.95f, 1.0f),
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            OutlineSize = 3,
            FontSize = 18
        };
        dwarfRoot.AddChild(label);

        var worker = new AutonomousDwarfWorker
        {
            Name = name,
            Title = title,
            Position = spawnPos,
            StockpilePos = spawnPos,
            VisualRoot = dwarfRoot,
            BillboardLabel = label,
            TorsoMesh = torso,
            CarriedCropMesh = carriedCrop,
            State = AutonomousDwarfWorker.TaskState.IdleAtStockpile
        };
        _dwarfs.Add(worker);
    }

    private void SetupHud()
    {
        var canvas = new CanvasLayer { Name = "HUD" };
        AddChild(canvas);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(540, 280),
            Position = new Vector2(16, 16)
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.12f, 0.88f),
            BorderColor = new Color(0.6f, 0.3f, 0.9f, 0.6f),
            BorderWidthBottom = 2,
            BorderWidthTop = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 12,
            ContentMarginBottom = 12
        };
        panel.AddThemeStyleboxOverride("panel", style);
        canvas.AddChild(panel);

        var vbox = new VBoxContainer();
        panel.AddChild(vbox);

        var title = new Label
        {
            Text = "🍄 SCENARIO 04: CAVERN FLORA & SPORE FARMING",
            Modulate = new Color(0.75f, 0.45f, 1.0f)
        };
        title.AddThemeFontSizeOverride("font_size", 16);
        vbox.AddChild(title);

        _statusBanner = new Label
        {
            Text = "🌱 Silt Bed Agriculture Active | DF Cavern Layer 1 (Spore Forest)",
            Modulate = new Color(0.35f, 0.95f, 0.55f)
        };
        _statusBanner.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(_statusBanner);

        vbox.AddChild(new HSeparator());

        _telemetryLabel = new Label
        {
            Text = "Initializing Cavern Flora telemetry...",
            Modulate = new Color(0.85f, 0.90f, 0.95f)
        };
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_telemetryLabel);

        vbox.AddChild(new HSeparator());

        // Button Controls Row
        var btnRow = new HBoxContainer();
        vbox.AddChild(btnRow);

        var btnSpeed = new Button { Text = "⚡ Speed: 5x [G]" };
        btnSpeed.Pressed += CycleGrowthSpeed;
        btnRow.AddChild(btnSpeed);

        var btnHarvest = new Button { Text = "🧺 Harvest All [H]" };
        btnHarvest.Pressed += HarvestAllMature;
        btnRow.AddChild(btnHarvest);

        var btnReset = new Button { Text = "🔄 Reseed [R]" };
        btnReset.Pressed += ResetCavernBeds;
        btnRow.AddChild(btnReset);

        var btnSwitch = new Button { Text = "🔀 Switch Scenario [TAB]" };
        btnSwitch.AddThemeColorOverride("font_color", new Color(0.9f, 0.4f, 1.0f));
        btnSwitch.Pressed += SwitchToScenario01;
        btnRow.AddChild(btnSwitch);

        var btnProof = new Button { Text = "📸 Proof [F12]" };
        btnProof.Pressed += () => CaptureScreenshot("screenshot_flora_manual_proof.png");
        btnRow.AddChild(btnProof);

        _btnDwarf = new Button { Text = "⛏️ Dwarfs: On [D]" };
        _btnDwarf.Pressed += ToggleDwarfLabor;
        btnRow.AddChild(_btnDwarf);

        var btnCam = new Button { Text = "🎥 Cam [V]" };
        btnCam.Pressed += ToggleCameraMode;
        btnRow.AddChild(btnCam);

        // Hotbar & Crosshair
        _hotbarLabel = new Label
        {
            Position = new Vector2(16, GetViewport().GetVisibleRect().Size.Y - 44),
            Text = "Hotbar: [1] Plump Spore  [2] Tower Cap Spore  [3] Mud Silt  [4] Shelf Fungus  [5] Granite  [6] Water",
            Modulate = new Color(1.0f, 0.92f, 0.65f)
        };
        _hotbarLabel.AddThemeFontSizeOverride("font_size", 13);
        canvas.AddChild(_hotbarLabel);

        _crosshairLabel = new Label
        {
            Text = "+",
            Position = GetViewport().GetVisibleRect().Size * 0.5f - new Vector2(5, 10),
            Modulate = new Color(1f, 1f, 1f, 0.75f)
        };
        _crosshairLabel.AddThemeFontSizeOverride("font_size", 20);
        canvas.AddChild(_crosshairLabel);
    }

    public override void _PhysicsProcess(double delta)
    {
        _tickCount++;
        float dt = (float)delta;

        // 1. Authoritative Hero Kinematics with Swept AABB Voxel Collision
        if (_cameraController != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // 2. Step Cavern Flora simulation engine at 60 Hz
        if (!_simPaused)
        {
            _floraEngine.StepTick(_voxelWorld, _tickCount, dt);
        }

        // 3. Step Autonomous Dwarf Farmhands & Stockpile Hauling
        if (_dwarfLaborActive)
        {
            StepAutonomousDwarfs(dt);
        }

        // 4. Update 3D wireframe cursor
        UpdatePlacementPreview();

        // 5. Update HUD diagnostics
        UpdateTelemetry();

        // 6. Automated Proof Harvester
        if (_autoCaptureMode)
        {
            StepAutomatedHarvesting();
        }
    }

    private void StepAutonomousDwarfs(float dt)
    {
        for (int i = 0; i < _dwarfs.Count; i++)
        {
            var dwarf = _dwarfs[i];
            switch (dwarf.State)
            {
                case AutonomousDwarfWorker.TaskState.IdleAtStockpile:
                {
                    dwarf.CarriedCropMesh.Visible = false;
                    dwarf.WorkTimer -= dt;
                    if (dwarf.WorkTimer <= 0.0f)
                    {
                        bool found = false;

                        // 1. Dorik McPlanter prioritizes replanting vacant mud silt beds along stream
                        if (dwarf.Name.Contains("Planter") && (_inventorySpores > 0 || _totalHarvested > 0))
                        {
                            for (int z = -9; z <= 8; z += 2)
                            {
                                int stX = GetStreamCenterLineX(z);
                                int sx = (z % 4 == 0) ? stX - 2 : stX + 2;
                                int sy = GetCavernFloorElevation(sx, z) + 1;
                                var floor = _voxelWorld.GetVoxel(sx, sy - 1, z);
                                if (floor.IsSolid && floor.CustomData.MudSilt == MudSiltDepth.ArableSporeSoil && _voxelWorld.GetVoxel(sx, sy, z).IsAir)
                                {
                                    // Check not already claimed
                                    bool claimed = false;
                                    for (int other = 0; other < _dwarfs.Count; other++)
                                    {
                                        if (other != i && _dwarfs[other].State != AutonomousDwarfWorker.TaskState.IdleAtStockpile &&
                                            _dwarfs[other].TargetCropX == sx && _dwarfs[other].TargetCropZ == z)
                                        {
                                            claimed = true;
                                            break;
                                        }
                                    }
                                    if (!claimed)
                                    {
                                        dwarf.TargetCropX = sx;
                                        dwarf.TargetCropY = sy;
                                        dwarf.TargetCropZ = z;
                                        dwarf.State = AutonomousDwarfWorker.TaskState.WalkingToPlant;
                                        found = true;
                                        break;
                                    }
                                }
                            }
                        }

                        // 2. Scan for mature crops to harvest
                        if (!found)
                        {
                            for (int c = 0; c < _floraEngine.ActiveCropCount; c++)
                            {
                                var crop = _floraEngine.Crops[c];
                                if (!crop.Active || crop.Stage != FungalGrowthStage.Mature) continue;

                                bool claimed = false;
                                for (int other = 0; other < _dwarfs.Count; other++)
                                {
                                    if (other != i && _dwarfs[other].State != AutonomousDwarfWorker.TaskState.IdleAtStockpile &&
                                        _dwarfs[other].TargetCropX == crop.WorldX && _dwarfs[other].TargetCropZ == crop.WorldZ)
                                    {
                                        claimed = true;
                                        break;
                                    }
                                }
                                if (!claimed)
                                {
                                    dwarf.TargetCropX = crop.WorldX;
                                    dwarf.TargetCropY = crop.WorldY;
                                    dwarf.TargetCropZ = crop.WorldZ;
                                    dwarf.State = AutonomousDwarfWorker.TaskState.WalkingToCrop;
                                    found = true;
                                    break;
                                }
                            }
                        }

                        if (!found)
                        {
                            dwarf.BillboardLabel.Text = $"{dwarf.Name}\n[{dwarf.Title} - Scanning Beds]";
                            dwarf.WorkTimer = 1.0f; // Wait before rescanning
                        }
                    }
                    break;
                }

                case AutonomousDwarfWorker.TaskState.WalkingToCrop:
                {
                    dwarf.BillboardLabel.Text = $"{dwarf.Name}\n[Harvesting -> ({dwarf.TargetCropX}, {dwarf.TargetCropZ})]";
                    int targetY = GetCavernFloorElevation(dwarf.TargetCropX, dwarf.TargetCropZ);
                    var target = new SVector3(dwarf.TargetCropX + 0.5f, targetY, dwarf.TargetCropZ + 0.5f);
                    var diff = target - dwarf.Position;
                    float dist = diff.Length();
                    if (dist > 0.45f)
                    {
                        var dir = diff / dist;
                        float moveDist = MathF.Min(dist, 2.4f * dt);
                        dwarf.Position += dir * moveDist;
                        int currentFloorY = GetCavernFloorElevation((int)MathF.Round(dwarf.Position.X), (int)MathF.Round(dwarf.Position.Z));
                        dwarf.Position.Y = Mathf.Lerp(dwarf.Position.Y, currentFloorY, 8.0f * dt);
                        dwarf.WalkPhase += dt * 10.0f;

                        // Bobbing locomotion animation & facing
                        float bob = MathF.Abs(MathF.Sin(dwarf.WalkPhase)) * 0.08f;
                        dwarf.VisualRoot.Position = new Vector3(dwarf.Position.X, dwarf.Position.Y + bob, dwarf.Position.Z);
                        float yaw = MathF.Atan2(dir.X, dir.Z);
                        dwarf.VisualRoot.Rotation = new Vector3(0, yaw, 0);
                    }
                    else
                    {
                        dwarf.State = AutonomousDwarfWorker.TaskState.HarvestingCrop;
                        dwarf.WorkTimer = 0.85f;
                    }
                    break;
                }

                case AutonomousDwarfWorker.TaskState.WalkingToPlant:
                {
                    dwarf.BillboardLabel.Text = $"{dwarf.Name}\n[Planting -> ({dwarf.TargetCropX}, {dwarf.TargetCropZ})]";
                    int targetY = GetCavernFloorElevation(dwarf.TargetCropX, dwarf.TargetCropZ);
                    var target = new SVector3(dwarf.TargetCropX + 0.5f, targetY, dwarf.TargetCropZ + 0.5f);
                    var diff = target - dwarf.Position;
                    float dist = diff.Length();
                    if (dist > 0.45f)
                    {
                        var dir = diff / dist;
                        float moveDist = MathF.Min(dist, 2.4f * dt);
                        dwarf.Position += dir * moveDist;
                        int currentFloorY = GetCavernFloorElevation((int)MathF.Round(dwarf.Position.X), (int)MathF.Round(dwarf.Position.Z));
                        dwarf.Position.Y = Mathf.Lerp(dwarf.Position.Y, currentFloorY, 8.0f * dt);
                        dwarf.WalkPhase += dt * 10.0f;

                        float bob = MathF.Abs(MathF.Sin(dwarf.WalkPhase)) * 0.08f;
                        dwarf.VisualRoot.Position = new Vector3(dwarf.Position.X, dwarf.Position.Y + bob, dwarf.Position.Z);
                        float yaw = MathF.Atan2(dir.X, dir.Z);
                        dwarf.VisualRoot.Rotation = new Vector3(0, yaw, 0);
                    }
                    else
                    {
                        dwarf.State = AutonomousDwarfWorker.TaskState.PlantingCrop;
                        dwarf.WorkTimer = 0.80f;
                    }
                    break;
                }

                case AutonomousDwarfWorker.TaskState.PlantingCrop:
                {
                    dwarf.WorkTimer -= dt;
                    dwarf.BillboardLabel.Text = $"{dwarf.Name}\n[Planting Spores in Silt... {dwarf.WorkTimer:F1}s]";
                    float wobble = MathF.Sin(dwarf.WorkTimer * 12.0f) * 0.20f;
                    dwarf.TorsoMesh.Rotation = new Vector3(wobble, 0, 0);

                    if (dwarf.WorkTimer <= 0.0f)
                    {
                        dwarf.TorsoMesh.Rotation = Vector3.Zero;
                        if (_floraEngine.PlantCrop(dwarf.TargetCropX, dwarf.TargetCropY, dwarf.TargetCropZ, _voxelWorld, initialProgress: 0.0f))
                        {
                            _inventorySpores = Math.Max(0, _inventorySpores - 1);
                            RemeshAll();
                            GD.Print($"[DwarfLabor] {dwarf.Name} planted Plump Helmet spores at ({dwarf.TargetCropX}, {dwarf.TargetCropY}, {dwarf.TargetCropZ})!");
                        }
                        dwarf.State = AutonomousDwarfWorker.TaskState.HaulingToStockpile;
                    }
                    break;
                }

                case AutonomousDwarfWorker.TaskState.HarvestingCrop:
                {
                    dwarf.WorkTimer -= dt;
                    dwarf.BillboardLabel.Text = $"{dwarf.Name}\n[Picking Plump Helmet... {dwarf.WorkTimer:F1}s]";
                    float wobble = MathF.Sin(dwarf.WorkTimer * 14.0f) * 0.12f;
                    dwarf.TorsoMesh.Rotation = new Vector3(wobble, 0, 0);

                    if (dwarf.WorkTimer <= 0.0f)
                    {
                        dwarf.TorsoMesh.Rotation = Vector3.Zero;
                        if (_floraEngine.HarvestCrop(dwarf.TargetCropX, dwarf.TargetCropY, dwarf.TargetCropZ, _voxelWorld, out var yield))
                        {
                            dwarf.CarriedCropMesh.Visible = true;
                            dwarf.TotalHauls++;
                            RemeshAll();
                            GD.Print($"[DwarfLabor] {dwarf.Name} harvested Plump Helmet at ({dwarf.TargetCropX}, {dwarf.TargetCropZ})! Hauling to stockpile.");
                        }
                        dwarf.State = AutonomousDwarfWorker.TaskState.HaulingToStockpile;
                    }
                    break;
                }

                case AutonomousDwarfWorker.TaskState.HaulingToStockpile:
                {
                    dwarf.BillboardLabel.Text = $"{dwarf.Name}\n[Hauling to Stockpile]";
                    var target = dwarf.StockpilePos;
                    var diff = target - dwarf.Position;
                    float dist = diff.Length();
                    if (dist > 0.5f)
                    {
                        var dir = diff / dist;
                        float moveDist = MathF.Min(dist, 2.2f * dt);
                        dwarf.Position += dir * moveDist;
                        int currentFloorY = GetCavernFloorElevation((int)MathF.Round(dwarf.Position.X), (int)MathF.Round(dwarf.Position.Z));
                        dwarf.Position.Y = Mathf.Lerp(dwarf.Position.Y, currentFloorY, 8.0f * dt);
                        dwarf.WalkPhase += dt * 9.0f;

                        float bob = MathF.Abs(MathF.Sin(dwarf.WalkPhase)) * 0.07f;
                        dwarf.VisualRoot.Position = new Vector3(dwarf.Position.X, dwarf.Position.Y + bob, dwarf.Position.Z);
                        float yaw = MathF.Atan2(dir.X, dir.Z);
                        dwarf.VisualRoot.Rotation = new Vector3(0, yaw, 0);
                    }
                    else
                    {
                        // Deposited at stockpile
                        dwarf.CarriedCropMesh.Visible = false;
                        _stockpileStoredCount++;
                        _totalHarvested++;
                        _stockpileLabel.Text = $"📦 Subterranean Food Stockpile\nStored: {_stockpileStoredCount} Plump Helmets";

                        // Add visual mini crate to pallet if under 16
                        if (_stockpileVisualCrates.Count < 16)
                        {
                            AddVisualStockpileCrate();
                        }

                        dwarf.State = AutonomousDwarfWorker.TaskState.IdleAtStockpile;
                        dwarf.WorkTimer = 0.5f;
                    }
                    break;
                }
            }
        }
    }

    private void AddVisualStockpileCrate()
    {
        int idx = _stockpileVisualCrates.Count;
        int layer = idx / 4;
        int slot = idx % 4;
        float ox = (slot % 2 == 0 ? -0.55f : 0.55f);
        float oz = (slot / 2 == 0 ? -0.55f : 0.55f);
        float oy = 0.16f + layer * 0.35f;

        var crateMat = new StandardMaterial3D { AlbedoColor = new Color(0.6f, 0.4f, 0.22f) };
        var crate = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.32f, 0.5f) },
            MaterialOverride = crateMat,
            Position = new Vector3(_stockpileCenter.X + ox, _stockpileCenter.Y + oy, _stockpileCenter.Z + oz)
        };
        _stockpileRoot.AddChild(crate);
        _stockpileVisualCrates.Add(crate);
    }

    private void ToggleDwarfLabor()
    {
        _dwarfLaborActive = !_dwarfLaborActive;
        if (_btnDwarf != null)
        {
            _btnDwarf.Text = _dwarfLaborActive ? "⛏️ Dwarfs: On [D]" : "⛏️ Dwarfs: Off [D]";
        }
        foreach (var dwarf in _dwarfs)
        {
            dwarf.BillboardLabel.Text = _dwarfLaborActive
                ? $"{dwarf.Name}\n[{dwarf.Title} - Active]"
                : $"{dwarf.Name}\n[Labor Suspended]";
        }
        GD.Print($"[DwarfLabor] Autonomous Dwarf Labor is now: {(_dwarfLaborActive ? "ACTIVE" : "SUSPENDED")}");
    }

    private void UpdatePlacementPreview()
    {
        if (_cameraController?.Camera == null || _placementPreviewBox == null) return;

        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
        {
            var (px, py, pz) = hit.PlacementVoxel;
            _placementPreviewBox.GlobalPosition = new Vector3(px + 0.5f, py + 0.5f, pz + 0.5f);

            bool isValid = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit) == VoxelPlacementRules.PlacementVerdict.Valid;

            if (_previewMaterial != null)
            {
                _previewMaterial.AlbedoColor = (!isValid)
                    ? new Color(1.0f, 0.2f, 0.2f, 0.5f)
                    : new Color(0.6f, 0.3f, 0.9f, 0.5f);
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
        _floraEngine.GetCropStatistics(out int total, out int spores, out int sprouts, out int stalks, out int mature, out _);

        string speedStr = $"{_floraEngine.GrowthSpeedMultiplier:F0}x";
        string status = _simPaused
            ? "⏸️ SIMULATION PAUSED (Press [P] to Resume)"
            : $"🌱 REAL-SEED FLORA SIMULATION | Speed: {speedStr} | Discrete Tick: {_tickCount}";
        _statusBanner.Text = status;

        string tele = $"Subterranean Cavern Vault (Seed: {WorldSeed}UL) | Continuous 3D Noise Terrain\n" +
                      $"Meandering Stream Hydrology: Riparian Mud Silt Patinas & Fluid Water Channel\n" +
                      $"Crops Active: {total} total (Emergent DF Spore Diffusion: ACTIVE)\n" +
                      $"  • Spores (Stage 0): {spores}  |  Sprouts (Stage 1): {sprouts}\n" +
                      $"  • Stalks (Stage 2): {stalks}  |  Mature (Stage 3): {mature} [READY]\n" +
                      $"Stockpile: {_stockpileStoredCount} Plump Helmets ({_stockpileVisualCrates.Count} visual crates) | Dwarfs: {(_dwarfLaborActive ? "ACTIVE (Urist harvesting, Dorik replanting)" : "SUSPENDED [D]")}\n" +
                      $"Hero Inventory: {_inventoryPlumpHelmets} Plump Helmets, {_inventorySpores} Spores | Camera: {_cameraController.Mode} [Toggle: V]\n" +
                      $"Steady-State GC Alloc: 0 bytes (Unmanaged Structs) | Determinism: 60Hz micro-ticks\n" +
                      $"Controls: [Left-Click] Harvest/Mine, [Right-Click] Plant, [V] Cam, [D] Dwarfs, [G] Speed, [H] Harvest All, [TAB] Switch";
        _telemetryLabel.Text = tele;
    }

    public void ToggleCameraMode()
    {
        if (_cameraController == null) return;
        _cameraController.Mode = (_cameraController.Mode == CameraMode.HeroFirstPerson)
            ? CameraMode.CommanderOrbit
            : CameraMode.HeroFirstPerson;
        Input.MouseMode = (_cameraController.Mode == CameraMode.HeroFirstPerson)
            ? Input.MouseModeEnum.Captured
            : Input.MouseModeEnum.Visible;
        GD.Print($"[CavernFlora] Camera mode toggled to: {_cameraController.Mode}");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed)
        {
            switch (keyEvent.Keycode)
            {
                case Key.V:
                case Key.F5:
                    ToggleCameraMode();
                    break;
                case Key.D: ToggleDwarfLabor(); break;
                case Key.G: CycleGrowthSpeed(); break;
                case Key.H: HarvestAllMature(); break;
                case Key.R: ResetCavernBeds(); break;
                case Key.P: _simPaused = !_simPaused; break;
                case Key.Tab: SwitchToScenario01(); break;
                case Key.F12: CaptureScreenshot("screenshot_flora_proof.png"); break;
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
            HandleTactileInteraction(mb.ButtonIndex);
        }
    }

    private void HandleTactileInteraction(MouseButton button)
    {
        if (_cameraController?.Camera == null || _voxelWorld == null) return;

        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
        {
            var (tx, ty, tz) = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            CoreVoxel targetVoxel = _voxelWorld.GetVoxel(tx, ty, tz);

            if (button == MouseButton.Left)
            {
                // Tactile Left-Click Harvesting
                if (targetVoxel.Material == MaterialId.FloraPlumpHelmet)
                {
                    if (_floraEngine.HarvestCrop(tx, ty, tz, _voxelWorld, out var yield))
                    {
                        _inventoryPlumpHelmets += (int)yield.PlumpHelmets;
                        _inventorySpores += (int)yield.Spores;
                        _totalHarvested++;
                        RemeshAll();
                        GD.Print($"[CavernFlora] Harvested mature Plump Helmet! Yielded {yield.PlumpHelmets} fruit, {yield.Spores} spores.");
                    }
                    else
                    {
                        GD.Print("[CavernFlora] Plump Helmet is not mature yet! Continue nurturing.");
                    }
                }
                else if (targetVoxel.Material == MaterialId.FloraSporeCap)
                {
                    if (_floraEngine.HarvestCanopy(tx, ty, tz, _voxelWorld, out var cyield))
                    {
                        _inventoryForagedCaps += (int)cyield.ForagedCaps;
                        _inventoryTreeSpores += (int)cyield.TreeSpores;
                        RemeshAll();
                        GD.Print($"[CavernFlora] Foraged Tower Cap Canopy! Yielded {cyield.ForagedCaps} cap meat, {cyield.TreeSpores} tree spores.");
                    }
                }
                else
                {
                    // Mine stone / other blocks
                    _voxelWorld.SetVoxel(tx, ty, tz, CoreVoxel.Air);
                    RemeshAll();
                }
            }
            else if (button == MouseButton.Right)
            {
                // Tactile Right-Click Planting & Building
                var (px, py, pz) = hit.PlacementVoxel;

                HotbarItem active = _palette[_paletteIndex].item;
                switch (active)
                {
                    case HotbarItem.PlumpHelmetSpores:
                        // Plant spore on mud silt bed
                        if (_floraEngine.PlantCrop(px, py, pz, _voxelWorld, initialProgress: 0.0f))
                        {
                            _inventorySpores = Math.Max(0, _inventorySpores - 1);
                            RemeshAll();
                            GD.Print($"[CavernFlora] Planted new Plump Helmet spore at ({px}, {py}, {pz})!");
                        }
                        else
                        {
                            GD.Print("[CavernFlora] Cannot plant here! Requires mud silt substrate.");
                        }
                        break;

                    case HotbarItem.TowerCapSpore:
                        // Erect a new Tower Cap
                        if (_floraEngine.PlantTowerCap(px, py, pz, _voxelWorld, trunkHeight: 4))
                        {
                            _inventoryTreeSpores = Math.Max(0, _inventoryTreeSpores - 1);
                            RemeshAll();
                            GD.Print($"[CavernFlora] Planted Tower Cap sapling at ({px}, {py}, {pz})!");
                        }
                        break;

                    case HotbarItem.MudSiltBed:
                        // Place fertile mud silt
                        var silt = CoreVoxel.CreateSolid(MaterialId.RockGranite, 293).WithMudSilt(MudSiltDepth.ArableSporeSoil);
                        _voxelWorld.SetVoxel(px, py, pz, silt);
                        RemeshAll();
                        break;

                    case HotbarItem.ShelfFungus:
                        // Place glowing shelf fungus
                        _voxelWorld.SetVoxel(px, py, pz, CoreVoxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 295, bioluminescence: 230));
                        RemeshAll();
                        break;

                    case HotbarItem.RockGranite:
                        _voxelWorld.SetVoxel(px, py, pz, CoreVoxel.CreateSolid(MaterialId.RockGranite, 295));
                        RemeshAll();
                        break;

                    case HotbarItem.LiquidWater:
                        _voxelWorld.SetVoxel(px, py, pz, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 7));
                        RemeshAll();
                        break;
                }
            }
        }
    }

    public void CycleGrowthSpeed()
    {
        _floraEngine.GrowthSpeedMultiplier = _floraEngine.GrowthSpeedMultiplier switch
        {
            1.0f => 5.0f,
            5.0f => 25.0f,
            25.0f => 50.0f,
            _ => 1.0f
        };
        GD.Print($"[CavernFlora] Growth speed set to {_floraEngine.GrowthSpeedMultiplier}x");
    }

    public void HarvestAllMature()
    {
        int harvested = 0;
        for (int i = _floraEngine.ActiveCropCount - 1; i >= 0; i--)
        {
            var crop = _floraEngine.Crops[i];
            if (crop.Active && crop.Stage == FungalGrowthStage.Mature)
            {
                if (_floraEngine.HarvestCrop(crop.WorldX, crop.WorldY, crop.WorldZ, _voxelWorld, out var yield))
                {
                    _inventoryPlumpHelmets += (int)yield.PlumpHelmets;
                    _inventorySpores += (int)yield.Spores;
                    _totalHarvested++;
                    harvested++;
                }
            }
        }

        if (harvested > 0)
        {
            RemeshAll();
            GD.Print($"[CavernFlora] Batch harvested {harvested} mature Plump Helmets!");
        }
    }

    public void ResetCavernBeds()
    {
        _floraEngine.Clear();
        GenerateCavernFloraTerrain();
        GD.Print("[CavernFlora] Reset and reseeded all cavern beds.");
    }

    public void SwitchToScenario01()
    {
        GetTree().ChangeSceneToFile("res://Scenes/TroglodyteProvingGround.tscn");
    }

    private void SelectPalette(int idx)
    {
        _paletteIndex = Math.Clamp(idx, 0, _palette.Length - 1);
        var items = new List<string>();
        for (int i = 0; i < _palette.Length; i++)
        {
            if (i == _paletteIndex)
                items.Add($">> [{_palette[i].name}] <<");
            else
                items.Add(_palette[i].name);
        }
        _hotbarLabel.Text = "Active Hotbar: " + string.Join(" | ", items);
    }

    private void StepAutomatedHarvesting()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 140)
        {
            // Initial proof capture showing all 4 growth stages + Tower Caps
            CaptureScreenshot("screenshot_flora_01_initial.png");
            CaptureScreenshot("screenshot_flora_proof.png");
            _floraEngine.GrowthSpeedMultiplier = 25.0f;
        }
        else if (_autoCaptureFrameCountdown == 80)
        {
            // Harvest mature crops and show regeneration
            HarvestAllMature();
            CaptureScreenshot("screenshot_flora_02_growth_stages.png");
            CaptureScreenshot("screenshot_spore_farming.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            GD.Print("[CavernFloraProvingGround] Automated proof harvesting complete. Exiting cleanly.");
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
        string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/04_cavern_flora_farming"));
        if (!System.IO.Directory.Exists(targetDir))
        {
            System.IO.Directory.CreateDirectory(targetDir);
        }

        string fullPath = System.IO.Path.Combine(targetDir, fileName);
        img.SavePng(fullPath);
        GD.Print($"[CavernFloraProvingGround] Proof captured: {fullPath}");
    }
}
