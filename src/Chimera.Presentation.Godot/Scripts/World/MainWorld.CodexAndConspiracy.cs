using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Director;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Society;
using Chimera.Core.Psychology;
using Chimera.Core.Possession;
using Chimera.Core.Presentation;
using Chimera.Narrative;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60Hz worker bridge for M2B (`REQ-ORB-12` .. `REQ-ORB-14`):
/// - REQ-ORB-12: Numbered <see cref="CreatureCodexEngine"/> (`absorbed` / `became` / `Redeem` at <c>CodexRedeemMin</c>).
/// - REQ-ORB-13: Escalating post-bond <see cref="ConspiracyDirectorEngine"/> (<c>ConspiracyDelaySec</c>, <c>HostileGoalInjection</c>).
/// - REQ-ORB-14: Deterministic <see cref="BiologicalImperativeTraceEngine"/> + <c>GoalToJustification</c> / <c>PostHocJustification</c> LLM boundary.
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/> and pre-allocated buffers (0-byte steady-state GC, zero BoxMesh/SphereMesh).
/// </summary>
public partial class MainWorld
{
    private const int MaxConspiracyCandidates = 64;
    private const int MaxCodexAliveTracking = 64;
    private const int MaxRecordedUtterances = 16;

    private enum CodexConspiracyRequestKind : byte
    {
        TogglePanel = 0,
        RecordDiscovery = 1,
        RecordKillAbsorbed = 2,
        RecordEmpathy = 3,
        RecordLifecycle = 4,
        RecordPossessionLockIn = 5,
        RedeemSingle = 6,
        RedeemAll = 7,
        InterrogateEntity = 8,
        TriggerTestFireBucketAction = 9
    }

    private readonly record struct CodexConspiracyRequest(
        CodexConspiracyRequestKind Kind,
        CreatureSpeciesId Species = CreatureSpeciesId.None,
        ushort CodexId = 0,
        ulong EntityId = 0,
        float Amount = 0.35f,
        bool Flag = false);

    [StructLayout(LayoutKind.Sequential)]
    public struct CodexAndConspiracySnapshot
    {
        public CreatureCodexSnapshot Codex;
        public ConspiracyDirectorSnapshot Conspiracy;
        public BiologicalImperativeTraceSnapshot Imperatives;
        public bool IsInitialized;
        public bool PanelVisible;
    }

    public sealed class CodexAndConspiracySnapshotFrame
    {
        public CodexAndConspiracySnapshot Data;
    }

    // Pure C# Core engines + 0B-GC worker scratch
    private readonly CreatureCodexEngine _creatureCodexEngine = new();
    private readonly ConspiracyDirectorEngine _conspiracyDirectorEngine = new();
    private readonly BiologicalImperativeTraceEngine _imperativeTraceEngine = new();
    private readonly ConcurrentQueue<CodexConspiracyRequest> _pendingCodexConspiracyRequests = new();
    private readonly ConspiracyNpcCandidate[] _conspiracyCandidatesScratch = new ConspiracyNpcCandidate[MaxConspiracyCandidates];
    private readonly bool[] _codexTrackedAgentWasAlive = new bool[MaxCodexAliveTracking];
    private readonly ulong[] _activeConspiracyTargetEntityIds = new ulong[MaxConspiracyCandidates];
    private readonly ConspiracyGoalKind[] _activeConspiracyGoals = new ConspiracyGoalKind[MaxConspiracyCandidates];
    private int _activeConspiracyCount;

    private CreatureCodexSettings _codexSettings = CreatureCodexSettings.Default;
    private ConspiracyDirectorSettings _conspiracySettings = ConspiracyDirectorSettings.Default;

