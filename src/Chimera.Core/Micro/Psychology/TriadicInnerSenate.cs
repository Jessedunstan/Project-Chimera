using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Psychology;

/// <summary>
/// Identifies the dominant voice within the Triadic Inner Senate.
/// </summary>
public enum TriadicVoiceType : byte
{
    None = 0,
    Pioneer = 1,   // The Architect: Driven by ambition, curiosity, high-leverage breakthroughs
    Guardian = 2,  // The Skeptic: Driven by threat paranoia, caloric conservation, trap avoidance
    Arbiter = 3    // The Judge: Driven by tribal tradition, cognitive stability, and survival invariants
}

/// <summary>
/// Unmanaged 16-byte struct summarizing the outcome of a triadic deliberation.
/// Strictly 0 GC allocation, pure C# (Law I, Law V, Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SenateDeliberationResult : IEquatable<SenateDeliberationResult>
{
    public float ConsensusScore;          // Net action alignment [-1.0 = Strong Rejection, +1.0 = Strong Endorsement]
    public float NetSocialFrictionDelta;  // Elevated cynicism/irritability added to social interactions
    public TriadicVoiceType DominantVoice;// The voice with greatest weighted influence in this decision
    public byte IsApproved;               // 1 if ConsensusScore > 0.0f, else 0
    public ushort Padding;

    public readonly bool Equals(SenateDeliberationResult other) =>
        ConsensusScore.Equals(other.ConsensusScore) &&
        NetSocialFrictionDelta.Equals(other.NetSocialFrictionDelta) &&
        DominantVoice == other.DominantVoice &&
        IsApproved == other.IsApproved;

    public override readonly bool Equals(object? obj) => obj is SenateDeliberationResult other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ConsensusScore);
        hash.Add(NetSocialFrictionDelta);
        hash.Add(DominantVoice);
        hash.Add(IsApproved);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Unmanaged 32-byte struct modeling the Triadic Inner Senate, metabolic "hangry" bias,
