using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class AlchemicalBrineCrystallizerEngineTests
{
    private static void PopulateNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId fillMaterial,
        ushort fillTempK)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        Voxel fill = fillMaterial is MaterialId.LiquidWater or MaterialId.LiquidMagma
            ? Voxel.CreateFluid(fillMaterial, fillTempK, fluidDepth: 7)
            : Voxel.CreateSolid(fillMaterial, fillTempK);

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, fill);
                }
            }
        }
    }

    [Fact]
    public void ArrheniusSolubilitySupersaturationAndPhRedoxKinetics_FollowThermodynamicCurves_AndGuardInvalidInputs()
    {
        // Van 't Hoff solubility rises with temperature and hits amphoteric minimum around pH ~8.3
        float coolEq = AlchemicalBrineCrystallizerEngine.ComputeEquilibriumSolubilityGPerL(290.0f, 8.3f, -150.0f);
        float hotEq = AlchemicalBrineCrystallizerEngine.ComputeEquilibriumSolubilityGPerL(390.0f, 8.3f, -150.0f);
        float acidEq = AlchemicalBrineCrystallizerEngine.ComputeEquilibriumSolubilityGPerL(290.0f, 3.0f, -150.0f);
        float oxEq = AlchemicalBrineCrystallizerEngine.ComputeEquilibriumSolubilityGPerL(290.0f, 8.3f, 500.0f);

        Assert.True(hotEq > coolEq * 2.0f, $"Expected hot solubility ({hotEq}) > 2x cool solubility ({coolEq}).");
        Assert.True(acidEq > coolEq * 4.0f, $"Expected acidic dissolution ({acidEq}) > 4x neutral-alkaline minimum ({coolEq}).");
        Assert.True(oxEq > coolEq);

        // Supersaturation ratio Omega = C / C_eq(T)
        float omega = AlchemicalBrineCrystallizerEngine.ComputeSupersaturationOmega(5.0f, coolEq);
        Assert.Equal(Math.Clamp(5.0f / coolEq, 0.0f, 64.0f), omega, precision: 4);
        Assert.Equal(0.0f, AlchemicalBrineCrystallizerEngine.ComputeSupersaturationOmega(float.NaN, coolEq));
        Assert.Equal(0.0f, AlchemicalBrineCrystallizerEngine.ComputeSupersaturationOmega(5.0f, 0.0f));

        // Arrhenius kinetic factor increases monotonically with temperature
        float arrCool = AlchemicalBrineCrystallizerEngine.ComputeArrheniusKineticFactor(280.0f);
        float arrRef = AlchemicalBrineCrystallizerEngine.ComputeArrheniusKineticFactor(298.15f);
        float arrHot = AlchemicalBrineCrystallizerEngine.ComputeArrheniusKineticFactor(380.0f);
        Assert.Equal(1.0f, arrRef, precision: 4);
        Assert.True(arrCool < arrRef && arrRef < arrHot);

        // pH / redox rate factor peaks near optimal alkaline-reducing window (pH ~8.4, Eh ~-160 mV)
        float optimalFactor = AlchemicalBrineCrystallizerEngine.ComputePhRedoxRateFactor(8.4f, -160.0f);
        float acidicFactor = AlchemicalBrineCrystallizerEngine.ComputePhRedoxRateFactor(3.0f, -160.0f);
        float oxidizingFactor = AlchemicalBrineCrystallizerEngine.ComputePhRedoxRateFactor(8.4f, 650.0f);
        Assert.True(optimalFactor > 1.0f);
        Assert.True(optimalFactor > acidicFactor * 4.0f);
        Assert.True(optimalFactor > oxidizingFactor * 1.8f);

        // Non-finite inputs sanitize safely without NaNs
        Assert.True(float.IsFinite(AlchemicalBrineCrystallizerEngine.ComputeEquilibriumSolubilityGPerL(float.NaN, float.PositiveInfinity, float.NegativeInfinity)));
        Assert.True(float.IsFinite(AlchemicalBrineCrystallizerEngine.ComputeArrheniusKineticFactor(float.NaN)));
        Assert.True(float.IsFinite(AlchemicalBrineCrystallizerEngine.ComputePhRedoxRateFactor(float.NaN, float.PositiveInfinity)));
    }

    [Fact]
    public void SupersaturatedPrecipitator_GrowsSinterConeAndRecoversOre_ForHarvestRecoveredOre()
    {
        var engine = new AlchemicalBrineCrystallizerEngine();

        uint optimalId = engine.RegisterPrecipitator(
            new Vector3(10.5f, 64.5f, 10.5f),
            targetPh: 8.3f,
            initialDissolvedSoluteGPerL: 8.0f,
            redoxPotentialMv: -150.0f,
            baffleSurfaceAreaM2: 24.0f);

        uint acidicControlId = engine.RegisterPrecipitator(
            new Vector3(24.5f, 64.5f, 10.5f),
            targetPh: 2.5f,
            initialDissolvedSoluteGPerL: 2.0f,
            redoxPotentialMv: 500.0f,
            baffleSurfaceAreaM2: 24.0f);

        // Invalid setter guards
        Assert.False(engine.SetUnitTargetPh(optimalId, float.NaN));
        Assert.False(engine.SetUnitRedoxPotentialMv(optimalId, float.PositiveInfinity));
        Assert.False(engine.InjectHydrothermalBrine(optimalId, float.NaN, 320.0f));
        Assert.False(engine.InjectHydrothermalBrine(99999u, 4.0f, 320.0f));
        engine.SetTargetPh(float.NaN);
        Assert.Equal(AlchemicalBrineCrystallizerEngine.DefaultTargetPh, engine.GlobalTargetPh);

        bool sawPrecipitating = false;
        for (ulong t = 1; t <= 240; t++)
        {
            if ((t % 30UL) == 0UL)
            {
                engine.InjectHydrothermalBrine(optimalId, soluteGPerL: 4.5f, tempK: 335.0f);
            }

            engine.Step(t);
            if (engine.TryGetNode(optimalId, out AlchemicalBrineCrystallizerNode check) && check.IsPrecipitating)
            {
                sawPrecipitating = true;
            }
        }

        Assert.True(sawPrecipitating, "Expected supersaturated alkaline-reducing unit to enter Precipitating state.");
        Assert.True(engine.TryGetNode(optimalId, out AlchemicalBrineCrystallizerNode optimal));
        Assert.True(engine.TryGetNode(acidicControlId, out AlchemicalBrineCrystallizerNode acidic));

        Assert.True(optimal.SupersaturationOmega > AlchemicalBrineCrystallizerEngine.CriticalPrecipitationOmega);
        Assert.True(optimal.PrecipitationRateKgPerSec > 0.0f);
        Assert.True(optimal.SinterConeMassKg > 12.0f, $"Expected sinter cone growth above 12 kg, got {optimal.SinterConeMassKg} kg.");
        Assert.True(optimal.RecoveredOreKg > 0.1f, $"Expected recoverable ore accumulation, got {optimal.RecoveredOreKg} kg.");
        Assert.True(optimal.HeatReleaseKw > 0.0f);

        // Undersaturated acidic control remains Idle with zero recovered ore
        Assert.Equal(AlchemicalBrineCrystallizerStatus.Idle, acidic.Status);
        Assert.Equal(0.0f, acidic.RecoveredOreKg);

        // HarvestRecoveredOre extracts accumulated ore and updates TotalHarvestedOreKg
        float expectedOre = optimal.RecoveredOreKg;
        float harvested = engine.HarvestRecoveredOre(optimalId);
        Assert.Equal(expectedOre, harvested, precision: 4);
        Assert.Equal(0.0f, engine.HarvestRecoveredOre(99999u));

        Assert.True(engine.TryGetNode(optimalId, out AlchemicalBrineCrystallizerNode afterHarvest));
        Assert.Equal(0.0f, afterHarvest.RecoveredOreKg);
        Assert.Equal(expectedOre, afterHarvest.TotalHarvestedOreKg, precision: 4);
    }

    [Fact]
    public void ScaleClogging_RaisesHydraulicResistanceAndTriggersScaleFouled_AndDescaleNodeRestoresFlow()
    {
        var engine = new AlchemicalBrineCrystallizerEngine();

        uint id = engine.RegisterPrecipitator(
            new Vector3(14.5f, 64.5f, 14.5f),
            targetPh: 10.8f, // High alkaline over-dosing + heavy solute drives faster silica/carbonate scaling
            initialDissolvedSoluteGPerL: 28.0f,
            redoxPotentialMv: 180.0f,
            baffleSurfaceAreaM2: 20.0f);

        // Analytic Darcy-Forchheimer resistance curve check
        float cleanRes = AlchemicalBrineCrystallizerEngine.ComputeHydraulicResistance(12.0f, 0.0f);
        float fouledRes = AlchemicalBrineCrystallizerEngine.ComputeHydraulicResistance(12.0f, 0.90f);
        Assert.Equal(12.0f, cleanRes, precision: 4);
        Assert.True(fouledRes > cleanRes * 15.0f);

        bool reachedFouled = false;
        for (ulong t = 1; t <= 1200; t++)
        {
            if ((t % 10UL) == 0UL)
            {
                engine.InjectHydrothermalBrine(id, soluteGPerL: 10.0f, tempK: 330.0f);
            }

            engine.Step(t);
            if (engine.TryGetNode(id, out AlchemicalBrineCrystallizerNode probe) && probe.IsScaleFouled)
            {
                reachedFouled = true;
                break;
            }
        }

        Assert.True(reachedFouled, "Expected prolonged supersaturated scaling to reach ScaleFouled status.");
        Assert.True(engine.TryGetNode(id, out AlchemicalBrineCrystallizerNode fouled));
        Assert.Equal(AlchemicalBrineCrystallizerStatus.ScaleFouled, fouled.Status);
        Assert.True(fouled.ScaleFouling01 >= AlchemicalBrineCrystallizerEngine.ScaleFouledThreshold01);
        Assert.True(fouled.HydraulicResistanceKpaSecPerKg > AlchemicalBrineCrystallizerEngine.DefaultBaseHydraulicResistance * 10.0f);
        Assert.True(fouled.EffectiveSurfaceAreaM2 < fouled.BaffleSurfaceAreaM2 * 0.5f);
        Assert.True(fouled.BrineFlowKgPerSec < 0.6f, $"Expected fouled hydraulic throttling, got {fouled.BrineFlowKgPerSec} kg/s.");

        // DescaleNode clears scale, resets resistance & baffle area, and enters Descaled cooldown
        Assert.True(engine.DescaleNode(id));
        Assert.False(engine.DescaleNode(99999u));

        Assert.True(engine.TryGetNode(id, out AlchemicalBrineCrystallizerNode descaled));
        Assert.Equal(AlchemicalBrineCrystallizerStatus.Descaled, descaled.Status);
        Assert.Equal(0.0f, descaled.ScaleFouling01);
        Assert.Equal(AlchemicalBrineCrystallizerEngine.DefaultBaseHydraulicResistance, descaled.HydraulicResistanceKpaSecPerKg);
        Assert.Equal(descaled.BaffleSurfaceAreaM2, descaled.EffectiveSurfaceAreaM2);
        Assert.Equal(1u, descaled.DescaleCount);

        // Retune to optimal pH and step past cooldown: flow recovers and precipitation resumes
        Assert.True(engine.SetUnitTargetPh(id, 8.3f));
        Assert.True(engine.SetUnitRedoxPotentialMv(id, -150.0f));
        for (ulong t = 1201; t <= 1350; t++)
        {
            if ((t % 15UL) == 0UL)
            {
                engine.InjectHydrothermalBrine(id, soluteGPerL: 6.0f, tempK: 325.0f);
            }

            engine.Step(t);
        }

        Assert.True(engine.TryGetNode(id, out AlchemicalBrineCrystallizerNode recovered));
        Assert.Equal(AlchemicalBrineCrystallizerStatus.Precipitating, recovered.Status);
        Assert.True(recovered.BrineFlowKgPerSec > fouled.BrineFlowKgPerSec * 2.0f);
    }

    [Fact]
    public void VoxelWorldHydrologyUnifiedFieldAndCausalFluxBus_CoupleOreSpeciesPressureSiltAndFlux()
    {
        var engine = new AlchemicalBrineCrystallizerEngine();
        var world = new VoxelWorld();
        var hydro = new DfPressurizedHydrologyEngine(24, 16, 24);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 goldUnitPos = new(8.5f, 8.5f, 8.5f);
        Vector3 copperUnitPos = new(16.5f, 8.5f, 12.5f);

        // Gold unit adjacent to LiquidMagma + LiquidWater; copper unit adjacent to OreMalachite + LiquidWater
        PopulateNeighborhood(world, goldUnitPos, MaterialId.RockBasalt, 315);
        world.SetVoxel(9, 8, 8, Voxel.CreateFluid(MaterialId.LiquidMagma, 1280, fluidDepth: 7));
        world.SetVoxel(8, 9, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 320, fluidDepth: 7));

        PopulateNeighborhood(world, copperUnitPos, MaterialId.RockLimestone, 300);
        world.SetVoxel(17, 8, 12, Voxel.CreateSolid(MaterialId.OreMalachite, 300));
        world.SetVoxel(16, 9, 12, Voxel.CreateFluid(MaterialId.LiquidWater, 310, fluidDepth: 7));

        for (int z = 5; z <= 16; z++)
        {
            for (int y = 6; y <= 11; y++)
            {
                for (int x = 5; x <= 19; x++)
                {
                    hydro.SetAir(x, y, z);
                }
            }
        }

        // Pressurized silt-laden water around both precipitators
        hydro.AddWater(8, 8, 8, 7);
        hydro.AddWater(16, 8, 12, 7);
        ref DfPressurizedFluidCell goldHydroCell = ref hydro.GetCell(8, 8, 8);
        goldHydroCell.PressureHeadKPa = 110.0f;
        goldHydroCell.FlowVelocityX = 2.8f;
        goldHydroCell.MudSilt = 3;

        ref DfPressurizedFluidCell copperHydroCell = ref hydro.GetCell(16, 8, 12);
        copperHydroCell.PressureHeadKPa = 95.0f;
        copperHydroCell.FlowVelocityZ = 2.0f;
        copperHydroCell.SuspendedSilt = 2;

        uint goldId = engine.RegisterPrecipitator(goldUnitPos, targetPh: 8.3f, initialDissolvedSoluteGPerL: 11.0f, redoxPotentialMv: -150.0f);
        uint copperId = engine.RegisterPrecipitator(copperUnitPos, targetPh: 8.3f, initialDissolvedSoluteGPerL: 9.0f, redoxPotentialMv: -150.0f);

        // Emit external Thermal & HydrologyPressure quanta onto CausalFluxBus so Step samples them
        fluxBus.Emit(CausalFluxQuantum.Create(copperUnitPos, 2.4f, 6.0f, 1UL, CausalFluxKind.HydrologyPressure, 3));
        fluxBus.Emit(CausalFluxQuantum.Create(goldUnitPos, 1.8f, 6.0f, 1UL, CausalFluxKind.Thermal, 3));

        AlchemicalBrineCrystallizerSnapshotFrame lastSnap = default;
        for (ulong t = 1; t <= 120; t++)
        {
            lastSnap = engine.Step(t, world, fluxBus, hydro, 0, 0, 0, unifiedField);
        }

        Assert.True(lastSnap.CoupledVoxelsSampled >= 2 * 27);
        Assert.Equal(2, lastSnap.HydrologyCellsCoupled);

        Assert.True(engine.TryGetNode(goldId, out AlchemicalBrineCrystallizerNode gold));
        Assert.True(engine.TryGetNode(copperId, out AlchemicalBrineCrystallizerNode copper));

        // Magma neighborhood yields OreNativeGold; OreMalachite vein yields OreMalachite
        Assert.Equal(MaterialId.OreNativeGold, gold.DominantOreMaterial);
        Assert.Equal(MaterialId.OreMalachite, copper.DominantOreMaterial);

        // Hydrology pressure boosted inlet pressure & flow above unpressurized baseline
        Assert.True(gold.InletPressureKpa > 180.0f);
        Assert.True(gold.BrineFlowKgPerSec > 3.0f);

        // UnifiedPotentialField received exothermic crystallization thermal & trophic mineral flux
        Assert.True(unifiedField.TryGetCell(16, 8, 12, out UnifiedCellState uCell));
        Assert.Equal((ushort)MaterialId.RockLimestone, uCell.MaterialIdRaw);
        Assert.True(uCell.AccumulatedThermalFluxJ > 0.0f, "Expected crystallization thermal flux in UnifiedPotentialField.");
        Assert.True(uCell.AccumulatedTrophicFluxKg > 0.0f, "Expected mineral trophic flux accumulation in UnifiedPotentialField.");

        // CausalFluxBus received Thermal and HydrologyPressure emissions from precipitators (emitted on t % 10 == 0)
        float emittedThermal = fluxBus.Sample(copperUnitPos, CausalFluxKind.Thermal, 120UL);
        float emittedHydro = fluxBus.Sample(goldUnitPos, CausalFluxKind.HydrologyPressure, 120UL);
        Assert.True(emittedThermal > 0.0f, "Expected precipitator to emit Thermal flux on CausalFluxBus.");
        Assert.True(emittedHydro > 0.0f, "Expected precipitator to emit HydrologyPressure flux on CausalFluxBus.");
    }

    [Fact]
    public void SteadyState1000Ticks_WithCoupledEnginesAndDoubleBufferedSnapshot_AllocatesZeroBytesAndProducesFiniteTelemetry()
    {
        var engine = new AlchemicalBrineCrystallizerEngine();
        var world = new VoxelWorld();
        var hydro = new DfPressurizedHydrologyEngine(24, 16, 24);
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        engine.AttachUnifiedField(unifiedField);
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(8.5f, 8.5f, 8.5f);
        Vector3 p2 = new(16.5f, 8.5f, 12.5f);
        PopulateNeighborhood(world, p1, MaterialId.OreMalachite, 310);
        PopulateNeighborhood(world, p2, MaterialId.RockGranite, 305);

        for (int z = 5; z <= 16; z++)
        {
            for (int y = 6; y <= 11; y++)
            {
                for (int x = 5; x <= 19; x++)
                {
                    hydro.SetAir(x, y, z);
                    if (x <= 10 || x >= 15)
                    {
                        hydro.AddWater(x, y, z, 6);
                    }
                }
            }
        }

        uint id1 = engine.RegisterPrecipitator(p1, targetPh: 8.3f, initialDissolvedSoluteGPerL: 10.0f, redoxPotentialMv: -150.0f);
        uint id2 = engine.RegisterPrecipitator(p2, targetPh: 9.8f, initialDissolvedSoluteGPerL: 18.0f, redoxPotentialMv: 60.0f);

        Span<AlchemicalBrineCrystallizerNode> copyBuf = stackalloc AlchemicalBrineCrystallizerNode[AlchemicalBrineCrystallizerEngine.MaxNodes];

        // Warmup 60 ticks so JIT, VoxelWorld chunks, and UnifiedPotentialField chunks are materialized
        for (ulong t = 1; t <= 60; t++)
        {
            hydro.Step(t);
            unifiedField.StepTick(t, world, fluxBus);
            _ = engine.Step(t, world, fluxBus, hydro, 0, 0, 0, unifiedField);
            _ = engine.TryGetNode(id1, out _);
            _ = engine.TryGetSnapshot(out _);
            _ = engine.ReadSnapshot();
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyNodesTo(copyBuf);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            if ((t % 120UL) == 0UL)
            {
                engine.InjectHydrothermalBrine(id1, 5.0f, 325.0f);
                engine.InjectHydrothermalBrine(id2, 8.0f, 330.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 2.2f, 6.0f, t, CausalFluxKind.HydrologyPressure, 5));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 1.8f, 6.0f, t, CausalFluxKind.Thermal, 6));
            }

            if ((t % 300UL) == 0UL)
            {
                _ = engine.HarvestRecoveredOre(id1);
                _ = engine.DescaleNode(id2);
            }

            hydro.Step(t);
            unifiedField.StepTick(t, world, fluxBus);
            AlchemicalBrineCrystallizerSnapshotFrame snap = engine.Step(t, world, fluxBus, hydro, 0, 0, 0, unifiedField);

            Assert.True(engine.TryGetSnapshot(out AlchemicalBrineCrystallizerSnapshotFrame readback));
            AlchemicalBrineCrystallizerSnapshotFrame directRead = engine.ReadSnapshot();
            AlchemicalBrineCrystallizerSnapshotBuffer dblBuf = engine.SnapshotBuffer.Current;

            Assert.True(dblBuf.Initialized);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(readback.MicroTickIndex == t);
            Assert.True(directRead.MicroTickIndex == t);
            Assert.True(dblBuf.NodeCount == 2);

            Assert.True(float.IsFinite(snap.MeanBrineTempK));
            Assert.True(float.IsFinite(snap.MeanLocalPh));
            Assert.True(float.IsFinite(snap.MeanRedoxPotentialMv));
            Assert.True(float.IsFinite(snap.MeanSupersaturationOmega));
            Assert.True(float.IsFinite(snap.MaxSupersaturationOmega));
            Assert.True(float.IsFinite(snap.TotalPrecipitationRateKgPerSec));
            Assert.True(float.IsFinite(snap.TotalRecoveredOreKg));
            Assert.True(float.IsFinite(snap.TotalHarvestedOreKg));
            Assert.True(float.IsFinite(snap.TotalSinterConeMassKg));
            Assert.True(float.IsFinite(snap.MeanScaleFouling01));
            Assert.True(float.IsFinite(snap.MeanHydraulicResistanceKpaSecPerKg));
            Assert.True(float.IsFinite(snap.TotalBrineFlowKgPerSec));
            Assert.True(float.IsFinite(snap.TotalHeatReleaseKw));

            int copied = engine.CopyNodesTo(copyBuf);
            Assert.True(copied == 2);
            for (int i = 0; i < copied; i++)
            {
                ref readonly AlchemicalBrineCrystallizerNode n = ref copyBuf[i];
                Assert.True(float.IsFinite(n.LocalPh));
                Assert.True(float.IsFinite(n.RedoxPotentialMv));
                Assert.True(float.IsFinite(n.BrineTempK));
                Assert.True(float.IsFinite(n.DissolvedSoluteGPerL));
                Assert.True(float.IsFinite(n.EquilibriumSolubilityGPerL));
                Assert.True(float.IsFinite(n.SupersaturationOmega));
                Assert.True(float.IsFinite(n.ArrheniusRateFactor));
                Assert.True(float.IsFinite(n.PhRedoxFactor));
                Assert.True(float.IsFinite(n.PrecipitationRateKgPerSec));
                Assert.True(float.IsFinite(n.BrineFlowKgPerSec));
                Assert.True(float.IsFinite(n.InletPressureKpa));
                Assert.True(float.IsFinite(n.HydraulicResistanceKpaSecPerKg));
                Assert.True(float.IsFinite(n.ScaleFouling01));
                Assert.True(float.IsFinite(n.SinterConeMassKg));
                Assert.True(float.IsFinite(n.RecoveredOreKg));
                Assert.True(float.IsFinite(n.EffectiveSurfaceAreaM2));
                Assert.True(float.IsFinite(n.HeatReleaseKw));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
