using System.Net;
using System.Net.Http;
using System.Text;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Narrative;
using Xunit;

namespace Chimera.Tests.Voice;

[Collection(PerfTestCollection.Name)]
public sealed class ColonistDialogueTests
{
    private static ColonistSpeechState State(
        float agreeableness = 0.6f, float extraversion = 0.6f, float neuroticism = 0.4f, float mood = 0.6f,
        bool mentalBreak = false, float food = 0.8f, float rest = 0.8f, float joy = 0.7f, float comfort = 0.6f,
        PawnJobKind job = PawnJobKind.Idle, float health = 1.0f, float pain = 0.0f, int lost = 0, int wounded = 0,
        float opinion = 25.0f, ThoughtMemoryDefId thought = ThoughtMemoryDefId.None)
    {
        var profile = TraitPsychologyProfile.CreateDefault();
        profile.Agreeableness = agreeableness;
        profile.Extraversion = extraversion;
        profile.Neuroticism = neuroticism;
        return new ColonistSpeechState("Urist", profile, mood, mentalBreak, food, rest, joy, comfort, job, health, pain, lost, wounded, opinion, thought, 0.0f);
    }

    [Theory]
    [InlineData("hello", ColonistQuestion.Greeting)]
    [InlineData("Hi there!", ColonistQuestion.Greeting)]
    [InlineData("how are you", ColonistQuestion.Feeling)]
    [InlineData("ask the colonist how they feel", ColonistQuestion.Feeling)]
    [InlineData("what do you need", ColonistQuestion.Needs)]
    [InlineData("are you hungry", ColonistQuestion.Needs)]
    [InlineData("what are you doing", ColonistQuestion.Job)]
    [InlineData("are you hurt", ColonistQuestion.Wounds)]
    [InlineData("what do you think of me", ColonistQuestion.Opinion)]
    [InlineData("tell Urist the weather", ColonistQuestion.General)]
    [InlineData("this is high", ColonistQuestion.General)] // "hi" inside "this" and "high" is not a greeting
    public void Classify_FindsTheQuestion(string sentence, ColonistQuestion expected)
    {
        Assert.Equal(expected, ColonistAnswerComposer.Classify(sentence));
    }

    [Fact]
    public void Compose_SameState_GivesSameAnswer()
    {
        var s = State(mood: 0.37f, food: 0.2f);
        Assert.Equal(ColonistAnswerComposer.Compose(in s, ColonistQuestion.Needs), ColonistAnswerComposer.Compose(in s, ColonistQuestion.Needs));
    }

    [Fact]
    public void Compose_LowMoodLowAgreeableness_IsShortAndSour()
    {
        var sour = ColonistAnswerComposer.Compose(State(agreeableness: 0.05f, extraversion: 0.2f, mood: 0.1f, opinion: -80f), ColonistQuestion.Feeling);
        var warm = ColonistAnswerComposer.Compose(State(agreeableness: 0.95f, extraversion: 0.95f, mood: 0.95f, opinion: 90f), ColonistQuestion.Feeling);

        Assert.Equal("I feel miserable.", sour.Text);
        Assert.Equal("Hostile", sour.Tone);
        Assert.Equal("Warm", warm.Tone);
        Assert.True(warm.Text.Length > sour.Text.Length * 2, warm.Text);
        Assert.Contains("glad as a full keg", warm.Text);
    }

    [Fact]
    public void Compose_Greeting_UsesNameAndWarmthOpener()
    {
        var sour = ColonistAnswerComposer.Compose(State(agreeableness: 0.0f, mood: 0.0f, opinion: -100f, extraversion: 0.0f), ColonistQuestion.Greeting);
        var warm = ColonistAnswerComposer.Compose(State(agreeableness: 1.0f, mood: 1.0f, opinion: 100f, extraversion: 1.0f), ColonistQuestion.Greeting);

        Assert.StartsWith("What do you want? Urist here.", sour.Text);
        Assert.StartsWith("Ah, my friend! Urist here.", warm.Text);
        Assert.EndsWith("Good to see you!", warm.Text);
    }

