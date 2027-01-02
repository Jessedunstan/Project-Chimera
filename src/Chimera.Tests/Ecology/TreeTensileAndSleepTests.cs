using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Ecology;

public sealed class TreeTensileAndSleepTests
{
    [Theory]
    [InlineData(0.06f)]
    [InlineData(0.48f)]
    [InlineData(0.82f)]
    public void CarveTreeVoxelsAtHeight_SnapsAutonomouslyAtExactCarvedHeight_BaseMidOrUpperBough(float targetHeightNorm)
    {
        var engine = new TreeGrowthAndPhenologyEngine(ticksPerYear: 14400UL, startSeason01: 0.25f);
        int treeIdx = engine.RegisterTree(
            rootPosition: new Vector3(10.0f, 0.0f, 10.0f),
            kind: TreePhenologyKind.Deciduous,
            initialHeightMeters: 10.0f,
            initialTrunkRadiusMeters: 0.30f,
            woodMaterial: MaterialId.WoodOak,
            segmentCount: 12);

        Assert.True(treeIdx >= 0);
        Assert.True(engine.TryGetTree(treeIdx, out TreePhenologyState initial));
        Assert.Equal(0, initial.HasSnapped);
        Assert.True(initial.MinSafetyFactor > 10.0f);

        int expectedSegIdx = Math.Clamp((int)MathF.Floor(targetHeightNorm * initial.SegmentCount), 0, initial.SegmentCount - 1);
        Assert.True(engine.TryGetSegment(treeIdx, expectedSegIdx, out TreeTrunkSegmentState segBefore));
        Assert.True(segBefore.InitialMicroVoxels >= 12);

        // Partial carve (~35%): weakens segment but remains structurally sound (does not snap prematurely)
        int partialCarve = Math.Max(1, (int)MathF.Floor(segBefore.InitialMicroVoxels * 0.35f));
        Assert.True(engine.CarveTreeVoxelsAtHeight(treeIdx, targetHeightNorm, partialCarve, MaterialId.WoodOak));
        Assert.True(engine.TryGetTree(treeIdx, out TreePhenologyState afterPartial));
        Assert.Equal(0, afterPartial.HasSnapped);
        Assert.Equal(expectedSegIdx, afterPartial.WeakestSegmentIndex);
        Assert.True(afterPartial.MinSafetyFactor > 1.0f);

        // Continue carving micro-voxels one-by-one until tensile/shear capacity drops below applied load
        int safetyCap = segBefore.InitialMicroVoxels;
        for (int step = 0; step < safetyCap; step++)
        {
            Assert.True(engine.CarveTreeVoxelsAtHeight(treeIdx, targetHeightNorm, 1, MaterialId.WoodOak));
            Assert.True(engine.TryGetTree(treeIdx, out TreePhenologyState current));
            if (current.HasSnapped != 0)
            {
                break;
            }
        }

        Assert.True(engine.TryGetTree(treeIdx, out TreePhenologyState snapped));
        Assert.Equal(1, snapped.HasSnapped);
        Assert.Equal(expectedSegIdx, snapped.SnapSegmentIndex);
        Assert.Equal(targetHeightNorm, snapped.SnapHeightNorm, precision: 4);
        Assert.Equal(targetHeightNorm * snapped.HeightMeters, snapped.SnapHeightMeters, precision: 3);
        Assert.True(snapped.MinSafetyFactor < 1.0f);
        Assert.True(snapped.WeakestTensileCapacityN < snapped.WeakestAppliedLoadN);

        Span<TreeTensileSnapEvent> snapEvents = stackalloc TreeTensileSnapEvent[4];
        int snapCount = engine.DrainSnapEvents(snapEvents);
        Assert.Equal(1, snapCount);
        Assert.Equal(initial.TreeId, snapEvents[0].TreeId);
        Assert.Equal(expectedSegIdx, snapEvents[0].SegmentIndex);
        Assert.Equal(targetHeightNorm, snapEvents[0].SnapHeightNorm, precision: 4);
        Assert.Equal(MaterialId.WoodOak, snapEvents[0].WoodMaterial);
    }

