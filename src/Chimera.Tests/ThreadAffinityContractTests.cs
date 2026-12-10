using System;
using System.IO;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Godot scene nodes are for the main thread only. The simulation worker and the narrative director thread
/// must not touch a node. These tests guard the paths that made "Caller thread can't call this function" errors.
/// </summary>
public class ThreadAffinityContractTests
{
    private static string GodotScriptPath(params string[] relative)
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Chimera.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", Path.Combine(relative));
    }

    private static string ReadGodotScript(params string[] relative) => File.ReadAllText(GodotScriptPath(relative));

    /// <summary>MainWorld is a partial class in many files: reads all of them.</summary>
    private static string ReadMainWorld() => MainWorldSource.ReadAll(GodotScriptPath("World", "MainWorld.cs"));

    /// <summary>The text of one method: from its signature to its closing brace (4-space indent).</summary>
    private static string MethodBody(string text, string signature)
    {
        text = text.Replace("\r\n", "\n");
        int at = text.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{signature}' not found.");
        int end = text.IndexOf("\n    }", at, StringComparison.Ordinal);
        Assert.True(end > at, $"End of '{signature}' not found.");
        return text.Substring(at, end - at);
    }

    [Fact]
    public void CommandChat_AddLogMessage_GoesToTheMainThread_WhenAnotherThreadCallsIt()
    {
        string chat = ReadGodotScript("UI", "MinecraftCommandChat.cs");
        string body = MethodBody(chat, "public void AddLogMessage(");
        Assert.Contains("CurrentManagedThreadId != _mainThreadId", body);
        Assert.Contains("CallDeferred()", body);
    }

    [Fact]
    public void AlertBanner_GoesToTheMainThread_AndTheStorytellerUsesIt()
    {
        string world = ReadMainWorld();
        string banner = MethodBody(world, "void TriggerAlertBanner(");
        Assert.Contains("CurrentManagedThreadId != _mainThreadId", banner);
        Assert.Contains("CallDeferred()", banner);

        // The storyteller incident comes from the simulation worker: it must use the banner method, not the Label.
        string directive = MethodBody(world, "void ApplyNarrativeDirective(");
        Assert.Contains("TriggerAlertBanner($\"📜 STORYTELLER INCIDENT", directive);
        Assert.DoesNotContain("_alertBanner.", directive);
    }

    [Fact]
    public void SimulationWorker_DoesNotRedrawTheDesignationOverlay()
    {
        string world = ReadMainWorld();
        string colonistStep = MethodBody(world, "void StepColonistMicroTick(");
        Assert.DoesNotContain("_designationOverlay?.Redraw()", colonistStep);
        Assert.Contains("_designationOverlayDirty = true;", colonistStep);
    }

    [Fact]
    public void HeroPosition_ReadsTheAvatarNode_OnTheMainThreadOnly()
    {
        string camera = ReadGodotScript("Camera", "CameraController.cs");
        string getter = MethodBody(camera, "public Vector3 HeroPosition");
        Assert.Contains("CurrentManagedThreadId == _mainThreadId", getter);
    }
}
