using System;
using System.Numerics;
using System.Text.Json;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Hazards;
using Chimera.Core.Ecology.Perception;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Genetics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Perception;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Granular;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Core.Psychology;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;

namespace Chimera.Tests;

/// <summary>
/// Independent verification suite (Invariant VI) for Phase B graduated Chimera.Core subsystems:
/// Ecology/Hazards, Psychology/Perception, Genetics, Physics/Granular, and Macro Anatomy/AssetStudio.
/// Verifies both runtime behavioral correctness and 0-byte steady-state GC allocations.
/// </summary>
public sealed class PhaseBGraduatedSystemsTests
{
    // =========================================================================
    // 1. ECOLOGY & HAZARDS
    // =========================================================================

    [Fact]
    public void NaturalDisasterEngine_FlashFloodAndSeismicTremor_EvolveAndClearWithZeroGc()
    {
        var engine = new NaturalDisasterEngine();
        Assert.False(engine.IsActive);

        engine.TriggerDisaster(
            EmergentDisasterType.FlashFlood,
            intensity: 0.9f,
            durationSeconds: 60.0f,
            currentTick: 1000,
            baselineWaterY: 0.0f,
            peakWaterY: 12.0f);

        Assert.True(engine.IsActive);
        engine.StepMicroTick(1000 + 1800); // midpoint (sin(pi/2) = 1.0)
        Assert.True(engine.FloodWaterLevelY > 8.0f);
        Assert.True(engine.FloodSurgeVelocity > 0.0f);
        Assert.True(engine.BarometricPressureKpa < NaturalDisasterEngine.BaselineBarometricKpa);

        engine.TriggerDisaster(EmergentDisasterType.ViolentEarthquake, intensity: 0.95f, durationSeconds: 40.0f, currentTick: 5000);
        engine.StepMicroTick(5000 + 1200);
        Assert.True(engine.TremorAmplitude > CreatureHazardSensor.SeismicSensingThreshold);
        Assert.True(engine.StructuralCollapseRiskModifier > 1.5f);
        Assert.True(engine.Severity >= DisasterSeverity.Critical);

        // Zero-GC steady-state ticks
        for (ulong i = 0; i < 10; i++) engine.StepMicroTick(5000 + 1200 + i);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong i = 10; i < 210; i++)
        {
            engine.StepMicroTick(5000 + 1200 + i);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);