    private readonly CodexAndConspiracySnapshotFrame[] _codexConspiracySnapshotBuffers =
    {
        new CodexAndConspiracySnapshotFrame(),
        new CodexAndConspiracySnapshotFrame()
    };
    private DoubleBufferedSnapshot<CodexAndConspiracySnapshotFrame>? _codexConspiracySnapshotBuffer;
    private int _codexConspiracyBufIdx;
    private bool _codexConspiracyInitialized;
    private bool _codexPanelDesiredVisible;
    private ulong _lastColonistTraceSampleTick;
    private PawnJobKind _lastSampledColonistJob = PawnJobKind.Idle;

    // Post-hoc LLM justification boundary (REQ-ORB-14: read-only utterances; never drives Core state)
    private PostHocJustificationHumanizer? _postHocHumanizer;
    private readonly ConcurrentQueue<RecordedUtterance> _completedUtterances = new();
    private readonly RecordedUtterance[] _recentUtterances = new RecordedUtterance[MaxRecordedUtterances];
    private int _recentUtteranceCount;
    private string _latestUtteranceDisplay = "No NPC interrogated yet.";

    // Godot Presentation UI & procedural 3D sigil (main thread only; zero BoxMesh/SphereMesh)
    private CanvasLayer? _codexConspiracyCanvas;
    private PanelContainer? _codexConspiracyPanel;
    private Label? _codexHeaderLabel;
    private Label? _codexSummaryLabel;
    private Label? _conspiracyStatusLabel;
    private Label? _imperativeTraceLabel;
    private Button? _codexRedeemButton;
    private Button? _codexInterrogateButton;
    private Button? _codexCloseButton;
    private MeshInstance3D? _conspiracySigilMesh;
    private StandardMaterial3D? _conspiracySigilMaterial;

    /// <summary>Latest lock-free snapshot of Codex, Conspiracy Director, and Biological Imperative Traces.</summary>
    public CodexAndConspiracySnapshot LatestCodexAndConspiracySnapshot =>
        _codexConspiracySnapshotBuffer != null ? _codexConspiracySnapshotBuffer.Current.Data : default;

