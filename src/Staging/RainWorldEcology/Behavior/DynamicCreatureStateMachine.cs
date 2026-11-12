using System;
using System.Numerics;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Staging.RainWorldEcology.Hazards;
using Chimera.Staging.RainWorldEcology.Memory;
using Chimera.Staging.RainWorldEcology.Shelter;
using Chimera.Staging.RainWorldEcology.Territory;

namespace Chimera.Staging.RainWorldEcology.Behavior;

/// <summary>
/// High-performance 60Hz realized creature dynamic state machine.
/// Couples unmanaged memory vectors, territorial scent deposition, zero-allocation 3D voxel pathfinding,
/// and catastrophic diluvian rain hazard evacuation with zero steady-state heap allocations.
/// </summary>
public sealed class DynamicCreatureStateMachine
{
    public ulong EntityId { get; }
    public byte SpeciesId { get; }
    public float MassKg { get; set; }
    public float HealthRatio { get; set; } = 1.0f;
    public float HungerRatio { get; set; } = 0.5f;
    public float MoveSpeed { get; set; } = 4.0f;

    public Vector3 Position { get; set; }
    public Vector3 Velocity { get; set; }
    public RealizedBehaviorState State { get; private set; } = RealizedBehaviorState.Idle;
    public ulong TargetEntityId { get; private set; }

    /// <summary>
    /// Gets or sets whether this species naturally uses subterranean burrows/dens (e.g. Foxes, Badgers, Rabbits).
    /// Under the user's Anti-Den Mandate, only genuine burrowing species seek burrows; all other wildlife
    /// (lizards, vultures, deer, scavengers, apex predators) exclusively use dynamic landscape fleeing.
    /// </summary>
    public bool IsBurrowingSpecies { get; set; } = false;

    /// <summary>
    /// Gets or sets whether this species has wall-climbing adhesion (e.g. Lizards, Dropbugs, Spiders).
    /// Allows scaling 90-degree vertical cliff faces and rock spires.
    /// </summary>
    public bool CanClimbWalls { get; set; } = false;

    /// <summary>
    /// Inverted U-bend diving bell burrow state for burrowing species (Badgers, Foxes, Troglodytes).
    /// </summary>
    public InvertedUBendBurrow ActiveBurrow = InvertedUBendBurrow.None;

    public UnmanagedCreatureMemory Memory;
    public ZeroAllocPathfinderSteering Steering { get; } = new();

    private ulong _lastPathCalculationTick;
    private ulong _lastScentDepositTick;

