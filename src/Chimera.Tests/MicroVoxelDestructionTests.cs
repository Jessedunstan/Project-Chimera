using System;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class MicroVoxelDestructionTests
{
    [Fact]
    public void CopyOnWriteMicroBrickPool_CarveAtWorldHit_MaterialAnisotropy_CarvesAndReclaims()
    {
        var pool = new CopyOnWriteMicroBrickPool();
        Span<MicroVoxelBrick8x8x8> detached = stackalloc MicroVoxelBrick8x8x8[4];

        // 1. WoodOak -> elongated vertical splinters (2.4x Y stretch)
        pool.CarveAtWorldHit(
            12, 60, -4,
            localHitMeters: new Vector3(0.5f, 0.5f, 0.5f),
            strikeDirection: Vector3.UnitZ,
            radiusMeters: 0.22f,
            material: MaterialId.WoodOak,
            outDetachedIslands: detached,
            out int woodCarved,
            out _,
            out bool woodEmpty);

        Assert.True(woodCarved > 10, $"Expected wood carving to remove >10 sub-voxels, got {woodCarved}");
        Assert.False(woodEmpty);
        Assert.Equal(1, pool.ActiveBrickCount);
        Assert.True(pool.TryGetBrick(12, 60, -4, out var woodBrick));

        int yMissing = 0, xMissing = 0;
        for (int i = 0; i < 8; i++)
        {
            if (!woodBrick.GetSubVoxel(4, i, 4)) yMissing++;
            if (!woodBrick.GetSubVoxel(i, 4, 4)) xMissing++;
        }
        Assert.True(yMissing > xMissing, $"Wood grain vertical carve ({yMissing}) must exceed perpendicular X carve ({xMissing}).");

        // 2. Full excavation reclaims the brick back to 0 active entries
        pool.CarveAtWorldHit(
            12, 60, -4,
            localHitMeters: new Vector3(0.5f, 0.5f, 0.5f),
            strikeDirection: Vector3.UnitZ,
            radiusMeters: 2.0f,
            material: MaterialId.WoodOak,
            outDetachedIslands: detached,
            out _,
            out _,
            out bool nowEmpty);

        Assert.True(nowEmpty);
        Assert.Equal(0, pool.ActiveBrickCount);
    }

    [Fact]
    public void DetachedMicroIsland_13PlusVoxelsSpawnsObbRigidBody_UnderGravityAndBouncing()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var brick = MicroVoxelBrick8x8x8.Full;

        // Slice cleanly across Y=3 so upper half (256 sub-voxels) detaches as an island
        for (int z = 0; z < 8; z++)
            for (int x = 0; x < 8; x++)
                brick.SetSubVoxel(x, 3, z, false);

        Span<MicroVoxelBrick8x8x8> detached = stackalloc MicroVoxelBrick8x8x8[4];
        int islandCount = brick.SplitDisconnectedIslands(detached, anchorBottom: true, anchorTop: false, anchorSides: false);
        Assert.Equal(1, islandCount);
        Assert.True(detached[0].PopCount() >= 13);

        int bodyId = engine.SpawnDetachedMicroIslandBody(
            worldCellCenter: new Vector3(4.5f, 6.5f, 4.5f),
            in detached[0],
            initialVelocity: new Vector3(1.5f, 1.0f, 0.0f),
            material: MaterialId.RockGranite);

        Assert.True(bodyId >= 0);
        Assert.False(engine.Bodies[bodyId].IsSupportedByGraph);
        Assert.Equal(256, engine.Bodies[bodyId].MicroVoxelCount);

        float startY = engine.Bodies[bodyId].Position.Y;
        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepMicroTick(t);
        }

        Assert.True(engine.Bodies[bodyId].Position.Y < startY - 2.0f, "Detached micro-voxel island OBB must fall under gravity.");
        Assert.True(engine.Bodies[bodyId].Position.Y >= 0.45f, "Detached OBB must rest on ground plane without tunneling.");
    }

    [Fact]
    public void EmitTerrainMicroDebris_PopulatesSingleDrawCallRingBuffer_AndDecaysCleanly()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        engine.EmitTerrainMicroDebris(new Vector3(1f, 3f, 1f), new Vector3(0f, 2f, 0f), MaterialId.RockSandstone, 16);

        engine.StepMicroTick(1);
        Assert.Equal(16, engine.ActiveDebrisCount);
        Assert.Equal(16, engine.TotalMicroVoxelsCarved);

        // Advance >12 seconds (750 ticks @ 60Hz) so debris decays back to 0 active
        for (ulong t = 2; t <= 760; t++)
        {
            engine.StepMicroTick(t);
        }
        Assert.Equal(0, engine.ActiveDebrisCount);
    }

    [Fact]
    public void MicroVoxelDestruction_SteadyStateCarvingSnapshotAndTickLoop_ZeroGcAllocationsAndSubFrameBudget()
    {
        var pool = new CopyOnWriteMicroBrickPool();
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        Span<MicroVoxelBrick8x8x8> detached = stackalloc MicroVoxelBrick8x8x8[4];
        DamagedMicroBrickRecord[] snapshotBuf = new DamagedMicroBrickRecord[32];

        // Pre-warm dictionary bucket for (5, 10, 5) and JIT paths
        pool.GetOrAllocateFullBrick(5, 10, 5, MaterialId.RockGranite);
        for (ulong t = 0; t < 60; t++)
        {
            pool.CarveAtWorldHit(5, 10, 5, new Vector3(0.5f, 0.5f, 0.5f), Vector3.UnitX, 0.15f, MaterialId.RockGranite, detached, out int c, out _, out _);
            engine.EmitTerrainMicroDebris(new Vector3(5.5f, 10.5f, 5.5f), Vector3.UnitY, MaterialId.RockGranite, c);
            _ = pool.CopyActiveBricks(snapshotBuf);
            engine.StepMicroTick(t);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        const int ticks = 600;
        for (ulong t = 60; t < 60 + ticks; t++)
        {
            // Re-carve on existing bucket + emit debris + snapshot + step 60Hz physics
            pool.CarveAtWorldHit(5, 10, 5, new Vector3(0.25f, 0.5f, 0.5f), Vector3.UnitX, 0.14f, MaterialId.RockGranite, detached, out int carved, out _, out _);
            engine.EmitTerrainMicroDebris(new Vector3(5.5f, 10.5f, 5.5f), Vector3.UnitY, MaterialId.RockGranite, Math.Max(1, carved));
            _ = pool.CopyActiveBricks(snapshotBuf);
            engine.StepMicroTick(t);
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);

        double avgMsPerTick = ((tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency) / ticks;
        Assert.True(avgMsPerTick < 0.50, $"Steady-state micro-voxel carving + debris + tick must stay under 0.50ms/tick (got {avgMsPerTick:F4}ms).");
    }
}
