using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class VoxelFractureTests
{
    [Fact]
    public void EvaluateStrikeOverlay_DeflectsBareFistsOnBasalt_WithZeroDamage()
    {
        var bareFists = StrikerGeometry.CreateBareFists();
        var overlay = VoxelFractureContracts.EvaluateStrikeOverlay(
            targetX: 4,
            targetY: 8,
            targetZ: -2,
            in bareFists,
            MaterialId.RockBasalt,
            priorProgress01: 0.0f,
            hitNormal: Vector3.UnitY,
            strikeSequenceNumber: 1,
            out float progressDelta01);

        Assert.True(overlay.HasActiveTarget);
        Assert.Equal(DfStrikeResultType.Deflected, overlay.StrikeResult);
        Assert.Equal(0.0f, progressDelta01);
        Assert.Equal(0.0f, overlay.ExcavationProgress);
        Assert.Equal(-1, overlay.DamageStage);
        Assert.Equal(0, overlay.ResidualStrain6Bit);
    }

    [Fact]
    public void EvaluateStrikeOverlay_AccumulatesProgressiveFractureToShattered()
    {
        var pickaxe = StrikerGeometry.CreatePickaxe();
        float progress = 0.0f;
        int strikes = 0;
        VoxelMiningOverlayState lastOverlay = VoxelMiningOverlayState.Inactive;

        while (progress < 1.0f && strikes < 32)
        {
            strikes++;
            lastOverlay = VoxelFractureContracts.EvaluateStrikeOverlay(
                targetX: 10,
                targetY: 12,
                targetZ: 14,
                in pickaxe,
                MaterialId.RockGranite,
                priorProgress01: progress,
                hitNormal: Vector3.UnitZ,
                strikeSequenceNumber: (uint)strikes,
                out float delta);

            Assert.True(delta > 0.0f, $"Strike {strikes} must advance granite fracture progress.");
            progress = lastOverlay.ExcavationProgress;
        }

        Assert.InRange(strikes, 2, 20);
        Assert.Equal(1.0f, lastOverlay.ExcavationProgress);
        Assert.Equal(9, lastOverlay.DamageStage);
        Assert.Equal(63, lastOverlay.ResidualStrain6Bit);
        Assert.Equal(DfStrikeResultType.Shattered, lastOverlay.StrikeResult);
        Assert.InRange(lastOverlay.AcousticSpeedMs, VoxelMiningCrackMath.MinAcousticSpeedMs, VoxelMiningCrackMath.MaxAcousticSpeedMs);
        Assert.True(lastOverlay.AcousticSpeedMs > VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.SoilLoam));
    }

    [Fact]
    public void EvaluateStrikeOverlay_ZeroSteadyStateHeapAllocationsAcross1000Strikes()
    {
        var pickaxe = StrikerGeometry.CreatePickaxe();
        _ = VoxelFractureContracts.EvaluateStrikeOverlay(
            0, 0, 0, in pickaxe, MaterialId.RockGranite, 0.25f, Vector3.UnitY, 1, out _);

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        long before = GC.GetAllocatedBytesForCurrentThread();

        int stageSum = 0;
        for (int i = 0; i < 1000; i++)
        {
            var state = VoxelFractureContracts.EvaluateStrikeOverlay(
                i & 15, 4, 8,
                in pickaxe,
                MaterialId.RockLimestone,
                priorProgress01: (i % 10) * 0.08f,
                hitNormal: Vector3.UnitY,
                strikeSequenceNumber: (uint)i,
                out _);
            stageSum += state.DamageStage;
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
        Assert.True(stageSum > 0);
    }

    [Fact]
    public void EvaluateStrikeOverlay_ScalesFromMaterialRegistry_WithZeroAllocations()
    {
        var pickaxe = StrikerGeometry.CreatePickaxe();
        ReadOnlySpan<MaterialId> orderedMaterials = new[]
        {
            MaterialId.SoilSilt,
            MaterialId.RockShale,
            MaterialId.RockLimestone,
            MaterialId.RockDolomite,
            MaterialId.RockGranite,
            MaterialId.RockBasalt,
            MaterialId.RockQuartzite
        };

        float previousDelta = float.MaxValue;
        for (int i = 0; i < orderedMaterials.Length; i++)
        {
            var mat = orderedMaterials[i];
            var props = MaterialRegistry.GetProperties(mat);
            var overlay = VoxelFractureContracts.EvaluateStrikeOverlay(
                targetX: i,
                targetY: 4,
                targetZ: 2,
                in pickaxe,
                mat,
                priorProgress01: 0.0f,
                hitNormal: Vector3.UnitY,
                strikeSequenceNumber: (uint)(i + 1),
                out float delta);

            Assert.NotEqual(DfStrikeResultType.Deflected, overlay.StrikeResult);
            Assert.True(delta > 0.0f, $"Material {mat} should accumulate fracture progress.");
            Assert.True(delta < previousDelta,
                $"Material {mat} (ShearF={props.ShearFracture}, ImpactF={props.ImpactFracture}) delta {delta:F4} must be strictly less than softer material delta {previousDelta:F4}.");
            Assert.Equal(VoxelMiningCrackMath.CalculateAcousticSpeedMs(mat), overlay.AcousticSpeedMs);
            Assert.True(overlay.ResidualStrain6Bit > 0);
            previousDelta = delta;
        }

        // Warmup JIT across un-switched MaterialRegistry materials before 0B-GC verification
        _ = VoxelFractureContracts.EvaluateStrikeOverlay(0, 0, 0, in pickaxe, MaterialId.RockDolomite, 0.1f, Vector3.UnitY, 1, out _);

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        long before = GC.GetAllocatedBytesForCurrentThread();

        float deltaSum = 0.0f;
        for (int i = 0; i < 1000; i++)
        {
            var mat = orderedMaterials[i % orderedMaterials.Length];
            var state = VoxelFractureContracts.EvaluateStrikeOverlay(
                i & 15, 6, (i >> 4) & 15,
                in pickaxe,
                mat,
                priorProgress01: 0.15f,
                hitNormal: Vector3.UnitZ,
                strikeSequenceNumber: (uint)i,
                out float d);
            deltaSum += d + state.ResidualStrain6Bit;
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
        Assert.True(deltaSum > 0.0f);
    }
}
