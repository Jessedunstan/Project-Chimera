using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Combat;

public enum SessionPauseAuthority : byte
{
    SinglePlayer = 0,
    PrivateCoopHost = 1,
    PrivateCoopPeer = 2,
    PublicServer = 3,
}

public enum TurnModePauseState : byte
{
    RealTime = 0,
    PausedAwaitingAction = 1,
    ApproachingRange = 2,
    ExecutingAction = 3,
    Evading = 4,
    PlanningSimultaneous = 5,
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PartyPlanPreview
{
    public int PartySlot;
    public Vector3 StartPosition;
    public Vector3 PlannedPosition;
    public Vector3 ActionTargetPosition;
    public int ActionId;
    public byte IsConfirmed;
    public byte HasPlan;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TurnModeActionIntent
{
    public int ActorId;
    public int ActionId;
    public Vector3 ActorPosition;
    public Vector3 TargetPosition;
    public float EffectiveRangeMeters;
    public int CastDurationTicks;
    public byte IsValid;
}

/// <summary>
/// BG3-style minimum-distance approach solver (REQ-TURN-02).
/// Moves an actor only the minimum distance required to enter effective spell/attack range,
/// never walking onto a ranged target's exact tile.
/// </summary>
public static class MinimumAttackRangeApproach
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ApproachToEffectiveRange(
        Vector3 actorPos,
        Vector3 targetPos,
        float effectiveRangeMeters,
        out Vector3 stopPosition,
        out bool needsApproach)
    {
        float safeRange = MathF.Max(0.25f, effectiveRangeMeters);
        Vector3 delta = targetPos - actorPos;
        float dist = delta.Length();

        if (dist <= safeRange || dist <= 1e-5f)
        {
            stopPosition = actorPos;
            needsApproach = false;
            return 0.0f;
        }

        // Stop just inside effective range (95% of max range) so ranged attacks never walk onto target tile
        float desiredDistFromTarget = safeRange * 0.95f;
        float moveDistance = MathF.Max(0.0f, dist - desiredDistFromTarget);
        Vector3 dir = delta / dist;
        stopPosition = actorPos + dir * moveDistance;
        needsApproach = true;
        return moveDistance;
    }
}

/// <summary>
/// Pure C# Isometric Turn-Mode &amp; Co-op Pause Authority state machine (REQ-TURN-01..04).
/// Zero Godot references; deterministic 60Hz microTickIndex tracking.
/// </summary>
public sealed class IsometricTurnModeController
{
    public SessionPauseAuthority Authority { get; set; } = SessionPauseAuthority.SinglePlayer;
    public bool TurnModeEnabled { get; set; } = true;
    public float CoopTurnBubbleRadiusMeters { get; set; } = 36.0f;
    public int MaxPartySize { get; set; } = 4; // Configurable 1..6
    public bool InCombat { get; set; }
    public bool CombatSprintAlwaysActive => InCombat;

    public bool IsTurnPaused { get; private set; }
    public bool PauseEligible { get; private set; } = true;
    public bool ActiveTurnHeldByPeer { get; private set; }
    public int ActiveActorId { get; private set; }
    public ulong LastTransitionMicroTick { get; private set; }
    public TurnModePauseState State { get; private set; } = TurnModePauseState.RealTime;
    public Vector3 PendingApproachTarget { get; private set; }
    public int ActionTicksRemaining { get; private set; }
    public int EvadeTicksRemaining { get; private set; }
    public Vector3 EvadeDirection { get; private set; }
    public bool RoundReadyCuePending { get; private set; }

    private readonly PartyPlanPreview[] _partyPlans = new PartyPlanPreview[6];
    private int _activePartyCount = 1;

    public bool IsHostAuthoritative =>
        Authority == SessionPauseAuthority.SinglePlayer ||
        Authority == SessionPauseAuthority.PrivateCoopHost;