    /// <summary>
    /// Startup hook: loads <c>CodexRedeemMin</c> &amp; <c>ConspiracyDelaySec</c> from <see cref="WorldConfig"/>,
    /// resets the Codex, Conspiracy Director, and Biological Imperative Trace engines, and initializes the snapshot buffer.
    /// </summary>
    public void InitCodexAndConspiracy()
    {
        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
        _codexSettings = CreatureCodexSettings.FromWorld(in _config);
        _conspiracySettings = ConspiracyDirectorSettings.FromWorld(in _config);

        _creatureCodexEngine.Reset();
        _conspiracyDirectorEngine.Reset(seed ^ 0x51A7C0DEUL);
        _imperativeTraceEngine.Reset();
        Array.Clear(_codexTrackedAgentWasAlive, 0, _codexTrackedAgentWasAlive.Length);
        _activeConspiracyCount = 0;

        if (_creatureAgents != null)
        {
            int limit = Math.Min(_creatureAgents.Length, _codexTrackedAgentWasAlive.Length);
            for (int i = 0; i < limit; i++)
            {
                _codexTrackedAgentWasAlive[i] = _creatureAgents[i].IsAlive;
                if (_creatureAgents[i].IsAlive && _creatureAgents[i].SpeciesId != 0)
                {
                    _creatureCodexEngine.RecordDiscovery((CreatureSpeciesId)_creatureAgents[i].SpeciesId, 0UL);
                }
            }
        }

        _codexConspiracySnapshotBuffer ??= new DoubleBufferedSnapshot<CodexAndConspiracySnapshotFrame>(_codexConspiracySnapshotBuffers[0]);
        PublishCodexAndConspiracySnapshot(0UL);
        _codexConspiracyInitialized = true;

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureCodexAndConspiracyVisuals();
        }
        else
        {
            Callable.From(EnsureCodexAndConspiracyVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60Hz simulation worker hook: updates Codex kills/discoveries, steps escalating post-bond Conspiracy Director
    /// (<c>HostileGoalInjection</c>), records deterministic <c>BiologicalImperativeTrace</c> records, and publishes
    /// the lock-free <see cref="DoubleBufferedSnapshot{T}"/>. Zero steady-state heap allocations.
    /// </summary>
    public void StepCodexAndConspiracy(ulong microTick)
    {
        if (!_codexConspiracyInitialized)
        {
            InitCodexAndConspiracy();
        }

        DrainCodexAndConspiracyRequests(microTick);
        SyncCodexFromLiveAgents(microTick);

        // Step Conspiracy Director (REQ-ORB-13)
        int candidateCount = PopulateConspiracyCandidates(_conspiracyCandidatesScratch);
        bool isBonded = _orbBondAndFilterEngine.IsOrbBonded;
        bool hostAlive = !_heroHealth.IsDead;

        if (_conspiracyDirectorEngine.StepMicroTick(
            microTick,
            isBonded,
            hostAlive,
            in _conspiracySettings,
            _conspiracyCandidatesScratch.AsSpan(0, candidateCount),
            out HostileGoalInjection injection))
        {
            RecordActiveConspiracyOnWorker(in injection);
            NarrativeDirectiveRecord directive = ConspiracyDirectorBridge.ToNarrativeDirective(in injection);
            _narrativeEventSink?.EnqueueDirective(in directive);
        }

        // Sample deterministic NPC Goal / Biological Imperative trace (REQ-ORB-14)
        SampleColonistBiologicalImperativeTrace(microTick);

        PublishCodexAndConspiracySnapshot(microTick);
    }

    /// <summary>
    /// Godot main-thread hook (_Process): updates the Numbered Creature Codex HUD, Redeem button state,
    /// Conspiracy Director telemetry, procedural 3D sigil, and post-hoc LLM utterance log.
    /// </summary>
    public void RenderCodexAndConspiracy()
    {
        if (_codexConspiracySnapshotBuffer == null) return;
        EnsureCodexAndConspiracyVisuals();
        DrainCompletedUtterances();

        CodexAndConspiracySnapshot snap = _codexConspiracySnapshotBuffer.Current.Data;
        if (!snap.IsInitialized) return;

        if (_codexConspiracyPanel != null)
        {
            _codexConspiracyPanel.Visible = snap.PanelVisible;
            if (snap.PanelVisible)
            {
                if (_codexSummaryLabel != null)
                {
                    _codexSummaryLabel.Text =
                        $"Discovered: {snap.Codex.DiscoveredCount}/{snap.Codex.CodexRedeemMin} (Registered: {snap.Codex.TotalRegisteredCount}) | " +
                        $"Absorbed: {snap.Codex.AbsorbedCount} | Became: {snap.Codex.BecameCount} | Redeemable: {snap.Codex.RedeemEligibleCount}";
                }

                if (_codexRedeemButton != null)
                {
                    _codexRedeemButton.Disabled = !snap.Codex.IsRedeemUnlocked || snap.Codex.RedeemEligibleCount <= 0;
                    _codexRedeemButton.Text = snap.Codex.IsRedeemUnlocked
                        ? $"Redeem ({snap.Codex.RedeemEligibleCount} ready)"
                        : $"Redeem (Locked: {snap.Codex.DiscoveredCount}/{snap.Codex.CodexRedeemMin})";
                }

                if (_conspiracyStatusLabel != null)
                {
                    if (!snap.Conspiracy.IsOrbBonded)
                    {
                        _conspiracyStatusLabel.Text = "Conspiracy Director: Dormant (awaiting Orb Bond)";
                    }
                    else if (!snap.Conspiracy.IsConspiracyActive)
                    {
                        float remaining = MathF.Max(0.0f, snap.Conspiracy.ConspiracyDelaySec - snap.Conspiracy.SecondsSinceBond);
                        _conspiracyStatusLabel.Text = $"Conspiracy Director: Arming in {remaining:F0}s (post-bond)";
                    }
                    else
                    {
                        _conspiracyStatusLabel.Text =
                            $"Conspiracy Director: ACTIVE (x{snap.Conspiracy.CompoundingEscalation:F2}) | " +
                            $"Injections: {snap.Conspiracy.TotalInjectionsCount} | Last: {snap.Conspiracy.LastGoalKind}";
                    }
                }

                if (_imperativeTraceLabel != null)
                {
                    BiologicalImperativeTrace t = snap.Imperatives.LatestTrace;
                    _imperativeTraceLabel.Text =
                        $"Imperative Trace #{t.TraceId}: {t.ActionKind} -> {t.Imperative} (Addiction={t.IsAddictionDriven})\n" +
                        $"Utterance (post-hoc): {_latestUtteranceDisplay}";
                }
            }
        }

        UpdateConspiracySigilVisual(in snap);
    }

    public bool TryHandleCodexAndConspiracyCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/codex":
            {
                string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "toggle";
                if (sub == "redeem")
                {
                    _pendingCodexConspiracyRequests.Enqueue(new CodexConspiracyRequest(CodexConspiracyRequestKind.RedeemAll));
                    _commandChat?.AddLogMessage("[color=#ce93d8]📖 CreatureCodex:[/color] Requested Redeem for all eligible 'became' species.");
                }
                else if (sub == "pat" || sub == "feed" || sub == "empathy")
                {
                    CreatureSpeciesId sp = parts.Length >= 3 && Enum.TryParse(parts[2], true, out CreatureSpeciesId parsed)
                        ? parsed
                        : CreatureSpeciesId.CavernQuadruped;
                    _pendingCodexConspiracyRequests.Enqueue(new CodexConspiracyRequest(CodexConspiracyRequestKind.RecordEmpathy, Species: sp, Amount: 0.5f));
                    _commandChat?.AddLogMessage($"[color=#a5d6a7]💚 CreatureCodex:[/color] Empathy interaction recorded for {sp}.");
                }
                else
                {
                    _pendingCodexConspiracyRequests.Enqueue(new CodexConspiracyRequest(CodexConspiracyRequestKind.TogglePanel));
                }
                return true;
            }
            case "/interrogate":
            {
                ulong colonistId = (_creatureAgents != null && _creatureAgents.Length > TalkingColonistSlot)
                    ? _creatureAgents[TalkingColonistSlot].EntityId
                    : 201UL;
                _pendingCodexConspiracyRequests.Enqueue(new CodexConspiracyRequest(CodexConspiracyRequestKind.InterrogateEntity, EntityId: colonistId));
                return true;
            }
            default:
                return false;
        }
    }

