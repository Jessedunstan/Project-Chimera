using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Physics;

/// <summary>
/// Unmanaged state tracking physiological submersion hazards (breath, drowning, and magma burns)
/// for a kinematic body stepping through the voxel fluid grid at 60Hz discrete ticks.
/// Zero heap allocations, pure C#.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct FluidSubmersionState
{
    public const float FixedDt = 1f / 60f;
    public const float DefaultMaxBreathSeconds = 15.0f;
    public const float DrowningDamageRatePerSecond = 10.0f;
    public const float MagmaBurnRatePerSecond = 40.0f;
    public const float BreathRecoveryRatePerSecond = 3.0f;
    public const float AtmosphericSeaLevelPressureMPa = 0.101325f;
    public const float SeawaterDensityKgM3 = 1025.0f;
    public const float BarotraumaDamageRatePerSecondPerMPa = 12.0f;

    /// <summary>Remaining breath in seconds before drowning begins.</summary>
    public float BreathRemainingSeconds;

    /// <summary>Maximum breath capacity in seconds.</summary>
    public float MaxBreathSeconds;

    /// <summary>Total accumulated drowning damage in hit points.</summary>
    public float DrowningDamageAccumulator;

    /// <summary>Total accumulated thermal burn damage in hit points.</summary>
    public float BurnDamageAccumulator;

    /// <summary>Continuous duration in seconds that the head has been submerged.</summary>
    public float SubmergedDurationSeconds;

    /// <summary>Vertical depth below ocean sea level in meters (0 at or above sea level).</summary>
    public float DepthBelowSeaLevelMeters;

    /// <summary>Absolute hydrostatic pressure P = P0 + rho * g * h in MPa.</summary>
    public float HydrostaticPressureMPa;

    /// <summary>Active crush tolerance threshold in MPa (SliderId 1146).</summary>
    public float CrushToleranceMPa;

    /// <summary>Accumulated barotrauma crush damage when exceeding HydrostaticCrushTolerance.</summary>
    public float BarotraumaDamageAccumulator;

    /// <summary>Body is touching at least one fluid voxel.</summary>
    public bool IsInFluid;

    /// <summary>Head/eyes are completely submerged below fluid surface.</summary>
    public bool IsSubmerged;

    /// <summary>Fluid touched is molten magma.</summary>
    public bool IsInMagma;

    /// <summary>True when submerged below safe hydrostatic crush depth.</summary>
    public bool IsUnderCrushPressure;

    public readonly bool IsDrowning => IsSubmerged && BreathRemainingSeconds <= 0f;

    public readonly float BreathFraction => MaxBreathSeconds > 0f ? Math.Clamp(BreathRemainingSeconds / MaxBreathSeconds, 0f, 1f) : 0f;

    public static FluidSubmersionState CreateDefault(float maxBreath = DefaultMaxBreathSeconds)
    {
        return new FluidSubmersionState
        {
            BreathRemainingSeconds = maxBreath,
            MaxBreathSeconds = maxBreath,
            DrowningDamageAccumulator = 0f,
            BurnDamageAccumulator = 0f,
            SubmergedDurationSeconds = 0f,
            DepthBelowSeaLevelMeters = 0f,
            HydrostaticPressureMPa = AtmosphericSeaLevelPressureMPa,
            CrushToleranceMPa = 1.2f,
            BarotraumaDamageAccumulator = 0f,
            IsInFluid = false,
            IsSubmerged = false,
            IsInMagma = false,
            IsUnderCrushPressure = false
        };
    }

    public static float ComputeHydrostaticPressureMPa(float depthMeters)
    {
        float d = MathF.Max(0f, depthMeters);
        return AtmosphericSeaLevelPressureMPa + (SeawaterDensityKgM3 * 9.81f * d) * 1e-6f;
    }

    public readonly float CrushRatio => CrushToleranceMPa > 0.01f ? HydrostaticPressureMPa / CrushToleranceMPa : 0f;

    /// <summary>
    /// The breath with carried breathing aids: each extra breath adds one default breath (a plain air bladder is one; a
    /// rune-enchanted bladder is more, see <c>RuneEnchanting.ExtraBreaths</c>). The air left is cut to the new maximum.
    /// </summary>
    public void ApplyBreathingAids(float extraBreaths)
    {
        MaxBreathSeconds = DefaultMaxBreathSeconds * (1f + MathF.Max(0f, extraBreaths));
        BreathRemainingSeconds = MathF.Min(BreathRemainingSeconds, MaxBreathSeconds);
    }

    /// <summary>
    /// Discrete 60Hz simulation step evaluating respiratory and thermal hazards based on kinematic collision flags.
    /// Strictly discrete 60Hz time step (FixedDt = 1/60s).
    /// </summary>
    public void Step(in KinematicBodyState kinematic)
    {
        IsInFluid = kinematic.InFluid;
        IsSubmerged = kinematic.HeadSubmerged;
        IsInMagma = kinematic.InMagma;

        if (IsSubmerged)
        {
            SubmergedDurationSeconds += FixedDt;
            BreathRemainingSeconds = MathF.Max(0f, BreathRemainingSeconds - FixedDt);

            if (BreathRemainingSeconds <= 0f)
            {
                DrowningDamageAccumulator += DrowningDamageRatePerSecond * FixedDt;
            }
        }
        else
        {
            SubmergedDurationSeconds = 0f;
            // Rapid breath recovery when head is in open air (3x real-time)
            BreathRemainingSeconds = MathF.Min(MaxBreathSeconds, BreathRemainingSeconds + BreathRecoveryRatePerSecond * FixedDt);
        }

        if (IsInMagma)
        {
            // Molten magma deals severe continuous thermal damage; head submersion increases damage by 50%
            float rate = IsSubmerged ? MagmaBurnRatePerSecond * 1.5f : MagmaBurnRatePerSecond;
            BurnDamageAccumulator += rate * FixedDt;
        }
    }

    /// <summary>
    /// Discrete 60Hz step evaluating respiratory/thermal hazards plus deep-ocean hydrostatic crush pressure.
    /// </summary>
    public void StepWithDepth(in KinematicBodyState kinematic, float seaLevelY, float crushToleranceMPa = 1.2f)
    {
        Step(in kinematic);
        CrushToleranceMPa = MathF.Max(0.15f, crushToleranceMPa);
        if (IsInFluid && !IsInMagma && kinematic.Position.Y < seaLevelY)
        {
            DepthBelowSeaLevelMeters = seaLevelY - kinematic.Position.Y;
            HydrostaticPressureMPa = ComputeHydrostaticPressureMPa(DepthBelowSeaLevelMeters);
            IsUnderCrushPressure = IsSubmerged && HydrostaticPressureMPa > CrushToleranceMPa;
            if (IsUnderCrushPressure)
            {
                float overpressure = HydrostaticPressureMPa - CrushToleranceMPa;
                BarotraumaDamageAccumulator += overpressure * BarotraumaDamageRatePerSecondPerMPa * FixedDt;
            }
        }
        else
        {
            DepthBelowSeaLevelMeters = 0f;
            HydrostaticPressureMPa = AtmosphericSeaLevelPressureMPa;
            IsUnderCrushPressure = false;
        }
    }

    public float DrainBarotraumaDamage()
    {
        float dmg = BarotraumaDamageAccumulator;
        BarotraumaDamageAccumulator = 0f;
        return dmg;
    }

    /// <summary>
    /// Drains and resets accumulated drowning damage for upstream health systems.
    /// </summary>
    public float DrainDrowningDamage()
    {
        float damage = DrowningDamageAccumulator;
        DrowningDamageAccumulator = 0f;
        return damage;
    }

    /// <summary>
    /// Drains and resets accumulated thermal burn damage for upstream health systems.
    /// </summary>
    public float DrainBurnDamage()
    {
        float damage = BurnDamageAccumulator;
        BurnDamageAccumulator = 0f;
        return damage;
    }
}
