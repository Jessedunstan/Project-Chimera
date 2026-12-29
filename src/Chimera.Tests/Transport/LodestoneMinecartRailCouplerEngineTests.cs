using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Transport;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Transport;

public sealed class LodestoneMinecartRailCouplerEngineTests
{
    private static VoxelWorld CreateTrackWorld(MaterialId bedMaterial, int minZ = -4, int maxZ = 130, int trackY = 10)
    {
        var world = new VoxelWorld();
        Voxel bedVoxel = Voxel.CreateSolid(bedMaterial);
        for (int z = minZ; z <= maxZ; z++)
        {
            world.SetVoxel(0, trackY - 1, z, bedVoxel);
        }
        return world;
    }

    private static void BuildStraightTrack(LodestoneMinecartRailCouplerEngine engine, int nodeCount = 5, float spacingM = 20.0f, float y = 10.0f)
    {
        for (int i = 0; i < nodeCount; i++)
        {
            uint nodeId = engine.AddTrackNode(new Vector3(0.5f, y, i * spacingM), Vector3.UnitZ, isPowered: true);
            Assert.True(nodeId > 0, $"AddTrackNode failed at index {i}");
        }
    }

    [Fact]
    public void CoupledTrain_AcceleratesTrailingCarViaSpringDamper_Uncouples_AndEddyBrakesAtZeroThrottle()
    {
        var engine = new LodestoneMinecartRailCouplerEngine();
        BuildStraightTrack(engine, nodeCount: 6, spacingM: 25.0f, y: 10.0f);
        Assert.Equal(125.0f, engine.TotalTrackLengthMeters, precision: 3);

        uint leadId = engine.SpawnCar(distanceAlongTrack: 12.0f, massKg: 500.0f, loadMassKg: 100.0f, isPoweredCar: true);
        uint trailId = engine.SpawnCar(distanceAlongTrack: 8.8f, massKg: 350.0f, loadMassKg: 150.0f, isPoweredCar: false);

        Assert.True(leadId > 0);
        Assert.True(trailId > 0);

        // Self-coupling rejected; valid coupling accepted; cyclic reverse coupling rejected
        Assert.False(engine.TryCoupleCars(leadId, leadId));
        Assert.True(engine.TryCoupleCars(leadId, trailId));
        Assert.False(engine.TryCoupleCars(trailId, leadId));

        Assert.True(engine.SetCarThrottle(leadId, 1.0f));

        ulong tick = 1;
        LodestoneMinecartRailSnapshotFrame snap = default;
        for (int i = 0; i < 90; i++)
        {
            snap = engine.Tick(tick++);
        }

        Assert.True(engine.TryGetCar(leadId, out LodestoneMinecartRailCarState leadAccelerated));
        Assert.True(engine.TryGetCar(trailId, out LodestoneMinecartRailCarState trailAccelerated));

        Assert.Equal(1, snap.CoupledPairCount);
        Assert.True(leadAccelerated.Speed > 3.0f, $"Lead car should accelerate, speed={leadAccelerated.Speed}");
        Assert.True(leadAccelerated.DistanceAlongTrack > 12.0f);
        Assert.True(trailAccelerated.Speed > 2.5f, $"Coupled trailing car should accelerate via spring-damper, speed={trailAccelerated.Speed}");
        Assert.True(trailAccelerated.DistanceAlongTrack > 8.8f);
        Assert.True(trailAccelerated.CouplerForceN > 0.0f, $"Coupler force should pull trailing car forward, force={trailAccelerated.CouplerForceN}");
        Assert.True(snap.PeakCouplerForceN > 0.0f);

        // Uncouple trailing car and cut lead throttle to 0 -> eddy-current braking decelerates lead car
        Assert.True(engine.TryUncoupleCar(trailId));
        Assert.False(engine.TryUncoupleCar(trailId));
        Assert.True(engine.SetCarThrottle(leadId, 0.0f));

        float speedBeforeBraking = leadAccelerated.Speed;
        for (int i = 0; i < 60; i++)
        {
            snap = engine.Tick(tick++);
        }

        Assert.True(engine.TryGetCar(leadId, out LodestoneMinecartRailCarState leadBraked));
        Assert.True(engine.TryGetCar(trailId, out LodestoneMinecartRailCarState trailUncoupled));

        Assert.Equal(0, snap.CoupledPairCount);
        Assert.Equal(0u, trailUncoupled.CoupledParentCarId);
        Assert.Equal(0.0f, trailUncoupled.CouplerForceN);
        Assert.True(leadBraked.Speed < speedBeforeBraking * 0.75f,
            $"Eddy braking at throttle=0 should decelerate lead car: before={speedBeforeBraking}, after={leadBraked.Speed}");
        Assert.True(leadBraked.EddyBrakeForceN < 0.0f,
            $"Eddy brake force should oppose positive velocity: {leadBraked.EddyBrakeForceN}");
        Assert.True(snap.TotalEddyBrakePowerW > 0.0f);
    }

