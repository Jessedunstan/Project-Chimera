using System;

namespace Chimera.Core.Director;

public enum DirectiveKind : byte
{
    None = 0,
    IncidentTrigger = 1,
    TensionShift = 2,
    MentalBreakTrigger = 3,
    WeatherShift = 4,
    EcologyHazardTrigger = 5
}

/// <summary>
/// Unmanaged performance payload describing narration or pawn dialogue to be spoken by local TTS.
/// </summary>
public readonly struct PerformanceScriptRecord
{
    public string SpeakerRoleOrId { get; init; }
    public string VoiceProfile { get; init; }
    public string DialogueText { get; init; }
    public string EmotionTag { get; init; }
    public float SpeechRate { get; init; }
    public float PitchScale { get; init; }
    public bool IsSpatial3D { get; init; }

    public PerformanceScriptRecord(
        string speakerRoleOrId,
        string voiceProfile,
        string dialogueText,
        string emotionTag = "neutral",
        float speechRate = 1.0f,
        float pitchScale = 1.0f,
        bool isSpatial3D = false)
    {
        SpeakerRoleOrId = speakerRoleOrId ?? "OmniscientNarrator";
        VoiceProfile = voiceProfile ?? "default_narrator";
        DialogueText = dialogueText ?? string.Empty;
        EmotionTag = emotionTag ?? "neutral";
        SpeechRate = Math.Clamp(speechRate, 0.5f, 2.0f);
        PitchScale = Math.Clamp(pitchScale, 0.5f, 2.0f);
        IsSpatial3D = isSpatial3D;
    }
}

/// <summary>
/// Immutable deterministic directive sent from the asynchronous Narrative Director to Chimera.Core.
/// </summary>
public readonly struct NarrativeDirectiveRecord
{
    public DirectiveKind Kind { get; init; }
    public ulong TargetMicroTick { get; init; }
    public uint TargetEntityId { get; init; }
    public float ParameterValue { get; init; } // e.g. target tension, slider value, or weather intensity
    public string ParameterKey { get; init; }

    public PerformanceScriptRecord Performance { get; init; }

    public NarrativeDirectiveRecord(
        DirectiveKind kind,
        ulong targetMicroTick,
        uint targetEntityId = 0,
        float parameterValue = 0.0f,
        string? parameterKey = null,
        PerformanceScriptRecord performance = default)
    {
        Kind = kind;
        TargetMicroTick = targetMicroTick;
        TargetEntityId = targetEntityId;
        ParameterValue = parameterValue;
        ParameterKey = parameterKey ?? string.Empty;
        Performance = performance;
    }
}
