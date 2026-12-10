using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>Hungry elves go down the stair to forage on the forest floor and come back up (<see cref="ElvenSettlementEngine"/>).</summary>
public sealed class ElvenStairTravelTests
{
    private const ulong TestSeed = ElvenTestGrove.TestSeed;
    private const int TicksPerMinute = 3600;
    private const int MaxMinutes = 30;

    private readonly ITestOutputHelper _output;

    public ElvenStairTravelTests(ITestOutputHelper output) => _output = output;

    private sealed class Sim
    {
        public VoxelWorld World = new();
        public ElvenCanopySettlement Settlement = null!;
        public ElvenSettlementEngine Engine = null!;
        public ulong Tick;

        public void Step()
        {
            Engine.StepMicroTick(Tick++, World);
        }
    }

    private static Sim CreateGrownSim()
    {
        var bank = new ContinuousParameterBank();
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var sim = new Sim { World = ElvenTestGrove.BuildWorld(grove) };
        sim.Settlement = new ElvenCanopySettlement(TestSeed, grove, bank);
        Assert.True(sim.Settlement.GrowFoundation(sim.World));
        ElvenTestGrove.SingEverything(sim.Settlement, sim.World);
        sim.Engine = new ElvenSettlementEngine(sim.Settlement, bank);
        return sim;
    }

    /// <summary>Stair cells that one elf walked on one trip (consecutive duplicates removed).</summary>
    private sealed class Trip
    {
        public int Elf;
        public readonly List<int> Cells = new();
        public float SatietyAtGround = -1.0f;
        public float SatietyLeavingGround = -1.0f;
    }

    [Fact]
    public void HungryElf_WalksDownTheStairCells_GathersOnTheFloor_AndWalksBackUp()
    {
        Sim sim = CreateGrownSim();
        ElvenCanopySettlement settlement = sim.Settlement;
        Assert.True(settlement.StairEdge >= 0, "The plan has a stair edge.");
        int ground = settlement.StairGroundNode;
        Assert.True(settlement.Nodes[ground].IsOpen, "The stair is grown, so the forest floor node is open.");
        Assert.Equal(ElvenNavEdgeKind.Stair, settlement.Edges[settlement.StairEdge].Kind);

        var lastCell = new int[ElvenSettlementEngine.MaxElves];
        Array.Fill(lastCell, -1);
        var down = new Trip?[ElvenSettlementEngine.MaxElves];
        Trip? fullDown = null;
        Trip? fullUp = null;
        var up = new Trip?[ElvenSettlementEngine.MaxElves];

        for (int t = 0; t < MaxMinutes * TicksPerMinute && fullUp == null; t++)
        {
            sim.Step();
            for (int e = 0; e < sim.Engine.Population; e++)
            {
                int cell = sim.Engine.GetElfStairCell(e);
                if (cell >= 0)
                {
                    // No teleport: from one tick to the next the elf moves at most one stair cell.
                    if (lastCell[e] >= 0)
                    {
                        Assert.True(Math.Abs(cell - lastCell[e]) <= 1, $"Elf {e} jumped from stair cell {lastCell[e]} to {cell}.");
                    }

                    // The elf walks from this stair cell to the next one (or, from the top cell, onto the talan).
                    Vector3 here = WalkPoint(settlement, cell);
                    Vector3 next = WalkPoint(settlement, cell + 1);
                    Vector3 p = sim.Engine.GetElfPosition(e);
                    Assert.True(Vector3.Distance(p, here) + Vector3.Distance(p, next) <= Vector3.Distance(here, next) + 0.01f,
                        $"Elf {e} at {p} is not between stair cell {cell} at {here} and the next point {next}.");

                    bool goingDown = sim.Engine.GetElfNode(e) != ground;
                    Trip?[] trips = goingDown ? down : up;
                    trips[e] ??= new Trip { Elf = e };
                    List<int> cells = trips[e]!.Cells;
                    if (cells.Count == 0 || cells[^1] != cell)
                    {
                        cells.Add(cell);
                    }
                }
                else if (sim.Engine.GetElfNode(e) == ground && sim.Engine.GetElfEdge(e) < 0)
                {
                    // On the forest floor after a full descent.
                    if (down[e] != null && down[e]!.Cells[^1] == 0 && down[e]!.SatietyAtGround < 0.0f)
                    {
                        down[e]!.SatietyAtGround = sim.Engine.GetElfNeeds(e).Y;
                        fullDown ??= down[e];
                    }
                    if (fullDown != null && fullDown.Elf == e)
                    {
                        fullDown.SatietyLeavingGround = sim.Engine.GetElfNeeds(e).Y;
                    }
                }
                else if (up[e] != null && fullDown != null && fullDown.Elf == e && sim.Engine.GetElfEdge(e) < 0)
                {
                    // Back on the heart talan after the climb.
                    fullUp = up[e];
                }

                lastCell[e] = cell;
            }
        }

        Assert.NotNull(fullDown);
        Assert.NotNull(fullUp);
        _output.WriteLine($"Elf {fullDown!.Elf}: down {string.Join(",", fullDown.Cells)}; satiety at the ground {fullDown.SatietyAtGround:F2}, leaving {fullDown.SatietyLeavingGround:F2}; up {string.Join(",", fullUp!.Cells)}. Tick {sim.Tick}.");

        int top = settlement.StairStepCount - 1;
        AssertConsecutive(fullDown.Cells, from: top, to: 0);
        AssertConsecutive(fullUp.Cells, from: 0, to: top);
        Assert.True(fullDown.SatietyLeavingGround > fullDown.SatietyAtGround, "Satiety rises while the elf forages on the forest floor.");
        Assert.True(sim.Engine.GroundTrips >= 1 && sim.Engine.StairReturns >= 1);
    }

