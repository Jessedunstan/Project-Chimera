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
}
