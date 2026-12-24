using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Thoughts;

namespace Chimera.Core.Possession;

/// <summary>
/// High-level mode governing orb tether, 2.5D Commander empty-radius fast-forward,
/// Sky Timeline Screen pull, and Timeline Respawn states (REQ-ORB-08 &amp; REQ-ORB-11).
/// </summary>
public enum TimelineControlMode : byte
{
    EmbodiedInWorld = 0,
    SeekingWithinLeapRadius = 1,
    Commander25DFastForward = 2,
    SkyTimelinePull = 3,
    AwaitingBirthSlideshow = 4,
    ExistingCharThirdPersonPreview = 5,
    ExistingCharBlackoutCollapse = 6,
    ForgetEverythingAwakened = 7
}

/// <summary>
/// Host lock-in &amp; auto-eject finite state machine phase (REQ-ORB-09).
/// </summary>
public enum HostLockPhase : byte
{
    Unbound = 0,
    InHostCountdown = 1,
    StayAsHostPromptPending = 2,
    AutoEjected = 3,
    PrimaryHostLockConfirmPending = 4,
    LockedAsPrimaryHost = 5
}

/// <summary>
/// Player choice on the Sky Timeline Respawn Screen (REQ-ORB-11).
/// </summary>
public enum TimelineRespawnMode : byte
{
    None = 0,
    Baby = 1,
    ExistingCharacter = 2,
    ForgetEverything = 3
}

/// <summary>
/// Slider-backed configuration for REQ-ORB-08 through REQ-ORB-11 (Law V compliant).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TimelineAndHostLockSettings
{
    public const int TicksPerSecond = 60;
    public const float FixedDeltaSeconds = 1.0f / TicksPerSecond;
    public const float SecondsPerHour = 3600.0f;
    public const float SecondsPerYear = 365.0f * 24.0f * SecondsPerHour;

    public readonly float LeapRadiusM;
    public readonly float HardLeashM;
    public readonly float HostlessTimeoutSeconds;
    public readonly float FastForwardMinHours;
    public readonly float FastForwardMaxYears;
    public readonly ulong FastForwardTicksPerFrame;
    public readonly float HostLockSec;
    public readonly float HostLockPromptWindowSec;
    public readonly int SoulTrailHistorySamples;
    public readonly float SoulTrailPredictionSeconds;
    public readonly float ForgetRandomRarityBias;
    public readonly float ExistingCharCollapseSec;

    public TimelineAndHostLockSettings(
        float leapRadiusM,
        float hardLeashM,
        float hostlessTimeoutSeconds,
        float fastForwardMinHours,
        float fastForwardMaxYears,
        float fastForwardTicksPerFrame,
        float hostLockSec,
        float hostLockPromptWindowSec,
        int soulTrailHistorySamples,
        float soulTrailPredictionSeconds,
        float forgetRandomRarityBias,
        float existingCharCollapseSec)
    {
        LeapRadiusM = MathF.Max(1.0f, leapRadiusM);
        HardLeashM = MathF.Max(LeapRadiusM + 1.0f, hardLeashM);
        HostlessTimeoutSeconds = MathF.Max(5.0f, hostlessTimeoutSeconds);
        FastForwardMinHours = MathF.Max(0.25f, fastForwardMinHours);
        FastForwardMaxYears = MathF.Max(1.0f, fastForwardMaxYears);
        FastForwardTicksPerFrame = (ulong)MathF.Max(60.0f, fastForwardTicksPerFrame);
        HostLockSec = MathF.Max(5.0f, hostLockSec);
        HostLockPromptWindowSec = MathF.Max(2.0f, hostLockPromptWindowSec);
        SoulTrailHistorySamples = Math.Clamp(soulTrailHistorySamples, 4, 32);
        SoulTrailPredictionSeconds = MathF.Max(0.5f, soulTrailPredictionSeconds);
        ForgetRandomRarityBias = Math.Clamp(forgetRandomRarityBias, 0.0f, 1.0f);
        ExistingCharCollapseSec = MathF.Max(0.5f, existingCharCollapseSec);
    }

    public static TimelineAndHostLockSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static TimelineAndHostLockSettings FromBank(ContinuousParameterBank? bank)
    {
        if (bank == null)
        {
            return new TimelineAndHostLockSettings(
                40.0f, 60.0f, 2400.0f, 1.0f, 2000.0f, 3600.0f,
                2400.0f, 20.0f, 12, 4.0f, 0.25f, 2.5f);
        }

        return new TimelineAndHostLockSettings(
            bank.GetSliderValue(SliderId.LeapRadiusM),
            bank.GetSliderValue(SliderId.HardLeashM),
            bank.GetSliderValue(SliderId.HostlessTimeoutSeconds),
            bank.GetSliderValue(SliderId.EmptyRadiusFastForwardMinHours),
            bank.GetSliderValue(SliderId.EmptyRadiusFastForwardMaxYears),
            bank.GetSliderValue(SliderId.EmptyRadiusFastForwardTicksPerFrame),
            bank.GetSliderValue(SliderId.HostLockSec),
            bank.GetSliderValue(SliderId.HostLockPromptWindowSec),
            (int)MathF.Round(bank.GetSliderValue(SliderId.SoulTrailHistorySamples)),
            bank.GetSliderValue(SliderId.SoulTrailPredictionSeconds),
            bank.GetSliderValue(SliderId.TimelineRespawnForgetRandomRarityBias),
            bank.GetSliderValue(SliderId.TimelineExistingCharCollapseSec));
    }
}

/// <summary>
/// Per-entity state descriptor fed into <see cref="TimelineAndHostLockEngine.StepMicroTick"/> via <see cref="ReadOnlySpan{T}"/>.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TrackedOrbEntityInput
{
    public readonly ulong EntityId;
    public readonly int SlotIndex;
    public readonly ushort SpeciesId;
    public readonly Vector3 Position;
    public readonly Vector3 Velocity;
    public readonly float HeadingRadians;
    public readonly bool IsAlive;
    public readonly bool IsConscious;
    public readonly bool IsPlayerControlled;

    public TrackedOrbEntityInput(
        ulong entityId,
        int slotIndex,
        ushort speciesId,
        Vector3 position,
        Vector3 velocity,
        float headingRadians,
        bool isAlive,
        bool isConscious,
        bool isPlayerControlled)
    {
        EntityId = entityId;
        SlotIndex = slotIndex;
        SpeciesId = speciesId;
        Position = position;
        Velocity = velocity;
        HeadingRadians = headingRadians;
        IsAlive = isAlive;
        IsConscious = isConscious;
        IsPlayerControlled = isPlayerControlled;
    }
}

/// <summary>
/// Tracked dead reincarnation record for immediate Resurrection Rip (REQ-ORB-09).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ReincarnationBodyRecord
{
    public ulong EntityId;
    public int SlotIndex;
    public ushort SpeciesId;
    public Vector3 Position;
    public uint IncarnationIndex;
    public bool WasDead;
    public bool IsActive;
}