    private void DrainCodexAndConspiracyRequests(ulong microTick)
    {
        while (_pendingCodexConspiracyRequests.TryDequeue(out CodexConspiracyRequest req))
        {
            switch (req.Kind)
            {
                case CodexConspiracyRequestKind.TogglePanel:
                    _codexPanelDesiredVisible = !_codexPanelDesiredVisible;
                    break;
                case CodexConspiracyRequestKind.RecordDiscovery:
                    _creatureCodexEngine.RecordDiscovery(req.Species, microTick);
                    break;
                case CodexConspiracyRequestKind.RecordKillAbsorbed:
                    _creatureCodexEngine.RecordKillAbsorbed(req.Species, microTick);
                    break;
                case CodexConspiracyRequestKind.RecordEmpathy:
                    _creatureCodexEngine.RecordEmpathyInteraction(req.Species, req.Amount, in _codexSettings, microTick);
                    break;
                case CodexConspiracyRequestKind.RecordLifecycle:
                    _creatureCodexEngine.RecordLifecycleOrOffspring(req.Species, 1.0f, req.Flag, in _codexSettings, microTick);
                    break;
                case CodexConspiracyRequestKind.RecordPossessionLockIn:
                    _creatureCodexEngine.RecordPossessionLockIn(req.Species, microTick);
                    break;
                case CodexConspiracyRequestKind.RedeemSingle:
                    _creatureCodexEngine.TryRedeemBecame(req.CodexId, in _codexSettings, microTick);
                    break;
                case CodexConspiracyRequestKind.RedeemAll:
                    _creatureCodexEngine.TryRedeemAllEligible(in _codexSettings, microTick);
                    break;
                case CodexConspiracyRequestKind.TriggerTestFireBucketAction:
                    _imperativeTraceEngine.RecordActionTrace(
                        req.EntityId,
                        microTick,
                        NpcActionKind.TakeBucketDuringFire,
                        in _colonistBrainState,
                        in _colonistAlchemicalState,
                        _colonistJobDriver?.CurrentJob ?? PawnJobKind.HaulToStockpile,
                        ConspiracyGoalKind.None,
                        fireHazardActive: true);
                    break;
                case CodexConspiracyRequestKind.InterrogateEntity:
                    DispatchPostHocInterrogationOnWorker(req.EntityId, microTick);
                    break;
            }
        }
    }

