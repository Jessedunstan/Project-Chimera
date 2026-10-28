using System;
using Chimera.Staging.DwarfFortress.Sliders;

namespace Chimera.Staging.DwarfFortress.Syndromes;

/// <summary>
/// 60Hz discrete evaluation engine for Dwarf Fortress syndromes and venoms.
/// Zero heap allocations, unmanaged struct spans, continuous slider modulated.
/// </summary>
public static class DfSyndromeEngine
{
    /// <summary>
    /// Evaluates one discrete 60Hz tick for a span of active syndromes.
    /// Modulates progression by incubation speed, severity, and metabolic clearance sliders.
    /// </summary>
    public static void Step(
        Span<DfActiveSyndrome> syndromes,
        ulong currentMicroTick,
        float incubationSliderVal = 0.5f,
        float severitySliderVal = 0.5f,
        float clearanceSliderVal = 0.5f)
    {
        float incubationMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.SyndromeIncubationRateSliderId, incubationSliderVal);
        float severityMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.SyndromeSeverityMultiplierSliderId, severitySliderVal);
        float clearanceMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.MetabolicClearanceRateSliderId, clearanceSliderVal);

        for (int i = 0; i < syndromes.Length; i++)
        {
            ref DfActiveSyndrome active = ref syndromes[i];
            if (!active.IsActive || active.IsResolved)
            {
                continue;
            }

            if (currentMicroTick < active.InoculationMicroTick)
            {
                continue;
            }

            ulong rawElapsedTicks = currentMicroTick - active.InoculationMicroTick;
            float effectiveElapsed = rawElapsedTicks * incubationMult;

            var def = active.Definition;

            // Phase 1: Incubation delay (latent)
            if (effectiveElapsed < def.IncubationTicks)
            {
                active.CurrentSeverity = 0.0f;
                active.ActiveSymptoms = DfSymptomFlags.None;
                continue;
            }

            // Phase 2: Onset ramp towards peak
            if (effectiveElapsed < def.PeakStartTicks)
            {
                float rampProgress = (effectiveElapsed - def.IncubationTicks) /
                    Math.Max(1.0f, (float)(def.PeakStartTicks - def.IncubationTicks));
                active.CurrentSeverity = Math.Clamp(rampProgress * def.PeakSeverity * severityMult, 0.0f, 1.0f);
                // Early symptoms manifest
                active.ActiveSymptoms = def.Symptoms & (DfSymptomFlags.Pain | DfSymptomFlags.Numbness | DfSymptomFlags.Nausea | DfSymptomFlags.Drowsiness);
                continue;
            }

            // Phase 3: Peak plateau
            if (effectiveElapsed < def.PeakEndTicks)
            {
                active.CurrentSeverity = Math.Clamp(def.PeakSeverity * severityMult, 0.0f, 1.0f);
                active.ActiveSymptoms = def.Symptoms; // Full symptom spectrum active
                continue;
            }

            // Phase 4: Resolution / Clearance
            if (effectiveElapsed < def.TotalDurationTicks)
            {
                float decayProgress = (effectiveElapsed - def.PeakEndTicks) /
                    Math.Max(1.0f, (float)(def.TotalDurationTicks - def.PeakEndTicks));
                
                // Modulated by metabolic clearance rate
                float acceleratedDecay = Math.Clamp(decayProgress * clearanceMult, 0.0f, 1.0f);
                active.CurrentSeverity = Math.Clamp((1.0f - acceleratedDecay) * def.PeakSeverity * severityMult, 0.0f, 1.0f);

                if (active.CurrentSeverity < 0.1f)
                {
                    active.ActiveSymptoms = DfSymptomFlags.None;
                }
                else
                {
                    active.ActiveSymptoms = def.Symptoms & ~(DfSymptomFlags.Paralysis | DfSymptomFlags.Convulsion);
                }
                continue;
            }

            // Phase 5: Fully resolved
            active.CurrentSeverity = 0.0f;
            active.ActiveSymptoms = DfSymptomFlags.None;
            active.IsResolved = true;
            active.IsActive = false;
        }
    }
}
