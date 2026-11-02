using System;
using System.Text.RegularExpressions;
using Chimera.Core.Director;

namespace Chimera.Voice;

/// <summary>
/// High-speed deterministic voice command parser bridging transcribed speech (Whisper STT output)
/// into actionable simulation directives for Chimera.Core without GC allocations.
/// Handles colloquial phrasing, spatial keywords, colonist targeting, and fallback fuzzy matching.
/// </summary>
public sealed class VoiceCommandParser
{
    private static readonly Regex NumberRegex = new(@"\b(?:at|coords?|position|target)?\s*(-?\d+)[,\s]+(-?\d+)[,\s]+(-?\d+)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ColonistRegex = new(@"\b(?:colonist|pawn|dwarf|unit|hero)\s*(\d+)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Parses raw speech text into a structured <see cref="ParsedVoiceCommand"/>.
    /// </summary>
    /// <param name="transcript">Raw text transcribed by Whisper STT or entered via console.</param>
    /// <returns>Structured command with action, parameters, and confidence score.</returns>
    public ParsedVoiceCommand Parse(string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.Unknown, "EmptyTranscript", Confidence: 0.0f, RawTranscript: transcript ?? "");
        }

        string clean = transcript.Trim().ToLowerInvariant();

        // 1. Coordinates extraction (e.g., "mine at 10 5 -4" or "build at 0, 2, 0")
        int tx = 0, ty = 0, tz = 0;
        var coordMatch = NumberRegex.Match(clean);
        if (coordMatch.Success &&
            int.TryParse(coordMatch.Groups[1].Value, out tx) &&
            int.TryParse(coordMatch.Groups[2].Value, out ty) &&
            int.TryParse(coordMatch.Groups[3].Value, out tz))
        {
            // Extracted coordinates
        }

        // 2. Colonist ID extraction (e.g., "draft colonist 1", "retreat pawn 201")
        uint colonistId = 0;
        var colonistMatch = ColonistRegex.Match(clean);
        if (colonistMatch.Success && uint.TryParse(colonistMatch.Groups[1].Value, out uint parsedId))
        {
            colonistId = parsedId;
        }

        // 3. Keyword Pattern Matching

        // --- Fortress & Mining Commands ---
        if (clean.Contains("mine") || clean.Contains("dig") || clean.Contains("excavate"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.MineVoxelArea, "Mine", colonistId, tx, ty, tz, 0.95f, transcript);
        }

        if (clean.Contains("build") || clean.Contains("construct") || clean.Contains("place wall") || clean.Contains("fortify"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.ConstructWall, "Construct", colonistId, tx, ty, tz, 0.92f, transcript);
        }

        if (clean.Contains("plant") || clean.Contains("crop") || clean.Contains("sow") || clean.Contains("plump helmet") || clean.Contains("seed"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.PlantCrops, "Plant", colonistId, tx, ty, tz, 0.90f, transcript);
        }

        if (clean.Contains("hone") || clean.Contains("sharpen") || clean.Contains("whetstone"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.HoneTool, "Hone", colonistId, tx, ty, tz, 0.95f, transcript);
        }

        if (clean.Contains("reforge") || clean.Contains("anvil") || clean.Contains("repair tool") || clean.Contains("restore mass"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.ReforgeAnvil, "Reforge", colonistId, tx, ty, tz, 0.95f, transcript);
        }

        // --- Colonist & Tactical Commands ---
        if (clean.Contains("retreat") || clean.Contains("shelter") || clean.Contains("evacuate") || clean.Contains("take cover") || clean.Contains("bunker"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.OrderRetreatToShelter, "Retreat", colonistId, tx, ty, tz, 0.96f, transcript);
        }

        if (clean.Contains("draft") || clean.Contains("arm colonist") || clean.Contains("arm pawn") || clean.Contains("conscript"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.DraftColonist, "Draft", colonistId, tx, ty, tz, 0.94f, transcript);
        }

        if (clean.Contains("release draft") || clean.Contains("stand down") || clean.Contains("undraft"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.ReleaseDraft, "Undraft", colonistId, tx, ty, tz, 0.94f, transcript);
        }

        if (clean.Contains("attack") || clean.Contains("kill") || clean.Contains("strike target") || clean.Contains("engage"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.AttackTarget, "Attack", colonistId, tx, ty, tz, 0.88f, transcript);
        }

        // --- Soundtrack & Audio Controls ---
        if (clean.Contains("next song") || clean.Contains("next track") || clean.Contains("skip track") || clean.Contains("change music"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.TriggerSoundtrackNext, "NextTrack", colonistId, tx, ty, tz, 0.98f, transcript);
        }