    private void SyncCodexFromLiveAgents(ulong microTick)
    {
        if (_creatureAgents == null) return;
        int limit = Math.Min(_creatureAgents.Length, _codexTrackedAgentWasAlive.Length);

        for (int i = 0; i < limit; i++)
        {
            ref readonly CreatureAgent agent = ref _creatureAgents[i];
            bool wasAlive = _codexTrackedAgentWasAlive[i];
            bool isAlive = agent.IsAlive;

            if (isAlive && !wasAlive && agent.SpeciesId != 0)
            {
                _creatureCodexEngine.RecordDiscovery((CreatureSpeciesId)agent.SpeciesId, microTick);
            }
            else if (!isAlive && wasAlive && agent.SpeciesId != 0)
            {
                _creatureCodexEngine.RecordKillAbsorbed((CreatureSpeciesId)agent.SpeciesId, microTick);
            }

            _codexTrackedAgentWasAlive[i] = isAlive;
        }
    }

    private int PopulateConspiracyCandidates(ConspiracyNpcCandidate[] buffer)
    {
        int count = 0;
        var roster = _companionRoster;
        if (roster != null)
        {
            for (int i = 0; i < roster.Count && count < buffer.Length; i++)
            {
                ref readonly PawnHealthSet health = ref roster.GetHealth(i);
                ref readonly var profile = ref roster.GetProfile(i);
                buffer[count++] = new ConspiracyNpcCandidate(
                    slotIndex: i,
                    entityId: FirstBuilderEntityId + (ulong)i,
                    species: CreatureSpeciesId.Dwarf,
                    isAlive: !health.IsDead,
                    isRaiderOrGoblin: false,
                    isSettlementOrCastleNpc: true,
                    opinionOfHero: roster.GetOpinion(i),
                    paranoia01: profile.Neuroticism);
            }
        }

        if (_creatureAgents != null)
        {
            for (int ci = 0; ci < _creatureAgents.Length && count < buffer.Length; ci++)
            {
                ref readonly CreatureAgent agent = ref _creatureAgents[ci];
                if (!agent.IsAlive) continue;

                CreatureSpeciesId sp = (CreatureSpeciesId)agent.SpeciesId;
                bool isGoblin = sp == CreatureSpeciesId.Goblin;
                bool isHumanoid = sp is CreatureSpeciesId.Dwarf or CreatureSpeciesId.Human or CreatureSpeciesId.HighElf or CreatureSpeciesId.Goblin || agent.IsPawn;
                if (!isHumanoid) continue;

                buffer[count++] = new ConspiracyNpcCandidate(
                    slotIndex: PledgedCompanionRoster.MaxCompanions + ci,
                    entityId: agent.EntityId,
                    species: sp,
                    isAlive: true,
                    isRaiderOrGoblin: isGoblin,
                    isSettlementOrCastleNpc: !isGoblin,
                    opinionOfHero: ci == TalkingColonistSlot ? _colonistOpinionOfHero : 0.0f,
                    paranoia01: agent.Fear);
            }
        }

        return count;
    }

