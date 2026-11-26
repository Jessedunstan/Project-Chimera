// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Mechanisms
// File: OvershotWaterwheelKineticsEngine.cs
// Purpose: Dwarf Fortress 0-7 Overshot Timber Waterwheel, Bucket Gravity Torque &
//          Transverse Axle Line Mechanical Power Transmission.
//          Couples flume fluid momentum (Torricelli / Manning flux) into rotational torque
//          (tau = tau_gravity + tau_impulse - tau_friction) and powers the colony mechanical grid
//          with 0-byte steady-state GC allocation across 60Hz discrete ticks (Laws I, IV, V, VIII & IX).
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Mechanisms;

/// <summary>
/// Blittable unmanaged state tracking a physical overshot timber waterwheel mechanism.
/// Pack = 4, 68 bytes exact.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct OvershotWaterwheelState
{
    /// <summary>Discrete voxel world anchor position of the wheel axle center.</summary>
    public Vector3 Position;                   // 12 bytes

    /// <summary>Outer radius of the waterwheel in meters (nominal 1.5m, 3-block diameter).</summary>
    public float WheelRadiusMeters;            // 4 bytes

    /// <summary>Face width of the waterwheel in meters (nominal 0.8m).</summary>
    public float WheelWidthMeters;             // 4 bytes

    /// <summary>Rotational mass moment of inertia I = 0.5 * M * R^2 in kg*m^2.</summary>
    public float WheelInertiaKgM2;             // 4 bytes

    /// <summary>Current angular velocity omega in radians per second (rad/s).</summary>
    public float AngularVelocityRadS;          // 4 bytes

    /// <summary>Current rotational angle theta in radians [0 to 2*PI].</summary>
    public float RotationalAngleRad;           // 4 bytes

    /// <summary>Total hydrodynamic driving torque (gravity + momentum impulse) in N*m.</summary>
    public float HydrodynamicTorqueNm;         // 4 bytes

    /// <summary>Total resisting bearing and fluid drag friction torque in N*m.</summary>
    public float FrictionTorqueNm;             // 4 bytes

    /// <summary>Net rotational torque accelerating/decelerating the wheel shaft in N*m.</summary>
    public float NetTorqueNm;                  // 4 bytes

    /// <summary>Instantaneous mechanical power output in Watts (P = tau * omega).</summary>
    public float MechanicalPowerWatts;         // 4 bytes

    /// <summary>Incoming fluid volumetric flow rate from flume chute in m^3/s.</summary>
    public float WaterInflowRateM3S;           // 4 bytes

    /// <summary>Incoming fluid jet velocity hitting the top bucket paddles in m/s.</summary>
    public float WaterImpactVelocityMps;       // 4 bytes

    /// <summary>Dwarf Fortress mechanical power generation units [0 to 100 DF Units].</summary>
    public int DfMechanicalPowerUnits;         // 4 bytes

    /// <summary>Number of perimeter bucket paddles (nominal 8 or 12 buckets).</summary>
    public byte BucketCount;                   // 1 byte

    /// <summary>Flag indicating whether wheel is currently spinning and operational (1 = active, 0 = stalled).</summary>
    public byte IsOperational;                 // 1 byte

    /// <summary>Explicit alignment padding bytes.</summary>
    public byte _pad0;                         // 1 byte
    public byte _pad1;                         // 1 byte
}

/// <summary>
/// Pure C# Overshot Timber Waterwheel Kinetics & Mechanical Power Transmission Engine.
/// Computes gravity bucket filling, jet momentum transfer, bearing friction,
/// and shaft power injection into DfMechanicalPowerGrid with 0-byte steady-state GC allocation.
/// </summary>
public static class OvershotWaterwheelKineticsEngine
{
    public const float Gravity = 9.80665f;
    public const float WaterDensityKgM3 = 1000.0f;
    public const float StaticBearingFrictionTorqueNm = 28.0f;
    public const float ViscousBearingFrictionCoeff = 8.5f;
    public const float AerodynamicDragCoeff = 1.8f;
    public const float MaxMechanicalPowerWatts = 350.0f;
    public const float RadPerSecToRpm = 9.5492966f; // 60 / (2 * PI)

