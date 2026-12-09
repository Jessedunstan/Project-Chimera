using System;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class SmoothContinuousSurfaceWalkingTests
{
    private static readonly Vector3 HeroHalfExtents = new(0.3f, 0.9f, 0.3f);

    private static (VoxelWorld World, GeologicalStratigraphyGenerator Strat) BuildNaturalPatch(ulong seed = 0x03249654F4F44954UL)
    {
        var strat = new GeologicalStratigraphyGenerator(seed);
        var world = new VoxelWorld();
        for (int z = -8; z <= 24; z++)
        {
            for (int x = -8; x <= 24; x++)
            {
                int surfY = strat.GetSurfaceElevation(x, z);
                for (int y = Math.Max(0, surfY - 3); y <= surfY; y++)
                {
                    world.SetVoxel(x, y, z, new Voxel(y == surfY ? MaterialId.SoilLoam : MaterialId.RockGranite, 255));
                }
            }
        }
        return (world, strat);
    }

    [Fact]
    public void IntactNaturalTerrain_GlidesSmoothlyAlongContinuousStratigraphy_Without1mSnapJitter()
    {
        var (world, strat) = BuildNaturalPatch();
        float startX = 4.5f;
        float startZ = 4.5f;
        float startY = strat.GetContinuousSurfaceElevation(startX, startZ) + 0.001f;

        var body = new KinematicBodyState(new Vector3(startX, startY, startZ), HeroHalfExtents);
        body.Flags = KinematicCollisionFlags.Grounded;

        var input = new KinematicInput(new Vector2(1.0f, 0.25f), jump: false);
        float maxSingleTickDeltaY = 0f;
        float prevY = body.Position.Y;

        for (int t = 0; t < 120; t++)
        {
            AabbVoxelCollider.Step(world, ref body, in input, strat);
            float dy = MathF.Abs(body.Position.Y - prevY);
            if (dy > maxSingleTickDeltaY) maxSingleTickDeltaY = dy;
            prevY = body.Position.Y;
        }

        Assert.True(body.Position.X > startX + 3.0f, "Hero must walk smoothly forward across natural terrain.");
        Assert.True(body.IsGrounded, "Hero must remain grounded while gliding across walkable continuous terrain.");
        Assert.True(maxSingleTickDeltaY < 0.65f, $"Continuous surface walking must avoid 1.0m stair-step snapping (max dY={maxSingleTickDeltaY:F3}m).");
    }

    [Fact]
    public void ArchitecturalWall_BlocksHorizontalMovement_EvenWithStratigraphyEnabled()
    {
        var (world, strat) = BuildNaturalPatch();
        int wallX = 7;
        int wallZ = 4;
        int surfY = strat.GetSurfaceElevation(wallX, wallZ);

        // Build a 3-block tall architectural granite wall blocking +X movement
        for (int z = 2; z <= 6; z++)
            for (int dy = 1; dy <= 3; dy++)
                world.SetVoxel(wallX, surfY + dy, z, new Voxel(MaterialId.RockGranite, 293, flags: VoxelFlags.Solid | VoxelFlags.Architectural));

        float startY = strat.GetContinuousSurfaceElevation(5.5f, 4.5f) + 0.001f;
        var body = new KinematicBodyState(new Vector3(5.5f, startY, 4.5f), HeroHalfExtents);
        body.Flags = KinematicCollisionFlags.Grounded;

        var input = new KinematicInput(new Vector2(1.0f, 0.0f), jump: false);
        for (int t = 0; t < 90; t++)
        {
            AabbVoxelCollider.Step(world, ref body, in input, strat);
        }

        Assert.True(body.Position.X < wallX - 0.1f, $"Architectural wall at X={wallX} must block hero (got X={body.Position.X:F2}).");
    }

    [Fact]
    public void SmoothSurfaceWalking_600Ticks_ZeroSteadyStateGcAllocationsAndSubFrameBudget()
    {
        var (world, strat) = BuildNaturalPatch();
        float startY = strat.GetContinuousSurfaceElevation(2.5f, 2.5f) + 0.001f;
        var body = new KinematicBodyState(new Vector3(2.5f, startY, 2.5f), HeroHalfExtents);
        body.Flags = KinematicCollisionFlags.Grounded;
        var input = new KinematicInput(new Vector2(0.5f, 0.5f), jump: false);

        for (int t = 0; t < 30; t++)
            AabbVoxelCollider.Step(world, ref body, in input, strat);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        for (int t = 0; t < 600; t++)
        {
            var dirInput = new KinematicInput(new Vector2(((t / 60) % 2 == 0) ? 0.6f : -0.6f, 0.1f), jump: false);
            AabbVoxelCollider.Step(world, ref body, in dirInput, strat);
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        double avgMsPerTick = ((tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency) / 600.0;
        Assert.True(avgMsPerTick < 0.25, $"Smooth surface walking must stay under 0.25ms/tick (got {avgMsPerTick:F4}ms).");
    }
}
