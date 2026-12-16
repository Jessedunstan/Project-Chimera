using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.History;
using Chimera.Core.Micro.Needs;

namespace Chimera.Core.Micro.Social;

/// <summary>
/// Semantic classification of a daily peer observation / gossip note exchanged between colonists.
/// </summary>
public enum PeerNoteCategory : byte
{
    WorkProgress = 0,
    MoraleWarning = 1,
    TrustBond = 2,
    RumorDiscovery = 3,
    TavernInvite = 4,
    IsolationConcern = 5
}

/// <summary>
/// Unmanaged blittable record stored in the fixed-capacity peer observation ring buffer.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct PeerObservationNote
{
    public uint NoteId { get; init; }
    public ulong Tick { get; init; }
    public uint DayIndex { get; init; }
    public ushort ObserverId { get; init; }
    public ushort SubjectId { get; init; }
    public PeerNoteCategory Category { get; init; }
    private readonly byte _pad0;
    private readonly byte _pad1;
    private readonly byte _pad2;
    public float TrustDelta { get; init; }
    public float ResultingTrust { get; init; }
    public float SubjectMorale01 { get; init; }
    public FixedString64 Summary { get; init; }

    public PeerObservationNote(
        uint noteId,
        ulong tick,
        uint dayIndex,
        ushort observerId,
        ushort subjectId,
        PeerNoteCategory category,
        float trustDelta,
        float resultingTrust,
        float subjectMorale01,
        FixedString64 summary)
    {
        NoteId = noteId;
        Tick = tick;
        DayIndex = dayIndex;
        ObserverId = observerId;
        SubjectId = subjectId;
        Category = category;
        _pad0 = 0;
        _pad1 = 0;
        _pad2 = 0;
        TrustDelta = trustDelta;
        ResultingTrust = resultingTrust;
        SubjectMorale01 = Math.Clamp(subjectMorale01, 0.0f, 1.0f);
        Summary = summary;
    }
}

/// <summary>
/// Per-colonist emergent morale, task-output, and social-isolation pulse state (unmanaged blittable struct).
/// Couples high productivity with zero social interaction to emergent <see cref="CultureSeekingFlag"/> tavern bias.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonistSocialPulseState
{
    public ushort ColonistId;
    public byte CultureSeekingFlag;
    public byte ActiveAction;
    public float CumulativeTaskOutput;
    public float TaskOutputSinceLastSocial;
    public float IsolationScore01;
    public float Morale01;
    public float MoraleMomentum;
    public float TrustAverage;
    public uint SocialInteractionsToday;
    public uint TotalSocialInteractions;
    public ulong LastSocialTick;
    public uint LastNoteDay;
}

/// <summary>
/// Priority 3 Core Simulation Engine: Daily Peer Note-Exchange &amp; Productivity-vs-Isolation Morale Coupling.
/// Enforces &lt;= 1 note/day per colonist pair, stores notes in a fixed-capacity ring buffer,
/// feeds <see cref="ProceduralHistoricalChronicleGenerator"/> &amp; <see cref="AdventureSocialDialogueEngine"/>,
/// and biases <see cref="ColonistLogisticsEngine"/> toward <see cref="ColonistUtilityAction.SocializeAtTavern"/>
/// when high task output coincides with zero social interaction. Zero steady-state GC allocation at 60Hz.
/// </summary>
public sealed class PeerNoteAndMoraleEngine
{
    public const ulong TicksPerDay = (ulong)NeedConstants.TicksPerDay;
    public const int DefaultNoteCapacity = 64;
    public const float DefaultInteractionRadiusMeters = 3.5f;
    public const float IsolationThresholdForCultureSeek = 0.45f;

    private readonly int _peerCount;
    private readonly PeerObservationNote[] _noteRing;
    private readonly ColonistSocialPulseState[] _pulses;
    private readonly uint[] _pairLastNoteDay;
    private readonly float[] _pairTrust;
    private readonly byte[] _isolatedAlertSentDayFlag;
    private readonly ulong _worldSeed;

