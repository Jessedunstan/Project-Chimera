using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class SmoothSurfaceWalkingTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;
    private static readonly Vector3 HeroHalfExtents = new(0.3f, 0.9f, 0.3f);

    private static (VoxelWorld World, GeologicalStratigraphyGenerator Strat, int BaseX, int BaseZ) BuildNaturalRegion()
    {
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, TestSeed);
        int bx = (int)MathF.Floor(spawn.X);
        int bz = (int)MathF.Floor(spawn.Z);
        var world = new VoxelWorld();
        for (int z = bz - 8; z <= bz + 36; z++)
        {
            for (int x = bx - 8; x <= bx + 36; x++)
            {
                int surfY = strat.GetSurfaceElevation(x, z);
                for (int y = Math.Max(0, surfY - 4); y <= surfY; y++)
                {
                    world.SetVoxel(x, y, z, new Voxel(y == surfY ? MaterialId.SoilLoam : MaterialId.RockGranite, 255));
                }
            }
        }
        return (world, strat, bx, bz);
    }

    [Fact]
    public void ContinuousSurfaceWalking_GlidesSmoothlyOverNaturalHillWithoutOneMeterBobbing()
    {
        var (world, strat, bx, bz) = BuildNaturalRegion();

        float startX = bx + 6.5f;
        float startZ = bz + 6.5f;
        bool foundSlope = false;
        for (int z = bz + 2; z <= bz + 28 && !foundSlope; z += 2)
        {
            for (int x = bx + 2; x <= bx + 20 && !foundSlope; x += 2)
            {
                float h0 = strat.GetContinuousSurfaceElevation(x, z);
                float h1 = strat.GetContinuousSurfaceElevation(x + 6f, z);
                float diff = MathF.Abs(h1 - h0);
                // Ensure each 1m step along +X (up to 8m) is smoothly walkable (no >0.55m step)
                bool walkable = true;
                for (int s = 1; s <= 8; s++)
                {
                    if (MathF.Abs(strat.GetContinuousSurfaceElevation(x + s, z) - strat.GetContinuousSurfaceElevation(x + s - 1, z)) > 0.55f)
                    {
                        walkable = false;
                        break;
                    }
                }
                if (walkable && diff >= 1.2f && diff <= 4.5f)
                {
                    startX = x + 0.5f;
                    startZ = z + 0.5f;
                    foundSlope = true;
                }
            }
        }
        Assert.True(foundSlope, "Expected a natural sloping hill in TEST SEED 3249654f4f44954.");

        float startY = strat.GetContinuousSurfaceElevation(startX, startZ) + 0.001f;
        var body = new KinematicBodyState(new Vector3(startX, startY, startZ), HeroHalfExtents);
        body.Flags = KinematicCollisionFlags.Grounded;

        var input = new KinematicInput(new Vector2(1f, 0f), jump: false, moveSpeed: 4.5f);

        float maxVerticalDeltaPerTick = 0f;
        float minY = startY;
        float maxY = startY;
        float prevY = startY;

        for (int tick = 0; tick < 80; tick++)
        {
            AabbVoxelCollider.Step(world, ref body, in input, strat);
            float dy = MathF.Abs(body.Position.Y - prevY);
            if (dy > maxVerticalDeltaPerTick) maxVerticalDeltaPerTick = dy;
            if (body.Position.Y < minY) minY = body.Position.Y;
            if (body.Position.Y > maxY) maxY = body.Position.Y;
            prevY = body.Position.Y;
        }

        Assert.True(body.Position.X > startX + 4.0f, $"Hero should walk smoothly forward (X={body.Position.X:F2}, start={startX:F2}).");
        Assert.True(maxY - minY >= 0.8f, $"Hero should traverse meaningful elevation change (delta={maxY - minY:F2}m).");
        Assert.True(maxVerticalDeltaPerTick < 0.25f, $"Expected smooth continuous gliding without 1m stair-step snapping, got maxTickDy={maxVerticalDeltaPerTick:F3}m.");
        Assert.True(body.IsGrounded, "Hero should remain grounded throughout continuous hill traversal.");
    }

    [Fact]
    public void ContinuousSurfaceWalking_PreservesExactOneMeterAabbOnArchitecturalWalls()
    {
        var (world, strat, bx, bz) = BuildNaturalRegion();

        int baseX = bx + 6;
        int baseZ = bz + 6;
        int floorY = strat.GetSurfaceElevation(baseX, baseZ);

        int wallX = bx + 9;
        // Build a 3-voxel-tall architectural masonry wall at X = bx + 9 across Z = [bz+4..bz+8] grounded at each column's surface
        for (int z = bz + 4; z <= bz + 8; z++)
        {
            int wallFloorY = strat.GetSurfaceElevation(wallX, z);
            for (int dy = 1; dy <= 3; dy++)
            {
                var wallVoxel = new Voxel(MaterialId.RockGranite, 293, flags: VoxelFlags.Solid | VoxelFlags.Architectural);
                world.SetVoxel(wallX, wallFloorY + dy, z, wallVoxel);
            }
        }

        float startY = strat.GetContinuousSurfaceElevation(baseX + 0.5f, baseZ + 0.5f) + 0.001f;
        var body = new KinematicBodyState(new Vector3(baseX + 0.5f, startY, baseZ + 0.5f), HeroHalfExtents);
        body.Flags = KinematicCollisionFlags.Grounded;

        var input = new KinematicInput(new Vector2(1f, 0f), jump: false, moveSpeed: 5.0f);

        for (int tick = 0; tick < 90; tick++)
        {
            AabbVoxelCollider.Step(world, ref body, in input, strat);
        }

        Assert.True(body.Position.X <= wallX - 0.28f, $"Architectural wall at X={wallX} must block hero via exact AABB (got pos=({body.Position.X:F3},{body.Position.Y:F3},{body.Position.Z:F3}), wallFloorY={strat.GetSurfaceElevation(wallX, bz + 6)}, startY={startY:F3}, flags={body.Flags}).");
    }

    [Fact]
    public void ContinuousSurfaceWalking_ZeroSteadyStateGcAllocation()
    {
        var (world, strat, bx, bz) = BuildNaturalRegion();

        float startY = strat.GetContinuousSurfaceElevation(bx + 4.5f, bz + 8.5f) + 0.001f;
        var body = new KinematicBodyState(new Vector3(bx + 4.5f, startY, bz + 8.5f), HeroHalfExtents);
        body.Flags = KinematicCollisionFlags.Grounded;

        var input = new KinematicInput(new Vector2(1f, 0f), jump: false, moveSpeed: 4.0f);

        for (int i = 0; i < 10; i++)
            AabbVoxelCollider.Step(world, ref body, in input, strat);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
            AabbVoxelCollider.Step(world, ref body, in input, strat);
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, delta);
    }
}
