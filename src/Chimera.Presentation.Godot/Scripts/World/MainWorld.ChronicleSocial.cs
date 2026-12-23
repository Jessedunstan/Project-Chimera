using System;
using System.Collections.Concurrent;
using System.Threading;
using Godot;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.History;
using Chimera.Core.Micro.Social;
using Chimera.Presentation.Godot.UI;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Priority 3 Paired Vertical Slice: Daily Peer Note-Exchange, Emergent Morale Meter,
/// and Diegetic In-World Chronicle / Broadsheet double-buffered snapshot bridge.
/// </summary>
public partial class MainWorld
{
    private enum ChronicleSimCommandKind : byte
    {
        SeedProofScenario = 0,
        RecordHeroDialogue = 1
    }

    private readonly record struct ChronicleSimCommand(
        ChronicleSimCommandKind Kind,
        int PeerIndex = 0,
        float TrustDelta = 0.0f);

    private PeerNoteAndMoraleEngine? _peerNoteEngine;
    private readonly ConcurrentQueue<ChronicleSimCommand> _pendingChronicleCommands = new();

    private readonly LiveChronicleEntry[][] _chronicleLiveBuffers =
    {
        new LiveChronicleEntry[ProceduralHistoricalChronicleGenerator.MaxLiveEntries],
        new LiveChronicleEntry[ProceduralHistoricalChronicleGenerator.MaxLiveEntries]
    };
    private readonly PeerObservationNote[][] _peerNoteSnapshotBuffers =
    {
        new PeerObservationNote[PeerNoteAndMoraleEngine.DefaultNoteCapacity],
        new PeerObservationNote[PeerNoteAndMoraleEngine.DefaultNoteCapacity]
    };
    private readonly ColonistSocialPulseState[][] _socialPulseSnapshotBuffers =
    {
        new ColonistSocialPulseState[256],
        new ColonistSocialPulseState[256]
    };
    private readonly ChronicleBroadsheetHeader[] _chronicleHeaderSnapshots = new ChronicleBroadsheetHeader[2];
    private string[] _chronicleColonistNames = Array.Empty<string>();

    private volatile int _chronicleFrontIndex;
    private volatile int _chronicleLiveCount;
    private volatile int _chronicleNoteCount;
    private volatile int _chroniclePulseCount;
    private long _chronicleSnapshotVersion;
    private ulong _lastPublishedPeerNoteVersion = ulong.MaxValue;
    private ulong _lastPublishedChronicleLiveVersion = ulong.MaxValue;

    /// <summary>
    /// Simulation worker, 60 Hz: steps <see cref="PeerNoteAndMoraleEngine"/> against <see cref="ColonistLogisticsEngine"/>,
    /// feeds <see cref="ProceduralHistoricalChronicleGenerator"/>, and publishes lock-free UI snapshots.
    /// </summary>
    private void StepPeerNotesAndChronicle(ulong microTick)
    {
        if (_colonistLogistics == null) return;

        _peerNoteEngine ??= new PeerNoteAndMoraleEngine(
            peerCount: _colonistLogistics.ColonistCount,
            noteCapacity: PeerNoteAndMoraleEngine.DefaultNoteCapacity,
            worldSeed: _config.Seed);

        bool forcePublish = false;
        while (_pendingChronicleCommands.TryDequeue(out var cmd))
        {
            forcePublish = true;
            switch (cmd.Kind)
            {
                case ChronicleSimCommandKind.SeedProofScenario:
                    ExecuteChronicleProofScenarioOnWorker(microTick);
                    break;

                case ChronicleSimCommandKind.RecordHeroDialogue:
                    _peerNoteEngine.RecordSocialInteraction(
                        colonistIndex: Math.Clamp(cmd.PeerIndex, 0, _peerNoteEngine.PeerCount - 1),
                        partnerIndex: 0,
                        microTick: microTick,
                        trustDelta: cmd.TrustDelta,
                        logistics: _colonistLogistics);
                    break;
            }
        }

        _peerNoteEngine.StepMicroTick(microTick, _colonistLogistics, _chronicleGenerator, _historicalLedger);
        StepDiplomacyGraph(microTick);

        bool versionChanged = _peerNoteEngine.NoteVersion != _lastPublishedPeerNoteVersion
            || _chronicleGenerator.LiveEntryVersion != _lastPublishedChronicleLiveVersion;

        if (forcePublish || versionChanged || microTick % HudStatusIntervalTicks == 0)
        {
            int back = _chronicleFrontIndex ^ 1;
            int liveCount = _chronicleGenerator.CopyLiveEntries(_chronicleLiveBuffers[back]);
            int noteCount = _peerNoteEngine.CopyRecentNotes(_peerNoteSnapshotBuffers[back]);
            int pulseCount = _peerNoteEngine.CopySocialPulses(_socialPulseSnapshotBuffers[back]);

            _chronicleHeaderSnapshots[back] = new ChronicleBroadsheetHeader(
                SpanYears: _chronicleGenerator.SpanYears,
                EraName: ProceduralHistoricalChronicleGenerator.GetEraName(_chronicleGenerator.SpanYears),
                CurrentDayIndex: _peerNoteEngine.CurrentDayIndex,
                LivingRealms: _chronicleGenerator.LivingRealmCount,
                TotalRealmsRose: ProceduralHistoricalChronicleGenerator.LineageCount + _chronicleGenerator.RiseCount,
                TotalRealmsFell: _chronicleGenerator.FallCount,
                ArtifactCount: _chronicleGenerator.Artifacts.Length,
                SpireCount: _chronicleGenerator.Spires.Length,
                OutsidersWithSkyTech: _chronicleGenerator.OutsidersWithSkyTechCount,
                LedgerEventCount: _historicalLedger.Count,
                TotalNotesExchanged: _peerNoteEngine.TotalNotesExchanged,
                CultureSeekingCount: _peerNoteEngine.CountCultureSeekingColonists());

            _chronicleLiveCount = liveCount;
            _chronicleNoteCount = noteCount;
            _chroniclePulseCount = pulseCount;
            _lastPublishedPeerNoteVersion = _peerNoteEngine.NoteVersion;
            _lastPublishedChronicleLiveVersion = _chronicleGenerator.LiveEntryVersion;
            _chronicleFrontIndex = back;
            Interlocked.Increment(ref _chronicleSnapshotVersion);
        }
    }

