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

    [Fact]
    public void TryResolveSafeDeckArrival_LandsOnSolidDeckWithHeadroom_AndPrioritizesOverheadIsland()
    {
        var world = new VoxelWorld();
        for (int cx = -6; cx <= 6; cx++)
            for (int cy = 6; cy <= 14; cy++)
                for (int cz = -6; cz <= 6; cz++)
                {
                    var chunk = world.GetOrCreateChunk(new ChunkCoord(cx, cy, cz));
                    SkyArchipelagoGenerator.PopulateChunk(chunk, TestSeed);
                }

        // 1. From sea level near origin, resolves a solid island deck with 2-block air headroom
        Assert.True(SkyArchipelagoGenerator.TryResolveSafeDeckArrival(TestSeed, 470f, -345f, out var feet, world));
        int fx = (int)MathF.Floor(feet.X);
        int fy = (int)MathF.Floor(feet.Y);
        int fz = (int)MathF.Floor(feet.Z);

        // Prewarm the resolved island chunks if outside [-6..6]
        int icx = (int)MathF.Floor(fx / 16.0f);
        int icy = (int)MathF.Floor(fy / 16.0f);
        int icz = (int)MathF.Floor(fz / 16.0f);
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var coord = new ChunkCoord(icx + dx, icy + dy, icz + dz);
                    if (!world.TryGetChunk(coord, out _))
                    {
                        SkyArchipelagoGenerator.PopulateChunk(world.GetOrCreateChunk(coord), TestSeed);
                    }
                }

        Assert.True(world.GetVoxel(fx, fy - 1, fz).IsSolid, "Hero feet must rest on solid island voxel");
        Assert.True(world.GetVoxel(fx, fy, fz).IsAir, "Hero leg space must be air");
        Assert.True(world.GetVoxel(fx, fy + 1, fz).IsAir, "Hero head space (2-block headroom) must be air");

        // 2. When standing directly beneath another anchored island's rim, it prioritizes the overhead island
        Assert.True(SkyArchipelagoGenerator.TryGetAnchoredIsland(TestSeed, 0, 0, out SkyIslandShape overhead) ||
                    SkyArchipelagoGenerator.TryGetAnchoredIsland(TestSeed, 1, 0, out overhead));
        float underX = overhead.CenterX + overhead.Radius * 0.65f;
        float underZ = overhead.CenterZ;
        Assert.True(SkyArchipelagoGenerator.TryResolveSafeDeckArrival(TestSeed, underX, underZ, out var overheadFeet));
        float distToOverhead = MathF.Sqrt(
            (overheadFeet.X - overhead.CenterX) * (overheadFeet.X - overhead.CenterX) +
            (overheadFeet.Z - overhead.CenterZ) * (overheadFeet.Z - overhead.CenterZ));
        Assert.True(distToOverhead <= overhead.Radius + 1.0f, $"Expected arrival on overhead island, got dist {distToOverhead:F1}m");
    }
}
