using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;

namespace Chimera.Staging.RimWorldPsychology.Psychology;

/// <summary>
/// Categories of severe psychological trauma resulting in enduring emotional scars.
/// </summary>
public enum ChronicTraumaKind : byte
{
    None = 0,
    WitnessedMassacre = 1,
    SevereMutilation = 2,
    ProlongedStarvation = 3,
    TortureOrImprisonment = 4,
    LostBondedKin = 5,
    ColonyDestruction = 6
}

/// <summary>
/// Unmanaged record modeling non-linear psychological trauma decay with a non-zero permanent asymptote.
/// S(t) = S_inf + (S_0 - S_inf) * 2^(-dt / HalfLife)
/// Neurotic pawns retain higher asymptotic floors. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ChronicTraumaRecord
{
    public ChronicTraumaKind Kind;
    public float InitialSeverity;       // S_0: Initial acute mood penalty [10.0, 45.0]
    public float AsymptoticFloor;      // S_inf: Permanent residual asymptote [2.0, 15.0]
    public float HalfLifeTicks;        // Decay speed towards asymptote
    public long StartTick;
    public bool IsActive;

    public ChronicTraumaRecord(
        ChronicTraumaKind kind,
        float initialSeverity,
        float asymptoticFloor,
        float halfLifeTicks,
        long startTick)
    {
        Kind = kind;
        InitialSeverity = Math.Max(0.0f, initialSeverity);
        AsymptoticFloor = Math.Clamp(asymptoticFloor, 0.0f, InitialSeverity);
        HalfLifeTicks = Math.Max(1.0f, halfLifeTicks);
        StartTick = startTick;
        IsActive = true;
    }

    /// <summary>
    /// Evaluates current acute mood penalty (always >= AsymptoticFloor).
    /// </summary>
    public readonly float GetCurrentMoodPenalty(long currentTick)
    {
        if (!IsActive || currentTick < StartTick) return 0.0f;
        long elapsed = currentTick - StartTick;

        float decayFactor = MathF.Pow(2.0f, -elapsed / HalfLifeTicks);
        float currentPenalty = AsymptoticFloor + (InitialSeverity - AsymptoticFloor) * decayFactor;
        return currentPenalty;
    }

    /// <summary>
    /// Computes how much this chronic trauma elevates the pawn's mental break threshold.
    /// Chronic trauma narrows the pawn's psychological buffer permanently.
    /// </summary>
    public readonly float GetBreakThresholdElevation(long currentTick)
    {
        float penalty = GetCurrentMoodPenalty(currentTick);
        // Elevates break threshold by up to +0.08 (e.g., minor break moves from 0.35 to 0.43)
        return Math.Clamp(penalty * 0.002f, 0.0f, 0.08f);
    }
}

/// <summary>
/// Unmanaged state representing post-mental-break psychological catharsis.
/// Grants substantial positive mood (+40 to +60) and 90% resistance to secondary breaks,
/// decaying linearly over 3 in-game days. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CatharsisState
{
    public float InitialBonus;          // +40.0 Minor, +50.0 Major, +60.0 Extreme
    public long StartTick;
    public long DurationTicks;          // Default 180,000 ticks (3 in-game days @ 60Hz)
    public bool IsActive;

    public CatharsisState(float initialBonus, long startTick, long durationTicks = 180000)
    {
        InitialBonus = Math.Max(0.0f, initialBonus);
        StartTick = startTick;
        DurationTicks = Math.Max(1, durationTicks);
        IsActive = true;
    }

    /// <summary>
    /// Computes current linearly decaying catharsis mood bonus.
    /// </summary>
    public readonly float GetCurrentMoodBonus(long currentTick)
    {
        if (!IsActive || currentTick < StartTick) return 0.0f;
        long elapsed = currentTick - StartTick;
        if (elapsed >= DurationTicks) return 0.0f;

        float progress = (float)elapsed / DurationTicks;
        return InitialBonus * (1.0f - progress);
    }

    /// <summary>
    /// Returns multiplier on mental break hazard accumulation during catharsis [0.10, 1.0].
    /// During early catharsis, provides near-complete immunity against cascading breaks.
    /// </summary>
    public readonly float GetBreakHazardMultiplier(long currentTick)
    {
        if (!IsActive || currentTick < StartTick) return 1.0f;
        long elapsed = currentTick - StartTick;
        if (elapsed >= DurationTicks) return 1.0f;

        float progress = (float)elapsed / DurationTicks;
        // Starts at 0.10 (90% reduction), scales back up to 1.0 at expiration
        return 0.10f + 0.90f * progress;
    }
}

