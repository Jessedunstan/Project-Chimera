using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Simulation;

namespace Chimera.Core.Psychology;

/// <summary>
/// Unmanaged two-compartment pharmacokinetic profile tracking an active fantasy substance
/// in a creature's bloodstream and neuro-muscular tissue. Zero GC allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PawnAlchemicalState
{
    public FantasySubstanceKind Substance;
    public float BloodConcentration;       // C_b [0.0, 3.0]
    public float TissueConcentration;      // C_t [0.0, 3.0]
    public float Tolerance;                // [0.0, 1.0] Dampens euphoric/restorative effects
    public float AddictionSeverity;        // [0.0, 1.0] Compulsive dependency
    public float WithdrawalProgress;       // [0.0, 1.0] 1.0 = fully in acute withdrawal
    public long LastIngestionTick;
    public bool IsAddicted;

    public static PawnAlchemicalState CreateClean() => new()
    {
        Substance = FantasySubstanceKind.None,
        BloodConcentration = 0.0f,
        TissueConcentration = 0.0f,
        Tolerance = 0.0f,
        AddictionSeverity = 0.0f,
        WithdrawalProgress = 0.0f,
        LastIngestionTick = 0,
        IsAddicted = false
    };
}

/// <summary>
/// High-performance continuous two-compartment pharmacokinetic engine for alchemical draughts.
/// Simulates non-linear blood absorption, tissue saturation, receptor tolerance build-up,
/// and metabolic clearance according to deterministic differential equations.
/// </summary>
public static class AlchemicalPharmacokineticsEngine
{
    // Continuous rate constants (in 1/second)
    private const float DefaultEliminationRate = 0.00035f;  // Ke: Renal/hepatic clearance
    private const float DefaultBloodToTissueRate = 0.0012f;  // Kbt: Capillary permeability
    private const float DefaultMetabolicRate = 0.00045f;     // Km: Tissue receptor clearance

    /// <summary>
    /// Ingests a single dose of an alchemical draught, injecting concentration directly into the bloodstream.
    /// </summary>
    public static void IngestDose(
        ref PawnAlchemicalState state,
        FantasySubstanceKind substance,
        float doseStrength,
        long currentTick)
    {
        var def = FantasyAlchemicalRegistry.GetDef(substance);

        if (state.Substance != substance && state.BloodConcentration < 0.02f)
        {
            state.Substance = substance;
            state.Tolerance = 0.0f;
            state.AddictionSeverity = 0.0f;
            state.WithdrawalProgress = 0.0f;
            state.IsAddicted = false;
        }

        // Add dose to blood
        state.BloodConcentration = Math.Clamp(state.BloodConcentration + doseStrength, 0.0f, 3.0f);
        state.LastIngestionTick = currentTick;

        // Reset acute withdrawal while substance is present
        state.WithdrawalProgress = 0.0f;

        // Increase addiction risk based on substance addictiveness
        float addictionDelta = def.Addictiveness * doseStrength;
        state.AddictionSeverity = Math.Clamp(state.AddictionSeverity + addictionDelta, 0.0f, 1.0f);

        if (state.AddictionSeverity >= 0.30f)
        {
            state.IsAddicted = true;
        }
    }

    /// <summary>
    /// Deterministic 60Hz differential step solving the two-compartment model.
    /// Zero heap allocations.
    /// </summary>
    public static void Step(ref PawnAlchemicalState state, float deltaSeconds)
    {
        if (state.Substance == FantasySubstanceKind.None) return;

        // dCb/dt = -Ke * Cb - Kbt * (Cb - Ct)
        // dCt/dt = Kbt * (Cb - Ct) - Km * Ct
        float cb = state.BloodConcentration;
        float ct = state.TissueConcentration;

        float transfer = DefaultBloodToTissueRate * (cb - ct) * deltaSeconds;
        float bloodElimination = DefaultEliminationRate * cb * deltaSeconds;
        float tissueElimination = DefaultMetabolicRate * ct * deltaSeconds;

        state.BloodConcentration = Math.Max(0.0f, cb - bloodElimination - transfer);
        state.TissueConcentration = Math.Max(0.0f, ct + transfer - tissueElimination);

        // Build tolerance when tissue concentration is high
        if (state.TissueConcentration > 0.40f)
        {
            state.Tolerance = Math.Clamp(state.Tolerance + 0.00008f * deltaSeconds, 0.0f, 1.0f);
        }
        else
        {
            // Tolerance decays slowly when clean
            state.Tolerance = Math.Max(0.0f, state.Tolerance - 0.00002f * deltaSeconds);
        }

        // Evaluate withdrawal if addicted and substance has vacated blood
        if (state.IsAddicted)
        {
            if (state.BloodConcentration < 0.05f)
            {
                // Withdrawal builds up over time
                state.WithdrawalProgress = Math.Clamp(state.WithdrawalProgress + 0.0001f * deltaSeconds, 0.0f, 1.0f);
            }
            else
            {
                state.WithdrawalProgress = Math.Max(0.0f, state.WithdrawalProgress - 0.001f * deltaSeconds);
            }
        }
    }

