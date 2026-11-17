using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// Proving ground scene for autonomous evolutionary robot level-testers.
/// Visualizes robot populations navigating 3D real-seed terrain, evaluating somatic polar markers,
/// claiming decaying carrot rewards, and evolving across generations.
/// </summary>
public partial class EvolutionaryRobotProvingGround : Node3D
{
    private const ulong WorldSeed = 1337UL;

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private GeologicalStratigraphyGenerator _stratigraphy = null!;

    private EvolutionaryLevelTesterEngine _engine = null!;
    private readonly List<MeshInstance3D> _robotVisuals = new();
    private MeshInstance3D _goalVisual = null!;

    private Label _telemetryLabel = null!;
    private CanvasLayer _hudLayer = null!;

    private SVector3 _spawnPoint;
    private SVector3 _goalPoint;
    private float _tickTimer;

    public override void _Ready()
    {
        Name = "EvolutionaryRobotProvingGround";

        // 1. Initialize Simulation Core
        _stratigraphy = new GeologicalStratigraphyGenerator(WorldSeed);
        _mesher = new GreedyVoxelMesher();
        _voxelWorld = new VoxelWorld();

        // 2. Generate initial real-seed chunks around origin
        var minChunk = new ChunkCoord(-2, -1, -2);
        var maxChunk = new ChunkCoord(2, 6, 2);
        _voxelWorld.GenerateRegion(_stratigraphy, minChunk, maxChunk);

        // 3. Create Presentation
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        var dirtyList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, dirtyList);
        for (int i = 0; i < dirtyList.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(dirtyList[i]);
        }

        // 4. Determine Spawn & Goal positions on authentic surface
        int spawnX = 0, spawnZ = 0;
        int spawnY = _stratigraphy.GetSurfaceElevation(spawnX, spawnZ) + 2;
        _spawnPoint = new SVector3(spawnX, spawnY, spawnZ);

        int goalX = 24, goalZ = 24;
        int goalY = _stratigraphy.GetSurfaceElevation(goalX, goalZ) + 2;
        _goalPoint = new SVector3(goalX, goalY, goalZ);

        // 5. Initialize Evolutionary Engine
        _engine = new EvolutionaryLevelTesterEngine(capacity: 32);
        _engine.InitializePopulation(count: 8, _spawnPoint, seed: WorldSeed);

        // 6. Visual Goal Marker (Decaying Golden Carrot pillar)
        _goalVisual = new MeshInstance3D();
        var cylinder = new CylinderMesh
        {
            TopRadius = 0.6f,
            BottomRadius = 0.2f,
            Height = 1.8f
        };
        var carrotMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.75f, 0.1f),
            EmissionEnabled = true,
            Emission = new Color(0.8f, 0.5f, 0.0f)
        };
        _goalVisual.Mesh = cylinder;
        _goalVisual.MaterialOverride = carrotMat;
        _goalVisual.Position = new Vector3(_goalPoint.X, _goalPoint.Y, _goalPoint.Z);
        AddChild(_goalVisual);

        // 7. Visual Robot Meshes
        var sphere = new SphereMesh { Radius = 0.45f, Height = 0.9f };
        for (int i = 0; i < _engine.MaxCapacity; i++)
        {
            var mi = new MeshInstance3D
            {
                Mesh = sphere,
                Visible = false
            };
            var mat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.2f, 0.8f, 1.0f),
                EmissionEnabled = true,
                Emission = new Color(0.1f, 0.4f, 0.8f)
            };
            mi.MaterialOverride = mat;
            AddChild(mi);
            _robotVisuals.Add(mi);
        }

        // 8. Camera & Environment
        var camera = new global::Godot.Camera3D();
        _cameraController = new CameraController();
        AddChild(_cameraController);
        _cameraController.AddChild(camera);
        _cameraController.Position = new Vector3(_spawnPoint.X, _spawnPoint.Y + 12f, _spawnPoint.Z + 16f);
        camera.LookAt(new Vector3(_goalPoint.X, _goalPoint.Y, _goalPoint.Z));

        var sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-45, 30, 0),
            LightColor = new Color(1.0f, 0.98f, 0.9f)
        };
        AddChild(sun);

        // 9. UI HUD
        _hudLayer = new CanvasLayer();
        AddChild(_hudLayer);

        _telemetryLabel = new Label
        {
            Position = new Vector2(20, 20),
            Text = "Evolutionary Robot Level-Testers Loading..."
        };
        _hudLayer.AddChild(_telemetryLabel);
    }

    public override void _Process(double delta)
    {
        _tickTimer += (float)delta;
        while (_tickTimer >= 1.0f / 60.0f)
        {
            _tickTimer -= 1.0f / 60.0f;
            _engine.StepSimulation(_goalPoint, terrainRoughness: 0.1f, ambientHazard: 0.0f, 1.0f / 60.0f);
        }

        // Sync visuals
        var robots = _engine.Robots;
        int reachedCount = 0;
        float avgDiscomfort = 0f;

        for (int i = 0; i < _robotVisuals.Count; i++)
        {
            if (i < robots.Length && robots[i].IsActive == 1)
            {
                _robotVisuals[i].Visible = true;
                _robotVisuals[i].Position = new Vector3(robots[i].Position.X, robots[i].Position.Y, robots[i].Position.Z);
                avgDiscomfort += robots[i].AccumulatedDiscomfort;

                if (robots[i].ReachedGoal == 1)
                {
                    reachedCount++;
                    ((StandardMaterial3D)_robotVisuals[i].MaterialOverride).AlbedoColor = new Color(0.1f, 1.0f, 0.3f);
                }
                else
                {
                    ((StandardMaterial3D)_robotVisuals[i].MaterialOverride).AlbedoColor = new Color(0.2f, 0.7f, 1.0f);
                }
            }
            else
            {
                _robotVisuals[i].Visible = false;
            }
        }

        if (robots.Length > 0) avgDiscomfort /= robots.Length;

        // Auto-advance generation when quorum of robots reaches goal or times out
        if (reachedCount > 0 && reachedCount >= Math.Max(1, robots.Length / 2))
        {
            _engine.TryAdvanceGeneration(_spawnPoint, WorldSeed + _engine.CurrentGeneration * 77UL);
        }

        _telemetryLabel.Text = $"=== EVOLUTIONARY ROBOT LEVEL-TESTERS ===\n" +
                               $"Generation: {_engine.CurrentGeneration} | Active: {robots.Length} | Reached Goal: {reachedCount}\n" +
                               $"Avg Discomfort: {avgDiscomfort:F2} | Goal: {_goalPoint}\n" +
                               $"Somatic Flow: {(robots.Length > 0 ? robots[0].SomaticState.FlowVsFriction : 0):F2}\n" +
                               $"Controls: [WASD/Mouse] Orbit Camera | [Space] Advance Gen";
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && keyEvent.Keycode == Key.Space)
        {
            _engine.TryAdvanceGeneration(_spawnPoint, WorldSeed + _engine.CurrentGeneration * 99UL);
        }
    }
}
