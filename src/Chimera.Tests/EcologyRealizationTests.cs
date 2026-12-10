using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class EcologyRealizationTests
{
    [Fact]
    public void StarvingPredator_PrioritizesHuntingPrey()
    {
        var realizer = new EcologyRealizer();
        var cycle = new EnvironmentalHazardCycle(); // RainHazardPhase.Clear

        var agents = new CreatureAgent[2];

        // Starving apex predator (Hunger > 0.4)
        agents[0] = new CreatureAgent
        {
            EntityId = 1,
            Trophic = TrophicLevel.ApexPredator,
            Position = new Vector3(0, 0, 0),
            BodySizeSlider = 2.0f,
            BaseMassKg = 50.0f,
            Hunger = 0.85f,
            Fear = 0.0f,
            Aggression = 0.8f,
            IsAlive = true
        };

        // Primary consumer prey situated at (10, 0, 0)
        agents[1] = new CreatureAgent
        {
            EntityId = 2,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new Vector3(10, 0, 0),
            BodySizeSlider = 0.5f,
            BaseMassKg = 5.0f,
            Hunger = 0.1f,
            Fear = 0.2f,
            Aggression = 0.05f,
            IsAlive = true
        };

        Span<RealizedBehaviorState> states = stackalloc RealizedBehaviorState[2];
        realizer.StepSimulation(agents, cycle, null, states);

        // Predator must prioritize hunting
        Assert.Equal(RealizedBehaviorState.Hunting, states[0]);
        Assert.Equal(RealizedBehaviorState.Hunting, realizer.GetAgentState(1));
        Assert.Equal(2UL, realizer.GetAgentTarget(1));

        // Predator yaw heading points toward prey along +X axis (atan2(10, 0) = pi/2 approx 1.57 rad)
        Assert.True(agents[0].HeadingRadians > 1.5f && agents[0].HeadingRadians < 1.65f);
    }

    [Fact]
    public void SatiatedPredator_DoesNotHunt_RemainsIdle()
    {
        var realizer = new EcologyRealizer();
        var cycle = new EnvironmentalHazardCycle(); // RainHazardPhase.Clear

        var agents = new CreatureAgent[2];

        // Satiated apex predator (Hunger <= 0.4)
        agents[0] = new CreatureAgent
        {
            EntityId = 1,
            Trophic = TrophicLevel.ApexPredator,
            Position = new Vector3(0, 0, 0),
            BodySizeSlider = 2.0f,
            BaseMassKg = 50.0f,
            Hunger = 0.2f,
            IsAlive = true
        };

        // Primary consumer prey nearby
        agents[1] = new CreatureAgent
        {
            EntityId = 2,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new Vector3(10, 0, 0),
            BodySizeSlider = 0.5f,
            BaseMassKg = 5.0f,
            IsAlive = true
        };

        Span<RealizedBehaviorState> states = stackalloc RealizedBehaviorState[2];
        realizer.StepSimulation(agents, cycle, null, states);

        // Predator does not hunt because Hunger <= 0.4
        Assert.Equal(RealizedBehaviorState.Idle, states[0]);
        Assert.Equal(RealizedBehaviorState.Idle, realizer.GetAgentState(1));
    }

    [Fact]
    public void VulnerablePrey_PrioritizesFleeingPredator()
    {
        var realizer = new EcologyRealizer();
        var cycle = new EnvironmentalHazardCycle(); // RainHazardPhase.Clear

        var agents = new CreatureAgent[2];

        // Apex predator at origin
        agents[0] = new CreatureAgent
        {
            EntityId = 1,
            Trophic = TrophicLevel.ApexPredator,
            Position = new Vector3(0, 0, 0),
            BodySizeSlider = 2.5f,
            BaseMassKg = 70.0f,
            Hunger = 0.2f,
            IsAlive = true
        };

        // Vulnerable prey at (5, 0, 0) with elevated fear
        agents[1] = new CreatureAgent
        {
            EntityId = 2,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new Vector3(5, 0, 0),
            BodySizeSlider = 0.4f,
            BaseMassKg = 3.0f,
            Fear = 0.85f,
            Aggression = 0.05f,
            IsAlive = true
        };

        Span<RealizedBehaviorState> states = stackalloc RealizedBehaviorState[2];
        realizer.StepSimulation(agents, cycle, null, states);

        // Prey must prioritize fleeing the predator
        Assert.Equal(RealizedBehaviorState.Fleeing, states[1]);
        Assert.Equal(RealizedBehaviorState.Fleeing, realizer.GetAgentState(2));
        Assert.Equal(1UL, realizer.GetAgentTarget(2));

        // Prey heading points away from predator along +X axis (atan2(5, 0) = pi/2 approx 1.57 rad)
        Assert.True(agents[1].HeadingRadians > 1.5f && agents[1].HeadingRadians < 1.65f);
    }

    [Fact]
    public void HazardWarning_ShiftsAllCreatureStatesToShelterSeeking()
    {
        var realizer = new EcologyRealizer();
        var controller = new ShelterEvacuationController();
        var den = new ShelterDen("DEN_ALPHA", "ROOM_01", new Vector3(50, 0, 50), maxCapacity: 10);
        controller.RegisterDen(den);

        var cycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 400);

        // Advance to PrecycleTremor warning phase (T - 120s = 280s)
        for (ulong s = 1; s <= 285; s++)
        {
            cycle.StepSimulationTick(s);
        }
        Assert.Equal(RainHazardPhase.PrecycleTremor, cycle.CurrentPhase);
        Assert.True(cycle.TremorIntensity > 0.0f);

        var agents = new CreatureAgent[3];

        // Starving apex predator
        agents[0] = new CreatureAgent
        {
            EntityId = 1,
            Trophic = TrophicLevel.ApexPredator,
            Position = new Vector3(0, 0, 0),
            Hunger = 0.95f,
            IsAlive = true
        };

        // Prey
        agents[1] = new CreatureAgent
        {
            EntityId = 2,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new Vector3(5, 0, 0),
            Hunger = 0.2f,
            IsAlive = true
        };

        // Secondary consumer
        agents[2] = new CreatureAgent
        {
            EntityId = 3,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new Vector3(15, 0, 0),
            Hunger = 0.6f,
            IsAlive = true
        };

        Span<RealizedBehaviorState> states = stackalloc RealizedBehaviorState[3];
        realizer.StepSimulation(agents, cycle, controller, states);

        // Warning tremor MUST shift all creature states to ShelterSeeking, overriding hunger and aggression
        Assert.Equal(RealizedBehaviorState.ShelterSeeking, states[0]);
        Assert.Equal(RealizedBehaviorState.ShelterSeeking, states[1]);
        Assert.Equal(RealizedBehaviorState.ShelterSeeking, states[2]);

        Assert.Equal(RealizedBehaviorState.ShelterSeeking, realizer.GetAgentState(1));
        Assert.Equal(RealizedBehaviorState.ShelterSeeking, realizer.GetAgentState(2));
        Assert.Equal(RealizedBehaviorState.ShelterSeeking, realizer.GetAgentState(3));
    }

    [Fact]
    public void WaterAccumulation_FloodDrizzle_ShiftsToShelterSeeking()
    {
        var realizer = new EcologyRealizer();
        var cycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 400);

        // Advance past cycle duration into WaterAccumulation (T = 405s)
        for (ulong s = 1; s <= 405; s++)
        {
            cycle.StepSimulationTick(s);
        }
        Assert.Equal(RainHazardPhase.WaterAccumulation, cycle.CurrentPhase);

        var agents = new CreatureAgent[1];
        agents[0] = new CreatureAgent
        {
            EntityId = 10,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new Vector3(10, 0, 10),
            Hunger = 0.8f,
            IsAlive = true
        };

        Span<RealizedBehaviorState> states = stackalloc RealizedBehaviorState[1];
        realizer.StepSimulation(agents, cycle, null, states);

        Assert.Equal(RealizedBehaviorState.ShelterSeeking, states[0]);
    }

    [Fact]
    public void ShelterLockdown_SealsDen_OccupantsShieldedFromLethalCrushingRain()
    {
        var controller = new ShelterEvacuationController();
        var den = new ShelterDen("DEN_SAFE", "ROOM_SHELTER", new Vector3(0, 0, 0), maxCapacity: 2);
        controller.RegisterDen(den);

        var cycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 400);

        var agents = new CreatureAgent[2];

        // Creature 1 at den position
        agents[0] = new CreatureAgent
        {
            EntityId = 101,
            Position = new Vector3(0, 0, 0),
            IsAlive = true
        };

        // Creature 2 outside far from den
        agents[1] = new CreatureAgent
        {
            EntityId = 102,
            Position = new Vector3(100, 0, 100),
            IsAlive = true
        };

        // Creature 1 enters den
        bool entered = controller.TryEvacuate(den, 101UL);
        Assert.True(entered);
        Assert.True(controller.IsCreatureInShelter(101UL));
        Assert.False(controller.IsCreatureInShelter(102UL));

        // Advance hazard cycle to LethalDownpour (400 + 30 = 430s)
        for (ulong s = 1; s <= 440; s++)
        {
            cycle.StepSimulationTick(s);
        }
        Assert.Equal(RainHazardPhase.LethalDownpour, cycle.CurrentPhase);
        Assert.True(cycle.SheltersLocked);
        Assert.True(cycle.KineticCrushForceNewtons >= 15000.0f);

        // Execute evacuation and damage resolution
        controller.EvaluateEvacuation(agents, cycle);

        // Dens must be automatically locked down
        Assert.True(den.IsSealed);
        Assert.True(controller.IsCreatureShielded(101UL));
        Assert.False(controller.IsCreatureShielded(102UL));

        // Occupant in sealed den suffered 0 crush force and survived
        Assert.Equal(0.0f, controller.CalculateExposureCrushForce(101UL, cycle));
        Assert.True(agents[0].IsAlive);

        // Creature outside suffered lethal crushing force (>15,000 N) and perished
        Assert.True(controller.CalculateExposureCrushForce(102UL, cycle) >= 15000.0f);
        Assert.False(agents[1].IsAlive);
    }

    [Fact]
    public void ShelterDen_CapacityLimit_PreventsOverfilling()
    {
        var controller = new ShelterEvacuationController();
        var den = new ShelterDen("DEN_SOLO", "ROOM_01", new Vector3(0, 0, 0), maxCapacity: 1);
        controller.RegisterDen(den);

        Assert.True(controller.TryEvacuate(den, 1001UL));
        Assert.False(controller.TryEvacuate(den, 1002UL));
        Assert.True(den.IsFull);
        Assert.Single(den.Occupants);
    }

    [Fact]
    public void SteadyStateTick_ZeroHeapAllocation()
    {
        var realizer = new EcologyRealizer();
        var controller = new ShelterEvacuationController();
        var den = new ShelterDen("DEN_BENCH", "ROOM_01", new Vector3(100, 0, 100), maxCapacity: 4);
        controller.RegisterDen(den);

        var cycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 600);

        var agents = new CreatureAgent[4];
        agents[0] = new CreatureAgent
        {
            EntityId = 1,
            Trophic = TrophicLevel.ApexPredator,
            Position = new Vector3(0, 0, 0),
            BodySizeSlider = 2.0f,
            BaseMassKg = 50.0f,
            Hunger = 0.8f,
            IsAlive = true
        };
        agents[1] = new CreatureAgent
        {
            EntityId = 2,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new Vector3(10, 0, 10),
            BodySizeSlider = 0.5f,
            BaseMassKg = 5.0f,
            Fear = 0.8f,
            IsAlive = true
        };
        agents[2] = new CreatureAgent
        {
            EntityId = 3,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new Vector3(20, 0, 20),
            Hunger = 0.2f,
            IsAlive = true
        };
        agents[3] = new CreatureAgent
        {
            EntityId = 4,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new Vector3(30, 0, 30),
            IsAlive = true
        };

        Span<RealizedBehaviorState> stateBuffer = stackalloc RealizedBehaviorState[4];

        // Warm up JIT and internal buffers
        for (int i = 0; i < 30; i++)
        {
            realizer.StepSimulation(agents, cycle, controller, stateBuffer);
        }

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            realizer.StepSimulation(agents, cycle, controller, stateBuffer);
        }

        long allocatedAfter = GC.GetAllocatedBytesForCurrentThread();

        // Must allocate ZERO bytes on managed heap during steady-state discrete ticks
        Assert.Equal(0L, allocatedAfter - allocatedBefore);
    }

    [Fact]
    public void SteadyStateTick_InternalBuffers_ZeroHeapAllocation()
    {
        var realizer = new EcologyRealizer();
        var controller = new ShelterEvacuationController();
        var den = new ShelterDen("DEN_BENCH_2", "ROOM_02", new Vector3(25, 0, 25), maxCapacity: 4);
        controller.RegisterDen(den);

        var cycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 600);

        var agents = new CreatureAgent[4];
        agents[0] = new CreatureAgent { EntityId = 1, Trophic = TrophicLevel.ApexPredator, Position = new Vector3(0, 0, 0), Hunger = 0.8f, IsAlive = true };
        agents[1] = new CreatureAgent { EntityId = 2, Trophic = TrophicLevel.PrimaryConsumer, Position = new Vector3(10, 0, 10), Fear = 0.8f, IsAlive = true };
        agents[2] = new CreatureAgent { EntityId = 3, Trophic = TrophicLevel.SecondaryConsumer, Position = new Vector3(20, 0, 20), Hunger = 0.2f, IsAlive = true };
        agents[3] = new CreatureAgent { EntityId = 4, Trophic = TrophicLevel.PrimaryConsumer, Position = new Vector3(30, 0, 30), IsAlive = true };

        // Warm up JIT and internal buffers
        for (int i = 0; i < 30; i++)
        {
            realizer.StepSimulation(agents, cycle, controller);
        }

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            realizer.StepSimulation(agents, cycle, controller);
        }

        long allocatedAfter = GC.GetAllocatedBytesForCurrentThread();

        // Must allocate ZERO bytes with internal buffers
        Assert.Equal(0L, allocatedAfter - allocatedBefore);
    }

    [Fact]
    public void TryExit_EvacuatedCreatureExitsDenSuccessfully()
    {
        var controller = new ShelterEvacuationController();
        var den = new ShelterDen("DEN_EXIT_TEST", "ROOM_01", new Vector3(0, 0, 0), maxCapacity: 2);
        controller.RegisterDen(den);

        ulong entityId = 42;
        Assert.True(controller.TryEvacuate(den, entityId));
        Assert.True(controller.IsCreatureInShelter(entityId));

        // Den is open, creature should exit cleanly
        Assert.True(controller.TryExit(entityId));
        Assert.False(controller.IsCreatureInShelter(entityId));
        Assert.Empty(den.Occupants);

        // Den in lockdown cannot be exited
        Assert.True(controller.TryEvacuate(den, entityId));
        den.Lockdown();
        Assert.False(controller.TryExit(entityId));
        Assert.True(controller.IsCreatureInShelter(entityId));
    }

    [Fact]
    public void DeadAgents_PreserveDeadStateWithoutMoving()
    {
        var realizer = new EcologyRealizer();
        var cycle = new EnvironmentalHazardCycle();
        var agents = new CreatureAgent[2];

        agents[0] = new CreatureAgent
        {
            EntityId = 1,
            Trophic = TrophicLevel.ApexPredator,
            Position = new Vector3(0, 0, 0),
            IsAlive = false // Dead
        };
        agents[1] = new CreatureAgent
        {
            EntityId = 2,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new Vector3(10, 0, 0),
            IsAlive = true
        };

        Span<RealizedBehaviorState> states = stackalloc RealizedBehaviorState[2];
        realizer.StepSimulation(agents, cycle, outStates: states);

        Assert.Equal(RealizedBehaviorState.Dead, states[0]);
        Assert.Equal(new Vector3(0, 0, 0), agents[0].Position);
    }

    [Fact]
    public void ACreatureAtItsOwnNaturalDen_SurvivesTheLethalDownpour_AndLosesTheShieldWhenItLeaves()
    {
        // Before: the Red Lizard rested at a natural rock den 3.6 m from the shelter den and the downpour killed it.
        var controller = new ShelterEvacuationController();
        controller.RegisterDen(new ShelterDen("SHELTER", "ROOM_01", new Vector3(0, 0, 0), maxCapacity: 4));
        var cycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 400);
        for (int s = 0; s < 435; s++) cycle.StepSimulationTick((ulong)s);
        Assert.Equal(RainHazardPhase.LethalDownpour, cycle.CurrentPhase);

        var agents = new CreatureAgent[2];
        agents[0] = new CreatureAgent { EntityId = 101, Position = new Vector3(0.5f, 0, 3.6f), IsAlive = true }; // at its natural den
        agents[1] = new CreatureAgent { EntityId = 102, Position = new Vector3(20, 0, 0), IsAlive = true };     // in the open
        controller.SetShieldedAtOwnDen(101, atDen: true);
        controller.EvaluateEvacuation(agents, cycle);
        Assert.True(agents[0].IsAlive, "A creature at its own den must survive the downpour.");
        Assert.False(agents[1].IsAlive);

        controller.SetShieldedAtOwnDen(101, atDen: false);
        Assert.False(controller.IsCreatureShielded(101UL));
        controller.EvaluateEvacuation(agents, cycle);
        Assert.False(agents[0].IsAlive, "After it leaves the den, the shield ends.");
    }

    [Fact]
    public void CapacitySaturatedDens_UnshelteredCreaturesDieInLethalDownpour()
    {
        var realizer = new EcologyRealizer();
        var controller = new ShelterEvacuationController();
        // Single capacity den
        var den = new ShelterDen("TINY_SHELTER", "ROOM_01", new Vector3(0, 0, 0), maxCapacity: 1);
        controller.RegisterDen(den);

        var cycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 400);
        // Advance cycle past flood onset (400 + 30 = 430s) to trigger LethalDownpour
        for (int s = 0; s < 435; s++)
        {
            cycle.StepSimulationTick((ulong)s);
        }
        Assert.Equal(RainHazardPhase.LethalDownpour, cycle.CurrentPhase);

        var agents = new CreatureAgent[2];
        // Agent 1 already inside before lockdown
        agents[0] = new CreatureAgent { EntityId = 1, Position = new Vector3(0, 0, 0), IsAlive = true };
        controller.TryEvacuate(den, 1UL);

        // Agent 2 stuck outside because den is full and locked
        agents[1] = new CreatureAgent { EntityId = 2, Position = new Vector3(1, 0, 0), IsAlive = true };

        controller.EvaluateEvacuation(agents, cycle);

        // Agent 1 sheltered survives
        Assert.True(agents[0].IsAlive);
        // Agent 2 unshielded outside perishes
        Assert.False(agents[1].IsAlive);
    }

    [Fact]
    public void EcologyRealizer_WithVoxelPathfinder_NavigatesAroundObstacleToHuntPrey()
    {
        var world = new VoxelWorld();
        // Flat floor at y = -1 from x=-5..15, z=-10..10
        for (int x = -5; x <= 15; x++)
        {
            for (int z = -10; z <= 10; z++)
            {
                world.SetVoxel(x, -1, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        // Blocking wall at x = 4 from z = -2 to z = 2, height y = 0..1
        for (int z = -2; z <= 2; z++)
        {
            world.SetVoxel(4, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(4, 1, z, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        var pathfinder = new VoxelPathfinder();
        var realizer = new EcologyRealizer();
        var cycle = new EnvironmentalHazardCycle();

        var agents = new CreatureAgent[2];
        // Predator at (0, 0, 0)
        agents[0] = new CreatureAgent
        {
            EntityId = 1,
            Trophic = TrophicLevel.ApexPredator,
            Position = new Vector3(0, 0, 0),
            BodySizeSlider = 1.5f,
            BaseMassKg = 60.0f,
            Hunger = 0.9f,
            Aggression = 0.9f,
            IsAlive = true
        };

        // Prey at (8, 0, 0) behind the wall
        agents[1] = new CreatureAgent
        {
            EntityId = 2,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new Vector3(8, 0, 0),
            BodySizeSlider = 0.5f,
            BaseMassKg = 8.0f,
            Hunger = 0.1f,
            Fear = 0.0f,
            IsAlive = true
        };

        Span<RealizedBehaviorState> states = stackalloc RealizedBehaviorState[2];

        // Step 60 ticks (1 second) with pathfinder
        for (ulong tick = 1; tick <= 60; tick++)
        {
            realizer.StepSimulation(agents, cycle, null, states, tick, world, pathfinder);
        }

        // Predator must have engaged in hunting and navigated around the wall (Z deviated from 0 or advanced towards prey)
        Assert.Equal(RealizedBehaviorState.Hunting, states[0]);
        Assert.True(agents[0].Position.X > 0.5f, $"Predator should advance forward: pos={agents[0].Position}");
        Assert.True(MathF.Abs(agents[0].Position.Z) > 0.2f || agents[0].Position.X > 4.5f,
            $"Predator should navigate around obstacle: pos={agents[0].Position}");
    }

    [Fact]
    public void EcologyRealizer_WithVoxelPathfinder_AscendsStairsDuringShelterEvacuation()
    {
        var world = new VoxelWorld();
        // Lower ground at y = -1 for x=0..2
        for (int x = 0; x <= 2; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                world.SetVoxel(x, -1, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        // Step up at x = 3 (foot block y = 0, standing level y = 1)
        for (int z = -2; z <= 2; z++)
        {
            world.SetVoxel(3, -1, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            world.SetVoxel(3, 0, z, Voxel.CreateSolid(MaterialId.RockLimestone));
        }

        // Elevated plateau at x = 4..8 (foot block y = 1, standing level y = 2)
        for (int x = 4; x <= 8; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                world.SetVoxel(x, -1, z, Voxel.CreateSolid(MaterialId.RockLimestone));
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockLimestone));
                world.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        var pathfinder = new VoxelPathfinder();
        var realizer = new EcologyRealizer();
        var controller = new ShelterEvacuationController();

        // Shelter den on elevated plateau at (6, 2, 0)
        var elevatedDen = new ShelterDen("DEN_ELEVATED", "ROOM_01", new Vector3(6, 2, 0), maxCapacity: 2);
        controller.RegisterDen(elevatedDen);

        var cycle = new EnvironmentalHazardCycle();
        // Advance into PrecycleTremor
        for (int s = 0; s < 580; s++)
        {
            cycle.StepSimulationTick((ulong)s);
        }
        Assert.Equal(RainHazardPhase.PrecycleTremor, cycle.CurrentPhase);

        var agents = new CreatureAgent[1];
        agents[0] = new CreatureAgent
        {
            EntityId = 101,
            Position = new Vector3(0, 0, 0),
            Trophic = TrophicLevel.PrimaryConsumer,
            IsAlive = true
        };

        Span<RealizedBehaviorState> states = stackalloc RealizedBehaviorState[1];

        // Step 120 ticks
        for (ulong tick = 1; tick <= 120; tick++)
        {
            realizer.StepSimulation(agents, cycle, controller, states, tick, world, pathfinder);
        }

        // Creature reached the elevated den and successfully entered shelter
        Assert.True(states[0] == RealizedBehaviorState.InShelter || states[0] == RealizedBehaviorState.ShelterSeeking);
        Assert.True(controller.IsCreatureInShelter(101UL), "Creature should have successfully reached and entered the elevated den");
        Assert.True(agents[0].Position.X > 1.0f, $"Creature should advance along path: pos={agents[0].Position}");
        Assert.True(agents[0].Position.Y > 0.2f, $"Creature should ascend up staircase: pos={agents[0].Position}");
    }
}
