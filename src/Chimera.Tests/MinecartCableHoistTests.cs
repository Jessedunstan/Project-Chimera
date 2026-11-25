using System;
using System.Numerics;
using Chimera.Core.Macro.Minecarts;
using Xunit;

namespace Chimera.Tests;

public class MinecartCableHoistTests
{
    private static CableHoistDescriptor CreateTestDescriptor(CableMaterialKind material = CableMaterialKind.BraidedSteelWire)
    {
        return new CableHoistDescriptor
        {
            HoistId = 1,
            HeadframeSheavePos = new Vector3(480.0f, 65.0f, -360.0f),
            DrumRadiusMeters = 0.5f,
            MaxCableLengthMeters = 60.0f,
            CounterweightMassKg = 250.0f,
            CableMaterial = material,
            CrossSectionDiameterMm = 20,
            GearRatio = 12
        };
    }

    [Fact]
    public void CableHoist_LiftingCart_GeneratesValidTensileLoadAndStretch()
    {
        var desc = CreateTestDescriptor();
        var state = new CableHoistRuntimeState
        {
            HoistId = 1,
            ActiveCableLengthMeters = 30.0f,
            CurrentSpeedMps = 0.0f,
            MotorDriveTorqueNm = 4500.0f, // Positive lifting torque
            MechanicalBrakeTorqueNm = 0.0f,
            BrakeState = HoistBrakeState.Disengaged,
            SafetyDogsArmed = 1
        };

        float cartMass = 600.0f; // 600 kg cart with ore
        float incline = MathF.PI * 0.5f; // Pure vertical shaft (90 deg)
        float dt = 1.0f / 60.0f;

        MinecartCableHoistPhysicsEngine.StepHoistSimulation(
            in desc,
            ref state,
            cartMass,
            incline,
            dt,
            out var telemetry);

        Assert.Equal(0, telemetry.CableSnapped);
        Assert.True(telemetry.InstantaneousTensionN > 3000.0f, "Lifting tension must support net mass");
        Assert.True(telemetry.ElasticElongationMm > 0.0f, "Cable must exhibit elastic stretch");
        Assert.True(telemetry.TensionToYieldRatio < 0.8f, "Steel wire must be well below yield stress");
    }

    [Fact]
    public void CableHoist_SnappedCable_TriggersEmergencySafetyDogs()
    {
        var desc = CreateTestDescriptor();
        var state = new CableHoistRuntimeState
        {
            HoistId = 1,
            ActiveCableLengthMeters = 30.0f,
            CurrentSpeedMps = 12.0f, // High-speed runaway drop
            IsCableSnapped = 1,      // Cable already snapped
            SafetyDogsArmed = 1,
            BrakeState = HoistBrakeState.Disengaged
        };

        float cartMass = 500.0f;
        float incline = MathF.PI * 0.5f;
        float dt = 1.0f / 60.0f;

        MinecartCableHoistPhysicsEngine.StepHoistSimulation(
            in desc,
            ref state,
            cartMass,
            incline,
            dt,
            out var telemetry);

        Assert.Equal(1, telemetry.CableSnapped);
        Assert.Equal(1, telemetry.SafetyDogsTriggered);
        Assert.Equal(HoistBrakeState.EmergencySafetyDogsEngaged, state.BrakeState);
        Assert.True(telemetry.EffectiveCartAccelerationMps2 < 0.0f, "Safety dogs must exert strong braking deceleration");
    }

    [Fact]
    public void CableHoist_SteadyStateZeroAllocation()
    {
        var desc = CreateTestDescriptor();
        var state = new CableHoistRuntimeState
        {
            HoistId = 1,
            ActiveCableLengthMeters = 25.0f,
            MotorDriveTorqueNm = 3000.0f,
            SafetyDogsArmed = 1
        };

        // JIT warm-up
        for (int i = 0; i < 20; i++)
        {
            MinecartCableHoistPhysicsEngine.StepHoistSimulation(
                in desc,
                ref state,
                500.0f,
                1.57f,
                0.016f,
                out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            MinecartCableHoistPhysicsEngine.StepHoistSimulation(
                in desc,
                ref state,
                500.0f,
                1.57f,
                0.016f,
                out _);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long deltaAlloc = afterAlloc - beforeAlloc;

        Assert.Equal(0L, deltaAlloc);
    }
}
