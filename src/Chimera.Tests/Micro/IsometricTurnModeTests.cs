using System;
using System.Numerics;
using Chimera.Core.Micro.Combat;
using Xunit;

namespace Chimera.Tests.Micro;

/// <summary>
/// Behavioral tests for REQ-TURN-01..05:
/// - Isometric turn-mode pause &amp; immediate auto-unpause on action click.
/// - BG3 minimum-distance approach solver (never walking onto ranged target tile).
/// - Co-op Host authority, Host failsafe unpause, and public-server hotkey-only mode.
/// - Proximity-gated Co-op pause bubble &amp; bubble-exit/disconnect auto-release.
/// </summary>
public sealed class IsometricTurnModeTests
{
    [Fact]
    public void BeginTurn_And_AutoUnpauseOnAction_PausesThenImmediatelyUnpauses()
    {
        var controller = new IsometricTurnModeController
        {
            Authority = SessionPauseAuthority.SinglePlayer,
            TurnModeEnabled = true,
        };

        controller.BeginTurn(100UL, activeActorId: 1, Vector3.Zero, Vector3.Zero, isPeerTurn: false);
        Assert.True(controller.IsTurnPaused);
        Assert.Equal(TurnModePauseState.PausedAwaitingAction, controller.State);

        var intent = new TurnModeActionIntent
        {
            ActorId = 1,
            ActionId = 42,
            ActorPosition = new Vector3(0.0f, 0.0f, 0.0f),
            TargetPosition = new Vector3(6.0f, 0.0f, 0.0f),
            EffectiveRangeMeters = 8.0f,
            IsValid = 1,
        };

        bool ok = controller.AutoUnpauseOnAction(101UL, in intent, out Vector3 stopPos, out bool needsApproach);
        Assert.True(ok);
        Assert.False(controller.IsTurnPaused);
        Assert.False(needsApproach);
        Assert.Equal(Vector3.Zero, stopPos);
        Assert.Equal(TurnModePauseState.ExecutingAction, controller.State);
    }

    [Fact]
    public void MinimumAttackRangeApproach_MovesMinimumDistanceWithoutSteppingOntoRangedTarget()
    {
        Vector3 actor = new(0.0f, 0.0f, 0.0f);
        Vector3 target = new(20.0f, 0.0f, 0.0f);
        float range = 10.0f;

        float moveDist = MinimumAttackRangeApproach.ApproachToEffectiveRange(actor, target, range, out Vector3 stopPos, out bool needsApproach);

        Assert.True(needsApproach);
        Assert.InRange(moveDist, 10.4f, 10.6f); // 20 - (10 * 0.95) = 10.5m
        Assert.InRange(Vector3.Distance(stopPos, target), 9.4f, 9.6f);

        // Zero-allocation check
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            _ = MinimumAttackRangeApproach.ApproachToEffectiveRange(actor, target, range, out _, out _);
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
    }

    [Fact]
    public void CoopAndPublicServer_DisableManualPause_And_HostForceUnpauseWorks()
    {
        var publicServer = new IsometricTurnModeController { Authority = SessionPauseAuthority.PublicServer };
        publicServer.BeginTurn(10UL, 1, Vector3.Zero, Vector3.Zero, isPeerTurn: false);
        Assert.False(publicServer.CanManualPause);
        Assert.False(publicServer.IsTurnPaused);

        var coopHost = new IsometricTurnModeController { Authority = SessionPauseAuthority.PrivateCoopHost };
        Assert.False(coopHost.CanManualPause);
        Assert.True(coopHost.IsHostAuthoritative);

        coopHost.BeginTurn(20UL, 2, new Vector3(5.0f, 0.0f, 0.0f), Vector3.Zero, isPeerTurn: true, peerConnected: true);
        Assert.True(coopHost.IsTurnPaused);

        Assert.True(coopHost.HostForceUnpause(21UL));
        Assert.False(coopHost.IsTurnPaused);
        Assert.Equal(TurnModePauseState.RealTime, coopHost.State);

        var coopPeer = new IsometricTurnModeController { Authority = SessionPauseAuthority.PrivateCoopPeer };
        Assert.False(coopPeer.CanManualPause);
        Assert.False(coopPeer.IsHostAuthoritative);
        Assert.False(coopPeer.HostForceUnpause(22UL));
    }

