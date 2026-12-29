using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Psychology;
using Chimera.Core.Simulation;
using Xunit;

namespace Chimera.Tests.Logistics;

/// <summary>
/// Independent runtime behavioral and 1,000-tick 0-byte steady-state GC tests for:
/// - <see cref="ConditionalWorkOrderEngine"/> (<see cref="NestedContainerBin"/>, <see cref="ColonistWorkScheduleMatrix"/>)
/// - <see cref="RoomClimateAndSpoilageEngine"/>
/// - <see cref="UnifiedEcologyRealizationBridge"/>
/// - <see cref="UnifiedMindBreakBridge"/>
/// </summary>
public sealed class WorkOrdersClimateEcologyMindTests
{
    [Fact]
    public void ConditionalWorkOrderEngine_DoUntilX_Bins_And_ScheduleMatrix_BehaveAccurately()
    {
        var engine = new ConditionalWorkOrderEngine(maxRules: 16, maxBins: 8, maxColonists: 8);

        // 1. NestedContainerBin deposit / withdraw / count
        var bin = NestedContainerBin.Create(binId: 10, kind: ContainerBinKind.Bin, containerMaterial: MaterialId.WoodOak, maxTotalUnits: 64);
        Assert.True(engine.TryAddOrUpdateBin(in bin));

        Assert.True(engine.TryDepositToBin(0, SimItemArchetypeId.ForgedMetalIngot, MaterialId.MetalIron, count: 4, quality01: 0.50f));
        Assert.Equal(4, engine.GetBinAt(0).GetTotalUnits());
        Assert.Equal(4, engine.CountStockpileMatching(SimItemArchetypeId.ForgedMetalIngot, MaterialId.MetalIron, minQuality01: 0.25f));

        Assert.True(engine.TryWithdrawFromBin(0, SimItemArchetypeId.ForgedMetalIngot, MaterialId.MetalIron, minQuality01: 0.25f, requestedCount: 2, out int withdrawn));
        Assert.Equal(2, withdrawn);
        Assert.Equal(2, engine.GetBinAt(0).GetTotalUnits());
        Assert.Equal(2, engine.CountStockpileMatching(SimItemArchetypeId.ForgedMetalIngot, MaterialId.MetalIron, minQuality01: 0.25f));

        // 2. ColonistWorkScheduleMatrix 1..4 priority & 24h schedule selection
        var schedule = engine.ScheduleMatrix;
        schedule.SetPriority(0, WorkJobCategory.Smithing, 3);
        schedule.SetPriority(1, WorkJobCategory.Smithing, 1); // Highest priority
        schedule.SetPriority(2, WorkJobCategory.Smithing, 2);

        // Colonist 1 sleeps at hour 2 and works at hour 10; Colonist 2 works at both hour 2 and hour 10.
        schedule.SetScheduleHour(1, 2, ScheduleActivityKind.Sleep);
        schedule.SetScheduleHour(1, 10, ScheduleActivityKind.Work);
        schedule.SetScheduleHour(2, 2, ScheduleActivityKind.Work);
        schedule.SetScheduleHour(2, 10, ScheduleActivityKind.Work);

        Span<bool> busy = stackalloc bool[4];
        Assert.True(schedule.SelectBestColonistForJob(WorkJobCategory.Smithing, currentHour0To23: 10, busy, out int bestAt10, out byte prioAt10));
        Assert.Equal(1, bestAt10);
        Assert.Equal((byte)1, prioAt10);

        Assert.True(schedule.SelectBestColonistForJob(WorkJobCategory.Smithing, currentHour0To23: 2, busy, out int bestAt2, out byte prioAt2));
        Assert.Equal(2, bestAt2);
        Assert.Equal((byte)2, prioAt2);

        // 3. DoUntilX queues when stockpile (2) < target (5) and stops when stockpile >= target (5)
        var rule = WorkOrderRule.CreateDoUntilX(
            orderId: 500,
            archetype: SimItemArchetypeId.ForgedMetalIngot,
            targetCount: 5,
            materialFilter: MaterialId.MetalIron,
            minQuality01: 0.25f,
            jobCategory: WorkJobCategory.Smithing);
        Assert.True(engine.TryAddOrUpdateRule(in rule));

        Span<WorkOrderEvaluationResult> evalOut = stackalloc WorkOrderEvaluationResult[8];
        bool hasWorkBefore = engine.StepEvaluateOrders(microTickIndex: 1, currentHour0To23: 10, evalOut, out int activeBefore, activeColonistCount: 4);

        Assert.True(hasWorkBefore);
        Assert.Equal(1, activeBefore);
        Assert.Equal(3, evalOut[0].DeficitCount);
        Assert.Equal(1, evalOut[0].AssignedColonistIndex);
        Assert.Equal((byte)1, engine.GetRuleAt(0).IsQueuedForCraft);

        // Craft 3 more ingots via NotifyOrderUnitCrafted (2 + 3 = 5 >= target 5)
        Assert.True(engine.NotifyOrderUnitCrafted(500, MaterialId.MetalIron, 0.50f, targetBinIndex: 0));
        Assert.True(engine.NotifyOrderUnitCrafted(500, MaterialId.MetalIron, 0.50f, targetBinIndex: 0));
        Assert.True(engine.NotifyOrderUnitCrafted(500, MaterialId.MetalIron, 0.50f, targetBinIndex: 0));
        Assert.Equal(5, engine.CountStockpileMatching(SimItemArchetypeId.ForgedMetalIngot, MaterialId.MetalIron, 0.25f));

        bool hasWorkAfter = engine.StepEvaluateOrders(microTickIndex: 2, currentHour0To23: 10, evalOut, out int activeAfter, activeColonistCount: 4);
        Assert.False(hasWorkAfter);
        Assert.Equal(0, activeAfter);
        Assert.Equal((byte)0, engine.GetRuleAt(0).IsQueuedForCraft);
    }

