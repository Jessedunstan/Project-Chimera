using System;
using System.Collections.Generic;

namespace Chimera.Core.Director;

/// <summary>
/// Predefined incident templates for deterministic and low-latency procedural narrative generation.
/// Used directly when local Ollama is offline, unreachable, or in ultra-low latency fallback mode.
/// </summary>
public enum IncidentCategory : byte
{
    MerchantCaravan = 0,
    DiluvianRainstorm = 1,
    HostileAmbush = 2,
    MentalBreakCrisis = 3,
    SubterraneanTremor = 4,
    EclipseSolarFlare = 5
}

/// <summary>
/// Procedural incident generator providing deterministic, offline fallback directives and voice scripts.
/// Pure C# - zero external dependencies, thread-safe, and decoupled from presentation.
/// </summary>
public static class ProceduralIncidentGenerator
{
    /// <summary>
    /// Generates a complete narrative directive and performance script given the current simulation telemetry.
    /// </summary>
    public static NarrativeDirectiveRecord GenerateFallbackIncident(
        SimTelemetrySnapshot snapshot,
        ulong targetDelayMicroTicks = 120, // Default 2 seconds at 60Hz
        uint seed = 42)
    {
        ulong executionTick = snapshot.MicroTickIndex + targetDelayMicroTicks;
        float tension = snapshot.AggregateTensionSlider;

        // Check if a pawn has imminent mental break
        FocalPawnDigest? vulnerablePawn = null;
        for (int i = 0; i < snapshot.FocalPawns.Count; i++)
        {
            var p = snapshot.FocalPawns[i];
            if (p.MentalBreakImminent || p.MoodSlider < 0.20f)
            {
                vulnerablePawn = p;
                break;
            }
        }

        // 1. Imminent mental break takes priority if tension is high
        if (vulnerablePawn.HasValue && tension > 0.50f)
        {
            var pawn = vulnerablePawn.Value;
            var script = new PerformanceScriptRecord(
                speakerRoleOrId: pawn.Name,
                voiceProfile: "pawn_exhausted",
                dialogueText: $"{pawn.Name} clutches their head in agony: 'The whispers... I can't silence them anymore!'",
                emotionTag: "despairing",
                speechRate: 0.90f,
                pitchScale: 0.95f,
                isSpatial3D: true
            );

            return new NarrativeDirectiveRecord(
                kind: DirectiveKind.MentalBreakTrigger,
                targetMicroTick: executionTick,
                targetEntityId: pawn.PawnId,
                parameterValue: 1.0f,
                parameterKey: "BerserkOrCatatonic",
                performance: script
            );
        }

        // 2. High tension (> 0.70): Major crisis (Hostile raid, Diluvian flood, or Tremor)
        if (tension > 0.70f)
        {
            uint pick = (seed + (uint)(snapshot.MicroTickIndex / 60)) % 3;
            switch (pick)
            {
                case 0: // Hostile Ambush
                {
                    var script = new PerformanceScriptRecord(
                        speakerRoleOrId: "OmniscientNarrator",
                        voiceProfile: "dark_poetic_narrator",
                        dialogueText: "Horn blasts echo across the jagged stone ridges. Bloodthirsty raiders emerge from the shadows!",
                        emotionTag: "tense",
                        speechRate: 1.05f,
                        pitchScale: 0.90f,
                        isSpatial3D: false
                    );

                    return new NarrativeDirectiveRecord(
                        kind: DirectiveKind.IncidentTrigger,
                        targetMicroTick: executionTick,
                        targetEntityId: 0,
                        parameterValue: snapshot.ThreatPointsBudget > 0 ? snapshot.ThreatPointsBudget : 250.0f,
                        parameterKey: "HostileAmbush",
                        performance: script
                    );
                }

                case 1: // Diluvian Rainstorm Hazard
                {
                    var script = new PerformanceScriptRecord(
                        speakerRoleOrId: "OmniscientNarrator",
                        voiceProfile: "dark_poetic_narrator",
                        dialogueText: "The sky darkens to the color of bruised iron. The torrential cycle is cresting; shelter or be swept away.",
                        emotionTag: "ominous",
                        speechRate: 0.95f,
                        pitchScale: 0.85f,
                        isSpatial3D: false
                    );

                    return new NarrativeDirectiveRecord(
                        kind: DirectiveKind.EcologyHazardTrigger,
                        targetMicroTick: executionTick,
                        targetEntityId: 0,
                        parameterValue: 0.95f,
                        parameterKey: "DiluvianTorrent",
                        performance: script
                    );
                }

                case 2: // Subterranean Tremor
                default:
                {
                    var script = new PerformanceScriptRecord(
                        speakerRoleOrId: "OmniscientNarrator",
                        voiceProfile: "dark_poetic_narrator",
                        dialogueText: "Deep beneath the crust, tectonic plates shift with a violent shudder. Support beams groan under immense shear stress.",
                        emotionTag: "perilous",
                        speechRate: 0.92f,
                        pitchScale: 0.88f,
                        isSpatial3D: false
                    );

                    return new NarrativeDirectiveRecord(
                        kind: DirectiveKind.IncidentTrigger,
                        targetMicroTick: executionTick,
                        targetEntityId: 0,
                        parameterValue: 0.80f,
                        parameterKey: "SubterraneanTremor",
                        performance: script
                    );
                }
            }
        }

        // 3. Medium tension (0.40 - 0.70): Atmospheric or weather shift
        if (tension >= 0.40f)
        {
            var script = new PerformanceScriptRecord(
                speakerRoleOrId: "OmniscientNarrator",
                voiceProfile: "dark_poetic_narrator",
                dialogueText: "A biting northern gale sweeps through the cavern entrance, freezing the stagnant cisterns.",
                emotionTag: "somber",
                speechRate: 0.98f,
                pitchScale: 0.92f,
                isSpatial3D: false
            );

            return new NarrativeDirectiveRecord(
                kind: DirectiveKind.WeatherShift,
                targetMicroTick: executionTick,
                targetEntityId: 0,
                parameterValue: 0.65f,
                parameterKey: "FreezingGale",
                performance: script
            );
        }

        // 4. Low tension (< 0.40): Peaceful respite / Merchant caravan
        {
            var script = new PerformanceScriptRecord(
                speakerRoleOrId: "OmniscientNarrator",
                voiceProfile: "warm_storyteller",
                dialogueText: "Chimes ring out from packed pack-yaks as an itinerant mountain trade caravan arrives at the depot.",
                emotionTag: "hopeful",
                speechRate: 1.0f,
                pitchScale: 1.05f,
                isSpatial3D: false
            );

            return new NarrativeDirectiveRecord(
                kind: DirectiveKind.IncidentTrigger,
                targetMicroTick: executionTick,
                targetEntityId: 0,
                parameterValue: 50.0f,
                parameterKey: "MerchantCaravan",
                performance: script
            );
        }
    }
}
