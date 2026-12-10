using System;
using System.IO;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Layout contract of the shared speech bubble (Godot node; checked in the source, because these tests do not run Godot).
/// Every user gets the bubble above the pawn thought label, with no extra offset of its own.
/// </summary>
public sealed class SpeechBubbleLayoutTests
{
    private static string ScriptsFolder()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Chimera.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts");
    }

    [Fact]
    public void SharedBubble_SitsAboveTheThoughtLabel_ForEveryUser()
    {
        string bubble = File.ReadAllText(Path.Combine(ScriptsFolder(), "UI", "SocialSpeechBubbleNode3D.cs"));
        Assert.Contains("_baseOffset = new(0, HumanoidVoxelRigNode.ThoughtLabelHeightM + AboveLabelM, 0)", bubble);
        Assert.Contains("FontSize = HumanoidVoxelRigNode.ThoughtLabelFontSize", bubble);

        // The elf presenter adds no offset of its own (colonists use the bubble without a holder).
        string elves = File.ReadAllText(Path.Combine(ScriptsFolder(), "Voxel", "ElvenCanopyPresenter.cs"));
        Assert.DoesNotContain("SpeechAboveLabelM", elves);
    }

    [Fact]
    public void ChildText_KeepsTheAdultSize_TheTextNodesTakeTheInverseBodyScale()
    {
        string elves = File.ReadAllText(Path.Combine(ScriptsFolder(), "Voxel", "ElvenCanopyPresenter.cs"));
        Assert.Contains("KeepTextAtAdultSize(rig, scale);", elves);
        Assert.Contains("label.Scale = new Vector3(inverse, inverse, inverse);", elves);
        Assert.Contains("holder.Scale = new Vector3(inverse, inverse, inverse);", elves);
        Assert.Contains("HumanoidVoxelRigNode.ThoughtLabelHeightM * (1.0f - inverse)", elves);
    }
}
