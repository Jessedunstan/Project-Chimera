using System;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Macro.Minecarts;

/// <summary>
/// Continuous Physical Dynamics Engine for Minecart Cable Hoists & Winch Headframes.
/// Models dynamic cable tension, elastic elongation (Hooke's law in continuum),
/// yield tensile snapping, runaway gravity acceleration, and emergency arresting safety dogs.
/// 60Hz discrete tick determinism, 0-byte steady-state GC allocation.
/// Promoted from Staging to Core for Scenario 33 / Vertical Karst Chasm Navigation.
/// </summary>
public static class MinecartCableHoistPhysicsEngine
{
    public const float Gravity = 9.81f; // m/s^2
    public const float SafetyDogBrakingForceN = 18000.0f; // Serrated steel pawl friction on guide timber
    public const float GuideFrictionN = 120.0f; // Normal guide rail rolling/slide resistance

    /// <summary>
    /// Returns the physical elastic modulus, yield strength, and density for a cable material.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void GetMaterialProperties(
        CableMaterialKind material,
        out float youngsModulusPa,
        out float yieldStrengthPa,
        out float densityKgM3)
    {
        switch (material)
        {
            case CableMaterialKind.WovenHempRope:
                youngsModulusPa = 25.0e9f;     // 25 GPa
                yieldStrengthPa = 90.0e6f;     // 90 MPa
                densityKgM3 = 1450.0f;
                break;

            case CableMaterialKind.AdamantineFilament:
                youngsModulusPa = 800.0e9f;    // 800 GPa
                yieldStrengthPa = 4500.0e6f;   // 4,500 MPa
                densityKgM3 = 1800.0f;
                break;

            case CableMaterialKind.BraidedSteelWire:
            default:
                youngsModulusPa = 200.0e9f;    // 200 GPa
                yieldStrengthPa = 1250.0e6f;   // 1,250 MPa
                densityKgM3 = 7850.0f;
                break;
        }
    }

    /// <summary>
    /// Steps the cable hoist physics across a discrete 60Hz micro-tick.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StepHoistSimulation(
        in CableHoistDescriptor descriptor,
        ref CableHoistRuntimeState state,
        float totalCartMassKg,
        float trackInclineAngleRad,
        float dtSeconds,
        out CableHoistTickTelemetry telemetry)
    {
        telemetry = default;

        GetMaterialProperties(
            descriptor.CableMaterial,
            out float youngsModulus,
            out float yieldStrength,
            out float density);

        // Cable cross-sectional area
        float radiusM = (descriptor.CrossSectionDiameterMm * 0.001f) * 0.5f;
        float areaSqM = MathF.PI * radiusM * radiusM;
        float maxYieldTensionN = yieldStrength * areaSqM;

        float sinTheta = MathF.Sin(Math.Clamp(trackInclineAngleRad, 0.05f, MathF.PI * 0.5f));
        float cosTheta = MathF.Cos(trackInclineAngleRad);

        // Effective gravity along track / shaft incline
        float gIncline = Gravity * sinTheta;

        // Cable mass suspended
        float cableMass = areaSqM * state.ActiveCableLengthMeters * density;
        float netSuspendedMass = Math.Max(50.0f, totalCartMassKg + (cableMass * 0.5f) - descriptor.CounterweightMassKg);

        if (state.IsCableSnapped != 0)
        {
            // CABLE IS SNAPPED: Tension is zero, runaway kinematics occur
            state.CableTensionNewtons = 0.0f;
            state.CableElasticStretchMeters = 0.0f;

            // Freefall / runaway acceleration: a = g*sin(theta) - mu*g*cos(theta)
            float rollingFrictionCoeff = 0.002f;
            float runawayAccel = gIncline - (rollingFrictionCoeff * Gravity * cosTheta);

            // Safety dog check: if speed > 8.0 m/s and dogs armed, arrest cart
            if (state.SafetyDogsArmed != 0 && (state.CurrentSpeedMps > 8.0f || state.BrakeState == HoistBrakeState.EmergencySafetyDogsEngaged))
            {
                state.BrakeState = HoistBrakeState.EmergencySafetyDogsEngaged;
                float decel = SafetyDogBrakingForceN / totalCartMassKg;
                state.CurrentSpeedMps = Math.Max(0.0f, state.CurrentSpeedMps - decel * dtSeconds);
                telemetry.SafetyDogsTriggered = 1;
                telemetry.EffectiveCartAccelerationMps2 = -decel;
            }
            else
            {
                state.CurrentSpeedMps += runawayAccel * dtSeconds;
                telemetry.SafetyDogsTriggered = 0;
                telemetry.EffectiveCartAccelerationMps2 = runawayAccel;
            }

            state.ActiveCableLengthMeters = Math.Min(descriptor.MaxCableLengthMeters, state.ActiveCableLengthMeters + state.CurrentSpeedMps * dtSeconds);

            telemetry.CableSnapped = 1;
            telemetry.InstantaneousTensionN = 0.0f;
            telemetry.TensionToYieldRatio = 0.0f;
            telemetry.ElasticElongationMm = 0.0f;
            return;
        }

        // CABLE INTACT: Calculate applied winch torque and target acceleration
        float drumRadius = Math.Max(0.2f, descriptor.DrumRadiusMeters);
        float netWinchTorque = state.MotorDriveTorqueNm - state.MechanicalBrakeTorqueNm;
        float winchLinearForce = netWinchTorque / drumRadius;

        // Net acceleration: F_winch - NetSuspendedMass * gIncline
        float netForce = winchLinearForce - (netSuspendedMass * gIncline);
        float cartAccel = netForce / netSuspendedMass;

        // Dynamic tension: T = NetSuspendedMass * (gIncline + cartAccel)) + GuideFriction
        float dynamicTension = (netSuspendedMass * (gIncline + cartAccel)) + GuideFrictionN;

        if (dynamicTension < 0.0f)
        {
            dynamicTension = 0.0f;
            state.IsSlackDetected = 1;
        }
        else
        {
            state.IsSlackDetected = 0;
        }

        // Elastic Elongation: Delta L = (T * L) / (A * E)
        float elasticStretchM = (dynamicTension * state.ActiveCableLengthMeters) / Math.Max(1.0f, areaSqM * youngsModulus);

        // Yield Tension Check
        float tensionRatio = dynamicTension / Math.Max(1.0f, maxYieldTensionN);
        if (tensionRatio >= 1.0f)
        {
            // TENSION EXCEEDED YIELD STRENGTH: SNAP EVENT!
            state.IsCableSnapped = 1;
            telemetry.CableSnapped = 1;
            telemetry.InstantaneousTensionN = dynamicTension;
            telemetry.TensionToYieldRatio = tensionRatio;
            return;
        }

        // Update kinematic state
        state.CurrentSpeedMps += cartAccel * dtSeconds;
        state.ActiveCableLengthMeters = Math.Clamp(
            state.ActiveCableLengthMeters + state.CurrentSpeedMps * dtSeconds,
            0.0f,
            descriptor.MaxCableLengthMeters);

        state.CableTensionNewtons = dynamicTension;
        state.CableElasticStretchMeters = elasticStretchM;
        if (dynamicTension > state.PeakTensionNewtons)
        {
            state.PeakTensionNewtons = dynamicTension;
        }

        telemetry.InstantaneousTensionN = dynamicTension;
        telemetry.TensionToYieldRatio = tensionRatio;
        telemetry.ElasticElongationMm = elasticStretchM * 1000.0f;
        telemetry.EffectiveCartAccelerationMps2 = cartAccel;
        telemetry.CableSnapped = 0;
        telemetry.SafetyDogsTriggered = 0;
    }
}
