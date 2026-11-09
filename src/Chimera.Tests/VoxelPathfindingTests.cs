using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class VoxelPathfindingTests
{
    private sealed class TestVoxelVolume : IVoxelVolume
    {
        private readonly HashSet<(int x, int y, int z)> _solids = new();
        private readonly HashSet<(int x, int y, int z)> _fluids = new();

        public void SetSolid(int x, int y, int z)
        {
            _fluids.Remove((x, y, z));
            _solids.Add((x, y, z));
        }

        public void SetAir(int x, int y, int z)
        {
            _solids.Remove((x, y, z));
            _fluids.Remove((x, y, z));
        }

        public void SetFluid(int x, int y, int z)
        {
            _solids.Remove((x, y, z));
            _fluids.Add((x, y, z));
        }

        public void AddFloor(int minX, int maxX, int minZ, int maxZ, int y)
        {
            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    _fluids.Remove((x, y, z));
                    _solids.Add((x, y, z));
                }
            }
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            if (_solids.Contains((x, y, z)))
            {
                return Voxel.CreateSolid(MaterialId.RockLimestone);
            }

            if (_fluids.Contains((x, y, z)))
            {
                return Voxel.CreateFluid(MaterialId.LiquidWater);
            }

            return Voxel.Air;
        }
    }

    [Fact]
    public void FlatStraightLinePathfinding_FindsDirectPath()
    {
        var world = new TestVoxelVolume();
        world.AddFloor(-2, 10, -2, 2, y: 0);

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, new Vector3(0, 0, 0), new Vector3(5, 0, 0));

        Assert.True(result.Success);
        Assert.Equal(6, result.WaypointCount);

        for (int i = 0; i < result.WaypointCount; i++)
        {
            Assert.Equal(new Vector3(i, 0, 0), result.Waypoints[i]);
        }
    }

    [Fact]
    public void SteppingUp1BlockStaircase_AscendsCorrectly()
    {
        var world = new TestVoxelVolume();

        // Staircase along +X: step at x=0 (y=0), x=1 (y=1), x=2 (y=2), x=3 (y=3)
        world.SetSolid(0, 0, 0);

        world.SetSolid(1, 0, 0);
        world.SetSolid(1, 1, 0);

        world.SetSolid(2, 0, 0);
        world.SetSolid(2, 1, 0);
        world.SetSolid(2, 2, 0);

        world.SetSolid(3, 0, 0);
        world.SetSolid(3, 1, 0);
        world.SetSolid(3, 2, 0);
        world.SetSolid(3, 3, 0);

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, 0, 0, 0, 3, 3, 0);

        Assert.True(result.Success);
        Assert.Equal(4, result.WaypointCount);
        Assert.Equal(new Vector3(0, 0, 0), result.Waypoints[0]);
        Assert.Equal(new Vector3(1, 1, 0), result.Waypoints[1]);
        Assert.Equal(new Vector3(2, 2, 0), result.Waypoints[2]);
        Assert.Equal(new Vector3(3, 3, 0), result.Waypoints[3]);
    }

    [Fact]
    public void DroppingDown2BlockLedge_DescendsCorrectly()
    {
        var world = new TestVoxelVolume();

        // Upper platform at x=0 (y=2)
        world.SetSolid(0, 0, 0);
        world.SetSolid(0, 1, 0);
        world.SetSolid(0, 2, 0);

        // Lower floor at x=1 and x=2 (y=0). Drop from x=0 (y=2) to x=1 (y=0) is 2 blocks.
        world.SetSolid(1, 0, 0);
        world.SetSolid(2, 0, 0);

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, 0, 2, 0, 2, 0, 0);

        Assert.True(result.Success);
        Assert.Equal(3, result.WaypointCount);
        Assert.Equal(new Vector3(0, 2, 0), result.Waypoints[0]);
        Assert.Equal(new Vector3(1, 0, 0), result.Waypoints[1]); // dropped 2 blocks
        Assert.Equal(new Vector3(2, 0, 0), result.Waypoints[2]);
    }

    [Fact]
    public void RoutingAround2BlockTallWallObstacle_BypassesObstacle()
    {
        var world = new TestVoxelVolume();
        world.AddFloor(-2, 6, -4, 4, y: 0);

        // 2-block tall wall at x=2 for z in [-2..2]
        for (int z = -2; z <= 2; z++)
        {
            world.SetSolid(2, 1, z);
            world.SetSolid(2, 2, z);
        }

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, 0, 0, 0, 4, 0, 0);

        Assert.True(result.Success);
        Assert.True(result.WaypointCount > 4);
        Assert.Equal(new Vector3(0, 0, 0), result.Waypoints[0]);
        Assert.Equal(new Vector3(4, 0, 0), result.Waypoints[^1]);

        // None of the waypoints should touch the wall cells at x=2, z in [-2..2]
        for (int i = 0; i < result.WaypointCount; i++)
        {
            Vector3 wp = result.Waypoints[i];
            if ((int)wp.X == 2)
            {
                Assert.True((int)wp.Z < -2 || (int)wp.Z > 2, $"Waypoint at ({wp.X}, {wp.Y}, {wp.Z}) hits wall");
            }
        }
    }

    [Fact]
    public void UnreachableTarget_FailsGracefullyWithinStepBudget()
    {
        var world = new TestVoxelVolume();
        world.AddFloor(-2, 10, -2, 2, y: 0);

        // Fully encase target at (5, 0, 0) with a 3-block high wall
        for (int y = 1; y <= 3; y++)
        {
            world.SetSolid(4, y, 0);
            world.SetSolid(6, y, 0);
            world.SetSolid(5, y, -1);
            world.SetSolid(5, y, 1);
        }

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, 0, 0, 0, 5, 0, 0, maxSteps: 64);

        Assert.False(result.Success);
        Assert.Equal(0, result.WaypointCount);
        Assert.True(result.Waypoints.IsEmpty);

        // Also test budget cutoff on an open floor when maxSteps is too small
        var budgetResult = pathfinder.FindPath(world, 0, 0, 0, 8, 0, 0, maxSteps: 3);
        Assert.False(budgetResult.Success);
        Assert.Equal(0, budgetResult.WaypointCount);
    }

    [Fact]
    public void Determinism_IdenticalSearchesYieldIdenticalWaypoints()
    {
        var world = new TestVoxelVolume();
        world.AddFloor(-4, 10, -4, 4, y: 0);

        // Add some random-ish pillars
        world.SetSolid(2, 1, 0);
        world.SetSolid(2, 2, 0);
        world.SetSolid(3, 1, 1);
        world.SetSolid(3, 2, 1);
        world.SetSolid(1, 1, -1);
        world.SetSolid(1, 2, -1);

        var pathfinder = new VoxelPathfinder();
        var result1 = pathfinder.FindPath(world, 0, 0, 0, 5, 0, 0);
        var result2 = pathfinder.FindPath(world, 0, 0, 0, 5, 0, 0);

        Assert.True(result1.Success);
        Assert.True(result2.Success);
        Assert.Equal(result1.WaypointCount, result2.WaypointCount);

        for (int i = 0; i < result1.WaypointCount; i++)
        {
            Assert.Equal(result1.Waypoints[i], result2.Waypoints[i]);
        }
    }

    [Fact]
    public void StepDown3Blocks_Succeeds_StepDown4Blocks_Fails()
    {
        var world = new TestVoxelVolume();

        // 3-block drop from platform at y=3 to floor at y=0
        for (int y = 0; y <= 3; y++) world.SetSolid(0, y, 0);
        world.SetSolid(1, 0, 0);

        var pathfinder = new VoxelPathfinder();
        var drop3Result = pathfinder.FindPath(world, 0, 3, 0, 1, 0, 0);
        Assert.True(drop3Result.Success);
        Assert.Equal(2, drop3Result.WaypointCount);
        Assert.Equal(new Vector3(0, 3, 0), drop3Result.Waypoints[0]);
        Assert.Equal(new Vector3(1, 0, 0), drop3Result.Waypoints[1]);

        // 4-block drop from platform at y=4 to floor at y=0
        var world4 = new TestVoxelVolume();
        for (int y = 0; y <= 4; y++) world4.SetSolid(0, y, 0);
        world4.SetSolid(1, 0, 0);

        var drop4Result = pathfinder.FindPath(world4, 0, 4, 0, 1, 0, 0);
        Assert.False(drop4Result.Success);
    }

    [Fact]
    public void LowCeilingObstacle_BlocksHorizontalWalk()
    {
        var world = new TestVoxelVolume();
        world.AddFloor(-2, 5, -1, 1, y: 0);

        // Low ceiling at x=1, blocking agent's head at y=2
        world.SetSolid(1, 2, 0);

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, 0, 0, 0, 2, 0, 0);

        // Path cannot go straight through (1, 0, 0)
        Assert.True(result.Success);
        for (int i = 0; i < result.WaypointCount; i++)
        {
            Vector3 wp = result.Waypoints[i];
            Assert.False((int)wp.X == 1 && (int)wp.Z == 0, "Agent walked through low ceiling cell!");
        }
    }

    [Fact]
    public void InvalidStartOrTarget_FailsImmediately()
    {
        var world = new TestVoxelVolume();
        world.AddFloor(-2, 5, -1, 1, y: 0);

        var pathfinder = new VoxelPathfinder();

        // Start is floating in air (y=3 has no solid foot)
        var res1 = pathfinder.FindPath(world, 0, 3, 0, 2, 0, 0);
        Assert.False(res1.Success);

        // Target has no solid foot
        var res2 = pathfinder.FindPath(world, 0, 0, 0, 2, 3, 0);
        Assert.False(res2.Success);

        // Start is inside solid block
        world.SetSolid(0, 1, 0); // head is now blocked
        var res3 = pathfinder.FindPath(world, 0, 0, 0, 2, 0, 0);
        Assert.False(res3.Success);
    }

    [Fact]
    public void ZeroSteadyStateAllocation_DuringPathfinding()
    {
        var world = new TestVoxelVolume();
        world.AddFloor(-5, 15, -5, 5, y: 0);

        var pathfinder = new VoxelPathfinder();

        // Warm up (JIT)
        _ = pathfinder.FindPath(world, 0, 0, 0, 5, 0, 0);

        long before = GC.GetAllocatedBytesForCurrentThread();

        PathResult lastResult = default;
        for (int i = 0; i < 50; i++)
        {
            lastResult = pathfinder.FindPath(world, 0, 0, 0, 5, 0, 0);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.True(lastResult.Success);
        Assert.Equal(6, lastResult.WaypointCount);
    }

    [Fact]
    public void StartEqualsTarget_ReturnsDirectSingleWaypointPath()
    {
        var world = new TestVoxelVolume();
        world.AddFloor(-2, 2, -2, 2, y: 0);

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, 0, 0, 0, 0, 0, 0);

        Assert.True(result.Success);
        Assert.Equal(1, result.WaypointCount);
        Assert.Equal(new Vector3(0, 0, 0), result.Waypoints[0]);
    }

    [Fact]
    public void NegativeVoxelCoordinates_FindsPathDeterministically()
    {
        var world = new TestVoxelVolume();
        world.AddFloor(-15, 5, -15, 5, y: 0);

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, -10, 0, -10, -5, 0, -10);

        Assert.True(result.Success);
        Assert.Equal(6, result.WaypointCount);
        Assert.Equal(new Vector3(-10, 0, -10), result.Waypoints[0]);
        Assert.Equal(new Vector3(-5, 0, -10), result.Waypoints[5]);
    }

    [Fact]
    public void StepUp_BlockedByLowCeilingAtAscentPoint_CannotStepUp()
    {
        var world = new TestVoxelVolume();
        // Lower level at y=0, raised level at (1, 1, 0)
        world.AddFloor(-2, 0, -1, 1, y: 0);
        world.AddFloor(1, 2, -1, 1, y: 1);

        // Solid ceiling across all z at x=0, y=3
        // This blocks physical head clearance during step-up ascent along the whole ridge
        for (int z = -1; z <= 1; z++)
        {
            world.SetSolid(0, 3, z);
        }

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, 0, 0, 0, 1, 1, 0);

        // Path cannot step up directly through y=3 ceiling
        Assert.False(result.Success);
    }

    [Fact]
    public void FindPath_AcrossWaterCanal_FindsValidSwimmingPath()
    {
        var world = new TestVoxelVolume();
        // Left solid bank at x <= 0 (y = 0)
        world.AddFloor(-2, 0, -2, 2, y: 0);

        // Water canal at x in [1, 3], fluid at y = 0
        for (int x = 1; x <= 3; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                world.SetFluid(x, 0, z);
            }
        }

        // Right solid bank at x >= 4 (y = 0)
        world.AddFloor(4, 6, -2, 2, y: 0);

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, 0, 0, 0, 4, 0, 0);

        Assert.True(result.Success, "Pathfinder must successfully route across traversable water canal.");
        Assert.Equal(5, result.WaypointCount);
        Assert.Equal(new Vector3(0, 0, 0), result.Waypoints[0]);
        Assert.Equal(new Vector3(1, 0, 0), result.Waypoints[1]);
        Assert.Equal(new Vector3(2, 0, 0), result.Waypoints[2]);
        Assert.Equal(new Vector3(3, 0, 0), result.Waypoints[3]);
        Assert.Equal(new Vector3(4, 0, 0), result.Waypoints[4]);
    }

    [Fact]
    public void FindPath_SunkenWaterCanal_StepsDownSwimsAndStepsUp()
    {
        var world = new TestVoxelVolume();
        // Left raised bank at x <= 0 (solid floor at y = 1)
        world.AddFloor(-2, 0, -2, 2, y: 1);

        // Sunken canal water at x in [1, 2], fluid surface at y = 0
        for (int x = 1; x <= 2; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                world.SetFluid(x, 0, z);
            }
        }

        // Right raised bank at x >= 3 (solid floor at y = 1)
        world.AddFloor(3, 5, -2, 2, y: 1);

        var pathfinder = new VoxelPathfinder();
        var result = pathfinder.FindPath(world, 0, 1, 0, 3, 1, 0);

        Assert.True(result.Success, "Pathfinder must step down into sunken canal, swim across, and step up onto bank.");
        Assert.Equal(4, result.WaypointCount);
        Assert.Equal(new Vector3(0, 1, 0), result.Waypoints[0]);
        Assert.Equal(new Vector3(1, 0, 0), result.Waypoints[1]);
        Assert.Equal(new Vector3(2, 0, 0), result.Waypoints[2]);
        Assert.Equal(new Vector3(3, 1, 0), result.Waypoints[3]);
    }
}
