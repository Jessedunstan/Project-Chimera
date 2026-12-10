using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Chimera.Tests;

/// <summary>
/// The Godot class MainWorld is one partial class in many files: MainWorld.cs and MainWorld.&lt;Area&gt;.cs.
/// A test that reads the source text of MainWorld must read all of these files, not only MainWorld.cs.
/// </summary>
internal static class MainWorldSource
{
    /// <summary>
    /// Returns the text of MainWorld.cs and of all MainWorld.*.cs files in the same folder as one string.
    /// MainWorld.cs is first; the other files follow in ordinal name order.
    /// </summary>
    public static string ReadAll(string mainWorldCsPath)
    {
        string folder = Path.GetDirectoryName(mainWorldCsPath)
            ?? throw new ArgumentException($"No folder in the path '{mainWorldCsPath}'.", nameof(mainWorldCsPath));
        var text = new StringBuilder(File.ReadAllText(mainWorldCsPath));
        foreach (string file in Directory.GetFiles(folder, "MainWorld.*.cs").OrderBy(f => f, StringComparer.Ordinal))
        {
            text.Append('\n').Append(File.ReadAllText(file));
        }
        return text.ToString();
    }
}
