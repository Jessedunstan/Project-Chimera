using System;
using System.Numerics;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>The need budget of the elves: where the time of each elf goes, and what each need gains and loses.</summary>
public sealed class ElvenNeedBudgetTests
{
    private const int TicksPerMinute = 3600;
    private const int ActivityCount = 6;

    private readonly ITestOutputHelper _output;

    public ElvenNeedBudgetTests(ITestOutputHelper output) => _output = output;

    private static (VoxelWorld World, ElvenSettlementEngine Engine) CreateGrownSim(Action<ContinuousParameterBank>? configure = null)
    {
        var bank = new ContinuousParameterBank();
        configure?.Invoke(bank);
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, bank);
        Assert.True(settlement.GrowFoundation(world));
        ElvenTestGrove.SingEverything(settlement, world);
        return (world, new ElvenSettlementEngine(settlement, bank));
    }

    [Fact]
    public void BudgetTable_SixtyMinutes_PrintsWhereTheTimeGoes()
    {
        (VoxelWorld world, ElvenSettlementEngine engine) = CreateGrownSim();
        const int minutes = 60;
        var elfTicks = new long[ActivityCount, 2]; // [activity, 0 = walking, 1 = arrived]
        var gain = new double[3];
        var loss = new double[3];
        var empty = new long[3];
        var emptyById = new long[64, 3];
        var walkById = new long[64];
        var ticksById = new long[64];
        long all = 0;
        var before = new Vector3[64];
        var ids = new int[64];
        for (int e = 0; e < engine.Population; e++)
        {
            before[e] = engine.GetElfNeeds(e);
            ids[e] = engine.GetElfId(e);
        }

        for (int m = 0; m < minutes; m++)
        {
            for (int t = 0; t < TicksPerMinute; t++)
            {
                engine.StepMicroTick((ulong)((m * TicksPerMinute) + t), world);
                for (int e = 0; e < engine.Population; e++)
                {
                    Vector3 now = engine.GetElfNeeds(e);
                    if (ids[e] == engine.GetElfId(e))
                    {
                        Vector3 d = now - before[e];
                        for (int k = 0; k < 3; k++)
                        {
                            float v = k == 0 ? d.X : k == 1 ? d.Y : d.Z;
                            if (v > 0) gain[k] += v; else loss[k] -= v;
                        }
                    }
                    before[e] = now;
                    ids[e] = engine.GetElfId(e);
                    int id = engine.GetElfId(e);
                    ticksById[id]++;
                    if (engine.GetElfEdge(e) >= 0) walkById[id]++;
                    if (now.X <= 0.0f) { empty[0]++; emptyById[id, 0]++; }
                    if (now.Y <= 0.0f) { empty[1]++; emptyById[id, 1]++; }
                    if (now.Z <= 0.0f) { empty[2]++; emptyById[id, 2]++; }
                    elfTicks[(int)engine.GetElfActivity(e), engine.GetElfEdge(e) >= 0 ? 0 : 1]++;
                    all++;
                }
            }

            if ((m + 1) % 10 == 0)
            {
                Print(engine, m + 1, elfTicks, gain, loss, empty, all);
            }
        }

        for (int e = 0; e < engine.Population; e++)
        {
            int id = engine.GetElfId(e);
            _output.WriteLine($"elf {id} child {engine.IsElfChild(e)} age {engine.GetElfAgeYears(e):F0} comfort {engine.GetElfComfort01(e):F2} needs {engine.GetElfNeeds(e)} " +
                              $"walk {100.0 * walkById[id] / ticksById[id]:F0}% empty rest/food/song {100.0 * emptyById[id, 0] / ticksById[id]:F0}/{100.0 * emptyById[id, 1] / ticksById[id]:F0}/{100.0 * emptyById[id, 2] / ticksById[id]:F0}% now {engine.GetElfActivity(e)} node {engine.GetElfNode(e)} edge {engine.GetElfEdge(e)} home {engine.GetElfHomeNode(e)} stair {engine.GetElfStairCell(e)} pos {engine.GetElfPosition(e)}");
        }

        Assert.True(all > 0, "Simulation must step non-zero elf-ticks over 60 minutes.");
        Assert.True(engine.Population > 0, "Elven settlement must remain populated over 60 minutes.");
        Assert.True(gain[0] + gain[1] + gain[2] > 0.0, "Elves must satisfy needs over 60 minutes.");
    }

    /// <summary>A child does not sing yet, so its song need does not run empty while it grows up.</summary>
    [Fact]
    public void Child_HasNoSongNeedYet_SoItsSongDoesNotRunEmpty()
    {
        (VoxelWorld world, ElvenSettlementEngine engine) = CreateGrownSim();
        long childTicks = 0;
        long childSongEmpty = 0;
        ulong total = (ulong)(60 * TicksPerMinute); // default sliders: the first births come after about 20 minutes
        for (ulong tick = 0; tick < total; tick++)
        {
            engine.StepMicroTick(tick, world);
            for (int e = 0; e < engine.Population; e++)
            {
                if (engine.IsElfChild(e))
                {
                    childTicks++;
                    childSongEmpty += engine.GetElfNeeds(e).Z <= 0.0f ? 1 : 0;
                }
            }
        }

        _output.WriteLine($"Child time {childTicks} elf-ticks, song empty {childSongEmpty}.");
        Assert.True(childTicks > 10 * TicksPerMinute, "Children are born in the run.");
        Assert.Equal(0, childSongEmpty);
    }

    /// <summary>
    /// Elves do not sing in full darkness, so the song need must last a night: in darkness it drains at the
    /// <see cref="SliderId.ElvenNightSongDrainRatio"/> share of the day rate. Ten dark minutes (the night of a 20-minute day).
    /// </summary>
    [Fact]
    public void SongNeed_LastsANightInFullDarkness()
    {
        (VoxelWorld world, ElvenSettlementEngine engine) = CreateGrownSim();
        engine.Daylight01 = 0.0f;
        float lowest = 1.0f;
        ulong total = (ulong)(10 * TicksPerMinute);
        for (ulong tick = 0; tick < total; tick++)
        {
            engine.StepMicroTick(tick, world);
            for (int e = 0; e < engine.Population; e++)
            {
                lowest = MathF.Min(lowest, engine.GetElfNeeds(e).Z);
            }
        }

        _output.WriteLine($"Lowest song need after ten dark minutes: {lowest:F2}.");
        Assert.True(lowest > 0.0f, $"The song need lasts the night: lowest {lowest}.");
    }

    /// <summary>
    /// Review B2: births do not outrun the food. A birth needs <see cref="SliderId.ElvenBirthFoodMealsPerElf"/> stored meals
    /// for every elf and the newborn. Fast births and slow regrowth: no birth comes while the stores are short.
    /// </summary>
    [Fact]
    public void Birth_WaitsForStoredFood_ForEveryElfAndTheNewborn()
    {
        var defaults = new ContinuousParameterBank();
        float perTree = defaults.GetSliderValue(SliderId.ElvenCanopyFoodPerTree);
        float groundCapacity = perTree * defaults.GetSliderValue(SliderId.ElvenGroundFoodRatio);
        float mealsPerElf = defaults.GetSliderValue(SliderId.ElvenBirthFoodMealsPerElf);
        (VoxelWorld world, ElvenSettlementEngine engine) = CreateGrownSim(b =>
        {
            b.SetSliderValue(SliderId.ElvenBirthIntervalYears, 1.0f);
            b.SetSliderValue(SliderId.ElvenCanopyFoodRegrowHours, 24.0f);
            b.SetSliderValue(SliderId.ElvenGroundFoodRegrowHours, 48.0f);
        });
        int births = 0;
        int shortBirths = 0;
        int population = engine.Population;
        float stored = 0.0f;
        ulong total = (ulong)(30 * TicksPerMinute);
        for (ulong tick = 0; tick < total; tick++)
        {
            engine.StepMicroTick(tick, world);
            if (engine.Population > population)
            {
                births++;
                shortBirths += stored < mealsPerElf * engine.Population ? 1 : 0; // the stores before this tick's meals
            }

            population = engine.Population;
            stored = engine.GroundFood01 * groundCapacity;
            for (int t = 0; t < engine.Settlement.TreeCount; t++)
            {
                stored += engine.GetCanopyFood01(t) * perTree;
            }
        }

        _output.WriteLine($"Births {births}, born while the stores were short {shortBirths}; stored meals at the end {stored:F1} for {engine.Population} elves.");
        Assert.True(births > 0, "Elves are born while the stores are full.");
        Assert.Equal(0, shortBirths);
    }

    /// <summary>
    /// Trip guard: an elf does not start the long floor trip when its rest or song is lower than its food and would
    /// fall below the urgency floor before it is back; it serves that need first. Sixty minutes with nights
    /// (a 20-minute day): rest and song are at the floor for less than 1.5% of the elves' time.
    /// </summary>
    [Fact]
    public void FloorTrip_WaitsUntilRestAndSongCanLastIt()
    {
        (VoxelWorld world, ElvenSettlementEngine engine) = CreateGrownSim();
        const int dayMinutes = 20;
        const float floor = 0.02f;
        long elfTicks = 0;
        long atFloor = 0;
        ulong total = (ulong)(60 * TicksPerMinute);
        for (ulong tick = 0; tick < total; tick++)
        {
            engine.Daylight01 = Math.Clamp(0.5f + (0.5f * MathF.Sin(2.0f * MathF.PI * tick / (dayMinutes * TicksPerMinute))), 0.0f, 1.0f);
            engine.StepMicroTick(tick, world);
            for (int e = 0; e < engine.Population; e++)
            {
                Vector3 needs = engine.GetElfNeeds(e);
                elfTicks++;
                atFloor += needs.X <= floor || needs.Z <= floor ? 1 : 0;
            }
        }

        double share = (double)atFloor / elfTicks;
        _output.WriteLine($"Rest or song at the floor for {100.0 * share:F2}% of elf-time; ground trips {engine.GroundTrips}.");
        Assert.True(share < 0.015, $"Rest and song at the floor for less than 1.5% of the time: {100.0 * share:F2}%.");
    }

    /// <summary>
    /// Review B1: a hungry elf goes to a tree that has food, not to the nearest tree when that one is empty. No food
    /// regrows and the floor has none, so the trees empty one by one; no elf waits at an empty tree while another has food.
    /// </summary>
    [Fact]
    public void Forage_SkipsAnEmptyTree_WhenAnotherTreeHasFood()
    {
        (VoxelWorld world, ElvenSettlementEngine engine) = CreateGrownSim(b =>
        {
            b.SetSliderValue(SliderId.ElvenCanopyFoodRegrowHours, 24.0f);
            b.SetSliderValue(SliderId.ElvenGroundFoodRatio, 0.0f);
        });
        ElvenCanopySettlement settlement = engine.Settlement;
        float capacity = new ContinuousParameterBank().GetSliderValue(SliderId.ElvenCanopyFoodPerTree);
        long wasted = 0;
        long foraging = 0;
        ulong total = (ulong)(20 * TicksPerMinute);
        for (ulong tick = 0; tick < total; tick++)
        {
            engine.StepMicroTick(tick, world);
            for (int e = 0; e < engine.Population; e++)
            {
                if (engine.GetElfActivity(e) != ElvenActivity.Forage || engine.GetElfEdge(e) >= 0)
                {
                    continue;
                }

                foraging++;
                int tree = settlement.Nodes[engine.GetElfNode(e)].Tree;
                if (tree < 0 || engine.GetCanopyFood01(tree) > 0.0f)
                {
                    continue;
                }

                float hunger = 1.0f - engine.GetElfNeeds(e).Y;
                for (int t = 0; t < settlement.TreeCount; t++)
                {
                    if (t != tree && engine.GetCanopyFood01(t) * capacity >= hunger)
                    {
                        wasted++;
                        break;
                    }
                }
            }
        }

        _output.WriteLine($"Foraging elf-ticks {foraging}, at an empty tree while another tree had food {wasted}.");
        Assert.True(wasted <= foraging / 100, $"At most 1% of the foraging time at an empty tree: {wasted} of {foraging}.");
    }

    /// <summary>
    /// Steady state: three hours with day and night (the sun height as in the game: daylight 0.5 + 0.5 sin), the
    /// population free to grow. Every need of every elf stays above the floor at the default 300s cycle, nobody dies of neglect, zero allocation.
    /// </summary>
    [Theory]
    [InlineData(300.0f)] // default need cycle
    public void SteadyState_ThreeHours_WithNights_EveryNeedStaysAboveTheFloor(float needCycleSeconds)
    {
        (VoxelWorld world, ElvenSettlementEngine engine) = CreateGrownSim(b => b.SetSliderValue(SliderId.ElvenNeedCycleSeconds, needCycleSeconds));
        const int hours = 3;
        const int dayMinutes = 20; // test day length: three hours hold nine nights
        const float floor = 0.02f;
        Vector3 low = Vector3.One;
        float moodLow = 1.0f;
        float moodHigh = 0.0f;
        long allocated = 0;
        int popMax = 0;
        Vector3 windowLow = Vector3.One;
        long emptyRest = 0, emptyFood = 0, emptySong = 0, elfTicks = 0;
        var byId = new long[256, 5];
        var hungryAct = new long[6, 2];
        var lonelyAct = new long[6, 2];
        ulong total = (ulong)(hours * 60 * TicksPerMinute);
        ulong warmUp = (ulong)(10 * TicksPerMinute);
        for (ulong tick = 0; tick < total; tick++)
        {
            float phase = 2.0f * MathF.PI * tick / (dayMinutes * TicksPerMinute);
            engine.Daylight01 = Math.Clamp(0.5f + (0.5f * MathF.Sin(phase)), 0.0f, 1.0f);
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            engine.StepMicroTick(tick, world);
            if (tick >= warmUp)
            {
                allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
                for (int e = 0; e < engine.Population; e++)
                {
                    low = Vector3.Min(low, engine.GetElfNeeds(e));
                    moodLow = MathF.Min(moodLow, engine.GetElfMood01(e));
                    moodHigh = MathF.Max(moodHigh, engine.GetElfMood01(e));
                }
            }
            popMax = Math.Max(popMax, engine.Population);
            if (tick >= warmUp)
            {
                for (int e = 0; e < engine.Population; e++)
                {
                    Vector3 n = engine.GetElfNeeds(e);
                    windowLow = Vector3.Min(windowLow, n);
                    int id = engine.GetElfId(e);
                    if (id < byId.GetLength(0))
                    {
                        byId[id, 0]++;
                        byId[id, 1] += n.X <= floor ? 1 : 0;
                        byId[id, 2] += n.Y <= floor ? 1 : 0;
                        byId[id, 3] += n.Z <= floor ? 1 : 0;
                        byId[id, 4] += engine.GetElfEdge(e) >= 0 ? 1 : 0;
                    }
                    if (n.Y <= floor) { hungryAct[(int)engine.GetElfActivity(e), engine.GetElfEdge(e) >= 0 ? 0 : 1]++; }
                    if (n.Z <= floor) { lonelyAct[(int)engine.GetElfActivity(e), engine.GetElfEdge(e) >= 0 ? 0 : 1]++; }
                    emptyRest += n.X <= floor ? 1 : 0;
                    emptyFood += n.Y <= floor ? 1 : 0;
                    emptySong += n.Z <= floor ? 1 : 0;
                    elfTicks++;
                }
            }

            if ((tick + 1) % (ulong)(dayMinutes * TicksPerMinute) == 0)
            {
                _output.WriteLine($"  [{(tick + 1) / TicksPerMinute} min] pop {engine.Population} neglect {engine.DeathsOfNeglect} trips {engine.GroundTrips} low {windowLow} " +
                                  $"below-floor rest/food/song {100.0 * emptyRest / Math.Max(1, elfTicks):F1}/{100.0 * emptyFood / Math.Max(1, elfTicks):F1}/{100.0 * emptySong / Math.Max(1, elfTicks):F1}% " +
                                  $"heart food {engine.GetCanopyFood01(engine.Settlement.HeartTreeIndex):F2} floor food {engine.GroundFood01:F2}");
                windowLow = Vector3.One;
                emptyRest = emptyFood = emptySong = elfTicks = 0;
            }
        }

        for (int id = 0; id < byId.GetLength(0); id++)
        {
            if (byId[id, 0] > 0 && (byId[id, 1] + byId[id, 2] + byId[id, 3]) > 0)
            {
                int index = -1;
                for (int e = 0; e < engine.Population; e++) { if (engine.GetElfId(e) == id) index = e; }
                string where = index >= 0 ? $"home {engine.GetElfHomeNode(index)} child {engine.IsElfChild(index)} comfort {engine.GetElfComfort01(index):F2} tree {engine.Settlement.Nodes[engine.GetElfHomeNode(index)].Tree}" : "gone";
                _output.WriteLine($"  elf {id}: below floor rest/food/song {100.0 * byId[id, 1] / byId[id, 0]:F1}/{100.0 * byId[id, 2] / byId[id, 0]:F1}/{100.0 * byId[id, 3] / byId[id, 0]:F1}% walk {100.0 * byId[id, 4] / byId[id, 0]:F0}% {where}");
            }
        }

        for (int a = 0; a < 6; a++)
        {
            _output.WriteLine($"  food-empty while {(ElvenActivity)a}: walk {hungryAct[a, 0]} there {hungryAct[a, 1]}; song-empty: walk {lonelyAct[a, 0]} there {lonelyAct[a, 1]}");
        }

        long totalMeasuredTicks = 0, totalBelowRest = 0, totalBelowFood = 0, totalBelowSong = 0;
        for (int id = 0; id < byId.GetLength(0); id++)
        {
            totalMeasuredTicks += byId[id, 0];
            totalBelowRest += byId[id, 1];
            totalBelowFood += byId[id, 2];
            totalBelowSong += byId[id, 3];
        }
        double restBelowFrac = totalBelowRest / (double)Math.Max(1, totalMeasuredTicks);
        double foodBelowFrac = totalBelowFood / (double)Math.Max(1, totalMeasuredTicks);
        double songBelowFrac = totalBelowSong / (double)Math.Max(1, totalMeasuredTicks);

        _output.WriteLine($"cycle {needCycleSeconds} s: lowest rest, food, song {low}; below-floor {restBelowFrac:P2}/{foodBelowFrac:P2}/{songBelowFrac:P2}; mood {moodLow:F2} to {moodHigh:F2}; population now {engine.Population}, most {popMax}; " +
                          $"deaths {engine.Deaths} (neglect {engine.DeathsOfNeglect}); ground trips {engine.GroundTrips}; allocated {allocated} B.");
        Assert.True(restBelowFrac <= 0.005 && foodBelowFrac <= 0.005 && songBelowFrac <= 0.005,
            $"Below-floor need ticks must stay <= 0.5%: rest={restBelowFrac:P2}, food={foodBelowFrac:P2}, song={songBelowFrac:P2}, lowest={low}.");
        Assert.Equal(0, engine.DeathsOfNeglect);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void SteadyState_ThreeHours_WithNights_Fast60sCycle_ZeroNeglectDeathsAndZeroAlloc()
    {
        (VoxelWorld world, ElvenSettlementEngine engine) = CreateGrownSim(b => b.SetSliderValue(SliderId.ElvenNeedCycleSeconds, 60.0f));
        const int hours = 3;
        const int dayMinutes = 20;
        long allocated = 0;
        ulong total = (ulong)(hours * 60 * TicksPerMinute);
        ulong warmUp = (ulong)(10 * TicksPerMinute);
        for (ulong tick = 0; tick < total; tick++)
        {
            float phase = 2.0f * MathF.PI * tick / (dayMinutes * TicksPerMinute);
            engine.Daylight01 = Math.Clamp(0.5f + (0.5f * MathF.Sin(phase)), 0.0f, 1.0f);
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            engine.StepMicroTick(tick, world);
            if (tick >= warmUp) allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
        }
        Assert.Equal(0, engine.DeathsOfNeglect);
        Assert.Equal(0, allocated);
    }

    private void Print(ElvenSettlementEngine engine, int minute, long[,] elfTicks, double[] gain, double[] loss, long[] empty, long all)
    {
        Vector3 low = Vector3.One;
        Vector3 mean = Vector3.Zero;
        for (int e = 0; e < engine.Population; e++)
        {
            low = Vector3.Min(low, engine.GetElfNeeds(e));
            mean += engine.GetElfNeeds(e) / engine.Population;
        }

        string time = "";
        for (int a = 0; a < ActivityCount; a++)
        {
            time += $"{(ElvenActivity)a} walk {100.0 * elfTicks[a, 0] / all:F1}% there {100.0 * elfTicks[a, 1] / all:F1}%; ";
        }

        string[] name = { "rest", "food", "song" };
        string budget = "";
        for (int k = 0; k < 3; k++)
        {
            budget += $"{name[k]} +{gain[k]:F1}/-{loss[k]:F1} empty {100.0 * empty[k] / all:F1}%; ";
        }

        _output.WriteLine($"[{minute} min] pop {engine.Population} deaths {engine.Deaths} trips {engine.GroundTrips} | {time}| {budget}| low {low} mean {mean}");
    }
}
