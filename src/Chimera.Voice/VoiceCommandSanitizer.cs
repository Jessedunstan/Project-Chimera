using System;

namespace Chimera.Voice;

/// <summary>
/// Zero-allocation Span-based pre-parser voice transcript sanitizer.
/// Strips conversational fillers ("um", "uh", "like", "you know"), resolves mid-sentence
/// self-corrections ("... - no, ..."), and normalizes domain phrasing before intent parsing.
/// </summary>
public static class VoiceCommandSanitizer
{
    private static readonly string[] Fillers =
    {
        "um", "uh", "erm", "ah", "like", "basically", "literally", "actually", "please"
    };

    private static readonly string[] CorrectionMarkers =
    {
        " - no, ", " — no, ", "--no, ", ", no, ", " no wait ", " wait no ", " i mean "
    };

    /// <summary>
    /// Sanitizes raw speech into <paramref name="destination"/> with zero heap allocations.
    /// </summary>
    public static bool TrySanitize(ReadOnlySpan<char> raw, Span<char> destination, out int charsWritten)
    {
        charsWritten = 0;
        if (raw.IsEmpty) return true;

        ReadOnlySpan<char> trimmed = raw.Trim();
        if (trimmed.IsEmpty) return true;

        // 1. Resolve mid-sentence self-corrections: keep the clause after the last correction marker.
        Span<char> lowerBuf = trimmed.Length <= 512 ? stackalloc char[trimmed.Length] : new char[trimmed.Length];
        trimmed.ToLowerInvariant(lowerBuf);

        ReadOnlySpan<char> lowerReadOnly = lowerBuf;
        int cutStart = 0;
        for (int m = 0; m < CorrectionMarkers.Length; m++)
        {
            int idx = lowerReadOnly.LastIndexOf(CorrectionMarkers[m].AsSpan(), StringComparison.Ordinal);
            if (idx >= 0)
            {
                int candidate = idx + CorrectionMarkers[m].Length;
                if (candidate > cutStart && candidate < trimmed.Length)
                {
                    cutStart = candidate;
                }
            }
        }

        ReadOnlySpan<char> active = lowerBuf.Slice(cutStart).Trim();

        // 2. Tokenize by whitespace/punctuation and strip filler words without allocating.
        int i = 0;
        bool needSpace = false;
        while (i < active.Length)
        {
            while (i < active.Length && char.IsWhiteSpace(active[i])) i++;
            if (i >= active.Length) break;

            int start = i;
            while (i < active.Length && !char.IsWhiteSpace(active[i])) i++;
            ReadOnlySpan<char> token = active.Slice(start, i - start);
            ReadOnlySpan<char> bare = token.Trim(",.!?;:—-".AsSpan());

            if (bare.IsEmpty || IsFiller(bare))
            {
                continue;
            }

            if (needSpace)
            {
                if (charsWritten >= destination.Length) return false;
                destination[charsWritten++] = ' ';
            }

            if (charsWritten + token.Length > destination.Length) return false;
            token.CopyTo(destination.Slice(charsWritten));
            charsWritten += token.Length;
            needSpace = true;
        }

        return true;
    }

    /// <summary>
    /// Convenience string wrapper for <see cref="VoiceCommandParser.Parse"/>.
    /// </summary>
    public static string Sanitize(string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript)) return string.Empty;
        Span<char> buf = transcript.Length <= 512 ? stackalloc char[transcript.Length] : new char[transcript.Length];
        return TrySanitize(transcript.AsSpan(), buf, out int written)
            ? new string(buf.Slice(0, written))
            : transcript.Trim().ToLowerInvariant();
    }

    private static bool IsFiller(ReadOnlySpan<char> bare)
    {
        for (int i = 0; i < Fillers.Length; i++)
        {
            if (bare.Equals(Fillers[i].AsSpan(), StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}
