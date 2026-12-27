using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Genetics;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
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
    private const int GraduatedMaxSegments = 8;

    [InlineArray(GraduatedMaxSegments)]
    private struct GraduatedChunkPosBuffer
    {
        private SVector3 _element0;
    }

    [InlineArray(GraduatedMaxSegments)]
    private struct GraduatedChunkRadiusBuffer
    {
        private float _element0;
    }

    /// <summary>Read-only VoxelWorld accessor for child presentation nodes.</summary>
    internal VoxelWorld? WorldVoxels => _voxelWorld;

    private struct GraduatedGeneticsRenderRecord
    {
        public ulong EntityId;
        public ulong LineageHash;
        public SVector3 Position;
        public SVector3 LeftFootPos;
        public SVector3 RightFootPos;
        public GraduatedChunkPosBuffer ChunkPositions;
        public GraduatedChunkRadiusBuffer ChunkRadii;
        public int ChunkCount;
        public float YawRadians;
        public float WalkPhaseRad;
        public float SpeedMps;
        public float Stature;
        public float BoneDensity;
        public float KeratinPlateThickness;
        public float HungerRatio;
        public float Stamina01;
        public float Fear01;
        public float SomaticSizeScale;
        public float ChronicStress;
        public float RadiationDoseGray;
        public float MutagenicSiltDensity;
        public float TensorRigidity;
        public SpeciesArchetype Species;
        public MorphologicalFlags Morphology;
        public RealizedBehaviorState BehaviorState;
        public CreatureVitalityPhase ActivityPhase;
        public PhenotypicSensoryReading SensoryReading;
        public ushort GenerationIndex;
        public bool IsClimbingWall;
    }

    private EvolutionaryPhenotypeCreatureAI[] _graduatedGeneticsAgents = Array.Empty<EvolutionaryPhenotypeCreatureAI>();
    private EpigeneticState[] _graduatedEpigeneticStates = Array.Empty<EpigeneticState>();
    private PleiotropicCouplingTensor[] _graduatedPleiotropicTensors = Array.Empty<PleiotropicCouplingTensor>();
    private readonly CreatureSomaticState[] _graduatedSomatics = new CreatureSomaticState[GraduatedGeneticsAgentCount];
    private DwarfGenome _graduatedDwarfGenome;
    private readonly float[] _graduatedWalkPhases = new float[GraduatedGeneticsAgentCount];
    private readonly GraduatedGeneticsRenderRecord[][] _graduatedGeneticsRenderBuffers =
    {
        new GraduatedGeneticsRenderRecord[GraduatedGeneticsAgentCount],
        new GraduatedGeneticsRenderRecord[GraduatedGeneticsAgentCount]
    };
    private volatile int _graduatedGeneticsFrontIndex;
    private volatile int _graduatedGeneticsReadyCount;
    private bool _graduatedGeneticsInitialized;

    private readonly Node3D?[] _graduatedGeneticsNodes = new Node3D?[GraduatedGeneticsAgentCount];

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
        _graduatedDwarfGenome = _elderGenome.LineageHash != 0 ? _elderGenome : DwarfGenome.CreateDefault(seed ^ 0xD4AF001UL);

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

            bool isNocturnal = spec.Species != SpeciesArchetype.Dwarf;
            bool isCarnivore = spec.Species == SpeciesArchetype.SubterraneanLizard;
            _graduatedSomatics[i] = CreatureSomaticState.FromMultiSpeciesGenome(
                in genome,
                isNocturnal,
                isCarnivore,
                initialHunger01: spec.Hunger,
                initialDaylight01: Math.Clamp(_worldDaylight01, 0.05f, 1.0f));
            if (spec.Species == SpeciesArchetype.Dwarf)
            {
                _graduatedSomatics[i].ApplyGenome(in _graduatedDwarfGenome);
            }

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
                if (i < _graduatedSomatics.Length)
                {
                    _graduatedSomatics[i].ApplyGenome(in childGenome);
                    if (childGenome.Species == SpeciesArchetype.Dwarf)
                    {
                        _graduatedSomatics[i].ApplyGenome(in _graduatedDwarfGenome);
                    }
                }
            }

            // 5. Step somatic homeostasis (hunger, sleep/rest, fear, stamina, circadian Daylight01) + multi-modal AI
            float surfaceLight = Math.Clamp(_worldDaylight01, 0.05f, 1.0f);
            float surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)agent.Position.X, (int)agent.Position.Z) : 60.0f;
            float ambientLight = agent.Position.Y < surfY - 4.0f ? 0.10f : surfaceLight;

            ref var somatic = ref _graduatedSomatics[i];
            if (agent.HungerRatio < somatic.Hunger01 - 0.005f)
            {
                // Propagate meal relief consumed via StepGraduatedGeneticsEcologyLink
                float relief = somatic.Hunger01 - agent.HungerRatio;
                somatic.Hunger01 = agent.HungerRatio;
                somatic.Stamina01 = Math.Clamp(somatic.Stamina01 + relief * 0.65f, 0.0f, 1.0f);
            }

            float preSpeed = agent.Locomotion.SegmentCount > 0 ? agent.Locomotion.Chunks[0].Velocity.Length() : 0.0f;
            bool isExerting = preSpeed > 0.65f || agent.State == RealizedBehaviorState.Hunting || agent.State == RealizedBehaviorState.Fleeing;
            float threat = MathF.Max(epi.ChronicStressIndex * 0.65f, agent.State == RealizedBehaviorState.Fleeing ? 0.78f : 0.0f);
            somatic.StepSomatic(microTick, dt, ambientLight, isExerting, hasTarget: agent.State == RealizedBehaviorState.Hunting, threatLevel01: threat);
            agent.HungerRatio = somatic.Hunger01;

            if (somatic.IsSleeping != 0 || somatic.Stamina01 < 0.08f)
            {
                // Sleeping or exhausted creatures cancel active steering and rest in place (zero infinite energy)
                agent.Steering.CancelPath();
                agent.Locomotion.StepSimulation(SVector3.Zero, 0.25f, 0.20f, _voxelWorld);
            }
            else
            {
                agent.StepTick(microTick, _voxelWorld, _graduatedGeneticsAgents.AsSpan(), ambientLightLevel: ambientLight);
                agent.HungerRatio = somatic.Hunger01;
            }

            // Advance gait phase from actual 60Hz Verlet head velocity
            if (agent.Locomotion.SegmentCount > 0)
            {
                var vel = agent.Locomotion.Chunks[0].Velocity;
                float horizSpeed = MathF.Sqrt(vel.X * vel.X + vel.Z * vel.Z);
                _graduatedWalkPhases[i] = (_graduatedWalkPhases[i] + Math.Clamp(horizSpeed, 0.0f, 8.0f) * dt * 2.6f) % (MathF.PI * 2.0f);
            }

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
                    ambientLightLevel: ambientLight);
            }
        }

        PublishGraduatedGeneticsRenderState(lastRad, lastSilt);
    }

    private void PublishGraduatedGeneticsRenderState(float lastRad, float lastSilt)
    {
        int back = _graduatedGeneticsFrontIndex ^ 1;
        var buf = _graduatedGeneticsRenderBuffers[back];
        int count = Math.Min(_graduatedGeneticsAgents.Length, buf.Length);
        bool isNight = _worldDaylight01 < 0.32f;

        for (int i = 0; i < count; i++)
        {
            var agent = _graduatedGeneticsAgents[i];
            var epi = _graduatedEpigeneticStates[i];
            var tensor = _graduatedPleiotropicTensors[i];
            ref readonly var somatic = ref _graduatedSomatics[i];

            SVector3 fwd = agent.Forward;
            float yaw = MathF.Atan2(fwd.X, fwd.Z);
            float speed = agent.Locomotion.SegmentCount > 0
                ? agent.Locomotion.Chunks[0].Velocity.Length()
                : 0.0f;

            // Derive ecological/somatic activity phase directly from Core CreatureSomaticState
            CreatureVitalityPhase phase = somatic.IsSleeping != 0 || somatic.BehaviorMode == CreatureBehaviorMode.Resting
                ? CreatureVitalityPhase.Resting
                : somatic.BehaviorMode switch
                {
                    CreatureBehaviorMode.Hunting => CreatureVitalityPhase.Hunting,
                    CreatureBehaviorMode.Fleeing => CreatureVitalityPhase.Fleeing,
                    _ => CreatureVitalityPhase.Foraging
                };

            ref var rec = ref buf[i];
            rec.EntityId = agent.EntityId;
            rec.LineageHash = agent.Genome.LineageHash;
            rec.Position = agent.Position;
            rec.LeftFootPos = agent.Locomotion.LeftFootContact;
            rec.RightFootPos = agent.Locomotion.RightFootContact;
            rec.YawRadians = yaw;
            rec.WalkPhaseRad = _graduatedWalkPhases[i];
            rec.SpeedMps = speed;
            rec.Stature = agent.Genome.Stature;
            rec.BoneDensity = agent.Genome.BoneDensity;
            rec.KeratinPlateThickness = agent.Genome.KeratinPlateThickness;
            rec.HungerRatio = somatic.Hunger01;
            rec.Stamina01 = somatic.Stamina01;
            rec.Fear01 = somatic.Fear01;
            rec.SomaticSizeScale = somatic.SizeScale;
            rec.ChronicStress = Math.Clamp(MathF.Max(epi.ChronicStressIndex, somatic.Fear01), 0.0f, 1.0f);
            rec.RadiationDoseGray = lastRad > 0f ? lastRad : epi.RadiationDoseGray;
            rec.MutagenicSiltDensity = lastSilt > 0f ? lastSilt : epi.SporeToxicityLevel;
            rec.TensorRigidity = tensor.GetRigidityScalar();
            rec.Species = agent.Genome.Species;
            rec.Morphology = agent.Genome.Morphology;
            rec.BehaviorState = agent.State;
            rec.ActivityPhase = phase;
            rec.SensoryReading = agent.LatestSensoryReading;
            rec.GenerationIndex = agent.Genome.GenerationIndex;
            rec.IsClimbingWall = agent.Locomotion.IsClimbingWall;

            var chunks = agent.Locomotion.Chunks;
            int segCount = Math.Min(chunks.Length, GraduatedMaxSegments);
            rec.ChunkCount = segCount;
            for (int c = 0; c < segCount; c++)
            {
                rec.ChunkPositions[c] = chunks[c].Position;
                rec.ChunkRadii[c] = chunks[c].Radius;
            }
        }

        _graduatedGeneticsReadyCount = count;
        _graduatedGeneticsFrontIndex = back;
    }

    /// <summary>
    /// Renders graduated genetics phenotypes on the Godot main thread using real articulated voxel rigs
    /// (<see cref="HumanoidVoxelRigNode"/> and <see cref="SegmentedCreatureVoxelRigNode"/>),
    /// reflecting somatic/ecological states, genetic size/tint, and solid terrain clearance (0B steady-state GC).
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

            SVector4 tint = ComputeGeneticTint(in rec);
            SVector3 clearedPos = ClampOutOfSolidTerrain(_voxelWorld, rec.Position, 0.35f);
            float somaticMul = rec.SomaticSizeScale > 0.0f ? Math.Clamp(rec.SomaticSizeScale, 0.65f, 1.55f) : 1.0f;
            float statureScale = Math.Clamp(rec.Stature * (0.75f + 0.25f * somaticMul), 0.5f, 1.95f);
            float girthScale = Math.Clamp(0.85f + (rec.BoneDensity - 1.0f) * 0.18f + (hasCarapace ? 0.08f : 0f), 0.72f, 1.45f);
            float staminaGate = Math.Clamp(0.45f + 0.55f * rec.Stamina01, 0.35f, 1.0f);

            string modality = rec.SensoryReading.DominantModality switch
            {
                1 => "Eye",
                2 => "Seismic",
                3 => "IR-Pit",
                4 => "Echo",
                _ => "Idle"
            };
            bool isAlert = rec.ActivityPhase == CreatureVitalityPhase.Hunting || rec.ActivityPhase == CreatureVitalityPhase.Fleeing;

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

                float strideAmp = (rec.ActivityPhase switch
                {
                    CreatureVitalityPhase.Resting => 0.0f,
                    CreatureVitalityPhase.Hunting => 0.72f,
                    CreatureVitalityPhase.Fleeing => 0.85f,
                    _ => Math.Clamp(rec.SpeedMps * 0.25f, 0.12f, 0.55f)
                }) * staminaGate;
                float legSwing = strideAmp > 0.01f ? MathF.Sin(rec.WalkPhaseRad) * strideAmp : 0.0f;
                float armSwing = -legSwing * 0.85f;
                float postScaleY = rec.ActivityPhase == CreatureVitalityPhase.Resting ? statureScale * 0.88f : statureScale;

                var renderState = new PawnRenderState(
                    EntityId: rec.EntityId,
                    Position: clearedPos,
                    RotationEuler: new SVector3(0f, rec.YawRadians, 0f),
                    Scale: new SVector3(statureScale * girthScale, postScaleY, statureScale * girthScale),
                    BaseColor: tint,
                    BioluminescenceIntensity: biolum,
                    StressLevel: rec.ChronicStress,
                    IsInMentalBreak: rec.ActivityPhase == CreatureVitalityPhase.Fleeing,
                    LegSwingAngleRad: legSwing,
                    ArmSwingAngleRad: armSwing,
                    IsHumanoid: true,
                    SpeciesId: (byte)rec.Species);
                rig.UpdateFromRenderState(in renderState);

                rig.UpdateThoughtBubble(
                    "🧬",
                    $"G{rec.GenerationIndex} {rec.Species} [{rec.ActivityPhase}/{modality}] K={rec.TensorRigidity:F2}{(hasCarapace ? " Carapace" : "")}",
                    1.0f - rec.ChronicStress,
                    isAlert);
            }
            else
            {
                if (_graduatedGeneticsNodes[i] is not SegmentedCreatureVoxelRigNode segRig)
                {
                    _graduatedGeneticsNodes[i]?.QueueFree();
                    segRig = new SegmentedCreatureVoxelRigNode
                    {
                        Name = $"GraduatedGenetics_{rec.EntityId}",
                        VoxelWorld = _voxelWorld
                    };
                    AddChild(segRig);
                    _graduatedGeneticsNodes[i] = segRig;
                }

                int segCount = Math.Clamp(rec.ChunkCount, 0, GraduatedMaxSegments);
                if (segCount > 0)
                {
                    ReadOnlySpan<SVector3> chunkPosSpan = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in rec.ChunkPositions[0]), segCount);
                    ReadOnlySpan<float> chunkRadSpan = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in rec.ChunkRadii[0]), segCount);
                    segRig.UpdateSegmentedTransforms(
                        chunkPosSpan,
                        chunkRadSpan,
                        rec.LeftFootPos,
                        rec.RightFootPos,
                        new SVector3(tint.X, tint.Y, tint.Z),
                        rec.IsClimbingWall,
                        rec.ActivityPhase,
                        statureScale,
                        rec.ChronicStress,
                        _voxelWorld);

                    segRig.UpdateThoughtBubble(
                        "🧬",
                        $"G{rec.GenerationIndex} Lizard [{rec.ActivityPhase}/{modality}] H={rec.HungerRatio:P0}",
                        1.0f - rec.ChronicStress,
                        isAlert);
                }
            }
        }
    }

    private static SVector4 ComputeGeneticTint(in GraduatedGeneticsRenderRecord rec)
    {
        SVector4 baseTint = rec.Species switch
        {
            SpeciesArchetype.Troglodyte => new SVector4(0.62f, 0.68f, 0.78f, 1.0f),
            SpeciesArchetype.SubterraneanLizard => new SVector4(0.85f, 0.90f, 0.92f, 1.0f),
            SpeciesArchetype.Dwarf => new SVector4(0.32f, 0.52f, 0.88f, 1.0f),
            SpeciesArchetype.Elf => new SVector4(0.35f, 0.82f, 0.55f, 1.0f),
            _ => new SVector4(0.75f, 0.65f, 0.55f, 1.0f)
        };

        // Deterministic lineage pigment shift + keratin darkening + hunting/resting somatic shift
        uint h = (uint)(rec.LineageHash ^ (rec.LineageHash >> 32));
        float dr = (((h & 0xFF) / 255.0f) - 0.5f) * 0.16f;
        float dg = ((((h >> 8) & 0xFF) / 255.0f) - 0.5f) * 0.16f;
        float db = ((((h >> 16) & 0xFF) / 255.0f) - 0.5f) * 0.16f;
        float keratinDarken = 1.0f - Math.Clamp(rec.KeratinPlateThickness / 30.0f, 0.0f, 0.25f);
        float phaseBoost = rec.ActivityPhase == CreatureVitalityPhase.Hunting ? 1.08f
            : (rec.ActivityPhase == CreatureVitalityPhase.Resting ? 0.84f : 1.0f);

        return new SVector4(
            Math.Clamp((baseTint.X + dr) * keratinDarken * phaseBoost, 0.08f, 1.0f),
            Math.Clamp((baseTint.Y + dg) * keratinDarken * phaseBoost, 0.08f, 1.0f),
            Math.Clamp((baseTint.Z + db) * keratinDarken * phaseBoost, 0.08f, 1.0f),
            1.0f);
    }

    private static SVector3 ClampOutOfSolidTerrain(VoxelWorld? world, SVector3 pos, float clearanceY)
    {
        if (world == null) return pos;
        int bx = (int)MathF.Floor(pos.X);
        int by = (int)MathF.Floor(pos.Y);
        int bz = (int)MathF.Floor(pos.Z);
        if (!world.GetVoxel(bx, by, bz).IsSolid) return pos;

        for (int dy = 1; dy <= 4; dy++)
        {
            if (!world.GetVoxel(bx, by + dy, bz).IsSolid)
            {
                return new SVector3(pos.X, by + dy + clearanceY, pos.Z);
            }
        }
        return pos;
    }
}