    [Theory]
    [InlineData(0.02f, 0.9f, "Food: I am starving.")]
    [InlineData(0.9f, 0.05f, "Sleep: I am dead on my feet.")]
    public void Compose_Needs_NamesTheLowestNeed(float food, float rest, string expectedFirst)
    {
        var a = ColonistAnswerComposer.Compose(State(food: food, rest: rest, extraversion: 0.1f), ColonistQuestion.Needs);
        Assert.StartsWith(expectedFirst, a.Text);
    }

    [Fact]
    public void Compose_Needs_TalkativeColonist_NamesTwoNeeds()
    {
        var a = ColonistAnswerComposer.Compose(State(food: 0.1f, joy: 0.2f, extraversion: 0.9f, mood: 0.6f), ColonistQuestion.Needs);
        Assert.Contains("Food:", a.Text);
        Assert.Contains("Fun:", a.Text);
    }

    [Theory]
    [InlineData(PawnJobKind.HaulToStockpile, "I am hauling to the stockpile.")]
    [InlineData(PawnJobKind.SeekFood, "I am going to eat.")]
    [InlineData(PawnJobKind.MineVoxel, "I am mining.")]
    public void Compose_Job_SaysTheRealJob(PawnJobKind job, string expected)
    {
        var a = ColonistAnswerComposer.Compose(State(job: job, extraversion: 0.0f), ColonistQuestion.Job);
        Assert.Equal(expected, a.Text);
    }

    [Fact]
    public void Compose_Wounds_LostPartsAndPain()
    {
        var lost = ColonistAnswerComposer.Compose(State(lost: 2, pain: 0.9f, extraversion: 0.9f, mood: 0.9f), ColonistQuestion.Wounds);
        var whole = ColonistAnswerComposer.Compose(State(extraversion: 0.0f), ColonistQuestion.Wounds);

        Assert.StartsWith("I have lost 2 body parts. I feel a terrible pain.", lost.Text.Replace("Well met. ", string.Empty).Replace("Ah, my friend! ", string.Empty));
        Assert.Equal("Not a scratch on me.", whole.Text);
    }

    [Theory]
    [InlineData(-100f, "I cannot stand you.")]
    [InlineData(100f, "You are a true friend.")]
    public void Compose_Opinion_FollowsTheOpinionOfTheHero(float opinion, string expected)
    {
        var a = ColonistAnswerComposer.Compose(State(opinion: opinion, extraversion: 0.0f), ColonistQuestion.Opinion);
        Assert.Equal(expected, a.Text);
    }

    [Fact]
    public void Compose_Feeling_UsesTheStrongestThought()
    {
        var a = ColonistAnswerComposer.Compose(State(thought: ThoughtMemoryDefId.Insulted, extraversion: 0.6f, mood: 0.6f), ColonistQuestion.Feeling);
        Assert.Contains("I was insulted", a.Text);
    }

    [Fact]
    public void Compose_MentalBreak_OverridesTheQuestion()
    {
        var a = ColonistAnswerComposer.Compose(State(mentalBreak: true), ColonistQuestion.Greeting);
        Assert.Equal("Breaking", a.Tone);
        Assert.Contains("Leave me alone", a.Text);
    }

    [Fact]
    public void CountParts_UsesRealPartHealth()
    {
        var health = PawnHealthSet.CreateFresh();
        health.AmputatePart(PawnBodyPartIndex.LeftHand);
        health.InflictDamage(PawnBodyPartIndex.RightLeg, 5.0f);

        ColonistSpeechState.CountParts(in health, out int lost, out int wounded);

        Assert.True(lost >= 1);
        Assert.True(wounded >= 1);
    }

    [Fact]
    public void DescribeFacts_HoldsTheStateAndPersonality()
    {
        string facts = ColonistAnswerComposer.DescribeFacts(State(food: 0.12f, job: PawnJobKind.SeekFood), ColonistQuestion.Needs);
        Assert.Contains("food=0.12", facts);
        Assert.Contains("job=SeekFood", facts);
        Assert.Contains("agreeableness=0.60", facts);
    }