    /// <summary>
    /// Creates a default overshot waterwheel initialized at the given axle coordinates.
    /// </summary>
    public static OvershotWaterwheelState CreateDefault(Vector3 axlePosition)
    {
        float radius = 1.5f;
        float width = 0.8f;
        float wheelMassKg = 120.0f; // Oak rim, spokes and bronze hubs
        float inertia = 0.5f * wheelMassKg * (radius * radius);

        return new OvershotWaterwheelState
        {
            Position = axlePosition,
            WheelRadiusMeters = radius,
            WheelWidthMeters = width,
            WheelInertiaKgM2 = inertia,
            AngularVelocityRadS = 0.0f,
            RotationalAngleRad = 0.0f,
            HydrodynamicTorqueNm = 0.0f,
            FrictionTorqueNm = 0.0f,
            NetTorqueNm = 0.0f,
            MechanicalPowerWatts = 0.0f,
            WaterInflowRateM3S = 0.0f,
            WaterImpactVelocityMps = 0.0f,
            DfMechanicalPowerUnits = 0,
            BucketCount = 8,
            IsOperational = 0,
            _pad0 = 0,
            _pad1 = 0
        };
    }

    /// <summary>
    /// Computes gravitational bucket fill torque generated by water weight on the descending rim:
    /// tau_gravity = M_water * g * r_lever_arm.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateBucketGravityTorque(float inflowRateM3S, float wheelRadiusMeters, float angularVelocityRadS)
    {
        if (inflowRateM3S <= 0.0001f || wheelRadiusMeters <= 0.01f)
            return 0.0f;

        float massFlowRateKgS = inflowRateM3S * WaterDensityKgM3;
        // Retention time in descending quadrant [0 to PI/2]
        float effectiveOmega = MathF.Max(0.6f, angularVelocityRadS);
        float retentionTimeSec = Math.Clamp(1.2f / effectiveOmega, 0.25f, 1.5f);
        float trappedWaterMassKg = massFlowRateKgS * retentionTimeSec;

        // Effective lever arm for overshot descending quadrant is ~0.65 * R
        float leverArmMeters = wheelRadiusMeters * 0.65f;
        return trappedWaterMassKg * Gravity * leverArmMeters;
    }

