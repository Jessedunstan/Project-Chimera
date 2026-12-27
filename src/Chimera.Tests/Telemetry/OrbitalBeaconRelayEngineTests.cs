using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Telemetry;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Telemetry;

public sealed class OrbitalBeaconRelayEngineTests
{
    [Fact]
    public void RegisterBeaconAndReceiver_UpdatesCountsAndRetrievesState()
    {
        var engine = new OrbitalBeaconRelayEngine();

        Assert.False(engine.RegisterBeacon(0, Vector3.Zero));
        Assert.False(engine.RegisterReceiver(0, Vector3.Zero));

        Assert.True(engine.RegisterBeacon(1, new Vector3(0.0f, 120.0f, 0.0f), transmitPowerW: 2500.0f, frequencyHz: 2.4e9f));
        Assert.True(engine.RegisterReceiver(10, new Vector3(10.0f, 5.0f, -15.0f)));

        Assert.Equal(1, engine.BeaconCount);
        Assert.Equal(1, engine.ReceiverCount);

        Assert.True(engine.TryGetBeacon(1, out OrbitalBeaconNode beacon));
        Assert.Equal(new Vector3(0.0f, 120.0f, 0.0f), beacon.Position);
        Assert.Equal(2500.0f, beacon.TransmitPowerW);
        Assert.True(beacon.IsActive);

        Assert.True(engine.TryGetReceiver(10, out BeaconReceiverState receiver));
        Assert.Equal(new Vector3(10.0f, 5.0f, -15.0f), receiver.Position);
    }

