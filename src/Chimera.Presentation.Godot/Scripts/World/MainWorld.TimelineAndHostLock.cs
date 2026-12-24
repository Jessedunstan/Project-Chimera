using System;
using System.Collections.Concurrent;
using System.Threading;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Society;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Possession;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation worker bridge for:
/// - REQ-ORB-08: <c>LeapRadiusM</c> origin reset, <c>HardLeashM</c> (60 m) disconnect, <c>EmptyRadiusFastForward</c> (2.5D Commander Mode 1 h..2,000 y), <c>HostlessTimeout</c> &amp; <c>SkyTimelinePull</c>.
/// - REQ-ORB-09: <c>HostLockSec</c> (40 min), <c>StayAsHost</c> popup / auto-eject, <c>PrimaryHostLock</c> confirmation, &amp; <c>ResurrectionRip</c> (<c>RipBackToReincarnation</c>).
/// - REQ-ORB-10: <c>FirstSoulLore</c> per-entity orbs, <c>SoulTrail</c> / <c>RedToBlueTrail</c> (Red past -> Pinky-Purple host -> Blue future), &amp; <c>KillAbsorbOrb</c> (<c>NewerIncarnation</c>).
/// - REQ-ORB-11: <c>TimelineRespawn</c> modes (Baby slideshow, Existing Character 3rd-person thought + Spacebar blackout/collapse + <c>RememberEverything</c>, &amp; <c>ForgetEverything</c> random 18-year-old).
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/> and <see cref="MultiMeshInstance3D"/> with procedural <c>ArrayMesh</c> (zero BoxMesh/SphereMesh mockups, 0-byte steady-state GC).
/// </summary>
public partial class MainWorld
{
    private const ulong HeroEntityId = 1UL;
    private const int MaxTimelineEntitiesScratch = TimelineAndHostLockSnapshotFrame.MaxTrackedOrbs;

    private enum TimelineRequestKind : byte
    {
        StayAsHost = 0,
        ConfirmPrimaryHostLock = 1,
        DeclineHostLock = 2,
        SelectRespawnBaby = 3,
        SelectRespawnExistingCharacter = 4,
        SelectRespawnForgetEverything = 5,
        SpacebarAwaken = 6,
        EnterSkyTimeline = 7,
        KillAbsorbOrb = 8
    }

    private readonly record struct TimelineRequest(
        TimelineRequestKind Kind,
        ulong EntityId = 0,
        ushort SpeciesId = 0,
        SVector3 Position = default);

    // Pure C# Core engine + pre-allocated 0B-GC buffers (simulation worker owned)
    private readonly TimelineAndHostLockEngine _timelineAndHostLockEngine = new();
    private readonly TrackedOrbEntityInput[] _timelineEntityScratch = new TrackedOrbEntityInput[MaxTimelineEntitiesScratch];
    private readonly ulong[] _timelinePrevAliveIds = new ulong[MaxTimelineEntitiesScratch];
    private readonly bool[] _timelinePrevAliveFlags = new bool[MaxTimelineEntitiesScratch];
    private int _timelinePrevAliveCount;
    private readonly TimelineAndHostLockSnapshotFrame[] _timelineSnapshotBuffers =
    {
        new TimelineAndHostLockSnapshotFrame(),
        new TimelineAndHostLockSnapshotFrame()
    };
    private DoubleBufferedSnapshot<TimelineAndHostLockSnapshotFrame>? _timelineSnapshotBuffer;
    private int _timelineSnapshotBufIdx;
    private readonly ConcurrentQueue<TimelineRequest> _pendingTimelineRequests = new();
    private bool _timelineAndHostLockInitialized;
    private bool _prevSpacebarDownForTimeline;

    // Main-thread procedural 3D visuals (zero BoxMesh/SphereMesh)
    private MultiMeshInstance3D? _entitySoulOrbsInstance;
    private MultiMesh? _entitySoulOrbsMultiMesh;
    private MultiMeshInstance3D? _soulTrailInstance;
    private MultiMesh? _soulTrailMultiMesh;

    // Main-thread UI overlays
    private CanvasLayer? _timelineHostLockCanvas;
    private PanelContainer? _commanderFastFwdBanner;
    private Label? _commanderFastFwdLabel;
    private PanelContainer? _hostLockPopupPanel;
    private Label? _hostLockPopupLabel;
    private Button? _hostLockStayBtn;
    private Button? _hostLockEjectBtn;
    private PanelContainer? _skyTimelinePanel;
    private Label? _skyTimelineInfoLabel;
    private PanelContainer? _existingCharThoughtPanel;
    private Label? _existingCharThoughtLabel;
    private ColorRect? _timelineBlackoutRect;
    private PanelContainer? _timelineAwakeningBanner;
    private Label? _timelineAwakeningLabel;
    private float _awakeningBannerRemainingSec;
    private bool _commanderModeDrivenByEmptyRadius;
    private bool _thirdPersonDrivenByExistingChar;
    private bool _prevRememberEverythingAwakened;
    private bool _prevForgetEverythingTriggered;
    private int _prevResurrectionRipCount;