    [Fact]
    public void VoxelObstruction_SetsIsBlockedByVoxel_AndSkyStoneBed_RaisesLevitationGap()
    {
        // 1) Compare levitation gap over standard granite bed vs OreSkyStone bed
        VoxelWorld graniteWorld = CreateTrackWorld(MaterialId.RockGranite, minZ: 0, maxZ: 50, trackY: 10);
        VoxelWorld skyStoneWorld = CreateTrackWorld(MaterialId.OreSkyStone, minZ: 0, maxZ: 50, trackY: 10);

        var graniteEngine = new LodestoneMinecartRailCouplerEngine();
        var skyEngine = new LodestoneMinecartRailCouplerEngine();
        BuildStraightTrack(graniteEngine, nodeCount: 3, spacingM: 20.0f, y: 10.0f);
        BuildStraightTrack(skyEngine, nodeCount: 3, spacingM: 20.0f, y: 10.0f);

        uint graniteCarId = graniteEngine.SpawnCar(distanceAlongTrack: 10.0f, massKg: 420.0f, loadMassKg: 250.0f, isPoweredCar: true);
        uint skyCarId = skyEngine.SpawnCar(distanceAlongTrack: 10.0f, massKg: 420.0f, loadMassKg: 250.0f, isPoweredCar: true);

        for (ulong t = 1; t <= 120; t++)
        {
            graniteEngine.Tick(t, graniteWorld);
            skyEngine.Tick(t, skyStoneWorld);
        }

        Assert.True(graniteEngine.TryGetCar(graniteCarId, out LodestoneMinecartRailCarState graniteCar));
        Assert.True(skyEngine.TryGetCar(skyCarId, out LodestoneMinecartRailCarState skyCar));

        foreach (ref readonly LodestoneMinecartRailTrackNode node in skyEngine.TrackNodes)
        {
            Assert.Equal((byte)1, node.HasSkyStoneBed);
        }

        Assert.True(skyCar.MagneticLevitationGapMm > graniteCar.MagneticLevitationGapMm,
            $"OreSkyStone bed should raise levitation gap: sky={skyCar.MagneticLevitationGapMm}mm, granite={graniteCar.MagneticLevitationGapMm}mm");

        // 2) Place solid voxel obstruction in headroom along car's path and at node
        VoxelWorld obstructedWorld = CreateTrackWorld(MaterialId.OreSkyStone, minZ: 0, maxZ: 50, trackY: 10);
        // Block headroom 1m above track at z=14 (ahead of car) and at node z=20
        obstructedWorld.SetVoxel(0, 11, 14, Voxel.CreateSolid(MaterialId.RockGranite));
        obstructedWorld.SetVoxel(0, 11, 20, Voxel.CreateSolid(MaterialId.RockGranite));

        var blockedEngine = new LodestoneMinecartRailCouplerEngine();
        BuildStraightTrack(blockedEngine, nodeCount: 3, spacingM: 20.0f, y: 10.0f);
        uint blockedCarId = blockedEngine.SpawnCar(distanceAlongTrack: 10.0f, massKg: 420.0f, loadMassKg: 0.0f, isPoweredCar: true);
        Assert.True(blockedEngine.SetCarThrottle(blockedCarId, 1.0f));

        LodestoneMinecartRailSnapshotFrame blockedSnap = default;
        for (ulong t = 1; t <= 180; t++)
        {
            blockedSnap = blockedEngine.Tick(t, obstructedWorld);
        }

        Assert.True(blockedEngine.TryGetCar(blockedCarId, out LodestoneMinecartRailCarState blockedCar));
        Assert.Equal((byte)1, blockedCar.IsBlockedByVoxel);
        Assert.Equal((byte)1, blockedSnap.AnyClearanceBlocked);
        Assert.True(blockedSnap.BlockedNodeCount >= 1);
    }

