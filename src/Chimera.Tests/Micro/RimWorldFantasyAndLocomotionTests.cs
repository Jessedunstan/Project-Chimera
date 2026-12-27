using System;
using System.Numerics;
using Xunit;
using Chimera.Core.Navigation;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Voxels;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Kinematics;
using Chimera.Core.Micro.Perception;
using Chimera.Core.Micro.AI;

namespace Chimera.Tests.Micro;

public class RimWorldFantasyAndLocomotionTests
{
    // ==========================================
    // 1. RUNIC AUGMENTATIONS & PROSTHETICS
    // ==========================================

    [Fact]
    public void RunicAugmentationRegistry_ReturnsCorrectHighFantasyGrafts()
    {
        // 1. Living wood peg leg
        var pegLeg = RunicAugmentationRegistry.GetDef(RunicAugmentationKind.IronwoodPegLeg);
        Assert.Equal("Ironwood Peg Leg", pegLeg.Name);
        Assert.Equal(0.60f, pegLeg.EfficiencyMultiplier);
        Assert.Equal(PawnBodyPartIndex.LeftLeg, pegLeg.TargetPart);

        // 2. Dwarven Clockwork Arm
        var clockworkArm = RunicAugmentationRegistry.GetDef(RunicAugmentationKind.DwarvenClockworkArm);
        Assert.Equal("Dwarven Clockwork Arm", clockworkArm.Name);
        Assert.Equal(1.00f, clockworkArm.EfficiencyMultiplier);

        // 3. Mythril Runic Spine (surpasses natural human baseline)
        var runicSpine = RunicAugmentationRegistry.GetDef(RunicAugmentationKind.MythrilRunicSpine);
        Assert.True(runicSpine.EfficiencyMultiplier > 1.0f);
        Assert.Equal(PawnBodyPartIndex.Spine, runicSpine.TargetPart);

        // 4. Dragon-Eye Jewel (enhanced sight)
        var dragonEye = RunicAugmentationRegistry.GetDef(RunicAugmentationKind.DragonEyeJewel);
        Assert.Equal(1.35f, dragonEye.EfficiencyMultiplier);
    }

    // ==========================================
    // 2. FANTASY ALCHEMICAL ELIXIRS & BREWS
    // ==========================================

    [Fact]
    public void FantasyAlchemicalRegistry_ProvidesThematicDraughts()
    {
        // 1. Dwarven Malt Ale (Alcohol equivalent)
        var ale = FantasyAlchemicalRegistry.GetDef(FantasySubstanceKind.DwarvenAle);
        Assert.True(ale.ImmediateJoyBoost > 0.0f);
        Assert.True(ale.PainReductionFactor < 1.0f); // Reduces pain
        Assert.True(ale.MoveSpeedMultiplier < 1.0f); // Mild motor impairment

        // 2. Berserker Draught (Go-Juice equivalent)
        var berserk = FantasyAlchemicalRegistry.GetDef(FantasySubstanceKind.BerserkerDraught);
        Assert.Equal(0.10f, berserk.PainReductionFactor); // 90% pain reduction!
        Assert.Equal(1.35f, berserk.MoveSpeedMultiplier); // 35% speed boost!
        Assert.True(berserk.Addictiveness > 0.10f);

        // 3. Cinder Tincture (Wake-Up equivalent)
        var cinder = FantasyAlchemicalRegistry.GetDef(FantasySubstanceKind.CinderTincture);
        Assert.True(cinder.ImmediateRestBoost > 0.50f);
        Assert.True(cinder.WorkSpeedMultiplier > 1.0f);
    }

    // ==========================================
    // 3. UNIFIED 3D HUMANOID LOCOMOTION
    // ==========================================

