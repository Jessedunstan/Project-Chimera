using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Macro.Structures;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>Shared fixtures for the elven settlement tests.</summary>
internal static class ElvenTestGrove
{
    public const ulong TestSeed = 0x3249654f4f44954UL;

    /// <summary>The grove nearest to the world origin on the TEST SEED (two redwoods, 48 m apart).</summary>
    public static GiantRedwoodSite[] FindTestSeedGrove()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        var buffer = new GiantRedwoodSite[ElvenCanopySettlement.MaxTrees];
        int count = GiantRedwoodLocator.FindNearestGrove(TestSeed, stratigraphy, 0, 0, 400, buffer);
        Assert.True(count >= 2, "The TEST SEED grove must hold at least two redwoods.");
        return buffer.AsSpan(0, count).ToArray();
    }

    /// <summary>
    /// A hand-made grove for wider coverage: three trees in bridge range (different heights and ground levels)
    /// and one tree too far away for any bridge.
    /// </summary>
    public static GiantRedwoodSite[] SyntheticGrove() => new[]
    {
        new GiantRedwoodSite(8, 64, 8, 84),
        new GiantRedwoodSite(56, 66, 8, 92),
        new GiantRedwoodSite(56, 61, 56, 80),
        new GiantRedwoodSite(296, 64, 8, 86)
    };

    /// <summary>A world that holds the generated redwoods of the grove (the real generator, real voxels).</summary>
    public static VoxelWorld BuildWorld(ReadOnlySpan<GiantRedwoodSite> grove, bool preallocateChunks = false)
    {
        var world = new VoxelWorld();
        foreach (ref readonly GiantRedwoodSite site in grove)
        {
            ProceduralStructurePlacer.GenerateGiantRedwoodTree(world, site.OriginX, site.SurfaceY, site.OriginZ, site.Height);
        }

        if (preallocateChunks)
        {
            GetBounds(grove, out int minX, out int minY, out int minZ, out int maxX, out int maxY, out int maxZ);
            for (int cy = minY >> 4; cy <= maxY >> 4; cy++)
            {
                for (int cz = minZ >> 4; cz <= maxZ >> 4; cz++)
                {
                    for (int cx = minX >> 4; cx <= maxX >> 4; cx++)
                    {
                        world.GetOrCreateChunk(new ChunkCoord(cx, cy, cz));
                    }
                }
            }
        }

        return world;
    }

    public static void GetBounds(ReadOnlySpan<GiantRedwoodSite> grove, out int minX, out int minY, out int minZ, out int maxX, out int maxY, out int maxZ)
    {
        const int reach = 20;
        minX = minY = minZ = int.MaxValue;
        maxX = maxY = maxZ = int.MinValue;
        foreach (ref readonly GiantRedwoodSite site in grove)
        {
            minX = Math.Min(minX, site.OriginX - reach);
            maxX = Math.Max(maxX, site.OriginX + reach);
            minZ = Math.Min(minZ, site.OriginZ - reach);
            maxZ = Math.Max(maxZ, site.OriginZ + reach);
            minY = Math.Min(minY, site.SurfaceY - 8);
            maxY = Math.Max(maxY, site.TopY + 10);
        }
    }

    /// <summary>Copies every non-air voxel in the grove box.</summary>
    public static Dictionary<(int X, int Y, int Z), Voxel> Snapshot(VoxelWorld world, ReadOnlySpan<GiantRedwoodSite> grove)
    {
        var snapshot = new Dictionary<(int, int, int), Voxel>();
        GetBounds(grove, out int minX, out int minY, out int minZ, out int maxX, out int maxY, out int maxZ);
        for (int y = minY; y <= maxY; y++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Voxel voxel = world.GetVoxel(x, y, z);
                    if (!voxel.IsAir)
                    {
                        snapshot[(x, y, z)] = voxel;
                    }
                }
            }
        }
        return snapshot;
    }

    /// <summary>
    /// True when a walker at <paramref name="feet"/> is held by real voxels: a solid voxel under the feet
    /// (within the rounding of a sloped bridge deck), or a solid voxel beside it to cling to in the climbing lane.
    /// </summary>
    public static bool IsSupported(VoxelWorld world, Vector3 feet)
    {
        int x = (int)MathF.Floor(feet.X);
        int y = (int)MathF.Floor(feet.Y);
        int z = (int)MathF.Floor(feet.Z);
        for (int dy = 0; dy <= 2; dy++)
        {
            if (world.GetVoxel(x, y - dy, z).IsSolid)
            {
                return true;
            }
        }

        return world.GetVoxel(x + 1, y, z).IsSolid || world.GetVoxel(x - 1, y, z).IsSolid ||
               world.GetVoxel(x, y, z + 1).IsSolid || world.GetVoxel(x, y, z - 1).IsSolid;
    }

    /// <summary>Sings every available job to the end without elves. Returns the count of voxels written.</summary>
    public static int SingEverything(ElvenCanopySettlement settlement, VoxelWorld world)
    {
        int written = 0;
        bool progress = true;
        while (progress)
        {
            progress = false;
            for (int j = 0; j < settlement.JobCount; j++)
            {
                if (!settlement.IsJobAvailable(j, world))
                {
                    continue;
                }

                int cursorBefore = settlement.Jobs[j].OpCursor;
                written += settlement.AdvanceJob(j, 1.0f, world);
                progress |= settlement.Jobs[j].OpCursor != cursorBefore || settlement.Jobs[j].IsDone;
            }
        }
        return written;
    }
}