    [Fact]
    public void ConditionalWorkOrderEngine_1000Ticks_ZeroSteadyStateGcAllocation()
    {
        var engine = new ConditionalWorkOrderEngine(maxRules: 16, maxBins: 8, maxColonists: 8);
        var bin = NestedContainerBin.Create(1, ContainerBinKind.Bin, MaterialId.WoodOak, maxTotalUnits: 64);
        engine.TryAddOrUpdateBin(in bin);
        engine.TryDepositToBin(0, SimItemArchetypeId.CaveMushroomStew, MaterialId.FloraPlumpHelmet, 2, 0.50f);

        var rule = WorkOrderRule.CreateDoUntilX(
            orderId: 1,
            archetype: SimItemArchetypeId.CaveMushroomStew,
            targetCount: 10,
            materialFilter: MaterialId.FloraPlumpHelmet,
            jobCategory: WorkJobCategory.Cooking);
        engine.TryAddOrUpdateRule(in rule);

        Span<WorkOrderEvaluationResult> evalOut = stackalloc WorkOrderEvaluationResult[8];

        for (ulong i = 0; i < 60; i++)
        {
            engine.StepEvaluateOrders(i, currentHour0To23: 10, evalOut, out _, activeColonistCount: 8);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong tick = 1; tick <= 1000; tick++)
        {
            engine.StepEvaluateOrders(tick, currentHour0To23: (int)(tick % 24), evalOut, out _, activeColonistCount: 8);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void RoomClimateAndSpoilageEngine_FreezerCoolerHaltsSpoilageVsWarmRoomRapidRot()
    {
        var engine = new RoomClimateAndSpoilageEngine(maxZones: 8, maxDevices: 8, maxFoodStacks: 16);

        // Zone 0: Insulated freezer starting at 285K with active Cooler targeting 263.15K (-10 C)
        var freezerZone = RoomThermalZone.Create(
            zoneId: 1,
            volumeM3: 48.0f,
            targetTempK: 263.15f,
            initialTempK: 285.0f,
            exteriorTempK: 293.15f,
            insulationFactor01: 0.92f,
            isEnclosed: true);
        int freezerIdx = engine.AddOrUpdateZone(in freezerZone);

        // Zone 1: Warm kitchen/pantry > 295K with active Heater holding ~312K
        var warmZone = RoomThermalZone.Create(
            zoneId: 2,
            volumeM3: 48.0f,
            targetTempK: 312.15f,
            initialTempK: 308.15f,
            exteriorTempK: 298.15f,
            insulationFactor01: 0.85f,
            isEnclosed: true);
        int warmIdx = engine.AddOrUpdateZone(in warmZone);

        var cooler = RoomClimateDevice.CreateCooler(deviceId: 10, sourceZoneIndex: freezerIdx, sinkZoneIndex: -1, powerWatts: 4000.0f, targetTempK: 263.15f, copEfficiency: 2.5f);
        var heater = RoomClimateDevice.CreateHeater(deviceId: 11, sourceZoneIndex: warmIdx, powerWatts: 2500.0f, targetTempK: 312.15f);
        engine.AddOrUpdateDevice(in cooler);
        engine.AddOrUpdateDevice(in heater);

        var freezerFood = PerishableFoodStack.Create(stackId: 100, SimItemArchetypeId.RawFleshMorsel, freezerIdx, unitCount: 10, baseRotRatePerSecond: 0.004f);
        var warmFood = PerishableFoodStack.Create(stackId: 101, SimItemArchetypeId.RawFleshMorsel, warmIdx, unitCount: 10, baseRotRatePerSecond: 0.004f);
        int freezerStackIdx = engine.AddOrUpdateFoodStack(in freezerFood);
        int warmStackIdx = engine.AddOrUpdateFoodStack(in warmFood);

        // Phase 1: Step until freezer cools below 273.15K (up to 1,200 ticks at 0.1s)
        for (int i = 0; i < 1200 && !engine.GetZone(freezerIdx).IsFreezing; i++)
        {
            engine.Step(dtSeconds: 0.1f);
        }

        Assert.True(engine.GetZone(freezerIdx).IsFreezing,
            $"Expected cooler to chill freezer below 273.15K, got {engine.GetZone(freezerIdx).CurrentTempK:F2}K.");

        float freezerFreshnessAtFreeze = engine.GetFoodStack(freezerStackIdx).Freshness01;
        // Spawn a fresh warm food stack at the start of Phase 2 so Phase 2 compares frozen vs warm over the same 60s window
        // (the Phase 1 warm stack already rotted almost completely while the freezer was cooling down).
        var phase2WarmFood = PerishableFoodStack.Create(stackId: 102, SimItemArchetypeId.RawFleshMorsel, warmIdx, unitCount: 10, baseRotRatePerSecond: 0.004f);
        int phase2WarmStackIdx = engine.AddOrUpdateFoodStack(in phase2WarmFood);
        float phase2WarmStartFreshness = engine.GetFoodStack(phase2WarmStackIdx).Freshness01;

        // Phase 2: Step 600 more ticks (60s) while frozen vs warm (> 295K)
        for (int i = 0; i < 600; i++)
        {
            engine.Step(dtSeconds: 0.1f);
        }

        ref readonly var finalFreezer = ref engine.GetZone(freezerIdx);
        ref readonly var finalWarm = ref engine.GetZone(warmIdx);
        ref readonly var finalFreezerFood = ref engine.GetFoodStack(freezerStackIdx);
        ref readonly var finalWarmFood = ref engine.GetFoodStack(warmStackIdx);
        ref readonly var finalPhase2WarmFood = ref engine.GetFoodStack(phase2WarmStackIdx);

        Assert.True(finalFreezer.CurrentTempK < RoomClimateAndSpoilageEngine.FreezingPointK,
            $"Expected freezer < 273.15K, got {finalFreezer.CurrentTempK:F2}K.");
        Assert.True(finalWarm.CurrentTempK > RoomClimateAndSpoilageEngine.WarmSpoilageThresholdK,
            $"Expected warm room > 295K, got {finalWarm.CurrentTempK:F2}K.");

        Assert.Equal((byte)1, finalFreezerFood.IsFrozen);
        Assert.Equal((byte)0, finalPhase2WarmFood.IsFrozen);
        float frozenSpoilageDelta = freezerFreshnessAtFreeze - finalFreezerFood.Freshness01;
        float warmSpoilageDelta = phase2WarmStartFreshness - finalPhase2WarmFood.Freshness01;
        Assert.True(frozenSpoilageDelta < 0.001f,
            $"Expected frozen spoilage delta < 0.001 once < 273.15K, got {frozenSpoilageDelta:F5}.");
        Assert.True(warmSpoilageDelta > 0.25f && finalPhase2WarmFood.Freshness01 < 0.25f,
            $"Expected warm food rapid rot (delta={warmSpoilageDelta:F3}, freshness={finalPhase2WarmFood.Freshness01:F4}).");
        Assert.True(finalFreezerFood.Freshness01 > finalWarmFood.Freshness01);
        Assert.True(finalFreezerFood.Freshness01 > finalPhase2WarmFood.Freshness01);
        Assert.True(finalFreezerFood.LastComputedRotRatePerSec < finalPhase2WarmFood.LastComputedRotRatePerSec * 0.01f);
    }

    [Fact]
    public void RoomClimateAndSpoilageEngine_1000Ticks_ZeroSteadyStateGcAllocation()
    {
        var engine = new RoomClimateAndSpoilageEngine(maxZones: 8, maxDevices: 8, maxFoodStacks: 16);
        int z0 = engine.AddOrUpdateZone(RoomThermalZone.Create(1, 48.0f, 265.15f, 275.0f, 293.15f, 0.90f));
        int z1 = engine.AddOrUpdateZone(RoomThermalZone.Create(2, 48.0f, 300.15f, 296.0f, 293.15f, 0.80f));
        engine.AddOrUpdateDevice(RoomClimateDevice.CreateCooler(1, z0, -1, 3000.0f, 265.15f));
        engine.AddOrUpdateDevice(RoomClimateDevice.CreateHeater(2, z1, 2000.0f, 300.15f));
        engine.AddOrUpdateFoodStack(PerishableFoodStack.Create(1, SimItemArchetypeId.CaveMushroomStew, z0, 10, 0.001f));
        engine.AddOrUpdateFoodStack(PerishableFoodStack.Create(2, SimItemArchetypeId.CaveMushroomStew, z1, 10, 0.001f));

        for (int i = 0; i < 60; i++)
        {
            engine.Step();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int tick = 0; tick < 1000; tick++)
        {
            engine.Step();
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void UnifiedEcologyRealizationBridge_1000Ticks_SyncsSubsystemsWithZeroSteadyStateGc()
    {
        var bridge = new UnifiedEcologyRealizationBridge();

        var foodWeb = new FoodWebEcosystem();
        foodWeb.AddNode(new TrophicBiomassNode("Moss", TrophicLevel.PrimaryProducer, initialBiomass: 500.0f, carryingCapacity: 1000.0f));
        foodWeb.AddNode(new TrophicBiomassNode("LanternMouse", TrophicLevel.PrimaryConsumer, initialBiomass: 120.0f, carryingCapacity: 300.0f));

        var offscreen = new AutonomousOffscreenEcosystem();
        var room = new AutonomousOffscreenEcosystem.MacroRoom(1, "SubterraneanCavern");
        room.BiomassRegisters.Add(new TrophicBiomassRegister(1, TrophicLevel.PrimaryProducer, 250.0f, 400.0f));
        offscreen.AddRoom(room);
        offscreen.AddCreature(new AutonomousOffscreenEcosystem.OffscreenCreature(entityId: 9001, speciesId: 1, TrophicLevel.PrimaryConsumer, massKg: 4.5f, startingRoomId: 1, homeDenId: 1));

        var macroBiomass = new TrophicBiomassRegister(0, TrophicLevel.PrimaryProducer, initialBiomass: 100.0f, carryingCapacity: 250.0f);

        var refuge = new ShelterDenRefugeController();
        refuge.RegisterDen(denId: 1, position: new Vector3(10.0f, 2.0f, 10.0f), capacity: 4);

        var realizedMachines = new[]
        {
            new DynamicCreatureStateMachine(entityId: 9001, speciesId: 1, massKg: 4.5f, startingPosition: new Vector3(10.0f, 2.0f, 10.0f))
            {
                HungerRatio = 0.50f,
                HealthRatio = 1.0f
            },
            new DynamicCreatureStateMachine(entityId: 9002, speciesId: 2, massKg: 18.0f, startingPosition: new Vector3(12.0f, 2.0f, 10.0f))
            {
                HungerRatio = 0.35f,
                HealthRatio = 1.0f
            }
        };

        // Warm up JIT across both low-hazard and cycle-close hibernation paths
        for (ulong i = 0; i < 60; i++)
        {
            float warmHazard = (i >= 20 && i <= 40) ? 0.60f : 0.10f;
            bridge.SyncAndStep(i, foodWeb, offscreen, macroBiomass, ref refuge, realizedMachines.AsSpan(), warmHazard, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        EcologyRealizationSnapshot lastSnapshot = default;
        for (ulong tick = 1; tick <= 1000; tick++)
        {
            float hazard = tick >= 500 && tick <= 800 ? 0.60f : 0.10f;
            bridge.SyncAndStep(tick, foodWeb, offscreen, macroBiomass, ref refuge, realizedMachines.AsSpan(), hazard, out lastSnapshot);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);

        Assert.Equal(1000UL, lastSnapshot.MicroTickIndex);
        Assert.True(lastSnapshot.ActiveBiomassKg > 0.0f);
        Assert.Equal(2, lastSnapshot.RealizedCreatureCount);
        Assert.Equal(1, lastSnapshot.OffscreenCreatureCount);
        Assert.True(lastSnapshot.ScentGradientPeak > 0.0f);
    }

    [Fact]
    public void UnifiedMindBreakBridge_1000Ticks_SyncsMindTriggersStrangeMood_WithZeroSteadyStateGc()
    {
        var traits = new BrainBubbleGenomeTraits(
            metabolicRate: 1.0f,
            caloricEfficiency: 1.0f,
            painSensitivity: 1.0f,
            dopamineSensitivity: 1.2f,
            empathy: 0.6f,
            neuroticism: 0.3f,
            curiosity: 0.95f,
            conformityWeight: 0.3f);

        var brainBubble = BrainBubbleState.CreateDefault(in traits);
        Assert.Equal(MoodConstants.BaselineMood, brainBubble.Mood01, 5);
        brainBubble.DopamineLevel01 = 0.95f;
        brainBubble.CuriosityDrive01 = 0.95f;
        brainBubble.Mood01 = 0.80f;

        var externalSenate = TriadicInnerSenateState.CreateDefault(ambition: 0.95f, paranoia: 0.25f, dogma: 0.45f);
        var breakMachine = new MentalBreakStateMachine();
        var strangeMood = default(DfStrangeMoodState);
        var defaultBridge = UnifiedMindBridgeState.CreateDefault();
        Assert.Equal(MoodConstants.BaselineMood, defaultBridge.LastSyncedMood01, 5);
        var bridgeState = UnifiedMindBridgeState.CreateDefault(initialMood01: 0.75f);
        var somatic = UnifiedSomaticState.CreateDefault(in traits);

        var profile = TraitPsychologyProfile.CreateDefault();
        profile.Openness = 0.95f;
        profile.Neuroticism = 0.25f;
        profile.Conscientiousness = 0.70f;

        var memoryPool = new ThoughtMemoryPool();
        float externalMood01 = 0.70f;
        var config = UnifiedMindConfig.CreateDefault();

        // Warm up JIT on an isolated scratch state first so our main test still observes the Strange Mood trigger cleanly
        var warmBubble = brainBubble;
        var warmSenate = externalSenate;
        var warmBreak = new MentalBreakStateMachine();
        var warmStrange = default(DfStrangeMoodState);
        var warmBridge = bridgeState;
        float warmExtMood = externalMood01;
        for (ulong i = 0; i < 60; i++)
        {
            _ = UnifiedMindBreakBridge.StepUnifiedMind(
                ref warmBubble,
                ref warmSenate,
                warmBreak,
                ref warmStrange,
                ref warmBridge,
                in profile,
                memoryPool,
                actorEntityId: 42,
                microTickIndex: i,
                ref warmExtMood,
                in config,
                dtSeconds: 1.0f / 60.0f,
                creativeObsessionSlider01: 1.0f,
                evaluateMentalBreakTick: true);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        bool triggeredStrangeMood = false;
        UnifiedMindDirective lastDirective = default;

        for (ulong tick = 1; tick <= 1000; tick++)
        {
            lastDirective = UnifiedMindBreakBridge.StepUnifiedMind(
                ref somatic,
                ref brainBubble,
                ref externalSenate,
                breakMachine,
                ref strangeMood,
                ref bridgeState,
                in profile,
                memoryPool,
                actorEntityId: 77,
                microTickIndex: tick,
                ref externalMood01,
                in config,
                dtSeconds: 1.0f / 60.0f,
                creativeObsessionSlider01: 1.0f,
                evaluateMentalBreakTick: true);

            if (lastDirective.TriggeredStrangeMood)
            {
                triggeredStrangeMood = true;
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);

        Assert.True(triggeredStrangeMood, "Expected UnifiedMindBreakBridge to trigger a DF Strange Mood under high openness/obsession.");
        Assert.NotEqual(DfStrangeMoodType.None, strangeMood.MoodType);
        Assert.True(strangeMood.IsWorkshopClaimed);
        Assert.True(bridgeState.StrangeMoodsTriggeredCount >= 1u);
        Assert.Equal(brainBubble.Mood01, externalMood01, precision: 5);
        Assert.Equal(brainBubble.Mood01, somatic.Mood01, precision: 5);
        Assert.Equal(externalSenate.LastDeliberationScore, brainBubble.InnerSenate.LastDeliberationScore, precision: 5);
        Assert.Equal(UnifiedJobPriorityOverride.ClaimWorkshopForArtifact, lastDirective.JobPriorityOverride);
        Assert.True(lastDirective.ArtifactClaimActive);

        // Verify MentalBreakStateMachine sync when DF Strange Mood escalates to insanity
        strangeMood.InsanityResult = DfInsanityType.Berserk;
        var breakDirective = UnifiedMindBreakBridge.StepUnifiedMind(
            ref brainBubble,
            ref externalSenate,
            breakMachine,
            ref strangeMood,
            ref bridgeState,
            in profile,
            memoryPool,
            actorEntityId: 77,
            microTickIndex: 1001,
            ref externalMood01,
            in config);

        Assert.True(breakMachine.IsInMentalBreak);
        Assert.True(breakDirective.InMentalBreak);
        Assert.True(breakDirective.TriggeredMentalBreak);
        Assert.Equal(MentalBreakTier.Extreme, breakDirective.MachineBreakTier);
        Assert.Equal(UnifiedJobPriorityOverride.ExecuteMentalBreak, breakDirective.JobPriorityOverride);
    }
}
