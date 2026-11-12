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
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Dedicated Real-Seed 3D Interactive Proving Ground for Chimera Design Lab Scenario 07:
/// - 3D Subterranean Fog of War, Autonomous Colony Scouts, Top-Down 2D HUD Minimap & Anti-Cheat Occlusion.
/// - 100% Authentic Procedural Seed Terrain (Seed: 1337UL) via GeologicalStratigraphyGenerator and DfCavernStratigraphyGenerator.
/// - Zero Hardcoded Boxes: Rolling surface topography, natural rock strata (granite, limestone, basalt), and subterranean caverns.
/// - First-Person Hero Avatar Kinematics with Natural Unobstructed Vision (no artificial shader darkening in 1st person).
/// - 3 Friendly Autonomous Colony NPC Scouts ("Bron", "Thrain", "Vond") with HumanoidVoxelRigNode wander locomotion,
///   serving as shared exploration probes that continuously expand colony knowledge.
/// - Top-Down 2D HUD Minimap:
///   * Unexplored columns shrouded in solid black (#05070A).
///   * Explored columns without active units rendered in muted, desaturated topographical elevation tint (cloudy day memory).
///   * Active vision circles radiating from Hero and friendly scouts illuminated in vibrant real-time colors.
///   * Dynamic overlay markers for Hero (heading chevron), friendly scouts (green dots with labels), and stationary torches (amber diamonds).
/// - Universal Camera Swap Key [V]:
///   * Hero First-Person: Unobstructed natural sight for immersive walking/mining.
///   * Commander Orbit: Strategic colony overview with [Q/E] Z-slicing. Undiscovered subterranean rock renders as
///     deep pitch-black cutaway stone (#08080A), preventing players from scouting unmined caverns and ores.
/// - Multi-Benefit Meshing Cull: 100% undiscovered subterranean chunks skip GPU meshing to preserve VRAM.
/// </summary>
public partial class FogOfWarProvingGround : Node3D
{
    private const ulong WorldSeed = 1337UL;

    // Procedural multi-chunk bounds (7x7 chunks in XZ, 4 chunks in Y: world X in [-48, 63], Z in [-48, 63], Y in [-16, 47])
    private const int MinChunkX = -3;
    private const int MaxChunkX = 3;
    private const int MinChunkY = -1;
    private const int MaxChunkY = 2;
    private const int MinChunkZ = -3;
    private const int MaxChunkZ = 3;

    // Minimap dimensions (112x112 voxels, exactly 1 pixel per meter)
    private const int MapWorldMinX = MinChunkX * 16; // -48
    private const int MapWorldMinZ = MinChunkZ * 16; // -48
    private const int MapSize = (MaxChunkX - MinChunkX + 1) * 16; // 112

    // 3D Fog volume bounding dimensions
    private const int FogDimX = 112;
    private const int FogDimY = 64;
    private const int FogDimZ = 112;
    private const int FogMinX = -48;
    private const int FogMinY = -16;
    private const int FogMinZ = -48;

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private SubterraneanFogOfWarEngine _fowEngine = null!;
    private GeologicalStratigraphyGenerator _stratigraphy = null!;
    private DfCavernStratigraphyGenerator _cavernGen = null!;
    private KinematicBodyState _heroKinematicBody;

    // 3D Fog Texture & Shader Material
    private ImageTexture3D _fogTexture3D = null!;
    private ShaderMaterial _fogShaderMaterial = null!;
    private float _sliceY = 48.0f;
    private bool _debugRevealAll = false;

    // 3 Friendly Autonomous Colony NPC Scouts
    private sealed class ColonyScout
    {
        public string Name = "";
        public Node3D RootNode = null!;
        public HumanoidVoxelRigNode RigNode = null!;
        public Label3D Nameplate = null!;
        public Vector3 Position;
        public Vector3 TargetPosition;
        public Vector3 Velocity;
        public float Yaw;
        public float WalkSwingPhase;
        public float RetargetTimer;
        public Color MinimapColor = new(0.2f, 1.0f, 0.3f);
    }

    private readonly List<ColonyScout> _scouts = new();
    private readonly Random _rng = new(1337);

    // Stationary torches placed by player [F]
    private readonly List<Vector3I> _placedTorches = new();

    // 2D HUD Minimap Components
    private Image _minimapImage = null!;
    private ImageTexture _minimapTexture = null!;
    private TextureRect _minimapTextureRect = null!;
    private Control _minimapOverlay = null!;
    private PanelContainer _minimapCard = null!;
    private Label _minimapTelemetryLabel = null!;

