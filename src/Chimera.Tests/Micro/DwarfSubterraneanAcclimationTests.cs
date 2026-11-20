using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class DwarfSubterraneanAcclimationTests
{
    private sealed class MockVoxelVolume : IVoxelVolume
    {
        private readonly Voxel[,,] _voxels;
        private readonly int _originX, _originY, _originZ;
        private readonly int _dimX, _dimY, _dimZ;

        public MockVoxelVolume(int originX, int originY, int originZ, int dimX, int dimY, int dimZ)
        {
            _originX = originX;
            _originY = originY;
            _originZ = originZ;
            _dimX = dimX;
            _dimY = dimY;
            _dimZ = dimZ;
            _voxels = new Voxel[dimX, dimY, dimZ];
        }

        public void Fill(Voxel voxel)
        {
            for (int x = 0; x < _dimX; x++)
                for (int y = 0; y < _dimY; y++)
                    for (int z = 0; z < _dimZ; z++)
                        _voxels[x, y, z] = voxel;
        }

        public void SetVoxel(int x, int y, int z, Voxel voxel)
        {
            int lx = x - _originX;
            int ly = y - _originY;
            int lz = z - _originZ;
            if (lx >= 0 && lx < _dimX && ly >= 0 && ly < _dimY && lz >= 0 && lz < _dimZ)
            {
                _voxels[lx, ly, lz] = voxel;
            }
        }

        public Voxel GetVoxel(int x, int y, int z)
        {
            int lx = x - _originX;
            int ly = y - _originY;
            int lz = z - _originZ;
            if (lx >= 0 && lx < _dimX && ly >= 0 && ly < _dimY && lz >= 0 && lz < _dimZ)
            {
                return _voxels[lx, ly, lz];
            }
            return Voxel.Air;
        }
    }

    [Fact]
    public void Dwarf_InVaultedCavern_MustGainDeepStoneJoyAndZeroCabinFever()
    {
        // 1. Build a 10x10x10 vaulted stone cavern with solid granite roof
        var world = new MockVoxelVolume(-10, 0, -10, 20, 20, 20);
        // Granite floor at Y=0, Granite roof at Y=12
        for (int x = -10; x < 10; x++)
        {
            for (int z = -10; z < 10; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
                world.SetVoxel(x, 12, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        var scan = SpatialEnclosureCalculator.ScanEnclosure(world, 0, 1, 0);
        Assert.True(scan.HasOverheadSolid);
        Assert.False(scan.IsCrampedQuarters);
        Assert.False(scan.IsTightCrawlway);

        var profile = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Dwarf);
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref profile, 60);

        Assert.Equal(SpatialPsychologyState.DeepStoneJoy, profile.State);
        Assert.Equal(SubterraneanPsychologyEngine.DwarfDeepStoneJoyMood, profile.ContinuousMoodOffset);
        Assert.Equal(0.0f, profile.PoissonBreakHazardRate);

        // Verify in PawnNeedTracker
        var needs = new PawnNeedTracker(101, SubterraneanSpeciesKind.Dwarf);
        needs.IsIndoors = true;
        needs.UpdateSpatialPsychology(in scan, 60);
        needs.StepSimulationTicks(60, 1);

        float totalOffset = needs.CalculateTotalNeedMoodOffset(out _, out _, out _, out _, out _, out float cabinFeverOffset, out _);
        Assert.Equal(SubterraneanPsychologyEngine.DwarfDeepStoneJoyMood, cabinFeverOffset);
        Assert.Equal(1.0f, needs.OutdoorsExposure); // Satiated by deep stone
    }

    [Fact]
    public void Dwarf_InCrampedQuarterOr1BlockCrawlway_MustSufferConfinementPenalty()
    {
        // 1. 2x2 prison cell with 4-block high ceiling (Cramped Quarters)
        var world = new MockVoxelVolume(-5, 0, -5, 10, 10, 10);
        world.Fill(Voxel.CreateSolid(MaterialId.RockGranite));
        // Carve 2x2 air cell from X=0..1, Z=0..1, Y=1..5 (headroom 4 blocks)
        for (int x = 0; x <= 1; x++)
            for (int z = 0; z <= 1; z++)
                for (int y = 1; y <= 5; y++)
                    world.SetVoxel(x, y, z, Voxel.Air);

        var scan = SpatialEnclosureCalculator.ScanEnclosure(world, 0, 1, 0);
        Assert.True(scan.IsCrampedQuarters);
        Assert.False(scan.IsTightCrawlway);

        var profile = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Dwarf);
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref profile, 60);

        Assert.Equal(SpatialPsychologyState.CrampedConfinement, profile.State);
        Assert.Equal(SubterraneanPsychologyEngine.CrampedCellPenaltyMood, profile.ContinuousMoodOffset);
        Assert.True(profile.IsConfined);

        // 2. 1-block crawlway (Tight Crawlway: headroom <= 1 block)
        var crawlWorld = new MockVoxelVolume(-5, 0, -5, 10, 10, 10);
        crawlWorld.Fill(Voxel.CreateSolid(MaterialId.RockGranite));
        // Carve 1x5 air tunnel only 1 block high: Y=1 is air, Y=2 is solid granite ceiling
        for (int z = -2; z <= 2; z++)
            crawlWorld.SetVoxel(0, 1, z, Voxel.Air);

        var crawlScan = SpatialEnclosureCalculator.ScanEnclosure(crawlWorld, 0, 1, 0);
        Assert.True(crawlScan.IsTightCrawlway);

        var crawlProfile = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Dwarf);
        SubterraneanPsychologyEngine.UpdatePsychology(in crawlScan, ref crawlProfile, 60);

        Assert.Equal(SpatialPsychologyState.CrampedConfinement, crawlProfile.State);
        Assert.Equal(SubterraneanPsychologyEngine.TightCrawlwayPenaltyMood, crawlProfile.ContinuousMoodOffset);
        Assert.True(crawlProfile.IsConfined);
    }

    [Fact]
    public void Human_UnderLowHeadroomOrSkyDeprived_MustSufferClaustrophobia()
    {
        // 5x5 room with low ceiling (Headroom = 2 blocks, Y=1..2 air, Y=3 granite roof)
        var world = new MockVoxelVolume(-5, 0, -5, 10, 10, 10);
        world.Fill(Voxel.CreateSolid(MaterialId.RockGranite));
        for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                for (int y = 1; y <= 2; y++)
                    world.SetVoxel(x, y, z, Voxel.Air);

        var scan = SpatialEnclosureCalculator.ScanEnclosure(world, 0, 1, 0);
        Assert.True(scan.HeadroomY <= 2.0f);
        Assert.False(scan.IsCrampedQuarters);

        var humanProfile = SpatialComfortProfile.Create(SubterraneanSpeciesKind.Human);
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref humanProfile, 60);

        Assert.Equal(SpatialPsychologyState.ClaustrophobicPanic, humanProfile.State);
        Assert.True(humanProfile.ContinuousMoodOffset <= -15.0f);
        Assert.True(humanProfile.PoissonBreakHazardRate > 0.05f);
    }

    [Fact]
    public void SpatialEnclosureCalculator_MustHave0ByteAllocationsInInnerLoop()
    {
        var world = new MockVoxelVolume(-10, 0, -10, 20, 20, 20);
        world.SetVoxel(0, 0, 0, Voxel.CreateSolid(MaterialId.RockGranite));

        // Warm up JIT
        for (int i = 0; i < 10; i++)
        {
            var warmup = SpatialEnclosureCalculator.ScanEnclosure(world, 0, 1, 0);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            var scan = SpatialEnclosureCalculator.ScanEnclosure(world, 0, 1, 0);
        }
        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, afterAlloc - beforeAlloc);
    }
}
