using System;

namespace Chimera.Core.Micro.Anatomy;

/// <summary>
/// Continuous transfer functions translating raw bodily capacities (Moving, Manipulation, Consciousness, Sight)
/// into physical simulation attributes (Voxel Walk Speed, Mining/Work Speed, Melee Hit/Dodge Chance).
/// Zero allocations; purely mathematical.
/// </summary>
public static class ContinuousCapacityCalculations
{
    public const float BaselineHumanMoveSpeedMps = 4.60f; // 4.60 m/s (~4.6 blocks/sec in RimWorld)
    public const float BaselineWorkSpeedFactor = 1.0f;

    /// <summary>
    /// Computes continuous 3D locomotion speed in meters/second (blocks/sec).
    /// </summary>
    public static float CalculateMoveSpeedMps(float movingCapacity01)
    {
        float cap = MathF.Max(0.0f, movingCapacity01);
        if (cap <= 0.05f) return 0.0f; // Incapacitated

        // Monotonic curve: at 1.0 capacity, 4.6 m/s; bionics (e.g. 1.5) scale to 6.9 m/s
        return BaselineHumanMoveSpeedMps * cap;
    }

    /// <summary>
    /// Computes continuous general work/mining/construction speed multiplier.
    /// WorkSpeed = Manipulation * (0.8 + 0.2 * Consciousness).
    /// </summary>
    public static float CalculateWorkSpeedMultiplier(float manipulation01, float consciousness01)
    {
        float manip = MathF.Max(0.0f, manipulation01);
        float cons = MathF.Max(0.0f, consciousness01);

        return manip * (0.80f + 0.20f * cons);
    }

    /// <summary>
    /// Computes melee combat dodge chance [0.0, 0.50].
    /// Scaled by moving capacity and sight.
    /// </summary>
    public static float CalculateMeleeDodgeChance(float moving01, float sight01)
    {
        float m = Math.Clamp(moving01, 0.0f, 1.5f);
        float s = Math.Clamp(sight01, 0.0f, 1.5f);

        // Max natural dodge chance is ~30% for standard pawn, up to 45% for bionics
        return Math.Clamp((m * 0.20f) + (s * 0.10f), 0.0f, 0.50f);
    }

    /// <summary>
    /// Computes continuous surgical or precision crafting success multiplier.
    /// In RimWorld, SurgerySuccess = Manipulation^1.5 * Sight^0.5.
    /// </summary>
    public static float CalculatePrecisionSuccessMultiplier(float manipulation01, float sight01)
    {
        float m = Math.Clamp(manipulation01, 0.0f, 2.0f);
        float s = Math.Clamp(sight01, 0.0f, 2.0f);

        return MathF.Pow(m, 1.5f) * MathF.Pow(s, 0.5f);
    }
}