    [Fact]
    public void Tick_ClearLineOfSightYieldsHigherSignalAndSnrThanVoxelWorldOccludedPath()
    {
        var clearEngine = new OrbitalBeaconRelayEngine();
        var occludedEngine = new OrbitalBeaconRelayEngine();

        Vector3 beaconPos = new(0.0f, 30.0f, 0.0f);
        Vector3 receiverPos = new(0.0f, 5.0f, 0.0f);

        Assert.True(clearEngine.RegisterBeacon(1, beaconPos, transmitPowerW: 5000.0f));
        Assert.True(clearEngine.RegisterReceiver(1, receiverPos));

        Assert.True(occludedEngine.RegisterBeacon(1, beaconPos, transmitPowerW: 5000.0f));
        Assert.True(occludedEngine.RegisterReceiver(1, receiverPos));

        var clearWorld = new VoxelWorld();
        var occludedWorld = new VoxelWorld();

        // Build a solid granite slab between Y=12 and Y=22 blocking the direct vertical path
        var granite = Voxel.CreateSolid(MaterialId.RockGranite);
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                for (int y = 12; y <= 22; y++)
                {
                    occludedWorld.SetVoxel(x, y, z, granite);
                }
            }
        }

        clearEngine.Tick(1, clearWorld);
        occludedEngine.Tick(1, occludedWorld);

        Assert.True(clearEngine.TryGetReceiver(1, out BeaconReceiverState clearRx));
        Assert.True(occludedEngine.TryGetReceiver(1, out BeaconReceiverState occludedRx));

        Assert.True(clearRx.SnrDb > occludedRx.SnrDb + 20.0f,
            $"Expected clear LOS SnrDb ({clearRx.SnrDb}) to significantly exceed occluded SnrDb ({occludedRx.SnrDb}).");
        Assert.True(clearRx.SignalStrength01 > occludedRx.SignalStrength01,
            $"Expected clear LOS SignalStrength01 ({clearRx.SignalStrength01}) > occluded ({occludedRx.SignalStrength01}).");
    }

    [Fact]
    public void Tick_FollowsInverseSquareDistanceAttenuation()
    {
        var engine = new OrbitalBeaconRelayEngine();
        Vector3 beaconPos = new(0.0f, 100.0f, 0.0f);

        // Use low transmit power so both receivers operate in the unsaturated sigmoid region
        Assert.True(engine.RegisterBeacon(1, beaconPos, transmitPowerW: 0.01f, frequencyHz: 2.4e9f));
        Assert.True(engine.RegisterReceiver(1, new Vector3(100.0f, 100.0f, 0.0f))); // r1 = 100m
        Assert.True(engine.RegisterReceiver(2, new Vector3(200.0f, 100.0f, 0.0f))); // r2 = 200m (2x distance -> -6.02 dB)

        engine.Tick(1, occlusionVolume: null);

        Assert.True(engine.TryGetReceiver(1, out BeaconReceiverState nearRx));
        Assert.True(engine.TryGetReceiver(2, out BeaconReceiverState farRx));

        float snrDropDb = nearRx.SnrDb - farRx.SnrDb;
        float expectedDropDb = 10.0f * MathF.Log10(4.0f); // 20 * log10(2) ≈ 6.0206 dB

        Assert.InRange(snrDropDb, expectedDropDb - 0.05f, expectedDropDb + 0.05f);
        Assert.True(nearRx.SignalStrength01 > farRx.SignalStrength01,
            $"Expected near SignalStrength01 ({nearRx.SignalStrength01}) > far ({farRx.SignalStrength01}).");
    }

    [Fact]
    public void TryTriangulateReceiver_WithFourNonCoplanarBeacons_ConvergesToTruePosition()
    {
        var engine = new OrbitalBeaconRelayEngine();
        Vector3 truePos = new(14.5f, 9.25f, -7.75f);

        // 4 non-coplanar beacons spanning 3D tetrahedron around receiver
        Assert.True(engine.RegisterBeacon(1, new Vector3(140.0f, 160.0f, 90.0f), transmitPowerW: 5000.0f));
        Assert.True(engine.RegisterBeacon(2, new Vector3(-125.0f, 145.0f, 105.0f), transmitPowerW: 5000.0f));
        Assert.True(engine.RegisterBeacon(3, new Vector3(15.0f, 180.0f, -155.0f), transmitPowerW: 5000.0f));
        Assert.True(engine.RegisterBeacon(4, new Vector3(35.0f, -75.0f, 25.0f), transmitPowerW: 5000.0f));
        Assert.True(engine.RegisterReceiver(1, truePos));

        for (ulong tick = 1; tick <= 30; tick++)
        {
            engine.Tick(tick, occlusionVolume: null);
        }

        bool ok = engine.TryTriangulateReceiver(1, out Vector3 estimatedPos);
        Assert.True(ok, "Expected receiver to achieve phase-lock and triangulate with 4 non-coplanar beacons.");

        float errorMeters = Vector3.Distance(truePos, estimatedPos);
        Assert.True(errorMeters < 0.5f,
            $"Expected triangulation error < 0.5m, got {errorMeters:F4}m (true={truePos}, est={estimatedPos}).");
    }

    [Fact]
    public void SteadyState1000Ticks_AgainstVoxelVolume_ZeroHeapAllocationAndZeroNaNs()
    {
        var engine = new OrbitalBeaconRelayEngine();
        var world = new VoxelWorld();

        // Populate partial voxel obstruction so RaymarchVoxelOpticalDepth exercises solid & air reads
        var sandstone = Voxel.CreateSolid(MaterialId.RockSandstone);
        for (int x = -4; x <= 4; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                world.SetVoxel(x, 20, z, sandstone);
            }
        }

        Assert.True(engine.RegisterBeacon(1, new Vector3(120.0f, 140.0f, 80.0f)));
        Assert.True(engine.RegisterBeacon(2, new Vector3(-110.0f, 130.0f, 90.0f)));
        Assert.True(engine.RegisterBeacon(3, new Vector3(10.0f, 155.0f, -135.0f)));
        Assert.True(engine.RegisterBeacon(4, new Vector3(25.0f, -55.0f, 15.0f)));

        Assert.True(engine.RegisterReceiver(1, new Vector3(8.0f, 6.0f, -4.0f)));
        Assert.True(engine.RegisterReceiver(2, new Vector3(-12.0f, 12.0f, 14.0f)));

        IVoxelVolume volume = world;

        // Warm-up to stabilize JIT, chunk lookups, and triangulation estimates
        for (ulong tick = 1; tick <= 60; tick++)
        {
            engine.Tick(tick, volume);
            _ = engine.TryTriangulateReceiver(1, out _);
            _ = engine.TryTriangulateReceiver(2, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong tick = 61; tick <= 1060; tick++)
        {
            engine.Tick(tick, volume);
            bool lock1 = engine.TryTriangulateReceiver(1, out Vector3 est1);
            bool lock2 = engine.TryTriangulateReceiver(2, out Vector3 est2);

            Assert.True(float.IsFinite(est1.X) && float.IsFinite(est1.Y) && float.IsFinite(est1.Z));
            Assert.True(float.IsFinite(est2.X) && float.IsFinite(est2.Y) && float.IsFinite(est2.Z));
            Assert.True(lock1 || lock2);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);

        foreach (ref readonly BeaconReceiverState rx in engine.Receivers)
        {
            Assert.True(float.IsFinite(rx.SignalStrength01));
            Assert.True(float.IsFinite(rx.PhaseLockQuality01));
            Assert.True(float.IsFinite(rx.SnrDb));
            Assert.True(float.IsFinite(rx.TriangulatedPos.X) && float.IsFinite(rx.TriangulatedPos.Y) && float.IsFinite(rx.TriangulatedPos.Z));
        }
    }
}
