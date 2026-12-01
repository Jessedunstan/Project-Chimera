namespace Chimera.Tests;

using System;
using System.Numerics;
using Chimera.Core.MathEngine;
using Chimera.Core.Simulation;
using Xunit;

public class LatentBotAntiCheatTests
{
    [Fact]
    public void ContinuousLocomotion_AdvancesPhaseAndPosition_WithoutCrashing()
    {
        var bot = new LatentBotHarness(Vector3.Zero, mass: 80.0f, strideFrequency: 2.5f);

        for (ulong tick = 1; tick <= 600; tick++) // 10 seconds of 60Hz
        {
            bot.StepMicroTick(tick);
        }

        Assert.True(bot.State.TickCount == 600, "Tick count must equal 600.");
        Assert.True(bot.State.CumulativeEntropy > 1.0f, "Bot must generate positive spatial entropy.");
        Assert.True(bot.VerifyActiveWorkEntropy(out string reason), $"Active work validation failed: {reason}");
    }

    [Fact]
    public void AntiSandbaggingGate_CatchesStationaryBot_FailsAudit()
    {
        var bot = new LatentBotHarness(Vector3.Zero, mass: 1000.0f, strideFrequency: 0.0f); // Massive zero stride -> stationary

        for (ulong tick = 1; tick <= 400; tick++)
        {
            bot.StepMicroTick(tick);
        }

        bool passed = bot.VerifyActiveWorkEntropy(out string failureReason);
        Assert.False(passed, "Stationary bot must be caught by Anti-Sandbagging audit.");
        Assert.Contains("Sandbagging Detected", failureReason);
    }

    [Fact]
    public void ContinuousSliders_ClampAndModulatePhysicsCorrectly()
    {
        var bot = new LatentBotHarness(Vector3.Zero);

        bot.SetSliderValue(SliderId.LocomotionStrideFrequency, 4.0f);
        Assert.Equal(4.0f, bot.GetSliderValue(SliderId.LocomotionStrideFrequency));

        bot.SetSliderValue(SliderId.LocomotionGroundContactYield, 0.5f);
        Assert.Equal(0.5f, bot.GetSliderValue(SliderId.LocomotionGroundContactYield));

        bot.StepMicroTick(1);
        Assert.True(bot.State.Position != Vector3.Zero, "Modulated physics must apply displacement.");
    }

    [Fact]
    public void RealTestSeedTerrain_AabbBoundLatentBot_TraversesWithZeroSteadyStateGc()
    {
        const ulong testSeed = 0x03249654F4F44954UL;
        var stratigraphy = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(testSeed);
        var world = new Chimera.Core.Voxels.VoxelWorld();
        world.GenerateRegion(stratigraphy, new Chimera.Core.Voxels.ChunkCoord(-2, 2, -2), new Chimera.Core.Voxels.ChunkCoord(2, 6, 3));

        int groundY = stratigraphy.GetSurfaceElevation(4, 4);
        var startPos = new Vector3(4.5f, groundY + 1.05f, 4.5f);
        var bot = new LatentBotHarness(startPos, mass: 75.0f, strideFrequency: 2.6f);

        // Warm-up 60 ticks
        for (ulong t = 1; t <= 60; t++)
        {
            bot.StepMicroTick(t, world);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 61; t <= 360; t++)
        {
            bot.StepMicroTick(t, world);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, gcAfter - gcBefore);
        Assert.True(bot.VerifyActiveWorkEntropy(out string reason), $"Real terrain entropy audit failed: {reason}");
        Assert.True(float.IsFinite(bot.State.Position.X) && float.IsFinite(bot.State.Position.Y) && float.IsFinite(bot.State.Position.Z));
        Assert.True(bot.State.Position.Y > 10.0f, $"Bot fell through TEST SEED terrain: Y={bot.State.Position.Y}");
    }
}
