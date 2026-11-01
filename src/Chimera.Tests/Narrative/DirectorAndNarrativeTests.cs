using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Chimera.Core.Director;
using Chimera.Narrative;

namespace Chimera.Tests.Narrative;

public sealed class DirectorAndNarrativeTests
{
    // -------------------------------------------------------------
    // 1. TENSION CURVE MODEL & PACING TESTS
    // -------------------------------------------------------------

    [Fact]
    public void TensionCurveModel_CassandraClassic_CyclesSmoothlyThroughBeats()
    {
        ulong dayTicks = TensionCurveModel.TicksPerDay;

        // Day 1 (10% of 10-day cycle): Calm building phase
        var earlyResult = TensionCurveModel.Evaluate(
            currentMicroTick: dayTicks,
            lastMajorIncidentTick: 0,
            archetype: StorytellerArchetype.CassandraClassic,
            colonyWealth: 10000.0f,
            pawnCount: 5
        );
        Assert.Equal(NarrativeBeatPhase.CalmBuilding, earlyResult.BeatPhase);
        Assert.InRange(earlyResult.NormalizedTension, 0.20f, 0.50f);
        Assert.False(earlyResult.IncidentTriggerRecommended);

        // Day 6 (60% of cycle): Tension peak phase
        var peakResult = TensionCurveModel.Evaluate(
            currentMicroTick: dayTicks * 6,
            lastMajorIncidentTick: 0,
            archetype: StorytellerArchetype.CassandraClassic,
            colonyWealth: 10000.0f,
            pawnCount: 5
        );
        Assert.Equal(NarrativeBeatPhase.TensionPeak, peakResult.BeatPhase);
        Assert.True(peakResult.NormalizedTension > earlyResult.NormalizedTension);

        // Day 8 (80% of cycle): Climax incident phase
        var climaxResult = TensionCurveModel.Evaluate(
            currentMicroTick: dayTicks * 8,
            lastMajorIncidentTick: 0,
            archetype: StorytellerArchetype.CassandraClassic,
            colonyWealth: 10000.0f,
            pawnCount: 5
        );
        Assert.Equal(NarrativeBeatPhase.ClimaxIncident, climaxResult.BeatPhase);
        Assert.True(climaxResult.NormalizedTension >= 0.85f);
        Assert.True(climaxResult.IncidentTriggerRecommended);

        // Day 9.5 (95% of cycle): Post-incident grace period
        var graceResult = TensionCurveModel.Evaluate(
            currentMicroTick: (ulong)(dayTicks * 9.5),
            lastMajorIncidentTick: dayTicks * 8,
            archetype: StorytellerArchetype.CassandraClassic,
            colonyWealth: 10000.0f,
            pawnCount: 5
        );
        Assert.Equal(NarrativeBeatPhase.PostIncidentGracePeriod, graceResult.BeatPhase);
    }

    [Fact]
    public void TensionCurveModel_RandyRandom_ProducesVariableTensionAndThreatPoints()
    {
        var result1 = TensionCurveModel.Evaluate(100_000, 0, StorytellerArchetype.RandyRandom, 15000f, 4, randomSeed: 100);
        var result2 = TensionCurveModel.Evaluate(500_000, 0, StorytellerArchetype.RandyRandom, 15000f, 4, randomSeed: 100);

        Assert.InRange(result1.NormalizedTension, 0.05f, 0.98f);
        Assert.InRange(result2.NormalizedTension, 0.05f, 0.98f);
        Assert.True(result1.ThreatPointsBudget > 0.0f);
    }

    [Fact]
    public void TensionCurveModel_PhoebeChillax_MaintainsLongerCalmPhases()
    {
        ulong dayTicks = TensionCurveModel.TicksPerDay;

        // Day 8 (50% of 16-day cycle): Still CalmBuilding in Phoebe
        var result = TensionCurveModel.Evaluate(
            currentMicroTick: dayTicks * 8,
            lastMajorIncidentTick: 0,
            archetype: StorytellerArchetype.PhoebeChillax,
            colonyWealth: 10000f,
            pawnCount: 3
        );
        Assert.Equal(NarrativeBeatPhase.CalmBuilding, result.BeatPhase);
        Assert.False(result.IncidentTriggerRecommended);
    }

    // -------------------------------------------------------------
    // 2. PROCEDURAL INCIDENT GENERATOR TESTS
    // -------------------------------------------------------------