    private void ExecuteChronicleProofScenarioOnWorker(ulong microTick)
    {
        if (_peerNoteEngine == null || _colonistLogistics == null) return;
        _peerNoteEngine.SeedChronicleProofScenario(_colonistLogistics, microTick, _chronicleGenerator, _historicalLedger);
    }

    /// <summary>
    /// Main thread: reads the latest published peer gossip note for <paramref name="peerId"/> (or any recent note)
    /// from the lock-free double-buffered snapshot so <see cref="AdventureSocialDialogueEngine"/> reflects colony gossip.
    /// </summary>
    private bool TryGetLatestPublishedPeerNote(int peerId, out PeerObservationNote note)
    {
        int front = _chronicleFrontIndex;
        int count = Math.Min(_chronicleNoteCount, _peerNoteSnapshotBuffers[front].Length);
        var buf = _peerNoteSnapshotBuffers[front];
        for (int i = 0; i < count; i++)
        {
            if (buf[i].ObserverId == peerId || buf[i].SubjectId == peerId)
            {
                note = buf[i];
                return true;
            }
        }
        if (count > 0)
        {
            note = buf[0];
            return true;
        }
        note = default;
        return false;
    }

    private void SyncChronicleBroadsheetHud()
    {
        if (_architectMenu == null || !_architectMenu.IsChronicleOpen) return;

        EnsureChronicleColonistNames();
        int front = _chronicleFrontIndex;
        long version = Interlocked.Read(ref _chronicleSnapshotVersion);

        int liveCount = Math.Min(_chronicleLiveCount, _chronicleLiveBuffers[front].Length);
        int noteCount = Math.Min(_chronicleNoteCount, _peerNoteSnapshotBuffers[front].Length);
        int pulseCount = Math.Min(_chroniclePulseCount, _socialPulseSnapshotBuffers[front].Length);

        _architectMenu.UpdateChronicleBroadsheetState(
            version,
            in _chronicleHeaderSnapshots[front],
            _chronicleLiveBuffers[front].AsSpan(0, liveCount),
            _chronicleGenerator.Civilizations,
            _chronicleGenerator.Artifacts,
            _chronicleGenerator.Spires,
            _peerNoteSnapshotBuffers[front].AsSpan(0, noteCount),
            _socialPulseSnapshotBuffers[front].AsSpan(0, pulseCount),
            _chronicleColonistNames);
    }

    private void EnsureChronicleColonistNames()
    {
        if (_chronicleColonistNames.Length > 0) return;
        int count = Math.Max(8, _companionRoster?.Count ?? 7);
        var names = new string[count];
        for (int i = 0; i < count; i++)
        {
            if (_companionRoster != null && i < _companionRoster.Count)
            {
                names[i] = _companionRoster.GetName(i);
            }
            else if (i == 7)
            {
                names[i] = ColonistName;
            }
            else
            {
                names[i] = $"Colonist #{i}";
            }
        }
        _chronicleColonistNames = names;
    }

    private void OpenDiegeticChronicleFromCommand()
    {
        if (_architectMenu == null) return;
        _architectMenu.Visible = true;
        _architectMenu.OpenChroniclePanel();
        SyncChronicleBroadsheetHud();
    }
}