    [Fact]
    public void UnifiedHumanoidLocomotion_Navigates3DPathAndCalculatesLimbSwing()
    {
        // Setup flat 3D voxel terrain with floor at Y=0
        var world = new VoxelWorld();
        for (int x = -10; x <= 10; x++)
        {
            for (int z = -10; z <= 10; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        var pathfinder = new VoxelPathfinder();
        var locomotion = new UnifiedHumanoidLocomotionEngine();
        var health = PawnHealthSet.CreateFresh();

        Vector3 start = new Vector3(0.5f, 1.0f, 0.5f);
        Vector3 goal = new Vector3(5.5f, 1.0f, 0.5f);

        bool pathFound = locomotion.RequestPath(pathfinder, world, start, goal, currentTick: 100);
        Assert.True(pathFound);
        Assert.True(locomotion.HasActivePath);

        Vector3 currentPos = start;
        Vector3 currentVel = Vector3.Zero;

        // Step 30 micro-ticks (0.5 seconds @ 60Hz)
        for (ulong tick = 1; tick <= 30; tick++)
        {
            bool moved = locomotion.StepMicroTick(
                tick,
                world,
                in health,
                ref currentPos,
                ref currentVel,
                out float legSwing,
                out float armSwing);

            Assert.True(moved);
            Assert.True(currentVel.Length() > 0.0f);
            Assert.True(MathF.Abs(legSwing) > 0.0f);
        }

        // Current position has advanced along X towards goal
        Assert.True(currentPos.X > start.X);

        // Paralyzed pawn cannot move
        health.AmputatePart(PawnBodyPartIndex.Spine);
        bool paralyzedMoved = locomotion.StepMicroTick(
            31,
            world,
            in health,
            ref currentPos,
            ref currentVel,
            out _,
            out _);

        Assert.False(paralyzedMoved);
        Assert.Equal(Vector3.Zero, currentVel);
    }

    // ==========================================
    // 4. 3D VOXEL JOB DRIVER & UTILITY
    // ==========================================

    [Fact]
    public void PawnJobDriver3D_EvaluatesUtilityAndFulfillsNeedsUponArrival()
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
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(2.5f, 1.0f, 0.5f) };
        stockpile.Deposit(MaterialId.FloraPlumpHelmet, 2);
        var jobDriver = new PawnJobDriver3D { Stockpile = stockpile };
        var health = PawnHealthSet.CreateFresh();
        var needTracker = new PawnNeedTracker(entityId: 900);
        var breakSystem = new AdvancedMentalBreakSystem();

        // 1. High hunger urgency (saturation = 0.10)
        needTracker.FoodSaturation = 0.10f;
        PawnJobKind job = jobDriver.EvaluateHighestPriorityJob(needTracker, breakSystem, out float utility);
        Assert.Equal(PawnJobKind.SeekFood, job);
        Assert.True(utility > 0.80f);

        // 2. Start job towards stockpile food at (2.5, 1, 0.5)
        Vector3 start = new Vector3(0.5f, 1.0f, 0.5f);
        Vector3 foodGoal = new Vector3(2.5f, 1.0f, 0.5f);
        bool started = jobDriver.StartJob(PawnJobKind.SeekFood, foodGoal, pathfinder, world, start, currentTick: 1);
        Assert.True(started);

        Vector3 pos = start;
        Vector3 vel = Vector3.Zero;

        // Step micro-ticks until arrival
        for (ulong tick = 1; tick <= 120; tick++)
        {
            jobDriver.StepJobMicroTick(tick, world, in health, needTracker, ref pos, ref vel, out _, out _);
            if (jobDriver.CurrentJob == PawnJobKind.Idle)
            {
                break; // Reached goal and completed!
            }
        }

        // Real food item was consumed from stockpile, hunger fulfilled!
        Assert.Equal(PawnJobKind.Idle, jobDriver.CurrentJob);
        Assert.Equal(1, stockpile.GetUnits(MaterialId.FloraPlumpHelmet));
        Assert.True(needTracker.FoodSaturation >= 0.85f);
    }

    // ==========================================
    // 5. SENSORY PERCEPTION & LINE-OF-SIGHT
    // ==========================================

