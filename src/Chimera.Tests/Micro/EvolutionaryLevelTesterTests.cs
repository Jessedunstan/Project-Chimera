using System.Numerics;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Psychology;
using Xunit;

namespace Chimera.Tests.Micro;

public class EvolutionaryLevelTesterTests
{
    [Fact]
    public void EvolutionaryRobotState_NavigatesTowardGoalAndClaimsCarrot()
    {
        var spawn = new Vector3(0, 0, 0);
        var goal = new Vector3(10, 0, 0);
        var robot = EvolutionaryRobotState.Create(1, spawn);

        // Run 200 ticks at 60Hz
        for (int i = 0; i < 200; i++)
        {
            robot.StepSimulation(goal, terrainRoughness: 0.1f, ambientHazard: 0.0f, deltaSeconds: 1f / 60f);
            if (robot.ReachedGoal == 1) break;
        }

        Assert.Equal((byte)1, robot.ReachedGoal);
        Assert.InRange(robot.OffspringEarned, 1u, 5u);
        Assert.Equal(1.0f, robot.SomaticState.FlowVsFriction);
        Assert.Equal(1.0f, robot.SomaticState.SafetyVsLethality);
    }

    [Fact]
    public void EvolutionaryLevelTesterEngine_EvolvesGenerationsViaDecayingCarrot()
    {
        var engine = new EvolutionaryLevelTesterEngine(capacity: 32);
        var spawn = new Vector3(0, 0, 0);
        var goal = new Vector3(5, 0, 0);

        engine.InitializePopulation(count: 4, spawn);
        Assert.Equal(4, engine.ActiveCount);
        Assert.Equal(0u, engine.CurrentGeneration);

        // Advance simulation until goal is reached
        for (int i = 0; i < 150; i++)
        {
            engine.StepSimulation(goal, terrainRoughness: 0.0f, ambientHazard: 0.0f, deltaSeconds: 1f / 60f);
        }

        bool advanced = engine.TryAdvanceGeneration(spawn, stepSeed: 9999UL);
        Assert.True(advanced);
        Assert.Equal(1u, engine.CurrentGeneration);
        Assert.True(engine.ActiveCount > 0);

        // Check offspring generation index
        var robots = engine.Robots;
        for (int i = 0; i < robots.Length; i++)
        {
            Assert.Equal(1u, robots[i].Genome.GenerationIndex);
        }
    }
}
