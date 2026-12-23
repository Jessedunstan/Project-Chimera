using System;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Genetics;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Graduated HypergraphGenetics integration for <see cref="MainWorld"/>.
/// Wires <see cref="MultiSpeciesGenome"/>, <see cref="EpigeneticState"/>,
/// <see cref="PleiotropicCouplingTensor"/>, <see cref="MorphologicalFlags"/>,
/// <see cref="MutagenRadiationField"/>, <see cref="MultiSpeciesSensoryPerceptionEngine"/>,
/// and <see cref="EvolutionaryPhenotypeCreatureAI"/> into MainWorld's lifecycle.
/// </summary>
public partial class MainWorld
{
    private const int GraduatedGeneticsAgentCount = 3;

    private struct GraduatedGeneticsRenderRecord
    {
        public ulong EntityId;
        public SVector3 Position;
        public float YawRadians;
        public float Stature;
        public float ChronicStress;
        public float RadiationDoseGray;
        public float MutagenicSiltDensity;
        public float TensorRigidity;
        public SpeciesArchetype Species;
        public MorphologicalFlags Morphology;
        public RealizedBehaviorState BehaviorState;
        public PhenotypicSensoryReading SensoryReading;
        public ushort GenerationIndex;
    }

    private EvolutionaryPhenotypeCreatureAI[] _graduatedGeneticsAgents = Array.Empty<EvolutionaryPhenotypeCreatureAI>();
    private EpigeneticState[] _graduatedEpigeneticStates = Array.Empty<EpigeneticState>();
    private PleiotropicCouplingTensor[] _graduatedPleiotropicTensors = Array.Empty<PleiotropicCouplingTensor>();
    private readonly GraduatedGeneticsRenderRecord[][] _graduatedGeneticsRenderBuffers =
    {
        new GraduatedGeneticsRenderRecord[GraduatedGeneticsAgentCount],
        new GraduatedGeneticsRenderRecord[GraduatedGeneticsAgentCount]
    };
    private volatile int _graduatedGeneticsFrontIndex;
    private volatile int _graduatedGeneticsReadyCount;
    private bool _graduatedGeneticsInitialized;

    private readonly Node3D?[] _graduatedGeneticsNodes = new Node3D?[GraduatedGeneticsAgentCount];
    private static ArrayMesh? _graduatedLizardMesh;

    /// <summary>
    /// Initializes graduated hypergraph genetics agents, epigenetic profiles,
    /// and pleiotropic coupling tensors around the world spawn / shelter anchor.
    /// </summary>
    public void InitGraduatedGenetics()
    {
        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654f4f44954UL;
        int baseX = (int)MathF.Floor(_shelterCenterPos.X);
        int baseZ = (int)MathF.Floor(_shelterCenterPos.Z);

        var specs = new (ulong Id, SpeciesArchetype Species, int OffsetX, int OffsetZ, float Hunger)[]
        {
            (8401UL, SpeciesArchetype.Troglodyte,        baseX - 10, baseZ + 12, 0.55f),
            (8402UL, SpeciesArchetype.SubterraneanLizard, baseX + 12, baseZ + 10, 0.45f),
            (8403UL, SpeciesArchetype.Dwarf,             baseX - 6,  baseZ - 10, 0.30f)
        };

        _graduatedGeneticsAgents = new EvolutionaryPhenotypeCreatureAI[GraduatedGeneticsAgentCount];
        _graduatedEpigeneticStates = new EpigeneticState[GraduatedGeneticsAgentCount];
        _graduatedPleiotropicTensors = new PleiotropicCouplingTensor[GraduatedGeneticsAgentCount];

        for (int i = 0; i < GraduatedGeneticsAgentCount; i++)
        {
            var spec = specs[i];
            int surfY = _stratigraphy != null
                ? _stratigraphy.GetSurfaceElevation(spec.OffsetX, spec.OffsetZ)
                : (int)MathF.Floor(_shelterCenterPos.Y);
            var spawnPos = new SVector3(spec.OffsetX + 0.5f, surfY + 1.0f, spec.OffsetZ + 0.5f);

            MultiSpeciesGenome genome = MultiSpeciesGenome.CreateDefault(spec.Species, seed ^ (spec.Id * 0x9E3779B97F4A7C15UL));
            EpigeneticState epi = EpigeneticState.CreateDefault();
            PleiotropicCouplingTensor tensor = PleiotropicCouplingTensor.CreateForSpecies(spec.Species);

            // Evaluate initial morphological phase transitions under baseline epigenetics
            MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref genome, in epi);

            var ai = new EvolutionaryPhenotypeCreatureAI(spec.Id, in genome, spawnPos)
            {
                HungerRatio = spec.Hunger
            };

            _graduatedGeneticsAgents[i] = ai;
            _graduatedEpigeneticStates[i] = epi;
            _graduatedPleiotropicTensors[i] = tensor;
        }

