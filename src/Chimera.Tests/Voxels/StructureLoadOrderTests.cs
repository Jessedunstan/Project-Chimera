using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

/// <summary>
/// A giant redwood is placed when its surface chunk (Y = 0) generates, and its crown goes into chunks far above.
/// The write creates such a chunk before the streamer generates it. Before the fix, the later generation filled the
/// chunk again and erased the crown, so the crown depended on the load order (the teleport leg 1 leaf chunk
/// Chunk(24, 8, -185) had leaves in one run and none in another).
/// </summary>
public sealed class StructureLoadOrderTests
{
    private static readonly ChunkCoord CrownChunk = new(24, 8, -185);

    private static VoxelWorld Generate(bool surfaceFirst)
    {
        ulong seed = WorldConfig.HashSeed("3249654f4f44954");
        var strat = new GeologicalStratigraphyGenerator(seed);
        var cavernGen = new DfCavernStratigraphyGenerator(worldSeed: seed);
        var world = new VoxelWorld();
        int[] levels = surfaceFirst ? new[] { 0, CrownChunk.Y } : new[] { CrownChunk.Y, 0 };
        foreach (int cy in levels)
            for (int cx = CrownChunk.X - 3; cx <= CrownChunk.X + 3; cx++)
                for (int cz = CrownChunk.Z - 3; cz <= CrownChunk.Z + 3; cz++)
                    world.GenerateSingleChunk(strat, cavernGen, new ChunkCoord(cx, cy, cz));
        return world;
    }

    [Fact]
    public void GiantRedwoodCrown_IsTheSame_InBothLoadOrders()
    {
        var surfaceFirst = Generate(surfaceFirst: true);
        var crownFirst = Generate(surfaceFirst: false);

        int leaves = 0;
        for (int cx = CrownChunk.X - 3; cx <= CrownChunk.X + 3; cx++)
            for (int cz = CrownChunk.Z - 3; cz <= CrownChunk.Z + 3; cz++)
            {
                var coord = new ChunkCoord(cx, CrownChunk.Y, cz);
                Assert.True(surfaceFirst.TryGetChunk(coord, out var a));
                Assert.True(crownFirst.TryGetChunk(coord, out var b));
                for (int y = 0; y < VoxelChunk.SizeY; y++)
                    for (int z = 0; z < VoxelChunk.SizeZ; z++)
                        for (int x = 0; x < VoxelChunk.SizeX; x++)
                        {
                            Voxel va = a.GetVoxel(x, y, z);
                            Assert.Equal(va.Material, b.GetVoxel(x, y, z).Material);
                            if (va.Material == MaterialId.FloraLeaves) leaves++;
                        }
            }

        Assert.True(leaves > 0, "The test area must contain a giant redwood crown.");
        int surf392 = new GeologicalStratigraphyGenerator(WorldConfig.HashSeed("3249654f4f44954")).GetSurfaceElevation(392, -2968);
        Assert.Equal(MaterialId.FloraLeaves, surfaceFirst.GetVoxel(392, surf392 + 41, -2957).Material); // the leg 1 probe voxel
    }

    [Fact]
    public void CrownChunk_WithItsLeaves_ProducesFaces()
    {
        var world = Generate(surfaceFirst: true);
        Assert.True(world.TryGetChunk(CrownChunk, out var chunk));

        var mesh = new ChunkMeshData();
        new GreedyVoxelMesher().GenerateMesh(chunk, mesh, world);

        Assert.True(mesh.QuadCount > 0, "A chunk with leaves must have faces; the teleport watch counts it as missing until it has a mesh node.");
    }

    [Fact]
    public void AStructureVoxelUnderTheSea_IsTheSame_WhenItsChunkLoadsBeforeOrAfterTheStructure()
    {
        // TEST SEED shore column (-1001, 846): the surface is 52 and generated sea water fills 53 to 56.
        ulong seed = WorldConfig.HashSeed("3249654f4f44954");
        var strata = new GeologicalStratigraphyGenerator(seed);
        var cavern = new DfCavernStratigraphyGenerator(worldSeed: seed);
        var coord = new ChunkCoord(-1001 >> 4, 54 >> 4, 846 >> 4);

        var loadedFirst = new VoxelWorld();
        loadedFirst.GenerateSingleChunk(strata, cavern, coord, null, null, -256, -256);
        Assert.True(loadedFirst.GetVoxel(-1001, 54, 846).IsFluid);
        Assert.True(loadedFirst.PlaceVoxel(-1001, 54, 846, MaterialId.WoodOak));

        var structureFirst = new VoxelWorld();
        Assert.True(structureFirst.PlaceVoxel(-1001, 54, 846, MaterialId.WoodOak));
        structureFirst.GenerateSingleChunk(strata, cavern, coord, null, null, -256, -256);

        Assert.Equal(MaterialId.WoodOak, loadedFirst.GetVoxel(-1001, 54, 846).Material);
        Assert.Equal(MaterialId.WoodOak, structureFirst.GetVoxel(-1001, 54, 846).Material);
        Assert.True(structureFirst.GetVoxel(-1001, 55, 846).IsFluid);
    }
}