    [Fact]
    public void MultiHeightCarving_SnapsAtWeakestCarvedHeight_NotHardcodedBase()
    {
        var engine = new TreeGrowthAndPhenologyEngine(ticksPerYear: 14400UL, startSeason01: 0.25f);
        int treeIdx = engine.RegisterTree(
            rootPosition: Vector3.Zero,
            kind: TreePhenologyKind.Deciduous,
            initialHeightMeters: 12.0f,
            initialTrunkRadiusMeters: 0.34f,
            woodMaterial: MaterialId.WoodOak,
            segmentCount: 12);

        // Lightly notch near base (h = 0.12)
        Assert.True(engine.CarveTreeVoxelsAtHeight(treeIdx, 0.12f, 10, MaterialId.WoodOak));
        Assert.True(engine.TryGetTree(treeIdx, out TreePhenologyState afterBaseNotch));
        Assert.Equal(0, afterBaseNotch.HasSnapped);

        // Deeply carve upper-mid trunk (h = 0.67) until capacity drops below load
        int upperSeg = Math.Clamp((int)MathF.Floor(0.67f * 12), 0, 11);
        Assert.True(engine.TryGetSegment(treeIdx, upperSeg, out TreeTrunkSegmentState seg));
        Assert.True(engine.CarveTreeVoxelsAtHeight(treeIdx, 0.67f, Math.Max(1, seg.InitialMicroVoxels - 1), MaterialId.WoodOak));

        Assert.True(engine.TryGetTree(treeIdx, out TreePhenologyState snapped));
        Assert.Equal(1, snapped.HasSnapped);
        Assert.Equal(upperSeg, snapped.SnapSegmentIndex);
        Assert.Equal(0.67f, snapped.SnapHeightNorm, precision: 4);
    }

    [Fact]
    public void MaterialRegistryTensileYield_GovernsSnapThreshold_AndWindTorqueSnapsWeakenedTreeOnItsOwn()
    {
        // Compare WoodPine (TensileYield = 72,000 kPa) vs WoodRedwood (TensileYield = 95,000 kPa)
        var engine = new TreeGrowthAndPhenologyEngine(ticksPerYear: 14400UL, startSeason01: 0.25f);

        int pineIdx = engine.RegisterTree(
            rootPosition: new Vector3(0.0f, 0.0f, 0.0f),
            kind: TreePhenologyKind.Conifer,
            initialHeightMeters: 10.0f,
            initialTrunkRadiusMeters: 0.30f,
            woodMaterial: MaterialId.WoodPine,
            segmentCount: 12);

        int redwoodIdx = engine.RegisterTree(
            rootPosition: new Vector3(12.0f, 0.0f, 0.0f),
            kind: TreePhenologyKind.Conifer,
            initialHeightMeters: 10.0f,
            initialTrunkRadiusMeters: 0.30f,
            woodMaterial: MaterialId.WoodRedwood,
            segmentCount: 12);

        RawMaterialProperties pineProps = MaterialRegistry.GetProperties(MaterialId.WoodPine);
        RawMaterialProperties redwoodProps = MaterialRegistry.GetProperties(MaterialId.WoodRedwood);
        Assert.True(redwoodProps.TensileYield > pineProps.TensileYield);

        const float carveH = 0.50f;
        int segIdx = Math.Clamp((int)MathF.Floor(carveH * 12), 0, 11);
        Assert.True(engine.TryGetSegment(pineIdx, segIdx, out TreeTrunkSegmentState pineSeg));
        Assert.True(engine.TryGetSegment(redwoodIdx, segIdx, out TreeTrunkSegmentState redwoodSeg));
        Assert.Equal(pineSeg.InitialMicroVoxels, redwoodSeg.InitialMicroVoxels);

        // Carve 60% in calm air -> both trees hold initially, and Redwood has higher SafetyFactor
        int initialNotch = (int)MathF.Floor(pineSeg.InitialMicroVoxels * 0.60f);
        Assert.True(engine.CarveTreeVoxelsAtHeight(pineIdx, carveH, initialNotch, MaterialId.WoodPine));
        Assert.True(engine.CarveTreeVoxelsAtHeight(redwoodIdx, carveH, initialNotch, MaterialId.WoodRedwood));

        Assert.True(engine.TryGetTree(pineIdx, out TreePhenologyState pineCalm));
        Assert.True(engine.TryGetTree(redwoodIdx, out TreePhenologyState redwoodCalm));
        Assert.Equal(0, pineCalm.HasSnapped);
        Assert.Equal(0, redwoodCalm.HasSnapped);
        Assert.True(redwoodCalm.MinSafetyFactor > pineCalm.MinSafetyFactor,
            $"Redwood ({redwoodCalm.MinSafetyFactor:F2}) must have higher tensile safety factor than Pine ({pineCalm.MinSafetyFactor:F2}).");

        // Increase wind torque gradually until the weakened Pine tree snaps on its own while Redwood still stands
        bool observedSplitOutcome = false;
        for (float windMs = 5.0f; windMs <= 120.0f; windMs += 2.5f)
        {
            engine.SetWindVector(new Vector3(windMs, 0.0f, 0.0f));
            engine.Tick((ulong)(windMs * 10));

            Assert.True(engine.TryGetTree(pineIdx, out TreePhenologyState pState));
            Assert.True(engine.TryGetTree(redwoodIdx, out TreePhenologyState rState));
            if (pState.HasSnapped == 1 && rState.HasSnapped == 0)
            {
                observedSplitOutcome = true;
                Assert.Equal(carveH, pState.SnapHeightNorm, precision: 4);
                break;
            }
        }

        Assert.True(observedSplitOutcome,
            "Expected weaker WoodPine to snap autonomously under rising wind torque at carveH before stronger WoodRedwood.");
    }

