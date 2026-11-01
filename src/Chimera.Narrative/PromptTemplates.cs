using System;
using System.Text;
using Chimera.Core.Director;

namespace Chimera.Narrative;

/// <summary>
/// Structured prompt templates formatting Chimera.Core simulation telemetry digests
/// into high-density, hallucination-resistant LLM context prompts for local Ollama models.
/// </summary>
public static class PromptTemplates
{
    public const string DefaultSystemPrompt = 
@"You are the Omniscient AI Storyteller and Narrative Director of Project Chimera (a simulation combining Dwarf Fortress geology/combat, RimWorld psychology, Rain World ecology, and Minecraft voxel mechanics).
Your task is to analyze simulation telemetry, assess dramatic pacing, and issue appropriate simulation directives accompanied by evocative spoken narration or dialogue.

You MUST respond strictly with a valid JSON object matching the following schema without any extra conversational filler:
{
  ""director_intent"": {
    ""narrative_beat"": ""string (e.g. IncitingIncident, TensionClimax, QuietRespite)"",
    ""target_tension_delta"": 0.0,
    ""scheduled_sim_events"": [
      {
        ""event_type"": ""IncidentTrigger | TensionShift | MentalBreakTrigger | WeatherShift | EcologyHazardTrigger"",
        ""target_entity_id"": 0,
        ""parameter_key"": ""string (e.g. HostileRaid, DiluvianDeluge, BerserkBreak)"",
        ""parameter_value"": 1.0,
        ""delay_ticks"": 60
      }
    ]
  },
  ""performance_payload"": {
    ""narration_segment"": {
      ""speaker_role"": ""OmniscientNarrator"",
      ""voice_profile"": ""dark_poetic_narrator"",
      ""text"": ""1-2 evocative, poetic sentences describing the world event"",
      ""emotion"": ""tense | melancholic | ominous | neutral | triumphant"",
      ""speech_rate"": 0.95,
      ""pitch_scale"": 0.95
    },
    ""pawn_dialogue"": {
      ""speaker_id"": ""pawn_name_or_id"",
      ""voice_profile"": ""pawn_accent"",
      ""text"": ""Optional short spoken line by a focal pawn"",
      ""emotion"": ""despairing | furious | fearful | weary"",
      ""speech_rate"": 1.0,
      ""spatial_3d"": true
    }
  }
}";

    /// <summary>
    /// Builds a compact, high-density context prompt from a SimTelemetrySnapshot.
    /// </summary>
    public static string BuildTelemetryPrompt(SimTelemetrySnapshot snapshot)
    {
        var sb = new StringBuilder(1024);

        ulong day = snapshot.MicroTickIndex / TensionCurveModel.TicksPerDay + 1;
        ulong hour = (snapshot.MicroTickIndex % TensionCurveModel.TicksPerDay) / TensionCurveModel.TicksPerHour;
        float tempC = snapshot.AmbientTemperatureK - 273.15f;

        sb.AppendLine("=== CHIMERA SIMULATION TELEMETRY DIGEST ===");
        sb.AppendLine($"- MicroTick: {snapshot.MicroTickIndex} (Day {day}, {hour:D2}:00)");
        sb.AppendLine($"- Pacing Arc: {snapshot.CurrentArcName}");
        sb.AppendLine($"- Dramatic Tension Slider: {snapshot.AggregateTensionSlider:F2} / 1.00");
        sb.AppendLine($"- Threat Points Budget: {snapshot.ThreatPointsBudget:F0}");
        sb.AppendLine($"- Ambient Temp: {tempC:F1}°C ({snapshot.AmbientTemperatureK:F1} K)");
        sb.AppendLine($"- Weather Intensity: {snapshot.WeatherIntensity:F2}");

        sb.AppendLine("\n[Focal Pawns]");
        if (snapshot.FocalPawns.Count == 0)
        {
            sb.AppendLine("- No focal pawns actively tracked.");
        }
        else
        {
            for (int i = 0; i < snapshot.FocalPawns.Count; i++)
            {
                var p = snapshot.FocalPawns[i];
                string breakTag = p.MentalBreakImminent ? " [CRITICAL: MENTAL BREAK IMMINENT]" : string.Empty;
                sb.AppendLine($"- Pawn #{p.PawnId} '{p.Name}': Mood={p.MoodSlider:F2}, Health={p.HealthPercentage:P0}, Move={p.MovingCapacity:P0}{breakTag}");
                if (!string.IsNullOrEmpty(p.DominantThought))
                {
                    sb.AppendLine($"  Dominant Thought: {p.DominantThought}");
                }
            }
        }

        sb.AppendLine("\n[Recent Chronicle Events]");
        if (snapshot.RecentLedgerEvents.Count == 0)
        {
            sb.AppendLine("- Quiet period. No major incidents recorded.");
        }
        else
        {
            for (int i = 0; i < snapshot.RecentLedgerEvents.Count; i++)
            {
                sb.AppendLine($"- {snapshot.RecentLedgerEvents[i]}");
            }
        }

        sb.AppendLine("\nDIRECTIVE: Evaluate current dramatic pacing and output the JSON narrative payload.");
        return sb.ToString();
    }
}
