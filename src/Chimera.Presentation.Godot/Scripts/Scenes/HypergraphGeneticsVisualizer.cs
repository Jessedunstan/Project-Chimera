using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Staging.AssetStudio.SplattingAvatar;
using Chimera.Staging.HypergraphGenetics;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Scenes;

/// <summary>
/// 3D Visualizer Scene for Scenario 21: Emergent Hypergraph Genetics & Speciation.
/// Renders:
/// 1. Multi-species populations (Troglodytes, Lizards, Dwarfs, Elves) navigating real-seed 3D terrain.
/// 2. Live multi-modal sensory visualizers:
///    - Seismic wave ground ripple rings emitted from feet/impacts.
///    - Infrared thermal heat signature cones/auras.
///    - Ultrasonic echolocation pulse rings.
/// 3. Telemetry HUD displaying active species manifold, dominant sensory modality, and Hox bifurcation triggers.
/// </summary>
public partial class HypergraphGeneticsVisualizer : Node3D
{
    private const ulong WorldSeed = 1337UL;

    private VoxelWorld _voxelWorld = null!;
    private GreedyVoxelMesher _mesher = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private GeologicalStratigraphyGenerator _stratigraphy = null!;

    private readonly List<EvolutionaryPhenotypeCreatureAI> _creatures = new();
    private readonly List<MeshInstance3D> _creatureMeshes = new();
    private readonly List<MeshInstance3D> _sensoryVisualMeshes = new();
    private static readonly Dictionary<CreatureSpeciesId, Mesh> _speciesMeshCache = new();

    private static Mesh GetOrCreateSpeciesMesh(CreatureSpeciesId speciesId)
    {
        if (_speciesMeshCache.TryGetValue(speciesId, out var existing))
            return existing;

        var voxels = CreatureMicroVoxelSculptor.BuildCreatureModel(speciesId);
        var mesh = VoxelToolMeshBuilder.BuildMesh(voxels);
        _speciesMeshCache[speciesId] = mesh;
        return mesh;
    }

    private Label _telemetryLabel = null!;
    private CanvasLayer _hudLayer = null!;
    private float _tickTimer;
    private ulong _simTick;

    public override void _Ready()
    {
        Name = "HypergraphGeneticsVisualizer";

        // 1. Core Simulation & World Gen (Real-Seed Seed 1337UL)
        _stratigraphy = new GeologicalStratigraphyGenerator(WorldSeed);
        _mesher = new GreedyVoxelMesher();
        _voxelWorld = new VoxelWorld();

        var minChunk = new ChunkCoord(-2, -1, -2);
        var maxChunk = new ChunkCoord(2, 4, 2);
        _voxelWorld.GenerateRegion(_stratigraphy, minChunk, maxChunk);

        // 2. Voxel Presentation Mesh
        _voxelPresentation = new VoxelWorldPresentation();
        AddChild(_voxelPresentation);

        var dirtyList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, dirtyList);
        for (int i = 0; i < dirtyList.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(dirtyList[i]);
        }

        // 3. Camera Setup
        int spawnY = _stratigraphy.GetSurfaceElevation(0, 0) + 4;
        var cameraMount = new Node3D();
        cameraMount.Position = new Vector3(0, spawnY + 6, 14);
        AddChild(cameraMount);

        var camera = new Camera3D();
        camera.Current = true;
        camera.Fov = 75f;
        camera.LookAtFromPosition(cameraMount.Position, new Vector3(0, spawnY, 0), Vector3.Up);
        cameraMount.AddChild(camera);

        _cameraController = new CameraController();
        cameraMount.AddChild(_cameraController);