/// and personality slider governance.
/// Strictly 0 GC allocation, pure C# (Law I, Law V, Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TriadicInnerSenateState : IEquatable<TriadicInnerSenateState>
{
    // Genetic Personality Slider Weights [0.0 to 1.0] (12 bytes = 3 floats)
    public float AmbitionWeight;         // Scales the Pioneer's exploratory drive
    public float ParanoiaWeight;         // Scales the Guardian's risk-aversion and defense
    public float DogmaticWeight;         // Scales the Arbiter's adherence to ancestral dogma

    // Physiological Homeostatic State (12 bytes = 3 floats)
    public float MetabolicSatiety;       // Current caloric satiety [0.0 = Starving, 1.0 = Fully Satiated]
    public float CaloricSetPoint;        // Target homeostatic satiety threshold (default = 0.70)
    public float CognitiveStability;     // Neurochemical balance [0.0 = Deranged/Meltdown, 1.0 = Serene]

    // Historical deliberation metrics (8 bytes = 2 floats)
    public float LastDeliberationScore;  // Result of most recent dilemma
    public float TotalDilemmasResolved;  // Lifetime count of high-stakes deliberations

    public static TriadicInnerSenateState CreateDefault(
        float ambition = 0.65f,
        float paranoia = 0.50f,
        float dogma = 0.55f) => new()
    {
        AmbitionWeight = Math.Clamp(ambition, 0.05f, 1.0f),
        ParanoiaWeight = Math.Clamp(paranoia, 0.05f, 1.0f),
        DogmaticWeight = Math.Clamp(dogma, 0.05f, 1.0f),
        MetabolicSatiety = 1.0f,
        CaloricSetPoint = 0.70f,
        CognitiveStability = 1.0f,
        LastDeliberationScore = 0f,
        TotalDilemmasResolved = 0f
    };

    /// <summary>
    /// Calculates the continuous metabolic hunger skew based on the Danziger judicial study.
    /// HungerSkew = 0.0 when fully satiated; scales up to 1.0+ when fasting or depleted.
    /// </summary>
    public readonly float CalculateMetabolicHungerSkew()
    {
        float setPoint = Math.Max(0.10f, CaloricSetPoint);
        return Math.Max(0.0f, 1.0f - (MetabolicSatiety / setPoint));
    }

    /// <summary>
    /// Effective Pioneer weight: Satiated dwarfs have full ambition; starving dwarfs have dampened ambition (down to -75%).
    /// </summary>
    public readonly float GetEffectivePioneerWeight()
    {
        float hungerSkew = CalculateMetabolicHungerSkew();
        float vigorModifier = Math.Max(0.20f, 1.0f - (0.75f * hungerSkew));
        return AmbitionWeight * vigorModifier;
    }

    /// <summary>
    /// Effective Guardian weight: Starving dwarfs experience up to a +150% amplification of paranoia,
    /// threat-avoidance, and suspicion.
    /// </summary>
    public readonly float GetEffectiveGuardianWeight()
    {
        float hungerSkew = CalculateMetabolicHungerSkew();
        float paranoiaAmplifier = 1.0f + (1.50f * hungerSkew);
        return ParanoiaWeight * paranoiaAmplifier;
    }

    /// <summary>
    /// Effective Arbiter weight: Scaled by cognitive stability and adherence to survival dogmas.
    /// </summary>
    public readonly float GetEffectiveArbiterWeight()
    {
        return DogmaticWeight * Math.Clamp(CognitiveStability, 0.20f, 1.0f);
    }

    /// <summary>
    /// Deliberates a high-stakes decision across the Triadic Senate, computing consensus and social friction.
    /// </summary>
    /// <param name="rewardPotential">Normalized anticipated payoff [0.0 to 1.0]</param>
    /// <param name="perceivedRisk">Estimated hazard/caloric cost [0.0 to 1.0]</param>
    /// <param name="tribalTraditionAlignment">Alignment with ancestral folklore/dogma [0.0 to 1.0]</param>
    public SenateDeliberationResult Deliberate(
        float rewardPotential,
        float perceivedRisk,
        float tribalTraditionAlignment)
    {
        float wPioneer = GetEffectivePioneerWeight();
        float wGuardian = GetEffectiveGuardianWeight();
        float wArbiter = GetEffectiveArbiterWeight();

        // 1. Pioneer voice evaluates: High payoff rewards, discount risk
        float scorePioneer = (rewardPotential * 1.6f) - (perceivedRisk * 0.4f);

        // 2. Guardian voice evaluates: Amplifies hazards, demands caution, heavily penalizes caloric waste
        float scoreGuardian = -(perceivedRisk * 2.2f) + (rewardPotential * 0.35f);

        // 3. Arbiter voice evaluates: Enforces tribal traditions and homeostatic stability
        float scoreArbiter = (tribalTraditionAlignment * 1.5f) - (Math.Abs(perceivedRisk - 0.5f) * 0.5f);

        // Weighted consensus synthesis
        float totalWeight = wPioneer + wGuardian + wArbiter;
        float weightedSum = (wPioneer * scorePioneer) + (wGuardian * scoreGuardian) + (wArbiter * scoreArbiter);
        float consensus = totalWeight > 0.0001f ? Math.Clamp(weightedSum / totalWeight, -1.0f, 1.0f) : 0f;

        // Determine dominant voice
        float influenceP = wPioneer * Math.Abs(scorePioneer);
        float influenceG = wGuardian * Math.Abs(scoreGuardian);
        float influenceA = wArbiter * Math.Abs(scoreArbiter);

        TriadicVoiceType dominant = TriadicVoiceType.Pioneer;
        float maxInfluence = influenceP;
        if (influenceG > maxInfluence)
        {
            dominant = TriadicVoiceType.Guardian;
            maxInfluence = influenceG;
        }
        if (influenceA > maxInfluence)
        {
            dominant = TriadicVoiceType.Arbiter;
        }

        // Biological Hangry Skew: If satiety is below 0.35, dwarfs become irritable,
        // increasing social friction and likelihood of peer dispute
        float friction = 0.0f;
        if (MetabolicSatiety < 0.35f)
        {
            friction = (0.35f - MetabolicSatiety) * 2.5f; // Up to +0.875 friction
        }

        LastDeliberationScore = consensus;
        TotalDilemmasResolved++;

        return new SenateDeliberationResult
        {
            ConsensusScore = consensus,
            NetSocialFrictionDelta = friction,
            DominantVoice = dominant,
            IsApproved = (byte)(consensus > 0.0f ? 1 : 0),
            Padding = 0
        };
    }

    public readonly bool Equals(TriadicInnerSenateState other) =>
        AmbitionWeight.Equals(other.AmbitionWeight) &&
        ParanoiaWeight.Equals(other.ParanoiaWeight) &&
        DogmaticWeight.Equals(other.DogmaticWeight) &&
        MetabolicSatiety.Equals(other.MetabolicSatiety) &&
        CaloricSetPoint.Equals(other.CaloricSetPoint) &&
        CognitiveStability.Equals(other.CognitiveStability);

    public override readonly bool Equals(object? obj) => obj is TriadicInnerSenateState other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(AmbitionWeight);
        hash.Add(ParanoiaWeight);
        hash.Add(DogmaticWeight);
        hash.Add(MetabolicSatiety);
        return hash.ToHashCode();
    }
}
