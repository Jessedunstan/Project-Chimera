using Chimera.Voice;
using Xunit;

namespace Chimera.Tests.Voice;

public sealed class SpeechNarrationFormatterTests
{
    [Fact]
    public void CleanSpeech_StripsEmojisAndSpecialSymbols()
    {
        string raw = "💬 \"The deep caverns are calm today. ✨ Let us delve!\"";
        string clean = SpeechNarrationFormatter.CleanSpeechForSynthesis(raw);

        Assert.Equal("The deep caverns are calm today. Let us delve!", clean);
    }

    [Fact]
    public void CleanSpeech_StripsBracketedStatusPrefixes()
    {
        string raw = "⚔️ [BRAWL] \"Take that, you meddling dwarf!\"";
        string clean = SpeechNarrationFormatter.CleanSpeechForSynthesis(raw);

        Assert.Equal("Take that, you meddling dwarf!", clean);
    }

    [Fact]
    public void CleanSpeech_StripsMarkdownFencesAndUrls()
    {
        string raw = "Here is the plan: ```csharp int x = 1; ``` visit https://example.com for info. --- Done!";
        string clean = SpeechNarrationFormatter.CleanSpeechForSynthesis(raw);

        Assert.Equal("Here is the plan: visit for info. Done!", clean);
    }

    [Fact]
    public void CleanSpeech_StripsEntityAndNumericIds()
    {
        string raw = "Colonist #201 traded with merchant 98472948 at the outpost.";
        string clean = SpeechNarrationFormatter.CleanSpeechForSynthesis(raw);

        Assert.Equal("Colonist traded with merchant at the outpost.", clean);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void CleanSpeech_HandlesNullAndWhitespace(string? input, string expected)
    {
        string clean = SpeechNarrationFormatter.CleanSpeechForSynthesis(input!);
        Assert.Equal(expected, clean);
    }
}