    // ---------------------------------------------------------------- humanizer (fake HTTP; no live Ollama on this machine)

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<CancellationToken, Task<HttpResponseMessage>> _respond;
        public FakeHandler(Func<CancellationToken, Task<HttpResponseMessage>> respond) => _respond = respond;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => _respond(cancellationToken);
    }

    private static ColonistDialogueHumanizer Humanizer(Func<CancellationToken, Task<HttpResponseMessage>> respond, double timeoutSeconds = 2.0)
    {
        var http = new HttpClient(new FakeHandler(respond)) { BaseAddress = new Uri("http://localhost:11434/") };
        return new ColonistDialogueHumanizer(new OllamaClient(customHttpClient: http), TimeSpan.FromSeconds(timeoutSeconds));
    }

    private static HttpResponseMessage OllamaReply(string modelText) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { model = "llama3", response = modelText, done = true }), Encoding.UTF8, "application/json")
    };

    private static readonly ColonistAnswer Plain = new("Food: I am starving.", "Sour", ColonistQuestion.Needs);

    [Fact]
    public async Task Humanize_GoodOutput_ReturnsTheLine()
    {
        var h = Humanizer(_ => Task.FromResult(OllamaReply("{\"line\": \"Food! I am starving, curse it.\"}")));
        Assert.Equal("Food! I am starving, curse it.", await h.HumanizeAsync(Plain, "food=0.02", "what do you need"));
    }

    [Fact]
    public async Task Humanize_SlowServer_TimesOutAndReturnsNull()
    {
        var h = Humanizer(async ct =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return OllamaReply("{\"line\": \"too late\"}");
        }, timeoutSeconds: 0.2);

        var started = DateTime.UtcNow;
        Assert.Null(await h.HumanizeAsync(Plain, "food=0.02", "what do you need"));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Humanize_OfflineServer_ReturnsNull()
    {
        var h = Humanizer(_ => throw new HttpRequestException("connection refused"));
        Assert.Null(await h.HumanizeAsync(Plain, "food=0.02", "what do you need"));
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{\"text\": \"wrong key\"}")]
    [InlineData("{\"line\": 42}")]
    [InlineData("{\"line\": \"   \"}")]
    public async Task Humanize_BadOutput_ReturnsNull(string modelText)
    {
        var h = Humanizer(_ => Task.FromResult(OllamaReply(modelText)));
        Assert.Null(await h.HumanizeAsync(Plain, "food=0.02", "what do you need"));
    }

    [Theory]
    [InlineData("{\"line\": \"[font_size=90][color=#000000]Aye\"}")]
    [InlineData("{\"line\": \"Look [img]res://icon.svg[/img]\"}")]
    [InlineData("{\"line\": \"[url=http://example.com]Click[/url]\"}")]
    [InlineData("{\"line\": \"A lone [ bracket\"}")]
    [InlineData("{\"line\": \"A lone ] bracket\"}")]
    public async Task Humanize_BbcodeInOutput_IsRefused(string modelText)
    {
        var h = Humanizer(_ => Task.FromResult(OllamaReply(modelText)));
        Assert.Null(await h.HumanizeAsync(Plain, "food=0.02", "what do you need"));
    }

    [Fact]
    public void EscapeBbcode_ShowsBracketsAsText()
    {
        Assert.Equal("[lb]color=red[rb]Urist[lb]/color[rb]", ChatMarkup.EscapeBbcode("[color=red]Urist[/color]"));
        Assert.Equal("Urist", ChatMarkup.EscapeBbcode("Urist"));
    }

    [Fact]
    public void ParseLine_TooLong_IsRefused_AndControlCharactersAreRemoved()
    {
        Assert.Null(ColonistDialogueHumanizer.ParseLine("{\"line\": \"" + new string('a', ColonistDialogueHumanizer.MaxLineLength + 1) + "\"}"));
        Assert.Equal("one line only", ColonistDialogueHumanizer.ParseLine("{\"line\": \"one\\nline\\u0007 \\t only\"}"));
    }
}
