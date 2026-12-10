using System;
using Chimera.Core.Macro.History;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: /history prints the chronicle of the 2,000+ years before play from the era summaries of the generator.
/// </summary>
public partial class MainWorld
{
    /// <summary>
    /// /history prints the span, the realms that rose and fell, and up to 8 era lines. /history &lt;realm name&gt; prints the eras of that realm's line.
    /// The /history wars, artifacts, necromancer and spire subcommands stay with the dialogue handler.
    /// The generator data is built one time in _Ready on the main thread and never changes after, so the main thread can read it.
    /// </summary>
    private bool TryHandleHistoryCommand(string verb, string[] parts)
    {
        if (verb != "/history") return false;
        if (parts.Length > 1 && IsDialogueHistorySubcommand(parts[1])) return false;

        var lines = parts.Length > 1
            ? ChronicleHistoryText.BuildCivilizationChronicle(_chronicleGenerator, string.Join(' ', parts, 1, parts.Length - 1))
            : ChronicleHistoryText.BuildWorldChronicle(_chronicleGenerator);

        for (int i = 0; i < lines.Count; i++)
        {
            _commandChat?.AddLogMessage(i == 0 ? $"[color=#00e676]📜 {lines[i]}[/color]" : $"  {lines[i]}");
        }
        if (parts.Length == 1)
        {
            _commandChat?.AddLogMessage("[color=#80d8ff]Type /history <realm name> for the eras of one realm line.[/color]");
        }
        return true;
    }

    private static bool IsDialogueHistorySubcommand(string word) =>
        word.Equals("wars", StringComparison.OrdinalIgnoreCase) ||
        word.Equals("artifacts", StringComparison.OrdinalIgnoreCase) ||
        word.Equals("necromancer", StringComparison.OrdinalIgnoreCase) ||
        word.Equals("spire", StringComparison.OrdinalIgnoreCase);
}
