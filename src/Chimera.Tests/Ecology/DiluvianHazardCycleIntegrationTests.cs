using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Hazards;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

/// <summary>
/// Runtime behavioral and zero-allocation tests for Milestone M1:
/// DiluvianRainHazardEngine 60Hz synchronization, EnvironmentalRenderState projection,
/// and full hazard cycle completion back to Clear (unlocking dens and releasing creatures).
/// </summary>
public sealed class DiluvianHazardCycleIntegrationTests
{
    private static readonly StormWaterSettings DefaultStorm = StormWaterSettings.FromBank(new ContinuousParameterBank());

    [Fact]
    public void DiluvianRainHazardEngine_SyncFromHazardCycle_AdvancesDeterministicallyAndReturnsToClear()
    {
        var cycle = new EnvironmentalHazardCycle(400);
        var engine = new DiluvianRainHazardEngine();

        var world = new VoxelWorld();
        world.SetVoxel(0, 10, 0, Voxel.CreateSolid(MaterialId.RockGranite));

        bool sawPrecycle = false;
        bool sawAccumulation = false;
        bool sawDownpour = false;
        bool sawNaturalClearEnd = false;

        float maxPrecycleTremor = 0.0f;
        float maxCrushExposed = 0.0f;
        float crushUnderRoof = -1.0f;

        ulong microTick = 0;
        for (int sec = 1; sec <= 1200; sec++)
        {
            var before = cycle.CurrentPhase;
            cycle.StepWeatherTick((ulong)sec, cloudWater01: 0.5f, in DefaultStorm);

            for (int f = 0; f < 60; f++)
            {
                microTick++;
                engine.SyncFromHazardCycle(cycle, microTick);
                var env = CreatureRenderProjector.ProjectEnvironment(cycle, null, 0, 0, engine);

                if (cycle.CurrentPhase == RainHazardPhase.PrecycleTremor)
                {
                    sawPrecycle = true;
                    maxPrecycleTremor = MathF.Max(maxPrecycleTremor, env.TremorIntensity);
                    Assert.True(engine.TremorIntensity > 0.0f);
                    Assert.False(engine.SheltersLocked);
                }
                else if (cycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
                {
                    sawAccumulation = true;
                    Assert.True(engine.RainIntensity > 0.0f);
                    Assert.True(env.RainIntensity >= 0.45f);
                }
                else if (cycle.CurrentPhase == RainHazardPhase.LethalDownpour)
                {
                    sawDownpour = true;
                    Assert.True(engine.SheltersLocked);
                    Assert.True(env.LethalCrushingRainActive);
                    maxCrushExposed = MathF.Max(maxCrushExposed, engine.CalculateHydraulicCrushForce(new Vector3(50.5f, 1.0f, 50.5f), world));
                    crushUnderRoof = engine.CalculateHydraulicCrushForce(new Vector3(0.5f, 1.0f, 0.5f), world);
                }
                else if (before == RainHazardPhase.LethalDownpour && cycle.CurrentPhase == RainHazardPhase.Clear)
                {
                    sawNaturalClearEnd = true;
                    Assert.Equal(0.0f, engine.TremorIntensity);
                    Assert.Equal(0.0f, engine.RainIntensity);
                    Assert.Equal(0.0f, env.TremorIntensity);
                    Assert.False(engine.SheltersLocked);
                    Assert.False(env.LethalCrushingRainActive);
                    Assert.Equal(DiluvianRainHazardEngine.BaselineBarometricKpa, engine.BarometricPressureKpa);
                }
            }

            if (sawNaturalClearEnd) break;
        }

        Assert.True(sawPrecycle, "Hazard cycle should enter PrecycleTremor in normal play.");
        Assert.True(sawAccumulation, "Hazard cycle should enter WaterAccumulation in normal play.");
        Assert.True(sawDownpour, "Hazard cycle should enter LethalDownpour in normal play.");
        Assert.True(sawNaturalClearEnd, "Hazard cycle should naturally end back to Clear when storm water drains.");
        Assert.True(maxPrecycleTremor > 0.1f, $"Expected precycle tremor > 0.1, got {maxPrecycleTremor}");
        Assert.True(maxCrushExposed >= 15000.0f, $"Expected exposed crush >= 15000 N, got {maxCrushExposed}");
        Assert.Equal(0.0f, crushUnderRoof);
    }

    [Fact]
    public void DiluvianRainHazardEngine_SyncAndProjection_AllocateZeroBytesInSteadyState()
    {
        var cycle = new EnvironmentalHazardCycle(400);
        var engine = new DiluvianRainHazardEngine();
        for (int s = 1; s <= 435; s++)
        {
            cycle.StepWeatherTick((ulong)s, 0.5f, in DefaultStorm);
        }

        // Warm-up
        for (ulong t = 1; t <= 32; t++)
        {
            engine.SyncFromHazardCycle(cycle, t);
            _ = CreatureRenderProjector.ProjectEnvironment(cycle, null, 0, 0, engine);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 33; t <= 1032; t++)
        {
            engine.SyncFromHazardCycle(cycle, t);
            _ = CreatureRenderProjector.ProjectEnvironment(cycle, null, 0, 0, engine);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void FullHazardCycleEnd_UnlocksDens_AndReleasesShelteredCreatures()
    {
        var world = new VoxelWorld();
        for (int x = -4; x <= 20; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        var pathfinder = new VoxelPathfinder();
        var cycle = new EnvironmentalHazardCycle(400);
        var diluvian = new DiluvianRainHazardEngine();
        var controller = new ShelterEvacuationController();
        var denPos = new Vector3(12.5f, 1.0f, 0.5f);
        var shelterDen = new ShelterDen("DEN_SURFACE_ALPHA", "ROOM_SURFACE", denPos, maxCapacity: 4);
        controller.RegisterDen(shelterDen);

        var realizer = new EcologyRealizer();
        var agents = new CreatureAgent[1];
        agents[0] = new CreatureAgent
        {
            EntityId = 201,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new Vector3(10.5f, 1.0f, 0.5f),
            IsAlive = true
        };
        var states = new RealizedBehaviorState[1];

        bool enteredShelterDuringHazard = false;
        bool denLockedInDownpour = false;
        bool hazardReturnedToClear = false;

        ulong microTick = 0;
        for (int sec = 1; sec <= 1200; sec++)
        {
            var prev = cycle.CurrentPhase;
            cycle.StepWeatherTick((ulong)sec, cloudWater01: 0.5f, in DefaultStorm);

            for (int f = 0; f < 60; f++)
            {
                microTick++;
                diluvian.SyncFromHazardCycle(cycle, microTick);
                realizer.StepMicroTick(agents, cycle, controller, states, microTick, world, pathfinder);

                if (controller.IsCreatureInShelter(201UL)) enteredShelterDuringHazard = true;
                if (shelterDen.IsSealed) denLockedInDownpour = true;
            }

            if (prev == RainHazardPhase.LethalDownpour && cycle.CurrentPhase == RainHazardPhase.Clear)
            {
                hazardReturnedToClear = true;
                cycle.StepWeatherTick((ulong)(sec + 1), cloudWater01: 0.5f, in DefaultStorm);
                microTick++;
                diluvian.SyncFromHazardCycle(cycle, microTick);
                realizer.StepMicroTick(agents, cycle, controller, states, microTick, world, pathfinder);
                break;
            }
        }

        Assert.True(enteredShelterDuringHazard, "Creature should shelter inside the den during the hazard.");
        Assert.True(denLockedInDownpour, "Shelter den should seal during LethalDownpour.");
        Assert.True(hazardReturnedToClear, "Hazard cycle should naturally end back to Clear.");

        // After natural Clear return: dens must unlock and sheltered creatures must exit.
        Assert.False(shelterDen.IsSealed, "Shelter den must unlock when the hazard ends back to Clear.");
        Assert.False(controller.IsCreatureInShelter(201UL), "Sheltered creature must exit the den when Clear resumes.");
        Assert.True(agents[0].IsAlive, "Sheltered creature must survive the downpour.");
        Assert.NotEqual(RealizedBehaviorState.InShelter, states[0]);
        Assert.NotEqual(RealizedBehaviorState.ShelterSeeking, states[0]);
        Assert.Equal(0.0f, diluvian.TremorIntensity);
    }
}
