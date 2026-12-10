using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class AgentLandingDetectorTests
{
    [Fact]
    public void Landing_AfterAFall_IsANewHeight_EvenWhenTheLandingTickMovesLessThanTheTolerance()
    {
        // Take-off at 5.0, airborne ticks, then the landing tick snaps from 3.03 to 3.0 (only 0.03 m in that tick).
        var detector = new AgentLandingDetector();
        Assert.False(detector.StandsAtNewHeight(grounded: false, previousY: 5.0f, currentY: 4.9f));
        Assert.False(detector.StandsAtNewHeight(grounded: false, previousY: 4.9f, currentY: 3.03f));
        Assert.True(detector.StandsAtNewHeight(grounded: true, previousY: 3.03f, currentY: 3.0f));
    }

    [Fact]
    public void StepDown_WithAirborneTicks_IsOneNewHeight_AndFlatWalkIsNone()
    {
        var detector = new AgentLandingDetector();
        Assert.False(detector.StandsAtNewHeight(true, 5.0f, 5.0f));
        Assert.False(detector.StandsAtNewHeight(false, 5.0f, 4.95f));
        Assert.True(detector.StandsAtNewHeight(true, 4.95f, 4.0f));
        Assert.False(detector.StandsAtNewHeight(true, 4.0f, 4.0f));
    }

    [Theory]
    [InlineData(2, 3.6f)]
    [InlineData(3, 3.6f)]
    [InlineData(2, 4.0f)]
    [InlineData(3, 4.0f)]
    [InlineData(3, 4.3f)]
    public void Colonist_FallsIntoAPitDugUnderItsPath_LandsAndReachesTheGoalByANewPath(int depth, float digAtX)
    {
        // Ground of 4 layers (y 1..4, feet at 5). Mid-walk the cells under the next part of the path are removed:
        // x 5..6 become a pit of the given depth, then 1-block steps lead out of it, so the colonist can climb out.
        var world = new VoxelWorld();
        for (int x = -2; x <= 16; x++)
            for (int z = -2; z <= 6; z++)
                for (int y = 1; y <= 4; y++)
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
        var driver = new PawnJobDriver3D();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f), velocity = Vector3.Zero, goal = new(13.5f, 5.0f, 2.5f);
        float verticalVelocity = 0f;
        var landing = new AgentLandingDetector();
        Assert.True(driver.StartJob(PawnJobKind.SeekRecreation, goal, new VoxelPathfinder(), world, pawnPos, 1));

        bool dug = false, fell = false;
        for (ulong tick = 1; tick <= 3000 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            if (!dug && pawnPos.X > digAtX)
            {
                dug = true;
                for (int z = -2; z <= 6; z++)
                {
                    for (int y = 5 - depth; y <= 4; y++) { world.SetVoxel(5, y, z, Voxel.Air); world.SetVoxel(6, y, z, Voxel.Air); }
                    for (int step = 1; step < depth; step++) // stairs: x 7 is depth-1 deep, x 8 is depth-2 deep, ...
                        for (int y = 5 - depth + step; y <= 4; y++) world.SetVoxel(6 + step, y, z, Voxel.Air);
                }
            }
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            float prevY = pawnPos.Y;
            bool grounded = AgentGravityGrounding.Step(world, ref pawnPos, ref verticalVelocity);
            if (pawnPos.Y < 4.5f) fell = true;
            if (landing.StandsAtNewHeight(grounded, prevY, pawnPos.Y)) driver.Locomotion.CancelPath();
        }

        Assert.True(dug && fell, "The colonist must fall into the pit.");
        Assert.True(Vector3.Distance(pawnPos, goal) <= 1.25f, $"The colonist must reach the goal by a new path (at {pawnPos}, job {driver.CurrentJob}).");
    }
}
