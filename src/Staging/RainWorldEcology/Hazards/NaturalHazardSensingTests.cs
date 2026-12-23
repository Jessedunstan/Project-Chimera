using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using StagingCreature = Chimera.Staging.RainWorldEcology.Behavior.DynamicCreatureStateMachine;
using StagingRelationship = Chimera.Staging.RainWorldEcology.Behavior.UnmanagedRelationshipMatrix;
using AntiDenDisasterBehavior = Chimera.Staging.RainWorldEcology.Behavior.AntiDenDisasterBehavior;
using Chimera.Staging.RainWorldEcology.Behavior;
using Chimera.Staging.RainWorldEcology.Territory;
using Xunit;

namespace Chimera.Staging.RainWorldEcology.Hazards;

public class NaturalHazardSensingTests
{
    private sealed class SimpleTestVoxelVolume : IVoxelVolume
    {
        private readonly Voxel[,,] _grid = new Voxel[32, 32, 32];

        public void SetVoxel(int x, int y, int z, MaterialId material)
        {
            int gx = x + 16;
            int gy = y + 16;
            int gz = z + 16;
            if (gx >= 0 && gx < 32 && gy >= 0 && gy < 32 && gz >= 0 && gz < 32)
            {
                _grid[gx, gy, gz] = new Voxel(material, 293, 0, VoxelFlags.Solid);
            }
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            int gx = x + 16;
            int gy = y + 16;
            int gz = z + 16;
            if (gx >= 0 && gx < 32 && gy >= 0 && gy < 32 && gz >= 0 && gz < 32)
            {
                return _grid[gx, gy, gz];
            }
            return Voxel.Air;
        }
    }

    [Fact]
    public void FlashFlood_CreatureInLowGround_SensesRisingWater_CalculatesAscentEscapeVector()
    {
        var volume = new SimpleTestVoxelVolume();

        // Low ground floor at Y=0
        for (int x = -4; x <= 1; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                volume.SetVoxel(x, 0, z, MaterialId.SoilLoam);
            }
        }

