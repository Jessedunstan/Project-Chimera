using Chimera.Core.Macro.Items;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Voice;
using Xunit;

namespace Chimera.Tests.Voice;

public sealed class VoiceIntentParserTests
{
    private static readonly VoiceIntentParser Parser = new(VoiceEntityIndex.CreateDefault(VoiceResolverSettings.FromBank(new ContinuousParameterBank())));
    private static VoiceEntityIndex Index => Parser.Index;

    private static VoiceDirective Parse(string sentence) => Parser.Parse(sentence, new VoiceEntityRef[8]);

    [Theory]
    [InlineData("how hurt am I")]
    [InlineData("tell me how hurt I am")]
    [InlineData("show my wounds")]
    [InlineData("what is my health")]
    public void Parse_HeroStatusQuestions_AreStatusWithNoEntity(string sentence)
    {
        var d = Parse(sentence);

        Assert.Equal(VoiceVerbClass.Status, d.Verb);
        Assert.True(d.Primary.IsNone);
    }

    [Theory]
    [InlineData("is my left ear severed", PawnBodyPartIndex.LeftEar, VoiceEntityState.Severed)]
    [InlineData("my right leg is broken", PawnBodyPartIndex.RightLeg, VoiceEntityState.Broken)]
    [InlineData("how is my heart", PawnBodyPartIndex.Heart, VoiceEntityState.None)]
    public void Parse_BodyPartQuestions_AreStatusWithPartAndState(string sentence, PawnBodyPartIndex part, VoiceEntityState state)
    {
        var d = Parse(sentence);

        Assert.Equal(VoiceVerbClass.Status, d.Verb);
        Assert.Equal(VoiceEntityKind.BodyPart, d.Primary.Kind);
        Assert.Equal((ushort)part, d.Primary.Id);
        Assert.Equal(state, d.State);
    }

    [Theory]
    [InlineData("go to the shelter", "shelter")]
    [InlineData("take me to the forge", "forge")]
    [InlineData("walk to the brewery", "brewery")]
    [InlineData("please teleport me to the trade depot", "trade_depot")]
    [InlineData("retreat to the shelter", "shelter")]
    public void Parse_GoSentences_ResolveTheNamedPlace(string sentence, string placeKey)
    {
        var d = Parse(sentence);

        Assert.Equal(VoiceVerbClass.Go, d.Verb);
        Assert.Equal(VoiceEntityKind.Place, d.Primary.Kind);
        Assert.Equal(placeKey, Index.GetKey(d.Primary));
    }

    [Fact]
    public void Parse_GoToCoordinates_ReadsThreeNumbers()
    {
        var d = Parse("teleport to 10 64 -20");

        Assert.Equal(VoiceVerbClass.Go, d.Verb);
        Assert.True(d.HasCoordinates);
        Assert.Equal((10, 64, -20), (d.X, d.Y, d.Z));
    }

    [Fact]
    public void Parse_GoToTheElves_IsTheElfActor()
    {
        var d = Parse("go to the elves");

        Assert.Equal(VoiceVerbClass.Go, d.Verb);
        Assert.Equal(VoiceEntityKind.Actor, d.Primary.Kind);
        Assert.Equal((ushort)VoiceActor.Elf, d.Primary.Id);
    }

    [Theory]
    [InlineData("equip the pick", SimItemArchetypeId.IronPickaxe)]
    [InlineData("hold the iron pickaxe", SimItemArchetypeId.IronPickaxe)]
    [InlineData("eqiup the pikaxe", SimItemArchetypeId.IronPickaxe)]
    [InlineData("switch to the torch", SimItemArchetypeId.MinersSafetyTorch)]
    [InlineData("wield the crossbow", SimItemArchetypeId.HuntingCrossbow)]
    public void Parse_EquipSentences_ResolveTheItem(string sentence, SimItemArchetypeId item)
    {
        var d = Parse(sentence);

        Assert.Equal(VoiceVerbClass.Equip, d.Verb);
        Assert.Equal(VoiceEntityKind.Item, d.Primary.Kind);
        Assert.Equal((ushort)item, d.Primary.Id);
        Assert.False(d.IsPrimaryAmbiguous);
    }

    [Theory]
    [InlineData("give the stockpile 20 granite", "RockGranite", 20)]
    [InlineData("add 50 limestone to the stockpile", "RockLimestone", 50)]
    [InlineData("stock twelve basalt", "RockBasalt", 12)]
    public void Parse_GiveMaterialSentences_ReadMaterialQuantityAndTarget(string sentence, string material, int quantity)
    {
        var d = Parse(sentence);

        Assert.Equal(VoiceVerbClass.Give, d.Verb);
        Assert.Equal(VoiceEntityKind.Material, d.Primary.Kind);
        Assert.Equal(material, Index.GetKey(d.Primary));
        Assert.Equal(quantity, d.Quantity);
    }

