using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Thoughts;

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
