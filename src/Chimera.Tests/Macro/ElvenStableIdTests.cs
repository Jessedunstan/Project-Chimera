using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>An elf keeps its id for life. A death moves the last elf into the dead elf's index, never its id.</summary>
public sealed class ElvenStableIdTests
{
    private const int TicksPerMinute = 3600;

    private readonly ITestOutputHelper _output;

    public ElvenStableIdTests(ITestOutputHelper output) => _output = output;

    private static (VoxelWorld World, ElvenCanopySettlement Settlement, ElvenSettlementEngine Engine) CreateFastLifeSim(float yearsPerHour = 20000.0f)
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.ElvenYearsPerHour, yearsPerHour); // fast elf years: deaths and births within minutes
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, bank);
        Assert.True(settlement.GrowFoundation(world));
        ElvenTestGrove.SingEverything(settlement, world);
        return (world, settlement, new ElvenSettlementEngine(settlement, bank));
    }

    [Fact]
    public void IdsAreUnique_AndAnElfKeepsItsIdWhenAnotherElfDies()
    {
        (VoxelWorld world, _, ElvenSettlementEngine engine) = CreateFastLifeSim();
        var lineageOfId = new Dictionary<int, float>();
        var render = new ElfRenderState[ElvenSettlementEngine.MaxElves];
        int movedByDeath = 0;
        ulong tick = 0;
        for (int t = 0; t < 10 * TicksPerMinute; t++)
        {
            int deathsBefore = engine.Deaths;
            var idsBefore = new int[engine.Population];
            for (int e = 0; e < idsBefore.Length; e++) idsBefore[e] = engine.GetElfId(e);
            engine.StepMicroTick(tick++, world);

            int n = engine.ProjectRenderStates(render);
            var seen = new HashSet<int>();
            for (int e = 0; e < n; e++)
            {
                int id = engine.GetElfId(e);
                Assert.True(seen.Add(id), $"Id {id} is used twice.");
                Assert.Equal(id, render[e].ElfId);
                Assert.Equal(e, engine.FindElfIndex(id));

                // The same id always has the same body (lifespan comes from the genome, fixed at birth).
                float stature = engine.GetElfPhenotype(e).LifespanYears;
                if (lineageOfId.TryGetValue(id, out float known)) Assert.Equal(known, stature);
                else lineageOfId[id] = stature;
            }

            if (engine.Deaths > deathsBefore)
            {
                for (int e = 0; e < Math.Min(idsBefore.Length, engine.Population); e++)
                {
                    movedByDeath += idsBefore[e] != engine.GetElfId(e) ? 1 : 0;
                }
            }
        }

        _output.WriteLine($"Deaths {engine.Deaths}, births {engine.Births}, ids {lineageOfId.Count}, index moves by a death {movedByDeath}.");
        Assert.True(engine.Deaths > 0 && movedByDeath > 0, "The run holds deaths that move an elf to a new index.");
    }

    [Fact]
    public void StairTrip_CompletesForTheRightElf_WhenAnotherElfDiesDuringTheTrip()
    {
        // Lifespans of about 15 minutes: deaths happen while the hungry founders walk the stair.
        (VoxelWorld world, ElvenCanopySettlement settlement, ElvenSettlementEngine engine) = CreateFastLifeSim(3000.0f);
        var tracker = new ElvenStairTripTracker(settlement);
        int top = settlement.StairStepCount - 1;
        int tripsWithDeath = 0;
        int tripsWithIndexMove = 0;
        int deathsAtTripStart = 0;
        int indexAtTripStart = -1;
        int trackedBefore = -1;
        ulong tick = 0;
        for (int t = 0; t < 20 * TicksPerMinute && tripsWithDeath == 0; t++)
        {
            engine.StepMicroTick(tick++, world);
            bool completed = tracker.Step(engine);
            if (tracker.TrackedElfId >= 0 && (tracker.TrackedElfId != trackedBefore || indexAtTripStart < 0))
            {
                deathsAtTripStart = engine.Deaths;
                indexAtTripStart = engine.FindElfIndex(tracker.TrackedElfId);
            }
            trackedBefore = tracker.TrackedElfId;
            if (!completed)
            {
                continue;
            }

            // The trip is whole: every cell from one end of the stair to the other, one at a time.
            ReadOnlySpan<int> cells = tracker.LastTripCells;
            int from = tracker.LastTripWentDown ? top : 0;
            int step = tracker.LastTripWentDown ? -1 : 1;
            Assert.Equal(top + 1, cells.Length);
            for (int i = 0; i < cells.Length; i++)
            {
                Assert.Equal(from + (i * step), cells[i]);
            }

            // The elf with that id is at the end of the stair that the trip walked to.
            int index = engine.FindElfIndex(tracker.LastTripElfId);
            Assert.True(index >= 0);
            int expectedNode = tracker.LastTripWentDown ? settlement.StairGroundNode : settlement.Edges[settlement.StairEdge].NodeB;
            Assert.Equal(expectedNode, engine.GetElfNode(index));

            if (engine.Deaths > deathsAtTripStart)
            {
                tripsWithDeath++;
                tripsWithIndexMove += index != indexAtTripStart ? 1 : 0;
            }
            deathsAtTripStart = engine.Deaths;
            indexAtTripStart = index;
        }

        _output.WriteLine($"Trips {tracker.TripCount}, trips with a death {tripsWithDeath}, trips where the elf index moved {tripsWithIndexMove}, deaths {engine.Deaths}.");
        Assert.True(tripsWithDeath > 0, "Another elf died during a stair trip, and the trip still completed for the right elf.");
    }
}
