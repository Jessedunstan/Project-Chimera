using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Keeps the Godot class MainWorld in small files. MainWorld is one partial class in the files
/// MainWorld.cs and MainWorld.&lt;Area&gt;.cs. A small file fits in the context window of a small AI model, and
/// two agents that work on different features do not edit the same file.
/// </summary>
public class MainWorldStructureTests
{
    /// <summary>Line limit for one MainWorld file. About 1,500 lines of this code are about 25,000 tokens.</summary>
    private const int MaxLinesInOneFile = 1500;

    private static string WorldFolder()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Chimera.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World");
    }

    [Fact]
    public void EachMainWorldFile_IsBelowTheLineLimit()
    {
        var tooLong = Directory.GetFiles(WorldFolder(), "MainWorld*.cs")
            .Select(f => (Name: Path.GetFileName(f), Lines: File.ReadLines(f).Count()))
            .Where(f => f.Lines > MaxLinesInOneFile)
            .Select(f => $"{f.Name}: {f.Lines} lines")
            .ToArray();

        Assert.True(tooLong.Length == 0,
            $"These files are above {MaxLinesInOneFile} lines: {string.Join(", ", tooLong)}. " +
            "Move one topic of the file into a new partial class file MainWorld.<Area>.<Topic>.cs. " +
            "Do not raise the limit. See docs/MAINWORLD_FILE_MAP.md.");
    }

    [Fact]
    public void MainWorldFiles_AreOnePartialClass_InOneFolder()
    {
        string[] files = Directory.GetFiles(WorldFolder(), "MainWorld*.cs");
        Assert.True(files.Length > 1, "MainWorld must be split into partial class files.");
        foreach (string file in files)
        {
            Assert.True(File.ReadAllText(file).Contains("public partial class MainWorld"),
                $"{Path.GetFileName(file)} must declare 'public partial class MainWorld'.");
        }
    }
}
