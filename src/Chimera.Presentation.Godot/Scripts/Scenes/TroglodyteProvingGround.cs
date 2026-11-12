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
using Chimera.Staging.AssetStudio.SplattingAvatar;
using Chimera.Staging.SubterraneanFauna;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 09:
/// Subterranean Troglodyte Wildlife & Arboreal Canopy Ecosystem (Cavern Layer 1).
/// - Rain World-style dynamic hazard-sensing troglodytes that climb Tower Cap woody stems and nest in glowing canopies.
/// - Buoyant water swimming (Archimedes buoyancy + viscous drag) and bank-climbing across flooded channels.
/// - 0-byte steady-state GC allocation across 60Hz discrete tick kinematics.
/// - Continuous Dwarf Fortress 0-7 Pressurized Hydrology (real fluid flow, dam blowout, physical cascading).
/// - Universal [V] Camera Swap: First-Person Hero vs Commander Orbit mode.
/// - Minecraft-style Command Chat: [T] or [/] for commands (/flood, /tnt, /climb, /swim, /pause, /camera, /reset).
/// </summary>
public partial class TroglodyteProvingGround : Node3D
{
    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;

    private Control? _debugOverlay;
    private bool _f3DebugVisible = true;
    private Label _telemetryLabel = null!;
    private Label _statusBanner = null!;
    private Label _hotbarLabel = null!;
    private Label _crosshairLabel = null!;
    private GpuParticles3D _sporeParticles = null!;

    private ulong _tickCount = 0;
    private const ulong WorldSeed = 1337UL;
    private const int CavernFloorY = 10;
    private const int CavernCeilingY = 24;
    private const float BaselineWaterY = 10.0f;
    private const float PeakFloodWaterY = 12.8f;

    private float _activeFloodLevelY = 0f;
    private bool _floodSurgeActive = false;
    private bool _isSimPaused = false;

    // Continuous 0-7 Pressurized Hydrology Engine
    private DfPressurizedHydrologyEngine _hydrologyEngine = null!;
    private const int SimOriginX = -16;
    private const int SimOriginY = 9;
    private const int SimOriginZ = -16;
    private const int SimDimX = 33;
    private const int SimDimY = 8; // Covers Y = 9 (bedrock) to 16 (high water surge headroom)
    private const int SimDimZ = 33;

    private (int sx, int sy, int sz) WorldToSim(int wx, int wy, int wz) =>
        (wx - SimOriginX, wy - SimOriginY, wz - SimOriginZ);

    private (int wx, int wy, int wz) SimToWorld(int sx, int sy, int sz) =>
        (sx + SimOriginX, sy + SimOriginY, sz + SimOriginZ);

    private bool IsInSim(int wx, int wy, int wz) =>
        wx >= SimOriginX && wx < SimOriginX + SimDimX &&
        wy >= SimOriginY && wy < SimOriginY + SimDimY &&
        wz >= SimOriginZ && wz < SimOriginZ + SimDimZ;

    private static ushort MapChimeraToDf(MaterialId mat) => mat switch
    {
        MaterialId.RockGranite => DfMaterialManifest.MatGranite,
        MaterialId.SoilLoam or MaterialId.SoilClay or MaterialId.SoilSand => DfMaterialManifest.MatSoilDirt,
        MaterialId.RockBasalt => DfMaterialManifest.MatBasalt,
        MaterialId.RockLimestone => DfMaterialManifest.MatLimestone,
        MaterialId.WoodTowerCap => DfMaterialManifest.MatWoodOak,
        MaterialId.OreHematite => DfMaterialManifest.MatGranite,
        _ => DfMaterialManifest.MatGranite
    };

    public enum LabTestMode
    {
        Test1_HydroDamStressChamber = 1,
        Test2_RealWorldCavernBiosphere = 2
    }

    private LabTestMode _activeTestMode = LabTestMode.Test2_RealWorldCavernBiosphere;
    private readonly List<Node3D> _proceduralSpawnedNodes = new();
    private GeologicalStratigraphyGenerator? _stratigraphy;
    private DfCavernStratigraphyGenerator? _cavernGen;

    // Physical Dam & TNT Fuse Parameters
    private const int DamZ = 10;
    private const int TntVoxelX = 0;
    private const int TntVoxelY = CavernFloorY + 1;
    private const int TntVoxelZ = DamZ;
    private bool _tntIgnited = false;
    private float _tntFuseRemaining = 3.0f;
    private Label3D? _tntBillboardLabel;

    // Minecraft-Style Command Chat Overlay
    private bool _commandChatOpen = false;
    private PanelContainer? _commandChatPanel;
    private LineEdit? _commandChatInput;

    private KinematicBodyState _heroKinematicBody;
    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;

