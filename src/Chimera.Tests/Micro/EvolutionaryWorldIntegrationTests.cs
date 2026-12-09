using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class EvolutionaryWorldIntegrationTests
{
    [Fact]
    public void EvolutionaryRobot_BlockedByHighGraniteWall_AndClimbsSingleStepViaJumpAssist()
    {
        var world = new VoxelWorld();
        for (int x = 0; x <= 14; x++)
        {
            for (int z = 0; z <= 6; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));
            }
        }
        // Tall 4-block wall at x = 8 (blocks traversal completely - no tunneling)
        for (int y = 1; y <= 4; y++)
        {
            for (int z = 0; z <= 6; z++)
            {
                world.SetVoxel(8, y, z, new Voxel(MaterialId.RockGranite));
            }
        }

        var walledRobot = EvolutionaryRobotState.Create(1, new Vector3(2.5f, 1.0f, 3.5f));
        var goal = new Vector3(12.5f, 1.0f, 3.5f);
        for (ulong t = 1; t <= 180; t++)
        {
            walledRobot.StepWorldSimulation(world, goal, t);
        }
        Assert.Equal(0, walledRobot.ReachedGoal);
        Assert.True(walledRobot.JumpCount > 0, "Blocked robot should trigger jump-assist on solid wall contact.");
        Assert.True(walledRobot.Position.X <= 8.0f - walledRobot.Body.HalfExtents.X + 0.05f,
            $"Robot tunneled through 4m wall! X={walledRobot.Position.X}");

        // Now place a 1-voxel step + elevated terrace at x >= 6..14, y = 1
        var stepWorld = new VoxelWorld();
        for (int x = 0; x <= 14; x++)
        {
            for (int z = 0; z <= 6; z++)
            {
                stepWorld.SetVoxel(x, 0, z, new Voxel(MaterialId.RockLimestone));
                if (x >= 6) stepWorld.SetVoxel(x, 1, z, new Voxel(MaterialId.RockLimestone));
            }
        }

        var engine = new EvolutionaryLevelTesterEngine(capacity: 4);
        engine.InitializeWorldPopulation(2, new Vector3(2.5f, 1.0f, 3.5f), stepWorld);
        var highGoal = new Vector3(11.5f, 2.0f, 3.5f);

        for (ulong t = 1; t <= 400; t++)
        {
            engine.StepWorldSimulation(stepWorld, highGoal, t);
            if (engine.ReachedCount > 0) break;
        }
        Assert.True(engine.ReachedCount > 0, "Robot should climb 1-voxel step via AabbVoxelCollider and reach elevated goal.");
        Assert.True(engine.Robots[0].Position.Y >= 1.99f, $"Expected elevated goal terrace Y>=2.0, got {engine.Robots[0].Position.Y}");
    }

    [Fact]
    public void EvolutionaryRobot_SamplesRealMagmaAndRoughTerrain_AndRecoversFromTimeoutExtinction()
    {
        var world = new VoxelWorld();
        for (int x = 0; x <= 10; x++)
        {
            for (int z = 0; z <= 10; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.SoilSilt));
            }
        }
        // Superheated magma cell at robot location (3, 1, 3)
        world.SetVoxel(3, 1, 3, new Voxel(MaterialId.LiquidMagma, temperatureK: 1400, flags: VoxelFlags.Fluid, fluidVolume: 7));

        var robot = EvolutionaryRobotState.Create(1, new Vector3(3.5f, 1.01f, 3.5f));
        robot.StepWorldSimulation(world, new Vector3(9.5f, 1.01f, 9.5f), 1);
        Assert.True(robot.AccumulatedDiscomfort > 0.0f);

        // Verify extinction recovery advances generation when all robots expire without reaching goal
        var engine = new EvolutionaryLevelTesterEngine(capacity: 4);
        engine.InitializePopulation(2, new Vector3(2.5f, 1.01f, 2.5f));
        for (int t = 1; t <= 7300; t++)
        {
            engine.StepSimulation(new Vector3(500.0f, 1.01f, 500.0f), 0.5f, 0.2f);
        }
        Assert.Equal(0, engine.ActiveAliveCount);
        Assert.True(engine.TryAdvanceOrRecoverGeneration(new Vector3(2.5f, 1.01f, 2.5f), 999UL));
        Assert.Equal(1u, engine.CurrentGeneration);
    }

    [Fact]
    public void EvolutionaryLevelTester_WorldPhysicsAndProjection_ZeroSteadyStateGcAllocations()
    {
        var world = new VoxelWorld();
        for (int x = 0; x <= 20; x++)
        {
            for (int z = 0; z <= 10; z++)
            {
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));
            }
        }

        var engine = new EvolutionaryLevelTesterEngine(capacity: 8);
        var spawn = new Vector3(2.5f, 1.01f, 5.5f);
        var goal = new Vector3(18.5f, 1.01f, 5.5f);
        engine.InitializeWorldPopulation(8, spawn, world);
        var renderBuf = new PawnRenderState[16];

        // Warmup
        for (ulong t = 0; t < 15; t++)
        {
            engine.StepWorldSimulation(world, goal, t);
            CreatureRenderProjector.ProjectEvolutionaryRobots(engine.Robots, renderBuf, 0, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 15; t < 255; t++)
        {
            engine.StepWorldSimulation(world, goal, t);
            engine.TryAdvanceOrRecoverGeneration(spawn, t, world);
            CreatureRenderProjector.ProjectEvolutionaryRobots(engine.Robots, renderBuf, 0, out _);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
