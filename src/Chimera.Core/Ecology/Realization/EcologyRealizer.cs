using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.MathEngine;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Realization;

/// <summary>
/// Operational behavior classification for realized (on-screen) creatures.
/// </summary>
public enum RealizedBehaviorState : byte
{
    Idle = 0,
    Hunting = 1,
    Fleeing = 2,
    ShelterSeeking = 3,
    InShelter = 4,
    Dead = 5
}

/// <summary>
/// Evaluates on-screen 3D creature behaviors (Hunting, Fleeing, Hazard Shelter Evacuation)
/// against environmental cycles and surrounding entities with zero steady-state heap allocation.
/// Pure C# Core layer with discrete tick determinism.
/// </summary>
public sealed class EcologyRealizer
{
    public const float DefaultHuntingHungerThreshold = 0.4f;
    public const float DefaultPerceptionRadius = 50.0f;
    public const float DefaultSpeedMetersPerSecond = 3.0f;

    private RealizedBehaviorState[] _internalStates;
    private ulong[] _internalTargets;
    private ulong[] _internalEntityIds;
    private ZeroAllocPathfinderSteering[] _steerings;
    private int _agentCount;

    public float HuntingHungerThreshold { get; set; } = DefaultHuntingHungerThreshold;
    public float PerceptionRadius { get; set; } = DefaultPerceptionRadius;
    public float SpeedMetersPerSecond { get; set; } = DefaultSpeedMetersPerSecond;

    public EcologyRealizer(int initialCapacity = 64)
    {
        _internalStates = new RealizedBehaviorState[initialCapacity];
        _internalTargets = new ulong[initialCapacity];
        _internalEntityIds = new ulong[initialCapacity];
        _steerings = new ZeroAllocPathfinderSteering[initialCapacity];
        for (int k = 0; k < initialCapacity; k++)
        {
            _steerings[k] = new ZeroAllocPathfinderSteering();
        }
    }

    /// <summary>
    /// Checks whether the hazard cycle requires creatures to seek shelter dens.
    /// Covers PrecycleTremor (warning tremors), WaterAccumulation (flood imminent / drizzle),
    /// LethalDownpour, and emergency shelter lockouts.
    /// </summary>
    public static bool IsShelterSeekingPhase(in EnvironmentalHazardCycle cycle)
    {
        return cycle.SheltersLocked
            || cycle.CurrentPhase == RainHazardPhase.PrecycleTremor
            || cycle.CurrentPhase == RainHazardPhase.WaterAccumulation
            || cycle.CurrentPhase == RainHazardPhase.LethalDownpour
            || cycle.CurrentPhase == RainHazardPhase.ShelterHibernation
            || cycle.TremorIntensity > 0.05f;
    }

    public static bool IsHazardWarning(in EnvironmentalHazardCycle cycle) => IsShelterSeekingPhase(cycle);

    public static int GetTrophicRank(TrophicLevel level) => level switch
    {
        TrophicLevel.PrimaryProducer => 0,
        TrophicLevel.PrimaryConsumer => 1,
        TrophicLevel.Scavenger => 2,
        TrophicLevel.SecondaryConsumer => 2,
        TrophicLevel.ApexPredator => 3,
        _ => (int)level
    };

    public RealizedBehaviorState GetAgentState(ulong entityId)
    {
        for (int i = 0; i < _agentCount; i++)
        {
            if (_internalEntityIds[i] == entityId)
            {
                return _internalStates[i];
            }
        }
        return RealizedBehaviorState.Idle;
    }

    public ulong GetAgentTarget(ulong entityId)
    {
        for (int i = 0; i < _agentCount; i++)
        {
            if (_internalEntityIds[i] == entityId)
            {
                return _internalTargets[i];
            }
        }
        return 0UL;
    }

