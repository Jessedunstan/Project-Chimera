using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.UnifiedPhysics.Rendering;
using Xunit;

namespace Chimera.Staging.UnifiedPhysics.Tests;

public sealed class DeformableVoxelSleeveTests
{
    private sealed class MockVoxelVolume : IVoxelVolume
    {
        public Voxel GetVoxel(int x, int y, int z)
        {
            if (y <= 0)
            {
                return new Voxel(MaterialId.RockGranite, 293, 0, VoxelFlags.Solid);
            }
            return Voxel.Air;
        }

        public void SetVoxel(int x, int y, int z, Voxel voxel) { }
    }

    [Fact]
    public void DeformableSleeveSolver_InitializesWithCorrectTopology()
    {
        var solver = new DeformableVoxelSleeveSolver(
            vertebraCount: 6,
            totalLength: 1.5f,
            bodyRadius: 0.25f,
            rings: 6,
            radialSegments: 8);

        Assert.Equal(6, solver.VertebraCount);
        Assert.Equal(48, solver.VertexCount); // 6 rings * 8 segments
        Assert.Equal(240, solver.IndexCount); // (6 - 1) * 8 * 6
        Assert.True(solver.Vertebrae[0].IsPinned == 1, "Head bone should be pinned for kinematic control");
    }

    [Fact]
    public void DeformableSleeveSolver_StepPhysics_BendsAroundFloorWithoutNaN()
    {
        var solver = new DeformableVoxelSleeveSolver(
            vertebraCount: 5,
            totalLength: 1.2f,
            bodyRadius: 0.20f);
        var world = new MockVoxelVolume();

        // Position head at Y=2.0, tail hanging down
        solver.DriveHead(new Vector3(0, 2.0f, 0));

        // Step physics for 60 ticks (1 second)
        for (int i = 0; i < 60; i++)
        {
            solver.StepPhysics(world, dt: 0.016666f);
        }

        var verts = solver.Vertices;
        for (int i = 0; i < verts.Length; i++)
        {
            Assert.False(float.IsNaN(verts[i].CurrentPosition.X));
            Assert.False(float.IsNaN(verts[i].CurrentPosition.Y));
            Assert.False(float.IsNaN(verts[i].CurrentPosition.Z));
            Assert.False(float.IsNaN(verts[i].Normal.X));
            Assert.False(float.IsNaN(verts[i].Normal.Y));
            Assert.False(float.IsNaN(verts[i].Normal.Z));
        }

        // Tail vertebrae should have fallen downward under gravity
        Assert.True(solver.Vertebrae[4].Position.Y < solver.Vertebrae[0].Position.Y);
    }

    [Fact]
    public void DeformableSleeveSolver_Execution_IsZeroAllocationInSteadyState()
    {
        var solver = new DeformableVoxelSleeveSolver(
            vertebraCount: 8,
            totalLength: 2.0f,
            bodyRadius: 0.30f);
        var world = new MockVoxelVolume();

        // Warmup
        for (int i = 0; i < 10; i++)
        {
            solver.StepPhysics(world, dt: 0.016666f);
        }

        long memBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            solver.StepPhysics(world, dt: 0.016666f);
        }

        long memAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, memAfter - memBefore);
    }
}
