using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.History;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Social;
using Chimera.Core.Micro.Thoughts;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class PeerNoteMoraleAndChronicleTests
{
    [Fact]
    public void PeerNoteAndChronicleStructs_AreUnmanagedBlittable()
    {
        Assert.True(Marshal.SizeOf<PeerObservationNote>() > 0);
        Assert.True(Marshal.SizeOf<ColonistSocialPulseState>() > 0);
        Assert.True(Marshal.SizeOf<LiveChronicleEntry>() > 0);
        Assert.True(Marshal.SizeOf<DialogueEvaluationContext>() > 0);
    }

    [Fact]
    public void PeerNoteExchange_EnforcesOnePerDayCooldownPerPair()
    {
        var logistics = new ColonistLogisticsEngine(colonistCount: 8, stockpileCapacity: 64);
        var engine = new PeerNoteAndMoraleEngine(peerCount: 8, noteCapacity: 16, worldSeed: 42UL);

        // Day 0: first exchange succeeds, second exchange on Day 0 for same pair (0,1) or symmetric (1,0) is blocked
        Assert.True(engine.CanExchangeNoteToday(0, 1, microTick: 100UL));
        Assert.True(engine.TryExchangePeerNote(0, 1, microTick: 100UL, logistics));
        Assert.False(engine.CanExchangeNoteToday(0, 1, microTick: 10_000UL));
        Assert.False(engine.TryExchangePeerNote(1, 0, microTick: 10_000UL, logistics));
        Assert.Equal(1, engine.NoteCount);

        // Distinct pair (0,2) CAN exchange on Day 0
        Assert.True(engine.TryExchangePeerNote(0, 2, microTick: 10_500UL, logistics));
        Assert.Equal(2, engine.NoteCount);

        // Day 1: cooldown resets deterministically once microTick crosses TicksPerDay
        ulong day1Tick = PeerNoteAndMoraleEngine.TicksPerDay + 50UL;
        Assert.True(engine.CanExchangeNoteToday(0, 1, day1Tick));
        Assert.True(engine.TryExchangePeerNote(0, 1, day1Tick, logistics));
        Assert.Equal(3, engine.NoteCount);
    }

    [Fact]
    public void PeerNoteRingBuffer_WrapsAroundAtFixedCapacityKeepingNewestFirst()
    {
        const int cap = 8;
        var engine = new PeerNoteAndMoraleEngine(peerCount: 16, noteCapacity: cap, worldSeed: 99UL);

        for (int i = 0; i < 12; i++)
        {
            Assert.True(engine.TryExchangePeerNote(0, i + 1, microTick: (ulong)(100 + i)));
        }

        Assert.Equal(cap, engine.NoteCount);
        Assert.Equal(12UL, engine.TotalNotesExchanged);

        Span<PeerObservationNote> recent = stackalloc PeerObservationNote[cap];
        int copied = engine.CopyRecentNotes(recent);
        Assert.Equal(cap, copied);

        // Newest note is at index 0 (NoteId 12, SubjectId 12), oldest retained is NoteId 5 (SubjectId 5)
        Assert.Equal(12u, recent[0].NoteId);
        Assert.Equal((ushort)12, recent[0].SubjectId);
        Assert.Equal(5u, recent[cap - 1].NoteId);
        Assert.Equal((ushort)5, recent[cap - 1].SubjectId);
    }

    [Fact]
    public void PeerNotesFeedAdventureSocialDialogueAndChronicleGenerator()
    {
        using var ledger = new HistoricalLedger(capacity: 256);
        var chronicle = new ProceduralHistoricalChronicleGenerator();
        chronicle.GenerateWorldHistory(ledger, worldSeed: 0x3249654f4f44954UL, totalYears: 200);
        int initialLedgerCount = ledger.Count;

        var logistics = new ColonistLogisticsEngine(colonistCount: 8, stockpileCapacity: 64);
        var peerEngine = new PeerNoteAndMoraleEngine(peerCount: 8, noteCapacity: 16, worldSeed: 777UL);

        // Force an isolation warning / morale concern on peer 2 so peer note carries negative/warning gossip
        for (int s = 0; s < 5; s++)
        {
            peerEngine.RecordTaskOutput(2, 1.0f, (ulong)(100 + s), logistics, chronicle, ledger);
        }

        Assert.True(peerEngine.TryExchangePeerNote(1, 2, microTick: 500UL, logistics, chronicle, ledger));

        // Chronicle generator & ledger received both the isolation milestone and the live peer observation
        Assert.True(chronicle.LiveEntryCount >= 2);
        Assert.True(ledger.Count >= initialLedgerCount + 2);

        Span<LiveChronicleEntry> liveEntries = stackalloc LiveChronicleEntry[8];
        int liveCopied = chronicle.CopyLiveEntries(liveEntries);
        Assert.True(liveCopied >= 2);
        Assert.Equal(HistoricalEventType.PeerObservation, liveEntries[0].EventType);

        // AdventureSocialDialogueEngine uses peer gossip to influence topic and tone
        var npcProfile = new TraitPsychologyProfile
        {
            Openness = 0.5f,
            Conscientiousness = 0.5f,
            Extraversion = 0.5f,
            Agreeableness = 0.5f,
            Neuroticism = 0.3f,
            Traits = PawnTraitFlags.None
        };

        var baseCtx = new DialogueEvaluationContext(
            heroId: 1,
            npcId: 2,
            topic: DialogueTopicKind.Greeting,
            heroCharisma: 0.6f,
            npcOpinionOfHero: 30.0f,
            ideologicalCompatibility: 0.2f,
            romanceAttraction: 0.0f,
            currentTick: 510L);

        var warningNote = new PeerObservationNote(
            noteId: 99,
            tick: 505UL,
            dayIndex: 0u,
            observerId: 1,
            subjectId: 2,
            category: PeerNoteCategory.MoraleWarning,
            trustDelta: -0.08f,
            resultingTrust: -0.08f,
            subjectMorale01: 0.28f,
            summary: new FixedString64("Low spirits warned"));

        var rumorNote = new PeerObservationNote(
            noteId: 100,
            tick: 506UL,
            dayIndex: 0u,
            observerId: 1,
            subjectId: 2,
            category: PeerNoteCategory.RumorDiscovery,
            trustDelta: 0.12f,
            resultingTrust: 0.25f,
            subjectMorale01: 0.78f,
            summary: new FixedString64("Shared cavern vein rumor"));

        Assert.Equal(DialogueTopicKind.AskForAid, AdventureSocialDialogueEngine.ResolveTopicWithPeerNote(DialogueTopicKind.Greeting, in warningNote));
        Assert.Equal(DialogueTopicKind.InquireRumors, AdventureSocialDialogueEngine.ResolveTopicWithPeerNote(DialogueTopicKind.Greeting, in rumorNote));

        var baseline = AdventureSocialDialogueEngine.EvaluateDialogue(in baseCtx, in npcProfile);
        var withWarning = AdventureSocialDialogueEngine.EvaluateDialogue(in baseCtx, in npcProfile, in warningNote);
        var withEngine = AdventureSocialDialogueEngine.EvaluateDialogueWithPeerNotes(in baseCtx, in npcProfile, peerEngine, npcPeerIndex: 2);

        Assert.Equal(DialogueResponseTone.WarmlyWelcoming, baseline.ResponseTone);
        Assert.True(withWarning.OpinionDeltaToHero < baseline.OpinionDeltaToHero);
        Assert.NotEqual(baseline.ResponseTone, withWarning.ResponseTone);
        Assert.NotEqual(baseline.DirectiveToken, withWarning.DirectiveToken);
        Assert.True(withEngine.OpinionDeltaToHero != baseline.OpinionDeltaToHero || withEngine.ResponseTone != baseline.ResponseTone);
    }

    [Fact]
    public void ProductivityWithZeroSocial_DecaysMoraleAndBiasesSocializeAtTavern()
    {
        var logistics = new ColonistLogisticsEngine(colonistCount: 4, stockpileCapacity: 32);
        var peerEngine = new PeerNoteAndMoraleEngine(peerCount: 4, noteCapacity: 16, worldSeed: 123UL);

        ref var col = ref logistics.GetColonist(0);
        col.Position = logistics.WorkshopPos;
        col.Somatic = ColonistSomaticTensor.CreateHealthy();
        col.Somatic.CraftAffiliation = 0.80f;
        col.Somatic.SocialBonding = 0.10f;
        col.Somatic.MoraleMomentum = 0.10f;

        // Baseline action at workshop with low social bonding is CraftAtWorkshop
        ColonistUtilityAction initialAction = logistics.EvaluateOptimalAction(0, out _, out _);
        Assert.Equal(ColonistUtilityAction.CraftAtWorkshop, initialAction);

        float initialMomentum = col.Somatic.MoraleMomentum;

        // High task output paired with zero social interaction decays MoraleMomentum and raises CultureSeekingFlag
        for (int i = 0; i < 6; i++)
        {
            peerEngine.RecordTaskOutput(0, 0.9f, microTick: (ulong)(60 + i * 60), logistics);
        }

        ref readonly var pulse = ref peerEngine.GetPulse(0);
        Assert.True(col.Somatic.MoraleMomentum < initialMomentum, "MoraleMomentum must decay under isolated high productivity.");
        Assert.Equal((byte)1, pulse.CultureSeekingFlag);
        Assert.True(logistics.GetSocialSeekBias(0) >= 0.50f);

        ColonistUtilityAction emergentAction = logistics.EvaluateOptimalAction(0, out _, out _);
        Assert.Equal(ColonistUtilityAction.SocializeAtTavern, emergentAction);

        // Socializing recovers MoraleMomentum and relieves isolation flag
        float decayedMomentum = col.Somatic.MoraleMomentum;
        peerEngine.RecordSocialInteraction(0, 1, microTick: 1000UL, trustDelta: 0.08f, logistics);
        Assert.True(col.Somatic.MoraleMomentum > decayedMomentum);
        Assert.Equal((byte)0, peerEngine.GetPulse(0).CultureSeekingFlag);
    }

    [Fact]
    public void PeerNoteAndMoraleSimulation_ZeroSteadyStateGcAcross1000Ticks()
    {
        using var ledger = new HistoricalLedger(capacity: 2048);
        var chronicle = new ProceduralHistoricalChronicleGenerator();
        chronicle.GenerateWorldHistory(ledger, worldSeed: 1337UL, totalYears: 50);

        var logistics = new ColonistLogisticsEngine(colonistCount: 32, stockpileCapacity: 64);
        var peerEngine = new PeerNoteAndMoraleEngine(peerCount: 32, noteCapacity: 64, worldSeed: 1337UL);
        var npcProfile = TraitPsychologyProfile.CreateDefault();
        var ctx = new DialogueEvaluationContext(1, 2, DialogueTopicKind.Greeting, 0.7f, 20f, 0.3f, 0f, 0L);

        // Co-locate a few pairs so proximity note exchange + chronicle feeding executes during warmup and run
        logistics.GetColonist(0).Position = new Vector3(10f, 60f, 10f);
        logistics.GetColonist(1).Position = new Vector3(11f, 60f, 10f);

        // Warm up JIT
        for (ulong t = 0; t < 120; t++)
        {
            logistics.StepMicroTick(t);
            peerEngine.StepMicroTick(t, logistics, chronicle, ledger);
            _ = AdventureSocialDialogueEngine.EvaluateDialogueWithPeerNotes(in ctx, in npcProfile, peerEngine, 0);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();

        const int ticks = 1000;
        for (ulong t = 120; t < 120 + ticks; t++)
        {
            // Cross day boundaries inside the 1,000-tick loop? Also step normal ticks + explicit day wrap check:
            ulong simTick = t == 600 ? PeerNoteAndMoraleEngine.TicksPerDay + 5UL : t;
            logistics.StepMicroTick(simTick);
            peerEngine.StepMicroTick(simTick, logistics, chronicle, ledger);
            _ = AdventureSocialDialogueEngine.EvaluateDialogueWithPeerNotes(in ctx, in npcProfile, peerEngine, 0);
        }

        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }
}
