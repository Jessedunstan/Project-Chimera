using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class MagnetohydrodynamicBrinePumpEngineTests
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
    public void ComputeSalineConductivitySm_IncreasesWithSalinityAndTemperature_AndGuardsInvalidInputs()
    {
        float pureWaterSm = MagnetohydrodynamicBrinePumpEngine.ComputeSalineConductivitySm(0.0f, 298.15f);
        float seawaterSm = MagnetohydrodynamicBrinePumpEngine.ComputeSalineConductivitySm(0.035f, 298.15f);
        float concentratedBrineSm = MagnetohydrodynamicBrinePumpEngine.ComputeSalineConductivitySm(0.24f, 298.15f);
        float warmBrineSm = MagnetohydrodynamicBrinePumpEngine.ComputeSalineConductivitySm(0.24f, 340.0f);
        float frozenBrineSm = MagnetohydrodynamicBrinePumpEngine.ComputeSalineConductivitySm(0.24f, 250.0f);

        Assert.True(pureWaterSm < 0.05f);
        Assert.InRange(seawaterSm, 3.5f, 7.5f);
        Assert.True(concentratedBrineSm > seawaterSm * 3.0f);
        Assert.True(warmBrineSm > concentratedBrineSm);
        Assert.True(frozenBrineSm < concentratedBrineSm * 0.35f);

        // NaN/Infinity and out-of-range inputs are sanitized without NaNs
        float nanS = MagnetohydrodynamicBrinePumpEngine.ComputeSalineConductivitySm(float.NaN, float.PositiveInfinity);
        Assert.True(float.IsFinite(nanS) && nanS > 0.0f);
        Assert.Equal(pureWaterSm, MagnetohydrodynamicBrinePumpEngine.ComputeSalineConductivitySm(-1.0f, 298.15f), precision: 4);
    }

    [Fact]
    public void LorentzThrustAndMhdHead_PropelBrineWithHartmannAndStuartScaling_AndBackEmfDrag()
    {
        var engine = new MagnetohydrodynamicBrinePumpEngine();

        uint highFieldPump = engine.RegisterPump(
            new Vector3(10.5f, 64.5f, 10.5f),
            new Vector3(1.0f, 0.0f, 0.0f),
            magneticFieldT: 10.0f,
            currentDensityAm2: 14000.0f,
            salinityMassFraction: 0.22f);

        uint lowFieldPump = engine.RegisterPump(
            new Vector3(20.5f, 64.5f, 10.5f),
            new Vector3(1.0f, 0.0f, 0.0f),
            magneticFieldT: 2.0f,
            currentDensityAm2: 14000.0f,
            salinityMassFraction: 0.22f);

        uint freshWaterPump = engine.RegisterPump(
            new Vector3(30.5f, 64.5f, 10.5f),
            new Vector3(1.0f, 0.0f, 0.0f),
            magneticFieldT: 10.0f,
            currentDensityAm2: 14000.0f,
            salinityMassFraction: 0.0f);

        for (ulong t = 1; t <= 180; t++)
        {
            engine.Step(t);
        }

        Assert.True(engine.TryGetPump(highFieldPump, out MagnetohydrodynamicPumpNode high));
        Assert.True(engine.TryGetPump(lowFieldPump, out MagnetohydrodynamicPumpNode low));
        Assert.True(engine.TryGetPump(freshWaterPump, out MagnetohydrodynamicPumpNode fresh));

        Assert.Equal(MagnetohydrodynamicPumpStatus.Pumping, high.Status);
        Assert.Equal(MagnetohydrodynamicPumpStatus.Pumping, low.Status);
        Assert.Equal(MagnetohydrodynamicPumpStatus.CavitationOrDry, fresh.Status);

        Assert.True(high.LorentzThrustN > low.LorentzThrustN);
        Assert.True(high.PressureHeadKpa > low.PressureHeadKpa);
        Assert.True(high.MassFlowKgPerSec > low.MassFlowKgPerSec);
        Assert.True(high.HartmannNumber > low.HartmannNumber * 3.0f);
        Assert.True(high.StuartNumber > 0.0f);

        // Faraday back-EMF reduces effective current below applied current as flow accelerates
        Assert.True(high.EffectiveCurrentDensityAm2 > 0.0f);
        Assert.True(high.EffectiveCurrentDensityAm2 < high.AppliedCurrentDensityAm2);

        // Pure non-saline water lacks ionic conductivity for MHD pumping
        Assert.Equal(0.0f, fresh.EffectiveCurrentDensityAm2);
        Assert.True(fresh.MassFlowKgPerSec < 0.01f);

        // Verify Lorentz J x B cross-product direction helper
        Vector3 thrustVec = MagnetohydrodynamicBrinePumpEngine.ComputeLorentzThrustVector(
            new Vector3(0.0f, 0.0f, -1.0f),
            effectiveCurrentDensityAm2: 10000.0f,
            magneticFieldT: 5.0f,
            ductVolumeM3: 0.25f);
        Assert.True(thrustVec.Z < -12000.0f);
        Assert.InRange(MathF.Abs(thrustVec.X), 0.0f, 1e-2f);
        Assert.InRange(MathF.Abs(thrustVec.Y), 0.0f, 1e-2f);
    }

    [Fact]
    public void JouleHeatingAndElectrolysisGasBleed_TriggerWarningsAndRecoverOnBleed()
    {
        var engine = new MagnetohydrodynamicBrinePumpEngine();
        var world = new VoxelWorld();

        Vector3 gasPumpPos = new(14.5f, 68.5f, 14.5f);
        Vector3 hotPumpPos = new(24.5f, 68.5f, 14.5f);
        PopulateNeighborhood(world, gasPumpPos, MaterialId.RockGranite, 293);
        PopulateNeighborhood(world, hotPumpPos, MaterialId.LiquidMagma, 1380);

        // High current + disabled auto-bleed forces Cl2/H2 gas pocket buildup
        uint gasPumpId = engine.RegisterPump(
            gasPumpPos,
            Vector3.UnitX,
            magneticFieldT: 2.5f,
            currentDensityAm2: 14000.0f,
            salinityMassFraction: 0.22f,
            autoBleedEnabled: false);

        // Magma + high Joule heating drives brine above ThermalOverloadTempK
        uint hotPumpId = engine.RegisterPump(
            hotPumpPos,
            Vector3.UnitX,
            magneticFieldT: 8.0f,
            currentDensityAm2: 22000.0f,
            salinityMassFraction: 0.16f,
            initialTempK: 372.0f,
            autoBleedEnabled: true);

        bool sawGasWarning = false;
        bool sawThermalOverload = false;
        for (ulong t = 1; t <= 420; t++)
        {
            engine.Step(t, world);
            if (engine.TryGetPump(gasPumpId, out MagnetohydrodynamicPumpNode g) &&
                g.Status == MagnetohydrodynamicPumpStatus.GasBleedWarning)
            {
                sawGasWarning = true;
            }

            if (engine.TryGetPump(hotPumpId, out MagnetohydrodynamicPumpNode h) &&
                h.Status == MagnetohydrodynamicPumpStatus.ThermalOverload)
            {
                sawThermalOverload = true;
            }

            if (sawGasWarning && sawThermalOverload)
            {
                break;
            }
        }

        Assert.True(sawGasWarning, "Expected unbled high-current pump to enter GasBleedWarning.");
        Assert.True(sawThermalOverload, "Expected magma-coupled high-Joule pump to enter ThermalOverload.");

        // Remove magma & bleed gas / reset faults
        PopulateNeighborhood(world, hotPumpPos, MaterialId.RockBasalt, 293);
        int bled = engine.BleedAllGasAndResetFaults();
        Assert.True(bled >= 2);

        engine.Step(421, world);
        Assert.True(engine.TryGetPump(gasPumpId, out MagnetohydrodynamicPumpNode gRecovered));
        Assert.True(engine.TryGetPump(hotPumpId, out MagnetohydrodynamicPumpNode hRecovered));
        Assert.Equal(MagnetohydrodynamicPumpStatus.Pumping, gRecovered.Status);
        Assert.Equal(MagnetohydrodynamicPumpStatus.Pumping, hRecovered.Status);
        Assert.True(gRecovered.TotalGasBledMol > 0.0f);
    }

    [Fact]
    public void VoxelWorldPressurizedHydrologyAndCausalFluxBus_CoupleFluidTransferSaltLeachAndFlux()
    {
        var engine = new MagnetohydrodynamicBrinePumpEngine();
        var world = new VoxelWorld();
        var hydro = new DfPressurizedHydrologyEngine(16, 16, 16);
        var fluxBus = new CausalFluxBus();
        engine.AttachFluxBus(fluxBus);

        // Build cavern air/water channel around pump at (8.5, 8.5, 8.5)
        for (int z = 5; z <= 11; z++)
        {
            for (int y = 7; y <= 9; y++)
            {
                for (int x = 5; x <= 11; x++)
                {
                    world.SetVoxel(x, y, z, Voxel.Air);
                    hydro.SetAir(x, y, z);
                }
            }
        }

        // Intake at x=7, y=8, z=8 has full LiquidWater; rock-salt strata nearby leaches NaCl
        world.SetVoxel(7, 8, 8, Voxel.CreateFluid(MaterialId.LiquidWater, 295, fluidDepth: 7));
        world.SetVoxel(8, 7, 8, Voxel.CreateSolid(MaterialId.RockRockSalt, 295));
        hydro.AddWater(7, 8, 8, 7);

        uint pumpId = engine.RegisterPump(
            new Vector3(8.5f, 8.5f, 8.5f),
            new Vector3(1.0f, 0.0f, 0.0f),
            magneticFieldT: 9.0f,
            currentDensityAm2: 14000.0f,
            salinityMassFraction: 0.05f);

        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step(t, world, fluxBus, hydro, hydrologyOffsetX: 0, hydrologyOffsetY: 0, hydrologyOffsetZ: 0);
        }

        Assert.True(engine.TryGetPump(pumpId, out MagnetohydrodynamicPumpNode pump));
        // Halite leached salt into brine
        Assert.True(pump.SalinityMassFraction > 0.05f, $"Expected salt leaching above 0.05, got {pump.SalinityMassFraction}");

        // Pressurized hydrology discharge cell (9, 8, 8) received pumped water & velocity
        Assert.True(hydro.TryGetCellSample(9, 8, 8, out DfPressurizedFluidCell dstHydro));
        Assert.True(dstHydro.WaterDepth > 0, "Expected DfPressurizedHydrologyEngine discharge cell to receive fluid.");
        Assert.True(dstHydro.FlowVelocityX > 0.5f);
        Assert.True(dstHydro.PressureHeadKPa > 1.0f);

        // CausalFluxBus received HydrologyPressure emission from active MHD pump
        float hydroFlux = fluxBus.Sample(new Vector3(9.0f, 8.5f, 8.5f), CausalFluxKind.HydrologyPressure, 120UL);
        Assert.True(hydroFlux > 0.0f, "Expected CausalFluxBus to record HydrologyPressure emission.");
    }

    [Fact]
    public void ChaosFuzz1000Ticks_WithCoupledEnginesAndSnapshotReadback_ZeroHeapAllocationAndZeroNaNs()
    {
        var engine = new MagnetohydrodynamicBrinePumpEngine();
        var world = new VoxelWorld();
        var hydro = new DfPressurizedHydrologyEngine(24, 16, 24);
        var fluxBus = new CausalFluxBus();
        engine.AttachFluxBus(fluxBus);

        Vector3 p1 = new(8.5f, 8.5f, 8.5f);
        Vector3 p2 = new(14.5f, 8.5f, 12.5f);
        PopulateNeighborhood(world, p1, MaterialId.LiquidWater, 295);
        PopulateNeighborhood(world, p2, MaterialId.RockRockSalt, 305);

        for (int z = 5; z <= 16; z++)
        {
            for (int y = 6; y <= 10; y++)
            {
                for (int x = 5; x <= 18; x++)
                {
                    hydro.SetAir(x, y, z);
                    if (x <= 8) hydro.AddWater(x, y, z, 5);
                }
            }
        }

        uint id1 = engine.RegisterPump(p1, new Vector3(1.0f, 0.0f, 0.0f), 11.0f, 18000.0f, 0.24f);
        uint id2 = engine.RegisterPump(p2, new Vector3(0.0f, 0.0f, 1.0f), 6.0f, 9000.0f, 0.12f, autoBleedEnabled: false);

        // Guard invalid inputs before loop
        Assert.False(engine.SetPumpFieldT(id1, float.NaN));
        Assert.False(engine.SetPumpCurrentDensityAm2(id1, float.PositiveInfinity));
        Assert.False(engine.SetPumpSalinity(id1, float.NegativeInfinity));
        engine.SetGlobalScales(float.NaN, float.NaN);
        Assert.Equal(1.0f, engine.GlobalFieldScale);
        Assert.Equal(1.0f, engine.GlobalCurrentScale);

        Span<MagnetohydrodynamicPumpNode> copyBuf = stackalloc MagnetohydrodynamicPumpNode[MagnetohydrodynamicBrinePumpEngine.MaxPumps];

        // Warm up JIT & pre-touch VoxelWorld chunks
        for (ulong t = 1; t <= 60; t++)
        {
            _ = engine.Step(t, world, fluxBus, hydro, 0, 0, 0);
            _ = engine.TryGetPump(id1, out _);
            _ = engine.TryGetSnapshot(out _);
            _ = engine.ReadSnapshot();
            _ = engine.SnapshotBuffer.Current;
            _ = engine.CopyPumpsTo(copyBuf);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            if ((t % 120UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(p1, 9.5f, 8.0f, t, CausalFluxKind.Thermal, 7));
                fluxBus.Emit(CausalFluxQuantum.Create(p2, 6.0f, 8.0f, t, CausalFluxKind.HydrologyPressure, 3));
            }

            if ((t % 250UL) == 0UL)
            {
                engine.BleedGasAndResetFault(id2);
            }

            MagnetohydrodynamicPumpSnapshotFrame snap = engine.Step(t, world, fluxBus, hydro, 0, 0, 0);
            Assert.True(engine.TryGetSnapshot(out MagnetohydrodynamicPumpSnapshotFrame readback));
            MagnetohydrodynamicPumpSnapshotBuffer doubleBuf = engine.SnapshotBuffer.Current;
            Assert.True(doubleBuf.Initialized);
            Assert.True(snap.MicroTickIndex == t);
            Assert.True(readback.MicroTickIndex == t);
            Assert.True(doubleBuf.PumpCount == 2);

            Assert.True(float.IsFinite(snap.TotalMassFlowKgPerSec));
            Assert.True(float.IsFinite(snap.MeanPressureHeadKpa));
            Assert.True(float.IsFinite(snap.MaxPressureHeadKpa));
            Assert.True(float.IsFinite(snap.MeanConductivitySm));
            Assert.True(float.IsFinite(snap.MaxHartmannNumber));
            Assert.True(float.IsFinite(snap.MeanStuartNumber));
            Assert.True(float.IsFinite(snap.TotalJouleHeatingKw));
            Assert.True(float.IsFinite(snap.TotalElectrolysisGasMolPerSec));
            Assert.True(float.IsFinite(snap.TotalGasBledMol));
            Assert.True(float.IsFinite(snap.MeanBrineTempK));

            int copied = engine.CopyPumpsTo(copyBuf);
            Assert.True(copied == 2);
            for (int i = 0; i < copied; i++)
            {
                ref readonly MagnetohydrodynamicPumpNode n = ref copyBuf[i];
                Assert.True(float.IsFinite(n.EffectiveCurrentDensityAm2));
                Assert.True(float.IsFinite(n.ElectricalConductivitySm));
                Assert.True(float.IsFinite(n.HartmannNumber));
                Assert.True(float.IsFinite(n.StuartNumber));
                Assert.True(float.IsFinite(n.LorentzThrustN));
                Assert.True(float.IsFinite(n.PressureHeadKpa));
                Assert.True(float.IsFinite(n.FlowVelocityMps));
                Assert.True(float.IsFinite(n.MassFlowKgPerSec));
                Assert.True(float.IsFinite(n.JouleHeatingKw));
                Assert.True(float.IsFinite(n.ElectrolysisGasMolPerSec));
                Assert.True(float.IsFinite(n.GasPocketFraction01));
                Assert.True(float.IsFinite(n.BrineTempK));
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
