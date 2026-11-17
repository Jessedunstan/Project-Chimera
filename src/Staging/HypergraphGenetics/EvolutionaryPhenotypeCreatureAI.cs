using System;
using System.Numerics;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Ecology.Memory;
using Chimera.Core.Ecology.Sliders;

namespace Chimera.Staging.HypergraphGenetics;

/// <summary>
/// Evolutionary Phenotype-Driven Creature AI.
/// Connects unmanaged 64-byte MultiSpeciesGenome directly to continuous kinematics,
/// metabolism, 3D voxel pathfinding, and multi-modal sensory perception (visual, seismic, infrared, echolocation).
/// Strictly 0-byte steady-state GC allocation (Law I, Law V, Law XI).
/// </summary>
public sealed class EvolutionaryPhenotypeCreatureAI
{
    public ulong EntityId { get; }
    public MultiSpeciesGenome Genome;

    // Physiological state
    public float HealthRatio { get; set; } = 1.0f;
    public float HungerRatio { get; set; } = 0.3f;
    public RealizedBehaviorState State { get; private set; } = RealizedBehaviorState.Idle;
    public ulong CurrentTargetEntityId { get; private set; }
    public PhenotypicSensoryReading LatestSensoryReading;

    // Movement & Memory Subsystems
    public Procedural3DLocomotionEngine Locomotion { get; } = new();
    public ZeroAllocPathfinderSteering Steering { get; } = new();
    public UnmanagedCreatureMemory Memory;

    public float BaseMassKg => Genome.BoneDensity * 45.0f * (Genome.Stature * Genome.Stature);

    public Vector3 Position => Locomotion.SegmentCount > 0 ? Locomotion.Chunks[0].Position : Vector3.Zero;
    public Vector3 Forward
    {
        get
        {
            if (Locomotion.SegmentCount >= 2)
            {
                Vector3 dir = Locomotion.Chunks[0].Position - Locomotion.Chunks[1].Position;
                float len = dir.Length();
                return len > 1e-4f ? dir / len : Vector3.UnitZ;
            }
            return Vector3.UnitZ;
        }
    }

    public EvolutionaryPhenotypeCreatureAI(ulong entityId, in MultiSpeciesGenome genome, Vector3 spawnPos)
    {
        EntityId = entityId;
        Genome = genome;
        Memory = default;

        // Configure procedural locomotion chunks from genome
        int segments = genome.Species == SpeciesArchetype.SubterraneanLizard ? 5 : 3;
        float chunkRadius = 0.35f * genome.Stature;
        float chunkMass = BaseMassKg / Math.Max(2, segments);
        float restDist = 0.5f * genome.Stature;

        Locomotion.InitializeBody(spawnPos, segments, chunkRadius, chunkMass, restDist);
        Locomotion.GripFactor = genome.PrehensileGripStrength;
    }

    /// <summary>
    /// Executes one discrete 60Hz micro-tick.
    /// Burns calories proportional to MetabolicRate and evaluates multi-modal perception.
    /// </summary>
    public void StepTick(
        ulong microTickIndex,
        IVoxelVolume voxelVolume,
        ReadOnlySpan<EvolutionaryPhenotypeCreatureAI> nearbyCreatures,
        float ambientLightLevel = 0.05f)
    {
        // 1. Metabolic burn
        if (microTickIndex % 60 == 0)
        {
            float burn = Genome.MetabolicRate * 0.005f / MathF.Max(0.5f, Genome.CaloricEfficiency);
            HungerRatio = Math.Clamp(HungerRatio + burn, 0.0f, 1.0f);
            Memory.DecayMemory(microTickIndex, 0.02f);
        }

        // 2. Multi-modal sensory perception and dynamic intention
        EvaluateMultiModalIntent(voxelVolume, nearbyCreatures, ambientLightLevel);

        // 3. 3D Voxel steering
        Vector3 steeringVelocity = Vector3.Zero;
        if (Steering.HasActivePath)
        {
            float agility = Genome.MuscleFastTwitchRatio * 1.5f + 1.0f;
            float moveSpeed = 3.5f * agility;
            steeringVelocity = Steering.StepSteering(Position, moveSpeed);
        }

        // 4. Procedural locomotion
        float spineFlex = (Genome.Morphology & MorphologicalFlags.SubterraneanChitinousCarapace) != 0 ? 0.25f : 0.70f;
        Locomotion.StepSimulation(steeringVelocity, spineFlex, Genome.MuscleFastTwitchRatio + 0.5f, voxelVolume);
    }

