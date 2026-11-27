using System;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Items;

public class SimItemCapabilityAndDispatcherTests
{
    [Fact]
    public void SimItemCapabilityFlags_AreBitwiseOrthogonalAndNonZero()
    {
        Assert.Equal(1u << 0, (uint)SimItemCapabilityFlags.StrikingTool);
        Assert.Equal(1u << 1, (uint)SimItemCapabilityFlags.VoxelPlacer);
        Assert.Equal(1u << 2, (uint)SimItemCapabilityFlags.ConsumableIngest);
        Assert.Equal(1u << 3, (uint)SimItemCapabilityFlags.WearableApparel);
        Assert.Equal(1u << 4, (uint)SimItemCapabilityFlags.RespiratoryApparatus);
        Assert.Equal(1u << 5, (uint)SimItemCapabilityFlags.FluidContainer);
        Assert.Equal(1u << 6, (uint)SimItemCapabilityFlags.RunicTransducer);
        Assert.Equal(1u << 7, (uint)SimItemCapabilityFlags.ArcaneFocus);
        Assert.Equal(1u << 8, (uint)SimItemCapabilityFlags.WeaponEdged);
        Assert.Equal(1u << 9, (uint)SimItemCapabilityFlags.WeaponBlunt);
        Assert.Equal(1u << 10, (uint)SimItemCapabilityFlags.BallisticMissile);
    }

    [Fact]
    public void FluidContainerStateRecord_EnforcesStrict12LFiniteMassConservation()
    {
        var emptyBucket = FluidContainerStateRecord.CreateEmptyWaterBucket();
        Assert.True(emptyBucket.IsEmpty);
        Assert.False(emptyBucket.IsFull);
        Assert.Equal(0.0f, emptyBucket.CurrentFluidVolumeLiters);
        Assert.Equal(FluidContainerStateRecord.EmptyTareMassKg, emptyBucket.TotalMassKg);
        Assert.Equal(MaterialId.None, emptyBucket.ContainedMaterial);

        var fullWaterBucket = FluidContainerStateRecord.CreateFullWaterBucket();
        Assert.False(fullWaterBucket.IsEmpty);
        Assert.True(fullWaterBucket.IsFull);
        Assert.Equal(12.0f, fullWaterBucket.CurrentFluidVolumeLiters);
        Assert.Equal(14.50f, fullWaterBucket.TotalMassKg, 0.01f); // 2.50kg tare + 12.0kg water
        Assert.Equal(MaterialId.LiquidWater, fullWaterBucket.ContainedMaterial);

        var fullMagmaCrucible = FluidContainerStateRecord.CreateFullMagmaCrucible();
        Assert.Equal(12.0f, fullMagmaCrucible.CurrentFluidVolumeLiters);
        Assert.Equal(34.90f, fullMagmaCrucible.TotalMassKg, 0.01f); // 2.50kg tare + 32.4kg magma (density 2.70 kg/L)
        Assert.Equal(MaterialId.LiquidMagma, fullMagmaCrucible.ContainedMaterial);
    }

    [Fact]
    public void FluidContainerStateRecord_DischargeAndScoop_MaintainsConservationOfMass()
    {
        var bucket = FluidContainerStateRecord.CreateFullWaterBucket();

        // Discharge 12.0 Liters
        bool discharged = bucket.TryDischargeFluid(out var fluidMat, out float dischargedVol, out float tempK);
        Assert.True(discharged);
        Assert.Equal(12.0f, dischargedVol);
        Assert.Equal(MaterialId.LiquidWater, fluidMat);
        Assert.True(bucket.IsEmpty);
        Assert.Equal(FluidContainerStateRecord.EmptyTareMassKg, bucket.TotalMassKg);

        // Attempting to discharge from empty container fails
        Assert.False(bucket.TryDischargeFluid(out _, out _, out _));

        // Scoop water back in
        bool scooped = bucket.TryScoopFluid(MaterialId.LiquidWater, 285.0f);
        Assert.True(scooped);
        Assert.True(bucket.IsFull);
        Assert.Equal(14.50f, bucket.TotalMassKg, 0.01f);
    }

    [Fact]
    public void FluidContainerStateRecord_RunicSpringTransducer_CondensesAtmosphericMoistureWithMana()
    {
        var runicBucket = FluidContainerStateRecord.CreateRunicSpringBucket();
        Assert.True(runicBucket.IsRunicTransducer);

        // Empty it out
        runicBucket.CurrentFluidVolumeLiters = 0.0f;
        runicBucket.ContainedMaterial = MaterialId.None;
        Assert.True(runicBucket.IsEmpty);

        // Transduce atmospheric moisture over 1.0 second with 80% relative humidity
        bool stepped = runicBucket.StepRunicTransduction(ambientRelativeHumidity: 0.80f, dtSeconds: 1.0f, out float manaConsumed);
        Assert.True(stepped);
        Assert.True(runicBucket.CurrentFluidVolumeLiters > 0.0f);
        Assert.True(manaConsumed > 0.0f);
        Assert.Equal(MaterialId.LiquidWater, runicBucket.ContainedMaterial);
    }

