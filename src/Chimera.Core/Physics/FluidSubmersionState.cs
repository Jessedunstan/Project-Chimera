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

    /// <summary>Body is touching at least one fluid voxel.</summary>
    public bool IsInFluid;

    /// <summary>Head/eyes are completely submerged below fluid surface.</summary>
    public bool IsSubmerged;

    /// <summary>Fluid touched is molten magma.</summary>
    public bool IsInMagma;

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
            IsInFluid = false,
            IsSubmerged = false,
            IsInMagma = false
        };
    }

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