/// <summary>
/// One node along an entity orb's Red -> Pinky-Purple -> Blue soul trail (REQ-ORB-10).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct SoulTrailNode
{
    public Vector3 Position;
    public Vector3 ColorRgb;
    /// <summary>0.0 = Red (past/expiring), 0.5 = Pinky-Purple (current host), 1.0 = Blue (predicted future).</summary>
    public float Phase01;
    public float RadiusM;
    public bool IsActive;
}

/// <summary>
/// Unmanaged per-entity orb telemetry with First-Soul visibility semantics (REQ-ORB-10).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct EntityOrbRecord
{
    public ulong EntityId;
    public int SlotIndex;
    public ushort SpeciesId;
    public Vector3 OrbPosition;
    public Vector3 EntityPosition;
    public Vector3 PredictedFuturePosition;
    public bool IsPlayerFirstSoulOrb;
    public bool VisibleToPlayer;
    public bool VisibleToWorldObservers;
    public bool IsAlive;
    public uint IncarnationIndex;
}

/// <summary>
/// Unmanaged notification emitted when the player kills a creature and absorbs its orb
/// as a newer incarnation of the player's First Soul (REQ-ORB-10).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct KillAbsorbOrbEvent
{
    public ulong VictimEntityId;
    public ushort VictimSpeciesId;
    public uint NewerIncarnationIndex;
    public Vector3 AbsorbPosition;
    public ulong Tick;
}

/// <summary>
/// Per-tick inputs passed to <see cref="TimelineAndHostLockEngine.StepMicroTick"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TimelineAndHostLockTickInput
{
    public Vector3 OrbPosition;
    public Vector3 ActiveHostPosition;
    public ulong ActiveHostEntityId;
    public int ActiveHostSlot;
    public ushort ActiveHostSpeciesId;
    public bool HasActiveHost;
    public bool IsHostlessSeeking;
    public bool IsTrueDead;
    public bool SpacebarPressed;
}

/// <summary>
/// Lock-free unmanaged snapshot of REQ-ORB-08..11 state published every 60 Hz tick.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TimelineAndHostLockSnapshot
{
    public ulong MicroTick;
    public ulong AcceleratedWorldTicksTotal;
    public TimelineControlMode Mode;
    public HostLockPhase HostLockPhase;
    public TimelineRespawnMode ActiveRespawnMode;

    // REQ-ORB-08: Leap origin, HardLeashM, EmptyRadiusFastForward & SkyTimelinePull
    public Vector3 LeapOrigin;
    public float LeapRadiusM;
    public float HardLeashM;
    public float DistanceFromLeapOriginM;
    public float HostlessSecondsElapsed;
    public float HostlessTimeoutSeconds;
    public int CandidatesInLeapRadius;
    public bool IsCommander25DModeActive;
    public bool EmptyRadiusFastForwardActive;
    public float FastForwardElapsedHours;
    public float FastForwardElapsedYears;
    public bool SkyTimelinePullTriggered;

    // REQ-ORB-09: 40-min HostLockSec, StayAsHost / PrimaryHostLock & ResurrectionRip
    public ulong CurrentHostEntityId;
    public int CurrentHostSlot;
    public float HostSecondsElapsed;
    public float HostLockSec;
    public float StayAsHostPromptSecondsLeft;
    public bool StayAsHostPopupVisible;
    public bool PrimaryHostLockPromptVisible;
    public bool IsPrimaryHostLocked;
    public bool AutoEjectPending;
    public bool ResurrectionRipTriggered;
    public ulong ResurrectionRipEntityId;
    public int ResurrectionRipSlot;
    public Vector3 ResurrectionRipPosition;
    public int ResurrectionRipCount;

    // REQ-ORB-10: FirstSoulLore, RedToBlueTrail & KillAbsorbOrb
    public bool FirstSoulLoreActive;
    public int TrackedOrbCount;
    public int AbsorbedOrbCount;
    public uint CurrentSoulGeneration;
    public ushort LastAbsorbedSpeciesId;

    // REQ-ORB-11: TimelineRespawn (Baby / ExistingCharacter / ForgetEverything)
    public bool TimelineScreenOpen;
    public bool BirthSlideshowRequested;
    public bool ExistingCharThirdPersonActive;
    public bool ExistingCharSnapFirstPerson;
    public bool BlackoutActive;
    public float BlackoutAlpha01;
    public bool CollapseActive;
    public bool RememberEverythingAwakened;
    public bool ForgetEverythingTriggered;
    public bool MemoriesErased;
    public CreatureSpeciesId ForgetRespawnSpecies;
    public float RespawnSpawnAgeYears;
    public StagedThoughtDefId LivePreviewThought;
    public ulong RespawnTargetEntityId;
    public Vector3 RespawnTargetPosition;
}

/// <summary>
/// Pre-allocated reference wrapper for <see cref="Chimera.Core.Presentation.DoubleBufferedSnapshot{T}"/>.
/// </summary>
public sealed class TimelineAndHostLockSnapshotFrame
{
    public const int MaxTrackedOrbs = 64;
    public const int MaxTrailNodesPerOrb = 16;
    public const int MaxTotalTrailNodes = MaxTrackedOrbs * MaxTrailNodesPerOrb;

    public TimelineAndHostLockSnapshot Data;
    public readonly EntityOrbRecord[] Orbs = new EntityOrbRecord[MaxTrackedOrbs];
    public readonly SoulTrailNode[] TrailNodes = new SoulTrailNode[MaxTotalTrailNodes];
}

/// <summary>
/// Pure C# 60 Hz deterministic engine implementing:
/// - REQ-ORB-08: <c>LeapRadiusM</c> origin reset, <c>HardLeashM</c> disconnect, <c>EmptyRadiusFastForward</c> (2.5D Commander Mode 1h..2000y), <c>HostlessTimeout</c> &amp; <c>SkyTimelinePull</c>.
/// - REQ-ORB-09: <c>HostLockSec</c> (40 min), <c>StayAsHost</c> popup / auto-eject, <c>PrimaryHostLock</c> confirmation, &amp; <c>ResurrectionRip</c> (<c>RipBackToReincarnation</c>).
/// - REQ-ORB-10: <c>FirstSoulLore</c> per-entity orbs, <c>SoulTrail</c> / <c>RedToBlueTrail</c>, &amp; <c>KillAbsorbOrb</c> (<c>NewerIncarnation</c>).
/// - REQ-ORB-11: <c>TimelineRespawn</c> modes (Baby slideshow, Existing Character Spacebar blackout + <c>RememberEverything</c>, and <c>ForgetEverything</c> random 18-year-old).
/// Zero <c>Godot.*</c>, zero <c>System.Random</c>, zero steady-state heap allocations.
/// </summary>
public sealed class TimelineAndHostLockEngine
{
    public const int MaxTrackedReincarnations = 32;
    public const int MaxTrailHistoryRing = 8;

    private const float TrailPastRedR = 1.00f;
    private const float TrailPastRedG = 0.16f;
    private const float TrailPastRedB = 0.18f;

    private const float TrailPresentPinkPurpleR = 0.88f;
    private const float TrailPresentPinkPurpleG = 0.28f;
    private const float TrailPresentPinkPurpleB = 0.78f;

    private const float TrailFutureBlueR = 0.22f;
    private const float TrailFutureBlueG = 0.56f;
    private const float TrailFutureBlueB = 1.00f;

