using System;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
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
    public void EmitTerrainMicroDebris_PopulatesSingleDrawCallRingBuffer_AndSettlesToSleepWithoutDisappearing()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        engine.EmitTerrainMicroDebris(new Vector3(1f, 3f, 1f), new Vector3(0f, 2f, 0f), MaterialId.RockSandstone, 16);

        engine.StepMicroTick(1);
        Assert.Equal(16, engine.ActiveDebrisCount);
        Assert.Equal(16, engine.TotalMicroVoxelsCarved);

        // Phase 3B ("Nothing Ever Disappears"): advance >12 seconds (760 ticks @ 60Hz).
        // Without a VoxelWorld to compact into or an observer outside archive radius,
        // settled debris must transition to sleeping and persist cleanly rather than expiring to 0.
        for (ulong t = 2; t <= 760; t++)
        {
            engine.StepMicroTick(t);
        }

        Assert.Equal(16, engine.ActiveDebrisCount);
        Assert.Equal(16, engine.SleepingDebrisCount);
        Assert.Equal(0, engine.ArchivedDebrisCount);

        int sleepingVerified = 0;
        foreach (ref readonly var p in engine.Debris)
        {
            if (!p.IsActive) continue;
            Assert.True(p.IsSleeping);
            Assert.True(float.IsFinite(p.Position.X) && float.IsFinite(p.Position.Y) && float.IsFinite(p.Position.Z));
            Assert.True(p.Position.Y >= 0.0f);
            sleepingVerified++;
        }
        Assert.Equal(16, sleepingVerified);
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

    [Fact]
    public void DetonateEngine_LiveVoxelWorldSlopedHillside_BouncesAndSlidesDownhill()
    {
        var world = new VoxelWorld();
        // Construct a sloped hillside descending along +X (Y=10 at x=0 down to Y=3 at x=14)
        for (int z = -2; z <= 6; z++)
        {
            for (int x = 0; x <= 14; x++)
            {
                int topY = Math.Max(2, 10 - (x / 2));
                for (int y = 0; y <= topY; y++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                }
            }
        }

        // Ground plane intentionally set to 0 so ONLY live VoxelWorld terrain can support the chunk!
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var fullBrick = MicroVoxelBrick8x8x8.Full;
        int bodyId = engine.SpawnDetachedMicroIslandBody(
            worldCellCenter: new Vector3(2.5f, 12.5f, 2.5f),
            in fullBrick,
            initialVelocity: new Vector3(1.5f, 0.0f, 0.0f),
            material: MaterialId.RockGranite);

        for (ulong t = 1; t <= 180; t++)
        {
            engine.StepMicroTick(t, world);
        }

        var finalBody = engine.Bodies[bodyId];
        Assert.True(engine.TotalTerrainBounces > 0, "Detached island must bounce off live VoxelWorld sloped terrain.");
        Assert.True(finalBody.Position.X > 3.5f, $"Chunk must slide/tumble downhill along +X slope, ended at X={finalBody.Position.X:F2}");
        Assert.True(finalBody.Position.Y > 4.0f, $"Chunk must rest on live VoxelWorld hillside rather than falling to flat plane Y=0, got Y={finalBody.Position.Y:F2}");
    }

    [Fact]
    public void DetonateEngine_FluidCoupling_WoodFloatsStoneSinksAndEmitsSplashEvents()
    {
        var world = new VoxelWorld();
        // Build a 6m-deep water basin (Y=1..6) over solid granite floor (Y=0)
        for (int z = 0; z < 8; z++)
        {
            for (int x = 0; x < 8; x++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
                for (int y = 1; y <= 6; y++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateFluid(MaterialId.LiquidWater, 293, 7));
                }
            }
        }

        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var brick = MicroVoxelBrick8x8x8.Full;
        int woodId = engine.SpawnDetachedMicroIslandBody(new Vector3(2.5f, 8.0f, 2.5f), in brick, new Vector3(0f, -5.0f, 0f), MaterialId.WoodOak);
        int stoneId = engine.SpawnDetachedMicroIslandBody(new Vector3(5.5f, 8.0f, 5.5f), in brick, new Vector3(0f, -5.0f, 0f), MaterialId.RockGranite);

        Span<FluidSplashEvent> splashBuf = stackalloc FluidSplashEvent[16];
        int totalDrainedSplashes = 0;
        for (ulong t = 1; t <= 180; t++)
        {
            engine.StepMicroTick(t, world);
            totalDrainedSplashes += engine.DrainFluidSplashEvents(splashBuf);
        }

        Assert.True(totalDrainedSplashes >= 2, $"Both plunging bodies must emit water splash events (got {totalDrainedSplashes}).");
        Assert.True(engine.Bodies[woodId].Position.Y > engine.Bodies[stoneId].Position.Y + 2.0f,
            $"Oak wood ({engine.Bodies[woodId].Position.Y:F2}m) must float buoyantly above sunken granite ({engine.Bodies[stoneId].Position.Y:F2}m).");
    }

    [Fact]
    public void MicroVoxelBrick_Carved125mmCrack_TriggersConservativeFluidMicroSeepage()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();

        // Dam wall at (5, 5, 5): full water upstream at (4, 5, 5), open air downstream at (6, 5, 5)
        world.SetVoxel(4, 5, 5, Voxel.CreateFluid(MaterialId.LiquidWater, 293, fluidDepth: 7, fluidVolume: 255));
        world.SetVoxel(5, 5, 5, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(6, 5, 5, Voxel.Air);

        // 1. Shallow surface chip on X=0 face ONLY (does NOT breach to X=7) -> zero seepage!
        var brick = MicroVoxelBrick8x8x8.Full;
        brick.SetSubVoxel(0, 3, 3, false);
        brick.SetSubVoxel(1, 3, 3, false);
        Assert.Equal(0.0f, brick.ComputeOpenChannelPermeability(axisX: 1, axisZ: 0));
        pool.UpdateBrick(5, 5, 5, in brick, MaterialId.RockGranite);

        int seepedShallow = pool.StepFluidMicroSeepage(world, microTickIndex: 6);
        Assert.Equal(0, seepedShallow);
        Assert.True(world.GetVoxel(6, 5, 5).IsAir, "Shallow non-penetrating chip must keep dam 100% watertight.");

        // 2. Carve a complete 12.5cm pinhole channel all the way across X=0..7 -> real seepage must flow!
        for (int x = 0; x < 8; x++)
        {
            brick.SetSubVoxel(x, 3, 3, false);
        }
        float perm = brick.ComputeOpenChannelPermeability(axisX: 1, axisZ: 0);
        Assert.True(perm > 0.0f, $"Through-channel must produce positive permeability (got {perm}).");
        pool.UpdateBrick(5, 5, 5, in brick, MaterialId.RockGranite);

        int totalBefore = world.GetVoxel(4, 5, 5).FluidVolume + world.GetVoxel(6, 5, 5).FluidVolume;
        for (ulong t = 6; t <= 60; t += 6)
        {
            pool.StepFluidMicroSeepage(world, t);
        }

        Voxel upAfter = world.GetVoxel(4, 5, 5);
        Voxel downAfter = world.GetVoxel(6, 5, 5);
        Assert.True(downAfter.IsFluid && downAfter.FluidVolume > 0, "Water must physically seep through carved 12.5cm crack into downstream cell.");
        Assert.Equal(totalBefore, upAfter.FluidVolume + downAfter.FluidVolume);
        Assert.True(pool.TotalFluidVolumeSeepedM3 > 0.0f);
    }

    [Fact]
    public void Phase12_3_VoxelWorldCouplingAndFluidMicroSeepage_ZeroSteadyStateGc()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);

        for (int z = 0; z < 8; z++)
        {
            for (int x = 0; x < 8; x++)
            {
                world.SetVoxel(x, 4, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        world.SetVoxel(2, 5, 2, Voxel.CreateFluid(MaterialId.LiquidWater, 293, fluidVolume: 255));
        world.SetVoxel(3, 5, 2, Voxel.CreateArchitectural(MaterialId.RockGranite));
        world.SetVoxel(4, 5, 2, Voxel.CreateFluid(MaterialId.LiquidWater, 293, fluidVolume: 64));

        var cracked = MicroVoxelBrick8x8x8.Full;
        for (int x = 0; x < 8; x++) cracked.SetSubVoxel(x, 2, 2, false);
        pool.UpdateBrick(3, 5, 2, in cracked, MaterialId.RockGranite);

        var brick = MicroVoxelBrick8x8x8.Full;
        engine.SpawnDetachedMicroIslandBody(new Vector3(5.5f, 7.0f, 5.5f), in brick, new Vector3(-0.4f, 0f, 0f), MaterialId.RockGranite);
        Span<FluidSplashEvent> splashBuf = stackalloc FluidSplashEvent[8];

        // Warm-up
        for (ulong t = 0; t < 30; t++)
        {
            engine.StepMicroTick(t, world);
            _ = engine.DrainFluidSplashEvents(splashBuf);
            pool.StepFluidMicroSeepage(world, t);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 30; t < 630; t++)
        {
            engine.StepMicroTick(t, world);
            _ = engine.DrainFluidSplashEvents(splashBuf);
            pool.StepFluidMicroSeepage(world, t);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
    }
}
