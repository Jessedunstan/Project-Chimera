using Chimera.Core.MathEngine;
using Chimera.Voice;
using Xunit;

namespace Chimera.Tests.Voice;

/// <summary>Sentences that ask a companion for the oath reach the Pledge verb (MainWorld.Companions.cs runs /pledge).</summary>
public class CompanionPledgeVoiceTests
{
    private static readonly VoiceIntentParser Parser = new(VoiceEntityIndex.CreateDefault(VoiceResolverSettings.FromBank(new ContinuousParameterBank())));

    [Theory]
    [InlineData("will you follow me, Kadol")]
    [InlineData("pledge to me")]
    [InlineData("Domas, swear an oath to me")]
    [InlineData("join me Urist")]
    public void PledgeSentences_GiveThePledgeVerb(string sentence)
    {
        var d = Parser.Parse(sentence, new VoiceEntityRef[8]);
        Assert.Equal(VoiceVerbClass.Pledge, d.Verb);
    }

    [Fact]
    public void OtherSentences_DoNotGiveThePledgeVerb()
    {
        Assert.NotEqual(VoiceVerbClass.Pledge, Parser.Parse("go to the shelter", new VoiceEntityRef[8]).Verb);
        Assert.NotEqual(VoiceVerbClass.Pledge, Parser.Parse("build a dining hall", new VoiceEntityRef[8]).Verb);
    }
}