    private static readonly CreatureSpeciesId[] StandardRespawnSpecies =
    {
        CreatureSpeciesId.Dwarf,
        CreatureSpeciesId.Human,
        CreatureSpeciesId.HighElf,
        CreatureSpeciesId.Goblin,
        CreatureSpeciesId.GreenLizard,
        CreatureSpeciesId.PinkLizard,
        CreatureSpeciesId.WhiteLizard,
        CreatureSpeciesId.CyanLizard
    };

    private static readonly CreatureSpeciesId[] RareUnseenRespawnSpecies =
    {
        CreatureSpeciesId.SubterraneanTroglodyte,
        CreatureSpeciesId.CavernQuadruped,
        CreatureSpeciesId.RedLizardApex,
        CreatureSpeciesId.ForgottenBeastQuadruped,
        CreatureSpeciesId.ForgottenBeastHumanoid,
        CreatureSpeciesId.EvolutionaryRobot,
        CreatureSpeciesId.ReefMantaRay,
        CreatureSpeciesId.AbyssalAngler,
        CreatureSpeciesId.ArmoredTrenchCrab
    };

    private static readonly StagedThoughtDefId[] PreviewThoughtPool =
    {
        StagedThoughtDefId.UndergrounderIndoors,
        StagedThoughtDefId.InDarkness,
        StagedThoughtDefId.NightOwlAtNight,
        StagedThoughtDefId.WitnessedDeath,
        StagedThoughtDefId.DeepTalk,
        StagedThoughtDefId.RescuedByAlly,
        StagedThoughtDefId.Chitchat,
        StagedThoughtDefId.Catharsis
    };

    private TimelineAndHostLockSettings _settings;
    private ulong _worldSeed;
    private bool _initialized;

    // Mode & REQ-ORB-08 state
    private TimelineControlMode _mode;
    private Vector3 _leapOrigin;
    private float _distanceFromLeapOriginM;
    private float _hostlessSecondsElapsed;
    private int _candidatesInLeapRadius;
    private ulong _acceleratedWorldTicksTotal;
    private float _fastForwardElapsedHours;
    private float _fastForwardElapsedYears;
    private bool _skyTimelinePullTriggered;

    // REQ-ORB-09 state
    private HostLockPhase _hostLockPhase;
    private ulong _currentHostEntityId;
    private int _currentHostSlot = -1;
    private float _hostSecondsElapsed;
    private float _stayAsHostPromptSecondsLeft;
    private ulong _lastAutoEjectedHostEntityId;
    private bool _isPrimaryHostLocked;
    private bool _pendingAutoEjectAction;
    private bool _resurrectionRipTriggered;
    private ulong _resurrectionRipEntityId;
    private int _resurrectionRipSlot = -1;
    private Vector3 _resurrectionRipPosition;
    private int _resurrectionRipCount;

    private readonly ReincarnationBodyRecord[] _reincarnations = new ReincarnationBodyRecord[MaxTrackedReincarnations];
    private int _reincarnationCount;
    private int _reincarnationWriteCursor;

    // REQ-ORB-10 state: per-entity orb telemetry + pre-allocated past trail ring per slot
    private readonly EntityOrbRecord[] _orbRecords = new EntityOrbRecord[TimelineAndHostLockSnapshotFrame.MaxTrackedOrbs];
    private readonly Vector3[] _trailHistoryPositions = new Vector3[TimelineAndHostLockSnapshotFrame.MaxTrackedOrbs * MaxTrailHistoryRing];
    private readonly ulong[] _trailHistoryEntityIds = new ulong[TimelineAndHostLockSnapshotFrame.MaxTrackedOrbs];
    private readonly byte[] _trailHistoryHeads = new byte[TimelineAndHostLockSnapshotFrame.MaxTrackedOrbs];
    private readonly byte[] _trailHistoryCounts = new byte[TimelineAndHostLockSnapshotFrame.MaxTrackedOrbs];
    private readonly SoulTrailNode[] _trailNodes = new SoulTrailNode[TimelineAndHostLockSnapshotFrame.MaxTotalTrailNodes];
    private int _trackedOrbCount;
    private int _absorbedOrbCount;
    private uint _currentSoulGeneration = 1;
    private ushort _lastAbsorbedSpeciesId;
    private KillAbsorbOrbEvent _latestKillAbsorbEvent;
    private bool _hasPendingKillAbsorbEvent;

    // REQ-ORB-11 state
    private TimelineRespawnMode _activeRespawnMode;
    private bool _timelineScreenOpen;
    private bool _birthSlideshowRequested;
    private bool _existingCharThirdPersonActive;
    private bool _existingCharSnapFirstPerson;
    private bool _blackoutActive;
    private float _blackoutElapsedSec;
    private float _blackoutAlpha01;
    private bool _collapseActive;
    private bool _rememberEverythingAwakened;
    private bool _forgetEverythingTriggered;
    private bool _memoriesErased;
    private CreatureSpeciesId _forgetRespawnSpecies;
    private float _respawnSpawnAgeYears;
    private StagedThoughtDefId _livePreviewThought;
    private ulong _respawnTargetEntityId;
    private Vector3 _respawnTargetPosition;

    public TimelineAndHostLockEngine() : this(TimelineAndHostLockSettings.Default) { }

    public TimelineAndHostLockEngine(in TimelineAndHostLockSettings settings)
    {
        _settings = settings;
    }

    public TimelineAndHostLockSettings Settings => _settings;
    public TimelineControlMode Mode => _mode;
    public HostLockPhase HostLockPhase => _hostLockPhase;
    public TimelineRespawnMode ActiveRespawnMode => _activeRespawnMode;
    public Vector3 LeapOrigin => _leapOrigin;
    public ulong AcceleratedWorldTicksTotal => _acceleratedWorldTicksTotal;
    public float FastForwardElapsedHours => _fastForwardElapsedHours;
    public float FastForwardElapsedYears => _fastForwardElapsedYears;
    public bool SkyTimelinePullTriggered => _skyTimelinePullTriggered;
    public bool IsPrimaryHostLocked => _isPrimaryHostLocked;
    public int AbsorbedOrbCount => _absorbedOrbCount;
    public uint CurrentSoulGeneration => _currentSoulGeneration;
    public bool RememberEverythingAwakened => _rememberEverythingAwakened;
    public bool MemoriesErased => _memoriesErased;
    public CreatureSpeciesId ForgetRespawnSpecies => _forgetRespawnSpecies;
    public float RespawnSpawnAgeYears => _respawnSpawnAgeYears;
    public StagedThoughtDefId LivePreviewThought => _livePreviewThought;

    public void UpdateSettings(in TimelineAndHostLockSettings settings) => _settings = settings;