    [Fact]
    public void CoopTurnBubble_DisablesPauseOutsideRadius_And_AutoReleasesOnExit()
    {
        var hostController = new IsometricTurnModeController
        {
            Authority = SessionPauseAuthority.PrivateCoopHost,
            CoopTurnBubbleRadiusMeters = 30.0f,
        };

        Vector3 hostPos = Vector3.Zero;
        Vector3 distantPeer = new(50.0f, 0.0f, 0.0f);
        Vector3 nearbyPeer = new(12.0f, 0.0f, 0.0f);

        // Distant peer outside bubble -> no pause
        hostController.BeginTurn(50UL, 3, distantPeer, hostPos, isPeerTurn: true, peerConnected: true);
        Assert.False(hostController.PauseEligible);
        Assert.False(hostController.IsTurnPaused);

        // Nearby peer inside bubble -> pauses, then exits bubble -> auto-releases pause
        hostController.BeginTurn(60UL, 3, nearbyPeer, hostPos, isPeerTurn: true, peerConnected: true);
        Assert.True(hostController.PauseEligible);
        Assert.True(hostController.IsTurnPaused);

        hostController.UpdateCoopPeerBubble(61UL, distantPeer, hostPos, peerConnected: true);
        Assert.False(hostController.IsTurnPaused);
        Assert.Equal(TurnModePauseState.RealTime, hostController.State);
    }

    [Fact]
    public void MultiTurnCast_SpacebarCancelTriggersEvade_And_CombatSprintIsAlwaysActive()
    {
        var controller = new IsometricTurnModeController { InCombat = true };
        Assert.True(controller.CombatSprintAlwaysActive);

        controller.BeginTurn(10UL, 1, Vector3.Zero, Vector3.Zero, isPeerTurn: false);
        var longSpell = new TurnModeActionIntent
        {
            ActorId = 1,
            ActionId = 99,
            ActorPosition = Vector3.Zero,
            TargetPosition = new Vector3(10.0f, 0.0f, 0.0f),
            EffectiveRangeMeters = 12.0f,
            CastDurationTicks = 90, // 1.5 turns at 60 ticks/turn
            IsValid = 1,
        };

        Assert.True(controller.AutoUnpauseOnAction(11UL, in longSpell, out _, out _));
        Assert.Equal(90, controller.ActionTicksRemaining);

        Assert.True(controller.CancelActionAndTriggerEvade(15UL, new Vector3(0.0f, 0.0f, -1.0f), evadeTickCost: 18));
        Assert.Equal(TurnModePauseState.Evading, controller.State);
        Assert.Equal(0, controller.ActionTicksRemaining);
        Assert.Equal(18, controller.EvadeTicksRemaining);
        Assert.Equal(new Vector3(0.0f, 0.0f, -1.0f), controller.EvadeDirection);
    }

    [Fact]
    public void RelativeCombatTick_EnemiesOnlyAdvanceWhenPlayerIsTicking()
    {
        Vector3 enemyPos = new(10.0f, 0.0f, 0.0f);
        Vector3 target = Vector3.Zero;

        bool movedIdle = IsometricTurnModeController.StepRelativeCombatTick(false, 4.0f, 1.0f / 60.0f, ref enemyPos, target);
        Assert.False(movedIdle);
        Assert.Equal(10.0f, enemyPos.X);

        bool movedActive = IsometricTurnModeController.StepRelativeCombatTick(true, 6.0f, 1.0f / 60.0f, ref enemyPos, target);
        Assert.True(movedActive);
        Assert.True(enemyPos.X < 10.0f);
    }

