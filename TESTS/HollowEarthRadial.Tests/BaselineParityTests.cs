using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Chimera.Staging.HollowEarthRadial;
using Xunit;

namespace HollowEarthRadial.Tests;

public sealed class BaselineParityTests
{
    [Fact]
    public void SeedMirror_ParsesCanonicalTestSeed_Deterministically()
    {
        ulong parsed = HollowEarthSeedMirror.ParseOrHashSeed(HollowEarthSeedMirror.TestSeedText);
        Assert.Equal(HollowEarthSeedMirror.CanonicalTestSeed, parsed);
        Assert.Equal(0x03249654F4F44954UL, parsed);

        ulong subA1 = HollowEarthSeedMirror.DeriveSubSeed(parsed, "hollow_shell"u8);
        ulong subA2 = HollowEarthSeedMirror.DeriveSubSeed(parsed, "hollow_shell"u8);
        ulong subB = HollowEarthSeedMirror.DeriveSubSeed(parsed, "dragon_sun"u8);

        Assert.Equal(subA1, subA2);
        Assert.NotEqual(subA1, subB);
    }

    [Fact]
    public void CreateBaselineWorld_ProducesDeterministicIdenticalWorldsAndTickReceipts()
    {
        var mirrorA = new HollowEarthSeedMirror();
        var mirrorB = new HollowEarthSeedMirror();

        HollowEarthBaselineWorld worldA = mirrorA.CreateBaselineWorld();
        HollowEarthBaselineWorld worldB = mirrorB.CreateBaselineWorld();

        Assert.Equal(HollowEarthSeedMirror.CanonicalTestSeed, worldA.Seed);
        Assert.Equal(worldA.World.ChunkCount, worldB.World.ChunkCount);
        Assert.True(worldA.World.ChunkCount > 0);

        BaselineTickReceipt receiptA0 = mirrorA.VerifyBaselineTick(0);
        BaselineTickReceipt receiptB0 = mirrorB.VerifyBaselineTick(0);

        Assert.Equal(receiptA0, receiptB0);
        Assert.True(receiptA0.RemeshedChunks > 0);
        Assert.True(receiptA0.TotalVertices > 0);
        Assert.True(receiptA0.TotalIndices > 0);
        Assert.Equal(0, receiptA0.TotalIndices % 3);

        BaselineTickReceipt receiptA1 = mirrorA.VerifyBaselineTick(1);
        BaselineTickReceipt receiptB1 = mirrorB.VerifyBaselineTick(1);
        Assert.Equal(receiptA1, receiptB1);
        Assert.Equal(0, receiptA1.RemeshedChunks);
    }

    [Fact]
    public void VoxelWorld_ReadWrite_PreservesVoxelMaterialAndFlags()
    {
        var mirror = new HollowEarthSeedMirror();
        HollowEarthBaselineWorld baseline = mirror.CreateBaselineWorld(new ChunkCoord(0, 0, 0), new ChunkCoord(0, 0, 0));

        var granite = new Voxel(MaterialId.RockGranite, temperatureK: 300, flags: VoxelFlags.Solid);
        Assert.True(baseline.World.SetVoxel(4, 5, 6, granite));

        Voxel readBack = baseline.World.GetVoxel(4, 5, 6);
        Assert.True(readBack.IsSolid);
        Assert.Equal(MaterialId.RockGranite, readBack.Material);
        Assert.Equal((ushort)300, readBack.TemperatureK);

        Assert.True(baseline.World.SetVoxel(4, 5, 6, Voxel.Air));
        Voxel airReadBack = baseline.World.GetVoxel(4, 5, 6);
        Assert.True(airReadBack.IsAir);
    }

    [Fact]
    public void DualContourMesher_SmokeTest_GeneratesValidTrianglesAndZeroSteadyStateAlloc()
    {
        var mirror = new HollowEarthSeedMirror();
        HollowEarthBaselineWorld baseline = mirror.CreateBaselineWorld(new ChunkCoord(0, 0, 0), new ChunkCoord(0, 0, 0));

        // Clear chunk (0,0,0) and write a deterministic 4x4x4 granite block for clean smoke verification
        for (int z = 0; z < VoxelChunk.SizeZ; z++)
        {
            for (int y = 0; y < VoxelChunk.SizeY; y++)
            {
                for (int x = 0; x < VoxelChunk.SizeX; x++)
                {
                    Voxel v = (x >= 4 && x < 8 && y >= 4 && y < 8 && z >= 4 && z < 8)
                        ? new Voxel(MaterialId.RockGranite)
                        : Voxel.Air;
                    baseline.World.SetVoxel(x, y, z, v);
                }
            }
        }

        // Warm up mesher & pool buffers
        BaselineTickReceipt warmReceipt = HollowEarthSeedMirror.VerifyBaselineTick(baseline, 0);
        Assert.True(warmReceipt.TotalVertices > 0);
        Assert.True(warmReceipt.TotalIndices > 0);
        Assert.Equal(0, warmReceipt.TotalIndices % 3);

        // Steady-state tick verification must allocate 0 bytes
        ulong lastTick = 0;
        ulong hashAccumulator = 0;
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong tick = 1; tick <= 60; tick++)
        {
            BaselineTickReceipt r = HollowEarthSeedMirror.VerifyBaselineTick(baseline, tick);
            lastTick = r.MicroTickIndex;
            hashAccumulator ^= r.StateHash;
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(60UL, lastTick);
        Assert.NotEqual(0UL, hashAccumulator);
        Assert.Equal(0L, gcAfter - gcBefore);
    }
}
