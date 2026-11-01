using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Chimera.Core.Director;

namespace Chimera.Narrative;

public sealed class OllamaGenerateRequest
{
    [JsonPropertyName("model")]
    public string Model { get; set; } = "llama3:latest";

    [JsonPropertyName("prompt")]
    public string Prompt { get; set; } = string.Empty;

    [JsonPropertyName("system")]
    public string System { get; set; } = string.Empty;

    [JsonPropertyName("stream")]
    public bool Stream { get; set; } = false;

    [JsonPropertyName("format")]
    public string? Format { get; set; } = "json";

    [JsonPropertyName("options")]
    public Dictionary<string, object>? Options { get; set; }
}

public sealed class OllamaGenerateResponse
{
    [JsonPropertyName("model")]
    public string Model { get; set; } = string.Empty;

    [JsonPropertyName("response")]
    public string Response { get; set; } = string.Empty;

    [JsonPropertyName("done")]
    public bool Done { get; set; }

    [JsonPropertyName("total_duration")]
    public long TotalDuration { get; set; }
}

public sealed class DirectorResponseDto
{
    [JsonPropertyName("director_intent")]
    public DirectorIntentDto? DirectorIntent { get; set; }

    [JsonPropertyName("performance_payload")]
    public PerformancePayloadDto? PerformancePayload { get; set; }
}

public sealed class DirectorIntentDto
{
    [JsonPropertyName("narrative_beat")]
    public string NarrativeBeat { get; set; } = "IncidentOccurred";

    [JsonPropertyName("target_tension_delta")]
    public float TargetTensionDelta { get; set; }

    [JsonPropertyName("scheduled_sim_events")]
    public List<SimEventDto> ScheduledSimEvents { get; set; } = new();
}

public sealed class SimEventDto
{
    [JsonPropertyName("event_type")]
    public string EventType { get; set; } = "IncidentTrigger";

    [JsonPropertyName("target_entity_id")]
    public uint TargetEntityId { get; set; }

    [JsonPropertyName("parameter_key")]
    public string? ParameterKey { get; set; }

    [JsonPropertyName("parameter_value")]
    public float ParameterValue { get; set; }

    [JsonPropertyName("delay_ticks")]
    public ulong DelayTicks { get; set; } = 60;
}

public sealed class PerformancePayloadDto
{
    [JsonPropertyName("narration_segment")]
    public SpeechSegmentDto? NarrationSegment { get; set; }

    [JsonPropertyName("pawn_dialogue")]
    public SpeechSegmentDto? PawnDialogue { get; set; }
}

public sealed class SpeechSegmentDto
{
    [JsonPropertyName("speaker_role")]
    public string? SpeakerRole { get; set; }

    [JsonPropertyName("speaker_id")]
    public string? SpeakerId { get; set; }

    [JsonPropertyName("voice_profile")]
    public string? VoiceProfile { get; set; }

    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("emotion")]
    public string? Emotion { get; set; } = "neutral";

    [JsonPropertyName("speech_rate")]
    public float SpeechRate { get; set; } = 1.0f;

    [JsonPropertyName("pitch_scale")]
    public float PitchScale { get; set; } = 1.0f;

    [JsonPropertyName("spatial_3d")]
    public bool Spatial3D { get; set; } = false;

    public PerformanceScriptRecord ToPerformanceScript()
    {
        string speaker = !string.IsNullOrWhiteSpace(SpeakerId) ? SpeakerId : (SpeakerRole ?? "OmniscientNarrator");
        return new PerformanceScriptRecord(
            speakerRoleOrId: speaker,
            voiceProfile: VoiceProfile ?? "default",
            dialogueText: Text,
            emotionTag: Emotion ?? "neutral",
            speechRate: SpeechRate <= 0.01f ? 1.0f : SpeechRate,
            pitchScale: PitchScale <= 0.01f ? 1.0f : PitchScale,
            isSpatial3D: Spatial3D
        );
    }
}