    [Fact]
    public void BrokenStair_TheElfOnItTurnsBack_AndNoElfStartsDownIt()
    {
        Sim sim = CreateGrownSim();
        ElvenCanopySettlement settlement = sim.Settlement;
        int top = settlement.StairStepCount - 1;

        // Wait for an elf in the upper half of the stair on its way down.
        int walker = -1;
        for (int t = 0; t < MaxMinutes * TicksPerMinute && walker < 0; t++)
        {
            sim.Step();
            for (int e = 0; e < sim.Engine.Population; e++)
            {
                int c = sim.Engine.GetElfStairCell(e);
                if (c > top / 2 && c < top - 2 && sim.Engine.GetElfNode(e) != settlement.StairGroundNode)
                {
                    walker = sim.Engine.GetElfId(e);
                    break;
                }
            }
        }
        Assert.True(walker >= 0, "An elf walks down the stair.");

        // The Hero mines a step below the elf.
        int index = sim.Engine.FindElfIndex(walker);
        int cell = sim.Engine.GetElfStairCell(index);
        (int x, int y, int z) = settlement.GetStairStep(cell - 3);
        sim.World.SetVoxel(x, y, z, Voxel.Air);
        sim.Engine.ReportDisturbance(sim.World, x, y, z);

        // The elf turns back up, walks only on intact steps, and arrives on the talan.
        int lowest = cell;
        bool arrivedOnTalan = false;
        for (int t = 0; t < 2 * TicksPerMinute && !arrivedOnTalan; t++)
        {
            sim.Step();
            index = sim.Engine.FindElfIndex(walker);
            int c = sim.Engine.GetElfStairCell(index);
            if (c >= 0)
            {
                lowest = Math.Min(lowest, c);
                Assert.True(c > cell - 3, $"The elf stands on the missing step {cell - 3} (cell {c}).");
            }
            arrivedOnTalan = c < 0 && sim.Engine.GetElfNode(index) == settlement.Edges[settlement.StairEdge].NodeB;

            // No other elf starts down the broken stair.
            for (int e = 0; e < sim.Engine.Population; e++)
            {
                if (sim.Engine.GetElfId(e) != walker && sim.Engine.GetElfStairCell(e) == top && sim.Engine.GetElfNode(e) != settlement.StairGroundNode)
                {
                    Assert.Fail($"Elf {sim.Engine.GetElfId(e)} starts down the broken stair.");
                }
            }
        }

        _output.WriteLine($"Walker {walker}: at cell {cell} when step {cell - 3} broke, lowest cell after {lowest}, back on the talan {arrivedOnTalan}.");
        Assert.True(arrivedOnTalan, "The elf turned back and reached the heart talan.");
    }