    /// <summary>
    /// Manual pause buttons are disabled on Public Servers and in Private Co-op (REQ-TURN-03).
    /// </summary>
    public bool CanManualPause => Authority == SessionPauseAuthority.SinglePlayer;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsWithinHostPauseBubble(Vector3 peerPos, Vector3 hostPos)
    {
        float r = MathF.Max(1.0f, CoopTurnBubbleRadiusMeters);
        return Vector3.DistanceSquared(peerPos, hostPos) <= (r * r);
    }

    public void BeginTurn(
        ulong microTickIndex,
        int activeActorId,
        Vector3 actorPos,
        Vector3 hostPos,
        bool isPeerTurn,
        bool peerConnected = true)
    {
        ActiveActorId = activeActorId;
        ActiveTurnHeldByPeer = isPeerTurn;
        LastTransitionMicroTick = microTickIndex;

        if (!TurnModeEnabled || Authority == SessionPauseAuthority.PublicServer)
        {
            PauseEligible = false;
            IsTurnPaused = false;
            State = TurnModePauseState.RealTime;
            return;
        }

        if (isPeerTurn && (!peerConnected || !IsWithinHostPauseBubble(actorPos, hostPos)))
        {
            // Distant or disconnected peers play in real time with hotkeys (REQ-TURN-04)
            PauseEligible = false;
            IsTurnPaused = false;
            State = TurnModePauseState.RealTime;
            return;
        }

        PauseEligible = true;
        IsTurnPaused = true;
        State = TurnModePauseState.PausedAwaitingAction;
    }

    /// <summary>
    /// Clicking a spell/attack on an actionable area immediately un-pauses the simulation
    /// and computes the minimum-distance approach stop position (REQ-TURN-01, REQ-TURN-02).
    /// </summary>
    public bool AutoUnpauseOnAction(
        ulong microTickIndex,
        in TurnModeActionIntent intent,
        out Vector3 stopPosition,
        out bool needsApproach)
    {
        if (intent.IsValid == 0)
        {
            stopPosition = intent.ActorPosition;
            needsApproach = false;
            return false;
        }

        MinimumAttackRangeApproach.ApproachToEffectiveRange(
            intent.ActorPosition,
            intent.TargetPosition,
            intent.EffectiveRangeMeters,
            out stopPosition,
            out needsApproach);

        PendingApproachTarget = stopPosition;
        ActionTicksRemaining = Math.Max(1, intent.CastDurationTicks);
        IsTurnPaused = false;
        LastTransitionMicroTick = microTickIndex;
        State = needsApproach ? TurnModePauseState.ApproachingRange : TurnModePauseState.ExecutingAction;
        return true;
    }

    /// <summary>
    /// Pressing Spacebar during an active/multi-turn cast or attack cancels the attack
    /// and immediately triggers an evade/dodge-dive in the WASD movement direction.
    /// </summary>
    public bool CancelActionAndTriggerEvade(ulong microTickIndex, Vector3 wasdDirection, int evadeTickCost = 18)
    {
        if (State != TurnModePauseState.ExecutingAction && State != TurnModePauseState.ApproachingRange && ActionTicksRemaining <= 0)
        {
            return false;
        }

        float lenSq = wasdDirection.LengthSquared();
        EvadeDirection = lenSq > 1e-6f ? wasdDirection / MathF.Sqrt(lenSq) : Vector3.UnitZ;
        ActionTicksRemaining = 0;
        EvadeTicksRemaining = Math.Max(1, evadeTickCost);
        IsTurnPaused = false;
        LastTransitionMicroTick = microTickIndex;
        State = TurnModePauseState.Evading;
        return true;
    }

