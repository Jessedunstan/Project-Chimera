using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using StagingCreature = Chimera.Staging.RainWorldEcology.Behavior.DynamicCreatureStateMachine;
using StagingRelationship = Chimera.Staging.RainWorldEcology.Behavior.UnmanagedRelationshipMatrix;
using Chimera.Staging.RainWorldEcology.Behavior;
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
}
