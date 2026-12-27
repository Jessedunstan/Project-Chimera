using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class FungalMyceliumTelegraphEngineTests
{
    private static void PopulateMoistSoilAndWater(VoxelWorld world, Vector3 nodePos)
    {
        int cx = (int)MathF.Floor(nodePos.X);
        int cy = (int)MathF.Floor(nodePos.Y);
        int cz = (int)MathF.Floor(nodePos.Z);

        var moistSoilSliders = new VoxelSliderVector(
            moisture01: 0.95f,
            floraGrowth01: 0.40f,
            aggregateGravel01: 0.10f,
            strain01: 0.0f,
            siltLevel03: 3);

        Voxel moistSoil = Voxel.CreateSolid(MaterialId.SoilLoam, sliders: moistSoilSliders);
        Voxel water = Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 292, fluidDepth: 7);

        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                world.SetVoxel(cx + dx, cy - 1, cz + dz, moistSoil);
                world.SetVoxel(cx + dx, cy, cz + dz, (dx == 0 && dz == 0) ? moistSoil : water);
            }
        }
    }

    private static void PopulateDryRockSubstrate(VoxelWorld world, Vector3 nodePos)
    {
        int cx = (int)MathF.Floor(nodePos.X);
        int cy = (int)MathF.Floor(nodePos.Y);
        int cz = (int)MathF.Floor(nodePos.Z);

        Voxel dryRock = Voxel.CreateSolid(MaterialId.RockGranite, sliders: VoxelSliderVector.Default);

        for (int dy = -1; dy <= 0; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, dryRock);
                }
            }
        }
    }

    [Fact]
    public void RegisterNode_TriggerBioImpulse_AndTick_PropagatesWithin24m_RaisesMoistureConductance_EnforcesRefractory_AndDeliversPayload()
    {
        var engine = new FungalMyceliumTelegraphEngine();
        var world = new VoxelWorld();

        Vector3 sourcePos = new(10.5f, 20.5f, 10.5f);
        Vector3 neighborPos = new(20.5f, 20.5f, 10.5f); // 10m away (<= 24m)
        Vector3 outOfRangePos = new(52.5f, 20.5f, 10.5f); // 42m from source, 32m from neighbor (> 24m)

        PopulateMoistSoilAndWater(world, sourcePos);
        PopulateMoistSoilAndWater(world, neighborPos);
        PopulateDryRockSubstrate(world, outOfRangePos);

        uint sourceId = engine.RegisterNode(sourcePos, sporeChamberLoaded: true);
        uint neighborId = engine.RegisterNode(neighborPos, sporeChamberLoaded: false);
        uint farId = engine.RegisterNode(outOfRangePos, sporeChamberLoaded: false);

        Assert.NotEqual(0u, sourceId);
        Assert.NotEqual(0u, neighborId);
        Assert.NotEqual(0u, farId);

        Assert.True(engine.TryGetNode(sourceId, out MyceliumRelayNode initialSrc));
        float initialMoisture = initialSrc.Moisture01;
        Assert.Equal(0.50f, initialMoisture);

        const ushort payload = 0xBEEF;
        Assert.True(engine.TriggerBioImpulse(sourceId, amplitudeMv: 65.0f, payloadCode: payload, microTickIndex: 1));

        // Refractory window must immediately reject a second trigger on the same source node
        Assert.True(engine.TryGetNode(sourceId, out MyceliumRelayNode postFireSrc));
        Assert.Equal(FungalMyceliumTelegraphEngine.DefaultRefractoryTicks, postFireSrc.RefractoryTicksRemaining);
        Assert.False(engine.TriggerBioImpulse(sourceId, amplitudeMv: 65.0f, payloadCode: 0xDEAD, microTickIndex: 2));

        // Advance ticks until wave arrives at 10m neighbor and triggers cascade
        bool neighborActivated = false;
        int maxNeighborRefractory = 0;

        for (ulong t = 2; t <= 180; t++)
        {
            engine.Tick(t, world);

            Assert.True(engine.TryGetNode(neighborId, out MyceliumRelayNode neighborState));
            if (neighborState.RefractoryTicksRemaining > maxNeighborRefractory)
            {
                maxNeighborRefractory = neighborState.RefractoryTicksRemaining;
            }
            if (neighborState.LastFireTick > 0)
            {
                neighborActivated = true;
            }
        }

        Assert.True(neighborActivated, "Expected bio-electric wave to propagate to 10m neighbor and fire cascade.");
        Assert.Equal(FungalMyceliumTelegraphEngine.DefaultRefractoryTicks, maxNeighborRefractory);

        Assert.True(engine.TryGetNode(sourceId, out MyceliumRelayNode moistSrc));
        Assert.True(engine.TryGetNode(neighborId, out MyceliumRelayNode moistNeighbor));
        Assert.True(engine.TryGetNode(farId, out MyceliumRelayNode dryFar));

        // Moist SoilLoam + LiquidWater substrate raises conductance above baseline 0.50, while dry rock falls below it
        Assert.True(moistSrc.Moisture01 > initialMoisture + 0.30f,
            $"Expected moist soil+water to raise source Moisture01 above {initialMoisture}, got {moistSrc.Moisture01}.");
        Assert.True(moistNeighbor.Moisture01 > initialMoisture + 0.30f,
            $"Expected moist soil+water to raise neighbor Moisture01 above {initialMoisture}, got {moistNeighbor.Moisture01}.");
        Assert.True(dryFar.Moisture01 < 0.25f,
            $"Expected dry rock substrate to lower far Moisture01 below 0.25, got {dryFar.Moisture01}.");

        // Far node (> 24m from both source and neighbor) must never receive an impulse
        Assert.Equal(0UL, dryFar.LastFireTick);
        Assert.Equal(0, dryFar.RefractoryTicksRemaining);

        MyceliumTelegraphSnapshotFrame snap = engine.GetSnapshot();
        Assert.Equal(3, snap.ActiveNodeCount);
        Assert.True(snap.TotalImpulsesDelivered >= 1);
        Assert.True(snap.TotalImpulsesFired >= 2);
        Assert.Equal(payload, snap.LastPayloadCode);

        // After refractory period expires (30 ticks), source node can fire again
        Assert.Equal(0, moistSrc.RefractoryTicksRemaining);
        Assert.True(engine.TriggerBioImpulse(sourceId, amplitudeMv: 50.0f, payloadCode: 0xCAFE, microTickIndex: 181));
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorld_ZeroHeapAllocationAndZeroNaNs()
    {
        var engine = new FungalMyceliumTelegraphEngine();
        var world = new VoxelWorld();

        Vector3 nodeAPos = new(8.5f, 16.5f, 8.5f);
        Vector3 nodeBPos = new(18.5f, 16.5f, 8.5f);
        Vector3 nodeCPos = new(28.5f, 16.5f, 8.5f);

        PopulateMoistSoilAndWater(world, nodeAPos);
        PopulateMoistSoilAndWater(world, nodeBPos);
        PopulateMoistSoilAndWater(world, nodeCPos);

        uint idA = engine.RegisterNode(nodeAPos, sporeChamberLoaded: true);
        uint idB = engine.RegisterNode(nodeBPos, sporeChamberLoaded: false);
        uint idC = engine.RegisterNode(nodeCPos, sporeChamberLoaded: true);

        Span<MyceliumRelayNode> nodeScratch = stackalloc MyceliumRelayNode[8];
        Span<MyceliumImpulseWave> waveScratch = stackalloc MyceliumImpulseWave[16];

        // Warm-up ticks to populate chunk lookups and stabilize JIT paths
        for (ulong t = 1; t <= 60; t++)
        {
            if (t == 1)
            {
                engine.TriggerBioImpulse(idA, amplitudeMv: 60.0f, payloadCode: 42, microTickIndex: t);
            }

            engine.Tick(t, world);
            _ = engine.GetSnapshot();
            _ = engine.CopyNodesTo(nodeScratch);
            _ = engine.CopyWavesTo(waveScratch);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            if (t % 120 == 0)
            {
                engine.TriggerBioImpulse(idA, amplitudeMv: 60.0f, payloadCode: (ushort)(t & 0xFFFF), microTickIndex: t);
            }

            engine.Tick(t, world);
            MyceliumTelegraphSnapshotFrame snap = engine.GetSnapshot();

            Assert.True(float.IsFinite(snap.MeanMoisture01));
            Assert.True(float.IsFinite(snap.PeakMembranePotentialMv));

            Assert.True(engine.TryGetNode(idA, out MyceliumRelayNode nodeA));
            Assert.True(engine.TryGetNode(idB, out MyceliumRelayNode nodeB));
            Assert.True(engine.TryGetNode(idC, out MyceliumRelayNode nodeC));

            Assert.True(float.IsFinite(nodeA.MembranePotentialMv));
            Assert.True(float.IsFinite(nodeA.Moisture01));
            Assert.True(float.IsFinite(nodeB.MembranePotentialMv));
            Assert.True(float.IsFinite(nodeB.Moisture01));
            Assert.True(float.IsFinite(nodeC.MembranePotentialMv));
            Assert.True(float.IsFinite(nodeC.Moisture01));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
