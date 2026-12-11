using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// An automated capture run (any --capture-* argument) must start from the seed only.
/// It must not load the saved player session and must not save one. Normal play keeps both.
/// One rule covers all proofs: there is no list of proof flags to extend by hand.
/// </summary>
public class CaptureRunSessionIsolationTests
{
    private static string ReadMainWorld()
    {
        string solutionDir = Path.GetFullPath(Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string mainWorldPath = Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        return MainWorldSource.ReadAll(mainWorldPath);
    }

    private static int Count(string text, string value) => Regex.Matches(text, Regex.Escape(value)).Count;

    [Fact]
    public void TheCaptureFlag_ComesFromAnyCaptureArgument()
    {
        string code = ReadMainWorld();
        Assert.Contains("arg.StartsWith(\"--capture-\", StringComparison.Ordinal)) return true;", code);
        Assert.Equal(1, Count(code, "_isAutomatedCaptureRun = IsAutomatedCaptureRun("));
    }

    [Fact]
    public void SessionLoad_IsSkippedInACaptureRun()
    {
        string code = ReadMainWorld();
        Assert.Equal(1, Count(code, "PlayerSessionPersistence.TryLoadSession("));
        Assert.Contains("!_isAutomatedCaptureRun && PlayerSessionPersistence.TryLoadSession(", code);
    }

    [Fact]
    public void SessionSave_IsSkippedInACaptureRun_ByOneRule()
    {
        string code = ReadMainWorld();
        Assert.Equal(1, Count(code, "PlayerSessionPersistence.SaveSession("));

        int saveMethod = code.IndexOf("private void SavePlayerSession()", System.StringComparison.Ordinal);
        Assert.True(saveMethod >= 0, "SavePlayerSession must exist in MainWorld.");
        int saveCall = code.IndexOf("PlayerSessionPersistence.SaveSession(", saveMethod, System.StringComparison.Ordinal);
        string saveBody = code[saveMethod..saveCall];

        Assert.Contains("if (_isAutomatedCaptureRun) return;", saveBody);
        Assert.DoesNotMatch(@"_autoCapture\w+", saveBody);
    }

    [Fact]
    public void AutoSaveBackups_AreWrittenOnlyBelowTheSaveGate_AndReadOnlyOutsideACaptureRun()
    {
        string code = ReadMainWorld();
        // The one backup copy is inside SavePlayerSession, after the session save (so after the capture gate).
        Assert.Equal(1, Count(code, "PlayerSessionPersistence.CopySessionToBackup("));
        int saveMethod = code.IndexOf("private void SavePlayerSession()", System.StringComparison.Ordinal);
        int saveCall = code.IndexOf("PlayerSessionPersistence.SaveSession(", saveMethod, System.StringComparison.Ordinal);
        int copyCall = code.IndexOf("PlayerSessionPersistence.CopySessionToBackup(", System.StringComparison.Ordinal);
        int methodEnd = code.IndexOf("\n    }", saveCall, System.StringComparison.Ordinal);
        Assert.True(copyCall > saveCall && copyCall < methodEnd, "The backup copy must be in SavePlayerSession, after the session save.");

        // Every backup read is gated like the session load.
        int reads = Count(code, "PlayerSessionPersistence.TryLoadBackup(");
        Assert.True(reads > 0);
        Assert.Equal(reads, Count(code, "!_isAutomatedCaptureRun && PlayerSessionPersistence.TryLoadBackup("));
    }
}