    private void RecordActiveConspiracyOnWorker(in HostileGoalInjection injection)
    {
        for (int i = 0; i < _activeConspiracyCount; i++)
        {
            if (_activeConspiracyTargetEntityIds[i] == injection.TargetEntityId)
            {
                _activeConspiracyGoals[i] = injection.GoalKind;
                return;
            }
        }
        if (_activeConspiracyCount < _activeConspiracyTargetEntityIds.Length)
        {
            _activeConspiracyTargetEntityIds[_activeConspiracyCount] = injection.TargetEntityId;
            _activeConspiracyGoals[_activeConspiracyCount] = injection.GoalKind;
            _activeConspiracyCount++;
        }
    }

    private ConspiracyGoalKind LookupActiveConspiracyGoal(ulong entityId)
    {
        for (int i = 0; i < _activeConspiracyCount; i++)
        {
            if (_activeConspiracyTargetEntityIds[i] == entityId)
                return _activeConspiracyGoals[i];
        }
        return ConspiracyGoalKind.None;
    }

    private void SampleColonistBiologicalImperativeTrace(ulong microTick)
    {
        if (_creatureAgents == null || _creatureAgents.Length <= TalkingColonistSlot) return;
        ref readonly CreatureAgent colonist = ref _creatureAgents[TalkingColonistSlot];
        if (!colonist.IsAlive) return;

        PawnJobKind currentJob = _colonistJobDriver?.CurrentJob ?? PawnJobKind.Idle;
        bool jobChanged = currentJob != _lastSampledColonistJob;
        if (!jobChanged && (microTick - _lastColonistTraceSampleTick) < 180UL) return;

        _lastColonistTraceSampleTick = microTick;
        _lastSampledColonistJob = currentJob;

        ConspiracyGoalKind conspiracyGoal = LookupActiveConspiracyGoal(colonist.EntityId);
        NpcActionKind actionKind = BiologicalImperativeTraceEngine.MapJobToActionKind(
            currentJob,
            fireHazardActive: false,
            in _colonistAlchemicalState,
            conspiracyGoal);

        _imperativeTraceEngine.RecordActionTrace(
            colonist.EntityId,
            microTick,
            actionKind,
            in _colonistBrainState,
            in _colonistAlchemicalState,
            currentJob,
            conspiracyGoal,
            fireHazardActive: false);
    }

    private void DispatchPostHocInterrogationOnWorker(ulong entityId, ulong microTick)
    {
        if (!_imperativeTraceEngine.TryGetLatestTraceForEntity(entityId, out GoalToJustificationRequest req))
        {
            _imperativeTraceEngine.RecordActionTrace(
                entityId,
                microTick,
                NpcActionKind.ObserveOrPatrol,
                in _colonistBrainState,
                in _colonistAlchemicalState,
                _colonistJobDriver?.CurrentJob ?? PawnJobKind.Idle,
                LookupActiveConspiracyGoal(entityId));
            if (!_imperativeTraceEngine.TryGetLatestTraceForEntity(entityId, out req)) return;
        }

        _imperativeTraceEngine.MarkPostHocUtteranceRecorded(req.TraceId);
        _postHocHumanizer ??= new PostHocJustificationHumanizer(new OllamaClient(), TimeSpan.FromSeconds(3.0));
        PostHocJustificationHumanizer humanizer = _postHocHumanizer;
        string speaker = ColonistName;

        // Async LLM / fallback rationalization; ONLY the read-only utterance string returns to UI log.
        _ = Task.Run(async () =>
        {
            RecordedUtterance utterance = await humanizer.GeneratePostHocJustificationAsync(req, speaker).ConfigureAwait(false);
            _completedUtterances.Enqueue(utterance);
        });
    }

