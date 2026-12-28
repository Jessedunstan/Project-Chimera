using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Simulation;

namespace Chimera.Core.Micro.Psychology;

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
        float halfLives = (float)elapsed / HalfLifeTicks;
        float decayFactor = MathF.Pow(0.5f, Math.Max(0.0f, halfLives));
        return AsymptoticFloor + (InitialSeverity - AsymptoticFloor) * decayFactor;
    }
}

/// <summary>
/// High-performance psychological trauma and catharsis processor.
/// Models the lingering impact of severe events, cathartic release post-mental break,
/// and permanent coping mechanisms. Zero heap allocations.
/// </summary>
public static class TraumaAndCatharsisSystem
{
    public const int MaxTraumaSlots = 4;

    /// <summary>
    /// Creates a personalized chronic trauma record modulated by Big Five traits (0B GC).
    /// </summary>
    public static ChronicTraumaRecord CreateTrauma(
        ChronicTraumaKind kind,
        in TraitPsychologyProfile profile,
        long startTick,
        long halfLifeTicks = 120000)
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

        if (profile.Neuroticism > 0.50f)
        {
            float neuroticMult = 1.0f + (profile.Neuroticism - 0.50f) * 1.5f;
            baseInitial *= neuroticMult;
            baseFloor *= neuroticMult;
        }

        if (profile.HasTrait(PawnTraitFlags.Psychopath) &&
            (kind == ChronicTraumaKind.WitnessedMassacre || kind == ChronicTraumaKind.LostBondedKin))
        {
            baseInitial *= 0.10f;
            baseFloor = 0.0f;
        }

        return new ChronicTraumaRecord(kind, baseInitial, baseFloor, halfLifeTicks, startTick);
    }

    /// <summary>
    /// Inserts or refreshes a chronic trauma record in a fixed-size unmanaged trauma buffer (0B GC).
    /// </summary>
    public static void RecordTrauma(
        Span<ChronicTraumaRecord> traumas,
        ChronicTraumaKind kind,
        in TraitPsychologyProfile profile,
        long currentTick,
        long halfLifeTicks = 120000)
    {
        if (traumas.IsEmpty || kind == ChronicTraumaKind.None) return;

        ChronicTraumaRecord incoming = CreateTrauma(kind, in profile, currentTick, halfLifeTicks);
        int targetIdx = -1;
        float lowestPenalty = float.MaxValue;

        for (int i = 0; i < traumas.Length; i++)
        {
            if (traumas[i].IsActive && traumas[i].Kind == kind)
            {
                traumas[i] = incoming;
                return;
            }
            if (!traumas[i].IsActive && targetIdx == -1)
            {
                targetIdx = i;
            }
            else if (traumas[i].IsActive)
            {
                float p = traumas[i].GetCurrentMoodPenalty(currentTick);
                if (p < lowestPenalty)
                {
                    lowestPenalty = p;
                    if (targetIdx == -1 || !traumas[targetIdx].IsActive) { }
                    else targetIdx = i;
                }
            }
        }

        if (targetIdx == -1) targetIdx = 0;
        traumas[targetIdx] = incoming;
    }

    /// <summary>
    /// Calculates the net mood offset across all active chronic traumas on an entity.
    /// </summary>
    public static float CalculateNetTraumaMoodPenalty(
        ReadOnlySpan<ChronicTraumaRecord> traumas,
        long currentTick)
    {
        float totalPenalty = 0.0f;
        for (int i = 0; i < traumas.Length; i++)
        {
            if (traumas[i].IsActive)
            {
                totalPenalty += traumas[i].GetCurrentMoodPenalty(currentTick);
            }
        }
        return totalPenalty;
    }

    /// <summary>
    /// Projects aggregate chronic trauma penalty directly into <see cref="UnifiedSomaticState.ChronicTraumaPenalty"/> (0B GC).
    /// </summary>
    public static float ApplyTraumaToSomatic(
        ReadOnlySpan<ChronicTraumaRecord> traumas,
        long currentTick,
        ref UnifiedSomaticState somatic)
    {
        float totalPenalty = CalculateNetTraumaMoodPenalty(traumas, currentTick);
        somatic.ChronicTraumaPenalty = Math.Clamp(totalPenalty, 0.0f, 200.0f);
        return totalPenalty;
    }

    /// <summary>
    /// Computes aggregate mental-break threshold elevation from active trauma scars (capped at +0.20).
    /// </summary>
    public static float EvaluateAggregateBreakThresholdElevation(
        ReadOnlySpan<ChronicTraumaRecord> traumas,
        long currentTick)
    {
        float totalPenalty = CalculateNetTraumaMoodPenalty(traumas, currentTick);
        return Math.Clamp(totalPenalty * 0.004f, 0.0f, 0.20f);
    }

    /// <summary>
    /// Zero-allocation helper to inject post-break Catharsis directly into a <see cref="ThoughtMemoryPool"/>.
    /// </summary>
    public static bool AddCatharsisToPool(ThoughtMemoryPool pool, long currentTick, StagedBreakTier intensity)
    {
        float bonus = intensity switch
        {
            StagedBreakTier.Extreme => 60.0f,
            StagedBreakTier.Major => 50.0f,
            StagedBreakTier.Minor => 40.0f,
            _ => 25.0f
        };

        return pool.AddMemory(
            ThoughtMemoryDefId.Catharsis,
            moodOffset: bonus,
            opinionOffset: 0.0f,
            currentTick: currentTick,
            durationTicks: 180000,
            halfLifeTicks: 90000.0f,
            targetEntityId: 0);
    }

    /// <summary>
    /// Applies a cathartic emotional reset after recovering from an acute mental break.
    /// Provides +40 mood bonus with rapid exponential half-life decay.
    /// </summary>
    public static ThoughtMemory CreateCatharsisMemory(long currentTick, StagedBreakTier intensity)
    {
        float severity = intensity switch
        {
            StagedBreakTier.Extreme => 40.0f,
            StagedBreakTier.Major => 25.0f,
            StagedBreakTier.Minor => 15.0f,
            _ => 10.0f
        };

        return new ThoughtMemory(
            "Catharsis",
            severity,
            opinionOffset: 0.0f,
            halfLifeSeconds: 500.0f);
    }
}
