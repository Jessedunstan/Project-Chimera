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
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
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

    // Ecology & Hazard Simulation components
    private EnvironmentalHazardCycle _hazardCycle = null!;
    private ShelterEvacuationController _evacuationController = null!;
    private EcologyRealizer _ecologyRealizer = null!;
    private ShelterDen _surfaceDen = null!;
    private CreatureAgent[] _creatureAgents = null!;
    private RealizedBehaviorState[] _agentStates = null!;

    // Shelter visual elements
    private MeshInstance3D _shelterDoor = null!;
    private StandardMaterial3D _shelterDoorMaterial = null!;

    private CancellationTokenSource? _simCts;
    private Task? _simTask;
    private volatile bool _needsRemesh;

    private int _totalQuads;
    private int _totalTriangles;

    public override void _Ready()
    {
        GD.Print("[Chimera] Initializing Phase 5/7 Voxel World & Simulation Pipeline...");

        SetupEnvironment();
        SetupLighting();
        SetupHud();

        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();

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

        _creatureAgents = new CreatureAgent[4];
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

        SetupShelterVisual(denPos);

        // 3. Initialize DoubleBufferedSnapshot
        var initialEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle);
        var initialPawns = new PawnRenderState[_creatureAgents.Length];
        CreatureRenderProjector.Project(_creatureAgents, initialPawns, out int written);

        var initialSnapshot = new WorldRenderSnapshot(
            microTickIndex: 0,
            simulationTickIndex: 0,
            dirtyMeshes: initialMeshes,
            pawns: initialPawns,
            environment: initialEnv);

        _snapshotBuffer = new DoubleBufferedSnapshot<WorldRenderSnapshot>(initialSnapshot);

        // 4. Initialize VoxelWorldPresentation
        _voxelPresentation = new VoxelWorldPresentation
        {
            Name = "VoxelWorldPresentation",
            SnapshotBuffer = _snapshotBuffer
        };
        AddChild(_voxelPresentation);

        // 5. Initialize CameraController
        _cameraController = new CameraController
        {
            Name = "CameraController"
        };
        AddChild(_cameraController);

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
            SkyTopColor = new Color(0.25f, 0.45f, 0.75f),
            SkyHorizonColor = new Color(0.65f, 0.75f, 0.85f),
            GroundBottomColor = new Color(0.12f, 0.12f, 0.14f),
            GroundHorizonColor = new Color(0.55f, 0.60f, 0.65f)
        };
        sky.SkyMaterial = skyMaterial;
        env.BackgroundMode = global::Godot.Environment.BGMode.Sky;
        env.Sky = sky;
        env.AmbientLightSource = global::Godot.Environment.AmbientSource.Sky;
        env.AmbientLightColor = new Color(0.7f, 0.75f, 0.85f);
        env.TonemapMode = global::Godot.Environment.ToneMapper.Aces;
        env.SsaoEnabled = true;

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
            RotationDegrees = new Vector3(-50.0f, 35.0f, 0.0f),
            LightColor = new Color(1.0f, 0.95f, 0.88f),
            LightEnergy = 1.3f,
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
        AddChild(canvas);
    }

    private List<ChunkMeshData> GenerateInitialWorld(GeologicalStratigraphyGenerator stratigraphy)
    {
        var min = new ChunkCoord(-2, 1, -2);
        var max = new ChunkCoord(2, 5, 2);

        _voxelWorld.GenerateRegion(stratigraphy, min, max);

        var meshList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, meshList);

        _totalQuads = 0;
        _totalTriangles = 0;
        for (int i = 0; i < meshList.Count; i++)
        {
            _totalQuads += meshList[i].QuadCount;
            _totalTriangles += meshList[i].TriangleCount;
        }

        return meshList;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // Interactive Voxel Mining & Placing in 3D
        if (@event is InputEventMouseButton mb && mb.Pressed)
        {
            if (_cameraController?.Camera != null)
            {
                var cam = _cameraController.Camera;
                var camPos = cam.GlobalPosition;
                var camFwd = -cam.GlobalTransform.Basis.Z;

                var origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
                var dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);

                // Left Click -> Mine Voxel
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 12.0f, out var hit))
                    {
                        if (_voxelWorld.MineVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, out MaterialId mined))
                        {
                            GD.Print($"[Chimera] Mined voxel at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}): {mined}");
                            _needsRemesh = true;
                        }
                    }
                }
                // Right Click -> Place Voxel (Limestone) in Hero mode
                else if (mb.ButtonIndex == MouseButton.Right && _cameraController.Mode != CameraMode.CommanderOrbit)
                {
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 12.0f, out var hit))
                    {
                        if (_voxelWorld.PlaceVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ, MaterialId.RockLimestone))
                        {
                            GD.Print($"[Chimera] Placed Limestone at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ})");
                            _needsRemesh = true;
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
            var pawnScratch = new PawnRenderState[_creatureAgents.Length];

            while (!token.IsCancellationRequested && await timer.WaitForNextTickAsync(token))
            {
                microTick++;

                // 60 Hz Micro-tick continuous ecology evaluation (Hunting, Fleeing, ShelterSeeking)
                _ecologyRealizer.StepMicroTick(_creatureAgents, _hazardCycle, _evacuationController, _agentStates, microTick);

                // 1 Hz Simulation tick for weather progression & den lockdowns
                if (microTick % 60 == 0)
                {
                    simTick++;
                    _hazardCycle.StepSimulationTick(simTick);
                    _evacuationController.StepSimulation(_creatureAgents, _hazardCycle);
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
                        int newQuads = 0;
                        int newTris = 0;
                        foreach (var m in dirtyMeshes)
                        {
                            newQuads += m.QuadCount;
                            newTris += m.TriangleCount;
                        }
                        _totalQuads = newQuads;
                        _totalTriangles = newTris;
                    }
                }

                // Project creature agent states into presentation structs
                CreatureRenderProjector.Project(_creatureAgents, pawnScratch, out int written);
                var publishedPawns = new PawnRenderState[written];
                Array.Copy(pawnScratch, publishedPawns, written);

                var projectedEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle);

                // Publish snapshot atomically
                var updated = new WorldRenderSnapshot(
                    microTickIndex: microTick,
                    simulationTickIndex: simTick,
                    dirtyMeshes: dirtyMeshes,
                    pawns: publishedPawns,
                    environment: projectedEnv);

                _snapshotBuffer.Publish(updated);
            }
        }, token);
    }

    public override void _Process(double delta)
    {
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

            _hudLabel.Text =
                $"Project Chimera — 3D Voxel Engine & Realized Ecosystem\n" +
                $"FPS: {fps} | Camera: {modeStr} (Press [Tab] or [H] to toggle)\n" +
                $"Greedy Quads: {_totalQuads:N0} | Triangles: {_totalTriangles:N0}\n" +
                $"Hazard Phase: {hazardStatus} | Rain Force: {_hazardCycle?.KineticCrushForceNewtons ?? 0:F0} N | Time to Lethal: {env.HazardTimeRemainingSeconds:F0}s\n" +
                $"Shelter Den Alpha: {lockStatus} ({occupants}/{maxCap} occupants)\n" +
                $"Creatures: Predator [{predState}], Prey 1 [{prey1State}], Prey 2 [{prey2State}], Scavenger [{scavState}]\n" +
                $"Actions: [Left-Click] Mine Voxel | [Right-Click] Place Voxel (Hero Mode)\n" +
                $"Commander: WASD Pan | Q/E Elevation | Scroll Zoom | Right-Drag Orbit\n" +
                $"Hero: Mouse Look | WASD Move | Space Jump";
        }
    }

    public override void _ExitTree()
    {
        _simCts?.Cancel();
        _simCts?.Dispose();
    }
}
