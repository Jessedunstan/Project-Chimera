using System;
using Chimera.Core.Micro.Thoughts;

namespace Chimera.Staging.RimWorldPsychology.Fantasy;

public enum FaithMemeKind : byte
{
    None = 0,
    SunlightPurity = 1,     // High-Sun Dogma (reveres sun, marble, gold; detests darkness)
    EarthForge = 2,         // Dwarven Forgecraft (loves subterranean caverns, stone, metal)
    TreeWeaver = 3,         // Elven Arboreal (reveres sacred elder trees, forest contentment)
    BloodTribe = 4,         // Primal Martial (martial trials, battle glory, cannibalism accepted)
    MoonMystery = 5         // Lunar Arcana (reveres nighttime, alchemy, spirit dust)
}

public enum FaithRitualKind : byte
{
    None = 0,
    SolsticeFestival = 1,
    MartialTrial = 2,
    RunicAttunement = 3
}

/// <summary>
/// Unmanaged faith profile capturing a pawn's religious dogma, devotion level,
/// and ideological compatibility with peers.
/// Zero GC allocations.
/// </summary>
public struct PawnFaithProfile
{
    public FaithMemeKind Meme;
    public float Devotion; // [0.0, 1.0] Religious fervor

    public static PawnFaithProfile CreateDefault() => new()
    {
        Meme = FaithMemeKind.None,
        Devotion = 0.50f
    };

    /// <summary>
    /// Evaluates situational mood offset derived from adherence to faith dogmas in the current environment.
    /// </summary>
    public readonly float EvaluateFaithMoodOffset(in PawnEnvironmentContext context)
    {
        if (Meme == FaithMemeKind.None || Devotion <= 0.05f) return 0.0f;

        float offset = 0.0f;

        switch (Meme)
        {
            case FaithMemeKind.SunlightPurity:
                // Loves bright daylight (> 0.70 lux)
                if (context.AmbientLux > 0.70f && context.DayHour >= 10.0f && context.DayHour <= 15.0f)
                {
                    offset += 6.0f * Devotion;
                }
                else if (context.AmbientLux < 0.15f && !context.IsSleeping)
                {
                    offset -= 6.0f * Devotion; // Despises darkness
                }
                break;

            case FaithMemeKind.EarthForge:
                // Loves being deep underground
                if (context.Outdoors01 < 0.15f)
                {
                    offset += 5.0f * Devotion;
                }
                break;

            case FaithMemeKind.TreeWeaver:
                // Content under open sky in nature
                if (context.Outdoors01 > 0.60f && !context.IsRaining)
                {
                    offset += 5.0f * Devotion;
                }
                break;

            case FaithMemeKind.MoonMystery:
                // Rejoices during night hours
                if (context.DayHour >= 22.0f || context.DayHour <= 5.0f)
                {
                    offset += 8.0f * Devotion;
                }
                break;
        }

        return offset;
    }

    /// <summary>
    /// Computes continuous ideological alignment [-1.0, +1.0] between two pawns.
    /// +1.0 for shared dogma with high devotion; -1.0 for opposing faiths (heresy).
    /// </summary>
    public static float CalculateCompatibility(in PawnFaithProfile a, in PawnFaithProfile b)
    {
        if (a.Meme == FaithMemeKind.None || b.Meme == FaithMemeKind.None)
        {
            return 0.0f; // Secular neutrality
        }

        if (a.Meme == b.Meme)
        {
            // Harmonious faith alignment scaled by mutual devotion
            return (a.Devotion + b.Devotion) * 0.50f;
        }

        // Opposing heresies (e.g. Sunlight Purity vs Moon Mystery or Blood Tribe)
        float discord = -((a.Devotion + b.Devotion) * 0.50f);
        return Math.Clamp(discord, -1.0f, 0.0f);
    }
}
