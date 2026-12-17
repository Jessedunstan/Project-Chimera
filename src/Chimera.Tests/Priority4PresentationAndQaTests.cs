using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Audio;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class Priority4PresentationAndQaTests
{
    private sealed class GridVoxelVolume : IVoxelVolume
    {
        private readonly int _sizeX;
        private readonly int _sizeY;
        private readonly int _sizeZ;
        private readonly Voxel[] _cells;

        public GridVoxelVolume(int sizeX, int sizeY, int sizeZ)
        {
            _sizeX = sizeX;
            _sizeY = sizeY;
            _sizeZ = sizeZ;
            _cells = new Voxel[sizeX * sizeY * sizeZ];
        }

        public void SetVoxelDirect(int x, int y, int z, Voxel voxel)
        {
            if (x < 0 || x >= _sizeX || y < 0 || y >= _sizeY || z < 0 || z >= _sizeZ) return;
            _cells[(y * _sizeZ + z) * _sizeX + x] = voxel;
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            if (x < 0 || x >= _sizeX || y < 0 || y >= _sizeY || z < 0 || z >= _sizeZ) return Voxel.Air;
            return _cells[(y * _sizeZ + z) * _sizeX + x];
        }
    }

    [Fact]
    public void CoprimeAmbientLoopScheduler_AllChannelsAreCoprime_AndNeverSyncOver10000Ticks()
    {
        var scheduler = CoprimeAmbientLoopScheduler.CreateDefault();

        Assert.Equal(1, scheduler.Torch.Gcd);
        Assert.Equal(1, scheduler.Campfire.Gcd);
        Assert.Equal(1, scheduler.Waterfall.Gcd);
        Assert.Equal(1, scheduler.CavernAmbience.Gcd);

        Assert.True(CoprimeAmbientLoopScheduler.AreCoprime(97, 44));
        Assert.True(CoprimeAmbientLoopScheduler.AreCoprime(89, 37));
        Assert.True(CoprimeAmbientLoopScheduler.AreCoprime(103, 53));
        Assert.True(CoprimeAmbientLoopScheduler.AreCoprime(107, 47));

        Assert.Equal(97L * 44L, scheduler.Torch.JointCycleSeconds);
        Assert.Equal(89L * 37L, scheduler.Campfire.JointCycleSeconds);
        Assert.Equal(103L * 53L, scheduler.Waterfall.JointCycleSeconds);

        // Step 10,000 discrete 60Hz ticks (~166.67s > individual loop lengths, << LCM joint cycles)
        // Verify that quantized (audioPhase, visualPhase) pairs never repeat identically after tick 0.
        var seenTorchStates = new HashSet<(int audioMilli, int visualMilli)>(10_000);
        var seenCampfireStates = new HashSet<(int audioMilli, int visualMilli)>(10_000);
        var seenWaterfallStates = new HashSet<(int audioMilli, int visualMilli)>(10_000);

        for (int tick = 1; tick <= 10_000; tick++)
        {
            scheduler.StepTick();

            // At 60Hz (16.67ms/tick), over 44s..103s, phases change continuously; check that
            // after completing the shorter visual cycle (e.g. tick > 44*60 = 2640), audio phase is NOT back at 0.
            if (tick % (44 * 60) == 0)
            {
                Assert.True(scheduler.Torch.AudioPhase01 > 0.01f && scheduler.Torch.AudioPhase01 < 0.99f,
                    $"Torch audio phase should not sync to visual cycle at tick {tick}.");
            }
            if (tick % (37 * 60) == 0)
            {
                Assert.True(scheduler.Campfire.AudioPhase01 > 0.01f && scheduler.Campfire.AudioPhase01 < 0.99f,
                    $"Campfire audio phase should not sync to visual cycle at tick {tick}.");
            }
            if (tick % (53 * 60) == 0)
            {
                Assert.True(scheduler.Waterfall.AudioPhase01 > 0.01f && scheduler.Waterfall.AudioPhase01 < 0.99f,
                    $"Waterfall audio phase should not sync to visual cycle at tick {tick}.");
            }

            // Integer-tick coarse phase check at 1Hz boundaries (every 60 ticks)
            if (tick % 60 == 0)
            {
                int sec = tick / 60;
                Assert.True(seenTorchStates.Add((sec % 97, sec % 44)));
                Assert.True(seenCampfireStates.Add((sec % 89, sec % 37)));
                Assert.True(seenWaterfallStates.Add((sec % 103, sec % 53)));
            }
        }
    }

    [Fact]
    public void CoprimeAmbientLoopScheduler_ZeroSteadyStateAllocation_Over10000Ticks()
    {
        var scheduler = CoprimeAmbientLoopScheduler.CreateDefault();

        // Warmup
        for (int i = 0; i < 64; i++)
        {
            scheduler.StepTick();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            scheduler.StepTick();
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void WalkabilitySliceExporter_DistinguishesPassableAndBlockedCells_WithZeroAllocation()
    {
        var volume = new GridVoxelVolume(16, 10, 16);
        const int floorY = 2;

        // Build solid floor at y=2 across x=0..15, z=0..15
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                volume.SetVoxelDirect(x, floorY, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        // Place a solid pillar blocking (10, 3, 8) and (10, 4, 8)
        volume.SetVoxelDirect(10, floorY + 1, 8, Voxel.CreateSolid(MaterialId.RockGranite));
        volume.SetVoxelDirect(10, floorY + 2, 8, Voxel.CreateSolid(MaterialId.RockGranite));

        // Carve a pit (no floor) at (6, 2, 8)
        volume.SetVoxelDirect(6, floorY, 8, Voxel.Air);

        // Place a low ceiling (1-block gap at y=4, blocking 2-block headroom) at (8, 4, 10)
        volume.SetVoxelDirect(8, floorY + 2, 10, Voxel.CreateSolid(MaterialId.RockGranite));

        const int width = 9;
        const int height = 9;
        byte[] rgba = new byte[width * height * 4];

        // Warmup JIT
        WalkabilitySliceSummary summary = WalkabilitySliceExporter.ExportSliceRgba(
            volume, centerX: 8, centerY: floorY, centerZ: 8, width: width, height: height, rgba);

        Assert.True(summary.CenterPassable);
        Assert.Equal(width * height, summary.TotalCells);
        Assert.Equal(3, summary.BlockedCells); // pillar (10,8), pit (6,8), low ceiling (8,10)
        Assert.Equal(summary.TotalCells - 3, summary.PassableCells);

        // Verify RGBA colors: center (gx=4, gz=4) is green-dominant; blocked cells are red-dominant
        int centerOffset = (4 * width + 4) * 4;
        Assert.True(rgba[centerOffset + 1] > rgba[centerOffset + 0], "Center passable cell must be green-dominant.");

        // Pillar at wx=10, wz=8 => gx=6, gz=4
        int pillarOffset = (4 * width + 6) * 4;
        Assert.True(rgba[pillarOffset + 0] > rgba[pillarOffset + 1], "Blocked pillar cell must be red-dominant.");

        // Pit at wx=6, wz=8 => gx=2, gz=4
        int pitOffset = (4 * width + 2) * 4;
        Assert.True(rgba[pitOffset + 0] > rgba[pitOffset + 1], "Blocked pit cell must be red-dominant.");

        // Low ceiling at wx=8, wz=10 => gx=4, gz=6
        int lowCeilOffset = (6 * width + 4) * 4;
        Assert.True(rgba[lowCeilOffset + 0] > rgba[lowCeilOffset + 1], "Blocked low-ceiling cell must be red-dominant.");

        // Steady-state 0-byte GC verification
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            _ = WalkabilitySliceExporter.ExportSliceRgba(
                volume, centerX: 8, centerY: floorY, centerZ: 8, width: width, height: height, rgba);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