    /// <summary>
    /// Computes the active physiological effects of the substance on pawn capacities and needs.
    /// Zero heap allocations.
    /// </summary>
    public static void EvaluateActiveEffects(
        in PawnAlchemicalState state,
        out float painReductionFactor,
        out float currentJoyBoost,
        out float moveSpeedMultiplier,
        out float workSpeedMultiplier,
        out float withdrawalMoodPenalty)
    {
        if (state.Substance == FantasySubstanceKind.None || (state.TissueConcentration <= 0.01f && !state.IsAddicted))
        {
            painReductionFactor = 1.0f;
            currentJoyBoost = 0.0f;
            moveSpeedMultiplier = 1.0f;
            workSpeedMultiplier = 1.0f;
            withdrawalMoodPenalty = 0.0f;
            return;
        }

        var def = FantasyAlchemicalRegistry.GetDef(state.Substance);
        float saturation = Math.Clamp(state.TissueConcentration, 0.0f, 1.5f);

        // Pain reduction: non-linear asymptotic saturation
        float receptorBinding = saturation / (saturation + 0.25f);
        painReductionFactor = 1.0f - (1.0f - def.PainReductionFactor) * receptorBinding;

        // Joy boost damped by tolerance
        currentJoyBoost = def.ImmediateJoyBoost * saturation / (1.0f + state.Tolerance * 1.5f);

        // Movement & work speed scaling
        moveSpeedMultiplier = 1.0f + (def.MoveSpeedMultiplier - 1.0f) * saturation;
        workSpeedMultiplier = 1.0f + (def.WorkSpeedMultiplier - 1.0f) * saturation;

        // Withdrawal mood penalty
        if (state.IsAddicted && state.WithdrawalProgress > 0.05f)
        {
            withdrawalMoodPenalty = -25.0f * state.WithdrawalProgress * def.WithdrawalSeverityFactor;
            // Severe withdrawal impairs motor functions
            moveSpeedMultiplier *= (1.0f - 0.30f * state.WithdrawalProgress);
            workSpeedMultiplier *= (1.0f - 0.35f * state.WithdrawalProgress);
        }
        else
        {
            withdrawalMoodPenalty = 0.0f;
        }
    }

    /// <summary>
    /// Evaluates active pharmacokinetic load and motor scaling directly into <see cref="UnifiedSomaticState"/> (0B GC).
    /// </summary>
    public static void EvaluateIntoSomatic(in PawnAlchemicalState state, ref UnifiedSomaticState somatic)
    {
        EvaluateActiveEffects(
            in state,
            out _,
            out _,
            out float moveSpeedMultiplier,
            out _,
            out float withdrawalMoodPenalty);

        float pkLoad = Math.Clamp(
            MathF.Max(
                state.WithdrawalProgress,
                0.50f * state.Tolerance + 0.50f * state.AddictionSeverity + MathF.Max(0.0f, -withdrawalMoodPenalty) * 0.02f),
            0.0f,
            1.0f);

        somatic.PharmacokineticLoad = pkLoad;
        somatic.PharmacokineticMoveMultiplier = moveSpeedMultiplier;
        if (state.IsAddicted)
        {
            somatic.Flags |= UnifiedSomaticState.FlagAddicted;
        }
        else
        {
            somatic.Flags &= unchecked((ushort)~UnifiedSomaticState.FlagAddicted);
        }
    }
}
