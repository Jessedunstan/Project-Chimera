using Chimera.Core.MathEngine;
using Chimera.Voice;
using Xunit;

namespace Chimera.Tests.Voice;

/// <summary>Sentences that ask a companion for the oath reach the Pledge verb (MainWorld.Companions.cs runs /pledge).</summary>
public class CompanionPledgeVoiceTests
{
    private static readonly VoiceIntentParser Parser = new(VoiceEntityIndex.CreateDefault(VoiceResolverSettings.FromBank(new ContinuousParameterBank())));

    [Theory]
    [InlineData("pledge to me")]
    [InlineData("Domas, swear an oath to me")]
    [InlineData("swear to me, Kadol")]
    [InlineData("Kadol, I ask for your oath")]
    public void PledgeSentences_GiveThePledgeVerb(string sentence)
    {
        var d = Parser.Parse(sentence, new VoiceEntityRef[8]);
        Assert.Equal(VoiceVerbClass.Pledge, d.Verb);
    }

    [Theory]
    [InlineData("go to the shelter")]
    [InlineData("build a dining hall")]
    [InlineData("Urist, will you follow me")]
    [InlineData("I swear the beast is close")]
    [InlineData("join the two halves")]
    [InlineData("follow the river")]
    [InlineData("I swear it is cold")]
    [InlineData("serve me some ale")]
    [InlineData("what is the oath stone")]
    [InlineData("join me at the forge")]
    public void OtherSentences_DoNotGiveThePledgeVerb(string sentence)
    {
        Assert.NotEqual(VoiceVerbClass.Pledge, Parser.Parse(sentence, new VoiceEntityRef[8]).Verb);
    }

    [Theory]
    [InlineData("Kadol, will you follow me", true)]
    [InlineData("join me, Domas", true)]
    [InlineData("follow the river", false)]
    [InlineData("join the two halves", false)]
    [InlineData("Kadol, do not follow me", false)]
    [InlineData("don't join me, Domas", false)]
    [InlineData("Kadol, never follow me", false)]
    public void FollowMe_IsTheOathQuestionOnlyWithACompanionName(string sentence, bool asks)
    {
        Assert.Equal(asks, Chimera.Core.Micro.Society.PledgedCompanionRoster.AsksToFollow(sentence));
    }
}
