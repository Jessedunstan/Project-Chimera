using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Xunit;

namespace Chimera.Tests.Simulation;

public sealed class TreeChlorophyllOverhaulTests
{
    private const ulong CanonicalTestSeed = 0x03249654F4F44954UL;

    private static SoilFertilitySample CreateFertileForestSoil() =>
        new SoilFertilitySample(
            moisture01: 0.85f,
            organicNitrogen01: 0.88f,
            mineralDepthMeters: 4.5f,
            windExposure01: 0.10f,
            slopeDeg: 4.0f);

    private static bool IsFiniteVector3(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [Fact]
    public void All14Species_HaveValidDistinctProfiles_AndUniversalSpecies22AreCovered()
    {
        ProceduralTreeSpecies[] allSpecies = Enum.GetValues<ProceduralTreeSpecies>();
        Assert.Equal(ProceduralTreeGenomeEngine.SpeciesCount, allSpecies.Length);
        Assert.Equal(14, allSpecies.Length);

        var styleIndices = new HashSet<byte>();
        var distinctSignatures = new HashSet<(
            TreeCrownProfile CrownProfile,
            float MinH,
            float MaxH,
            float BaseR,
            float CanopyR,
            float CrownStart,
            float Droop,
            float Curl,
            Vector3 BarkColor,
            Vector3 LeafColor)>();

        SoilFertilitySample soil = CreateFertileForestSoil();
        var branchBuf = new TreeBranchSegment[ProceduralTreeGenomeEngine.MaxBranchSegmentsPerTree];
        var clusterBuf = new TreeFoliageCluster[ProceduralTreeGenomeEngine.MaxFoliageClustersPerTree];

        for (int i = 0; i < allSpecies.Length; i++)
        {
            ProceduralTreeSpecies species = allSpecies[i];
            TreeSpeciesGenomeProfile profile = ProceduralTreeGenomeEngine.GetSpeciesProfile(species);
            TreeSpeciesGenomeProfile byByte = ProceduralTreeGenomeEngine.GetSpeciesProfile((byte)species);

            Assert.Equal(species, profile.Species);
            Assert.Equal(species, byByte.Species);
            Assert.True(profile.MinHeightMeters > 0.0f && float.IsFinite(profile.MinHeightMeters));
            Assert.True(profile.MaxHeightMeters >= profile.MinHeightMeters && float.IsFinite(profile.MaxHeightMeters));
            Assert.True(profile.BaseRadiusRatio > 0.0f && float.IsFinite(profile.BaseRadiusRatio));
            Assert.True(profile.CanopyRadiusRatio > 0.0f && float.IsFinite(profile.CanopyRadiusRatio));
            Assert.InRange(profile.CrownStartFraction, 0.05f, 0.95f);
            Assert.True(profile.MaxBranchOrder >= 2);
            Assert.NotEqual(MaterialId.None, profile.WoodMaterial);
            Assert.NotEqual(MaterialId.None, profile.FoliageMaterial);
            Assert.InRange(profile.BarkRoughness01, 0.0f, 1.0f);
            Assert.InRange(profile.SubsurfaceTranslucency01, 0.0f, 1.0f);
            Assert.True(profile.BioluminescenceIntensity >= 0.0f && float.IsFinite(profile.BioluminescenceIntensity));
            Assert.True(IsFiniteVector3(profile.BarkColorLinear));
            Assert.True(IsFiniteVector3(profile.BarkHighlightLinear));
            Assert.True(IsFiniteVector3(profile.LeafColorLinear));
            Assert.True(IsFiniteVector3(profile.LeafTipColorLinear));
            Assert.True(IsFiniteVector3(profile.BioluminescenceColorLinear));

            Assert.True(styleIndices.Add(profile.LeafCardStyleIndex), $"Duplicate LeafCardStyleIndex for {species}");
            Assert.True(
                distinctSignatures.Add((
                    profile.CrownProfile,
                    profile.MinHeightMeters,
                    profile.MaxHeightMeters,
                    profile.BaseRadiusRatio,
                    profile.CanopyRadiusRatio,
                    profile.CrownStartFraction,
                    profile.BranchDroop,
                    profile.BranchCurl,
                    profile.BarkColorLinear,
                    profile.LeafColorLinear)),
                $"Profile parameters for {species} are not distinct.");

            TreeGenomeParams genomeA = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, 120 + i, -40 - i, in soil, species);
            TreeGenomeParams genomeB = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, 120 + i, -40 - i, in soil, species);
            Assert.Equal(genomeA, genomeB);
            Assert.Equal((byte)species, genomeA.SpeciesId);
            Assert.True(genomeA.TrunkHeightMeters > 0.0f && float.IsFinite(genomeA.TrunkHeightMeters));
            Assert.True(genomeA.TrunkRadiusMeters > 0.0f && float.IsFinite(genomeA.TrunkRadiusMeters));
            Assert.True(genomeA.CanopyRadiusMeters > 0.0f && float.IsFinite(genomeA.CanopyRadiusMeters));
            Assert.True(genomeA.WoodStiffnessGpa > 0.0f && float.IsFinite(genomeA.WoodStiffnessGpa));
            Assert.True(genomeA.BiomassScore > 0.0f && float.IsFinite(genomeA.BiomassScore));

            TreeVisualGenome visual = ProceduralTreeGenomeEngine.ResolveVisualGenome(in genomeA);
            Assert.Equal(species, visual.Species);
            Assert.Equal(profile.CrownProfile, visual.CrownProfile);
            Assert.True(IsFiniteVector3(visual.BarkColorLinear));
            Assert.True(IsFiniteVector3(visual.LeafColorLinear));

            TreeSkeletonResult skel = ProceduralTreeGenomeEngine.GenerateTreeSkeleton(in genomeA, branchBuf, clusterBuf);
            Assert.True(skel.BranchSegmentCount > 0);
            Assert.True(skel.FoliageClusterCount > 0);
        }