    /// <summary>
    /// Discrete tick evaluation of creature agent behaviors against the environmental hazard cycle,
    /// den networks, and surrounding entities.
    /// Optional 3D voxel volume and pathfinder enable multi-point obstacle avoidance and staircase steps.
    /// Zero heap allocations in steady-state execution.
    /// </summary>
    public void StepSimulation(
        Span<CreatureAgent> agents,
        in EnvironmentalHazardCycle hazardCycle,
        ShelterEvacuationController? evacuationController = null,
        Span<RealizedBehaviorState> outStates = default,
        ulong tickIndex = 0,
        IVoxelVolume? voxelVolume = null,
        VoxelPathfinder? pathfinder = null,
        float daylight01 = 1.0f)
    {
        int count = agents.Length;
        _agentCount = count;

        if (_internalStates.Length < count)
        {
            int oldLen = _internalStates.Length;
            int newCap = Math.Max(_internalStates.Length * 2, count);
            Array.Resize(ref _internalStates, newCap);
            Array.Resize(ref _internalTargets, newCap);
            Array.Resize(ref _internalEntityIds, newCap);
            Array.Resize(ref _steerings, newCap);
            for (int k = oldLen; k < newCap; k++)
            {
                _steerings[k] = new ZeroAllocPathfinderSteering();
            }
        }

        // 1. Shelter evacuation & lethal rain evaluation
        if (evacuationController != null)
        {
            evacuationController.EvaluateEvacuation(agents, hazardCycle);
        }

        bool hazardSeeking = IsShelterSeekingPhase(hazardCycle);
        float perceptionDistSq = PerceptionRadius * PerceptionRadius;
        float dt = FixedTimeStep.MicroTickDeltaTime;
        float moveDist = SpeedMetersPerSecond * dt;

        for (int i = 0; i < count; i++)
        {
            ref var agent = ref agents[i];
            if (agent.IsAlive)
            {
                float burnRate = _internalStates[i] == RealizedBehaviorState.Idle ? 0.0012f : 0.0028f;
                agent.Hunger = MathF.Min(1.0f, agent.Hunger + burnRate * dt);
            }
            float effectiveHuntingThreshold = daylight01 < 0.35f ? HuntingHungerThreshold * 0.7f : HuntingHungerThreshold;
            _internalEntityIds[i] = agent.EntityId;
            _internalTargets[i] = 0UL;

            if (!agent.IsAlive)
            {
                _internalStates[i] = RealizedBehaviorState.Dead;
                if (outStates.Length > i) outStates[i] = RealizedBehaviorState.Dead;
                _steerings[i].CancelPath();
                continue;
            }

            // In shelter den check
            if (evacuationController != null && evacuationController.IsCreatureInShelter(agent.EntityId))
            {
                _internalStates[i] = RealizedBehaviorState.InShelter;
                if (outStates.Length > i) outStates[i] = RealizedBehaviorState.InShelter;
                _steerings[i].CancelPath();
                continue;
            }

            // Tier 1: Environmental Hazard Shelter Seeking
            if (hazardSeeking)
            {
                _internalStates[i] = RealizedBehaviorState.ShelterSeeking;
                if (outStates.Length > i) outStates[i] = RealizedBehaviorState.ShelterSeeking;

                agent.Fear = MathF.Max(agent.Fear, hazardCycle.TremorIntensity > 0.0f ? hazardCycle.TremorIntensity : 0.85f);

                if (evacuationController != null && evacuationController.TryGetNearestOpenDen(agent.Position, out var den))
                {
                    bool steered = false;
                    if (voxelVolume != null && pathfinder != null)
                    {
                        if (!_steerings[i].HasActivePath || (tickIndex > 0 && tickIndex - _steerings[i].LastPathTick >= 30))
                        {
                            _steerings[i].RequestPath(pathfinder, voxelVolume, agent.Position, den.Position, tickIndex);
                        }

                        Vector3 vel = _steerings[i].StepSteering(agent.Position, SpeedMetersPerSecond);
                        if (vel != Vector3.Zero)
                        {
                            agent.HeadingRadians = MathF.Atan2(vel.X, vel.Z);
                            if (vel.Y > 0.0f) vel.Y = 0.0f;
                            agent.Position += vel * dt;
                            steered = true;
                        }
                    }

                    if (!steered)
                    {
                        Vector3 diff = den.Position - agent.Position;
                        diff.Y = 0.0f;
                        float distSq = diff.LengthSquared();
                        if (distSq > 0.0001f)
                        {
                            agent.HeadingRadians = MathF.Atan2(diff.X, diff.Z);
                            float invLen = 1.0f / MathF.Sqrt(distSq);
                            Vector3 step = new Vector3(diff.X * invLen, 0.0f, diff.Z * invLen) * moveDist;
                            if (distSq <= moveDist * moveDist)
                            {
                                agent.Position.X = den.Position.X;
                                agent.Position.Z = den.Position.Z;
                            }
                            else
                            {
                                agent.Position += step;
                            }
                        }
                    }

                    float reachSq = Vector3.DistanceSquared(agent.Position, den.Position);
                    if (reachSq <= evacuationController.EntryDistanceThresholdSquared)
                    {
                        if (evacuationController.TryEvacuate(den, agent.EntityId))
                        {
                            _internalStates[i] = RealizedBehaviorState.InShelter;
                            if (outStates.Length > i) outStates[i] = RealizedBehaviorState.InShelter;
                            _steerings[i].CancelPath();
                        }
                    }
                }
                continue;
            }

            // Tier 2 & Tier 3: Predator-prey evaluation among surrounding entities
            int agentRank = GetTrophicRank(agent.Trophic);
            float closestThreatDistSq = float.MaxValue;
            int threatIndex = -1;
            FearAggressionEvaluator.EvaluationResult bestThreatResult = default;

            float closestPreyDistSq = float.MaxValue;
            int preyIndex = -1;
            FearAggressionEvaluator.EvaluationResult bestPreyResult = default;

            for (int j = 0; j < count; j++)
            {
                if (i == j) continue;
                ref readonly var other = ref agents[j];
                if (!other.IsAlive) continue;

                float distSq = Vector3.DistanceSquared(agent.Position, other.Position);
                if (distSq > perceptionDistSq) continue;

                int otherRank = GetTrophicRank(other.Trophic);

                // Threat evaluation (higher trophic level predator)
                if (otherRank > agentRank)
                {
                    var threatInput = new FearAggressionEvaluator.EvaluationInput(
                        BaseFear: MathF.Max(0.5f, agent.Fear),
                        BaseAggression: MathF.Max(0.05f, agent.Aggression),
                        SelfMassKg: agent.MassKg,
                        OtherMassKg: other.MassKg,
                        SelfHealthRatio: 1.0f,
                        SelfCaloricSatisfaction: 1.0f - Math.Clamp(agent.Hunger, 0.0f, 1.0f),
                        TerritoryFamiliarity: 0.5f,
                        Provocation: 0.0f,
                        Personality: agent.Trophic == TrophicLevel.PrimaryConsumer
                            ? CreaturePersonality.SkittishPrey
                            : CreaturePersonality.Neutral
                    );

                    var result = FearAggressionEvaluator.Evaluate(threatInput, RelationshipType.Afraid);
                    if (result.DynamicFear > result.DynamicAggression && distSq < closestThreatDistSq)
                    {
                        closestThreatDistSq = distSq;
                        threatIndex = j;
                        bestThreatResult = result;
                    }
                }
                // Prey evaluation (lower trophic level creature targeted when Hunger > effectiveHuntingThreshold)
                else if (agentRank > otherRank && agent.Hunger > effectiveHuntingThreshold)
                {
                    var huntInput = new FearAggressionEvaluator.EvaluationInput(
                        BaseFear: MathF.Max(0.05f, agent.Fear),
                        BaseAggression: MathF.Max(0.6f, agent.Aggression),
                        SelfMassKg: agent.MassKg,
                        OtherMassKg: other.MassKg,
                        SelfHealthRatio: 1.0f,
                        SelfCaloricSatisfaction: 1.0f - Math.Clamp(agent.Hunger, 0.0f, 1.0f),
                        TerritoryFamiliarity: 0.5f,
                        Provocation: 0.0f,
                        Personality: agent.Trophic == TrophicLevel.ApexPredator
                            ? CreaturePersonality.PredatoryApex
                            : CreaturePersonality.Neutral
                    );

                    var result = FearAggressionEvaluator.Evaluate(huntInput, RelationshipType.Eats);
                    if (result.DynamicAggression >= result.DynamicFear && distSq < closestPreyDistSq)
                    {
                        closestPreyDistSq = distSq;
                        preyIndex = j;
                        bestPreyResult = result;
                    }
                }
            }

            // Tier 2: Fleeing when threatening predator is present
            if (threatIndex >= 0)
            {
                ref readonly var threat = ref agents[threatIndex];
                _internalTargets[i] = threat.EntityId;
                _internalStates[i] = RealizedBehaviorState.Fleeing;
                if (outStates.Length > i) outStates[i] = RealizedBehaviorState.Fleeing;

                agent.Fear = bestThreatResult.DynamicFear;
                agent.Aggression = bestThreatResult.DynamicAggression;

                bool steered = false;
                if (voxelVolume != null && pathfinder != null)
                {
                    if (!_steerings[i].HasActivePath || (tickIndex > 0 && tickIndex - _steerings[i].LastPathTick >= 30))
                    {
                        Vector3 away = agent.Position - threat.Position;
                        float awayLen = away.Length();
                        Vector3 escapeDest = awayLen > 0.001f
                            ? agent.Position + (away / awayLen) * 12.0f
                            : agent.Position + new Vector3(5.0f, 0, 0);
                        _steerings[i].RequestPath(pathfinder, voxelVolume, agent.Position, escapeDest, tickIndex);
                    }

                    Vector3 vel = _steerings[i].StepSteering(agent.Position, SpeedMetersPerSecond);
                    if (vel != Vector3.Zero)
                    {
                        agent.HeadingRadians = MathF.Atan2(vel.X, vel.Z);
                        if (vel.Y > 0.0f) vel.Y = 0.0f;
                        agent.Position += vel * dt;
                        steered = true;
                    }
                }

                if (!steered)
                {
                    Vector3 away = agent.Position - threat.Position;
                    away.Y = 0.0f;
                    float distSq = away.LengthSquared();
                    if (distSq > 0.0001f)
                    {
                        agent.HeadingRadians = MathF.Atan2(away.X, away.Z);
                        float invLen = 1.0f / MathF.Sqrt(distSq);
                        agent.Position += new Vector3(away.X * invLen, 0.0f, away.Z * invLen) * moveDist;
                    }
                }
            }
            // Tier 3: Hunting when predator is hungry and prey detected
            else if (preyIndex >= 0)
            {
                ref var prey = ref agents[preyIndex];
                _internalTargets[i] = prey.EntityId;
                _internalStates[i] = RealizedBehaviorState.Hunting;
                if (outStates.Length > i) outStates[i] = RealizedBehaviorState.Hunting;

                agent.Fear = bestPreyResult.DynamicFear;
                agent.Aggression = bestPreyResult.DynamicAggression;

                float catchDistSq = Vector3.DistanceSquared(agent.Position, prey.Position);
                if (catchDistSq <= 2.1f && prey.IsAlive)
                {
                    prey.IsAlive = false;
                    agent.Hunger = MathF.Max(0.0f, agent.Hunger - 0.65f);
                    _steerings[i].CancelPath();
                    continue;
                }

                bool steered = false;
                if (voxelVolume != null && pathfinder != null)
                {
                    if (!_steerings[i].HasActivePath || (tickIndex > 0 && tickIndex - _steerings[i].LastPathTick >= 20))
                    {
                        _steerings[i].RequestPath(pathfinder, voxelVolume, agent.Position, prey.Position, tickIndex);
                    }

                    Vector3 vel = _steerings[i].StepSteering(agent.Position, SpeedMetersPerSecond);
                    if (vel != Vector3.Zero)
                    {
                        agent.HeadingRadians = MathF.Atan2(vel.X, vel.Z);
                        if (vel.Y > 0.0f) vel.Y = 0.0f;
                        agent.Position += vel * dt;
                        steered = true;
                    }
                }

                if (!steered)
                {
                    Vector3 towards = prey.Position - agent.Position;
                    towards.Y = 0.0f;
                    float distSq = towards.LengthSquared();
                    if (distSq > 0.0001f)
                    {
                        agent.HeadingRadians = MathF.Atan2(towards.X, towards.Z);
                        if (distSq <= moveDist * moveDist)
                        {
                            agent.Position.X = prey.Position.X;
                            agent.Position.Z = prey.Position.Z;
                        }
                        else
                        {
                            float invLen = 1.0f / MathF.Sqrt(distSq);
                            agent.Position += new Vector3(towards.X * invLen, 0.0f, towards.Z * invLen) * moveDist;
                        }
                    }
                }
            }
            // Baseline: Idle
            else
            {
                _internalStates[i] = RealizedBehaviorState.Idle;
                if (outStates.Length > i) outStates[i] = RealizedBehaviorState.Idle;
                _steerings[i].CancelPath();
            }

        }

        // Tier 4: Discrete 60Hz gravitational grounding for every live agent, regardless of behavior branch
        // (agents fall when the ground is mined out from under them and can never float into the sky).
        if (voxelVolume != null)
        {
            for (int i = 0; i < count; i++)
            {
                ref var agent = ref agents[i];
                if (!agent.IsAlive) continue;
                Chimera.Core.Physics.AgentGravityGrounding.Step(voxelVolume, ref agent.Position, ref agent.VerticalVelocity);
            }
        }
    }
    public void StepMicroTick(
        Span<CreatureAgent> agents,
        in EnvironmentalHazardCycle hazardCycle,
        ShelterEvacuationController? evacuationController = null,
        Span<RealizedBehaviorState> outStates = default,
        ulong microTickIndex = 0,
        IVoxelVolume? voxelVolume = null,
        VoxelPathfinder? pathfinder = null)
        => StepSimulation(agents, hazardCycle, evacuationController, outStates, microTickIndex, voxelVolume, pathfinder);

    public void StepSimulationTick(
        Span<CreatureAgent> agents,
        in EnvironmentalHazardCycle hazardCycle,
        ShelterEvacuationController? evacuationController = null,
        Span<RealizedBehaviorState> outStates = default,
        ulong simulationTickIndex = 0,
        IVoxelVolume? voxelVolume = null,
        VoxelPathfinder? pathfinder = null)
        => StepSimulation(agents, hazardCycle, evacuationController, outStates, simulationTickIndex, voxelVolume, pathfinder);

    public void Step(
        Span<CreatureAgent> agents,
        in EnvironmentalHazardCycle hazardCycle,
        ShelterEvacuationController? evacuationController = null,
        Span<RealizedBehaviorState> outStates = default,
        IVoxelVolume? voxelVolume = null,
        VoxelPathfinder? pathfinder = null)
        => StepSimulation(agents, hazardCycle, evacuationController, outStates, 0, voxelVolume, pathfinder);
}
