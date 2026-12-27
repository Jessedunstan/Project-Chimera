using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Genetics;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class DayNightAndCreatureSomaticLoopTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;

    // ---------------------------------------------------------------------------------------------------------
    // 1. CavernAtmosphereBlender.EvaluateDayNight
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void CavernAtmosphereBlender_EvaluateDayNight_Full24HourCycle_And_ZeroSteadyStateGc()
    {
        ulong dayTicks = CavernAtmosphereBlender.DefaultDayLengthTicks;

        var noon = CavernAtmosphereBlender.EvaluateDayNight(0UL, dayTicks);
        var dusk = CavernAtmosphereBlender.EvaluateDayNight(dayTicks / 4UL, dayTicks);
        var midnight = CavernAtmosphereBlender.EvaluateDayNight(dayTicks / 2UL, dayTicks);
        var dawn = CavernAtmosphereBlender.EvaluateDayNight((dayTicks * 3UL) / 4UL, dayTicks);
        var nextNoon = CavernAtmosphereBlender.EvaluateDayNight(dayTicks, dayTicks);

        // Noon peaks Daylight01 ~ 1, NocturnalFactor01 ~ 0
        Assert.Equal(1.0f, noon.Daylight01, 4);
        Assert.Equal(0.0f, noon.NocturnalFactor01, 4);
        Assert.True(noon.SunElevationRad > 0.8f);
        Assert.True(noon.TwilightWarmth01 < 0.05f);

        // Cycle wraps seamlessly at dayTicks
        Assert.Equal(noon.Daylight01, nextNoon.Daylight01, 4);
        Assert.Equal(noon.NocturnalFactor01, nextNoon.NocturnalFactor01, 4);

        // Midnight drops Daylight01 ~ 0, NocturnalFactor01 ~ 1
        Assert.Equal(0.0f, midnight.Daylight01, 4);
        Assert.Equal(1.0f, midnight.NocturnalFactor01, 4);
        Assert.True(midnight.SunElevationRad < -0.8f);
        Assert.Equal(0.0f, midnight.TwilightWarmth01, 4);

        // Dusk & dawn peak TwilightWarmth01
        Assert.True(dusk.TwilightWarmth01 > 0.85f, $"Dusk warmth expected > 0.85, got {dusk.TwilightWarmth01:F3}");
        Assert.True(dawn.TwilightWarmth01 > 0.85f, $"Dawn warmth expected > 0.85, got {dawn.TwilightWarmth01:F3}");
        Assert.True(dusk.TwilightWarmth01 > noon.TwilightWarmth01 && dusk.TwilightWarmth01 > midnight.TwilightWarmth01);
        Assert.True(dawn.TwilightWarmth01 > noon.TwilightWarmth01 && dawn.TwilightWarmth01 > midnight.TwilightWarmth01);

        // Invariant across full 24h cycle + surface/subterranean atmosphere blending
        var biomeEngine = new CavernBiomeTensorEngine(TestSeed);
        var biomeSample = biomeEngine.SampleBiomeBlend(0f, 64f, 0f);
        for (int step = 0; step < 16; step++)
        {
            ulong t = (dayTicks * (ulong)step) / 16UL;
            var state = CavernAtmosphereBlender.EvaluateDayNight(t, dayTicks);
            Assert.InRange(state.Daylight01, 0.0f, 1.0f);
            Assert.InRange(state.NocturnalFactor01, 0.0f, 1.0f);
            Assert.InRange(state.TwilightWarmth01, 0.0f, 1.0f);
            Assert.Equal(1.0f, state.Daylight01 + state.NocturnalFactor01, 4);

            var surfaceAtmo = CavernAtmosphereBlender.Evaluate(64f, 64f, in biomeSample, t, dayTicks);
            var cavernAtmo = CavernAtmosphereBlender.Evaluate(40f, 64f, in biomeSample, t, dayTicks);
            Assert.Equal(state.Daylight01, surfaceAtmo.SunVisibility01, 4);
            Assert.Equal(0.0f, cavernAtmo.SunVisibility01, 4);
        }

        // Warm-up + 0B steady-state GC verification
        for (int i = 0; i < 64; i++)
        {
            _ = CavernAtmosphereBlender.EvaluateDayNight((ulong)i * 100UL, dayTicks);
            _ = CavernAtmosphereBlender.Evaluate(64f, 64f, in biomeSample, (ulong)i * 100UL, dayTicks);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        float sink = 0.0f;
        for (ulong i = 0; i < 2000; i++)
        {
            var s = CavernAtmosphereBlender.EvaluateDayNight(i * 37UL, dayTicks);
            var a = CavernAtmosphereBlender.Evaluate(64f, 64f, in biomeSample, s.Daylight01);
            sink += s.Daylight01 + s.TwilightWarmth01 + a.AmbientEnergy;
        }
        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        Assert.True(sink >= 0.0f);
        Assert.Equal(0L, allocDelta);
    }

    // ---------------------------------------------------------------------------------------------------------
    // 2. ColonistLogisticsEngine, PawnJobDriver3D & HumanCastleSettlementEngine
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ColonistLogisticsEngine_ConsumesRealStockpileFood_And_TransitionsToForageWithoutMagicRestoreWhenEmpty()
    {
        // A. Stockpile with real food: hunger drops and stockpile decrements
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(10f, 5f, 10f) };
        stockpile.Deposit(MaterialId.FloraPlumpHelmet, 4);

        var fedEngine = new ColonistLogisticsEngine(colonistCount: 1)
        {
            ColonyStockpile = stockpile,
            DiningStockpilePos = new Vector3(10f, 5f, 10f),
            ForageGroundsPos = new Vector3(40f, 5f, 40f)
        };
        fedEngine.WithdrawFoodUnits(fedEngine.FoodStoreUnits);
        Assert.Equal(4, fedEngine.AvailableFoodUnits);

        ref var fedCol = ref fedEngine.GetColonist(0);
        fedCol.Position = fedEngine.DiningStockpilePos;
        fedCol.Somatic.Hunger = 0.85f;
        fedCol.Somatic.Thirst = 0.0f;
        fedCol.Somatic.Fatigue = 0.0f;
        fedCol.Somatic.CraftAffiliation = 0.0f;
        fedCol.Somatic.SocialBonding = 0.0f;

        for (ulong t = 0; t < 120 && fedEngine.TotalFoodConsumed == 0; t++)
        {
            fedEngine.StepMicroTick(t, daylight01: 1.0f);
        }

        Assert.True(fedEngine.TotalFoodConsumed >= 1, "Colonist should consume a real ration from the stockpile.");
        Assert.True(stockpile.GetUnits(MaterialId.FloraPlumpHelmet) < 4, "Stockpile food count must decrement on meal.");
        Assert.True(fedEngine.GetColonist(0).Somatic.Hunger < 0.85f, "Hunger must decrease after eating a real ration.");

        // B. Empty stockpile: no magical restore; transitions to ForageFood and only restores on actual wild harvest
        var emptyStockpile = new ConstructionMaterialStockpile { Position = new Vector3(10f, 5f, 10f) };
        var world = BuildFlatStoneWorld(-4, 48, 4, -4, 48);
        var unfedEngine = new ColonistLogisticsEngine(colonistCount: 1)
        {
            ColonyStockpile = emptyStockpile,
            WorldVolume = world,
            DiningStockpilePos = new Vector3(10.5f, 5f, 10.5f),
            ForageGroundsPos = new Vector3(42.5f, 5f, 42.5f)
        };
        unfedEngine.WithdrawFoodUnits(unfedEngine.FoodStoreUnits);
        Assert.Equal(0, unfedEngine.AvailableFoodUnits);

        ref var unfedCol = ref unfedEngine.GetColonist(0);
        unfedCol.Position = unfedEngine.DiningStockpilePos;
        unfedCol.TargetPosition = unfedEngine.DiningStockpilePos;
        unfedCol.ActiveAction = ColonistUtilityAction.EatRation;
        unfedCol.Somatic.Hunger = 0.85f;
        unfedCol.Somatic.Thirst = 0.0f;
        unfedCol.Somatic.Fatigue = 0.0f;
        unfedCol.Somatic.CraftAffiliation = 0.0f;
        unfedCol.Somatic.SocialBonding = 0.0f;

        for (ulong t = 0; t < 20; t++)
        {
            unfedEngine.StepMicroTick(t, world, null, daylight01: 1.0f);
        }

        ref var afterEmpty = ref unfedEngine.GetColonist(0);
        Assert.Equal(ColonistUtilityAction.ForageFood, afterEmpty.ActiveAction);
        Assert.Equal(0, unfedEngine.TotalFoodConsumed);
        Assert.True(afterEmpty.Somatic.Hunger >= 0.85f,
            $"Empty stockpile must NOT magically restore hunger (got {afterEmpty.Somatic.Hunger:F4}).");

        // Place real wild flora at ForageGroundsPos and verify foraging harvests it
        world.SetVoxel(42, 5, 42, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));
        for (ulong t = 20; t < 1800 && unfedEngine.TotalForagedUnits == 0; t++)
        {
            unfedEngine.StepMicroTick(t, world, null, daylight01: 1.0f);
        }

        Assert.True(unfedEngine.TotalForagedUnits >= 1, "Foraging colonist should harvest real wild flora.");
        Assert.True(unfedEngine.GetColonist(0).Somatic.Hunger < 0.85f);
    }

    [Fact]
    public void ColonistLogisticsEngine_CircadianDaylight01_ScalesRestUtilityAndRecoveryRate()
    {
        var engine = new ColonistLogisticsEngine(colonistCount: 1);
        ref var col = ref engine.GetColonist(0);
        col.Position = engine.DormitoryPos;
        col.TargetPosition = engine.DormitoryPos;
        col.ActiveAction = ColonistUtilityAction.RestInBed;
        col.Somatic.Hunger = 0.05f;
        col.Somatic.Thirst = 0.05f;
        col.Somatic.Fatigue = 0.65f;
        col.Somatic.CraftAffiliation = 0.0f;
        col.Somatic.SocialBonding = 0.0f;

        var dayAction = engine.EvaluateOptimalAction(0, daylight01: 1.0f, out _, out float dayScore);
        var nightAction = engine.EvaluateOptimalAction(0, daylight01: 0.0f, out _, out float nightScore);

        Assert.Equal(ColonistUtilityAction.RestInBed, dayAction);
        Assert.Equal(ColonistUtilityAction.RestInBed, nightAction);
        Assert.True(nightScore > dayScore, $"Night rest utility ({nightScore:F3}) must exceed day ({dayScore:F3}).");

        // Compare sleep recovery rate over 60 ticks at midnight vs noon
        var dayEngine = new ColonistLogisticsEngine(colonistCount: 1);
        var nightEngine = new ColonistLogisticsEngine(colonistCount: 1);
        SetupDormitorySleeper(dayEngine, fatigue: 0.80f);
        SetupDormitorySleeper(nightEngine, fatigue: 0.80f);

        for (ulong t = 0; t < 60; t++)
        {
            dayEngine.StepMicroTick(t, daylight01: 1.0f);
            nightEngine.StepMicroTick(t, daylight01: 0.0f);
        }

        float dayFatigueAfter = dayEngine.GetColonist(0).Somatic.Fatigue;
        float nightFatigueAfter = nightEngine.GetColonist(0).Somatic.Fatigue;
        Assert.True(nightFatigueAfter < dayFatigueAfter,
            $"Night sleep recovery should lower fatigue faster ({nightFatigueAfter:F4} vs {dayFatigueAfter:F4}).");
    }

    [Fact]
    public void PawnJobDriver3D_ConsumesStockpileFood_ForagesWithoutMagicRestoreWhenEmpty_And_ScalesRestByDaylight()
    {
        var world = BuildFlatStoneWorld(-2, 16, 4, -2, 16);
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(10.5f, 5.0f, 10.5f) };
        stockpile.Deposit(MaterialId.FloraPlumpHelmet, 2);

        // 1. Stockpile has food -> SeekFood consumes 1 unit & restores hunger
        var fedDriver = new PawnJobDriver3D { Stockpile = stockpile, Daylight01 = 1.0f };
        var fedNeeds = new PawnNeedTracker(301) { FoodSaturation = 0.15f };
        var breaks = new AdvancedMentalBreakSystem();
        var health = PawnHealthSet.CreateFresh();
        Vector3 pos = new(1.5f, 5.0f, 1.5f);
        Vector3 vel = Vector3.Zero;
        Vector3 diningTable = new(2.5f, 5.0f, 8.5f);

        Assert.Equal(PawnJobKind.SeekFood, fedDriver.EvaluateHighestPriorityJob(fedNeeds, breaks, 1.0f, out _));
        Assert.True(fedDriver.StartJob(PawnJobKind.SeekFood, diningTable, new VoxelPathfinder(), world, pos, 1UL));
        Assert.Equal(PawnJobKind.SeekFood, fedDriver.CurrentJob);

        for (ulong t = 1; t <= 1200 && fedDriver.CurrentJob != PawnJobKind.Idle; t++)
        {
            fedDriver.StepJobMicroTick(t, world, in health, fedNeeds, ref pos, ref vel, out _, out _, daylight01: 1.0f);
        }

        Assert.Equal(1, stockpile.GetUnits(MaterialId.FloraPlumpHelmet));
        Assert.Equal(1, fedDriver.TotalFoodConsumed);
        Assert.True(fedNeeds.FoodSaturation > 0.15f);

        // 2. Empty stockpile in barren world -> ForageFood, NO magical food saturation restore
        var emptyStockpile = new ConstructionMaterialStockpile { Position = new Vector3(10.5f, 5.0f, 10.5f) };
        var emptyDriver = new PawnJobDriver3D { Stockpile = emptyStockpile, Daylight01 = 1.0f };
        var unfedNeeds = new PawnNeedTracker(302) { FoodSaturation = 0.15f };

        Assert.Equal(PawnJobKind.ForageFood, emptyDriver.EvaluateHighestPriorityJob(unfedNeeds, breaks, 1.0f, out _));

        Vector3 unfedPos = new(1.5f, 5.0f, 1.5f);
        Vector3 unfedVel = Vector3.Zero;
        Assert.True(emptyDriver.StartJob(PawnJobKind.SeekFood, diningTable, new VoxelPathfinder(), world, unfedPos, 1UL));
        Assert.Equal(PawnJobKind.ForageFood, emptyDriver.CurrentJob);

        for (ulong t = 1; t <= 600 && emptyDriver.CurrentJob != PawnJobKind.Idle; t++)
        {
            emptyDriver.StepJobMicroTick(t, world, in health, unfedNeeds, ref unfedPos, ref unfedVel, out _, out _, daylight01: 1.0f);
        }

        Assert.Equal(PawnJobKind.Idle, emptyDriver.CurrentJob);
        Assert.Equal(0, emptyDriver.TotalFoodConsumed);
        Assert.Equal(0, emptyDriver.TotalForagedUnits);
        Assert.True(unfedNeeds.FoodSaturation <= 0.15f,
            $"Empty stockpile without wild flora must NOT magically restore FoodSaturation (got {unfedNeeds.FoodSaturation:F4}).");

        // 3. Mid-walk stockpile depletion -> transitions to ForageFood on arrival
        var depletedStock = new ConstructionMaterialStockpile { Position = new Vector3(10.5f, 5.0f, 10.5f) };
        depletedStock.Deposit(MaterialId.FloraPlumpHelmet, 1);
        var midDriver = new PawnJobDriver3D { Stockpile = depletedStock, Daylight01 = 1.0f };
        var midNeeds = new PawnNeedTracker(303) { FoodSaturation = 0.15f };
        Vector3 midPos = new(1.5f, 5.0f, 1.5f);
        Vector3 midVel = Vector3.Zero;

        Assert.True(midDriver.StartJob(PawnJobKind.SeekFood, diningTable, new VoxelPathfinder(), world, midPos, 1UL));
        Assert.Equal(PawnJobKind.SeekFood, midDriver.CurrentJob);
        Assert.Equal(1, depletedStock.Withdraw(MaterialId.FloraPlumpHelmet, 1)); // depleted while walking

        for (ulong t = 1; t <= 600 && midDriver.CurrentJob == PawnJobKind.SeekFood; t++)
        {
            midDriver.StepJobMicroTick(t, world, in health, midNeeds, ref midPos, ref midVel, out _, out _, daylight01: 1.0f);
        }

        Assert.NotEqual(PawnJobKind.SeekFood, midDriver.CurrentJob);
        Assert.Equal(0, midDriver.TotalFoodConsumed);
        Assert.True(midNeeds.FoodSaturation <= 0.15f);

        // 4. Circadian Daylight01 scales sleep threshold and rest recovery rate
        var tiredNeeds = new PawnNeedTracker(304) { RestEnergy = 0.50f, FoodSaturation = 0.90f, JoyLevel = 0.90f };
        var restDriver = new PawnJobDriver3D();
        Assert.Equal(PawnJobKind.Idle, restDriver.EvaluateHighestPriorityJob(tiredNeeds, breaks, daylight01: 1.0f, out _));
        Assert.Equal(PawnJobKind.SeekBed, restDriver.EvaluateHighestPriorityJob(tiredNeeds, breaks, daylight01: 0.0f, out _));

        Vector3 bedPos = new(4.5f, 5.0f, 4.5f);
        var daySleepDriver = new PawnJobDriver3D();
        var nightSleepDriver = new PawnJobDriver3D();
        var daySleepNeeds = new PawnNeedTracker(305) { RestEnergy = 0.20f, FoodSaturation = 0.90f };
        var nightSleepNeeds = new PawnNeedTracker(306) { RestEnergy = 0.20f, FoodSaturation = 0.90f };
        Vector3 pDay = bedPos, vDay = Vector3.Zero;
        Vector3 pNight = bedPos, vNight = Vector3.Zero;

        Assert.True(daySleepDriver.StartJob(PawnJobKind.SeekBed, bedPos, new VoxelPathfinder(), world, pDay, 1UL));
        Assert.True(nightSleepDriver.StartJob(PawnJobKind.SeekBed, bedPos, new VoxelPathfinder(), world, pNight, 1UL));

        for (ulong t = 1; t <= 60; t++)
        {
            daySleepDriver.StepJobMicroTick(t, world, in health, daySleepNeeds, ref pDay, ref vDay, out _, out _, daylight01: 1.0f);
            nightSleepDriver.StepJobMicroTick(t, world, in health, nightSleepNeeds, ref pNight, ref vNight, out _, out _, daylight01: 0.0f);
        }

        Assert.True(nightSleepNeeds.RestEnergy > daySleepNeeds.RestEnergy,
            $"Night sleep recovery ({nightSleepNeeds.RestEnergy:F4}) must outpace noon ({daySleepNeeds.RestEnergy:F4}).");
    }

    [Fact]
    public void HumanCastleSettlementEngine_ConsumesRealStockpileFood_ForagesWhenEmpty_And_RestsMoreAtNight()
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.HumanCastlePopulation, 2);
        bank.SetSliderValue(SliderId.HumanCastleMasonSecondsPerVoxel, 0.1f);
        bank.SetSliderValue(SliderId.HumanCastleWalkSpeed, 5.0f);
        bank.SetSliderValue(SliderId.HumanCastleCarryCapacity, 8.0f);
        var settings = HumanCastleSettings.FromBank(bank);

        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var plan = HumanCastlePlan.CreateNear(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty);
        Assert.NotNull(plan);

        // 1. Stockpile with real food -> workers consume from stockpile
        var fedWorld = BuildCastleTerrainWorld(strat, plan!);
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(plan!.WellX + 1, plan.G(plan.WellX + 1, plan.WellZ) + 1, plan.WellZ) };
        stockpile.Deposit(MaterialId.FloraPlumpHelmet, 10);

        var fedEngine = new HumanCastleSettlementEngine(plan, settings) { ColonyStockpile = stockpile };
        fedEngine.WithdrawFoodUnits(fedEngine.FoodStoreUnits);
        Assert.Equal(10, fedEngine.AvailableFoodUnits);

        for (ulong t = 0; t < 8000 && fedEngine.TotalFoodConsumed == 0; t++)
        {
            fedEngine.StepMicroTick(t, fedWorld, daylight01: 1.0f);
        }

        Assert.True(fedEngine.TotalFoodConsumed > 0, "Castle workers should consume real stockpile food when hungry.");
        Assert.True(stockpile.GetUnits(MaterialId.FloraPlumpHelmet) < 10, "Castle stockpile food units must decrement.");

        // 2. Empty stockpile -> workers transition to Forage, never Eat
        var emptyWorld = BuildCastleTerrainWorld(strat, plan);
        var emptyStock = new ConstructionMaterialStockpile { Position = stockpile.Position };
        var emptyEngine = new HumanCastleSettlementEngine(plan, settings) { ColonyStockpile = emptyStock };
        emptyEngine.WithdrawFoodUnits(emptyEngine.FoodStoreUnits);
        Assert.Equal(0, emptyEngine.AvailableFoodUnits);

        bool sawEat = false;
        bool sawForage = false;
        for (ulong t = 0; t < 8000; t++)
        {
            emptyEngine.StepMicroTick(t, emptyWorld, daylight01: 1.0f);
            if (emptyEngine.GetActivityCount(HumanCastleActivity.Eat) > 0) sawEat = true;
            if (emptyEngine.GetActivityCount(HumanCastleActivity.Forage) > 0) sawForage = true;
        }

        Assert.False(sawEat, "Workers must NOT enter Eat activity when the castle larder and stockpile are empty.");
        Assert.True(sawForage, "Workers must transition to Forage when food stores are empty.");

        // 3. Circadian Daylight01 affects rest/sleep frequency
        var dayWorld = BuildCastleTerrainWorld(strat, plan);
        var nightWorld = BuildCastleTerrainWorld(strat, plan);
        var dayEngine = new HumanCastleSettlementEngine(plan, settings);
        var nightEngine = new HumanCastleSettlementEngine(plan, settings);

        int dayRestTicks = 0;
        int nightRestTicks = 0;
        for (ulong t = 0; t < 9000; t++)
        {
            dayEngine.StepMicroTick(t, dayWorld, daylight01: 1.0f);
            nightEngine.StepMicroTick(t, nightWorld, daylight01: 0.0f);
            dayRestTicks += dayEngine.GetActivityCount(HumanCastleActivity.Rest);
            nightRestTicks += nightEngine.GetActivityCount(HumanCastleActivity.Rest);
        }

        Assert.True(nightRestTicks > dayRestTicks,
            $"Nighttime rest ticks ({nightRestTicks}) must exceed daytime rest ticks ({dayRestTicks}).");
    }

    // ---------------------------------------------------------------------------------------------------------
    // 3. CreatureSomaticState & FoodWebEcosystem across all 7 creature engines
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void AllSevenCreatureEngines_CircadianActivity01_SeparatesNocturnalFromDiurnal()
    {
        const int steps = 240;

        // 1. CavernLizardEcologyEngine (nocturnal)
        var lizDay = CavernLizardEcologyEngine.CreateLizard(1, CavernLizardKind.PinkClimber, Vector3.Zero);
        var lizNight = CavernLizardEcologyEngine.CreateLizard(2, CavernLizardKind.PinkClimber, Vector3.Zero);
        var lizSomDay = CavernLizardEcologyEngine.CreateLizardSomatic(CavernLizardKind.PinkClimber, seed: 101u, initialDaylight01: 0.5f);
        var lizSomNight = CavernLizardEcologyEngine.CreateLizardSomatic(CavernLizardKind.PinkClimber, seed: 101u, initialDaylight01: 0.5f);

        // 2. MarineEcologyEngine (ReefMantaRay = diurnal, AbyssalAngler = nocturnal, shallow 2m depth so daylight reaches)
        var marineDay = new MarineEcologyEngine(8);
        var marineNight = new MarineEcologyEngine(8);
        int mantaDay = marineDay.SpawnCreature(CreatureSpeciesId.ReefMantaRay, Vector3.Zero, 2f, 15f, 0f, 0f);
        int mantaNight = marineNight.SpawnCreature(CreatureSpeciesId.ReefMantaRay, Vector3.Zero, 2f, 15f, 0f, 0f);
        int anglerDay = marineDay.SpawnCreature(CreatureSpeciesId.AbyssalAngler, Vector3.Zero, 2f, 15f, 0f, 0f);
        int anglerNight = marineNight.SpawnCreature(CreatureSpeciesId.AbyssalAngler, Vector3.Zero, 2f, 15f, 0f, 0f);

        // 3. SkyCreatureEcologyEngine (diurnal)
        var skyDay = new SkyCreatureEcologyEngine(4);
        var skyNight = new SkyCreatureEcologyEngine(4);
        skyDay.SpawnCreature(SkyCreatureKind.SoarManta, new Vector3(0f, 155f, 0f));
        skyNight.SpawnCreature(SkyCreatureKind.SoarManta, new Vector3(0f, 155f, 0f));

        // 4. DropbugAmbushEngine (nocturnal)
        var dropDay = new DropbugAmbushEngine(new Vector3(0f, 10f, 0f));
        var dropNight = new DropbugAmbushEngine(new Vector3(0f, 10f, 0f));

        // 5. CentipedeKinematicsEngine (nocturnal)
        var centDay = new CentipedeKinematicsEngine();
        var centNight = new CentipedeKinematicsEngine();
        centDay.Initialize(Vector3.Zero);
        centNight.Initialize(Vector3.Zero);

        // 6. VultureKinematicsAndHarpoonEngine (diurnal)
        var vultDay = new VultureKinematicsAndHarpoonEngine(new Vector3(0f, 20f, 0f));
        var vultNight = new VultureKinematicsAndHarpoonEngine(new Vector3(0f, 20f, 0f));

        // 7. ScavengerTribeAndBallisticsEngine (diurnal)
        var scavDay = new ScavengerTribeAndBallisticsEngine();
        var scavNight = new ScavengerTribeAndBallisticsEngine();

        for (ulong t = 0; t < steps; t++)
        {
            CavernLizardEcologyEngine.StepLizardMicroTick(ref lizDay, ref lizSomDay, t, Vector3.Zero, false, false, daylight01: 1.0f);
            CavernLizardEcologyEngine.StepLizardMicroTick(ref lizNight, ref lizSomNight, t, Vector3.Zero, false, false, daylight01: 0.05f);

            marineDay.StepMicroTick(t, 0f, 1.0f, 1.0f, daylight01: 1.0f);
            marineNight.StepMicroTick(t, 0f, 1.0f, 1.0f, daylight01: 0.05f);

            skyDay.StepMicroTick(t, 0f, 0f, null, 0f, daylight01: 1.0f);
            skyNight.StepMicroTick(t, 0f, 0f, null, 0f, daylight01: 0.05f);

            dropDay.StepSimulation(t, ReadOnlySpan<Vector3>.Empty, ReadOnlySpan<Vector3>.Empty, ReadOnlySpan<ulong>.Empty, null, 9.81f, daylight01: 1.0f);
            dropNight.StepSimulation(t, ReadOnlySpan<Vector3>.Empty, ReadOnlySpan<Vector3>.Empty, ReadOnlySpan<ulong>.Empty, null, 9.81f, daylight01: 0.05f);

            centDay.StepSimulation(Vector3.UnitX, 2.0f, null, -9.81f, t, daylight01: 1.0f);
            centNight.StepSimulation(Vector3.UnitX, 2.0f, null, -9.81f, t, daylight01: 0.05f);

            vultDay.StepFlightSimulation(t, Vector3.UnitZ, 4.0f, -9.81f, null, daylight01: 1.0f);
            vultNight.StepFlightSimulation(t, Vector3.UnitZ, 4.0f, -9.81f, null, daylight01: 0.05f);

            scavDay.StepSimulation(t, daylight01: 1.0f);
            scavNight.StepSimulation(t, daylight01: 0.05f);
        }

        // Nocturnal creatures must be more active at night
        Assert.True(lizSomNight.CircadianActivity01 > lizSomDay.CircadianActivity01);
        Assert.True(marineDay.TryGetSomaticState(anglerDay, out var angDaySom));
        Assert.True(marineNight.TryGetSomaticState(anglerNight, out var angNightSom));
        Assert.True(angNightSom.CircadianActivity01 > angDaySom.CircadianActivity01);
        Assert.True(dropNight.Somatic.CircadianActivity01 > dropDay.Somatic.CircadianActivity01);
        Assert.True(centNight.Somatic.CircadianActivity01 > centDay.Somatic.CircadianActivity01);

        // Diurnal creatures must be more active during daylight
        Assert.True(marineDay.TryGetSomaticState(mantaDay, out var manDaySom));
        Assert.True(marineNight.TryGetSomaticState(mantaNight, out var manNightSom));
        Assert.True(manDaySom.CircadianActivity01 > manNightSom.CircadianActivity01);
        Assert.True(skyDay.Somatics[0].CircadianActivity01 > skyNight.Somatics[0].CircadianActivity01);
        Assert.True(vultDay.Somatic.CircadianActivity01 > vultNight.Somatic.CircadianActivity01);
        Assert.True(scavDay.Somatic.CircadianActivity01 > scavNight.Somatic.CircadianActivity01);
    }

    [Fact]
    public void AllSevenCreatureEngines_RealBiomassConsumption_UpdatesFoodWebEcosystem()
    {
        var foodWeb = new FoodWebEcosystem();
        var flora = new TrophicBiomassNode("CaveFlora", TrophicLevel.PrimaryProducer, initialBiomass: 500f, carryingCapacity: 600f);
        var herbivore = new TrophicBiomassNode("CavePrey", TrophicLevel.PrimaryConsumer, initialBiomass: 500f, carryingCapacity: 600f);
        var mesopredator = new TrophicBiomassNode("SkyPrey", TrophicLevel.SecondaryConsumer, initialBiomass: 500f, carryingCapacity: 600f);
        foodWeb.AddNode(flora);
        foodWeb.AddNode(herbivore);
        foodWeb.AddNode(mesopredator);

        // 1. CavernLizardEcologyEngine
        float herbBefore = herbivore.CurrentBiomass;
        var lizard = CavernLizardEcologyEngine.CreateLizard(10, CavernLizardKind.RedApex, Vector3.Zero);
        var lizSom = CavernLizardEcologyEngine.CreateLizardSomatic(CavernLizardKind.RedApex);
        lizSom.Hunger01 = 0.80f;
        for (ulong t = 0; t < 60; t++)
        {
            CavernLizardEcologyEngine.StepLizardMicroTick(
                ref lizard, ref lizSom, t, new Vector3(0.5f, 0f, 0f), true, false,
                daylight01: 0.05f, availablePreyBiomassKg: 10f, foodWeb: foodWeb, preySpeciesId: "CavePrey");
        }
        Assert.True(lizSom.TotalConsumedBiomassKg > 0f);
        Assert.True(herbivore.CurrentBiomass < herbBefore);

        // 2. MarineEcologyEngine (ReefMantaRay grazes PrimaryProducer once Hunger01 > 0.30)
        float floraBeforeMarine = flora.CurrentBiomass;
        var marine = new MarineEcologyEngine(4);
        marine.SpawnCreature(CreatureSpeciesId.ReefMantaRay, Vector3.Zero, 4f, 15f, 0f, 0f);
        for (ulong t = 0; t < 3600; t++)
        {
            marine.StepMicroTick(t, 0f, 1.0f, 1.0f, daylight01: 1.0f, foodWeb: foodWeb);
        }
        Assert.True(marine.TotalConsumedBiomassKg > 0f);
        Assert.True(flora.CurrentBiomass < floraBeforeMarine);

        // 3. SkyCreatureEcologyEngine (SoarManta grazes PrimaryProducer once Hunger01 > 0.30)
        float floraBeforeSky = flora.CurrentBiomass;
        var sky = new SkyCreatureEcologyEngine(4);
        sky.SpawnCreature(SkyCreatureKind.SoarManta, new Vector3(0f, 155f, 0f));
        for (ulong t = 0; t < 3600; t++)
        {
            sky.StepMicroTick(t, 0f, 0f, null, 0f, daylight01: 1.0f, foodWeb: foodWeb);
        }
        Assert.True(sky.TotalConsumedBiomassKg > 0f);
        Assert.True(flora.CurrentBiomass < floraBeforeSky);

        // 4. DropbugAmbushEngine (ceiling ambush -> MandibularClamp -> ConsumePreyBiomass)
        float herbBeforeDropbug = herbivore.CurrentBiomass;
        var dropbug = new DropbugAmbushEngine(new Vector3(0f, 8f, 0f));
        dropbug.Somatic.Hunger01 = 0.80f;
        Vector3[] targetPos = [new Vector3(0f, 3f, 0f)];
        Vector3[] targetVel = [Vector3.Zero];
        ulong[] targetIds = [42UL];
        for (ulong t = 0; t < 180; t++)
        {
            dropbug.StepSimulation(t, targetPos, targetVel, targetIds, null, 9.81f, daylight01: 0.05f, foodWeb: foodWeb, preySpeciesId: "CavePrey", preyBodyMassKg: 20f);
        }
        Assert.True(dropbug.TotalConsumedBiomassKg > 0f);
        Assert.True(herbivore.CurrentBiomass < herbBeforeDropbug);

        // 5. CentipedeKinematicsEngine (dual-contact electrocution -> ConsumeShockedPrey)
        float herbBeforeCent = herbivore.CurrentBiomass;
        var centipede = new CentipedeKinematicsEngine();
        centipede.Initialize(Vector3.Zero, segmentCount: 6, chunkRadius: 0.5f, segmentSpacing: 0.35f);
        centipede.Somatic.Hunger01 = 0.80f;
        bool shocked = centipede.TryDischargeElectrocution(
            new Vector3(0f, 0f, -0.35f), targetRadius: 1.0f,
            out _, out _, isSubmergedInFluid: false, preyMassKg: 12f, foodWeb: foodWeb, preySpeciesId: "CavePrey", microTickIndex: 100UL);
        Assert.True(shocked);
        Assert.True(centipede.TotalConsumedBiomassKg > 0f);
        Assert.True(herbivore.CurrentBiomass < herbBeforeCent);

        // 6. VultureKinematicsAndHarpoonEngine (harpoon embeds & reels in -> ConsumeReeledPrey)
        float mesoBeforeVulture = mesopredator.CurrentBiomass;
        var vultureWorld = new VoxelWorld();
        for (int x = -4; x <= 4; x++)
            for (int y = 0; y <= 24; y++)
                vultureWorld.SetVoxel(x, y, 8, Voxel.CreateSolid(MaterialId.RockGranite));
        var vulture = new VultureKinematicsAndHarpoonEngine(new Vector3(0f, 12f, 5f));
        vulture.Somatic.Hunger01 = 0.80f;
        Assert.True(vulture.TryFireHarpoon(new Vector3(0f, 12f, 9f), targetId: 77UL, useLeftPylon: true));
        for (ulong t = 0; t < 180; t++)
        {
            vulture.StepFlightSimulation(t, Vector3.Zero, 0f, -9.81f, vultureWorld, daylight01: 1.0f, foodWeb: foodWeb, preySpeciesId: "SkyPrey", preyMassKg: 25f);
        }
        Assert.True(vulture.TotalConsumedBiomassKg > 0f);
        Assert.True(mesopredator.CurrentBiomass < mesoBeforeVulture);

        // 7. ScavengerTribeAndBallisticsEngine (diurnal foraging updates FoodWebEcosystem)
        float floraBeforeScav = flora.CurrentBiomass;
        var scavenger = new ScavengerTribeAndBallisticsEngine();
        scavenger.Somatic.Hunger01 = 0.80f;
        scavenger.StepSimulation(60UL, daylight01: 1.0f, foodWeb: foodWeb, availableForageBiomassKg: 2.5f);
        Assert.True(scavenger.TotalConsumedBiomassKg > 0f);
        Assert.True(flora.CurrentBiomass < floraBeforeScav);
        Assert.True(scavenger.Somatic.Hunger01 < 0.80f);

        Assert.True(foodWeb.TotalRealTimeConsumedKg > 0f);
    }

    [Fact]
    public void AllSevenCreatureEngines_MultiSpeciesGenome_ScalesSomaticTraitsAndKinematics()
    {
        var lightSlow = new MultiSpeciesGenome
        {
            Species = SpeciesArchetype.SubterraneanLizard,
            Stature = 0.55f,
            BoneDensity = 0.45f,
            MuscleFastTwitchRatio = 0.10f,
            MetabolicRate = 0.50f,
            CaloricEfficiency = 2.00f,
            KeratinPlateThickness = 0.5f,
            SensoryPitOrganSensitivity = 0.15f,
            LineageHash = 111UL
        };
        var heavyFast = new MultiSpeciesGenome
        {
            Species = SpeciesArchetype.SubterraneanLizard,
            Stature = 2.10f,
            BoneDensity = 2.40f,
            MuscleFastTwitchRatio = 0.95f,
            MetabolicRate = 2.20f,
            CaloricEfficiency = 0.75f,
            KeratinPlateThickness = 18.0f,
            SensoryPitOrganSensitivity = 1.85f,
            LineageHash = 222UL
        };

        // 1. CavernLizardEcologyEngine
        var lizLightSom = CavernLizardEcologyEngine.CreateLizardSomatic(CavernLizardKind.RedApex, genome: lightSlow);
        var lizHeavySom = CavernLizardEcologyEngine.CreateLizardSomatic(CavernLizardKind.RedApex, genome: heavyFast);
        AssertScaledUp(lizLightSom, lizHeavySom);

        var lizLight = CavernLizardEcologyEngine.CreateLizard(1, CavernLizardKind.RedApex, Vector3.Zero);
        var lizHeavy = CavernLizardEcologyEngine.CreateLizard(2, CavernLizardKind.RedApex, Vector3.Zero);
        for (ulong t = 0; t < 30; t++)
        {
            CavernLizardEcologyEngine.StepLizardMicroTick(ref lizLight, ref lizLightSom, t, new Vector3(50f, 0f, 0f), true, false, daylight01: 0.05f);
            CavernLizardEcologyEngine.StepLizardMicroTick(ref lizHeavy, ref lizHeavySom, t, new Vector3(50f, 0f, 0f), true, false, daylight01: 0.05f);
        }
        Assert.True(lizHeavy.Position.X > lizLight.Position.X);

        // 2. MarineEcologyEngine
        var marineLight = new MarineEcologyEngine(4);
        var marineHeavy = new MarineEcologyEngine(4);
        int mLight = marineLight.SpawnCreature(CreatureSpeciesId.ReefMantaRay, Vector3.Zero, 10f, 20f, 0f, 0f);
        int mHeavy = marineHeavy.SpawnCreature(CreatureSpeciesId.ReefMantaRay, Vector3.Zero, 10f, 20f, 0f, 0f);
        Assert.True(marineLight.ApplyGenome(mLight, in lightSlow));
        Assert.True(marineHeavy.ApplyGenome(mHeavy, in heavyFast));
        Assert.True(marineLight.TryGetSomaticState(mLight, out var mLightSom));
        Assert.True(marineHeavy.TryGetSomaticState(mHeavy, out var mHeavySom));
        AssertScaledUp(mLightSom, mHeavySom);

        // 3. SkyCreatureEcologyEngine
        var skyLight = new SkyCreatureEcologyEngine(4);
        var skyHeavy = new SkyCreatureEcologyEngine(4);
        int sLight = skyLight.SpawnCreature(SkyCreatureKind.SoarManta, new Vector3(0f, 155f, 0f));
        int sHeavy = skyHeavy.SpawnCreature(SkyCreatureKind.SoarManta, new Vector3(0f, 155f, 0f));
        Assert.True(skyLight.ApplyGenome(sLight, in lightSlow));
        Assert.True(skyHeavy.ApplyGenome(sHeavy, in heavyFast));
        AssertScaledUp(skyLight.Somatics[sLight], skyHeavy.Somatics[sHeavy]);
        for (ulong t = 0; t < 30; t++)
        {
            skyLight.StepMicroTick(t, 0f, 0f, null, 0f, daylight01: 1.0f);
            skyHeavy.StepMicroTick(t, 0f, 0f, null, 0f, daylight01: 1.0f);
        }
        Assert.True(skyHeavy.Creatures[sHeavy].Velocity.Length() > skyLight.Creatures[sLight].Velocity.Length());

        // 4. DropbugAmbushEngine
        var dropLight = new DropbugAmbushEngine(new Vector3(0f, 10f, 0f));
        var dropHeavy = new DropbugAmbushEngine(new Vector3(0f, 10f, 0f));
        dropLight.ApplyGenome(in lightSlow);
        dropHeavy.ApplyGenome(in heavyFast);
        AssertScaledUp(dropLight.Somatic, dropHeavy.Somatic);

        // 5. CentipedeKinematicsEngine
        var centLight = new CentipedeKinematicsEngine();
        var centHeavy = new CentipedeKinematicsEngine();
        centLight.Initialize(Vector3.Zero);
        centHeavy.Initialize(Vector3.Zero);
        centLight.ApplyGenome(in lightSlow);
        centHeavy.ApplyGenome(in heavyFast);
        AssertScaledUp(centLight.Somatic, centHeavy.Somatic);
        for (ulong t = 0; t < 30; t++)
        {
            centLight.StepSimulation(Vector3.UnitX, 4.0f, null, 0f, t, daylight01: 0.05f);
            centHeavy.StepSimulation(Vector3.UnitX, 4.0f, null, 0f, t, daylight01: 0.05f);
        }
        Assert.True(centHeavy.Chunks[0].Position.X > centLight.Chunks[0].Position.X);

        // 6. VultureKinematicsAndHarpoonEngine
        var vultLight = new VultureKinematicsAndHarpoonEngine(Vector3.Zero);
        var vultHeavy = new VultureKinematicsAndHarpoonEngine(Vector3.Zero);
        vultLight.ApplyGenome(in lightSlow);
        vultHeavy.ApplyGenome(in heavyFast);
        AssertScaledUp(vultLight.Somatic, vultHeavy.Somatic);
        for (ulong t = 0; t < 30; t++)
        {
            vultLight.StepFlightSimulation(t, Vector3.UnitZ, 8.0f, 0f, null, daylight01: 1.0f);
            vultHeavy.StepFlightSimulation(t, Vector3.UnitZ, 8.0f, 0f, null, daylight01: 1.0f);
        }
        Assert.True(vultHeavy.TorsoPosition.Z > vultLight.TorsoPosition.Z);

        // 7. ScavengerTribeAndBallisticsEngine
        var scavLight = new ScavengerTribeAndBallisticsEngine();
        var scavHeavy = new ScavengerTribeAndBallisticsEngine();
        scavLight.ApplyGenome(in lightSlow);
        scavHeavy.ApplyGenome(in heavyFast);
        AssertScaledUp(scavLight.Somatic, scavHeavy.Somatic);
        Assert.True(scavLight.TryThrowSpear(Vector3.Zero, Vector3.UnitZ, out var velLight, out _, out _));
        Assert.True(scavHeavy.TryThrowSpear(Vector3.Zero, Vector3.UnitZ, out var velHeavy, out _, out _));
        Assert.True(velHeavy.Length() > velLight.Length());
    }

    // ---------------------------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------------------------

    private static void AssertScaledUp(in CreatureSomaticState low, in CreatureSomaticState high)
    {
        Assert.True(high.SizeScale > low.SizeScale, $"Expected SizeScale {high.SizeScale:F3} > {low.SizeScale:F3}");
        Assert.True(high.SpeedScale > low.SpeedScale, $"Expected SpeedScale {high.SpeedScale:F3} > {low.SpeedScale:F3}");
        Assert.True(high.MetabolismScale > low.MetabolismScale, $"Expected MetabolismScale {high.MetabolismScale:F3} > {low.MetabolismScale:F3}");
        Assert.True(high.AggressionScale > low.AggressionScale, $"Expected AggressionScale {high.AggressionScale:F3} > {low.AggressionScale:F3}");
    }

    private static void SetupDormitorySleeper(ColonistLogisticsEngine engine, float fatigue)
    {
        ref var col = ref engine.GetColonist(0);
        col.Position = engine.DormitoryPos;
        col.TargetPosition = engine.DormitoryPos;
        col.ActiveAction = ColonistUtilityAction.RestInBed;
        col.Somatic.Hunger = 0.05f;
        col.Somatic.Thirst = 0.05f;
        col.Somatic.Fatigue = fatigue;
        col.Somatic.CraftAffiliation = 0.0f;
        col.Somatic.SocialBonding = 0.0f;
    }

    [Fact]
    public void RealFoodContainerAndExclusiveBedClaims_AcrossDriversAndSettlements()
    {
        var world = BuildFlatStoneWorld(-2, 16, 4, -2, 16);
        // Place a real wood oak bed block at (4, 5, 4)
        world.SetVoxel(4, 4, 4, Voxel.CreateArchitectural(MaterialId.WoodOak));

        // 1. PawnJobDriver3D with no Stockpile and no FoodContainer must forage, NOT conjure food
        var barrenDriver = new PawnJobDriver3D();
        var barrenNeeds = new PawnNeedTracker(401) { FoodSaturation = 0.12f };
        var breaks = new AdvancedMentalBreakSystem();
        var health = PawnHealthSet.CreateFresh();
        Assert.Equal(PawnJobKind.ForageFood, barrenDriver.EvaluateHighestPriorityJob(barrenNeeds, breaks, 1.0f, out _));
        Vector3 p0 = new(1.5f, 5.0f, 1.5f);
        Vector3 v0 = Vector3.Zero;
        Assert.True(barrenDriver.StartJob(PawnJobKind.SeekFood, new Vector3(2.5f, 5.0f, 2.5f), new VoxelPathfinder(), world, p0, 1UL));
        Assert.Equal(PawnJobKind.ForageFood, barrenDriver.CurrentJob);
        for (ulong t = 1; t <= 400 && barrenDriver.CurrentJob != PawnJobKind.Idle; t++)
        {
            barrenDriver.StepJobMicroTick(t, world, in health, barrenNeeds, ref p0, ref v0, out _, out _, daylight01: 1.0f);
        }
        Assert.Equal(0, barrenDriver.TotalFoodConsumed);
        Assert.True(barrenNeeds.FoodSaturation <= 0.12f);

        // 2. PawnJobDriver3D consumes real HardtackDwarfBread from SimItemContainer
        var crate = new SimItemContainer(501, new FixedString64("Larder"), capacity: 8, maxWeightKg: 50f, voxelX: 2, voxelY: 5, voxelZ: 2);
        var bread = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.HardtackDwarfBread, quality: SimItemQuality.Standard);
        Assert.True(crate.TryInsertItem(ref bread, out _));
        var containerDriver = new PawnJobDriver3D { FoodContainer = crate };
        var containerNeeds = new PawnNeedTracker(402) { FoodSaturation = 0.12f };
        Vector3 pc = new(1.5f, 5.0f, 1.5f), vc = Vector3.Zero;
        Assert.Equal(PawnJobKind.SeekFood, containerDriver.EvaluateHighestPriorityJob(containerNeeds, breaks, 1.0f, out _));
        Assert.True(containerDriver.StartJob(PawnJobKind.SeekFood, new Vector3(2.5f, 5.0f, 2.5f), new VoxelPathfinder(), world, pc, 1UL));
        for (ulong t = 1; t <= 200 && containerDriver.CurrentJob != PawnJobKind.Idle; t++)
        {
            containerDriver.StepJobMicroTick(t, world, in health, containerNeeds, ref pc, ref vc, out _, out _, daylight01: 1.0f);
        }
        Assert.Equal(0, crate.ItemCount);
        Assert.Equal(1, containerDriver.TotalFoodConsumed);
        Assert.True(containerNeeds.FoodSaturation > 0.80f);

        // 3. PawnJobDriver3D caps claims to real beds in world, claims exclusive BedPool slot, and releases on wake
        var bedPool = new StockpileReservationPool(64);
        var sleeper1 = new PawnJobDriver3D { BedPool = bedPool };
        var sleeper2 = new PawnJobDriver3D { BedPool = bedPool };
        var sNeeds1 = new PawnNeedTracker(403) { RestEnergy = 0.15f, FoodSaturation = 0.90f };
        var sNeeds2 = new PawnNeedTracker(404) { RestEnergy = 0.15f, FoodSaturation = 0.90f };
        Vector3 bedGoal = new(4.5f, 5.0f, 4.5f);
        Vector3 ps1 = bedGoal, vs1 = Vector3.Zero, ps2 = bedGoal, vs2 = Vector3.Zero;
        Assert.True(sleeper1.StartJob(PawnJobKind.SeekBed, bedGoal, new VoxelPathfinder(), world, ps1, 1UL));
        Assert.True(sleeper2.StartJob(PawnJobKind.SeekBed, bedGoal, new VoxelPathfinder(), world, ps2, 1UL));
        Assert.True(sleeper1.ClaimedBedSlot >= 0);
        Assert.Equal(-1, sleeper2.ClaimedBedSlot); // only 1 real WoodOak bed exists at (4,4,4)
        for (ulong t = 1; t <= 6000 && sleeper1.CurrentJob == PawnJobKind.SeekBed; t++)
        {
            sleeper1.StepJobMicroTick(t, world, in health, sNeeds1, ref ps1, ref vs1, out _, out _, daylight01: 0.0f);
        }
        Assert.Equal(-1, sleeper1.ClaimedBedSlot);
        Assert.True(sNeeds1.RestEnergy >= 0.95f);

        // Place a 2nd real wood bed so two sleepers can claim distinct exclusive slots simultaneously
        world.SetVoxel(5, 4, 4, Voxel.CreateArchitectural(MaterialId.WoodOak));
        sNeeds1.RestEnergy = 0.15f;
        Assert.True(sleeper1.StartJob(PawnJobKind.SeekBed, bedGoal, new VoxelPathfinder(), world, ps1, 6001UL));
        Assert.True(sleeper2.StartJob(PawnJobKind.SeekBed, bedGoal, new VoxelPathfinder(), world, ps2, 6001UL));
        Assert.True(sleeper1.ClaimedBedSlot >= 0);
        Assert.True(sleeper2.ClaimedBedSlot >= 0);
        Assert.NotEqual(sleeper1.ClaimedBedSlot, sleeper2.ClaimedBedSlot);
        Assert.True(sleeper1.StartJob(PawnJobKind.Idle, bedGoal, new VoxelPathfinder(), world, ps1, 6002UL));
        Assert.True(sleeper2.StartJob(PawnJobKind.Idle, bedGoal, new VoxelPathfinder(), world, ps2, 6002UL));

        // Architectural stone floor alone (with no wood bed) must NOT count as a bed
        var stoneWorld = BuildFlatStoneWorld(-2, 16, 4, -2, 16);
        stoneWorld.SetVoxel(4, 4, 4, Voxel.CreateArchitectural(MaterialId.RockLimestone));
        var stoneDriver = new PawnJobDriver3D { BedPool = bedPool };
        var stoneNeeds = new PawnNeedTracker(405) { RestEnergy = 0.15f, FoodSaturation = 0.90f };
        Vector3 pStone = bedGoal, vStone = Vector3.Zero;
        Assert.True(stoneDriver.StartJob(PawnJobKind.SeekBed, bedGoal, new VoxelPathfinder(), stoneWorld, pStone, 1UL));
        Assert.Equal(-1, stoneDriver.ClaimedBedSlot);
        stoneDriver.StepJobMicroTick(1UL, stoneWorld, in health, stoneNeeds, ref pStone, ref vStone, out _, out _, daylight01: 0.0f);
        Assert.True(stoneNeeds.BedQualityComfort <= 0.35f);

        var stoneLog = new ColonistLogisticsEngine(colonistCount: 2);
        ref var stoneCol = ref stoneLog.GetColonist(0);
        stoneCol.Position = bedGoal;
        stoneCol.TargetPosition = bedGoal;
        stoneCol.Somatic.Fatigue = 0.95f;
        stoneLog.DormitoryPos = bedGoal;
        stoneLog.StepMicroTick(0UL, stoneWorld, stratigraphy: null, daylight01: 0.0f);
        Assert.Equal(0, stoneLog.ClaimedBedCount);

        // 4. ColonistLogisticsEngine defaults to 0 pantry food and 0 fake beds; 1 bed cannot be claimed by 2 colonists
        var logEngine = new ColonistLogisticsEngine(colonistCount: 2) { DormitoryBedCount = 1 };
        Assert.Equal(0, logEngine.FoodStoreUnits);
        for (int i = 0; i < 2; i++)
        {
            ref var col = ref logEngine.GetColonist(i);
            col.Position = logEngine.DormitoryPos;
            col.TargetPosition = logEngine.DormitoryPos;
            col.Somatic.Hunger = 0.05f;
            col.Somatic.Thirst = 0.05f;
            col.Somatic.Fatigue = 0.95f;
            col.Somatic.CraftAffiliation = 0.0f;
            col.Somatic.SocialBonding = 0.0f;
        }
        logEngine.StepMicroTick(0UL, daylight01: 0.0f);
        Assert.Equal(1, logEngine.ClaimedBedCount);
        Assert.True((logEngine.GetClaimedBedSlot(0) != ushort.MaxValue) ^ (logEngine.GetClaimedBedSlot(1) != ushort.MaxValue),
            "Exactly one colonist may claim the single available bed.");

        // 5. HumanCastleSettlementEngine defaults to 0 larder food and claims exclusive ward beds when resting
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.HumanCastlePopulation, 3);
        var settings = HumanCastleSettings.FromBank(bank);
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var plan = HumanCastlePlan.CreateNear(strat, settings, 0, 0, ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty)!;
        var castleWorld = BuildCastleTerrainWorld(strat, plan);
        var castleEngine = new HumanCastleSettlementEngine(plan, settings) { BedCount = 1 };
        Assert.Equal(0, castleEngine.FoodStoreUnits);
        bool sawSingleBedClaim = false;
        for (ulong t = 0; t < 12000; t++)
        {
            castleEngine.StepMicroTick(t, castleWorld, daylight01: 0.0f);
            Assert.InRange(castleEngine.ClaimedBedCount, 0, 1);
            if (castleEngine.ClaimedBedCount == 1) sawSingleBedClaim = true;
        }
        Assert.True(sawSingleBedClaim, "At most 1 castle worker may claim the single available ward bed.");
    }

    private static VoxelWorld BuildFlatStoneWorld(int minX, int maxX, int floorY, int minZ, int maxZ)
    {
        var world = new VoxelWorld();
        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                world.SetVoxel(x, floorY, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        return world;
    }

    private static VoxelWorld BuildCastleTerrainWorld(GeologicalStratigraphyGenerator strat, HumanCastlePlan plan, int depth = 30)
    {
        var world = new VoxelWorld();
        int r = plan.Reach + 14;
        int cx = plan.Site.CenterX;
        int cz = plan.Site.CenterZ;
        int minY = int.MaxValue;
        for (int z = cz - r; z <= cz + r; z++)
        {
            for (int x = cx - r; x <= cx + r; x++)
            {
                int g = strat.GetSurfaceElevation(x, z);
                minY = Math.Min(minY, g - depth);
                for (int y = g - depth; y <= g; y++)
                {
                    StratumSample s = strat.SampleVoxel(x, y, z);
                    if (s.IsSolid)
                    {
                        world.SetVoxel(x, y, z, Voxel.CreateSolid(s.EffectiveMaterial));
                    }
                }
            }
        }
        for (int y = minY; y <= plan.TowerTopY + 16; y += 16)
        {
            for (int z = cz - r; z <= cz + r + 16; z += 16)
            {
                for (int x = cx - r; x <= cx + r + 16; x += 16)
                {
                    world.GetOrCreateChunk(VoxelWorld.WorldToChunk(x, y, z, out _, out _, out _));
                }
            }
        }
        return world;
    }
}