        // 4. Directional Light & Underground Ambience
        var sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-45, 30, 0),
            LightColor = new Color(0.85f, 0.82f, 0.90f),
            LightEnergy = 0.65f,
            ShadowEnabled = true
        };
        AddChild(sun);

        // 5. Spawn Multi-Species Population
        SpawnCreature(SpeciesArchetype.Troglodyte, new SVector3(0, spawnY, 0));
        SpawnCreature(SpeciesArchetype.SubterraneanLizard, new SVector3(6, spawnY, 4));
        SpawnCreature(SpeciesArchetype.Dwarf, new SVector3(-4, spawnY, -3));
        SpawnCreature(SpeciesArchetype.Elf, new SVector3(3, spawnY, -6));

        // 6. HUD Layer & Sensory Telemetry
        _hudLayer = new CanvasLayer();
        AddChild(_hudLayer);

        _telemetryLabel = new Label
        {
            Position = new Vector2(24, 24),
            Text = "Project Chimera — Hypergraph Genetics & Speciation Proving Ground"
        };
        _hudLayer.AddChild(_telemetryLabel);
    }

    private void SpawnCreature(SpeciesArchetype species, SVector3 spawnPos)
    {
        ulong id = (ulong)(_creatures.Count + 1001);
        var genome = MultiSpeciesGenome.CreateDefault(species, 1337UL ^ id);
        var ai = new EvolutionaryPhenotypeCreatureAI(id, genome, spawnPos);
        _creatures.Add(ai);

        // Mesh for creature
        CreatureSpeciesId speciesId = species switch
        {
            SpeciesArchetype.Troglodyte => CreatureSpeciesId.SubterraneanTroglodyte,
            SpeciesArchetype.SubterraneanLizard => CreatureSpeciesId.GreenLizard,
            SpeciesArchetype.Dwarf => CreatureSpeciesId.Dwarf,
            SpeciesArchetype.Elf => CreatureSpeciesId.HighElf,
            _ => CreatureSpeciesId.SubterraneanTroglodyte
        };

        // Authentic micro-voxel sculpted phenotype with baked vertex colors (Law IV & Law X)
        var meshInstance = new MeshInstance3D
        {
            Mesh = GetOrCreateSpeciesMesh(speciesId),
            Scale = Vector3.One * (0.8f * genome.Stature),
            Position = new Vector3(spawnPos.X, spawnPos.Y, spawnPos.Z)
        };
        AddChild(meshInstance);
        _creatureMeshes.Add(meshInstance);

        // Sensory ripple visualizer mesh
        var sensoryMesh = new MeshInstance3D();
        var torus = new TorusMesh { InnerRadius = 0.8f, OuterRadius = 1.0f };
        var sensoryMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1.0f, 1.0f, 1.0f, 0.35f)
        };
        sensoryMesh.Mesh = torus;
        sensoryMesh.MaterialOverride = sensoryMat;
        sensoryMesh.Position = meshInstance.Position;
        AddChild(sensoryMesh);
        _sensoryVisualMeshes.Add(sensoryMesh);
    }

    public override void _Process(double delta)
    {
        _tickTimer += (float)delta;
        while (_tickTimer >= 1.0f / 60.0f)
        {
            _tickTimer -= 1.0f / 60.0f;
            _simTick++;

            var span = _creatures.ToArray();
            for (int i = 0; i < _creatures.Count; i++)
            {
                _creatures[i].StepTick(_simTick, _voxelWorld, span, ambientLightLevel: 0.10f);
            }
        }

        // Update presentation transforms & sensory ripple animations
        for (int i = 0; i < _creatures.Count; i++)
        {
            var pos = _creatures[i].Position;
            _creatureMeshes[i].Position = new Vector3(pos.X, pos.Y + 0.4f, pos.Z);

            var reading = _creatures[i].LatestSensoryReading;
            var sensoryMesh = _sensoryVisualMeshes[i];
            sensoryMesh.Position = new Vector3(pos.X, pos.Y + 0.1f, pos.Z);

            // Modulate visual sensory ring color according to dominant modality
            var mat = (StandardMaterial3D)sensoryMesh.MaterialOverride;
            switch (reading.DominantModality)
            {
                case 1: // Visual (Cyan)
                    mat.AlbedoColor = new Color(0.0f, 0.8f, 1.0f, 0.45f);
                    break;
                case 2: // Seismic / Ground Vibration (Gold Amber)
                    mat.AlbedoColor = new Color(1.0f, 0.65f, 0.0f, 0.60f);
                    break;
                case 3: // Infrared Thermal (Red Heat)
                    mat.AlbedoColor = new Color(1.0f, 0.15f, 0.15f, 0.70f);
                    break;
                case 4: // Echolocation (Purple Pulse)
                    mat.AlbedoColor = new Color(0.8f, 0.2f, 1.0f, 0.55f);
                    break;
                default:
                    mat.AlbedoColor = new Color(0.5f, 0.5f, 0.5f, 0.15f);
                    break;
            }

            // Pulse ring radius
            float pulseScale = 1.0f + 0.5f * MathF.Sin((_simTick + (ulong)(i * 20)) * 0.15f);
            sensoryMesh.Scale = new Vector3(pulseScale, 1.0f, pulseScale);
        }

        // Update telemetry HUD
        if (_creatures.Count > 0)
        {
            var lead = _creatures[0];
            _telemetryLabel.Text =
                $"Project Chimera — Hypergraph Genetics & Speciation Proving Ground\n" +
                $"Species: {lead.Genome.Species} (SubBranch #{lead.Genome.SubSpeciesBranchId}) | State: {lead.State}\n" +
                $"Dominant Modality: {GetModalityName(lead.LatestSensoryReading.DominantModality)}\n" +
                $"Sensory Strengths: [Vis: {lead.LatestSensoryReading.VisualPerceptionStrength:F2} | Seis: {lead.LatestSensoryReading.SeismicVibrationStrength:F2} | IR: {lead.LatestSensoryReading.InfraredThermalStrength:F2} | Echo: {lead.LatestSensoryReading.EcholocationClarity:F2}]\n" +
                $"Hox Morphology: {lead.Genome.Morphology}\n" +
                $"Coupling Rigidity: {lead.Genome.PleiotropicCouplingRigidity:F2} | Grip: {lead.Genome.PrehensileGripStrength:F2} | Bone: {lead.Genome.BoneDensity:F2}";
        }
    }

    private static string GetModalityName(byte modality) => modality switch
    {
        1 => "Visual (Photopic/Scotopic)",
        2 => "Seismic Ground Vibration (Vibrissal Whiskers)",
        3 => "Infrared Thermal Pit (Heat Radiation)",
        4 => "Ultrasonic Echolocation (Hypertrophic Conchs)",
        _ => "None (Calm Ambient)"
    };
}
