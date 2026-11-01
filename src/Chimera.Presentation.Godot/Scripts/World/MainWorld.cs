using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Realization;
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

        public HotbarToolSlot(string name, StrikerGeometry pristine)
        {
            Name = name;
            PristineGeometry = pristine;
            CurrentGeometry = pristine;
        }

        public void ResetSharpness()
        {
            CurrentGeometry = PristineGeometry;
        }
    }

    private readonly object _hotbarLock = new();
    private readonly HotbarToolSlot[] _hotbarSlots = new HotbarToolSlot[]
    {
        new("Heavy Pickaxe", StrikerGeometry.CreatePickaxe()),
        new("Precision Chisel", StrikerGeometry.CreateChisel()),
        new("Heavy Warhammer", StrikerGeometry.CreateWarhammer()),
        new("Broad Battleaxe", StrikerGeometry.CreateBattleaxe())
    };

    private (string Name, StrikerGeometry Striker, float ConditionPct, float PristineSharpness) GetActiveStriker(float workSpeed)
    {
        float velScale = MathF.Max(0.2f, workSpeed);
        int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
        lock (_hotbarLock)
        {
            var slot = _hotbarSlots[idx];
            var scaled = slot.CurrentGeometry.WithSliders(velocityMultiplier: velScale);
            float conditionPct = (slot.CurrentGeometry.SharpnessRatio / MathF.Max(0.001f, slot.PristineGeometry.SharpnessRatio)) * 100.0f;
            return (slot.Name, scaled, conditionPct, slot.PristineGeometry.SharpnessRatio);
        }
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

        // 3. Initialize Authoritative Hero Kinematics & DoubleBufferedSnapshot
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(8.0f, 70.0f, 8.0f),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        var initialEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle);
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

        // 6. Start background deterministic simulation worker thread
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
            LightEnergy = 1.4f,
            ShadowEnabled = true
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

    private List<ChunkMeshData> GenerateInitialWorld(GeologicalStratigraphyGenerator stratigraphy)
    {
        var min = new ChunkCoord(-3, 0, -3);
        var max = new ChunkCoord(3, 6, 3);

        _voxelWorld.GenerateRegion(stratigraphy, min, max);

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
            else if (hotbarKey.Keycode == Key.R)
            {
                int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
                lock (_hotbarLock)
                {
                    _hotbarSlots[idx].ResetSharpness();
                    _lastMiningFeedback = $"Honed [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} with Whetstone! Restored to 100% (S={_hotbarSlots[idx].PristineGeometry.SharpnessRatio:F2})";
                }
                GD.Print($"[Chimera.Tool] Honed {_hotbarSlots[idx].Name} back to pristine condition.");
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

                var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
                var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

                // Left Click -> Mine Voxel via Universal Kinetic Striker
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 12.0f, out var hit))
                    {
                        _colonistHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
                        float workSpeed = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(manip, cons);
                        var (_, toolStriker, _, _) = GetActiveStriker(workSpeed);
                        int slotIdx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);

                        _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, Striker: toolStriker, SlotIndex: slotIdx));
                    }
                }
                // Right Click -> Place Voxel (Limestone) in Hero mode
                else if (mb.ButtonIndex == MouseButton.Right && _cameraController.Mode != CameraMode.CommanderOrbit)
                {
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 12.0f, out var hit))
                    {
                        _pendingEdits.Enqueue(new VoxelEditAction(hit.PlaceX, hit.PlaceY, hit.PlaceZ, MaterialId.RockLimestone, IsMine: false));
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

                var projectedEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle);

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
            var (activeName, activeStriker, condPct, pristineSharpness) = GetActiveStriker(workSpeed);

            string h1 = _activeHotbarSlot == 1 ? ">>> [1] Pickaxe <<<" : "[1] Pickaxe";
            string h2 = _activeHotbarSlot == 2 ? ">>> [2] Chisel <<<" : "[2] Chisel";
            string h3 = _activeHotbarSlot == 3 ? ">>> [3] Warhammer <<<" : "[3] Warhammer";
            string h4 = _activeHotbarSlot == 4 ? ">>> [4] Battleaxe <<<" : "[4] Battleaxe";
            string hotbarStr = $"Tool Hotbar: {h1} | {h2} | {h3} | {h4} | [R] Hone Edge";
            string strikerTelemetry = $"Active Tool: {activeName} | Condition: {condPct:F1}% (S={activeStriker.SharpnessRatio:F3}/{pristineSharpness:F2}) | Mass: {activeStriker.MassKg:F2}kg | Vel: {activeStriker.VelocityMs:F1}m/s | Tip: {activeStriker.ContactAreaMm2:F1}mm² | Mom: {activeStriker.Momentum:F1} N·s | Energy: {activeStriker.KineticEnergyJoules:F1} J";

            _hudLabel.Text =
                $"Project Chimera — 3D Voxel Engine & Realized Ecosystem\n" +
                $"FPS: {fps} | Camera: {modeStr} (Press [Tab] or [H] to toggle)\n" +
                $"Greedy Quads: {_totalQuads:N0} | Triangles: {_totalTriangles:N0} | Z-Slice: {_currentSliceY:F0} (Q/E or Ctrl+Wheel) | Cutaway: {_focusAlpha * 100:F0}%\n" +
                $"{heroKinematics}\n" +
                $"Hazard Phase: {hazardStatus} | Rain Force: {_hazardCycle?.KineticCrushForceNewtons ?? 0:F0} N | Time to Lethal: {env.HazardTimeRemainingSeconds:F0}s\n" +
                $"Shelter Den Alpha: {lockStatus} ({occupants}/{maxCap} occupants)\n" +
                $"Creatures: Predator [{predState}], Prey 1 [{prey1State}], Prey 2 [{prey2State}], Scavenger [{scavState}]\n" +
                $"Colonist Pawn: Job [{_colonistJobDriver?.CurrentJob}] | Mood: {(_creatureAgents.Length > 4 ? _creatureAgents[4].Mood * 100 : 0):F0}% | Food: {(_colonistNeeds?.FoodSaturation ?? 0) * 100:F0}% | Rest: {(_colonistNeeds?.RestEnergy ?? 0) * 100:F0}% | Joy: {(_colonistNeeds?.JoyLevel ?? 0) * 100:F0}% | Break: {colonistBreak}\n" +
                $"{hotbarStr}\n" +
                $"{strikerTelemetry}\n" +
                $"Striker Mining: {_lastMiningFeedback}\n" +
                $"{_musicManager?.StatusSummary ?? ""}\n" +
                $"Actions: [1-4] Switch Tool | [R] Hone/Sharpen with Whetstone | [Left-Click] Kinetic Strike Voxel | [Right-Click] Place Voxel (Hero Mode)\n" +
                $"Commander: WASD Pan | Q/E or Ctrl+Wheel Z-Slice | Scroll Zoom | Right-Drag Orbit\n" +
                $"Hero: Mouse Look | WASD Move | Space Jump | Shift Sprint (60Hz Swept AABB Physics)";
        }
    }

    public override void _ExitTree()
    {
        _simCts?.Cancel();
        _simCts?.Dispose();
        _rumblePlayback = null;
        if (_rumblePlayer != null)
        {
            _rumblePlayer.Stop();
        }
    }
}
