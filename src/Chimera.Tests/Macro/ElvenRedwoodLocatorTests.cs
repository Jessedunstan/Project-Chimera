using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Macro.Structures;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class ElvenRedwoodLocatorTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;

    // Chunk window around the redwood groves nearest to the origin of the TEST SEED (found by FindNearestGrove).
    private const int WindowMinChunkX = 12;
    private const int WindowMaxChunkX = 39;
    private const int WindowMinChunkZ = -204;
    private const int WindowMaxChunkZ = -180;

    // -----------------------------------------------------------------------------------------------------
    // Legacy reference: the generator code as it was before the locator refactor (copied verbatim).
    // -----------------------------------------------------------------------------------------------------

    private static bool LegacyTryGetRedwood(ulong worldSeed, GeologicalStratigraphyGenerator stratigraphy, int chunkX, int chunkZ, out GiantRedwoodSite site)
    {
        site = default;
        int cellX = Math.DivRem(chunkX, 3, out int modX);
        int cellZ = Math.DivRem(chunkZ, 3, out int modZ);
        if (modX != 0 || modZ != 0)
        {
            return false;
        }

        ulong cellSeed = worldSeed ^ 0x5752554354555245UL ^ ((ulong)(uint)cellX * 73856093UL) ^ ((ulong)(uint)cellZ * 19349663UL);
        float roll = DeterministicNoise3D.Noise2D(cellSeed, cellX * 0.1f, cellZ * 0.1f);
        if (roll < 0.20f)
        {
            return false;
        }

        int originX = (chunkX * VoxelChunk.SizeX) + 8;
        int originZ = (chunkZ * VoxelChunk.SizeZ) + 8;
        int surfaceY = stratigraphy.GetSurfaceElevation(originX, originZ);
        BiomeId biome = ContinuousBiomeBlender.GetBiomeAt(worldSeed, originX, originZ);
        if (biome != BiomeId.GiantRedwoodCanopyGrove)
        {
            return false;
        }

        int treeHeight = 70 + (int)(Math.Abs(roll) * 40.0f);
        site = new GiantRedwoodSite(originX, surfaceY, originZ, treeHeight);
        return true;
    }

    private static void LegacyGenerateGiantRedwoodTree(VoxelWorld world, int originX, int surfaceY, int originZ, int height)
    {
        int trunkRadius = 4;
        int innerRadius = 2;

        for (int r = 0; r <= 8; r++)
        {
            int flareY = surfaceY - (r / 2);
            for (int dy = 0; dy <= Math.Max(1, 6 - r); dy++)
            {
                world.PlaceVoxel(originX + r + 3, flareY + dy, originZ, MaterialId.WoodRedwood);
                world.PlaceVoxel(originX - r - 3, flareY + dy, originZ, MaterialId.WoodRedwood);
                world.PlaceVoxel(originX, flareY + dy, originZ + r + 3, MaterialId.WoodRedwood);
                world.PlaceVoxel(originX, flareY + dy, originZ - r - 3, MaterialId.WoodRedwood);
            }
        }

        for (int y = surfaceY; y < surfaceY + height; y++)
        {
            float taper = 1.0f - ((float)(y - surfaceY) / height * 0.35f);
            int currentR = Math.Max(2, (int)(trunkRadius * taper));
            int currentInnerR = Math.Max(1, (int)(innerRadius * taper));

            for (int dz = -currentR; dz <= currentR; dz++)
            {
                for (int dx = -currentR; dx <= currentR; dx++)
                {
                    int distSq = (dx * dx) + (dz * dz);
                    if (distSq <= currentR * currentR)
                    {
                        if (distSq > currentInnerR * currentInnerR)
                        {
                            world.PlaceVoxel(originX + dx, y, originZ + dz, MaterialId.WoodRedwood);
                        }
                        else
                        {
                            int stepAngle = (y * 45) % 360;
                            int stepX = (int)(MathF.Cos(stepAngle * MathF.PI / 180.0f) * (currentInnerR - 0.5f));
                            int stepZ = (int)(MathF.Sin(stepAngle * MathF.PI / 180.0f) * (currentInnerR - 0.5f));

                            if (dx == stepX && dz == stepZ)
                            {
                                world.PlaceVoxel(originX + dx, y, originZ + dz, MaterialId.FloraVine);
                            }
                        }
                    }
                }
            }

            int relY = y - surfaceY;
            if (relY == (int)(height * 0.5f) || relY == (int)(height * 0.7f) || relY == (int)(height * 0.9f) || relY == height - 1)
            {
                int branchSpan = (int)(10.0f * (1.0f - ((float)relY / height * 0.4f)));
                LegacyGenerateCanopyTier(world, originX, y, originZ, branchSpan);
            }
        }
    }

    private static void LegacyGenerateCanopyTier(VoxelWorld world, int cx, int cy, int cz, int branchSpan)
    {
        for (int b = 1; b <= branchSpan; b++)
        {
            world.PlaceVoxel(cx + b, cy, cz, MaterialId.WoodRedwood);
            world.PlaceVoxel(cx - b, cy, cz, MaterialId.WoodRedwood);
            world.PlaceVoxel(cx, cy, cz + b, MaterialId.WoodRedwood);
            world.PlaceVoxel(cx, cy, cz - b, MaterialId.WoodRedwood);

            if (b >= branchSpan / 2)
            {
                LegacyGenerateLeafCluster(world, cx + b, cy + 1, cz, radius: 3);
                LegacyGenerateLeafCluster(world, cx - b, cy + 1, cz, radius: 3);
                LegacyGenerateLeafCluster(world, cx, cy + 1, cz + b, radius: 3);
                LegacyGenerateLeafCluster(world, cx, cy + 1, cz - b, radius: 3);
            }
        }
        LegacyGenerateLeafCluster(world, cx, cy + 2, cz, radius: 4);
    }

    private static void LegacyGenerateLeafCluster(VoxelWorld world, int cx, int cy, int cz, int radius)
    {
        int rSq = radius * radius;
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if ((dx * dx) + (dy * dy) + (dz * dz) <= rSq)
                    {
                        if (world.GetVoxel(cx + dx, cy + dy, cz + dz).IsAir)
                        {
                            world.PlaceVoxel(cx + dx, cy + dy, cz + dz, MaterialId.FloraLeaves);
                        }
                    }
                }
            }
        }
    }

    /// <summary>Compares every voxel of two worlds in the box around a tree. Returns the count of non-air voxels.</summary>
    private static int AssertTreeVoxelsEqual(VoxelWorld expected, VoxelWorld actual, in GiantRedwoodSite site)
    {
        const int reach = 16;
        int nonAir = 0;
        for (int y = site.SurfaceY - 8; y <= site.SurfaceY + site.Height + 10; y++)
        {
            for (int dz = -reach; dz <= reach; dz++)
            {
                for (int dx = -reach; dx <= reach; dx++)
                {
                    Voxel a = expected.GetVoxel(site.OriginX + dx, y, site.OriginZ + dz);
                    Voxel b = actual.GetVoxel(site.OriginX + dx, y, site.OriginZ + dz);
                    if (a != b)
                    {
                        Assert.Fail($"Voxel mismatch at ({site.OriginX + dx},{y},{site.OriginZ + dz}): expected {a.Material}, actual {b.Material}.");
                    }

                    if (!a.IsAir)
                    {
                        nonAir++;
                    }
                }
            }
        }
        return nonAir;
    }

    [Theory]
    [InlineData(50, 60, 50, 78)]
    [InlineData(344, 92, -2968, 80)]
    [InlineData(-4504, 103, -5752, 83)]
    [InlineData(-13, 7, 21, 95)]
    [InlineData(1000, 120, -1000, 110)]
    public void GiantRedwoodGenerator_AfterLocatorRefactor_IsBitIdenticalToLegacyGenerator(int originX, int surfaceY, int originZ, int height)
    {
        var legacy = new VoxelWorld();
        var refactored = new VoxelWorld();
        LegacyGenerateGiantRedwoodTree(legacy, originX, surfaceY, originZ, height);
        ProceduralStructurePlacer.GenerateGiantRedwoodTree(refactored, originX, surfaceY, originZ, height);

        int nonAir = AssertTreeVoxelsEqual(legacy, refactored, new GiantRedwoodSite(originX, surfaceY, originZ, height));
        Assert.True(nonAir > 3000, $"A giant redwood must hold thousands of voxels, got {nonAir}.");
        Assert.Equal(legacy.ChunkCount, refactored.ChunkCount);
    }

    [Fact]
    public void GiantRedwoodLocator_Decision_EqualsLegacyDecision_AcrossThousandsOfChunks()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        int redwoods = 0;
        int chunks = 0;

        // The window around the nearest groves, every chunk (not only candidate cells).
        for (int cz = WindowMinChunkZ; cz <= WindowMaxChunkZ; cz++)
        {
            for (int cx = WindowMinChunkX; cx <= WindowMaxChunkX; cx++)
            {
                chunks++;
                bool legacy = LegacyTryGetRedwood(TestSeed, stratigraphy, cx, cz, out GiantRedwoodSite expected);
                bool located = GiantRedwoodLocator.TryGetGiantRedwoodAt(TestSeed, stratigraphy, cx, cz, out GiantRedwoodSite actual);
                Assert.Equal(legacy, located);
                Assert.Equal(expected, actual);
                if (located)
                {
                    redwoods++;
                }
            }
        }

        // A wide ring around the origin with negative and positive chunk coordinates.
        for (int cz = -60; cz <= 60; cz++)
        {
            for (int cx = -60; cx <= 60; cx++)
            {
                chunks++;
                bool legacy = LegacyTryGetRedwood(TestSeed, stratigraphy, cx, cz, out GiantRedwoodSite expected);
                bool located = GiantRedwoodLocator.TryGetGiantRedwoodAt(TestSeed, stratigraphy, cx, cz, out GiantRedwoodSite actual);
                Assert.Equal(legacy, located);
                Assert.Equal(expected, actual);
            }
        }

        Assert.True(chunks > 15000);
        Assert.True(redwoods >= 5, $"The window must hold the known groves, found {redwoods} redwoods.");
    }

    [Fact]
    public void GiantRedwoodLocator_QueryResult_EqualsTreeThatTryGenerateStructureAtReallyGenerates()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        int chunks = 0;
        int redwoods = 0;

        for (int cz = WindowMinChunkZ; cz <= WindowMaxChunkZ; cz++)
        {
            for (int cx = WindowMinChunkX; cx <= WindowMaxChunkX; cx++)
            {
                chunks++;
                var generated = new VoxelWorld();
                StructureType type = ProceduralStructurePlacer.TryGenerateStructureAt(generated, stratigraphy, TestSeed, cx, cz);
                bool located = GiantRedwoodLocator.TryGetGiantRedwoodAt(TestSeed, stratigraphy, cx, cz, out GiantRedwoodSite site);

                Assert.Equal(type == StructureType.MountainGiantRedwoodTree, located);
                if (!located)
                {
                    continue;
                }

                redwoods++;
                Assert.Equal((cx * VoxelChunk.SizeX) + 8, site.OriginX);
                Assert.Equal((cz * VoxelChunk.SizeZ) + 8, site.OriginZ);
                Assert.Equal(stratigraphy.GetSurfaceElevation(site.OriginX, site.OriginZ), site.SurfaceY);
                Assert.InRange(site.Height, 78, 110);

                // The world that the generator made holds exactly the tree that the query describes.
                var fromQuery = new VoxelWorld();
                LegacyGenerateGiantRedwoodTree(fromQuery, site.OriginX, site.SurfaceY, site.OriginZ, site.Height);
                AssertTreeVoxelsEqual(fromQuery, generated, in site);

                // The shape helpers describe the generated trunk and canopy.
                for (int relY = 1; relY < site.Height; relY += 7)
                {
                    // The generator places the leaf ball of a tier before the trunk layers above the tier,
                    // so those few layers hold leaves where the trunk formula gives wood. Skip them.
                    bool insideLeafBall = false;
                    for (int tier = 0; tier < GiantRedwoodLocator.CanopyTierCount; tier++)
                    {
                        int tierRelY = GiantRedwoodLocator.GetCanopyTierRelY(tier, site.Height);
                        int ballTop = tierRelY + GiantRedwoodLocator.CrownLeafClusterRise + GiantRedwoodLocator.CrownLeafClusterRadius;
                        insideLeafBall |= relY > tierRelY && relY <= ballTop;
                    }

                    if (insideLeafBall)
                    {
                        continue;
                    }

                    int outer = GiantRedwoodLocator.GetTrunkOuterRadius(relY, site.Height);
                    Assert.Equal(MaterialId.WoodRedwood, generated.GetVoxel(site.OriginX + outer, site.SurfaceY + relY, site.OriginZ).Material);
                    Assert.True(GiantRedwoodLocator.IsTrunkWall(outer, 0, relY, site.Height));
                    Assert.Equal(MaterialId.FloraVine, generated.GetVoxel(site.OriginX, site.SurfaceY + relY, site.OriginZ).Material);
                }

                Assert.False(generated.GetVoxel(site.OriginX, site.TopY, site.OriginZ).IsAir);
                int crownTopY = site.TopY + GiantRedwoodLocator.CrownLeafClusterRise + GiantRedwoodLocator.CrownLeafClusterRadius;
                Assert.Equal(MaterialId.FloraLeaves, generated.GetVoxel(site.OriginX, crownTopY, site.OriginZ).Material);
                for (int tier = 0; tier < GiantRedwoodLocator.CanopyTierCount; tier++)
                {
                    int tierRelY = GiantRedwoodLocator.GetCanopyTierRelY(tier, site.Height);
                    Assert.True(GiantRedwoodLocator.IsCanopyTierRelY(tierRelY, site.Height));
                    int span = GiantRedwoodLocator.GetCanopyBranchSpan(tierRelY, site.Height);
                    int leafTopY = site.SurfaceY + tierRelY + GiantRedwoodLocator.ArmLeafClusterRise + GiantRedwoodLocator.ArmLeafClusterRadius;
                    Assert.Equal(MaterialId.FloraLeaves, generated.GetVoxel(site.OriginX + span, leafTopY, site.OriginZ).Material);
                    Assert.Equal(MaterialId.WoodRedwood, generated.GetVoxel(site.OriginX + 1, site.SurfaceY + tierRelY, site.OriginZ).Material);
                }
            }
        }

        Assert.True(chunks >= 300, $"The test must cover a few hundred chunks, covered {chunks}.");
        Assert.True(redwoods >= 5, $"The window must hold the known groves, found {redwoods} redwoods.");
    }

    [Fact]
    public void FindNearestGrove_OnTestSeed_ReturnsTheKnownGrove_NearestFirst()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        Span<GiantRedwoodSite> grove = stackalloc GiantRedwoodSite[ElvenCanopySettlement.MaxTrees];

        int count = GiantRedwoodLocator.FindNearestGrove(TestSeed, stratigraphy, 0, 0, 400, grove);

        int surfA = stratigraphy.GetSurfaceElevation(344, -2968);
        int surfB = stratigraphy.GetSurfaceElevation(392, -2968);
        Assert.True(surfA > stratigraphy.SeaLevelY);
        Assert.True(surfB > stratigraphy.SeaLevelY);
        var siteA = new GiantRedwoodSite(344, surfA, -2968, 80);
        var siteB = new GiantRedwoodSite(392, surfB, -2968, 80);

        Assert.Equal(2, count);
        Assert.Equal(siteA, grove[0]);
        Assert.Equal(siteB, grove[1]);
        for (int i = 0; i < count; i++)
        {
            Assert.True(GiantRedwoodLocator.TryGetGiantRedwoodAt(TestSeed, stratigraphy, grove[i].ChunkX, grove[i].ChunkZ, out GiantRedwoodSite again));
            Assert.Equal(grove[i], again);
        }

        long d0 = ((long)grove[0].OriginX * grove[0].OriginX) + ((long)grove[0].OriginZ * grove[0].OriginZ);
        long d1 = ((long)grove[1].OriginX * grove[1].OriginX) + ((long)grove[1].OriginZ * grove[1].OriginZ);
        Assert.True(d0 <= d1, "The grove must be sorted nearest first.");

        // No redwood exists within 100 chunks (1,600 m) of the origin on the TEST SEED.
        Assert.Equal(0, GiantRedwoodLocator.FindNearestGrove(TestSeed, stratigraphy, 0, 0, 100, grove));

        // A wider link distance joins the neighbour groves into one larger cluster.
        int wide = GiantRedwoodLocator.FindNearestGrove(TestSeed, stratigraphy, 0, 0, 400, grove, linkCells: 2);
        Assert.True(wide > count);
        Assert.Equal(siteA, grove[0]);

        // A search that starts inside the grove finds the same grove.
        int local = GiantRedwoodLocator.FindNearestGrove(TestSeed, stratigraphy, 390, -2960, 8, grove);
        Assert.Equal(2, local);
        Assert.Equal(siteB, grove[0]);
    }

    [Fact]
    public void FindLargestGroveAmongNearest_TakesTheLargerGrove_WhenTwoGrovesAreEquallyNear()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        Span<GiantRedwoodSite> nearest = stackalloc GiantRedwoodSite[ElvenCanopySettlement.MaxTrees];
        Span<GiantRedwoodSite> largest = stackalloc GiantRedwoodSite[ElvenCanopySettlement.MaxTrees];

        // From this point a lone redwood is less than one grid step nearer than the grove of two.
        const int fromX = 480, fromZ = -342;
        int nearestCount = GiantRedwoodLocator.FindNearestGrove(TestSeed, stratigraphy, fromX, fromZ, 400, nearest);
        int largestCount = GiantRedwoodLocator.FindLargestGroveAmongNearest(TestSeed, stratigraphy, fromX, fromZ, 400, largest);

        int surfA = stratigraphy.GetSurfaceElevation(344, -2968);
        int surfB = stratigraphy.GetSurfaceElevation(392, -2968);
        var siteA = new GiantRedwoodSite(344, surfA, -2968, 80);
        var siteB = new GiantRedwoodSite(392, surfB, -2968, 80);

        Assert.Equal(1, nearestCount);
        Assert.Equal(2, largestCount);
        Assert.Equal(siteB, largest[0]);
        Assert.Equal(siteA, largest[1]);

        static double Distance(GiantRedwoodSite site) => Math.Sqrt(Math.Pow(site.OriginX - fromX, 2) + Math.Pow(site.OriginZ - fromZ, 2));
        Assert.True(Distance(largest[0]) - Distance(nearest[0]) < GiantRedwoodLocator.CandidateCellSpacingVoxels);

        // With one nearest grove only, the answer is the same as FindNearestGrove.
        Assert.Equal(2, GiantRedwoodLocator.FindLargestGroveAmongNearest(TestSeed, stratigraphy, 0, 0, 400, largest));
        Assert.Equal(siteA, largest[0]);
        Assert.Equal(0, GiantRedwoodLocator.FindLargestGroveAmongNearest(TestSeed, stratigraphy, 0, 0, 100, largest));

        long before = GC.GetAllocatedBytesForCurrentThread();
        GiantRedwoodLocator.FindLargestGroveAmongNearest(TestSeed, stratigraphy, fromX, fromZ, 400, largest);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void GiantRedwoodLocator_SameSeedSameAnswer_DifferentSeedDifferentForest()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        var otherStratigraphy = new GeologicalStratigraphyGenerator(TestSeed + 1UL);
        int same = 0;
        int differ = 0;
        for (int cz = WindowMinChunkZ; cz <= WindowMaxChunkZ; cz += 3)
        {
            for (int cx = WindowMinChunkX; cx <= WindowMaxChunkX; cx += 3)
            {
                bool a = GiantRedwoodLocator.TryGetGiantRedwoodAt(TestSeed, stratigraphy, cx, cz, out GiantRedwoodSite siteA);
                bool again = GiantRedwoodLocator.TryGetGiantRedwoodAt(TestSeed, stratigraphy, cx, cz, out GiantRedwoodSite siteAgain);
                bool b = GiantRedwoodLocator.TryGetGiantRedwoodAt(TestSeed + 1UL, otherStratigraphy, cx, cz, out GiantRedwoodSite siteB);
                Assert.Equal(a, again);
                Assert.Equal(siteA, siteAgain);
                if (a == b && siteA == siteB)
                {
                    same++;
                }
                else
                {
                    differ++;
                }
            }
        }

        Assert.True(differ > 0, "A different seed must give a different forest.");
        Assert.True(same + differ > 50);
    }

    [Fact]
    public void GiantRedwoodLocator_Queries_ZeroSteadyStateAllocation()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        Span<GiantRedwoodSite> grove = stackalloc GiantRedwoodSite[ElvenCanopySettlement.MaxTrees];

        // Warm up (JIT and static caches).
        for (int i = 0; i < 3; i++)
        {
            GiantRedwoodLocator.FindNearestGrove(TestSeed, stratigraphy, 300, -2900, 16, grove);
            GiantRedwoodLocator.TryGetGiantRedwoodAt(TestSeed, stratigraphy, 21, -186, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        int found = 0;
        for (int i = 0; i < 200; i++)
        {
            found += GiantRedwoodLocator.FindNearestGrove(TestSeed, stratigraphy, 300, -2900, 16, grove);
            if (GiantRedwoodLocator.TryGetGiantRedwoodAt(TestSeed, stratigraphy, 21 + (i % 3), -186, out _))
            {
                found++;
            }
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(found > 0);
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void GiantRedwoodSite_IsBlittable()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<GiantRedwoodSite>());
    }
}