    private void PublishCodexAndConspiracySnapshot(ulong microTick)
    {
        _codexConspiracyBufIdx ^= 1;
        CodexAndConspiracySnapshotFrame frame = _codexConspiracySnapshotBuffers[_codexConspiracyBufIdx];
        _creatureCodexEngine.CopySnapshotTo(ref frame.Data.Codex, in _codexSettings, microTick);
        _conspiracyDirectorEngine.CopySnapshotTo(ref frame.Data.Conspiracy, in _conspiracySettings, microTick);
        _imperativeTraceEngine.CopySnapshotTo(ref frame.Data.Imperatives, microTick);
        frame.Data.PanelVisible = _codexPanelDesiredVisible;
        frame.Data.IsInitialized = true;
        _codexConspiracySnapshotBuffer!.Publish(frame);
    }

    private void DrainCompletedUtterances()
    {
        while (_completedUtterances.TryDequeue(out RecordedUtterance utterance))
        {
            if (_recentUtteranceCount < MaxRecordedUtterances)
            {
                _recentUtterances[_recentUtteranceCount++] = utterance;
            }
            else
            {
                Array.Copy(_recentUtterances, 1, _recentUtterances, 0, MaxRecordedUtterances - 1);
                _recentUtterances[MaxRecordedUtterances - 1] = utterance;
            }

            _latestUtteranceDisplay = $"[{utterance.SpeakerName}]: \"{utterance.UtteranceText}\"";
            _commandChat?.AddLogMessage(
                $"[color=#ffe082]🗣️ {ChatMarkup.EscapeBbcode(utterance.SpeakerName)}:[/color] \"{ChatMarkup.EscapeBbcode(utterance.UtteranceText)}\" " +
                $"[color=#90a4ae](Goal={utterance.UnderlyingImperative})[/color]");
        }
    }

    private void EnsureCodexAndConspiracyVisuals()
    {
        if (_codexConspiracyCanvas == null)
        {
            _codexConspiracyCanvas = new CanvasLayer
            {
                Name = "CodexAndConspiracyCanvas",
                Layer = 26
            };

            _codexConspiracyPanel = new PanelContainer
            {
                Name = "CreatureCodexPanel",
                Visible = false,
                AnchorLeft = 0.02f,
                AnchorTop = 0.14f,
                OffsetRight = 520f,
                OffsetBottom = 360f
            };

            var vbox = new VBoxContainer { Name = "CodexLayout" };
            vbox.AddThemeConstantOverride("separation", 8);

            _codexHeaderLabel = new Label { Text = "Numbered Creature Codex & Narrative Trace" };
            vbox.AddChild(_codexHeaderLabel);

            _codexSummaryLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            vbox.AddChild(_codexSummaryLabel);

            _conspiracyStatusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            vbox.AddChild(_conspiracyStatusLabel);

            _imperativeTraceLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            vbox.AddChild(_imperativeTraceLabel);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);

            _codexRedeemButton = new Button { Text = "Redeem" };
            _codexRedeemButton.Pressed += () =>
                _pendingCodexConspiracyRequests.Enqueue(new CodexConspiracyRequest(CodexConspiracyRequestKind.RedeemAll));
            row.AddChild(_codexRedeemButton);

            _codexInterrogateButton = new Button { Text = "Interrogate NPC" };
            _codexInterrogateButton.Pressed += () =>
            {
                ulong id = (_creatureAgents != null && _creatureAgents.Length > TalkingColonistSlot)
                    ? _creatureAgents[TalkingColonistSlot].EntityId
                    : 201UL;
                _pendingCodexConspiracyRequests.Enqueue(new CodexConspiracyRequest(CodexConspiracyRequestKind.InterrogateEntity, EntityId: id));
            };
            row.AddChild(_codexInterrogateButton);

            _codexCloseButton = new Button { Text = "Close" };
            _codexCloseButton.Pressed += () =>
                _pendingCodexConspiracyRequests.Enqueue(new CodexConspiracyRequest(CodexConspiracyRequestKind.TogglePanel));
            row.AddChild(_codexCloseButton);

            vbox.AddChild(row);
            _codexConspiracyPanel.AddChild(vbox);
            _codexConspiracyCanvas.AddChild(_codexConspiracyPanel);
            AddChild(_codexConspiracyCanvas);
        }

