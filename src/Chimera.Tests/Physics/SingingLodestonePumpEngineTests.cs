using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class SingingLodestonePumpEngineTests
{
    private static void PopulateFluidNeighborhood(
        VoxelWorld world,
        Vector3 center,
        MaterialId material,
        ushort tempK,
        int overheadColumns = 0)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        Voxel fill = material switch
        {
            MaterialId.None => Voxel.Air,
            MaterialId.LiquidWater or MaterialId.LiquidMagma => Voxel.CreateFluid(material, tempK, fluidDepth: 7),
            _ => Voxel.CreateSolid(material, tempK)
        };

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

        for (int up = 2; up <= 1 + overheadColumns; up++)
        {
            world.SetVoxel(cx, cy + up, cz, Voxel.CreateFluid(MaterialId.LiquidWater, tempK, fluidDepth: 7));
        }
    }

    [Fact]
    public void AnalyticalMagnetostrictiveAndCavitationPhysics_VerifyScalingAndGuards()
    {
        // Magnetic flux density increases monotonically with drive current and saturates
        float bLow = SingingLodestonePumpEngine.ComputeMagneticFluxDensityTesla(
            0.5f, SingingLodestonePumpEngine.DefaultBiasFluxTesla, SingingLodestoneAlloyMode.LodestoneBronze);
        float bHigh = SingingLodestonePumpEngine.ComputeMagneticFluxDensityTesla(
            10.0f, SingingLodestonePumpEngine.DefaultBiasFluxTesla, SingingLodestoneAlloyMode.LodestoneBronze);
        Assert.True(bLow > SingingLodestonePumpEngine.DefaultBiasFluxTesla);
        Assert.True(bHigh > bLow);
        Assert.True(bHigh <= SingingLodestonePumpEngine.TerfenolSaturationFluxTesla);

        // NaN / negative guards for flux density
        Assert.Equal(0.0f, SingingLodestonePumpEngine.ComputeMagneticFluxDensityTesla(
            float.NaN, float.NaN, SingingLodestoneAlloyMode.LodestoneBronze));
        Assert.Equal(0.0f, SingingLodestonePumpEngine.ComputeMagneticFluxDensityTesla(
            -4.0f, -1.0f, SingingLodestoneAlloyMode.RunedIron));

        // Joule strain: Terfenol-D > Galfenol at matching normalized flux; thermal derating near Curie temp
        float strainTerfenol = SingingLodestonePumpEngine.ComputeTerfenolJouleStrain(
            0.9f, SingingLodestonePumpEngine.AmbientCavernTempK, SingingLodestoneAlloyMode.LodestoneBronze);
        float strainGalfenol = SingingLodestonePumpEngine.ComputeTerfenolJouleStrain(
            0.9f, SingingLodestonePumpEngine.AmbientCavernTempK, SingingLodestoneAlloyMode.RunedIron);
        float strainHot = SingingLodestonePumpEngine.ComputeTerfenolJouleStrain(
            0.9f, SingingLodestonePumpEngine.TerfenolCurieTempK, SingingLodestoneAlloyMode.LodestoneBronze);
        Assert.True(strainTerfenol > strainGalfenol);
        Assert.True(strainHot < strainTerfenol * 0.2f);
        Assert.Equal(0.0f, SingingLodestonePumpEngine.ComputeTerfenolJouleStrain(
            float.NaN, float.NaN, SingingLodestoneAlloyMode.LodestoneBronze));
        Assert.Equal(0.0f, SingingLodestonePumpEngine.ComputeTerfenolJouleStrain(
            -2.0f, 300.0f, SingingLodestoneAlloyMode.LodestoneBronze));

        // Acoustic impedance & transmission coefficient
        float zWater = SingingLodestonePumpEngine.ComputeAcousticImpedanceRayls(
            SingingLodestonePumpEngine.WaterDensityKgM3,
            SingingLodestonePumpEngine.WaterSoundSpeedMps);
        float zTerfenol = SingingLodestonePumpEngine.ComputeAcousticImpedanceRayls(
            SingingLodestonePumpEngine.TerfenolDensityKgM3,
            SingingLodestonePumpEngine.TerfenolSoundSpeedMps);
        Assert.Equal(1.0f, SingingLodestonePumpEngine.ComputeImpedanceTransmissionCoeff(zWater, zWater), 5);
        float tMismatch = SingingLodestonePumpEngine.ComputeImpedanceTransmissionCoeff(zTerfenol, zWater);
        Assert.InRange(tMismatch, 0.01f, 0.99f);
        Assert.True(float.IsFinite(SingingLodestonePumpEngine.ComputeImpedanceTransmissionCoeff(float.NaN, -5.0f)));

        // Cavitation threshold scales up with hydrostatic head and down with temperature
        float threshShallowCold = SingingLodestonePumpEngine.ComputeCavitationThresholdPa(
            SingingLodestonePumpEngine.AtmosphericPressurePa, 0.0f, 285.0f);
        float threshDeepCold = SingingLodestonePumpEngine.ComputeCavitationThresholdPa(
            SingingLodestonePumpEngine.AtmosphericPressurePa, 12.0f, 285.0f);
        float threshShallowHot = SingingLodestonePumpEngine.ComputeCavitationThresholdPa(
            SingingLodestonePumpEngine.AtmosphericPressurePa, 0.0f, 365.0f);
        Assert.True(threshDeepCold > threshShallowCold);
        Assert.True(threshShallowHot < threshShallowCold);

        // Cavitation clamping attenuates pressure and flags cavitation
        float clampedAbove = SingingLodestonePumpEngine.ClampCavitationPressurePa(
            threshShallowCold * 2.0f, threshShallowCold, out bool cavitatingAbove);
        float clampedBelow = SingingLodestonePumpEngine.ClampCavitationPressurePa(
            threshShallowCold * 0.5f, threshShallowCold, out bool cavitatingBelow);
        Assert.True(cavitatingAbove);
        Assert.Equal(threshShallowCold * 0.94f, clampedAbove, 1);
        Assert.False(cavitatingBelow);
        Assert.Equal(threshShallowCold * 0.5f, clampedBelow, 1);
        Assert.Equal(0.0f, SingingLodestonePumpEngine.ClampCavitationPressurePa(float.NaN, float.NaN, out _));

        // Lorentzian horn resonance peaks near ResonantCenterFreqHz
        float pResonant = SingingLodestonePumpEngine.ComputeAcousticHeadPressurePa(
            strainTerfenol, SingingLodestonePumpEngine.ResonantCenterFreqHz, tMismatch,
            SingingLodestonePumpEngine.DefaultHornGain, zWater);
        float pDetuned = SingingLodestonePumpEngine.ComputeAcousticHeadPressurePa(
            strainTerfenol, 2_000.0f, tMismatch,
            SingingLodestonePumpEngine.DefaultHornGain, zWater);
        Assert.True(pResonant > pDetuned);
        Assert.Equal(0.0f, SingingLodestonePumpEngine.ComputeAcousticHeadPressurePa(
            float.NaN, float.NaN, float.NaN, float.NaN, float.NaN));

        // Eddy-current heating scales with B^2 and f^2
        float eddyLow = SingingLodestonePumpEngine.ComputeEddyCurrentHeatWatts(
            0.4f, 3_000.0f, 290.0f, SingingLodestoneAlloyMode.LodestoneBronze);
        float eddyHigh = SingingLodestonePumpEngine.ComputeEddyCurrentHeatWatts(
            0.8f, 6_000.0f, 290.0f, SingingLodestoneAlloyMode.LodestoneBronze);
        Assert.True(eddyHigh > eddyLow * 10.0f);
        Assert.Equal(0.0f, SingingLodestonePumpEngine.ComputeEddyCurrentHeatWatts(
            float.NaN, -100.0f, float.NaN, SingingLodestoneAlloyMode.RunedIron));
    }

    [Fact]
    public void VoxelWorldUnifiedFieldAndFluxBusCoupling_PumpDeliversHeadHeatAndCavitationStress()
    {
        var engine = new SingingLodestonePumpEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        Vector3 pos = new(16.0f, 16.0f, 16.0f);
        PopulateFluidNeighborhood(world, pos, MaterialId.LiquidWater, 290, overheadColumns: 5);

        uint id = engine.RegisterPump(
            pos,
            Vector3.UnitY,
            targetDriveCurrentAmps: 11.5f,
            targetDriveFrequencyHz: SingingLodestonePumpEngine.ResonantCenterFreqHz,
            alloyMode: SingingLodestoneAlloyMode.LodestoneBronze);
        Assert.NotEqual(0u, id);

        // Invalid setter guards
        Assert.False(engine.TrySetDrive(id, float.NaN));
        Assert.False(engine.TrySetDrive(999u, 5.0f));
        engine.SetGlobalDriveScale(float.NaN);
        Assert.Equal(1.0f, engine.GlobalDriveScale);

        for (ulong t = 0; t < 60; t++)
        {
            engine.Step(t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(id, out var node));
        Assert.Equal(27, node.CoupledVoxelsSampled);
        Assert.Equal(27, node.FluidVoxelsSampled);
        Assert.True(node.FluidHydrostaticHeadM >= 4.0f);
        Assert.True(node.AcousticHeadPressurePa > 2_500.0f);
        Assert.True(node.VolumetricFlowM3s > 1e-4f);
        Assert.True(node.TotalHeatWatts > 12.0f);
        Assert.True(node.RodTempK > SingingLodestonePumpEngine.AmbientCavernTempK);

        // UnifiedPotentialField received enthalpy at pump cell and fluid mass along horn axis
        Assert.True(unifiedField.TryGetCell(16, 16, 16, out var pumpCell));
        Assert.True(pumpCell.ThermalEnthalpyJ > 0.0f);
        Assert.True(unifiedField.TryGetCell(16, 17, 16, out var outletCell));
        Assert.True(outletCell.WaterMassKg > 0.0f);

        // CausalFluxBus received HydrologyPressure & Thermal emissions
        float hydroFlux = fluxBus.Sample(pos + (Vector3.UnitY * 1.5f), CausalFluxKind.HydrologyPressure, 60UL);
        float thermalFlux = fluxBus.Sample(pos, CausalFluxKind.Thermal, 60UL);
        Assert.True(hydroFlux > 0.0f);
        Assert.True(thermalFlux > 0.0f);

        // Shallow low-head water + high drive induces cavitation and emits KineticShockwave + ElasticStress
        var cavEngine = new SingingLodestonePumpEngine();
        var cavWorld = new VoxelWorld();
        var cavField = new UnifiedPotentialField();
        var cavBus = new CausalFluxBus();
        Vector3 cavPos = new(24.0f, 24.0f, 24.0f);
        PopulateFluidNeighborhood(cavWorld, cavPos, MaterialId.LiquidWater, 360, overheadColumns: 0);
        uint cavId = cavEngine.RegisterPump(
            cavPos,
            Vector3.UnitY,
            targetDriveCurrentAmps: SingingLodestonePumpEngine.MaxDriveCurrentAmps,
            targetDriveFrequencyHz: SingingLodestonePumpEngine.ResonantCenterFreqHz);
        cavEngine.SetGlobalDriveScale(1.0f);

        for (ulong t = 0; t < 48; t++)
        {
            cavEngine.Step(t, cavWorld, cavBus, cavField);
        }

        Assert.True(cavEngine.TryGetNode(cavId, out var cavNode));
        Assert.True(cavNode.IsCavitating);
        Assert.Equal(SingingLodestonePumpStatus.Cavitating, cavNode.Status);
        Assert.True(cavField.TryGetCell(24, 24, 24, out var cavCell));
        Assert.True(cavCell.ElasticStressPa > 0.0f);
        Assert.True(cavBus.Sample(cavPos + Vector3.UnitY, CausalFluxKind.KineticShockwave, 48UL) > 0.0f);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_ZeroSteadyStateGcAndFiniteTelemetry()
    {
        var engine = new SingingLodestonePumpEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var snapshotBuffer = new SingingLodestonePumpSnapshotBuffer();

        for (int i = 0; i < 4; i++)
        {
            Vector3 p = new(8.0f + (i * 6.0f), 12.0f, 12.0f);
            PopulateFluidNeighborhood(world, p, MaterialId.LiquidWater, (ushort)(285 + (i * 10)), overheadColumns: i);
            engine.RegisterPump(
                p,
                Vector3.UnitY,
                targetDriveCurrentAmps: 4.0f + (i * 2.0f),
                targetDriveFrequencyHz: 4_000.0f + (i * 1_500.0f),
                alloyMode: (SingingLodestoneAlloyMode)(i % 2));
        }

        // Warmup so UnifiedPotentialField chunk slots and bus rings are initialized
        for (ulong t = 0; t < 60; t++)
        {
            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 60; t < 1060; t++)
        {
            if (t % 73UL == 0UL)
            {
                engine.TrySetDrive(1u, 3.0f + (t % 9UL), 5_500.0f + ((t % 5UL) * 800.0f));
                engine.SetGlobalDriveScale(0.8f + ((t % 4UL) * 0.25f));
            }
            if (t % 149UL == 0UL)
            {
                engine.TrySetAlloyMode(2u, (t % 2UL == 0UL) ? SingingLodestoneAlloyMode.LodestoneBronze : SingingLodestoneAlloyMode.RunedIron);
            }
            if (t % 89UL == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    new Vector3(14.0f, 12.0f, 12.0f), 6.0f, 5.0f, t, CausalFluxKind.HydrologyPressure, 1));
            }

            engine.Step(t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.Equal(4, snapshotBuffer.Frame.ActiveNodeCount);
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalAcousticHeadKpa));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalVolumetricFlowLps));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalHeatKw));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanJouleStrainPpm));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanImpedanceMatch01));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanRodTempK));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MaxRodTempK));
        Assert.InRange(
            snapshotBuffer.Frame.MeanRodTempK,
            SingingLodestonePumpEngine.MinRodTempK,
            SingingLodestonePumpEngine.MaxRodTempK);
    }
}
