using System;
using System.Numerics;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Staging.RainWorldEcology.Combat;
using Chimera.Staging.RainWorldEcology.Kinematics;
using Chimera.Staging.RainWorldEcology.Memory;
using Chimera.Staging.RainWorldEcology.Perception;
using Chimera.Staging.RainWorldEcology.Sliders;

namespace Chimera.Staging.RainWorldEcology.Behavior;

/// <summary>
/// Continuous slider-driven creature AI agent.
/// All physical proportions, metabolic rates, fear/aggression dynamics, 3D voxel line-of-sight perception,
/// wall-climbing adherence, and tongue/grasp kinematics operate on continuous sliders with zero GC allocations.
/// </summary>
public sealed class SliderDrivenCreatureAI
{
    public ulong EntityId { get; }
    public byte SpeciesId { get; }

    // Continuous Sliders
    public float BodyScale { get; set; } = 1.0f;
    public float BaseMassKg => EcologySliderDefinitions.ComputeMassKg(BodyScale);
    public float MetabolicRateSlider { get; set; } = 1.0f;
    public float BaseFear { get; set; } = 0.2f;
    public float BaseAggression { get; set; } = 0.5f;
    public float TerritorialDominance { get; set; } = 0.5f;
    public float SpineFlexibility { get; set; } = 0.5f;
    public float LocomotionAgility { get; set; } = 1.0f;

    // Movement & Sensory Sliders
    public float GripFactor
    {
        get => Locomotion.GripFactor;
        set => Locomotion.GripFactor = value;
    }
    public float VisionConeAngleDeg { get; set; } = 110.0f;
    public float MaxVisionDistance { get; set; } = 25.0f;

    // Physiological state
    public float HealthRatio { get; set; } = 1.0f;
    public float HungerRatio { get; set; } = 0.3f;
    public RealizedBehaviorState State { get; private set; } = RealizedBehaviorState.Idle;
    public ulong CurrentTargetEntityId { get; private set; }

    // Subsystems
    public Procedural3DLocomotionEngine Locomotion { get; } = new();
    public ZeroAllocPathfinderSteering Steering { get; } = new();
    public LizardGraspKineticEngine GraspEngine { get; } = new();
    public UnmanagedCreatureMemory Memory;

    public Vector3 Position => Locomotion.SegmentCount > 0 ? Locomotion.Chunks[0].Position : Vector3.Zero;
    public Vector3 Forward
    {
        get
        {
            if (Locomotion.SegmentCount < 2) return Vector3.UnitZ;
            Vector3 fwd = Vector3.Normalize(Locomotion.Chunks[0].Position - Locomotion.Chunks[1].Position);
            return float.IsNaN(fwd.X) ? Vector3.UnitZ : fwd;
        }
    }

    public SliderDrivenCreatureAI(ulong entityId, byte speciesId, Vector3 startingPosition, int segmentCount = 4, float bodyScale = 1.0f)
    {
        EntityId = entityId;
        SpeciesId = speciesId;
        BodyScale = Math.Clamp(bodyScale, 0.2f, 5.0f);
        Memory = default;

        float chunkRadius = 0.35f * BodyScale;
        float chunkMass = (BaseMassKg / Math.Max(2, segmentCount));
        float restDist = 0.5f * BodyScale;

        Locomotion.InitializeBody(startingPosition, segmentCount, chunkRadius, chunkMass, restDist);
    }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick simulation step.
    /// Evaluates metabolic burn, threat perception, pathfinding steering, and procedural locomotion.
    /// Zero heap allocations in steady-state execution.
    /// </summary>
    public unsafe void StepMicroTick(
        ulong microTickIndex,
        IVoxelVolume voxelVolume,
        VoxelPathfinder pathfinder,
        ReadOnlySpan<SliderDrivenCreatureAI> nearbyCreatures)
    {
        if (HealthRatio <= 0.0f)
        {
            State = RealizedBehaviorState.Dead;
            Locomotion.StepSimulation(Vector3.Zero, SpineFlexibility, 0.0f, voxelVolume);
            return;
        }

        // 1. Metabolic burn (Kleiber's 3/4 power law)
        if (microTickIndex % 60 == 0)
        {
            float burn = EcologySliderDefinitions.ComputeBasalMetabolicBurn(BaseMassKg, MetabolicRateSlider);
            HungerRatio = Math.Clamp(HungerRatio + (burn * 10.0f), 0.0f, 1.0f);
            Memory.DecayMemory(microTickIndex, 0.02f);
        }

        // 2. Continuous threat & opportunity evaluation with 3D voxel line-of-sight
        EvaluateContinuousIntent(voxelVolume, nearbyCreatures);

        // 3. 3D Voxel Pathfinder Steering
        Vector3 steeringVelocity = Vector3.Zero;
        if (Steering.HasActivePath)
        {
            float moveSpeed = 3.5f * LocomotionAgility;
            steeringVelocity = Steering.StepSteering(Position, moveSpeed);
        }

        // 4. Procedural 3D Locomotion Simulation
        Locomotion.StepSimulation(
            steeringVelocity,
            SpineFlexibility,
            LocomotionAgility,
            voxelVolume);
    }

    private void EvaluateContinuousIntent(IVoxelVolume voxelVolume, ReadOnlySpan<SliderDrivenCreatureAI> nearbyCreatures)
    {
        SliderDrivenCreatureAI? bestPrey = null;
        float highestAggression = 0.0f;
        SliderDrivenCreatureAI? greatestThreat = null;
        float highestFear = 0.0f;

        Vector3 headPos = Position;
        Vector3 forward = Forward;

        for (int i = 0; i < nearbyCreatures.Length; i++)
        {
            ref readonly var other = ref nearbyCreatures[i];
            if (other.EntityId == EntityId || other.HealthRatio <= 0.0f) continue;

            // 3D Voxel sensory perception with FOV angle, DDA occlusion, and acoustic hearing check
            bool canSee = VoxelSensoryPerceptionEngine.CanSeeTarget(voxelVolume, headPos, forward, other.Position, VisionConeAngleDeg, MaxVisionDistance);
            bool canHear = VoxelSensoryPerceptionEngine.CanHearSound(voxelVolume, headPos, other.Position, soundLoudness: other.BaseMassKg > 10.0f ? 1.0f : 0.5f);
            if (!canSee && !canHear)
            {
                continue;
            }

            float massRatio = BaseMassKg / MathF.Max(0.1f, other.BaseMassKg);
            float inverseMassRatio = other.BaseMassKg / MathF.Max(0.1f, BaseMassKg);

            float rememberedFear = Memory.GetFear(other.EntityId);
            float fearScore = EcologySliderDefinitions.ComputeDynamicFear(BaseFear, inverseMassRatio, HealthRatio, rememberedFear);

            float aggScore = EcologySliderDefinitions.ComputeDynamicAggression(BaseAggression, HungerRatio, massRatio, fearScore);

            if (fearScore > 0.6f && fearScore > highestFear)
            {
                highestFear = fearScore;
                greatestThreat = other;
            }
            else if (aggScore > 0.7f && aggScore > highestAggression)
            {
                highestAggression = aggScore;
                bestPrey = other;
            }
        }

        if (greatestThreat != null && highestFear > 0.6f)
        {
            State = RealizedBehaviorState.Fleeing;
            CurrentTargetEntityId = greatestThreat.EntityId;
        }
        else if (bestPrey != null && highestAggression > 0.7f && HungerRatio > 0.35f)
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