    public void Reset(ulong worldSeed, Vector3 initialOrigin)
    {
        _worldSeed = worldSeed != 0 ? worldSeed : 0x3249654F4F44954UL;
        _mode = TimelineControlMode.EmbodiedInWorld;
        _leapOrigin = initialOrigin;
        _distanceFromLeapOriginM = 0.0f;
        _hostlessSecondsElapsed = 0.0f;
        _candidatesInLeapRadius = 0;
        _acceleratedWorldTicksTotal = 0;
        _fastForwardElapsedHours = 0.0f;
        _fastForwardElapsedYears = 0.0f;
        _skyTimelinePullTriggered = false;

        _hostLockPhase = HostLockPhase.Unbound;
        _currentHostEntityId = 0;
        _currentHostSlot = -1;
        _hostSecondsElapsed = 0.0f;
        _stayAsHostPromptSecondsLeft = 0.0f;
        _lastAutoEjectedHostEntityId = 0;
        _isPrimaryHostLocked = false;
        _pendingAutoEjectAction = false;
        _resurrectionRipTriggered = false;
        _resurrectionRipEntityId = 0;
        _resurrectionRipSlot = -1;
        _resurrectionRipPosition = Vector3.Zero;
        _resurrectionRipCount = 0;

        Array.Clear(_reincarnations, 0, _reincarnations.Length);
        _reincarnationCount = 0;
        _reincarnationWriteCursor = 0;

        Array.Clear(_orbRecords, 0, _orbRecords.Length);
        Array.Clear(_trailHistoryEntityIds, 0, _trailHistoryEntityIds.Length);
        Array.Clear(_trailHistoryHeads, 0, _trailHistoryHeads.Length);
        Array.Clear(_trailHistoryCounts, 0, _trailHistoryCounts.Length);
        Array.Clear(_trailNodes, 0, _trailNodes.Length);
        _trackedOrbCount = 0;
        _absorbedOrbCount = 0;
        _currentSoulGeneration = 1;
        _lastAbsorbedSpeciesId = 0;
        _latestKillAbsorbEvent = default;
        _hasPendingKillAbsorbEvent = false;

        ClearRespawnState();
        _initialized = true;
    }

    /// <summary>
    /// REQ-ORB-08: Resets the 40 m leap/acquisition origin when possessing a new host.
    /// Also triggers <c>PrimaryHostLock</c> confirmation if re-possessing an auto-ejected host (REQ-ORB-09).
    /// </summary>
    public void OnHostPossessed(ulong hostEntityId, int hostSlot, ushort speciesId, Vector3 hostPosition, ulong microTick)
    {
        _leapOrigin = hostPosition;
        _distanceFromLeapOriginM = 0.0f;
        _hostlessSecondsElapsed = 0.0f;
        _fastForwardElapsedHours = 0.0f;
        _fastForwardElapsedYears = 0.0f;
        _skyTimelinePullTriggered = false;
        _mode = TimelineControlMode.EmbodiedInWorld;

        _currentHostEntityId = hostEntityId;
        _currentHostSlot = hostSlot;
        _hostSecondsElapsed = 0.0f;
        _isPrimaryHostLocked = false;
        _pendingAutoEjectAction = false;

        RegisterReincarnationBody(hostEntityId, hostSlot, speciesId, hostPosition, wasDead: false);

        if (_lastAutoEjectedHostEntityId != 0 && hostEntityId == _lastAutoEjectedHostEntityId)
        {
            _hostLockPhase = HostLockPhase.PrimaryHostLockConfirmPending;
            _stayAsHostPromptSecondsLeft = _settings.HostLockPromptWindowSec;
        }
        else
        {
            _hostLockPhase = HostLockPhase.InHostCountdown;
            _stayAsHostPromptSecondsLeft = 0.0f;
        }
    }

    /// <summary>
    /// Registers a dead or living player reincarnation body so any future resurrection
    /// immediately triggers <c>ResurrectionRip</c> (<c>RipBackToReincarnation</c>, REQ-ORB-09).
    /// </summary>
    public void RegisterReincarnationBody(ulong entityId, int slotIndex, ushort speciesId, Vector3 position, bool wasDead)
    {
        if (entityId == 0) return;

        for (int i = 0; i < _reincarnationCount; i++)
        {
            if (_reincarnations[i].EntityId == entityId)
            {
                _reincarnations[i].SlotIndex = slotIndex;
                _reincarnations[i].SpeciesId = speciesId;
                _reincarnations[i].Position = position;
                _reincarnations[i].WasDead = wasDead;
                _reincarnations[i].IsActive = true;
                return;
            }
        }

        int writeIdx = _reincarnationCount < MaxTrackedReincarnations
            ? _reincarnationCount++
            : _reincarnationWriteCursor;
        _reincarnationWriteCursor = (_reincarnationWriteCursor + 1) % MaxTrackedReincarnations;

        _reincarnations[writeIdx] = new ReincarnationBodyRecord
        {
            EntityId = entityId,
            SlotIndex = slotIndex,
            SpeciesId = speciesId,
            Position = position,
            IncarnationIndex = _currentSoulGeneration,
            WasDead = wasDead,
            IsActive = true
        };
    }

    /// <summary>REQ-ORB-09: Player selects "Stay as host" on the 40-min popup or confirms PrimaryHostLock.</summary>
    public bool ChooseStayAsHost()
    {
        if (_hostLockPhase is HostLockPhase.StayAsHostPromptPending or HostLockPhase.PrimaryHostLockConfirmPending or HostLockPhase.InHostCountdown)
        {
            _hostLockPhase = HostLockPhase.LockedAsPrimaryHost;
            _isPrimaryHostLocked = true;
            _stayAsHostPromptSecondsLeft = 0.0f;
            _pendingAutoEjectAction = false;
            return true;
        }
        return false;
    }

    /// <summary>REQ-ORB-09: Player accepts or declines the "primary host" lock-in confirmation after re-possessing an ejected host.</summary>
    public bool ConfirmPrimaryHostLock(bool acceptLock)
    {
        if (_hostLockPhase != HostLockPhase.PrimaryHostLockConfirmPending &&
            _hostLockPhase != HostLockPhase.StayAsHostPromptPending)
        {
            return false;
        }

        if (acceptLock)
        {
            return ChooseStayAsHost();
        }

        TriggerAutoEject();
        return true;
    }

    /// <summary>Consumes a pending auto-eject action so MainWorld can release the host body back to spirit/orb seeking.</summary>
    public bool TryConsumeAutoEject(out ulong ejectedHostEntityId, out int ejectedHostSlot)
    {
        if (!_pendingAutoEjectAction)
        {
            ejectedHostEntityId = 0;
            ejectedHostSlot = -1;
            return false;
        }

        _pendingAutoEjectAction = false;
        ejectedHostEntityId = _lastAutoEjectedHostEntityId;
        ejectedHostSlot = _currentHostSlot;
        _currentHostEntityId = 0;
        _currentHostSlot = -1;
        return true;
    }

    /// <summary>Consumes a pending Resurrection Rip event (REQ-ORB-09) so MainWorld immediately rips the player back into the revived body.</summary>
    public bool TryConsumeResurrectionRip(out ulong entityId, out int slotIndex, out Vector3 position)
    {
        if (!_resurrectionRipTriggered)
        {
            entityId = 0;
            slotIndex = -1;
            position = Vector3.Zero;
            return false;
        }

        _resurrectionRipTriggered = false;
        entityId = _resurrectionRipEntityId;
        slotIndex = _resurrectionRipSlot;
        position = _resurrectionRipPosition;
        return true;
    }

