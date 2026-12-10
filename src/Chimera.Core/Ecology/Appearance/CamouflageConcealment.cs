using System;
using System.Numerics;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Ecology.Appearance;

/// <summary>Camouflage concealment parameters from the slider bank.</summary>
public readonly struct CamouflageConcealmentSettings
{
    /// <summary>The stealth factor (0 to 1) at and above which an observer does not see the creature.</summary>
    public float ConcealThreshold { get; }

    /// <summary>The horizontal speed (m/s) below which the creature counts as still.</summary>
    public float StillSpeedMs { get; }

    public CamouflageConcealmentSettings(float concealThreshold, float stillSpeedMs)
    {
        ConcealThreshold = concealThreshold;
        StillSpeedMs = stillSpeedMs;
    }

    public static CamouflageConcealmentSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new CamouflageConcealmentSettings(
            bank.GetSliderValue(SliderId.EcologyCamouflageConcealThreshold),
            bank.GetSliderValue(SliderId.EcologyCamouflageStillSpeed));
    }
}

/// <summary>
/// Decides if an observer can see a camouflaged creature.
/// A creature is concealed when its stealth factor is at or above the threshold, it stands on the ground, and it does
/// not move. A creature that falls, jumps or swims is not grounded, so it is never concealed.
/// </summary>
public static class CamouflageConcealment
{
    /// <summary>Returns true when the creature is concealed (an observer does not see it).</summary>
    public static bool IsConcealed(float stealthFactor01, Vector3 velocity, bool grounded, in CamouflageConcealmentSettings settings)
    {
        if (!grounded) return false;
        float horizontalSpeedSq = (velocity.X * velocity.X) + (velocity.Z * velocity.Z); // a grounded body has no real vertical speed
        bool still = horizontalSpeedSq <= settings.StillSpeedMs * settings.StillSpeedMs;
        return still && stealthFactor01 >= settings.ConcealThreshold;
    }
}
