using Chimera.Core.Director;
using Chimera.Voice;
using Xunit;

namespace Chimera.Tests.Voice;

public sealed class VoiceCommandParserTests
{
    private readonly VoiceCommandParser _parser = new();

    [Theory]
    [InlineData("Mine at 12 5 -8", VoiceCommandAction.MineVoxelArea, 12, 5, -8)]
    [InlineData("Please dig coords -4, 2, 10", VoiceCommandAction.MineVoxelArea, -4, 2, 10)]
    [InlineData("Excavate the tunnel at 0 1 0", VoiceCommandAction.MineVoxelArea, 0, 1, 0)]
    public void Parse_MiningPhrases_ExtractsCoordinatesAndAction(string text, VoiceCommandAction expectedAction, int ex, int ey, int ez)
    {
        var cmd = _parser.Parse(text);

        Assert.True(cmd.IsRecognized);
        Assert.Equal(expectedAction, cmd.Action);
        Assert.Equal(ex, cmd.TargetX);
        Assert.Equal(ey, cmd.TargetY);
        Assert.Equal(ez, cmd.TargetZ);
        Assert.True(cmd.Confidence >= 0.90f);
    }

    [Theory]
    [InlineData("Build a wall at 5 1 5", VoiceCommandAction.ConstructWall)]
    [InlineData("Fortify the bastion position 0 2 0", VoiceCommandAction.ConstructWall)]
    [InlineData("Place wall blocks here", VoiceCommandAction.ConstructWall)]
    public void Parse_ConstructionPhrases_RecognizedCorrectly(string text, VoiceCommandAction expectedAction)
    {
        var cmd = _parser.Parse(text);

        Assert.True(cmd.IsRecognized);
        Assert.Equal(expectedAction, cmd.Action);
    }

    [Theory]
    [InlineData("Plant plump helmet seeds on the mud", VoiceCommandAction.PlantCrops)]
    [InlineData("Sow the fungal crop at 4 0 4", VoiceCommandAction.PlantCrops)]
    public void Parse_AgriculturePhrases_RecognizedCorrectly(string text, VoiceCommandAction expectedAction)
    {
        var cmd = _parser.Parse(text);

        Assert.True(cmd.IsRecognized);
        Assert.Equal(expectedAction, cmd.Action);
    }

    [Theory]
    [InlineData("Retreat to the shelter bunker immediately!", VoiceCommandAction.OrderRetreatToShelter)]
    [InlineData("Evacuate all pawns into the shelter", VoiceCommandAction.OrderRetreatToShelter)]
    [InlineData("Take cover from the rain", VoiceCommandAction.OrderRetreatToShelter)]
    public void Parse_TacticalRetreat_RecognizedCorrectly(string text, VoiceCommandAction expectedAction)
    {
        var cmd = _parser.Parse(text);

        Assert.True(cmd.IsRecognized);
        Assert.Equal(expectedAction, cmd.Action);
        Assert.True(cmd.Confidence >= 0.95f);
    }

    [Theory]
    [InlineData("Draft colonist 2", VoiceCommandAction.DraftColonist, 2u)]
    [InlineData("Arm pawn 101 for battle", VoiceCommandAction.DraftColonist, 101u)]
    [InlineData("Stand down colonist 2", VoiceCommandAction.ReleaseDraft, 2u)]
    public void Parse_ColonistDrafting_ExtractsPawnId(string text, VoiceCommandAction expectedAction, uint expectedId)
    {
        var cmd = _parser.Parse(text);

        Assert.True(cmd.IsRecognized);
        Assert.Equal(expectedAction, cmd.Action);
        Assert.Equal(expectedId, cmd.TargetEntityId);
    }

    [Theory]
    [InlineData("Next song please", VoiceCommandAction.TriggerSoundtrackNext)]
    [InlineData("Mute music", VoiceCommandAction.ToggleMuteSoundtrack)]
    [InlineData("How is the fort? Tactical report", VoiceCommandAction.RequestTacticalReport)]
    public void Parse_SystemAndMediaControls_RecognizedCorrectly(string text, VoiceCommandAction expectedAction)
    {
        var cmd = _parser.Parse(text);

        Assert.True(cmd.IsRecognized);
        Assert.Equal(expectedAction, cmd.Action);
    }

    [Fact]
    public void Parse_UnknownGibberish_ReturnsUnrecognized()
    {
        var cmd = _parser.Parse("supercalifragilisticexpialidocious");

        Assert.False(cmd.IsRecognized);
        Assert.Equal(VoiceCommandAction.Unknown, cmd.Action);
    }

    [Fact]
    public void TryTranslateToDirective_ValidCommand_EnqueuesDirectiveSuccessfully()
    {
        var cmd = _parser.Parse("Retreat into shelter bunker!");
        bool ok = _parser.TryTranslateToDirective(cmd, currentTick: 12000UL, out var directive);

        Assert.True(ok);
        Assert.Equal(DirectiveKind.EcologyHazardTrigger, directive.Kind);
        Assert.Equal(12060UL, directive.TargetMicroTick);
        Assert.Equal("EmergencyShelterEvacuation", directive.ParameterKey);
        Assert.Equal("OmniscientNarrator", directive.Performance.SpeakerRoleOrId);
        Assert.Contains("refuge", directive.Performance.DialogueText);
    }
}