    /// <summary>
    /// REQ-ORB-10: Player kills a creature/humanoid and absorbs its orb as a newer incarnation of the player's First Soul.
    /// Zero heap allocations.
    /// </summary>
    public void RecordKillAbsorbOrb(ulong victimEntityId, ushort victimSpeciesId, Vector3 killPosition, ulong microTick)
    {
        _absorbedOrbCount++;
        _currentSoulGeneration++;
        _lastAbsorbedSpeciesId = victimSpeciesId;
        _latestKillAbsorbEvent = new KillAbsorbOrbEvent
        {
            VictimEntityId = victimEntityId,
            VictimSpeciesId = victimSpeciesId,
            NewerIncarnationIndex = _currentSoulGeneration,
            AbsorbPosition = killPosition,
            Tick = microTick
        };
        _hasPendingKillAbsorbEvent = true;

        RegisterReincarnationBody(victimEntityId, -1, victimSpeciesId, killPosition, wasDead: true);
    }

    public bool TryDequeueKillAbsorbEvent(out KillAbsorbOrbEvent evt)
    {
        if (!_hasPendingKillAbsorbEvent)
        {
            evt = default;
            return false;
        }
        evt = _latestKillAbsorbEvent;
        _hasPendingKillAbsorbEvent = false;
        return true;
    }

    /// <summary>
    /// REQ-ORB-11: Selects a Timeline Respawn mode from the Sky Timeline Screen:
    /// - <see cref="TimelineRespawnMode.Baby"/>: Starts AI age-up slideshow until playable age.
    /// - <see cref="TimelineRespawnMode.ExistingCharacter"/>: Spawns in 3rd-person showing live thought dialog; Spacebar snaps to 1st-person, blacks out, collapses &amp; wakes with RememberEverything.
    /// - <see cref="TimelineRespawnMode.ForgetEverything"/>: Erases memories and drops player into a random 18-year-old (including rare/unseen species).
    /// </summary>
    public void SelectTimelineRespawnMode(
        TimelineRespawnMode mode,
        ulong microTick,
        ReadOnlySpan<TrackedOrbEntityInput> existingCandidates)
    {
        ClearRespawnState();
        _activeRespawnMode = mode;
        _timelineScreenOpen = false;
        _skyTimelinePullTriggered = false;

        switch (mode)
        {
            case TimelineRespawnMode.Baby:
                _mode = TimelineControlMode.AwaitingBirthSlideshow;
                _birthSlideshowRequested = true;
                _respawnSpawnAgeYears = 0.0f;
                break;

            case TimelineRespawnMode.ExistingCharacter:
                _mode = TimelineControlMode.ExistingCharThirdPersonPreview;
                _existingCharThirdPersonActive = true;
                SelectExistingCharacterPreview(microTick, existingCandidates);
                break;

            case TimelineRespawnMode.ForgetEverything:
                _mode = TimelineControlMode.ForgetEverythingAwakened;
                _forgetEverythingTriggered = true;
                _memoriesErased = true;
                _absorbedOrbCount = 0;
                _currentSoulGeneration = 1;
                _reincarnationCount = 0;
                _reincarnationWriteCursor = 0;
                Array.Clear(_reincarnations, 0, _reincarnations.Length);
                _respawnSpawnAgeYears = 18.0f;
                _forgetRespawnSpecies = RollForgetEverythingSpecies(microTick);
                break;
        }
    }

    /// <summary>
    /// REQ-ORB-11: Player presses Spacebar while in Existing Character 3rd-person thought preview.
    /// Snaps to 1st-person, initiates blackout and collapse, and wakes with RememberEverything.
    /// </summary>
    public bool TriggerExistingCharacterSpacebarAwaken()
    {
        if (_mode != TimelineControlMode.ExistingCharThirdPersonPreview)
        {
            return false;
        }

        _mode = TimelineControlMode.ExistingCharBlackoutCollapse;
        _existingCharThirdPersonActive = false;
        _existingCharSnapFirstPerson = true;
        _blackoutActive = true;
        _blackoutElapsedSec = 0.0f;
        _blackoutAlpha01 = 1.0f;
        _collapseActive = true;
        return true;
    }

    /// <summary>
    /// Forces SkyTimelinePull (e.g. from true death or Command Chat testing).
    /// </summary>
    public void EnterSkyTimelineScreen()
    {
        _skyTimelinePullTriggered = true;
        _timelineScreenOpen = true;
        _mode = TimelineControlMode.SkyTimelinePull;
    }

    /// <summary>
    /// Executes one deterministic 60 Hz simulation step for REQ-ORB-08..11.
    /// Zero heap allocations.
    /// </summary>
    public void StepMicroTick(
        ulong microTick,
        in TimelineAndHostLockTickInput input,
        ReadOnlySpan<TrackedOrbEntityInput> entities)
    {
        if (!_initialized)
        {
            Reset(0x3249654F4F44954UL, input.OrbPosition);
        }

        // 1. REQ-ORB-10: Update First-Soul per-entity orbs and Red -> Pinky-Purple -> Blue trails.
        UpdateEntityOrbsAndTrails(microTick, in input, entities);

        // 2. REQ-ORB-09: Detect if any previously dead reincarnation body was resurrected -> ResurrectionRip!
        if (CheckForResurrectionRip(entities))
        {
            return;
        }

        // 3. REQ-ORB-11: Step active Timeline Respawn sub-states (ExistingCharacter blackout/collapse).
        if (_mode == TimelineControlMode.ExistingCharThirdPersonPreview)
        {
            if (input.SpacebarPressed)
            {
                TriggerExistingCharacterSpacebarAwaken();
            }
            return;
        }

        if (_mode == TimelineControlMode.ExistingCharBlackoutCollapse)
        {
            StepExistingCharacterBlackout();
            return;
        }

        if (_mode == TimelineControlMode.SkyTimelinePull)
        {
            _timelineScreenOpen = true;
            return;
        }

        // 4. Active Host branch (REQ-ORB-08 leap origin sync + REQ-ORB-09 40-min HostLockSec / StayAsHost).
        if (input.HasActiveHost && !input.IsTrueDead)
        {
            if (_currentHostEntityId != input.ActiveHostEntityId && input.ActiveHostEntityId != 0)
            {
                OnHostPossessed(
                    input.ActiveHostEntityId,
                    input.ActiveHostSlot,
                    input.ActiveHostSpeciesId,
                    input.ActiveHostPosition,
                    microTick);
            }

            _leapOrigin = input.ActiveHostPosition;
            _distanceFromLeapOriginM = Vector3.Distance(input.OrbPosition, _leapOrigin);
            _hostlessSecondsElapsed = 0.0f;
            _fastForwardElapsedHours = 0.0f;
            _fastForwardElapsedYears = 0.0f;
            _mode = TimelineControlMode.EmbodiedInWorld;

            StepHostLockInTimer();
            return;
        }

        // 5. True death opens Sky Timeline Screen unless player is already respawning.
        if (input.IsTrueDead && _mode is not (TimelineControlMode.AwaitingBirthSlideshow or TimelineControlMode.ForgetEverythingAwakened))
        {
            EnterSkyTimelineScreen();
            return;
        }

        // 6. Hostless / Death-Seeking branch (REQ-ORB-08):
        //    - Count conscious living candidates within LeapRadiusM (40 m).
        //    - HardLeashM (60 m) or HostlessTimeout (40 min) pulls player to Sky Timeline Screen.
        //    - Empty radius (< 1 candidate within LeapRadiusM) enters 2.5D Commander Mode fast-forward (1 h .. 2,000 y).
        if (input.IsHostlessSeeking)
        {
            _distanceFromLeapOriginM = Vector3.Distance(input.OrbPosition, _leapOrigin);
            _candidatesInLeapRadius = CountCandidatesWithinRadius(_leapOrigin, _settings.LeapRadiusM, entities);

            if (_distanceFromLeapOriginM >= _settings.HardLeashM)
            {
                EnterSkyTimelineScreen();
                return;
            }

            if (_candidatesInLeapRadius == 0)
            {
                _mode = TimelineControlMode.Commander25DFastForward;
                _acceleratedWorldTicksTotal += _settings.FastForwardTicksPerFrame;
                float addedSeconds = _settings.FastForwardTicksPerFrame * TimelineAndHostLockSettings.FixedDeltaSeconds;
                _fastForwardElapsedHours += addedSeconds / TimelineAndHostLockSettings.SecondsPerHour;
                _fastForwardElapsedYears += addedSeconds / TimelineAndHostLockSettings.SecondsPerYear;
                _hostlessSecondsElapsed += TimelineAndHostLockSettings.FixedDeltaSeconds;

                if (_fastForwardElapsedYears >= _settings.FastForwardMaxYears ||
                    _hostlessSecondsElapsed >= _settings.HostlessTimeoutSeconds)
                {
                    EnterSkyTimelineScreen();
                }
            }
            else
            {
                _mode = TimelineControlMode.SeekingWithinLeapRadius;
                _hostlessSecondsElapsed += TimelineAndHostLockSettings.FixedDeltaSeconds;
                if (_hostlessSecondsElapsed >= _settings.HostlessTimeoutSeconds)
                {
                    EnterSkyTimelineScreen();
                }
            }
        }
        else
        {
            _mode = TimelineControlMode.EmbodiedInWorld;
            _distanceFromLeapOriginM = Vector3.Distance(input.OrbPosition, _leapOrigin);
        }
    }

