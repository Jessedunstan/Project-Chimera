using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class MagmaVentPressureWheelEngineTests
{
    private static void PopulateMagmaWaterStrata(VoxelWorld world, Vector3 center)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        Voxel magma = Voxel.CreateFluid(MaterialId.LiquidMagma, temperatureK: 1450, fluidDepth: 7);
        Voxel water = Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 295, fluidDepth: 7);
        Voxel basalt = Voxel.CreateSolid(MaterialId.RockBasalt, temperatureK: 310);

        // Pre-populate surrounding chunks with host rock + hydrothermal magma/water pocket
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, basalt);
                }
            }
        }

        world.SetVoxel(cx, cy - 2, cz, magma);
        world.SetVoxel(cx, cy - 1, cz, water);
    }

    private static void PopulateColdDryRockStrata(VoxelWorld world, Vector3 center)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        Voxel coldGranite = Voxel.CreateSolid(MaterialId.RockGranite, temperatureK: 285);

        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, coldGranite);
                }
            }
        }
    }

    [Fact]
    public void RegisterTurbine_AndTick_WithMagmaAndWater_RisesThermodynamicOutput_WhileColdDryRockProducesZero()
    {
        var engine = new MagmaVentPressureWheelEngine();
        var world = new VoxelWorld();

        Vector3 hotPos = new(12.5f, 72.5f, 12.5f);
        Vector3 coldPos = new(112.5f, 72.5f, 112.5f);

        PopulateMagmaWaterStrata(world, hotPos);
        PopulateColdDryRockStrata(world, coldPos);

        uint hotId = engine.RegisterTurbine(hotPos);
        uint coldId = engine.RegisterTurbine(coldPos);

        Assert.NotEqual(0u, hotId);
        Assert.NotEqual(0u, coldId);
        Assert.Equal(2, engine.TurbineCount);

        Assert.True(engine.TryGetTurbine(hotId, out MagmaVentPressureWheelUnit initialHot));
        Assert.Equal(0.0f, initialHot.RotorRpm);
        Assert.Equal(0.0f, initialHot.EnthalpyDropKjKg);
        Assert.Equal(0.0f, initialHot.PowerOutputKw);

        MagmaVentPressureWheelUnit hotTick2 = default;
        MagmaVentPressureWheelUnit hotTick6 = default;
        MagmaVentPressureWheelUnit hotTick10 = default;

        for (ulong t = 1; t <= 10; t++)
        {
            engine.Tick(t, world);
            if (t == 2) engine.TryGetTurbine(hotId, out hotTick2);
            if (t == 6) engine.TryGetTurbine(hotId, out hotTick6);
            if (t == 10) engine.TryGetTurbine(hotId, out hotTick10);
        }

        Assert.True(engine.TryGetTurbine(coldId, out MagmaVentPressureWheelUnit coldUnit));

        Assert.False(hotTick10.OverspeedTripped);
        Assert.True(hotTick10.SteamPressureKpa > hotTick6.SteamPressureKpa && hotTick6.SteamPressureKpa > hotTick2.SteamPressureKpa);
        Assert.True(hotTick10.EnthalpyDropKjKg > hotTick6.EnthalpyDropKjKg && hotTick6.EnthalpyDropKjKg > hotTick2.EnthalpyDropKjKg);
        Assert.True(hotTick10.RotorRpm > hotTick6.RotorRpm && hotTick6.RotorRpm > hotTick2.RotorRpm);
        Assert.True(hotTick10.PowerOutputKw > hotTick6.PowerOutputKw && hotTick6.PowerOutputKw > hotTick2.PowerOutputKw);

        Assert.True(hotTick10.SteamPressureKpa > 1000.0f,
            $"Expected magma+water boiler to build high steam pressure, got {hotTick10.SteamPressureKpa} kPa.");
        Assert.True(hotTick10.EnthalpyDropKjKg > 200.0f,
            $"Expected positive Rankine enthalpy drop, got {hotTick10.EnthalpyDropKjKg} kJ/kg.");
        Assert.True(hotTick10.RotorRpm > 500.0f,
            $"Expected rotor to spin up cleanly, got {hotTick10.RotorRpm} RPM.");
        Assert.True(hotTick10.PowerOutputKw > 10.0f,
            $"Expected positive generator output, got {hotTick10.PowerOutputKw} kW.");
        Assert.True(hotTick10.ShaftTorqueNm > 0.0f);

        Assert.True(coldUnit.SteamPressureKpa <= 105.0f,
            $"Expected cold/dry rock pressure to stay sub-boiling/minimal, got {coldUnit.SteamPressureKpa} kPa.");
        Assert.Equal(0.0f, coldUnit.EnthalpyDropKjKg);
        Assert.Equal(0.0f, coldUnit.RotorRpm);
        Assert.Equal(0.0f, coldUnit.PowerOutputKw);

        MagmaVentPressureWheelSnapshotFrame snap = engine.LatestSnapshot;
        Assert.Equal(10UL, snap.MicroTickIndex);
        Assert.Equal(2, snap.ActiveTurbineCount);
        Assert.True(snap.CoupledVoxelsStepped >= 250);
        Assert.True(snap.TotalPowerOutputKw >= hotTick10.PowerOutputKw);
    }

    [Fact]
    public void HighPressure_SetGovernorTargetRpm_TripsOverspeedAndResetRestoresGeneration()
    {
        var engine = new MagmaVentPressureWheelEngine();
        var world = new VoxelWorld();

        Vector3 hotPos = new(16.5f, 72.5f, 16.5f);
        PopulateMagmaWaterStrata(world, hotPos);

        uint turbineId = engine.RegisterTurbine(hotPos);
        Assert.NotEqual(0u, turbineId);

        // Verify governor target clamping and NaN guard
        engine.SetGovernorTargetRpm(float.NaN);
        Assert.Equal(MagmaVentPressureWheelEngine.DefaultGovernorTargetRpm, engine.GovernorTargetRpm);
        engine.SetGovernorTargetRpm(99999.0f);
        Assert.Equal(MagmaVentPressureWheelEngine.MaxGovernorTargetRpm, engine.GovernorTargetRpm);

        // Run until high steam pressure accelerates rotor past OverspeedTripRpm (4200 RPM)
        bool observedTrip = false;
        ulong tripTick = 0;
        for (ulong t = 1; t <= 360; t++)
        {
            engine.Tick(t, world);
            Assert.True(engine.TryGetTurbine(turbineId, out MagmaVentPressureWheelUnit unit));
            if (unit.OverspeedTripped)
            {
                observedTrip = true;
                tripTick = t;
                Assert.Equal(0.0f, unit.GovernorValve01);
                Assert.Equal(0.0f, unit.PowerOutputKw);
                break;
            }
        }

        Assert.True(observedTrip, "Expected turbine to trip overspeed latch above 4200 RPM under high magma+water pressure.");
        Assert.Equal(1, engine.LatestSnapshot.OverspeedTripCount);

        // Lower governor target and let rotor coast down below trip threshold while trip remains latched
        engine.SetGovernorTargetRpm(2400.0f);
        Assert.Equal(2400.0f, engine.GovernorTargetRpm);

        for (ulong t = tripTick + 1; t <= tripTick + 90; t++)
        {
            engine.Tick(t, world);
        }

        Assert.True(engine.TryGetTurbine(turbineId, out MagmaVentPressureWheelUnit coastedUnit));
        Assert.True(coastedUnit.OverspeedTripped, "Overspeed trip must remain latched until ResetOverspeedTrip is called.");
        Assert.True(coastedUnit.RotorRpm < MagmaVentPressureWheelEngine.OverspeedTripRpm,
            $"Expected rotor to coast below overspeed trip threshold, got {coastedUnit.RotorRpm} RPM.");
        Assert.Equal(0.0f, coastedUnit.GovernorValve01);
        Assert.Equal(0.0f, coastedUnit.PowerOutputKw);

        // Reset trip -> valve reopens and power generation resumes
        Assert.False(engine.ResetOverspeedTrip(99999u));
        Assert.True(engine.ResetOverspeedTrip(turbineId));
        Assert.True(engine.TryGetTurbine(turbineId, out MagmaVentPressureWheelUnit resetUnit));
        Assert.False(resetUnit.OverspeedTripped);
        Assert.True(resetUnit.GovernorValve01 > 0.0f);

        for (ulong t = tripTick + 91; t <= tripTick + 150; t++)
        {
            engine.Tick(t, world);
        }

        Assert.True(engine.TryGetTurbine(turbineId, out MagmaVentPressureWheelUnit recoveredUnit));
        Assert.True(recoveredUnit.PowerOutputKw > 0.0f,
            $"Expected power generation to resume after ResetOverspeedTrip, got {recoveredUnit.PowerOutputKw} kW.");
    }

    [Fact]
    public void SteadyState1000Ticks_WithVoxelWorld_ZeroHeapAllocationAndZeroNaNs()
    {
        var engine = new MagmaVentPressureWheelEngine();
        var world = new VoxelWorld();

        Vector3 hotPos = new(20.5f, 72.5f, 20.5f);
        Vector3 coldPos = new(84.5f, 72.5f, 84.5f);
        PopulateMagmaWaterStrata(world, hotPos);
        PopulateColdDryRockStrata(world, coldPos);

        uint hotId = engine.RegisterTurbine(hotPos);
        uint coldId = engine.RegisterTurbine(coldPos);
        engine.SetGovernorTargetRpm(2800.0f);

        Span<MagmaVentPressureWheelUnit> copyBuffer = stackalloc MagmaVentPressureWheelUnit[4];

        // Warm-up ticks so all chunk reads and JIT paths stabilize
        for (ulong t = 1; t <= 60; t++)
        {
            engine.Tick(t, world);
            _ = engine.TryGetTurbine(hotId, out _);
            _ = engine.TryGetTurbine(coldId, out _);
            _ = engine.CopyUnitsTo(copyBuffer);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 61; t <= 1060; t++)
        {
            MagmaVentPressureWheelSnapshotFrame snap = engine.Tick(t, world);

            Assert.True(engine.TryGetTurbine(hotId, out MagmaVentPressureWheelUnit hotUnit));
            Assert.True(engine.TryGetTurbine(coldId, out MagmaVentPressureWheelUnit coldUnit));

            Assert.True(float.IsFinite(snap.TotalPowerOutputKw));
            Assert.True(float.IsFinite(snap.PeakRotorRpm));
            Assert.True(float.IsFinite(snap.MeanCondenserTempK));
            Assert.True(float.IsFinite(snap.PeakSteamPressureKpa));

            Assert.True(float.IsFinite(hotUnit.RotorRpm));
            Assert.True(float.IsFinite(hotUnit.SteamPressureKpa));
            Assert.True(float.IsFinite(hotUnit.EnthalpyDropKjKg));
            Assert.True(float.IsFinite(hotUnit.CondenserTempK));
            Assert.True(float.IsFinite(hotUnit.ShaftTorqueNm));
            Assert.True(float.IsFinite(hotUnit.PowerOutputKw));
            Assert.True(float.IsFinite(hotUnit.GovernorValve01));

            Assert.True(float.IsFinite(coldUnit.RotorRpm));
            Assert.True(float.IsFinite(coldUnit.SteamPressureKpa));
            Assert.True(float.IsFinite(coldUnit.EnthalpyDropKjKg));
            Assert.True(float.IsFinite(coldUnit.PowerOutputKw));
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
