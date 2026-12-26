using System;
using System.Globalization;
using Chimera.Core.Director;

namespace Chimera.Voice;

/// <summary>
/// High-speed deterministic voice command parser bridging transcribed speech (Whisper STT output)
/// into actionable simulation directives for Chimera.Core without GC allocations.
/// Handles colloquial phrasing, filler stripping, self-correction resolution, domain dictionary normalization,
/// spatial keywords, colonist targeting, and fallback fuzzy matching.
/// </summary>
public sealed class VoiceCommandParser
{
    private readonly VoiceTranscriptCleaner _cleaner;
    private readonly char[] _longScratch = new char[2048];

    public VoiceCommandParser() : this(VoiceTranscriptCleaner.Default)
    {
    }

    public VoiceCommandParser(VoiceTranscriptCleaner cleaner)
    {
        _cleaner = cleaner ?? throw new ArgumentNullException(nameof(cleaner));
    }

    public VoiceTranscriptCleaner Cleaner => _cleaner;

    /// <summary>
    /// Cleans <paramref name="input"/> into <paramref name="destination"/> with zero heap allocations.
    /// </summary>
    public int CleanInto(ReadOnlySpan<char> input, Span<char> destination) => _cleaner.CleanInto(input, destination);

    /// <summary>
    /// Parses raw speech text into a structured <see cref="ParsedVoiceCommand"/> after pre-parser cleanup
    /// and domain dictionary normalization.
    /// </summary>
    /// <param name="transcript">Raw text transcribed by Whisper STT or entered via console.</param>
    /// <returns>Structured command with action, parameters, and confidence score.</returns>
    public ParsedVoiceCommand Parse(string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.Unknown, "EmptyTranscript", Confidence: 0.0f, RawTranscript: transcript ?? "");
        }

        string sanitized = VoiceCommandSanitizer.Sanitize(transcript);
        return ParseInternal(sanitized.AsSpan(), transcript);
    }

    /// <summary>
    /// Zero-allocation <see cref="ReadOnlySpan{T}"/> overload parsing raw speech text after pre-parser cleanup
    /// and domain dictionary normalization.
    /// </summary>
    public ParsedVoiceCommand Parse(ReadOnlySpan<char> transcript)
    {
        if (transcript.IsEmpty || transcript.IsWhiteSpace())
        {
            return new ParsedVoiceCommand(VoiceCommandAction.Unknown, "EmptyTranscript", Confidence: 0.0f, RawTranscript: string.Empty);
        }

        return ParseInternal(transcript, string.Empty);
    }

    private ParsedVoiceCommand ParseInternal(ReadOnlySpan<char> transcript, string rawTranscript)
    {
        Span<char> cleanBuffer = transcript.Length <= VoiceTranscriptCleaner.DefaultBufferCapacity
            ? stackalloc char[VoiceTranscriptCleaner.DefaultBufferCapacity]
            : _longScratch.AsSpan(0, Math.Min(transcript.Length + 64, _longScratch.Length));

        int cleanLen = _cleaner.CleanInto(transcript, cleanBuffer);
        if (cleanLen == 0)
        {
            return new ParsedVoiceCommand(VoiceCommandAction.Unknown, "EmptyTranscript", Confidence: 0.0f, RawTranscript: rawTranscript);
        }

        return ParsePreCleaned(cleanBuffer[..cleanLen], rawTranscript);
    }

    internal ParsedVoiceCommand ParsePreCleaned(ReadOnlySpan<char> clean, string rawTranscript)
    {
        if (clean.IsEmpty)
        {
            return new ParsedVoiceCommand(VoiceCommandAction.Unknown, "EmptyTranscript", Confidence: 0.0f, RawTranscript: rawTranscript);
        }

        // 1. Coordinates extraction (e.g., "mine at 10 5 -4" or "build at 0 2 0")
        TryExtractCoordinates(clean, out int tx, out int ty, out int tz);

        // 2. Colonist ID extraction (e.g., "draft colonist 1", "retreat pawn 201")
        TryExtractColonistId(clean, out uint colonistId);

        // 3. Keyword Pattern Matching

        // --- Fortress & Mining Commands ---
        if (ContainsKeyword(clean, "mine") || ContainsKeyword(clean, "dig") || ContainsKeyword(clean, "excavate"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.MineVoxelArea, "Mine", colonistId, tx, ty, tz, 0.95f, rawTranscript);
        }

        if (ContainsKeyword(clean, "build") || ContainsKeyword(clean, "construct") || ContainsKeyword(clean, "place wall") || ContainsKeyword(clean, "fortify"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.ConstructWall, "Construct", colonistId, tx, ty, tz, 0.92f, rawTranscript);
        }

        if (ContainsKeyword(clean, "plant") || ContainsKeyword(clean, "crop") || ContainsKeyword(clean, "sow") || ContainsKeyword(clean, "plump helmet") || ContainsKeyword(clean, "seed"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.PlantCrops, "Plant", colonistId, tx, ty, tz, 0.90f, rawTranscript);
        }

        if (ContainsKeyword(clean, "hone") || ContainsKeyword(clean, "sharpen") || ContainsKeyword(clean, "whetstone"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.HoneTool, "Hone", colonistId, tx, ty, tz, 0.95f, rawTranscript);
        }

        if (ContainsKeyword(clean, "reforge") || ContainsKeyword(clean, "anvil") || ContainsKeyword(clean, "repair tool") || ContainsKeyword(clean, "restore mass"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.ReforgeAnvil, "Reforge", colonistId, tx, ty, tz, 0.95f, rawTranscript);
        }

        // --- Colonist & Tactical Commands ---
        if (ContainsKeyword(clean, "retreat") || ContainsKeyword(clean, "shelter") || ContainsKeyword(clean, "evacuate") || ContainsKeyword(clean, "take cover") || ContainsKeyword(clean, "bunker"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.OrderRetreatToShelter, "Retreat", colonistId, tx, ty, tz, 0.96f, rawTranscript);
        }

        if (ContainsKeyword(clean, "release draft") || ContainsKeyword(clean, "stand down") || ContainsKeyword(clean, "undraft"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.ReleaseDraft, "Undraft", colonistId, tx, ty, tz, 0.94f, rawTranscript);
        }

        if (ContainsKeyword(clean, "draft") || ContainsKeyword(clean, "arm colonist") || ContainsKeyword(clean, "arm pawn") || ContainsKeyword(clean, "conscript"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.DraftColonist, "Draft", colonistId, tx, ty, tz, 0.94f, rawTranscript);
        }

        if (ContainsKeyword(clean, "attack") || ContainsKeyword(clean, "kill") || ContainsKeyword(clean, "strike target") || ContainsKeyword(clean, "engage"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.AttackTarget, "Attack", colonistId, tx, ty, tz, 0.88f, rawTranscript);
        }

        // --- Soundtrack & Audio Controls ---
        if (ContainsKeyword(clean, "next song") || ContainsKeyword(clean, "next track") || ContainsKeyword(clean, "skip track") || ContainsKeyword(clean, "change music"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.TriggerSoundtrackNext, "NextTrack", colonistId, tx, ty, tz, 0.98f, rawTranscript);
        }

        if (ContainsKeyword(clean, "mute music") || ContainsKeyword(clean, "silence") || ContainsKeyword(clean, "toggle music") || ContainsKeyword(clean, "unmute"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.ToggleMuteSoundtrack, "ToggleMute", colonistId, tx, ty, tz, 0.98f, rawTranscript);
        }

        // --- Storyteller & Intelligence ---
        if (ContainsKeyword(clean, "status report") || ContainsKeyword(clean, "tactical report") || ContainsKeyword(clean, "how is the fort") || ContainsKeyword(clean, "colony status"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.RequestTacticalReport, "Report", colonistId, tx, ty, tz, 0.92f, rawTranscript);
        }

        if (ContainsKeyword(clean, "cassandra") || ContainsKeyword(clean, "randy") || ContainsKeyword(clean, "phoebe") || ContainsKeyword(clean, "storyteller"))
        {
            return new ParsedVoiceCommand(VoiceCommandAction.SetStorytellerPacing, "Pacing", colonistId, tx, ty, tz, 0.90f, rawTranscript);
        }

        // Fallback: low confidence unknown
        return new ParsedVoiceCommand(VoiceCommandAction.Unknown, "Unrecognized", 0, 0, 0, 0, 0.20f, rawTranscript);
    }

    private static bool ContainsKeyword(ReadOnlySpan<char> clean, string keyword) =>
        clean.IndexOf(keyword.AsSpan(), StringComparison.OrdinalIgnoreCase) >= 0;

    private static void TryExtractCoordinates(ReadOnlySpan<char> clean, out int tx, out int ty, out int tz)
    {
        tx = 0;
        ty = 0;
        tz = 0;

        int consecutiveNumbers = 0;
        int n0 = 0, n1 = 0;
        int i = 0;

        while (i < clean.Length)
        {
            while (i < clean.Length && (clean[i] == ' ' || clean[i] == ',')) i++;
            if (i >= clean.Length) break;

            int start = i;
            while (i < clean.Length && clean[i] != ' ' && clean[i] != ',') i++;
            ReadOnlySpan<char> token = clean[start..i];

            if (int.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int val))
            {
                if (consecutiveNumbers == 0) n0 = val;
                else if (consecutiveNumbers == 1) n1 = val;
                else
                {
                    tx = n0;
                    ty = n1;
                    tz = val;
                    return;
                }
                consecutiveNumbers++;
            }
            else
            {
                consecutiveNumbers = 0;
            }
        }
    }

    private static void TryExtractColonistId(ReadOnlySpan<char> clean, out uint colonistId)
    {
        colonistId = 0;
        int i = 0;
        bool expectId = false;

        while (i < clean.Length)
        {
            while (i < clean.Length && (clean[i] == ' ' || clean[i] == ',')) i++;
            if (i >= clean.Length) break;

            int start = i;
            while (i < clean.Length && clean[i] != ' ' && clean[i] != ',') i++;
            ReadOnlySpan<char> token = clean[start..i];

            if (expectId)
            {
                if (uint.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out uint parsed))
                {
                    colonistId = parsed;
                    return;
                }
                expectId = false;
            }

            if (IsColonistKeyword(token))
            {
                expectId = true;
            }
            else if (TryParseAttachedColonistId(token, out uint attachedId))
            {
                colonistId = attachedId;
                return;
            }
        }
    }

    private static bool IsColonistKeyword(ReadOnlySpan<char> token) =>
        token.Equals("colonist", StringComparison.OrdinalIgnoreCase)
        || token.Equals("pawn", StringComparison.OrdinalIgnoreCase)
        || token.Equals("dwarf", StringComparison.OrdinalIgnoreCase)
        || token.Equals("unit", StringComparison.OrdinalIgnoreCase)
        || token.Equals("hero", StringComparison.OrdinalIgnoreCase);

    private static bool TryParseAttachedColonistId(ReadOnlySpan<char> token, out uint id)
    {
        id = 0;
        ReadOnlySpan<char> rest;
        if (token.StartsWith("colonist", StringComparison.OrdinalIgnoreCase)) rest = token["colonist".Length..];
        else if (token.StartsWith("pawn", StringComparison.OrdinalIgnoreCase)) rest = token["pawn".Length..];
        else if (token.StartsWith("dwarf", StringComparison.OrdinalIgnoreCase)) rest = token["dwarf".Length..];
        else if (token.StartsWith("unit", StringComparison.OrdinalIgnoreCase)) rest = token["unit".Length..];
        else if (token.StartsWith("hero", StringComparison.OrdinalIgnoreCase)) rest = token["hero".Length..];
        else return false;

        return !rest.IsEmpty && uint.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out id);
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
                        "OmniscientNarrator",
                        "dark_poetic_narrator",
                        "Commander directs all hands to seek immediate refuge within fortified shelter dens.",
                        "urgent",
                        1.15f,
                        1.0f,
                        false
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
                        "OmniscientNarrator",
                        "dark_poetic_narrator",
                        $"Excavation order verified at target coordinates ({cmd.TargetX}, {cmd.TargetY}, {cmd.TargetZ}).",
                        "neutral",
                        1.0f,
                        1.0f,
                        false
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
                        "OmniscientNarrator",
                        "dark_poetic_narrator",
                        "Subterranean fungal spore planting initiated upon arable cavern floor silt.",
                        "hopeful",
                        1.0f,
                        1.0f,
                        false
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
                        "OmniscientNarrator",
                        "dark_poetic_narrator",
                        "Fortress structural integrity holding. Diluvian cycles monitored. All pawns report ready.",
                        "stoic",
                        0.95f,
                        0.95f,
                        false
                    )
                );
                return true;

            default:
                return false;
        }
    }
}
