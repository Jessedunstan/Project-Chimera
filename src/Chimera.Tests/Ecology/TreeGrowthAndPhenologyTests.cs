using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class TreeGrowthAndPhenologyTests
{
    [Fact]
    public void NzPalm_GrowsOneFrondAtATime_IncreasesTrunkHeightWidthAndRings_BrownsBottomFronds_AndDropsWithDeterministicEvents()
    {
        var engine = new TreeGrowthAndPhenologyEngine(ticksPerYear: 14400UL, startSeason01: 0.25f);
        int palmIndex = engine.RegisterTree(
            rootPosition: new Vector3(12.0f, 4.0f, -8.0f),
            kind: TreePhenologyKind.NzPalm,
            initialHeightMeters: 2.5f,
            initialTrunkRadiusMeters: 0.16f,
            growthRateMultiplier: 1.0f);

        Assert.Equal(0, palmIndex);
        Assert.True(engine.TryGetTree(palmIndex, out TreePhenologyState initial));
        Assert.Equal(0.0f, initial.EmergingFrondProgress01);
        Assert.Equal(0, initial.FallenFrondCount);

        // Halfway through first frond (~240 ticks at 0.125 fronds/sec and 60 Hz):
        // EmergingFrondProgress01 rises 0 -> ~0.50 without completing yet.
        for (ulong t = 1; t <= 240; t++)
        {
            engine.Tick(t);
        }

        Assert.True(engine.TryGetTree(palmIndex, out TreePhenologyState midFirst));
        Assert.InRange(midFirst.EmergingFrondProgress01, 0.45f, 0.55f);
        Assert.Equal(initial.RingCount, midFirst.RingCount);
        Assert.Equal(initial.HeightMeters, midFirst.HeightMeters);
        Assert.Equal(initial.TrunkRadiusMeters, midFirst.TrunkRadiusMeters);

        // Complete first frond (~485 ticks total)
        for (ulong t = 241; t <= 485; t++)
        {
            engine.Tick(t);
        }

        Assert.True(engine.TryGetTree(palmIndex, out TreePhenologyState afterFirstFrond));
        Assert.Equal(initial.RingCount + 1, afterFirstFrond.RingCount);
        Assert.True(afterFirstFrond.HeightMeters > initial.HeightMeters,
            $"Expected palm height to increase after frond completion: {initial.HeightMeters} -> {afterFirstFrond.HeightMeters}");
        Assert.True(afterFirstFrond.TrunkRadiusMeters > initial.TrunkRadiusMeters,
            $"Expected palm trunk radius to increase after frond completion: {initial.TrunkRadiusMeters} -> {afterFirstFrond.TrunkRadiusMeters}");
        Assert.True(afterFirstFrond.EmergingFrondProgress01 < 0.15f,
            "Expected EmergingFrondProgress01 to reset for the next single emerging frond.");

        // Bottom fronds must turn brown before / as dropping occurs
        bool observedBrowning = afterFirstFrond.BrowningFrondCount > 0 || afterFirstFrond.BottomFrondBrown01 > 0.15f;
        for (ulong t = 486; t <= 1200; t++)
        {
            engine.Tick(t);
            if (engine.TryGetTree(palmIndex, out TreePhenologyState s) &&
                s.BrowningFrondCount > 0 &&
                s.FallenFrondCount == 0)
            {
                observedBrowning = true;
            }
        }

        Assert.True(observedBrowning, "Expected bottom-most palm fronds to turn brown before dropping.");

        Assert.True(engine.TryGetTree(palmIndex, out TreePhenologyState finalPalm));
        Assert.True(finalPalm.FallenFrondCount > 0,
            $"Expected FallenFrondCount > 0 after multiple frond cycles, got {finalPalm.FallenFrondCount}.");
        Assert.True(finalPalm.RingCount > afterFirstFrond.RingCount);
        Assert.True(finalPalm.HeightMeters > afterFirstFrond.HeightMeters);
        Assert.True(finalPalm.TrunkRadiusMeters > afterFirstFrond.TrunkRadiusMeters);

        Span<FallenFrondDropEvent> dropped = stackalloc FallenFrondDropEvent[16];
        int dropCount = engine.DrainDropEvents(dropped);
        Assert.Equal(finalPalm.FallenFrondCount, dropCount);

        for (int i = 0; i < dropCount; i++)
        {
            FallenFrondDropEvent evt = dropped[i];
            Assert.Equal(initial.TreeId, evt.TreeId);
            Assert.Equal(palmIndex, evt.TreeIndex);
            Assert.True(evt.LengthMeters > 1.0f);
            Assert.True(float.IsFinite(evt.YawRadians) && evt.YawRadians >= 0.0f && evt.YawRadians < MathF.Tau);
            Assert.True(float.IsFinite(evt.PositionOffset.X) && float.IsFinite(evt.PositionOffset.Z));
            Assert.Equal(0.0f, evt.PositionOffset.Y);
            Assert.True(evt.PositionOffset.Length() > finalPalm.TrunkRadiusMeters);
        }

        // Verify determinism: identical engine run produces identical first drop event
        var mirror = new TreeGrowthAndPhenologyEngine(ticksPerYear: 14400UL, startSeason01: 0.25f);
        int mirrorIdx = mirror.RegisterTree(
            rootPosition: new Vector3(12.0f, 4.0f, -8.0f),
            kind: TreePhenologyKind.NzPalm,
            initialHeightMeters: 2.5f,
            initialTrunkRadiusMeters: 0.16f,
            growthRateMultiplier: 1.0f);
        for (ulong t = 1; t <= 1200; t++)
        {
            mirror.Tick(t);
        }

        Span<FallenFrondDropEvent> mirrorDropped = stackalloc FallenFrondDropEvent[16];
        int mirrorCount = mirror.DrainDropEvents(mirrorDropped);
        Assert.Equal(dropCount, mirrorCount);
        Assert.Equal(dropped[0], mirrorDropped[0]);
        Assert.Equal(palmIndex, mirrorIdx);
    }

    [Fact]
    public void NormalTrees_RetainLeavesOutOfSeason_ShedInAutumnWinterModulatedByEvergreenSlider_FlushInSpring_AndGrowContinuously()
    {
        // 1200 ticks/year (20 seconds at 60Hz) so a full 4-season cycle fits cleanly in one deterministic test
        var engine = new TreeGrowthAndPhenologyEngine(ticksPerYear: 1200UL, startSeason01: 0.05f);

        int deciduousIdx = engine.RegisterTree(
            rootPosition: new Vector3(0.0f, 0.0f, 0.0f),
            kind: TreePhenologyKind.Deciduous,
            initialHeightMeters: 4.0f,
            initialTrunkRadiusMeters: 0.22f,
            evergreenRetention01: 0.05f);

        int semiEvergreenIdx = engine.RegisterTree(
            rootPosition: new Vector3(5.0f, 0.0f, 0.0f),
            kind: TreePhenologyKind.Deciduous,
            initialHeightMeters: 4.0f,
            initialTrunkRadiusMeters: 0.22f,
            evergreenRetention01: 0.45f);

        int coniferIdx = engine.RegisterTree(
            rootPosition: new Vector3(10.0f, 0.0f, 0.0f),
            kind: TreePhenologyKind.Conifer,
            initialHeightMeters: 5.0f,
            initialTrunkRadiusMeters: 0.25f,
            evergreenRetention01: 0.90f);

        Assert.True(engine.TryGetTree(deciduousIdx, out TreePhenologyState initDeciduous));
        Assert.Equal(1.0f, initDeciduous.LeafDensity01);

        // Out-of-season Spring -> Summer (Season01 from 0.05 to 0.45: ticks 1..480)
        for (ulong t = 1; t <= 480; t++)
        {
            engine.Tick(t);
            Assert.True(engine.TryGetTree(deciduousIdx, out TreePhenologyState summerState));
            Assert.Equal(1.0f, summerState.LeafDensity01);
        }

        Assert.True(engine.TryGetTree(deciduousIdx, out TreePhenologyState summerEnd));
        Assert.True(summerEnd.HeightMeters > initDeciduous.HeightMeters);
        Assert.True(summerEnd.TrunkRadiusMeters > initDeciduous.TrunkRadiusMeters);
        Assert.True(summerEnd.CanopyScale > initDeciduous.CanopyScale);

        // Autumn -> Winter window (Season01 from 0.45 through 0.75..0.90: ticks 481..900)
        for (ulong t = 481; t <= 900; t++)
        {
            engine.Tick(t);
        }

        Assert.True(engine.TryGetTree(deciduousIdx, out TreePhenologyState winterDeciduous));
        Assert.True(engine.TryGetTree(semiEvergreenIdx, out TreePhenologyState winterSemi));
        Assert.True(engine.TryGetTree(coniferIdx, out TreePhenologyState winterConifer));

        // Shedding occurs in autumn/winter and scales monotonically with EvergreenRetention01 slider
        Assert.True(winterDeciduous.LeafDensity01 < 0.30f,
            $"Expected deciduous tree to shed heavily in winter, got LeafDensity01={winterDeciduous.LeafDensity01}");
        Assert.True(winterSemi.LeafDensity01 > winterDeciduous.LeafDensity01 &&
                    winterSemi.LeafDensity01 < winterConifer.LeafDensity01,
            $"Expected continuous EvergreenRetention01 ordering: deciduous({winterDeciduous.LeafDensity01}) < semi({winterSemi.LeafDensity01}) < conifer({winterConifer.LeafDensity01})");
        Assert.True(winterConifer.LeafDensity01 > 0.85f,
            $"Expected conifer to retain most foliage in winter, got LeafDensity01={winterConifer.LeafDensity01}");

        // Next Spring flush (Season01 wraps past 1.0 into 0.05..0.35: ticks 901..1560)
        for (ulong t = 901; t <= 1560; t++)
        {
            engine.Tick(t);
        }

        Assert.True(engine.TryGetTree(deciduousIdx, out TreePhenologyState springDeciduous));
        Assert.True(springDeciduous.LeafDensity01 > 0.90f,
            $"Expected deciduous tree to flush leaves back in spring, got LeafDensity01={springDeciduous.LeafDensity01}");
        Assert.True(springDeciduous.HeightMeters > summerEnd.HeightMeters);
        Assert.True(springDeciduous.TrunkRadiusMeters > summerEnd.TrunkRadiusMeters);
        Assert.True(springDeciduous.CanopyScale > summerEnd.CanopyScale);
    }

    [Fact]
    public void NormalTree_BreakBranches_PastThreshold_TriggersCompensatoryRegrowthPastBaselineAsSizeGrows()
    {
        var engine = new TreeGrowthAndPhenologyEngine(ticksPerYear: 14400UL, startSeason01: 0.25f);

        int prunedIdx = engine.RegisterTree(
            rootPosition: new Vector3(0.0f, 0.0f, 0.0f),
            kind: TreePhenologyKind.Deciduous,
            initialHeightMeters: 4.0f,
            initialTrunkRadiusMeters: 0.22f,
            growthRateMultiplier: 1.5f,
            baselineBranchCount: 8,
            breakageThreshold: 3.0f);

        int controlIdx = engine.RegisterTree(
            rootPosition: new Vector3(8.0f, 0.0f, 0.0f),
            kind: TreePhenologyKind.Deciduous,
            initialHeightMeters: 4.0f,
            initialTrunkRadiusMeters: 0.22f,
            growthRateMultiplier: 1.5f,
            baselineBranchCount: 8,
            breakageThreshold: 3.0f);

        // Break 2 branches first (below threshold of 3)
        Assert.True(engine.BreakBranches(prunedIdx, 2));
        Assert.True(engine.TryGetTree(prunedIdx, out TreePhenologyState afterMinorBreak));
        Assert.Equal(2, afterMinorBreak.BrokenBranchCount);
        Assert.Equal(6, afterMinorBreak.ActiveBranchCount);

        // Break 2 more branches (accumulated BrokenBranchCount = 4 >= 3 threshold)
        Assert.True(engine.BreakBranches(prunedIdx, 2));
        Assert.True(engine.TryGetTree(prunedIdx, out TreePhenologyState afterThresholdBreak));
        Assert.Equal(4, afterThresholdBreak.BrokenBranchCount);
        Assert.Equal(4, afterThresholdBreak.ActiveBranchCount);

        // Advance 480 ticks (8 seconds) so height/radius grow and compensatory branches sprout
        for (ulong t = 1; t <= 480; t++)
        {
            engine.Tick(t);
        }

        Assert.True(engine.TryGetTree(prunedIdx, out TreePhenologyState regrown));
        Assert.True(engine.TryGetTree(controlIdx, out TreePhenologyState control));

        Assert.True(regrown.HeightMeters > afterThresholdBreak.HeightMeters);
        Assert.True(regrown.TrunkRadiusMeters > afterThresholdBreak.TrunkRadiusMeters);
        Assert.True(regrown.ActiveBranchCount > regrown.BaselineBranchCount,
            $"Expected compensatory regrowth past baseline ({regrown.BaselineBranchCount}), got {regrown.ActiveBranchCount}.");
        Assert.True(regrown.ActiveBranchCount > control.ActiveBranchCount,
            $"Expected broken tree past threshold ({regrown.ActiveBranchCount}) to exceed unpruned control ({control.ActiveBranchCount}).");
    }

    [Fact]
    public void SteadyState1000Ticks_AllArchetypes_ZeroHeapAllocationAndZeroNaNs()
    {
        var engine = new TreeGrowthAndPhenologyEngine(ticksPerYear: 1200UL, startSeason01: 0.25f);

        int palmIdx = engine.RegisterTree(new Vector3(0.0f, 0.0f, 0.0f), TreePhenologyKind.NzPalm, growthRateMultiplier: 1.5f);
        int decIdx = engine.RegisterTree(new Vector3(6.0f, 0.0f, 0.0f), TreePhenologyKind.Deciduous, growthRateMultiplier: 1.2f);
        int conIdx = engine.RegisterTree(new Vector3(12.0f, 0.0f, 0.0f), TreePhenologyKind.Conifer, growthRateMultiplier: 1.1f);

        Assert.True(engine.BreakBranches(decIdx, 4));

        Span<TreePhenologyState> treeScratch = stackalloc TreePhenologyState[8];
        Span<FallenFrondDropEvent> dropScratch = stackalloc FallenFrondDropEvent[32];

        // Warm up JIT and snapshot swap paths
        for (ulong t = 1; t <= 60; t++)
        {
            engine.Tick(t);
            _ = engine.GetSnapshot();
            _ = engine.CopyTreesTo(treeScratch);
            _ = engine.DrainDropEvents(dropScratch);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        int totalDrainedDrops = 0;
        for (ulong t = 61; t <= 1060; t++)
        {
            engine.Tick(t);
            TreePhenologySnapshotFrame snap = engine.GetSnapshot();
            TreePhenologySnapshotBuffer latest = engine.SnapshotBuffer.Current;

            Assert.True(latest.Initialized);
            Assert.True(float.IsFinite(snap.Season01));
            Assert.True(float.IsFinite(snap.MeanLeafDensity01));
            Assert.True(float.IsFinite(snap.MeanHeightMeters));

            totalDrainedDrops += engine.DrainDropEvents(dropScratch);
            int copied = engine.CopyTreesTo(treeScratch);
            Assert.True(copied == 3);

            for (int i = 0; i < copied; i++)
            {
                TreePhenologyState s = treeScratch[i];
                Assert.True(float.IsFinite(s.HeightMeters));
                Assert.True(float.IsFinite(s.TrunkRadiusMeters));
                Assert.True(float.IsFinite(s.CanopyScale));
                Assert.True(float.IsFinite(s.LeafDensity01));
                Assert.True(float.IsFinite(s.EmergingFrondProgress01));
                Assert.True(float.IsFinite(s.BottomFrondBrown01));
                Assert.True(float.IsFinite(s.BranchRegrowthProgress01));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(totalDrainedDrops > 0, $"Expected palm frond drop events during 1000-tick steady-state run (palmIdx={palmIdx}, conIdx={conIdx}).");
    }
}