        engine.ClearDisaster();
        Assert.False(engine.IsActive);
        Assert.Equal(EmergentDisasterType.None, engine.ActiveDisaster);
    }

    [Fact]
    public void CreatureHazardSensorAndAntiDenDisasterBehavior_FloodClimbAndSeismicEscape_ZeroGc()
    {
        var world = new VoxelWorld();
        // Flat floor at y=0, high granite ridge at x=12, z=10 up to y=7
        for (int x = 4; x <= 16; x++)
        {
            for (int z = 4; z <= 16; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        for (int y = 1; y <= 7; y++)
        {
            world.SetVoxel(12, y, 10, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        // Flood active: water at y=6
        var disaster = new NaturalDisasterEngine();
        disaster.TriggerDisaster(EmergentDisasterType.FlashFlood, 1.0f, 60.0f, 100, baselineWaterY: 0.0f, peakWaterY: 8.0f);
        disaster.StepMicroTick(100 + 1800);

        Vector3 creaturePos = new(10.5f, 1.5f, 10.5f);
        CreatureHazardSensorState floodSensor = CreatureHazardSensor.EvaluateHazard(
            in creaturePos, disaster, world, canClimbWalls: true);

        Assert.False(floodSensor.IsInSafeZone);
        Assert.Equal(EmergentDisasterType.FlashFlood, floodSensor.DetectedHazard);
        Assert.True(floodSensor.HazardUrgency > 0.5f);
        Assert.True(floodSensor.EscapeDirection.Y > 0.3f);
        Assert.True(floodSensor.RequiresClimb);

        Vector3 velocity = Vector3.Zero;
        RealizedBehaviorState state = RealizedBehaviorState.Idle;
        AntiDenDisasterBehavior.StepEvacuationKinematics(in floodSensor, ref velocity, ref state, baseMoveSpeed: 4.0f);

        Assert.Equal(RealizedBehaviorState.ShelterSeeking, state);
        Assert.True(velocity.Y > 0.0f);

        // Safe state resets ShelterSeeking -> Idle and halts vertical climb
        CreatureHazardSensorState safeSensor = CreatureHazardSensorState.Safe;
        AntiDenDisasterBehavior.StepEvacuationKinematics(in safeSensor, ref velocity, ref state, baseMoveSpeed: 4.0f);
        Assert.Equal(RealizedBehaviorState.Idle, state);
        Assert.Equal(0.0f, velocity.Y);

        // Seismic overhang detection: roof above (10,1,10), open sky at (11..12,*,10)
        for (int x = 8; x <= 10; x++)
        {
            world.SetVoxel(x, 6, 10, Voxel.CreateSolid(MaterialId.RockGranite));
        }
        disaster.TriggerDisaster(EmergentDisasterType.SeismicTremor, 0.9f, 40.0f, 3000);
        disaster.StepMicroTick(3000 + 1200);

        Vector3 underRoof = new(10.5f, 1.5f, 10.5f);
        CreatureHazardSensorState seismicSensor = CreatureHazardSensor.EvaluateHazard(in underRoof, disaster, world);
        Assert.False(seismicSensor.IsInSafeZone);
        Assert.True(seismicSensor.OverheadOverhangDistance > 0.0f);
        Assert.True(seismicSensor.EscapeDirection.X > 0.5f, "Must direct creature horizontally toward open sky at +X.");

        Vector3 openSky = new(13.5f, 1.5f, 10.5f);
        CreatureHazardSensorState openSensor = CreatureHazardSensor.EvaluateHazard(in openSky, disaster, world);
        Assert.True(openSensor.IsInSafeZone);

        // Zero-GC steady-state check
        for (int i = 0; i < 5; i++)
        {
            var s = CreatureHazardSensor.EvaluateHazard(in creaturePos, disaster, world, canClimbWalls: true);
            AntiDenDisasterBehavior.StepEvacuationKinematics(in s, ref velocity, ref state, 4.0f);
        }
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            var s = CreatureHazardSensor.EvaluateHazard(in creaturePos, disaster, world, canClimbWalls: true);
            AntiDenDisasterBehavior.StepEvacuationKinematics(in s, ref velocity, ref state, 4.0f);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void InvertedUBendBurrow_ExcavatesSoilAndDeflectsOnStone_WithAirPocketSafetyAndZeroGc()
    {
        var world = new VoxelWorld();
        // Fill soil bank around (10..16, 6..13, 8..12) so roof at y=12 (AirPocketDomePos.Y + 2) is solid soil
        for (int x = 8; x <= 16; x++)
        {
            for (int y = 6; y <= 13; y++)
            {
                for (int z = 8; z <= 12; z++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                }
            }
        }

        var burrow = InvertedUBendBurrow.CreatePlan(new Vector3(10, 10, 10), new Vector3(1, 0, 0));
        var claw = StrikerGeometry.CreateNaturalClaw(0.45f, 14.0f, 2.0f, 0.90f);

        // Warmup + measure steady-state excavation ticks (non-fracture ticks)
        burrow.StepExcavation(world, new Vector3(1, 0, 0), in claw, out _, out _);
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
        {
            burrow.StepExcavation(world, new Vector3(1, 0, 0), in claw, out _, out _);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);

        // Complete all 10 blueprint excavation steps
        int ticks = 0;
        while (burrow.Phase != UBendBurrowPhase.OccupyingAirPocket && ticks < 2000)
        {
            burrow.StepExcavation(world, new Vector3(1, 0, 0), in claw, out _, out _);
            ticks++;
        }

        Assert.Equal(UBendBurrowPhase.OccupyingAirPocket, burrow.Phase);
        Assert.True(burrow.IsAirPocketSealed);
        Assert.True(burrow.EvaluateAirPocketSafety(world, externalFloodWaterY: 10.5f));
        Assert.True(burrow.IsWaterSealedAtSiphon);

        // Zero-GC on EvaluateAirPocketSafety
        long safeGcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            _ = burrow.EvaluateAirPocketSafety(world, 10.5f);
        }
        long safeGcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, safeGcAfter - safeGcBefore);

        // Stone deflection invariant (Law XI: claws cannot dig granite)
        world.SetVoxel(10, 9, 10, Voxel.CreateSolid(MaterialId.RockGranite));
        var stoneBurrow = InvertedUBendBurrow.CreatePlan(new Vector3(10, 10, 10), new Vector3(1, 0, 0));
        bool modified = stoneBurrow.StepExcavation(world, new Vector3(1, 0, 0), in claw, out bool fractured, out _);
        Assert.False(modified);
        Assert.False(fractured);
        Assert.Equal(UBendBurrowPhase.DeflectedByStone, stoneBurrow.Phase);
    }

    [Fact]
    public void TroglodyteSensoryEvaluator_DetectsTowerCapWaterAndSolidBank_WithZeroGc()
    {
        var world = new VoxelWorld();
        for (int x = 6; x <= 18; x++)
        {
            for (int z = 6; z <= 14; z++)
            {
                world.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        // Water pool at (10, 5, 10)
        world.SetVoxel(10, 5, 10, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7));
        // Dry solid bank adjacent at (13, 5, 10)
        world.SetVoxel(13, 5, 10, Voxel.CreateSolid(MaterialId.SoilLoam));
        // TowerCap trunk at (14, 5..9, 10) + spore cap at y=10
        for (int y = 5; y <= 9; y++)
        {
            world.SetVoxel(14, y, 10, Voxel.CreateSolid(MaterialId.WoodTowerCap));
        }
        world.SetVoxel(14, 10, 10, Voxel.CreateSolid(MaterialId.FloraSporeCap));

        Vector3 searchOrigin = new(10.5f, 5.2f, 10.5f);
        Assert.True(TroglodyteSensoryEvaluator.FindNearestTowerCapStem(in searchOrigin, world, 10, out Vector3 trunkBase, out float canopyTopY));
        Assert.Equal(14.5f, trunkBase.X, 0.01f);
        Assert.Equal(10.5f, canopyTopY, 0.01f);

        Vector3 nearTrunk = new(13.5f, 6.0f, 10.5f);
        Assert.True(TroglodyteSensoryEvaluator.IsAdjacentToTowerCapStem(in nearTrunk, world, out _));

        Vector3 onCanopy = new(14.5f, 10.5f, 10.5f);
        Assert.True(TroglodyteSensoryEvaluator.IsInFloraSporeCapCanopy(in onCanopy, world));

        TroglodyteSensoryEvaluator.SampleSubterraneanWater(in searchOrigin, world, floodLevelY: 0f, out float submersion, out float surfaceY, out bool inWater);
        Assert.True(inWater);
        Assert.True(submersion > 0.3f);
        Assert.Equal(6.0f, surfaceY, 0.01f);

        Assert.True(TroglodyteSensoryEvaluator.FindNearestSolidBank(in searchOrigin, world, 6, out Vector3 bankPos));
        Assert.True(bankPos.Y >= 5.0f);

        // Zero-GC steady state across all sensory probes
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            TroglodyteSensoryEvaluator.FindNearestTowerCapStem(in searchOrigin, world, 8, out _, out _);
            TroglodyteSensoryEvaluator.IsAdjacentToTowerCapStem(in nearTrunk, world, out _);
            TroglodyteSensoryEvaluator.IsInFloraSporeCapCanopy(in onCanopy, world);
            TroglodyteSensoryEvaluator.SampleSubterraneanWater(in searchOrigin, world, 0f, out _, out _, out _);
            TroglodyteSensoryEvaluator.FindNearestSolidBank(in searchOrigin, world, 5, out _);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    // =========================================================================
    // 2. PSYCHOLOGY & PERCEPTION
    // =========================================================================

    [Fact]
    public void FantasyProstheticCraftingAndSurgeryEngine_RecipesAndSurgicalOutcomes_ZeroGc()
    {
        var armRecipe = FantasyProstheticCraftingAndSurgeryEngine.GetRecipe(RunicAugmentationKind.DwarvenClockworkArm);
        Assert.Equal(CraftingWorkstationType.DwarvenForge, armRecipe.RequiredStation);
        Assert.True(armRecipe.RequiredMetalBars > 0);
        Assert.True(armRecipe.RequiredRunicShards > 0);

        var eyeRecipe = FantasyProstheticCraftingAndSurgeryEngine.GetRecipe(RunicAugmentationKind.DragonEyeJewel);
        Assert.Equal(CraftingWorkstationType.RunicAltar, eyeRecipe.RequiredStation);

        var success = FantasyProstheticCraftingAndSurgeryEngine.EvaluateSurgicalInstallation(
            RunicAugmentationKind.DwarvenClockworkArm,
            doctorMedicalSkill: 18.0f,
            doctorManipulation: 1.0f,
            doctorSight: 1.0f,
            roomSanitation: 0.95f,
            ambientLux: 0.90f,
            isPatientSedated: true,
            rollZeroToOne: 0.10f);

        Assert.True(success.IsSuccess);
        Assert.Equal(RunicAugmentationKind.DwarvenClockworkArm, success.InstalledKind);
        Assert.False(success.PartCatastrophicallyDamaged);

        var botch = FantasyProstheticCraftingAndSurgeryEngine.EvaluateSurgicalInstallation(
            RunicAugmentationKind.TrollBloodHeartGraft,
            doctorMedicalSkill: 2.0f,
            doctorManipulation: 0.5f,
            doctorSight: 0.5f,
            roomSanitation: 0.1f,
            ambientLux: 0.2f,
            isPatientSedated: false,
            rollZeroToOne: 0.98f);

        Assert.False(botch.IsSuccess);
        Assert.True(botch.PartCatastrophicallyDamaged);
        Assert.True(botch.BleedRateInflictedMlPerTick > success.BleedRateInflictedMlPerTick);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            _ = FantasyProstheticCraftingAndSurgeryEngine.GetRecipe(RunicAugmentationKind.MythrilRunicSpine);
            _ = FantasyProstheticCraftingAndSurgeryEngine.EvaluateSurgicalInstallation(
                RunicAugmentationKind.DwarvenClockworkArm, 15f, 1f, 1f, 0.9f, 0.9f, true, 0.2f);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void AlchemicalPharmacokineticsEngine_TwoCompartmentTransferToleranceAndWithdrawal_ZeroGc()
    {
        var state = PawnAlchemicalState.CreateClean();
        AlchemicalPharmacokineticsEngine.IngestDose(ref state, FantasySubstanceKind.DwarvenAle, doseStrength: 1.0f, currentTick: 100);
        Assert.Equal(1.0f, state.BloodConcentration, 0.01f);

        for (int i = 0; i < 600; i++)
        {
            AlchemicalPharmacokineticsEngine.Step(ref state, deltaSeconds: 1.0f);
        }

        Assert.True(state.TissueConcentration > 0.10f, "Blood-to-tissue capillary transfer must saturate tissue.");
        Assert.True(state.BloodConcentration < 1.0f, "Renal + transfer clearance must reduce blood concentration.");

        AlchemicalPharmacokineticsEngine.EvaluateActiveEffects(
            in state,
            out float painReduction,
            out float joyBoost,
            out _,
            out _,
            out float withdrawalPenalty);

        Assert.True(painReduction < 1.0f);
        Assert.True(joyBoost > 0.0f);
        Assert.Equal(0.0f, withdrawalPenalty);

        // Induce addiction & withdrawal with MoonDust
        var addict = PawnAlchemicalState.CreateClean();
        for (int d = 0; d < 5; d++)
        {
            AlchemicalPharmacokineticsEngine.IngestDose(ref addict, FantasySubstanceKind.MoonDust, 1.0f, 100 + d);
        }
        Assert.True(addict.IsAddicted);
        addict.BloodConcentration = 0.0f;
        for (int i = 0; i < 2000; i++)
        {
            AlchemicalPharmacokineticsEngine.Step(ref addict, 1.0f);
        }
        AlchemicalPharmacokineticsEngine.EvaluateActiveEffects(in addict, out _, out _, out _, out _, out float wdPenalty);
        Assert.True(wdPenalty < -1.0f, "Addicted pawn cleared of blood concentration must suffer withdrawal mood penalty.");

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            AlchemicalPharmacokineticsEngine.Step(ref state, 1.0f / 60.0f);
            AlchemicalPharmacokineticsEngine.EvaluateActiveEffects(in state, out _, out _, out _, out _, out _);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void IdeoligionStorytellerCoupler_CensusEntropyAndMartyrdomModifiers_ZeroGc()
    {
        Span<PawnFaithProfile> diverse = stackalloc PawnFaithProfile[]
        {
            new() { Meme = FaithMemeKind.SunlightPurity, Devotion = 0.8f },
            new() { Meme = FaithMemeKind.EarthForge, Devotion = 0.8f },
            new() { Meme = FaithMemeKind.TreeWeaver, Devotion = 0.8f },
            new() { Meme = FaithMemeKind.BloodTribe, Devotion = 0.8f }
        };

        Span<PawnFaithProfile> homogeneous = stackalloc PawnFaithProfile[]
        {
            new() { Meme = FaithMemeKind.EarthForge, Devotion = 0.95f },
            new() { Meme = FaithMemeKind.EarthForge, Devotion = 0.90f },
            new() { Meme = FaithMemeKind.EarthForge, Devotion = 0.85f },
            new() { Meme = FaithMemeKind.EarthForge, Devotion = 0.92f }
        };

        var diverseCensus = IdeoligionStorytellerCoupler.ComputeCensus(diverse);
        var earthCensus = IdeoligionStorytellerCoupler.ComputeCensus(homogeneous);

        Assert.True(diverseCensus.HereticalEntropy > earthCensus.HereticalEntropy);
        Assert.Equal(FaithMemeKind.EarthForge, earthCensus.DominantMeme);
        Assert.True(earthCensus.MartyrdomConviction > 0.7f);

        var diverseMods = IdeoligionStorytellerCoupler.EvaluateStorytellerModifiers(in diverseCensus);
        var earthMods = IdeoligionStorytellerCoupler.EvaluateStorytellerModifiers(in earthCensus);

        Assert.True(diverseMods.SocialFightRiskMultiplier > 1.0f);
        Assert.True(earthMods.MentalBreakResistanceMultiplier < 0.85f);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            var c = IdeoligionStorytellerCoupler.ComputeCensus(homogeneous);
            _ = IdeoligionStorytellerCoupler.EvaluateStorytellerModifiers(in c);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void PawnSensoryPerception_VisionOcclusionDarkvisionHearingAndEvents_ZeroGc()
    {
        var world = new VoxelWorld();
        // Pre-allocate chunks cleanly with air floor
        for (int x = 0; x <= 20; x++)
        {
            world.SetVoxel(x, 0, 10, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        var health = PawnHealthSet.CreateFresh();
        Vector3 eyePos = new(2.5f, 2.0f, 10.5f);
        Vector3 forward = Vector3.UnitX;
        Vector3 targetPos = new(14.5f, 2.0f, 10.5f);

        // Open daylight visibility
        Assert.True(PawnSensoryPerception.CanPawnSeeTarget(world, eyePos, forward, targetPos, in health, ambientLux: 1.0f));
        // Pitch darkness limits range to DarknessVisionDistance (5m) unless DragonEye is equipped
        Assert.False(PawnSensoryPerception.CanPawnSeeTarget(world, eyePos, forward, targetPos, in health, ambientLux: 0.05f, hasDragonEye: false));
        Assert.True(PawnSensoryPerception.CanPawnSeeTarget(world, eyePos, forward, targetPos, in health, ambientLux: 0.05f, hasDragonEye: true));

        // Stone wall blocks line of sight
        for (int y = 1; y <= 4; y++)
        {
            world.SetVoxel(8, y, 10, Voxel.CreateSolid(MaterialId.RockGranite));
        }
        Assert.False(PawnSensoryPerception.CanPawnSeeTarget(world, eyePos, forward, targetPos, in health, ambientLux: 1.0f, hasDragonEye: true));

        // Hearing test (open vs attenuated)
        Assert.True(PawnSensoryPerception.CanPawnHearSound(world, eyePos, new Vector3(6.5f, 2.0f, 10.5f), 2.0f, in health));

        // Event observation populates ThoughtMemoryPool
        var profile = TraitPsychologyProfile.CreateDefault();
        profile.AddTrait(PawnTraitFlags.Pyromaniac);
        var memoryPool = new ThoughtMemoryPool();
        ReadOnlySpan<ObservedEventRecord> events = stackalloc ObservedEventRecord[]
        {
            new(ObservedEventKind.FireStarted, new Vector3(5.5f, 2.0f, 10.5f))
        };

        PawnSensoryPerception.ObserveEvents(world, eyePos, forward, events, in health, in profile, memoryPool, currentTick: 500, ambientLux: 1.0f);
        Assert.True(memoryPool.GetAggregateMoodOffset(500) > 0.0f);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            _ = PawnSensoryPerception.CanPawnSeeTarget(world, eyePos, forward, targetPos, in health, 1.0f);
            _ = PawnSensoryPerception.CanPawnHearSound(world, eyePos, new Vector3(6.5f, 2.0f, 10.5f), 2.0f, in health);
            PawnSensoryPerception.ObserveEvents(world, eyePos, forward, events, in health, in profile, memoryPool, (ulong)(501 + i), 1.0f);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    // =========================================================================
    // 3. GENETICS & MULTI-SPECIES PERCEPTION
    // =========================================================================

    [Fact]
    public void MultiSpeciesGenomeEpigeneticsAndPleiotropicTensor_RecombineAndBifurcate_ZeroGc()
    {
        var lizard = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.SubterraneanLizard, 101UL);
        var trog = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte, 202UL);
        var dwarfA = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Dwarf, 303UL);
        var dwarfB = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Dwarf, 404UL);

        Assert.True((lizard.Morphology & MorphologicalFlags.InfraredPitReceptors) != 0);
        Assert.True((trog.Morphology & MorphologicalFlags.PrehensileClimbingDigits) != 0);

        // Epigenetic chronic stress triggers morphological plasticity
        var epi = EpigeneticState.CreateDefault();
        for (int i = 0; i < 30; i++)
        {
            epi.StepExposure(ambientRadiationGrayPerSec: 1.5f, ambientSporeDensity: 0.9f, ambientTempDeltaK: 35.0f, ambientPressureAtm: 12.0f, dtSeconds: 1.0f);
        }
        Assert.True(epi.RadiationDoseGray > 20.0f);
        Assert.True(epi.SporeToxicityLevel > 0.45f);

        var stressedGenome = dwarfA;
        stressedGenome.OcularAcuity = 0.25f; // depressed below 0.40 -> bioluminescent dermal gland eligible
        MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref stressedGenome, in epi);
        Assert.True((stressedGenome.Morphology & MorphologicalFlags.RadioresistantGuanineGlands) != 0);
        Assert.True((stressedGenome.Morphology & MorphologicalFlags.SupernumeraryJointSegments) != 0);

        // Pleiotropic coupling pulls & mutation
        var tensor = PleiotropicCouplingTensor.CreateForSpecies(SpeciesArchetype.Troglodyte);
        tensor.EvaluateCouplingPulls(0.5f, 0.2f, -0.1f, 0.3f, out float p0, out float p1, out _, out _);
        Assert.NotEqual(0.0f, p0);
        Assert.NotEqual(0.0f, p1);
        Assert.True(tensor.GetRigidityScalar() > 0.0f);
        var mutatedTensor = PleiotropicCouplingTensor.Mutate(in tensor, 0.1f, 999UL);
        Assert.NotEqual(tensor, mutatedTensor);

        // Recombination advances generation
        var child = MultiSpeciesGenome.Recombine(in dwarfA, in dwarfB, stepSeed: 777UL, ambientRadiationGray: 2.0f, mutagenicSiltDensity: 0.5f);
        Assert.Equal((ushort)1, child.GenerationIndex);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            epi.StepExposure(0.1f, 0.1f, 0f, 1f, 1f / 60f);
            MultiSpeciesGenome.EvaluateMorphologicalPhaseTransitions(ref stressedGenome, in epi);
            _ = MultiSpeciesGenome.Recombine(in dwarfA, in dwarfB, (ulong)i);
            tensor.EvaluateCouplingPulls(0.1f, 0.2f, 0.3f, 0.4f, out _, out _, out _, out _);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void MutagenRadiationFieldAndMultiSpeciesSensoryAndAI_WorkEndToEndWithZeroGc()
    {
        var world = new VoxelWorld();
        for (int x = 0; x <= 20; x++)
        {
            for (int z = 0; z <= 20; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        world.SetVoxel(10, 1, 10, Voxel.CreateSolid(MaterialId.OreCinnabar));
        world.SetVoxel(10, 2, 10, Voxel.CreateSolid(MaterialId.SoilSilt));

        MutagenRadiationField.SampleMutagenField(world, new Vector3(11.0f, 1.5f, 10.5f), out float radGray, out float siltDensity);
        Assert.True(radGray > 0.0f);
        Assert.True(siltDensity > 0.0f);

        MutagenRadiationField.SampleMutagenField(world, new Vector3(2.0f, 1.5f, 2.0f), out float farRad, out _);
        Assert.Equal(0.0f, farRad);

        // Multi-species perception in pitch black (ambientLightLevel = 0)
        var lizardGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.SubterraneanLizard);
        var thermalReading = MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(
            world, in lizardGenome, new Vector3(4, 2, 4), Vector3.UnitX, new Vector3(8, 2, 4),
            targetLoudnessPa: 0.0f, targetTemperatureK: 315.0f, ambientLightLevel: 0.0f);
        Assert.Equal((byte)1, thermalReading.TargetDetected);
        Assert.Equal((byte)3, thermalReading.DominantModality); // Infrared

        var trogGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Troglodyte);
        var seismicReading = MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(
            world, in trogGenome, new Vector3(4, 2, 4), Vector3.UnitX, new Vector3(8, 2, 4),
            targetLoudnessPa: 12.0f, targetTemperatureK: 293.15f, ambientLightLevel: 0.0f);
        Assert.Equal((byte)1, seismicReading.TargetDetected);
        Assert.Equal((byte)2, seismicReading.DominantModality); // Seismic

        // EvolutionaryPhenotypeCreatureAI step tick: predator (large lizard) vs small human prey
        var largeLizard = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.SubterraneanLizard);
        largeLizard.BoneDensity = 2.5f;
        largeLizard.Stature = 1.6f;
        var predator = new EvolutionaryPhenotypeCreatureAI(1, in largeLizard, new Vector3(6, 2, 6));
        predator.HungerRatio = 0.85f;

        var smallPreyGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.Human);
        smallPreyGenome.Stature = 0.7f;
        var prey = new EvolutionaryPhenotypeCreatureAI(2, in smallPreyGenome, new Vector3(8, 2, 6));

        var creatures = new[] { predator, prey };
        float initialHunger = predator.HungerRatio;

        for (ulong t = 0; t < 120; t++)
        {
            predator.StepTick(t, world, creatures, ambientLightLevel: 0.0f);
        }

        Assert.True(predator.HungerRatio > initialHunger, "Metabolic burn must increase hunger over 120 ticks.");
        Assert.Equal((byte)1, predator.LatestSensoryReading.TargetDetected);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 120; t < 320; t++)
        {
            MutagenRadiationField.SampleMutagenField(world, new Vector3(11f, 1.5f, 10.5f), out _, out _);
            _ = MultiSpeciesSensoryPerceptionEngine.EvaluatePerception(
                world, in lizardGenome, new Vector3(4, 2, 4), Vector3.UnitX, new Vector3(8, 2, 4), 5f, 310f, 0f);
            predator.StepTick(t, world, creatures, ambientLightLevel: 0.0f);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    // =========================================================================
    // 4. PHYSICS, CELLULAR AUTOMATON & GRANULAR CONTINUUM
    // =========================================================================

    [Fact]
    public void MaterialYieldTensorUnifiedCAAndSlopedSurfaceMesher_ConserveMassAndMeshWithZeroGc()
    {
        var granite = MaterialYieldTensor.Get(MaterialId.RockGranite);
        var sand = MaterialYieldTensor.Get(MaterialId.SoilSand);
        var water = MaterialYieldTensor.Get(MaterialId.LiquidWater);
        Assert.True(granite.ShearYieldKPa > sand.ShearYieldKPa);
        Assert.Equal(0f, water.ShearYieldKPa);

        var ca = new UnifiedCellularAutomatonEngine(6, 6, 6);
        for (int z = 0; z < 6; z++)
            for (int x = 0; x < 6; x++)
                ca.SetCell(x, 0, z, VoxelPhysicsState.CreateSolid(MaterialId.RockGranite, granite.DensityKgM3));

        // Suspended water block & hot ice block that melts
        ca.SetCell(3, 4, 3, VoxelPhysicsState.CreateFluid(MaterialId.LiquidWater, VoxelPhysicsState.MaxDepth, water.DensityKgM3));
        ca.SetCell(1, 1, 1, VoxelPhysicsState.CreateSolid(MaterialId.SolidIce, MaterialYieldTensor.SolidIce.DensityKgM3, tempK: 300));

        float initialMass = ca.CalculateTotalMassKg();
        for (int i = 0; i < 15; i++)
        {
            ca.Step();
        }
        float finalMass = ca.CalculateTotalMassKg();
        Assert.Equal(initialMass, finalMass, precision: 1);
        Assert.True(ca.GetCell(1, 1, 1).IsFluid || ca.GetCell(1, 1, 1).IsAir, "Hot ice (>= 273K) must melt to fluid.");

        var mesher = new SlopedSurfaceMesher();
        var meshData = new UnifiedMeshData();
        mesher.GenerateMesh(ca, meshData);
        Assert.True(meshData.VertexCount > 0);
        Assert.True(meshData.IndexCount > 0);
        Assert.Equal(0, meshData.IndexCount % 3);

        // Warmup + Zero-GC check on both UnifiedCellularAutomatonEngine.Step and SlopedSurfaceMesher.GenerateMesh
        for (int i = 0; i < 3; i++)
        {
            ca.Step();
            mesher.GenerateMesh(ca, meshData);
        }
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
        {
            ca.Step();
            mesher.GenerateMesh(ca, meshData);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void DeformableVoxelSleeveSolver_TracksHeadAndSettlesOnFloorWithZeroGc()
    {
        var world = new VoxelWorld();
        for (int x = -4; x <= 4; x++)
            for (int z = -6; z <= 4; z++)
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));

        var solver = new DeformableVoxelSleeveSolver(vertebraCount: 5, totalLength: 2.0f, bodyRadius: 0.25f, rings: 6, radialSegments: 6);
        solver.DriveHead(new Vector3(0.5f, 2.5f, 0.5f));

        for (int i = 0; i < 90; i++)
        {
            solver.StepPhysics(world);
        }

        Assert.Equal(5, solver.VertebraCount);
        Assert.True(solver.Vertebrae[4].Position.Y >= 1.0f, "Trailing vertebra must settle atop solid floor at y=1.");
        Assert.NotEqual(solver.Vertices[0].RestPosition, solver.Vertices[solver.VertexCount - 1].CurrentPosition);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            solver.StepPhysics(world);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void GranularContinuumGridAndGranularMeshBridge_AvalancheAndMeshWithZeroGc()
    {
        var grid = new GranularContinuumGrid(8, 8, 8);
        var rubble = new GranularCellState
        {
            MaterialId = (ushort)MaterialId.RockSandstone,
            InternalFrictionAngleDeg = 35,
            GrainPackingFraction = 160,
            EffectiveStressKPa = 10.0f,
            ShearStrainRate = 1.2f,
            MeanGrainDiameterMm = 120.0f,
            CohesionKPa = 0.5f,
            Flags = GranularCellFlags.Active
        };

        // Stack a steep 1x1 column that exceeds 35 deg repose angle -> must cascade outward
        for (int y = 0; y <= 5; y++)
        {
            grid.SetCell(4, y, 4, rubble);
        }

        for (int i = 0; i < 20; i++)
        {
            grid.Tick(1.0f / 60.0f, vibrationalAccelMs2: 14.0f);
        }

        Assert.True(grid.GetCell(4, 5, 4).IsAir, "Unstable spire top must cascade down.");

        var bridge = new GranularMeshBridge(grid);
        var mesher = new DualContourMesher();
        var mesh = new ChunkMeshData();
        bridge.GenerateMesh(mesher, mesh);
        Assert.True(mesh.VertexCount > 0);
        Assert.True(mesh.IndexCount > 0);

        for (int i = 0; i < 3; i++)
        {
            grid.Tick(1.0f / 60.0f);
            bridge.GenerateMesh(mesher, mesh);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 30; i++)
        {
            grid.Tick(1.0f / 60.0f);
            bridge.GenerateMesh(mesher, mesh);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    // =========================================================================
    // 5. ANATOMY & ASSET STUDIO
    // =========================================================================

    [Fact]
    public void GraduatedHumanoidAnatomy_FacialMorphHandRigAndTissueCap_ZeroGc()
    {
        var baseEar = new Vector3(0.08f, 1.65f, 0.0f);
        var elfEar = FacialMorphEngine.DeformEarVertex(in baseEar, isRightSide: true, FacialMorphSliders.ElfPreset);
        Assert.True(elfEar.Y > baseEar.Y);

        var baseNose = new Vector3(0.02f, 1.62f, 0.10f);
        var goblinNose = FacialMorphEngine.DeformNoseVertex(in baseNose, FacialMorphSliders.GoblinPreset);
        Assert.True(goblinNose.Y < baseNose.Y);

        var baseLid = new Vector3(0.03f, 1.68f, 0.09f);
        var blinkSliders = FacialMorphSliders.Default;
        blinkSliders.EyeBlink01 = 1.0f;
        var closedUpper = FacialMorphEngine.DeformEyelidVertex(in baseLid, isUpperLid: true, in blinkSliders);
        Assert.True(closedUpper.Y < baseLid.Y);

        var baseJaw = new Vector3(0.04f, 1.44f, 0.05f);
        var openSliders = FacialMorphSliders.Default;
        openSliders.JawOpen01 = 1.0f;
        var openedJaw = FacialMorphEngine.DeformJawVertex(in baseJaw, in openSliders);
        Assert.NotEqual(baseJaw, openedJaw);

        var hand = new HumanoidHandRig(isRight: true);
        Assert.True(hand.Index.FingernailIntact);
        hand.ApplyGrip(1.0f);
        Assert.True(hand.Index.McpFlexionRad > 1.0f);
        Assert.True(hand.Thumb.PipFlexionRad > 1.0f);

        Assert.Equal((byte)1, VoxelTissueCapGenerator.GetTissueAtRadius(5.0f));  // Bone
        Assert.Equal((byte)2, VoxelTissueCapGenerator.GetTissueAtRadius(20.0f)); // Muscle
        Assert.Equal((byte)3, VoxelTissueCapGenerator.GetTissueAtRadius(33.0f)); // Fat
        Assert.Equal((byte)4, VoxelTissueCapGenerator.GetTissueAtRadius(38.0f)); // Skin
        Assert.Equal((byte)0, VoxelTissueCapGenerator.GetTissueAtRadius(45.0f)); // Air

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            _ = FacialMorphEngine.DeformEarVertex(in baseEar, true, FacialMorphSliders.ElfPreset);
            _ = FacialMorphEngine.DeformNoseVertex(in baseNose, FacialMorphSliders.GoblinPreset);
            _ = FacialMorphEngine.DeformEyelidVertex(in baseLid, true, in blinkSliders);
            _ = FacialMorphEngine.DeformJawVertex(in baseJaw, in openSliders);
            hand.ApplyGrip(0.75f);
            _ = VoxelTissueCapGenerator.GetTissueAtRadius(15.0f);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }

    [Fact]
    public void DwarvenAssetCatalogRegistryAndBlockbenchModelExporter_ProduceValidAssetsAndJson()
    {
        Assert.True(DwarvenAssetCatalogRegistry.Entries.Length >= 12);

        foreach (var entry in DwarvenAssetCatalogRegistry.Entries)
        {
            ToolMicroVoxel[] voxels = entry.Builder();
            Assert.NotNull(voxels);
            Assert.True(voxels.Length > 0, $"Catalog entry {entry.Key} must build non-empty micro-voxels.");
            Assert.True(entry.MassKg > 0.0f);
            Assert.Equal("GripSocket", entry.GripSocket.Name);
        }

        var first = DwarvenAssetCatalogRegistry.Entries[0];
        ToolMicroVoxel[] firstVoxels = first.Builder();
        string json = BlockbenchModelExporter.ExportToBbmodelJson(
            first.Key,
            first.DisplayName,
            firstVoxels,
            first.GripSocket,
            first.SheathSocket,
            first.PocketSocket);

        using JsonDocument doc = JsonDocument.Parse(json);
        Assert.Equal(BlockbenchModelExporter.FormatVersion, doc.RootElement.GetProperty("meta").GetProperty("format_version").GetString());
        Assert.Equal(firstVoxels.Length, doc.RootElement.GetProperty("elements").GetArrayLength());
        Assert.Equal(3, doc.RootElement.GetProperty("outliner").GetArrayLength());
        Assert.Equal("GripSocket", doc.RootElement.GetProperty("outliner")[0].GetProperty("name").GetString());
    }
}
