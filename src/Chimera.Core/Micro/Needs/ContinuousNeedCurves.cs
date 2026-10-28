using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Micro.Needs;

/// <summary>
/// Continuous mathematical functions governing physiological and psychological need decay,
/// recreation tolerance dampening, cabin fever curves, and chemical withdrawal kinetics.
/// All functions are strictly continuous and zero-allocation.
/// </summary>
public static class ContinuousNeedCurves
{
    /// <summary>
    /// Computes metabolic nutrition consumption per tick based on body mass and physical exertion.
    /// Scaled allometrically using Kleiber's Law: Rate ~ Mass^0.75.
    /// </summary>
    public static float ComputeMetabolicConsumption(
        float bodyMassKg,
        float physicalExertion01,
        float hungerRateMultiplier = 1.0f)
    {
        float mass = MathF.Max(1.0f, bodyMassKg);
        // Normalized against baseline adult human (70kg)
        float massFactor = MathF.Pow(mass / 70.0f, 0.75f);
        // Exertion scales consumption up to 2.2x during heavy labor or combat sprint
        float exertionFactor = 1.0f + 1.2f * Math.Clamp(physicalExertion01, 0.0f, 1.0f);

        return NeedConstants.BaseFoodDecayPerTick * massFactor * exertionFactor * MathF.Max(0.1f, hungerRateMultiplier);
    }

    /// <summary>
    /// Evaluates hunger stage from continuous saturation.
    /// </summary>
    public static HungerStage GetHungerStage(float saturation)
    {
        if (saturation >= 0.70f) return HungerStage.Satiated;
        if (saturation >= 0.30f) return HungerStage.Hungry;
        if (saturation >= 0.10f) return HungerStage.Ravenous;
        if (saturation >= 0.05f) return HungerStage.MalnourishedInitial;
        if (saturation >= 0.02f) return HungerStage.BadlyMalnourished;
        if (saturation >= 0.005f) return HungerStage.Starving;
        if (saturation > 0.0f) return HungerStage.AdvancedStarvation;
        return HungerStage.ExtremeStarvation;
    }

    /// <summary>
    /// Evaluates rest stage from continuous rest energy level [0.0, 1.0].
    /// </summary>
    public static RestStage GetRestStage(float rest)
    {
        if (rest >= 0.28f) return RestStage.Rested;
        if (rest >= 0.14f) return RestStage.Drowsy;
        if (rest > 0.0f) return RestStage.Tired;
        return RestStage.Exhausted;
    }

    /// <summary>
    /// Computes continuous cabin fever mood offset from outdoor exposure level [0.0, 1.0].
    /// Above 0.20 outdoor level: neutral (0.0).
    /// Below 0.20: smooth non-linear escalation to -15.0 mood penalty.
    /// </summary>
    public static float EvaluateCabinFeverMoodOffset(float outdoors01)
    {
        float o = Math.Clamp(outdoors01, 0.0f, 1.0f);
        if (o >= 0.20f) return 0.0f;

        float deficit = (0.20f - o) / 0.20f; // 0.0 to 1.0
        return -15.0f * MathF.Pow(deficit, 1.3f);
    }

    /// <summary>
    /// Computes effective recreation gained after accounting for pawn's recreation boredom/tolerance.
    /// In RimWorld, repeatedly using the same recreation kind yields diminishing joy.
    /// EffectiveJoy = RawJoy * (1.0 - Tolerance * 0.85).
    /// </summary>
    public static float ComputeEffectiveRecreationGain(float rawJoyAmount, float currentTolerance01)
    {
        float tol = Math.Clamp(currentTolerance01, 0.0f, 1.0f);
        float efficiency = 1.0f - (tol * 0.85f); // At 100% tolerance, still gets 15% minimum joy
        return MathF.Max(0.0f, rawJoyAmount * efficiency);
    }

    /// <summary>
    /// Steps asymptotic value toward target value over elapsed ticks using half-life decay.
    /// V(t) = Target + (V0 - Target) * exp(-lambda * t).
    /// </summary>
    public static float StepAsymptoticValue(float current, float target, float halfLifeTicks, long elapsedTicks)
    {
        if (elapsedTicks <= 0 || MathF.Abs(current - target) < 1e-5f)
        {
            return target;
        }

        float decayRate = MathF.Log(2.0f) / MathF.Max(1.0f, halfLifeTicks);
        float delta = current - target;
        float decayedDelta = delta * MathF.Exp(-decayRate * elapsedTicks);
        return target + decayedDelta;
    }

    /// <summary>
    /// Computes chemical withdrawal severity in [0.0, 1.0].
    /// In RimWorld, withdrawal only sets in once saturation falls below the craving threshold (0.15).
    /// Severity = AddictionLevel * ((0.15 - Saturation) / 0.15).
    /// </summary>
    public static float ComputeWithdrawalSeverity(float addictionLevel01, float chemicalSaturation01)
    {
        float addiction = Math.Clamp(addictionLevel01, 0.0f, 1.0f);
        if (addiction <= 0.001f) return 0.0f;

        float saturation = Math.Clamp(chemicalSaturation01, 0.0f, 1.0f);
        if (saturation >= 0.15f) return 0.0f;

        float deficit = (0.15f - saturation) / 0.15f;
        return addiction * deficit;
    }

    /// <summary>
    /// Computes continuous mood offset caused by drug withdrawal.
    /// Scales up to maxPenalty smoothly as withdrawal severity approaches 1.0.
    /// </summary>
    public static float EvaluateWithdrawalMoodOffset(float withdrawalSeverity01, float maxPenalty = 25.0f)
    {
        float s = Math.Clamp(withdrawalSeverity01, 0.0f, 1.0f);
        if (s <= 0.001f) return 0.0f;

        return -maxPenalty * ContinuousCurves.SmoothStep(0.0f, 1.0f, s);
    }
}
