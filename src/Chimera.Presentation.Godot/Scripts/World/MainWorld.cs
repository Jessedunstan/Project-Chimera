using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.Director;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Audio;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Main World bootstrap scene.
/// Connects the pure C# multi-threaded simulation pipeline to the Godot presentation layer.
/// Spawns the sun, environment, greedy-meshed voxel terrain, camera, interactive mining, and tactical DF HUD.
/// Runs continuous 60 Hz ecological behaviors (predator/prey/scavenger) and Rain World hazard cycles.
/// </summary>
public partial class MainWorld : Node3D
{
    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private DoubleBufferedSnapshot<WorldRenderSnapshot> _snapshotBuffer = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private Label _hudLabel = null!;
    private Label _alertBanner = null!;

    // Authoritative Hero Kinematics Bridge
    private KinematicBodyState _heroKinematicBody;
    private KinematicInput _heroInput = KinematicInput.Idle;

    // Z-Level Slicing & Focus Cutaway Uniforms
    private float _currentSliceY = 256.0f;
    private float _focusAlpha = 0.0f;

    // Ecology & Hazard Simulation components
    private EnvironmentalHazardCycle _hazardCycle = null!;
    private ShelterEvacuationController _evacuationController = null!;
    private EcologyRealizer _ecologyRealizer = null!;
    private VoxelPathfinder _pathfinder = null!;
    private ShelterDen _surfaceDen = null!;
    private CreatureAgent[] _creatureAgents = null!;
    private RealizedBehaviorState[] _agentStates = null!;
    private DfSubterraneanEcosystemEngine _subterraneanFlora = null!;
    private DfAtmosphericWeatherEngine _weatherEngine = null!;
    private GpuParticles3D? _weatherParticles;
    private ParticleProcessMaterial? _weatherParticleMaterial;

    // Colonist Humanoid Pawn Simulation (RimWorld Micro Psychology & 3D Voxel Rig)
    private PawnNeedTracker _colonistNeeds = null!;
    private PawnHealthSet _colonistHealth;
    private AdvancedMentalBreakSystem _colonistMental = null!;
    private PawnJobDriver3D _colonistJobDriver = null!;
    private TraitPsychologyProfile _colonistProfile;
    private SVector3 _diningTablePos;
    private SVector3 _strawBedPos;
    private SVector3 _shrinePos;
    private SVector3 _colonistVelocity;

    // Shelter visual elements
    private MeshInstance3D _shelterDoor = null!;
    private StandardMaterial3D _shelterDoorMaterial = null!;

    // Procedural Seismic Tremor & Flood Audio
    private AudioStreamPlayer? _rumblePlayer;
    private AudioStreamGeneratorPlayback? _rumblePlayback;
    private float _rumblePhase;
    private readonly Random _audioRng = new(42);
    private AmbientMusicManager _musicManager = null!;

    // Narrative Director & Storyteller Pipeline
    private NarrativeEventSink _narrativeEventSink = null!;
    private DirectorOrchestrator _directorOrchestrator = null!;
    private readonly NarrativeDirectiveRecord[] _drainedDirectives = new NarrativeDirectiveRecord[16];
    private volatile string _lastNarratorNarration = "The morning frost glistens upon the desolate ridges.";
    private volatile string _lastNarratorEmotion = "somber";
    private ulong _lastDirectorEvaluationTick = 0;

    private readonly System.Collections.Concurrent.ConcurrentQueue<VoxelEditAction> _pendingEdits = new();

    private readonly record struct VoxelEditAction(int X, int Y, int Z, MaterialId Material, bool IsMine, StrikerGeometry Striker = default, int SlotIndex = 0);
    private readonly Dictionary<(int X, int Y, int Z), float> _accumulatedMiningDamage = new();
    private volatile string _lastMiningFeedback = "Ready (Universal Kinetic Striker: Pickaxe 1.8kg @ 14m/s)";
    private int _activeHotbarSlot = 1;

    private struct HotbarToolSlot
    {
        public string Name;
        public StrikerGeometry PristineGeometry;
        public StrikerGeometry CurrentGeometry;
        public int HoningCount;

        public HotbarToolSlot(string name, StrikerGeometry pristine)
        {
            Name = name;
            PristineGeometry = pristine;
            CurrentGeometry = pristine;
            HoningCount = 0;
        }

        /// <summary>
        /// Hone with whetstone: restores SharpnessRatio back to pristine edge geometry,
        /// but abrades a small fraction of tool head mass (0.05% per hone cycle) due to abrasive grinding.
        /// Minimum mass clamped to 20% of pristine mass.
        /// </summary>
        public float HoneSharpness()
        {
            HoningCount++;
            float erodedMass = MathF.Max(PristineGeometry.MassKg * 0.20f, CurrentGeometry.MassKg * (1.0f - 0.0005f));
            float massLostGrams = (CurrentGeometry.MassKg - erodedMass) * 1000.0f;
            CurrentGeometry = CurrentGeometry
                .WithMass(erodedMass)
                .WithSharpness(PristineGeometry.SharpnessRatio);
            return massLostGrams;
        }

        /// <summary>
        /// Reforges tool head at an anvil using hot metal ingots: restores tool mass back to pristine 100%
        /// while retaining the current sharpness geometry.
        /// </summary>
        public void ReforgeAtAnvil()
        {
            CurrentGeometry = CurrentGeometry.WithMass(PristineGeometry.MassKg);
            HoningCount = 0;
        }
    }

    private int _metalIngotInventory = 12; // Dwarf Fortress refined metal ingots available for reforging

    private readonly object _hotbarLock = new();
    private readonly HotbarToolSlot[] _hotbarSlots = new HotbarToolSlot[]
    {
        new("Heavy Pickaxe", StrikerGeometry.CreatePickaxe()),
        new("Precision Chisel", StrikerGeometry.CreateChisel()),
        new("Heavy Warhammer", StrikerGeometry.CreateWarhammer()),
        new("Broad Battleaxe", StrikerGeometry.CreateBattleaxe())
    };

    private (string Name, StrikerGeometry Striker, float ConditionPct, float PristineSharpness, float MassPct, float PristineMass) GetActiveStriker(float workSpeed)
    {
        float velScale = MathF.Max(0.2f, workSpeed);
        if (_activeHotbarSlot <= 4)
        {
            int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
            lock (_hotbarLock)
            {
                var slot = _hotbarSlots[idx];
                var scaled = slot.CurrentGeometry.WithSliders(velocityMultiplier: velScale);
                float conditionPct = (slot.CurrentGeometry.SharpnessRatio / MathF.Max(0.001f, slot.PristineGeometry.SharpnessRatio)) * 100.0f;
                float massPct = (slot.CurrentGeometry.MassKg / MathF.Max(0.001f, slot.PristineGeometry.MassKg)) * 100.0f;
                return (slot.Name, scaled, conditionPct, slot.PristineGeometry.SharpnessRatio, massPct, slot.PristineGeometry.MassKg);
            }
        }

        string nonToolName = _activeHotbarSlot switch
        {
            5 => "Granite Bastion Block",
            6 => "Oak Timber Block",
            7 => "Plump Helmet Spawn",
            8 => "Fertile Loam Soil Block",
            _ => "Construction Block"
        };
        var defaultPick = StrikerGeometry.CreatePickaxe().WithSliders(velocityMultiplier: velScale);
        return (nonToolName, defaultPick, 100.0f, defaultPick.SharpnessRatio, 100.0f, defaultPick.MassKg);
    }

    private CancellationTokenSource? _simCts;
    private Task? _simTask;
    private volatile bool _needsRemesh;

    private int _totalQuads;
    private int _totalTriangles;
    private readonly Dictionary<ChunkCoord, int> _chunkQuadCounts = new();
    private readonly Dictionary<ChunkCoord, int> _chunkTriCounts = new();

    public override void _Ready()
    {
        GD.Print("[Chimera] Initializing Phase 5/7 Voxel World & Simulation Pipeline...");

        SetupEnvironment();
        SetupLighting();
        SetupHud();
        SetupAudio();

        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();
        _pathfinder = new VoxelPathfinder();
        _subterraneanFlora = new DfSubterraneanEcosystemEngine(64, 128, 64);
        _subterraneanFlora.InoculateCaverns();

        // 1. Generate baseline terrain chunks via GeologicalStratigraphyGenerator
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: 1337UL);
        var initialMeshes = GenerateInitialWorld(stratigraphy);

