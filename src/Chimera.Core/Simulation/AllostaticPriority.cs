using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Core.Simulation;

/// <summary>
/// Unmanaged per-subsystem or per-region allostatic cadence state (0B GC).
/// Tracks normalized priority <see cref="Priority01"/>, active <see cref="RateDivisor"/>
/// (<c>1</c>=60Hz, <c>4</c>=15Hz, <c>15</c>=4Hz, <c>60</c>=1Hz), and hold timer for Schmitt-trigger hysteresis.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AllostaticPriorityState
{
    public float Priority01;
    public int RateDivisor;
    public int TicksSinceLastPromotion;
    public ulong LastEvaluatedTick;

    public static AllostaticPriorityState CreateDefault() => new()
    {
        Priority01 = 0.0f,
        RateDivisor = AllostaticPriority.Divisor1Hz,
        TicksSinceLastPromotion = 0,
        LastEvaluatedTick = 0UL
    };

    public readonly bool ShouldStepThisTick(ulong microTickIndex, int phaseOffset = 0)
    {
        int div = AllostaticPriority.NormalizeDivisor(RateDivisor);
        if (div <= 1) return true;
        ulong shifted = microTickIndex + unchecked((ulong)(uint)phaseOffset);
        return (shifted % (ulong)div) == 0UL;
    }
}

/// <summary>
/// Pure C# continuous allostatic urgency/salience evaluator and Schmitt-trigger cadence scheduler (0B GC).
/// Maps <see cref="CausalFluxBus"/> local flux density, spatial proximity, and multi-horizon prediction error
/// into normalized <c>P in [0.0f, 1.0f]</c> and stable <c>60Hz / 15Hz / 4Hz / 1Hz</c> <see cref="RateDivisor"/> tiers.
/// </summary>
public static class AllostaticPriority
{
    public const int MinHoldTicks = 30;

    public const int Divisor60Hz = 1;
    public const int Divisor15Hz = 4;
    public const int Divisor4Hz = 15;
    public const int Divisor1Hz = 60;

    // Immediate upward promotion thresholds
    public const float Promote60HzThreshold = 0.70f;
    public const float Promote15HzThreshold = 0.45f;
    public const float Promote4HzThreshold = 0.20f;

    // Gated downward demotion thresholds (DeltaBand = 0.12f, requires TicksSinceLastPromotion >= MinHoldTicks)
    public const float DemoteFrom60HzThreshold = 0.58f;
    public const float DemoteFrom15HzThreshold = 0.33f;
    public const float DemoteFrom4HzThreshold = 0.08f;

    public static int NormalizeDivisor(int rateDivisor) => rateDivisor switch
    {
        Divisor60Hz => Divisor60Hz,
        Divisor15Hz => Divisor15Hz,
        Divisor4Hz => Divisor4Hz,
        Divisor1Hz => Divisor1Hz,
        _ => Divisor1Hz
    };

    /// <summary>
    /// Computes normalized allostatic priority <c>P in [0.0f, 1.0f]</c> from local flux density,
    /// spatial proximity <c>[0..1]</c>, and multi-horizon prediction error <c>[0..1]</c> (0B GC).
    /// </summary>
    public static float ComputePriority01(
        float localFluxDensity,
        float proximityFactor01,
        float predictionError01)
    {
        float safeFlux = (float.IsFinite(localFluxDensity) && localFluxDensity > 0.0f) ? localFluxDensity : 0.0f;
        float safeProx = float.IsFinite(proximityFactor01) ? Math.Clamp(proximityFactor01, 0.0f, 1.0f) : 0.0f;
        float safeErr = float.IsFinite(predictionError01) ? Math.Clamp(predictionError01, 0.0f, 1.0f) : 0.0f;

        float fluxTerm = 1.0f - MathF.Exp(-safeFlux * 0.85f);
        float blended = 0.45f * fluxTerm + 0.35f * safeErr + 0.20f * safeProx;
        float peakSalience = MathF.Max(fluxTerm, safeErr) * 0.85f;
        float p = MathF.Max(blended, peakSalience);

        return float.IsFinite(p) ? Math.Clamp(p, 0.0f, 1.0f) : 0.0f;
    }