    [Fact]
    public void TickAndGetSnapshot_1000Ticks_ZeroSteadyStateGC_AndZeroNaNs()
    {
        VoxelWorld world = CreateTrackWorld(MaterialId.OreSkyStone, minZ: 0, maxZ: 130, trackY: 10);
        var engine = new LodestoneMinecartRailCouplerEngine();
        BuildStraightTrack(engine, nodeCount: 7, spacingM: 20.0f, y: 10.0f);

        uint leadId = engine.SpawnCar(distanceAlongTrack: 18.0f, massKg: 480.0f, loadMassKg: 120.0f, isPoweredCar: true);
        uint midId = engine.SpawnCar(distanceAlongTrack: 14.8f, massKg: 360.0f, loadMassKg: 200.0f, isPoweredCar: false);
        uint tailId = engine.SpawnCar(distanceAlongTrack: 11.6f, massKg: 360.0f, loadMassKg: 180.0f, isPoweredCar: false);

        Assert.True(engine.TryCoupleCars(leadId, midId));
        Assert.True(engine.TryCoupleCars(midId, tailId));
        Assert.True(engine.SetCarThrottle(leadId, 0.55f));

        // Warm up JIT & buffers
        for (ulong t = 1; t <= 60; t++)
        {
            _ = engine.Tick(t, world);
            _ = engine.GetSnapshot(t);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            // Reverse throttle halfway to exercise steady-state driving, braking, and coupling without allocations
            if (t == 560)
            {
                engine.SetCarThrottle(leadId, -0.55f);
            }

            LodestoneMinecartRailSnapshotFrame tickSnap = engine.Tick(t, world);
            LodestoneMinecartRailSnapshotFrame readSnap = engine.GetSnapshot(t);

            Assert.True(float.IsFinite(tickSnap.TotalTrackLengthM));
            Assert.True(float.IsFinite(tickSnap.TotalTrainMassKg));
            Assert.True(float.IsFinite(tickSnap.MeanLevitationGapMm));
            Assert.True(float.IsFinite(tickSnap.LeadCarSpeedMps));
            Assert.True(float.IsFinite(tickSnap.PeakCouplerForceN));
            Assert.True(float.IsFinite(tickSnap.TotalEddyBrakePowerW));
            Assert.True(readSnap.MicroTickIndex == t);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);

        foreach (ref readonly LodestoneMinecartRailCarState car in engine.Cars)
        {
            Assert.True(float.IsFinite(car.DistanceAlongTrack));
            Assert.True(float.IsFinite(car.Speed));
            Assert.True(float.IsFinite(car.MagneticLevitationGapMm));
            Assert.True(float.IsFinite(car.CouplerForceN));
            Assert.True(float.IsFinite(car.EddyBrakeForceN));
            Assert.True(float.IsFinite(car.WorldPosition.X) && float.IsFinite(car.WorldPosition.Y) && float.IsFinite(car.WorldPosition.Z));
            Assert.True(float.IsFinite(car.WorldTangent.X) && float.IsFinite(car.WorldTangent.Y) && float.IsFinite(car.WorldTangent.Z));
        }
    }
}
