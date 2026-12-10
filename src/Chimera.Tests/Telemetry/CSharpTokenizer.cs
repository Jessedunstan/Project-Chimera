using System.Collections.Generic;
using System.Text;

namespace Chimera.Tests.Telemetry;

/// <summary>
/// A small C# lexer for the honest feature audit. It returns identifier and punctuation tokens only.
/// It skips comments, string literals (normal, verbatim, interpolated and raw), character literals and preprocessor lines.
/// A name inside a comment or a string is therefore never a "use" of a type.
/// </summary>
internal static class CSharpTokenizer
{
    public readonly record struct Token(string Text, bool IsIdentifier);

    public static List<Token> Tokenize(string source)
    {
        var tokens = new List<Token>(source.Length / 4);
        int i = 0;
        int n = source.Length;
        bool atLineStart = true;

        while (i < n)
        {
            char c = source[i];

            if (c == '\n') { atLineStart = true; i++; continue; }
            if (char.IsWhiteSpace(c)) { i++; continue; }

            // Preprocessor line (#if, #region, #pragma ...): skip to the end of the line.
            if (c == '#' && atLineStart)
            {
                while (i < n && source[i] != '\n') i++;
                continue;
            }
            atLineStart = false;

            // Comments.
            if (c == '/' && i + 1 < n && source[i + 1] == '/')
            {
                while (i < n && source[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < n && source[i + 1] == '*')
            {
                int end = source.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                i = end < 0 ? n : end + 2;
                continue;
            }

            // String literals with a prefix: $"..", @"..", $@"..", @$"..", $$"""..""" and so on.
            if (c == '$' || c == '@' || c == '"')
            {
                int j = i;
                bool verbatim = false;
                bool interpolated = false;
                while (j < n && (source[j] == '$' || source[j] == '@'))
                {
                    if (source[j] == '@') verbatim = true;
                    if (source[j] == '$') interpolated = true;
                    j++;
                }
                if (j < n && source[j] == '"')
                {
                    i = SkipString(source, j, verbatim, interpolated);
                    continue;
                }
                if (c == '@' && j < n && IsIdentStart(source[j]))
                {
                    // Verbatim identifier such as @class: read it as a normal identifier.
                    i = j;
                    continue;
                }
            }

            // Character literal.
            if (c == '\'')
            {
                i++;
                while (i < n && source[i] != '\'')
                {
                    if (source[i] == '\\') i++;
                    i++;
                }
                i++;
                continue;
            }

            if (IsIdentStart(c))
            {
                int start = i;
                while (i < n && IsIdentPart(source[i])) i++;
                tokens.Add(new Token(source.Substring(start, i - start), true));
                continue;
            }

            if (char.IsDigit(c))
            {
                while (i < n && (char.IsLetterOrDigit(source[i]) || source[i] == '.' || source[i] == '_')) i++;
                continue;
            }

            // "=>" is one token, so that expression-bodied members are easy to find.
            if (c == '=' && i + 1 < n && source[i + 1] == '>')
            {
                tokens.Add(new Token("=>", false));
                i += 2;
                continue;
            }

            tokens.Add(new Token(c.ToString(), false));
            i++;
        }

        return tokens;
    }

    /// <summary>Returns the index after the end of the string literal that starts with the quote at <paramref name="quoteIndex"/>.</summary>
    /// <remarks>The code inside the holes of an interpolated string is skipped too (a conservative choice).</remarks>
    private static int SkipString(string s, int quoteIndex, bool verbatim, bool interpolated)
    {
        int n = s.Length;
        int quotes = 0;
        while (quoteIndex + quotes < n && s[quoteIndex + quotes] == '"') quotes++;

        if (quotes >= 3)
        {
            // Raw string literal: it ends at the same number of quotes.
            string close = new string('"', quotes);
            int end = s.IndexOf(close, quoteIndex + quotes, System.StringComparison.Ordinal);
            return end < 0 ? n : end + quotes;
        }
        if (quotes == 2 && !verbatim)
        {
            return quoteIndex + 2; // Empty string "".
        }

        int i = quoteIndex + 1;
        while (i < n)
        {
            char c = s[i];
            if (interpolated && c == '{')
            {
                if (i + 1 < n && s[i + 1] == '{') { i += 2; continue; }
                i = SkipInterpolationHole(s, i + 1);
                continue;
            }
            if (verbatim)
            {
                if (c == '"')
                {
                    if (i + 1 < n && s[i + 1] == '"') { i += 2; continue; }
                    return i + 1;
                }
            }
            else
            {
                if (c == '\\') { i += 2; continue; }
                if (c == '"') return i + 1;
                if (c == '\n') return i; // Broken literal: stop at the end of the line.
            }
            i++;
        }
        return n;
    }

    /// <summary>Skips the code of one interpolation hole and returns the index after its closing brace.</summary>
    private static int SkipInterpolationHole(string s, int i)
    {
        int n = s.Length;
        int depth = 1;
        while (i < n && depth > 0)
        {
            char c = s[i];
            if (c == '{') { depth++; i++; continue; }
            if (c == '}') { depth--; i++; continue; }
            if (c == '\'' )
            {
                i++;
                while (i < n && s[i] != '\'') { if (s[i] == '\\') i++; i++; }
                i++;
                continue;
            }
            if (c == '"' || ((c == '$' || c == '@') && i + 1 < n && (s[i + 1] == '"' || s[i + 1] == '$' || s[i + 1] == '@')))
            {
                int j = i;
                bool verbatim = false;
                bool interpolated = false;
                while (j < n && (s[j] == '$' || s[j] == '@'))
                {
                    if (s[j] == '@') verbatim = true;
                    if (s[j] == '$') interpolated = true;
                    j++;
                }
                i = SkipString(s, j, verbatim, interpolated);
                continue;
            }
            i++;
        }
        return i;
    }

    private static bool IsIdentStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsIdentPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>Test helper: joins the identifier tokens with spaces.</summary>
    public static string IdentifiersOf(string source)
    {
        var sb = new StringBuilder();
        foreach (Token t in Tokenize(source))
        {
            if (!t.IsIdentifier) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(t.Text);
        }
        return sb.ToString();
    }
}