public sealed class ElvenCanopySettlementTests
{
    private const ulong TestSeed = ElvenTestGrove.TestSeed;

    private static int CountOps(ElvenCanopySettlement settlement, ElvenGrowthJobKind kind, MaterialId material)
    {
        int count = 0;
        foreach (ref readonly ElvenGrowthJob job in settlement.Jobs)
        {
            if (job.Kind != kind)
            {
                continue;
            }

            for (int i = 0; i < job.OpCount; i++)
            {
                if (settlement.VoxelOps[job.OpStart + i].Material == (ushort)material)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static int CountJobs(ElvenCanopySettlement settlement, ElvenGrowthJobKind kind)
    {
        int count = 0;
        foreach (ref readonly ElvenGrowthJob job in settlement.Jobs)
        {
            if (job.Kind == kind)
            {
                count++;
            }
        }
        return count;
    }

    [Fact]
    public void Plan_SameSeedAndSliders_IsIdentical_DifferentSeedOrSliders_Differs()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var bank = new ContinuousParameterBank();

        var a = new ElvenCanopySettlement(TestSeed, grove, bank);
        var b = new ElvenCanopySettlement(TestSeed, grove, new ContinuousParameterBank());
        Assert.Equal(a.ComputePlanHash(), b.ComputePlanHash());
        Assert.Equal(a.JobCount, b.JobCount);
        Assert.Equal(a.NodeCount, b.NodeCount);
        Assert.Equal(a.EdgeCount, b.EdgeCount);
        Assert.True(a.VoxelOps.SequenceEqual(b.VoxelOps));
        Assert.False(a.IsPlanTruncated);

        // Other seeds on the same trees: door directions and lantern places come from the seed.
        var hashes = new HashSet<ulong> { a.ComputePlanHash() };
        for (ulong i = 1; i <= 8; i++)
        {
            hashes.Add(new ElvenCanopySettlement(TestSeed + i, grove, bank).ComputePlanHash());
        }
        Assert.True(hashes.Count >= 6, $"Different seeds must give different plans, got {hashes.Count} distinct plans of 9.");

        // Another seed's own forest gives another plan.
        var otherGrove = ElvenTestGrove.SyntheticGrove();
        Assert.NotEqual(a.ComputePlanHash(), new ElvenCanopySettlement(TestSeed, otherGrove, bank).ComputePlanHash());

        // Every plan slider changes the plan.
        foreach (SliderId id in new[]
                 {
                     SliderId.ElvenTalanWidth, SliderId.ElvenDwellingSpacing, SliderId.ElvenBridgeSagRatio,
                     SliderId.ElvenLanternsPerTalan, SliderId.ElvenLanternGlow, SliderId.ElvenStature, SliderId.ElvenBridgeSpanLimit
                 })
        {
            Assert.True(ContinuousParameterBank.TryGetDefinition(id, out SliderDefinition def));
            var changed = new ContinuousParameterBank();
            changed.SetSliderValue(id, id == SliderId.ElvenStature ? def.MaxValue : def.MinValue);
            Assert.True(a.ComputePlanHash() != new ElvenCanopySettlement(TestSeed, grove, changed).ComputePlanHash(), $"{id} did not change the plan.");
        }
    }

    [Fact]
    public void Plan_OnTestSeedGrove_HasTalans_Chambers_Doorways_Bridge_AndLanterns()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var bank = new ContinuousParameterBank();
        var settlement = new ElvenCanopySettlement(TestSeed, grove, bank);

        Assert.Equal(2, settlement.TreeCount);
        Assert.True(settlement.IsTreeConnected(0) && settlement.IsTreeConnected(1));
        Assert.Equal(1, settlement.BridgesTotal);
        Assert.Equal(6, CountJobs(settlement, ElvenGrowthJobKind.Talan)); // three canopy tiers carry a talan on each tree
        Assert.True(CountJobs(settlement, ElvenGrowthJobKind.Landing) >= 8);

        int lanterns = (int)bank.GetSliderValue(SliderId.ElvenLanternsPerTalan);
        Assert.Equal(6 * lanterns, CountOps(settlement, ElvenGrowthJobKind.Talan, MaterialId.FloraBioluminescentFungus));
        Assert.True(CountOps(settlement, ElvenGrowthJobKind.Bridge, MaterialId.WoodRedwood) >= 30);
        Assert.True(CountOps(settlement, ElvenGrowthJobKind.Bridge, MaterialId.FloraVine) >= 30);
        Assert.True(CountOps(settlement, ElvenGrowthJobKind.Landing, MaterialId.None) > 0, "Chambers and doorways open living wood.");

        // Only the heart tree's lowest talan and chamber are the foundation.
        int foundation = 0;
        foreach (ref readonly ElvenGrowthJob job in settlement.Jobs)
        {
            if (job.IsFoundation)
            {
                foundation++;
                Assert.Equal(settlement.HeartTreeIndex, job.TreeA);
                Assert.Equal(0, job.Tier);
            }

            Assert.True(job.AnchorNode >= 0, "Every job needs a place for its singers.");
        }
        Assert.Equal(2, foundation);

        // Talan floors hang below the leaves of their canopy tier with standing room for an elf.
        for (int t = 0; t < settlement.TreeCount; t++)
        {
            GiantRedwoodSite site = settlement.GetTree(t);
            for (int tier = 0; tier < 3; tier++)
            {
                int floorY = settlement.GetTalanFloorY(t, tier);
                int tierY = site.SurfaceY + GiantRedwoodLocator.GetCanopyTierRelY(tier, site.Height);
                int lowestLeafY = tierY + GiantRedwoodLocator.ArmLeafClusterRise - GiantRedwoodLocator.ArmLeafClusterRadius;
                Assert.Equal(lowestLeafY - 1 - settlement.HeadroomVoxels, floorY);
            }
            Assert.Equal(-1, settlement.GetTalanFloorY(t, 3)); // no room under the crown tier
        }
    }

    [Fact]
    public void Plan_FollowsTheSliders()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var defaults = new ElvenCanopySettlement(TestSeed, grove, new ContinuousParameterBank());

        // Wider talans hold more voxels.
        var wideBank = new ContinuousParameterBank();
        wideBank.SetSliderValue(SliderId.ElvenTalanWidth, 5.0f);
        var wide = new ElvenCanopySettlement(TestSeed, grove, wideBank);
        Assert.True(CountOps(wide, ElvenGrowthJobKind.Talan, MaterialId.WoodRedwood) > CountOps(defaults, ElvenGrowthJobKind.Talan, MaterialId.WoodRedwood));

        // Closer dwelling spacing gives more interior floors.
        var denseBank = new ContinuousParameterBank();
        denseBank.SetSliderValue(SliderId.ElvenDwellingSpacing, 5.0f);
        var dense = new ElvenCanopySettlement(TestSeed, grove, denseBank);
        var sparseBank = new ContinuousParameterBank();
        sparseBank.SetSliderValue(SliderId.ElvenDwellingSpacing, 20.0f);
        var sparse = new ElvenCanopySettlement(TestSeed, grove, sparseBank);
        Assert.True(CountJobs(dense, ElvenGrowthJobKind.Landing) > CountJobs(defaults, ElvenGrowthJobKind.Landing));
        Assert.True(CountJobs(sparse, ElvenGrowthJobKind.Landing) < CountJobs(defaults, ElvenGrowthJobKind.Landing));

        // A bridge span limit below the gap between the talans: no bridge, and the second tree stays wild.
        var shortBank = new ContinuousParameterBank();
        shortBank.SetSliderValue(SliderId.ElvenBridgeSpanLimit, 20.0f);
        var noBridge = new ElvenCanopySettlement(TestSeed, grove, shortBank);
        Assert.Equal(0, noBridge.BridgesTotal);
        Assert.False(noBridge.IsTreeConnected(1));
        foreach (ref readonly ElvenGrowthJob job in noBridge.Jobs)
        {
            Assert.Equal(noBridge.HeartTreeIndex, job.TreeA);
        }

        // Lantern count and glow come from their sliders.
        var darkBank = new ContinuousParameterBank();
        darkBank.SetSliderValue(SliderId.ElvenLanternsPerTalan, 0.0f);
        Assert.Equal(0, CountOps(new ElvenCanopySettlement(TestSeed, grove, darkBank), ElvenGrowthJobKind.Talan, MaterialId.FloraBioluminescentFungus));
        var glowBank = new ContinuousParameterBank();
        glowBank.SetSliderValue(SliderId.ElvenLanternGlow, 0.5f);
        var glow = new ElvenCanopySettlement(TestSeed, grove, glowBank);
        foreach (ref readonly ElvenVoxelOp op in glow.VoxelOps)
        {
            if (op.Material == (ushort)MaterialId.FloraBioluminescentFungus)
            {
                Assert.Equal(128, op.Bioluminescence);
            }
        }

        // Taller elves need more headroom: the talan floors move down.
        var tallBank = new ContinuousParameterBank();
        tallBank.SetSliderValue(SliderId.ElvenStature, 2.3f);
        var tall = new ElvenCanopySettlement(TestSeed, grove, tallBank);
        Assert.Equal(3, tall.HeadroomVoxels);
        Assert.Equal(defaults.GetTalanFloorY(0, 0) - 1, tall.GetTalanFloorY(0, 0));

        // A flat bridge (no sag) and a slack bridge differ in their lowest deck voxel.
        static int LowestDeck(ElvenCanopySettlement s)
        {
            int lowest = int.MaxValue;
            foreach (ref readonly ElvenGrowthJob job in s.Jobs)
            {
                if (job.Kind == ElvenGrowthJobKind.Bridge)
                {
                    for (int i = 0; i < job.OpCount; i++)
                    {
                        lowest = Math.Min(lowest, s.VoxelOps[job.OpStart + i].Y);
                    }
                }
            }
            return lowest;
        }

        var tautBank = new ContinuousParameterBank();
        tautBank.SetSliderValue(SliderId.ElvenBridgeSagRatio, 0.0f);
        var slackBank = new ContinuousParameterBank();
        slackBank.SetSliderValue(SliderId.ElvenBridgeSagRatio, 0.2f);
        Assert.True(LowestDeck(new ElvenCanopySettlement(TestSeed, grove, slackBank)) < LowestDeck(new ElvenCanopySettlement(TestSeed, grove, tautBank)));
    }

