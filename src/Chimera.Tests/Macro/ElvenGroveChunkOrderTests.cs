using System.Collections.Generic;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// The chunk load order of the game: the surface slice (chunk Y 0) of a redwood column generates first and stamps the
/// whole tree; the stamp creates the chunks above it before their terrain exists. The tree health ledger must not take
/// those stamp-only chunks as the real world, or the terrain that arrives later looks like lost tree voxels.
/// </summary>
public sealed class ElvenGroveChunkOrderTests
{
    private const ulong TestSeed = ElvenTestGrove.TestSeed;

    [Fact]
    public void Warden_SeesNoLoss_WhenTheTerrainArrivesAfterTheTreeStamp()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var settlement = new ElvenCanopySettlement(TestSeed, grove, new ContinuousParameterBank());
        var warden = new ElvenGroveWarden(settlement);
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        var cavern = new DfCavernStratigraphyGenerator(worldSeed: TestSeed);
        var world = new VoxelWorld();

        // 1. The surface slice of each redwood column generates. Its structure stage stamps the tree into new chunks.
        var generated = new HashSet<ChunkCoord>();
        foreach (GiantRedwoodSite site in grove)
        {
            var surfaceSlice = new ChunkCoord(site.ChunkX, 0, site.ChunkZ);
            world.GenerateSingleChunk(stratigraphy, cavern, surfaceSlice);
            generated.Add(surfaceSlice);
            Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(site.OriginX - GiantRedwoodLocator.GetTrunkOuterRadius(2, site.Height), site.SurfaceY + 2, site.OriginZ).Material);
        }

        // 2. The elves arrive and take their first full look at the grove.
        warden.ObserveAll(world);

        // 3. The streamer generates the terrain of every chunk that the stamp created.
        int reach = (int)GiantRedwoodLocator.CanopyBranchBaseSpan + GiantRedwoodLocator.ArmLeafClusterRadius;
        int crownTop = GiantRedwoodLocator.CrownLeafClusterRise + GiantRedwoodLocator.CrownLeafClusterRadius;
        var stampOnly = new HashSet<ChunkCoord>();
        foreach (GiantRedwoodSite site in grove)
        {
            for (int cy = (site.SurfaceY - 16) >> 4; cy <= (site.TopY + crownTop) >> 4; cy++)
                for (int cz = (site.OriginZ - reach) >> 4; cz <= (site.OriginZ + reach) >> 4; cz++)
                    for (int cx = (site.OriginX - reach) >> 4; cx <= (site.OriginX + reach) >> 4; cx++)
                    {
                        var coord = new ChunkCoord(cx, cy, cz);
                        if (!generated.Contains(coord) && world.TryGetChunk(coord, out _)) stampOnly.Add(coord);
                    }
        }
        Assert.NotEmpty(stampOnly);
        foreach (ChunkCoord coord in stampOnly)
        {
            world.GenerateSingleChunk(stratigraphy, cavern, coord);
        }

        // 4. Nothing has harmed the trees: no voxel may count as missing.
        warden.ObserveAll(world);
        Assert.Equal(0, warden.TotalKnownMissing);

        // The warden still sees a real loss in generated terrain: a trunk wall voxel above the ground is cut away.
        GiantRedwoodSite first = grove[0];
        int wall = GiantRedwoodLocator.GetTrunkOuterRadius(2, first.Height);
        int trunkX = first.OriginX - wall, trunkY = first.SurfaceY + 2, trunkZ = first.OriginZ;
        Assert.True(warden.ObserveAt(world, trunkX, trunkY, trunkZ, out float noChange));
        Assert.Equal(0.0f, noChange);
        Assert.True(world.MineVoxel(trunkX, trunkY, trunkZ, out MaterialId mined));
        Assert.Equal(MaterialId.WoodRedwood, mined);
        Assert.True(warden.ObserveAt(world, trunkX, trunkY, trunkZ, out float deficitDelta));
        Assert.True(deficitDelta > 0.0f);
        Assert.Equal(1, warden.TotalKnownMissing);
    }
}
