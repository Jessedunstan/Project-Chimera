using System;

namespace Chimera.Voice;

/// <summary>
/// Zero-allocation pre-parser transcript cleaner.
/// Strips conversational fillers ("um", "uh", "like", "er", "ah"), resolves mid-sentence self-corrections
/// ("no wait", "actually", "scratch that", "i mean", "—no,", ", no,"), and normalizes domain tokens
/// against <see cref="VoiceDomainDictionary"/> using stack/scratch <see cref="Span{T}"/> buffers.
/// </summary>
public sealed class VoiceTranscriptCleaner
{
    public const int DefaultBufferCapacity = 512;
    private const int MaxTokens = 128;

    private struct CleanToken
    {
        public int Start;
        public int Length;
        public bool IsNumber;
        public bool HasLeadingBreak;
        public bool HasLeadingDash;
        public bool HasTrailingComma;
    }

    private readonly VoiceDomainDictionary _dictionary;
    private readonly char[] _fallbackScratch = new char[2048];

    public static VoiceTranscriptCleaner Default { get; } = new(VoiceDomainDictionary.Default);

    public VoiceTranscriptCleaner(VoiceDomainDictionary? dictionary = null)
    {
        _dictionary = dictionary ?? VoiceDomainDictionary.Default;
    }

    /// <summary>
    /// Cleans <paramref name="input"/> into <paramref name="destination"/> with zero heap allocations.
    /// Returns the number of characters written to <paramref name="destination"/>.
    /// </summary>
    public int CleanInto(ReadOnlySpan<char> input, Span<char> destination)
    {
        if (input.IsEmpty || destination.IsEmpty)
        {
            return 0;
        }

        Span<char> lowerWork = input.Length <= DefaultBufferCapacity
            ? stackalloc char[DefaultBufferCapacity]
            : (input.Length <= _fallbackScratch.Length
                ? _fallbackScratch.AsSpan(0, input.Length)
                : throw new ArgumentException($"Transcript exceeds max buffer length ({_fallbackScratch.Length}).", nameof(input)));

        Span<CleanToken> tokens = stackalloc CleanToken[MaxTokens];
        int tokenCount = TokenizeAndLower(input, lowerWork, tokens);
        if (tokenCount == 0)
        {
            return 0;
        }

        StripFillers(lowerWork, tokens, ref tokenCount);
        if (tokenCount == 0)
        {
            return 0;
        }

        ResolveSelfCorrections(lowerWork, tokens, ref tokenCount);
        if (tokenCount == 0)
        {
            return 0;
        }

        return EmitNormalized(lowerWork, tokens[..tokenCount], destination);
    }

    /// <summary>
    /// Convenience wrapper returning a cleaned <see cref="string"/> for non-hot-path callers.
    /// </summary>
    public string Clean(string? transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            return string.Empty;
        }

        Span<char> buffer = transcript.Length <= DefaultBufferCapacity
            ? stackalloc char[DefaultBufferCapacity]
            : new char[transcript.Length + 64];

