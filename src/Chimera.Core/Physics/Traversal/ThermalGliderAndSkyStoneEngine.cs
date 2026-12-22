using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Core.Physics.Traversal;

/// <summary>
/// Unmanaged state for Thermal Gliding &amp; Shuttered Magnetic Sky-Stone Lift Harnesses (CD-2).
/// Zero sci-fi jetpacks: lift comes from aerodynamic wing glide + thermal updrafts +
/// shuttered diamagnetic Sky-Stone ballast coupled to <see cref="MalachorMagneticBuoyancyEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ThermalGliderHarnessState
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 ForwardDirection;
    public float BodyMassKg;
    public float SkyStoneBallastKg;
    public float ShutterOpen01;
    public float WingAreaM2;
    public byte IsGliderDeployed;
    public byte HasSkyStoneHarnessUnlocked;
}

public static class ThermalGliderAndSkyStoneEngine
{
    public const float AirDensityKgM3 = 1.225f;

    /// <summary>
    /// Steps 60Hz deterministic aerodynamic gliding + thermal updrafts + shuttered Sky-Stone lift.
    /// Zero heap allocations.
    /// </summary>
    public static void StepGliderTick(
        ref ThermalGliderHarnessState state,
        Vector3 windAndThermalVelocity,
        float dt)
    {
        float safeDt = Math.Clamp(dt, 1e-4f, 0.05f);
        float totalMass = MathF.Max(20.0f, state.BodyMassKg + state.SkyStoneBallastKg);

        // 1. Gravity
        Vector3 netForce = new(0.0f, -totalMass * MalachorMagneticBuoyancyEngine.GravityMs2, 0.0f);

        // 2. Shuttered Altitude-Locked Magnetic Sky-Stone Lift (F_y = m_skystone * alpha * B(y) * shutter)
        if (state.HasSkyStoneHarnessUnlocked != 0 && state.SkyStoneBallastKg > 0.0f)
        {
            float shutter = Math.Clamp(state.ShutterOpen01, 0.0f, 1.0f);
            float effectiveBallast = state.SkyStoneBallastKg * shutter;
            float dryMass = MathF.Max(1.0f, state.BodyMassKg);
            var mag = MalachorMagneticBuoyancyEngine.EvaluateCarriedBuoyancy(
                dryMass,
                effectiveBallast,
                state.Position.Y);
            netForce.Y += mag.UpwardMagneticLiftNewtons;
        }

        // 3. Aerodynamic Wing Lift & Drag + Thermal Updraft Coupling
        if (state.IsGliderDeployed != 0)
        {
            Vector3 relAirVel = state.Velocity - windAndThermalVelocity;
            float airSpeedSq = relAirVel.LengthSquared();
            if (airSpeedSq > 1e-4f)
            {
                float airSpeed = MathF.Sqrt(airSpeedSq);
                Vector3 airDir = relAirVel / airSpeed;

                float wingArea = MathF.Max(1.0f, state.WingAreaM2);
                float horizSpeed = MathF.Sqrt(relAirVel.X * relAirVel.X + relAirVel.Z * relAirVel.Z);

                // Wing lift proportional to horizontal airspeed and wing area, plus vertical updraft drag coupling
                float liftForce = 0.5f * AirDensityKgM3 * horizSpeed * horizSpeed * wingArea * 0.48f;
                netForce.Y += MathF.Min(liftForce, totalMass * 16.0f);

                // Parasitic drag opposes relative air velocity (automatically carries glider up in thermals)
                float dragForce = 0.5f * AirDensityKgM3 * airSpeedSq * wingArea * 0.085f;
                netForce -= airDir * MathF.Min(dragForce, totalMass * 25.0f);
            }
        }

        state.Velocity += (netForce / totalMass) * safeDt;
        state.Position += state.Velocity * safeDt;
    }
}