        if (_conspiracySigilMesh == null)
        {
            _conspiracySigilMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.92f, 0.24f, 0.48f),
                EmissionEnabled = true,
                Emission = new Color(0.92f, 0.24f, 0.48f),
                EmissionEnergyMultiplier = 2.0f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _conspiracySigilMesh = new MeshInstance3D
            {
                Name = "ConspiracyDirectorSigilMesh",
                Mesh = BuildProceduralDiamondSigilMesh(0.18f, 0.34f),
                MaterialOverride = _conspiracySigilMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            AddChild(_conspiracySigilMesh);
        }
    }

    private void UpdateConspiracySigilVisual(in CodexAndConspiracySnapshot snap)
    {
        if (_conspiracySigilMesh == null) return;
        bool active = snap.Conspiracy.IsConspiracyActive && snap.Conspiracy.TotalInjectionsCount > 0;
        _conspiracySigilMesh.Visible = active;
        if (!active) return;

        SVector3 anchor = SVector3.Zero;
        if (_creatureAgents != null && _creatureAgents.Length > TalkingColonistSlot && _creatureAgents[TalkingColonistSlot].IsAlive)
        {
            anchor = _creatureAgents[TalkingColonistSlot].Position;
        }
        else
        {
            lock (_heroInputLock) anchor = _heroKinematicBody.Position;
        }

        float bob = 0.08f * MathF.Sin((snap.Codex.MicroTick % 90UL) * (MathF.Tau / 90.0f));
        _conspiracySigilMesh.Position = new Vector3(anchor.X, anchor.Y + 2.35f + bob, anchor.Z);
        _conspiracySigilMesh.Rotation = new Vector3(0.0f, (snap.Codex.MicroTick % 180UL) * (MathF.Tau / 180.0f), 0.0f);
    }

    /// <summary>Builds a procedural octahedral sigil mesh with Godot CW front-face winding (zero BoxMesh/SphereMesh).</summary>
    private static ArrayMesh BuildProceduralDiamondSigilMesh(float radius, float halfHeight)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Vector3 top = new(0.0f, halfHeight, 0.0f);
        Vector3 bottom = new(0.0f, -halfHeight, 0.0f);
        Vector3 px = new(radius, 0.0f, 0.0f);
        Vector3 pz = new(0.0f, 0.0f, radius);
        Vector3 nx = new(-radius, 0.0f, 0.0f);
        Vector3 nz = new(0.0f, 0.0f, -radius);

        EmitOctaTriCw(st, top, px, pz);
        EmitOctaTriCw(st, top, pz, nx);
        EmitOctaTriCw(st, top, nx, nz);
        EmitOctaTriCw(st, top, nz, px);

        EmitOctaTriCw(st, bottom, pz, px);
        EmitOctaTriCw(st, bottom, nx, pz);
        EmitOctaTriCw(st, bottom, nz, nx);
        EmitOctaTriCw(st, bottom, px, nz);

        return st.Commit();
    }

    private static void EmitOctaTriCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 cross = (b - a).Cross(c - a);
        Vector3 centroid = (a + b + c) / 3.0f;
        if (cross.Dot(centroid) > 0.0f)
        {
            (b, c) = (c, b);
            cross = -cross;
        }
        Vector3 n = (-cross).Normalized();
        st.SetNormal(n); st.AddVertex(a);
        st.SetNormal(n); st.AddVertex(b);
        st.SetNormal(n); st.AddVertex(c);
    }
}