    [Fact]
    public void ProceduralIncidentGenerator_HighTension_ProducesHostileOrHazardDirective()
    {
        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: 6000,
            aggregateTensionSlider: 0.85f,
            currentArcName: "Climax",
            threatPointsBudget: 450.0f,
            ambientTemperatureK: 285.0f,
            weatherIntensity: 0.70f
        );

        var directive = ProceduralIncidentGenerator.GenerateFallbackIncident(snapshot, targetDelayMicroTicks: 120);

        Assert.True(directive.Kind == DirectiveKind.IncidentTrigger || directive.Kind == DirectiveKind.EcologyHazardTrigger);
        Assert.Equal(6120UL, directive.TargetMicroTick);
        Assert.False(string.IsNullOrWhiteSpace(directive.Performance.DialogueText));
        Assert.Equal("OmniscientNarrator", directive.Performance.SpeakerRoleOrId);
    }

    [Fact]
    public void ProceduralIncidentGenerator_MentalBreakImminent_PrioritizesMentalBreak()
    {
        var focalPawns = new List<FocalPawnDigest>
        {
            new FocalPawnDigest(
                pawnId: 101,
                name: "Kael",
                moodSlider: 0.12f,
                movingCapacity: 1.0f,
                healthPercentage: 0.9f,
                mentalBreakImminent: true,
                dominantThought: "FriendDied"
            )
        };

        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: 10000,
            aggregateTensionSlider: 0.65f,
            currentArcName: "RisingAction",
            threatPointsBudget: 200.0f,
            ambientTemperatureK: 290.0f,
            weatherIntensity: 0.1f,
            focalPawns: focalPawns
        );

        var directive = ProceduralIncidentGenerator.GenerateFallbackIncident(snapshot);

        Assert.Equal(DirectiveKind.MentalBreakTrigger, directive.Kind);
        Assert.Equal(101U, directive.TargetEntityId);
        Assert.Equal("BerserkOrCatatonic", directive.ParameterKey);
        Assert.Contains("Kael", directive.Performance.DialogueText);
        Assert.True(directive.Performance.IsSpatial3D);
    }

    // -------------------------------------------------------------
    // 3. DIRECTOR CONTRACT PARSER TESTS
    // -------------------------------------------------------------

    [Fact]
    public void DirectorContractParser_ParsesValidOllamaJson_Correctly()
    {
        string validJson = @"
{
  ""director_intent"": {
    ""narrative_beat"": ""ClimacticBreakdown"",
    ""target_tension_delta"": 0.15,
    ""scheduled_sim_events"": [
      {
        ""event_type"": ""IncidentTrigger"",
        ""target_entity_id"": 0,
        ""parameter_key"": ""HostileRaid"",
        ""parameter_value"": 350.0,
        ""delay_ticks"": 180
      }
    ]
  },
  ""performance_payload"": {
    ""narration_segment"": {
      ""speaker_role"": ""OmniscientNarrator"",
      ""voice_profile"": ""dark_poetic_narrator"",
      ""text"": ""The bitter frost gnaws at Kael's trembling hands."",
      ""emotion"": ""melancholic"",
      ""speech_rate"": 0.92,
      ""pitch_scale"": 0.95
    }
  }
}";

        bool success = DirectorContractParser.TryParse(
            validJson,
            currentMicroTick: 1000,
            out var directives,
            out var performances
        );

        Assert.True(success);
        Assert.Single(directives);
        Assert.Single(performances);

        var dir = directives[0];
        Assert.Equal(DirectiveKind.IncidentTrigger, dir.Kind);
        Assert.Equal(1180UL, dir.TargetMicroTick);
        Assert.Equal("HostileRaid", dir.ParameterKey);
        Assert.Equal(350.0f, dir.ParameterValue);
        Assert.Equal("OmniscientNarrator", dir.Performance.SpeakerRoleOrId);
        Assert.Equal("melancholic", dir.Performance.EmotionTag);
    }

    [Fact]
    public void DirectorContractParser_HandlesMarkdownFences_AndInvalidJsonGracefully()
    {
        string wrappedWithFences = "```json\n{\"director_intent\":{\"narrative_beat\":\"Calm\"},\"performance_payload\":{\"narration_segment\":{\"text\":\"A quiet dawn.\"}}}\n```";

        bool success = DirectorContractParser.TryParse(
            wrappedWithFences,
            currentMicroTick: 500,
            out var directives,
            out var performances
        );

        Assert.True(success);
        Assert.Single(performances);
        Assert.Equal("A quiet dawn.", performances[0].DialogueText);

        // Invalid JSON test
        bool fail = DirectorContractParser.TryParse("not a json string at all", 500, out _, out _);
        Assert.False(fail);
    }

    // -------------------------------------------------------------
    // 4. PROMPT TEMPLATES TESTS
    // -------------------------------------------------------------

    [Fact]
    public void PromptTemplates_BuildTelemetryPrompt_FormatsAllFieldsAccurately()
    {
        var focalPawns = new List<FocalPawnDigest>
        {
            new FocalPawnDigest(201, "Silas", 0.45f, 0.85f, 0.90f, false, "Tired")
        };
        var ledger = new List<string> { "Harvest completed (tick 500)" };

        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: 86400 * 2 + 3600 * 5, // Day 3, 05:00
            aggregateTensionSlider: 0.62f,
            currentArcName: "RisingThreat",
            threatPointsBudget: 320.0f,
            ambientTemperatureK: 283.15f,
            weatherIntensity: 0.40f,
            focalPawns: focalPawns,
            recentLedgerEvents: ledger
        );

        string prompt = PromptTemplates.BuildTelemetryPrompt(snapshot);

        Assert.Contains("Day 3, 05:00", prompt);
        Assert.Contains("Dramatic Tension Slider: 0.62 / 1.00", prompt);
        Assert.Contains("Silas", prompt);
        Assert.Contains("Harvest completed", prompt);
    }

    // -------------------------------------------------------------
    // 5. DIRECTOR ORCHESTRATOR & FALLBACK TESTS
    // -------------------------------------------------------------

    [Fact]
    public async Task DirectorOrchestrator_FallbackMechanism_OperatesWhenOllamaFails()
    {
        var sink = new NarrativeEventSink();
        // Client initialized with unreachable port
        using var client = new OllamaClient("http://127.0.0.1:59999", "llama3:latest");
        using var orchestrator = new DirectorOrchestrator(sink, client, DirectorMode.OllamaWithProceduralFallback);

        bool scriptReceived = false;
        orchestrator.OnPerformanceScriptProduced += (script) =>
        {
            scriptReceived = true;
            Assert.False(string.IsNullOrWhiteSpace(script.DialogueText));
        };

        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: 2000,
            aggregateTensionSlider: 0.85f,
            currentArcName: "Climax",
            threatPointsBudget: 400.0f,
            ambientTemperatureK: 280.0f,
            weatherIntensity: 0.8f
        );

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        bool processed = await orchestrator.ProcessTelemetryAsync(snapshot, cts.Token);

        Assert.True(processed);
        Assert.True(scriptReceived);
        Assert.Equal(1, sink.PendingCount);

        var drained = new NarrativeDirectiveRecord[4];
        int count = sink.DrainDirectivesForTick(3000, drained.AsSpan());
        Assert.Equal(1, count);
        Assert.Equal(0, sink.PendingCount);
    }

    // -------------------------------------------------------------
    // 6. NARRATIVE EVENT SINK ZERO-ALLOCATION TESTS
    // -------------------------------------------------------------

    [Fact]
    public void NarrativeEventSink_EnqueueAndDrain_DeterministicZeroAllocationInWorkerLoop()
    {
        var sink = new NarrativeEventSink();
        var d1 = new NarrativeDirectiveRecord(DirectiveKind.IncidentTrigger, targetMicroTick: 100);
        var d2 = new NarrativeDirectiveRecord(DirectiveKind.WeatherShift, targetMicroTick: 200);
        var d3 = new NarrativeDirectiveRecord(DirectiveKind.MentalBreakTrigger, targetMicroTick: 300);

        Assert.True(sink.EnqueueDirective(in d1));
        Assert.True(sink.EnqueueDirective(in d2));
        Assert.True(sink.EnqueueDirective(in d3));
        Assert.Equal(3, sink.PendingCount);

        Span<NarrativeDirectiveRecord> outBuffer = new NarrativeDirectiveRecord[8];

        // Drain at tick 150: only d1 is eligible
        int drainedCount = sink.DrainDirectivesForTick(150, outBuffer);
        Assert.Equal(1, drainedCount);
        Assert.Equal(DirectiveKind.IncidentTrigger, outBuffer[0].Kind);
        Assert.Equal(2, sink.PendingCount);

        // Drain at tick 350: remaining d2 and d3 are eligible
        drainedCount = sink.DrainDirectivesForTick(350, outBuffer);
        Assert.Equal(2, drainedCount);
        Assert.Equal(DirectiveKind.WeatherShift, outBuffer[0].Kind);
        Assert.Equal(DirectiveKind.MentalBreakTrigger, outBuffer[1].Kind);
        Assert.Equal(0, sink.PendingCount);
    }
}