    /// <summary>Latest lock-free snapshot of REQ-ORB-08..11 timeline, host-lock, and soul-trail state.</summary>
    public TimelineAndHostLockSnapshot LatestTimelineAndHostLockSnapshot =>
        _timelineSnapshotBuffer != null ? _timelineSnapshotBuffer.Current.Data : default;

    /// <summary>
    /// Startup hook: loads slider-backed settings for REQ-ORB-08..11, initializes
    /// <see cref="TimelineAndHostLockEngine"/>, publishes the initial snapshot, and ensures procedural meshes/UI.
    /// </summary>
    public void InitTimelineAndHostLock()
    {
        TimelineAndHostLockSettings settings = _commandLineSliderBank != null
            ? TimelineAndHostLockSettings.FromBank(_commandLineSliderBank)
            : TimelineAndHostLockSettings.Default;

        _timelineAndHostLockEngine.UpdateSettings(in settings);

        SVector3 startPos;
        lock (_heroInputLock)
        {
            startPos = _heroKinematicBody.Position;
        }

        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
        _timelineAndHostLockEngine.Reset(seed, startPos);
        _timelineAndHostLockEngine.RegisterReincarnationBody(
            HeroEntityId,
            -1,
            (ushort)CreatureSpeciesId.Dwarf,
            startPos,
            wasDead: false);

        _timelineSnapshotBuffer ??= new DoubleBufferedSnapshot<TimelineAndHostLockSnapshotFrame>(_timelineSnapshotBuffers[0]);
        _timelineAndHostLockEngine.CopySnapshotTo(_timelineSnapshotBuffers[0], 0UL);
        _timelineSnapshotBuffer.Publish(_timelineSnapshotBuffers[0]);
        _timelinePrevAliveCount = 0;
        _timelineAndHostLockInitialized = true;

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureTimelineAndHostLockVisuals();
        }
        else
        {
            Callable.From(EnsureTimelineAndHostLockVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook: drains player requests, updates First-Soul orbs and Red-to-Blue trails,
    /// steps empty-radius 2.5D fast-forward, 40-min host lock-in, resurrection rip, and Timeline Respawn modes.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void StepTimelineAndHostLock(ulong microTick)
    {
        if (!_timelineAndHostLockInitialized)
        {
            InitTimelineAndHostLock();
        }

        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        int entityCount = PopulateTimelineEntityInputs(_timelineEntityScratch, heroPos);
        ReadOnlySpan<TrackedOrbEntityInput> entitySpan = _timelineEntityScratch.AsSpan(0, entityCount);

        DetectKillAbsorptions(microTick, heroPos, entitySpan);
        DrainTimelineRequests(microTick, entitySpan);

        bool hasCompanionHost = _fate.State == HeroFateState.Possessing && _fate.HostIndex >= 0;
        bool hasCreatureHost = _possession.IsActive;
        bool hasActiveHost = hasCompanionHost || hasCreatureHost;

        ulong activeHostEntityId = HeroEntityId;
        int activeHostSlot = -1;
        ushort activeHostSpecies = (ushort)CreatureSpeciesId.Dwarf;
        SVector3 activeHostPos = heroPos;

        if (hasCompanionHost && _companionRoster != null && _fate.HostIndex < _companionRoster.Count)
        {
            activeHostSlot = _fate.HostIndex;
            activeHostEntityId = FirstBuilderEntityId + (ulong)_fate.HostIndex;
            activeHostSpecies = (ushort)CreatureSpeciesId.Dwarf;
            activeHostPos = _companionRoster.GetPosition(_fate.HostIndex);
        }
        else if (hasCreatureHost)
        {
            activeHostSlot = PledgedCompanionRoster.MaxCompanions + _possession.State.AgentIndex;
            activeHostEntityId = _possession.State.EntityId;
            activeHostSpecies = (ushort)_possession.State.Species;
            activeHostPos = heroPos;
        }
        else if (!_heroHealth.IsDead)
        {
            hasActiveHost = true;
            activeHostEntityId = HeroEntityId;
            activeHostSlot = -1;
            activeHostSpecies = (ushort)CreatureSpeciesId.Dwarf;
            activeHostPos = heroPos;
        }

        OrbRescueSnapshot rescueSnap = LatestOrbRescueSnapshot;
        SVector3 orbPos = rescueSnap.MicroTick > 0 ? rescueSnap.OrbPosition : heroPos + new SVector3(1.1f, 1.65f, 0.0f);
        bool isHostlessSeeking = !hasActiveHost &&
            (_fate.State == HeroFateState.Spirit ||
             rescueSnap.Phase is OrbRescuePhase.OrbPossessOnDeath or OrbRescuePhase.AwaitingTimelineFastForward);

        bool spacebarTriggered = _timelineAndHostLockEngine.Mode == TimelineControlMode.ExistingCharThirdPersonPreview &&
            _prevSpacebarDownForTimeline;
        _prevSpacebarDownForTimeline = false;

        var tickInput = new TimelineAndHostLockTickInput
        {
            OrbPosition = orbPos,
            ActiveHostPosition = activeHostPos,
            ActiveHostEntityId = activeHostEntityId,
            ActiveHostSlot = activeHostSlot,
            ActiveHostSpeciesId = activeHostSpecies,
            HasActiveHost = hasActiveHost,
            IsHostlessSeeking = isHostlessSeeking,
            IsTrueDead = _fate.State == HeroFateState.TrueDeath,
            SpacebarPressed = spacebarTriggered
        };

        _timelineAndHostLockEngine.StepMicroTick(microTick, in tickInput, entitySpan);

        // Apply 40-min host auto-eject back to spirit / seeking state (REQ-ORB-09)
        if (_timelineAndHostLockEngine.TryConsumeAutoEject(out _, out _))
        {
            if (_fate.State == HeroFateState.Possessing && !_fate.HostAttached)
            {
                _pendingFateLeaveHost = true;
            }
        }

        // Apply Resurrection Rip (REQ-ORB-09): immediately rip player back into the revived reincarnation
        if (_timelineAndHostLockEngine.TryConsumeResurrectionRip(out ulong ripEntityId, out int ripSlot, out SVector3 ripPos))
        {
            ApplyResurrectionRipOnWorker(ripEntityId, ripSlot, ripPos);
        }

        // Apply Timeline Respawn Baby slideshow trigger (REQ-ORB-11)
        if (_timelineAndHostLockEngine.Mode == TimelineControlMode.AwaitingBirthSlideshow &&
            _timelineAndHostLockEngine.ActiveRespawnMode == TimelineRespawnMode.Baby &&
            !_birthAgeUpEngine.IsFreshBirthIntroActive)
        {
            ulong seed = (_config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL) ^ microTick;
            _birthAgeUpEngine.StartFreshBirthIntro(seed, in _birthAgeUpSettings, isFirstPlaythrough: true);
        }

        // Publish lock-free DoubleBufferedSnapshot (0-byte steady-state GC)
        _timelineSnapshotBufIdx ^= 1;
        TimelineAndHostLockSnapshotFrame frame = _timelineSnapshotBuffers[_timelineSnapshotBufIdx];
        _timelineAndHostLockEngine.CopySnapshotTo(frame, microTick);
        _timelineSnapshotBuffer!.Publish(frame);
    }

    /// <summary>
    /// Godot main-thread presentation hook: renders per-entity First-Soul orbs and Red-to-Blue trails,
    /// switches camera to 2.5D isometric Commander Mode on empty-radius fast-forward, and updates host-lock &amp;
    /// Sky Timeline Respawn UI overlays. Zero steady-state heap allocations.
    /// </summary>
    public void RenderTimelineAndHostLock()
    {
        if (_timelineSnapshotBuffer == null) return;
        EnsureTimelineAndHostLockVisuals();

        TimelineAndHostLockSnapshotFrame frame = _timelineSnapshotBuffer.Current;
        ref readonly TimelineAndHostLockSnapshot snap = ref frame.Data;

        // Capture Spacebar edge on main thread for Existing Character collapse awakening (REQ-ORB-11)
        if (snap.ExistingCharThirdPersonActive && Input.IsKeyPressed(Key.Space))
        {
            _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.SpacebarAwaken));
        }

        RenderEntityOrbsAndSoulTrails(frame, in snap);
        UpdateEmptyRadiusCommanderCamera(in snap);
        UpdateTimelineAndHostLockUi(in snap);
    }

