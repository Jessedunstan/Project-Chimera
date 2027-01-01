using System;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Macro;

public class ProceduralMythAndWorkshopTests
{
    [Fact]
    public void CreationMyth_IsDeterministicAndPopulatesPantheon()
    {
        ulong testSeed = 0x3249654F4F44954UL;
        WorldCreationMyth m1 = ProceduralCreationMythEngine.Generate(testSeed);
        WorldCreationMyth m2 = ProceduralCreationMythEngine.Generate(testSeed);
        WorldCreationMyth mOther = ProceduralCreationMythEngine.Generate(testSeed ^ 0xABCDEF123456UL);

        Assert.Equal(m1.Origin, m2.Origin);
        Assert.Equal(m1.CreationAct, m2.CreationAct);
        Assert.Equal(m1.DominantSphere, m2.DominantSphere);
        Assert.Equal(m1.Deity0.Name.ToString(), m2.Deity0.Name.ToString());
        Assert.Equal(4, m1.DeityCount);
        Assert.NotEqual(default(MaterialId), m1.SacredMaterial);
        Assert.True(m1.RunicResonanceMultiplier >= 0.85f && m1.RunicResonanceMultiplier <= 1.35f);
        Assert.NotEqual(m1.Deity0.Name.ToString(), mOther.Deity0.Name.ToString());
    }

    [Fact]
    public void ProceduralWorkshopDiscovery_GeneratesWebAndUnlocksSequentially()
    {
        WorldCreationMyth myth = ProceduralCreationMythEngine.Generate(0x3249654F4F44954UL);
        Span<ProceduralWorkshopReaction> reactions = stackalloc ProceduralWorkshopReaction[ProceduralWorkshopDiscoveryEngine.DefaultReactionCount];

        int count = ProceduralWorkshopDiscoveryEngine.GenerateKnowledgeWeb(in myth, reactions);
        Assert.Equal(ProceduralWorkshopDiscoveryEngine.DefaultReactionCount, count);
        Assert.Equal(1, ProceduralWorkshopDiscoveryEngine.CountDiscovered(reactions));

        // Step research until a second reaction unlocks
        int unlocked = -1;
        for (int tick = 0; tick < 600; tick++)
        {
            unlocked = ProceduralWorkshopDiscoveryEngine.StepResearch(reactions, in myth, 10.0f, 1.0f / 60.0f);
            if (unlocked >= 0) break;
        }

        Assert.Equal(1, unlocked);
        Assert.Equal(2, ProceduralWorkshopDiscoveryEngine.CountDiscovered(reactions));
        Assert.False(string.IsNullOrWhiteSpace(reactions[1].Name.ToString()));
    }

    [Fact]
    public void ArtifactWorkshop_LinksProceduralArtifactNamesToCreationMyth()
    {
        WorldCreationMyth mythA = ProceduralCreationMythEngine.Generate(0x3249654F4F44954UL);
        WorldCreationMyth mythB = ProceduralCreationMythEngine.Generate(0x999999991111111UL);

        Span<DfStrangeMoodState> moodsA = stackalloc DfStrangeMoodState[1];
        Span<DfStrangeMoodState> moodsB = stackalloc DfStrangeMoodState[1];
        moodsA[0] = new DfStrangeMoodState(201, DfStrangeMoodType.Fey, DfCraftingDemandFlags.MetalBars, 100);
        moodsB[0] = new DfStrangeMoodState(201, DfStrangeMoodType.Fey, DfCraftingDemandFlags.MetalBars, 100);
        moodsA[0].DemandsSatisfied = moodsA[0].DemandsRequired;
        moodsB[0].DemandsSatisfied = moodsB[0].DemandsRequired;

        Span<DfArtifactRecord> outA = stackalloc DfArtifactRecord[1];
        Span<DfArtifactRecord> outB = stackalloc DfArtifactRecord[1];
        int countA = 0, countB = 0;

        DfArtifactWorkshopEngine.StepWithMyth(moodsA, outA, ref countA, 101, in mythA);
        DfArtifactWorkshopEngine.StepWithMyth(moodsB, outB, ref countB, 101, in mythB);

        Assert.Equal(1, countA);
        Assert.Equal(1, countB);
        Assert.StartsWith("The ", outA[0].Name.ToString());
        Assert.NotEqual(outA[0].Name.ToString(), outB[0].Name.ToString());
    }

    [Fact]
    public void SteadyState_60HzLoop_ZeroHeapAllocation()
    {
        WorldCreationMyth myth = ProceduralCreationMythEngine.Generate(0x3249654F4F44954UL);
        var reactions = new ProceduralWorkshopReaction[ProceduralWorkshopDiscoveryEngine.DefaultReactionCount];
        ProceduralWorkshopDiscoveryEngine.GenerateKnowledgeWeb(in myth, reactions);

        var moods = new DfStrangeMoodState[2];
        moods[0] = new DfStrangeMoodState(201, DfStrangeMoodType.Secretive, DfCraftingDemandFlags.RawStone, 10, timeoutTicks: 50000);
        var artifacts = new DfArtifactRecord[2];
        int artifactCount = 0;

        // Warmup
        ProceduralWorkshopDiscoveryEngine.StepResearch(reactions, in myth, 1.0f, 1.0f / 60.0f);
        DfArtifactWorkshopEngine.StepWithMyth(moods, artifacts, ref artifactCount, 11, in myth);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong tick = 12; tick < 1012; tick++)
        {
            ProceduralWorkshopDiscoveryEngine.StepResearch(reactions, in myth, 0.05f, 1.0f / 60.0f);
            DfArtifactWorkshopEngine.StepWithMyth(moods, artifacts, ref artifactCount, tick, in myth);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, delta);
    }

    [Fact]
    public void VoxelResonanceAndFaithSurge_ScaleDeterministically()
    {
        WorldCreationMyth myth = ProceduralCreationMythEngine.Generate(0x3249654F4F44954UL);
        float baseResonance = ProceduralWorkshopDiscoveryEngine.ComputeVoxelResonanceBonus(in myth, 0, 0, 0);
        float boostedResonance = ProceduralWorkshopDiscoveryEngine.ComputeVoxelResonanceBonus(in myth, 4, 2, 3);

        Assert.Equal(1.0f, baseResonance);
        Assert.True(boostedResonance > baseResonance);

        var art = new DfArtifactRecord(1001, new DfFixedString64("The Veilspun Adamant Sunblade"), 201, (ushort)MaterialId.MetalAdamantine, 50000.0f, 5.0f, 100);
        float surge = ProceduralWorkshopDiscoveryEngine.ComputeArtifactFaithSurge(in myth, in art);
        Assert.True(surge > 10.0f);
    }
}