        int written = CleanInto(transcript.AsSpan(), buffer);
        return written == 0 ? string.Empty : new string(buffer[..written]);
    }

    private static int TokenizeAndLower(ReadOnlySpan<char> input, Span<char> lowerWork, Span<CleanToken> tokens)
    {
        int count = 0;
        int i = 0;
        bool pendingBreak = false;
        bool pendingDash = false;

        while (i < input.Length && count < tokens.Length)
        {
            char c = input[i];

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c is ',' or ';' or '!' or '?' or '.')
            {
                if (count > 0 && c is ',' or ';')
                {
                    tokens[count - 1].HasTrailingComma = true;
                }
                if (c is ',' or ';')
                {
                    pendingBreak = true;
                }
                i++;
                continue;
            }

            // Em-dash, en-dash, or hyphen not introducing a negative number
            if (c is '\u2014' or '\u2013')
            {
                pendingBreak = true;
                pendingDash = true;
                i++;
                continue;
            }

            if (c == '-')
            {
                // Double hyphen "--" is a dash break
                if (i + 1 < input.Length && input[i + 1] == '-')
                {
                    pendingBreak = true;
                    pendingDash = true;
                    while (i < input.Length && input[i] == '-') i++;
                    continue;
                }

                // Negative number "-12"
                if (i + 1 < input.Length && char.IsDigit(input[i + 1]))
                {
                    int numStart = i;
                    lowerWork[i] = '-';
                    i++;
                    while (i < input.Length && char.IsDigit(input[i]))
                    {
                        lowerWork[i] = input[i];
                        i++;
                    }
                    tokens[count++] = new CleanToken
                    {
                        Start = numStart,
                        Length = i - numStart,
                        IsNumber = true,
                        HasLeadingBreak = pendingBreak,
                        HasLeadingDash = pendingDash
                    };
                    pendingBreak = false;
                    pendingDash = false;
                    continue;
                }

                // Single hyphen "-no," acts as a dash break; otherwise acts as a compound separator
                if (IsHyphenFollowedByNoCorrection(input, i + 1))
                {
                    pendingBreak = true;
                    pendingDash = true;
                }
                i++;
                continue;
            }

            if (!IsTokenChar(c))
            {
                i++;
                continue;
            }

            int start = i;
            bool allDigits = true;
            while (i < input.Length && IsTokenChar(input[i]))
            {
                char ch = input[i];
                if (!char.IsDigit(ch)) allDigits = false;
                lowerWork[i] = char.ToLowerInvariant(ch);
                i++;
            }

            bool trailingComma = false;
            if (i < input.Length && input[i] is ',' or ';')
            {
                trailingComma = true;
            }

            tokens[count++] = new CleanToken
            {
                Start = start,
                Length = i - start,
                IsNumber = allDigits,
                HasLeadingBreak = pendingBreak,
                HasLeadingDash = pendingDash,
                HasTrailingComma = trailingComma
            };
            pendingBreak = false;
            pendingDash = false;
        }

        return count;
    }

    private static bool IsHyphenFollowedByNoCorrection(ReadOnlySpan<char> input, int afterHyphen)
    {
        if (afterHyphen + 2 > input.Length) return false;
        if (char.ToLowerInvariant(input[afterHyphen]) != 'n' || char.ToLowerInvariant(input[afterHyphen + 1]) != 'o')
        {
            return false;
        }
        if (afterHyphen + 2 == input.Length) return true;
        char next = input[afterHyphen + 2];
        return next == ',' || char.IsWhiteSpace(next);
    }

    private static bool IsTokenChar(char c) => char.IsLetterOrDigit(c) || c == '\'' || c == '_';

    private static void StripFillers(ReadOnlySpan<char> lowerWork, Span<CleanToken> tokens, ref int count)
    {
        int write = 0;
        bool carryBreak = false;
        bool carryDash = false;

        for (int read = 0; read < count; read++)
        {
            ReadOnlySpan<char> tok = lowerWork.Slice(tokens[read].Start, tokens[read].Length);
            if (!tokens[read].IsNumber && IsFiller(tok))
            {
                carryBreak |= tokens[read].HasLeadingBreak;
                carryDash |= tokens[read].HasLeadingDash;
                continue;
            }

            tokens[write] = tokens[read];
            if (carryBreak)
            {
                tokens[write].HasLeadingBreak = true;
                carryBreak = false;
            }
            if (carryDash)
            {
                tokens[write].HasLeadingDash = true;
                carryDash = false;
            }
            write++;
        }

        count = write;
    }

    private static bool IsFiller(ReadOnlySpan<char> tok) =>
        tok.SequenceEqual("um")
        || tok.SequenceEqual("umm")
        || tok.SequenceEqual("uh")
        || tok.SequenceEqual("uhh")
        || tok.SequenceEqual("uhm")
        || tok.SequenceEqual("like")
        || tok.SequenceEqual("er")
        || tok.SequenceEqual("erm")
        || tok.SequenceEqual("ah")
        || tok.SequenceEqual("ahh");

    private static void ResolveSelfCorrections(ReadOnlySpan<char> lowerWork, Span<CleanToken> tokens, ref int count)
    {
        int i = 0;
        while (i < count)
        {
            int markerLen = MatchCorrectionMarker(lowerWork, tokens, count, i);
            if (markerLen == 0)
            {
                i++;
                continue;
            }

            int rightStart = i + markerLen;
            int rightCount = count - rightStart;

            if (i == 0)
            {
                // Leading marker (e.g. "actually mine granite", "no wait dig east")
                ShiftLeft(tokens, rightStart, rightCount, 0);
                count = rightCount;
                i = 0;
                continue;
            }

            if (rightCount <= 0)
            {
                // Trailing abort (e.g. "dig north scratch that")
                count = 0;
                return;
            }

            int keepLeft = DetermineKeptLeftTokens(lowerWork, tokens, i, rightStart);
            ShiftLeft(tokens, rightStart, rightCount, keepLeft);
            count = keepLeft + rightCount;
            i = 0;
        }
    }

    private static int MatchCorrectionMarker(ReadOnlySpan<char> lowerWork, ReadOnlySpan<CleanToken> tokens, int count, int i)
    {
        ReadOnlySpan<char> tok0 = lowerWork.Slice(tokens[i].Start, tokens[i].Length);

        if (i + 1 < count)
        {
            ReadOnlySpan<char> tok1 = lowerWork.Slice(tokens[i + 1].Start, tokens[i + 1].Length);
            if ((tok0.SequenceEqual("no") && tok1.SequenceEqual("wait"))
                || (tok0.SequenceEqual("scratch") && tok1.SequenceEqual("that"))
                || (tok0.SequenceEqual("i") && tok1.SequenceEqual("mean")))
            {
                return 2;
            }
        }

        if (tok0.SequenceEqual("actually"))
        {
            return 1;
        }

        if (tok0.SequenceEqual("no"))
        {
            bool explicitPunctuatedNo = (tokens[i].HasLeadingBreak && tokens[i].HasTrailingComma)
                || tokens[i].HasLeadingDash
                || (i == 0 && tokens[i].HasTrailingComma);
            if (explicitPunctuatedNo)
            {
                return 1;
            }
        }

        return 0;
    }

    private static int DetermineKeptLeftTokens(ReadOnlySpan<char> lowerWork, ReadOnlySpan<CleanToken> tokens, int leftCount, int rightStart)
    {
        ReadOnlySpan<char> rightFirst = lowerWork.Slice(tokens[rightStart].Start, tokens[rightStart].Length);

        // If the replacement starts with an action verb, it replaces the entire preceding clause.
        if (IsClauseVerb(rightFirst))
        {
            return 0;
        }

        // If the replacement starts with a determiner or preposition that appears in the left clause
        // (e.g. "build [a] wall —no, [a] door" or "go to [the] forge , no, [the] shelter"),
        // splice at that matching anchor token.
        if (IsAnchorWord(rightFirst))
        {
            for (int k = leftCount - 1; k >= 0; k--)
            {
                ReadOnlySpan<char> leftTok = lowerWork.Slice(tokens[k].Start, tokens[k].Length);
                if (leftTok.SequenceEqual(rightFirst))
                {
                    return k;
                }
            }
        }

        // If the left clause begins with an action verb (e.g. "build wall—no, door", "mine granite no wait iron"),
        // preserve the leading verb (and immediate preposition if not repeated by rightFirst).
        ReadOnlySpan<char> leftFirst = lowerWork.Slice(tokens[0].Start, tokens[0].Length);
        if (IsClauseVerb(leftFirst))
        {
            if (leftCount >= 2)
            {
                ReadOnlySpan<char> leftSecond = lowerWork.Slice(tokens[1].Start, tokens[1].Length);
                if (IsPreposition(leftSecond) && !IsPreposition(rightFirst))
                {
                    return 2;
                }
            }
            return 1;
        }

        return 0;
    }

    private static void ShiftLeft(Span<CleanToken> tokens, int srcIndex, int length, int dstIndex)
    {
        if (srcIndex == dstIndex || length <= 0) return;
        for (int k = 0; k < length; k++)
        {
            tokens[dstIndex + k] = tokens[srcIndex + k];
        }
    }

    private int EmitNormalized(ReadOnlySpan<char> lowerWork, ReadOnlySpan<CleanToken> tokens, Span<char> destination)
    {
        int written = 0;
        int i = 0;

        while (i < tokens.Length)
        {
            ReadOnlySpan<char> tok0 = lowerWork.Slice(tokens[i].Start, tokens[i].Length);

            if (i + 1 < tokens.Length && !tokens[i].IsNumber && !tokens[i + 1].IsNumber)
            {
                ReadOnlySpan<char> tok1 = lowerWork.Slice(tokens[i + 1].Start, tokens[i + 1].Length);
                if (_dictionary.TryNormalizePair(tok0, tok1, out ReadOnlySpan<char> pairCanonical))
                {
                    AppendToken(pairCanonical, destination, ref written);
                    i += 2;
                    continue;
                }
            }

            if (!tokens[i].IsNumber && _dictionary.TryNormalizeToken(tok0, out ReadOnlySpan<char> singleCanonical))
            {
                AppendToken(singleCanonical, destination, ref written);
                i++;
                continue;
            }

            AppendTokenReplacingUnderscores(tok0, destination, ref written);
            i++;
        }

        return written;
    }

    private static void AppendToken(ReadOnlySpan<char> text, Span<char> destination, ref int written)
    {
        if (text.IsEmpty) return;

        if (written > 0)
        {
            if (written >= destination.Length) return;
            destination[written++] = ' ';
        }

        int copyLen = Math.Min(text.Length, destination.Length - written);
        text[..copyLen].CopyTo(destination[written..]);
        written += copyLen;
    }

    private static void AppendTokenReplacingUnderscores(ReadOnlySpan<char> text, Span<char> destination, ref int written)
    {
        if (text.IsEmpty) return;

        if (written > 0)
        {
            if (written >= destination.Length) return;
            destination[written++] = ' ';
        }

        for (int i = 0; i < text.Length && written < destination.Length; i++)
        {
            char c = text[i];
            destination[written++] = c == '_' ? ' ' : c;
        }
    }

    private static bool IsAnchorWord(ReadOnlySpan<char> tok) =>
        tok.SequenceEqual("a")
        || tok.SequenceEqual("an")
        || tok.SequenceEqual("the")
        || tok.SequenceEqual("my")
        || tok.SequenceEqual("some")
        || IsPreposition(tok);

    private static bool IsPreposition(ReadOnlySpan<char> tok) =>
        tok.SequenceEqual("to")
        || tok.SequenceEqual("at")
        || tok.SequenceEqual("into")
        || tok.SequenceEqual("on")
        || tok.SequenceEqual("in")
        || tok.SequenceEqual("for")
        || tok.SequenceEqual("with");

    private static bool IsClauseVerb(ReadOnlySpan<char> tok) =>
        tok.SequenceEqual("mine")
        || tok.SequenceEqual("dig")
        || tok.SequenceEqual("excavate")
        || tok.SequenceEqual("tunnel")
        || tok.SequenceEqual("quarry")
        || tok.SequenceEqual("chip")
        || tok.SequenceEqual("carve")
        || tok.SequenceEqual("build")
        || tok.SequenceEqual("construct")
        || tok.SequenceEqual("place")
        || tok.SequenceEqual("fortify")
        || tok.SequenceEqual("make")
        || tok.SequenceEqual("erect")
        || tok.SequenceEqual("raise")
        || tok.SequenceEqual("plan")
        || tok.SequenceEqual("blueprint")
        || tok.SequenceEqual("design")
        || tok.SequenceEqual("plant")
        || tok.SequenceEqual("sow")
        || tok.SequenceEqual("hone")
        || tok.SequenceEqual("sharpen")
        || tok.SequenceEqual("reforge")
        || tok.SequenceEqual("repair")
        || tok.SequenceEqual("restore")
        || tok.SequenceEqual("retreat")
        || tok.SequenceEqual("evacuate")
        || tok.SequenceEqual("draft")
        || tok.SequenceEqual("undraft")
        || tok.SequenceEqual("release")
        || tok.SequenceEqual("conscript")
        || tok.SequenceEqual("arm")
        || tok.SequenceEqual("attack")
        || tok.SequenceEqual("kill")
        || tok.SequenceEqual("strike")
        || tok.SequenceEqual("engage")
        || tok.SequenceEqual("go")
        || tok.SequenceEqual("goto")
        || tok.SequenceEqual("walk")
        || tok.SequenceEqual("travel")
        || tok.SequenceEqual("teleport")
        || tok.SequenceEqual("tp")
        || tok.SequenceEqual("take")
        || tok.SequenceEqual("bring")
        || tok.SequenceEqual("run")
        || tok.SequenceEqual("move")
        || tok.SequenceEqual("fly")
        || tok.SequenceEqual("visit")
        || tok.SequenceEqual("return")
        || tok.SequenceEqual("equip")
        || tok.SequenceEqual("hold")
        || tok.SequenceEqual("wield")
        || tok.SequenceEqual("grab")
        || tok.SequenceEqual("use")
        || tok.SequenceEqual("draw")
        || tok.SequenceEqual("ready")
        || tok.SequenceEqual("switch")
        || tok.SequenceEqual("select")
        || tok.SequenceEqual("pick")
        || tok.SequenceEqual("give")
        || tok.SequenceEqual("spawn")
        || tok.SequenceEqual("add")
        || tok.SequenceEqual("stock")
        || tok.SequenceEqual("deposit")
        || tok.SequenceEqual("supply")
        || tok.SequenceEqual("fetch")
        || tok.SequenceEqual("provide")
        || tok.SequenceEqual("put")
        || tok.SequenceEqual("tell")
        || tok.SequenceEqual("ask")
        || tok.SequenceEqual("order")
        || tok.SequenceEqual("command")
        || tok.SequenceEqual("instruct")
        || tok.SequenceEqual("show")
        || tok.SequenceEqual("check")
        || tok.SequenceEqual("look")
        || tok.SequenceEqual("report")
        || tok.SequenceEqual("pledge")
        || tok.SequenceEqual("swear")
        || tok.SequenceEqual("mute")
        || tok.SequenceEqual("unmute")
        || tok.SequenceEqual("silence")
        || tok.SequenceEqual("toggle")
        || tok.SequenceEqual("next")
        || tok.SequenceEqual("skip")
        || tok.SequenceEqual("change");
}