        PublishGraduatedGeneticsRenderState(0f, 0f);
        _graduatedGeneticsInitialized = true;
    }

    /// <summary>
    /// Steps graduated genetics simulation on the 60Hz tick loop with 0-byte steady-state GC allocation.
    /// Samples mutagen fields, advances epigenetic exposure, evaluates pleiotropic coupling &amp; Hox transitions,
    /// performs periodic generational recombination, and steps multi-modal sensory AI.
    /// </summary>
    public void StepGraduatedGenetics(ulong microTick)
    {
        if (!_graduatedGeneticsInitialized || _graduatedGeneticsAgents.Length == 0)
        {
            return;
        }

        const float dt = 1.0f / 60.0f;
        float lastRad = 0f;
        float lastSilt = 0f;

        for (int i = 0; i < _graduatedGeneticsAgents.Length; i++)
        {
            var agent = _graduatedGeneticsAgents[i];
            ref EpigeneticState epi = ref _graduatedEpigeneticStates[i];
            ref PleiotropicCouplingTensor tensor = ref _graduatedPleiotropicTensors[i];

            // 1. Sample voxel mutagen radiation & silt field every 15 ticks (4Hz staggered)
            float radGray = epi.RadiationDoseGray * 0.01f;
            float siltDensity = epi.SporeToxicityLevel;
            if (((microTick + (ulong)(i * 5)) % 15UL) == 0UL && _voxelWorld != null)
            {
                MutagenRadiationField.SampleMutagenField(_voxelWorld, agent.Position, out radGray, out siltDensity);
                lastRad = radGray;
                lastSilt = siltDensity;
            }

            // 2. Step epigenetic exposure & remodel chromatin/stress
            epi.StepExposure(
                ambientRadiationGrayPerSec: radGray * 0.1f,
                ambientSporeDensity: siltDensity,
                ambientTempDeltaK: -6.0f,
                ambientPressureAtm: 2.2f,
                dtSeconds: dt);

            // 3. Evaluate pleiotropic coupling pulls & Hox phase bifurcations at 1Hz
            if ((microTick % 60UL) == 0UL)
            {
                float d0 = agent.Genome.PrehensileGripStrength - 1.0f;
                float d1 = agent.Genome.BoneDensity - 1.0f;
                float d2 = agent.Genome.MetabolicRate - 1.0f;
                float d3 = agent.Genome.OcularAcuity - 1.0f;
                tensor.EvaluateCouplingPulls(d0, d1, d2, d3, out float p0, out float p1, out float p2, out float p3);

                agent.Genome.PrehensileGripStrength = Math.Clamp(agent.Genome.PrehensileGripStrength - p0 * 0.002f, 0.1f, 3.0f);
                agent.Genome.BoneDensity = Math.Clamp(agent.Genome.BoneDensity - p1 * 0.002f, 0.2f, 3.0f);
                agent.Genome.MetabolicRate = Math.Clamp(agent.Genome.MetabolicRate - p2 * 0.002f, 0.3f, 3.0f);
                agent.Genome.SensoryPitOrganSensitivity = Math.Clamp(agent.Genome.SensoryPitOrganSensitivity - p3 * 0.002f, 0.0f, 2.0f);

                MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref agent.Genome, in epi);
            }

            // 4. Periodic generational recombination & tensor drift every 30s (1800 ticks)
            if (microTick > 0 && (microTick % 1800UL) == 0UL && _graduatedGeneticsAgents.Length >= 2)
            {
                int mateIndex = (i + 1) % _graduatedGeneticsAgents.Length;
                MultiSpeciesGenome childGenome = MultiSpeciesGenome.Recombine(
                    in agent.Genome,
                    in _graduatedGeneticsAgents[mateIndex].Genome,
                    stepSeed: microTick ^ (ulong)i,
                    ambientRadiationGray: radGray,
                    mutagenicSiltDensity: siltDensity,
                    ambientTemperatureKelvin: 287.15f);
                MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref childGenome, in epi);
                agent.Genome = childGenome;
                tensor = PleiotropicCouplingTensor.Mutate(in tensor, 0.02f, microTick ^ agent.EntityId);
            }

            // 5. Step AI multi-modal perception & procedural locomotion
            agent.StepTick(microTick, _voxelWorld, _graduatedGeneticsAgents.AsSpan(), ambientLightLevel: 0.12f);

            // 6. Also evaluate direct sensory reading toward the hero position when available
            if (_heroKinematicBody.Position != SVector3.Zero)
            {
                agent.LatestSensoryReading = MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(
                    _voxelWorld,
                    in agent.Genome,
                    agent.Position,
                    agent.Forward,
                    _heroKinematicBody.Position,
                    targetLoudnessPa: 4.5f,
                    targetTemperatureK: 310.15f,
                    ambientLightLevel: 0.12f);
            }
        }

        PublishGraduatedGeneticsRenderState(lastRad, lastSilt);
    }

    private void PublishGraduatedGeneticsRenderState(float lastRad, float lastSilt)
    {
        int back = _graduatedGeneticsFrontIndex ^ 1;
        var buf = _graduatedGeneticsRenderBuffers[back];
        int count = Math.Min(_graduatedGeneticsAgents.Length, buf.Length);

        for (int i = 0; i < count; i++)
        {
            var agent = _graduatedGeneticsAgents[i];
            var epi = _graduatedEpigeneticStates[i];
            var tensor = _graduatedPleiotropicTensors[i];

            SVector3 fwd = agent.Forward;
            float yaw = MathF.Atan2(fwd.X, fwd.Z);

            buf[i] = new GraduatedGeneticsRenderRecord
            {
                EntityId = agent.EntityId,
                Position = agent.Position,
                YawRadians = yaw,
                Stature = agent.Genome.Stature,
                ChronicStress = epi.ChronicStressIndex,
                RadiationDoseGray = lastRad > 0f ? lastRad : epi.RadiationDoseGray,
                MutagenicSiltDensity = lastSilt > 0f ? lastSilt : epi.SporeToxicityLevel,
                TensorRigidity = tensor.GetRigidityScalar(),
                Species = agent.Genome.Species,
                Morphology = agent.Genome.Morphology,
                BehaviorState = agent.State,
                SensoryReading = agent.LatestSensoryReading,
                GenerationIndex = agent.Genome.GenerationIndex
            };
        }

        _graduatedGeneticsReadyCount = count;
        _graduatedGeneticsFrontIndex = back;
    }

    /// <summary>
    /// Renders graduated genetics phenotypes on the Godot main thread using real voxel rigs/meshes
    /// and multi-modal sensory telemetry bubbles (zero BoxMesh/SphereMesh mockups).
    /// </summary>
    public void RenderGraduatedGenetics()
    {
        if (!_graduatedGeneticsInitialized || !IsInsideTree())
        {
            return;
        }

        var buf = _graduatedGeneticsRenderBuffers[_graduatedGeneticsFrontIndex];
        int count = Math.Min(_graduatedGeneticsReadyCount, buf.Length);

        for (int i = 0; i < count; i++)
        {
            ref readonly var rec = ref buf[i];
            bool isHumanoid = rec.Species != SpeciesArchetype.SubterraneanLizard;
            float biolum = (rec.Morphology & MorphologicalFlags.BioluminescentDermalGland) != 0 ? 0.65f : 0.15f;
            bool hasCarapace = (rec.Morphology & MorphologicalFlags.SubterraneanChitinousCarapace) != 0;

            SVector4 tint = rec.Species switch
            {
                SpeciesArchetype.Troglodyte => new SVector4(0.62f, 0.68f, 0.78f, 1.0f),
                SpeciesArchetype.SubterraneanLizard => new SVector4(0.85f, 0.90f, 0.92f, 1.0f),
                SpeciesArchetype.Dwarf => new SVector4(0.32f, 0.52f, 0.88f, 1.0f),
                SpeciesArchetype.Elf => new SVector4(0.35f, 0.82f, 0.55f, 1.0f),
                _ => new SVector4(0.75f, 0.65f, 0.55f, 1.0f)
            };

            if (isHumanoid)
            {
                if (_graduatedGeneticsNodes[i] is not HumanoidVoxelRigNode rig)
                {
                    _graduatedGeneticsNodes[i]?.QueueFree();
                    rig = new HumanoidVoxelRigNode
                    {
                        Name = $"GraduatedGenetics_{rec.EntityId}"
                    };
                    AddChild(rig);
                    _graduatedGeneticsNodes[i] = rig;
                }

                float scale = Math.Clamp(rec.Stature, 0.5f, 1.8f);
                var renderState = new PawnRenderState(
                    EntityId: rec.EntityId,
                    Position: rec.Position,
                    RotationEuler: new SVector3(0f, rec.YawRadians, 0f),
                    Scale: new SVector3(scale, scale, scale),
                    BaseColor: tint,
                    BioluminescenceIntensity: biolum,
                    StressLevel: rec.ChronicStress,
                    IsInMentalBreak: false,
                    LegSwingAngleRad: 0f,
                    ArmSwingAngleRad: 0f,
                    IsHumanoid: true,
                    SpeciesId: (byte)rec.Species);
                rig.UpdateFromRenderState(in renderState);

                string modality = rec.SensoryReading.DominantModality switch
                {
                    1 => "Eye",
                    2 => "Seismic",
                    3 => "IR-Pit",
                    4 => "Echo",
                    _ => "Idle"
                };
                rig.UpdateThoughtBubble(
                    "🧬",
                    $"G{rec.GenerationIndex} {rec.Species} [{modality}] K={rec.TensorRigidity:F2}{(hasCarapace ? " Carapace" : "")}",
                    1.0f - rec.ChronicStress,
                    false);
            }
            else
            {
                if (_graduatedGeneticsNodes[i] is not MeshInstance3D meshNode)
                {
                    _graduatedGeneticsNodes[i]?.QueueFree();
                    _graduatedLizardMesh ??= VoxelToolMeshBuilder.BuildMesh(
                        CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.WhiteLizard));
                    meshNode = new MeshInstance3D
                    {
                        Name = $"GraduatedGenetics_{rec.EntityId}",
                        Mesh = _graduatedLizardMesh
                    };
                    var mat = VoxelToolMeshBuilder.CreateMaterial();
                    mat.CullMode = BaseMaterial3D.CullModeEnum.Back;
                    mat.VertexColorUseAsAlbedo = false;
                    mat.AlbedoColor = new Color(tint.X, tint.Y, tint.Z, tint.W);
                    meshNode.MaterialOverride = mat;
                    AddChild(meshNode);
                    _graduatedGeneticsNodes[i] = meshNode;
                }

                float scale = Math.Clamp(rec.Stature, 0.5f, 1.8f);
                meshNode.Position = new Vector3(rec.Position.X, rec.Position.Y, rec.Position.Z);
                meshNode.Rotation = new Vector3(0f, rec.YawRadians, 0f);
                meshNode.Scale = new Vector3(scale, scale, scale);
            }
        }
    }
}
