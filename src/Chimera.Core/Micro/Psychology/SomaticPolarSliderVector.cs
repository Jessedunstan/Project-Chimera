using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Psychology;

/// <summary>
/// Unmanaged 24-byte struct encoding continuous somatic polar sliders in [-1.0, +1.0].
/// Models Antonio Damasio's Somatic Marker Hypothesis:
/// - Flow vs. Friction (locomotion fluid momentum vs. muddy trap)
/// - Safety vs. Lethality (secure sanctuary vs. terminal hazard)
/// - Novelty vs. Stagnation (unexplored frontier vs. repetitive loop)
/// - Energy vs. Depletion (peak metabolic vigor vs. exhaustion/starvation)
/// - Spatial Openness vs. Claustrophobia (vast cavern expanse vs. constricted crevice)
/// Strictly 0 GC allocation, pure C# (Law I).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SomaticPolarSliderVector : IEquatable<SomaticPolarSliderVector>
{
    public float FlowVsFriction;            // [-1.0 = Trapped/Muddy, +1.0 = Fluid Momentum]
    public float SafetyVsLethality;         // [-1.0 = Terminal Hazard, +1.0 = Secure Sanctuary]
    public float NoveltyVsStagnation;       // [-1.0 = Repetitive Loop, +1.0 = Unexplored Frontier]
    public float EnergyVsDepletion;         // [-1.0 = Exhaustion/Starvation, +1.0 = Peak Vigor]
    public float SpatialVsClaustrophobia;   // [-1.0 = Constricted Crevice, +1.0 = Vast Expanse]
    public float UnusedPadding;             // 4-byte padding for 24-byte aligned boundary

    public static SomaticPolarSliderVector Neutral => new()
    {
        FlowVsFriction = 0.0f,
        SafetyVsLethality = 0.5f,
        NoveltyVsStagnation = 0.0f,
        EnergyVsDepletion = 1.0f,
        SpatialVsClaustrophobia = 0.2f,
        UnusedPadding = 0.0f
    };

    /// <summary>
    /// Computes cumulative homeostatic discomfort against setpoint S*:
    /// Discomfort = Sum(w_i * |S_i - S_i*|^p)
    /// </summary>
    public readonly float ComputeDiscomfort(in SomaticPolarSliderVector setpoint, in SomaticPolarSliderVector weights, float power = 2.0f)
    {
        float dFlow = MathF.Abs(FlowVsFriction - setpoint.FlowVsFriction);
        float dSafe = MathF.Abs(SafetyVsLethality - setpoint.SafetyVsLethality);
        float dNov = MathF.Abs(NoveltyVsStagnation - setpoint.NoveltyVsStagnation);
        float dEnergy = MathF.Abs(EnergyVsDepletion - setpoint.EnergyVsDepletion);
        float dSpace = MathF.Abs(SpatialVsClaustrophobia - setpoint.SpatialVsClaustrophobia);

        if (power == 1.0f)
        {
            return (weights.FlowVsFriction * dFlow) +
                   (weights.SafetyVsLethality * dSafe) +
                   (weights.NoveltyVsStagnation * dNov) +
                   (weights.EnergyVsDepletion * dEnergy) +
                   (weights.SpatialVsClaustrophobia * dSpace);
        }

        return (weights.FlowVsFriction * MathF.Pow(dFlow, power)) +
               (weights.SafetyVsLethality * MathF.Pow(dSafe, power)) +
               (weights.NoveltyVsStagnation * MathF.Pow(dNov, power)) +
               (weights.EnergyVsDepletion * MathF.Pow(dEnergy, power)) +
               (weights.SpatialVsClaustrophobia * MathF.Pow(dSpace, power));
    }

    /// <summary>
    /// Computes the Decaying Carrot reward multiplier:
    /// C(t) = max(0, C0 * e^(-lambda * t))
    /// Robots reaching target early earn up to 5.0 (5 offspring cap).
    /// </summary>
    public static float EvaluateDecayingCarrot(float elapsedSeconds, float initialReward = 5.0f, float decayLambda = 0.05f)
    {
        if (elapsedSeconds <= 0f) return initialReward;
        float reward = initialReward * MathF.Exp(-decayLambda * elapsedSeconds);
        return Math.Max(0.0f, reward);
    }

    public bool Equals(SomaticPolarSliderVector other)
    {
        return FlowVsFriction.Equals(other.FlowVsFriction) &&
               SafetyVsLethality.Equals(other.SafetyVsLethality) &&
               NoveltyVsStagnation.Equals(other.NoveltyVsStagnation) &&
               EnergyVsDepletion.Equals(other.EnergyVsDepletion) &&
               SpatialVsClaustrophobia.Equals(other.SpatialVsClaustrophobia);
    }

    public override bool Equals(object? obj) => obj is SomaticPolarSliderVector other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(FlowVsFriction, SafetyVsLethality, NoveltyVsStagnation, EnergyVsDepletion, SpatialVsClaustrophobia);
}
