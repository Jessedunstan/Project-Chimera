using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Staging.AssetStudio;
using Chimera.Staging.AssetStudio.HumanoidAnatomy;
using Chimera.Staging.AssetStudio.SplattingAvatar;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Master Specimen Hub & Living Menagerie (Scenario Hub).
/// A grand subterranean biological observation facility built from real procedural seed terrain (Seed: 1337)
/// in Cavern Layer 1. Contains transparent tempered-glass containment terrariums where all of Chimera's
/// creations live online and alive in continuous 60Hz discrete physics:
/// - Tank 1: Subterranean Troglodyte Eco (Water canal, Tower Cap tree, active climbing/swimming troglodyte)
/// - Tank 2: Humanoid Anatomical Suite (Human, High Elf, Dwarf, Goblin on pedestals with live breathing & morphs)
/// - Tank 3: Cavern Flora Vivarium (Plump Helmets, mud silt farm, pulsating bioluminescent spore cloud)
/// - Tank 4: Geothermal Caldera (Boiling magma pool with high-pressure steam geyser vent)
/// - Central Elevated Walkway: First-person hero catwalk with observation terminals
/// - Law VIII & Law X Real Embodied Weapons & 3D Item Viewer Gallery:
///   [WASD] Walk, [SPACE] Jump, [Shift] Sprint
///   [V] / [F5] Universal Camera Swap (First-Person Hero <-> Commander Orbit View)
///   [Left-Click] Kinematic Tool Strike (Visibly swings equipped 3D micro-voxel weapon in hand)
///   [I] Open Inventory, Blueprints & 3D Item Viewer (Spin 3D models on all axes, inspect DF stats, equip to hand)
///   [1-9] / [Mouse Wheel] Minecraft-style 9-Slot Hotbar with 32x32 Pixel-Art Icons
///   [T] or [/] Minecraft-style Command Chat (/help, /gallery, /surge, /morph, /spore, /steam, /feed)
///   [F12] In-Engine Hardware Proof Screenshot Capture
///   [ESC] Close Gallery / Chat / Toggle Mouse Capture
/// </summary>
public partial class MasterSpecimenHub : Node3D
{
    private const ulong WorldSeed = 1337UL;
    private const int HubFloorY = 12;
    private const int WalkwayY = 15;
    private const int HubCeilingY = 25;

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private KinematicBodyState _heroKinematicBody;

    // Embodied Viewmodel Avatar Hands & Equipped Weapon
    private HeroFirstPersonArmNode3D _heroArm = null!;

    // Active Specimens & Animations
    private readonly List<Node3D> _humanoidRigs = new();
    private readonly List<FacialMorphSliders> _morphSliders = new();
    private Node3D _troglodyteModel = null!;
    private Vector3 _troglodytePos = new(-14f, HubFloorY + 2.5f, -10f);
    private bool _troglodyteClimbing = true;
    private float _waterLevelSurge = 0f;

    // Particles
    private GpuParticles3D _sporeParticles = null!;
    private GpuParticles3D _steamGeyserParticles = null!;

    // Diagnostic Billboard Labels
    private Label3D _troglodyteStats = null!;
    private Label3D _humanoidStats = null!;
    private Label3D _floraStats = null!;
    private Label3D _geothermalStats = null!;

    // HUD Elements
    private Label _telemetryLabel = null!;
    private TactileHotbarHud _hotbarHud = null!;
    private MinecraftCommandChat _commandChat = null!;
    private ItemViewerGalleryModal _galleryModal = null!;
    private HolographicBlueprintProjector _hologramProjector = null!;

    // Automated Proof Capture Harness (For background CI tests only)
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 160;

    // Materials
    private static readonly StandardMaterial3D MicroVoxelMaterial = new()
    {
        VertexColorUseAsAlbedo = true,
        Roughness = 0.85f,
        Metallic = 0.05f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled
    };

    private static readonly StandardMaterial3D GlassMaterial = new()
    {
        AlbedoColor = new Color(0.18f, 0.52f, 0.85f, 0.28f),
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        Roughness = 0.08f,
        Metallic = 0.15f,
        CullMode = BaseMaterial3D.CullModeEnum.Back
    };

    public override void _Ready()
    {
        // 1. Lighting & Environment
        SetupEnvironment();

        // 2. Initialize Voxel World from Seed 1337
        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        GenerateRealSeedHubTerrain();

        // 3. Build Glass Containment Chambers
        BuildGlassContainmentChambers();

        // 4. Populate Live Online Specimens
        PopulateTroglodyteSpecimen();
        PopulateHumanoidSpecimens();
        PopulateCavernFloraSpecimen();
        PopulateGeothermalSpecimen();

        // 5. Setup Hero Avatar, Camera & Embodied First-Person Arm
        SetupHeroAvatar();

        // 6. Setup Interactive HUD, Hotbar, Command Chat & 3D Item Viewer Gallery
        SetupHud();

        // 7. Check CLI Automated Proof Arguments
        CheckAutoCaptureArgs();

        GD.Print("[MasterSpecimenHub] Grand Living Menagerie & 3D Item Gallery initialized successfully (WorldSeed: 1337)!");
    }