        // Verify all 22 UniversalTreeSpeciesId catalog values (1..22) map cleanly and generate valid genomes + skeletons
        UniversalTreeSpeciesId[] allUniversal = Enum.GetValues<UniversalTreeSpeciesId>();
        int nonNoneCount = 0;
        var mappedSpeciesCovered = new HashSet<ProceduralTreeSpecies>();

        for (int i = 0; i < allUniversal.Length; i++)
        {
            UniversalTreeSpeciesId uid = allUniversal[i];
            ProceduralTreeSpecies mapped = ProceduralTreeGenomeEngine.MapUniversalSpecies(uid);
            Assert.True(Enum.IsDefined(mapped));

            if (uid == UniversalTreeSpeciesId.None)
            {
                Assert.Equal(ProceduralTreeSpecies.AncientOak, mapped);
                continue;
            }

            nonNoneCount++;
            mappedSpeciesCovered.Add(mapped);

            TreeGenomeParams uGenome = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, 300 + (int)uid, 400 - (int)uid, in soil, uid);
            Assert.Equal((byte)mapped, uGenome.SpeciesId);

            TreeSkeletonResult uSkel = ProceduralTreeGenomeEngine.GenerateTreeSkeleton(in uGenome, branchBuf, clusterBuf);
            Assert.True(uSkel.BranchSegmentCount > 0, $"Universal species {uid} produced no branch segments");
            Assert.True(uSkel.FoliageClusterCount > 0, $"Universal species {uid} produced no foliage clusters");
        }

        Assert.Equal(22, nonNoneCount);
        Assert.True(mappedSpeciesCovered.Count >= 10, $"Expected broad species coverage across 22 universal IDs, got {mappedSpeciesCovered.Count}");
    }

    [Theory]
    [InlineData(ProceduralTreeSpecies.GiantRedwood)]
    [InlineData(ProceduralTreeSpecies.AlienWorldTree)]
    public void GiantSpecies_Reach45MetersOrMore_WithFlaredButtressRootsAndMultiOrderBranches(ProceduralTreeSpecies species)
    {
        SoilFertilitySample fertileSoil = CreateFertileForestSoil();
        TreeGenomeParams genome = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, 512, -256, in fertileSoil, species);

        Assert.True(genome.TrunkHeightMeters >= 45.0f, $"{species} TrunkHeightMeters={genome.TrunkHeightMeters} should be >= 45m");

        var branches = new TreeBranchSegment[ProceduralTreeGenomeEngine.MaxBranchSegmentsPerTree];
        var clusters = new TreeFoliageCluster[ProceduralTreeGenomeEngine.MaxFoliageClustersPerTree];

        TreeSkeletonResult skel = ProceduralTreeGenomeEngine.GenerateTreeSkeleton(in genome, branches, clusters);

        Assert.True(skel.PeakHeightMeters >= 45.0f, $"{species} PeakHeightMeters={skel.PeakHeightMeters} should be >= 45m");
        Assert.True(skel.ButtressRootCount >= 5, $"{species} expected >= 5 buttress roots, got {skel.ButtressRootCount}");
        Assert.True(skel.FoliageClusterCount > 0);

        int trunkCount = 0;
        int buttressSegmentCount = 0;
        int flaredButtressCount = 0;
        int order1Count = 0;
        int order2Count = 0;
        int order3Count = 0;
        float maxSegmentY = 0.0f;

        for (int i = 0; i < skel.BranchSegmentCount; i++)
        {
            ref readonly TreeBranchSegment seg = ref branches[i];
            Assert.True(IsFiniteVector3(seg.Start));
            Assert.True(IsFiniteVector3(seg.End));
            Assert.True(seg.StartRadius > 0.0f && float.IsFinite(seg.StartRadius));
            Assert.True(seg.EndRadius > 0.0f && float.IsFinite(seg.EndRadius));
            Assert.Equal((byte)species, seg.SpeciesId);

            if (seg.ParentIndex != 0xFFFF)
            {
                Assert.InRange(seg.ParentIndex, 0, i - 1);
            }

            if (seg.End.Y > maxSegmentY) maxSegmentY = seg.End.Y;
            if (seg.Start.Y > maxSegmentY) maxSegmentY = seg.Start.Y;

            if (seg.SegmentKind == TreeBranchKind.Trunk)
            {
                trunkCount++;
                if (trunkCount == 1)
                {
                    Assert.True(seg.StartRadius > seg.EndRadius, $"{species} base trunk segment should taper/flare from root upward");
                }
            }
            else if (seg.SegmentKind == TreeBranchKind.ButtressRoot)
            {
                buttressSegmentCount++;
                float startRadialXZ = MathF.Sqrt((seg.Start.X * seg.Start.X) + (seg.Start.Z * seg.Start.Z));
                float endRadialXZ = MathF.Sqrt((seg.End.X * seg.End.X) + (seg.End.Z * seg.End.Z));
                if (endRadialXZ > startRadialXZ && seg.Start.Y > seg.End.Y)
                {
                    flaredButtressCount++;
                }
            }

            if (seg.Order == 1) order1Count++;
            else if (seg.Order == 2) order2Count++;
            else if (seg.Order >= 3) order3Count++;
        }

        Assert.True(trunkCount >= 5);
        Assert.True(buttressSegmentCount >= 5);
        Assert.True(flaredButtressCount >= 5, $"{species} expected flared outward-descending buttress segments, got {flaredButtressCount}");
        Assert.True(order1Count > 0, $"{species} missing Order 1 primary boughs");
        Assert.True(order2Count > 0, $"{species} missing Order 2 secondary limbs");
        Assert.True(order3Count > 0, $"{species} missing Order 3 terminal twigs");
        Assert.True(maxSegmentY >= 45.0f, $"{species} max segment Y={maxSegmentY} should reach >= 45m");
    }

    [Theory]
    [InlineData(ProceduralTreeSpecies.AlienCrystalSpire, TreeFoliageClusterFlags.CrystallineFacet)]
    [InlineData(ProceduralTreeSpecies.AlienBioluminescentWillow, TreeFoliageClusterFlags.HangingTendril)]
    [InlineData(ProceduralTreeSpecies.AlienSporeUmbrella, TreeFoliageClusterFlags.Bioluminescent)]
    [InlineData(ProceduralTreeSpecies.AlienVoidTendril, TreeFoliageClusterFlags.HangingTendril)]
    [InlineData(ProceduralTreeSpecies.AlienFloatingCanopy, TreeFoliageClusterFlags.FloatingCanopy)]
    [InlineData(ProceduralTreeSpecies.AlienWorldTree, TreeFoliageClusterFlags.Bioluminescent)]
    public void AlienSpecies_EmitEmissiveTypedClusters_WithUnitOutwardNormals(
        ProceduralTreeSpecies alienSpecies,
        TreeFoliageClusterFlags expectedSpecialFlag)
    {
        SoilFertilitySample fertileSoil = CreateFertileForestSoil();
        TreeGenomeParams genome = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, -77, 193, in fertileSoil, alienSpecies);
        TreeVisualGenome visual = ProceduralTreeGenomeEngine.ResolveVisualGenome(in genome);

        Assert.Equal(1, visual.IsAlien);
        Assert.True(visual.BioluminescenceIntensity > 0.0f);

        var branches = new TreeBranchSegment[ProceduralTreeGenomeEngine.MaxBranchSegmentsPerTree];
        var clusters = new TreeFoliageCluster[ProceduralTreeGenomeEngine.MaxFoliageClustersPerTree];

        TreeSkeletonResult skel = ProceduralTreeGenomeEngine.GenerateTreeSkeleton(in genome, in visual, branches, clusters);

        Assert.True(skel.BranchSegmentCount > 0);
        Assert.True(skel.FoliageClusterCount > 0);

        bool sawExpectedFlag = false;
        bool sawBioluminescent = false;

        for (int i = 0; i < skel.FoliageClusterCount; i++)
        {
            ref readonly TreeFoliageCluster cluster = ref clusters[i];
            Assert.True(IsFiniteVector3(cluster.Position));
            Assert.True(IsFiniteVector3(cluster.OutwardNormal));
            Assert.True(cluster.ClusterRadius > 0.0f && float.IsFinite(cluster.ClusterRadius));
            Assert.True(cluster.EmissiveIntensity > 0.0f && float.IsFinite(cluster.EmissiveIntensity),
                $"{alienSpecies} cluster {i} emitted zero EmissiveIntensity");
            Assert.Equal((byte)alienSpecies, cluster.SpeciesId);

            float normalLen = cluster.OutwardNormal.Length();
            Assert.InRange(normalLen, 0.9999f, 1.0001f);

            TreeFoliageClusterFlags specialMask =
                TreeFoliageClusterFlags.Bioluminescent
                | TreeFoliageClusterFlags.CrystallineFacet
                | TreeFoliageClusterFlags.HangingTendril
                | TreeFoliageClusterFlags.FloatingCanopy;
            Assert.NotEqual(TreeFoliageClusterFlags.None, cluster.ClusterFlags & specialMask);

            if ((cluster.ClusterFlags & TreeFoliageClusterFlags.Bioluminescent) != 0)
                sawBioluminescent = true;
            if ((cluster.ClusterFlags & expectedSpecialFlag) != 0)
                sawExpectedFlag = true;
        }

        Assert.True(sawBioluminescent, $"{alienSpecies} should emit Bioluminescent clusters");
        Assert.True(sawExpectedFlag, $"{alienSpecies} should emit {expectedSpecialFlag} clusters");

        if (expectedSpecialFlag == TreeFoliageClusterFlags.HangingTendril)
        {
            bool sawTendrilBranch = false;
            for (int i = 0; i < skel.BranchSegmentCount; i++)
            {
                if (branches[i].SegmentKind == TreeBranchKind.HangingTendril)
                {
                    sawTendrilBranch = true;
                    break;
                }
            }
            Assert.True(sawTendrilBranch, $"{alienSpecies} should emit HangingTendril branch segments");
        }
    }

    [Fact]
    public void SteadyState_1000Ticks_GenerateTreeSkeletonAndWindDeflection_ZeroBytesAllocated()
    {
        SoilFertilitySample soil = CreateFertileForestSoil();
        ProceduralTreeSpecies[] allSpecies = Enum.GetValues<ProceduralTreeSpecies>();
        var genomes = new TreeGenomeParams[allSpecies.Length];
        for (int i = 0; i < allSpecies.Length; i++)
        {
            genomes[i] = ProceduralTreeGenomeEngine.GenerateGenome(CanonicalTestSeed, 10 + i, 20 - i, in soil, allSpecies[i]);
        }

        var windSamples = new Vector2[]
        {
            new Vector2(6.5f, -2.0f),
            new Vector2(12.0f, 4.5f),
            new Vector2(-9.5f, 7.0f),
            new Vector2(3.0f, -11.0f),
            new Vector2(15.0f, 0.5f),
            new Vector2(-4.0f, -8.5f),
            new Vector2(8.0f, 9.0f),
            new Vector2(1.5f, 6.0f)
        };

        var branchBuffer = new TreeBranchSegment[ProceduralTreeGenomeEngine.MaxBranchSegmentsPerTree];
        var clusterBuffer = new TreeFoliageCluster[ProceduralTreeGenomeEngine.MaxFoliageClustersPerTree];

        // Warmup all species paths before measuring GC delta
        for (int i = 0; i < genomes.Length; i++)
        {
            ref readonly TreeGenomeParams g = ref genomes[i];
            ProceduralTreeGenomeEngine.GenerateTreeSkeleton(in g, branchBuffer, clusterBuffer);
            ProceduralTreeGenomeEngine.EvaluateWindDeflection(g.TrunkHeightMeters * 0.75f, g.TrunkHeightMeters, g.WoodStiffnessGpa, windSamples[i & 7]);
        }

        long totalBranches = 0;
        long totalClusters = 0;
        Vector3 windAccum = Vector3.Zero;

        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 1000; tick++)
        {
            ref readonly TreeGenomeParams g = ref genomes[tick % genomes.Length];
            TreeSkeletonResult skel = ProceduralTreeGenomeEngine.GenerateTreeSkeleton(in g, branchBuffer, clusterBuffer);
            Vector3 deflection = ProceduralTreeGenomeEngine.EvaluateWindDeflection(
                g.TrunkHeightMeters * 0.75f,
                g.TrunkHeightMeters,
                g.WoodStiffnessGpa,
                windSamples[tick & 7]);

            totalBranches += skel.BranchSegmentCount;
            totalClusters += skel.FoliageClusterCount;
            windAccum += deflection;
        }
        long afterBytes = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(totalBranches > 1000);
        Assert.True(totalClusters > 1000);
        Assert.True(windAccum.LengthSquared() > 0.0f);
        Assert.Equal(0L, afterBytes - beforeBytes);
    }
}
