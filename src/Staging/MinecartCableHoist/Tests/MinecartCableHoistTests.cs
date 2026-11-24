using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace Chimera.Staging.MinecartCableHoist.Tests;

public class MinecartCableHoistTests
{
    [Fact]
    public void StructLayout_IsUnmanagedBlittable_WithExactExpectedPacking()
    {
        Assert.Equal(32, Marshal.SizeOf<CableHoistDescriptor>());
        Assert.Equal(44, Marshal.SizeOf<CableHoistRuntimeState>());
        Assert.Equal(20, Marshal.SizeOf<CableHoistTickTelemetry>());
    }

    [Fact]
    public void StaticSuspension_CalculatesExactEquilibriumTension()
    {
        var desc = new CableHoistDescriptor
        {
            HoistId = 1,
            HeadframeSheavePos = new Vector3(0, 64, 0),
            DrumRadiusMeters = 0.5f,
            MaxCableLengthMeters = 120.0f,
            CounterweightMassKg = 500.0f,
            CableMaterial = CableMaterialKind.BraidedSteelWire,
            CrossSectionDiameterMm = 20,
            GearRatio = 10
        };

        var state = new CableHoistRuntimeState
        {
            HoistId = 1,
            AttachedCartId = 42,
            ActiveCableLengthMeters = 50.0f,
            CurrentSpeedMps = 0.0f,
            MotorDriveTorqueNm = 4905.0f, // Exact torque to balance 1000kg at r = 0.5m: 9810N * 0.5m = 4905 Nm
            MechanicalBrakeTorqueNm = 0.0f,
            BrakeState = HoistBrakeState.Disengaged,
            IsCableSnapped = 0,
            SafetyDogsArmed = 1
        };

        float cartTotalMass = 1500.0f; // Cart + 1350kg granite ore

        MinecartCableHoistPhysicsEngine.StepHoistSimulation(
            in desc,
            ref state,
            totalCartMassKg: cartTotalMass,
            trackInclineAngleRad: MathF.PI * 0.5f, // 90 degree vertical shaft
            dtSeconds: 1.0f / 60.0f,
            out var telemetry);

        Assert.Equal(0, telemetry.CableSnapped);
        // Net mass = 1500 - 500 = 1000kg (+ small cable mass ~6kg). Tension ~ 1000 * 9.81 + 120 = ~9,930 N
        Assert.InRange(telemetry.InstantaneousTensionN, 9800.0f, 10200.0f);
        Assert.True(telemetry.TensionToYieldRatio < 0.15f); // Steel wire has huge safety factor (~10x)
        Assert.InRange(telemetry.ElasticElongationMm, 5.0f, 15.0f); // ~8mm elastic stretch over 50m
    }

    [Fact]
    public void OverloadTension_TriggersCableSnapEvent()
    {
        // Weak hemp rope hoisting 3,500kg ore cart in deep vertical shaft
        var desc = new CableHoistDescriptor
        {
            HoistId = 2,
            HeadframeSheavePos = new Vector3(0, 64, 0),
            DrumRadiusMeters = 0.4f,
            MaxCableLengthMeters = 100.0f,
            CounterweightMassKg = 0.0f,
            CableMaterial = CableMaterialKind.WovenHempRope,
            CrossSectionDiameterMm = 16, // Yield force ~18 kN
            GearRatio = 8
        };

        var state = new CableHoistRuntimeState
        {
            HoistId = 2,
            AttachedCartId = 99,
            ActiveCableLengthMeters = 40.0f,
            CurrentSpeedMps = 0.0f,
            MotorDriveTorqueNm = 15000.0f, // High hoisting pull
            BrakeState = HoistBrakeState.Disengaged,
            IsCableSnapped = 0,
            SafetyDogsArmed = 1
        };

        // 3500kg load produces ~34 kN tension, well exceeding 18 kN hemp yield limit
        MinecartCableHoistPhysicsEngine.StepHoistSimulation(
            in desc,
            ref state,
            totalCartMassKg: 3500.0f,
            trackInclineAngleRad: MathF.PI * 0.5f,
            dtSeconds: 1.0f / 60.0f,
            out var telemetry);

        Assert.Equal(1, telemetry.CableSnapped);
        Assert.Equal(1, state.IsCableSnapped);
        Assert.Equal(0.0f, state.CableTensionNewtons); // Tension drops to zero instantly upon snap
    }

    [Fact]
    public void EmergencySafetyDogs_ArrestRunawayDescent()
    {
        var desc = new CableHoistDescriptor
        {
            HoistId = 3,
            DrumRadiusMeters = 0.5f,
            MaxCableLengthMeters = 100.0f,
            CounterweightMassKg = 0.0f,
            CableMaterial = CableMaterialKind.BraidedSteelWire,
            CrossSectionDiameterMm = 20
        };

        // Pre-snapped cable with cart plunging downward at 12 m/s
        var state = new CableHoistRuntimeState
        {
            HoistId = 3,
            ActiveCableLengthMeters = 30.0f,
            CurrentSpeedMps = 12.0f, // 12 m/s runaway plunge
            IsCableSnapped = 1,
            SafetyDogsArmed = 1,
            BrakeState = HoistBrakeState.Disengaged
        };

        // Simulate 60 ticks (1.0 second) of safety dog arrest
        for (int i = 0; i < 60; i++)
        {
            MinecartCableHoistPhysicsEngine.StepHoistSimulation(
                in desc,
                ref state,
                totalCartMassKg: 1000.0f,
                trackInclineAngleRad: MathF.PI * 0.5f,
                dtSeconds: 1.0f / 60.0f,
                out var telemetry);

            if (state.CurrentSpeedMps == 0.0f)
                break;
        }

        // Safety dogs must have deployed and arrested the runaway descent
        Assert.Equal(HoistBrakeState.EmergencySafetyDogsEngaged, state.BrakeState);
        Assert.Equal(0.0f, state.CurrentSpeedMps);
    }

    [Fact]
    public void ZeroGcAlloc_Across1000TickHoistPhysics()
    {
        var desc = new CableHoistDescriptor
        {
            HoistId = 4,
            DrumRadiusMeters = 0.5f,
            MaxCableLengthMeters = 150.0f,
            CounterweightMassKg = 600.0f,
            CableMaterial = CableMaterialKind.BraidedSteelWire,
            CrossSectionDiameterMm = 22
        };

        var state = new CableHoistRuntimeState
        {
            HoistId = 4,
            ActiveCableLengthMeters = 80.0f,
            CurrentSpeedMps = -1.5f, // Hoisting upward at 1.5 m/s
            MotorDriveTorqueNm = 4200.0f,
            SafetyDogsArmed = 1
        };

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            MinecartCableHoistPhysicsEngine.StepHoistSimulation(
                in desc,
                ref state,
                totalCartMassKg: 1200.0f,
                trackInclineAngleRad: MathF.PI * 0.5f,
                dtSeconds: 1.0f / 60.0f,
                out _);
        }

        long startAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            MinecartCableHoistPhysicsEngine.StepHoistSimulation(
                in desc,
                ref state,
                totalCartMassKg: 1200.0f,
                trackInclineAngleRad: MathF.PI * 0.5f,
                dtSeconds: 1.0f / 60.0f,
                out _);
        }

        long delta = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
        Assert.Equal(0, delta);
    }
}
