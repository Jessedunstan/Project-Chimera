using System;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class TectonicSeismicGridEngineTests
{
    [Fact]
    public void InjectCrustalImpulse_AndTick_PropagatesWaveToNeighborsDecaysAndLogsTremorEvent()
    {
        var engine = new TectonicSeismicGridEngine(
            gridSize: TectonicSeismicGridEngine.GridSize32,
            cellSizeMeters: TectonicSeismicGridEngine.DefaultCellSizeMeters,
            gridOriginWorld: Vector3.Zero);

        Vector3 epicenter = engine.GridToWorldCenter(16, 16, 0.0f);
        Vector3 distantNeighbor = engine.GridToWorldCenter(19, 16, 0.0f); // 3 cells (48m) away, outside 5-point stencil

        engine.InjectCrustalImpulse(epicenter, energyJoules: 5.0e7f, tick: 1);

        // Immediately after injection (before Tick), 3-cell-away neighbor has 0 acceleration
        float preTickNeighborAccel = engine.SampleGroundAcceleration(distantNeighbor);
        Assert.Equal(0.0f, preTickNeighborAccel);

        // Advance wave propagation across multiple ticks so elastic wave reaches 3 cells away
        float maxNeighborAccel = 0.0f;
        for (ulong t = 2; t <= 40; t++)
        {
            engine.Tick(t, voxelWorld: null, enableCaveInCoupling: false);
            float accel = engine.SampleGroundAcceleration(distantNeighbor);
            if (accel > maxNeighborAccel)
            {
                maxNeighborAccel = accel;
            }
        }

        Assert.True(maxNeighborAccel > 0.01f,
            $"Expected seismic wave propagation to raise ground acceleration at neighboring cell, peak was {maxNeighborAccel}.");

        float peakAccelAfterPropagation = engine.PeakGroundAccelerationMs2;
        float peakAmpAfterPropagation = engine.PeakWaveAmplitude;

        // Advance 600 more ticks without new impulses -> anelastic damping & boundary sponge attenuate energy
        for (ulong t = 41; t <= 640; t++)
        {
            engine.Tick(t, voxelWorld: null, enableCaveInCoupling: false);
        }

        Assert.True(engine.PeakGroundAccelerationMs2 < peakAccelAfterPropagation * 0.1f,
            $"Expected ground acceleration to decay via damping (was {peakAccelAfterPropagation}, now {engine.PeakGroundAccelerationMs2}).");
        Assert.True(engine.PeakWaveAmplitude < peakAmpAfterPropagation * 0.1f,
            $"Expected wave amplitude to decay via damping (was {peakAmpAfterPropagation}, now {engine.PeakWaveAmplitude}).");

        TectonicSeismicSnapshot snapshot = engine.GetSnapshot();
        Assert.True(snapshot.TotalTremorEvents >= 1);
        Assert.True(snapshot.RecentEventCount >= 1);

        SeismicTremorEvent evt = snapshot.RecentEvents[0];
        Assert.Equal(epicenter, evt.Epicenter);
        Assert.True(evt.MagnitudeMw > 0.0f);
        Assert.True(evt.PeakAcceleration > 0.0f);
        Assert.Equal(1UL, evt.TickIndex);
    }

    [Fact]
    public void HighCrustalShear_CouplesWithVoxelWorldAndTriggersDfStructuralIntegrityCaveIns()
    {
        var engine = new TectonicSeismicGridEngine(
            gridSize: TectonicSeismicGridEngine.GridSize32,
            cellSizeMeters: TectonicSeismicGridEngine.DefaultCellSizeMeters,
            gridOriginWorld: Vector3.Zero);

        var world = new VoxelWorld();

        // Build a cavern centered around GridToWorldCenter(16, 16, 5.0f) -> (8, 5, 8)
        // Solid granite floor at Y = 0
        var granite = Voxel.CreateSolid(MaterialId.RockGranite);
        var sandstone = Voxel.CreateSolid(MaterialId.RockSandstone);

        for (int x = 2; x <= 14; x++)
        {
            for (int z = 2; z <= 14; z++)
            {
                world.SetVoxel(x, 0, z, granite);
            }
        }

        // Grounded granite pillar at X = 5, Z = 8 from Y = 0..6
        for (int y = 0; y <= 6; y++)
        {
            world.SetVoxel(5, y, 8, granite);
        }

        // Structurally sound sandstone cantilever beam extending from pillar (X=5) to X=10 at Y=6
        // Max unsupported span of Sandstone is ~6.8m, so distances 1..5 are stable before seismic shear!
        for (int x = 6; x <= 10; x++)
        {
            world.SetVoxel(x, 6, 8, sandstone);
        }
        world.SetVoxel(9, 6, 7, sandstone);
        world.SetVoxel(9, 6, 9, sandstone);

        // Verify the cavern ceiling is structurally intact before the seismic rupture
        Span<DfCaveInEvent> preCheckEvents = stackalloc DfCaveInEvent[16];
        int preCaveIns = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(world, 8, 5, 8, preCheckEvents, scanRadius: 6, scanHeight: 14);
        Assert.Equal(0, preCaveIns);
        Assert.Equal(MaterialId.RockSandstone, world.GetVoxel(8, 6, 8).Material);
        Assert.Equal(MaterialId.RockSandstone, world.GetVoxel(9, 6, 8).Material);

        // Inject extreme crustal impulse directly under the cavern keystone (8, 5, 8) exceeding 2.4 MPa fracture threshold
        Vector3 cellCenter = engine.GridToWorldCenter(16, 16, 5.0f);
        engine.InjectCrustalImpulse(cellCenter, energyJoules: 1.0e9f, tick: 1);

        int caveInsTriggered = 0;
        for (ulong t = 2; t <= 20; t++)
        {
            caveInsTriggered += engine.Tick(t, world, enableCaveInCoupling: true);
        }

        Assert.True(caveInsTriggered >= 5,
            $"Expected seismic shear fracture + DfStructuralIntegrityScanner cave-in cascade >= 5 voxels, got {caveInsTriggered}.");
        Assert.True(engine.TotalCaveInsTriggered >= 5);

        // Keystone at (8, 6, 8) fractured to air; disconnected cantilever blocks fell to cavern floor Y = 1
        Assert.True(world.GetVoxel(8, 6, 8).IsAir, "Seismic keystone at (8,6,8) should have fractured.");
        Assert.True(world.GetVoxel(9, 6, 8).IsAir, "Unsupported ceiling block (9,6,8) should have collapsed.");
        Assert.True(world.GetVoxel(10, 6, 8).IsAir, "Unsupported ceiling block (10,6,8) should have collapsed.");
        Assert.Equal(MaterialId.RockSandstone, world.GetVoxel(9, 1, 8).Material);
        Assert.Equal(MaterialId.RockSandstone, world.GetVoxel(10, 1, 8).Material);
    }

    [Fact]
    public void SteadyState1000Ticks_ZeroHeapAllocationAndZeroNaNs()
    {
        var engine = new TectonicSeismicGridEngine(
            gridSize: TectonicSeismicGridEngine.GridSize32,
            cellSizeMeters: TectonicSeismicGridEngine.DefaultCellSizeMeters,
            gridOriginWorld: Vector3.Zero);

        Vector3 pulsePos = engine.GridToWorldCenter(16, 16, 0.0f);
        Vector3 probePos = engine.GridToWorldCenter(18, 17, 0.0f);

        // Warm-up (sub-fracture impulses + wave ticks + snapshot polling)
        for (ulong t = 1; t <= 60; t++)
        {
            if (t % 20 == 1)
            {
                engine.InjectCrustalImpulse(pulsePos, energyJoules: 1.0e6f, tick: t);
            }
            engine.Tick(t, voxelWorld: null, enableCaveInCoupling: false);
            _ = engine.SampleGroundAcceleration(probePos);
            _ = engine.GetSnapshot();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            if (t % 120 == 0)
            {
                engine.InjectCrustalImpulse(pulsePos, energyJoules: 1.0e6f, tick: t);
            }

            engine.Tick(t, voxelWorld: null, enableCaveInCoupling: false);
            float accel = engine.SampleGroundAcceleration(probePos);
            TectonicSeismicSnapshot snap = engine.GetSnapshot();
            float snapAccel = snap.SampleGroundAcceleration(probePos);

            Assert.True(float.IsFinite(accel));
            Assert.True(float.IsFinite(snapAccel));
            Assert.True(float.IsFinite(snap.PeakWaveAmplitude));
            Assert.True(float.IsFinite(snap.PeakShearStressPa));
            Assert.True(float.IsFinite(snap.PeakGroundAccelerationMs2));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);

        for (int z = 0; z < engine.GridSize; z++)
        {
            for (int x = 0; x < engine.GridSize; x++)
            {
                ref readonly CrustalStressCell cell = ref engine.GetCell(x, z);
                Assert.True(float.IsFinite(cell.ShearStressPa));
                Assert.True(float.IsFinite(cell.WaveAmplitude));
                Assert.True(float.IsFinite(cell.WaveVelocity));
            }
        }
    }
}
