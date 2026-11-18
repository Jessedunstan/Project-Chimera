using System;

namespace Chimera.Core.Micro.Thoughts;

[Flags]
public enum PawnTraitFlags : uint
{
    None = 0,
    Bloodlust = 1 << 0,
    Psychopath = 1 << 1,
    Cannibal = 1 << 2,
    Masochist = 1 << 3,
    Wimp = 1 << 4,
    NightOwl = 1 << 5,
    Undergrounder = 1 << 6,
    Greedy = 1 << 7,
    Jealous = 1 << 8,
    IronWilled = 1 << 9,
    Steadfast = 1 << 10,
    Nervous = 1 << 11,
    Volatile = 1 << 12,
    TooSmart = 1 << 13,
    Gourmand = 1 << 14,
    Pyromaniac = 1 << 15,
    Abrasive = 1 << 16,
    Kind = 1 << 17,
    Brawler = 1 << 18
}

/// <summary>
/// Unmanaged, blittable struct representing a pawn's psychological personality matrix,
/// discrete trait bitmasks, and continuous Big Five trait dimensions [0.0, 1.0].
/// </summary>
public struct TraitPsychologyProfile
{
    public PawnTraitFlags Traits;

    // Big Five continuous dimensions [0.0, 1.0]
    public float Neuroticism;
    public float Agreeableness;
    public float Conscientiousness;
    public float Extraversion;
    public float Openness;

    public static TraitPsychologyProfile CreateDefault() => new()
    {
        Traits = PawnTraitFlags.None,
        Neuroticism = 0.50f,
        Agreeableness = 0.50f,
        Conscientiousness = 0.50f,
        Extraversion = 0.50f,
        Openness = 0.50f
    };

    public readonly bool HasTrait(PawnTraitFlags trait) => (Traits & trait) != 0;

    public void AddTrait(PawnTraitFlags trait)
    {
        Traits |= trait;

        // Automatically harmonize continuous dimensions with discrete traits
        if (trait == PawnTraitFlags.IronWilled) Neuroticism = MathF.Min(Neuroticism, 0.15f);
        if (trait == PawnTraitFlags.Volatile) Neuroticism = MathF.Max(Neuroticism, 0.85f);
        if (trait == PawnTraitFlags.Abrasive) Agreeableness = MathF.Min(Agreeableness, 0.15f);
        if (trait == PawnTraitFlags.Kind) Agreeableness = MathF.Max(Agreeableness, 0.85f);
    }

    public void RemoveTrait(PawnTraitFlags trait)
    {
        Traits &= ~trait;
    }

    /// <summary>
    /// Computes the net mental break threshold offset contributed by traits and neuroticism.
    /// In RimWorld: Iron-willed (-0.18), Steadfast (-0.09), Nervous (+0.08), Volatile (+0.15), Too Smart (+0.12).
    /// Continuous neuroticism adds up to +0.14 smoothly.
    /// </summary>
    public readonly float CalculateThresholdOffset()
    {
        float offset = 0.0f;

        if (HasTrait(PawnTraitFlags.IronWilled)) offset -= 0.18f;
        else if (HasTrait(PawnTraitFlags.Steadfast)) offset -= 0.09f;

        if (HasTrait(PawnTraitFlags.Volatile)) offset += 0.15f;
        else if (HasTrait(PawnTraitFlags.Nervous)) offset += 0.08f;

        if (HasTrait(PawnTraitFlags.TooSmart)) offset += 0.12f;

        // Neuroticism scaling: baseline is 0.5; deviation shifts threshold by up to +/- 0.14
        float neuroticOffset = (Neuroticism - 0.50f) * 0.28f;
        return offset + neuroticOffset;
    }

    /// <summary>
    /// Transforms or filters raw thought mood offsets based on personality traits.
    /// E.g. Bloodlust gains joy from violence, Cannibal enjoys human meat, Masochist loves pain.
    /// </summary>
    public readonly float TransformThoughtMoodOffset(StagedThoughtDefId defId, float baseOffset)
    {
        switch (defId)
        {
            case StagedThoughtDefId.AteHumanMeat:
                if (HasTrait(PawnTraitFlags.Cannibal)) return 15.0f; // Cannibal feast
                if (HasTrait(PawnTraitFlags.Psychopath) || HasTrait(PawnTraitFlags.Bloodlust)) return 0.0f; // Indifferent
                return baseOffset;

            case StagedThoughtDefId.ButcheredHumanlikeCorpse:
                if (HasTrait(PawnTraitFlags.Cannibal) || HasTrait(PawnTraitFlags.Psychopath) || HasTrait(PawnTraitFlags.Bloodlust))
                    return 0.0f; // No moral qualms
                return baseOffset;

            case StagedThoughtDefId.WitnessedDeath:
                if (HasTrait(PawnTraitFlags.Bloodlust)) return 8.0f; // Bloodlust thrill
                if (HasTrait(PawnTraitFlags.Psychopath)) return 0.0f; // Indifferent
                return baseOffset;

            case StagedThoughtDefId.KilledHumanlikeEnemy:
                if (HasTrait(PawnTraitFlags.Bloodlust)) return 12.0f; // Ecstatic
                if (HasTrait(PawnTraitFlags.Psychopath)) return 0.0f;
                return baseOffset;

            case StagedThoughtDefId.KnowGuestOrganHarvested:
                if (HasTrait(PawnTraitFlags.Psychopath)) return 0.0f;
                return baseOffset;

            case StagedThoughtDefId.Insulted:
                // Highly neurotic pawns take insults much harder (up to 2x penalty)
                float neuroticMultiplier = 1.0f + Neuroticism;
                return baseOffset * neuroticMultiplier;

            default:
                return baseOffset;
        }
    }
}
