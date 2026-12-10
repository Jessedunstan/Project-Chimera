using System.Text;

namespace Chimera.Narrative;

/// <summary>Makes text safe to show in a BBCode label (the Command Chat log).</summary>
public static class ChatMarkup
{
    /// <summary>Shows "[" and "]" as text: "[" becomes "[lb]" and "]" becomes "[rb]". Other text does not change.</summary>
    public static string EscapeBbcode(string text)
    {
        if (text.AsSpan().IndexOfAny('[', ']') < 0) return text;
        var sb = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            if (c == '[') sb.Append("[lb]");
            else if (c == ']') sb.Append("[rb]");
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
