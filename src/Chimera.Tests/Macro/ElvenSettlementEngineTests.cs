using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Macro.Structures;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class ElvenSettlementEngineTests
{
    private const ulong TestSeed = ElvenTestGrove.TestSeed;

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

    private static Sim CreateSim(Action<ContinuousParameterBank>? configure = null, ulong seed = TestSeed, bool grownUp = false, bool preallocateChunks = false)
    {
        var bank = new ContinuousParameterBank();
        configure?.Invoke(bank);
        var sim = new Sim { Grove = ElvenTestGrove.FindTestSeedGrove() };
        sim.World = ElvenTestGrove.BuildWorld(sim.Grove, preallocateChunks);
        sim.Settlement = new ElvenCanopySettlement(seed, sim.Grove, bank);
        if (grownUp)
        {
            // A settlement that is already complete (as after a long time of song).
            Assert.True(sim.Settlement.GrowFoundation(sim.World));
            ElvenTestGrove.SingEverything(sim.Settlement, sim.World);
            Assert.Equal(sim.Settlement.JobCount, sim.Settlement.JobsDone);
        }

        sim.Engine = new ElvenSettlementEngine(sim.Settlement, bank);
        return sim;
    }

    /// <summary>
    /// The player hacks a gouge into one side of a trunk: sets real trunk voxels to air. Returns the removed cells.
    /// Cells that belong to the settlement plan are left alone so that the count is the count of lost tree voxels.
    /// </summary>
    private static List<(int X, int Y, int Z)> GougeTrunk(Sim sim, int tree, int relYFrom, int relYTo)
    {
        var planned = new HashSet<(int, int, int)>();
        foreach (ref readonly ElvenVoxelOp op in sim.Settlement.VoxelOps)
        {
            planned.Add((op.X, op.Y, op.Z));
        }

        GiantRedwoodSite site = sim.Settlement.GetTree(tree);
        var removed = new List<(int, int, int)>();
        for (int relY = relYFrom; relY <= relYTo; relY++)
        {
            for (int dz = -4; dz <= 4; dz++)
            {
                for (int dx = 2; dx <= 4; dx++)
                {
                    int x = site.OriginX + dx;
                    int y = site.SurfaceY + relY;
                    int z = site.OriginZ + dz;
                    if (sim.World.GetVoxel(x, y, z).Material == MaterialId.WoodRedwood && !planned.Contains((x, y, z)))
                    {
                        Assert.True(sim.World.SetVoxel(x, y, z, Voxel.Air));
                        removed.Add((x, y, z));
                    }
                }
            }
        }

        Assert.True(removed.Count >= 10, $"The gouge must remove real trunk voxels, removed {removed.Count}.");
        return removed;
    }

    private static bool IsRegrown(Sim sim, List<(int X, int Y, int Z)> gouge)
    {
        foreach ((int x, int y, int z) in gouge)
        {
            if (sim.World.GetVoxel(x, y, z).Material != MaterialId.WoodRedwood)
            {
                return false;
            }
        }
        return true;
    }

    private static void AssertElvesAreSupported(Sim sim, Span<ElfRenderState> states)
    {
        int n = sim.Engine.ProjectRenderStates(states);
        Assert.Equal(sim.Engine.Population, n);
        for (int i = 0; i < n; i++)
        {
            Assert.True(
                ElvenTestGrove.IsSupported(sim.World, states[i].Position),
                $"Tick {sim.Tick}: elf {i} at {states[i].Position} ({(ElvenActivity)states[i].Activity}, climbing={states[i].IsClimbing}) is not held by any voxel.");
            Assert.False(sim.World.GetVoxel((int)MathF.Floor(states[i].Position.X), (int)MathF.Floor(states[i].Position.Y) + 1, (int)MathF.Floor(states[i].Position.Z)).IsSolid && !states[i].IsClimbing,
                $"Tick {sim.Tick}: elf {i} at {states[i].Position} stands inside a solid voxel.");
        }
    }

    [Fact]
    public void Engine_StaysDormant_UntilTheHeartTreeIsLoaded_ThenElvesAppearAtHome()
    {
        Sim sim = CreateSim();
        var emptyWorld = new VoxelWorld();
        Span<ElfRenderState> states = stackalloc ElfRenderState[ElvenSettlementEngine.MaxElves];

        for (ulong tick = 0; tick < 120; tick++)
        {
            sim.Engine.StepMicroTick(tick, emptyWorld);
        }
        Assert.False(sim.Engine.IsAwake);
        Assert.False(sim.Engine.WorldModifiedThisTick);
        Assert.Equal(0, sim.Engine.ProjectRenderStates(states));
        Assert.Equal(0, emptyWorld.ChunkCount);
        Assert.Equal(0, sim.Settlement.VoxelsGrown);

        sim.Tick = 120;
        sim.Step(1);
        Assert.True(sim.Engine.IsAwake);
        Assert.True(sim.Engine.WorldModifiedThisTick);
        Assert.True(sim.Settlement.IsFoundationGrown);

        int population = (int)new ContinuousParameterBank().GetSliderValue(SliderId.ElvenSettlementPopulation);
        Assert.Equal(population, sim.Engine.Population);
        Assert.Equal(population, sim.Engine.ProjectRenderStates(states));

        GiantRedwoodSite heart = sim.Settlement.GetTree(sim.Settlement.HeartTreeIndex);
        int floorY = sim.Settlement.GetTalanFloorY(sim.Settlement.HeartTreeIndex, 0);
        for (int i = 0; i < population; i++)
        {
            Assert.Equal(i, states[i].ElfId);
            Assert.Equal(floorY + 1, states[i].Position.Y, precision: 3);
            float dx = states[i].Position.X - (heart.OriginX + 0.5f);
            float dz = states[i].Position.Z - (heart.OriginZ + 0.5f);
            Assert.InRange(MathF.Sqrt((dx * dx) + (dz * dz)), 3.0f, 9.0f);
            Assert.Equal(sim.Engine.GetElfPhenotype(i).StatureM, states[i].StatureM);
            Assert.Equal(sim.Settlement.HeartDwellingNode, sim.Engine.GetElfHomeNode(i));
            Assert.True(sim.Engine.GetElfComfort01(i) > 0.5f, "An elf on a talan in the canopy is comfortable.");
        }
        AssertElvesAreSupported(sim, states);

        // The elves are individuals: their statures differ.
        Assert.NotEqual(states[0].StatureM, states[1].StatureM);

        // The population follows its slider.
        Sim large = CreateSim(b => b.SetSliderValue(SliderId.ElvenSettlementPopulation, 40.0f));
        large.Step(1);
        Assert.Equal(40, large.Engine.Population);
        Assert.Equal(40, large.Engine.ProjectRenderStates(states));
    }

    [Fact]
    public void Settlement_GrowsOverTimeFromElfLabour_AsRealVoxels_AndElvesAlwaysStandOnVoxels()
    {
        Sim sim = CreateSim();
        Dictionary<(int X, int Y, int Z), Voxel> wild = ElvenTestGrove.Snapshot(sim.World, sim.Grove);
        var states = new ElfRenderState[ElvenSettlementEngine.MaxElves];
        var changes = new ElvenVoxelChange[256];

        const int window = 3000; // 50 s of game time
        const int windows = 24;  // 20 min of game time
        var grownAt = new int[windows + 1];
        int reportedChanges = 0;
        int ticksWithChange = 0;
        ulong bridgeDoneTick = 0;
        ulong allDoneTick = 0;
        bool sawSinging = false;
        bool sawClimbing = false;
        bool sawElfOnSecondTree = false;
        int otherTree = 1 - sim.Settlement.HeartTreeIndex;

        for (int w = 0; w < windows; w++)
        {
            for (int i = 0; i < window; i++)
            {
                sim.Step(1);
                if (sim.Engine.WorldModifiedThisTick)
                {
                    ticksWithChange++;
                }

                reportedChanges += sim.Engine.DrainModifiedVoxels(changes);
                if (bridgeDoneTick == 0 && sim.Settlement.BridgesDone == sim.Settlement.BridgesTotal)
                {
                    bridgeDoneTick = sim.Tick;
                }

                if (allDoneTick == 0 && sim.Settlement.JobsDone == sim.Settlement.JobCount)
                {
                    allDoneTick = sim.Tick;
                }

                if (sim.Tick % 15 == 0)
                {
                    AssertElvesAreSupported(sim, states);
                    for (int e = 0; e < sim.Engine.Population; e++)
                    {
                        sawSinging |= states[e].IsSinging;
                        sawClimbing |= states[e].IsClimbing;
                        sawElfOnSecondTree |= sim.Settlement.Nodes[sim.Engine.GetElfNode(e)].Tree == otherTree;
                    }
                }
            }

            grownAt[w + 1] = sim.Settlement.VoxelsGrown;
        }

        // The settlement grows step by step: it is not there at the start and it is complete at the end.
        int foundation = grownAt[0];
        Assert.Equal(0, foundation);
        for (int w = 1; w <= windows; w++)
        {
            Assert.True(grownAt[w] >= grownAt[w - 1]);
        }

        Assert.True(grownAt[1] > 100, "The foundation dwelling and the first song exist after 50 s.");
        Assert.True(grownAt[1] < sim.Settlement.VoxelOpCount / 2, $"Growth must take time. After 50 s {grownAt[1]} of {sim.Settlement.VoxelOpCount} steps were done.");
        Assert.True(grownAt[4] > grownAt[1], "Growth continues after the first window.");
        Assert.True(ticksWithChange > 300, $"Growth is spread over many ticks, only {ticksWithChange} ticks changed the world.");
        Assert.True(bridgeDoneTick > 600, $"The bridge must take time to grow (done at tick {bridgeDoneTick}).");
        Assert.True(allDoneTick > bridgeDoneTick, $"The far tree is built after the bridge (bridge {bridgeDoneTick}, all {allDoneTick}).");
        Assert.Equal(sim.Settlement.JobCount, sim.Settlement.JobsDone);
        Assert.True(sawSinging && sawClimbing && sawElfOnSecondTree, $"singing={sawSinging} climbing={sawClimbing} crossed={sawElfOnSecondTree}");
        Assert.Equal(sim.Settlement.VoxelsGrown, reportedChanges);
        Assert.Equal(0, sim.Settlement.ModifiedVoxelsDropped);

        // The result is real voxels of living materials, and no wild voxel was replaced by another material.
        Dictionary<(int X, int Y, int Z), Voxel> now = ElvenTestGrove.Snapshot(sim.World, sim.Grove);
        int wood = 0;
        int vine = 0;
        int lantern = 0;
        foreach (var (cell, voxel) in now)
        {
            if (wild.TryGetValue(cell, out Voxel before))
            {
                Assert.True(before == voxel, $"Wild voxel at {cell} was overwritten.");
                continue;
            }

            switch (voxel.Material)
            {
                case MaterialId.WoodRedwood: wood++; break;
                case MaterialId.FloraVine: vine++; break;
                case MaterialId.FloraBioluminescentFungus: lantern++; break;
                default: Assert.Fail($"Unexpected grown material {voxel.Material} at {cell}."); break;
            }
        }

        Assert.True(wood > 300, $"Platforms and bridge deck: {wood} redwood voxels.");
        Assert.True(vine > 30, $"Bridge edges: {vine} vine voxels.");
        Assert.Equal(6 * (int)new ContinuousParameterBank().GetSliderValue(SliderId.ElvenLanternsPerTalan), lantern);

        // The elves spread into the new chambers and stay in a livable mood.
        var homes = new HashSet<int>();
        for (int e = 0; e < sim.Engine.Population; e++)
        {
            homes.Add(sim.Engine.GetElfHomeNode(e));
            Assert.True(sim.Settlement.Nodes[sim.Engine.GetElfHomeNode(e)].IsOpen);
        }
        Assert.True(homes.Count >= 2, "A dwelling sleeps eight elves, so twelve elves need a second dwelling.");

        ElvenSettlementTelemetry telemetry = sim.Engine.GetTelemetry();
        Assert.True(telemetry.MeanMood01 > 0.3f, $"Mean mood was {telemetry.MeanMood01}.");
        Assert.Equal(0.0f, telemetry.Grief01);
        Assert.Equal(1.0f, telemetry.MinTreeHealth01);
        Assert.Equal(0.0f, telemetry.DiplomaticGrievance);
    }

    [Fact]
    public void SongShapingPowerSlider_AndPopulationSlider_DriveTheGrowthRate()
    {
        static int GrownAfter(int ticks, Action<ContinuousParameterBank> configure)
        {
            Sim sim = CreateSim(configure);
            sim.Step(ticks);
            return sim.Settlement.VoxelsGrown;
        }

        const int ticks = 6000;
        int silent = GrownAfter(ticks, b => b.SetSliderValue(SliderId.ElvenSongShapingPower, 0.0f));
        int weak = GrownAfter(ticks, b => b.SetSliderValue(SliderId.ElvenSongShapingPower, 0.25f));
        int strong = GrownAfter(ticks, b => b.SetSliderValue(SliderId.ElvenSongShapingPower, 2.0f));
        int few = GrownAfter(ticks, b => b.SetSliderValue(SliderId.ElvenSettlementPopulation, 3.0f));
        int many = GrownAfter(ticks, b => b.SetSliderValue(SliderId.ElvenSettlementPopulation, 24.0f));

        // With no song power only the foundation exists.
        Sim reference = CreateSim();
        Assert.True(reference.Settlement.GrowFoundation(reference.World));
        Assert.Equal(reference.Settlement.VoxelsGrown, silent);

        Assert.True(weak > silent, $"weak {weak}, silent {silent}");
        Assert.True(strong > weak, $"strong {strong}, weak {weak}");
        Assert.True(many > few, $"many {many}, few {few}");
    }

    [Fact]
    public void EmergentLoop_TreeDamage_LowersHealth_RaisesGrief_ChangesActivities_SlowsGrowth_ThenTendingHealsAndGriefFades()
    {
        // Two identical settlements in mid-growth. One is left in peace. In the other the player gouges the heart tree.
        Sim peace = CreateSim();
        Sim harmed = CreateSim();
        const int quietTicks = 6000;
        peace.Step(quietTicks);
        harmed.Step(quietTicks);
        Assert.Equal(peace.Settlement.VoxelsGrown, harmed.Settlement.VoxelsGrown);
        Assert.True(harmed.Settlement.JobsDone < harmed.Settlement.JobCount, "The settlement must still be growing.");
        Assert.Equal(0.0f, harmed.Engine.Grief01);
        Assert.Equal(0, harmed.Engine.GetActivityCount(ElvenActivity.Tend));
        Assert.Equal(0, harmed.Engine.GetActivityCount(ElvenActivity.Mourn));
        int grownBefore = harmed.Settlement.VoxelsGrown;
        float moodBefore = harmed.Engine.GetTelemetry().MeanMood01;

        int heart = harmed.Settlement.HeartTreeIndex;
        List<(int X, int Y, int Z)> gouge = GougeTrunk(harmed, heart, relYFrom: 10, relYTo: 17);

        // Nobody tells the elves. They find the harm with their own eyes (the perception sweep reads real voxels).
        int peakTenders = 0;
        int peakMourners = 0;
        float peakGrief = 0.0f;
        float lowestHealth = 1.0f;
        float lowestMood = 1.0f;
        int knownMissingPeak = 0;
        ulong firstNoticeTick = 0;
        ulong healedTick = 0;
        float grievanceAtHeal = 0.0f;
        int harmedGrowthWhileGrieving = 0;
        int peaceGrowthSameWindow = 0;
        bool windowClosed = false;
        const int griefWindow = 3000;
        int peaceStart = peace.Settlement.VoxelsGrown;

        for (int i = 0; i < 30000 && healedTick == 0; i++)
        {
            harmed.Step(1);
            peace.Step(1);
            ElvenSettlementEngine engine = harmed.Engine;
            peakTenders = Math.Max(peakTenders, engine.GetActivityCount(ElvenActivity.Tend));
            peakMourners = Math.Max(peakMourners, engine.GetActivityCount(ElvenActivity.Mourn));
            peakGrief = MathF.Max(peakGrief, engine.Grief01);
            lowestHealth = MathF.Min(lowestHealth, engine.GetTreeHealth01(heart));
            knownMissingPeak = Math.Max(knownMissingPeak, engine.Warden.TotalKnownMissing);
            lowestMood = MathF.Min(lowestMood, engine.GetTelemetry().MeanMood01);
            if (firstNoticeTick == 0 && engine.Warden.TotalKnownMissing > 0)
            {
                firstNoticeTick = harmed.Tick;
            }

            if (!windowClosed && i + 1 == griefWindow)
            {
                windowClosed = true;
                harmedGrowthWhileGrieving = harmed.Settlement.VoxelsGrown - grownBefore;
                peaceGrowthSameWindow = peace.Settlement.VoxelsGrown - peaceStart;
            }

            if (firstNoticeTick != 0 && engine.Warden.TotalKnownMissing == 0 && IsRegrown(harmed, gouge))
            {
                healedTick = harmed.Tick;
                grievanceAtHeal = engine.DiplomaticGrievance;
            }
        }

        // Health fell by the share of lost wood, and the elves found every lost voxel.
        Assert.True(firstNoticeTick > 0, "The elves never noticed the gouge.");
        Assert.InRange(knownMissingPeak, gouge.Count / 2, gouge.Count); // tenders start before the last lost voxel is found
        float expectedLowest = 1.0f - ((float)gouge.Count / harmed.Engine.Warden.GetWoodVoxelCount(heart));
        Assert.True(lowestHealth < 1.0f);
        Assert.True(lowestHealth >= expectedLowest - 1e-4f, $"health {lowestHealth}, lowest possible {expectedLowest}");

        // Grief rose, and the activity mix changed: tenders and mourners appeared.
        Assert.True(peakGrief > 0.5f, $"Peak grief was {peakGrief}.");
        Assert.True(peakTenders >= 2, $"Peak tenders: {peakTenders}.");
        Assert.True(peakTenders + peakMourners > 2);

        // Tending regrew the real voxels.
        Assert.True(healedTick > 0, $"The tree did not heal in time. Known missing now: {harmed.Engine.Warden.TotalKnownMissing}.");
        foreach ((int x, int y, int z) in gouge)
        {
            Assert.Equal(MaterialId.WoodRedwood, harmed.World.GetVoxel(x, y, z).Material);
        }
        Assert.Equal(1.0f, harmed.Engine.GetTreeHealth01(heart));

        // The grieving settlement grew less than the peaceful one in the same time (song stops in grief).
        Assert.True(windowClosed || healedTick > 0);
        if (windowClosed)
        {
            Assert.True(harmedGrowthWhileGrieving < peaceGrowthSameWindow, $"grieving growth {harmedGrowthWhileGrieving}, peaceful growth {peaceGrowthSameWindow}");
        }

        // The harm left a grievance in the unit of diplomatic friction: lost health x sensitivity x sanctity.
        float expectedGrievance = harmed.Engine.Culture.GrievancePerLostTreeHealth * gouge.Count / harmed.Engine.Warden.GetWoodVoxelCount(heart);
        Assert.Equal(expectedGrievance, grievanceAtHeal, 2);
        Assert.Equal(0.0f, peace.Engine.DiplomaticGrievance);

        // After the healing the grief fades with time, the tenders go back to other work, and growth finishes.
        float griefAtHeal = harmed.Engine.Grief01;
        Assert.True(griefAtHeal > 0.0f, "Grief outlasts the wound.");
        harmed.Step(600);
        Assert.True(harmed.Engine.Grief01 < griefAtHeal, "Grief must fade after the tree is whole.");
        float peakMoodAfterGrief = 0.0f;
        for (int i = 0; i < 60000 && (harmed.Engine.Grief01 > 0.0f || harmed.Settlement.JobsDone < harmed.Settlement.JobCount); i++)
        {
            harmed.Step(1);
            float mood = harmed.Engine.GetTelemetry().MeanMood01;
            if (harmed.Engine.Grief01 > 0.0f)
            {
                lowestMood = MathF.Min(lowestMood, mood);
            }
            else
            {
                peakMoodAfterGrief = MathF.Max(peakMoodAfterGrief, mood);
            }
        }

        Assert.Equal(0.0f, harmed.Engine.Grief01);
        Assert.Equal(0, harmed.Engine.GetActivityCount(ElvenActivity.Mourn));
        Assert.Equal(harmed.Settlement.JobCount, harmed.Settlement.JobsDone);
        Assert.Equal(grievanceAtHeal, harmed.Engine.DiplomaticGrievance);
        harmed.Step(3000);
        Assert.Equal(0, harmed.Engine.GetActivityCount(ElvenActivity.Tend));
        Assert.True(lowestMood < moodBefore - 0.1f, $"Grief must weigh on the mood: before {moodBefore}, lowest {lowestMood}.");
        Assert.True(peakMoodAfterGrief > lowestMood + 0.1f, $"Mood must recover after the grief: lowest {lowestMood}, later peak {peakMoodAfterGrief}.");
    }

    [Fact]
    public void ReportDisturbance_MakesHarmKnownAtOnce_AndGrievanceFollowsTheCultureSliders()
    {
        Sim sim = CreateSim(grownUp: true);
        sim.Step(600);
        int heart = sim.Settlement.HeartTreeIndex;
        int other = 1 - heart;
        Assert.Equal(1.0f, sim.Engine.GetTreeHealth01(other));

        List<(int X, int Y, int Z)> gouge = GougeTrunk(sim, other, relYFrom: 6, relYTo: 9);
        float reportedGrievance = 0.0f;
        foreach ((int x, int y, int z) in gouge)
        {
            Assert.True(sim.Engine.ReportDisturbance(sim.World, x, y, z));
            reportedGrievance += sim.Engine.DrainDiplomaticGrievance();
        }

        int woodCount = sim.Engine.Warden.GetWoodVoxelCount(other);
        float lostHealth = (float)gouge.Count / woodCount;
        Assert.Equal(gouge.Count, sim.Engine.Warden.GetKnownMissing(other));
        Assert.Equal(1.0f - lostHealth, sim.Engine.GetTreeHealth01(other), 5);
        Assert.Equal(sim.Engine.Culture.GrievancePerLostTreeHealth * lostHealth, reportedGrievance, 3);
        Assert.Equal(reportedGrievance, sim.Engine.DiplomaticGrievance, 3);
        Assert.Equal(0.0f, sim.Engine.DrainDiplomaticGrievance());

        // A report of a place that is no part of a tree, or of an intact voxel, changes nothing.
        GiantRedwoodSite site = sim.Settlement.GetTree(other);
        Assert.False(sim.Engine.ReportDisturbance(sim.World, site.OriginX + 200, site.SurfaceY, site.OriginZ));
        Assert.True(sim.Engine.ReportDisturbance(sim.World, site.OriginX + 3, site.SurfaceY + 30, site.OriginZ));
        Assert.Equal(gouge.Count, sim.Engine.Warden.GetKnownMissing(other));

        // Grief appears on the next tick with the size that the sensitivity slider gives.
        sim.Step(1);
        float expectedGrief = Math.Clamp(sim.Engine.Culture.GriefPerLostTreeHealth * lostHealth, 0.0f, 1.0f);
        Assert.Equal(expectedGrief, sim.Engine.Grief01, 4);

        // The elves cross the bridge to the wounded tree and heal it.
        bool tenderOnWoundedTree = false;
        for (int i = 0; i < 40000 && sim.Engine.Warden.GetKnownMissing(other) > 0; i++)
        {
            sim.Step(1);
            for (int e = 0; e < sim.Engine.Population && !tenderOnWoundedTree; e++)
            {
                tenderOnWoundedTree = sim.Engine.GetElfActivity(e) == ElvenActivity.Tend && sim.Engine.IsElfAtTarget(e) &&
                                      sim.Settlement.Nodes[sim.Engine.GetElfNode(e)].Tree == other;
            }
        }

        Assert.True(tenderOnWoundedTree, "A tender must stand on the wounded tree.");
        Assert.Equal(0, sim.Engine.Warden.GetKnownMissing(other));
        Assert.Equal(1.0f, sim.Engine.GetTreeHealth01(other));

        // A less sensitive culture grieves less for the same wound. A culture with no nature sanctity holds no grievance.
        static (float Grief, float Grievance, int Tenders) Wound(Action<ContinuousParameterBank> configure)
        {
            Sim s = CreateSim(configure, grownUp: true);
            s.Step(600);
            List<(int X, int Y, int Z)> cut = GougeTrunk(s, 0, relYFrom: 6, relYTo: 7);
            foreach ((int x, int y, int z) in cut)
            {
                s.Engine.ReportDisturbance(s.World, x, y, z);
            }

            int tenders = 0;
            for (int i = 0; i < 4000; i++)
            {
                s.Step(1);
                tenders = Math.Max(tenders, s.Engine.GetActivityCount(ElvenActivity.Tend));
            }
            return (s.Engine.Grief01, s.Engine.DiplomaticGrievance, tenders);
        }

        (float calmGrief, float calmGrievance, _) = Wound(b => { b.SetSliderValue(SliderId.ElvenGriefSensitivity, 5.0f); b.SetSliderValue(SliderId.ElvenSongShapingPower, 0.0f); });
        (float keenGrief, float keenGrievance, _) = Wound(b => { b.SetSliderValue(SliderId.ElvenGriefSensitivity, 40.0f); b.SetSliderValue(SliderId.ElvenSongShapingPower, 0.0f); });
        Assert.True(calmGrief > 0.0f && calmGrief < keenGrief, $"calm {calmGrief}, keen {keenGrief}");
        Assert.True(calmGrievance > 0.0f && calmGrievance < keenGrievance);

        (float coldGrief, float coldGrievance, int coldTenders) = Wound(b => { b.SetSliderValue(SliderId.ElvenNatureSanctity, -1.0f); b.SetSliderValue(SliderId.ElvenSongShapingPower, 0.0f); });
        Assert.Equal(0.0f, coldGrievance);
        Assert.Equal(0, coldTenders);
        Assert.True(coldGrief > 0.0f, "They still feel the loss, but they do not act on it.");
    }

    [Fact]
    public void LostLeaves_LowerFoliage_AndForagersGainLessFood()
    {
        Sim sim = CreateSim(b => b.SetSliderValue(SliderId.ElvenSongShapingPower, 0.0f), grownUp: true);
        sim.Step(60);
        int heart = sim.Settlement.HeartTreeIndex;
        GiantRedwoodSite site = sim.Settlement.GetTree(heart);
        Assert.Equal(1.0f, sim.Engine.GetTreeFoliage01(heart));

        // A fire strips most leaves of the heart tree.
        int stripped = 0;
        for (int y = site.SurfaceY; y <= site.TopY + 8; y++)
        {
            for (int dz = -14; dz <= 14; dz++)
            {
                for (int dx = -14; dx <= 14; dx++)
                {
                    if (sim.World.GetVoxel(site.OriginX + dx, y, site.OriginZ + dz).Material == MaterialId.FloraLeaves && ((dx + dz + y) & 3) != 0)
                    {
                        sim.World.SetVoxel(site.OriginX + dx, y, site.OriginZ + dz, Voxel.Air);
                        sim.Engine.ReportDisturbance(sim.World, site.OriginX + dx, y, site.OriginZ + dz);
                        stripped++;
                    }
                }
            }
        }

        float foliage = sim.Engine.GetTreeFoliage01(heart);
        Assert.Equal(1.0f - ((float)stripped / sim.Engine.Warden.GetLeafVoxelCount(heart)), foliage, 4);
        Assert.InRange(foliage, 0.15f, 0.35f);
        Assert.Equal(1.0f, sim.Engine.GetTreeHealth01(heart));
        sim.Step(1);
        Assert.True(sim.Engine.Grief01 > 0.0f, "Lost leaves are harm to the tree.");
    }

    [Fact]
    public void Daylight_ShiftsTheActivityMix_BetweenForagingAndRestOrWatch()
    {
        static (long Resting, long Forage, long Watch, long Song) Run(float daylight)
        {
            Sim sim = CreateSim(grownUp: true);
            sim.Engine.Daylight01 = daylight;
            long rest = 0, forage = 0, watch = 0, song = 0;
            for (int i = 0; i < 36000; i++)
            {
                sim.Step(1);
                rest += sim.Engine.GetActivityCount(ElvenActivity.Rest);
                forage += sim.Engine.GetActivityCount(ElvenActivity.Forage);
                watch += sim.Engine.GetActivityCount(ElvenActivity.Watch);
                song += sim.Engine.GetActivityCount(ElvenActivity.SongShape);
            }
            return (rest, forage, watch, song);
        }

        var day = Run(1.0f);
        var night = Run(0.0f);

        Assert.True(night.Resting + night.Watch > day.Resting + day.Watch, $"night rest+watch {night.Resting + night.Watch}, day {day.Resting + day.Watch}");
        Assert.True(day.Forage + day.Song > night.Forage + night.Song, $"day forage+song {day.Forage + day.Song}, night {night.Forage + night.Song}");
        Assert.Equal(0, night.Song); // no song in full darkness
        Assert.True(day.Song > 0, "Elves sing together by day when the wish for communion grows.");
    }

    [Fact]
    public void Needs_StayInRange_AndEveryElfMeetsItsNeedsOverALongRun()
    {
        Sim sim = CreateSim(grownUp: true);
        int population = sim.Engine.Population;
        var minNeeds = new Vector3[population];
        var sawActivity = new bool[ElvenSettlementEngine.ActivityCount];
        Array.Fill(minNeeds, Vector3.One);
        Span<ElfRenderState> states = stackalloc ElfRenderState[ElvenSettlementEngine.MaxElves];

        for (int i = 0; i < 72000; i++) // 20 min of game time = four need cycles
        {
            sim.Step(1);
            if (i % 30 != 0)
            {
                continue;
            }

            int total = 0;
            for (int a = 0; a < ElvenSettlementEngine.ActivityCount; a++)
            {
                int count = sim.Engine.GetActivityCount((ElvenActivity)a);
                Assert.True(count >= 0);
                total += count;
                sawActivity[a] |= count > 0;
            }
            // Births can add elves (appended after the founders). The activity counts always cover every elf.
            Assert.Equal(sim.Engine.Population, total);
            Assert.True(sim.Engine.Population >= population, "No founder dies in 20 minutes: the youngest-lifespan founder has 150 elf years left.");
            Assert.Equal(0, sim.Engine.Deaths); // so the founders keep their indices (a death moves the last elf)

            for (int e = 0; e < population; e++)
            {
                Vector3 needs = sim.Engine.GetElfNeeds(e);
                Assert.InRange(needs.X, 0.0f, 1.0f);
                Assert.InRange(needs.Y, 0.0f, 1.0f);
                Assert.InRange(needs.Z, 0.0f, 1.0f);
                Assert.InRange(sim.Engine.GetElfMood01(e), 0.0f, 1.0f);
                if (i > 36000)
                {
                    minNeeds[e] = Vector3.Min(minNeeds[e], needs);
                }
            }

            if (i % 300 == 0)
            {
                AssertElvesAreSupported(sim, states);
            }
        }

        Assert.True(sawActivity[(int)ElvenActivity.Rest] && sawActivity[(int)ElvenActivity.Forage] && sawActivity[(int)ElvenActivity.SongShape]);
        Assert.False(sawActivity[(int)ElvenActivity.Tend] || sawActivity[(int)ElvenActivity.Mourn], "No harm, so nobody tends or mourns.");

        // No elf starves, collapses or goes silent: the utility choice keeps every need above empty.
        for (int e = 0; e < population; e++)
        {
            Assert.True(minNeeds[e].X > 0.0f && minNeeds[e].Y > 0.0f && minNeeds[e].Z > 0.0f, $"Elf {e} ran a need down to empty: {minNeeds[e]}.");
        }
        Assert.True(sim.Engine.GetTelemetry().MeanMood01 > 0.3f);
    }

    [Fact]
    public void Engine_WithUnloadedSecondTree_BuildsOnlyAtHome_UntilTheTreeLoads()
    {
        var bank = new ContinuousParameterBank();
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var settlement = new ElvenCanopySettlement(TestSeed, grove, bank);
        var engine = new ElvenSettlementEngine(settlement, bank);
        int heart = settlement.HeartTreeIndex;
        int other = 1 - heart;

        // Only the heart tree is resident in the world.
        var world = new VoxelWorld();
        ProceduralStructurePlacer.GenerateGiantRedwoodTree(world, grove[heart].OriginX, grove[heart].SurfaceY, grove[heart].OriginZ, grove[heart].Height);
        Assert.False(settlement.IsTreeLoaded(world, other));

        ulong tick = 0;
        for (; tick < 30000; tick++)
        {
            engine.StepMicroTick(tick, world);
        }

        Assert.Equal(0, settlement.BridgesDone);
        Assert.False(settlement.IsTreeLoaded(world, other));
        Assert.Equal(1.0f, engine.GetTreeHealth01(other)); // an unloaded tree is unknown, not dead
        Assert.Equal(0.0f, engine.Grief01);
        foreach (ref readonly ElvenGrowthJob job in settlement.Jobs)
        {
            Assert.Equal(job.TreeA == heart && job.TreeB < 0, job.IsDone);
        }

        // The other tree streams in. The elves grow the bridge and build there.
        ProceduralStructurePlacer.GenerateGiantRedwoodTree(world, grove[other].OriginX, grove[other].SurfaceY, grove[other].OriginZ, grove[other].Height);
        for (ulong end = tick + 60000; tick < end && settlement.JobsDone < settlement.JobCount; tick++)
        {
            engine.StepMicroTick(tick, world);
        }

        Assert.Equal(settlement.JobCount, settlement.JobsDone);
        Assert.Equal(0.0f, engine.Grief01);
        Assert.Equal(0.0f, engine.DiplomaticGrievance);
    }

    [Fact]
    public void GrownVoxels_ComeBackAfterTheWorldStreamerRegeneratesTheGrove()
    {
        Sim sim = CreateSim(grownUp: true);
        sim.Step(600);
        Dictionary<(int X, int Y, int Z), Voxel> complete = ElvenTestGrove.Snapshot(sim.World, sim.Grove);

        // The streamer unloads every chunk of the grove.
        var coords = new HashSet<ChunkCoord>();
        foreach (var cell in complete.Keys)
        {
            coords.Add(VoxelWorld.WorldToChunk(cell.X, cell.Y, cell.Z, out _, out _, out _));
        }
        foreach (ChunkCoord coord in coords)
        {
            Assert.True(sim.World.UnloadChunk(coord));
        }

        sim.Step(120);
        Assert.Equal(0, sim.World.ChunkCount);
        Assert.Equal(0.0f, sim.Engine.Grief01);
        Assert.Equal(0, sim.Engine.Warden.TotalKnownMissing);

        // The streamer generates the wild trees again. The engine stamps the grown voxels back by itself.
        foreach (GiantRedwoodSite site in sim.Grove)
        {
            ProceduralStructurePlacer.GenerateGiantRedwoodTree(sim.World, site.OriginX, site.SurfaceY, site.OriginZ, site.Height);
        }
        sim.Step(2);

        Dictionary<(int X, int Y, int Z), Voxel> restored = ElvenTestGrove.Snapshot(sim.World, sim.Grove);
        Assert.Equal(complete.Count, restored.Count);
        foreach (var (cell, voxel) in complete)
        {
            Assert.True(restored.TryGetValue(cell, out Voxel again) && again == voxel, $"Voxel at {cell} was not restored.");
        }

        sim.Step(3000);
        Assert.Equal(0.0f, sim.Engine.Grief01);
        Assert.Equal(sim.Settlement.JobCount, sim.Settlement.JobsDone);
    }

    [Fact]
    public void StepMicroTick_AndProjectRenderStates_ZeroSteadyStateAllocation_WhileGrowing_Grieving_AndIdle()
    {
        Sim sim = CreateSim(preallocateChunks: true);
        var states = new ElfRenderState[ElvenSettlementEngine.MaxElves];
        var changes = new ElvenVoxelChange[128];
        var health = new float[ElvenCanopySettlement.MaxTrees];
        float sink = 0.0f;

        void Run(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                sim.Engine.StepMicroTick(sim.Tick++, sim.World);
                sink += sim.Engine.ProjectRenderStates(states);
                sink += sim.Engine.DrainModifiedVoxels(changes);
                sink += sim.Engine.GetTelemetry().MeanMood01;
                sink += sim.Engine.CopyTreeHealth(health);
                sink += sim.Engine.DrainDiplomaticGrievance();
            }
        }

        long Measure(int ticks)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Run(ticks);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        // Phase 1: growth. Warm up, then measure while the elves sing voxels into the world.
        Run(1500);
        int grownBefore = sim.Settlement.VoxelsGrown;
        long growing = Measure(3000);
        Assert.True(sim.Settlement.VoxelsGrown > grownBefore, "The measured window must contain growth.");
        Assert.Equal(0L, growing);

        // Phase 2: grief and tending. The gouge is made outside the measured window.
        List<(int X, int Y, int Z)> gouge = GougeTrunk(sim, sim.Settlement.HeartTreeIndex, relYFrom: 10, relYTo: 15);
        Run(200);
        int tendersSeen = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 6000; i++)
        {
            sim.Engine.StepMicroTick(sim.Tick++, sim.World);
            sink += sim.Engine.ProjectRenderStates(states);
            sink += sim.Engine.DrainModifiedVoxels(changes);
            tendersSeen = Math.Max(tendersSeen, sim.Engine.GetActivityCount(ElvenActivity.Tend));
        }
        long grieving = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(tendersSeen > 0, "The measured window must contain tending.");
        Assert.True(gouge.Count > 0);
        Assert.Equal(0L, grieving);

        // Phase 3: a long steady state.
        long steady = Measure(20000);
        Assert.Equal(0L, steady);
        Assert.True(sink > 0.0f);
    }

    [Fact]
    public void EngineValueTypes_AreBlittable()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElfRenderState>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenSettlementTelemetry>());
        Assert.Equal(1, Unsafe.SizeOf<ElvenActivity>());
    }

    [Fact]
    public void TwoEngines_SameSeed_5000Ticks_AreBitIdentical_InPositionsActivitiesAndVoxelChanges()
    {
        Sim a = CreateSim();
        Sim b = CreateSim();
        var statesA = new ElfRenderState[ElvenSettlementEngine.MaxElves];
        var statesB = new ElfRenderState[ElvenSettlementEngine.MaxElves];
        var changesA = new ElvenVoxelChange[256];
        var changesB = new ElvenVoxelChange[256];
        int totalChanges = 0;
        var activitiesSeen = new HashSet<byte>();

        const int ticks = 9000;
        for (int i = 0; i < ticks; i++)
        {
            if (i == 5000)
            {
                // The same harm in both worlds, found by the elves themselves.
                List<(int X, int Y, int Z)> gougeA = GougeTrunk(a, a.Settlement.HeartTreeIndex, 10, 14);
                List<(int X, int Y, int Z)> gougeB = GougeTrunk(b, b.Settlement.HeartTreeIndex, 10, 14);
                Assert.Equal(gougeA, gougeB);
            }

            a.Step(1);
            b.Step(1);

            int nA = a.Engine.ProjectRenderStates(statesA);
            int nB = b.Engine.ProjectRenderStates(statesB);
            Assert.Equal(nA, nB);
            for (int e = 0; e < nA; e++)
            {
                ElfRenderState sa = statesA[e];
                ElfRenderState sb = statesB[e];
                Assert.True(
                    BitConverter.SingleToUInt32Bits(sa.Position.X) == BitConverter.SingleToUInt32Bits(sb.Position.X) &&
                    BitConverter.SingleToUInt32Bits(sa.Position.Y) == BitConverter.SingleToUInt32Bits(sb.Position.Y) &&
                    BitConverter.SingleToUInt32Bits(sa.Position.Z) == BitConverter.SingleToUInt32Bits(sb.Position.Z) &&
                    BitConverter.SingleToUInt32Bits(sa.YawRad) == BitConverter.SingleToUInt32Bits(sb.YawRad) &&
                    BitConverter.SingleToUInt32Bits(sa.Mood01) == BitConverter.SingleToUInt32Bits(sb.Mood01) &&
                    sa.Activity == sb.Activity && sa.IsSinging == sb.IsSinging && sa.IsClimbing == sb.IsClimbing,
                    $"Tick {i}: elf {e} differs: {sa} / {sb}");
                activitiesSeen.Add(sa.Activity);
            }

            int cA = a.Engine.DrainModifiedVoxels(changesA);
            int cB = b.Engine.DrainModifiedVoxels(changesB);
            Assert.Equal(cA, cB);
            Assert.True(changesA.AsSpan(0, cA).SequenceEqual(changesB.AsSpan(0, cB)), $"Tick {i}: voxel changes differ.");
            Assert.Equal(a.Engine.WorldModifiedThisTick, b.Engine.WorldModifiedThisTick);
            Assert.Equal(cA > 0, a.Engine.WorldModifiedThisTick);
            totalChanges += cA;

            Assert.Equal(BitConverter.SingleToUInt32Bits(a.Engine.Grief01), BitConverter.SingleToUInt32Bits(b.Engine.Grief01));
            Assert.Equal(BitConverter.SingleToUInt32Bits(a.Engine.DiplomaticGrievance), BitConverter.SingleToUInt32Bits(b.Engine.DiplomaticGrievance));
        }

        Assert.True(totalChanges > 200, $"The run must contain real growth, saw {totalChanges} voxel changes.");
        Assert.True(activitiesSeen.Count >= 4, $"The run must contain a mix of activities, saw {activitiesSeen.Count}.");
        Assert.Equal(a.Engine.GetTelemetry(), b.Engine.GetTelemetry());

        // The two worlds are identical voxel for voxel.
        Dictionary<(int X, int Y, int Z), Voxel> worldA = ElvenTestGrove.Snapshot(a.World, a.Grove);
        Dictionary<(int X, int Y, int Z), Voxel> worldB = ElvenTestGrove.Snapshot(b.World, b.Grove);
        Assert.Equal(worldA.Count, worldB.Count);
        foreach (var (cell, voxel) in worldA)
        {
            Assert.True(worldB.TryGetValue(cell, out Voxel other) && other == voxel);
        }

        // A different seed gives different elves and a different history on the same trees.
        Sim c = CreateSim(seed: TestSeed + 1UL);
        c.Step(ticks);
        var statesC = new ElfRenderState[ElvenSettlementEngine.MaxElves];
        c.Engine.ProjectRenderStates(statesC);
        Assert.NotEqual(statesA[0].StatureM, statesC[0].StatureM);
        Assert.False(statesA.AsSpan(0, a.Engine.Population).SequenceEqual(statesC.AsSpan(0, c.Engine.Population)));
    }

    [Fact]
    public void Telemetry_MatchesEngineState()
    {
        Sim sim = CreateSim();
        sim.Step(4000);
        ElvenSettlementTelemetry t = sim.Engine.GetTelemetry();

        Assert.Equal(sim.Engine.Population, t.Population);
        Assert.Equal(sim.Settlement.JobsDone, t.GrowthJobsDone);
        Assert.Equal(sim.Settlement.JobCount, t.GrowthJobsTotal);
        Assert.Equal(sim.Settlement.BridgesDone, t.BridgesComplete);
        Assert.Equal(sim.Settlement.BridgesTotal, t.BridgesTotal);
        Assert.Equal(sim.Settlement.VoxelsGrown, t.VoxelsGrown);
        Assert.Equal(sim.Settlement.TreeCount, t.TreeCount);
        Assert.Equal(sim.Engine.Grief01, t.Grief01);
        Assert.Equal(sim.Engine.DiplomaticGrievance, t.DiplomaticGrievance);
        Assert.Equal(sim.Engine.Warden.TotalKnownMissing, t.KnownMissingVoxels);
        Assert.Equal(t.Population, t.Resting + t.Foraging + t.SongShaping + t.Tending + t.Watching + t.Mourning);
        Assert.Equal(sim.Engine.GetActivityCount(ElvenActivity.SongShape), t.SongShaping);

        float moodSum = 0.0f;
        for (int e = 0; e < sim.Engine.Population; e++)
        {
            moodSum += sim.Engine.GetElfMood01(e);
        }
        Assert.Equal(moodSum / sim.Engine.Population, t.MeanMood01, 5);

        Span<float> health = stackalloc float[ElvenCanopySettlement.MaxTrees];
        Assert.Equal(sim.Settlement.TreeCount, sim.Engine.CopyTreeHealth(health));
        Assert.Equal(MathF.Min(health[0], health[1]), t.MinTreeHealth01);
        Assert.Equal((health[0] + health[1]) / 2.0f, t.MeanTreeHealth01);
    }
}
