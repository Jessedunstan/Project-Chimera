using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class ProceduralTreeGenomeTests
{
    private const ulong CanonicalTestSeed = 0x03249654F4F44954UL;

    [Fact]
    public void TreeGenome_DeterministicAndDrivenBySoilFertility()
    {
        var fertileLoam = new SoilFertilitySample(moisture01: 0.85f, organicNitrogen01: 0.90f, mineralDepthMeters: 3.2f, windExposure01: 0.12f, slopeDeg: 4.0f);
        var borealTerrace = new SoilFertilitySample(moisture01: 0.55f, organicNitrogen01: 0.42f, mineralDepthMeters: 1.8f, windExposure01: 0.30f, slopeDeg: 10.0f);
        var aridSlope = new SoilFertilitySample(moisture01: 0.14f, organicNitrogen01: 0.18f, mineralDepthMeters: 0.45f, windExposure01: 0.82f, slopeDeg: 32.0f);

        TreeGenomeParams fertileA = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, 440, 240, fertileLoam);
        TreeGenomeParams fertileB = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, 440, 240, fertileLoam);
        TreeGenomeParams conifer = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, 442, 240, borealTerrace);
        TreeGenomeParams aridTree = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, 446, 240, aridSlope);

        Assert.Equal(fertileA, fertileB);
        Assert.Equal(0, fertileA.SpeciesId); // Broadleaf Oak
        Assert.Equal(1, conifer.SpeciesId);  // Boreal Conifer
        Assert.Equal(2, aridTree.SpeciesId); // Wind-pruned Krummholz
        Assert.True(fertileA.TrunkHeightMeters > aridTree.TrunkHeightMeters * 1.6f);
        Assert.True(fertileA.CanopyRadiusMeters > aridTree.CanopyRadiusMeters);

        Span<TreeMicroVoxelNode> fertileNodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
        Span<TreeMicroVoxelNode> coniferNodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
        Span<TreeMicroVoxelNode> aridNodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];

        int fertileCount = ProceduralTreeGenomeEngine.RasterizeTreeToMicroBricks(in fertileA, fertileNodes);
        int coniferCount = ProceduralTreeGenomeEngine.RasterizeTreeToMicroBricks(in conifer, coniferNodes);
        int aridCount = ProceduralTreeGenomeEngine.RasterizeTreeToMicroBricks(in aridTree, aridNodes);

        int fertileSubVoxels = ProceduralTreeGenomeEngine.CountTotalOccupiedSubVoxels(fertileNodes, fertileCount);
        int aridSubVoxels = ProceduralTreeGenomeEngine.CountTotalOccupiedSubVoxels(aridNodes, aridCount);

        Assert.True(fertileCount > 8);
        Assert.True(coniferCount > 4);
        Assert.True(aridCount > 2);
        Assert.True(fertileSubVoxels > aridSubVoxels * 2);

        // Verify surface foliage uses real surface leaf/needle materials (never cave fungi)
        bool sawOakLeaf = false;
        for (int i = 0; i < fertileCount; i++)
        {
            if (fertileNodes[i].IsFoliage == 1)
            {
                Assert.Equal(MaterialId.FloraLeaves, fertileNodes[i].Material);
                sawOakLeaf = true;
            }
        }
        bool sawNeedleLeaf = false;
        for (int i = 0; i < coniferCount; i++)
        {
            if (coniferNodes[i].IsFoliage == 1)
            {
                Assert.Equal(MaterialId.FloraNeedleLeaves, coniferNodes[i].Material);
                sawNeedleLeaf = true;
            }
        }
        Assert.True(sawOakLeaf);
        Assert.True(sawNeedleLeaf);
    }

    [Fact]
    public void TreeAxeStrike_InverseWindTransformCarvesAndFellsTrunk_ZeroAlloc()
    {
        var soil = new SoilFertilitySample(moisture01: 0.80f, organicNitrogen01: 0.82f, mineralDepthMeters: 2.8f, windExposure01: 0.25f, slopeDeg: 5.0f);
        TreeGenomeParams genome = ProceduralTreeGenomeEngine.GenerateGenome(9911UL, 12, -8, soil);

        var nodeBuffer = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
        int nodeCount = ProceduralTreeGenomeEngine.RasterizeTreeToMicroBricks(in genome, nodeBuffer);

        Vector3 rootWorld = new Vector3(440.0f, 60.0f, 240.0f);
        Vector2 galeWind = new Vector2(14.0f, -6.0f);

        float targetLocalY = 1.5f;
        Vector3 windSwayAtKerf = ProceduralTreeGenomeEngine.EvaluateWindDeflection(targetLocalY, genome.TrunkHeightMeters, genome.WoodStiffnessGpa, galeWind);
        Vector3 swayedWorldHit = rootWorld + new Vector3(0.0f, targetLocalY, 0.0f) + windSwayAtKerf;

        TreeChopResult firstStrike = ProceduralTreeGenomeEngine.ApplyAxeStrike(
            swayedWorldHit,
            rootWorld,
            galeWind,
            strikeRadiusMeters: 0.42f,
            in genome,
            nodeBuffer,
            nodeCount,
            out MicroVoxelBrick8x8x8 splinters);

        Assert.True(firstStrike.CarvedMicroVoxels > 0);
        Assert.False(splinters.IsEmpty);
        Assert.True(firstStrike.RemainingTrunkCrossSection01 < 0.99f);

        TreeChopResult finalStrike = firstStrike;
        for (int swing = 0; swing < 8 && !finalStrike.TreeFelled; swing++)
        {
            Vector3 offset = new Vector3((swing % 3 - 1) * 0.22f, 0.0f, (swing / 3 - 1) * 0.18f);
            finalStrike = ProceduralTreeGenomeEngine.ApplyAxeStrike(
                swayedWorldHit + offset,
                rootWorld,
                galeWind,
                strikeRadiusMeters: 0.55f,
                in genome,
                nodeBuffer,
                nodeCount,
                out _);
        }

        Assert.True(finalStrike.TreeFelled);
        Assert.True(finalStrike.RemainingTrunkCrossSection01 < 0.25f);

        // Warmup + strict 0-byte steady-state GC allocation check
        ProceduralTreeGenomeEngine.EvaluateWindDeflection(2.0f, genome.TrunkHeightMeters, genome.WoodStiffnessGpa, galeWind);
        ProceduralTreeGenomeEngine.ApplyAxeStrike(swayedWorldHit, rootWorld, galeWind, 0.10f, in genome, nodeBuffer, nodeCount, out _);

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        Vector3 accum = Vector3.Zero;
        for (int i = 0; i < 1000; i++)
        {
            accum += ProceduralTreeGenomeEngine.EvaluateWindDeflection(1.0f + (i % 5), genome.TrunkHeightMeters, genome.WoodStiffnessGpa, galeWind);
            ProceduralTreeGenomeEngine.ApplyAxeStrike(swayedWorldHit, rootWorld, galeWind, 0.05f, in genome, nodeBuffer, nodeCount, out _);
        }
        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(accum.LengthSquared() > 0.0f);
        Assert.Equal(0L, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void NaturalForestPlacement_IsDeterministic_RejectsWaterAndCliffs_EnforcesSpacing_ZeroAlloc()
    {
        var stratigraphy = new GeologicalStratigraphyGenerator(CanonicalTestSeed);
        Span<NaturalTreePlacement> chunkA = stackalloc NaturalTreePlacement[NaturalForestPlacementEngine.MaxTreesPerChunk];
        Span<NaturalTreePlacement> chunkB = stackalloc NaturalTreePlacement[NaturalForestPlacementEngine.MaxTreesPerChunk];

        var placed = new List<NaturalTreePlacement>();
        int speciesMask = 0;

        // Scan chunks around dry spawn/midlands on TEST SEED 3249654f4f44954
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(stratigraphy, CanonicalTestSeed);
        int baseCx = ((int)spawn.X) >> 4;
        int baseCz = ((int)spawn.Z) >> 4;
        for (int cx = baseCx - 8; cx <= baseCx + 8; cx++)
        {
            for (int cz = baseCz - 8; cz <= baseCz + 8; cz++)
            {
                int countA = NaturalForestPlacementEngine.GenerateChunkPlacements(stratigraphy, cx, cz, chunkA);
                int countB = NaturalForestPlacementEngine.GenerateChunkPlacements(stratigraphy, cx, cz, chunkB);
                Assert.Equal(countA, countB);

                for (int i = 0; i < countA; i++)
                {
                    Assert.Equal(chunkA[i], chunkB[i]);
                    ref readonly var tree = ref chunkA[i];
                    Assert.True(tree.ContinuousSurfaceY > stratigraphy.SeaLevelY, "No underwater tree placement");
                    Assert.True(tree.SlopeDeg <= NaturalForestPlacementEngine.MaxSlopeDegrees, "No cliff tree placement");
                    Assert.True(tree.StandSuitability01 >= NaturalForestPlacementEngine.MinStandSuitability, "No barren scree placement");
                    Assert.True(tree.RootSeatY <= tree.ContinuousSurfaceY - 0.12f, "Roots must seat firmly into terrain");
                    speciesMask |= 1 << tree.Genome.SpeciesId;
                    placed.Add(tree);
                }
            }
        }

        Assert.True(placed.Count >= 20, $"Expected natural forest stands on test seed, found {placed.Count}");
        Assert.True((speciesMask & 0b11) != 0, "Expected broadleaf oak or conifer trees on surface stands");

        // Enforce non-overlapping trunks across all placed trees (including cross-chunk neighbors)
        for (int i = 0; i < placed.Count; i++)
        {
            for (int j = i + 1; j < placed.Count; j++)
            {
                float dx = placed[i].WorldX - placed[j].WorldX;
                float dz = placed[i].WorldZ - placed[j].WorldZ;
                float minTrunkClear = placed[i].Genome.TrunkRadiusMeters + placed[j].Genome.TrunkRadiusMeters;
                Assert.True((dx * dx) + (dz * dz) >= minTrunkClear * minTrunkClear, "Trunks must never overlap");
            }
        }

        // Strict 0-byte steady-state GC check
        NaturalForestPlacementEngine.GenerateChunkPlacements(stratigraphy, 28, -22, chunkA);
        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        int total = 0;
        for (int i = 0; i < 64; i++)
        {
            total += NaturalForestPlacementEngine.GenerateChunkPlacements(stratigraphy, 24 + (i & 7), -24 + ((i >> 3) & 7), chunkA);
        }
        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.True(total >= 0);
        Assert.Equal(0L, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void ActiveRagdollLimbEngine_SwingsCrossesContact_ZeroAlloc()
    {
        var arm = new ActiveRagdollLimbEngine();
        arm.SetHeldItem(new HeldItemPhysicsProfile(2.4f, 0.65f, 1.25f, 0.9f, ItemQualityTier.Fine));
        Assert.True(arm.RequestPhysicalSwing());

        bool crossed = false;
        for (int i = 0; i < 60; i++)
        {
            var snap = arm.Step(1.0f / 60.0f, new Vector3(1.5f, 0f, 0f), new Vector3(0f, 0f, -1f), 0f, 0f, true, false);
            if (snap.ContactJustCrossed)
            {
                crossed = true;
                arm.ApplyImpactRecoilImpulse(0.45f, snap.LiveTipVelocityMs);
            }
        }
        Assert.True(crossed);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++)
        {
            arm.Step(1.0f / 60.0f, Vector3.Zero, new Vector3(0f, 0f, -1f), 0f, 0f, true, false);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }
}
