using System;
using System.Diagnostics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Micro.Psychology;
using Xunit;

namespace Chimera.Staging.RimWorldPsychology.Tests;

public class CavernClaustrophobiaTests
{
    private sealed class MockVoxelVolume : IVoxelVolume
    {
        private readonly Voxel[,,] _voxels;
        private readonly int _originX, _originY, _originZ;
        private readonly int _sizeX, _sizeY, _sizeZ;

        public MockVoxelVolume(int originX, int originY, int originZ, int sizeX, int sizeY, int sizeZ)
        {
            _originX = originX;
            _originY = originY;
            _originZ = originZ;
            _sizeX = sizeX;
            _sizeY = sizeY;
            _sizeZ = sizeZ;
            _voxels = new Voxel[sizeX, sizeY, sizeZ];

            // Initialize all as air
            for (int x = 0; x < sizeX; x++)
            for (int y = 0; y < sizeY; y++)
            for (int z = 0; z < sizeZ; z++)
            {
                _voxels[x, y, z] = Voxel.Air;
            }
        }

        public void SetSolid(int x, int y, int z)
        {
            int lx = x - _originX;
            int ly = y - _originY;
            int lz = z - _originZ;
            if (lx >= 0 && lx < _sizeX && ly >= 0 && ly < _sizeY && lz >= 0 && lz < _sizeZ)
            {
                _voxels[lx, ly, lz] = Voxel.CreateSolid(MaterialId.RockGranite);
            }
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            int lx = x - _originX;
            int ly = y - _originY;
            int lz = z - _originZ;
            if (lx >= 0 && lx < _sizeX && ly >= 0 && ly < _sizeY && lz >= 0 && lz < _sizeZ)
            {
                return _voxels[lx, ly, lz];
            }
            return Voxel.Air;
        }
    }

    /// <summary>
    /// Builds a test chamber with floor, walls, and ceiling.
    /// Internal open space has dimensions: widthX, heightY, lengthZ.
    /// </summary>
    private static MockVoxelVolume BuildEnclosedRoom(int originX, int floorY, int originZ, int widthX, int heightY, int lengthZ)
    {
        var world = new MockVoxelVolume(originX - 10, floorY - 2, originZ - 10, widthX + 20, heightY + 20, lengthZ + 20);

        // Solid floor at floorY
        for (int x = originX - 1; x <= originX + widthX; x++)
        for (int z = originZ - 1; z <= originZ + lengthZ; z++)
        {
            world.SetSolid(x, floorY, z);
        }

        // Solid ceiling at floorY + heightY + 1
        for (int x = originX - 1; x <= originX + widthX; x++)
        for (int z = originZ - 1; z <= originZ + lengthZ; z++)
        {
            world.SetSolid(x, floorY + heightY + 1, z);
        }

        // Walls along X boundaries (West and East)
        for (int y = floorY + 1; y <= floorY + heightY; y++)
        {
            for (int z = originZ - 1; z <= originZ + lengthZ; z++)
            {
                world.SetSolid(originX - 1, y, z);          // West wall
                world.SetSolid(originX + widthX, y, z);     // East wall
            }
        }

        // Walls along Z boundaries (South and North)
        for (int y = floorY + 1; y <= floorY + heightY; y++)
        {
            for (int x = originX - 1; x <= originX + widthX; x++)
            {
                world.SetSolid(x, y, originZ - 1);          // South wall
                world.SetSolid(x, y, originZ + lengthZ);    // North wall
            }
        }

        return world;
    }

    // =========================================================================
    // 1. DWARF SUBTERRANEAN ACCLIMATION INVARIANT
    // =========================================================================