    /// <summary>
    /// Simultaneous party planning: begins all party members' turns at the same time (max 4..6).
    /// </summary>
    public void BeginSimultaneousPartyPlan(ulong microTickIndex, int partyMemberCount)
    {
        int clampedMax = Math.Clamp(MaxPartySize, 1, 6);
        _activePartyCount = Math.Clamp(partyMemberCount, 1, clampedMax);
        RoundReadyCuePending = false;
        for (int i = 0; i < _activePartyCount; i++)
        {
            _partyPlans[i] = new PartyPlanPreview { PartySlot = i };
        }

        IsTurnPaused = TurnModeEnabled && Authority != SessionPauseAuthority.PublicServer;
        LastTransitionMicroTick = microTickIndex;
        State = IsTurnPaused ? TurnModePauseState.PlanningSimultaneous : TurnModePauseState.RealTime;
    }

    public void SetPartyMemberPlanPreview(int partySlot, in PartyPlanPreview preview)
    {
        if ((uint)partySlot >= (uint)_activePartyCount) return;
        _partyPlans[partySlot] = preview;
        _partyPlans[partySlot].PartySlot = partySlot;
        _partyPlans[partySlot].HasPlan = 1;
    }

    public PartyPlanPreview GetPartyMemberPlanPreview(int partySlot) =>
        (uint)partySlot < (uint)_activePartyCount ? _partyPlans[partySlot] : default;

    /// <summary>
    /// Spacebar confirms a party member's planned turn. When all active party members confirm,
    /// triggers the round-ready audio cue and unpauses to execute the round simultaneously.
    /// </summary>
    public bool ConfirmPartyMemberTurn(ulong microTickIndex, int partySlot)
    {
        if ((uint)partySlot >= (uint)_activePartyCount) return false;
        _partyPlans[partySlot].IsConfirmed = 1;

        for (int i = 0; i < _activePartyCount; i++)
        {
            if (_partyPlans[i].IsConfirmed == 0)
            {
                return false;
            }
        }

        RoundReadyCuePending = true;
        IsTurnPaused = false;
        LastTransitionMicroTick = microTickIndex;
        State = TurnModePauseState.ExecutingAction;
        return true;
    }

    public void ConsumeRoundReadyCue() => RoundReadyCuePending = false;

    /// <summary>
    /// Relative-tick enemy progression: enemies only tick when the player is ticking
    /// (moving, casting, or evading), advancing proportionally to their movement speed.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool StepRelativeCombatTick(
        bool playerIsTicking,
        float enemySpeedMps,
        float dt,
        ref Vector3 enemyPos,
        Vector3 enemyTargetPos)
    {
        if (!playerIsTicking) return false;

        Vector3 delta = enemyTargetPos - enemyPos;
        float dist = delta.Length();
        if (dist <= 1e-4f) return true;

        float step = MathF.Min(dist, MathF.Max(0.0f, enemySpeedMps) * Math.Clamp(dt, 1e-4f, 0.05f));
        enemyPos += (delta / dist) * step;
        return true;
    }

    /// <summary>
    /// Enforces the bubble-exit / disconnect failsafe in Private Co-op (REQ-TURN-04).
    /// </summary>
    public void UpdateCoopPeerBubble(ulong microTickIndex, Vector3 activePeerPos, Vector3 hostPos, bool peerConnected)
    {
        if (!IsTurnPaused || !ActiveTurnHeldByPeer)
        {
            return;
        }

        if (!peerConnected || !IsWithinHostPauseBubble(activePeerPos, hostPos))
        {
            PauseEligible = false;
            IsTurnPaused = false;
            ActiveTurnHeldByPeer = false;
            LastTransitionMicroTick = microTickIndex;
            State = TurnModePauseState.RealTime;
        }
    }

    /// <summary>
    /// Host failsafe override to force-unpause if a peer stalls or disconnects (REQ-TURN-03).
    /// </summary>
    public bool HostForceUnpause(ulong microTickIndex)
    {
        if (!IsHostAuthoritative)
        {
            return false;
        }

        IsTurnPaused = false;
        ActiveTurnHeldByPeer = false;
        LastTransitionMicroTick = microTickIndex;
        State = TurnModePauseState.RealTime;
        return true;
    }
}