    [Fact]
    public void PawnSensoryPerception_LineOfSight_RespectsObstaclesAndDragonEye()
    {
        var world = new VoxelWorld();
        var health = PawnHealthSet.CreateFresh();

        Vector3 eyePos = new Vector3(0.5f, 1.6f, 0.5f);
        Vector3 forward = new Vector3(0, 0, 1);
        Vector3 targetPos = new Vector3(0.5f, 1.6f, 10.5f);

        // 1. Clear line of sight in daylight -> visible
        bool visibleClear = PawnSensoryPerception.CanPawnSeeTarget(world, eyePos, forward, targetPos, in health, ambientLux: 1.0f);
        Assert.True(visibleClear);

        // 2. Solid wall placed at z=5 occludes line of sight
        world.SetVoxel(0, 1, 5, Voxel.CreateSolid(MaterialId.RockLimestone));
        bool occluded = PawnSensoryPerception.CanPawnSeeTarget(world, eyePos, forward, targetPos, in health, ambientLux: 1.0f);
        Assert.False(occluded);

        // Clear the wall
        world.SetVoxel(0, 1, 5, Voxel.Air);

        // 3. Darkness restricts vision distance to 5m (target is at 10m -> invisible)
        bool invisibleInDark = PawnSensoryPerception.CanPawnSeeTarget(world, eyePos, forward, targetPos, in health, ambientLux: 0.05f, hasDragonEye: false);
        Assert.False(invisibleInDark);

        // 4. Equipped with Dragon-Eye infravision jewel -> pierces darkness up to 25m!
        bool visibleWithDragonEye = PawnSensoryPerception.CanPawnSeeTarget(world, eyePos, forward, targetPos, in health, ambientLux: 0.05f, hasDragonEye: true);
        Assert.True(visibleWithDragonEye);
    }

    [Fact]
    public void PawnSensoryPerception_ObservesEventsAndPushesMemories()
    {
        var world = new VoxelWorld();
        var health = PawnHealthSet.CreateFresh();
        var memoryPool = new ThoughtMemoryPool();

        var normalProfile = TraitPsychologyProfile.CreateDefault();
        var bloodlustProfile = TraitPsychologyProfile.CreateDefault();
        bloodlustProfile.AddTrait(PawnTraitFlags.Bloodlust);

        Vector3 eyePos = new Vector3(0.5f, 1.6f, 0.5f);
        Vector3 forward = new Vector3(0, 0, 1);

        // Hostile enemy dies 5m ahead
        var events = new ObservedEventRecord[]
        {
            new(ObservedEventKind.CreatureDied, new Vector3(0.5f, 1.0f, 5.5f), targetId: 99, isHostile: true)
        };

        // Bloodlust pawn rejoices (+12 mood)
        PawnSensoryPerception.ObserveEvents(world, eyePos, forward, events, in health, in bloodlustProfile, memoryPool, currentTick: 1000);
        float offset = memoryPool.GetAggregateMoodOffset(1000);
        Assert.True(offset > 10.0f);
    }

    // ==========================================
    // 6. HIGH-FANTASY IDEOLIGION & FAITHS
    // ==========================================

    [Fact]
    public void PawnFaithProfile_EvaluatesDogmaAndCompatibility()
    {
        var sunDevoteeA = new PawnFaithProfile { Meme = FaithMemeKind.SunlightPurity, Devotion = 1.0f };
        var sunDevoteeB = new PawnFaithProfile { Meme = FaithMemeKind.SunlightPurity, Devotion = 1.0f };
        var bloodCultist = new PawnFaithProfile { Meme = FaithMemeKind.BloodTribe, Devotion = 1.0f };

        // Mutual faith compatibility
        float harmonious = PawnFaithProfile.CalculateCompatibility(in sunDevoteeA, in sunDevoteeB);
        Assert.Equal(1.0f, harmonious);

        // Opposing heresy compatibility
        float heretical = PawnFaithProfile.CalculateCompatibility(in sunDevoteeA, in bloodCultist);
        Assert.Equal(-1.0f, heretical);

        // Sunlight purity devotee gains contentment in bright sun
        var sunContext = new PawnEnvironmentContext
        {
            AmbientLux = 0.90f,
            DayHour = 12.0f,
            Outdoors01 = 1.0f
        };
        float sunMood = sunDevoteeA.EvaluateFaithMoodOffset(in sunContext);
        Assert.Equal(6.0f, sunMood, 1);
    }
}
