using System;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Chimera.Narrative;

/// <summary>
/// Asks a local Ollama model to say a composed colonist answer in the voice of the colonist.
/// The model output is untrusted: it must be JSON {"line": "..."}; the line becomes one line with no control
/// characters, and a line that is empty or too long is refused. When Ollama is offline, slow or wrong, the
/// result is null and the caller keeps the deterministic answer. Runs on a background task only.
/// </summary>
public sealed class ColonistDialogueHumanizer
{
    public const int MaxLineLength = 160; // UI bound: characters in one speech bubble line

    private const string SystemPrompt =
        "You speak for one dwarf colonist in a colony game. You get facts about the colonist and a plain answer. " +
        "Say the plain answer again as this colonist would say it: use the personality values for the tone. " +
        "Keep every fact. Do not add facts. Reply only with JSON: {\"line\": \"...\"}.";

    private readonly OllamaClient _client;
    private readonly TimeSpan _timeout;

    public ColonistDialogueHumanizer(OllamaClient client, TimeSpan timeout)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _timeout = timeout;
    }

    /// <summary>Returns the humanized line, or null when the deterministic answer must stay.</summary>
    public async Task<string?> HumanizeAsync(ColonistAnswer answer, string facts, string playerSentence, CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(_timeout);
        string prompt =
            $"Facts: {facts}\n" +
            $"The player said: {Sanitize(playerSentence) ?? string.Empty}\n" +
            $"Plain answer: {answer.Text}\n" +
            $"Write the answer in one or two short sentences, at most {MaxLineLength} characters.";
        string? raw = await _client.GenerateAsync(prompt, SystemPrompt, cts.Token).ConfigureAwait(false);
        return cts.IsCancellationRequested ? null : ParseLine(raw);
    }

    /// <summary>Reads {"line": "..."} from the model output and cleans the line. Returns null for bad output and for a line with "[" or "]".</summary>
    public static string? ParseLine(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("line", out var line)
                || line.ValueKind != JsonValueKind.String)
            {
                return null;
            }
            string? clean = Sanitize(line.GetString());
            // The chat log reads BBCode: a model line with "[" or "]" could change the markup of all later lines.
            return clean == null || clean.AsSpan().IndexOfAny('[', ']') >= 0 ? null : clean;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>One line: control characters become spaces, spaces collapse. Null when empty or longer than <see cref="MaxLineLength"/>.</summary>
    public static string? Sanitize(string? text)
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
        return clean.Length == 0 || clean.Length > MaxLineLength ? null : clean;
    }
}