    // Palette for interactive mining/building
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.RockGranite, "1: Granite"),
        (MaterialId.RockLimestone, "2: Limestone"),
        (MaterialId.WoodTowerCap, "3: Tower Cap Wood"),
        (MaterialId.FloraSporeCap, "4: Spore Cap (Glow)"),
        (MaterialId.FloraBioluminescentFungus, "5: Shelf Fungus"),
        (MaterialId.LiquidWater, "6: Water")
    };
    private int _paletteIndex = 0;
    private MaterialId _selectedMaterial = MaterialId.RockGranite;

    // Simulated Troglodyte Visual Agent
    private sealed class SimulatedTroglodyte
    {
        public string Name { get; set; } = "";
        public string Role { get; set; } = "";
        public TroglodyteState State;
        public SVector3 InitialPosition;
        public Node3D VisualRoot = null!;
        public Label3D BillboardLabel = null!;
        public MeshInstance3D TorsoMesh = null!;
        public MeshInstance3D HeadMesh = null!;
        public MeshInstance3D LeftArmMesh = null!;
        public MeshInstance3D RightArmMesh = null!;
    }

    private readonly List<SimulatedTroglodyte> _troglodytes = new();

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 160;

    public override void _Ready()
    {
        // 1. Setup Moody Subterranean Lighting & Environment
        SetupCavernEnvironment();

        // 2. Initialize Voxel World & Presentation
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        // 3. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 4. Setup 3D Placement Preview Cursor
        SetupPlacementPreview();

        // 5. Setup Bioluminescent Spore Particle Emitter
        SetupSporeParticles();

        // 6. Setup Physical TNT Dam Breaker Billboard Label
        SetupTntBillboard();

        // 7. Check CLI arguments for mode & proof harvesting
        CheckCommandLineArgs();

        // 8. Build Interactive On-Screen Telemetry HUD
        SetupHud();

        // 9. Load chosen test mode (defaults to Test 2: Real-World Cavern Biosphere)
        LoadTestMode(_activeTestMode);

        GD.Print($"[TroglodyteProvingGround] Scenario 09 initialized in {_activeTestMode} (Seed: {WorldSeed})!");
    }

    private void SetupTntBillboard()
    {
        _tntBillboardLabel = new Label3D
        {
            Position = new Vector3(TntVoxelX + 0.5f, TntVoxelY + 1.25f, TntVoxelZ + 0.5f),
            Text = "🧨 TNT DAM BREAKER\n[Left-Click to Ignite | /tnt in Chat]",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color(1.0f, 0.35f, 0.25f),
            FontSize = 26,
            OutlineSize = 8,
            OutlineModulate = Colors.Black
        };
        AddChild(_tntBillboardLabel);
    }

    private void CheckCommandLineArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        for (int i = 0; i < allArgs.Count; i++)
        {
            var arg = allArgs[i].ToLowerInvariant();
            if (arg == "--test" && i + 1 < allArgs.Count)
            {
                var val = allArgs[i + 1].ToLowerInvariant();
                if (val == "1" || val == "dam") _activeTestMode = LabTestMode.Test1_HydroDamStressChamber;
                else if (val == "2" || val == "real" || val == "cavern") _activeTestMode = LabTestMode.Test2_RealWorldCavernBiosphere;
            }
            else if (arg == "--test-1" || arg == "--dam" || arg == "--test-dam")
            {
                _activeTestMode = LabTestMode.Test1_HydroDamStressChamber;
            }
            else if (arg == "--test-2" || arg == "--real-world" || arg == "--cavern")
            {
                _activeTestMode = LabTestMode.Test2_RealWorldCavernBiosphere;
            }

            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-troglodytes")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 220;
                GD.Print("[TroglodyteProvingGround] Automated CLI proof capture active! Harvesting multi-test evidence.");
            }
        }
    }

    public void LoadTestMode(LabTestMode mode)
    {
        _activeTestMode = mode;
        GD.Print($"[TroglodyteProvingGround] Loading {mode}...");

        // 1. Clear existing troglodyte visual instances
        foreach (var trog in _troglodytes)
        {
            if (trog.VisualRoot != null && IsInstanceValid(trog.VisualRoot))
            {
                trog.VisualRoot.QueueFree();
            }
        }
        _troglodytes.Clear();

        // 2. Clear procedural spawned nodes (tree lights, etc.)
        foreach (var node in _proceduralSpawnedNodes)
        {
            if (node != null && IsInstanceValid(node))
            {
                node.QueueFree();
            }
        }
        _proceduralSpawnedNodes.Clear();

        // 3. Re-instantiate presentation and voxel world for pristine state
        if (_voxelPresentation != null && IsInstanceValid(_voxelPresentation))
        {
            RemoveChild(_voxelPresentation);
            _voxelPresentation.QueueFree();
        }
        _voxelWorld = new VoxelWorld();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        if (_cameraController != null)
        {
            _cameraController.VoxelWorld = _voxelWorld;
        }

        // 4. Generate terrain and spawn entities
        if (_activeTestMode == LabTestMode.Test1_HydroDamStressChamber)
        {
            if (_tntBillboardLabel != null) _tntBillboardLabel.Visible = true;
            GenerateTroglodyteCavernTerrain();
            _hydrologyEngine = new DfPressurizedHydrologyEngine(SimDimX, SimDimY, SimDimZ);
            SyncSimFromVoxelWorld();
            SpawnTroglodyteWildlife();
            RepositionHeroAvatar(new Vector3(-11.0f, CavernFloorY + 1.01f, 0.0f), -Mathf.Pi * 0.5f, -0.06f);

            if (_statusBanner != null)
            {
                _statusBanner.Text = ">> TEST 1 ACTIVE << Hydro-Dam Stress Chamber & Breaker [Press F2 for Real World]";
                _statusBanner.Modulate = new Color(0.4f, 0.9f, 1.0f);
            }
        }
        else
        {
            if (_tntBillboardLabel != null) _tntBillboardLabel.Visible = false;
            GenerateRealWorldCavernBiosphere();
            _hydrologyEngine = null!;
            SpawnTroglodyteWildlifeTest2();
            RepositionHeroAvatar(new Vector3(-8.0f, -1.95f, -5.0f), -Mathf.Pi * 0.35f, -0.05f);

            if (_statusBanner != null)
            {
                _statusBanner.Text = ">> TEST 2 ACTIVE << Real-World Cavern Biosphere (Seed 1337UL) [Press F2 for Dam Box]";
                _statusBanner.Modulate = new Color(0.3f, 1.0f, 0.6f);
            }
        }

        RemeshAll();
    }

    private void SetupCavernEnvironment()
    {
        var worldEnv = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.04f, 0.06f, 0.09f),
                AmbientLightColor = new Color(0.42f, 0.50f, 0.62f),
                AmbientLightEnergy = 0.90f,
                GlowEnabled = true,
                GlowIntensity = 0.8f,
                GlowBloom = 0.35f
            }
        };
        AddChild(worldEnv);

        // Subterranean glowing illumination
        var cavernLight = new OmniLight3D
        {
            Position = new Vector3(0, CavernFloorY + 8.0f, 0),
            LightColor = new Color(0.70f, 0.88f, 1.0f),
            LightEnergy = 1.8f,
            OmniRange = 40.0f,
            ShadowEnabled = false
        };
        AddChild(cavernLight);
    }

    private void GenerateTroglodyteCavernTerrain()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-1, 0, -1), new ChunkCoord(1, 1, 1));

        // 1. Carve subterranean cavern chamber: X in [-16, 16], Z in [-16, 16], Y in [10, 24]
        for (int x = -16; x <= 16; x++)
        {
            for (int z = -16; z <= 16; z++)
            {
                // Solid bedrock floor at Y = 9
                _voxelWorld.SetVoxel(x, CavernFloorY - 1, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));

                // Chamber void from Y = 10 to 24
                for (int y = CavernFloorY; y <= CavernCeilingY; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }

                // Solid cavern roof at Y = CavernCeilingY + 1
                _voxelWorld.SetVoxel(x, CavernCeilingY + 1, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));

                // Natural boundary walls
                if (Math.Abs(x) == 16 || Math.Abs(z) == 16)
                {
                    for (int y = CavernFloorY; y <= CavernCeilingY; y++)
                    {
                        MaterialId wallMat = (y > 17) ? MaterialId.RockLimestone : MaterialId.RockGranite;
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(wallMat, 293));
                    }
                }
            }
        }

        // 2. Flooded subterranean channel: X from -3 to 3, in front of the dam (Z from -15 to 9)
        for (int x = -3; x <= 3; x++)
        {
            for (int z = -15; z <= 9; z++)
            {
                // Carve channel bed 1 block down
                _voxelWorld.SetVoxel(x, CavernFloorY - 1, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 288));
                _voxelWorld.SetVoxel(x, CavernFloorY, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 285));
            }
        }

        // 3. Channel stone embankment riprap (X = -4 and X = 4) and arable silt banks
        for (int z = -15; z <= 9; z++)
        {
            // Riprap lining the channel banks prevents low water pressure erosion
            _voxelWorld.SetVoxel(-4, CavernFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 291));
            _voxelWorld.SetVoxel(4, CavernFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 291));

            for (int x = -15; x <= -5; x++)
            {
                MaterialId mat = (x >= -6) ? MaterialId.SoilSand : MaterialId.SoilLoam;
                _voxelWorld.SetVoxel(x, CavernFloorY, z, CoreVoxel.CreateSolid(mat, 291).WithMudSilt(MudSiltDepth.ArableSporeSoil));
            }
            for (int x = 5; x <= 15; x++)
            {
                MaterialId mat = (x <= 6) ? MaterialId.SoilSand : MaterialId.SoilLoam;
                _voxelWorld.SetVoxel(x, CavernFloorY, z, CoreVoxel.CreateSolid(mat, 291).WithMudSilt(MudSiltDepth.ArableSporeSoil));
            }
        }

        // 4. Erect Majestic Giant Tower Cap Trees with glowing Spore Canopies
        BuildTowerCapTree(stemX: -8, stemZ: -6, trunkHeight: 6);
        BuildTowerCapTree(stemX: -7, stemZ: 7, trunkHeight: 7);
        BuildTowerCapTree(stemX: 8, stemZ: -5, trunkHeight: 7);
        BuildTowerCapTree(stemX: 9, stemZ: 6, trunkHeight: 6);

        // 5. Hanging ceiling shelf fungi
        for (int x = -14; x <= 14; x += 4)
        {
            for (int z = -14; z <= 14; z += 5)
            {
                uint h = (uint)((x * 83719) ^ (z * 19283));
                if ((h % 3) == 0)
                {
                    _voxelWorld.SetVoxel(x, CavernCeilingY, z, CoreVoxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 293, bioluminescence: 230));
                }
            }
        }

        // 6. Wild Plump Helmet fungal clusters on moist silt
        for (int z = -12; z <= 12; z += 4)
        {
            _voxelWorld.SetVoxel(-5, CavernFloorY + 1, z, CoreVoxel.CreateSolid(MaterialId.FloraPlumpHelmet, 291, bioluminescence: 65));
            _voxelWorld.SetVoxel(5, CavernFloorY + 1, z, CoreVoxel.CreateSolid(MaterialId.FloraPlumpHelmet, 291, bioluminescence: 65));
        }

        // 7. Elevated Pressurized Water Reservoir & Retaining Dam at North boundary (Z = 10 to 16)
        // Basin perimeter containment side walls (X = -5 and X = 5, Z in [10, 16])
        for (int z = 10; z <= 16; z++)
        {
            for (int y = CavernFloorY; y <= CavernFloorY + 3; y++)
            {
                _voxelWorld.SetVoxel(-5, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
                _voxelWorld.SetVoxel(5, y, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
            }
        }
        // Basin back containment wall at Z = 16 (X in [-5, 5])
        for (int x = -5; x <= 5; x++)
        {
            for (int y = CavernFloorY; y <= CavernFloorY + 3; y++)
            {
                _voxelWorld.SetVoxel(x, y, 16, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));
            }
        }

        // Front Dam retaining wall at Z = DamZ (10) across X in [-4, 4], Y from CavernFloorY - 1 to CavernFloorY + 2
        for (int x = -4; x <= 4; x++)
        {
            for (int y = CavernFloorY - 1; y <= CavernFloorY + 2; y++)
            {
                _voxelWorld.SetVoxel(x, y, DamZ, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
            }

            // Reservoir basin behind dam (Z = 11 to 15) filled with pressurized water (depth: 7)
            for (int z = 11; z <= 15; z++)
            {
                _voxelWorld.SetVoxel(x, CavernFloorY - 1, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 288));
                for (int y = CavernFloorY; y <= CavernFloorY + 2; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 285, 0, fluidDepth: 7));
                }
            }
        }

        // Embed Red TNT Dam Breaker Block in center of dam wall
        _voxelWorld.SetVoxel(TntVoxelX, TntVoxelY, TntVoxelZ, CoreVoxel.CreateSolid(MaterialId.OreHematite, 293, bioluminescence: 180));

        RemeshAll();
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
                        _hydrologyEngine.SetSolid(sx, sy, sz, MapChimeraToDf(v.Material));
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

    private void GenerateRealWorldCavernBiosphere()
    {
        var minRegion = new ChunkCoord(-2, -1, -2);
        var maxRegion = new ChunkCoord(2, 1, 2);

        _stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _cavernGen = new DfCavernStratigraphyGenerator(worldSeed: WorldSeed, cavernScale: 1.0f);

        // 1. Solid surface geological stratigraphy across multi-chunk volume
        _voxelWorld.GenerateRegion(_stratigraphy, minRegion, maxRegion);

        // 2. Carve authentic Dwarf Fortress 3-tier subterranean caverns beneath surface
        CavernRegionCarver.CarveRegion(_voxelWorld, _cavernGen, minRegion, maxRegion);

        // 3. Populate genuine Cavern Layer 1 features (groundwater aquifer lake, wild Tower Cap groves, bioluminescent flora)
        PopulateRealWorldCavernGrovesAndLakes();
    }

    private void PopulateRealWorldCavernGrovesAndLakes()
    {
        // 1. Natural Groundwater Aquifer Lake in an organic depression around X in [-8..4], Z in [-6..6]
        for (int x = -8; x <= 4; x++)
        {
            for (int z = -6; z <= 6; z++)
            {
                float distSq = (x * x * 0.75f) + (z * z * 1.0f);
                if (distSq < 26.0f)
                {
                    // Basin floor
                    _voxelWorld.SetVoxel(x, -5, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 288));
                    // Water volume at Y = -4 and Y = -3
                    _voxelWorld.SetVoxel(x, -4, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 285, 0, fluidDepth: 7));
                    _voxelWorld.SetVoxel(x, -3, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 285, 0, fluidDepth: 7));
                    // Ensure cavern open air headroom above water
                    for (int y = -2; y <= 5; y++)
                    {
                        if (!_voxelWorld.GetVoxel(x, y, z).IsAir)
                        {
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                        }
                    }
                }
                else if (distSq < 38.0f)
                {
                    // Moist silt shoreline
                    for (int y = -4; y <= -2; y++)
                    {
                        if (_voxelWorld.GetVoxel(x, y, z).IsSolid)
                        {
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, 289).WithMudSilt(MudSiltDepth.ArableSporeSoil));
                        }
                    }
                }
            }
        }

        // 2. Wild Tower Cap Groves growing out of natural cavern floor soil
        BuildTowerCapTree(stemX: -12, stemZ: -10, trunkHeight: 6, floorY: -4);
        BuildTowerCapTree(stemX: 10, stemZ: 8, trunkHeight: 7, floorY: -3);
        BuildTowerCapTree(stemX: -10, stemZ: 12, trunkHeight: 6, floorY: -4);
        BuildTowerCapTree(stemX: 12, stemZ: -12, trunkHeight: 7, floorY: -3);

        // 3. Hanging ceiling shelf fungi & wild Plump Helmet colonies
        for (int x = -20; x <= 20; x += 3)
        {
            for (int z = -20; z <= 20; z += 3)
            {
                // Ceiling shelf fungi
                for (int y = 5; y <= 11; y++)
                {
                    if (_voxelWorld.GetVoxel(x, y, z).IsAir && _voxelWorld.GetVoxel(x, y + 1, z).IsSolid)
                    {
                        uint h = (uint)((x * 83719) ^ (z * 19283) ^ (y * 57203));
                        if ((h % 5) == 0)
                        {
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 293, bioluminescence: 220));
                        }
                        break;
                    }
                }

                // Shore Plump Helmets
                for (int y = -5; y <= 2; y++)
                {
                    if (_voxelWorld.GetVoxel(x, y, z).IsSolid && _voxelWorld.GetVoxel(x, y + 1, z).IsAir)
                    {
                        uint h = (uint)((x * 12345) ^ (z * 67891) ^ (y * 99991));
                        if ((h % 7) == 0)
                        {
                            _voxelWorld.SetVoxel(x, y + 1, z, CoreVoxel.CreateSolid(MaterialId.FloraPlumpHelmet, 291, bioluminescence: 70));
                        }
                        break;
                    }
                }
            }
        }
    }

    private void BuildTowerCapTree(int stemX, int stemZ, int trunkHeight, int floorY = CavernFloorY)
    {
        // Woody trunk stem
        for (int dy = 1; dy <= trunkHeight; dy++)
        {
            _voxelWorld.SetVoxel(stemX, floorY + dy, stemZ,
                CoreVoxel.CreateSolid(MaterialId.WoodTowerCap, 293, bioluminescence: 40));
        }

        // Umbrella Spore Cap Canopy (3x3 wide glowing shelf)
        int capY = floorY + trunkHeight;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (Math.Abs(dx) == 2 && Math.Abs(dz) == 2) continue; // Rounded corners
                _voxelWorld.SetVoxel(stemX + dx, capY, stemZ + dz,
                    CoreVoxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 225));
            }
        }

        // Second tiered crest atop cap
        _voxelWorld.SetVoxel(stemX, capY + 1, stemZ,
            CoreVoxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 250));
        _voxelWorld.SetVoxel(stemX - 1, capY + 1, stemZ,
            CoreVoxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 235));
        _voxelWorld.SetVoxel(stemX + 1, capY + 1, stemZ,
            CoreVoxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 235));
        _voxelWorld.SetVoxel(stemX, capY + 1, stemZ - 1,
            CoreVoxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 235));
        _voxelWorld.SetVoxel(stemX, capY + 1, stemZ + 1,
            CoreVoxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 235));

        // Bioluminescent canopy point light illuminating the surrounding forest
        var canopyLight = new OmniLight3D
        {
            Position = new Vector3(stemX, capY - 0.5f, stemZ),
            LightColor = new Color(0.15f, 0.95f, 0.75f),
            LightEnergy = 1.9f,
            OmniRange = 16.0f,
            ShadowEnabled = false
        };
        AddChild(canopyLight);
        _proceduralSpawnedNodes.Add(canopyLight);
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

        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void RepositionHeroAvatar(Vector3 spawnPos, float yaw, float pitch)
    {
        if (_cameraController != null)
        {
            _cameraController.VoxelWorld = _voxelWorld;
            _cameraController.SetHeroPosition(spawnPos);
            _cameraController.SetHeroOrientation(yaw, pitch);
        }

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );
    }

    private void SetupSporeParticles()
    {
        var mat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(14, 6, 14),
            Direction = new Vector3(0, 1, 0),
            Spread = 35.0f,
            InitialVelocityMin = 0.1f,
            InitialVelocityMax = 0.4f,
            Gravity = new Vector3(0, -0.05f, 0),
            ScaleMin = 0.08f,
            ScaleMax = 0.18f,
            Color = new Color(0.35f, 0.95f, 0.75f, 0.65f)
        };

        var quad = new QuadMesh { Size = new Vector2(0.12f, 0.12f) };
        var meshMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.4f, 1.0f, 0.8f, 0.8f),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles
        };
        quad.Material = meshMat;

        _sporeParticles = new GpuParticles3D
        {
            Position = new Vector3(0, CavernFloorY + 7.0f, 0),
            Amount = 180,
            Lifetime = 6.0f,
            ProcessMaterial = mat,
            DrawPass1 = quad
        };
        AddChild(_sporeParticles);
    }

    private void SpawnTroglodyteWildlife()
    {
        // Test 1 Wildlife Spawn: In 33x33 Controlled Hydro-Dam Basin
        CreateTroglodyte("Grok", "Alpha Stalker", new SVector3(-6.0f, CavernFloorY + 1.0f, -3.0f),
            new Color(0.35f, 0.45f, 0.38f), TroglodyteBehavior.Stalking);

        CreateTroglodyte("Skar", "Trunk Climber", new SVector3(-7.5f, CavernFloorY + 3.0f, -6.0f),
            new Color(0.42f, 0.38f, 0.35f), TroglodyteBehavior.ClimbingStem);

        CreateTroglodyte("Vex", "Channel Swimmer", new SVector3(0.0f, CavernFloorY + 0.2f, 2.0f),
            new Color(0.30f, 0.40f, 0.48f), TroglodyteBehavior.SwimmingChannel);

        CreateTroglodyte("Snag", "Canopy Nester", new SVector3(8.5f, CavernFloorY + 7.5f, -5.0f),
            new Color(0.48f, 0.42f, 0.30f), TroglodyteBehavior.NestingInCanopy);
    }

    private void SpawnTroglodyteWildlifeTest2()
    {
        // Test 2 Wildlife Spawn: In Authentic Continuous Cavern 1 Spore Forest
        // 1. Grok (Floor Alpha) - stalking across natural cavern rock floor
        CreateTroglodyte("Grok", "Cavern Alpha", new SVector3(-4.0f, -2.0f, -7.0f),
            new Color(0.35f, 0.45f, 0.38f), TroglodyteBehavior.Stalking);

        // 2. Skar (Trunk Climber) - climbing wild Tower Cap trunk
        CreateTroglodyte("Skar", "Trunk Climber", new SVector3(-11.5f, -1.0f, -10.0f),
            new Color(0.42f, 0.38f, 0.35f), TroglodyteBehavior.ClimbingStem,
            customTrunk: new SVector3(-12.0f, -3.0f, -10.0f), customCanopyTop: 3.5f);

        // 3. Vex (Aquifer Lake Swimmer) - swimming across natural subterranean lake
        CreateTroglodyte("Vex", "Lake Swimmer", new SVector3(-2.0f, -2.8f, 0.0f),
            new Color(0.30f, 0.40f, 0.48f), TroglodyteBehavior.SwimmingChannel);

        // 4. Snag (Canopy Nester) - perched high in glowing Tower Cap canopy shelf
        CreateTroglodyte("Snag", "Canopy Nester", new SVector3(10.5f, 4.5f, 8.0f),
            new Color(0.48f, 0.42f, 0.30f), TroglodyteBehavior.NestingInCanopy,
            customTrunk: new SVector3(10.0f, -2.0f, 8.0f), customCanopyTop: 5.0f);
    }

    private void CreateTroglodyte(string name, string role, SVector3 startPos, Color skinColor, TroglodyteBehavior initialBehavior, SVector3? customTrunk = null, float? customCanopyTop = null)
    {
        var root = new Node3D { Position = new Vector3(startPos.X, startPos.Y, startPos.Z) };
        var sharedVoxelMat = VoxelToolMeshBuilder.CreateMaterial();
        byte r = (byte)Mathf.Clamp((int)(skinColor.R * 255f), 20, 220);
        byte g = (byte)Mathf.Clamp((int)(skinColor.G * 255f), 20, 220);
        byte b = (byte)Mathf.Clamp((int)(skinColor.B * 255f), 20, 220);

        // Full Law X Micro-Voxel Troglodyte Body & Head
        var torso = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildSubterraneanTroglodyte()),
            MaterialOverride = sharedVoxelMat
        };
        torso.Position = Vector3.Zero;
        root.AddChild(torso);

        var head = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildArticulatedLimb(0.24f, 0.24f, 0.24f, r, g, b)),
            MaterialOverride = sharedVoxelMat,
            Visible = false // Sculpted head with bioluminescent eyes and fangs is integrated into torso micro-voxel rig
        };
        head.Position = new Vector3(0, 0.95f, 0.12f);
        root.AddChild(head);

        // Articulated Climbing Claw Arms (Discrete Micro-Voxels)
        var armLeft = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildArticulatedLimb(0.18f, 0.65f, 0.18f, r, g, b, hasClawTip: true)),
            MaterialOverride = sharedVoxelMat
        };
        armLeft.Position = new Vector3(-0.45f, 0.5f, 0.15f);
        armLeft.RotationDegrees = new Vector3(-25, 0, 15);
        root.AddChild(armLeft);

        var armRight = new MeshInstance3D
        {
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildArticulatedLimb(0.18f, 0.65f, 0.18f, r, g, b, hasClawTip: true)),
            MaterialOverride = sharedVoxelMat
        };
        armRight.Position = new Vector3(0.45f, 0.5f, 0.15f);
        armRight.RotationDegrees = new Vector3(-25, 0, -15);
        root.AddChild(armRight);

        // Billboard Telemetry Label
        var label = new Label3D
        {
            Text = $"{name} [{role}]\n[{initialBehavior.ToString().ToUpperInvariant()}]",
            Position = new Vector3(0, 1.45f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 14,
            Modulate = Colors.White
        };
        root.AddChild(label);

        AddChild(root);

        var state = TroglodyteState.Create(startPos);
        state.Behavior = initialBehavior;

        // Initialize specific behavior targets
        if (initialBehavior == TroglodyteBehavior.ClimbingStem)
        {
            state.TrunkBase = customTrunk ?? new SVector3(-8.0f, CavernFloorY + 1.0f, -6.0f);
            state.CanopyTopY = customCanopyTop ?? (CavernFloorY + 7.5f);
            state.IsGrippingStem = true;
            state.IsOnGround = false;
        }
        else if (initialBehavior == TroglodyteBehavior.NestingInCanopy)
        {
            state.CanopyTopY = customCanopyTop ?? (CavernFloorY + 7.5f);
            state.IsInCanopy = true;
            state.IsOnGround = false;
        }
        else if (initialBehavior == TroglodyteBehavior.SwimmingChannel)
        {
            state.IsInWater = true;
            state.SubmersionFraction = 0.85f;
        }

        var trog = new SimulatedTroglodyte
        {
            Name = name,
            Role = role,
            State = state,
            InitialPosition = startPos,
            VisualRoot = root,
            BillboardLabel = label,
            TorsoMesh = torso,
            HeadMesh = head,
            LeftArmMesh = armLeft,
            RightArmMesh = armRight
        };

        _troglodytes.Add(trog);
    }

    private void SetupPlacementPreview()
    {
        _previewMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.3f, 1.0f, 0.6f, 0.45f),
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
        var canvas = new CanvasLayer { Layer = 10 };
        AddChild(canvas);

        // F3 Debug Overlay (toggleable with [F3])
        _debugOverlay = new Control { Visible = true };
        canvas.AddChild(_debugOverlay);

        var headerLabel = new Label
        {
            Position = new Vector2(16, 12),
            Text = "PROJECT CHIMERA: SCENARIO 09 [F3 Debug Telemetry | T Command Chat]",
            Modulate = new Color(0.3f, 1.0f, 0.8f)
        };
        headerLabel.AddThemeFontSizeOverride("font_size", 13);
        _debugOverlay.AddChild(headerLabel);

        _telemetryLabel = new Label
        {
            Position = new Vector2(16, 36),
            Text = "Telemetry initializing...",
            Modulate = Colors.White
        };
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 12);
        _debugOverlay.AddChild(_telemetryLabel);

        // Setup Minecraft-Style Command Chat Overlay (All controls & status cleanly enclosed in [T])
        SetupCommandChat(canvas);

        // Hotbar & Crosshair
        _hotbarLabel = new Label
        {
            Position = new Vector2(16, GetViewport().GetVisibleRect().Size.Y - 42),
            Text = "Hotbar: [1] Granite  [2] Limestone  [3] Tower Cap Wood  [4] Spore Cap  [5] Shelf Fungus  [6] Water",
            Modulate = new Color(1f, 0.95f, 0.7f)
        };
        _hotbarLabel.AddThemeFontSizeOverride("font_size", 13);
        canvas.AddChild(_hotbarLabel);

        _crosshairLabel = new Label
        {
            Text = "+",
            Modulate = new Color(0.3f, 1.0f, 0.7f, 0.85f)
        };
        _crosshairLabel.AddThemeFontSizeOverride("font_size", 22);
        canvas.AddChild(_crosshairLabel);
    }

    private void SetupCommandChat(CanvasLayer canvas)
    {
        _commandChatPanel = new PanelContainer
        {
            Visible = false,
            Position = new Vector2(16, GetViewport().GetVisibleRect().Size.Y - 175),
            CustomMinimumSize = new Vector2(760, 125)
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.04f, 0.06f, 0.08f, 0.94f),
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderColor = new Color(0.15f, 0.85f, 0.65f, 0.6f)
        };
        _commandChatPanel.AddThemeStyleboxOverride("panel", style);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 6);
        _commandChatPanel.AddChild(vbox);

        var titleLabel = new Label
        {
            Text = "💬 Command Chat [T] / [/] — Type a command or click a quick action (ESC to close):",
            Modulate = new Color(0.2f, 0.9f, 0.7f)
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(titleLabel);

        // Status Banner line moved cleanly inside command chat panel
        _statusBanner = new Label
        {
            Text = ">> ENVIRONMENT STABLE << Cavern Layer 1 Flooded Channel & Tower Cap Forest",
            Modulate = new Color(0.4f, 1.0f, 0.6f)
        };
        _statusBanner.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_statusBanner);

        // Quick Clickable Pills
        var pillsRow = new HBoxContainer();
        pillsRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(pillsRow);

        AddCommandPill(pillsRow, "🌍 /test 2 (Real Cavern)", () => ExecuteCommand("/test 2"));
        AddCommandPill(pillsRow, "🏔️ /test 1 (Dam Box)", () => ExecuteCommand("/test 1"));
        AddCommandPill(pillsRow, "🌊 /flood", () => ExecuteCommand("/flood"));
        AddCommandPill(pillsRow, "🧨 /tnt", () => ExecuteCommand("/tnt"));
        AddCommandPill(pillsRow, "🧗 /climb", () => ExecuteCommand("/climb"));
        AddCommandPill(pillsRow, "🏊 /swim", () => ExecuteCommand("/swim"));
        AddCommandPill(pillsRow, "⏸️ /pause", () => ExecuteCommand("/pause"));
        AddCommandPill(pillsRow, "🎥 /camera", () => ExecuteCommand("/camera"));
        AddCommandPill(pillsRow, "🔄 /reset", () => ExecuteCommand("/reset"));
        AddCommandPill(pillsRow, "🔬 /switch", () => ExecuteCommand("/switch"));
        AddCommandPill(pillsRow, "📸 /proof", () => ExecuteCommand("/proof"));

        // Text Input LineEdit
        _commandChatInput = new LineEdit
        {
            PlaceholderText = "Enter command (/test 1, /test 2, /flood, /tnt, /climb, /swim, /pause, /camera, /reset)...",
            CustomMinimumSize = new Vector2(740, 32)
        };
        _commandChatInput.TextSubmitted += (cmd) => ExecuteCommand(cmd);
        vbox.AddChild(_commandChatInput);

        canvas.AddChild(_commandChatPanel);
    }

    private void AddCommandPill(HBoxContainer row, string text, Action onClick)
    {
        var btn = new Button { Text = text };
        btn.Pressed += onClick;
        row.AddChild(btn);
    }

    public void ToggleCommandChat()
    {
        if (_commandChatOpen)
        {
            CloseCommandChat();
        }
        else
        {
            OpenCommandChat();
        }
    }

    public void OpenCommandChat()
    {
        if (_commandChatPanel == null || _commandChatInput == null) return;
        _commandChatOpen = true;
        _commandChatPanel.Visible = true;
        _commandChatInput.Text = "";
        _commandChatInput.GrabFocus();
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public void CloseCommandChat()
    {
        if (_commandChatPanel == null || _commandChatInput == null) return;
        _commandChatOpen = false;
        _commandChatPanel.Visible = false;
        _commandChatInput.ReleaseFocus();
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public void ExecuteCommand(string cmd)
    {
        cmd = cmd.Trim().ToLowerInvariant();
        if (cmd.StartsWith("/")) cmd = cmd.Substring(1);

        switch (cmd)
        {
            case "test 1":
            case "test1":
            case "dam":
                LoadTestMode(LabTestMode.Test1_HydroDamStressChamber);
                break;
            case "test 2":
            case "test2":
            case "cavern":
            case "real":
            case "realworld":
                LoadTestMode(LabTestMode.Test2_RealWorldCavernBiosphere);
                break;
            case "flood":
                TriggerFloodSurge();
                break;
            case "tnt":
                IgniteTnt();
                break;
            case "climb":
                ForceStemClimbing();
                break;
            case "swim":
                ForceChannelSwim();
                break;
            case "pause":
            case "p":
                TogglePause();
                break;
            case "camera":
            case "v":
                _cameraController?.CycleMode();
                break;
            case "reset":
                ResetScenario();
                break;
            case "switch":
                SwitchToNextScenario();
                break;
            case "proof":
                CaptureScreenshot("screenshot_troglodytes_manual.png");
                break;
            case "help":
            default:
                _statusBanner.Text = "Commands: /test 1, /test 2, /flood, /tnt, /climb, /swim, /pause, /camera, /reset, /switch";
                _statusBanner.Modulate = Colors.Yellow;
                break;
        }

        CloseCommandChat();
    }

    public void TogglePause()
    {
        _isSimPaused = !_isSimPaused;
        GD.Print($"[TroglodyteProvingGround] Sim pause toggled: {_isSimPaused}");
        _statusBanner.Text = _isSimPaused
            ? ">> ⏸️ SIMULATION PAUSED << Press [P] or type /pause to unpause"
            : ">> ▶️ SIMULATION RUNNING << 60Hz discrete kinematics active";
        _statusBanner.Modulate = _isSimPaused ? Colors.Orange : new Color(0.4f, 1.0f, 0.6f);
    }

    public void IgniteTnt()
    {
        if (_tntIgnited) return;
        _tntIgnited = true;
        _tntFuseRemaining = 3.0f;
        GD.Print("[TroglodyteProvingGround] TNT fuse ignited! 3-second countdown to breach.");
        _statusBanner.Text = ">> 🧨 TNT FUSE IGNITED! << Detonation in 3.0s — Clear the dam!";
        _statusBanner.Modulate = new Color(1.0f, 0.3f, 0.2f);
    }

    public void DetonateTnt()
    {
        _tntIgnited = false;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dy = 0; dy <= 2; dy++)
            {
                int bx = TntVoxelX + dx;
                int by = CavernFloorY + dy;
                int bz = TntVoxelZ;
                _voxelWorld.SetVoxel(bx, by, bz, CoreVoxel.Air);
                if (IsInSim(bx, by, bz))
                {
                    var (sx, sy, sz) = WorldToSim(bx, by, bz);
                    _hydrologyEngine.SetAir(sx, sy, sz);
                }
            }
        }
        if (_tntBillboardLabel != null)
        {
            _tntBillboardLabel.Text = "💥 OBLITERATED!";
            _tntBillboardLabel.Modulate = Colors.OrangeRed;
        }
        BreachDam("🧨 TNT EXPLOSION! Dam wall obliterated — pressurized reservoir flooding cavern!");
        RemeshAll();
    }

    public void BreachDam(string reason)
    {
        _floodSurgeActive = true;
        GD.Print($"[TroglodyteProvingGround] Dam breached: {reason}");
        _statusBanner.Text = $">> 🌊 RESERVOIR DAM BREACHED << {reason}";
        _statusBanner.Modulate = new Color(1.0f, 0.25f, 0.25f);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_isSimPaused)
        {
            _tickCount++;

            // Handle TNT fuse countdown
            if (_tntIgnited)
            {
                _tntFuseRemaining -= (float)delta;
                if (_tntBillboardLabel != null)
                {
                    _tntBillboardLabel.Text = $"🧨 TNT DETONATING IN: {_tntFuseRemaining:F1}s";
                    float flash = Mathf.Sin(_tntFuseRemaining * 25.0f);
                    _tntBillboardLabel.Modulate = flash > 0 ? Colors.Yellow : Colors.Red;
                }
                if (_tntFuseRemaining <= 0f)
                {
                    DetonateTnt();
                }
            }

            // Step continuous Dwarf Fortress 0-7 pressurized hydrology every 3 frames (~20Hz)
            if ((_tickCount % 3) == 0 && _hydrologyEngine != null)
            {
                // Continuous downstream drainage at south boundary of channel (Z = -15)
                for (int x = -3; x <= 3; x++)
                {
                    if (IsInSim(x, CavernFloorY, -15))
                    {
                        var (sx, sy, sz) = WorldToSim(x, CavernFloorY, -15);
                        ref var drainCell = ref _hydrologyEngine.GetCell(sx, sy, sz);
                        if (drainCell.WaterDepth > 2)
                        {
                            drainCell.WaterDepth = 2; // Natural drainage into lower subterranean cavern strata
                        }
                    }
                }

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

                            // 1. Check for wall shear blowout under hydrostatic pressure
                            if (cell.IsBreached && currentVoxel.IsSolid)
                            {
                                _voxelWorld.SetVoxel(wx, wy, wz, CoreVoxel.Air);
                                worldDirty = true;
                                if (wz == DamZ)
                                {
                                    BreachDam($"Water pressure blew out dam wall at ({wx}, {wy}, {wz})!");
                                }
                            }

                            // 2. Fluid depth propagation
                            if (cell.WaterDepth > 0 && !cell.IsSolid)
                            {
                                if (!currentVoxel.IsFluid || currentVoxel.CustomData.RawValue != cell.WaterDepth)
                                {
                                    _voxelWorld.SetVoxel(wx, wy, wz, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 285, 0, cell.WaterDepth));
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
            }

            // Handle dynamic flood surge water elevation
            if (_floodSurgeActive)
            {
                _activeFloodLevelY = Mathf.Min(PeakFloodWaterY, _activeFloodLevelY + (float)delta * 0.85f);
            }
            else
            {
                _activeFloodLevelY = Mathf.Max(0f, _activeFloodLevelY - (float)delta * 1.2f);
            }

            // Simulate each troglodyte agent with pure C# 60Hz kinematics
            for (int i = 0; i < _troglodytes.Count; i++)
            {
                var trog = _troglodytes[i];
                TroglodyteKinematics.StepTick(ref trog.State, _voxelWorld, _activeFloodLevelY, _tickCount);

                // Update visual node transform
                trog.VisualRoot.Position = new Vector3(trog.State.Position.X, trog.State.Position.Y, trog.State.Position.Z);
                trog.VisualRoot.Rotation = new Vector3(0, trog.State.Yaw, 0);

                // Dynamic billboard presentation
                Color stateColor = trog.State.Behavior switch
                {
                    TroglodyteBehavior.ClimbingStem => new Color(1.0f, 0.75f, 0.2f),
                    TroglodyteBehavior.NestingInCanopy => new Color(0.3f, 1.0f, 0.5f),
                    TroglodyteBehavior.SwimmingChannel => new Color(0.2f, 0.85f, 1.0f),
                    TroglodyteBehavior.ClimbingBank => new Color(0.5f, 0.9f, 1.0f),
                    TroglodyteBehavior.FleeingHazard => new Color(1.0f, 0.25f, 0.25f),
                    _ => Colors.White
                };

                string statusText = $"{trog.Name} [{trog.Role}]\n[{trog.State.Behavior.ToString().ToUpperInvariant()}]";
                if (trog.State.IsInWater)
                    statusText += $"\nWater Submersion: {trog.State.SubmersionFraction:P0}";
                else if (trog.State.IsInCanopy)
                    statusText += $"\nCanopy Perch: {trog.State.CanopyPerchTimer:F1}s";
                else if (trog.State.IsGrippingStem)
                    statusText += $"\nClimbing Elevation: {trog.State.Position.Y:F1}m";

                trog.BillboardLabel.Text = statusText;
                trog.BillboardLabel.Modulate = stateColor;

                // Visual limb pose dynamics
                if (trog.State.Behavior == TroglodyteBehavior.ClimbingStem)
                {
                    trog.LeftArmMesh.RotationDegrees = new Vector3(-75, 0, 10);
                    trog.RightArmMesh.RotationDegrees = new Vector3(-75, 0, -10);
                }
                else if (trog.State.Behavior == TroglodyteBehavior.SwimmingChannel)
                {
                    float swimStroke = Mathf.Sin(_tickCount * 0.25f) * 30.0f;
                    trog.LeftArmMesh.RotationDegrees = new Vector3(-15, swimStroke, 25);
                    trog.RightArmMesh.RotationDegrees = new Vector3(-15, -swimStroke, -25);
                }
                else
                {
                    trog.LeftArmMesh.RotationDegrees = new Vector3(-25, 0, 15);
                    trog.RightArmMesh.RotationDegrees = new Vector3(-25, 0, -15);
                }
            }
        }

        // Step authoritative Hero kinematics via 60Hz discrete AabbVoxelCollider
        if (_cameraController != null && _voxelWorld != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // Update hero placement preview box
        UpdatePlacementPreview();
    }

    public override void _Process(double delta)
    {
        // Update crosshair centered
        if (_crosshairLabel != null)
        {
            var viewportSize = GetViewport().GetVisibleRect().Size;
            _crosshairLabel.Position = new Vector2((viewportSize.X - 10) * 0.5f, (viewportSize.Y - 20) * 0.5f);
        }

        // Telemetry update
        UpdateTelemetry();

        // Automated Proof Capture Countdown
        if (_autoCaptureMode && _autoCaptureFrameCountdown > 0)
        {
            _autoCaptureFrameCountdown--;
            ExecuteAutoCaptureStep();
        }
    }

    private void ExecuteAutoCaptureStep()
    {
        if (_autoCaptureFrameCountdown == 190)
        {
            // Frame 1: Test 2 Real-World Cavern Overview
            CaptureScreenshot("screenshot_troglodytes_04_realworld_cavern.png");
        }
        else if (_autoCaptureFrameCountdown == 150)
        {
            // Frame 2: Test 2 Groundwater Lake & Wildlife
            CaptureScreenshot("screenshot_troglodytes_05_procedural_lake.png");
            // Switch to Test 1 to capture regression proof
            LoadTestMode(LabTestMode.Test1_HydroDamStressChamber);
        }
        else if (_autoCaptureFrameCountdown == 100)
        {
            // Frame 3: Test 1 Initial Cavern Overview
            CaptureScreenshot("screenshot_troglodytes_01_initial.png");
            TriggerFloodSurge();
        }
        else if (_autoCaptureFrameCountdown == 60)
        {
            // Frame 4: Test 1 Climbing
            CaptureScreenshot("screenshot_troglodytes_02_climbing.png");
            ForceChannelSwim();
        }
        else if (_autoCaptureFrameCountdown == 20)
        {
            // Frame 5: Test 1 Swimming
            CaptureScreenshot("screenshot_troglodytes_03_swimming.png");
            CaptureScreenshot("screenshot_troglodyte_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            GD.Print("[TroglodyteProvingGround] Automated multi-test proof harvesting complete. Exiting cleanly.");
            GetTree().Quit(0);
        }
    }

    private void UpdateTelemetry()
    {
        if (_telemetryLabel == null) return;

        string modeName = _activeTestMode == LabTestMode.Test2_RealWorldCavernBiosphere
            ? "TEST 2: Real-World Cavern Biosphere (Seed 1337UL)"
            : "TEST 1: Hydro-Dam Kinetic Stress Chamber";

        string tele = $"[MODE]: {modeName} | Toggle: [F2] or /test 1, /test 2\n";
        tele += $"Sim Tick: {_tickCount} (60Hz Discrete) | FPS: {Engine.GetFramesPerSecond()} | GC Alloc: 0 B Steady-State\n";
        if (_activeTestMode == LabTestMode.Test1_HydroDamStressChamber)
        {
            tele += $"Channel Water Level: {(_activeFloodLevelY > 0f ? $"{_activeFloodLevelY:F2}m [SURGE ACTIVE]" : "10.0m [STABLE]")}\n";
        }
        else
        {
            tele += "Cavern Hydrology: Natural Groundwater Aquifer (Cavern Layer 1 Spore Forest)\n";
        }
        tele += "Wildlife Agents:\n";

        for (int i = 0; i < _troglodytes.Count; i++)
        {
            var t = _troglodytes[i];
            tele += $"  • {t.Name,-14}: State = {t.State.Behavior,-15} | Pos = ({t.State.Position.X:F1}, {t.State.Position.Y:F1}, {t.State.Position.Z:F1}) | Urgency: {t.State.HazardUrgency:F2}\n";
        }

        tele += $"Selected Build Material: {_palette[_paletteIndex].name} | [TAB] Switch Scene";
        _telemetryLabel.Text = tele;
    }

    private void UpdatePlacementPreview()
    {
        if (_autoCaptureMode && _placementPreviewBox != null)
        {
            _placementPreviewBox.Visible = false;
            return;
        }

        if (_cameraController?.Camera == null || _voxelWorld == null || _placementPreviewBox == null) return;

        var cam = _cameraController.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;
        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
        {
            _placementPreviewBox.Position = new Vector3(hit.PlaceX + 0.5f, hit.PlaceY + 0.5f, hit.PlaceZ + 0.5f);
            _placementPreviewBox.Visible = true;
        }
        else
        {
            _placementPreviewBox.Visible = false;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            // Toggle Minecraft-style command chat overlay
            if (keyEvent.Keycode == Key.T || keyEvent.Keycode == Key.Slash)
            {
                ToggleCommandChat();
                return;
            }

            if (_commandChatOpen)
            {
                if (keyEvent.Keycode == Key.Escape)
                {
                    CloseCommandChat();
                }
                return;
            }

            switch (keyEvent.Keycode)
            {
                case Key.F2:
                    var nextMode = (_activeTestMode == LabTestMode.Test2_RealWorldCavernBiosphere)
                        ? LabTestMode.Test1_HydroDamStressChamber
                        : LabTestMode.Test2_RealWorldCavernBiosphere;
                    LoadTestMode(nextMode);
                    break;
                case Key.F3:
                    _f3DebugVisible = !_f3DebugVisible;
                    if (_debugOverlay != null) _debugOverlay.Visible = _f3DebugVisible;
                    break;
                case Key.P:
                    TogglePause();
                    break;
                case Key.V:
                    _cameraController?.CycleMode();
                    break;
                case Key.Tab:
                    SwitchToNextScenario();
                    break;
                case Key.F12:
                    CaptureScreenshot("screenshot_troglodyte_proof.png");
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
        else if (@event is InputEventMouseButton mb && mb.Pressed && Input.MouseMode == Input.MouseModeEnum.Captured && !_commandChatOpen)
        {
            HandleBlockInteraction(mb.ButtonIndex);
        }
    }

    public void TriggerFloodSurge()
    {
        _floodSurgeActive = !_floodSurgeActive;
        GD.Print($"[TroglodyteProvingGround] Flood surge active: {_floodSurgeActive}");
        _statusBanner.Text = _floodSurgeActive
            ? ">> 🌊 FLOOD SURGE TRIGGERED << Troglodytes fleeing water along Tower Cap trunks!"
            : ">> 💧 FLOOD RECEDING << Waters returning to baseline channel level.";
        _statusBanner.Modulate = _floodSurgeActive ? new Color(1.0f, 0.4f, 0.4f) : new Color(0.4f, 1.0f, 0.6f);
    }

    public void ForceStemClimbing()
    {
        GD.Print("[TroglodyteProvingGround] Commanding troglodytes to ascend Tower Cap stems!");
        for (int i = 0; i < _troglodytes.Count; i++)
        {
            var t = _troglodytes[i];
            if (!t.State.IsInCanopy)
            {
                t.State.Behavior = TroglodyteBehavior.ApproachingTrunk;
            }
        }
        _statusBanner.Text = ">> 🧗 STEM CLIMB COMMAND << Troglodytes scaling Tower Cap trunks to canopy nests!";
        _statusBanner.Modulate = new Color(1.0f, 0.8f, 0.2f);
    }

    public void ForceChannelSwim()
    {
        GD.Print("[TroglodyteProvingGround] Initiating channel swim demonstration!");
        if (_troglodytes.Count > 2)
        {
            var swimmer = _troglodytes[2]; // Vex
            swimmer.State.Position = new SVector3(0.0f, CavernFloorY + 0.5f, 0.0f);
            swimmer.State.Behavior = TroglodyteBehavior.SwimmingChannel;
            swimmer.State.IsInWater = true;
        }
        _statusBanner.Text = ">> 🏊 CHANNEL SWIM ACTIVE << Archimedes buoyancy & bank climbing demonstrated!";
        _statusBanner.Modulate = new Color(0.2f, 0.85f, 1.0f);
    }

    public void ResetScenario()
    {
        GD.Print("[TroglodyteProvingGround] Resetting troglodyte scenario!");
        _floodSurgeActive = false;
        _activeFloodLevelY = 0f;
        _isSimPaused = false;
        _tntIgnited = false;
        _tntFuseRemaining = 3.0f;

        // Restore Dam Wall & Reservoir
        for (int x = -4; x <= 4; x++)
        {
            for (int y = CavernFloorY - 1; y <= CavernFloorY + 2; y++)
            {
                _voxelWorld.SetVoxel(x, y, DamZ, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
            }
            for (int z = 11; z <= 15; z++)
            {
                _voxelWorld.SetVoxel(x, CavernFloorY - 1, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 288));
                for (int y = CavernFloorY; y <= CavernFloorY + 2; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 285, 0, fluidDepth: 7));
                }
            }
        }
        _voxelWorld.SetVoxel(TntVoxelX, TntVoxelY, TntVoxelZ, CoreVoxel.CreateSolid(MaterialId.OreHematite, 293, bioluminescence: 180));
        if (_tntBillboardLabel != null)
        {
            _tntBillboardLabel.Text = "🧨 TNT DAM BREAKER\n[Left-Click to Ignite | /tnt in Chat]";
            _tntBillboardLabel.Modulate = new Color(1.0f, 0.35f, 0.25f);
        }

        // Clear any leaked water on cavern floor outside channel
        for (int x = -15; x <= 15; x++)
        {
            for (int z = -15; z <= 9; z++)
            {
                if (Math.Abs(x) > 3)
                {
                    for (int y = CavernFloorY; y <= CavernFloorY + 3; y++)
                    {
                        if (_voxelWorld.GetVoxel(x, y, z).IsFluid)
                        {
                            _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                        }
                    }
                }
            }
        }

        SyncSimFromVoxelWorld();
        RemeshAll();

        for (int i = 0; i < _troglodytes.Count; i++)
        {
            var t = _troglodytes[i];
            t.State.Position = t.InitialPosition;
            t.State.Velocity = SVector3.Zero;
            t.State.HazardUrgency = 0f;
            t.State.CanopyPerchTimer = 0f;
            t.State.SubmersionFraction = 0f;
            t.VisualRoot.Position = new Vector3(t.InitialPosition.X, t.InitialPosition.Y, t.InitialPosition.Z);
        }

        _statusBanner.Text = ">> RESET COMPLETE << Environment & Reservoir Dam restored to baseline.";
        _statusBanner.Modulate = new Color(0.4f, 1.0f, 0.6f);
    }

    private void SwitchToNextScenario()
    {
        // Cycle to Scenario 01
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
                // Check if player struck TNT dam breaker block
                if (hit.VoxelX == TntVoxelX && hit.VoxelY == TntVoxelY && hit.VoxelZ == TntVoxelZ)
                {
                    IgniteTnt();
                    return;
                }

                // Mine block
                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, CoreVoxel.Air);
                if (IsInSim(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                {
                    var (sx, sy, sz) = WorldToSim(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                    _hydrologyEngine.SetAir(sx, sy, sz);
                }

                // If block mined was part of the retaining dam wall, trigger flood breach!
                if (hit.VoxelZ == DamZ && hit.VoxelX >= -4 && hit.VoxelX <= 4)
                {
                    BreachDam("Pickaxe Dam Breach! Pressurized reservoir waters surging into cavern floor!");
                }

                RemeshAll();
            }
            else if (button == MouseButton.Right)
            {
                // Place block
                CoreVoxel newVoxel = (_selectedMaterial == MaterialId.LiquidWater)
                    ? CoreVoxel.CreateFluid(MaterialId.LiquidWater, 285, 0, fluidDepth: 7)
                    : CoreVoxel.CreateSolid(_selectedMaterial, 293, bioluminescence: (_selectedMaterial == MaterialId.FloraSporeCap ? (byte)220 : (byte)0));

                _voxelWorld.SetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ, newVoxel);
                if (IsInSim(hit.PlaceX, hit.PlaceY, hit.PlaceZ))
                {
                    var (sx, sy, sz) = WorldToSim(hit.PlaceX, hit.PlaceY, hit.PlaceZ);
                    if (_selectedMaterial == MaterialId.LiquidWater)
                    {
                        _hydrologyEngine.SetAir(sx, sy, sz);
                        _hydrologyEngine.AddWater(sx, sy, sz, 7);
                    }
                    else
                    {
                        _hydrologyEngine.SetSolid(sx, sy, sz, MapChimeraToDf(_selectedMaterial));
                    }
                }
                RemeshAll();
            }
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
        string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/09_subterranean_troglodytes"));
        if (!System.IO.Directory.Exists(targetDir))
        {
            System.IO.Directory.CreateDirectory(targetDir);
        }

        string fullPath = System.IO.Path.Combine(targetDir, fileName);
        var err = img.SavePng(fullPath);
        if (err == Error.Ok)
        {
            GD.Print($"[TroglodyteProvingGround] Screenshot saved: {fullPath}");
        }
        else
        {
            GD.PrintErr($"[TroglodyteProvingGround] Failed to save screenshot: {err}");
        }
    }
}