        // 2. Setup Ecology & Shelter Den on terrain surface
        int groundY = stratigraphy.GetSurfaceElevation(8, 8);
        var denPos = new SVector3(8, groundY + 1, 8);
        _surfaceDen = new ShelterDen("DEN_SURFACE_ALPHA", "ROOM_SURFACE", denPos, maxCapacity: 4);
        _evacuationController = new ShelterEvacuationController();
        _evacuationController.RegisterDen(_surfaceDen);

        _hazardCycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 600);
        _ecologyRealizer = new EcologyRealizer();

        _creatureAgents = new CreatureAgent[5];
        _agentStates = new RealizedBehaviorState[4];

        // Apex Predator: Red, large, aggressive, hungry
        _creatureAgents[0] = new CreatureAgent
        {
            EntityId = 101,
            SpeciesId = 1,
            Trophic = TrophicLevel.ApexPredator,
            Position = new SVector3(16, groundY + 1, 16),
            HeadingRadians = 0.0f,
            BodySizeSlider = 1.6f,
            BaseMassKg = 75.0f,
            BioluminescenceSlider = 0.8f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.95f, 0.2f, 0.2f),
            Hunger = 0.8f,
            Fear = 0.0f,
            Aggression = 0.9f,
            IsPawn = false,
            Mood = 0.5f,
            IsAlive = true
        };

        // Primary Consumer 1 (Prey): Green, herbivore, agile
        _creatureAgents[1] = new CreatureAgent
        {
            EntityId = 102,
            SpeciesId = 2,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new SVector3(12, groundY + 1, 6),
            HeadingRadians = 1.0f,
            BodySizeSlider = 0.6f,
            BaseMassKg = 12.0f,
            BioluminescenceSlider = 0.3f,
            ChromaticAdaptationRate = 0.02f,
            BaseColorRgb = new SVector3(0.2f, 0.85f, 0.3f),
            Hunger = 0.1f,
            Fear = 0.2f,
            Aggression = 0.0f,
            IsPawn = false,
            Mood = 0.8f,
            IsAlive = true
        };

        // Primary Consumer 2 (Prey): Cyan, herbivore
        _creatureAgents[2] = new CreatureAgent
        {
            EntityId = 103,
            SpeciesId = 2,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new SVector3(5, groundY + 1, 13),
            HeadingRadians = 2.2f,
            BodySizeSlider = 0.5f,
            BaseMassKg = 9.0f,
            BioluminescenceSlider = 0.4f,
            ChromaticAdaptationRate = 0.02f,
            BaseColorRgb = new SVector3(0.2f, 0.7f, 0.95f),
            Hunger = 0.2f,
            Fear = 0.15f,
            Aggression = 0.0f,
            IsPawn = false,
            Mood = 0.75f,
            IsAlive = true
        };

        // Secondary Consumer / Scavenger: Yellow/Amber
        _creatureAgents[3] = new CreatureAgent
        {
            EntityId = 104,
            SpeciesId = 3,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(3, groundY + 1, 3),
            HeadingRadians = -1.2f,
            BodySizeSlider = 0.9f,
            BaseMassKg = 28.0f,
            BioluminescenceSlider = 0.5f,
            ChromaticAdaptationRate = 0.03f,
            BaseColorRgb = new SVector3(0.95f, 0.75f, 0.15f),
            Hunger = 0.4f,
            Fear = 0.3f,
            Aggression = 0.2f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };

        // Colonist Humanoid Pawn (RimWorld Micro-Psychology & 3D Voxel Rig)
        _colonistNeeds = new PawnNeedTracker(entityId: 201);
        _colonistHealth = PawnHealthSet.CreateFresh();
        _colonistMental = new AdvancedMentalBreakSystem();
        _colonistJobDriver = new PawnJobDriver3D();
        _colonistProfile = new TraitPsychologyProfile
        {
            Traits = PawnTraitFlags.None,
            Neuroticism = 0.35f,
            Agreeableness = 0.65f,
            Conscientiousness = 0.70f,
            Extraversion = 0.50f,
            Openness = 0.50f
        };
        _colonistMental.UpdateThresholds(in _colonistProfile);

        _diningTablePos = new SVector3(12, groundY + 1, 10);
        _strawBedPos = new SVector3(6, groundY + 1, 6);
        _shrinePos = new SVector3(10, groundY + 1, 14);

        _creatureAgents[4] = new CreatureAgent
        {
            EntityId = 201,
            SpeciesId = 10,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(8, groundY + 1, 8),
            HeadingRadians = 0.0f,
            BodySizeSlider = 1.0f,
            BaseMassKg = 70.0f,
            BioluminescenceSlider = 0.0f,
            ChromaticAdaptationRate = 0.0f,
            BaseColorRgb = new SVector3(0.25f, 0.45f, 0.85f), // Blue colonist tunic
            Hunger = 0.2f,
            Fear = 0.0f,
            Aggression = 0.0f,
            IsPawn = true,
            Mood = 0.75f,
            IsAlive = true
        };

        SetupShelterVisual(denPos);

        // Initialize DF Atmospheric Weather Engine (16x16 grid matching active area)
        _weatherEngine = new DfAtmosphericWeatherEngine(16, 16);
        ref var centerWeather = ref _weatherEngine.GetCell(8, 8);
        centerWeather.Precipitation = DfPrecipitationType.Rain;
        centerWeather.PrecipitationIntensity = 0.5f;

        SetupWeatherParticles();

        // 3. Initialize Authoritative Hero Kinematics & DoubleBufferedSnapshot
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(8.0f, 70.0f, 8.0f),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        var initialEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle, _weatherEngine, 8, 8);
        var initialPawns = new PawnRenderState[_creatureAgents.Length];
        CreatureRenderProjector.Project(_creatureAgents, initialPawns, out int written);

        var initialSnapshot = new WorldRenderSnapshot(
            microTickIndex: 0,
            simulationTickIndex: 0,
            dirtyMeshes: initialMeshes,
            pawns: initialPawns,
            environment: initialEnv,
            heroKinematicState: _heroKinematicBody);

        _snapshotBuffer = new DoubleBufferedSnapshot<WorldRenderSnapshot>(initialSnapshot);

        // 4. Initialize VoxelWorldPresentation
        _voxelPresentation = new VoxelWorldPresentation
        {
            Name = "VoxelWorldPresentation",
            SnapshotBuffer = _snapshotBuffer
        };
        AddChild(_voxelPresentation);

        // Pre-apply initial chunk meshes so all terrain quads are attached and visible on frame 0
        for (int i = 0; i < initialMeshes.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(initialMeshes[i]);
        }

        // 5. Initialize CameraController with pure C# swept AABB kinematics
        _cameraController = new CameraController
        {
            Name = "CameraController",
            VoxelWorld = _voxelWorld
        };
        AddChild(_cameraController);
        _cameraController.SetHeroPosition(new Vector3(8.0f, groundY + 1.0f, 8.0f));

        // 6. Initialize Narrative Director Event Sink & Orchestrator
        _narrativeEventSink = new NarrativeEventSink();
        _directorOrchestrator = new DirectorOrchestrator(_narrativeEventSink, new OllamaClient(), DirectorMode.OllamaWithProceduralFallback);
        _directorOrchestrator.OnPerformanceScriptProduced += OnDirectorPerformanceScript;

        // 7. Start background deterministic simulation worker thread
        StartSimulationWorker();

        GD.Print($"[Chimera] Voxel World Ready! Total Greedy Quads: {_totalQuads}, Triangles: {_totalTriangles}");
    }

    private void SetupShelterVisual(SVector3 pos)
    {
        var root = new Node3D { Name = "ShelterDen_Surface" };
        root.Position = new Vector3(pos.X, pos.Y, pos.Z);

        // Protective bunker stone frame
        var frame = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(3.2f, 2.5f, 3.2f) },
            Position = new Vector3(0, 1.25f, 0)
        };
        var frameMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.2f, 0.22f, 0.25f),
            Roughness = 0.85f
        };
        frame.MaterialOverride = frameMat;
        root.AddChild(frame);

        // Entrance Portal / Pressure Door
        _shelterDoor = new MeshInstance3D
        {
            Name = "ShelterDoor",
            Mesh = new BoxMesh { Size = new Vector3(1.2f, 1.8f, 0.2f) },
            Position = new Vector3(0, 0.9f, 1.61f)
        };
        _shelterDoorMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.1f, 0.85f, 0.4f),
            EmissionEnabled = true,
            Emission = new Color(0.2f, 1.0f, 0.5f),
            EmissionEnergyMultiplier = 2.0f
        };
        _shelterDoor.MaterialOverride = _shelterDoorMaterial;
        root.AddChild(_shelterDoor);

        AddChild(root);
    }

    private void SetupEnvironment()
    {
        var env = new global::Godot.Environment();
        var sky = new Sky();
        var skyMaterial = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.32f, 0.52f, 0.82f),
            SkyHorizonColor = new Color(0.72f, 0.82f, 0.92f),
            GroundBottomColor = new Color(0.38f, 0.46f, 0.54f),
            GroundHorizonColor = new Color(0.68f, 0.78f, 0.88f)
        };
        sky.SkyMaterial = skyMaterial;
        env.BackgroundMode = global::Godot.Environment.BGMode.Sky;
        env.Sky = sky;
        env.AmbientLightSource = global::Godot.Environment.AmbientSource.Sky;
        env.AmbientLightColor = new Color(0.85f, 0.90f, 0.98f);
        env.AmbientLightEnergy = 0.65f;
        env.TonemapMode = global::Godot.Environment.ToneMapper.Aces;
        env.SsaoEnabled = true;

        // Atmospheric Distance Fog (Natural Mountain Haze replacing the void)
        env.FogEnabled = true;
        env.FogLightColor = new Color(0.68f, 0.78f, 0.88f);
        env.FogDensity = 0.0035f;
        env.FogSkyAffect = 0.35f;

        var worldEnv = new WorldEnvironment
        {
            Environment = env
        };
        AddChild(worldEnv);
    }

    private void SetupLighting()
    {
        var sun = new DirectionalLight3D
        {
            Name = "SunLight",
            RotationDegrees = new Vector3(-45.0f, 40.0f, 0.0f),
            LightColor = new Color(1.0f, 0.96f, 0.90f),
            LightEnergy = 1.3f,
            ShadowEnabled = true,
            ShadowBias = 0.04f,
            ShadowNormalBias = 1.2f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits
        };
        AddChild(sun);
    }

    private void SetupHud()
    {
        var canvas = new CanvasLayer();
        _hudLabel = new Label
        {
            Position = new Vector2(20, 20),
            Text = "Project Chimera Voxel Engine"
        };
        _hudLabel.AddThemeColorOverride("font_color", new Color(1.0f, 1.0f, 0.9f));
        _hudLabel.AddThemeFontSizeOverride("font_size", 14);
        canvas.AddChild(_hudLabel);

        // Tactical Emergency Alert Banner (Top-Center)
        _alertBanner = new Label
        {
            Position = new Vector2(240, 20),
            Size = new Vector2(800, 32),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false
        };
        _alertBanner.AddThemeFontSizeOverride("font_size", 15);
        canvas.AddChild(_alertBanner);

        AddChild(canvas);
    }

    private void SetupAudio()
    {
        try
        {
            // 1. Authoritative Ambient Music & Procedural Soundtrack Manager
            _musicManager = new AmbientMusicManager
            {
                Name = "AmbientMusicManager"
            };
            AddChild(_musicManager);

            // 2. Procedural Seismic Tremor & Flood Rumble Generator
            var gen = new AudioStreamGenerator
            {
                MixRate = 22050.0f,
                BufferLength = 0.2f
            };
            _rumblePlayer = new AudioStreamPlayer
            {
                Name = "TremorRumblePlayer",
                Stream = gen,
                VolumeDb = -4.0f,
                Bus = "Master"
            };
            AddChild(_rumblePlayer);
            _rumblePlayer.Play();
            _rumblePlayback = _rumblePlayer.GetStreamPlayback() as AudioStreamGeneratorPlayback;
            GD.Print("[Chimera] Procedural Tremor/Diluvian Audio Generator online.");
        }
        catch (Exception ex)
        {
            GD.Print($"[Chimera] Audio setup notice (running headless or no physical audio hardware): {ex.Message}");
        }
    }

    private void SetupWeatherParticles()
    {
        try
        {
            _weatherParticleMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(32.0f, 1.0f, 32.0f),
                Direction = new Vector3(0.0f, -1.0f, 0.0f),
                Spread = 5.0f,
                InitialVelocityMin = 18.0f,
                InitialVelocityMax = 26.0f,
                Gravity = new Vector3(0.0f, -9.8f, 0.0f),
                Color = new Color(0.6f, 0.75f, 1.0f, 0.65f)
            };

            var quad = new QuadMesh
            {
                Size = new Vector2(0.06f, 0.45f)
            };

            _weatherParticles = new GpuParticles3D
            {
                Name = "DfWeatherParticles",
                Amount = 1500,
                Lifetime = 1.2,
                Preprocess = 0.5,
                SpeedScale = 1.0f,
                ProcessMaterial = _weatherParticleMaterial,
                DrawPass1 = quad,
                Position = new Vector3(8.0f, 40.0f, 8.0f),
                Emitting = true
            };

            AddChild(_weatherParticles);
            GD.Print("[Chimera] DF Atmospheric Weather GPU Particles initialized.");
        }
        catch (Exception ex)
        {
            GD.Print($"[Chimera] Notice initializing weather particles (running headless): {ex.Message}");
        }
    }

    private List<ChunkMeshData> GenerateInitialWorld(GeologicalStratigraphyGenerator stratigraphy)
    {
        // 1. Generate solid surface geological stratigraphy (soils, sedimentary/metamorphic bedrock) across 9x9 chunks
        var minRegion = new ChunkCoord(-4, 0, -4);
        var maxRegion = new ChunkCoord(4, 6, 4);
        _voxelWorld.GenerateRegion(stratigraphy, minRegion, maxRegion);

        // 2. Carve subterranean cavern systems in deep underground rock layers (Y: 0 to 3, below surface elevation)
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: 1337UL);
        var minCavern = new ChunkCoord(-4, 0, -4);
        var maxCavern = new ChunkCoord(4, 3, 4);
        _voxelWorld.GenerateCavernRegion(cavernGen, minCavern, maxCavern);

        var meshList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, meshList);

        _totalQuads = 0;
        _totalTriangles = 0;
        _chunkQuadCounts.Clear();
        _chunkTriCounts.Clear();
        for (int i = 0; i < meshList.Count; i++)
        {
            _chunkQuadCounts[meshList[i].Coord] = meshList[i].QuadCount;
            _chunkTriCounts[meshList[i].Coord] = meshList[i].TriangleCount;
            _totalQuads += meshList[i].QuadCount;
            _totalTriangles += meshList[i].TriangleCount;
        }

        return meshList;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // 0a. Background Music Controls ([M] Mute, [N] Next, [[] Vol-, []] Vol+)
        if (_musicManager != null && _musicManager.HandleInput(@event))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // 0b. Continuous Tool Hotbar Slot Switching (Keys 1-4) & Sharpening (Key R)
        if (@event is InputEventKey hotbarKey && hotbarKey.Pressed && !hotbarKey.Echo)
        {
            if (hotbarKey.Keycode == Key.Key1)
            {
                _activeHotbarSlot = 1;
                _lastMiningFeedback = "Selected Hotbar [1]: Heavy Pickaxe (1.8kg, 2mm², Pristine S=0.85)";
            }
            else if (hotbarKey.Keycode == Key.Key2)
            {
                _activeHotbarSlot = 2;
                _lastMiningFeedback = "Selected Hotbar [2]: Precision Chisel (0.75kg, 1mm², Pristine S=0.95)";
            }
            else if (hotbarKey.Keycode == Key.Key3)
            {
                _activeHotbarSlot = 3;
                _lastMiningFeedback = "Selected Hotbar [3]: Heavy Warhammer (4.0kg, 350mm², Pristine S=0.02)";
            }
            else if (hotbarKey.Keycode == Key.Key4)
            {
                _activeHotbarSlot = 4;
                _lastMiningFeedback = "Selected Hotbar [4]: Broad Battleaxe (2.5kg, 20mm², Pristine S=0.90)";
            }
            else if (hotbarKey.Keycode == Key.Key5)
            {
                _activeHotbarSlot = 5;
                _lastMiningFeedback = "Selected Hotbar [5]: Granite Bastion Block [Right-Click to Place Fortification Block]";
            }
            else if (hotbarKey.Keycode == Key.Key6)
            {
                _activeHotbarSlot = 6;
                _lastMiningFeedback = "Selected Hotbar [6]: Oak Timber Block [Right-Click to Place Carpentry Wood Block]";
            }
            else if (hotbarKey.Keycode == Key.Key7)
            {
                _activeHotbarSlot = 7;
                _lastMiningFeedback = "Selected Hotbar [7]: Plump Helmet Spores [Right-Click to Plant on Mud Silt/Soil Floor]";
            }
            else if (hotbarKey.Keycode == Key.Key8)
            {
                _activeHotbarSlot = 8;
                _lastMiningFeedback = "Selected Hotbar [8]: Fertile Loam Soil Block [Right-Click to Place Agriculture Soil]";
            }
            else if (hotbarKey.Keycode == Key.R)
            {
                int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
                lock (_hotbarLock)
                {
                    float massLostGrams = _hotbarSlots[idx].HoneSharpness();
                    float massPct = (_hotbarSlots[idx].CurrentGeometry.MassKg / _hotbarSlots[idx].PristineGeometry.MassKg) * 100.0f;
                    _lastMiningFeedback = $"Honed [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} with Whetstone! Edge restored (S={_hotbarSlots[idx].PristineGeometry.SharpnessRatio:F2}), head eroded by -{massLostGrams:F2}g (Mass: {massPct:F1}%)";
                }
                GD.Print($"[Chimera.Tool] Honed {_hotbarSlots[idx].Name}. Mass is now {_hotbarSlots[idx].CurrentGeometry.MassKg:F4} kg (Sharpness: {_hotbarSlots[idx].CurrentGeometry.SharpnessRatio:F2}).");
            }
            else if (hotbarKey.Keycode == Key.F)
            {
                // Anvil Reforging: Uses 1 metal ingot to restore eroded tool mass
                int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
                lock (_hotbarLock)
                {
                    if (_metalIngotInventory > 0)
                    {
                        if (_hotbarSlots[idx].CurrentGeometry.MassKg < _hotbarSlots[idx].PristineGeometry.MassKg - 0.0001f)
                        {
                            _metalIngotInventory--;
                            float priorMass = _hotbarSlots[idx].CurrentGeometry.MassKg;
                            _hotbarSlots[idx].ReforgeAtAnvil();
                            _lastMiningFeedback = $"Reforged [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} at Anvil! Head mass restored ({priorMass:F3}kg -> {_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg). Ingots remaining: {_metalIngotInventory}";
                            GD.Print($"[Chimera.Metallurgy] Reforged {_hotbarSlots[idx].Name} at Anvil. 1 ingot consumed. Remaining: {_metalIngotInventory}");
                        }
                        else
                        {
                            _lastMiningFeedback = $"Anvil inspection: [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} is already at full pristine mass ({_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg).";
                        }
                    }
                    else
                    {
                        _lastMiningFeedback = "Anvil Reforge failed: No refined metal ingots available! Smelt ore or trade with caravans.";
                    }
                }
            }
            else if (hotbarKey.Keycode == Key.T) // Toggle Weather Cycle in simulation
            {
                if (_weatherEngine != null)
                {
                    ref var w = ref _weatherEngine.GetCell(8, 8);
                    w.Precipitation = w.Precipitation switch
                    {
                        DfPrecipitationType.None => DfPrecipitationType.Rain,
                        DfPrecipitationType.Rain => DfPrecipitationType.Snow,
                        DfPrecipitationType.Snow => DfPrecipitationType.BloodRain,
                        DfPrecipitationType.BloodRain => DfPrecipitationType.ThrillingSludge,
                        _ => DfPrecipitationType.None
                    };
                    w.PrecipitationIntensity = w.Precipitation == DfPrecipitationType.None ? 0.0f : 0.85f;
                    _lastMiningFeedback = $"Atmospheric Weather toggled: {w.Precipitation} [60Hz Core Simulation]";
                    GD.Print($"[Chimera.Weather] User toggled atmospheric precipitation to {w.Precipitation}.");
                }
            }
        }

        // 1. Z-Level Slice Controls (Q/E, PageUp/PageDown, or Ctrl + MouseWheel)
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo && _cameraController?.Mode == CameraMode.CommanderOrbit)
        {
            if (keyEvent.Keycode == Key.E || keyEvent.Keycode == Key.Pageup)
            {
                _currentSliceY = Mathf.Clamp(_currentSliceY + 1.0f, 2.0f, 256.0f);
                _voxelPresentation?.SetSliceY(_currentSliceY);
            }
            else if (keyEvent.Keycode == Key.Q || keyEvent.Keycode == Key.Pagedown)
            {
                _currentSliceY = Mathf.Clamp(_currentSliceY - 1.0f, 2.0f, 256.0f);
                _voxelPresentation?.SetSliceY(_currentSliceY);
            }
        }
        else if (@event is InputEventMouseButton mbWheel && mbWheel.Pressed && (mbWheel.CtrlPressed || Input.IsKeyPressed(Key.Ctrl)))
        {
            if (mbWheel.ButtonIndex == MouseButton.WheelUp)
            {
                _currentSliceY = Mathf.Clamp(_currentSliceY + 1.0f, 2.0f, 256.0f);
                _voxelPresentation?.SetSliceY(_currentSliceY);
                GetViewport().SetInputAsHandled();
                return;
            }
            else if (mbWheel.ButtonIndex == MouseButton.WheelDown)
            {
                _currentSliceY = Mathf.Clamp(_currentSliceY - 1.0f, 2.0f, 256.0f);
                _voxelPresentation?.SetSliceY(_currentSliceY);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        // 2. Interactive Voxel Mining & Placing in 3D
        if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (_cameraController?.Camera != null)
            {
                var cam = _cameraController.Camera;
                var camPos = cam.GlobalPosition;
                var camFwd = -cam.GlobalTransform.Basis.Z;

                SVector3 origin;
                SVector3 dir;
                float maxDist;

                if (_cameraController.Mode == CameraMode.CommanderOrbit)
                {
                    var rayOrigin = cam.ProjectRayOrigin(mb.Position);
                    var rayNormal = cam.ProjectRayNormal(mb.Position);
                    origin = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
                    dir = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
                    maxDist = 160.0f;
                }
                else
                {
                    origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
                    dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
                    maxDist = 10.0f;
                }

                // Left Click -> Mine Voxel via Universal Kinetic Striker
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit))
                    {
                        _colonistHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
                        float workSpeed = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(manip, cons);
                        var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
                        int slotIdx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);

                        _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, Striker: toolStriker, SlotIndex: slotIdx));
                    }
                }
                // Right Click -> Place Voxel or Plant Subterranean Seed
                else if (mb.ButtonIndex == MouseButton.Right)
                {
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit))
                    {
                        var (placeX, placeY, placeZ) = hit.PlacementVoxel;

                        if (_activeHotbarSlot == 7) // Plump Helmet Spores
                        {
                            // Validate subterranean agriculture requirements:
                            // Check floor voxel directly beneath placement coordinate (placeY - 1)
                            var floorVoxel = _voxelWorld.GetVoxel(placeX, placeY - 1, placeZ);
                            bool hasMudSilt = floorVoxel.CustomData.MudSilt >= MudSiltDepth.LightDust;
                            bool isSoil = !floorVoxel.IsAir && MaterialRegistry.GetProperties(floorVoxel.Material).Category == MaterialCategory.Soil;

                            if (hasMudSilt || isSoil)
                            {
                                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.FloraPlumpHelmet, IsMine: false));
                                if (_subterraneanFlora != null && _subterraneanFlora.InBounds(placeX, placeY, placeZ))
                                {
                                    _subterraneanFlora.PlantFlora(placeX, placeY, placeZ, DfSubterraneanFloraType.PlumpHelmet);
                                }
                                string floorDesc = hasMudSilt ? $"Mud Silt ({floorVoxel.CustomData.MudSilt})" : $"Soil ({floorVoxel.Material})";
                                _lastMiningFeedback = $"Planted Plump Helmet crop at ({placeX}, {placeY}, {placeZ}) on {floorDesc} floor! [Subterranean Agriculture]";
                                GD.Print($"[Chimera.Agriculture] Planted Plump Helmet at ({placeX},{placeY},{placeZ}) on {floorDesc} floor.");
                            }
                            else
                            {
                                string floorMatName = floorVoxel.IsAir ? "Air" : floorVoxel.Material.ToString();
                                _lastMiningFeedback = $"Cannot plant Plump Helmet: Floor ({floorMatName}) lacks mud silt or soil! Underground crops require silt or soil.";
                                GD.Print($"[Chimera.Agriculture] Planting failed at ({placeX},{placeY},{placeZ}): floor is {floorMatName} with 0 mud silt.");
                            }
                        }
                        else
                        {
                            // Select construction material based on active hotbar slot
                            MaterialId buildMat = _activeHotbarSlot switch
                            {
                                1 => MaterialId.RockLimestone,  // Heavy Pickaxe -> Limestone fort block
                                2 => MaterialId.RockSandstone,  // Chisel -> Carved Sandstone block
                                3 => MaterialId.RockGranite,    // Warhammer -> Heavy Granite bastion block
                                4 => MaterialId.RockBasalt,     // Battleaxe -> Volcanic Basalt palisade block
                                5 => MaterialId.RockGranite,    // Dedicated Granite Bastion Block
                                6 => MaterialId.WoodOak,        // Dedicated Oak Timber Wood Block
                                8 => MaterialId.SoilLoam,       // Dedicated Fertile Loam Soil Block
                                _ => MaterialId.RockLimestone
                            };

                            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, buildMat, IsMine: false));
                            _lastMiningFeedback = $"Constructed {buildMat} at ({placeX}, {placeY}, {placeZ}) [Fortification Construction]";
                        }
                    }
                }
            }
        }
    }

    private void StartSimulationWorker()
    {
        _simCts = new CancellationTokenSource();
        var token = _simCts.Token;

        _simTask = Task.Run(async () =>
        {
            ulong microTick = 0;
            ulong simTick = 0;
            var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16.666));
            var publishedPawns = new PawnRenderState[_creatureAgents.Length];
            var activeCaveIns = new List<DfCaveInEvent>();
            var caveInEvents = new DfCaveInEvent[32];

            while (!token.IsCancellationRequested && await timer.WaitForNextTickAsync(token))
            {
                microTick++;
                activeCaveIns.Clear();

                // Process pending voxel edits from presentation thread in worker loop (CRIT-01 mitigation)
                while (_pendingEdits.TryDequeue(out var edit))
                {
                    if (edit.IsMine)
                    {
                        var key = (edit.X, edit.Y, edit.Z);
                        _accumulatedMiningDamage.TryGetValue(key, out float priorDamage);

                        var striker = edit.Striker.MassKg > 0.01f ? edit.Striker : StrikerGeometry.CreatePickaxe();

                        if (_voxelWorld.MineVoxelWithStriker(
                            edit.X, edit.Y, edit.Z,
                            in striker,
                            out var minedMaterial,
                            out var outcome,
                            out var resultingStriker,
                            priorDamage))
                        {
                            _needsRemesh = true;
                            _accumulatedMiningDamage.Remove(key);

                            float deltaSharpness = striker.SharpnessRatio - resultingStriker.SharpnessRatio;
                            if (edit.SlotIndex >= 0 && edit.SlotIndex < _hotbarSlots.Length)
                            {
                                lock (_hotbarLock)
                                {
                                    _hotbarSlots[edit.SlotIndex].CurrentGeometry = resultingStriker;
                                }
                            }

                            if (deltaSharpness > 0.0001f)
                            {
                                _lastMiningFeedback = $"Fractured {minedMaterial}! Newton Dulling: S={resultingStriker.SharpnessRatio:F3} (-{deltaSharpness:F4} wear)";
                            }
                            else
                            {
                                _lastMiningFeedback = $"Fractured {minedMaterial}! Applied Shear: {outcome.AppliedShearStressKpa:N0} kPa >= Fracture";
                            }
                            GD.Print($"[Chimera.Mining] {minedMaterial} shattered at ({edit.X},{edit.Y},{edit.Z})! Stress: {outcome.AppliedShearStressKpa:N0} kPa | Dulling: S={resultingStriker.SharpnessRatio:F3}");

                            int caveInCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, edit.X, edit.Y, edit.Z, caveInEvents.AsSpan());
                            for (int i = 0; i < caveInCount; i++)
                            {
                                activeCaveIns.Add(caveInEvents[i]);
                            }
                        }
                        else
                        {
                            float deltaSharpness = striker.SharpnessRatio - resultingStriker.SharpnessRatio;
                            if (edit.SlotIndex >= 0 && edit.SlotIndex < _hotbarSlots.Length)
                            {
                                lock (_hotbarLock)
                                {
                                    _hotbarSlots[edit.SlotIndex].CurrentGeometry = resultingStriker;
                                }
                            }

                            if (outcome.StrikeType == DfStrikeResultType.Deflected)
                            {
                                if (deltaSharpness > 0.0001f)
                                {
                                    _lastMiningFeedback = $"Deflected off {minedMaterial}! Newton Dulling: S={resultingStriker.SharpnessRatio:F3} (-{deltaSharpness:F4} wear)";
                                }
                                else
                                {
                                    _lastMiningFeedback = $"Deflected off {minedMaterial}! Shear: {outcome.AppliedShearStressKpa:N0} kPa < Yield";
                                }
                                GD.Print($"[Chimera.Mining] Deflected off {minedMaterial} at ({edit.X},{edit.Y},{edit.Z}) | Dulling: S={resultingStriker.SharpnessRatio:F3}");
                            }
                            else
                            {
                                _accumulatedMiningDamage[key] = priorDamage + outcome.DamageDealt;
                                if (deltaSharpness > 0.0001f)
                                {
                                    _lastMiningFeedback = $"Chipped {minedMaterial} (Stress: {outcome.AppliedShearStressKpa:N0} kPa, Progress: {outcome.ExcavationProgress * 100:F0}%, S={resultingStriker.SharpnessRatio:F3}, -{deltaSharpness:F4} wear)";
                                }
                                else
                                {
                                    _lastMiningFeedback = $"Chipped {minedMaterial} (Stress: {outcome.AppliedShearStressKpa:N0} kPa, Progress: {outcome.ExcavationProgress * 100:F0}%)";
                                }
                                GD.Print($"[Chimera.Mining] Chipped {minedMaterial} at ({edit.X},{edit.Y},{edit.Z}) (Progress: {outcome.ExcavationProgress * 100:F0}%) | Dulling: S={resultingStriker.SharpnessRatio:F3}");
                            }
                        }
                    }
                    else
                    {
                        if (_voxelWorld.PlaceVoxel(edit.X, edit.Y, edit.Z, edit.Material))
                        {
                            _needsRemesh = true;
                            int caveInCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, edit.X, edit.Y, edit.Z, caveInEvents.AsSpan(), scanRadius: 4, scanHeight: 4);
                            for (int i = 0; i < caveInCount; i++)
                            {
                                activeCaveIns.Add(caveInEvents[i]);
                            }
                        }
                    }
                }

                // 60 Hz Micro-tick continuous ecology evaluation with 3D VoxelPathfinder obstacle avoidance
                _ecologyRealizer.StepMicroTick(_creatureAgents.AsSpan(0, 4), _hazardCycle, _evacuationController, _agentStates, microTick, _voxelWorld, _pathfinder);

                // 60 Hz Micro-tick continuous RimWorld humanoid simulation (needs, jobs, 3D locomotion)
                StepColonistMicroTick(microTick, simTick);

                // 60 Hz Micro-tick Authoritative Hero Kinematics stepped against VoxelWorld
                AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in _heroInput);

                // 1 Hz Simulation tick for weather progression & den lockdowns
                if (microTick % 60 == 0)
                {
                    simTick++;
                    _hazardCycle.StepSimulationTick(simTick);
                    _evacuationController.StepSimulation(_creatureAgents.AsSpan(0, 4), _hazardCycle);
                    _subterraneanFlora?.StepGrowth(_voxelWorld, offsetX: 0, offsetY: 0, offsetZ: 0, growthMultiplier: 1.0f, dtSeconds: 1.0f);

                    // Step DF Atmospheric Weather Engine (Degrees Urist converted from Kelvin)
                    float uristTemp = DfMaterialTensor.KelvinToUrist(_hazardCycle.AmbientTemperatureKelvin);
                    _weatherEngine?.Step(ambientTempUrist: uristTemp, densitySliderVal: 0.5f, evilFrequencySliderVal: 0.2f, dtSeconds: 1.0f);
                }

                // Drain Narrative Directives from the Director Event Sink (zero steady-state allocation)
                int directiveCount = _narrativeEventSink.DrainDirectivesForTick(microTick, _drainedDirectives.AsSpan());
                for (int d = 0; d < directiveCount; d++)
                {
                    ApplyNarrativeDirective(in _drainedDirectives[d]);
                }

                // Asynchronous periodic Narrative Telemetry evaluation (every 300 ticks = 5 seconds)
                if (microTick % 300 == 0 && (microTick - _lastDirectorEvaluationTick) >= 300)
                {
                    _lastDirectorEvaluationTick = microTick;
                    TriggerNarrativeDirectorEvaluation(microTick, simTick);
                }

                // If user mined or placed voxels, remesh dirty chunks
                List<ChunkMeshData>? dirtyMeshes = null;
                if (_needsRemesh)
                {
                    _needsRemesh = false;
                    dirtyMeshes = new List<ChunkMeshData>();
                    int count = _voxelWorld.RemeshDirty(_mesher, dirtyMeshes);
                    if (count > 0)
                    {
                        foreach (var m in dirtyMeshes)
                        {
                            _chunkQuadCounts[m.Coord] = m.QuadCount;
                            _chunkTriCounts[m.Coord] = m.TriangleCount;
                        }
                        int totalQ = 0;
                        int totalT = 0;
                        foreach (var q in _chunkQuadCounts.Values) totalQ += q;
                        foreach (var t in _chunkTriCounts.Values) totalT += t;
                        _totalQuads = totalQ;
                        _totalTriangles = totalT;
                    }
                }

                // Project creature agent states into presentation structs (zero steady-state allocation)
                CreatureRenderProjector.Project(_creatureAgents, publishedPawns, out int written);

                var projectedEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle, _weatherEngine, 8, 8);

                // Publish snapshot atomically
                var updated = new WorldRenderSnapshot(
                    microTickIndex: microTick,
                    simulationTickIndex: simTick,
                    dirtyMeshes: dirtyMeshes,
                    pawns: publishedPawns,
                    environment: projectedEnv,
                    heroKinematicState: _heroKinematicBody,
                    caveInEvents: activeCaveIns.Count > 0 ? activeCaveIns.ToArray() : null);

                _snapshotBuffer.Publish(updated);
            }
        }, token);
    }

    private void StepColonistMicroTick(ulong microTick, ulong simTick)
    {
        // 1. Advance needs every second (60 micro-ticks)
        if (microTick % 60 == 0)
        {
            _colonistNeeds.StepSimulationTicks(simTick, 1);

            // Compute mood and evaluate mental state
            float needOffset = _colonistNeeds.CalculateTotalNeedMoodOffset(out _, out _, out _, out _, out _, out _, out _);
            float mood = Math.Clamp(0.50f + (needOffset / 100.0f), 0.0f, 1.0f);
            _colonistMental.StepMentalState((long)microTick, mood, in _colonistProfile, memoryPool: null, elapsedTicks: 60);

            _creatureAgents[4].Mood = mood;
            _creatureAgents[4].IsInMentalBreak = _colonistMental.IsInMentalBreak;
        }

        // 2. Job Evaluation if idle and no active path
        if (_colonistJobDriver.CurrentJob == PawnJobKind.Idle && !_colonistJobDriver.Locomotion.HasActivePath)
        {
            var nextJob = _colonistJobDriver.EvaluateHighestPriorityJob(_colonistNeeds, _colonistMental, out _);
            SVector3 targetPos = _diningTablePos;

            switch (nextJob)
            {
                case PawnJobKind.SeekFood:
                    targetPos = _diningTablePos;
                    break;
                case PawnJobKind.SeekBed:
                    targetPos = _strawBedPos;
                    break;
                case PawnJobKind.SeekRecreation:
                    targetPos = _shrinePos;
                    break;
                case PawnJobKind.ExecuteBreakDirective:
                    targetPos = new SVector3(14, _diningTablePos.Y, 14);
                    break;
                default:
                    // When idle, alternate leisurely stroll between resting area and hearth
                    targetPos = (microTick / 600) % 2 == 0 ? _diningTablePos : _strawBedPos;
                    break;
            }

            _colonistJobDriver.StartJob(nextJob, targetPos, _pathfinder, _voxelWorld, _creatureAgents[4].Position, microTick);
        }

        // 3. Step active job & locomotion (60Hz)
        var pos = _creatureAgents[4].Position;
        _colonistJobDriver.StepJobMicroTick(
            microTick,
            _voxelWorld,
            in _colonistHealth,
            _colonistNeeds,
            ref pos,
            ref _colonistVelocity,
            out float legSwing,
            out float armSwing);

        _creatureAgents[4].Position = pos;
        if (_colonistVelocity.LengthSquared() > 0.001f)
        {
            _creatureAgents[4].HeadingRadians = MathF.Atan2(_colonistVelocity.X, _colonistVelocity.Z);
        }
        _creatureAgents[4].LegSwingAngleRad = legSwing;
        _creatureAgents[4].ArmSwingAngleRad = armSwing;
    }

    public override void _Process(double delta)
    {
        // 1. Capture Player Input Intent from CameraController and stream to Sim Worker
        if (_cameraController != null)
        {
            _heroInput = _cameraController.GetHeroInputIntent();
        }

        // 2. Apply Authoritative Hero State from Simulation Snapshot to Presentation CameraController
        if (_snapshotBuffer != null && _cameraController != null)
        {
            var snapshot = _snapshotBuffer.Current;
            _cameraController.ApplyAuthoritativeHeroState(snapshot.HeroKinematicState);

            // Cave-In Telemetry & Alert Banner
            if (snapshot.CaveInEvents.Count > 0)
            {
                float totalJoules = 0;
                for (int i = 0; i < snapshot.CaveInEvents.Count; i++)
                {
                    totalJoules += snapshot.CaveInEvents[i].KineticEnergyJoules;
                }

                if (_alertBanner != null)
                {
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"⚠ STRUCTURAL CAVE-IN COLLAPSE! {snapshot.CaveInEvents.Count} BLOCKS FELL ({totalJoules:N0} J) — IMPACT DEBRIS ON FLOOR";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.35f, 0.15f));
                }
                GD.Print($"[MainWorld] DF Cave-in collapse triggered! {snapshot.CaveInEvents.Count} blocks fell ({totalJoules:F1} J).");
            }
        }

        // 3. Update Bayer-Dithered Ray Roof Cutaway Uniforms
        if (_voxelPresentation != null && _cameraController != null)
        {
            float targetAlpha = _cameraController.Mode != CameraMode.CommanderOrbit ? 1.0f : 0.0f;
            _focusAlpha = Mathf.MoveToward(_focusAlpha, targetAlpha, (float)delta * 3.0f);
            var focusPos = _cameraController.HeroPosition;
            var camPos = _cameraController.Camera.GlobalPosition;
            _voxelPresentation.SetCutawayFocus(focusPos, _focusAlpha, radius: 12.0f, height: 10.0f, camPos);
        }

        // Update physical shelter door appearance based on lockdown state
        if (_shelterDoorMaterial != null && _hazardCycle != null)
        {
            if (_hazardCycle.SheltersLocked)
            {
                _shelterDoorMaterial.AlbedoColor = new Color(0.95f, 0.15f, 0.15f);
                _shelterDoorMaterial.Emission = new Color(1.0f, 0.2f, 0.2f);
                _shelterDoorMaterial.EmissionEnergyMultiplier = 4.0f;
            }
            else
            {
                _shelterDoorMaterial.AlbedoColor = new Color(0.1f, 0.85f, 0.4f);
                _shelterDoorMaterial.Emission = new Color(0.2f, 1.0f, 0.5f);
                _shelterDoorMaterial.EmissionEnergyMultiplier = 2.0f;
            }
        }

        // Update weather GPU particles and visual atmosphere from simulation snapshot
        if (_weatherParticles != null && _weatherParticleMaterial != null && _snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            var pType = (DfPrecipitationType)env.PrecipitationType;

            if (pType == DfPrecipitationType.None || env.RainIntensity <= 0.01f)
            {
                _weatherParticles.Emitting = false;
            }
            else
            {
                _weatherParticles.Emitting = true;
                _weatherParticles.Amount = (int)Mathf.Clamp(env.RainIntensity * 2000.0f, 200.0f, 3000.0f);

                switch (pType)
                {
                    case DfPrecipitationType.Snow:
                        _weatherParticleMaterial.Color = new Color(0.95f, 0.95f, 1.0f, 0.85f);
                        _weatherParticleMaterial.InitialVelocityMin = 2.0f;
                        _weatherParticleMaterial.InitialVelocityMax = 5.0f;
                        _weatherParticleMaterial.Gravity = new Vector3(0.0f, -2.5f, 0.0f);
                        _weatherParticleMaterial.Spread = 25.0f;
                        break;
                    case DfPrecipitationType.BloodRain:
                        _weatherParticleMaterial.Color = new Color(0.85f, 0.08f, 0.08f, 0.75f);
                        _weatherParticleMaterial.InitialVelocityMin = 18.0f;
                        _weatherParticleMaterial.InitialVelocityMax = 26.0f;
                        _weatherParticleMaterial.Gravity = new Vector3(0.0f, -9.8f, 0.0f);
                        _weatherParticleMaterial.Spread = 5.0f;
                        break;
                    case DfPrecipitationType.ThrillingSludge:
                        _weatherParticleMaterial.Color = new Color(0.35f, 0.55f, 0.15f, 0.90f);
                        _weatherParticleMaterial.InitialVelocityMin = 8.0f;
                        _weatherParticleMaterial.InitialVelocityMax = 14.0f;
                        _weatherParticleMaterial.Gravity = new Vector3(0.0f, -8.0f, 0.0f);
                        _weatherParticleMaterial.Spread = 12.0f;
                        break;
                    case DfPrecipitationType.Rain:
                    default:
                        _weatherParticleMaterial.Color = new Color(0.6f, 0.75f, 1.0f, 0.65f);
                        _weatherParticleMaterial.InitialVelocityMin = 18.0f;
                        _weatherParticleMaterial.InitialVelocityMax = 26.0f;
                        _weatherParticleMaterial.Gravity = new Vector3(0.0f, -9.8f, 0.0f);
                        _weatherParticleMaterial.Spread = 5.0f;
                        break;
                }
            }
        }

        // Tactical Emergency Alert Banner update
        if (_alertBanner != null && _hazardCycle != null && _snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            switch (_hazardCycle.CurrentPhase)
            {
                case RainHazardPhase.PrecycleTremor:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"⚠ TACTICAL WARNING: PRECYCLE SEISMIC TREMORS DETECTED [FORCE: {_hazardCycle.TremorIntensity * 100:F0}%] — SEEK SHELTER IMMEDIATELY";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.2f));
                    break;
                case RainHazardPhase.WaterAccumulation:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"🌧 CRITICAL ALERT: WATER ACCUMULATION & FLOOD DETECTED — SHELTER DOORS LOCKING IN {env.HazardTimeRemainingSeconds:F0}s";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.5f, 0.1f));
                    break;
                case RainHazardPhase.LethalDownpour:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"☠ DILUVIAN EMERGENCY: LETHAL DOWNPOUR ACTIVE (>15,000 N CRUSH) — BUNKER LOCKED — EVACUATION SEALED";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.2f, 0.2f));
                    break;
                case RainHazardPhase.ShelterHibernation:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"🛡 HIBERNATION ACTIVE: CREATURES SAFE IN BUNKER ALPHA — ATMOSPHERIC EQUALIZATION";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(0.2f, 0.85f, 0.95f));
                    break;
                default:
                    _alertBanner.Visible = false;
                    break;
            }
        }

        // Update contextual background music state
        if (_musicManager != null)
        {
            var musicCtx = MusicContext.SurfaceDay;
            if (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                musicCtx = MusicContext.StormTension;
            }
            else if (_cameraController != null && _cameraController.HeroPosition.Y < 32.0f)
            {
                musicCtx = MusicContext.Subterranean;
            }
            else if (_hazardCycle != null && _hazardCycle.SheltersLocked)
            {
                musicCtx = MusicContext.ShelterRefuge;
            }
            _musicManager.UpdateContext(musicCtx);
        }

        // Procedural Audio Rumble Generation for seismic tremors and downpour
        if (_rumblePlayback != null && _hazardCycle != null)
        {
            float intensity = Math.Clamp(_hazardCycle.TremorIntensity, 0.0f, 1.0f);
            if (_hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                intensity = 1.0f;
            }

            int framesAvailable = _rumblePlayback.GetFramesAvailable();
            if (intensity > 0.02f)
            {
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePhase += 45.0f * (float)Math.PI * 2.0f / 22050.0f;
                    if (_rumblePhase > (float)Math.PI * 2.0f) _rumblePhase -= (float)Math.PI * 2.0f;

                    float sine = MathF.Sin(_rumblePhase);
                    float noise = (float)(_audioRng.NextDouble() * 2.0 - 1.0);
                    float sample = (sine * 0.6f + noise * 0.4f) * intensity * 0.35f;

                    _rumblePlayback.PushFrame(new Vector2(sample, sample));
                }
            }
            else
            {
                // Feed smooth zero frames to prevent WASAPI buffer starvation & device re-activations
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePlayback.PushFrame(Vector2.Zero);
                }
            }
        }

        if (_hudLabel != null && _snapshotBuffer != null)
        {
            int fps = (int)Engine.GetFramesPerSecond();
            string modeStr = _cameraController != null ? _cameraController.Mode.ToString() : "N/A";
            var env = _snapshotBuffer.Current.Environment;

            string hazardStatus = env.LethalCrushingRainActive
                ? "LETHAL DOWNPOUR (>15,000 N CRUSH)"
                : _hazardCycle != null ? _hazardCycle.CurrentPhase.ToString() : "N/A";

            string lockStatus = _hazardCycle != null && _hazardCycle.SheltersLocked
                ? "LOCKED / SEALED"
                : "OPEN";

            int occupants = _surfaceDen != null ? _surfaceDen.Occupants.Count : 0;
            int maxCap = _surfaceDen != null ? _surfaceDen.MaxCapacity : 0;

            string predState = _agentStates != null && _agentStates.Length > 0 ? _agentStates[0].ToString() : "N/A";
            string prey1State = _agentStates != null && _agentStates.Length > 1 ? _agentStates[1].ToString() : "N/A";
            string prey2State = _agentStates != null && _agentStates.Length > 2 ? _agentStates[2].ToString() : "N/A";
            string scavState = _agentStates != null && _agentStates.Length > 3 ? _agentStates[3].ToString() : "N/A";
            string colonistBreak = _colonistMental != null && _colonistMental.IsInMentalBreak
                ? _colonistMental.CurrentDirective.Kind.ToString()
                : "None";

            string sprintStr = Input.IsKeyPressed(Key.Shift) ? " [SPRINT]" : "";
            string heroKinematics = _cameraController != null
                ? $"Hero: Pos ({_cameraController.HeroPosition.X:F1}, {_cameraController.HeroPosition.Y:F1}, {_cameraController.HeroPosition.Z:F1}) | Vel: ({_cameraController.HeroVelocity.X:F1}, {_cameraController.HeroVelocity.Y:F1}, {_cameraController.HeroVelocity.Z:F1}){sprintStr} | Grounded: {_cameraController.IsGrounded} | Sim Authority: 60Hz Core"
                : "Hero: N/A";

            _colonistHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
            float workSpeed = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(manip, cons);
            var (activeName, activeStriker, condPct, pristineSharpness, massPct, pristineMass) = GetActiveStriker(workSpeed);

            string h1 = _activeHotbarSlot == 1 ? ">>> [1] Pickaxe <<<" : "[1] Pickaxe";
            string h2 = _activeHotbarSlot == 2 ? ">>> [2] Chisel <<<" : "[2] Chisel";
            string h3 = _activeHotbarSlot == 3 ? ">>> [3] Warhammer <<<" : "[3] Warhammer";
            string h4 = _activeHotbarSlot == 4 ? ">>> [4] Battleaxe <<<" : "[4] Battleaxe";
            string h5 = _activeHotbarSlot == 5 ? ">>> [5] Granite Fort <<<" : "[5] Granite Fort";
            string h6 = _activeHotbarSlot == 6 ? ">>> [6] Oak Wood <<<" : "[6] Oak Wood";
            string h7 = _activeHotbarSlot == 7 ? ">>> [7] Plump Helmet Spawn <<<" : "[7] Plump Helmet Spawn";
            string h8 = _activeHotbarSlot == 8 ? ">>> [8] Loam Soil <<<" : "[8] Loam Soil";
            string hotbarStr = $"Hotbar: {h1} | {h2} | {h3} | {h4} | {h5} | {h6} | {h7} | {h8}\nMaintenance: [R] Hone Edge | [F] Anvil Reforge ({_metalIngotInventory} Ingots)";

            string strikerTelemetry = _activeHotbarSlot <= 4
                ? $"Active Tool: {activeName} | Condition: {condPct:F1}% (S={activeStriker.SharpnessRatio:F3}/{pristineSharpness:F2}) | Mass: {activeStriker.MassKg:F3}kg ({massPct:F1}% of {pristineMass:F2}kg) | Vel: {activeStriker.VelocityMs:F1}m/s | Tip: {activeStriker.ContactAreaMm2:F1}mm² | Mom: {activeStriker.Momentum:F1} N·s | Energy: {activeStriker.KineticEnergyJoules:F1} J"
                : _activeHotbarSlot == 7
                    ? $"Active Item: [7] Plump Helmet Spawn (Fungal Seed) | Requires: Floor with Mud Silt >= LightDust or Soil | [Right-Click] Plant Seed | [Left-Click] Strike/Harvest"
                    : $"Active Item: [{_activeHotbarSlot}] {activeName} | Action: [Right-Click] Place Block | [Left-Click] Strike/Mine";

            string weatherDesc = ((DfPrecipitationType)env.PrecipitationType).ToString();
            string weatherTelemetry = $"Weather: {weatherDesc} (Intensity: {env.RainIntensity * 100:F0}%, Film: {env.SurfaceAccumulationMm:F1}mm) [T to toggle weather]";

            _hudLabel.Text =
                $"Project Chimera — 3D Voxel Engine & Realized Ecosystem\n" +
                $"FPS: {fps} | Camera: {modeStr} (Press [Tab] or [H] to toggle)\n" +
                $"Greedy Quads: {_totalQuads:N0} | Triangles: {_totalTriangles:N0} | Z-Slice: {_currentSliceY:F0} (Q/E or Ctrl+Wheel) | Cutaway: {_focusAlpha * 100:F0}%\n" +
                $"{heroKinematics}\n" +
                $"{weatherTelemetry}\n" +
                $"Hazard Phase: {hazardStatus} | Rain Force: {_hazardCycle?.KineticCrushForceNewtons ?? 0:F0} N | Time to Lethal: {env.HazardTimeRemainingSeconds:F0}s\n" +
                $"Shelter Den Alpha: {lockStatus} ({occupants}/{maxCap} occupants)\n" +
                $"Creatures: Predator [{predState}], Prey 1 [{prey1State}], Prey 2 [{prey2State}], Scavenger [{scavState}]\n" +
                $"Colonist Pawn: Job [{_colonistJobDriver?.CurrentJob}] | Mood: {(_creatureAgents.Length > 4 ? _creatureAgents[4].Mood * 100 : 0):F0}% | Food: {(_colonistNeeds?.FoodSaturation ?? 0) * 100:F0}% | Rest: {(_colonistNeeds?.RestEnergy ?? 0) * 100:F0}% | Joy: {(_colonistNeeds?.JoyLevel ?? 0) * 100:F0}% | Break: {colonistBreak}\n" +
                $"{hotbarStr}\n" +
                $"{strikerTelemetry}\n" +
                $"Striker Mining: {_lastMiningFeedback}\n" +
                $"Narrator Storyteller: {_lastNarratorNarration} [Tone: {_lastNarratorEmotion}]\n" +
                $"{_musicManager?.StatusSummary ?? ""}\n" +
                $"Actions: [1-8] Hotbar | [R] Hone Edge | [F] Anvil Reforge | [T] Weather Cycle | [Left-Click] Strike/Mine | [Right-Click] Place/Plant Seed\n" +
                $"Commander: WASD Pan | Q/E or Ctrl+Wheel Z-Slice | Scroll Zoom | Right-Drag Orbit\n" +
                $"Hero: Mouse Look | WASD Move | Space Jump | Shift Sprint (60Hz Swept AABB Physics)";
        }
    }

    private void ApplyNarrativeDirective(in NarrativeDirectiveRecord directive)
    {
        switch (directive.Kind)
        {
            case DirectiveKind.IncidentTrigger:
            {
                if (!string.IsNullOrEmpty(directive.ParameterKey))
                {
                    GD.Print($"[Chimera.Director] Executing incident directive: '{directive.ParameterKey}' (Value={directive.ParameterValue})");
                    if (_alertBanner != null)
                    {
                        _alertBanner.Visible = true;
                        _alertBanner.Text = $"📜 STORYTELLER INCIDENT: {directive.ParameterKey.ToUpperInvariant()}!";
                        _alertBanner.AddThemeColorOverride("font_color", new Color(0.95f, 0.8f, 0.2f));
                    }
                }
                break;
            }

            case DirectiveKind.MentalBreakTrigger:
            {
                if (directive.TargetEntityId == 201 && _colonistMental != null && !_colonistMental.IsInMentalBreak)
                {
                    GD.Print($"[Chimera.Director] Executing mental break directive on colonist pawn 201: {directive.ParameterKey}");
                    _colonistMental.TriggerMentalBreak(StagedBreakTier.Major, (long)directive.TargetMicroTick, in _colonistProfile);
                }
                break;
            }

            case DirectiveKind.EcologyHazardTrigger:
            {
                GD.Print($"[Chimera.Director] Executing ecology hazard directive: {directive.ParameterKey}");
                break;
            }

            case DirectiveKind.WeatherShift:
            {
                GD.Print($"[Chimera.Director] Executing weather shift directive: {directive.ParameterKey} (Target={directive.ParameterValue})");
                break;
            }

            default:
                break;
        }

        if (!string.IsNullOrWhiteSpace(directive.Performance.DialogueText))
        {
            _lastNarratorNarration = $"[{directive.Performance.SpeakerRoleOrId}] \"{directive.Performance.DialogueText}\"";
            _lastNarratorEmotion = directive.Performance.EmotionTag;
        }
    }

    private void TriggerNarrativeDirectorEvaluation(ulong microTick, ulong simTick)
    {
        if (_directorOrchestrator == null) return;

        var focalPawns = new List<FocalPawnDigest>
        {
            new FocalPawnDigest(
                pawnId: 201,
                name: "Kael",
                moodSlider: _creatureAgents.Length > 4 ? _creatureAgents[4].Mood : 0.75f,
                movingCapacity: 1.0f,
                healthPercentage: 1.0f,
                mentalBreakImminent: _colonistMental != null && _colonistMental.IsInMentalBreak,
                dominantThought: _colonistJobDriver?.CurrentJob.ToString() ?? "Wandering"
            )
        };

        var recentEvents = new List<string>
        {
            $"Hazard cycle phase: {_hazardCycle?.CurrentPhase}",
            $"Colonist job: {_colonistJobDriver?.CurrentJob}",
            $"Mining feedback: {_lastMiningFeedback}"
        };

        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: microTick,
            aggregateTensionSlider: _hazardCycle?.CurrentPhase == RainHazardPhase.LethalDownpour ? 0.95f : 0.45f,
            currentArcName: _hazardCycle?.CurrentPhase.ToString() ?? "Calm",
            threatPointsBudget: 250.0f,
            ambientTemperatureK: 293.15f,
            weatherIntensity: _hazardCycle != null ? (_hazardCycle.KineticCrushForceNewtons / 15000.0f) : 0.0f,
            focalPawns: focalPawns,
            recentLedgerEvents: recentEvents
        );

        _ = Task.Run(async () =>
        {
            try
            {
                await _directorOrchestrator.ProcessTelemetryAsync(snapshot);
            }
            catch (Exception ex)
            {
                GD.Print($"[Chimera.Director] Telemetry processing notice: {ex.Message}");
            }
        });
    }

    private void OnDirectorPerformanceScript(PerformanceScriptRecord script)
    {
        _lastNarratorNarration = $"[{script.SpeakerRoleOrId}] \"{script.DialogueText}\"";
        _lastNarratorEmotion = script.EmotionTag;
        GD.Print($"[Chimera.Narrator] Spoken ({script.EmotionTag}): \"{script.DialogueText}\"");
    }

    public override void _ExitTree()
    {
        _simCts?.Cancel();
        _simCts?.Dispose();
        _directorOrchestrator?.Dispose();
        _rumblePlayback = null;
        if (_rumblePlayer != null)
        {
            _rumblePlayer.Stop();
        }
    }
}
