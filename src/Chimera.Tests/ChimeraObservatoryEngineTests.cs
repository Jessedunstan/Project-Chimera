using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Xunit;

namespace Chimera.Tests;

public sealed class ChimeraObservatoryEngineTests
{
    [Fact]
    public void Observatory_InitializesTestSeedWithActiveBots_AndZeroSteadyStateGcOver300Ticks()
    {
        var obs = new ChimeraObservatoryEngine(ChimeraObservatoryEngine.DefaultTestSeed, anchorX: 16, anchorZ: 16, initialBots: 8);
        Assert.Equal(8, obs.ActiveBotCount);

        // Warm-up 10 ticks
        obs.StepTicks(10);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        obs.StepTicks(300);
        long gcDelta = GC.GetAllocatedBytesForCurrentThread() - gcBefore;

        Assert.Equal(0L, gcDelta);
        Assert.Equal(310UL, obs.CurrentTick);

        var bots = new ObservatoryBotSnapshot[obs.ActiveBotCount];
        int count = obs.CopyBotSnapshots(bots);
        Assert.Equal(8, count);

        float aggregateDist = 0f;
        for (int i = 0; i < count; i++)
        {
            Assert.True(bots[i].IsActive);
            Assert.True(float.IsFinite(bots[i].Position.X) && float.IsFinite(bots[i].Position.Y) && float.IsFinite(bots[i].Position.Z));
            aggregateDist += bots[i].TotalDistanceMeters;
        }
        Assert.True(aggregateDist > 10.0f, $"Observatory SimBots must actively traverse real terrain, moved {aggregateDist:F1}m.");
    }

    [Fact]
    public void Observatory_SpawnBotAndLivePerturbations_UpdateHeatmapAndDetonatePhysics()
    {
        var obs = new ChimeraObservatoryEngine(ChimeraObservatoryEngine.DefaultTestSeed, anchorX: 16, anchorZ: 16, initialBots: 4);

        int spawnedSlot = obs.SpawnBot(20.5f, 18.5f, archetypeId: 2, patrolRadius: 16.0f);
        Assert.True(spawnedSlot >= 0);
        Assert.Equal(5, obs.ActiveBotCount);

        int carved = obs.ExcavateCrater(16, 16, radius: 3);
        Assert.True(carved > 0, "Crater perturbation must carve real VoxelWorld terrain.");
        Assert.Equal(1, obs.TotalCratersCarved);

        int flooded = obs.InjectFlood(12, 12, radius: 3);
        Assert.True(flooded > 0, "Flood perturbation must inject real LiquidWater voxels.");
        Assert.Equal(1, obs.TotalFloodsInjected);

        int broken = obs.TriggerBlast(obs.BarnOrigin.X, obs.BarnOrigin.Z, peakOverpressurePa: 9500f);
        Assert.True(broken > 0, "Blast shockwave at Barn must snap structural joints.");

        obs.TriggerTornado(obs.PlankDeckOrigin.X + 2.5f, obs.PlankDeckOrigin.Z, peakWindMs: 82f);
        Assert.True(obs.Detonate.IsTornadoActive);
        obs.StepTicks(120);

        // Verify spatial heatmap accumulated real perturbation heat
        var heat = obs.GetHeatmapGrid();
        int hotCells = 0;
        for (int i = 0; i < heat.Length; i++)
        {
            if (heat[i].TotalHeat > 0) hotCells++;
        }
        Assert.True(hotCells >= 3, $"Expected >= 3 active heatmap cells after perturbations, got {hotCells}.");

        // Verify event feed recorded live actions
        var events = new List<ObservatoryEvent>();
        obs.CopyRecentEvents(events);
        Assert.True(events.Count >= 5, $"Expected >= 5 logged events, got {events.Count}.");
    }

    [Fact]
    public void Observatory_HighSpeedTickWarp_Runs600TicksCleanlyWithValidTopographicCache()
    {
        var obs = new ChimeraObservatoryEngine(ChimeraObservatoryEngine.DefaultTestSeed, anchorX: 16, anchorZ: 16, initialBots: 6);
        obs.StepTicks(600);
        Assert.Equal(600UL, obs.CurrentTick);

        var elevs = obs.GetSurfaceElevations();
        var mats = obs.GetSurfaceMaterials();
        Assert.Equal(ChimeraObservatoryEngine.MapSize * ChimeraObservatoryEngine.MapSize, elevs.Length);
        Assert.Equal(elevs.Length, mats.Length);

        int nonAir = 0;
        int woodCells = 0;
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] != 0) nonAir++;
            if (mats[i] >= (ushort)MaterialId.WoodOak && mats[i] <= (ushort)MaterialId.WoodTowerCap) woodCells++;
        }
        Assert.True(nonAir > elevs.Length / 2, $"Topographic radar cache must be populated with real terrain materials ({nonAir}/{elevs.Length}).");
        Assert.True(woodCells > 0, "16-bit MaterialId cache must preserve seeded WoodOak..WoodTowerCap (400..406) without byte truncation.");

        // Inject flood and verify exact ushort LiquidWater (420) preservation in radar cache
        obs.InjectFlood(16, 16, radius: 3);
        var postFloodMats = obs.GetSurfaceMaterials();
        int waterCells = 0;
        for (int i = 0; i < postFloodMats.Length; i++)
        {
            if (postFloodMats[i] == (ushort)MaterialId.LiquidWater) waterCells++;
        }
        Assert.True(waterCells > 0, "16-bit MaterialId cache must preserve exact LiquidWater (420) after InjectFlood.");

        // Verify distinct archetype default patrol radii
        Assert.NotEqual(
            ChimeraObservatoryEngine.GetDefaultPatrolRadiusForArchetype(0),
            ChimeraObservatoryEngine.GetDefaultPatrolRadiusForArchetype(3));
    }
}
