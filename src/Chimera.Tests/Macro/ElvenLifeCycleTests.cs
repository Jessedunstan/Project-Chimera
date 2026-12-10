using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>Births and deaths of the elves (slow population dynamics of <see cref="ElvenSettlementEngine"/>).</summary>
public sealed class ElvenLifeCycleTests
{
    private const ulong TestSeed = ElvenTestGrove.TestSeed;
    private const int TicksPerMinute = 3600;

    private readonly ITestOutputHelper _output;

    public ElvenLifeCycleTests(ITestOutputHelper output) => _output = output;

    private sealed class Sim
    {
        public GiantRedwoodSite[] Grove = Array.Empty<GiantRedwoodSite>();
        public VoxelWorld World = new();
        public ElvenCanopySettlement Settlement = null!;
        public ElvenSettlementEngine Engine = null!;
        public ulong Tick;

        public void Step(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Engine.StepMicroTick(Tick++, World);
            }
        }
    }

    /// <summary>A grown grove (all chambers open). Elf years pass fast so that a test run holds several lifespans.</summary>
    private static Sim CreateGrownSim(Action<ContinuousParameterBank>? configure = null)
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.ElvenYearsPerHour, 20000.0f); // lifespan of 750 years = about 2.3 minutes
        configure?.Invoke(bank);
        var sim = new Sim { Grove = ElvenTestGrove.FindTestSeedGrove() };
        sim.World = ElvenTestGrove.BuildWorld(sim.Grove);
        sim.Settlement = new ElvenCanopySettlement(TestSeed, sim.Grove, bank);
        Assert.True(sim.Settlement.GrowFoundation(sim.World));
        ElvenTestGrove.SingEverything(sim.Settlement, sim.World);
        sim.Engine = new ElvenSettlementEngine(sim.Settlement, bank);
        return sim;
    }

    private static int AssertCountsCoverPopulation(ElvenSettlementEngine engine)
    {
        int total = 0;
        for (int a = 0; a < ElvenSettlementEngine.ActivityCount; a++)
        {
            int count = engine.GetActivityCount((ElvenActivity)a);
            Assert.True(count >= 0);
            total += count;
        }
        Assert.Equal(engine.Population, total);
        return total;
    }

    [Fact]
    public void Population_StaysInBounds_OverALongRun_WithBirthsAndDeathsOfAge()
    {
        Sim sim = CreateGrownSim();
        int founders = sim.Engine.Population;
        int minPopulation = founders;
        int maxPopulation = founders;
        var log = new List<string>();
        for (int minute = 1; minute <= 20; minute++)
        {
            for (int t = 0; t < TicksPerMinute; t += 60)
            {
                sim.Step(60);
                int population = AssertCountsCoverPopulation(sim.Engine);
                Assert.InRange(population, 0, ElvenSettlementEngine.MaxElves);

                // Births stop at the housing capacity. The founders may start above it, never a child.
                Assert.True(population <= Math.Max(founders, sim.Engine.HousingCapacity), $"Population {population} is above the housing capacity {sim.Engine.HousingCapacity}.");
                minPopulation = Math.Min(minPopulation, population);
                maxPopulation = Math.Max(maxPopulation, population);
                for (int e = 0; e < population; e++)
                {
                    Assert.InRange(sim.Engine.GetElfNeeds(e).Y, 0.0f, 1.0f);
                    Assert.InRange(sim.Engine.GetElfAgeYears(e), 0.0f, sim.Engine.GetElfPhenotype(e).LifespanYears);
                }
            }

            var telemetry = sim.Engine.GetTelemetry();
            log.Add($"minute {minute}: {telemetry.Population} elves (housing {telemetry.HousingCapacity}), {telemetry.Births} births, {telemetry.Deaths} deaths");
        }

        foreach (string line in log)
        {
            _output.WriteLine(line);
        }

        // Nine lifespans pass: every founder dies of age, children replace them, and food and housing keep the grove alive.
        Assert.True(sim.Engine.DeathsOfAge >= founders, $"{sim.Engine.DeathsOfAge} deaths of age.");
        Assert.Equal(0, sim.Engine.DeathsOfNeglect);
        Assert.True(sim.Engine.Births > founders);
        Assert.True(minPopulation > 0, "The grove has food and room. It must not die out.");
        Assert.Equal(founders + sim.Engine.Births - sim.Engine.Deaths, sim.Engine.Population);
    }

    [Fact]
    public void Extinction_ComesFromStarvation_WhenTheLeavesAreGone_AndNotWithoutACause()
    {
        static void Configure(ContinuousParameterBank b)
        {
            b.SetSliderValue(SliderId.ElvenStarvationDeathHours, 0.05f);  // three minutes without food
            b.SetSliderValue(SliderId.ElvenNatureSanctity, 0.0f); // nobody sings the leaves back
            b.SetSliderValue(SliderId.ElvenYearsPerHour, 1.0f);   // no death of age in this run
        }

        Sim control = CreateGrownSim(Configure);
        Sim famine = CreateGrownSim(Configure);
        control.Step(60);
        famine.Step(60);

        // A fire takes every leaf of the grove.
        foreach (GiantRedwoodSite site in famine.Grove)
        {
            for (int y = site.SurfaceY; y <= site.TopY + 8; y++)
            {
                for (int dz = -14; dz <= 14; dz++)
                {
                    for (int dx = -14; dx <= 14; dx++)
                    {
                        if (famine.World.GetVoxel(site.OriginX + dx, y, site.OriginZ + dz).Material == MaterialId.FloraLeaves)
                        {
                            famine.World.SetVoxel(site.OriginX + dx, y, site.OriginZ + dz, Voxel.Air);
                            famine.Engine.ReportDisturbance(famine.World, site.OriginX + dx, y, site.OriginZ + dz);
                        }
                    }
                }
            }
        }

        int founders = famine.Engine.Population;
        for (int minute = 1; minute <= 20 && famine.Engine.Population > 0; minute++)
        {
            famine.Step(TicksPerMinute);
            control.Step(TicksPerMinute);
            AssertCountsCoverPopulation(famine.Engine);
            _output.WriteLine($"minute {minute}: famine grove {famine.Engine.Population} elves, control grove {control.Engine.Population} elves");
        }

        Assert.Equal(0, famine.Engine.Population);
        Assert.Equal(founders + famine.Engine.Births, famine.Engine.DeathsOfNeglect);
        Assert.Equal(0, famine.Engine.DeathsOfAge);
        Assert.Equal(ElvenLifeEvent.DeathOfNeglect, famine.Engine.LastLifeEvent);
        Assert.Equal(0, famine.Engine.GetTelemetry().Population);

        // The same grove with its leaves: no death at all.
        Assert.Equal(0, control.Engine.Deaths);
        Assert.True(control.Engine.Population >= founders);

        // An empty grove stays empty and safe to step.
        famine.Step(600);
        Assert.Equal(0, famine.Engine.Population);
    }

    [Fact]
    public void ALoneElf_HasNoChild_AndDiesOfAge()
    {
        Sim sim = CreateGrownSim(b =>
        {
            b.SetSliderValue(SliderId.ElvenSettlementPopulation, 1.0f);
            b.SetSliderValue(SliderId.ElvenYearsPerHour, 100000.0f);
        });

        sim.Step(5 * TicksPerMinute);
        Assert.Equal(0, sim.Engine.Births);
        Assert.Equal(1, sim.Engine.DeathsOfAge);
        Assert.Equal(0, sim.Engine.Population);
        Assert.Equal(ElvenLifeEvent.DeathOfAge, sim.Engine.LastLifeEvent);
    }

    [Fact]
    public void NoChild_IsBorn_WithoutAFreeRestingPlace()
    {
        // At tick 0 only the foundation dwelling is open: 8 resting places for 12 elves.
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.ElvenBirthIntervalYears, 1.0f);
        bank.SetSliderValue(SliderId.ElvenSongShapingPower, 0.0f); // no new chamber grows
        bank.SetSliderValue(SliderId.ElvenYearsPerHour, 1.0f);
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(TestSeed, grove, bank);
        var engine = new ElvenSettlementEngine(settlement, bank);
        for (ulong t = 0; t < 2 * TicksPerMinute; t++)
        {
            engine.StepMicroTick(t, world);
        }

        Assert.Equal(ElvenCanopySettlement.RingNodeCount, engine.HousingCapacity);
        Assert.Equal(0, engine.Births);
        Assert.Equal(12, engine.Population);
    }

    [Fact]
    public void LifeCycle_IsDeterministic_AndAllocatesNothing()
    {
        Sim a = CreateGrownSim(b => b.SetSliderValue(SliderId.ElvenYearsPerHour, 100000.0f));
        Sim b = CreateGrownSim(b => b.SetSliderValue(SliderId.ElvenYearsPerHour, 100000.0f));
        for (int i = 0; i < 40; i++)
        {
            a.Step(300);
            b.Step(300);
            Assert.Equal(a.Engine.Population, b.Engine.Population);
            Assert.Equal(a.Engine.Births, b.Engine.Births);
            Assert.Equal(a.Engine.Deaths, b.Engine.Deaths);
            for (int e = 0; e < a.Engine.Population; e++)
            {
                Assert.Equal(a.Engine.GetElfPosition(e), b.Engine.GetElfPosition(e));
                Assert.Equal(a.Engine.GetElfAgeYears(e), b.Engine.GetElfAgeYears(e));
            }
        }

        int birthsBefore = a.Engine.Births;
        int deathsBefore = a.Engine.Deaths;
        long before = GC.GetAllocatedBytesForCurrentThread();
        a.Step(6000);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(a.Engine.Births > birthsBefore && a.Engine.Deaths > deathsBefore, "The measured window holds births and deaths.");
        Assert.Equal(0, allocated);
    }
}
