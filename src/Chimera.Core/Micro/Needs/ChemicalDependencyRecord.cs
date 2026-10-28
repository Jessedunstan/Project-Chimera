using System;

namespace Chimera.Core.Micro.Needs;

/// <summary>
/// Unmanaged, blittable record tracking chemical addiction, tolerance, saturation, and withdrawal.
/// Zero GC allocations.
/// </summary>
public struct ChemicalDependencyRecord
{
    public ChemicalKind Kind;
    public float Saturation;       // [0.0, 1.0] Current presence in bloodstream
    public float AddictionLevel;   // [0.0, 1.0] Physiological/psychological craving
    public float Tolerance;        // [0.0, 1.0] Resistance dampening drug positive effects
    public ulong LastIngestedTick;
    public float MaxWithdrawalMoodPenalty;
    public float HalfLifeTicks;

    public static ChemicalDependencyRecord Create(ChemicalKind kind)
    {
        float maxPenalty = kind switch
        {
            ChemicalKind.GoJuice => 35.0f,
            ChemicalKind.WakeUp => 22.0f,
            ChemicalKind.Psychite => 20.0f,
            ChemicalKind.Alcohol => 18.0f,
            ChemicalKind.Smokeleaf => 12.0f,
            _ => 15.0f
        };

        float halfLifeTicks = kind switch
        {
            ChemicalKind.GoJuice => 30_000.0f, // 0.5 game days
            ChemicalKind.WakeUp => 45_000.0f,
            ChemicalKind.Psychite => 40_000.0f,
            ChemicalKind.Alcohol => 20_000.0f,
            ChemicalKind.Smokeleaf => 25_000.0f,
            _ => 30_000.0f
        };

        return new ChemicalDependencyRecord
        {
            Kind = kind,
            Saturation = 0.0f,
            AddictionLevel = 0.0f,
            Tolerance = 0.0f,
            LastIngestedTick = 0,
            MaxWithdrawalMoodPenalty = maxPenalty,
            HalfLifeTicks = halfLifeTicks
        };
    }

    /// <summary>
    /// Ingests a chemical dose: increases saturation and tolerance, and advances addiction if already addicted or susceptible.
    /// </summary>
    public void IngestDose(float doseAmount, ulong currentTick, float addictiveness = 0.02f)
    {
        Saturation = Math.Clamp(Saturation + doseAmount, 0.0f, 1.0f);
        Tolerance = Math.Clamp(Tolerance + (doseAmount * 0.15f), 0.0f, 1.0f);
        LastIngestedTick = currentTick;

        // If dose taken while already having saturation, addiction probability and progression increases
        if (addictiveness > 0.0f)
        {
            AddictionLevel = Math.Clamp(AddictionLevel + (doseAmount * addictiveness), 0.0f, 1.0f);
        }
    }

    /// <summary>
    /// Steps dependency decay over elapsed ticks (1Hz simulation tick).
    /// </summary>
    public void StepDecay(long elapsedTicks)
    {
        if (elapsedTicks <= 0) return;

        // Saturation decays towards zero
        if (Saturation > 0.0f)
        {
            float decayRate = MathF.Log(2.0f) / MathF.Max(1.0f, HalfLifeTicks);
            Saturation = MathF.Max(0.0f, Saturation * MathF.Exp(-decayRate * elapsedTicks));
        }

        // Tolerance decays towards zero over ~10 game days (600,000 ticks)
        if (Tolerance > 0.0f)
        {
            float tolDecayRate = MathF.Log(2.0f) / 600_000.0f;
            Tolerance = MathF.Max(0.0f, Tolerance * MathF.Exp(-tolDecayRate * elapsedTicks));
        }

        // Addiction level slowly decays only if saturation is 0 (withdrawal recovery over ~30 game days)
        if (AddictionLevel > 0.0f && Saturation <= 0.01f)
        {
            float addictionDecayRate = MathF.Log(2.0f) / 1_800_000.0f; // 30 in-game days
            AddictionLevel = MathF.Max(0.0f, AddictionLevel * MathF.Exp(-addictionDecayRate * elapsedTicks));
        }
    }

    /// <summary>
    /// Evaluates withdrawal mood penalty at current state.
    /// </summary>
    public readonly float EvaluateWithdrawalMoodOffset()
    {
        float severity = ContinuousNeedCurves.ComputeWithdrawalSeverity(AddictionLevel, Saturation);
        return ContinuousNeedCurves.EvaluateWithdrawalMoodOffset(severity, MaxWithdrawalMoodPenalty);
    }
}