    /// <summary>
    /// Copies the complete state, per-entity orbs, and Red-to-Blue trails into a pre-allocated
    /// <see cref="TimelineAndHostLockSnapshotFrame"/> for lock-free <see cref="Chimera.Core.Presentation.DoubleBufferedSnapshot{T}"/>.
    /// Zero heap allocations.
    /// </summary>
    public void CopySnapshotTo(TimelineAndHostLockSnapshotFrame dest, ulong microTick)
    {
        dest.Data = new TimelineAndHostLockSnapshot
        {
            MicroTick = microTick,
            AcceleratedWorldTicksTotal = _acceleratedWorldTicksTotal,
            Mode = _mode,
            HostLockPhase = _hostLockPhase,
            ActiveRespawnMode = _activeRespawnMode,

            LeapOrigin = _leapOrigin,
            LeapRadiusM = _settings.LeapRadiusM,
            HardLeashM = _settings.HardLeashM,
            DistanceFromLeapOriginM = _distanceFromLeapOriginM,
            HostlessSecondsElapsed = _hostlessSecondsElapsed,
            HostlessTimeoutSeconds = _settings.HostlessTimeoutSeconds,
            CandidatesInLeapRadius = _candidatesInLeapRadius,
            IsCommander25DModeActive = _mode == TimelineControlMode.Commander25DFastForward,
            EmptyRadiusFastForwardActive = _mode == TimelineControlMode.Commander25DFastForward,
            FastForwardElapsedHours = _fastForwardElapsedHours,
            FastForwardElapsedYears = _fastForwardElapsedYears,
            SkyTimelinePullTriggered = _skyTimelinePullTriggered,

            CurrentHostEntityId = _currentHostEntityId,
            CurrentHostSlot = _currentHostSlot,
            HostSecondsElapsed = _hostSecondsElapsed,
            HostLockSec = _settings.HostLockSec,
            StayAsHostPromptSecondsLeft = _stayAsHostPromptSecondsLeft,
            StayAsHostPopupVisible = _hostLockPhase == HostLockPhase.StayAsHostPromptPending,
            PrimaryHostLockPromptVisible = _hostLockPhase == HostLockPhase.PrimaryHostLockConfirmPending,
            IsPrimaryHostLocked = _isPrimaryHostLocked,
            AutoEjectPending = _pendingAutoEjectAction,
            ResurrectionRipTriggered = _resurrectionRipTriggered,
            ResurrectionRipEntityId = _resurrectionRipEntityId,
            ResurrectionRipSlot = _resurrectionRipSlot,
            ResurrectionRipPosition = _resurrectionRipPosition,
            ResurrectionRipCount = _resurrectionRipCount,

            FirstSoulLoreActive = true,
            TrackedOrbCount = _trackedOrbCount,
            AbsorbedOrbCount = _absorbedOrbCount,
            CurrentSoulGeneration = _currentSoulGeneration,
            LastAbsorbedSpeciesId = _lastAbsorbedSpeciesId,

            TimelineScreenOpen = _timelineScreenOpen,
            BirthSlideshowRequested = _birthSlideshowRequested,
            ExistingCharThirdPersonActive = _existingCharThirdPersonActive,
            ExistingCharSnapFirstPerson = _existingCharSnapFirstPerson,
            BlackoutActive = _blackoutActive,
            BlackoutAlpha01 = _blackoutAlpha01,
            CollapseActive = _collapseActive,
            RememberEverythingAwakened = _rememberEverythingAwakened,
            ForgetEverythingTriggered = _forgetEverythingTriggered,
            MemoriesErased = _memoriesErased,
            ForgetRespawnSpecies = _forgetRespawnSpecies,
            RespawnSpawnAgeYears = _respawnSpawnAgeYears,
            LivePreviewThought = _livePreviewThought,
            RespawnTargetEntityId = _respawnTargetEntityId,
            RespawnTargetPosition = _respawnTargetPosition
        };

        int orbCount = Math.Min(_trackedOrbCount, dest.Orbs.Length);
        Array.Copy(_orbRecords, dest.Orbs, orbCount);
        if (orbCount < dest.Orbs.Length)
        {
            Array.Clear(dest.Orbs, orbCount, dest.Orbs.Length - orbCount);
        }

        int trailCount = Math.Min(_trailNodes.Length, dest.TrailNodes.Length);
        Array.Copy(_trailNodes, dest.TrailNodes, trailCount);
    }

