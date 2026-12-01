using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class DetonateTeardownHybridPhysicsTests
{
    [Fact]
    public void MicroVoxelBrick_IsExactlyOneCpuCacheLine_64Bytes()
    {
        int size = Marshal.SizeOf<MicroVoxelBrick8x8x8>();
        Assert.Equal(64, size);

        var full = MicroVoxelBrick8x8x8.Full;
        Assert.Equal(512, full.PopCount());
        Assert.Equal(1.0f, full.MassFraction, precision: 5);
    }

    [Fact]
    public void CopyOnWritePool_AllocatesOnlyOnDamage_AndReclaimsWhenEmpty()
    {
        var pool = new CopyOnWriteMicroBrickPool();
        Assert.Equal(0, pool.ActiveBrickCount);

        var brick = pool.GetOrAllocateFullBrick(10, 5, -3);
        int carved = brick.CarveSphere(new Vector3(0.5f, 0.5f, 0.5f), 0.30f);
        Assert.True(carved > 0, "Spherical carving must remove micro-voxels.");
        pool.UpdateBrick(10, 5, -3, in brick);
        Assert.Equal(1, pool.ActiveBrickCount);

        // Carve entire block away -> pool must reclaim entry to 0 active bricks
        brick.CarveSphere(new Vector3(0.5f, 0.5f, 0.5f), 2.0f);
        Assert.True(brick.IsEmpty);
        pool.UpdateBrick(10, 5, -3, in brick);
        Assert.Equal(0, pool.ActiveBrickCount);
    }

    [Fact]
    public void BitwiseFloodFill_SplitsSeveredUpperHalfIntoDetachedIsland_ConservingMass()
    {
        var brick = MicroVoxelBrick8x8x8.Full;

        // Slice completely through horizontal Y-layer 3 (64 sub-voxels removed)
        int slicedCount = 0;
        for (int z = 0; z < 8; z++)
        {
            for (int x = 0; x < 8; x++)
            {
                brick.SetSubVoxel(x, 3, z, false);
                slicedCount++;
            }
        }
        Assert.Equal(64, slicedCount);

        Span<MicroVoxelBrick8x8x8> detached = stackalloc MicroVoxelBrick8x8x8[4];
        int islandCount = brick.SplitDisconnectedIslands(detached, anchorBottom: true);

        Assert.Equal(1, islandCount);
        Assert.Equal(3 * 64, brick.PopCount());        // Y=0,1,2 remain anchored
        Assert.Equal(4 * 64, detached[0].PopCount());  // Y=4,5,6,7 detach cleanly as one island
        Assert.Equal(512, brick.PopCount() + detached[0].PopCount() + slicedCount);
    }

    [Fact]
    public void SubVoxelSpatialDistribution_ShiftsCenterOfMass_ProducingRealTopplingTorque()
    {
        var brick = MicroVoxelBrick8x8x8.Full;
        Vector3 initialCom = brick.ComputeLocalCenterOfMass();
        Assert.True(initialCom.Length() < 0.001f, "Full symmetric brick CoM must be centered.");

        // Chip away entire left half (x = 0..3)
        for (int y = 0; y < 8; y++)
            for (int z = 0; z < 8; z++)
                for (int x = 0; x < 4; x++)
                    brick.SetSubVoxel(x, y, z, false);

        Vector3 shiftedCom = brick.ComputeLocalCenterOfMass();
        Assert.True(shiftedCom.X > 0.20f, $"Removing left half must shift CoM strictly +X, got {shiftedCom.X}.");
    }

    [Fact]
    public void AnisotropicCarving_StretchesFractureAlongGrainAxis()
    {
        var brick = MicroVoxelBrick8x8x8.Full;
        int removed = brick.CarveAnisotropicFracture(
            new Vector3(0.5f, 0.5f, 0.5f),
            grainAxis: Vector3.UnitX,
            radiusMeters: 0.20f,
            anisotropyRatio: 3.0f);

        Assert.True(removed > 10);

        // Count removed sub-voxels along X midline vs Z midline
        int xMissing = 0, zMissing = 0;
        for (int i = 0; i < 8; i++)
        {
            if (!brick.GetSubVoxel(i, 4, 4)) xMissing++;
            if (!brick.GetSubVoxel(4, 4, i)) zMissing++;
        }

        Assert.True(xMissing > zMissing, $"Grain-aligned X fracture ({xMissing}) must be longer than perpendicular Z ({zMissing}).");
    }

    [Fact]
    public void DetonateShowcaseBarn_BlastShockwaveRipsBarnDoorsOffHingesAndLaunchesThemFlying()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var (leftDoorId, rightDoorId, _) = engine.SpawnShowcaseBarn(Vector3.Zero);

        // Before blast: barn stands intact and supported
        Assert.Equal(0, engine.BrokenJointCount);
        Assert.True(engine.Bodies[leftDoorId].IsSupportedByGraph);
        Assert.True(engine.Bodies[rightDoorId].IsSupportedByGraph);

        // Trigger high-explosive blast just behind barn doors
        int broken = engine.ApplyBlastShockwave(new Vector3(0f, 1.35f, -0.55f), peakOverpressurePa: 8500.0f, fireballRadiusMeters: 2.2f);
        Assert.True(broken >= 4, $"Blast must rip off at least the 4 door hinges, broke {broken}.");

        // Both doors must now be detached from support graph and flying outward (+Z) with spin
        Assert.False(engine.Bodies[leftDoorId].IsSupportedByGraph);
        Assert.False(engine.Bodies[rightDoorId].IsSupportedByGraph);
        Assert.True(engine.Bodies[leftDoorId].Velocity.Z > 1.0f, "Left barn door must be blasted outward.");
        Assert.True(engine.Bodies[rightDoorId].Velocity.Z > 1.0f, "Right barn door must be blasted outward.");
        Assert.True(engine.TotalMicroVoxelsCarved > 0, "Blast fireball core must carve 12.5cm micro-voxels.");

        // Simulate 2 seconds (120 micro-ticks) and verify physical flight displacement
        Vector3 startLeftPos = engine.Bodies[leftDoorId].Position;
        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepMicroTick(t);
        }

        float displacement = Vector3.Distance(startLeftPos, engine.Bodies[leftDoorId].Position);
        Assert.True(displacement > 2.0f, $"Ripped-off barn door must fly across the yard, moved {displacement:F2}m.");
    }

    [Fact]
    public void DetonateGravityGraph_SnapsOverloadedCantileverBeam_PreventingFloatingSkyscrapers()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        int anchor = engine.AddBody(new Vector3(0f, 5f, 0f), new Vector3(0.5f, 5f, 0.5f), Vector3.UnitZ, 5000f, MaterialId.RockGranite, isStaticAnchor: true);
        // Heavy 2,000 kg cantilever overhanging 4 meters off a single weak 2,500 N joint!
        int heavyBeam = engine.AddBody(new Vector3(4f, 8f, 0f), new Vector3(3.5f, 0.4f, 0.4f), Vector3.UnitY, 2000f, MaterialId.RockGranite, isStaticAnchor: false);
        engine.AddJoint(anchor, heavyBeam, new Vector3(0.5f, 8f, 0f), StructuralJointType.MasonryMortar, 2500f, 2500f, 4000f);

        int snapped = engine.EvaluateStructuralIntegrityGraph();
        Assert.Equal(1, snapped);
        Assert.False(engine.Bodies[heavyBeam].IsSupportedByGraph, "Overloaded beam must snap under gravity rather than hovering.");
    }

    [Fact]
    public void DetonateEngine_HotTickLoop_ZeroSteadyStateGcAllocations()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        engine.SpawnShowcaseBarn(Vector3.Zero);
        engine.ApplyBlastShockwave(new Vector3(0f, 1.35f, -0.55f), 8500.0f, 2.2f);

        // Warmup 10 ticks
        for (ulong t = 1; t <= 10; t++) engine.StepMicroTick(t);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 11; t <= 610; t++)
        {
            engine.StepMicroTick(t);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
