using System;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Chimera.Core.Possession;

namespace Chimera.Narrative;

/// <summary>
/// Read-only presentation/log record of an NPC's spoken post-hoc justification (REQ-ORB-14).
/// Only the recorded utterance is stored here; LLM prose never drives or mutates <c>Chimera.Core</c> simulation state.
/// </summary>
public readonly record struct RecordedUtterance(
    ulong TraceId,
    ulong EntityId,
    string SpeakerName,
    BiologicalImperativeKind UnderlyingImperative,
    NpcActionKind ActionKind,
    string UtteranceText,
    bool UsedLlm);

/// <summary>
/// Crosses the <c>GoalToJustification</c> boundary (REQ-ORB-14):
/// Takes a read-only <see cref="GoalToJustificationRequest"/> produced deterministically by
/// <see cref="BiologicalImperativeTraceEngine"/> in <c>Chimera.Core</c>, optionally queries local Ollama
/// for a character-voiced post-hoc rationalization, and falls back deterministically if Ollama is offline.
/// Never returns mutations to simulation state.
/// </summary>
public sealed class PostHocJustificationHumanizer
{
    public const int MaxUtteranceLength = 180;

    private const string SystemPrompt =
        "You roleplay an NPC in a simulation game explaining why you just performed a physical action. " +
        "Your action was actually caused by the deterministic Biological Imperative or Goal provided, " +
        "but human-like NPCs rationalize their behavior post-hoc in natural speech (e.g. claiming " +
        "'because I didn't want anyone to get hurt' when taking a bucket during a fire, or hiding an addiction/plot). " +
        "Reply ONLY with valid JSON: {\"utterance\": \"...\"}. Keep it under 160 characters, no brackets [ or ].";

    private readonly OllamaClient? _client;
    private readonly TimeSpan _timeout;

    public PostHocJustificationHumanizer(OllamaClient? client = null, TimeSpan? timeout = null)
    {
        _client = client;
        _timeout = timeout ?? TimeSpan.FromSeconds(4);
    }

    public async Task<RecordedUtterance> GeneratePostHocJustificationAsync(
        GoalToJustificationRequest request,
        string speakerName,
        CancellationToken cancellationToken = default)
    {
        string deterministicFallback = ComposeDeterministicFallback(in request);
        if (_client == null)
        {
            return new RecordedUtterance(
                request.TraceId,
                request.EntityId,
                speakerName,
                request.Imperative,
                request.ActionKind,
                deterministicFallback,
                UsedLlm: false);
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_timeout);

            string prompt = BuildPrompt(in request, speakerName);
            string? raw = await _client.GenerateAsync(prompt, SystemPrompt, cts.Token).ConfigureAwait(false);
            string? parsed = cts.IsCancellationRequested ? null : ParseUtterance(raw);
            if (!string.IsNullOrEmpty(parsed))
            {
                return new RecordedUtterance(
                    request.TraceId,
                    request.EntityId,
                    speakerName,
                    request.Imperative,
                    request.ActionKind,
                    parsed,
                    UsedLlm: true);
            }
        }
        catch
        {
            // Fall through cleanly to deterministic justification
        }

        return new RecordedUtterance(
            request.TraceId,
            request.EntityId,
            speakerName,
            request.Imperative,
            request.ActionKind,
            deterministicFallback,
            UsedLlm: false);
    }

    public static string ComposeDeterministicFallback(in GoalToJustificationRequest request)
    {
        if (request.ActionKind == NpcActionKind.TakeBucketDuringFire ||
            (request.FireHazardActive && request.Imperative == BiologicalImperativeKind.HazardMitigation))
        {
            return "I grabbed that bucket because I didn't want anyone to get hurt in the fire.";
        }

        if (request.IsAddictionDriven ||
            request.Imperative is BiologicalImperativeKind.AddictionCraving or BiologicalImperativeKind.WithdrawalRelief)
        {
            return "My hands were just stiff from the cavern chill—I only needed a quick tonic to steady myself.";
        }

        if (request.IsConspiracyDriven || request.Imperative == BiologicalImperativeKind.ConspiracyDirective)
        {
            return request.ConspiracyGoal switch
            {
                ConspiracyGoalKind.CastlePoisoning => "I was only checking the castle larder for spoiled grain, nothing more.",
                ConspiracyGoalKind.GoblinRaid => "Just scouting the outer ridge—someone has to watch the perimeter.",
                ConspiracyGoalKind.SabotageStockpile => "Rearranging the crates so the damp won't ruin our tools.",
                _ => "Merely attending to private colony business; no cause for alarm."
            };
        }

        return request.Imperative switch
        {
            BiologicalImperativeKind.SurvivalHunger => "A dwarf cannot swing a pick on an empty stomach, so I went to eat.",
            BiologicalImperativeKind.SurvivalRest => "My eyes were closing on their own; I had to lie down before I collapsed.",
            BiologicalImperativeKind.SurvivalSafety => "I heard danger shifting in the dark and moved somewhere safer.",
            BiologicalImperativeKind.PainAvoidance => "That wound was throbbing—I couldn't keep working until I eased it.",
            BiologicalImperativeKind.EmpathyAid => "Someone nearby looked badly off, so I went over to lend a hand.",
            BiologicalImperativeKind.CuriosityExploration => "Something unusual caught my eye down the tunnel and I wanted a closer look.",
            BiologicalImperativeKind.ComfortSeeking => "Every joint was aching from the stone; I needed a moment of warmth.",
            BiologicalImperativeKind.RitualConformity => "Tradition keeps the deep quiet—I felt bound to observe the rite.",
            _ => "It seemed the right thing to do at the moment."
        };
    }

    public static string BuildPrompt(in GoalToJustificationRequest request, string speakerName)
    {
        return string.Format(
            CultureInfo.InvariantCulture,
            "Speaker={0}; Action={1}; UnderlyingImperative={2}; BrainWant={3}; Job={4}; DriveIntensity={5:F2}; FireActive={6}; AddictionDriven={7}; ConspiracyDriven={8}.\n" +
            "Explain in one short first-person sentence why {0} did {1}.",
            speakerName,
            request.ActionKind,
            request.Imperative,
            request.BrainWant,
            request.JobKind,
            request.DriveIntensity01,
            request.FireHazardActive ? "yes" : "no",
            request.IsAddictionDriven ? "yes" : "no",
            request.IsConspiracyDriven ? "yes" : "no");
    }

    public static string? ParseUtterance(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("utterance", out JsonElement val) ||
                val.ValueKind != JsonValueKind.String)
            {
                return null;
            }
            string? clean = Sanitize(val.GetString());
            return clean == null || clean.AsSpan().IndexOfAny('[', ']') >= 0 ? null : clean;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Sanitize(string? text)
    {
        if (text == null) return null;
        var sb = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text)
        {
            bool isSpace = char.IsWhiteSpace(c) || char.IsControl(c);
            if (isSpace)
            {
                if (!space && sb.Length > 0) sb.Append(' ');
                space = true;
            }
            else
            {
                sb.Append(c);
                space = false;
            }
        }
        string clean = sb.ToString().Trim();
        return clean.Length == 0 || clean.Length > MaxUtteranceLength ? null : clean;
    }
}