public static class DirectorContractParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>
    /// Parses and sanitizes raw JSON string from Ollama, extracting directive records and performance scripts.
    /// Handles surrounding markdown blocks gracefully.
    /// </summary>
    public static bool TryParse(
        string rawJson,
        ulong currentMicroTick,
        out List<NarrativeDirectiveRecord> directives,
        out List<PerformanceScriptRecord> performances)
    {
        directives = new List<NarrativeDirectiveRecord>();
        performances = new List<PerformanceScriptRecord>();

        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return false;
        }

        string sanitized = CleanJsonString(rawJson);

        try
        {
            var dto = JsonSerializer.Deserialize<DirectorResponseDto>(sanitized, JsonOptions);
            if (dto == null)
            {
                return false;
            }

            // Extract performance scripts
            PerformanceScriptRecord mainPerformance = default;
            if (dto.PerformancePayload?.NarrationSegment != null && !string.IsNullOrWhiteSpace(dto.PerformancePayload.NarrationSegment.Text))
            {
                var script = dto.PerformancePayload.NarrationSegment.ToPerformanceScript();
                performances.Add(script);
                mainPerformance = script;
            }

            if (dto.PerformancePayload?.PawnDialogue != null && !string.IsNullOrWhiteSpace(dto.PerformancePayload.PawnDialogue.Text))
            {
                var script = dto.PerformancePayload.PawnDialogue.ToPerformanceScript();
                performances.Add(script);
                if (string.IsNullOrEmpty(mainPerformance.DialogueText))
                {
                    mainPerformance = script;
                }
            }

            // Extract sim directives
            if (dto.DirectorIntent?.ScheduledSimEvents != null)
            {
                for (int i = 0; i < dto.DirectorIntent.ScheduledSimEvents.Count; i++)
                {
                    var ev = dto.DirectorIntent.ScheduledSimEvents[i];
                    DirectiveKind kind = ParseDirectiveKind(ev.EventType);
                    ulong targetTick = currentMicroTick + ev.DelayTicks;

                    var record = new NarrativeDirectiveRecord(
                        kind: kind,
                        targetMicroTick: targetTick,
                        targetEntityId: ev.TargetEntityId,
                        parameterValue: ev.ParameterValue,
                        parameterKey: ev.ParameterKey ?? string.Empty,
                        performance: i == 0 ? mainPerformance : default
                    );

                    directives.Add(record);
                }
            }

            // If no explicit sim event was scheduled but we got narration, create an IncidentTrigger directive
            if (directives.Count == 0 && performances.Count > 0)
            {
                directives.Add(new NarrativeDirectiveRecord(
                    kind: DirectiveKind.IncidentTrigger,
                    targetMicroTick: currentMicroTick + 30,
                    targetEntityId: 0,
                    parameterValue: 0.0f,
                    parameterKey: dto.DirectorIntent?.NarrativeBeat ?? "NarrationBeat",
                    performance: mainPerformance
                ));
            }

            return directives.Count > 0 || performances.Count > 0;
        }
        catch
        {
            return false;
        }
    }

    private static DirectiveKind ParseDirectiveKind(string? eventType)
    {
        if (string.IsNullOrWhiteSpace(eventType)) return DirectiveKind.IncidentTrigger;

        return eventType.ToLowerInvariant() switch
        {
            "incidenttrigger" or "incident" or "raid" => DirectiveKind.IncidentTrigger,
            "tensionshift" or "tension" => DirectiveKind.TensionShift,
            "mentalbreaktrigger" or "mentalbreak" or "break" => DirectiveKind.MentalBreakTrigger,
            "weathershift" or "weather" => DirectiveKind.WeatherShift,
            "ecologyhazardtrigger" or "ecology" or "hazard" or "rain" => DirectiveKind.EcologyHazardTrigger,
            _ => DirectiveKind.IncidentTrigger
        };
    }

    private static string CleanJsonString(string text)
    {
        string trimmed = text.Trim();

        // Strip ```json and ```
        if (trimmed.StartsWith("```json", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed.Substring(7);
        }
        else if (trimmed.StartsWith("```", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed.Substring(3);
        }

        if (trimmed.EndsWith("```", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed.Substring(0, trimmed.Length - 3);
        }

        trimmed = trimmed.Trim();

        // Find outer curly braces
        int firstBrace = trimmed.IndexOf('{');
        int lastBrace = trimmed.LastIndexOf('}');

        if (firstBrace >= 0 && lastBrace > firstBrace)
        {
            trimmed = trimmed.Substring(firstBrace, lastBrace - firstBrace + 1);
        }

        return trimmed;
    }
}