    public DynamicCreatureStateMachine(ulong entityId, byte speciesId, float massKg, Vector3 startingPosition)
    {
        EntityId = entityId;
        SpeciesId = speciesId;
        MassKg = MathF.Max(0.1f, massKg);
        Position = startingPosition;
        Memory = default;
    }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick simulation step.
    /// Zero heap allocations in steady-state execution.
    /// </summary>
    public unsafe void StepMicroTick(
        ulong microTickIndex,
        DiluvianRainHazardEngine hazardEngine,
        ShelterDenRefugeController shelterController,
        UnmanagedRelationshipMatrix relationshipMatrix,
        TerritoryGrid territoryGrid,
        IVoxelVolume voxelVolume,
        VoxelPathfinder pathfinder,
        ReadOnlySpan<DynamicCreatureStateMachine> nearbyEntities)
    {
        if (HealthRatio <= 0.0f)
        {
            State = RealizedBehaviorState.Dead;
            Velocity = Vector3.Zero;
            return;
        }

        // 1. Memory decay over discrete time (every 60 ticks = 1 second)
        if (microTickIndex % 60 == 0)
        {
            Memory.DecayMemory(microTickIndex, 0.02f);
            HungerRatio = MathF.Min(1.0f, HungerRatio + 0.001f);
        }

        // 2. Environmental Hazard Check (Diluvian Rain)
        bool isHazardEmergency = hazardEngine.CurrentPhase != Chimera.Core.Ecology.Cycle.RainHazardPhase.Clear;
        if (isHazardEmergency)
        {
            // Emergency evacuation to nearest shelter den
            if (State != RealizedBehaviorState.InShelter)
            {
                State = RealizedBehaviorState.ShelterSeeking;
                EvaluateShelterPathing(microTickIndex, shelterController, voxelVolume, pathfinder);
            }
        }
        else if (State == RealizedBehaviorState.ShelterSeeking || State == RealizedBehaviorState.InShelter)
        {
            // Return to Idle when hazard clears
            State = RealizedBehaviorState.Idle;
            TargetEntityId = 0;
            Steering.CancelPath();
        }

        // 3. Entity evaluation (if not fleeing from hazard or locked in shelter)
        if (State != RealizedBehaviorState.ShelterSeeking && State != RealizedBehaviorState.InShelter)
        {
            EvaluateSurroundings(microTickIndex, relationshipMatrix, voxelVolume, pathfinder, nearbyEntities);
        }

        // 4. Step 3D pathfinder steering
        if (Steering.HasActivePath)
        {
            Velocity = Steering.StepSteering(Position, MoveSpeed);
            Position += Velocity * (1.0f / 60.0f);
        }
        else
        {
            Velocity = Vector3.Zero;
        }

        // 5. Territory marking (Apex/Secondary consumers mark every 180 ticks = 3 seconds)
        if (SpeciesId >= 2 && microTickIndex - _lastScentDepositTick >= 180)
        {
            _lastScentDepositTick = microTickIndex;
            int bx = (int)MathF.Floor(Position.X);
            int by = (int)MathF.Floor(Position.Y);
            int bz = (int)MathF.Floor(Position.Z);
            territoryGrid.DepositScent(bx, by, bz, EntityId, 0.25f, microTickIndex);
        }

        // 6. Shelter entry check
        if (State == RealizedBehaviorState.ShelterSeeking)
        {
            if (shelterController.TryAdmitCreature(EntityId, Position, maxAdmitDistance: 2.0f))
            {
                State = RealizedBehaviorState.InShelter;
                Steering.CancelPath();
                Velocity = Vector3.Zero;
            }
        }
    }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick simulation step with authentic emergent natural disaster sensing.
    /// In accordance with the Anti-Den Mandate:
    /// - Non-burrowing wildlife (IsBurrowingSpecies = false) dynamically sense fluid pressure (+Y ascent to high ground)
    ///   and seismic tremors (evacuation from cantilever overhangs to open sky) without artificial den lock-in.
    /// - Burrowing species (IsBurrowingSpecies = true) may seek natural burrows during non-flood hazards if available.
    /// Zero steady-state heap allocations.
    /// </summary>
    public unsafe void StepMicroTickWithDisasters(
        ulong microTickIndex,
        NaturalDisasterEngine disasterEngine,
        ShelterDenRefugeController? burrowController,
        UnmanagedRelationshipMatrix relationshipMatrix,
        TerritoryGrid territoryGrid,
        IVoxelVolume voxelVolume,
        VoxelPathfinder pathfinder,
        ReadOnlySpan<DynamicCreatureStateMachine> nearbyEntities)
    {
        if (HealthRatio <= 0.0f)
        {
            State = RealizedBehaviorState.Dead;
            Velocity = Vector3.Zero;
            return;
        }

        // 1. Memory decay over discrete time (every 60 ticks = 1 second)
        if (microTickIndex % 60 == 0)
        {
            Memory.DecayMemory(microTickIndex, 0.02f);
            HungerRatio = MathF.Min(1.0f, HungerRatio + 0.001f);
        }

        // 2. Dynamic Environmental Hazard Evaluation (Anti-Den Mandate)
        bool hasActiveHazard = disasterEngine != null && disasterEngine.IsActive;
        if (hasActiveHazard)
        {
            bool inAirPocket = IsBurrowingSpecies &&
                               ActiveBurrow.Phase == UBendBurrowPhase.OccupyingAirPocket &&
                               (voxelVolume is VoxelWorld vw) &&
                               ActiveBurrow.EvaluateAirPocketSafety(vw, disasterEngine!.FloodWaterLevelY);

            var sensorState = CreatureHazardSensor.EvaluateHazard(
                Position,
                disasterEngine!,
                voxelVolume,
                CanClimbWalls,
                canBurrow: IsBurrowingSpecies,
                isInAirPocket: inAirPocket);

            if (IsBurrowingSpecies && !inAirPocket && voxelVolume is VoxelWorld vWorld)
            {
                if (ActiveBurrow.Phase == UBendBurrowPhase.Unexcavated)
                {
                    ActiveBurrow = InvertedUBendBurrow.CreatePlan(Position, new Vector3(1, 0, 0));
                }
                var burrow = ActiveBurrow;
                burrow.StepExcavation(vWorld);
                ActiveBurrow = burrow;
                if (ActiveBurrow.Phase == UBendBurrowPhase.OccupyingAirPocket)
                {
                    Position = ActiveBurrow.AirPocketDomePos;
                    Velocity = Vector3.Zero;
                    State = RealizedBehaviorState.Idle;
                    return;
                }

                // While actively excavating subterranean burrow, creature works at dig site
                Velocity = Vector3.Zero;
                State = RealizedBehaviorState.ShelterSeeking;
                return;
            }

            if (!sensorState.IsInSafeZone && sensorState.HazardUrgency > 0.05f)
            {
                // Active evacuation flight
                var vel = Velocity;
                var state = State;
                AntiDenDisasterBehavior.StepEvacuationKinematics(in sensorState, ref vel, ref state, MoveSpeed);
                Velocity = vel;
                State = state;
                Steering.CancelPath();
            }
            else if (State == RealizedBehaviorState.ShelterSeeking && sensorState.IsInSafeZone)
            {
                // Successfully reached high ground or safe air pocket
                State = RealizedBehaviorState.Idle;
            }
        }
        else if (State == RealizedBehaviorState.ShelterSeeking)
        {
            State = RealizedBehaviorState.Idle;
        }

        // 3. Entity evaluation (if not currently in emergency evacuation flight)
        if (State != RealizedBehaviorState.ShelterSeeking)
        {
            EvaluateSurroundings(microTickIndex, relationshipMatrix, voxelVolume, pathfinder, nearbyEntities);
        }

        // 4. Locomotion integration
        if (State == RealizedBehaviorState.ShelterSeeking)
        {
            // Direct kinematics integration during evacuation sprint
            Position += Velocity * (1.0f / 60.0f);
        }
        else if (Steering.HasActivePath)
        {
            Velocity = Steering.StepSteering(Position, MoveSpeed);
            Position += Velocity * (1.0f / 60.0f);
        }
        else
        {
            Velocity = Vector3.Zero;
        }

        // 5. Territory marking
        if (SpeciesId >= 2 && microTickIndex - _lastScentDepositTick >= 180)
        {
            _lastScentDepositTick = microTickIndex;
            int bx = (int)MathF.Floor(Position.X);
            int by = (int)MathF.Floor(Position.Y);
            int bz = (int)MathF.Floor(Position.Z);
            territoryGrid.DepositScent(bx, by, bz, EntityId, 0.25f, microTickIndex);
        }
    }