    /// <summary>
    /// Samples <see cref="CausalFluxBus"/> at <paramref name="queryPos"/> and maps local flux density,
    /// agent proximity, and prediction error into normalized <c>P in [0.0f, 1.0f]</c> (0B GC).
    /// </summary>
    public static float ComputePriority01(
        CausalFluxBus? bus,
        Vector3 queryPos,
        ulong currentTick,
        float nearestAgentDistanceMeters,
        float predictionError01,
        CausalFluxKind kindFilter = CausalFluxKind.None,
        float halfLifeTicks = CausalFluxBus.DefaultHalfLifeTicks,
        float maxProximityRangeMeters = 48.0f)
    {
        float fluxDensity = bus != null
            ? bus.Sample(queryPos, kindFilter, currentTick, halfLifeTicks)
            : 0.0f;

        float range = (float.IsFinite(maxProximityRangeMeters) && maxProximityRangeMeters > 0.01f)
            ? maxProximityRangeMeters
            : 48.0f;
        float proximity01 = float.IsFinite(nearestAgentDistanceMeters)
            ? Math.Clamp(1.0f - (MathF.Max(0.0f, nearestAgentDistanceMeters) / range), 0.0f, 1.0f)
            : 0.0f;

        return ComputePriority01(fluxDensity, proximity01, predictionError01);
    }

    /// <summary>
    /// Maps <paramref name="priority01"/> to its immediate upward promotion <see cref="RateDivisor"/>.
    /// </summary>
    public static int ResolveTargetRateDivisorUpward(float priority01)
    {
        float p = float.IsFinite(priority01) ? Math.Clamp(priority01, 0.0f, 1.0f) : 0.0f;
        if (p >= Promote60HzThreshold) return Divisor60Hz;
        if (p >= Promote15HzThreshold) return Divisor15Hz;
        if (p >= Promote4HzThreshold) return Divisor4Hz;
        return Divisor1Hz;
    }

    /// <summary>
    /// Applies Schmitt-trigger hysteresis with <see cref="MinHoldTicks"/> = 30 to update <paramref name="state"/>
    /// and return the active <see cref="RateDivisor"/> (<c>1</c>, <c>4</c>, <c>15</c>, or <c>60</c>) at 0B GC.
    /// </summary>
    public static int StepHysteresis(ref AllostaticPriorityState state, float priority01, ulong currentTick)
    {
        float p = float.IsFinite(priority01) ? Math.Clamp(priority01, 0.0f, 1.0f) : 0.0f;
        int currentDiv = NormalizeDivisor(state.RateDivisor);
        int upwardDiv = ResolveTargetRateDivisorUpward(p);

        state.Priority01 = p;
        state.LastEvaluatedTick = currentTick;

        // Immediate upward promotion (smaller RateDivisor = higher cadence)
        if (upwardDiv < currentDiv)
        {
            state.RateDivisor = upwardDiv;
            state.TicksSinceLastPromotion = 0;
            return upwardDiv;
        }

        if (state.TicksSinceLastPromotion < int.MaxValue)
        {
            state.TicksSinceLastPromotion++;
        }

        // Gated downward demotion only after MinHoldTicks (30 ticks = 0.5s)
        if (state.TicksSinceLastPromotion >= MinHoldTicks)
        {
            if (currentDiv == Divisor60Hz && p < DemoteFrom60HzThreshold)
            {
                currentDiv = p >= DemoteFrom15HzThreshold
                    ? Divisor15Hz
                    : (p >= DemoteFrom4HzThreshold ? Divisor4Hz : Divisor1Hz);
            }
            else if (currentDiv == Divisor15Hz && p < DemoteFrom15HzThreshold)
            {
                currentDiv = p >= DemoteFrom4HzThreshold ? Divisor4Hz : Divisor1Hz;
            }
            else if (currentDiv == Divisor4Hz && p < DemoteFrom4HzThreshold)
            {
                currentDiv = Divisor1Hz;
            }
        }

        state.RateDivisor = currentDiv;
        return currentDiv;
    }

    /// <summary>
    /// Convenience single-call evaluation + Schmitt-trigger hysteresis update (0B GC).
    /// </summary>
    public static int EvaluateAndStep(
        ref AllostaticPriorityState state,
        CausalFluxBus? bus,
        Vector3 queryPos,
        ulong currentTick,
        float nearestAgentDistanceMeters,
        float predictionError01,
        CausalFluxKind kindFilter = CausalFluxKind.None,
        float halfLifeTicks = CausalFluxBus.DefaultHalfLifeTicks,
        float maxProximityRangeMeters = 48.0f)
    {
        float p = ComputePriority01(
            bus,
            queryPos,
            currentTick,
            nearestAgentDistanceMeters,
            predictionError01,
            kindFilter,
            halfLifeTicks,
            maxProximityRangeMeters);

        return StepHysteresis(ref state, p, currentTick);
    }
}