    [Fact]
    public void SimultaneousPartyPlan_BlueGhostAndSpacebarConfirmUnpausesAllWhenReady()
    {
        var controller = new IsometricTurnModeController { MaxPartySize = 4 };
        controller.BeginSimultaneousPartyPlan(100UL, partyMemberCount: 3);
        Assert.True(controller.IsTurnPaused);
        Assert.Equal(TurnModePauseState.PlanningSimultaneous, controller.State);

        controller.SetPartyMemberPlanPreview(0, new PartyPlanPreview
        {
            StartPosition = Vector3.Zero,
            PlannedPosition = new Vector3(3.0f, 0.0f, 0.0f),
            ActionTargetPosition = new Vector3(8.0f, 0.0f, 0.0f),
            ActionId = 7,
        });
        Assert.Equal((byte)1, controller.GetPartyMemberPlanPreview(0).HasPlan);

        Assert.False(controller.ConfirmPartyMemberTurn(101UL, 0));
        Assert.False(controller.ConfirmPartyMemberTurn(102UL, 1));
        Assert.True(controller.IsTurnPaused);

        // Final member confirms -> round-ready cue fires & sim unpauses
        Assert.True(controller.ConfirmPartyMemberTurn(103UL, 2));
        Assert.True(controller.RoundReadyCuePending);
        Assert.False(controller.IsTurnPaused);
    }

    [Fact]
    public void TacticalStealthDetection_HidesUnspotted_ShowsQuestionMarkOnAudioOrLostLoS_ZeroGc()
    {
        Span<Vector3> party = stackalloc Vector3[2];
        party[0] = Vector3.Zero;
        party[1] = new Vector3(2.0f, 0.0f, 0.0f);

        var record = new EnemyDetectionRecord { EnemyEntityId = 77 };

        // 1. Unspotted & silent behind party -> completely Hidden
        var s1 = TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
            party, partyHearingRadiusM: 6.0f, new Vector3(0.0f, 0.0f, -20.0f),
            enemyStealthedOrInvisible: false, hasLineOfSightToAnyPartyMember: false, enemyNoiseRadiusM: 0.0f, ref record);
        Assert.Equal(EnemyDetectionState.Hidden, s1);

        // 2. Moves within hearing radius -> red '?' at audio location
        var s2 = TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
            party, partyHearingRadiusM: 6.0f, new Vector3(0.0f, 0.0f, -4.0f),
            enemyStealthedOrInvisible: false, hasLineOfSightToAnyPartyMember: false, enemyNoiseRadiusM: 1.0f, ref record);
        Assert.Equal(EnemyDetectionState.QuestionMarkAudioOrLastSeen, s2);

        // 3. Spotted in LoS -> SpottedOutline
        var s3 = TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
            party, partyHearingRadiusM: 6.0f, new Vector3(5.0f, 0.0f, 5.0f),
            enemyStealthedOrInvisible: false, hasLineOfSightToAnyPartyMember: true, enemyNoiseRadiusM: 0.0f, ref record);
        Assert.Equal(EnemyDetectionState.SpottedOutline, s3);

        // 4. Turns invisible / ducks behind wall -> '?' at last-seen spot
        var s4 = TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
            party, partyHearingRadiusM: 6.0f, new Vector3(12.0f, 0.0f, 12.0f),
            enemyStealthedOrInvisible: true, hasLineOfSightToAnyPartyMember: false, enemyNoiseRadiusM: 0.0f, ref record);
        Assert.Equal(EnemyDetectionState.QuestionMarkAudioOrLastSeen, s4);
        Assert.Equal(new Vector3(5.0f, 0.0f, 5.0f), record.LastKnownPosition);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            _ = TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
                party, 6.0f, new Vector3(12.0f, 0.0f, 12.0f), true, false, 0.0f, ref record);
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
    }
}