    [Fact]
    public void Foundation_GivesTheHeartTreeAHomeAtTickZero_AndStampsNothingElse()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(TestSeed, grove, new ContinuousParameterBank());
        Dictionary<(int X, int Y, int Z), Voxel> before = ElvenTestGrove.Snapshot(world, grove);

        Assert.False(settlement.IsFoundationGrown);
        Assert.True(settlement.GrowFoundation(world));
        Assert.True(settlement.IsFoundationGrown);
        Assert.Equal(2, settlement.JobsDone);

        int heart = settlement.HeartTreeIndex;
        GiantRedwoodSite site = settlement.GetTree(heart);
        int floorY = settlement.GetTalanFloorY(heart, 0);
        (int dirX, int dirZ) = settlement.GetDoorDirection(heart);
        int trunkRadius = GiantRedwoodLocator.GetTrunkOuterRadius(floorY - site.SurfaceY, site.Height);

        // The talan is real redwood around the trunk.
        Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(site.OriginX + trunkRadius + 1, floorY, site.OriginZ).Material);
        Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(site.OriginX - trunkRadius - 2, floorY, site.OriginZ).Material);
        Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(site.OriginX, floorY, site.OriginZ + trunkRadius + 3).Material);
        Assert.True(world.GetVoxel(site.OriginX + trunkRadius + 4, floorY, site.OriginZ).IsAir, "The talan ends at its width.");

        // The doorway and the chamber are open, and the vine still runs through the chamber.
        for (int row = 1; row <= settlement.HeadroomVoxels; row++)
        {
            for (int r = 1; r <= trunkRadius; r++)
            {
                Assert.True(world.GetVoxel(site.OriginX + (dirX * r), floorY + row, site.OriginZ + (dirZ * r)).IsAir, $"Doorway cell r={r} row={row} must be open.");
            }
            Assert.True(world.GetVoxel(site.OriginX - (dirX * 2), floorY + row, site.OriginZ - (dirZ * 2)).IsAir, "The chamber must be open behind the vine.");
            Assert.Equal(MaterialId.FloraVine, world.GetVoxel(site.OriginX, floorY + row, site.OriginZ).Material);
            Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(site.OriginX - (dirX * trunkRadius), floorY + row, site.OriginZ - (dirZ * trunkRadius)).Material);
        }

        // The climbing lane stays open through the chamber floor. The other hollow cells are floored.
        Assert.True(world.GetVoxel(site.OriginX + dirX, floorY, site.OriginZ + dirZ).IsAir);
        Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(site.OriginX - dirX, floorY, site.OriginZ - dirZ).Material);

        // Home nodes are open and stand on real voxels. Nothing else is open.
        Assert.True(settlement.Nodes[settlement.HeartTalanNode].IsOpen);
        Assert.True(settlement.Nodes[settlement.HeartDwellingNode].IsOpen);
        Assert.True(settlement.Nodes[settlement.HeartDwellingNode].ChamberRadius > 0);
        foreach (ref readonly ElvenNavNode node in settlement.Nodes)
        {
            bool isFoundationNode = settlement.Jobs[node.SupportJob].IsFoundation;
            Assert.Equal(isFoundationNode, node.IsOpen);
            if (node.IsOpen)
            {
                Assert.True(ElvenTestGrove.IsSupported(world, node.Position));
            }
        }

        // Every changed voxel belongs to a foundation job, and the second tree is untouched.
        var foundationCells = new HashSet<(int, int, int)>();
        foreach (ref readonly ElvenGrowthJob job in settlement.Jobs)
        {
            if (job.IsFoundation)
            {
                for (int i = 0; i < job.OpCount; i++)
                {
                    ElvenVoxelOp op = settlement.VoxelOps[job.OpStart + i];
                    foundationCells.Add((op.X, op.Y, op.Z));
                }
            }
        }

        Dictionary<(int X, int Y, int Z), Voxel> after = ElvenTestGrove.Snapshot(world, grove);
        int changed = 0;
        foreach (var cell in after.Keys)
        {
            if (!before.TryGetValue(cell, out Voxel old) || old != after[cell])
            {
                changed++;
                Assert.Contains(cell, foundationCells);
            }
        }
        foreach (var cell in before.Keys)
        {
            if (!after.ContainsKey(cell))
            {
                changed++;
                Assert.Contains(cell, foundationCells);
            }
        }
        Assert.Equal(settlement.VoxelsGrown, changed);
        Assert.True(changed > 80);
    }

    [Fact]
    public void GrowFoundation_WaitsUntilTheHeartTreeIsLoaded()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var settlement = new ElvenCanopySettlement(TestSeed, grove, new ContinuousParameterBank());
        var emptyWorld = new VoxelWorld();

        Assert.False(settlement.IsTreeLoaded(emptyWorld, settlement.HeartTreeIndex));
        Assert.False(settlement.GrowFoundation(emptyWorld));
        Assert.False(settlement.IsFoundationGrown);
        Assert.Equal(0, emptyWorld.ChunkCount);
        Assert.Equal(0, settlement.VoxelsGrown);

        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        Assert.True(settlement.IsTreeLoaded(world, settlement.HeartTreeIndex));
        Assert.True(settlement.GrowFoundation(world));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Growth_WritesRealVoxelsOnlyIntoAir_NeverOverwrites_AndReportsEveryChange(bool synthetic)
    {
        GiantRedwoodSite[] grove = synthetic ? ElvenTestGrove.SyntheticGrove() : ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(TestSeed, grove, new ContinuousParameterBank());

        // Obstacles that are not air: a stone on a talan cell, on a bridge deck cell and on a lantern cell.
        var obstacles = new List<(int X, int Y, int Z)>();
        foreach (ref readonly ElvenGrowthJob job in settlement.Jobs)
        {
            if (job.IsFoundation || obstacles.Count >= 6)
            {
                continue;
            }

            for (int i = job.OpCount - 1; i >= 0; i--)
            {
                ElvenVoxelOp op = settlement.VoxelOps[job.OpStart + i];
                if (!op.IsCarve && world.GetVoxel(op.X, op.Y, op.Z).IsAir)
                {
                    world.SetVoxel(op.X, op.Y, op.Z, Voxel.CreateSolid(MaterialId.RockGranite));
                    obstacles.Add((op.X, op.Y, op.Z));
                    break;
                }
            }
        }
        Assert.True(obstacles.Count >= 3);

        Dictionary<(int X, int Y, int Z), Voxel> before = ElvenTestGrove.Snapshot(world, grove);
        var carveCells = new HashSet<(int, int, int)>();
        var growCells = new Dictionary<(int, int, int), ElvenVoxelOp>();
        foreach (ref readonly ElvenVoxelOp op in settlement.VoxelOps)
        {
            if (op.IsCarve)
            {
                carveCells.Add((op.X, op.Y, op.Z));
            }
            else
            {
                growCells.TryAdd((op.X, op.Y, op.Z), op);
            }
        }

        Assert.True(settlement.GrowFoundation(world));
        int sung = ElvenTestGrove.SingEverything(settlement, world);
        Assert.True(sung > 300, $"Song must write hundreds of voxels, wrote {sung}.");

        // Every job of a connected tree is done.
        foreach (ref readonly ElvenGrowthJob job in settlement.Jobs)
        {
            Assert.True(job.IsDone);
        }
        Assert.Equal(settlement.JobCount, settlement.JobsDone);
        Assert.Equal(settlement.BridgesTotal, settlement.BridgesDone);

        Dictionary<(int X, int Y, int Z), Voxel> after = ElvenTestGrove.Snapshot(world, grove);

        // 1. No voxel that existed before was overwritten. A voxel may only vanish where the plan opens living wood.
        int opened = 0;
        foreach (var (cell, old) in before)
        {
            if (after.TryGetValue(cell, out Voxel now))
            {
                Assert.True(old == now, $"Voxel at {cell} was overwritten: {old.Material} -> {now.Material}.");
            }
            else
            {
                opened++;
                Assert.Contains(cell, carveCells);
                Assert.True(old.Material is MaterialId.WoodRedwood or MaterialId.FloraLeaves, $"Only living wood or leaf may be opened, {old.Material} was removed.");
            }
        }
        Assert.True(opened > 0);

        // 2. Every new voxel is a planned growth step with the planned real material.
        int grown = 0;
        int vines = 0;
        int lanterns = 0;
        foreach (var (cell, now) in after)
        {
            if (before.ContainsKey(cell))
            {
                continue;
            }

            grown++;
            Assert.True(growCells.TryGetValue(cell, out ElvenVoxelOp op), $"Unplanned voxel at {cell}.");
            Assert.Equal((MaterialId)op.Material, now.Material);
            Assert.True(now.IsSolid);
            if (now.Material == MaterialId.FloraVine)
            {
                vines++;
            }
            if (now.Material == MaterialId.FloraBioluminescentFungus)
            {
                lanterns++;
                Assert.True(now.Bioluminescence > 0 && now.IsEmissive, "A lantern must glow.");
            }
        }
        Assert.True(vines > 0, "Bridges carry vine edges.");
        Assert.True(lanterns > 0, "Talans carry lanterns.");

        // 3. The stones are still stones.
        foreach ((int x, int y, int z) in obstacles)
        {
            Assert.Equal(MaterialId.RockGranite, world.GetVoxel(x, y, z).Material);
        }

        // 4. The change queue reported exactly the changes.
        Assert.Equal(grown + opened, settlement.VoxelsGrown);
        Assert.Equal((ulong)(grown + opened), settlement.ModificationCount);
        var buffer = new ElvenVoxelChange[64];
        int drained = 0;
        int n;
        while ((n = settlement.DrainModifiedVoxels(buffer)) > 0)
        {
            for (int i = 0; i < n; i++)
            {
                ElvenVoxelChange change = buffer[i];
                Assert.Equal(change.Material, (ushort)world.GetVoxel(change.X, change.Y, change.Z).Material);
            }
            drained += n;
        }
        Assert.Equal(Math.Min(grown + opened, ElvenCanopySettlement.ModifiedVoxelCapacity), drained);
        Assert.Equal(grown + opened - drained, settlement.ModifiedVoxelsDropped);
        Assert.Equal(0, settlement.PendingModifiedVoxels);

        // 5. In the synthetic grove the far tree is out of bridge range and stays wild.
        if (synthetic)
        {
            Assert.False(settlement.IsTreeConnected(3));
            Assert.True(settlement.IsTreeConnected(1) && settlement.IsTreeConnected(2));
            Assert.True(settlement.BridgesTotal >= 2);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NavGraph_NodesAndEdgesOpenOnlyAfterTheirVoxelsExist(bool synthetic)
    {
        GiantRedwoodSite[] grove = synthetic ? ElvenTestGrove.SyntheticGrove() : ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(TestSeed, grove, new ContinuousParameterBank());

        foreach (ref readonly ElvenNavNode node in settlement.Nodes)
        {
            Assert.False(node.IsOpen);
        }
        foreach (ref readonly ElvenNavEdge edge in settlement.Edges)
        {
            Assert.False(edge.IsOpen);
        }

        Assert.True(settlement.GrowFoundation(world));
        int openNodesSeen = 0;
        int openEdgesSeen = 0;
        int steps = 0;
        bool progress = true;
        while (progress && steps < 200000)
        {
            progress = false;
            for (int j = 0; j < settlement.JobCount; j++)
            {
                if (!settlement.IsJobAvailable(j, world))
                {
                    continue;
                }

                // A few voxels at a time, then check the whole graph against the world.
                int cursorBefore = settlement.Jobs[j].OpCursor;
                settlement.AdvanceJob(j, 3.0f, world);
                progress |= settlement.Jobs[j].OpCursor != cursorBefore || settlement.Jobs[j].IsDone;
                steps++;
            }

            openNodesSeen = 0;
            openEdgesSeen = 0;
            for (int n = 0; n < settlement.NodeCount; n++)
            {
                ElvenNavNode node = settlement.Nodes[n];
                ElvenGrowthJob support = settlement.Jobs[node.SupportJob];
                Assert.Equal(support.IsDone, node.IsOpen);
                if (!node.IsOpen)
                {
                    continue;
                }

                openNodesSeen++;
                Assert.True(ElvenTestGrove.IsSupported(world, node.Position), $"Open node {n} at {node.Position} has no voxel to stand on.");

                // Every growth voxel of the job that carries the node exists in the world.
                for (int i = 0; i < support.OpCount; i++)
                {
                    ElvenVoxelOp op = settlement.VoxelOps[support.OpStart + i];
                    if (!op.IsCarve)
                    {
                        Assert.False(world.GetVoxel(op.X, op.Y, op.Z).IsAir, $"Node {n} is open but a voxel of its job is missing.");
                    }
                }
            }

            for (int e = 0; e < settlement.EdgeCount; e++)
            {
                ElvenNavEdge edge = settlement.Edges[e];
                Assert.Equal(settlement.Nodes[edge.NodeA].IsOpen && settlement.Nodes[edge.NodeB].IsOpen, edge.IsOpen);
                if (!edge.IsOpen)
                {
                    continue;
                }

                openEdgesSeen++;

                // A walker on an open edge is held by real voxels along the whole edge.
                for (float s = 0.0f; s <= edge.Length; s += 0.25f)
                {
                    Vector3 feet = settlement.EvaluateEdgePosition(e, edge.NodeA, s);
                    Assert.True(ElvenTestGrove.IsSupported(world, feet), $"Edge {e} ({edge.Kind}) has no support at {feet} (s={s}).");
                    if (edge.Kind != ElvenNavEdgeKind.Climb)
                    {
                        // Head room: the walker's cell is not solid above knee height.
                        int x = (int)MathF.Floor(feet.X);
                        int y = (int)MathF.Floor(feet.Y);
                        int z = (int)MathF.Floor(feet.Z);
                        Assert.False(world.GetVoxel(x, y + 1, z).IsSolid, $"Edge {e} ({edge.Kind}) is blocked at {feet}.");
                    }
                }
            }
        }

        Assert.Equal(settlement.JobCount, settlement.JobsDone);
        Assert.Equal(settlement.NodeCount, openNodesSeen);
        Assert.Equal(settlement.EdgeCount, openEdgesSeen);

        // The whole graph is one piece: every node is reachable from the heart dwelling.
        for (int n = 0; n < settlement.NodeCount; n++)
        {
            if (n != settlement.HeartDwellingNode)
            {
                Assert.True(settlement.FindNextHop(settlement.HeartDwellingNode, n) >= 0, $"Node {n} is not reachable.");
            }
        }
        Assert.Equal(-1, settlement.FindNextHop(settlement.HeartDwellingNode, settlement.HeartDwellingNode));
    }

    [Theory]
    [InlineData(2.0f, 1.5f, 6.0f, 0.0f)]
    [InlineData(4.0f, 2.3f, 12.0f, 0.15f)]
    [InlineData(6.0f, 1.88f, 4.0f, 0.25f)]
    public void Plan_WithOtherSliderValues_StillGrowsAWalkableSettlement(float talanWidth, float stature, float spacing, float sag)
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.SyntheticGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.ElvenTalanWidth, talanWidth);
        bank.SetSliderValue(SliderId.ElvenStature, stature);
        bank.SetSliderValue(SliderId.ElvenDwellingSpacing, spacing);
        bank.SetSliderValue(SliderId.ElvenBridgeSagRatio, sag);
        var settlement = new ElvenCanopySettlement(TestSeed, grove, bank);
        Assert.False(settlement.IsPlanTruncated);

        Assert.True(settlement.GrowFoundation(world));
        ElvenTestGrove.SingEverything(settlement, world);
        Assert.Equal(settlement.JobCount, settlement.JobsDone);

        for (int n = 0; n < settlement.NodeCount; n++)
        {
            Assert.True(settlement.Nodes[n].IsOpen);
            Assert.True(ElvenTestGrove.IsSupported(world, settlement.Nodes[n].Position), $"Node {n} at {settlement.Nodes[n].Position} has no support.");
        }

        for (int e = 0; e < settlement.EdgeCount; e++)
        {
            ElvenNavEdge edge = settlement.Edges[e];
            Assert.True(edge.IsOpen);
            for (float s = 0.0f; s <= edge.Length; s += 0.25f)
            {
                Assert.True(ElvenTestGrove.IsSupported(world, settlement.EvaluateEdgePosition(e, edge.NodeA, s)), $"Edge {e} ({edge.Kind}) has no support at s={s}.");
            }
        }
    }

    [Fact]
    public void Bridge_IsASaggingFourConnectedDeckOfRedwood_WithVineEdges()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var bank = new ContinuousParameterBank();
        var settlement = new ElvenCanopySettlement(TestSeed, grove, bank);

        ElvenGrowthJob bridge = default;
        foreach (ref readonly ElvenGrowthJob job in settlement.Jobs)
        {
            if (job.Kind == ElvenGrowthJobKind.Bridge)
            {
                bridge = job;
            }
        }
        Assert.True(bridge.OpCount > 0);

        var deck = new List<ElvenVoxelOp>();
        var vines = new List<ElvenVoxelOp>();
        for (int i = 0; i < bridge.OpCount; i++)
        {
            ElvenVoxelOp op = settlement.VoxelOps[bridge.OpStart + i];
            (op.Material == (ushort)MaterialId.WoodRedwood ? deck : vines).Add(op);
            Assert.True(op.Material == (ushort)MaterialId.WoodRedwood || op.Material == (ushort)MaterialId.FloraVine);
        }

        // The deck is one unbroken walk: each step moves one voxel along X or Z and at most one voxel up or down.
        for (int i = 1; i < deck.Count; i++)
        {
            int horizontal = Math.Abs(deck[i].X - deck[i - 1].X) + Math.Abs(deck[i].Z - deck[i - 1].Z);
            Assert.Equal(1, horizontal);
            Assert.True(Math.Abs(deck[i].Y - deck[i - 1].Y) <= 1);
        }

        // It joins the two lowest talans and hangs below both ends in the middle (sag slider).
        int floorA = settlement.GetTalanFloorY(bridge.TreeA, 0);
        int floorB = settlement.GetTalanFloorY(bridge.TreeB, 0);
        Assert.Equal(floorA, deck[0].Y);
        Assert.Equal(floorB, deck[^1].Y);
        int lowest = int.MaxValue;
        foreach (ElvenVoxelOp op in deck)
        {
            lowest = Math.Min(lowest, op.Y);
        }
        Assert.True(lowest < Math.Min(floorA, floorB), "The bridge must sag.");
        float span = bank.GetSliderValue(SliderId.ElvenBridgeSpanLimit);
        Assert.True(deck.Count <= span + 12, "The bridge is not longer than the span limit allows.");

        // Vine edges run beside the deck at deck level and never sit above or below a deck voxel.
        Assert.True(vines.Count >= deck.Count);
        foreach (ElvenVoxelOp vine in vines)
        {
            bool besideDeck = false;
            foreach (ElvenVoxelOp plank in deck)
            {
                Assert.False(plank.X == vine.X && plank.Z == vine.Z);
                besideDeck |= plank.Y == vine.Y && Math.Abs(plank.X - vine.X) + Math.Abs(plank.Z - vine.Z) == 1;
            }
            Assert.True(besideDeck);
        }
    }

    [Fact]
    public void GrownVoxels_AreRestampedAfterChunkRegeneration_AndDamagedJobsReopen()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(TestSeed, grove, new ContinuousParameterBank());
        Assert.True(settlement.GrowFoundation(world));
        ElvenTestGrove.SingEverything(settlement, world);
        Dictionary<(int X, int Y, int Z), Voxel> complete = ElvenTestGrove.Snapshot(world, grove);

        // 1. The world streamer regenerates the grove: a fresh world holds only the wild trees.
        VoxelWorld regenerated = ElvenTestGrove.BuildWorld(grove);
        int restamped = settlement.RestampGrownVoxels(regenerated);
        Assert.True(restamped > 300);
        Dictionary<(int X, int Y, int Z), Voxel> restored = ElvenTestGrove.Snapshot(regenerated, grove);
        Assert.Equal(complete.Count, restored.Count);
        foreach (var (cell, voxel) in complete)
        {
            Assert.True(restored.TryGetValue(cell, out Voxel again) && again == voxel, $"Voxel at {cell} was not restored.");
        }
        Assert.Equal(0, settlement.RestampGrownVoxels(regenerated));

        // 2. Someone breaks three deck voxels of the bridge. The sweep finds the gap and the job reopens.
        int bridgeJob = -1;
        for (int j = 0; j < settlement.JobCount; j++)
        {
            if (settlement.Jobs[j].Kind == ElvenGrowthJobKind.Bridge)
            {
                bridgeJob = j;
            }
        }
        ElvenGrowthJob bridge = settlement.Jobs[bridgeJob];
        var broken = new List<ElvenVoxelOp>();
        for (int i = bridge.OpCount / 4; broken.Count < 3; i++)
        {
            ElvenVoxelOp op = settlement.VoxelOps[bridge.OpStart + i];
            if (op.Material == (ushort)MaterialId.WoodRedwood)
            {
                Assert.True(world.SetVoxel(op.X, op.Y, op.Z, Voxel.Air));
                broken.Add(op);
            }
        }

        int doneBefore = settlement.JobsDone;
        int openNodes = 0;
        foreach (ref readonly ElvenNavNode node in settlement.Nodes)
        {
            openNodes += node.IsOpen ? 1 : 0;
        }

        for (int tick = 0; tick < settlement.VoxelOpCount + settlement.JobCount + 8 && settlement.Jobs[bridgeJob].IsDone; tick++)
        {
            settlement.MaintainGrownVoxels(world, verifyBudget: 1);
        }

        Assert.False(settlement.Jobs[bridgeJob].IsDone);
        Assert.Equal(doneBefore - 1, settlement.JobsDone);
        Assert.Equal(settlement.BridgesTotal - 1, settlement.BridgesDone);
        Assert.True(settlement.IsJobAvailable(bridgeJob, world));

        // Nodes stay open once opened (documented rule), and song closes the gap again.
        int stillOpen = 0;
        foreach (ref readonly ElvenNavNode node in settlement.Nodes)
        {
            stillOpen += node.IsOpen ? 1 : 0;
        }
        Assert.Equal(openNodes, stillOpen);

        for (int guard = 0; guard < 100000 && settlement.JobsDone < settlement.JobCount; guard++)
        {
            settlement.MaintainGrownVoxels(world, verifyBudget: 1);
            for (int j = 0; j < settlement.JobCount; j++)
            {
                if (settlement.IsJobAvailable(j, world))
                {
                    settlement.AdvanceJob(j, 1.0f, world);
                }
            }
        }

        Assert.Equal(settlement.JobCount, settlement.JobsDone);
        foreach (ElvenVoxelOp op in broken)
        {
            Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(op.X, op.Y, op.Z).Material);
        }
    }

    [Fact]
    public void SettlementValueTypes_AreBlittable()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenVoxelOp>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenVoxelChange>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenGrowthJob>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenNavNode>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenNavEdge>());
    }

    [Fact]
    public void CreateForNearestGrove_OnTestSeed_FindsTheGrove_OrReturnsNullWhenNoneIsInRange()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        var bank = new ContinuousParameterBank();

        Assert.Null(ElvenCanopySettlement.CreateForNearestGrove(TestSeed, stratigraphy, bank, 0, 0, maxRadiusChunks: 100));

        ElvenCanopySettlement? settlement = ElvenCanopySettlement.CreateForNearestGrove(TestSeed, stratigraphy, bank, 0, 0, maxRadiusChunks: 400);
        Assert.NotNull(settlement);
        Assert.Equal(2, settlement!.TreeCount);
        int expectedSurfY = stratigraphy.GetSurfaceElevation(344, -2968);
        Assert.True(expectedSurfY > stratigraphy.SeaLevelY);
        Assert.Equal(new GiantRedwoodSite(344, expectedSurfY, -2968, 80), settlement.GetTree(0));
        Assert.Equal(TestSeed, settlement.WorldSeed);
    }
}