    private void EvaluateShelterPathing(
        ulong currentTick,
        ShelterDenRefugeController shelterController,
        IVoxelVolume volume,
        VoxelPathfinder pathfinder)
    {
        // Repath every 60 ticks if path lost or not yet acquired
        if (!Steering.HasActivePath || (currentTick - _lastPathCalculationTick >= 60))
        {
            _lastPathCalculationTick = currentTick;

            ShelterDenRefugeController.StagedShelterDen? targetDen = null;
            float bestDistSq = float.MaxValue;

            foreach (var den in shelterController.Dens.Values)
            {
                if (den.IsFull || den.IsSealed) continue;

                float distSq = Vector3.DistanceSquared(Position, den.Position);
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    targetDen = den;
                }
            }

            if (targetDen != null)
            {
                Steering.RequestPath(pathfinder, volume, Position, targetDen.Position, currentTick);
            }
        }
    }

    private unsafe void EvaluateSurroundings(
        ulong currentTick,
        UnmanagedRelationshipMatrix relationshipMatrix,
        IVoxelVolume volume,
        VoxelPathfinder pathfinder,
        ReadOnlySpan<DynamicCreatureStateMachine> nearbyEntities)
    {
        DynamicCreatureStateMachine? highestThreat = null;
        float maxFear = 0.0f;
        DynamicCreatureStateMachine? bestPrey = null;
        float maxAggression = 0.0f;

        for (int i = 0; i < nearbyEntities.Length; i++)
        {
            ref readonly var other = ref nearbyEntities[i];
            if (other.EntityId == EntityId || other.HealthRatio <= 0.0f) continue;

            float distSq = Vector3.DistanceSquared(Position, other.Position);
            if (distSq > 30.0f * 30.0f) continue; // Perception range = 30m

            relationshipMatrix.EvaluateDynamicResponse(
                SpeciesId,
                other.SpeciesId,
                other.EntityId,
                MassKg,
                other.MassKg,
                HealthRatio,
                HungerRatio,
                in Memory,
                out float aggScore,
                out float fearScore,
                out RelationshipType intent);

            if (intent == RelationshipType.Afraid && fearScore > maxFear)
            {
                maxFear = fearScore;
                highestThreat = other;
            }
            else if ((intent == RelationshipType.Eats || intent == RelationshipType.Attacks) && aggScore > maxAggression)
            {
                maxAggression = aggScore;
                bestPrey = other;
            }
        }

        if (highestThreat != null && maxFear > 0.5f)
        {
            State = RealizedBehaviorState.Fleeing;
            TargetEntityId = highestThreat.EntityId;

            // Flee direction
            Vector3 awayDir = Vector3.Normalize(Position - highestThreat.Position);
            if (!float.IsNaN(awayDir.X))
            {
                Vector3 fleeTarget = Position + awayDir * 10.0f;
                if (!Steering.HasActivePath || currentTick - _lastPathCalculationTick >= 40)
                {
                    _lastPathCalculationTick = currentTick;
                    Steering.RequestPath(pathfinder, volume, Position, fleeTarget, currentTick);
                }
            }
        }
        else if (bestPrey != null && maxAggression > 0.6f && HungerRatio > 0.3f)
        {
            State = RealizedBehaviorState.Hunting;
            TargetEntityId = bestPrey.EntityId;

            if (!Steering.HasActivePath || currentTick - _lastPathCalculationTick >= 30)
            {
                _lastPathCalculationTick = currentTick;
                Steering.RequestPath(pathfinder, volume, Position, bestPrey.Position, currentTick);
            }
        }
        else
        {
            State = RealizedBehaviorState.Idle;
            TargetEntityId = 0;
        }
    }
}
