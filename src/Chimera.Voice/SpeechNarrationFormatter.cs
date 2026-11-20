using System;
using System.Text.RegularExpressions;

namespace Chimera.Voice;

/// <summary>
/// High-speed speech text normalizer preparing in-game dialogue, story chronicles, and pawn banter
/// for natural text-to-speech synthesis (Piper ONNX / SAPI / Ollama) without robotic artifacts.
/// Enforces audiobook formatting standards: strips emojis, markdown fences, URLs, and long IDs.
/// </summary>
public static class SpeechNarrationFormatter
{
    private static readonly Regex CodeFenceRegex = new(@"```[\s\S]*?```", RegexOptions.Compiled);
    private static readonly Regex InlineCodeRegex = new(@"`.*?`", RegexOptions.Compiled);
    private static readonly Regex UrlRegex = new(@"https?://\S+", RegexOptions.Compiled);
    private static readonly Regex DividerRegex = new(@"---[-]*", RegexOptions.Compiled);
    private static readonly Regex NonAsciiRegex = new(@"[^\u0000-\u007F]+", RegexOptions.Compiled);
    private static readonly Regex BracketedTagRegex = new(@"\[.*?\]", RegexOptions.Compiled);
    private static readonly Regex EntityIdHashRegex = new(@"#\d+", RegexOptions.Compiled);
    private static readonly Regex LongNumericIdRegex = new(@"\b\d{5,}\b", RegexOptions.Compiled);
    private static readonly Regex MultiSpaceRegex = new(@"\s{2,}", RegexOptions.Compiled);

    /// <summary>
    /// Normalizes raw dialogue text into smooth spoken prose.
    /// </summary>
    /// <param name="raw">Raw utterance containing gameplay tags, emojis, or markdown.</param>
    /// <returns>Clean, natural spoken sentence.</returns>
    public static string CleanSpeechForSynthesis(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        string clean = CodeFenceRegex.Replace(raw, string.Empty);
        clean = InlineCodeRegex.Replace(clean, string.Empty);
        clean = UrlRegex.Replace(clean, string.Empty);
        clean = DividerRegex.Replace(clean, string.Empty);
        clean = NonAsciiRegex.Replace(clean, string.Empty);
        clean = BracketedTagRegex.Replace(clean, string.Empty);
        clean = EntityIdHashRegex.Replace(clean, string.Empty);
        clean = LongNumericIdRegex.Replace(clean, string.Empty);
        clean = clean.Replace("\"", string.Empty).Trim();
        clean = MultiSpaceRegex.Replace(clean, " ");

        return clean;
    }
}