    private void StepHostLockInTimer()
    {
        if (_isPrimaryHostLocked || _hostLockPhase == HostLockPhase.LockedAsPrimaryHost)
        {
            return;
        }

        if (_hostLockPhase == HostLockPhase.InHostCountdown)
        {
            _hostSecondsElapsed += TimelineAndHostLockSettings.FixedDeltaSeconds;
            if (_hostSecondsElapsed >= _settings.HostLockSec)
            {
                _hostLockPhase = HostLockPhase.StayAsHostPromptPending;
                _stayAsHostPromptSecondsLeft = _settings.HostLockPromptWindowSec;
            }
        }
        else if (_hostLockPhase == HostLockPhase.StayAsHostPromptPending)
        {
            _stayAsHostPromptSecondsLeft -= TimelineAndHostLockSettings.FixedDeltaSeconds;
            if (_stayAsHostPromptSecondsLeft <= 0.0f)
            {
                TriggerAutoEject();
            }
        }
    }

    private void TriggerAutoEject()
    {
        _lastAutoEjectedHostEntityId = _currentHostEntityId;
        _hostLockPhase = HostLockPhase.AutoEjected;
        _stayAsHostPromptSecondsLeft = 0.0f;
        _isPrimaryHostLocked = false;
        _pendingAutoEjectAction = true;
    }

    private bool CheckForResurrectionRip(ReadOnlySpan<TrackedOrbEntityInput> entities)
    {
        for (int r = 0; r < _reincarnationCount; r++)
        {
            ref ReincarnationBodyRecord rec = ref _reincarnations[r];
            if (!rec.IsActive) continue;

            for (int e = 0; e < entities.Length; e++)
            {
                ref readonly TrackedOrbEntityInput ent = ref entities[e];
                if (ent.EntityId != rec.EntityId) continue;

                rec.Position = ent.Position;
                if (rec.WasDead && ent.IsAlive)
                {
                    // Resurrection Rip (REQ-ORB-09): immediately rip player back into the revived reincarnation!
                    rec.WasDead = false;
                    _resurrectionRipTriggered = true;
                    _resurrectionRipEntityId = ent.EntityId;
                    _resurrectionRipSlot = ent.SlotIndex;
                    _resurrectionRipPosition = ent.Position;
                    _resurrectionRipCount++;

                    _leapOrigin = ent.Position;
                    _hostlessSecondsElapsed = 0.0f;
                    _skyTimelinePullTriggered = false;
                    _timelineScreenOpen = false;
                    _mode = TimelineControlMode.EmbodiedInWorld;
                    return true;
                }

                if (!ent.IsAlive)
                {
                    rec.WasDead = true;
                }
                break;
            }
        }
        return false;
    }

    private void UpdateEntityOrbsAndTrails(
        ulong microTick,
        in TimelineAndHostLockTickInput input,
        ReadOnlySpan<TrackedOrbEntityInput> entities)
    {
        int count = Math.Min(entities.Length, TimelineAndHostLockSnapshotFrame.MaxTrackedOrbs);
        _trackedOrbCount = count;

        int trailBudgetPerOrb = Math.Clamp(_settings.SoulTrailHistorySamples, 4, TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb);
        int pastNodesCount = Math.Min(MaxTrailHistoryRing, Math.Max(2, (trailBudgetPerOrb - 1) / 2));
        int futureNodesCount = Math.Max(2, trailBudgetPerOrb - 1 - pastNodesCount);
        float predDtStep = _settings.SoulTrailPredictionSeconds / futureNodesCount;

        bool recordHistoryTick = (microTick % 12UL) == 0UL;

        for (int i = 0; i < count; i++)
        {
            ref readonly TrackedOrbEntityInput ent = ref entities[i];
            Vector3 orbPos = ent.IsPlayerControlled
                ? input.OrbPosition
                : ent.Position + new Vector3(
                    0.45f * MathF.Cos((microTick * 0.04f) + i),
                    1.65f + (0.12f * MathF.Sin((microTick * 0.07f) + i)),
                    0.45f * MathF.Sin((microTick * 0.04f) + i));

            Vector3 velocity = ent.Velocity;
            if (velocity.LengthSquared() < 0.01f)
            {
                velocity = new Vector3(MathF.Sin(ent.HeadingRadians), 0.0f, MathF.Cos(ent.HeadingRadians)) * 1.4f;
            }
            Vector3 predictedPos = orbPos + (velocity * _settings.SoulTrailPredictionSeconds);

            // First-Soul Lore (REQ-ORB-10):
            // Every creature/humanoid has an orb. Only the player sees the player's own orb/trails
            // (and everyone else sees the player's First-Soul orb).
            bool isPlayer = ent.IsPlayerControlled;
            _orbRecords[i] = new EntityOrbRecord
            {
                EntityId = ent.EntityId,
                SlotIndex = ent.SlotIndex,
                SpeciesId = ent.SpeciesId,
                OrbPosition = orbPos,
                EntityPosition = ent.Position,
                PredictedFuturePosition = predictedPos,
                IsPlayerFirstSoulOrb = isPlayer,
                VisibleToPlayer = isPlayer,
                VisibleToWorldObservers = isPlayer,
                IsAlive = ent.IsAlive,
                IncarnationIndex = isPlayer ? _currentSoulGeneration : 1U
            };

            // Reset history ring if entity slot changed
            int ringBase = i * MaxTrailHistoryRing;
            if (_trailHistoryEntityIds[i] != ent.EntityId)
            {
                _trailHistoryEntityIds[i] = ent.EntityId;
                _trailHistoryHeads[i] = 0;
                _trailHistoryCounts[i] = 0;
            }

            if (_trailHistoryCounts[i] == 0 || recordHistoryTick)
            {
                byte head = _trailHistoryHeads[i];
                _trailHistoryPositions[ringBase + head] = orbPos;
                _trailHistoryHeads[i] = (byte)((head + 1) % MaxTrailHistoryRing);
                if (_trailHistoryCounts[i] < MaxTrailHistoryRing)
                {
                    _trailHistoryCounts[i]++;
                }
            }

            // Populate Red (past) -> Pinky-Purple (present host) -> Blue (predicted future) trail nodes
            int nodeBase = i * TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb;
            int histAvail = _trailHistoryCounts[i];
            int writeOffset = 0;

            for (int p = pastNodesCount - 1; p >= 0 && writeOffset < TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb; p--)
            {
                float tPast = (float)(pastNodesCount - 1 - p) / Math.Max(1, pastNodesCount);
                float phase = tPast * 0.45f; // 0.0 (Red) -> 0.45
                Vector3 samplePos;
                if (histAvail > 0)
                {
                    int stepsBack = Math.Min(p + 1, histAvail);
                    int idx = (_trailHistoryHeads[i] - stepsBack + MaxTrailHistoryRing) % MaxTrailHistoryRing;
                    samplePos = _trailHistoryPositions[ringBase + idx];
                }
                else
                {
                    samplePos = orbPos - (velocity * ((p + 1) * 0.35f));
                }

                _trailNodes[nodeBase + writeOffset++] = new SoulTrailNode
                {
                    Position = samplePos,
                    ColorRgb = EvaluateRedToBlueTrailColor(phase),
                    Phase01 = phase,
                    RadiusM = 0.055f + (0.045f * tPast),
                    IsActive = ent.IsAlive
                };
            }

            // Present host node: Pinky-Purple (Phase01 = 0.5f)
            if (writeOffset < TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb)
            {
                _trailNodes[nodeBase + writeOffset++] = new SoulTrailNode
                {
                    Position = orbPos,
                    ColorRgb = EvaluateRedToBlueTrailColor(0.5f),
                    Phase01 = 0.5f,
                    RadiusM = 0.12f,
                    IsActive = ent.IsAlive
                };
            }

            // Predicted future path nodes: Pinky-Purple -> Blue (Phase01 = 0.55..1.0)
            for (int f = 1; f <= futureNodesCount && writeOffset < TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb; f++)
            {
                float tFut = (float)f / futureNodesCount;
                float phase = 0.5f + (0.5f * tFut);
                float curveYaw = (OrbRegenAndRescueEngine.DeterministicUnitFloat(_worldSeed, ent.EntityId ^ (ulong)f) - 0.5f) * 0.12f * tFut;
                Vector3 curvedVel = new(
                    velocity.X * MathF.Cos(curveYaw) - velocity.Z * MathF.Sin(curveYaw),
                    velocity.Y,
                    velocity.X * MathF.Sin(curveYaw) + velocity.Z * MathF.Cos(curveYaw));

                _trailNodes[nodeBase + writeOffset++] = new SoulTrailNode
                {
                    Position = orbPos + (curvedVel * (f * predDtStep)),
                    ColorRgb = EvaluateRedToBlueTrailColor(phase),
                    Phase01 = phase,
                    RadiusM = 0.10f - (0.045f * tFut),
                    IsActive = ent.IsAlive
                };
            }

            while (writeOffset < TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb)
            {
                _trailNodes[nodeBase + writeOffset++] = default;
            }
        }

        // Clear unused orb slots
        for (int i = count; i < TimelineAndHostLockSnapshotFrame.MaxTrackedOrbs; i++)
        {
            _orbRecords[i] = default;
            int nodeBase = i * TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb;
            for (int k = 0; k < TimelineAndHostLockSnapshotFrame.MaxTrailNodesPerOrb; k++)
            {
                _trailNodes[nodeBase + k] = default;
            }
        }
    }