    /// <summary>
    /// Computes hydrodynamic jet impulse torque from flume discharge impacting the paddles:
    /// F_impulse = rho * Q * (v_jet - R*omega), tau_impulse = F_impulse * R.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateJetImpulseTorque(
        float inflowRateM3S,
        float impactVelocityMps,
        float wheelRadiusMeters,
        float angularVelocityRadS)
    {
        if (inflowRateM3S <= 0.0001f || impactVelocityMps <= 0.01f || wheelRadiusMeters <= 0.01f)
            return 0.0f;

        float rimVelocityMps = angularVelocityRadS * wheelRadiusMeters;
        float relativeVelocity = MathF.Max(0.0f, impactVelocityMps - rimVelocityMps);

        float massFlowRateKgS = inflowRateM3S * WaterDensityKgM3;
        float impulseForceN = massFlowRateKgS * relativeVelocity * 0.85f; // 85% momentum capture on curved oak blades

        return impulseForceN * wheelRadiusMeters;
    }

    /// <summary>
    /// Computes bearing friction and rotational drag resisting wheel movement:
    /// tau_friction = tau_static + b * omega + c * omega^2.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateFrictionTorque(float angularVelocityRadS)
    {
        if (angularVelocityRadS <= 0.001f)
            return StaticBearingFrictionTorqueNm;

        float viscousTorque = ViscousBearingFrictionCoeff * angularVelocityRadS;
        float dragTorque = AerodynamicDragCoeff * (angularVelocityRadS * angularVelocityRadS);

        return StaticBearingFrictionTorqueNm + viscousTorque + dragTorque;
    }

    /// <summary>
    /// Steps waterwheel kinetics across a single 60Hz discrete tick.
    /// Evaluates driving torques, resisting friction, rotational ODEs, and DF power units.
    /// Follows Law I (0-byte steady-state GC alloc) and Law V (deterministic physics derivations).
    /// </summary>
    public static void StepWaterwheelKinetics(
        ref OvershotWaterwheelState wheel,
        float inflowRateM3S,
        float impactVelocityMps,
        float loadTorqueNm = 0.0f,
        float dtSeconds = 1.0f / 60.0f)
    {
        wheel.WaterInflowRateM3S = MathF.Max(0.0f, inflowRateM3S);
        wheel.WaterImpactVelocityMps = MathF.Max(0.0f, impactVelocityMps);

        // 1. Hydrodynamic Driving Torques
        float tauGravity = CalculateBucketGravityTorque(wheel.WaterInflowRateM3S, wheel.WheelRadiusMeters, wheel.AngularVelocityRadS);
        float tauImpulse = CalculateJetImpulseTorque(wheel.WaterInflowRateM3S, wheel.WaterImpactVelocityMps, wheel.WheelRadiusMeters, wheel.AngularVelocityRadS);
        wheel.HydrodynamicTorqueNm = tauGravity + tauImpulse;

        // 2. Resisting Friction & External Load Torques
        wheel.FrictionTorqueNm = CalculateFrictionTorque(wheel.AngularVelocityRadS);
        float totalResistingTorque = wheel.FrictionTorqueNm + MathF.Max(0.0f, loadTorqueNm);

        // 3. Net Torque & Rotational Acceleration (Newton's 2nd Law for Rotation)
        wheel.NetTorqueNm = wheel.HydrodynamicTorqueNm - totalResistingTorque;

        // Static friction breakout threshold
        if (wheel.AngularVelocityRadS <= 0.001f && wheel.HydrodynamicTorqueNm <= StaticBearingFrictionTorqueNm)
        {
            wheel.NetTorqueNm = 0.0f;
            wheel.AngularVelocityRadS = 0.0f;
            wheel.MechanicalPowerWatts = 0.0f;
            wheel.DfMechanicalPowerUnits = 0;
            wheel.IsOperational = 0;
            return;
        }

        float angularAcceleration = wheel.NetTorqueNm / MathF.Max(1.0f, wheel.WheelInertiaKgM2);
        wheel.AngularVelocityRadS = MathF.Max(0.0f, wheel.AngularVelocityRadS + angularAcceleration * dtSeconds);

        if (wheel.AngularVelocityRadS <= 0.05f && wheel.HydrodynamicTorqueNm <= StaticBearingFrictionTorqueNm)
        {
            wheel.AngularVelocityRadS = 0.0f;
            wheel.NetTorqueNm = 0.0f;
            wheel.MechanicalPowerWatts = 0.0f;
            wheel.DfMechanicalPowerUnits = 0;
            wheel.IsOperational = 0;
            return;
        }

        // Cap runaway speed under extreme torrents (governed by terminal flume speed)
        float maxTheoreticalOmega = (wheel.WaterImpactVelocityMps > 0.1f ? wheel.WaterImpactVelocityMps : 4.5f) / wheel.WheelRadiusMeters;
        wheel.AngularVelocityRadS = MathF.Min(maxTheoreticalOmega * 1.05f, wheel.AngularVelocityRadS);

        // Advance wheel rotation angle
        wheel.RotationalAngleRad = (wheel.RotationalAngleRad + wheel.AngularVelocityRadS * dtSeconds) % (2.0f * MathF.PI);

        // 4. Power Output Calculation
        wheel.MechanicalPowerWatts = MathF.Max(0.0f, wheel.HydrodynamicTorqueNm * wheel.AngularVelocityRadS);

        // Dwarf Fortress Power Grid Translation:
        // Nominal 100 DF power units at full rated mechanical power (~300W+)
        wheel.DfMechanicalPowerUnits = Math.Clamp((int)MathF.Round((wheel.MechanicalPowerWatts / MaxMechanicalPowerWatts) * 100.0f), 0, 100);
        wheel.IsOperational = (byte)(wheel.AngularVelocityRadS > 0.15f && wheel.DfMechanicalPowerUnits >= 10 ? 1 : 0);
    }
}
