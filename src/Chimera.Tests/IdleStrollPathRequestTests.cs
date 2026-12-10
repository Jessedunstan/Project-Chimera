using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// An idle colonist asks for a stroll path, walks it, rests (slider ColonistIdleRestSeconds), and asks again.
/// Game proof run 3 showed a new path request on each tick: the colonist stood within reach of its stroll goal,
/// so each new stroll job ended at once and MainWorld started the next one.
/// </summary>
public class IdleStrollPathRequestTests
{
    private const ulong Ticks = 600; // 10 s of simulation

    private static VoxelWorld FlatWorld()
    {
        var world = new VoxelWorld();
        for (int x = -4; x <= 16; x++)
            for (int z = -4; z <= 16; z++)
                world.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockGranite));
        return world;
    }

    private static ulong RestTicksFromSlider() =>
        (ulong)(new ContinuousParameterBank().GetSliderValue(SliderId.ColonistIdleRestSeconds) * SimulationConstants.MicroTicksPerSecond);

    /// <summary>The MainWorld idle loop: a new stroll job when the colonist is Idle with no path.</summary>
    private static long CountPathRequests(VoxelWorld world, Vector3 pawnPos, Vector3 strollGoal)
    {
        var driver = new PawnJobDriver3D { IdleRestTicks = RestTicksFromSlider() };
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Vector3 velocity = Vector3.Zero;
        long requests = 0;
        long seen = 0;
        for (ulong tick = 1; tick <= Ticks; tick++)
        {
            if (driver.CurrentJob == PawnJobKind.Idle && !driver.Locomotion.HasActivePath)
                driver.StartJob(PawnJobKind.Idle, strollGoal, pathfinder, world, pawnPos, tick);
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            for (; seen < driver.TraceCount; seen++)
            {
                var kind = driver.GetTraceEntry(seen).Kind;
                if (kind is JobTraceKind.PathFound or JobTraceKind.PathFailed) requests++;
            }
        }
        return requests;
    }

    [Fact]
    public void IdleColonist_NearItsStrollGoal_AsksForAPathOncePerRest_NotEachTick()
    {
        // The game case: the colonist stands 1.2 m from its stroll goal (within reach).
        long requests = CountPathRequests(FlatWorld(), new Vector3(2.3f, 5.0f, 2.5f), new Vector3(3.5f, 5.0f, 2.5f));
        long bound = (long)(Ticks / RestTicksFromSlider()) + 2;
        Assert.True(requests <= bound, $"{requests} path requests in {Ticks} ticks (bound {bound}).");
    }

    [Fact]
    public void IdleColonist_WithAnUnreachableStrollGoal_BacksOff_NotEachTick()
    {
        var world = FlatWorld();
        for (int y = 5; y <= 7; y++) world.SetVoxel(10, y, 10, Voxel.CreateSolid(MaterialId.RockGranite)); // goal cell is solid rock
        long requests = CountPathRequests(world, new Vector3(2.5f, 5.0f, 2.5f), new Vector3(10.5f, 6.0f, 10.5f));
        long bound = (long)(Ticks / RestTicksFromSlider()) + 2;
        Assert.True(requests <= bound, $"{requests} failed path requests in {Ticks} ticks (bound {bound}).");
    }

    [Fact]
    public void IdleColonist_WalksItsStrollPath_ToTheGoal()
    {
        var world = FlatWorld();
        var driver = new PawnJobDriver3D { IdleRestTicks = RestTicksFromSlider() };
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Vector3 pawnPos = new(1.5f, 5.0f, 1.5f), velocity = Vector3.Zero, goal = new(9.5f, 5.0f, 1.5f);
        Assert.True(driver.StartJob(PawnJobKind.Idle, goal, new VoxelPathfinder(), world, pawnPos, 1));
        for (ulong tick = 1; tick <= Ticks && driver.Locomotion.HasActivePath; tick++)
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
        Assert.True(Vector3.Distance(pawnPos, goal) <= 1.25f, $"The colonist must walk to the stroll goal (at {pawnPos}).");
    }
}