    [Fact]
    public void IdlePhysicsSleep_FreezesTickCalculations_AndWakesImmediatelyOnStrikeWindOrPlayerProximityView()
    {
        var engine = new TreeGrowthAndPhenologyEngine(ticksPerYear: 1200UL, startSeason01: 0.10f);
        engine.SetSleepPolicy(
            sleepTimeoutTicks: 20u,
            immediatePlayerRadiusMeters: 25.0f,
            viewWakeDistanceMeters: 90.0f,
            viewConeCosThreshold: 0.70f,
            windWakeThresholdMs: 3.0f);

        // Player at origin looking +Z
        engine.SetPlayerObserver(Vector3.Zero, Vector3.UnitZ);
        engine.SetWindVector(new Vector3(0.5f, 0.0f, 0.0f)); // calm wind (< 3.0 m/s)

        int nearTreeIdx = engine.RegisterTree(new Vector3(0.0f, 0.0f, 10.0f), TreePhenologyKind.NzPalm, growthRateMultiplier: 2.0f);
        int viewedTreeIdx = engine.RegisterTree(new Vector3(0.0f, 0.0f, 65.0f), TreePhenologyKind.Deciduous, growthRateMultiplier: 2.0f);
        int farBehindIdx = engine.RegisterTree(new Vector3(0.0f, 0.0f, -180.0f), TreePhenologyKind.NzPalm, growthRateMultiplier: 2.0f);

        // Step 20 ticks: farBehindIdx accumulates IdleTicks and enters physics sleep on tick 20
        for (ulong t = 1; t <= 20; t++)
        {
            engine.Tick(t);
        }

        Assert.True(engine.TryGetTree(nearTreeIdx, out TreePhenologyState nearState));
        Assert.True(engine.TryGetTree(viewedTreeIdx, out TreePhenologyState viewedState));
        Assert.True(engine.TryGetTree(farBehindIdx, out TreePhenologyState asleepAt20));

        Assert.Equal(0, nearState.IsPhysicsSleeping);
        Assert.Equal(0, viewedState.IsPhysicsSleeping);
        Assert.Equal(1, asleepAt20.IsPhysicsSleeping);
        Assert.Equal(20u, asleepAt20.IdleTicks);

        // Step 120 more ticks while sleeping: physics & material calculations MUST remain completely frozen
        for (ulong t = 21; t <= 140; t++)
        {
            engine.Tick(t);
        }

        Assert.True(engine.TryGetTree(nearTreeIdx, out TreePhenologyState nearAfter));
        Assert.True(engine.TryGetTree(farBehindIdx, out TreePhenologyState stillAsleep));
        Assert.True(nearAfter.PhysicsStepCount > asleepAt20.PhysicsStepCount);
        Assert.Equal(1, stillAsleep.IsPhysicsSleeping);
        Assert.Equal(asleepAt20.PhysicsStepCount, stillAsleep.PhysicsStepCount);
        Assert.Equal(asleepAt20.HeightMeters, stillAsleep.HeightMeters);
        Assert.Equal(asleepAt20.EmergingFrondProgress01, stillAsleep.EmergingFrondProgress01);
        Assert.Equal(asleepAt20.LeafDensity01, stillAsleep.LeafDensity01);

        // 1. Instant wake on strike / carve
        Assert.True(engine.CarveTreeVoxelsAtHeight(farBehindIdx, 0.25f, 1, MaterialId.WoodOak));
        Assert.True(engine.TryGetTree(farBehindIdx, out TreePhenologyState wokeOnStrike));
        Assert.Equal(0, wokeOnStrike.IsPhysicsSleeping);
        Assert.Equal(0u, wokeOnStrike.IdleTicks);

        // Let it go back to sleep after timeout
        for (ulong t = 141; t <= 165; t++)
        {
            engine.Tick(t);
        }
        Assert.True(engine.TryGetTree(farBehindIdx, out TreePhenologyState reSlept));
        Assert.Equal(1, reSlept.IsPhysicsSleeping);

        // 2. Instant wake on wind gust above threshold
        engine.SetWindVector(new Vector3(6.5f, 0.0f, 0.0f));
        engine.Tick(166);
        Assert.True(engine.TryGetTree(farBehindIdx, out TreePhenologyState wokeOnWind));
        Assert.Equal(0, wokeOnWind.IsPhysicsSleeping);
        Assert.Equal(0u, wokeOnWind.IdleTicks);
        Assert.True(wokeOnWind.PhysicsStepCount > reSlept.PhysicsStepCount);

        // Calm wind again and let it re-sleep
        engine.SetWindVector(Vector3.Zero);
        for (ulong t = 167; t <= 190; t++)
        {
            engine.Tick(t);
        }
        Assert.True(engine.TryGetTree(farBehindIdx, out TreePhenologyState sleptBeforeView));
        Assert.Equal(1, sleptBeforeView.IsPhysicsSleeping);

        // 3. Instant wake on player view line / proximity
        engine.SetPlayerObserver(new Vector3(0.0f, 0.0f, -110.0f), -Vector3.UnitZ);
        engine.Tick(191);
        Assert.True(engine.TryGetTree(farBehindIdx, out TreePhenologyState wokeOnView));
        Assert.Equal(0, wokeOnView.IsPhysicsSleeping);
        Assert.Equal(0u, wokeOnView.IdleTicks);
        Assert.True(wokeOnView.PhysicsStepCount > sleptBeforeView.PhysicsStepCount);
    }

