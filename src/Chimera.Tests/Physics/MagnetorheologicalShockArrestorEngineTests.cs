using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class MagnetorheologicalShockArrestorEngineTests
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

        Voxel fill = fillMaterial == MaterialId.None
            ? Voxel.Air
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
    public void AnalyticalBinghamPlasticAndOrificePhysics_VerifyScalingAndGuards()
    {
        // Flux density saturates monotonically with coil current
        float bLow = MagnetorheologicalShockArrestorEngine.ComputeMagneticFluxDensityTesla(
            0.5f, MagnetorheologicalFluidMode.CarbonylIronSilicone);
        float bHigh = MagnetorheologicalShockArrestorEngine.ComputeMagneticFluxDensityTesla(
            4.0f, MagnetorheologicalFluidMode.CarbonylIronSilicone);
        Assert.True(bLow > 0.0f && bHigh > bLow);
        Assert.True(bHigh <= MagnetorheologicalShockArrestorEngine.SaturationFluxTesla);

        // NaN / negative current guards
        Assert.Equal(0.0f, MagnetorheologicalShockArrestorEngine.ComputeMagneticFluxDensityTesla(
            float.NaN, MagnetorheologicalFluidMode.CarbonylIronSilicone));
        Assert.Equal(0.0f, MagnetorheologicalShockArrestorEngine.ComputeMagneticFluxDensityTesla(
            -5.0f, MagnetorheologicalFluidMode.CarbonylIronSilicone));

        // Yield stress scales with flux and derates at high temperature
        float tauCold = MagnetorheologicalShockArrestorEngine.ComputeBinghamYieldStressPa(
            0.7f, 290.0f, MagnetorheologicalFluidMode.CarbonylIronSilicone);
        float tauHot = MagnetorheologicalShockArrestorEngine.ComputeBinghamYieldStressPa(
            0.7f, 470.0f, MagnetorheologicalFluidMode.CarbonylIronSilicone);
        Assert.True(tauCold > 0.0f);
        Assert.True(tauHot < tauCold);

        // Arrhenius base viscosity decreases as temperature increases
        float muCold = MagnetorheologicalShockArrestorEngine.ComputeBaseViscosityPaS(
            260.0f, MagnetorheologicalFluidMode.CarbonylIronSilicone);
        float muWarm = MagnetorheologicalShockArrestorEngine.ComputeBaseViscosityPaS(
            340.0f, MagnetorheologicalFluidMode.CarbonylIronSilicone);
        Assert.True(muCold > muWarm);

        // Orifice drop & forces increase with velocity and yield stress
        MagnetorheologicalShockArrestorEngine.ComputeOrificeDropAndForces(
            muWarm, tauCold, 1.5f, 0.014f, 0.0022f, 0.045f,
            out float dropFast, out float viscousFast, out float binghamFast, out _);
        MagnetorheologicalShockArrestorEngine.ComputeOrificeDropAndForces(
            muWarm, tauCold, 0.2f, 0.014f, 0.0022f, 0.045f,
            out float dropSlow, out float viscousSlow, out _, out _);

        Assert.True(dropFast > dropSlow);
        Assert.True(viscousFast > viscousSlow);
        Assert.True(binghamFast > 0.0f);
    }

    [Fact]
    public void ImpactImpulseArrest_DissipatesKineticEnergyAndHeatsFluid()
    {
        var engine = new MagnetorheologicalShockArrestorEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();

        Vector3 pos = new(8.0f, 12.0f, 8.0f);
        PopulateNeighborhood(world, pos, MaterialId.RockGranite, 290);

        uint id = engine.RegisterArrestor(pos, Vector3.UnitY, targetCoilCurrentAmps: 2.8f);
        Assert.NotEqual(0u, id);

        // Settle coil current first
        for (int t = 0; t < 30; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryInjectImpactImpulse(id, 3_600.0f));
        engine.Step(30UL, world, fluxBus, unifiedField);

        Assert.True(engine.TryGetNode(id, out var postImpact));
        float initialSpeed = MathF.Abs(postImpact.PistonVelocityMps);
        Assert.True(initialSpeed > 1.0f);

        for (int t = 31; t < 240; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
        }

        Assert.True(engine.TryGetNode(id, out var settled));
        Assert.True(MathF.Abs(settled.PistonVelocityMps) < initialSpeed * 0.25f);
        Assert.True(settled.EnergyDissipatedJ > 100.0f);
        Assert.True(settled.FluidTempK > MagnetorheologicalShockArrestorEngine.AmbientCavernTempK);
    }

    [Fact]
    public void ChaosFuzz1000Ticks_ZeroSteadyStateGcAndFiniteTelemetry()
    {
        var engine = new MagnetorheologicalShockArrestorEngine();
        var world = new VoxelWorld();
        var unifiedField = new UnifiedPotentialField();
        var fluxBus = new CausalFluxBus();
        var snapshotBuffer = new MagnetorheologicalArrestorSnapshotBuffer();

        for (int i = 0; i < 4; i++)
        {
            Vector3 p = new(10.0f + (i * 4.0f), 10.0f, 10.0f);
            PopulateNeighborhood(world, p, MaterialId.RockGranite, 295);
            engine.RegisterArrestor(
                p,
                Vector3.UnitY,
                targetCoilCurrentAmps: 1.5f + (i * 0.8f),
                fluidMode: (MagnetorheologicalFluidMode)(i % 2));
        }

        // Warmup
        for (int t = 0; t < 60; t++)
        {
            engine.Step((ulong)t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 60; t < 1060; t++)
        {
            if (t % 97 == 0)
            {
                engine.TryInjectImpactImpulse(1u, 2_200.0f);
            }
            engine.Step((ulong)t, world, fluxBus, unifiedField);
            engine.CaptureSnapshot(snapshotBuffer);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(float.IsFinite(snapshotBuffer.Frame.TotalArrestForceKn));
        Assert.True(float.IsFinite(snapshotBuffer.Frame.MeanFluidTempK));
        Assert.True(snapshotBuffer.Frame.MeanFluidTempK >= MagnetorheologicalShockArrestorEngine.MinFluidTempK);
    }
}
