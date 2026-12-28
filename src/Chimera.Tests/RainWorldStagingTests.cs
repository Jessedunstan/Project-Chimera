using System;
using System.Numerics;
using Chimera.Core.Ecology.Appearance;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Combat;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Hazards;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Ecology.Memory;
using Chimera.Core.Ecology.Perception;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Ecology.Sliders;
using Chimera.Core.Ecology.Territory;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class RainWorldStagingTests
{
    [Fact]
    public void UnmanagedCreatureMemory_RecordsInteractionsAndDecays()
    {
        var memory = new UnmanagedCreatureMemory();
        Assert.Equal(0, memory.TrackedCount);

        // Record interaction with entity 101
        memory.RecordInteraction(101UL, 0.6f, 0.2f, currentTick: 0);
        Assert.Equal(1, memory.TrackedCount);
        Assert.InRange(memory.GetFear(101UL), 0.59f, 0.61f);
        Assert.InRange(memory.GetAggression(101UL), 0.19f, 0.21f);

        // Further interaction updates existing slot
        memory.RecordInteraction(101UL, 0.2f, 0.3f, currentTick: 60);
        Assert.Equal(1, memory.TrackedCount);
        Assert.InRange(memory.GetFear(101UL), 0.79f, 0.81f);
        Assert.InRange(memory.GetAggression(101UL), 0.49f, 0.51f);

        // Decay memory over 120 seconds (7200 ticks)
        memory.DecayMemory(currentTick: 7200, decayRatePerSecond: 0.05f);
        Assert.True(memory.GetFear(101UL) < 0.1f);
    }

    [Fact]
    public void UnmanagedCreatureMemory_ReplacesOldestWhenExceedingCapacity()
    {
        var memory = new UnmanagedCreatureMemory();

        // Fill all 16 slots
        for (ulong i = 1; i <= 16; i++)
        {
            memory.RecordInteraction(i, 0.5f, 0.5f, currentTick: i * 10);
        }
        Assert.Equal(16, memory.TrackedCount);
        Assert.Equal(0.5f, memory.GetFear(1UL));

        // Add 17th entity; should replace entity 1 (oldest tick = 10)
        memory.RecordInteraction(999UL, 0.9f, 0.1f, currentTick: 200);
        Assert.Equal(16, memory.TrackedCount);
        Assert.Equal(0.0f, memory.GetFear(1UL)); // Evicted
        Assert.Equal(0.9f, memory.GetFear(999UL)); // Active
    }

    [Fact]
    public void UnmanagedRelationshipMatrix_EvaluatesThreatCorrectly()
    {
        var matrix = new UnmanagedRelationshipMatrix();
        var memory = new UnmanagedCreatureMemory();

        byte predatorSpecies = 2; // Lizard
        byte preySpecies = 1;     // Slugcat

        matrix.SetRelationship(predatorSpecies, preySpecies, RelationshipType.Eats, intensity: 0.9f, baseFear: 0.1f, baseAggression: 0.8f);
        matrix.SetRelationship(preySpecies, predatorSpecies, RelationshipType.Afraid, intensity: 0.9f, baseFear: 0.7f, baseAggression: 0.1f);

        // Predator evaluating smaller prey
        matrix.EvaluateDynamicResponse(
            observerSpecies: predatorSpecies,
            targetSpecies: preySpecies,
            targetEntityId: 501UL,
            observerMass: 50.0f,
            targetMass: 10.0f,
            observerHealth: 1.0f,
            observerHunger: 0.8f,
            in memory,
            out float predAgg,
            out float predFear,
            out RelationshipType predIntent);

        Assert.Equal(RelationshipType.Eats, predIntent);
        Assert.True(predAgg > 1.0f);
        Assert.True(predFear < 0.2f);

        // Prey evaluating massive predator
        matrix.EvaluateDynamicResponse(
            observerSpecies: preySpecies,
            targetSpecies: predatorSpecies,
            targetEntityId: 201UL,
            observerMass: 10.0f,
            targetMass: 50.0f,
            observerHealth: 0.8f,
            observerHunger: 0.2f,
            in memory,
            out float preyAgg,
            out float preyFear,
            out RelationshipType preyIntent);

        Assert.Equal(RelationshipType.Afraid, preyIntent);
        Assert.True(preyFear > 0.6f);
    }

    [Fact]
    public void TerritoryGrid_DepositsAndDecaysScent()
    {
        var grid = new TerritoryGrid(sizeX: 16, sizeY: 16, sizeZ: 16);

        // Deposit scent
        grid.DepositScent(x: 5, y: 2, z: 5, entityId: 42UL, strength: 0.8f, currentTick: 0);

        Assert.True(grid.TryGetScent(5, 2, 5, out ulong owner, out float strength));
        Assert.Equal(42UL, owner);
        Assert.InRange(strength, 0.79f, 0.81f);

        // Decay scent
        grid.StepDecay(currentTick: 6000, decayRatePerSecond: 0.05f); // 100 seconds
        grid.TryGetScent(5, 2, 5, out _, out float decayedStrength);
        Assert.True(decayedStrength < strength);
    }

    [Fact]
    public void AutonomousOffscreenEcosystem_SimulatesTrophicFeedingAndLineage()
    {
        var eco = new AutonomousOffscreenEcosystem();
        var room1 = new AutonomousOffscreenEcosystem.MacroRoom(1, "SU_A01");
        var room2 = new AutonomousOffscreenEcosystem.MacroRoom(2, "SU_A02");

        // Primary producer node
        room1.BiomassRegisters.Add(new TrophicBiomassRegister(
            speciesId: 0,
            level: TrophicLevel.PrimaryProducer,
            initialBiomass: 100.0f,
            carryingCapacity: 200.0f,
            basalGrowthRate: 0.1f));

        // Primary consumer node
        room1.BiomassRegisters.Add(new TrophicBiomassRegister(
            speciesId: 1,
            level: TrophicLevel.PrimaryConsumer,
            initialBiomass: 50.0f,
            carryingCapacity: 100.0f));

        eco.AddRoom(room1);
        eco.AddRoom(room2);
        eco.ConnectRooms(1, 2);

        // Add creature: Pink Lizard (Species 2)
        var lizard = new AutonomousOffscreenEcosystem.OffscreenCreature(
            entityId: 10,
            speciesId: 2,
            level: TrophicLevel.SecondaryConsumer,
            massKg: 30.0f,
            startingRoomId: 1,
            homeDenId: 1);
        lizard.IsInDen = false;
        eco.AddCreature(lizard);

        // Lineage: Pink Lizard (Species 2) -> Red Lizard (Species 4) with 100% chance on death
        eco.RegisterLineageTransition(predecessor: 2, successor: 4, probability: 1.0f);

        // Step ticks deterministically
        ulong macroTick = 1;
        for (int i = 0; i < 10; i++)
        {
            eco.StepMacroTick(seasonalScarcityFactor: 0.0f, macroTick++);
        }

        // Starve lizard to trigger lineage replacement
        lizard.CaloricSatisfaction = 0.0f;
        while (lizard.IsAlive)
        {
            eco.StepMacroTick(seasonalScarcityFactor: 0.0f, macroTick++);
        }

        // Lineage successor Red Lizard (Species 4) should now exist
        Assert.Contains(eco.Creatures, c => c.SpeciesId == 4);
    }

    [Fact]
    public void DiluvianRainHazardEngine_StepsPhasesAndComputesCrushForce()
    {
        var engine = new DiluvianRainHazardEngine
        {
            CycleDurationTicks = 1000UL
        };

        // Tick 0 -> Clear
        engine.StepMicroTick(0);
        Assert.Equal(RainHazardPhase.Clear, engine.CurrentPhase);
        Assert.Equal(0.0f, engine.CalculateHydraulicCrushForce(Vector3.Zero, volume: null));

        // Tick 750 (75%) -> PrecycleTremor
        engine.StepMicroTick(750);
        Assert.Equal(RainHazardPhase.PrecycleTremor, engine.CurrentPhase);
        Assert.True(engine.TremorIntensity > 0.0f);

        // Tick 900 (90%) -> WaterAccumulation
        engine.StepMicroTick(900);
        Assert.Equal(RainHazardPhase.WaterAccumulation, engine.CurrentPhase);
        Assert.True(engine.FloodWaterDepth > 0.0f);

        // Tick 995 (99.5%) -> LethalDownpour
        engine.StepMicroTick(995);
        Assert.Equal(RainHazardPhase.LethalDownpour, engine.CurrentPhase);
        Assert.True(engine.SheltersLocked);

        // Unshielded crush force exceeds 15,000 N
        float unshieldedForce = engine.CalculateHydraulicCrushForce(Vector3.Zero, volume: null);
        Assert.True(unshieldedForce > 15000.0f);

        // Shielded under solid voxel ceiling
        var world = new VoxelWorld();
        world.SetVoxel(0, 10, 0, Voxel.CreateSolid(MaterialId.RockLimestone));
        float shieldedForce = engine.CalculateHydraulicCrushForce(new Vector3(0.5f, 1.0f, 0.5f), world);
        Assert.Equal(0.0f, shieldedForce);
    }

    [Fact]
    public void ShelterDenRefugeController_EvaluatesDoorSealsAndFoodPipHibernation()
    {
        var controller = new ShelterDenRefugeController();
        controller.RegisterDen(denId: 1, position: new Vector3(10, 1, 10), capacity: 2);

        // Admit creature within reach
        Assert.True(controller.TryAdmitCreature(entityId: 101UL, creaturePos: new Vector3(10.5f, 1.0f, 10.2f)));
        Assert.False(controller.TryAdmitCreature(entityId: 102UL, creaturePos: new Vector3(50.0f, 1.0f, 50.0f))); // Too far

        // Step hydraulic door closure
        controller.StepDoors(emergencyLockdownActive: true, doorCloseSpeedPerSec: 60.0f);
        Assert.True(controller.Dens[1].IsSealed);

        // Hibernation evaluation: Full pips
        var resultFull = controller.EvaluateHibernation(101UL, currentFoodPips: 6, minSurvivePips: 4, wasPreviouslyStarving: false, out int remainingPips);
        Assert.Equal(HibernationResult.SuccessFull, resultFull);
        Assert.Equal(2, remainingPips);

        // Hibernation evaluation: Underfed single cycle -> Starvation penalty
        var resultPenalty = controller.EvaluateHibernation(101UL, currentFoodPips: 2, minSurvivePips: 4, wasPreviouslyStarving: false, out _);
        Assert.Equal(HibernationResult.SuccessStarvationPenalty, resultPenalty);

        // Hibernation evaluation: Underfed consecutive cycle -> Death
        var resultDeath = controller.EvaluateHibernation(101UL, currentFoodPips: 2, minSurvivePips: 4, wasPreviouslyStarving: true, out _);
        Assert.Equal(HibernationResult.FailedStarvationDeath, resultDeath);

        // Locked out creature
        var resultLockedOut = controller.EvaluateHibernation(999UL, currentFoodPips: 6, minSurvivePips: 4, wasPreviouslyStarving: false, out _);
        Assert.Equal(HibernationResult.FailedLockedOut, resultLockedOut);
    }

    [Fact]
    public void DynamicCreatureStateMachine_EvaluatesZeroAllocSteeringAndHazardFleeing()
    {
        var world = new VoxelWorld();
        // Flat floor at y=0
        for (int x = -10; x <= 10; x++)
        {
            for (int z = -10; z <= 10; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        var pathfinder = new VoxelPathfinder();
        var hazardEngine = new DiluvianRainHazardEngine { CycleDurationTicks = 1000UL };
        var shelterController = new ShelterDenRefugeController();
        shelterController.RegisterDen(1, new Vector3(5, 0, 5), capacity: 4);

        var matrix = new UnmanagedRelationshipMatrix();
        var territory = new TerritoryGrid(32, 16, 32);

        var creature = new DynamicCreatureStateMachine(101UL, speciesId: 1, massKg: 10.0f, new Vector3(0.5f, 0.0f, 0.5f));

        // Tick 0: Clear -> Creature remains Idle
        hazardEngine.StepMicroTick(0);
        creature.StepMicroTick(0, hazardEngine, shelterController, matrix, territory, world, pathfinder, ReadOnlySpan<DynamicCreatureStateMachine>.Empty);
        Assert.Equal(RealizedBehaviorState.Idle, creature.State);

        // Tick 800: Precycle Tremor -> Triggers ShelterSeeking and pathfinder request to den
        hazardEngine.StepMicroTick(800);
        creature.StepMicroTick(800, hazardEngine, shelterController, matrix, territory, world, pathfinder, ReadOnlySpan<DynamicCreatureStateMachine>.Empty);
        Assert.Equal(RealizedBehaviorState.ShelterSeeking, creature.State);
        Assert.True(creature.Steering.HasActivePath);
    }

    [Fact]
    public void EcologySliderDefinitions_ComputesAllometricMassAndDynamicAggression()
    {
        // 1. Mass calculation (Cube law)
        float massSmall = EcologySliderDefinitions.ComputeMassKg(bodySizeSlider: 0.5f, baseMass: 10.0f);
        float massBase = EcologySliderDefinitions.ComputeMassKg(bodySizeSlider: 1.0f, baseMass: 10.0f);
        float massLarge = EcologySliderDefinitions.ComputeMassKg(bodySizeSlider: 2.0f, baseMass: 10.0f);

        Assert.Equal(1.25f, massSmall); // 10 * 0.125
        Assert.Equal(10.0f, massBase);
        Assert.Equal(80.0f, massLarge); // 10 * 8

        // 2. Metabolic burn (Kleiber's 3/4 power law)
        float burnBase = EcologySliderDefinitions.ComputeBasalMetabolicBurn(massBase, metabolicRateSlider: 1.0f);
        float burnLarge = EcologySliderDefinitions.ComputeBasalMetabolicBurn(massLarge, metabolicRateSlider: 1.0f);
        Assert.True(burnLarge > burnBase);
        // Kleiber ratio: 80^0.75 / 10^0.75 = 8^0.75 = 4.7568
        Assert.InRange(burnLarge / burnBase, 4.70f, 4.80f);

        // 3. Dynamic Aggression & Fear
        float aggSatiated = EcologySliderDefinitions.ComputeDynamicAggression(baseAggression: 0.5f, hungerRatio01: 0.1f, massRatio: 1.0f, fearScore: 0.0f);
        float aggStarving = EcologySliderDefinitions.ComputeDynamicAggression(baseAggression: 0.5f, hungerRatio01: 0.9f, massRatio: 1.0f, fearScore: 0.0f);
        Assert.True(aggStarving > aggSatiated);

        float fearDominant = EcologySliderDefinitions.ComputeDynamicFear(baseFear: 0.2f, inverseMassRatio: 0.5f, healthRatio01: 1.0f, rememberedTrauma: 0.0f);
        float fearThreatened = EcologySliderDefinitions.ComputeDynamicFear(baseFear: 0.2f, inverseMassRatio: 4.0f, healthRatio01: 0.3f, rememberedTrauma: 0.2f);
        Assert.True(fearThreatened > fearDominant);
    }

    [Fact]
    public void Procedural3DLocomotionEngine_MaintainsConstraintsAndResolvesVoxelCollision()
    {
        var world = new VoxelWorld();
        // Flat floor at y=0
        for (int x = -10; x <= 10; x++)
        {
            for (int z = -10; z <= 10; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        var locomotion = new Procedural3DLocomotionEngine();
        locomotion.InitializeBody(startingHeadPos: new Vector3(0, 1.5f, 0), segmentCount: 4, chunkRadius: 0.35f, chunkMass: 5.0f, restDist: 0.5f);

        Assert.Equal(4, locomotion.SegmentCount);

        // Step simulation under gravity with forward drive
        for (int tick = 0; tick < 60; tick++)
        {
            locomotion.StepSimulation(
                desiredMoveVelocity: new Vector3(0, 0, 2.0f),
                flexibilitySlider: 0.5f,
                agilitySlider: 1.0f,
                voxelVolume: world,
                gravity: -9.81f);
        }

        // Verify head chunk landed on voxel floor and is grounded
        var chunks = locomotion.Chunks;
        Assert.True(chunks[0].Position.Y >= 1.0f);
        Assert.Equal(1, chunks[0].IsGrounded);

        // Verify distance constraints between consecutive chunks are preserved near rest distance (0.5m)
        for (int i = 0; i < locomotion.SegmentCount - 1; i++)
        {
            float dist = Vector3.Distance(chunks[i].Position, chunks[i + 1].Position);
            Assert.InRange(dist, 0.35f, 0.65f);
        }

        // Verify procedural feet are grounded
        Assert.True(locomotion.LeftFootGrounded);
        Assert.True(locomotion.RightFootGrounded);
    }

    [Fact]
    public void SliderDrivenCreatureAI_Steps60HzKinematicsAndDynamicThreatTransitions()
    {
        var world = new VoxelWorld();
        for (int x = -10; x <= 10; x++)
        {
            for (int z = -10; z <= 10; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        var pathfinder = new VoxelPathfinder();

        // Apex predator: Scale 2.0 (Mass ~ 80kg), high aggression
        var predator = new SliderDrivenCreatureAI(entityId: 1001, speciesId: 3, startingPosition: new Vector3(0, 1, 0), segmentCount: 4, bodyScale: 2.0f)
        {
            BaseAggression = 0.9f,
            HungerRatio = 0.8f,
            BaseFear = 0.1f
        };

        // Small prey: Scale 0.6 (Mass ~ 2.1kg), high fear, omnidirectional awareness
        var prey = new SliderDrivenCreatureAI(entityId: 2001, speciesId: 1, startingPosition: new Vector3(0.5f, 1, 3.0f), segmentCount: 3, bodyScale: 0.6f)
        {
            BaseAggression = 0.1f,
            BaseFear = 0.8f,
            HungerRatio = 0.1f,
            VisionConeAngleDeg = 360.0f // Omnidirectional auditory/visual awareness
        };

        var creatures = new[] { predator, prey };

        // Step 60 micro-ticks (1 full second)
        for (ulong tick = 0; tick < 60; tick++)
        {
            predator.StepMicroTick(tick, world, pathfinder, creatures);
            prey.StepMicroTick(tick, world, pathfinder, creatures);
        }

        // Predator evaluates small prey with hunger -> Hunting
        Assert.Equal(RealizedBehaviorState.Hunting, predator.State);
        Assert.Equal(2001UL, predator.CurrentTargetEntityId);

        // Prey evaluates massive nearby predator -> Fleeing
        Assert.Equal(RealizedBehaviorState.Fleeing, prey.State);
        Assert.Equal(1001UL, prey.CurrentTargetEntityId);
    }

    [Fact]
    public void VoxelSensoryPerceptionEngine_EvaluatesOcclusionAndAcousticDamping()
    {
        var world = new VoxelWorld();

        Vector3 eyePos = new Vector3(0.5f, 1.5f, 0.5f);
        Vector3 eyeForward = new Vector3(0, 0, 1.0f); // Looking along +Z
        Vector3 targetInFront = new Vector3(0.5f, 1.5f, 8.5f);
        Vector3 targetBehind = new Vector3(0.5f, 1.5f, -5.0f);

        // 1. Unobstructed vision
        Assert.True(VoxelSensoryPerceptionEngine.CanSeeTarget(world, eyePos, eyeForward, targetInFront, visionConeAngleDegrees: 90.0f, maxVisionDistance: 20.0f));

        // 2. Behind eye -> Outside FOV
        Assert.False(VoxelSensoryPerceptionEngine.CanSeeTarget(world, eyePos, eyeForward, targetBehind, visionConeAngleDegrees: 90.0f, maxVisionDistance: 20.0f));

        // 3. Occlusion by solid voxel wall placed in between (at z = 4)
        world.SetVoxel(0, 1, 4, Voxel.CreateSolid(MaterialId.RockLimestone));
        Assert.False(VoxelSensoryPerceptionEngine.CanSeeTarget(world, eyePos, eyeForward, targetInFront, visionConeAngleDegrees: 90.0f, maxVisionDistance: 20.0f));

        // 4. Acoustic hearing: unobstructed
        Assert.True(VoxelSensoryPerceptionEngine.CanHearSound(world, eyePos, soundOrigin: targetInFront, soundLoudness: 1.0f, hearingThreshold: 0.05f));

        // Thick solid voxel barrier attenuates sound
        for (int y = 0; y <= 3; y++)
        {
            for (int z = 2; z <= 6; z++)
            {
                world.SetVoxel(0, y, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }
        // Faint sound blocked by multiple solid voxels
        Assert.False(VoxelSensoryPerceptionEngine.CanHearSound(world, eyePos, soundOrigin: targetInFront, soundLoudness: 0.10f, hearingThreshold: 0.05f, dampingPerVoxel: 0.5f));
    }

    [Fact]
    public void LizardGraspKineticEngine_ShootsTongueAndReelsTargetForBite()
    {
        var grasp = new LizardGraspKineticEngine { MaxTongueReach = 8.0f, TensileStrength = 500.0f };

        Vector3 mouthPos = new Vector3(0, 1.5f, 0);
        Vector3 preyPos = new Vector3(0, 1.5f, 4.0f);
        Vector3 preyVel = Vector3.Zero;
        float preyMass = 5.0f;

        // Shoot tongue at prey 4m away
        Assert.True(grasp.TryShootTongue(mouthPos, preyPos, targetEntityId: 999UL, currentTick: 0));
        Assert.Equal(TongueState.Extending, grasp.State);

        // Step extension until latched (at 24 m/s, 4m takes ~10 ticks)
        for (ulong tick = 1; tick <= 12; tick++)
        {
            grasp.StepTongueTick(tick, mouthPos, ref preyPos, ref preyVel, preyMass, volume: null, out _, out _);
            if (grasp.State == TongueState.Latched) break;
        }

        Assert.Equal(TongueState.Latched, grasp.State);

        // Step tensile reeling until prey is pulled into jaw contact
        bool biteDelivered = false;
        float biteDamage = 0.0f;
        for (ulong tick = 13; tick <= 100; tick++)
        {
            grasp.StepTongueTick(tick, mouthPos, ref preyPos, ref preyVel, preyMass, volume: null, out biteDelivered, out biteDamage);
            if (biteDelivered) break;
        }

        Assert.True(biteDelivered);
        Assert.True(biteDamage > 0.0f);
        Assert.Equal(TongueState.Cooldown, grasp.State);
    }

    [Fact]
    public void Procedural3DLocomotionEngine_AdheresToVerticalVoxelWallWhenGripActive()
    {
        var world = new VoxelWorld();

        // Build vertical wall at x = 1 (from y = 0 to 10)
        for (int y = 0; y <= 10; y++)
        {
            for (int z = -5; z <= 5; z++)
            {
                world.SetVoxel(1, y, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        var locomotion = new Procedural3DLocomotionEngine
        {
            GripFactor = 1.0f // Wall-crawling lizard (e.g. Blue or White Lizard)
        };

        // Place body right against vertical wall at x = 0.6 (radius = 0.35 -> distance to x=1 wall is 0.05)
        locomotion.InitializeBody(startingHeadPos: new Vector3(0.6f, 4.0f, 0.0f), segmentCount: 3, chunkRadius: 0.35f, chunkMass: 4.0f, restDist: 0.5f);

        // Step simulation: upward climb velocity with vertical wall grip
        for (int tick = 0; tick < 30; tick++)
        {
            locomotion.StepSimulation(
                desiredMoveVelocity: new Vector3(0, 1.5f, 0),
                flexibilitySlider: 0.5f,
                agilitySlider: 1.0f,
                voxelVolume: world,
                gravity: -9.81f);
        }

        // Verify creature adhered to vertical wall
        Assert.True(locomotion.IsClimbingWall);
        Assert.Equal(new Vector3(-1, 0, 0), locomotion.SurfaceNormal);
        Assert.Equal(1, locomotion.Chunks[0].IsGrounded);
        // Did not fall to bottom; maintained or increased Y altitude
        Assert.True(locomotion.Chunks[0].Position.Y >= 4.0f);
    }

    [Fact]
    public void VoxelChromaticCamouflageEngine_AdaptsToTerrainAndModulatesStealth()
    {
        var world = new VoxelWorld();
        // Basalt dark terrain floor at y = 0
        for (int x = -5; x <= 5; x++)
        {
            for (int z = -5; z <= 5; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockBasalt));
            }
        }

        var camo = new VoxelChromaticCamouflageEngine
        {
            AdaptationRateSlider = 3.0f // Fast adaptation
        };

        Vector3 creaturePos = new Vector3(0, 1.0f, 0);
        Vector3 stillVelocity = Vector3.Zero;

        // Initial skin is default white
        Assert.True(camo.CurrentSkinTintRgb.X > 0.8f);
        Assert.Equal(0.0f, camo.CamouflageStealthFactor);

        // Step 120 ticks while remaining completely still on dark basalt
        for (ulong tick = 0; tick < 120; tick++)
        {
            camo.StepCamouflage(tick, creaturePos, stillVelocity, world);
        }

        // Skin tint should have shifted towards dark basalt (< 0.45 RGB)
        Assert.True(camo.CurrentSkinTintRgb.X < 0.45f);
        Assert.True(camo.CurrentSkinTintRgb.Y < 0.45f);

        // Stealth factor should be high (> 0.5)
        Assert.True(camo.CamouflageStealthFactor > 0.5f);

        // Moving rapidly breaks camouflage stealth
        Vector3 fastVelocity = new Vector3(5.0f, 0, 0);
        for (ulong tick = 120; tick < 150; tick++)
        {
            camo.StepCamouflage(tick, creaturePos, fastVelocity, world);
        }

        Assert.True(camo.CamouflageStealthFactor < 0.3f);
    }

    [Fact]
    public void CyanLizardJetImpulseEngine_ChargesAndUnleashesExplosiveKineticLeap()
    {
        var jet = new CyanLizardJetImpulseEngine { LeapSpeed = 16.0f };

        Vector3 startPos = new Vector3(0, 1.0f, 0);
        Vector3 targetPos = new Vector3(0, 5.0f, 10.0f); // High ledge 10m away

        // Initiate leap
        Assert.True(jet.TryInitiateLeap(startPos, targetPos, currentTick: 0));
        Assert.Equal(JetLeapState.Charging, jet.State);

        Vector3 vel = new Vector3(1.0f, 0, 1.0f);

        // Step charging for 14 ticks -> velocity dampened
        for (ulong tick = 1; tick < 15; tick++)
        {
            bool unleashed = jet.StepJetTick(tick, ref vel, isGrounded: true, out _);
            Assert.False(unleashed);
        }

        // Tick 15: Explosive release!
        bool triggered = jet.StepJetTick(currentTick: 15, ref vel, isGrounded: false, out Vector3 impulse);
        Assert.True(triggered);
        Assert.Equal(JetLeapState.Leaping, jet.State);
        Assert.True(impulse.Length() >= 15.0f);
        Assert.True(impulse.Y > 0.0f); // Upward lift

        // Step flight until landing at tick 25
        for (ulong tick = 16; tick <= 25; tick++)
        {
            jet.StepJetTick(tick, ref vel, isGrounded: tick == 25, out _);
        }
        Assert.Equal(JetLeapState.Cooldown, jet.State);
    }

    [Fact]
    public void UnmanagedCreatureMemory_MultiStepDecay_DoesNotCollapseQuadratically()
    {
        var memory = new UnmanagedCreatureMemory();
        memory.RecordInteraction(entityId: 42UL, fearDelta: 1.0f, aggressionDelta: 0.0f, currentTick: 0);

        // Step DecayMemory every 60 ticks (1 second) for 10 seconds
        float decayRate = 0.05f;
        for (ulong sec = 1; sec <= 10; sec++)
        {
            memory.DecayMemory(currentTick: sec * 60, decayRatePerSecond: decayRate);
        }

        float actualFear = memory.GetFear(42UL);
        // Theoretical fear after 10s: Exp(-0.05 * 10) = Exp(-0.5) ~= 0.60653
        float expectedFear = MathF.Exp(-decayRate * 10.0f);
        Assert.InRange(actualFear, expectedFear - 0.01f, expectedFear + 0.01f);
    }

    [Fact]
    public void Procedural3DLocomotionEngine_VerticalWallFootPlacement_SeparatesFeet()
    {
        var world = new VoxelWorld();
        // Build vertical wall at x = 1 (from y = 0 to 10)
        for (int y = 0; y <= 10; y++)
        {
            for (int z = -5; z <= 5; z++)
            {
                world.SetVoxel(1, y, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        var locomotion = new Procedural3DLocomotionEngine
        {
            GripFactor = 1.0f
        };

        // Initialize creature oriented vertically on wall: Head at y=4.5, torso at y=4.0
        locomotion.InitializeBody(startingHeadPos: new Vector3(0.6f, 4.5f, 0.0f), segmentCount: 2, chunkRadius: 0.35f, chunkMass: 4.0f, restDist: 0.5f);

        // Step simulation climbing vertically
        locomotion.StepSimulation(
            desiredMoveVelocity: new Vector3(0, 1.0f, 0),
            flexibilitySlider: 0.5f,
            agilitySlider: 1.0f,
            voxelVolume: world,
            gravity: 0.0f);

        // Feet must remain separated across lateral axis
        float footSpread = Vector3.Distance(locomotion.LeftFootContact, locomotion.RightFootContact);
        Assert.True(footSpread > 0.4f, $"Foot spread was {footSpread}, expected > 0.4f");
    }

    [Fact]
    public void AquaticCreatureKinematicsEngine_BuoyancyAndUndulationForwardThrust()
    {
        var aquatic = new AquaticCreatureKinematicsEngine
        {
            PropulsionForceMultiplier = 1.2f,
            BuoyancyFactor = 1.05f, // Slight positive buoyancy
            UndulationFrequencyHz = 2.5f,
            UndulationAmplitudeRad = 0.5f
        };

        var chunks = new SegmentedBodyChunk3D[3];
        chunks[0] = new SegmentedBodyChunk3D(new Vector3(0, 2.0f, 0.0f), radius: 0.4f, massKg: 10.0f);
        chunks[1] = new SegmentedBodyChunk3D(new Vector3(0, 2.0f, -0.6f), radius: 0.35f, massKg: 8.0f);
        chunks[2] = new SegmentedBodyChunk3D(new Vector3(0, 2.0f, -1.2f), radius: 0.3f, massKg: 6.0f);

        // Water surface is at y = 5.0m (chunks are fully submerged at y = 2.0m)
        float waterSurfaceY = 5.0f;
        Vector3 initialHeadPos = chunks[0].Position;

        // Step simulation for 60 ticks (1 full second) swimming along +Z
        for (ulong tick = 0; tick < 60; tick++)
        {
            aquatic.StepAquaticSimulation(
                chunks.AsSpan(),
                swimDirection: new Vector3(0, 0, 1.0f),
                microTickIndex: tick,
                waterSurfaceY: waterSurfaceY,
                voxelVolume: null,
                gravity: -9.81f);
        }

        // Submersion check
        Assert.True(aquatic.IsSubmerged);
        Assert.Equal(1.0f, aquatic.SubmergedFraction);

        // Positive buoyancy lifted chunk upwards against gravity
        Assert.True(chunks[0].Position.Y > initialHeadPos.Y - 0.2f);

        // Undulatory propulsion propelled chunk forward along +Z
        Assert.True(chunks[0].Position.Z > initialHeadPos.Z + 0.3f);
    }

    [Fact]
    public void Procedural3DLocomotionEngine_AdheresToOverheadCeiling()
    {
        var world = new VoxelWorld();
        // Build solid ceiling slab at y = 6 (from x=-5..5, z=-5..5)
        for (int x = -5; x <= 5; x++)
        {
            for (int z = -5; z <= 5; z++)
            {
                world.SetVoxel(x, 6, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        var locomotion = new Procedural3DLocomotionEngine
        {
            GripFactor = 1.0f // Dropbug / Ceiling Lizard full adhesion
        };

        // Place creature immediately under ceiling: head at y = 5.65 (radius 0.35 -> touches y=6 ceiling)
        locomotion.InitializeBody(startingHeadPos: new Vector3(0.0f, 5.65f, 0.0f), segmentCount: 3, chunkRadius: 0.35f, chunkMass: 4.0f, restDist: 0.5f);

        // Step 30 ticks moving forward along +Z under ceiling
        for (int tick = 0; tick < 30; tick++)
        {
            locomotion.StepSimulation(
                desiredMoveVelocity: new Vector3(0, 0, 1.0f),
                flexibilitySlider: 0.5f,
                agilitySlider: 1.0f,
                voxelVolume: world,
                gravity: -9.81f);
        }

        // Must adhere to overhead ceiling: SurfaceNormal points downward (-Y)
        Assert.True(locomotion.IsClimbingWall);
        Assert.Equal(new Vector3(0, -1, 0), locomotion.SurfaceNormal);
        Assert.Equal(1, locomotion.Chunks[0].IsGrounded);

        // Did not fall to floor: remains suspended at y > 5.0m
        Assert.True(locomotion.Chunks[0].Position.Y >= 5.2f);
    }

    [Fact]
    public void AquaticCreatureKinematics_FluidDepthCoupling_ScalesBuoyancyAndDrag()
    {
        var world = new VoxelWorld();
        // Set deep water voxel (CustomData = 7) and shallow water voxel (CustomData = 2)
        world.SetVoxel(0, 0, 0, new Voxel(MaterialId.LiquidWater, 295, 0, VoxelFlags.Fluid, 15, customData: 7));
        world.SetVoxel(10, 0, 0, new Voxel(MaterialId.LiquidWater, 295, 0, VoxelFlags.Fluid, 15, customData: 2));

        var engineDeep = new AquaticCreatureKinematicsEngine { BuoyancyFactor = 1.0f };
        var engineShallow = new AquaticCreatureKinematicsEngine { BuoyancyFactor = 1.0f };

        var chunksDeep = new SegmentedBodyChunk3D[]
        {
            new(new Vector3(0.5f, 0.5f, 0.5f), 0.3f, 10.0f, 0.5f),
            new(new Vector3(0.5f, 0.5f, 0.0f), 0.3f, 10.0f, 0.5f)
        };

        var chunksShallow = new SegmentedBodyChunk3D[]
        {
            new(new Vector3(10.5f, 0.5f, 0.5f), 0.3f, 10.0f, 0.5f),
            new(new Vector3(10.5f, 0.5f, 0.0f), 0.3f, 10.0f, 0.5f)
        };

        // Step single tick with zero forward thrust to isolate buoyancy vs gravity
        engineDeep.StepAquaticSimulation(chunksDeep.AsSpan(), Vector3.Zero, microTickIndex: 1, waterSurfaceY: -100.0f, voxelVolume: world, gravity: -9.81f);
        engineShallow.StepAquaticSimulation(chunksShallow.AsSpan(), Vector3.Zero, microTickIndex: 1, waterSurfaceY: -100.0f, voxelVolume: world, gravity: -9.81f);

        // Deep fluid (depth 7/7 = 1.0) perfectly counterbalances gravity (neutral buoyancy, velocity Y ~ 0)
        Assert.InRange(chunksDeep[0].Velocity.Y, -0.05f, 0.05f);

        // Shallow fluid (depth 2/7 ~= 0.285) only provides ~28.5% buoyancy, so net downward force accelerates creature downward
        Assert.True(chunksShallow[0].Velocity.Y < -0.04f);
        Assert.True(chunksShallow[0].Velocity.Y < chunksDeep[0].Velocity.Y);
    }

    [Fact]
    public void DropbugAmbush_CeilingStalking_DetectsLeadInterceptAndDrops()
    {
        var dropbug = new DropbugAmbushEngine(initialCeilingPos: new Vector3(0, 10.0f, 0), massKg: 35.0f);
        Assert.Equal(DropbugState.CeilingStalking, dropbug.State);
        Assert.Equal(1.0f, dropbug.GripFactor);

        // Prey target at (0, 2, 0) moving along +Z at 3 m/s
        var targetPos = new Vector3[] { new Vector3(0, 2.0f, 0) };
        var targetVel = new Vector3[] { new Vector3(0, 0, 0.5f) };
        var targetIds = new ulong[] { 501UL };

        // Step simulation tick
        dropbug.StepSimulation(microTickIndex: 1, targetPos.AsSpan(), targetVel.AsSpan(), targetIds.AsSpan(), gravity: 9.81f);

        // Dropbug should have detected intercept and transitioned to AmbushDescent
        Assert.Equal(DropbugState.AmbushDescent, dropbug.State);
        Assert.Equal(0.0f, dropbug.GripFactor);
        Assert.Equal(501UL, dropbug.TargetEntityId);

        // Simulate descent until connecting with victim
        for (int i = 0; i < 90; i++)
        {
            dropbug.StepSimulation((ulong)(2 + i), targetPos.AsSpan(), targetVel.AsSpan(), targetIds.AsSpan(), gravity: 9.81f);
            if (dropbug.State == DropbugState.MandibularClamp) break;
        }

        Assert.Equal(DropbugState.MandibularClamp, dropbug.State);
        Assert.True(dropbug.LastImpactShearStressMpa > 10.0f);
    }

    [Fact]
    public void DropbugAmbush_MissedDrop_ImpactsFloorAndRecovers()
    {
        var world = new VoxelWorld();
        // Create solid floor at y = 1
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                world.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.RockLimestone));

        var dropbug = new DropbugAmbushEngine(initialCeilingPos: new Vector3(0, 8.0f, 0), massKg: 35.0f);
        // Force drop descent with no targets
        var emptyPos = Array.Empty<Vector3>();
        var emptyVel = Array.Empty<Vector3>();
        var emptyIds = Array.Empty<ulong>();

        // Trigger drop
        var targetPos = new Vector3[] { new Vector3(0, 2.0f, 0) };
        var targetVel = new Vector3[] { new Vector3(0, 0, 0) };
        var targetIds = new ulong[] { 888UL };
        dropbug.StepSimulation(1, targetPos.AsSpan(), targetVel.AsSpan(), targetIds.AsSpan(), world, 9.81f);
        Assert.Equal(DropbugState.AmbushDescent, dropbug.State);

        // Now victim moves away completely (simulate missed dive)
        for (int i = 0; i < 90; i++)
        {
            dropbug.StepSimulation((ulong)(2 + i), emptyPos.AsSpan(), emptyVel.AsSpan(), emptyIds.AsSpan(), world, 9.81f);
            if (dropbug.State == DropbugState.FloorStunned) break;
        }

        Assert.Equal(DropbugState.FloorStunned, dropbug.State);
        Assert.True(dropbug.StunRemainingSeconds > 0.0f);
    }

    [Fact]
    public void CentipedeKinematics_BiDirectionalLocomotionAndShockDischarge()
    {
        var centipede = new CentipedeKinematicsEngine();
        centipede.Initialize(startingPos: new Vector3(0, 5, 0), segmentCount: 6, chunkRadius: 0.35f, chunkMass: 5.0f, carapaceHardness: 1.2f);

        Assert.Equal(0, centipede.ActiveLeadSegmentIndex);
        Assert.Equal(6, centipede.SegmentCount);

        // Reverse locomotion driver to tail
        centipede.ReverseLocomotionDirection();
        Assert.Equal(5, centipede.ActiveLeadSegmentIndex);

        // Advance 10 ticks moving backwards along -Z
        for (int i = 0; i < 10; i++)
        {
            centipede.StepSimulation(new Vector3(0, 0, -1.0f), targetSpeed: 3.0f, voxelVolume: null, gravity: -9.81f);
        }

        // Test Carapace armor deflection
        bool deflected = centipede.DeflectKineticStrike(segmentIndex: 2, strikeKineticEnergyJoules: 40.0f, out float remainingDamage);
        Assert.True(deflected);
        Assert.Equal(0.0f, remainingDamage);

        // Test dual-contact electrocution
        // Place prey right near head and adjacent segments
        Vector3 preyPos = centipede.Chunks[0].Position + new Vector3(0.1f, 0, 0);
        bool shocked = centipede.TryDischargeElectrocution(preyPos, targetRadius: 0.5f, out float shockJoules, out float peakVolts);
        Assert.True(shocked);
        Assert.True(shockJoules > 100.0f);
        Assert.True(peakVolts > 100.0f);
        Assert.Equal(0.0f, centipede.BioChargeLevel01);
    }

    [Fact]
    public void VultureAndScavenger_MaskDeflectionAndSpearBallistics()
    {
        var vulture = new VultureKinematicsAndHarpoonEngine(spawnPosition: new Vector3(0, 20.0f, 0));
        Assert.True(vulture.HasMask);

        // Step flight simulation
        vulture.StepFlightSimulation(1, new Vector3(0, 0, 1.0f), targetSpeed: 8.0f);
        Assert.True(vulture.Velocity.Z > 0.05f);

        // Strike below fracture threshold deflects
        bool hitDeflected = vulture.EvaluateMaskKineticStrike(incomingShearStressMpa: 80.0f, out bool knockedOff);
        Assert.True(hitDeflected);
        Assert.False(knockedOff);
        Assert.True(vulture.HasMask);

        // Strike exceeding 120 MPa knocks mask off
        hitDeflected = vulture.EvaluateMaskKineticStrike(incomingShearStressMpa: 135.0f, out knockedOff);
        Assert.True(hitDeflected);
        Assert.True(knockedOff);
        Assert.True(vulture.IsDeMasked);

        // Scavenger engine tests
        var scavenger = new ScavengerTribeAndBallisticsEngine(initialKarma: 0.0f);
        Assert.Equal(ScavengerSocialStance.WaryDefensive, scavenger.EvaluateStance());

        // Donating pearl improves karma
        scavenger.ReceiveGift(ScavengerTool.CreatePearl());
        Assert.Equal(25.0f, scavenger.TribalKarmaScore);
        Assert.Equal(ScavengerSocialStance.TollAllowedAndTrade, scavenger.EvaluateStance());

        // Throwing spear consumes spear and computes shear stress
        bool thrown = scavenger.TryThrowSpear(new Vector3(0, 1, 0), Vector3.UnitZ, out var initVel, out float massKg, out float impactShear);
        Assert.True(thrown);
        Assert.Equal(1.2f, massKg);
        Assert.True(initVel.Z > 20.0f);
        Assert.True(impactShear > 10.0f);
    }
}
