using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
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
/// </summary>
public partial class MainWorld : Node3D
{
    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private DoubleBufferedSnapshot<WorldRenderSnapshot> _snapshotBuffer = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private Label _hudLabel = null!;

    private CancellationTokenSource? _simCts;
    private Task? _simTask;
    private volatile bool _needsRemesh;

    private int _totalQuads;
    private int _totalTriangles;

    public override void _Ready()
    {
        GD.Print("[Chimera] Initializing Phase 5 Voxel World & Simulation Pipeline...");

        SetupEnvironment();
        SetupLighting();
        SetupHud();

        _voxelWorld = new VoxelWorld();
        _mesher = new GreedyVoxelMesher();

        // 1. Generate baseline terrain chunks via GeologicalStratigraphyGenerator
        var stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: 1337UL);
        var initialMeshes = GenerateInitialWorld(stratigraphy);

        // 2. Initialize DoubleBufferedSnapshot
        var initialSnapshot = new WorldRenderSnapshot(
            microTickIndex: 0,
            simulationTickIndex: 0,
            dirtyMeshes: initialMeshes,
            environment: new EnvironmentalRenderState(
                AmbientTemperatureK: 293.15f,
                RainIntensity: 0.0f,
                FloodWaterLevel: 0.0f,
                TremorIntensity: 0.0f,
                LethalCrushingRainActive: false,
                HazardTimeRemainingSeconds: 600.0f));

        _snapshotBuffer = new DoubleBufferedSnapshot<WorldRenderSnapshot>(initialSnapshot);

        // 3. Initialize VoxelWorldPresentation
        _voxelPresentation = new VoxelWorldPresentation
        {
            Name = "VoxelWorldPresentation",
            SnapshotBuffer = _snapshotBuffer
        };
        AddChild(_voxelPresentation);

        // 4. Initialize CameraController
        _cameraController = new CameraController
        {
            Name = "CameraController"
        };
        AddChild(_cameraController);

        // 5. Start background deterministic simulation worker thread
        StartSimulationWorker();

        GD.Print($"[Chimera] Voxel World Ready! Total Greedy Quads: {_totalQuads}, Triangles: {_totalTriangles}");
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

            while (!token.IsCancellationRequested && await timer.WaitForNextTickAsync(token))
            {
                microTick++;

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

                // Publish snapshot on dirty mesh or 1Hz simulation tick
                if (dirtyMeshes != null || microTick % 60 == 0)
                {
                    if (microTick % 60 == 0)
                    {
                        simTick++;
                    }

                    var current = _snapshotBuffer.Current;
                    var updated = new WorldRenderSnapshot(
                        microTickIndex: microTick,
                        simulationTickIndex: simTick,
                        dirtyMeshes: dirtyMeshes,
                        pawns: current.Pawns,
                        environment: current.Environment);

                    _snapshotBuffer.Publish(updated);
                }
            }
        }, token);
    }

    public override void _Process(double delta)
    {
        if (_hudLabel != null)
        {
            int fps = (int)Engine.GetFramesPerSecond();
            string modeStr = _cameraController != null ? _cameraController.Mode.ToString() : "N/A";

            _hudLabel.Text =
                $"Project Chimera — 3D Voxel Engine & Ecosystem\n" +
                $"FPS: {fps} | Camera: {modeStr} (Press [Tab] or [H] to toggle)\n" +
                $"Greedy Quads: {_totalQuads:N0} | Triangles: {_totalTriangles:N0}\n" +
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
