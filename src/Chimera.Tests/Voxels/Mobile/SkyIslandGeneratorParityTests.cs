namespace Chimera.Tests.Voxels.Mobile;

using System;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

/// <summary>The sky archipelago stamp gives the same voxels after the shape rule moved to shared functions.</summary>
public class SkyIslandGeneratorParityTests
{
    private const ulong TestSeed = 0x3249654F4F44954UL;
    private readonly ITestOutputHelper _out;
    public SkyIslandGeneratorParityTests(ITestOutputHelper output) => _out = output;

    internal static ulong ChunkChecksum(ulong seed, int cx, int cy, int cz)
    {
        var chunk = new VoxelChunk(new ChunkCoord(cx, cy, cz));
        SkyArchipelagoGenerator.PopulateChunk(chunk, seed);
        ulong h = 1469598103934665603UL;
        for (int y = 0; y < VoxelChunk.SizeY; y++)
            for (int z = 0; z < VoxelChunk.SizeZ; z++)
                for (int x = 0; x < VoxelChunk.SizeX; x++)
                {
                    h ^= (ulong)chunk.GetVoxel(x, y, z).Material;
                    h *= 1099511628211UL;
                }
        return h;
    }

    internal static ulong AreaChecksum(ulong seed)
    {
        ulong h = 0;
        int nonEmpty = 0;
        for (int cx = -8; cx <= 8; cx++)
            for (int cy = 5; cy <= 14; cy++)
                for (int cz = -8; cz <= 8; cz++)
                {
                    ulong c = ChunkChecksum(seed, cx, cy, cz);
                    h = (h * 31UL) ^ c;
                }
        return h;
    }

    /// <summary>Checksums of the stamp before the refactor (commit c72da9a), 2,890 chunks around the origin.</summary>
    [Fact]
    public void Stamp_GivesTheSameVoxels_AsBeforeTheRefactor()
    {
        Assert.Equal(0x28B53AF023ABFC8DUL, AreaChecksum(TestSeed));
        Assert.Equal(0xA5B464476EBDB5B1UL, AreaChecksum(42UL));
    }

    /// <summary>The broad column test sees every stamped island voxel (no chunk needed).</summary>
    [Fact]
    public void AnchoredIslandOverlapsColumn_CoversEveryStampedVoxel()
    {
        int solids = 0;
        for (int cx = -4; cx <= 4; cx++)
            for (int cy = 7; cy <= 13; cy++)
                for (int cz = -4; cz <= 4; cz++)
                {
                    var chunk = new VoxelChunk(new ChunkCoord(cx, cy, cz));
                    SkyArchipelagoGenerator.PopulateChunk(chunk, TestSeed);
                    for (int y = 0; y < VoxelChunk.SizeY; y++)
                        for (int z = 0; z < VoxelChunk.SizeZ; z++)
                            for (int x = 0; x < VoxelChunk.SizeX; x++)
                            {
                                if (!chunk.GetVoxel(x, y, z).IsSolid) continue;
                                int wx = (cx * 16) + x, wy = (cy * 16) + y, wz = (cz * 16) + z;
                                solids++;
                                Assert.True(SkyArchipelagoGenerator.AnchoredIslandOverlapsColumn(TestSeed, wx, wz, wy, wy), $"voxel ({wx}, {wy}, {wz})");
                            }
                }
        Assert.True(solids > 1000, $"only {solids} island voxels in the test area");
        _out.WriteLine($"{solids} stamped island voxels checked");
    }
}
