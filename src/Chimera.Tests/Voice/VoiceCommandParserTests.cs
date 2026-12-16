using System;
using Chimera.Core.Director;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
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

    [Theory]
    [InlineData("um, uh, like, dig north, er, ah, at 10 5 -4", "dig north at 10 5 -4")]
    [InlineData("Um plant plump helmet seeds", "plant plump helmet seeds")]
    [InlineData("er swing warhammer at troglodyte", "swing warhammer at troglodyte")]
    [InlineData("um, ah, er", "")]
    public void CleanInto_Fillers_StripsOnlyWholeWordFillers(string raw, string expected)
    {
        Span<char> dest = stackalloc char[256];
        int len = _parser.CleanInto(raw.AsSpan(), dest);
        Assert.Equal(expected, new string(dest[..len]));
    }

    [Theory]
    [InlineData("build a wall—no, a door", "build a door")]
    [InlineData("build a wall, no, a door", "build a door")]
    [InlineData("um dig north no wait dig east", "dig east")]
    [InlineData("mine granite actually iron", "mine iron")]
    [InlineData("mine granite actually build a wall", "build a wall")]
    [InlineData("build a wall scratch that mine at 12 5 -8", "mine at 12 5 -8")]
    [InlineData("equip pick i mean battle axe", "equip battleaxe")]
    [InlineData("go to the forge, no, the shelter", "go to the shelter")]
    [InlineData("there is no iron", "there is no iron")]
    public void CleanInto_SelfCorrections_ResolvesMidSentenceRepairs(string raw, string expected)
    {
        Span<char> dest = stackalloc char[256];
        int len = _parser.CleanInto(raw.AsSpan(), dest);
        Assert.Equal(expected, new string(dest[..len]));
    }

    [Theory]
    [InlineData("mine RockGranite at 1 2 3", "mine granite at 1 2 3")]
    [InlineData("equip iron_pickaxe", "equip iron pickaxe")]
    [InlineData("equip SteelBattleaxe", "equip steel battleaxe")]
    [InlineData("equip pickax", "equip pickaxe")]
    [InlineData("check my LeftEar and cartilages", "check my left ear and cartilage")]
    [InlineData("check rib cage and arteries", "check ribcage and artery")]
    public void CleanInto_DomainDictionary_NormalizesMaterialsItemsAndAnatomy(string raw, string expected)
    {
        Span<char> dest = stackalloc char[256];
        int len = _parser.CleanInto(raw.AsSpan(), dest);
        Assert.Equal(expected, new string(dest[..len]));
    }

    [Fact]
    public void DomainDictionary_IndexesAllCoreRegistries()
    {
        var dict = VoiceDomainDictionary.Default;

        Assert.Equal(MaterialRegistry.AllMaterials.Count, dict.MaterialCount);
        Assert.Equal(SimItemArchetypeRegistry.AllArchetypes.Count, dict.ItemCount);
        Assert.True(dict.AnatomyCount >= Enum.GetValues<DfTissueType>().Length + (int)PawnBodyPartIndex.Count);

        Assert.True(dict.TryLookup("RockGranite".AsSpan(), out var matEntry));
        Assert.Equal(VoiceDomainCategory.Material, matEntry.Category);
        Assert.Equal((ushort)MaterialId.RockGranite, matEntry.Id);
        Assert.Equal("granite", matEntry.CanonicalTerm);

        Assert.True(dict.TryLookup("iron_pickaxe".AsSpan(), out var itemEntry));
        Assert.Equal(VoiceDomainCategory.Item, itemEntry.Category);
        Assert.Equal((ushort)SimItemArchetypeId.IronPickaxe, itemEntry.Id);
        Assert.Equal("iron pickaxe", itemEntry.CanonicalTerm);

        Assert.True(dict.TryLookup("cartilage".AsSpan(), out var tissueEntry));
        Assert.Equal(VoiceDomainCategory.Anatomy, tissueEntry.Category);
        Assert.Equal("cartilage", tissueEntry.CanonicalTerm);

        Assert.True(dict.TryLookup("LeftEar".AsSpan(), out var partEntry));
        Assert.Equal(VoiceDomainCategory.Anatomy, partEntry.Category);
        Assert.Equal((ushort)PawnBodyPartIndex.LeftEar, partEntry.Id);
        Assert.Equal("left ear", partEntry.CanonicalTerm);
    }

    [Fact]
    public void Parse_SelfCorrectionAndFillers_ParsesFinalIntent()
    {
        var cmd = _parser.Parse("um, build a wall—no, scratch that, mine RockGranite at 12 5 -8");

        Assert.True(cmd.IsRecognized);
        Assert.Equal(VoiceCommandAction.MineVoxelArea, cmd.Action);
        Assert.Equal(12, cmd.TargetX);
        Assert.Equal(5, cmd.TargetY);
        Assert.Equal(-8, cmd.TargetZ);
    }

    [Fact]
    public void VoiceIntentParser_PreParserCleanup_ResolvesCleanedEntities()
    {
        var index = VoiceEntityIndex.CreateDefault(VoiceResolverSettings.FromBank(new ContinuousParameterBank()));
        var intentParser = new VoiceIntentParser(index);
        Span<VoiceEntityRef> candidates = stackalloc VoiceEntityRef[8];

        var dBuild = intentParser.Parse("um, build a dining hall—no, a bunker", candidates);
        Assert.Equal(VoiceVerbClass.Build, dBuild.Verb);
        Assert.Equal("dwarven_bunker_shelter", index.GetKey(dBuild.Primary));

        var dEquip = intentParser.Parse("uh, like, equip the iron_pickaxe", candidates);
        Assert.Equal(VoiceVerbClass.Equip, dEquip.Verb);
        Assert.Equal((ushort)SimItemArchetypeId.IronPickaxe, dEquip.Primary.Id);

        var dStatus = intentParser.Parse("er, is my LeftEar severed", candidates);
        Assert.Equal(VoiceVerbClass.Status, dStatus.Verb);
        Assert.Equal((ushort)PawnBodyPartIndex.LeftEar, dStatus.Primary.Id);
        Assert.Equal(VoiceEntityState.Severed, dStatus.State);
    }

    [Fact]
    public void CleanIntoAndParseSpan_SteadyState_ZeroBytesAllocated()
    {
        string[] inputs =
        {
            "um, uh, like, dig north no wait dig east at 12 5 -8",
            "build a wall—no, a door",
            "uh equip the iron_pickaxe actually SteelBattleaxe",
            "er check my LeftEar and cartilages",
            "draft colonist 2 scratch that release draft colonist 3",
            "supercalifragilisticexpialidocious"
        };

        Span<char> dest = stackalloc char[VoiceTranscriptCleaner.DefaultBufferCapacity];

        // Warm-up JIT and static tables
        foreach (string s in inputs)
        {
            _parser.CleanInto(s.AsSpan(), dest);
            _ = _parser.Parse(s.AsSpan());
            VoiceDomainDictionary.Default.TryLookup("RockGranite".AsSpan(), out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int iter = 0; iter < 100; iter++)
        {
            for (int i = 0; i < inputs.Length; i++)
            {
                ReadOnlySpan<char> span = inputs[i].AsSpan();
                int len = _parser.CleanInto(span, dest);
                var cmd = _parser.Parse(span);
                Assert.True(len >= 0);
                _ = cmd.Action;
                VoiceDomainDictionary.Default.TryLookup("iron_pickaxe".AsSpan(), out _);
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }
}