    [Fact]
    public void FluidContainerStateRecord_SteadyStateOperations_HaveZeroByteGcAllocation()
    {
        var bucket = FluidContainerStateRecord.CreateFullWaterBucket();

        for (int i = 0; i < 100; i++)
        {
            bucket.TryDischargeFluid(out _, out _, out _);
            bucket.TryScoopFluid(MaterialId.LiquidWater, 290.0f);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 10_000; i++)
        {
            bucket.TryDischargeFluid(out _, out _, out _);
            bucket.TryScoopFluid(MaterialId.LiquidWater, 290.0f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void SimItemActionDispatcher_EvaluateOpenAirAction_DispatchesWithoutHardcoding()
    {
        var emptyBucket = FluidContainerStateRecord.CreateEmptyWaterBucket();

        // 1. Wearable apparel / Respirator
        var gasMaskResult = SimItemActionDispatcher.EvaluateOpenAirAction(SimItemArchetypeId.SporeFilterGasMask, in emptyBucket);
        Assert.True(gasMaskResult.Handled);
        Assert.Equal(SimItemActionDispatcher.ItemActionOutcomeKind.EquipApparel, gasMaskResult.Outcome);

        // 2. Consumable Ingest
        var aleResult = SimItemActionDispatcher.EvaluateOpenAirAction(SimItemArchetypeId.HeartyDwarvenAle, in emptyBucket);
        Assert.True(aleResult.Handled);
        Assert.Equal(SimItemActionDispatcher.ItemActionOutcomeKind.ConsumeIngest, aleResult.Outcome);
        Assert.True(aleResult.StatDelta > 0f);

        var tinctureResult = SimItemActionDispatcher.EvaluateOpenAirAction(SimItemArchetypeId.CinderTincture, in emptyBucket);
        Assert.True(tinctureResult.Handled);
        Assert.Equal(SimItemActionDispatcher.ItemActionOutcomeKind.ConsumeIngest, tinctureResult.Outcome);

        // 3. Fluid Container
        var waterBucket = FluidContainerStateRecord.CreateFullWaterBucket();
        var bucketResult = SimItemActionDispatcher.EvaluateOpenAirAction(SimItemArchetypeId.IronBandedWaterBucket, in waterBucket);
        Assert.True(bucketResult.Handled);
        Assert.Equal(SimItemActionDispatcher.ItemActionOutcomeKind.FluidHandle, bucketResult.Outcome);
        Assert.Contains("12.0L", bucketResult.FeedbackMessage);

        // 4. Striking tool has no open-air right-click action
        var pickaxeResult = SimItemActionDispatcher.EvaluateOpenAirAction(SimItemArchetypeId.IronPickaxe, in emptyBucket);
        Assert.False(pickaxeResult.Handled);
    }

    [Fact]
    public void SimItemActionDispatcher_EvaluateEntityTargetAction_HandlesTroglodyteAndColonistInteractions()
    {
        // Troglodyte barter offer
        var barterResult = SimItemActionDispatcher.EvaluateEntityTargetAction(SimItemArchetypeId.HeartyDwarvenAle, isTroglodyte: true);
        Assert.True(barterResult.Handled);
        Assert.Equal(SimItemActionDispatcher.ItemActionOutcomeKind.BarterOffer, barterResult.Outcome);

        // Colonist healing / sharing
        var colonistResult = SimItemActionDispatcher.EvaluateEntityTargetAction(SimItemArchetypeId.HeartyDwarvenAle, isTroglodyte: false);
        Assert.True(colonistResult.Handled);
        Assert.Equal(SimItemActionDispatcher.ItemActionOutcomeKind.ColonistHeal, colonistResult.Outcome);
        Assert.True(colonistResult.StatDelta > 0f);

        // Equipping gas mask onto colonist
        var maskResult = SimItemActionDispatcher.EvaluateEntityTargetAction(SimItemArchetypeId.SporeFilterGasMask, isTroglodyte: false);
        Assert.True(maskResult.Handled);
        Assert.Equal(SimItemActionDispatcher.ItemActionOutcomeKind.ColonistHeal, maskResult.Outcome);
    }
}
