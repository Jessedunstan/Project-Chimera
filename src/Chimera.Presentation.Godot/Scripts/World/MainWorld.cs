using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Main World bootstrap scene.
/// Connects the pure C# multi-threaded simulation pipeline to the Godot presentation layer.
/// Spawns the sun, environment, greedy-meshed voxel terrain, camera, and tactical DF HUD.
/// </summary>
public partial class MainWorld : Node3D
{
    private DoubleBufferedSnapshot<WorldRenderSnapshot> _snapshotBuffer = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private Label _hudLabel = null!;

    private CancellationTokenSource? _simCts;
    private Task? _simTask;

    private int _totalQuads;
    private int _totalTriangles;

    public override void _Ready()
    {
        GD.Print("[Chimera] Initializing Phase 4 Godot Voxel Presentation Engine...");

        SetupEnvironment();
        SetupLighting();
        SetupHud();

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

        GD.Print($"[Chimera] Voxel Engine Ready! Total Greedy Quads: {_totalQuads}, Triangles: {_totalTriangles}");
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
        var chunks = new Dictionary<ChunkCoord, VoxelChunk>();
        var mesher = new GreedyVoxelMesher();
        var meshList = new List<ChunkMeshData>();

        // Generate 4x4 horizontal chunks around origin, 5 vertical chunks (0 to 4: y=0m to y=80m)
        int minChunkX = -2;
        int maxChunkX = 2;
        int minChunkZ = -2;
        int maxChunkZ = 2;
        int minChunkY = 1; // Deep rock strata (16m - 80m elevation)
        int maxChunkY = 5;

        for (int cx = minChunkX; cx <= maxChunkX; cx++)
        {
            for (int cy = minChunkY; cy <= maxChunkY; cy++)
            {
                for (int cz = minChunkZ; cz <= maxChunkZ; cz++)
                {
                    var coord = new ChunkCoord(cx, cy, cz);
                    var chunk = new VoxelChunk(coord);
                    chunk.PopulateFromStratigraphy(stratigraphy);
                    chunks[coord] = chunk;
                }
            }
        }

        _totalQuads = 0;
        _totalTriangles = 0;

        // Mesh all chunks with neighbor boundary culling
        foreach (var (coord, chunk) in chunks)
        {
            if (chunk.IsEmpty)
            {
                continue;
            }

            chunks.TryGetValue(coord.Step(-1, 0, 0), out var negX);
            chunks.TryGetValue(coord.Step(1, 0, 0), out var posX);
            chunks.TryGetValue(coord.Step(0, -1, 0), out var negY);
            chunks.TryGetValue(coord.Step(0, 1, 0), out var posY);
            chunks.TryGetValue(coord.Step(0, 0, -1), out var negZ);
            chunks.TryGetValue(coord.Step(0, 0, 1), out var posZ);

            var neighborhood = new ChunkNeighborhood(chunk, negX, posX, negY, posY, negZ, posZ);
            var mesh = new ChunkMeshData();
            mesher.GenerateMesh(chunk, mesh, neighborhood);

            if (mesh.VertexCount > 0)
            {
                meshList.Add(mesh);
                _totalQuads += mesh.QuadCount;
                _totalTriangles += mesh.TriangleCount;
            }
        }

        return meshList;
    }

    private void StartSimulationWorker()
    {
        _simCts = new CancellationTokenSource();
        var token = _simCts.Token;

        _simTask = Task.Run(async () =>
        {
            ulong microTick = 0;
            ulong simTick = 0;

            // 60 Hz fixed simulation step
            var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16.666));

            while (!token.IsCancellationRequested && await timer.WaitForNextTickAsync(token))
            {
                microTick++;

                if (microTick % 60 == 0)
                {
                    simTick++;
                    // Publish periodic 1Hz simulation update
                    var current = _snapshotBuffer.Current;
                    var updated = new WorldRenderSnapshot(
                        microTickIndex: microTick,
                        simulationTickIndex: simTick,
                        dirtyMeshes: null,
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
                $"Project Chimera — Phase 4 Voxel Engine\n" +
                $"FPS: {fps} | Mode: {modeStr} (Press [Tab] or [H] to toggle)\n" +
                $"Greedy Quads: {_totalQuads:N0} | Triangles: {_totalTriangles:N0}\n" +
                $"Commander Controls: WASD Pan | Q/E Elevation | MouseWheel Zoom | Right/Middle Mouse Orbit\n" +
                $"Hero Controls: Mouse Look | WASD Walk | Space Jump";
        }
    }

    public override void _ExitTree()
    {
        _simCts?.Cancel();
        _simCts?.Dispose();
    }
}