    // Tactical Building & Mining
    private readonly (MaterialId id, string name)[] _palette = new[]
    {
        (MaterialId.RockGranite, "1: Granite"),
        (MaterialId.RockLimestone, "2: Limestone"),
        (MaterialId.RockBasalt, "3: Basalt"),
        (MaterialId.MetalGold, "4: Gold Ore"),
        (MaterialId.MetalAdamantine, "5: Adamantine"),
        (MaterialId.SoilLoam, "6: Fertile Loam")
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

    // 10Hz LOS & Minimap Update Timer
    private float _losTimer = 0.0f;
    private const float LosInterval = 0.10f; // 10Hz

    // Automated Proof Capture Harness
    private bool _autoCaptureMode = false;
    private int _autoCaptureFrameCountdown = 110;

    public override void _Ready()
    {
        // 1. Setup Environment & Natural Sun Lighting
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

        // 4. Generate 100% Authentic Procedural Seed Terrain & Caverns (Seed: 1337)
        GenerateProceduralSeedTerrain();

        // 5. Setup First-Person Character Avatar & Camera Controller
        SetupHeroAvatar();

        // 6. Spawn 3 Friendly Autonomous Colony NPC Scouts
        SetupFriendlyColonyScouts();

        // 7. Setup 3D Fog of War Shader & 3D Texture (Active in Commander Orbit, Disabled in 1st Person)
        SetupFogOfWarShader();

        // 8. Setup 3D Voxel Placement Preview Wireframe Cursor
        SetupPlacementPreview();

        // 9. Build Interactive On-Screen HUD with Top-Down 2D Minimap
        SetupHud();

        // 10. Initial LOS step & chunk meshing
        UpdateLineOfSightAndMinimap();
        RemeshWorldWithFilter();

        // 11. Check CLI arguments for automated proof capture
        CheckAutoCaptureArgs();

        GD.Print("[FogOfWarProvingGround] Scenario 07 loaded successfully (Real Seed: 1337, Procedural Terrain & Caverns)!");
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
                _autoCaptureFrameCountdown = 110;
                GD.Print("[FogOfWarProvingGround] Automated CLI proof capture active! Will record frames and exit.");
                break;
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        // 1. Update Hero Avatar Kinematics
        if (_cameraController != null && _voxelWorld != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // 2. Update Autonomous Colony Scouts
        UpdateScouts(dt);

        // 3. Run 10Hz Line of Sight & Minimap refresh
        _losTimer += dt;
        if (_losTimer >= LosInterval)
        {
            _losTimer = 0.0f;
            UpdateLineOfSightAndMinimap();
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
            Position = new Vector3(30, 60, 40),
            RotationDegrees = new Vector3(-50, 35, 0),
            ShadowEnabled = true,
            LightColor = new Color(1.0f, 0.96f, 0.90f),
            LightEnergy = 1.25f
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
                        SkyTopColor = new Color(0.20f, 0.45f, 0.88f),
                        SkyHorizonColor = new Color(0.70f, 0.80f, 0.95f),
                        GroundBottomColor = new Color(0.12f, 0.15f, 0.18f),
                        GroundHorizonColor = new Color(0.55f, 0.65f, 0.78f)
                    }
                },
                AmbientLightColor = new Color(0.45f, 0.50f, 0.60f),
                AmbientLightEnergy = 0.80f
            }
        };
        AddChild(worldEnv);
    }

    private void GenerateProceduralSeedTerrain()
    {
        _stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: WorldSeed);
        _cavernGen = new DfCavernStratigraphyGenerator(worldSeed: WorldSeed, cavernScale: 1.0f);

        var minRegion = new ChunkCoord(MinChunkX, MinChunkY, MinChunkZ);
        var maxRegion = new ChunkCoord(MaxChunkX, MaxChunkY, MaxChunkZ);

        // 1. Generate solid surface geological stratigraphy (granite, limestone, basalt, soil loam)
        _voxelWorld.GenerateRegion(_stratigraphy, minRegion, maxRegion);

        // 2. Carve authentic Dwarf Fortress 3-tier subterranean caverns beneath surface
        var minCavern = new ChunkCoord(MinChunkX, MinChunkY, MinChunkZ);
        var maxCavern = new ChunkCoord(MaxChunkX, 1, MaxChunkZ);
        CavernRegionCarver.CarveRegion(_voxelWorld, _cavernGen, minCavern, maxCavern);

        // 3. Seed surface sky visibility: outdoor terrain at or above (surfY - 1) is ExploredFog,
        // while underground cavern chambers and deep rock remain 100% Undiscovered (State 0)!
        for (int cx = MinChunkX; cx <= MaxChunkX; cx++)
        {
            for (int cz = MinChunkZ; cz <= MaxChunkZ; cz++)
            {
                for (int cy = MinChunkY; cy <= MaxChunkY; cy++)
                {
                    var coord = new ChunkCoord(cx, cy, cz);
                    _fowEngine.SeedSurfaceVisibilityForChunk(coord, _stratigraphy);
                }
            }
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
        _cameraController.ModeChanged += OnCameraModeChanged;

        // Resolve safe grounded surface spawn point via SpawnPointResolver with solid footing and 2-block open-air headroom
        SVector3 safeSpawn = SpawnPointResolver.FindSafeSurfaceSpawn(_stratigraphy, WorldSeed, 32);
        Vector3 spawnPos = new(safeSpawn.X, safeSpawn.Y + 0.05f, safeSpawn.Z);

        _cameraController.SetHeroPosition(spawnPos);
        _cameraController.SetHeroOrientation(MathF.PI * 0.25f, -0.05f);

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        _fowEngine.SetHeroSight((int)spawnPos.X, (int)spawnPos.Y + 1, (int)spawnPos.Z, radius: 14);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void SetupFriendlyColonyScouts()
    {
        string[] scoutNames = { "Scout Bron", "Scout Thrain", "Scout Vond" };
        Vector3[] scoutOffsets =
        {
            new Vector3(4.0f, 0, 3.5f),
            new Vector3(-5.5f, 0, 4.0f),
            new Vector3(2.5f, 0, -5.0f)
        };
        Color[] scoutColors =
        {
            new Color(0.2f, 1.0f, 0.35f),
            new Color(0.35f, 0.85f, 1.0f),
            new Color(1.0f, 0.75f, 0.2f)
        };

        Vector3 heroPos = _cameraController.HeroPosition;

        for (int i = 0; i < 3; i++)
        {
            float targetX = heroPos.X + scoutOffsets[i].X;
            float targetZ = heroPos.Z + scoutOffsets[i].Z;
            int surfaceY = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(targetX), (int)MathF.Floor(targetZ));
            Vector3 scoutPos = new(targetX, surfaceY + 1.01f, targetZ);

            var root = new Node3D { Name = $"ColonyScout_{i + 1}" };
            AddChild(root);
            root.Position = scoutPos;

            var rig = new HumanoidVoxelRigNode { Name = "VoxelRig" };
            root.AddChild(rig);

            var nameplate = new Label3D
            {
                Text = scoutNames[i],
                Position = new Vector3(0, 2.05f, 0),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Modulate = scoutColors[i],
                FontSize = 20,
                OutlineSize = 4,
                OutlineModulate = new Color(0, 0, 0, 0.9f)
            };
            root.AddChild(nameplate);

            var scout = new ColonyScout
            {
                Name = scoutNames[i],
                RootNode = root,
                RigNode = rig,
                Nameplate = nameplate,
                Position = scoutPos,
                TargetPosition = scoutPos + new Vector3((float)(_rng.NextDouble() * 16 - 8), 0, (float)(_rng.NextDouble() * 16 - 8)),
                Yaw = (float)(_rng.NextDouble() * MathF.PI * 2),
                WalkSwingPhase = (float)(_rng.NextDouble() * MathF.PI),
                RetargetTimer = (float)(_rng.NextDouble() * 3.0f + 2.0f),
                MinimapColor = scoutColors[i]
            };
            _scouts.Add(scout);
        }
    }

    private void UpdateScouts(float dt)
    {
        for (int i = 0; i < _scouts.Count; i++)
        {
            var scout = _scouts[i];
            scout.RetargetTimer -= dt;

            // Retarget when timer expires or near target
            float distToTarget = scout.Position.DistanceTo(scout.TargetPosition);
            if (scout.RetargetTimer <= 0.0f || distToTarget < 1.5f)
            {
                scout.RetargetTimer = (float)(_rng.NextDouble() * 4.0f + 3.0f);
                float rx = Math.Clamp(scout.Position.X + (float)(_rng.NextDouble() * 24.0f - 12.0f), MapWorldMinX + 8, -MapWorldMinX - 8);
                float rz = Math.Clamp(scout.Position.Z + (float)(_rng.NextDouble() * 24.0f - 12.0f), MapWorldMinZ + 8, -MapWorldMinZ - 8);
                int sy = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(rx), (int)MathF.Floor(rz));
                scout.TargetPosition = new Vector3(rx, sy + 1.01f, rz);
            }

            // Move towards target
            Vector3 diff = scout.TargetPosition - scout.Position;
            diff.Y = 0;
            if (diff.LengthSquared() > 0.1f)
            {
                Vector3 moveDir = diff.Normalized();
                float speed = 2.4f;
                scout.Position += moveDir * speed * dt;

                // Adjust elevation smoothly to terrain surface
                int groundY = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(scout.Position.X), (int)MathF.Floor(scout.Position.Z));
                scout.Position = new Vector3(scout.Position.X, Mathf.Lerp(scout.Position.Y, groundY + 1.01f, 10.0f * dt), scout.Position.Z);

                scout.Yaw = Mathf.LerpAngle(scout.Yaw, MathF.Atan2(moveDir.X, moveDir.Z), 8.0f * dt);
                scout.WalkSwingPhase += dt * 8.0f;
            }
            else
            {
                scout.WalkSwingPhase = Mathf.Lerp(scout.WalkSwingPhase, 0.0f, 5.0f * dt);
            }

            scout.RootNode.Position = scout.Position;
            scout.RootNode.Rotation = new Vector3(0, scout.Yaw, 0);

            // Animate humanoid rig
            float legAngle = MathF.Sin(scout.WalkSwingPhase) * 0.45f;
            float armAngle = -legAngle * 0.8f;
            var renderState = new PawnRenderState(
                EntityId: (ulong)(100 + i),
                Position: new SVector3(scout.Position.X, scout.Position.Y, scout.Position.Z),
                RotationEuler: new SVector3(0, scout.Yaw, 0),
                Scale: SVector3.One,
                BaseColor: new SVector4(scout.MinimapColor.R, scout.MinimapColor.G, scout.MinimapColor.B, 1.0f),
                BioluminescenceIntensity: 0.0f,
                StressLevel: 0.0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: legAngle,
                ArmSwingAngleRad: armAngle,
                IsHumanoid: true
            );
            scout.RigNode.UpdateFromRenderState(in renderState);
        }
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

        // When starting in First-Person Hero mode: natural unobstructed vision!
        // u_fog_enabled is set to false in first-person so avatar has natural eye vision.
        bool isOrbit = _cameraController?.Mode == CameraMode.CommanderOrbit;
        _fogShaderMaterial.SetShaderParameter("u_fog_enabled", isOrbit);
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

    private void OnCameraModeChanged(CameraMode newMode)
    {
        // When in First-Person: natural unoccluded eye sight.
        // When in Commander Orbit: activate anti-cheat cutaway fog (#08080A) for subterranean layers.
        bool isOrbit = newMode == CameraMode.CommanderOrbit;
        _fogShaderMaterial.SetShaderParameter("u_fog_enabled", isOrbit);

        if (_statusBanner != null)
        {
            _statusBanner.Text = isOrbit
                ? "[MODE: COMMANDER ORBIT] Strategic colony overview. Anti-cheat cutaway active on subterranean Z-slice."
                : "[MODE: HERO 1ST-PERSON] Unobstructed natural first-person vision. Explore territory to expand colony map.";
        }
    }

    private void UpdateLineOfSightAndMinimap()
    {
        if (_cameraController?.Camera == null) return;

        // 1. Update Hero sight emitter
        Vector3 heroPos = _cameraController.Camera.GlobalPosition;
        _fowEngine.SetHeroSight((int)MathF.Round(heroPos.X), (int)MathF.Round(heroPos.Y), (int)MathF.Round(heroPos.Z), radius: 14);

        // 2. Clear & rebuild torch / scout dynamic sight emitters
        _fowEngine.ClearTorches();

        // 2a. Stationary torches placed by player
        for (int i = 0; i < _placedTorches.Count; i++)
        {
            var t = _placedTorches[i];
            _fowEngine.AddTorch(t.X, t.Y, t.Z, radius: 10);
        }

        // 2b. Friendly autonomous colony scouts acting as live exploration probes
        for (int i = 0; i < _scouts.Count; i++)
        {
            var s = _scouts[i];
            _fowEngine.AddTorch((int)MathF.Round(s.Position.X), (int)MathF.Round(s.Position.Y) + 1, (int)MathF.Round(s.Position.Z), radius: 12);
        }

        // 3. Cast 3D rays across all active sources (Hero, Scouts, Torches)
        _fowEngine.UpdateLineOfSight();

        // 4. Update 3D Fog Shader Texture for Commander Mode
        if (_cameraController.Mode == CameraMode.CommanderOrbit)
        {
            UpdateFogTexture3D();
        }

        // 5. Update Top-Down 2D HUD Minimap
        UpdateMinimap();
    }

    private void UpdateFogTexture3D()
    {
        var images = new global::Godot.Collections.Array<Image>();
        int sliceArea = FogDimX * FogDimY;

        for (int lz = 0; lz < FogDimZ; lz += 2) // Step by 2 for high performance
        {
            byte[] layerBytes = new byte[FogDimX * FogDimY];
            int wz = FogMinZ + lz;

            for (int ly = 0; ly < FogDimY; ly += 2)
            {
                int wy = FogMinY + ly;
                int rowOffset = ly * FogDimX;

                for (int lx = 0; lx < FogDimX; lx += 2)
                {
                    int wx = FogMinX + lx;
                    DiscoveryState state = _fowEngine.GetDiscoveryState(wx, wy, wz);

                    byte val = state switch
                    {
                        DiscoveryState.ActiveLineOfSight => 255,
                        DiscoveryState.ExploredFog => 128,
                        _ => 0
                    };

                    layerBytes[rowOffset + lx] = val;
                    layerBytes[rowOffset + lx + 1] = val;
                    if (ly + 1 < FogDimY)
                    {
                        layerBytes[(ly + 1) * FogDimX + lx] = val;
                        layerBytes[(ly + 1) * FogDimX + lx + 1] = val;
                    }
                }
            }

            var img = Image.CreateFromData(FogDimX, FogDimY, false, Image.Format.R8, layerBytes);
            images.Add(img);
            images.Add(img); // Duplicate for fast 2-step slice
        }

        _fogTexture3D.Update(images);
    }

    private void UpdateMinimap()
    {
        if (_minimapImage == null || _minimapTexture == null) return;

        // Populate 112x112 minimap pixel buffer
        byte[] pixelData = new byte[MapSize * MapSize * 3]; // RGB8

        for (int pz = 0; pz < MapSize; pz++)
        {
            int wz = MapWorldMinZ + pz;
            int rowOffset = pz * MapSize * 3;

            for (int px = 0; px < MapSize; px++)
            {
                int wx = MapWorldMinX + px;
                int surfY = _stratigraphy.GetSurfaceElevation(wx, wz);
                DiscoveryState state = _fowEngine.GetDiscoveryState(wx, surfY, wz);

                byte r, g, b;

                // State 0: Undiscovered -> Solid black shroud (#05070A)
                if (state == DiscoveryState.Undiscovered && !_debugRevealAll)
                {
                    r = 5;
                    g = 7;
                    b = 10;
                }
                // State 1: Explored Fog -> Muted desaturated elevation/topography patina (cloudy day memory)
                else if (state == DiscoveryState.ExploredFog && !_debugRevealAll)
                {
                    float heightFactor = Mathf.Clamp((surfY - 14) * 0.06f, -0.3f, 0.4f);
                    var vox = _voxelWorld.GetVoxel(wx, surfY, wz);

                    if (vox.Material == MaterialId.SoilLoam || vox.Material == MaterialId.SoilPeat)
                    {
                        r = (byte)Mathf.Clamp((int)((55 + heightFactor * 30)), 20, 110);
                        g = (byte)Mathf.Clamp((int)((68 + heightFactor * 30)), 30, 125);
                        b = (byte)Mathf.Clamp((int)((52 + heightFactor * 20)), 20, 100);
                    }
                    else // Rock (granite, limestone, basalt)
                    {
                        byte stone = (byte)Mathf.Clamp((int)((72 + heightFactor * 35)), 30, 140);
                        r = stone;
                        g = stone;
                        b = (byte)Mathf.Clamp((int)(stone * 1.05f), 30, 150);
                    }
                }
                // State 2: Active Line of Sight -> Full vibrant real-time illumination!
                else
                {
                    float heightFactor = Mathf.Clamp((surfY - 14) * 0.07f, -0.2f, 0.5f);
                    var vox = _voxelWorld.GetVoxel(wx, surfY, wz);

                    if (vox.Material == MaterialId.SoilLoam || vox.Material == MaterialId.SoilPeat)
                    {
                        r = (byte)Mathf.Clamp((int)((75 + heightFactor * 40)), 40, 160);
                        g = (byte)Mathf.Clamp((int)((165 + heightFactor * 45)), 80, 230);
                        b = (byte)Mathf.Clamp((int)((65 + heightFactor * 30)), 35, 140);
                    }
                    else if (vox.Material == MaterialId.MetalGold)
                    {
                        r = 255; g = 215; b = 40;
                    }
                    else // Granite / Limestone
                    {
                        byte stone = (byte)Mathf.Clamp((int)((155 + heightFactor * 45)), 80, 220);
                        r = stone;
                        g = (byte)Mathf.Clamp((int)(stone * 0.98f), 70, 215);
                        b = (byte)Mathf.Clamp((int)(stone * 0.92f), 65, 210);
                    }
                }

                int byteIdx = rowOffset + (px * 3);
                pixelData[byteIdx] = r;
                pixelData[byteIdx + 1] = g;
                pixelData[byteIdx + 2] = b;
            }
        }

        _minimapImage.SetData(MapSize, MapSize, false, Image.Format.Rgb8, pixelData);
        _minimapTexture.Update(_minimapImage);
        _minimapOverlay?.QueueRedraw();
    }

    /// <summary>
    /// Remeshes the world while applying the Multi-Benefit Meshing Filter:
    /// Chunks that are 100% undiscovered are completely skipped, preserving GPU VRAM!
    /// </summary>
    private void RemeshWorldWithFilter()
    {
        var chunkMeshes = new List<ChunkMeshData>(128);
        _voxelWorld.RemeshDirty(_mesher, chunkMeshes, _fowEngine);

        foreach (var meshData in chunkMeshes)
        {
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
            Size = new Vector2(820, 190),
            ThemeTypeVariation = "HeaderSmall"
        };
        _telemetryLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.95f, 1.0f));
        _telemetryLabel.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.9f));
        _telemetryLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        _telemetryLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        canvas.AddChild(_telemetryLabel);

        _statusBanner = new Label
        {
            Position = new Vector2(24, 255),
            Size = new Vector2(850, 40)
        };
        _statusBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.25f));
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

        // --- 2D Top-Down RTS Colony Minimap HUD Card (Top-Right) ---
        SetupMinimapHud(canvas);
    }

    private void SetupMinimapHud(CanvasLayer canvas)
    {
        _minimapCard = new PanelContainer
        {
            Position = new Vector2(980, 20),
            Size = new Vector2(240, 310)
        };
        var cardStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.07f, 0.10f, 0.88f),
            BorderColor = new Color(0.25f, 0.45f, 0.75f, 0.90f),
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6
        };
        _minimapCard.AddThemeStyleboxOverride("panel", cardStyle);
        canvas.AddChild(_minimapCard);

        var vbox = new VBoxContainer { Position = new Vector2(10, 8), Size = new Vector2(220, 290) };
        _minimapCard.AddChild(vbox);

        var titleLabel = new Label
        {
            Text = "🧭 TACTICAL MINIMAP [SEED 1337]",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        titleLabel.AddThemeColorOverride("font_color", new Color(0.40f, 0.85f, 1.0f));
        vbox.AddChild(titleLabel);

        // Texture container for 200x200 display
        var mapContainer = new Control { CustomMinimumSize = new Vector2(200, 200), Size = new Vector2(200, 200) };
        vbox.AddChild(mapContainer);

        // Pre-create Image and ImageTexture for 112x112 terrain
        byte[] initBytes = new byte[MapSize * MapSize * 3];
        _minimapImage = Image.CreateFromData(MapSize, MapSize, false, Image.Format.Rgb8, initBytes);
        _minimapTexture = ImageTexture.CreateFromImage(_minimapImage);

        _minimapTextureRect = new TextureRect
        {
            Texture = _minimapTexture,
            Size = new Vector2(200, 200),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest
        };
        mapContainer.AddChild(_minimapTextureRect);

        // Minimap Dynamic Vector Overlay (Vision rings, Hero chevron, Scout pins, Torches)
        _minimapOverlay = new Control { Size = new Vector2(200, 200) };
        _minimapOverlay.Draw += DrawMinimapOverlay;
        mapContainer.AddChild(_minimapOverlay);

        _minimapTelemetryLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "HeaderSmall"
        };
        _minimapTelemetryLabel.AddThemeColorOverride("font_color", new Color(0.85f, 0.90f, 0.95f));
        vbox.AddChild(_minimapTelemetryLabel);
    }

    private void DrawMinimapOverlay()
    {
        if (_cameraController == null) return;

        float scale = 200.0f / MapSize; // Scale from world voxels (112) to pixel control (200)

        // 1. Draw Hero active vision circle & heading chevron
        Vector3 heroPos = _cameraController.HeroPosition;
        float hx = (heroPos.X - MapWorldMinX) * scale;
        float hz = (heroPos.Z - MapWorldMinZ) * scale;
        Vector2 heroMinimapPos = new(hx, hz);

        // Vision radar circle (14m radius)
        _minimapOverlay.DrawArc(heroMinimapPos, 14.0f * scale, 0, Mathf.Tau, 32, new Color(0.3f, 0.9f, 1.0f, 0.35f), 1.5f);

        // Hero Heading Chevron
        float forwardX = -MathF.Sin(_cameraController.HeroYaw);
        float forwardZ = -MathF.Cos(_cameraController.HeroYaw);
        Vector2 fwd = new Vector2(forwardX, forwardZ).Normalized() * 8.0f;
        Vector2 right = new Vector2(-fwd.Y, fwd.X) * 0.55f;

        Vector2[] heroPoly = new Vector2[]
        {
            heroMinimapPos + fwd,
            heroMinimapPos - fwd + right,
            heroMinimapPos - fwd * 0.4f,
            heroMinimapPos - fwd - right
        };
        _minimapOverlay.DrawColoredPolygon(heroPoly, new Color(0.1f, 0.95f, 1.0f));

        // 2. Draw Friendly Colony Scouts
        for (int i = 0; i < _scouts.Count; i++)
        {
            var scout = _scouts[i];
            float sx = (scout.Position.X - MapWorldMinX) * scale;
            float sz = (scout.Position.Z - MapWorldMinZ) * scale;
            Vector2 scoutMinimapPos = new(sx, sz);

            // Vision radar circle (12m radius)
            _minimapOverlay.DrawArc(scoutMinimapPos, 12.0f * scale, 0, Mathf.Tau, 24, new Color(scout.MinimapColor.R, scout.MinimapColor.G, scout.MinimapColor.B, 0.30f), 1.2f);

            // Scout Pin
            _minimapOverlay.DrawCircle(scoutMinimapPos, 4.0f, scout.MinimapColor);
            _minimapOverlay.DrawCircle(scoutMinimapPos, 2.0f, new Color(0, 0, 0, 0.8f));
        }

        // 3. Draw Placed Torches
        for (int i = 0; i < _placedTorches.Count; i++)
        {
            var t = _placedTorches[i];
            float tx = (t.X - MapWorldMinX) * scale;
            float tz = (t.Z - MapWorldMinZ) * scale;
            Vector2 torchPos = new(tx, tz);

            // Amber diamond
            Vector2[] diamond = new Vector2[]
            {
                torchPos + new Vector2(0, -3.5f),
                torchPos + new Vector2(3.5f, 0),
                torchPos + new Vector2(0, 3.5f),
                torchPos + new Vector2(-3.5f, 0)
            };
            _minimapOverlay.DrawColoredPolygon(diamond, new Color(1.0f, 0.75f, 0.15f));
        }

        // 4. Draw Cardinal Directions
        _minimapOverlay.DrawString(ThemeDB.FallbackFont, new Vector2(95, 12), "N", HorizontalAlignment.Center, -1, 10, new Color(1, 1, 1, 0.6f));
        _minimapOverlay.DrawString(ThemeDB.FallbackFont, new Vector2(95, 198), "S", HorizontalAlignment.Center, -1, 10, new Color(1, 1, 1, 0.6f));
        _minimapOverlay.DrawString(ThemeDB.FallbackFont, new Vector2(4, 104), "W", HorizontalAlignment.Center, -1, 10, new Color(1, 1, 1, 0.6f));
        _minimapOverlay.DrawString(ThemeDB.FallbackFont, new Vector2(190, 104), "E", HorizontalAlignment.Center, -1, 10, new Color(1, 1, 1, 0.6f));
    }

    private void UpdateTelemetry()
    {
        string modeStr = _cameraController?.Mode == CameraMode.HeroFirstPerson
            ? "HERO FIRST-PERSON [Unobstructed Eye Sight]"
            : "COMMANDER ORBIT [Strategic Anti-Cheat Cutaway]";

        string debugMode = _debugRevealAll ? "ON (Full Reveal)" : "OFF (Strict Anti-Cheat)";

        _telemetryLabel.Text =
            "=========================================================================\n" +
            "  CHIMERA DESIGN LAB -- SCENARIO 07: 3D SUBTERRANEAN FOG OF WAR & MINIMAP\n" +
            "=========================================================================\n" +
            $"Active Camera Mode: {modeStr} (Toggle: [V] or [F5])\n" +
            $"Active LOS Voxels: {_fowEngine.ActiveVoxelCount} | Discovered Chunks: {_fowEngine.DiscoveredChunkCount} | Active Scouts: {_scouts.Count} | Torches: {_placedTorches.Count}\n" +
            $"Z-Slice Cutaway: Y={_sliceY:F1} | Debug Reveal [T]: {debugMode}\n" +
            $"Multi-Benefit Synergy: 100% undiscovered subterranean chunks skip GPU meshing (0 VRAM allocation)\n" +
            "-------------------------------------------------------------------------\n" +
            "Controls: [WASD] Move | [V/F5] Camera Swap | [LMB] Mine | [RMB] Place | [F] Torch | [Q/E] Z-Slice | [T] Reveal | [R] Reset";

        _hotbarLabel.Text = $"Selected Block: {_palette[_paletteIndex].name}  [Hotkeys: 1-6] | [F] Place Torch | [V] Camera Swap";

        if (_minimapTelemetryLabel != null && _cameraController != null)
        {
            Vector3 p = _cameraController.HeroPosition;
            _minimapTelemetryLabel.Text = $"Hero: ({p.X:F0}, {p.Y:F0}, {p.Z:F0}) | Scouts: {_scouts.Count} Active";
        }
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
            else if (keyEvent.Keycode == Key.V || keyEvent.Keycode == Key.F5)
            {
                _cameraController.CycleMode();
            }
            else if (keyEvent.Keycode == Key.F)
            {
                PlaceTorchAtTarget();
            }
            else if (keyEvent.Keycode == Key.Q)
            {
                _sliceY = Mathf.Clamp(_sliceY - 1.0f, -8.0f, 60.0f);
                _fogShaderMaterial.SetShaderParameter("u_slice_y", _sliceY);
                _voxelPresentation.SetSliceY(_sliceY);
                if (_statusBanner != null) _statusBanner.Text = $"[Z-SLICE] Cutaway plane lowered to Y={_sliceY:F1}";
            }
            else if (keyEvent.Keycode == Key.E)
            {
                _sliceY = Mathf.Clamp(_sliceY + 1.0f, -8.0f, 60.0f);
                _fogShaderMaterial.SetShaderParameter("u_slice_y", _sliceY);
                _voxelPresentation.SetSliceY(_sliceY);
                if (_statusBanner != null) _statusBanner.Text = $"[Z-SLICE] Cutaway plane raised to Y={_sliceY:F1}";
            }
            else if (keyEvent.Keycode == Key.T)
            {
                _debugRevealAll = !_debugRevealAll;
                _fogShaderMaterial.SetShaderParameter("u_debug_reveal_all", _debugRevealAll);
                RemeshWorldWithFilter();
                if (_statusBanner != null) _statusBanner.Text = _debugRevealAll ? "[DEBUG] Full Reveal ACTIVE (Inspecting all subterranean territory)" : "[DEBUG] Strict Fog of War restored";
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
            UpdateLineOfSightAndMinimap();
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
            UpdateLineOfSightAndMinimap();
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
            _placedTorches.Add(new Vector3I(hit.PlaceX, hit.PlaceY, hit.PlaceZ));
            UpdateLineOfSightAndMinimap();
            RemeshWorldWithFilter();

            if (_statusBanner != null) _statusBanner.Text = $"[TORCH PLACED] Stationary torch illuminated at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ})!";
        }
    }

    private void ResetProvingGround()
    {
        _fowEngine.ResetAll();
        _fowEngine.ClearTorches();
        _placedTorches.Clear();
        GenerateProceduralSeedTerrain();
        _sliceY = 48.0f;
        _fogShaderMaterial.SetShaderParameter("u_slice_y", _sliceY);
        _voxelPresentation.SetSliceY(_sliceY);
        _debugRevealAll = false;
        _fogShaderMaterial.SetShaderParameter("u_debug_reveal_all", false);
        UpdateLineOfSightAndMinimap();
        RemeshWorldWithFilter();

        if (_statusBanner != null) _statusBanner.Text = "[RESET] Procedural seed terrain restored and fog of war cleared.";
    }

    private void ProcessAutomatedProofSequence()
    {
        _autoCaptureFrameCountdown--;

        // Frame 90: Capture Before screenshot (Natural First-Person view with 2D HUD Minimap showing explored vs black shroud)
        if (_autoCaptureFrameCountdown == 90)
        {
            CaptureScreenshot("screenshot_01_undiscovered_mountain.png");
        }
        // Frame 50: Scouts and Hero advance across the landscape, uncovering new territory and expanding the minimap
        else if (_autoCaptureFrameCountdown == 50)
        {
            // Advance hero slightly forward and place stationary torch
            var heroPos = _cameraController.HeroPosition;
            _placedTorches.Add(new Vector3I((int)heroPos.X + 6, (int)heroPos.Y, (int)heroPos.Z + 6));
            UpdateLineOfSightAndMinimap();
            RemeshWorldWithFilter();
            CaptureScreenshot("screenshot_02_illuminated_cavern.png");
        }
        // Frame 20: Switch to Commander Orbit [V], lower Z-slice into subterranean layer to verify anti-cheat cutaway stone
        else if (_autoCaptureFrameCountdown == 20)
        {
            _sliceY = 16.0f;
            _cameraController.Mode = CameraMode.CommanderOrbit;
            _fogShaderMaterial.SetShaderParameter("u_fog_enabled", true);
            _fogShaderMaterial.SetShaderParameter("u_slice_y", _sliceY);
            _voxelPresentation.SetSliceY(_sliceY, new Vector3(0.0f, 16.0f, 0.0f));
            _voxelPresentation.InvalidateSliceCap();
            _voxelPresentation.UpdateSliceCap(_sliceY, new Vector3(0.0f, 16.0f, 0.0f));
            UpdateLineOfSightAndMinimap();
            RemeshWorldWithFilter();
            CaptureScreenshot("screenshot_03_cutaway_anticheat_proof.png");
        }
        // Frame 0: Exit cleanly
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