    private void EvaluateMultiModalIntent(
        IVoxelVolume voxelVolume,
        ReadOnlySpan<EvolutionaryPhenotypeCreatureAI> nearbyCreatures,
        float ambientLightLevel)
    {
        EvolutionaryPhenotypeCreatureAI? bestPrey = null;
        float highestPerceivedPreySignal = 0.0f;
        EvolutionaryPhenotypeCreatureAI? greatestThreat = null;
        float highestFear = 0.0f;

        Vector3 headPos = Position;
        Vector3 forward = Forward;
        LatestSensoryReading = default;

        for (int i = 0; i < nearbyCreatures.Length; i++)
        {
            ref readonly var other = ref nearbyCreatures[i];
            if (other.EntityId == EntityId || other.HealthRatio <= 0.0f) continue;

            // Physical sound / tremor emitted by target motion: proportional to mass and sprint
            float soundLoudnessPa = other.BaseMassKg > 40.0f ? 8.0f : 2.0f;
            float targetTempK = other.Genome.Species == SpeciesArchetype.SubterraneanLizard ? 285.0f : 310.15f; // Endotherms are ~37°C

            var reading = MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(
                voxelVolume,
                in Genome,
                headPos,
                forward,
                other.Position,
                soundLoudnessPa,
                targetTempK,
                ambientLightLevel);

            if (reading.TargetDetected == 0)
                continue;

            LatestSensoryReading = reading;

            float massRatio = BaseMassKg / MathF.Max(0.1f, other.BaseMassKg);
            float inverseMassRatio = other.BaseMassKg / MathF.Max(0.1f, BaseMassKg);

            float rememberedFear = Memory.GetFear(other.EntityId);
            float baseFear = (Genome.Morphology & MorphologicalFlags.SubterraneanChitinousCarapace) != 0 ? 0.1f : 0.35f;
            float fearScore = EcologySliderDefinitions.ComputeDynamicFear(baseFear, inverseMassRatio, HealthRatio, rememberedFear);

            float baseAgg = Genome.Species == SpeciesArchetype.SubterraneanLizard ? 0.75f :
                            Genome.Species == SpeciesArchetype.Troglodyte ? 0.65f : 0.40f;
            float aggScore = EcologySliderDefinitions.ComputeDynamicAggression(baseAgg, HungerRatio, massRatio, fearScore);

            if (fearScore > 0.6f && fearScore > highestFear)
            {
                highestFear = fearScore;
                greatestThreat = other;
            }
            else if (aggScore > 0.65f && aggScore > highestPerceivedPreySignal)
            {
                highestPerceivedPreySignal = aggScore;
                bestPrey = other;
            }
        }

        if (greatestThreat != null && highestFear > 0.6f)
        {
            State = RealizedBehaviorState.Fleeing;
            CurrentTargetEntityId = greatestThreat.EntityId;
        }
        else if (bestPrey != null && highestPerceivedPreySignal > 0.65f && HungerRatio > 0.35f)
        {
            State = RealizedBehaviorState.Hunting;
            CurrentTargetEntityId = bestPrey.EntityId;
        }
        else
        {
            State = RealizedBehaviorState.Idle;
            CurrentTargetEntityId = 0;
        }
    }
}