    /// <summary>
    /// Smoothly blends Red (past/expiring, 0.0) -> Pinky-Purple (current host, 0.5) -> Blue (predicted future, 1.0).
    /// </summary>
    public static Vector3 EvaluateRedToBlueTrailColor(float phase01)
    {
        float p = Math.Clamp(phase01, 0.0f, 1.0f);
        if (p <= 0.5f)
        {
            float t = p * 2.0f;
            return new Vector3(
                TrailPastRedR + ((TrailPresentPinkPurpleR - TrailPastRedR) * t),
                TrailPastRedG + ((TrailPresentPinkPurpleG - TrailPastRedG) * t),
                TrailPastRedB + ((TrailPresentPinkPurpleB - TrailPastRedB) * t));
        }

        float u = (p - 0.5f) * 2.0f;
        return new Vector3(
            TrailPresentPinkPurpleR + ((TrailFutureBlueR - TrailPresentPinkPurpleR) * u),
            TrailPresentPinkPurpleG + ((TrailFutureBlueG - TrailPresentPinkPurpleG) * u),
            TrailPresentPinkPurpleB + ((TrailFutureBlueB - TrailPresentPinkPurpleB) * u));
    }

    private void StepExistingCharacterBlackout()
    {
        _blackoutElapsedSec += TimelineAndHostLockSettings.FixedDeltaSeconds;
        float duration = _settings.ExistingCharCollapseSec;
        float norm = Math.Clamp(_blackoutElapsedSec / duration, 0.0f, 1.0f);
        _blackoutAlpha01 = norm < 0.7f ? 1.0f : Math.Clamp(1.0f - ((norm - 0.7f) / 0.3f), 0.0f, 1.0f);

        if (_blackoutElapsedSec >= duration)
        {
            _blackoutActive = false;
            _blackoutAlpha01 = 0.0f;
            _collapseActive = false;
            _rememberEverythingAwakened = true;
            _memoriesErased = false;
            _mode = TimelineControlMode.EmbodiedInWorld;
        }
    }

    private void SelectExistingCharacterPreview(ulong microTick, ReadOnlySpan<TrackedOrbEntityInput> candidates)
    {
        _respawnTargetEntityId = 0;
        _respawnTargetPosition = _leapOrigin;

        if (candidates.Length > 0)
        {
            ulong pick = OrbRegenAndRescueEngine.Mix64(_worldSeed ^ microTick ^ 0x4558495354494E47UL) % (ulong)candidates.Length;
            for (int offset = 0; offset < candidates.Length; offset++)
            {
                int idx = ((int)pick + offset) % candidates.Length;
                if (candidates[idx].IsAlive)
                {
                    _respawnTargetEntityId = candidates[idx].EntityId;
                    _respawnTargetPosition = candidates[idx].Position;
                    break;
                }
            }
        }

        ulong thoughtIdx = OrbRegenAndRescueEngine.Mix64(_worldSeed ^ microTick ^ _respawnTargetEntityId) % (ulong)PreviewThoughtPool.Length;
        _livePreviewThought = PreviewThoughtPool[thoughtIdx];
    }

    private CreatureSpeciesId RollForgetEverythingSpecies(ulong microTick)
    {
        float roll = OrbRegenAndRescueEngine.DeterministicUnitFloat(_worldSeed, microTick ^ 0x464F52474554414CUL);
        if (roll < _settings.ForgetRandomRarityBias)
        {
            ulong idx = OrbRegenAndRescueEngine.Mix64(_worldSeed ^ microTick ^ 0x52415245UL) % (ulong)RareUnseenRespawnSpecies.Length;
            return RareUnseenRespawnSpecies[idx];
        }

        ulong stdIdx = OrbRegenAndRescueEngine.Mix64(_worldSeed ^ microTick ^ 0x535444UL) % (ulong)StandardRespawnSpecies.Length;
        return StandardRespawnSpecies[stdIdx];
    }

    private static int CountCandidatesWithinRadius(Vector3 origin, float radiusM, ReadOnlySpan<TrackedOrbEntityInput> entities)
    {
        float rSq = radiusM * radiusM;
        int count = 0;
        for (int i = 0; i < entities.Length; i++)
        {
            ref readonly TrackedOrbEntityInput ent = ref entities[i];
            if (!ent.IsAlive || !ent.IsConscious || ent.IsPlayerControlled) continue;
            if (Vector3.DistanceSquared(origin, ent.Position) <= rSq)
            {
                count++;
            }
        }
        return count;
    }

    private void ClearRespawnState()
    {
        _activeRespawnMode = TimelineRespawnMode.None;
        _timelineScreenOpen = false;
        _birthSlideshowRequested = false;
        _existingCharThirdPersonActive = false;
        _existingCharSnapFirstPerson = false;
        _blackoutActive = false;
        _blackoutElapsedSec = 0.0f;
        _blackoutAlpha01 = 0.0f;
        _collapseActive = false;
        _rememberEverythingAwakened = false;
        _forgetEverythingTriggered = false;
        _memoriesErased = false;
        _forgetRespawnSpecies = CreatureSpeciesId.None;
        _respawnSpawnAgeYears = 0.0f;
        _livePreviewThought = StagedThoughtDefId.None;
        _respawnTargetEntityId = 0;
        _respawnTargetPosition = Vector3.Zero;
    }
}