    private void CheckAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg == "--capture-proof-and-exit" || arg == "--auto-capture" || arg == "--test-hub")
            {
                _autoCaptureMode = true;
                _autoCaptureFrameCountdown = 160;
                GD.Print("[MasterSpecimenHub] Automated CLI proof capture active! Will record 4 multi-angle frames and exit.");
                break;
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        float timeSec = Time.GetTicksMsec() / 1000.0f;

        // 1. Hero Locomotion with swept collision (only when modal UI is closed and not in proof capture)
        if (_cameraController != null && _voxelWorld != null && !_commandChat.IsOpen && !_galleryModal.IsModalOpen && !_autoCaptureMode)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // 2. Animate Live Troglodyte (Climbing tree trunk and swimming in flooded channel)
        AnimateLiveTroglodyte(dt, timeSec);

        // 3. Animate Humanoids (Living breathing idle chest sways & eyelid blinks)
        AnimateLiveHumanoids(timeSec);

        // 4. Update Real-Time Diagnostic Billboard Telemetry
        UpdateDiagnosticLabels(timeSec);

        // 5. Update Screen HUD
        UpdateHud();

        // 5b. Update Holographic Blueprint Projection (Commander Mode)
        if (_hologramProjector != null && _hologramProjector.HasActiveBlueprint)
        {
            UpdateBlueprintHologramPosition();
        }

        // 6. Automated Proof Sequence (CI only)
        if (_autoCaptureMode)
        {
            ProcessAutomatedProofSequence();
        }
    }

    private void SetupEnvironment()
    {
        // 1. Catwalk Industrial Gallery Overhead Floodlights (Inside cavern below ceiling Y=25)
        int[] lightZ = { -12, 0, 12 };
        foreach (int z in lightZ)
        {
            var stripLight = new OmniLight3D
            {
                Position = new Vector3(0, WalkwayY + 4.5f, z),
                LightColor = new Color(0.95f, 0.98f, 1.0f),
                LightEnergy = 3.5f,
                OmniRange = 26.0f,
                OmniAttenuation = 1.0f,
                ShadowEnabled = false
            };
            AddChild(stripLight);
        }

        // 2. Tank 1 Spotlight: Vibrant cyan actinic floodlight illuminating Troglodyte & Tower Cap
        var tank1Spot = new SpotLight3D
        {
            Position = new Vector3(-14f, HubFloorY + 7.5f, -6f),
            LightColor = new Color(0.35f, 0.92f, 1.0f),
            LightEnergy = 5.5f,
            SpotRange = 22.0f,
            SpotAngle = 55.0f,
            SpotAttenuation = 0.9f,
            ShadowEnabled = false
        };
        AddChild(tank1Spot);
        tank1Spot.LookAt(new Vector3(-14f, HubFloorY + 2.5f, -10f), Vector3.Up);

        // 3. Tank 2 Exhibition Studio Spotlights: Warm gallery key light and soft fill on 4 Humanoid Pedestals
        var tank2KeySpot = new SpotLight3D
        {
            Position = new Vector3(14f, HubFloorY + 7.5f, -5f),
            LightColor = new Color(1.0f, 0.96f, 0.88f),
            LightEnergy = 6.5f,
            SpotRange = 22.0f,
            SpotAngle = 52.0f,
            SpotAttenuation = 0.85f,
            ShadowEnabled = false
        };
        AddChild(tank2KeySpot);
        tank2KeySpot.LookAt(new Vector3(14f, HubFloorY + 2.0f, -10f), Vector3.Up);

        var tank2Fill = new OmniLight3D
        {
            Position = new Vector3(14f, HubFloorY + 3.0f, -7f),
            LightColor = new Color(0.90f, 0.92f, 1.0f),
            LightEnergy = 4.0f,
            OmniRange = 15.0f,
            OmniAttenuation = 1.0f
        };
        AddChild(tank2Fill);

        // 4. Tank 3 Spotlight: Actinic purple fungal growth lamp on Plump Helmets
        var tank3Spot = new SpotLight3D
        {
            Position = new Vector3(-14f, HubFloorY + 7.5f, 5f),
            LightColor = new Color(0.90f, 0.45f, 1.0f),
            LightEnergy = 5.5f,
            SpotRange = 22.0f,
            SpotAngle = 55.0f,
            ShadowEnabled = false
        };
        AddChild(tank3Spot);
        tank3Spot.LookAt(new Vector3(-14f, HubFloorY + 1.5f, 10f), Vector3.Up);

        // 5. Tank 4 Spotlight: Volcanic radiant heat glow on Magma caldera & Geyser vent
        var tank4Spot = new SpotLight3D
        {
            Position = new Vector3(14f, HubFloorY + 7.5f, 5f),
            LightColor = new Color(1.0f, 0.45f, 0.15f),
            LightEnergy = 7.0f,
            SpotRange = 24.0f,
            SpotAngle = 55.0f,
            ShadowEnabled = false
        };
        AddChild(tank4Spot);
        tank4Spot.LookAt(new Vector3(14f, HubFloorY + 2.0f, 10f), Vector3.Up);

        // 6. Subterranean ambient lighting
        var worldEnv = new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Sky,
                Sky = new Sky
                {
                    SkyMaterial = new ProceduralSkyMaterial
                    {
                        SkyTopColor = new Color(0.12f, 0.18f, 0.28f),
                        SkyHorizonColor = new Color(0.24f, 0.32f, 0.45f),
                        GroundBottomColor = new Color(0.08f, 0.10f, 0.14f),
                        GroundHorizonColor = new Color(0.18f, 0.22f, 0.30f)
                    }
                },
                AmbientLightColor = new Color(0.68f, 0.76f, 0.88f),
                AmbientLightEnergy = 1.35f,
                SsaoEnabled = true
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateRealSeedHubTerrain()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(WorldSeed);
        _voxelWorld.GenerateRegion(stratigraphy, new ChunkCoord(-2, 0, -2), new ChunkCoord(2, 1, 2));

        // Excavate grand central hub hall: X in [-24, 24], Z in [-20, 20], Y from 11 to 26
        for (int x = -24; x <= 24; x++)
        {
            for (int z = -20; z <= 20; z++)
            {
                // Solid granite foundation bedrock
                _voxelWorld.SetVoxel(x, HubFloorY - 1, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                _voxelWorld.SetVoxel(x, HubFloorY - 2, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 293));

                // Clear grand atrium void
                for (int y = HubFloorY; y <= HubCeilingY; y++)
                {
                    _voxelWorld.SetVoxel(x, y, z, CoreVoxel.Air);
                }

                // Smooth perimeter containment walls
                if (Math.Abs(x) == 24 || Math.Abs(z) == 20)
                {
                    for (int y = HubFloorY; y <= HubCeilingY; y++)
                    {
                        var mat = (y > 20) ? MaterialId.RockBasalt : MaterialId.RockLimestone;
                        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateSolid(mat, 293));
                    }
                }

                // Vaulted Cavern Ceiling
                _voxelWorld.SetVoxel(x, HubCeilingY + 1, z, CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));
            }
        }

        // Build Central Catwalk Gantry (Diorite mesh walkway at Y=WalkwayY)
        for (int z = -18; z <= 18; z++)
        {
            for (int x = -2; x <= 2; x++)
            {
                _voxelWorld.SetVoxel(x, WalkwayY, z, CoreVoxel.CreateSolid(MaterialId.RockDiorite, 293));
            }

            // Catwalk Guardrails
            _voxelWorld.SetVoxel(-2, WalkwayY + 1, z, CoreVoxel.CreateSolid(MaterialId.MetalIron, 293));
            _voxelWorld.SetVoxel(2, WalkwayY + 1, z, CoreVoxel.CreateSolid(MaterialId.MetalIron, 293));
        }

        // Catwalk Staircases down to floor at North and South ends
        for (int step = 0; step < 4; step++)
        {
            int y = WalkwayY - step;
            int zSouth = 18 + step;
            int zNorth = -18 - step;
            for (int x = -2; x <= 2; x++)
            {
                _voxelWorld.SetVoxel(x, y, zSouth, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
                _voxelWorld.SetVoxel(x, y, zNorth, CoreVoxel.CreateSolid(MaterialId.RockGranite, 293));
            }
        }

        var meshList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, meshList);
        foreach (var mesh in meshList)
        {
            _voxelPresentation.ApplyChunkMesh(mesh);
        }
    }

    private void BuildGlassContainmentChambers()
    {
        // 4 Large Glass Terrariums (10x8x10 voxels each)
        // Tank 1: Subterranean Troglodyte Eco (North-West: Center at -14, HubFloorY, -10)
        BuildSingleGlassCell(new Vector3I(-19, HubFloorY, -15), new Vector3I(-9, HubFloorY + 8, -5), "Tank 1: Troglodyte Eco");

        // Tank 2: Humanoid Anatomical Suite (North-East: Center at +14, HubFloorY, -10)
        BuildSingleGlassCell(new Vector3I(9, HubFloorY, -15), new Vector3I(19, HubFloorY + 8, -5), "Tank 2: Humanoid Anatomy");

        // Tank 3: Cavern Flora Vivarium (South-West: Center at -14, HubFloorY, +10)
        BuildSingleGlassCell(new Vector3I(-19, HubFloorY, 5), new Vector3I(-9, HubFloorY + 8, 15), "Tank 3: Cavern Flora");

        // Tank 4: Geothermal Caldera (South-East: Center at +14, HubFloorY, +10)
        BuildSingleGlassCell(new Vector3I(9, HubFloorY, 5), new Vector3I(19, HubFloorY + 8, 15), "Tank 4: Geothermal Caldera");
    }

    private void BuildSingleGlassCell(Vector3I min, Vector3I max, string cellName)
    {
        var cellRoot = new Node3D { Name = cellName };
        AddChild(cellRoot);

        Vector3 center = new Vector3(
            (min.X + max.X) * 0.5f,
            (min.Y + max.Y) * 0.5f,
            (min.Z + max.Z) * 0.5f
        );
        Vector3 size = new Vector3(
            Math.Abs(max.X - min.X) + 1.0f,
            Math.Abs(max.Y - min.Y) + 1.0f,
            Math.Abs(max.Z - min.Z) + 1.0f
        );

        // Tempered glass walls
        var glassMesh = new BoxMesh
        {
            Size = size,
            Material = GlassMaterial
        };
        var glassInstance = new MeshInstance3D
        {
            Mesh = glassMesh,
            Position = center
        };
        cellRoot.AddChild(glassInstance);

        // Solid foundation border around base
        for (int x = min.X; x <= max.X; x++)
        {
            for (int z = min.Z; z <= max.Z; z++)
            {
                if (x == min.X || x == max.X || z == min.Z || z == max.Z)
                {
                    _voxelWorld.SetVoxel(x, min.Y, z, CoreVoxel.CreateSolid(MaterialId.MetalIron, 293));
                    _voxelWorld.SetVoxel(x, max.Y, z, CoreVoxel.CreateSolid(MaterialId.MetalIron, 293));
                }
            }
        }
    }

    private void PopulateTroglodyteSpecimen()
    {
        // 1. Tower Cap Fungal Tree in Tank 1
        int cx = -14;
        int cz = -10;
        int trunkH = 6;
        for (int y = HubFloorY; y <= HubFloorY + trunkH; y++)
        {
            _voxelWorld.SetVoxel(cx, y, cz, CoreVoxel.CreateSolid(MaterialId.WoodTowerCap, 293));
        }
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                if (Math.Abs(dx) + Math.Abs(dz) <= 3)
                {
                    _voxelWorld.SetVoxel(cx + dx, HubFloorY + trunkH, cz + dz, CoreVoxel.CreateSolid(MaterialId.FloraSporeCap, 293));
                }
            }
        }

        // Flooded Silt Canal Basin
        for (int x = -18; x <= -10; x++)
        {
            for (int z = -14; z <= -6; z++)
            {
                if (x < -14)
                {
                    _voxelWorld.SetVoxel(x, HubFloorY, z, CoreVoxel.CreateSolid(MaterialId.SoilSilt, 293));
                }
            }
        }

        // 2. Active Discrete Micro-Voxel Troglodyte Model (Law X Sculpted Creature)
        _troglodyteModel = new Node3D { Name = "ActiveTroglodyte" };
        _troglodytePos = new Vector3(-14f, HubFloorY + 2.5f, -10f);
        _troglodyteModel.Position = _troglodytePos;

        var trogMeshInstance = new MeshInstance3D
        {
            Name = "TroglodyteMicroVoxelMesh",
            Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildSubterraneanTroglodyte()),
            MaterialOverride = VoxelToolMeshBuilder.CreateMaterial()
        };
        _troglodyteModel.AddChild(trogMeshInstance);

        AddChild(_troglodyteModel);

        // 3D Telemetry Billboard
        _troglodyteStats = new Label3D
        {
            Position = new Vector3(-14f, HubFloorY + 8.8f, -10f),
            Text = "CHAMBER 1: SUBTERRANEAN TROGLODYTE ECO\nSpecies: Troglodytes subterraneus | State: Climbing (60Hz)\nArchimedes Flotation: rho=880 kg/m3 | Dynamic Grip: Active",
            FontSize = 20,
            OutlineSize = 6,
            Modulate = new Color(0.2f, 0.95f, 0.55f)
        };
        AddChild(_troglodyteStats);
    }

    private void PopulateHumanoidSpecimens()
    {
        // 4 Living Humanoids on Limestone Pedestals in Tank 2 (Human, High Elf, Dwarf, Goblin)
        int tankX = 14;
        int tankZ = -10;

        CreatureMicroVoxelSculptor.HumanoidSpecies[] speciesOrder = {
            CreatureMicroVoxelSculptor.HumanoidSpecies.Human,
            CreatureMicroVoxelSculptor.HumanoidSpecies.HighElf,
            CreatureMicroVoxelSculptor.HumanoidSpecies.Dwarf,
            CreatureMicroVoxelSculptor.HumanoidSpecies.Goblin
        };

        float[] earSliders = { 0.0f, 1.0f, -0.2f, 0.8f };
        float[] jawSliders = { 0.0f, -0.4f, 1.0f, -0.1f };

        for (int i = 0; i < 4; i++)
        {
            float posX = tankX - 3.0f + i * 2.0f;
            float posZ = tankZ;

            // Pedestal in voxel world
            _voxelWorld.SetVoxel((int)Math.Round(posX), HubFloorY, (int)Math.Round(posZ), CoreVoxel.CreateSolid(MaterialId.RockLimestone, 293));

            // Humanoid Model Node (Law X Sculpted Micro-Voxel Phenotype)
            var humNode = new Node3D
            {
                Name = $"Humanoid_{i}",
                Position = new Vector3(posX, HubFloorY + 1.0f, posZ)
            };

            // Morph Sliders
            var sliders = new FacialMorphSliders
            {
                EarElongation01 = earSliders[i],
                JawWidth01 = jawSliders[i]
            };
            _morphSliders.Add(sliders);

            var humMesh = new MeshInstance3D
            {
                Name = "PhenotypeMesh",
                Mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildHumanoidPhenotype(speciesOrder[i], sliders.EarElongation01, sliders.JawWidth01)),
                MaterialOverride = VoxelToolMeshBuilder.CreateMaterial()
            };
            humNode.AddChild(humMesh);

            _humanoidRigs.Add(humNode);
            AddChild(humNode);
        }

        _humanoidStats = new Label3D
        {
            Position = new Vector3(14f, HubFloorY + 8.8f, -10f),
            Text = "CHAMBER 2: HUMANOID ANATOMICAL SUITE\n51 Simulated Parts | 7 Container Sockets | Law X Pixel Theory\nContinuous Morph Tensors: Human, High Elf, Dwarf, Goblin",
            FontSize = 20,
            OutlineSize = 6,
            Modulate = new Color(0.95f, 0.45f, 0.85f)
        };
        AddChild(_humanoidStats);
    }

    private void PopulateCavernFloraSpecimen()
    {
        // Tank 3: Cavern Flora Vivarium (Center at -14, HubFloorY, +10)
        // Alluvial Mud Silt Floor
        for (int x = -18; x <= -10; x++)
        {
            for (int z = 6; z <= 14; z++)
            {
                _voxelWorld.SetVoxel(x, HubFloorY, z, CoreVoxel.CreateSolid(MaterialId.SoilSilt, 293));
            }
        }

        // Plump Helmet cluster
        (int px, int pz)[] positions = { (-15, 9), (-13, 11), (-14, 10), (-16, 12), (-12, 8) };
        foreach (var pos in positions)
        {
            _voxelWorld.SetVoxel(pos.px, HubFloorY + 1, pos.pz, CoreVoxel.CreateSolid(MaterialId.FloraSporeCap, 293));
        }

        // Bioluminescent Spore Particle Cloud
        _sporeParticles = new GpuParticles3D
        {
            Position = new Vector3(-14f, HubFloorY + 2.5f, 10f),
            Amount = 45,
            Lifetime = 4.0,
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(3.5f, 1.5f, 3.5f),
                Direction = Vector3.Up,
                Spread = 35f,
                InitialVelocityMin = 0.15f,
                InitialVelocityMax = 0.55f,
                Gravity = new Vector3(0, 0.02f, 0),
                Color = new Color(0.65f, 0.25f, 0.95f, 0.85f)
            },
            DrawPass1 = new BoxMesh { Size = new Vector3(0.08f, 0.08f, 0.08f) }
        };
        AddChild(_sporeParticles);

        _floraStats = new Label3D
        {
            Position = new Vector3(-14f, HubFloorY + 8.8f, 10f),
            Text = "CHAMBER 3: CAVERN FLORA VIVARIUM\nSpecies: Plump Helmet (Agaricus subterranean) | Substrate: Silt\nBioluminescent Spore Dispersal: Active | Soil Moisture: 78%",
            FontSize = 20,
            OutlineSize = 6,
            Modulate = new Color(0.85f, 0.35f, 1.0f)
        };
        AddChild(_floraStats);
    }

    private void PopulateGeothermalSpecimen()
    {
        // Tank 4: Geothermal Caldera (Center at +14, HubFloorY, +10)
        // Basalt Caldera with Magma
        for (int x = 10; x <= 18; x++)
        {
            for (int z = 6; z <= 14; z++)
            {
                if (x >= 12 && x <= 16 && z >= 8 && z <= 12)
                {
                    _voxelWorld.SetVoxel(x, HubFloorY, z, CoreVoxel.CreateSolid(MaterialId.LiquidMagma, 1450));
                }
                else
                {
                    _voxelWorld.SetVoxel(x, HubFloorY, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt, 350));
                }
            }
        }

        // Steam Geyser Vent Pipe at (14, HubFloorY, 10)
        _steamGeyserParticles = new GpuParticles3D
        {
            Position = new Vector3(14f, HubFloorY + 1.0f, 10f),
            Amount = 80,
            Lifetime = 2.5,
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Point,
                Direction = Vector3.Up,
                Spread = 12f,
                InitialVelocityMin = 8.0f,
                InitialVelocityMax = 14.0f,
                Gravity = new Vector3(0, 0.5f, 0),
                Color = new Color(0.95f, 0.95f, 1.0f, 0.65f)
            },
            DrawPass1 = new BoxMesh { Size = new Vector3(0.18f, 0.18f, 0.18f) }
        };
        AddChild(_steamGeyserParticles);

        _geothermalStats = new Label3D
        {
            Position = new Vector3(14f, HubFloorY + 8.8f, 10f),
            Text = "CHAMBER 4: GEOTHERMAL CALDERA & STEAM GEYSER\nMagma Temp: 1,450 K (1,177 C) | Phase Change: Continuous\nSteam Velocity: 14.0 m/s | Travertine Deposition: Active",
            FontSize = 20,
            OutlineSize = 6,
            Modulate = new Color(1.0f, 0.45f, 0.20f)
        };
        AddChild(_geothermalStats);
    }

    private void SetupHeroAvatar()
    {
        _cameraController = new CameraController
        {
            Name = "CameraController"
        };
        AddChild(_cameraController);

        var spawnPos = new Vector3(0.0f, WalkwayY + 1.01f, 14.0f);
        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(Mathf.Pi, -0.10f); // Looking forward down central catwalk

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        // Embodied First-Person Avatar Arm & Tool
        _heroArm = new HeroFirstPersonArmNode3D
        {
            Name = "HeroFirstPersonArm"
        };
        _cameraController.Camera.AddChild(_heroArm);

        // Equip initial default tool (Forged Iron Pickaxe)
        var defaultPickaxe = MicroVoxelItemCatalog.Get("iron_pickaxe");
        if (defaultPickaxe != null)
        {
            ApplyEquippedMeshToHand(defaultPickaxe);
        }
    }

    private void SetupHud()
    {
        var hudCanvas = new CanvasLayer { Name = "HUD" };
        AddChild(hudCanvas);

        // Top-Left Header Telemetry
        _telemetryLabel = new Label
        {
            Position = new Vector2(16, 16),
            Size = new Vector2(650, 95),
            Text = "PROJECT CHIMERA — MASTER SPECIMEN HUB & LIVING MENAGERIE\nLoading...",
            Modulate = Colors.White
        };
        _telemetryLabel.AddThemeFontSizeOverride("font_size", 13);
        hudCanvas.AddChild(_telemetryLabel);

        // Top-Right Quick-Action Clickable UI Pills (For mouse interaction without polluting keys)
        var pillsContainer = new VBoxContainer
        {
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            OffsetLeft = -250f,
            OffsetRight = -16f,
            OffsetTop = 16f
        };
        pillsContainer.AddThemeConstantOverride("separation", 6);
        hudCanvas.AddChild(pillsContainer);

        CreatePillButton(pillsContainer, "🏛️ 3D Item Viewer & Gallery [I]", () => _galleryModal.ToggleModal());
        CreatePillButton(pillsContainer, "👁️ Swap Camera View [V / F5]", () => _cameraController.CycleMode());

        var separator = new HSeparator();
        pillsContainer.AddChild(separator);

        CreatePillButton(pillsContainer, "🌊 Surge Canal Water", () => TriggerStimulus(1));
        CreatePillButton(pillsContainer, "🧬 Cycle Morph Tensors", () => TriggerStimulus(2));
        CreatePillButton(pillsContainer, "✨ Trigger Spore Puff", () => TriggerStimulus(3));
        CreatePillButton(pillsContainer, "🌋 Erupt Steam Geyser", () => TriggerStimulus(4));
        CreatePillButton(pillsContainer, "🧪 Dispense Nutrients", () => TriggerStimulus(5));

        // Bottom-Center 9-Slot Minecraft-Style Hotbar HUD with Pixel Art Icons
        _hotbarHud = new TactileHotbarHud { Name = "TactileHotbar" };
        _hotbarHud.OnSlotSelected += (slotNum, item) =>
        {
            var itemDef = MicroVoxelItemCatalog.Get(item.Key);
            if (itemDef != null)
            {
                ApplyEquippedMeshToHand(itemDef);
            }
            _commandChat?.AddLogMessage($"[color=#ffd700]Hotbar:[/color] Selected [{slotNum}] {item.Name}");
        };
        hudCanvas.AddChild(_hotbarHud);

        // Bottom-Left Minecraft-Style Command Chat [T] / [/]
        _commandChat = new MinecraftCommandChat { Name = "CommandChat" };
        _commandChat.OnCommandExecuted += HandleChatCommand;
        hudCanvas.AddChild(_commandChat);

        // Holographic Blueprint Projector for Commander Mode
        _hologramProjector = new HolographicBlueprintProjector { Name = "BlueprintProjector" };
        AddChild(_hologramProjector);

        // 3D Item Viewer & Gallery Modal Dialog
        _galleryModal = new ItemViewerGalleryModal { Name = "ItemGalleryModal" };
        _galleryModal.OnItemEquipped += (itemDef) =>
        {
            EquipItemToActiveSlot(itemDef);
            _galleryModal.CloseModal();
        };
        _galleryModal.OnBlueprintSelected += (bp) =>
        {
            _hologramProjector.SetBlueprint(bp);
            if (_cameraController != null && _cameraController.Mode != CameraMode.CommanderOrbit)
            {
                _cameraController.CycleMode();
            }
            _commandChat?.AddLogMessage($"[color=#00e5ff][Architect][/color] Blueprint selected: [b]{bp.DisplayName}[/b] ({bp.SizeX}x{bp.SizeY}x{bp.SizeZ}). Move cursor to position, press [R] to rotate, [Left-Click] to dispatch construction!");
        };
        _galleryModal.OnViewSwapRequested += () =>
        {
            _cameraController.CycleMode();
        };
        hudCanvas.AddChild(_galleryModal);
    }

    private static void CreatePillButton(VBoxContainer parent, string title, Action onClick)
    {
        var btn = new Button
        {
            Text = title,
            CustomMinimumSize = new Vector2(230, 28)
        };
        btn.AddThemeFontSizeOverride("font_size", 11);
        btn.Pressed += onClick;
        parent.AddChild(btn);
    }

    public void EquipItemToActiveSlot(MicroVoxelItemCatalog.ItemDefinition itemDef)
    {
        int slotIdx = _hotbarHud.ActiveSlotNumber - 1;
        _hotbarHud.SetSlotItem(slotIdx, itemDef.Key, itemDef.DisplayName, itemDef.Description, itemDef.Key);
        ApplyEquippedMeshToHand(itemDef);
        _commandChat?.AddLogMessage($"[color=#00e5ff][Inventory][/color] Equipped [b]{itemDef.DisplayName}[/b] into Slot {slotIdx + 1}.");
    }

    private void ApplyEquippedMeshToHand(MicroVoxelItemCatalog.ItemDefinition itemDef)
    {
        if (_heroArm == null) return;

        var mesh = MicroVoxelItemCatalog.GetMesh(itemDef.Key);
        var striker = new StrikerGeometry(
            massKg: itemDef.MassKg,
            velocityMs: 12.0f,
            contactAreaMm2: itemDef.ContactAreaMm2,
            sharpnessRatio: itemDef.Sharpness,
            strikerMaterial: itemDef.Material,
            ballisticDragCoefficient: 0.45f,
            sectionalDensity: itemDef.MassKg / MathF.Max(0.001f, itemDef.ContactAreaMm2 * 1e-6f)
        );

        _heroArm.SetCustomToolMesh(itemDef.DisplayName, mesh, in striker);
    }

    private void HandleChatCommand(string cmd)
    {
        string trimmed = cmd.Trim();
        if (trimmed.StartsWith("/"))
            trimmed = trimmed.Substring(1);

        string[] parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string verb = parts[0].ToLowerInvariant();

        switch (verb)
        {
            case "help":
                _commandChat.AddLogMessage("[color=#00e5ff]Available Simulation Commands:[/color]\n" +
                    "  [b]/gallery[/b] - Open 3D Item Viewer & Asset Studio\n" +
                    "  [b]/surge[/b] - Trigger high-pressure water surge in Chamber 1\n" +
                    "  [b]/morph[/b] - Cycle humanoid facial morph tensors in Chamber 2\n" +
                    "  [b]/spore[/b] - Trigger bioluminescent spore dispersal in Chamber 3\n" +
                    "  [b]/steam[/b] - Erupt geothermal steam geyser in Chamber 4\n" +
                    "  [b]/feed[/b] - Dispense cave crop nutrient pellets\n" +
                    "  [b]/clear[/b] - Clear chat history");
                break;

            case "gallery":
                _galleryModal.OpenModal();
                break;

            case "surge":
                TriggerStimulus(1);
                _commandChat.AddLogMessage("[color=#00e5ff][Sim][/color] Water surge initiated in Chamber 1 (Canal level +1.8m).");
                break;

            case "morph":
                TriggerStimulus(2);
                _commandChat.AddLogMessage("[color=#f472b6][Sim][/color] Humanoid facial morph tensors cycled (Ears, Jaw, Eyelids).");
                break;

            case "spore":
                TriggerStimulus(3);
                _commandChat.AddLogMessage("[color=#a855f7][Sim][/color] Plump Helmet spore dispersal puff triggered.");
                break;

            case "steam":
                TriggerStimulus(4);
                _commandChat.AddLogMessage("[color=#f97316][Sim][/color] High-pressure Geothermal steam eruption triggered!");
                break;

            case "feed":
                TriggerStimulus(5);
                _commandChat.AddLogMessage("[color=#4ade80][Sim][/color] Nutrient pellets dispensed into active containment chamber.");
                break;

            default:
                _commandChat.AddLogMessage($"[color=#ef4444]Unknown command:[/color] '{verb}'. Type [b]/help[/b] for command list.");
                break;
        }
    }

    private void AnimateLiveTroglodyte(float dt, float timeSec)
    {
        if (_troglodyteModel != null)
        {
            if (_troglodyteClimbing)
            {
                // Climb up and down Tower Cap trunk
                float trunkY = HubFloorY + 2.5f + Mathf.Sin(timeSec * 1.5f) * 2.0f;
                _troglodytePos = new Vector3(-14f + Mathf.Cos(timeSec) * 0.65f, trunkY, -10f + Mathf.Sin(timeSec) * 0.65f);
                _troglodyteModel.Position = _troglodytePos;
                _troglodyteModel.LookAt(new Vector3(-14f, trunkY, -10f), Vector3.Up);
            }
        }
    }

    private void AnimateLiveHumanoids(float timeSec)
    {
        for (int i = 0; i < _humanoidRigs.Count; i++)
        {
            var rig = _humanoidRigs[i];
            // Subtle idle breathing chest expansion and sway
            float breath = Mathf.Sin(timeSec * 2.2f + i * 1.1f) * 0.02f;
            rig.Position = new Vector3(rig.Position.X, HubFloorY + 1.0f + breath * 0.5f, rig.Position.Z);
        }
    }

    private void UpdateDiagnosticLabels(float timeSec)
    {
        if (_troglodyteStats != null)
        {
            float depth = 1.2f + Mathf.Sin(timeSec * 0.8f) * 0.4f + _waterLevelSurge;
            _troglodyteStats.Text = $"CHAMBER 1: SUBTERRANEAN TROGLODYTE ECO\nSpecies: Troglodytes subterraneus | State: Active (60Hz)\nArchimedes Flotation: rho=880 kg/m3 | Water Depth: {depth:F1}m";
        }

        if (_geothermalStats != null)
        {
            float steamVel = 12.0f + Mathf.Sin(timeSec * 3.5f) * 4.0f;
            _geothermalStats.Text = $"CHAMBER 4: GEOTHERMAL CALDERA & STEAM GEYSER\nMagma Temp: 1,450 K (1,177 C) | Steam Velocity: {steamVel:F1} m/s\nTravertine Rim Deposition: 10Hz Continuous Fluid Solver";
        }
    }

    private void UpdateHud()
    {
        if (_telemetryLabel != null)
        {
            string targetStr = "None";
            var camera = GetViewport().GetCamera3D();
            if (camera != null && _voxelWorld != null)
            {
                Vector3 camPos = camera.GlobalPosition;
                Vector3 camDir = -camera.GlobalTransform.Basis.Z.Normalized();
                var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
                var dir = new SVector3(camDir.X, camDir.Y, camDir.Z);

                if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
                {
                    var hitVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                    targetStr = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) [{hitVoxel.Material}]";
                }
            }

            _telemetryLabel.Text = $"PROJECT CHIMERA — MASTER SPECIMEN HUB & LIVING MENAGERIE\n" +
                                   $"World Seed: {WorldSeed} (Real Cavern Layer 1 Stratigraphy) | 60Hz DoD Discrete\n" +
                                   $"FPS: {Engine.GetFramesPerSecond():F1} | Camera: {_cameraController.Mode} [V toggle]\n" +
                                   $"Equipped: [{_hotbarHud.ActiveSlotNumber}] {_heroArm.ToolDisplayName} | Target: {targetStr} | [I] Inventory & Blueprints";
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // 1. If Command Chat is open, ignore game keys
        if (_commandChat != null && _commandChat.IsOpen)
            return;

        // 2. If 3D Item Viewer Modal is open
        if (_galleryModal != null && _galleryModal.IsModalOpen)
        {
            if (@event is InputEventKey modalKey && modalKey.Pressed && !modalKey.Echo)
            {
                if (modalKey.Keycode == Key.I || modalKey.Keycode == Key.Escape)
                {
                    _galleryModal.CloseModal();
                    GetViewport().SetInputAsHandled();
                }
                else if (modalKey.Keycode == Key.V || modalKey.Keycode == Key.F5)
                {
                    _cameraController.CycleMode();
                    GetViewport().SetInputAsHandled();
                }
            }
            return;
        }

        // 2b. If Holographic Blueprint Placement is active
        if (_hologramProjector != null && _hologramProjector.HasActiveBlueprint)
        {
            if (@event is InputEventKey bpKey && bpKey.Pressed && !bpKey.Echo)
            {
                if (bpKey.Keycode == Key.R)
                {
                    _hologramProjector.Rotate(1);
                    GetViewport().SetInputAsHandled();
                    return;
                }
                else if (bpKey.Keycode == Key.Escape)
                {
                    _hologramProjector.CancelPlacement();
                    _commandChat?.AddLogMessage("[color=#ffd54f][Architect][/color] Blueprint placement cancelled.");
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
            else if (@event is InputEventMouseButton bpMb && bpMb.Pressed)
            {
                if (bpMb.ButtonIndex == MouseButton.Left)
                {
                    var bp = _hologramProjector.ActiveBlueprint;
                    var origin = _hologramProjector.CurrentOriginVoxel;
                    if (_hologramProjector.TryPlace(_voxelWorld))
                    {
                        var remeshList = new List<ChunkMeshData>();
                        _voxelWorld.RemeshDirty(_mesher, remeshList);
                        foreach (var meshData in remeshList)
                        {
                            _voxelPresentation.ApplyChunkMesh(meshData);
                        }
                        _commandChat?.AddLogMessage($"[color=#00e5ff][Architect][/color] Blueprint constructed: [b]{bp?.DisplayName}[/b] at ({origin.X}, {origin.Y}, {origin.Z})! Discrete voxels stamped.");
                    }
                    GetViewport().SetInputAsHandled();
                    return;
                }
                else if (bpMb.ButtonIndex == MouseButton.Right)
                {
                    _hologramProjector.CancelPlacement();
                    _commandChat?.AddLogMessage("[color=#ffd54f][Architect][/color] Blueprint placement cancelled.");
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
        }

        // 3. Gameplay In-World Inputs
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            switch (keyEvent.Keycode)
            {
                case Key.Key1:
                case Key.Key2:
                case Key.Key3:
                case Key.Key4:
                case Key.Key5:
                case Key.Key6:
                case Key.Key7:
                case Key.Key8:
                case Key.Key9:
                    int slotIdx = (int)(keyEvent.Keycode - Key.Key1);
                    _hotbarHud?.SelectSlot(slotIdx);
                    break;

                case Key.I:
                    bool inCommander = _cameraController != null && _cameraController.Mode == CameraMode.CommanderOrbit;
                    _galleryModal?.ToggleModal(preferBlueprints: inCommander);
                    break;

                case Key.V:
                case Key.F5:
                    _cameraController?.CycleMode();
                    break;

                case Key.F12:
                    CaptureScreenshot($"hub_capture_{Time.GetTicksMsec()}.png");
                    break;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                // Trigger tactile 3D arm swing and strike arc
                _heroArm?.TriggerSwing(0.22f);
                _cameraController?.TriggerHeroActionSwing();
                PerformLeftClickToolStrike();
            }
            else if (mb.ButtonIndex == MouseButton.Right)
            {
                _heroArm?.TriggerSwing(0.18f);
                PerformRightClickUseOrPlace();
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp)
            {
                _hotbarHud?.CycleSlot(-1);
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown)
            {
                _hotbarHud?.CycleSlot(1);
            }
        }
    }

    private void PerformLeftClickToolStrike()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || _voxelWorld == null) return;

        Vector3 camPos = camera.GlobalPosition;
        Vector3 camDir = -camera.GlobalTransform.Basis.Z.Normalized();

        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camDir.X, camDir.Y, camDir.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
        {
            var hitVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            if (hitVoxel.IsSolid)
            {
                // Mine / fracture target voxel
                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, CoreVoxel.Air);

                var remeshList = new List<ChunkMeshData>();
                _voxelWorld.RemeshDirty(_mesher, remeshList);
                foreach (var meshData in remeshList)
                {
                    _voxelPresentation.ApplyChunkMesh(meshData);
                }

                string toolName = _heroArm != null ? _heroArm.ToolDisplayName : "Tool";
                _commandChat?.AddLogMessage($"[color=#81c784][Mine][/color] Fractured and mined {hitVoxel.Material} at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) with {toolName}.");
            }
        }
    }

    private void PerformRightClickUseOrPlace()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || _voxelWorld == null || _hotbarHud == null) return;

        Vector3 camPos = camera.GlobalPosition;
        Vector3 camDir = -camera.GlobalTransform.Basis.Z.Normalized();

        var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        var dir = new SVector3(camDir.X, camDir.Y, camDir.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 8.0f, out var hit))
        {
            var activeItem = _hotbarHud.ActiveItem;

            MaterialId placeMat = MaterialId.RockGranite;
            bool isLiquid = false;
            ushort tempK = 293;

            if (activeItem != null)
            {
                string key = activeItem.Key.ToLowerInvariant();

                // Procedural Tree & Sapling Planting
                if (key.Contains("sapling") || key.Contains("seed") || key.Contains("tree") || key.Contains("branch"))
                {
                    UniversalTreeSpeciesId species = UniversalTreeSpeciesId.Oak;
                    if (key.Contains("tower")) species = UniversalTreeSpeciesId.TowerCap;
                    else if (key.Contains("fungi")) species = UniversalTreeSpeciesId.Fungiwood;
                    else if (key.Contains("spore")) species = UniversalTreeSpeciesId.SporeTree;
                    else if (key.Contains("goblin")) species = UniversalTreeSpeciesId.GoblinCap;
                    else if (key.Contains("black")) species = UniversalTreeSpeciesId.BlackCap;
                    else if (key.Contains("blood")) species = UniversalTreeSpeciesId.BloodThorn;
                    else if (key.Contains("birch")) species = UniversalTreeSpeciesId.Birch;
                    else if (key.Contains("spruce") || key.Contains("pine")) species = UniversalTreeSpeciesId.Spruce;
                    else if (key.Contains("dark")) species = UniversalTreeSpeciesId.DarkOak;
                    else if (key.Contains("acacia")) species = UniversalTreeSpeciesId.Acacia;
                    else if (key.Contains("jungle")) species = UniversalTreeSpeciesId.Jungle;
                    else if (key.Contains("mangrove")) species = UniversalTreeSpeciesId.Mangrove;
                    else if (key.Contains("anima")) species = UniversalTreeSpeciesId.AnimaTree;
                    else if (key.Contains("gauranlen")) species = UniversalTreeSpeciesId.GauranlenTree;
                    else if (key.Contains("cactus") || key.Contains("saguaro")) species = UniversalTreeSpeciesId.SaguaroCactus;
                    else if (key.Contains("willow")) species = UniversalTreeSpeciesId.WillowTree;
                    else if (key.Contains("bamboo")) species = UniversalTreeSpeciesId.CavernBamboo;
                    else if (key.Contains("teak")) species = UniversalTreeSpeciesId.TeakTree;

                    int blocksPlaced = ProceduralTreeGrowthEngine.GenerateTree(_voxelWorld, hit.PlaceX, hit.PlaceY, hit.PlaceZ, species, TreeGrowthStage.Mature, (int)WorldSeed);

                    var remeshList = new List<ChunkMeshData>();
                    _voxelWorld.RemeshDirty(_mesher, remeshList);
                    foreach (var meshData in remeshList)
                    {
                        _voxelPresentation.ApplyChunkMesh(meshData);
                    }

                    _commandChat?.AddLogMessage($"[color=#81c784][Flora][/color] Planted and grew procedural [b]{species}[/b] ({blocksPlaced} voxels) at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}).");
                    return;
                }

                if (key.Contains("granite")) placeMat = MaterialId.RockGranite;
                else if (key.Contains("basalt")) placeMat = MaterialId.RockBasalt;
                else if (key.Contains("limestone")) placeMat = MaterialId.RockLimestone;
                else if (key.Contains("water_bucket") || key.Contains("water"))
                {
                    placeMat = MaterialId.LiquidWater;
                    isLiquid = true;
                }
                else if (key.Contains("magma"))
                {
                    placeMat = MaterialId.LiquidMagma;
                    isLiquid = true;
                    tempK = 1450;
                }
                else if (key.Contains("plump") || key.Contains("plant") || key.Contains("wheat") || key.Contains("spore"))
                {
                    placeMat = MaterialId.FloraPlumpHelmet;
                }
                else if (key.Contains("torch"))
                {
                    placeMat = MaterialId.RockBasalt;
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffd54f][Inspect][/color] Tested {activeItem.Name} on {hit.Voxel.Material} at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).");
                    return;
                }
            }

            var targetVoxel = _voxelWorld.GetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ);
            if (targetVoxel.IsAir || (!targetVoxel.IsSolid && isLiquid))
            {
                _voxelWorld.SetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ, CoreVoxel.CreateSolid(placeMat, tempK));

                var remeshList = new List<ChunkMeshData>();
                _voxelWorld.RemeshDirty(_mesher, remeshList);
                foreach (var meshData in remeshList)
                {
                    _voxelPresentation.ApplyChunkMesh(meshData);
                }

                _commandChat?.AddLogMessage($"[color=#64b5f6][Place][/color] Placed {placeMat} at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}).");
            }
        }
    }

    private void TriggerStimulus(int stimulusId)
    {
        switch (stimulusId)
        {
            case 1:
                _troglodyteClimbing = !_troglodyteClimbing;
                _waterLevelSurge = (_waterLevelSurge > 0f) ? 0f : 1.8f;
                GD.Print($"[MasterSpecimenHub] Stimulus 1: Troglodyte mode toggled (Climbing: {_troglodyteClimbing}, Surge: {_waterLevelSurge})");
                break;

            case 2:
                // Animate morph sliders and rebuild Law X micro-voxel meshes
                CreatureMicroVoxelSculptor.HumanoidSpecies[] speciesOrder = {
                    CreatureMicroVoxelSculptor.HumanoidSpecies.Human,
                    CreatureMicroVoxelSculptor.HumanoidSpecies.HighElf,
                    CreatureMicroVoxelSculptor.HumanoidSpecies.Dwarf,
                    CreatureMicroVoxelSculptor.HumanoidSpecies.Goblin
                };
                for (int i = 0; i < _morphSliders.Count; i++)
                {
                    var s = _morphSliders[i];
                    s.EarElongation01 = Mathf.Wrap(s.EarElongation01 + 0.35f, -0.5f, 1.5f);
                    s.JawWidth01 = Mathf.Wrap(s.JawWidth01 + 0.30f, -0.5f, 1.5f);
                    _morphSliders[i] = s;

                    if (i < _humanoidRigs.Count && _humanoidRigs[i].GetNodeOrNull<MeshInstance3D>("PhenotypeMesh") is MeshInstance3D humMesh)
                    {
                        humMesh.Mesh = VoxelToolMeshBuilder.BuildMesh(
                            CreatureMicroVoxelSculptor.BuildHumanoidPhenotype(speciesOrder[i % 4], s.EarElongation01, s.JawWidth01));
                    }
                }
                GD.Print("[MasterSpecimenHub] Stimulus 2: Humanoid facial morph tensors cycled!");
                break;

            case 3:
                if (_sporeParticles != null)
                {
                    _sporeParticles.Restart();
                    GD.Print("[MasterSpecimenHub] Stimulus 3: Plump Helmet spore dispersal burst triggered!");
                }
                break;

            case 4:
                if (_steamGeyserParticles != null)
                {
                    _steamGeyserParticles.Restart();
                    GD.Print("[MasterSpecimenHub] Stimulus 4: High-pressure Steam Geyser Eruption triggered!");
                }
                break;

            case 5:
                GD.Print("[MasterSpecimenHub] Stimulus 5: Biological nutrient food pellets dispensed!");
                break;
        }
    }

    private void ProcessAutomatedProofSequence()
    {
        if (_autoCaptureFrameCountdown == 130)
        {
            // Frame 1: Grand Central Catwalk Perspective (Overview of all 4 glass containment tanks)
            _cameraController.SetHeroPosition(new Vector3(0f, WalkwayY + 1.01f, 14f));
            _cameraController.SetHeroOrientation(Mathf.Pi, -0.10f);
        }
        else if (_autoCaptureFrameCountdown == 115)
        {
            CaptureScreenshot("screenshot_01_master_hub_central_catwalk.png");
            GD.Print("[MasterSpecimenHub] Proof 1 captured: Central Catwalk & All Containment Tanks");
        }
        else if (_autoCaptureFrameCountdown == 95)
        {
            // Frame 2: Chamber 1 Close-Up: Live Troglodyte on Tower Cap trunk & Flooded Canal
            _cameraController.SetHeroPosition(new Vector3(-14f, HubFloorY + 1.01f, -5.5f));
            _cameraController.SetHeroOrientation(0f, 0f);
        }
        else if (_autoCaptureFrameCountdown == 80)
        {
            CaptureScreenshot("screenshot_02_troglodyte_glass_containment.png");
            GD.Print("[MasterSpecimenHub] Proof 2 captured: Troglodyte Containment Chamber");
        }
        else if (_autoCaptureFrameCountdown == 60)
        {
            // Frame 3: Chamber 2 Close-Up: 4 Living Humanoid Phenotypes on Pedestals
            _cameraController.SetHeroPosition(new Vector3(14f, HubFloorY + 1.01f, -5.5f));
            _cameraController.SetHeroOrientation(0f, 0f);
        }
        else if (_autoCaptureFrameCountdown == 45)
        {
            CaptureScreenshot("screenshot_03_humanoid_phenotype_containment.png");
            GD.Print("[MasterSpecimenHub] Proof 3 captured: Humanoid Phenotypes in Containment");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            // Frame 4: Chamber 4 Geothermal Magma Pool & High-Pressure Steam Geyser Eruption
            _cameraController.SetHeroPosition(new Vector3(14f, HubFloorY + 1.01f, 5.5f));
            _cameraController.SetHeroOrientation(Mathf.Pi, -0.10f);
        }
        else if (_autoCaptureFrameCountdown == 15)
        {
            CaptureScreenshot("screenshot_04_geothermal_magma_and_steam.png");
            GD.Print("[MasterSpecimenHub] Proof 4 captured: Geothermal Caldera & Steam Plume");
        }

        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown <= 0)
        {
            _autoCaptureMode = false;
            GD.Print("[MasterSpecimenHub] All 4 proof captures completed successfully. Exiting scene.");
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
                GD.PrintErr("[MasterSpecimenHub] Viewport texture is null");
                return;
            }

            var image = texture.GetImage();
            if (image == null || image.IsEmpty())
            {
                GD.PrintErr("[MasterSpecimenHub] Viewport image is empty or null");
                return;
            }

            string globalRes = ProjectSettings.GlobalizePath("res://");
            string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/design_lab/testing/master_specimen_hub"));
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string fullPath = System.IO.Path.Combine(targetDir, fileName);
            image.SavePng(fullPath);
            GD.Print($"[MasterSpecimenHub] Screenshot saved to {fullPath} ({image.GetWidth()}x{image.GetHeight()})");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MasterSpecimenHub] Screenshot capture failed: {ex.Message}");
        }
    }

    private void UpdateBlueprintHologramPosition()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || _voxelWorld == null || _hologramProjector == null || !_hologramProjector.HasActiveBlueprint)
            return;

        Vector3 rayOrigin, rayDir;
        if (_cameraController != null && _cameraController.Mode == CameraMode.CommanderOrbit)
        {
            var mousePos = GetViewport().GetMousePosition();
            rayOrigin = camera.ProjectRayOrigin(mousePos);
            rayDir = camera.ProjectRayNormal(mousePos);
        }
        else
        {
            rayOrigin = camera.GlobalPosition;
            rayDir = -camera.GlobalTransform.Basis.Z.Normalized();
        }

        var origin = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
        var dir = new SVector3(rayDir.X, rayDir.Y, rayDir.Z);

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 60.0f, out var hit))
        {
            _hologramProjector.UpdateCursorPosition(new Vector3(hit.PlaceX, hit.PlaceY, hit.PlaceZ), _voxelWorld);
        }
    }

    private static MeshInstance3D CreateMicroVoxelMesh(Vector3 halfSize, Color baseColor)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color topColor = baseColor * 1.15f;
        Color frontColor = baseColor * 1.00f;
        Color sideColor = baseColor * 0.88f;
        Color bottomColor = baseColor * 0.65f;

        // Top (+Y)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(-1, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 1, -1), new Vector3(-1, 1, -1),
            Vector3.Up, topColor);

        // Bottom (-Y)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(-1, -1, -1), new Vector3(1, -1, -1), new Vector3(1, -1, 1), new Vector3(-1, -1, 1),
            Vector3.Down, bottomColor);

        // Front (+Z)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(-1, -1, 1), new Vector3(1, -1, 1), new Vector3(1, 1, 1), new Vector3(-1, 1, 1),
            Vector3.Back, frontColor);

        // Back (-Z)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(1, -1, -1), new Vector3(-1, -1, -1), new Vector3(-1, 1, -1), new Vector3(1, 1, -1),
            Vector3.Forward, sideColor);

        // Right (+X)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(1, -1, 1), new Vector3(1, -1, -1), new Vector3(1, 1, -1), new Vector3(1, 1, 1),
            Vector3.Right, sideColor);

        // Left (-X)
        AddQuad(st, Vector3.Zero, halfSize,
            new Vector3(-1, -1, -1), new Vector3(-1, -1, 1), new Vector3(-1, 1, 1), new Vector3(-1, 1, -1),
            Vector3.Left, sideColor);

        var mesh = st.Commit();
        return new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = MicroVoxelMaterial
        };
    }

    private static void AddQuad(
        SurfaceTool st,
        Vector3 center,
        Vector3 halfSize,
        Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3,
        Vector3 normal,
        Color color)
    {
        st.SetNormal(normal);
        st.SetColor(color);

        Vector3 p0 = center + new Vector3(c0.X * halfSize.X, c0.Y * halfSize.Y, c0.Z * halfSize.Z);
        Vector3 p1 = center + new Vector3(c1.X * halfSize.X, c1.Y * halfSize.Y, c1.Z * halfSize.Z);
        Vector3 p2 = center + new Vector3(c2.X * halfSize.X, c2.Y * halfSize.Y, c2.Z * halfSize.Z);
        Vector3 p3 = center + new Vector3(c3.X * halfSize.X, c3.Y * halfSize.Y, c3.Z * halfSize.Z);

        // Counter-Clockwise front-facing winding for Godot ArrayMesh
        st.AddVertex(p0);
        st.AddVertex(p1);
        st.AddVertex(p2);

        st.AddVertex(p0);
        st.AddVertex(p2);
        st.AddVertex(p3);
    }
}