    [Fact]
    public void MaterialRegistry_AllWoodFloraAndStructuralMaterials_HavePositiveDensityTensileAndShearYield()
    {
        foreach (MaterialId id in Enum.GetValues<MaterialId>())
        {
            if (id == MaterialId.None)
            {
                continue;
            }

            Assert.True(MaterialRegistry.TryGetProperties(id, out RawMaterialProperties props),
                $"MaterialId.{id} must be registered in MaterialRegistry.");
            Assert.True(props.SolidDensity > 0.0f, $"MaterialId.{id} SolidDensity must be > 0.");
            Assert.True(props.TensileYield > 0.0f, $"MaterialId.{id} TensileYield must be > 0.");
            Assert.True(props.ShearYield > 0.0f, $"MaterialId.{id} ShearYield must be > 0.");

            if (MaterialRegistry.IsWood(id) || MaterialRegistry.IsFlora(id) || MaterialRegistry.IsStructuralSolid(id))
            {
                Assert.True(MaterialRegistry.HasValidMechanicalTensors(id),
                    $"Structural/wood/flora MaterialId.{id} failed HasValidMechanicalTensors.");
            }
        }
    }

    [Fact]
    public void SteadyState1000Ticks_WithTensileSegmentsAndSleepWake_ZeroHeapAllocationAndZeroNaNs()
    {
        var engine = new TreeGrowthAndPhenologyEngine(ticksPerYear: 1200UL, startSeason01: 0.25f);
        engine.SetSleepPolicy(sleepTimeoutTicks: 30u, immediatePlayerRadiusMeters: 20.0f, viewWakeDistanceMeters: 80.0f);
        engine.SetPlayerObserver(Vector3.Zero, Vector3.UnitZ);

        int awakeOak = engine.RegisterTree(new Vector3(0.0f, 0.0f, 8.0f), TreePhenologyKind.Deciduous, 9.0f, 0.28f, woodMaterial: MaterialId.WoodOak);
        int sleepingPine = engine.RegisterTree(new Vector3(0.0f, 0.0f, -200.0f), TreePhenologyKind.Conifer, 10.0f, 0.30f, woodMaterial: MaterialId.WoodPine);
        int palm = engine.RegisterTree(new Vector3(4.0f, 0.0f, 5.0f), TreePhenologyKind.NzPalm, 4.0f, 0.18f, woodMaterial: MaterialId.WoodOak);

        Assert.True(engine.CarveTreeVoxelsAtHeight(awakeOak, 0.45f, 3, MaterialId.WoodOak));
        Assert.True(engine.CarveTreeVoxelsAtHeight(sleepingPine, 0.55f, 2, MaterialId.WoodPine));

        Span<TreePhenologyState> treeScratch = stackalloc TreePhenologyState[8];
        Span<FallenFrondDropEvent> dropScratch = stackalloc FallenFrondDropEvent[32];
        Span<TreeTensileSnapEvent> snapScratch = stackalloc TreeTensileSnapEvent[16];

        // Warm up JIT across awake, sleeping, wind, and snap paths
        for (ulong t = 1; t <= 60; t++)
        {
            engine.SetWindVector(t % 20 == 0 ? new Vector3(4.0f, 0.0f, 0.0f) : Vector3.Zero);
            engine.Tick(t);
            _ = engine.GetSnapshot();
            _ = engine.CopyTreesTo(treeScratch);
            _ = engine.DrainDropEvents(dropScratch);
            _ = engine.DrainSnapEvents(snapScratch);
            _ = engine.GetTreeSegments(awakeOak);
            _ = engine.SnapshotBuffer.Current;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            engine.SetWindVector((t % 120) < 10 ? new Vector3(5.0f, 0.0f, 0.0f) : Vector3.Zero);
            engine.Tick(t);

            TreePhenologySnapshotFrame snap = engine.GetSnapshot();
            Assert.True(float.IsFinite(snap.MeanHeightMeters));
            Assert.True(float.IsFinite(snap.MeanLeafDensity01));

            _ = engine.DrainDropEvents(dropScratch);
            _ = engine.DrainSnapEvents(snapScratch);
            int copied = engine.CopyTreesTo(treeScratch);
            Assert.True(copied == 3);

            for (int i = 0; i < copied; i++)
            {
                Assert.True(float.IsFinite(treeScratch[i].MinSafetyFactor));
                Assert.True(float.IsFinite(treeScratch[i].WeakestTensileCapacityN));
                Assert.True(float.IsFinite(treeScratch[i].WeakestAppliedLoadN));
            }

            ReadOnlySpan<TreeTrunkSegmentState> segs = engine.GetTreeSegments(awakeOak);
            Assert.True(segs.Length == TreeGrowthAndPhenologyEngine.DefaultSegmentCount);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        Assert.True(palm >= 0);
    }
}