/// <summary>
/// High-performance system managing enduring trauma records, permanent scars,
/// and post-break catharsis stabilization with zero heap allocations.
/// </summary>
public static class TraumaAndCatharsisSystem
{
    /// <summary>
    /// Creates a personalized trauma record modulated by the pawn's Big Five traits.
    /// Neurotic and traumatized pawns suffer higher asymptotic floors.
    /// </summary>
    public static ChronicTraumaRecord CreateTrauma(
        ChronicTraumaKind kind,
        in TraitPsychologyProfile profile,
        long startTick,
        long halfLifeTicks = 120000) // ~2 in-game days half-life
    {
        float baseInitial = kind switch
        {
            ChronicTraumaKind.WitnessedMassacre => 25.0f,
            ChronicTraumaKind.SevereMutilation => 30.0f,
            ChronicTraumaKind.ProlongedStarvation => 20.0f,
            ChronicTraumaKind.TortureOrImprisonment => 35.0f,
            ChronicTraumaKind.LostBondedKin => 40.0f,
            ChronicTraumaKind.ColonyDestruction => 45.0f,
            _ => 15.0f
        };

        float baseFloor = kind switch
        {
            ChronicTraumaKind.SevereMutilation => 6.0f,
            ChronicTraumaKind.TortureOrImprisonment => 8.0f,
            ChronicTraumaKind.LostBondedKin => 10.0f,
            ChronicTraumaKind.ColonyDestruction => 12.0f,
            _ => 3.0f
        };

        // Modulate with Neuroticism
        if (profile.Neuroticism > 0.50f)
        {
            float neuroticMult = 1.0f + (profile.Neuroticism - 0.50f) * 1.5f;
            baseInitial *= neuroticMult;
            baseFloor *= neuroticMult;
        }

        // Psychopaths feel minimal trauma from deaths or massacres
        if (profile.HasTrait(TraitKind.Psychopath) && 
            (kind == ChronicTraumaKind.WitnessedMassacre || kind == ChronicTraumaKind.LostBondedKin))
        {
            baseInitial *= 0.10f;
            baseFloor = 0.0f;
        }

        return new ChronicTraumaRecord(kind, baseInitial, baseFloor, halfLifeTicks, startTick);
    }

    /// <summary>
    /// Creates a catharsis state triggered upon resolution of a mental break.
    /// </summary>
    public static CatharsisState CreateCatharsis(
        MentalBreakIntensity intensity,
        long startTick,
        long durationTicks = 180000)
    {
        float bonus = intensity switch
        {
            MentalBreakIntensity.Extreme => 60.0f,
            MentalBreakIntensity.Major => 50.0f,
            MentalBreakIntensity.Minor => 40.0f,
            _ => 25.0f
        };

        return new CatharsisState(bonus, startTick, durationTicks);
    }

    /// <summary>
    /// Computes the net mood penalty across all active trauma records for an entity. Zero allocations.
    /// </summary>
    public static float EvaluateAggregateTraumaPenalty(
        ReadOnlySpan<ChronicTraumaRecord> records,
        long currentTick)
    {
        float totalPenalty = 0.0f;
        for (int i = 0; i < records.Length; i++)
        {
            if (records[i].IsActive)
            {
                totalPenalty += records[i].GetCurrentMoodPenalty(currentTick);
            }
        }
        return totalPenalty;
    }

    /// <summary>
    /// Computes aggregate break threshold elevation across all active trauma records. Zero allocations.
    /// </summary>
    public static float EvaluateAggregateBreakThresholdElevation(
        ReadOnlySpan<ChronicTraumaRecord> records,
        long currentTick)
    {
        float totalElevation = 0.0f;
        for (int i = 0; i < records.Length; i++)
        {
            if (records[i].IsActive)
            {
                totalElevation += records[i].GetBreakThresholdElevation(currentTick);
            }
        }
        return Math.Clamp(totalElevation, 0.0f, 0.20f); // Maximum +0.20 threshold elevation
    }
}
