using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Storyteller;

namespace Chimera.Staging.RimWorldPsychology.Storyteller;

/// <summary>
/// Unmanaged census metrics summarizing the collective religious/ideological state of a colony.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct ColonyIdeologyCensus
{
    public FaithMemeKind DominantMeme { get; }
    public float DominantMemeFraction { get; }  // [0.0, 1.0] Proportion of colonists adhering to dominant dogma
    public float AverageDevotion { get; }       // [0.0, 1.0] Fervor
    public float HereticalEntropy { get; }      // [0.0, 1.0] Religious friction/diversity index
    public float MartyrdomConviction { get; }   // [0.0, 1.0] Resilience against panic breaks during raids

    public ColonyIdeologyCensus(
        FaithMemeKind dominantMeme,
        float dominantMemeFraction,
        float averageDevotion,
        float hereticalEntropy,
        float martyrdomConviction)
    {
        DominantMeme = dominantMeme;
        DominantMemeFraction = Math.Clamp(dominantMemeFraction, 0.0f, 1.0f);
        AverageDevotion = Math.Clamp(averageDevotion, 0.0f, 1.0f);
        HereticalEntropy = Math.Clamp(hereticalEntropy, 0.0f, 1.0f);
        MartyrdomConviction = Math.Clamp(martyrdomConviction, 0.0f, 1.0f);
    }
}

/// <summary>
/// Unmanaged modifier package modulating storyteller incident generation and pawn psychological resistance.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct IdeologyStorytellerModifiers
{
    public float RaidPointsMultiplier { get; }
    public float PositiveIncidentMultiplier { get; }
    public float HostileIncidentMultiplier { get; }
    public float SocialFightRiskMultiplier { get; }
    public float MentalBreakResistanceMultiplier { get; } // < 1.0 means more resistant

    public IdeologyStorytellerModifiers(
        float raidPointsMultiplier,
        float positiveIncidentMultiplier,
        float hostileIncidentMultiplier,
        float socialFightRiskMultiplier,
        float mentalBreakResistanceMultiplier)
    {
        RaidPointsMultiplier = Math.Max(0.1f, raidPointsMultiplier);
        PositiveIncidentMultiplier = Math.Max(0.1f, positiveIncidentMultiplier);
        HostileIncidentMultiplier = Math.Max(0.1f, hostileIncidentMultiplier);
        SocialFightRiskMultiplier = Math.Max(0.1f, socialFightRiskMultiplier);
        MentalBreakResistanceMultiplier = Math.Clamp(mentalBreakResistanceMultiplier, 0.20f, 2.0f);
    }
}

/// <summary>
/// High-performance coupling engine that links colony-wide religious adherence and dogmatic friction
/// directly to Storyteller tension pacing and incident selection. Zero GC allocations.
/// </summary>
public static class IdeoligionStorytellerCoupler
{
    /// <summary>
    /// Evaluates the colony ideological census across an unmanaged span of pawn faith profiles.
    /// Operates with zero heap allocations.
    /// </summary>
    public static ColonyIdeologyCensus ComputeCensus(ReadOnlySpan<PawnFaithProfile> profiles)
    {
        if (profiles.IsEmpty)
        {
            return new ColonyIdeologyCensus(FaithMemeKind.None, 0.0f, 0.0f, 0.0f, 0.0f);
        }

        // Tally counts (FaithMemeKind has 6 values: 0 to 5)
        Span<int> counts = stackalloc int[6];
        float totalDevotion = 0.0f;
        float totalMartyrdom = 0.0f;

        for (int i = 0; i < profiles.Length; i++)
        {
            int memeIndex = (int)profiles[i].Meme;
            if (memeIndex >= 0 && memeIndex < 6)
            {
                counts[memeIndex]++;
            }
            totalDevotion += profiles[i].Devotion;

            // Martial and earth memes foster stoic martyrdom conviction
            if (profiles[i].Meme == FaithMemeKind.BloodTribe || profiles[i].Meme == FaithMemeKind.EarthForge)
            {
                totalMartyrdom += profiles[i].Devotion * 1.2f;
            }
            else
            {
                totalMartyrdom += profiles[i].Devotion * 0.4f;
            }
        }

        int maxCount = 0;
        int dominantIndex = 0;
        for (int i = 1; i < 6; i++) // skip None (0) if possible
        {
            if (counts[i] > maxCount)
            {
                maxCount = counts[i];
                dominantIndex = i;
            }
        }

        if (maxCount == 0) // all None
        {
            dominantIndex = 0;
            maxCount = counts[0];
        }

        float dominantFraction = (float)maxCount / profiles.Length;
        float avgDevotion = totalDevotion / profiles.Length;
        float avgMartyrdom = Math.Clamp(totalMartyrdom / profiles.Length, 0.0f, 1.0f);

        // Compute Shannon entropy across memes
        float entropy = 0.0f;
        for (int i = 0; i < 6; i++)
        {
            if (counts[i] > 0)
            {
                float p = (float)counts[i] / profiles.Length;
                entropy -= p * MathF.Log2(p);
            }
        }
        // Normalize entropy: max possible for 6 categories is log2(6) ~ 2.585
        float normalizedEntropy = Math.Clamp(entropy / 2.585f, 0.0f, 1.0f);

        return new ColonyIdeologyCensus(
            (FaithMemeKind)dominantIndex,
            dominantFraction,
            avgDevotion,
            normalizedEntropy,
            avgMartyrdom);
    }

    /// <summary>
    /// Computes storyteller incident and psychological resistance modifiers from the colony census.
    /// Zero heap allocations.
    /// </summary>
    public static IdeologyStorytellerModifiers EvaluateStorytellerModifiers(in ColonyIdeologyCensus census)
    {
        float raidMultiplier = 1.0f;
        float positiveMult = 1.0f;
        float hostileMult = 1.0f;
        float socialFightMult = 1.0f;
        float breakResistance = 1.0f;

        // Religious friction accelerates social fights
        if (census.HereticalEntropy > 0.35f)
        {
            // Up to 2.2x fight risk in religiously fractured colonies
            socialFightMult += (census.HereticalEntropy - 0.35f) * 1.8f;
        }

        // Martyrdom conviction bolsters colonists against breaks under threat
        if (census.MartyrdomConviction > 0.40f)
        {
            // Drops break hazard down to 0.65x (35% break resistance)
            breakResistance -= (census.MartyrdomConviction - 0.40f) * 0.58f;
        }

        // Dogma-specific storyteller adaptations
        switch (census.DominantMeme)
        {
            case FaithMemeKind.BloodTribe:
                // Primal warlords attract more raiders seeking glory
                raidMultiplier += 0.15f * census.AverageDevotion;
                hostileMult += 0.20f * census.AverageDevotion;
                break;

            case FaithMemeKind.EarthForge:
                // Subterranean wealth attracts treasure seekers, but dwarves are hardy
                raidMultiplier += 0.10f * census.AverageDevotion;
                breakResistance -= 0.10f * census.AverageDevotion;
                break;

            case FaithMemeKind.TreeWeaver:
                // Nature harmony draws friendly visitors and travelling shamans
                positiveMult += 0.25f * census.AverageDevotion;
                break;

            case FaithMemeKind.SunlightPurity:
                // Solar purists attract pilgrim caravans
                positiveMult += 0.15f * census.AverageDevotion;
                break;
        }

        return new IdeologyStorytellerModifiers(
            raidMultiplier,
            positiveMult,
            hostileMult,
            socialFightMult,
            breakResistance);
    }
}