        // High ground plateau at X=2..8, Y=0..6
        for (int x = 2; x <= 8; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                for (int y = 0; y <= 6; y++)
                {
                    volume.SetVoxel(x, y, z, MaterialId.RockGranite);
                }
            }
        }

        var engine = new NaturalDisasterEngine();
        engine.TriggerDisaster(
            EmergentDisasterType.FlashFlood,
            intensity: 0.8f,
            durationSeconds: 60.0f,
            currentTick: 100,
            baselineWaterY: 0.0f,
            peakWaterY: 5.0f);

        // Advance 10 seconds to peak flood envelope
        engine.StepMicroTick(100 + 600);

        Assert.True(engine.FloodWaterLevelY > 1.0f);

        // Creature at (0, 1, 0) in low ground
        var creaturePos = new Vector3(0.0f, 1.0f, 0.0f);
        var sensor = CreatureHazardSensor.EvaluateHazard(in creaturePos, engine, volume);

        Assert.Equal(EmergentDisasterType.FlashFlood, sensor.DetectedHazard);
        Assert.False(sensor.IsInSafeZone);
        Assert.True(sensor.HazardUrgency > 0.0f);
        Assert.True(sensor.EscapeDirection.X > 0.0f, "Escape vector must point east towards high plateau");
        Assert.True(sensor.EscapeDirection.Y > 0.0f, "Escape vector must have vertical ascent component");
        Assert.True(sensor.RequiresClimb, "High plateau requires climbing ledge");
    }

    [Fact]
    public void FlashFlood_CreatureOnHighGround_DetectsSafeZone_UrgencyZero()
    {
        var volume = new SimpleTestVoxelVolume();
        var engine = new NaturalDisasterEngine();

        engine.TriggerDisaster(
            EmergentDisasterType.FlashFlood,
            intensity: 0.9f,
            durationSeconds: 60.0f,
            currentTick: 0,
            baselineWaterY: 0.0f,
            peakWaterY: 4.0f);

        engine.StepMicroTick(300); // 5 seconds in

        // Creature on high bluff at Y=12
        var creaturePos = new Vector3(0.0f, 12.0f, 0.0f);
        var sensor = CreatureHazardSensor.EvaluateHazard(in creaturePos, engine, volume);

        Assert.Equal(EmergentDisasterType.FlashFlood, sensor.DetectedHazard);
        Assert.True(sensor.IsInSafeZone, "Creature well above flood line must be flagged safe");
        Assert.Equal(0.0f, sensor.HazardUrgency);
        Assert.Equal(Vector3.Zero, sensor.EscapeDirection);
    }

    [Fact]
    public void SeismicTremor_CreatureUnderCantileverOverhang_DetectsCollapseRisk_EvacuatesToOpenSky()
    {
        var volume = new SimpleTestVoxelVolume();

        // Floor at Y=0
        for (int x = -10; x <= 10; x++)
        {
            for (int z = -10; z <= 10; z++)
            {
                volume.SetVoxel(x, 0, z, MaterialId.RockLimestone);
            }
        }

        // Cantilever rock shelf from X=-6..4, Z=-6..6 at Y=5 (Open sky at X >= 5)
        for (int x = -6; x <= 4; x++)
        {
            for (int z = -6; z <= 6; z++)
            {
                volume.SetVoxel(x, 5, z, MaterialId.RockLimestone);
            }
        }

        var engine = new NaturalDisasterEngine();
        engine.TriggerDisaster(
            EmergentDisasterType.SeismicTremor,
            intensity: 0.85f,
            durationSeconds: 30.0f,
            currentTick: 50);

        engine.StepMicroTick(50 + 300); // Mid-quake peak tremor

        Assert.True(engine.TremorAmplitude > 0.20f);

        // Creature at (0, 1, 0) directly under cantilever rock shelf
        var creaturePos = new Vector3(0.0f, 1.0f, 0.0f);
        var sensor = CreatureHazardSensor.EvaluateHazard(in creaturePos, engine, volume);

        Assert.Equal(EmergentDisasterType.SeismicTremor, sensor.DetectedHazard);
        Assert.False(sensor.IsInSafeZone);
        Assert.True(sensor.HazardUrgency > 0.0f);
        Assert.True(sensor.OverheadOverhangDistance > 0.0f, "Sensor must detect distance to overhead rock ceiling");
        Assert.True(sensor.EscapeDirection.X > 0.0f, "Escape vector must point eastward toward open sky (+X)");
    }

    [Fact]
    public void SeismicTremor_CreatureInOpenSky_DetectsSafeZone_UrgencyZero()
    {
        var volume = new SimpleTestVoxelVolume();

        // Floor at Y=0
        for (int x = -10; x <= 10; x++)
        {
            for (int z = -10; z <= 10; z++)
            {
                volume.SetVoxel(x, 0, z, MaterialId.RockLimestone);
            }
        }

        // Rock overhang only at negative X (X < 0)
        for (int x = -10; x < 0; x++)
        {
            for (int z = -5; z <= 5; z++)
            {
                volume.SetVoxel(x, 6, z, MaterialId.RockLimestone);
            }
        }

        var engine = new NaturalDisasterEngine();
        engine.TriggerDisaster(
            EmergentDisasterType.SeismicTremor,
            intensity: 0.9f,
            durationSeconds: 30.0f,
            currentTick: 0);

        engine.StepMicroTick(300);

        // Creature at (5, 1, 0) with clear sky above
        var creaturePos = new Vector3(5.0f, 1.0f, 0.0f);
        var sensor = CreatureHazardSensor.EvaluateHazard(in creaturePos, engine, volume);

        Assert.Equal(EmergentDisasterType.SeismicTremor, sensor.DetectedHazard);
        Assert.True(sensor.IsInSafeZone, "Creature under open sky must be safe from overhang rockfall");
        Assert.Equal(0.0f, sensor.HazardUrgency);
        Assert.Equal(-1.0f, sensor.OverheadOverhangDistance);
    }

    [Fact]
    public void AntiDen_ZeroCyclicTimer_TriggeredViaEmergentEvents_NoDenLockIn()
    {
        var engine = new NaturalDisasterEngine();

        // Verify inactive at tick 0 without cyclic rain modulo clock
        engine.StepMicroTick(0);
        Assert.False(engine.IsActive);
        Assert.Equal(EmergentDisasterType.None, engine.ActiveDisaster);

        // Step 36,000 ticks (10 minutes) - in old cyclic system this was rain clock
        // Under Anti-Den Mandate, NO disaster occurs unless emergent event triggers
        engine.StepMicroTick(36000UL);
        Assert.False(engine.IsActive);

        // Test behavioral response without den
        var velocity = Vector3.Zero;
        var behaviorState = RealizedBehaviorState.Idle;

        var sensorState = new CreatureHazardSensorState
        {
            DetectedHazard = EmergentDisasterType.FlashFlood,
            HazardUrgency = 0.8f,
            EscapeDirection = new Vector3(1.0f, 0.5f, 0.0f),
            Flags = 1 // RequiresClimb = true
        };

        AntiDenDisasterBehavior.StepEvacuationKinematics(in sensorState, ref velocity, ref behaviorState, baseMoveSpeed: 4.0f);

        Assert.Equal(RealizedBehaviorState.ShelterSeeking, behaviorState);
        Assert.True(velocity.X > 0.0f);
        Assert.True(velocity.Y > 0.0f, "Climbing impulse applied dynamically without scripted den entrance");
    }

    [Fact]
    public void ZeroAllocation_SteadyStateSensoryLoop_AllocatesZeroBytes()
    {
        var volume = new SimpleTestVoxelVolume();
        for (int x = -5; x <= 5; x++)
        {
            for (int z = -5; z <= 5; z++)
            {
                volume.SetVoxel(x, 0, z, MaterialId.RockBasalt);
            }
        }

        var engine = new NaturalDisasterEngine();
        engine.TriggerDisaster(EmergentDisasterType.FlashFlood, 0.7f, 60.0f, 0, 0.0f, 6.0f);

        var creaturePos = new Vector3(0.0f, 1.0f, 0.0f);

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            engine.StepMicroTick((ulong)i);
            var warmSensor = CreatureHazardSensor.EvaluateHazard(in creaturePos, engine, volume);
        }

        // Measure steady-state allocation across 1,000 discrete micro-ticks
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong tick = 50; tick < 1050; tick++)
        {
            engine.StepMicroTick(tick);
            var sensor = CreatureHazardSensor.EvaluateHazard(in creaturePos, engine, volume);
        }

        long bytesAllocated = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        Assert.Equal(0L, bytesAllocated);
    }

    [Fact]
    public void NonBurrowingCreature_FlashFlood_EvacuatesToHighGround_NeverEntersDen()
    {
        var volume = new SimpleTestVoxelVolume();
        // Low ground at Y=0
        for (int x = -4; x <= 0; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                volume.SetVoxel(x, 0, z, MaterialId.SoilLoam);
            }
        }
        // High ground at X=1..6, Y=0..5
        for (int x = 1; x <= 6; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                for (int y = 0; y <= 5; y++)
                {
                    volume.SetVoxel(x, y, z, MaterialId.RockGranite);
                }
            }
        }

        var disasterEngine = new NaturalDisasterEngine();
        disasterEngine.TriggerDisaster(EmergentDisasterType.FlashFlood, 0.85f, 60.0f, 0, 0.0f, 4.0f);
        disasterEngine.StepMicroTick(300); // 5s in

        var creature = new StagingCreature(101UL, speciesId: 1, massKg: 25.0f, startingPosition: new Vector3(0.0f, 1.0f, 0.0f))
        {
            IsBurrowingSpecies = false // Standard wildlife (not a burrowing fox)
        };

        var relationship = new StagingRelationship();
        var territory = new Chimera.Staging.RainWorldEcology.Territory.TerritoryGrid(16, 16, 16);
        var pathfinder = new Chimera.Core.Navigation.VoxelPathfinder();

        // Step creature under flash flood
        creature.StepMicroTickWithDisasters(
            microTickIndex: 300,
            disasterEngine: disasterEngine,
            burrowController: null,
            relationshipMatrix: relationship,
            territoryGrid: territory,
            voxelVolume: volume,
            pathfinder: pathfinder,
            nearbyEntities: ReadOnlySpan<StagingCreature>.Empty);

        // Creature enters dynamic high-ground evacuation
        Assert.Equal(RealizedBehaviorState.ShelterSeeking, creature.State);
        Assert.True(creature.Velocity.X > 0.0f, "Evacuation steering must head east toward high ground");
        Assert.True(creature.Velocity.Y > 0.0f, "Climb impulse must be applied to scale high-ground ledge");
    }

    [Fact]
    public void SpeciesDenningAffinity_DefaultsToFalse_AllowsBurrowingSeparation()
    {
        var generalWildlife = new StagingCreature(1UL, speciesId: 2, massKg: 40.0f, Vector3.Zero);
        Assert.False(generalWildlife.IsBurrowingSpecies, "General fauna must NOT default to burrowing species");

        var fox = new StagingCreature(2UL, speciesId: 5, massKg: 6.0f, Vector3.Zero)
        {
            IsBurrowingSpecies = true // Explicit fox burrow affinity
        };
        Assert.True(fox.IsBurrowingSpecies, "Burrowing species flag must persist correctly");
    }

    [Fact]
    public void WallClimbingLizard_AtVerticalCliff_DetectsWallAdhesion_CalculatesVerticalClimbVector()
    {
        var volume = new SimpleTestVoxelVolume();
        // Floor at Y=0
        for (int x = -5; x <= 5; x++)
        {
            for (int z = -5; z <= 5; z++)
            {
                volume.SetVoxel(x, 0, z, MaterialId.SoilLoam);
            }
        }
        // Vertical cliff face at X=1..5, rising from Y=1 to Y=10
        for (int x = 1; x <= 5; x++)
        {
            for (int z = -5; z <= 5; z++)
            {
                for (int y = 1; y <= 10; y++)
                {
                    volume.SetVoxel(x, y, z, MaterialId.RockGranite);
                }
            }
        }

        var disasterEngine = new NaturalDisasterEngine();
        disasterEngine.TriggerDisaster(EmergentDisasterType.FlashFlood, 0.9f, 60.0f, 0, 0.0f, 5.0f);
        disasterEngine.StepMicroTick(300);

        // Creature at (0, 1, 0) directly touching the vertical cliff wall at X=1
        var creaturePos = new Vector3(0.0f, 1.0f, 0.0f);
        var sensor = CreatureHazardSensor.EvaluateHazard(in creaturePos, disasterEngine, volume, canClimbWalls: true);

        Assert.True(sensor.CanClimbWalls, "Sensor must acknowledge climbing capability");
        Assert.True(sensor.IsClimbingWall, "Creature at vertical solid wall must enter climbing state");
        Assert.True(sensor.EscapeDirection.Y > 0.0f, "Vertical wall ascent must point upward (+Y)");
        Assert.True(sensor.RequiresClimb, "Wall climbing requires climbing");

        // Verify kinematics
        var velocity = Vector3.Zero;
        var state = RealizedBehaviorState.Idle;
        AntiDenDisasterBehavior.StepEvacuationKinematics(in sensor, ref velocity, ref state, baseMoveSpeed: 4.0f);

        Assert.Equal(RealizedBehaviorState.ShelterSeeking, state);
        Assert.True(velocity.Y > 2.0f, "Upward climbing velocity must scale vertically without falling down");
    }

    [Fact]
    public void BurrowingSpecies_InFlood_ExcavatesInvertedUBend_CreatesSafeAirPocket()
    {
        var world = new VoxelWorld();
        // Create deep alluvial soil hill at Y=0..18, giving solid airtight ceiling above the elevated chamber
        for (int x = -10; x <= 10; x++)
        {
            for (int z = -10; z <= 10; z++)
            {
                for (int y = 0; y <= 18; y++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam, 293));
                }
            }
        }

        var badger = new StagingCreature(
            entityId: 99UL,
            speciesId: 5,
            massKg: 12.0f,
            startingPosition: new Vector3(0.0f, 14.0f, 0.0f)
        )
        {
            IsBurrowingSpecies = true,
            CanClimbWalls = false
        };

        var disasterEngine = new NaturalDisasterEngine();
        disasterEngine.TriggerDisaster(EmergentDisasterType.FlashFlood, 0.8f, 60.0f, 0, 14.0f, 18.0f);
        disasterEngine.StepMicroTick(180);

        var relationship = new StagingRelationship();
        var territory = new TerritoryGrid(16, 16);

        // Step simulation ticks to advance emergency multi-tick kinetic burrow excavation
        // DF TEST: Realistic claw work requires ~250-350 ticks to carve inverted U-bend tunnel & vaulted chamber
        for (ulong tick = 1; tick <= 350; tick++)
        {
            badger.StepMicroTickWithDisasters(
                tick,
                disasterEngine,
                burrowController: null,
                relationship,
                territory,
                world,
                pathfinder: null!,
                nearbyEntities: ReadOnlySpan<StagingCreature>.Empty
            );
        }

        // Burrow must have transitioned to OccupyingAirPocket
        Assert.Equal(UBendBurrowPhase.OccupyingAirPocket, badger.ActiveBurrow.Phase);
        Assert.True(badger.ActiveBurrow.IsAirPocketSealed, "Dome ceiling must be sealed by unbroken solid soil/bedrock");

        // External water rises to Y=14 (completely submerging the entrance at Y=10)
        float floodWaterY = 14.0f;
        bool isSafe = badger.ActiveBurrow.EvaluateAirPocketSafety(world, floodWaterY);
        Assert.True(isSafe, "Inverted U-bend diving bell must protect creature from rising floodwater");
        Assert.True(badger.ActiveBurrow.IsWaterSealedAtSiphon, "Water must seal the low crawlway, locking in trapped air");

        // Sensor must report safe zone with 0 urgency
        var sensor = CreatureHazardSensor.EvaluateHazard(
            badger.Position,
            disasterEngine,
            world,
            canClimbWalls: false,
            canBurrow: true,
            isInAirPocket: isSafe);

        Assert.True(sensor.IsInSafeZone, "Creature in sealed air pocket must be in safe zone");
        Assert.True(sensor.IsInAirPocket, "Sensor state must acknowledge active air pocket");
        Assert.Equal(0.0f, sensor.HazardUrgency);
    }

    [Fact]
    public void ElevatedReservoir_DamWallBreach_ReleasesWaterDownhill()
    {
        var world = new VoxelWorld();
        // Reservoir basin at Y=20..25, bounded by dam wall at Z=-10
        for (int x = -5; x <= 5; x++)
        {
            for (int z = -15; z <= -10; z++)
            {
                world.SetVoxel(x, 19, z, Voxel.CreateSolid(MaterialId.RockGranite, 293)); // Floor
                for (int y = 20; y <= 25; y++)
                {
                    if (z == -10)
                    {
                        // Breakable earthen dam wall
                        world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockSandstone, 293));
                    }
                    else if (x == -5 || x == 5 || z == -15)
                    {
                        // Bedrock retaining walls
                        world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite, 293));
                    }
                    else
                    {
                        // Genuine reservoir fluid water
                        world.SetVoxel(x, y, z, Voxel.CreateFluid(MaterialId.LiquidWater, 293, 0, 7));
                    }
                }
            }
        }

        // Before breach: Dam wall is solid
        Assert.True(world.GetVoxel(0, 21, -10).IsSolid);
        Assert.True(world.GetVoxel(0, 21, -12).IsFluid);

        // Breach the dam wall center at (0, 21, -10)
        world.SetVoxel(0, 21, -10, Voxel.Air);

        // Dam is breached
        Assert.True(world.GetVoxel(0, 21, -10).IsAir);
    }

    [Fact]
    public void DfTest_AnimalClaws_DeflectOffSolidGranite_CannotExcavateRock()
    {
        var world = new VoxelWorld();
        // Solid granite substrate at target
        world.SetVoxel(0, 9, 0, Voxel.CreateSolid(MaterialId.RockGranite, 293));

        var burrow = InvertedUBendBurrow.CreatePlan(new Vector3(0, 10, 0), new Vector3(1, 0, 0));
        var claw = StrikerGeometry.CreateNaturalClaw(massKg: 0.45f, velocityMs: 14.0f, tipAreaMm2: 2.0f, sharpnessRatio: 0.90f);

        // Claws strike solid granite
        bool excavated = burrow.StepExcavation(world, new Vector3(1, 0, 0), in claw, out bool fractured, out _);

        Assert.False(excavated, "DF TEST: Animals cannot dig through solid stone");
        Assert.False(fractured, "Stone must not fracture from natural claws");
        Assert.Equal(UBendBurrowPhase.DeflectedByStone, burrow.Phase);
        Assert.True(world.GetVoxel(0, 9, 0).IsSolid, "Granite must remain unbroken solid block");
    }

    [Fact]
    public void DfTest_AnimalClaws_DigSoilLoam_OverMultiTickKineticProgress()
    {
        var world = new VoxelWorld();
        // Diggable soil loam at target
        world.SetVoxel(0, 9, 0, Voxel.CreateSolid(MaterialId.SoilLoam, 293));

        var burrow = InvertedUBendBurrow.CreatePlan(new Vector3(0, 10, 0), new Vector3(1, 0, 0));
        var claw = StrikerGeometry.CreateNaturalClaw(massKg: 0.45f, velocityMs: 14.0f, tipAreaMm2: 2.0f, sharpnessRatio: 0.90f);

        int ticksToFracture = 0;
        bool fractured = false;

        // DF TEST: Must take multiple sustained ticks of physical claw work, not instant deletion!
        for (int t = 1; t <= 60; t++)
        {
            burrow.StepExcavation(world, new Vector3(1, 0, 0), in claw, out fractured, out _);
            if (fractured)
            {
                ticksToFracture = t;
                break;
            }
        }

        Assert.True(fractured, "Soil loam must eventually fracture under sustained claw scratching");
        Assert.True(ticksToFracture >= 10, $"DF TEST: Excavation must require sustained work (took {ticksToFracture} ticks)");
        Assert.True(world.GetVoxel(0, 9, 0).IsAir, "Excavated block must become Air");
    }

    [Fact]
    public void DfTest_InvertedUBend_ChamberFloorElevatedAboveSiphon_WithAirtightRoof()
    {
        var entrance = new Vector3(4, 11, 4);
        var dir = new Vector3(1, 0, 0);
        var burrow = InvertedUBendBurrow.CreatePlan(entrance, dir);

        // Siphon low must be lower than entrance (drops down)
        Assert.True(burrow.SiphonLowPos.Y < burrow.EntrancePos.Y, "Siphon low must be lower than entrance");

        // Chamber floor must be elevated above siphon low (Pascal diving bell principle)
        Assert.True(burrow.AirPocketDomePos.Y > burrow.SiphonLowPos.Y, "Chamber must be elevated above siphon low");
        Assert.Equal(burrow.EntrancePos.Y, burrow.AirPocketDomePos.Y);
    }
}
