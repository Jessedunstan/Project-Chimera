using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Physics.Hydrology;

/// <summary>
/// Pure C# Core CD-8 / CD-10 vehicle physics:
/// 1. Brass Bathysphere (riveted bronze &amp; iron pressure-bell with ballast cisterns; ballast flood/purge + hydrostatic hull crush P = P0 + rho * g * h).
/// 2. Shuttered Altitude-Locked Magnetic Sky-Stone Airship (lift + wind sail thrust).
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct BrassBathysphereState
{
    public float DepthMeters;
    public float BallastFill01;   // 0 = buoyant surface, 1 = dive
    public float HullYieldKpa;
    public float InternalPressureKpa;
    public bool IsHullCrushed;

    public void Step(float dt, float targetBallast01, float waterDensityKgM3 = 1025.0f)
    {
        float safeDt = Math.Clamp(dt, 0.001f, 0.05f);
        BallastFill01 = Math.Clamp(BallastFill01 + (Math.Clamp(targetBallast01, 0.0f, 1.0f) - BallastFill01) * 1.8f * safeDt, 0.0f, 1.0f);
        float verticalVel = (BallastFill01 - 0.35f) * 8.0f;
        DepthMeters = Math.Clamp(DepthMeters + verticalVel * safeDt, 0.0f, 400.0f);

        float externalKpa = 101.325f + (waterDensityKgM3 * 9.81f * DepthMeters) / 1000.0f;
        float diffKpa = MathF.Max(0.0f, externalKpa - InternalPressureKpa);
        if (diffKpa > HullYieldKpa)
        {
            IsHullCrushed = true;
        }
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct SkyStoneAirshipState
{
    public float AltitudeMeters;
    public float SkyStoneShutter01; // 0 = closed (descend), 1 = open (climb to lock altitude)
    public float TargetLockAltitudeM;
    public float ForwardSpeedMs;

    public void Step(float dt, float shutter01, float sailTrim01, float windSpeedMs)
    {
        float safeDt = Math.Clamp(dt, 0.001f, 0.05f);
        SkyStoneShutter01 = Math.Clamp(shutter01, 0.0f, 1.0f);
        float desiredAlt = SkyStoneShutter01 * TargetLockAltitudeM;
        AltitudeMeters = Math.Clamp(AltitudeMeters + (desiredAlt - AltitudeMeters) * 0.9f * safeDt, 0.0f, TargetLockAltitudeM + 20.0f);
        ForwardSpeedMs = Math.Clamp(windSpeedMs * Math.Clamp(sailTrim01, 0.0f, 1.0f) * 0.85f, 0.0f, 28.0f);
    }
}