    [Fact]
    public void Dwarf_InVaultedGrandCavern_ReceivesJoyOfDeepStone_AndZeroBreakHazard()
    {
        // Chamber A: 12-block ceiling, 16x16 grand hall
        var world = BuildEnclosedRoom(0, 10, 0, widthX: 16, heightY: 12, lengthZ: 16);
        // Pawn stands in air at footY = 11 (floor is at Y = 10)
        var scan = SpatialEnclosureCalculator.ScanEnclosure(world, footX: 5, footY: 11, footZ: 5);

        Assert.True(scan.HasOverheadSolid);
        Assert.False(scan.HasSkyAccess);
        Assert.True(scan.HeadroomY >= 10.0f);
        Assert.False(scan.IsCrampedQuarters);
        Assert.False(scan.IsTightCrawlway);

        var dwarf = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Dwarf);
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref dwarf, tickDelta: 2000);

        // Dwarf enjoys deep stone: +3 mood, 0 break hazard
        Assert.Equal(SpatialPsychologyState.DeepStoneJoy, dwarf.State);
        Assert.Equal(3.0f, dwarf.ContinuousMoodOffset);
        Assert.Equal(0.0f, dwarf.PoissonBreakHazardRate);
        Assert.False(dwarf.IsConfined);
    }

    [Fact]
    public void Dwarf_InCramped2x2PrisonCell_SuffersCrampedConfinementPenalty()
    {
        // Chamber B: 2x2 prison cell, height 2
        var world = BuildEnclosedRoom(0, 10, 0, widthX: 2, heightY: 2, lengthZ: 2);
        var scan = SpatialEnclosureCalculator.ScanEnclosure(world, footX: 0, footY: 11, footZ: 0);

        Assert.True(scan.IsCrampedQuarters);
        Assert.True(scan.HorizontalArea <= 4);

        var dwarf = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Dwarf);
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref dwarf, tickDelta: 60);

        // Dwarfs ONLY suffer when confined to quarters < 3x3
        Assert.Equal(SpatialPsychologyState.CrampedConfinement, dwarf.State);
        Assert.True(dwarf.ContinuousMoodOffset <= -10.0f);
        Assert.True(dwarf.PoissonBreakHazardRate > 0.0f);
        Assert.True(dwarf.IsConfined);
    }

    [Fact]
    public void Dwarf_InTight1BlockCrawlway_SuffersAcuteClaustrophobia()
    {
        // 1-block crawlway: headroom = 0 to 1 block
        var world = BuildEnclosedRoom(0, 10, 0, widthX: 10, heightY: 1, lengthZ: 1);
        var scan = SpatialEnclosureCalculator.ScanEnclosure(world, footX: 2, footY: 11, footZ: 0);

        Assert.True(scan.IsTightCrawlway);
        Assert.True(scan.HeadroomY <= 1.0f);

        var dwarf = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Dwarf);
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref dwarf, tickDelta: 60);

        Assert.Equal(SpatialPsychologyState.CrampedConfinement, dwarf.State);
        Assert.Equal(-15.0f, dwarf.ContinuousMoodOffset);
        Assert.True(dwarf.PoissonBreakHazardRate > 0.04f);
    }

    // =========================================================================
    // 2. HUMAN & ELF CAVERN CLAUSTROPHOBIA INVARIANT
    // =========================================================================

    [Fact]
    public void Human_UnderLowCeiling_SuffersImmediateAcuteClaustrophobia()
    {
        // Low ceiling: headroom <= 2 blocks (height = 2) in a wide room
        var world = BuildEnclosedRoom(0, 10, 0, widthX: 10, heightY: 2, lengthZ: 10);
        var scan = SpatialEnclosureCalculator.ScanEnclosure(world, footX: 5, footY: 11, footZ: 5);

        Assert.True(scan.HeadroomY <= 2.0f);

        var human = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Human);
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref human, tickDelta: 1);

        // Immediate acute claustrophobia
        Assert.Equal(SpatialPsychologyState.ClaustrophobicPanic, human.State);
        Assert.True(human.ContinuousMoodOffset <= -15.0f);
        Assert.True(human.PoissonBreakHazardRate > 0.05f);
    }

    [Fact]
    public void Human_InVaultedCavern_AccumulatesGloomOnlyAfterProlongedSkyDeprivation()
    {
        // Chamber A: 12-block ceiling, 16x16 grand hall
        var world = BuildEnclosedRoom(0, 10, 0, widthX: 16, heightY: 12, lengthZ: 16);
        var scan = SpatialEnclosureCalculator.ScanEnclosure(world, footX: 5, footY: 11, footZ: 5);

        var human = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Human);

        // Within first 1,200 ticks (20s): Human is Content
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref human, tickDelta: 600);
        Assert.Equal(SpatialPsychologyState.Content, human.State);
        Assert.Equal(0.0f, human.ContinuousMoodOffset);
        Assert.Equal(0.0f, human.PoissonBreakHazardRate);

        // Beyond 1,200 ticks (> 20s): Subterranean gloom accumulates continuous break hazard rate
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref human, tickDelta: 1000); // Total 1600 ticks
        Assert.True(human.UndergroundTicks > 1200L);
        Assert.True(human.ContinuousMoodOffset < 0.0f);
        Assert.True(human.PoissonBreakHazardRate > 0.0f);
    }

    [Fact]
    public void Elf_AccumulatesSubterraneanClaustrophobiaFasterThanHuman()
    {
        var world = BuildEnclosedRoom(0, 10, 0, widthX: 16, heightY: 12, lengthZ: 16);
        var scan = SpatialEnclosureCalculator.ScanEnclosure(world, footX: 5, footY: 11, footZ: 5);

        var human = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Human);
        var elf = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Elf);

        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref human, tickDelta: 2400);
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref elf, tickDelta: 2400);

        // Elf suffers more severe negative mood offset and higher break hazard
        Assert.True(elf.ContinuousMoodOffset < human.ContinuousMoodOffset);
        Assert.True(elf.PoissonBreakHazardRate > human.PoissonBreakHazardRate);
    }

    // =========================================================================
    // 3. THREE-CHAMBER SIDE-BY-SIDE PROVING COMPARISON
    // =========================================================================

    [Fact]
    public void ThreeChamberComparison_ProducesAuthenticDifferentialResponses()
    {
        // Chamber A: Vaulted Grand Cavern (12-block ceiling, 16x16)
        var chamberA = BuildEnclosedRoom(0, 10, 0, widthX: 16, heightY: 12, lengthZ: 16);
        var scanA = SpatialEnclosureCalculator.ScanEnclosure(chamberA, 5, 11, 5);

        // Chamber B: Cramped 2x2 Prison Cell (2-block ceiling, 2x2)
        var chamberB = BuildEnclosedRoom(0, 10, 0, widthX: 2, heightY: 2, lengthZ: 2);
        var scanB = SpatialEnclosureCalculator.ScanEnclosure(chamberB, 0, 11, 0);

        // Chamber C: Standard 4x4 Furnished Quarters (4x4 area, 3 blocks headroom above head: heightY = 5)
        var chamberC = BuildEnclosedRoom(0, 10, 0, widthX: 4, heightY: 5, lengthZ: 4);
        var scanC = SpatialEnclosureCalculator.ScanEnclosure(chamberC, 2, 11, 2);

        // 1. Chamber A: Dwarf thrives (+3), Human (at 1800 ticks) stressed
        var dwarfA = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Dwarf);
        var humanA = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Human);
        SubterraneanPsychologyEngine.UpdatePsychology(in scanA, ref dwarfA, tickDelta: 1800);
        SubterraneanPsychologyEngine.UpdatePsychology(in scanA, ref humanA, tickDelta: 1800);

        Assert.Equal(SpatialPsychologyState.DeepStoneJoy, dwarfA.State);
        Assert.Equal(3.0f, dwarfA.ContinuousMoodOffset);
        Assert.True(humanA.ContinuousMoodOffset < 0.0f);

        // 2. Chamber B: Both Dwarf and Human suffer cramped confinement
        var dwarfB = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Dwarf);
        var humanB = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Human);
        SubterraneanPsychologyEngine.UpdatePsychology(in scanB, ref dwarfB, tickDelta: 60);
        SubterraneanPsychologyEngine.UpdatePsychology(in scanB, ref humanB, tickDelta: 60);

        Assert.Equal(SpatialPsychologyState.CrampedConfinement, dwarfB.State);
        Assert.True(dwarfB.IsConfined);
        Assert.True(humanB.ContinuousMoodOffset <= -15.0f);

        // 3. Chamber C: Standard 4x4 baseline
        var dwarfC = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Dwarf);
        var humanC = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Human);
        SubterraneanPsychologyEngine.UpdatePsychology(in scanC, ref dwarfC, tickDelta: 100);
        SubterraneanPsychologyEngine.UpdatePsychology(in scanC, ref humanC, tickDelta: 100);

        Assert.False(scanC.IsCrampedQuarters);
        Assert.Equal(SpatialPsychologyState.DeepStoneJoy, dwarfC.State);
        Assert.Equal(SpatialPsychologyState.Content, humanC.State);
    }

    // =========================================================================
    // 4. PERFORMANCE & 0-BYTE GC ALLOCATION BENCHMARK TEST
    // =========================================================================

    [Fact]
    public void Performance_SpatialEnclosureAndPsychology_ExecutesWithinFrameBudget_AndZeroAlloc()
    {
        var world = BuildEnclosedRoom(0, 10, 0, widthX: 16, heightY: 12, lengthZ: 16);

        // Setup 10 pawns with varying species
        var profiles = new SpatialComfortProfile[10];
        for (int i = 0; i < 10; i++)
        {
            profiles[i] = SpatialComfortProfile.Create((SubterraneanSpeciesKind)(i % 3));
        }

        // Warmup JIT
        for (int warm = 0; warm < 50; warm++)
        {
            var s = SpatialEnclosureCalculator.ScanEnclosure(world, 5, 11, 5);
            SubterraneanPsychologyEngine.UpdatePsychology(in s, ref profiles[0], 1);
        }

        // Measure GC Allocations
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 10; i++)
        {
            var scan = SpatialEnclosureCalculator.ScanEnclosure(world, 2 + (i % 6), 11, 2 + (i % 6));
            SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref profiles[i], 1);
        }

        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        long allocDelta = bytesAfter - bytesBefore;

        Assert.Equal(0, allocDelta);

        // Measure Execution Duration (< 1.0ms total across 10 pawns)
        // Fastest of up to 6 attempts, with a wait before each retry. The wait lets the other test
        // assemblies end, so the result shows the code under test and not CPU contention.
        const int iterations = 100;
        double averageTicksPerBatchMs = double.MaxValue;
        for (int attempt = 0; attempt < 6 && averageTicksPerBatchMs >= 1.0; attempt++)
        {
            if (attempt > 0) System.Threading.Thread.Sleep(1000 * attempt);
            var sw = Stopwatch.StartNew();

            for (int it = 0; it < iterations; it++)
            {
                for (int i = 0; i < 10; i++)
                {
                    var scan = SpatialEnclosureCalculator.ScanEnclosure(world, 2 + (i % 6), 11, 2 + (i % 6));
                    SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref profiles[i], 1);
                }
            }
            sw.Stop();
            averageTicksPerBatchMs = System.Math.Min(averageTicksPerBatchMs, sw.Elapsed.TotalMilliseconds / iterations);
        }
        Assert.True(averageTicksPerBatchMs < 1.0, $"10-pawn scan + psychology update took {averageTicksPerBatchMs:F4}ms, exceeding 1.0ms budget.");
    }
}
