namespace Chimera.Tests;

using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Contracts;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

/// <summary>
/// Proves Invariant 3 (Zero steady-state heap allocations in inner simulation loops).
/// Uses GC.GetAllocatedBytesForCurrentThread() across warm-up and steady-state tick executions.
/// </summary>
public class AllocationInvariantTests
{
    private sealed class FlatTestVoxelVolume : IVoxelVolume
    {
        private static readonly Voxel SolidStone = Voxel.CreateSolid(MaterialId.RockLimestone);

        public Voxel GetVoxel(int x, int y, int z)
        {
            // Floor at y <= 0
            return y <= 0 ? SolidStone : Voxel.Air;
        }
    }

    [Fact]
    public void ContinuousParameterBank_SteadyState_ZeroHeapAllocations()
    {
        var bank = new ContinuousParameterBank();

        // Warm up
        for (int i = 0; i < 50; i++)
        {
            bank.SetSliderValue(SliderId.MaterialDensity, 2500f + i);
            _ = bank.GetSliderValue(SliderId.MaterialDensity);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            bank.SetSliderValue(SliderId.MaterialDensity, 3000f + (i % 10));
            float val = bank.GetSliderValue(SliderId.MaterialDensity);
            if (val < 0) throw new InvalidOperationException();
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long allocatedDelta = allocAfter - allocBefore;

        Assert.Equal(0, allocatedDelta);
    }

    [Fact]
    public void AabbVoxelCollider_Step_SteadyState_ZeroHeapAllocations()
    {
        var world = new FlatTestVoxelVolume();
        var halfExtents = new Vector3(0.3f, 0.9f, 0.3f);
        var body = new KinematicBodyState(new Vector3(5f, 1f, 5f), halfExtents);
        var input = new KinematicInput(new Vector2(1f, 0f), false);

        // Warm up
        for (int i = 0; i < 50; i++)
        {
            AabbVoxelCollider.Step(world, ref body, input);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 500; i++)
        {
            AabbVoxelCollider.Step(world, ref body, input);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long allocatedDelta = allocAfter - allocBefore;

        Assert.Equal(0, allocatedDelta);
    }

    [Fact]
    public void VoxelRaycast_Cast_SteadyState_ZeroHeapAllocations()
    {
        var world = new VoxelWorld();
        var stone = Voxel.CreateSolid(MaterialId.RockLimestone);

        // Fill a chunk layer
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                world.SetVoxel(x, 0, z, stone);
            }
        }

        Vector3 rayOrigin = new Vector3(8.5f, 10.0f, 8.5f);
        Vector3 rayDirection = new Vector3(0.0f, -1.0f, 0.0f);
        float maxDistance = 20.0f;

        // Warm up
        for (int i = 0; i < 50; i++)
        {
            _ = VoxelRaycast.Cast(world, rayOrigin, rayDirection, maxDistance, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 500; i++)
        {
            bool hit = VoxelRaycast.Cast(world, rayOrigin, rayDirection, maxDistance, out var hitResult);
            if (!hit || !hitResult.HasHit) throw new InvalidOperationException();
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long allocatedDelta = allocAfter - allocBefore;

        Assert.Equal(0, allocatedDelta);
    }

    [Fact]
    public void ZeroAllocPathfinderSteering_StepSteering_SteadyState_ZeroHeapAllocations()
    {
        var world = new FlatTestVoxelVolume();
        var pathfinder = new VoxelPathfinder();
        var steering = new ZeroAllocPathfinderSteering();

        Vector3 start = new Vector3(0f, 1f, 0f);
        Vector3 dest = new Vector3(10f, 1f, 0f);

        // Initial path generation
        steering.RequestPath(pathfinder, world, start, dest, 0UL);

        // Warm up
        for (int i = 0; i < 50; i++)
        {
            _ = steering.StepSteering(new Vector3(i * 0.1f, 1f, 0f), 4.0f);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 500; i++)
        {
            Vector3 vel = steering.StepSteering(new Vector3(1.0f, 1f, 0f), 4.0f);
            if (vel.LengthSquared() < 0f) throw new InvalidOperationException();
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long allocatedDelta = allocAfter - allocBefore;

        Assert.Equal(0, allocatedDelta);
    }
}