    private int _noteHead;
    private int _noteCount;
    private uint _nextNoteId = 1;
    private uint _currentDayIndex;
    private ulong _noteVersion;
    private ulong _totalNotesExchanged;
    private int _scanCursor;

    public int PeerCount => _peerCount;
    public int NoteCapacity => _noteRing.Length;
    public int NoteCount => _noteCount;
    public ulong TotalNotesExchanged => _totalNotesExchanged;
    public ulong NoteVersion => _noteVersion;
    public uint CurrentDayIndex => _currentDayIndex;

    public PeerNoteAndMoraleEngine(
        int peerCount = 256,
        int noteCapacity = DefaultNoteCapacity,
        ulong worldSeed = 1337UL)
    {
        _peerCount = Math.Clamp(peerCount, 1, 512);
        int cap = Math.Max(8, noteCapacity);
        _noteRing = new PeerObservationNote[cap];
        _pulses = new ColonistSocialPulseState[_peerCount];
        _pairLastNoteDay = new uint[_peerCount * _peerCount];
        _pairTrust = new float[_peerCount * _peerCount];
        _isolatedAlertSentDayFlag = new byte[_peerCount];
        _worldSeed = worldSeed != 0UL ? worldSeed : 1337UL;

        Array.Fill(_pairLastNoteDay, uint.MaxValue);
        for (int i = 0; i < _peerCount; i++)
        {
            _pulses[i] = new ColonistSocialPulseState
            {
                ColonistId = (ushort)i,
                Morale01 = 0.72f,
                MoraleMomentum = 0.0f,
                TrustAverage = 0.15f,
                LastNoteDay = uint.MaxValue
            };
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint GetDayIndex(ulong microTick) => (uint)(microTick / TicksPerDay);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly ColonistSocialPulseState GetPulse(int colonistIndex) => ref _pulses[colonistIndex];

    /// <summary>
    /// Returns true if <paramref name="peerA"/> and <paramref name="peerB"/> are distinct, valid,
    /// and have not yet exchanged a peer observation note on the day of <paramref name="microTick"/> (&lt;= 1/day).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool CanExchangeNoteToday(int peerA, int peerB, ulong microTick)
    {
        if ((uint)peerA >= (uint)_peerCount || (uint)peerB >= (uint)_peerCount || peerA == peerB)
        {
            return false;
        }

        int lo = peerA < peerB ? peerA : peerB;
        int hi = peerA < peerB ? peerB : peerA;
        uint dayIndex = GetDayIndex(microTick);
        return _pairLastNoteDay[(lo * _peerCount) + hi] != dayIndex;
    }

    /// <summary>
    /// Gets the pairwise trust score in [-1, 1] between two peers.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetPairTrust(int peerA, int peerB)
    {
        if ((uint)peerA >= (uint)_peerCount || (uint)peerB >= (uint)_peerCount || peerA == peerB)
        {
            return 0.0f;
        }
        int lo = peerA < peerB ? peerA : peerB;
        int hi = peerA < peerB ? peerB : peerA;
        return _pairTrust[(lo * _peerCount) + hi];
    }

    /// <summary>
    /// Attempts a deterministic peer observation &amp; gossip exchange between <paramref name="observerId"/>
    /// and <paramref name="subjectId"/>, enforcing the &lt;= 1/day pair cooldown (0B steady-state GC).
    /// </summary>
    public bool TryExchangePeerNote(
        int observerId,
        int subjectId,
        ulong microTick,
        ColonistLogisticsEngine? logistics = null,
        ProceduralHistoricalChronicleGenerator? chronicle = null,
        HistoricalLedger? ledger = null)
    {
        if (!CanExchangeNoteToday(observerId, subjectId, microTick))
        {
            return false;
        }

        uint dayIndex = GetDayIndex(microTick);
        AdvanceDayIfNeeded(dayIndex);

        int lo = observerId < subjectId ? observerId : subjectId;
        int hi = observerId < subjectId ? subjectId : observerId;
        int pairIdx = (lo * _peerCount) + hi;
        _pairLastNoteDay[pairIdx] = dayIndex;

        ref var obs = ref _pulses[observerId];
        ref var sub = ref _pulses[subjectId];

        float subMorale = logistics != null && subjectId < logistics.ColonistCount
            ? ComputeMorale01(in logistics.GetColonist(subjectId).Somatic, in sub)
            : sub.Morale01;

        PeerNoteCategory category;
        float trustDelta;
        if (sub.CultureSeekingFlag != 0 || sub.IsolationScore01 >= IsolationThresholdForCultureSeek)
        {
            category = sub.ActiveAction == (byte)ColonistUtilityAction.SocializeAtTavern
                ? PeerNoteCategory.TavernInvite
                : PeerNoteCategory.IsolationConcern;
            trustDelta = 0.03f;
        }
        else if (subMorale < 0.40f)
        {
            category = PeerNoteCategory.MoraleWarning;
            trustDelta = -0.04f;
        }
        else if (sub.CumulativeTaskOutput >= 1.0f || obs.CumulativeTaskOutput >= 1.0f)
        {
            category = PeerNoteCategory.WorkProgress;
            trustDelta = 0.06f;
        }
        else
        {
            ulong h = SplitMix64(_worldSeed ^ microTick ^ ((ulong)(uint)lo << 16) ^ (uint)hi);
            category = (h & 3UL) == 0UL ? PeerNoteCategory.RumorDiscovery : PeerNoteCategory.TrustBond;
            trustDelta = category == PeerNoteCategory.RumorDiscovery ? 0.05f : 0.08f;
        }

        float newTrust = Math.Clamp(_pairTrust[pairIdx] + trustDelta, -1.0f, 1.0f);
        _pairTrust[pairIdx] = newTrust;

        Span<char> buf = stackalloc char[64];
        var w = new ChronicleTextWriter(buf);
        w.Append("C#");
        w.Append(observerId);
        w.Append("->C#");
        w.Append(subjectId);
        w.Append(": ");
        switch (category)
        {
            case PeerNoteCategory.WorkProgress:
                w.Append("Craft & haul steady (M:");
                w.Append((int)MathF.Round(subMorale * 100.0f));
                w.Append("%)");
                break;
            case PeerNoteCategory.MoraleWarning:
                w.Append("Low spirits warned (M:");
                w.Append((int)MathF.Round(subMorale * 100.0f));
                w.Append("%)");
                break;
            case PeerNoteCategory.IsolationConcern:
                w.Append("Overworked & isolated! Tavern?");
                break;
            case PeerNoteCategory.TavernInvite:
                w.Append("Met en route to tavern hearth");
                break;
            case PeerNoteCategory.RumorDiscovery:
                w.Append("Shared cavern vein rumor");
                break;
            default:
                w.Append("Trust bond affirmed (T:");
                w.Append((int)MathF.Round(newTrust * 100.0f));
                w.Append("%)");
                break;
        }

        var note = new PeerObservationNote(
            noteId: _nextNoteId++,
            tick: microTick,
            dayIndex: dayIndex,
            observerId: (ushort)observerId,
            subjectId: (ushort)subjectId,
            category: category,
            trustDelta: trustDelta,
            resultingTrust: newTrust,
            subjectMorale01: subMorale,
            summary: new FixedString64(w.Text));

        PushNote(in note);

        ApplySocialExchangeRecovery(observerId, trustDelta, microTick, dayIndex, logistics);
        ApplySocialExchangeRecovery(subjectId, trustDelta, microTick, dayIndex, logistics);

        chronicle?.RecordLivePeerNote(in note, microTick, ledger);
        return true;
    }

    /// <summary>
    /// Records productive task output for <paramref name="colonistIndex"/>.
    /// High output paired with zero social interaction decays <c>MoraleMomentum</c> and raises
    /// <see cref="ColonistSocialPulseState.CultureSeekingFlag"/> to bias <see cref="ColonistUtilityAction.SocializeAtTavern"/>.
    /// </summary>
    public void RecordTaskOutput(
        int colonistIndex,
        float outputAmount,
        ulong microTick,
        ColonistLogisticsEngine? logistics = null,
        ProceduralHistoricalChronicleGenerator? chronicle = null,
        HistoricalLedger? ledger = null)
    {
        if ((uint)colonistIndex >= (uint)_peerCount || outputAmount <= 0.0f) return;

        uint dayIndex = GetDayIndex(microTick);
        AdvanceDayIfNeeded(dayIndex);

        ref var pulse = ref _pulses[colonistIndex];
        pulse.CumulativeTaskOutput += outputAmount;
        pulse.TaskOutputSinceLastSocial += outputAmount;

        bool isolated = pulse.SocialInteractionsToday == 0 || (microTick > pulse.LastSocialTick + 600UL);
        if (isolated && pulse.TaskOutputSinceLastSocial >= 0.20f)
        {
            float strain = outputAmount * 0.16f;
            pulse.IsolationScore01 = Math.Clamp(pulse.IsolationScore01 + strain, 0.0f, 1.0f);
            pulse.MoraleMomentum = Math.Clamp(pulse.MoraleMomentum - (outputAmount * 0.14f), -1.0f, 1.0f);

            if (logistics != null && colonistIndex < logistics.ColonistCount)
            {
                ref var col = ref logistics.GetColonist(colonistIndex);
                col.Somatic.MoraleMomentum = Math.Clamp(col.Somatic.MoraleMomentum - (outputAmount * 0.14f), -1.0f, 1.0f);
                col.Somatic.CognitiveStress = Math.Clamp(col.Somatic.CognitiveStress + (outputAmount * 0.04f), 0.0f, 1.0f);
                pulse.MoraleMomentum = col.Somatic.MoraleMomentum;
                pulse.Morale01 = ComputeMorale01(in col.Somatic, in pulse);
            }
            else
            {
                pulse.Morale01 = Math.Clamp(0.65f + (pulse.MoraleMomentum * 0.35f) - (pulse.IsolationScore01 * 0.15f), 0.0f, 1.0f);
            }

            if (pulse.IsolationScore01 >= IsolationThresholdForCultureSeek || pulse.MoraleMomentum <= -0.20f)
            {
                bool newlyFlagged = pulse.CultureSeekingFlag == 0;
                pulse.CultureSeekingFlag = 1;

                if (logistics != null && colonistIndex < logistics.ColonistCount)
                {
                    ref var col = ref logistics.GetColonist(colonistIndex);
                    col.Somatic.SocialBonding = Math.Clamp(MathF.Max(col.Somatic.SocialBonding, 0.65f + pulse.IsolationScore01 * 0.30f), 0.0f, 1.0f);
                    logistics.SetSocialSeekBias(colonistIndex, MathF.Max(0.60f, 0.50f + pulse.IsolationScore01 * 0.65f));
                }

                if (newlyFlagged && _isolatedAlertSentDayFlag[colonistIndex] == 0 && chronicle != null)
                {
                    _isolatedAlertSentDayFlag[colonistIndex] = 1;
                    Span<char> msg = stackalloc char[64];
                    var w = new ChronicleTextWriter(msg);
                    w.Append("C#");
                    w.Append(colonistIndex);
                    w.Append(" overworked & isolated -> seeks tavern");
                    chronicle.RecordLiveColonyMilestone(
                        HistoricalEventType.MoraleShift,
                        colonistIndex,
                        -1,
                        w.Text,
                        microTick,
                        severity: 2,
                        ledger: ledger);
                }
            }
        }
    }

    /// <summary>
    /// Records a direct social interaction (e.g. tavern banter, Hero conversation, or peer greeting),
    /// recovering <c>MoraleMomentum</c> and relieving isolation strain.
    /// </summary>
    public void RecordSocialInteraction(
        int colonistIndex,
        int partnerIndex,
        ulong microTick,
        float trustDelta = 0.06f,
        ColonistLogisticsEngine? logistics = null)
    {
        if ((uint)colonistIndex >= (uint)_peerCount) return;
        uint dayIndex = GetDayIndex(microTick);
        AdvanceDayIfNeeded(dayIndex);
        ApplySocialExchangeRecovery(colonistIndex, trustDelta, microTick, dayIndex, logistics);
        if ((uint)partnerIndex < (uint)_peerCount && partnerIndex != colonistIndex)
        {
            int lo = colonistIndex < partnerIndex ? colonistIndex : partnerIndex;
            int hi = colonistIndex < partnerIndex ? partnerIndex : colonistIndex;
            int pairIdx = (lo * _peerCount) + hi;
            _pairTrust[pairIdx] = Math.Clamp(_pairTrust[pairIdx] + trustDelta, -1.0f, 1.0f);
        }
    }

    /// <summary>
    /// Advances peer observation proximity scans, productivity-vs-isolation morale coupling,
    /// and chronicle feeding at 60Hz with zero steady-state GC allocation.
    /// </summary>
    public void StepMicroTick(
        ulong microTick,
        ColonistLogisticsEngine logistics,
        ProceduralHistoricalChronicleGenerator? chronicle = null,
        HistoricalLedger? ledger = null,
        float interactionRadiusMeters = DefaultInteractionRadiusMeters)
    {
        ArgumentNullException.ThrowIfNull(logistics);

        uint dayIndex = GetDayIndex(microTick);
        AdvanceDayIfNeeded(dayIndex);

        int count = Math.Min(_peerCount, logistics.ColonistCount);

        // 1. Consume task output and tavern recovery deltas from ColonistLogisticsEngine (0B GC)
        for (int i = 0; i < count; i++)
        {
            ref var col = ref logistics.GetColonist(i);
            ref var pulse = ref _pulses[i];
            pulse.ActiveAction = (byte)col.ActiveAction;

            float taskDelta = logistics.ConsumeTaskOutputDelta(i);
            if (taskDelta > 0.0f)
            {
                RecordTaskOutput(i, taskDelta, microTick, logistics, chronicle, ledger);
            }

            float tavernDelta = logistics.ConsumeTavernSocialDelta(i);
            if (tavernDelta > 0.0f)
            {
                pulse.TaskOutputSinceLastSocial = MathF.Max(0.0f, pulse.TaskOutputSinceLastSocial - tavernDelta * 2.0f);
                pulse.IsolationScore01 = MathF.Max(0.0f, pulse.IsolationScore01 - tavernDelta * 0.45f);
                if (pulse.IsolationScore01 < 0.20f)
                {
                    pulse.CultureSeekingFlag = 0;
                    logistics.SetSocialSeekBias(i, 0.0f);
                }
            }

            pulse.MoraleMomentum = col.Somatic.MoraleMomentum;
            pulse.Morale01 = ComputeMorale01(in col.Somatic, in pulse);
        }

        // 2. Strided spatial proximity scan for daily peer note-exchange (0B GC)
        if (count >= 2)
        {
            float radiusSq = interactionRadiusMeters * interactionRadiusMeters;
            int batchSize = count <= 32 ? count : Math.Max(1, count / 8);

            for (int step = 0; step < batchSize; step++)
            {
                int i = _scanCursor;
                _scanCursor = (_scanCursor + 1) % count;

                if (_pulses[i].LastSocialTick != 0 && microTick < _pulses[i].LastSocialTick + 180UL) continue;

                Vector3 posI = logistics.GetColonist(i).Position;
                for (int j = i + 1; j < count; j++)
                {
                    if (_pulses[j].LastSocialTick != 0 && microTick < _pulses[j].LastSocialTick + 180UL) continue;
                    if (!CanExchangeNoteToday(i, j, microTick)) continue;
                    Vector3 posJ = logistics.GetColonist(j).Position;
                    float dx = posI.X - posJ.X;
                    float dy = posI.Y - posJ.Y;
                    float dz = posI.Z - posJ.Z;
                    if ((dx * dx) + (dy * dy) + (dz * dz) <= radiusSq)
                    {
                        if (TryExchangePeerNote(i, j, microTick, logistics, chronicle, ledger))
                        {
                            break; // One passive exchange per colonist per 3s pacing window
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Copies up to <paramref name="dest"/>.Length recent peer observation notes newest-first (0B GC).
    /// </summary>
    public int CopyRecentNotes(Span<PeerObservationNote> dest)
    {
        int n = Math.Min(_noteCount, dest.Length);
        int cap = _noteRing.Length;
        for (int k = 0; k < n; k++)
        {
            int idx = (_noteHead - 1 - k + cap) % cap;
            dest[k] = _noteRing[idx];
        }
        return n;
    }

    /// <summary>
    /// Copies per-colonist social pulse records into <paramref name="dest"/> (0B GC).
    /// </summary>
    public int CopySocialPulses(Span<ColonistSocialPulseState> dest)
    {
        int n = Math.Min(_peerCount, dest.Length);
        _pulses.AsSpan(0, n).CopyTo(dest);
        return n;
    }

    /// <summary>
    /// Looks up the most recent peer observation note involving <paramref name="peerId"/> (0B GC).
    /// </summary>
    public bool TryGetLatestNoteForPeer(int peerId, out PeerObservationNote note)
    {
        int cap = _noteRing.Length;
        for (int k = 0; k < _noteCount; k++)
        {
            int idx = (_noteHead - 1 - k + cap) % cap;
            ref readonly var candidate = ref _noteRing[idx];
            if (candidate.ObserverId == peerId || candidate.SubjectId == peerId)
            {
                note = candidate;
                return true;
            }
        }
        note = default;
        return false;
    }

    /// <summary>
    /// Counts how many colonists currently have <see cref="ColonistSocialPulseState.CultureSeekingFlag"/> raised (0B GC).
    /// </summary>
    public int CountCultureSeekingColonists()
    {
        int count = 0;
        for (int i = 0; i < _peerCount; i++)
        {
            if (_pulses[i].CultureSeekingFlag != 0) count++;
        }
        return count;
    }

    /// <summary>
    /// Deterministic proof-scenario seeding helper invoked by the simulation worker for <c>--capture-chronicle-proof</c>.
    /// Triggers peer note-exchanges, drives isolated high-output morale decay to <see cref="ColonistUtilityAction.SocializeAtTavern"/>,
    /// and logs a live broadsheet milestone into <paramref name="chronicle"/>.
    /// </summary>
    public void SeedChronicleProofScenario(
        ColonistLogisticsEngine logistics,
        ulong microTick,
        ProceduralHistoricalChronicleGenerator? chronicle = null,
        HistoricalLedger? ledger = null)
    {
        ArgumentNullException.ThrowIfNull(logistics);

        Vector3 plaza = logistics.TavernPos;
        if (logistics.ColonistCount >= 4)
        {
            logistics.GetColonist(0).Position = plaza;
            logistics.GetColonist(1).Position = plaza + new Vector3(1.2f, 0f, 0.5f);
            logistics.GetColonist(2).Position = plaza + new Vector3(-1.4f, 0f, 0.8f);
            logistics.GetColonist(3).Position = plaza + new Vector3(0.4f, 0f, -1.6f);

            RecordTaskOutput(0, 1.5f, microTick, logistics, chronicle, ledger);
            TryExchangePeerNote(0, 1, microTick, logistics, chronicle, ledger);
            TryExchangePeerNote(2, 3, microTick + 1, logistics, chronicle, ledger);
        }

        int maxIdx = Math.Min(6, logistics.ColonistCount - 1);
        for (int idx = 4; idx <= maxIdx; idx++)
        {
            logistics.GetColonist(idx).Position = logistics.WorkshopPos + new Vector3(idx * 4.5f, 0f, 0f);
            for (int w = 0; w < 6; w++)
            {
                RecordTaskOutput(idx, 1.1f, microTick + (ulong)(idx * 10 + w), logistics, chronicle, ledger);
            }
            var chosen = logistics.EvaluateOptimalAction(idx, out var target, out float score);
            ref var c = ref logistics.GetColonist(idx);
            c.ActiveAction = chosen;
            c.TargetPosition = target;
            c.ActiveUtilityScore = score;
        }

        if (logistics.ColonistCount >= 5)
        {
            TryExchangePeerNote(1, 4, microTick + 2, logistics, chronicle, ledger);
        }

        chronicle?.RecordLiveColonyMilestone(
            HistoricalEventType.ColonyBroadsheet,
            primaryId: 5,
            secondaryId: 6,
            headline: "Broadsheet #1: Workshop shifts strain isolated miners; tavern hearth lit",
            microTick: microTick + 3,
            severity: 1,
            ledger: ledger);
    }

    private void AdvanceDayIfNeeded(uint dayIndex)
    {
        if (dayIndex == _currentDayIndex) return;
        _currentDayIndex = dayIndex;
        for (int i = 0; i < _peerCount; i++)
        {
            _pulses[i].SocialInteractionsToday = 0;
            _isolatedAlertSentDayFlag[i] = 0;
        }
    }

    private void ApplySocialExchangeRecovery(
        int colonistIndex,
        float trustDelta,
        ulong microTick,
        uint dayIndex,
        ColonistLogisticsEngine? logistics)
    {
        ref var pulse = ref _pulses[colonistIndex];
        pulse.SocialInteractionsToday++;
        pulse.TotalSocialInteractions++;
        pulse.LastSocialTick = microTick;
        pulse.LastNoteDay = dayIndex;
        pulse.TaskOutputSinceLastSocial = 0.0f;
        pulse.IsolationScore01 = MathF.Max(0.0f, (pulse.IsolationScore01 * 0.35f) - 0.10f);
        pulse.TrustAverage = Math.Clamp((pulse.TrustAverage * 0.85f) + trustDelta, -1.0f, 1.0f);

        if (pulse.IsolationScore01 < 0.35f)
        {
            pulse.CultureSeekingFlag = 0;
            logistics?.SetSocialSeekBias(colonistIndex, 0.0f);
        }

        if (logistics != null && colonistIndex < logistics.ColonistCount)
        {
            ref var col = ref logistics.GetColonist(colonistIndex);
            col.Somatic.MoraleMomentum = Math.Clamp(col.Somatic.MoraleMomentum + 0.18f + MathF.Max(0.0f, trustDelta), -1.0f, 1.0f);
            col.Somatic.CognitiveStress = MathF.Max(0.0f, col.Somatic.CognitiveStress - 0.06f);
            pulse.MoraleMomentum = col.Somatic.MoraleMomentum;
            pulse.Morale01 = ComputeMorale01(in col.Somatic, in pulse);
        }
        else
        {
            pulse.MoraleMomentum = Math.Clamp(pulse.MoraleMomentum + 0.18f + MathF.Max(0.0f, trustDelta), -1.0f, 1.0f);
            pulse.Morale01 = Math.Clamp(0.65f + (pulse.MoraleMomentum * 0.35f) - (pulse.IsolationScore01 * 0.15f), 0.0f, 1.0f);
        }
    }

    private void PushNote(in PeerObservationNote note)
    {
        _noteRing[_noteHead] = note;
        _noteHead = (_noteHead + 1) % _noteRing.Length;
        if (_noteCount < _noteRing.Length) _noteCount++;
        _totalNotesExchanged++;
        _noteVersion++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeMorale01(in ColonistSomaticTensor somatic, in ColonistSocialPulseState pulse)
    {
        float raw = 0.58f
            + (0.30f * somatic.MoraleMomentum)
            - (0.22f * somatic.CognitiveStress)
            - (0.14f * pulse.IsolationScore01)
            + (0.12f * (1.0f - somatic.Fatigue));
        return Math.Clamp(raw, 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