    [Fact]
    public void Parse_GiveTheStockpile_TargetIsTheColony()
    {
        var d = Parse("give the stockpile 20 granite");

        Assert.Equal(VoiceEntityKind.Place, d.Target.Kind);
        Assert.Equal("colony", Index.GetKey(d.Target));
    }

    [Fact]
    public void Parse_GiveRock_IsAmbiguousWithRankedCandidates()
    {
        var candidates = new VoiceEntityRef[8];
        var d = Parser.Parse("give me twenty rock", candidates);

        Assert.Equal(VoiceVerbClass.Give, d.Verb);
        Assert.True(d.IsPrimaryAmbiguous);
        Assert.True(d.PrimaryCandidateCount >= 4);
        Assert.Equal(20, d.Quantity);
        Assert.All(candidates[..d.PrimaryCandidateCount], c => Assert.Equal(VoiceEntityKind.Material, c.Kind));
    }

    [Fact]
    public void Parse_GiveUnknownThing_HasNoPrimary()
    {
        var d = Parse("give the stockpile 10 bananas");

        Assert.Equal(VoiceVerbClass.Give, d.Verb);
        Assert.True(d.Primary.IsNone);
        Assert.Equal("colony", Index.GetKey(d.Target));
    }

    [Theory]
    [InlineData("build a dining hall", "dwarven_vaulted_dining_hall")]
    [InlineData("build a forge", "geothermal_caldera_forge")]
    [InlineData("construct the barbican gate", "dwarven_barbican_gate")]
    public void Parse_BuildSentences_ResolveTheBlueprint(string sentence, string blueprintId)
    {
        var d = Parse(sentence);

        Assert.Equal(VoiceVerbClass.Build, d.Verb);
        Assert.Equal(VoiceEntityKind.Blueprint, d.Primary.Kind);
        Assert.Equal(blueprintId, Index.GetKey(d.Primary));
    }

    [Theory]
    [InlineData("dig granite", "RockGranite")]
    [InlineData("mine the limestone", "RockLimestone")]
    public void Parse_DigSentences_ResolveTheMaterial(string sentence, string material)
    {
        var d = Parse(sentence);

        Assert.Equal(VoiceVerbClass.Dig, d.Verb);
        Assert.Equal(material, Index.GetKey(d.Primary));
    }

    [Fact]
    public void Parse_TellColonistsToBuild_HasActorTargetSubVerbAndBlueprint()
    {
        var d = Parse("tell the colonists to build a dining hall");

        Assert.Equal(VoiceVerbClass.Tell, d.Verb);
        Assert.Equal(VoiceVerbClass.Build, d.SubVerb);
        Assert.Equal((ushort)VoiceActor.Colonist, d.Target.Id);
        Assert.Equal("dwarven_vaulted_dining_hall", Index.GetKey(d.Primary));
    }

    [Theory]
    [InlineData("what are the colonists doing", VoiceActor.Colonist)]
    [InlineData("ask the elves how they are", VoiceActor.Elf)]
    [InlineData("draft colonist 3", VoiceActor.Colonist)]
    public void Parse_TellOrAsk_HasActorTarget(string sentence, VoiceActor actor)
    {
        var d = Parse(sentence);

        Assert.Equal(VoiceVerbClass.Tell, d.Verb);
        Assert.Equal(VoiceEntityKind.Actor, d.Target.Kind);
        Assert.Equal((ushort)actor, d.Target.Id);
    }

    [Fact]
    public void Parse_NoVerbPhrase_UsesTheKeywordParser()
    {
        var d = Parse("evacuate now");

        Assert.Equal(VoiceCommandAction.OrderRetreatToShelter, d.LegacyAction);
        Assert.Equal(VoiceVerbClass.Go, d.Verb);
    }

    [Theory]
    [InlineData("hello there")]
    [InlineData("xyzzy plugh")]
    public void Parse_Nonsense_IsNotUnderstood(string sentence)
    {
        Assert.False(Parse(sentence).IsUnderstood);
    }

    [Theory]
    [InlineData("can you tell me how hurt I am", true)]
    [InlineData("can you check my health", true)]
    [InlineData("how are you", false)]
    [InlineData("what do you need", false)]
    public void SpeakerStatusQuestion_GoesToTheHero_NotToTheColonist(string sentence, bool aboutSpeaker)
    {
        var d = Parse(sentence);
        Assert.Equal(aboutSpeaker, VoiceIntentParser.IsSpeakerStatusQuestion(in d, sentence));
    }
}