    /// <summary>Public notification hook when combat resolves a kill so First-Soul orb absorption logs immediately.</summary>
    public void NotifyKillAbsorbOrb(ulong victimEntityId, ushort victimSpeciesId, SVector3 killPosition)
    {
        _pendingTimelineRequests.Enqueue(new TimelineRequest(
            TimelineRequestKind.KillAbsorbOrb,
            EntityId: victimEntityId,
            SpeciesId: victimSpeciesId,
            Position: killPosition));
    }

    /// <summary>Optional Command Chat bridge for testing/operating REQ-ORB-08..11 from Command Chat.</summary>
    internal bool TryHandleTimelineAndHostLockCommand(string verb, string[] parts)
    {
        if (verb != "/timeline" && verb != "/hostlock") return false;

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "stay":
                _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.StayAsHost));
                _commandChat?.AddLogMessage("[color=#80deea]🔮 HostLock:[/color] Requested Stay-as-host lock-in.");
                return true;

            case "primary":
                _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.ConfirmPrimaryHostLock));
                _commandChat?.AddLogMessage("[color=#80deea]🔮 PrimaryHostLock:[/color] Confirmed primary host lock-in.");
                return true;

            case "eject":
                _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.DeclineHostLock));
                _commandChat?.AddLogMessage("[color=#ffcc80]🔮 HostLock:[/color] Ejecting from current host.");
                return true;

            case "sky":
                _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.EnterSkyTimeline));
                _commandChat?.AddLogMessage("[color=#b39ddb]🌌 SkyTimelinePull:[/color] Entered Sky Timeline Respawn Screen.");
                return true;

            case "baby":
                _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.SelectRespawnBaby));
                return true;

            case "existing":
                _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.SelectRespawnExistingCharacter));
                return true;

            case "awaken":
                _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.SpacebarAwaken));
                return true;

            case "forget":
                _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.SelectRespawnForgetEverything));
                return true;

            default:
            {
                TimelineAndHostLockSnapshot s = LatestTimelineAndHostLockSnapshot;
                _commandChat?.AddLogMessage(
                    $"[color=#b3e5fc]🌌 Timeline:[/color] Mode={s.Mode} | HostLock={s.HostLockPhase} ({s.HostSecondsElapsed:F0}/{s.HostLockSec:F0}s) | " +
                    $"Leash={s.DistanceFromLeapOriginM:F1}/{s.HardLeashM:F0}m (Leap={s.LeapRadiusM:F0}m) | " +
                    $"Gen={s.CurrentSoulGeneration} (Absorbed={s.AbsorbedOrbCount}) | Rips={s.ResurrectionRipCount}");
                return true;
            }
        }
    }

    private int PopulateTimelineEntityInputs(TrackedOrbEntityInput[] buffer, SVector3 heroPos)
    {
        int count = 0;

        // Slot 0: Player Hero / active vessel
        buffer[count++] = new TrackedOrbEntityInput(
            entityId: HeroEntityId,
            slotIndex: -1,
            speciesId: (ushort)CreatureSpeciesId.Dwarf,
            position: heroPos,
            velocity: _heroKinematicBody.Velocity,
            headingRadians: 0.0f,
            isAlive: !_heroHealth.IsDead,
            isConscious: !_heroHealth.IsDead && !_heroHealth.IsDowned,
            isPlayerControlled: true);

        // Companions
        var roster = _companionRoster;
        if (roster != null)
        {
            for (int i = 0; i < roster.Count && count < buffer.Length; i++)
            {
                ref readonly PawnHealthSet h = ref roster.GetHealth(i);
                bool isPossessed = _fate.State == HeroFateState.Possessing && _fate.HostIndex == i;
                buffer[count++] = new TrackedOrbEntityInput(
                    entityId: FirstBuilderEntityId + (ulong)i,
                    slotIndex: i,
                    speciesId: (ushort)CreatureSpeciesId.Dwarf,
                    position: roster.GetPosition(i),
                    velocity: SVector3.Zero,
                    headingRadians: 0.0f,
                    isAlive: !h.IsDead,
                    isConscious: !h.IsDead && !h.IsDowned,
                    isPlayerControlled: isPossessed);
            }
        }

        // Creatures
        if (_creatureAgents != null)
        {
            for (int ci = 0; ci < _creatureAgents.Length && count < buffer.Length; ci++)
            {
                ref readonly CreatureAgent agent = ref _creatureAgents[ci];
                bool isPossessed = _possession.IsActive && _possession.State.AgentIndex == ci;
                SVector3 vel = new(
                    MathF.Sin(agent.HeadingRadians) * 1.2f,
                    agent.VerticalVelocity,
                    MathF.Cos(agent.HeadingRadians) * 1.2f);
                buffer[count++] = new TrackedOrbEntityInput(
                    entityId: agent.EntityId,
                    slotIndex: PledgedCompanionRoster.MaxCompanions + ci,
                    speciesId: agent.SpeciesId,
                    position: agent.Position,
                    velocity: vel,
                    headingRadians: agent.HeadingRadians,
                    isAlive: agent.IsAlive,
                    isConscious: agent.IsAlive,
                    isPlayerControlled: isPossessed);
            }
        }

        return count;
    }

    private void DetectKillAbsorptions(ulong microTick, SVector3 heroPos, ReadOnlySpan<TrackedOrbEntityInput> entities)
    {
        for (int i = 0; i < entities.Length; i++)
        {
            ref readonly TrackedOrbEntityInput ent = ref entities[i];
            if (ent.IsPlayerControlled || ent.EntityId == HeroEntityId) continue;

            bool wasAlive = false;
            for (int p = 0; p < _timelinePrevAliveCount; p++)
            {
                if (_timelinePrevAliveIds[p] == ent.EntityId)
                {
                    wasAlive = _timelinePrevAliveFlags[p];
                    break;
                }
            }

            if (wasAlive && !ent.IsAlive && SVector3.DistanceSquared(heroPos, ent.Position) <= 36.0f)
            {
                _timelineAndHostLockEngine.RecordKillAbsorbOrb(ent.EntityId, ent.SpeciesId, ent.Position, microTick);
            }
        }

        int n = Math.Min(entities.Length, _timelinePrevAliveIds.Length);
        for (int i = 0; i < n; i++)
        {
            _timelinePrevAliveIds[i] = entities[i].EntityId;
            _timelinePrevAliveFlags[i] = entities[i].IsAlive;
        }
        _timelinePrevAliveCount = n;
    }

    private void DrainTimelineRequests(ulong microTick, ReadOnlySpan<TrackedOrbEntityInput> entities)
    {
        while (_pendingTimelineRequests.TryDequeue(out TimelineRequest req))
        {
            switch (req.Kind)
            {
                case TimelineRequestKind.StayAsHost:
                    _timelineAndHostLockEngine.ChooseStayAsHost();
                    break;

                case TimelineRequestKind.ConfirmPrimaryHostLock:
                    _timelineAndHostLockEngine.ConfirmPrimaryHostLock(true);
                    break;

                case TimelineRequestKind.DeclineHostLock:
                    _timelineAndHostLockEngine.ConfirmPrimaryHostLock(false);
                    break;

                case TimelineRequestKind.SelectRespawnBaby:
                    _timelineAndHostLockEngine.SelectTimelineRespawnMode(TimelineRespawnMode.Baby, microTick, entities);
                    _fate.BeginNewLife();
                    break;

                case TimelineRequestKind.SelectRespawnExistingCharacter:
                    _timelineAndHostLockEngine.SelectTimelineRespawnMode(TimelineRespawnMode.ExistingCharacter, microTick, entities);
                    break;

                case TimelineRequestKind.SelectRespawnForgetEverything:
                    _timelineAndHostLockEngine.SelectTimelineRespawnMode(TimelineRespawnMode.ForgetEverything, microTick, entities);
                    _fate.BeginNewLife();
                    break;

                case TimelineRequestKind.SpacebarAwaken:
                    _timelineAndHostLockEngine.TriggerExistingCharacterSpacebarAwaken();
                    break;

                case TimelineRequestKind.EnterSkyTimeline:
                    _timelineAndHostLockEngine.EnterSkyTimelineScreen();
                    break;

                case TimelineRequestKind.KillAbsorbOrb:
                    _timelineAndHostLockEngine.RecordKillAbsorbOrb(req.EntityId, req.SpeciesId, req.Position, microTick);
                    break;
            }
        }
    }

    private void ApplyResurrectionRipOnWorker(ulong entityId, int slotIndex, SVector3 position)
    {
        if (entityId == HeroEntityId)
        {
            _heroTicksDead = 0;
            if (_fate.State is HeroFateState.Spirit or HeroFateState.Possessing)
            {
                _pendingFateLeaveHost = true;
            }
            return;
        }

        if (slotIndex >= 0 && slotIndex < PledgedCompanionRoster.MaxCompanions &&
            _companionRoster != null && slotIndex < _companionRoster.Count)
        {
            Interlocked.Exchange(ref _pendingFateEnterHost, slotIndex);
        }
    }

    private void EnsureTimelineAndHostLockVisuals()
    {
        if (_entitySoulOrbsInstance == null)
        {
            var orbMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new Color(0.95f, 0.78f, 1.0f),
                EmissionEnergyMultiplier = 1.8f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _entitySoulOrbsMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = TimelineAndHostLockSnapshotFrame.MaxTrackedOrbs,
                VisibleInstanceCount = 0,
                Mesh = BuildProceduralSpellOrbArrayMesh(latSegs: 6, lonSegs: 10)
            };

            _entitySoulOrbsInstance = new MultiMeshInstance3D
            {
                Name = "FirstSoulEntityOrbs",
                Multimesh = _entitySoulOrbsMultiMesh,
                MaterialOverride = orbMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_entitySoulOrbsInstance);
        }

        if (_soulTrailInstance == null)
        {
            var trailMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new Color(0.90f, 0.40f, 0.90f),
                EmissionEnergyMultiplier = 2.0f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _soulTrailMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = TimelineAndHostLockSnapshotFrame.MaxTotalTrailNodes,
                VisibleInstanceCount = 0,
                Mesh = BuildProceduralSpellOrbArrayMesh(latSegs: 4, lonSegs: 6)
            };

            _soulTrailInstance = new MultiMeshInstance3D
            {
                Name = "RedToBlueSoulTrails",
                Multimesh = _soulTrailMultiMesh,
                MaterialOverride = trailMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_soulTrailInstance);
        }

        EnsureTimelineAndHostLockUi();
    }

    private void RenderEntityOrbsAndSoulTrails(TimelineAndHostLockSnapshotFrame frame, in TimelineAndHostLockSnapshot snap)
    {
        if (_entitySoulOrbsMultiMesh != null)
        {
            int orbVis = 0;
            int count = Math.Min(snap.TrackedOrbCount, frame.Orbs.Length);
            for (int i = 0; i < count; i++)
            {
                ref readonly EntityOrbRecord rec = ref frame.Orbs[i];
                // First-Soul Lore (REQ-ORB-10): only player's orb is rendered in player view
                if (!rec.IsAlive || !rec.VisibleToPlayer) continue;

                float radius = rec.IsPlayerFirstSoulOrb ? 0.16f : 0.11f;
                var xform = new Transform3D(
                    Basis.Identity.Scaled(new Vector3(radius, radius, radius)),
                    new Vector3(rec.OrbPosition.X, rec.OrbPosition.Y, rec.OrbPosition.Z));
                Color c = rec.IsPlayerFirstSoulOrb
                    ? new Color(0.88f, 0.28f, 0.78f, 1.0f)
                    : new Color(0.45f, 0.75f, 1.0f, 0.75f);

                _entitySoulOrbsMultiMesh.SetInstanceTransform(orbVis, xform);
                _entitySoulOrbsMultiMesh.SetInstanceColor(orbVis, c);
                orbVis++;
            }
            _entitySoulOrbsMultiMesh.VisibleInstanceCount = orbVis;
        }

        if (_soulTrailMultiMesh != null)
        {
            int trailVis = 0;
            int orbCount = Math.Min(snap.TrackedOrbCount, frame.Orbs.Length);
            for (int i = 0; i < orbCount; i++)
            {
                ref readonly EntityOrbRecord orb = ref frame.Orbs[i];
                if (!orb.IsAlive || !orb.VisibleToPlayer) continue;

                int nodeBase = i * TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb;
                for (int k = 0; k < TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb; k++)
                {
                    ref readonly SoulTrailNode node = ref frame.TrailNodes[nodeBase + k];
                    if (!node.IsActive || trailVis >= _soulTrailMultiMesh.InstanceCount) continue;

                    float r = MathF.Max(0.03f, node.RadiusM);
                    var xform = new Transform3D(
                        Basis.Identity.Scaled(new Vector3(r, r, r)),
                        new Vector3(node.Position.X, node.Position.Y, node.Position.Z));
                    var col = new Color(node.ColorRgb.X, node.ColorRgb.Y, node.ColorRgb.Z, 1.0f);

                    _soulTrailMultiMesh.SetInstanceTransform(trailVis, xform);
                    _soulTrailMultiMesh.SetInstanceColor(trailVis, col);
                    trailVis++;
                }
            }
            _soulTrailMultiMesh.VisibleInstanceCount = trailVis;
        }
    }

    private void UpdateEmptyRadiusCommanderCamera(in TimelineAndHostLockSnapshot snap)
    {
        if (_cameraController == null) return;

        // REQ-ORB-08: Empty radius enters 2.5D isometric Commander Mode during fast-forward
        if (snap.IsCommander25DModeActive)
        {
            if (!_commanderModeDrivenByEmptyRadius)
            {
                _commanderModeDrivenByEmptyRadius = true;
                _cameraController.Mode = CameraMode.CommanderOrbit;
                _cameraController.IsometricFocusLock = true;
                _cameraController.SetCommanderOrbitView(
                    new Vector3(snap.LeapOrigin.X, snap.LeapOrigin.Y, snap.LeapOrigin.Z),
                    distance: MathF.Max(36.0f, snap.LeapRadiusM));
            }
        }
        else if (_commanderModeDrivenByEmptyRadius)
        {
            _commanderModeDrivenByEmptyRadius = false;
            _cameraController.IsometricFocusLock = false;
        }

        // REQ-ORB-11: Existing Character 3rd-person thought preview vs Spacebar snap to 1st-person
        if (snap.ExistingCharThirdPersonActive)
        {
            _thirdPersonDrivenByExistingChar = true;
            _cameraController.SetThirdPersonSimBotFollow(true);
            _cameraController.SetThirdPersonSimBotFollowTarget(
                new Vector3(snap.RespawnTargetPosition.X, snap.RespawnTargetPosition.Y + 1.4f, snap.RespawnTargetPosition.Z),
                snap.MicroTick,
                new Vector3(0.0f, 1.4f, 4.2f));
        }
        else if (_thirdPersonDrivenByExistingChar)
        {
            _thirdPersonDrivenByExistingChar = false;
            _cameraController.SetThirdPersonSimBotFollow(false);
            if (snap.ExistingCharSnapFirstPerson)
            {
                _cameraController.Mode = CameraMode.HeroFirstPerson;
            }
        }
    }

    private void EnsureTimelineAndHostLockUi()
    {
        if (_timelineHostLockCanvas != null) return;

        _timelineHostLockCanvas = new CanvasLayer
        {
            Name = "TimelineAndHostLockCanvas",
            Layer = 32
        };

        // 1. 2.5D Commander Fast-Forward Banner (REQ-ORB-08)
        _commanderFastFwdBanner = new PanelContainer
        {
            Name = "EmptyRadiusFastForwardBanner",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.0f,
            OffsetLeft = -240f,
            OffsetRight = 240f,
            OffsetTop = 18f,
            OffsetBottom = 74f,
            Visible = false
        };
        var ffRow = new HBoxContainer();
        ffRow.AddThemeConstantOverride("separation", 10);
        _commanderFastFwdLabel = new Label { Text = "2.5D Commander Fast-Forward..." };
        var ffSkyBtn = new Button { Text = "Sky Timeline" };
        ffSkyBtn.Pressed += () => _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.EnterSkyTimeline));
        ffRow.AddChild(_commanderFastFwdLabel);
        ffRow.AddChild(ffSkyBtn);
        _commanderFastFwdBanner.AddChild(ffRow);
        _timelineHostLockCanvas.AddChild(_commanderFastFwdBanner);

        // 2. Host Lock-In / Stay-as-Host Popup (REQ-ORB-09)
        _hostLockPopupPanel = new PanelContainer
        {
            Name = "HostLockPopupPanel",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.0f,
            OffsetLeft = -220f,
            OffsetRight = 220f,
            OffsetTop = 90f,
            OffsetBottom = 185f,
            Visible = false
        };
        var hlBox = new VBoxContainer();
        _hostLockPopupLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        var hlBtnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        hlBtnRow.AddThemeConstantOverride("separation", 10);
        _hostLockStayBtn = new Button { Text = "Stay as host" };
        _hostLockStayBtn.Pressed += () => _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.StayAsHost));
        _hostLockEjectBtn = new Button { Text = "Auto-Eject Now" };
        _hostLockEjectBtn.Pressed += () => _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.DeclineHostLock));
        hlBtnRow.AddChild(_hostLockStayBtn);
        hlBtnRow.AddChild(_hostLockEjectBtn);
        hlBox.AddChild(_hostLockPopupLabel);
        hlBox.AddChild(hlBtnRow);
        _hostLockPopupPanel.AddChild(hlBox);
        _timelineHostLockCanvas.AddChild(_hostLockPopupPanel);

        // 3. Sky Timeline Respawn Screen (REQ-ORB-11)
        _skyTimelinePanel = new PanelContainer
        {
            Name = "SkyTimelineRespawnPanel",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -290f,
            OffsetRight = 290f,
            OffsetTop = -140f,
            OffsetBottom = 140f,
            Visible = false
        };
        var skyBox = new VBoxContainer();
        skyBox.AddThemeConstantOverride("separation", 10);
        skyBox.AddChild(new Label
        {
            Text = "Sky Timeline Screen — Choose Your Next Incarnation",
            HorizontalAlignment = HorizontalAlignment.Center
        });
        _skyTimelineInfoLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        skyBox.AddChild(_skyTimelineInfoLabel);

        var babyBtn = new Button { Text = "Baby (AI Age-Up Slideshow)" };
        babyBtn.Pressed += () => _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.SelectRespawnBaby));
        var existingBtn = new Button { Text = "Existing Character (3rd-Person Thought Preview)" };
        existingBtn.Pressed += () => _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.SelectRespawnExistingCharacter));
        var forgetBtn = new Button { Text = "Take a chance, forget everything!" };
        forgetBtn.Pressed += () => _pendingTimelineRequests.Enqueue(new TimelineRequest(TimelineRequestKind.SelectRespawnForgetEverything));
        skyBox.AddChild(babyBtn);
        skyBox.AddChild(existingBtn);
        skyBox.AddChild(forgetBtn);
        _skyTimelinePanel.AddChild(skyBox);
        _timelineHostLockCanvas.AddChild(_skyTimelinePanel);

        // 4. Existing Character 3rd-Person Thought Dialog (REQ-ORB-11)
        _existingCharThoughtPanel = new PanelContainer
        {
            Name = "ExistingCharThoughtDialog",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -260f,
            OffsetRight = 260f,
            OffsetTop = -130f,
            OffsetBottom = -30f,
            Visible = false
        };
        _existingCharThoughtLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _existingCharThoughtPanel.AddChild(_existingCharThoughtLabel);
        _timelineHostLockCanvas.AddChild(_existingCharThoughtPanel);

        // 5. Blackout Collapse Overlay & Awakening Banner (REQ-ORB-11 / REQ-ORB-09)
        _timelineBlackoutRect = new ColorRect
        {
            Name = "TimelineBlackoutOverlay",
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            Color = new Color(0.0f, 0.0f, 0.0f, 0.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _timelineHostLockCanvas.AddChild(_timelineBlackoutRect);

        _timelineAwakeningBanner = new PanelContainer
        {
            Name = "TimelineAwakeningBanner",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.25f,
            OffsetLeft = -300f,
            OffsetRight = 300f,
            OffsetTop = 0f,
            OffsetBottom = 64f,
            Visible = false
        };
        _timelineAwakeningLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _timelineAwakeningBanner.AddChild(_timelineAwakeningLabel);
        _timelineHostLockCanvas.AddChild(_timelineAwakeningBanner);

        AddChild(_timelineHostLockCanvas);
    }

    private void UpdateTimelineAndHostLockUi(in TimelineAndHostLockSnapshot snap)
    {
        if (_commanderFastFwdBanner != null && _commanderFastFwdLabel != null)
        {
            _commanderFastFwdBanner.Visible = snap.EmptyRadiusFastForwardActive;
            if (snap.EmptyRadiusFastForwardActive)
            {
                _commanderFastFwdLabel.Text = snap.FastForwardElapsedYears >= 1.0f
                    ? $"2.5D Commander Fast-Forward — {snap.FastForwardElapsedYears:F1} yrs elapsed (waiting within {snap.LeapRadiusM:F0} m)"
                    : $"2.5D Commander Fast-Forward — {snap.FastForwardElapsedHours:F1} hrs elapsed (waiting within {snap.LeapRadiusM:F0} m)";
            }
        }

        if (_hostLockPopupPanel != null && _hostLockPopupLabel != null && _hostLockStayBtn != null)
        {
            bool showLockPopup = snap.StayAsHostPopupVisible || snap.PrimaryHostLockPromptVisible;
            _hostLockPopupPanel.Visible = showLockPopup;
            if (showLockPopup)
            {
                if (snap.PrimaryHostLockPromptVisible)
                {
                    _hostLockPopupLabel.Text = "Re-possessed ejected vessel. Lock in as your PRIMARY HOST?";
                    _hostLockStayBtn.Text = "Lock Primary Host";
                }
                else
                {
                    _hostLockPopupLabel.Text = $"40-min host limit reached. Auto-eject in {snap.StayAsHostPromptSecondsLeft:F0}s — Stay as host?";
                    _hostLockStayBtn.Text = "Stay as host";
                }
            }
        }

        if (_skyTimelinePanel != null && _skyTimelineInfoLabel != null)
        {
            _skyTimelinePanel.Visible = snap.TimelineScreenOpen;
            if (snap.TimelineScreenOpen)
            {
                _skyTimelineInfoLabel.Text =
                    $"First-Soul Generation #{snap.CurrentSoulGeneration} · Absorbed Orbs: {snap.AbsorbedOrbCount}\n" +
                    $"Leash: {snap.DistanceFromLeapOriginM:F0}/{snap.HardLeashM:F0} m · Hostless: {snap.HostlessSecondsElapsed:F0}/{snap.HostlessTimeoutSeconds:F0} s";
            }
        }

        if (_existingCharThoughtPanel != null && _existingCharThoughtLabel != null)
        {
            _existingCharThoughtPanel.Visible = snap.ExistingCharThirdPersonActive;
            if (snap.ExistingCharThirdPersonActive)
            {
                _existingCharThoughtLabel.Text =
                    $"Live Thought: [{snap.LivePreviewThought}]\nPress [Spacebar] to snap to 1st-person and awaken.";
            }
        }

        if (_timelineBlackoutRect != null)
        {
            _timelineBlackoutRect.Visible = snap.BlackoutActive;
            if (snap.BlackoutActive)
            {
                _timelineBlackoutRect.Color = new Color(0.0f, 0.0f, 0.0f, snap.BlackoutAlpha01);
            }
        }

        if (snap.RememberEverythingAwakened && !_prevRememberEverythingAwakened)
        {
            ShowAwakeningBanner("You realize you aren't just you anymore. You remember everything!", 5.0f);
            _commandChat?.AddLogMessage("[color=#ce93d8]🔮 RememberEverything:[/color] You realize you aren't just you anymore. You remember everything!");
        }
        _prevRememberEverythingAwakened = snap.RememberEverythingAwakened;

        if (snap.ForgetEverythingTriggered && !_prevForgetEverythingTriggered)
        {
            ShowAwakeningBanner($"Memories erased — reborn at age {snap.RespawnSpawnAgeYears:F0} as {snap.ForgetRespawnSpecies}.", 5.0f);
            _commandChat?.AddLogMessage($"[color=#80cbc4]🌀 ForgetEverything:[/color] Memories erased; dropped into age-{snap.RespawnSpawnAgeYears:F0} {snap.ForgetRespawnSpecies}.");
        }
        _prevForgetEverythingTriggered = snap.ForgetEverythingTriggered;

        if (snap.ResurrectionRipCount > _prevResurrectionRipCount)
        {
            _prevResurrectionRipCount = snap.ResurrectionRipCount;
            ShowAwakeningBanner($"Resurrection Rip! Ripped back into revived reincarnation #{snap.ResurrectionRipEntityId}.", 4.5f);
            _commandChat?.AddLogMessage($"[color=#ffd54f]⚡ ResurrectionRip:[/color] Reincarnation #{snap.ResurrectionRipEntityId} was resurrected — ripped back!");
        }

        if (_timelineAwakeningBanner != null && _awakeningBannerRemainingSec > 0.0f)
        {
            _awakeningBannerRemainingSec = MathF.Max(0.0f, _awakeningBannerRemainingSec - (1.0f / 60.0f));
            if (_awakeningBannerRemainingSec <= 0.0f)
            {
                _timelineAwakeningBanner.Visible = false;
            }
        }
    }

    private void ShowAwakeningBanner(string message, float durationSec)
    {
        if (_timelineAwakeningBanner == null || _timelineAwakeningLabel == null) return;
        _timelineAwakeningLabel.Text = message;
        _timelineAwakeningBanner.Visible = true;
        _awakeningBannerRemainingSec = durationSec;
    }
}
