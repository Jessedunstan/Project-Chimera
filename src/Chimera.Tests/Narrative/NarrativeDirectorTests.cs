using System;
using Xunit;
using Chimera.Core.Director;

namespace Chimera.Tests.Narrative;

public sealed class NarrativeDirectorTests
{
    [Fact]
    public void SimTelemetrySnapshot_EncapsulatesWorldState()
    {
        var pawn = new FocalPawnDigest(
            pawnId: 101,
            name: "Kael",
            moodSlider: 0.22f,
            movingCapacity: 0.85f,
            healthPercentage: 0.90f,
            mentalBreakImminent: true,
            dominantThought: "Starving"
        );

        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: 6000,
            aggregateTensionSlider: 0.75f,
            currentArcName: "ClimacticTension",
            threatPointsBudget: 500.0f,
            ambientTemperatureK: 260.0f,
            weatherIntensity: 0.80f,
            focalPawns: new[] { pawn },
            recentLedgerEvents: new[] { "Kael collapsed from exhaustion" }
        );

        Assert.Equal(6000UL, snapshot.MicroTickIndex);
        Assert.Equal(0.75f, snapshot.AggregateTensionSlider);
        Assert.Equal("ClimacticTension", snapshot.CurrentArcName);
        Assert.Equal(500.0f, snapshot.ThreatPointsBudget);
        Assert.Single(snapshot.FocalPawns);
        Assert.Equal("Kael", snapshot.FocalPawns[0].Name);
        Assert.True(snapshot.FocalPawns[0].MentalBreakImminent);
        Assert.Single(snapshot.RecentLedgerEvents);
    }

    [Fact]
    public void NarrativeEventSink_EnqueueAndDrainAtTick_OperatesDeterministically()
    {
        var sink = new NarrativeEventSink();

        // Enqueue directive for tick 100
        sink.EnqueueDirective(new NarrativeDirectiveRecord(
            DirectiveKind.TensionShift,
            targetMicroTick: 100,
            parameterValue: 0.85f,
            parameterKey: "aggregate_tension"
        ));

        // Enqueue directive for tick 200 with voice payload
        sink.EnqueueDirective(new NarrativeDirectiveRecord(
            DirectiveKind.IncidentTrigger,
            targetMicroTick: 200,
            targetEntityId: 42,
            parameterKey: "BanditRaid",
            performance: new PerformanceScriptRecord(
                speakerRoleOrId: "OmniscientNarrator",
                voiceProfile: "dark_narrator",
                dialogueText: "They emerge from the frozen pine shadows.",
                emotionTag: "ominous"
            )
        ));

        Assert.Equal(2, sink.PendingCount);

        // At tick 50: Nothing should drain
        Span<NarrativeDirectiveRecord> drained = new NarrativeDirectiveRecord[4];
        int countAt50 = sink.DrainDirectivesForTick(currentMicroTick: 50, drained);
        Assert.Equal(0, countAt50);
        Assert.Equal(2, sink.PendingCount);

        // At tick 120: First directive should drain, second remains pending
        int countAt120 = sink.DrainDirectivesForTick(currentMicroTick: 120, drained);
        Assert.Equal(1, countAt120);
        Assert.Equal(DirectiveKind.TensionShift, drained[0].Kind);
        Assert.Equal(0.85f, drained[0].ParameterValue);
        Assert.Equal(1, sink.PendingCount);

        // At tick 250: Second directive should drain
        int countAt250 = sink.DrainDirectivesForTick(currentMicroTick: 250, drained);
        Assert.Equal(1, countAt250);
        Assert.Equal(DirectiveKind.IncidentTrigger, drained[0].Kind);
        Assert.Equal("They emerge from the frozen pine shadows.", drained[0].Performance.DialogueText);
        Assert.Equal(0, sink.PendingCount);
    }

    [Fact]
    public void PerformanceScriptRecord_ClampsParametersGracefully()
    {
        var record = new PerformanceScriptRecord(
            speakerRoleOrId: "PawnKael",
            voiceProfile: "kael_exhausted",
            dialogueText: "Cold...",
            emotionTag: "shivering",
            speechRate: 0.10f, // Lower than min 0.50f
            pitchScale: 5.0f,  // Higher than max 2.0f
            isSpatial3D: true
        );

        Assert.Equal(0.50f, record.SpeechRate);
        Assert.Equal(2.0f, record.PitchScale);
        Assert.True(record.IsSpatial3D);
        Assert.Equal("PawnKael", record.SpeakerRoleOrId);
    }

    [Fact]
    public void TensionCurveModel_CassandraClassic_CyclesThroughNarrativePhases()
    {
        // 1. Beginning of Cassandra cycle (day 0, tick 100): Calm building phase
        var earlyResult = TensionCurveModel.Evaluate(
            currentMicroTick: 100,
            lastMajorIncidentTick: 0,
            archetype: StorytellerArchetype.CassandraClassic,
            colonyWealth: 5000.0f,
            pawnCount: 3
        );

        Assert.Equal(NarrativeBeatPhase.CalmBuilding, earlyResult.BeatPhase);
        Assert.InRange(earlyResult.NormalizedTension, 0.20f, 0.60f);
        Assert.False(earlyResult.IncidentTriggerRecommended);
        Assert.True(earlyResult.ThreatPointsBudget > 0.0f);

        // 2. Mid-cycle peak tension (day 5.5 = ~475,200 ticks = 55% of Cassandra 10-day cycle)
        ulong midCycleTick = (ulong)(TensionCurveModel.CassandraCycleLengthTicks * 0.55f);
        var peakResult = TensionCurveModel.Evaluate(
            currentMicroTick: midCycleTick,
            lastMajorIncidentTick: 0,
            archetype: StorytellerArchetype.CassandraClassic,
            colonyWealth: 5000.0f,
            pawnCount: 3
        );

        Assert.Equal(NarrativeBeatPhase.TensionPeak, peakResult.BeatPhase);
        Assert.InRange(peakResult.NormalizedTension, 0.60f, 0.85f);

        // 3. Climax incident phase (day 7.5 = ~648,000 ticks = 75% of Cassandra cycle)
        ulong climaxTick = (ulong)(TensionCurveModel.CassandraCycleLengthTicks * 0.75f);
        var climaxResult = TensionCurveModel.Evaluate(
            currentMicroTick: climaxTick,
            lastMajorIncidentTick: 0,
            archetype: StorytellerArchetype.CassandraClassic,
            colonyWealth: 5000.0f,
            pawnCount: 3
        );

        Assert.Equal(NarrativeBeatPhase.ClimaxIncident, climaxResult.BeatPhase);
        Assert.InRange(climaxResult.NormalizedTension, 0.85f, 0.95f);
        Assert.True(climaxResult.IncidentTriggerRecommended, "Climax incident must recommend incident when overdue");
    }

    [Fact]
    public void ProceduralIncidentGenerator_ProducesDeterministicMentalBreakIncident_WhenPawnVulnerable()
    {
        var vulnerablePawn = new FocalPawnDigest(
            pawnId: 42,
            name: "Gimli",
            moodSlider: 0.12f,
            movingCapacity: 1.0f,
            healthPercentage: 0.8f,
            mentalBreakImminent: true,
            dominantThought: "Ate Without Table"
        );

        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: 12000,
            aggregateTensionSlider: 0.80f,
            currentArcName: "DesperationArc",
            threatPointsBudget: 600.0f,
            ambientTemperatureK: 290.0f,
            weatherIntensity: 0.2f,
            focalPawns: new[] { vulnerablePawn },
            recentLedgerEvents: new[] { "Gimli is in extreme psychological distress" }
        );

        var directive = ProceduralIncidentGenerator.GenerateFallbackIncident(snapshot, targetDelayMicroTicks: 180);

        Assert.Equal(DirectiveKind.MentalBreakTrigger, directive.Kind);
        Assert.Equal(12180UL, directive.TargetMicroTick);
        Assert.Equal(42UL, directive.TargetEntityId);
        Assert.Equal("pawn_exhausted", directive.Performance.VoiceProfile);
        Assert.Contains("Gimli", directive.Performance.DialogueText);
        Assert.Equal("despairing", directive.Performance.EmotionTag);
    }

    [Fact]
    public async System.Threading.Tasks.Task DirectorOrchestrator_FallbackMode_ProducesDirectiveAndInvokesEvent()
    {
        var sink = new NarrativeEventSink();
        using var orchestrator = new Chimera.Narrative.DirectorOrchestrator(
            sink,
            ollamaClient: null,
            initialMode: Chimera.Narrative.DirectorMode.PureProceduralFallback
        );

        PerformanceScriptRecord? producedScript = null;
        orchestrator.OnPerformanceScriptProduced += script =>
        {
            producedScript = script;
        };

        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: 1000,
            aggregateTensionSlider: 0.25f,
            currentArcName: "PeacefulSpring",
            threatPointsBudget: 200.0f,
            ambientTemperatureK: 295.0f,
            weatherIntensity: 0.1f,
            focalPawns: Array.Empty<FocalPawnDigest>(),
            recentLedgerEvents: Array.Empty<string>()
        );

        bool scheduled = await orchestrator.ProcessTelemetryAsync(snapshot);

        Assert.True(scheduled);
        Assert.Equal(1, sink.PendingCount);
        Assert.NotNull(producedScript);
        Assert.False(string.IsNullOrEmpty(producedScript.Value.DialogueText));
    }
}