    [Fact]
    public void SteadyState_GroundTripsComeAtABoundedRate_WhenTheCanopyFoodRunsLow()
    {
        Sim sim = CreateGrownSim();
        const int windowMinutes = 10;
        const int windows = 5;
        int maxTripsPerWindow = 3 * sim.Engine.Population; // bound: fewer than three trips for each elf in ten minutes
        for (int t = 0; t < windowMinutes * TicksPerMinute; t++)
        {
            sim.Step(); // first window: the start (founders begin hungry)
        }

        var trips = new int[windows];
        float lowestNeed = 1.0f;
        Vector3 lowest = Vector3.One;
        long allocated = 0;
        for (int w = 0; w < windows; w++)
        {
            int before = sim.Engine.GroundTrips;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int t = 0; t < windowMinutes * TicksPerMinute; t++)
            {
                sim.Step();
                if (t % 60 == 0)
                {
                    for (int e = 0; e < sim.Engine.Population; e++)
                    {
                        Vector3 needs = sim.Engine.GetElfNeeds(e);
                        lowestNeed = MathF.Min(lowestNeed, MathF.Min(needs.X, MathF.Min(needs.Y, needs.Z)));
                        lowest = Vector3.Min(lowest, needs);
                    }
                }
            }
            allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
            trips[w] = sim.Engine.GroundTrips - before;
        }

        _output.WriteLine($"Ground trips in each {windowMinutes}-minute window after the start: {string.Join(", ", trips)}; lowest need {lowestNeed:F2} (rest, food, song {lowest}); " +
                          $"heart canopy food {sim.Engine.GetCanopyFood01(sim.Settlement.HeartTreeIndex):F2}, floor food {sim.Engine.GroundFood01:F2}; deaths {sim.Engine.Deaths}.");
        foreach (int n in trips)
        {
            Assert.InRange(n, 1, maxTripsPerWindow);
        }
        // Food: no elf runs empty and none dies of neglect. (Song can run empty in runs this long with no stair trips
        // at all, so this test checks the need that the trips serve.)
        Assert.True(lowest.Y > 0.0f, "Every elf still finds food.");
        Assert.Equal(0, sim.Engine.DeathsOfNeglect);
        Assert.Equal(0, allocated);
    }

    private static Vector3 WalkPoint(ElvenCanopySettlement settlement, int cell)
    {
        if (cell >= settlement.StairStepCount)
        {
            return settlement.Nodes[settlement.Edges[settlement.StairEdge].NodeB].Position;
        }

        (int x, int y, int z) = settlement.GetStairStep(cell);
        return new Vector3(x + 0.5f, y + 1, z + 0.5f);
    }

    private static void AssertConsecutive(List<int> cells, int from, int to)
    {
        Assert.Equal(from, cells[0]);
        Assert.Equal(to, cells[^1]);
        int stepDir = Math.Sign(to - from);
        for (int i = 1; i < cells.Count; i++)
        {
            Assert.Equal(cells[i - 1] + stepDir, cells[i]);
        }
    }

    [Fact]
    public void StairTrips_AreDeterministic_AndTheStepIsZeroAlloc()
    {
        Sim a = CreateGrownSim();
        Sim b = CreateGrownSim();
        for (int t = 0; t < TicksPerMinute; t++)
        {
            a.Step();
            b.Step();
        }

        // Measure a window in which elves walk the stair. Sim b runs the same ticks and must match.
        int stairTicks = 0;
        long allocated = 0;
        for (int minute = 1; minute < 15; minute++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int t = 0; t < TicksPerMinute; t++)
            {
                a.Step();
                for (int e = 0; e < a.Engine.Population; e++)
                {
                    stairTicks += a.Engine.GetElfStairCell(e) >= 0 ? 1 : 0;
                }
            }
            allocated += GC.GetAllocatedBytesForCurrentThread() - before;

            for (int t = 0; t < TicksPerMinute; t++)
            {
                b.Step();
            }
            Assert.Equal(a.Engine.GroundTrips, b.Engine.GroundTrips);
            Assert.Equal(a.Engine.StairReturns, b.Engine.StairReturns);
            for (int e = 0; e < a.Engine.Population; e++)
            {
                Assert.Equal(a.Engine.GetElfPosition(e), b.Engine.GetElfPosition(e));
                Assert.Equal(a.Engine.GetElfStairCell(e), b.Engine.GetElfStairCell(e));
            }
        }

        _output.WriteLine($"Trips down {a.Engine.GroundTrips}, returns {a.Engine.StairReturns}, elf-ticks on the stair {stairTicks}.");
        Assert.True(a.Engine.GroundTrips >= 1 && a.Engine.StairReturns >= 1, "Elves went down and came back up in the measured window.");
        Assert.True(stairTicks > 0);
        Assert.Equal(0, allocated);
    }
}