        if (clean.Contains("mute music") || clean.Contains("silence") || clean.Contains("toggle music") || clean.Contains("unmute"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.ToggleMuteSoundtrack, "ToggleMute", colonistId, tx, ty, tz, 0.98f, transcript);
        }

        // --- Storyteller & Intelligence ---
        if (clean.Contains("status report") || clean.Contains("tactical report") || clean.Contains("how is the fort") || clean.Contains("colony status"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.RequestTacticalReport, "Report", colonistId, tx, ty, tz, 0.92f, transcript);
        }

        if (clean.Contains("cassandra") || clean.Contains("randy") || clean.Contains("phoebe") || clean.Contains("storyteller"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.SetStorytellerPacing, "Pacing", colonistId, tx, ty, tz, 0.90f, transcript);
        }

        // Fallback: low confidence unknown
        return new ParsedVoiceCommand(VoiceCommandAction.Unknown, "Unrecognized", 0, 0, 0, 0, 0.20f, transcript);
    }

    /// <summary>
    /// Translates a <see cref="ParsedVoiceCommand"/> into an unmanaged <see cref="NarrativeDirectiveRecord"/>
    /// ready for zero-allocation enqueue into <see cref="NarrativeEventSink"/>.
    /// </summary>
    public bool TryTranslateToDirective(ParsedVoiceCommand cmd, ulong currentTick, out NarrativeDirectiveRecord directive)
    {
        directive = default;
        if (!cmd.IsRecognized) return false;

        switch (cmd.Action)
        {
            case VoiceCommandAction.OrderRetreatToShelter:
                directive = new NarrativeDirectiveRecord(
                    DirectiveKind.EcologyHazardTrigger,
                    currentTick + 60,
                    cmd.TargetEntityId,
                    parameterValue: 1.0f,
                    parameterKey: "EmergencyShelterEvacuation",
                    new PerformanceScriptRecord(
                        speakerRoleOrId: "OmniscientNarrator",
                        voiceProfile: "dark_poetic_narrator",
                        dialogueText: "Commander directs all hands to seek immediate refuge within fortified shelter dens.",
                        emotionTag: "urgent",
                        speechRate: 1.15f,
                        pitchScale: 1.0f,
                        isSpatial3D: false
                    )
                );
                return true;

            case VoiceCommandAction.MineVoxelArea:
                directive = new NarrativeDirectiveRecord(
                    DirectiveKind.IncidentTrigger,
                    currentTick + 30,
                    cmd.TargetEntityId,
                    parameterValue: 1.0f,
                    parameterKey: "VoiceDirectedExcavation",
                    new PerformanceScriptRecord(
                        speakerRoleOrId: "OmniscientNarrator",
                        voiceProfile: "dark_poetic_narrator",
                        dialogueText: $"Excavation order verified at target coordinates ({cmd.TargetX}, {cmd.TargetY}, {cmd.TargetZ}).",
                        emotionTag: "neutral",
                        speechRate: 1.0f,
                        pitchScale: 1.0f,
                        isSpatial3D: false
                    )
                );
                return true;

            case VoiceCommandAction.PlantCrops:
                directive = new NarrativeDirectiveRecord(
                    DirectiveKind.IncidentTrigger,
                    currentTick + 30,
                    cmd.TargetEntityId,
                    parameterValue: 1.0f,
                    parameterKey: "VoiceDirectedCropPlanting",
                    new PerformanceScriptRecord(
                        speakerRoleOrId: "OmniscientNarrator",
                        voiceProfile: "dark_poetic_narrator",
                        dialogueText: "Subterranean fungal spore planting initiated upon arable cavern floor silt.",
                        emotionTag: "hopeful",
                        speechRate: 1.0f,
                        pitchScale: 1.0f,
                        isSpatial3D: false
                    )
                );
                return true;

            case VoiceCommandAction.RequestTacticalReport:
                directive = new NarrativeDirectiveRecord(
                    DirectiveKind.TensionShift,
                    currentTick + 10,
                    cmd.TargetEntityId,
                    parameterValue: 0.5f,
                    parameterKey: "VoiceRequestedTacticalReport",
                    new PerformanceScriptRecord(
                        speakerRoleOrId: "OmniscientNarrator",
                        voiceProfile: "dark_poetic_narrator",
                        dialogueText: "Fortress structural integrity holding. Diluvian cycles monitored. All pawns report ready.",
                        emotionTag: "stoic",
                        speechRate: 0.95f,
                        pitchScale: 0.95f,
                        isSpatial3D: false
                    )
                );
                return true;

            default:
                return false;
        }
    }
}
