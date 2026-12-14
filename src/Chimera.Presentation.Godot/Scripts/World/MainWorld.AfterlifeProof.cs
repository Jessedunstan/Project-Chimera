using Godot;
using Chimera.Core.Macro.History;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Simulation;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the fate of the Hero: <c>--capture-afterlife-proof</c> on the TEST SEED. Real beast strikes on the
/// torso give each mortal wound. The proof uses the real inputs: the encounter buttons, the [P], [H] and [G] keys, and
/// the /fate chat commands. It logs PASS or FAIL for each step and takes 5 pictures. Every wait has a time limit.
/// Steps: dying (+ pause) -> encounter (+ pause) -> amulet -> wake and heal -> healing touch -> second mend (longer) ->
/// drop the amulet, true death, theft rule -> new life -> spirit -> float and leash -> enter a companion, walk, leave
/// -> let go -> backup offer and chronicle.
/// </summary>
public partial class MainWorld
{
    private const int AfterlifeProofStableFrames = 120;      // frames with a constant chunk count before the proof starts
    private const int AfterlifeProofSettleFrames = 20;       // drawn frames before a shot
    private const int AfterlifeProofStrikeFrames = 8;        // drawn frames between two strikes
    private const int AfterlifeProofMaxStrikes = 160;        // strike and wait budget for one mortal wound
    private const ulong AfterlifeProofStreamTimeoutMs = 180000;
    private const ulong AfterlifeProofExtraWaitMs = 30000;   // wall-clock margin over the slider times on a loaded machine
    private const ulong AfterlifeProofSlowLimitMs = 180000;  // hard wall-clock limit of a wait that still makes progress
    private const ulong AfterlifeProofPowerWaitMs = 120000;  // wait for the faith power of one healing touch
    private const float AfterlifeProofCompanionGap = 5.0f;   // metres between the Hero and the companion at a set-up teleport
    private const float AfterlifeProofFloatSeconds = 1.0f;   // the spirit rises this long
    private const int AfterlifeProofFlatSearch = 24;         // cells searched around a point for flat dry ground

    private bool _autoCaptureAfterlifeProof;
    private int _afterlifeProofStep = -1;
    private int _afterlifeProofStableFrames, _afterlifeProofLastChunks = -1, _afterlifeProofNextFrame;
    private ulong _afterlifeProofWaitStartMs;
    private int _afterlifeProofPass, _afterlifeProofFail, _afterlifeProofStrikes;
    private int _afterlifeProofTicksMark, _afterlifeProofFirstRecovery, _afterlifeProofTarget = -1;
    private float _afterlifeProofValue;
    private SVector3 _afterlifeProofMark;
    private string _afterlifeProofTargetName = "";

    // Proof inputs for the body (main thread): the spirit direction and the walk of a host. Zero in normal play.
    private SVector3 _fateProofSpiritDirection;
    private SVector3 _fateProofHostWalk;

    private void ProcessAfterlifeProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _afterlifeProofStep >= done) return;
        ulong now = Time.GetTicksMsec();
        var fate = ReadFateView();
        // The Hero rig shows only in the Commander view; the proof shows it for the pictures (as the combat proof does).
        // A spirit has no rig: its body is the corpse rig.
        if (!fate.IsSpiritForm && _cameraController.HeroRig != null)
        {
            _cameraController.HeroAvatar.Visible = true; // the rig is a child of the avatar
            _cameraController.HeroRig.Visible = true;
        }

        if (_afterlifeProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _afterlifeProofWaitStartMs = now;
            _afterlifeProofStep = 0;
            return;
        }

        if (_afterlifeProofStep == 0)
        {
            bool timedOut = now - _afterlifeProofWaitStartMs > AfterlifeProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _afterlifeProofLastChunks || !_builderCrewReady || !_companionStatus[0].TryRead(out _)))
            {
                _afterlifeProofLastChunks = _loadedChunkCount;
                _afterlifeProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_afterlifeProofStableFrames < AfterlifeProofStableFrames) return;
            if (!_builderCrewReady || !_companionStatus[0].TryRead(out _) || _activeBeastCount == 0)
            {
                CountAfterlifeProof(false, $"set-up: crew ready {_builderCrewReady}, beasts {_activeBeastCount}");
                FinishAfterlifeProof();
                return;
            }
            GD.Print($"[AfterlifeProof] Start: {_loadedChunkCount} chunks, Hero at {_cameraController.HeroPosition}, fate {fate.State}, settings dying {_fateSettings.DyingTicks} / recovery {_fateSettings.RecoveryTicks} / leash {_fateSettings.SpiritLeashMeters} m / reach {_fateSettings.TouchReachMeters} m.");
            // Set-up: flat dry ground near the stockpile, so the lying body is not hidden by a slope in the pictures.
            TeleportHero(FlatDryFeetNear(_constructionStockpile.Position, 4, AfterlifeProofFlatSearch));
            Next(1, AfterlifeProofSettleFrames * 3);
            return;
        }

        if (Engine.GetFramesDrawn() < _afterlifeProofNextFrame) return;
        ulong elapsed = now - _afterlifeProofWaitStartMs;
        // The dying wait: the slider time plus a margin, and longer while the state is still Dying (a slow, shared machine
        // runs the simulation below real time). The hard limit stays.
        ulong dyingLimit = fate.State == HeroFateState.Dying ? AfterlifeProofSlowLimitMs : TicksToMs(_fateSettings.DyingTicks) + AfterlifeProofExtraWaitMs;

        switch (_afterlifeProofStep)
        {
            // ---- 1. Mortal wound by real torso strikes, then dying. Picture 1. [P] holds the dying clock.
            case 1:
                if (!_teleportPrewarm.IsDone || !StrikeUntilMortal(fate)) return;
                CountAfterlifeProof(fate.State == HeroFateState.Dying && !HeroFateRules.IsDecapitated(_heroCombatAnatomy, HeroHealthView()),
                    $"mortal wound after {_afterlifeProofStrikes} torso strikes: state {fate.State}, killer '{fate.Killer}', not decapitated, the body lies down {fate.BodyLiesDown}");
                AimAfterlifeView(_cameraController.HeroPosition + new Vector3(0, 0.3f, 0), CameraController.PlayerEyeHeight * 2.2f, CameraController.PlayerEyeHeight * 1.6f);
                Next(2, AfterlifeProofSettleFrames);
                break;
            case 2:
                SaveAfterlifeShot("1_hero_lies_dying.png");
                CheckPauseHoldsFate(fate, 3);
                break;
            case 3:
                FinishPauseCheck(fate, 4);
                break;

            // ---- 2. The encounter with the Forge: all lines, both buttons. Picture 2. [P] holds the choice clock.
            case 4:
                if (fate.State != HeroFateState.Encounter && elapsed < dyingLimit) return;
                if (fate.State != HeroFateState.Encounter) { FailAfterlifeProof($"no encounter after {elapsed} ms (state {fate.State})"); return; }
                if (fate.TicksInState < (int)((EarthForgeLines.Length - 1) * FateLineSeconds * HeroFateSettings.TicksPerSecond) + HeroFateSettings.TicksPerSecond) return;
                _commandChat.Visible = true;
                bool hasFateUi = _fateEncounterPanel != null && _fateAmuletButton != null && _fateSpiritButton != null;
                CountAfterlifeProof(hasFateUi && _fateEncounterPanel!.Visible && _fateLinesShown == EarthForgeLines.Length && _fateAmuletButton!.Visible && _fateSpiritButton!.Visible,
                    $"encounter: panel {_fateEncounterPanel?.Visible}, {_fateLinesShown} of {EarthForgeLines.Length} lines, buttons '{_fateAmuletButton?.Text}' and '{_fateSpiritButton?.Text}', mouse {Input.MouseMode}");
                Next(5, AfterlifeProofSettleFrames);
                break;
            case 5:
                SaveAfterlifeShot("2_the_earth_forge_speaks.png");
                CheckPauseHoldsFate(fate, 6);
                break;
            case 6:
                FinishPauseCheck(fate, 7);
                break;

            // ---- 3. The amulet button: the amulet is worn, the body mends and lies recovering. Picture 3.
            case 7:
                _fateAmuletButton!.EmitSignal(BaseButton.SignalName.Pressed);
                Next(8, 1);
                break;
            case 8:
                if (fate.State != HeroFateState.Recovering && elapsed < 10000) return;
                _afterlifeProofFirstRecovery = fate.RecoveryTicksTotal;
                CountAfterlifeProof(fate.State == HeroFateState.Recovering && fate.AmuletHolder == AmuletHolder.Hero && !HeroHealthView().IsDead && fate.RecoveryTicksTotal == _fateSettings.RecoveryTicks && _fateWornAmulet is { Visible: true },
                    $"amulet chosen: state {fate.State}, amulet {fate.AmuletHolder} (worn model visible {_fateWornAmulet?.Visible}), body alive {!HeroHealthView().IsDead}, recovery {fate.RecoveryTicksTotal} ticks (slider {_fateSettings.RecoveryTicks}), health {HeroHealthView().GetOverallHealthFraction():P0}");
                _commandChat.Visible = false;
                AimAfterlifeView(_fateWornAmulet!.GlobalPosition, CameraController.PlayerEyeHeight * 0.6f, CameraController.PlayerEyeHeight * 0.7f);
                GD.Print($"[AfterlifeProof] Amulet picture: amulet at {_fateWornAmulet.GlobalPosition}, rig at {_cameraController.HeroRig?.GlobalPosition} (visible {_cameraController.HeroRig?.Visible}, lying {_cameraController.HeroRig?.IsLyingDead}), amulet facing {_fateWornAmulet.GlobalTransform.Basis.Z}.");
                Next(9, AfterlifeProofSettleFrames);
                break;
            case 9:
                SaveAfterlifeShot("3_amulet_worn_while_the_body_mends.png");
                Next(10, 1);
                break;

            // ---- 4. Wake where the body fell; the wounds go on closing through the wound model.
            case 10:
                if (fate.State != HeroFateState.Alive && elapsed < (fate.State == HeroFateState.Recovering ? AfterlifeProofSlowLimitMs : TicksToMs(_fateSettings.RecoveryTicks) + AfterlifeProofExtraWaitMs)) return;
                float fromBody = SVector3.Distance(ToS(_cameraController.HeroPosition), fate.BodyPosition);
                _afterlifeProofValue = HeroHealthView().GetOverallHealthFraction();
                CountAfterlifeProof(fate.State == HeroFateState.Alive && fromBody < 1.5f && _afterlifeProofValue < 1.0f && !_cameraController.IsHeroDeadView,
                    $"woke after {elapsed} ms: state {fate.State}, {fromBody:F2} m from where the body fell, health {_afterlifeProofValue:P1} (not full), standing {!_cameraController.IsHeroDeadView}");
                Next(11, 1);
                break;
            case 11:
                if (elapsed < 5000) return;
                float later = HeroHealthView().GetOverallHealthFraction();
                CountAfterlifeProof(later > _afterlifeProofValue, $"wounds close over time: health {_afterlifeProofValue:P2} -> {later:P2} in {elapsed / 1000.0:F1} s");
                if (_faithAltarPlaced) TeleportHero(DrySurfaceFeet((int)System.MathF.Floor(_faithAltarCenter.X) + 2, (int)System.MathF.Floor(_faithAltarCenter.Z)));
                Next(12, 1);
                break;

            // ---- 5. The healing touch [H]: costs faith power, starts the cooldown, heals.
            case 12:
                if (_faithAltarPlaced && elapsed % 5000 < 100) HandleChatCommand("/pray");
                if (fate.HeroFaithPower < _fateSettings.HealCost && elapsed < AfterlifeProofPowerWaitMs) return;
                _afterlifeProofValue = HeroHealthView().GetOverallHealthFraction();
                _afterlifeProofMark = new SVector3((float)fate.HeroFaithPower, 0, 0);
                PressKeyForSelfTest(Key.H);
                Next(13, AfterlifeProofSettleFrames);
                break;
            case 13:
                float healed = HeroHealthView().GetOverallHealthFraction();
                CountAfterlifeProof(fate.HealCooldownTicks > 0 && healed > _afterlifeProofValue && fate.HeroFaithPower < _afterlifeProofMark.X,
                    $"healing touch [H]: health {_afterlifeProofValue:P1} -> {healed:P1}, faith power {_afterlifeProofMark.X:F2} -> {fate.HeroFaithPower:F2} (cost {_fateSettings.HealCost}), cooldown {fate.HealCooldownTicks} ticks");
                _afterlifeProofValue = healed;
                _afterlifeProofTicksMark = fate.HealCooldownTicks;
                PressKeyForSelfTest(Key.H);
                Next(14, AfterlifeProofSettleFrames);
                break;
            case 14:
                float again = HeroHealthView().GetOverallHealthFraction();
                CountAfterlifeProof(fate.HealCooldownTicks > 0 && fate.HealCooldownTicks < _afterlifeProofTicksMark && again - _afterlifeProofValue < 0.05f,
                    $"a second [H] at once is refused: cooldown {_afterlifeProofTicksMark} -> {fate.HealCooldownTicks} ticks (not reset), health {_afterlifeProofValue:P1} -> {again:P1} (no second heal)");
                Next(15, 1);
                break;

            // ---- 6. A second mortal wound with the amulet on: the amulet mends again, with a longer recovery.
            case 15:
                if (!StrikeUntilMortal(fate)) return;
                Next(16, 1);
                break;
            case 16:
                if (fate.State != HeroFateState.Recovering && elapsed < dyingLimit) return;
                int expected = (int)(_fateSettings.RecoveryTicks * (1.0f + _fateSettings.RecoveryGrowth));
                CountAfterlifeProof(fate.State == HeroFateState.Recovering && fate.MendCount == 2 && fate.RecoveryTicksTotal > _afterlifeProofFirstRecovery && System.Math.Abs(fate.RecoveryTicksTotal - expected) <= 1,
                    $"second mortal wound: no encounter, the amulet mends (mend {fate.MendCount}); recovery {_afterlifeProofFirstRecovery} -> {fate.RecoveryTicksTotal} ticks (expected {expected})");
                Next(17, 1);
                break;
            case 17:
                if (fate.State != HeroFateState.Alive && elapsed < (fate.State == HeroFateState.Recovering ? AfterlifeProofSlowLimitMs : TicksToMs(fate.RecoveryTicksTotal) + AfterlifeProofExtraWaitMs)) return;
                if (fate.State != HeroFateState.Alive) { FailAfterlifeProof($"no wake after the second mend (state {fate.State})"); return; }
                // Set-up: stand near a companion, so a witness can see the amulet.
                _afterlifeProofTarget = NearestCompanionTo(ToS(_cameraController.HeroPosition));
                TeleportNearCompanion(_afterlifeProofTarget);
                Next(18, AfterlifeProofSettleFrames);
                break;

            // ---- 7. Drop the amulet, then a mortal wound without it: true death. The thief rule runs.
            case 18:
                HandleChatCommand("/fate drop");
                Next(19, AfterlifeProofSettleFrames);
                break;
            case 19:
                CountAfterlifeProof(fate.AmuletHolder == AmuletHolder.Ground && _fateGroundAmulet is { Visible: true }, $"/fate drop: amulet {fate.AmuletHolder} at {fate.AmuletPosition}, ground model visible {_fateGroundAmulet?.Visible}");
                Next(20, 1);
                break;
            case 20:
                if (!StrikeUntilMortal(fate)) return;
                Next(21, 1);
                break;
            case 21:
                if (fate.State != HeroFateState.TrueDeath && elapsed < dyingLimit) return;
                CountAfterlifeProof(fate.State == HeroFateState.TrueDeath && fate.Cause == HeroTrueDeathCause.AmuletNotWorn && fate.TrueDeaths == 1,
                    $"mortal wound without the amulet: {fate.State}, cause {fate.Cause}, true deaths {fate.TrueDeaths}, killer '{fate.Killer}'");
                Next(22, 1);
                break;
            case 22:
                if (fate.AmuletHolder == AmuletHolder.Ground && elapsed < 4000) return;
                ReportAmuletThiefRule(fate);
                Next(23, 1);
                break;

            // ---- 8. The old respawn follows a true death: a new life at the shelter.
            case 23:
                if ((fate.State != HeroFateState.Alive || HeroHealthView().IsDead) && elapsed < (ulong)(_combatSettings.RespawnDelaySeconds * 1000) + AfterlifeProofExtraWaitMs) return;
                CountAfterlifeProof(fate.State == HeroFateState.Alive && fate.Path == HeroFatePath.None && !HeroHealthView().IsDead,
                    $"new life after the true death: {fate.State}, path {fate.Path}, at {_cameraController.HeroPosition} ({_cameraController.HeroPosition.DistanceTo(_shelterCenterPos):F0} m from the shelter), true deaths kept {fate.TrueDeaths}");
                _afterlifeProofTarget = PreferPledgedCompanion();
                TeleportNearCompanion(_afterlifeProofTarget);
                Next(24, AfterlifeProofSettleFrames * 3);
                break;

            // ---- 9. The spirit path: a mortal wound, the spirit button, the body stays as a corpse.
            case 24:
                if (!_teleportPrewarm.IsDone || !StrikeUntilMortal(fate)) return;
                Next(25, 1);
                break;
            case 25:
                if (fate.State != HeroFateState.Encounter && elapsed < dyingLimit) return;
                _fateSpiritButton!.EmitSignal(BaseButton.SignalName.Pressed);
                Next(26, AfterlifeProofSettleFrames);
                break;
            case 26:
                CountAfterlifeProof(fate.State == HeroFateState.Spirit && _fateCorpseRig is { IsLyingDead: true } && HeroHealthView().IsDead && !(_cameraController.HeroRig?.Visible ?? false),
                    $"spirit chosen: {fate.State}, corpse rig lying {_fateCorpseRig?.IsLyingDead} at {fate.BodyPosition}, body dead {HeroHealthView().IsDead}, the Hero rig hidden {!(_cameraController.HeroRig?.Visible ?? true)}");
                _afterlifeProofMark = ToS(_cameraController.HeroPosition);
                _fateProofSpiritDirection = SVector3.UnitY;
                Next(27, 1);
                break;
            case 27:
                if (elapsed < (ulong)(AfterlifeProofFloatSeconds * 1000)) return;
                _fateProofSpiritDirection = SVector3.Zero;
                _afterlifeProofValue = _cameraController.HeroPosition.Y;
                Next(28, 1);
                break;
            case 28:
                if (elapsed < 1000) return;
                float rose = _afterlifeProofValue - _afterlifeProofMark.Y;
                CountAfterlifeProof(rose > 0.5f * _fateSettings.SpiritSpeedMs * AfterlifeProofFloatSeconds && System.Math.Abs(_cameraController.HeroPosition.Y - _afterlifeProofValue) < 0.05f,
                    $"the spirit floats: rose {rose:F2} m in {AfterlifeProofFloatSeconds} s (speed {_fateSettings.SpiritSpeedMs} m/s), then held {_cameraController.HeroPosition.Y - _afterlifeProofValue:+0.00;-0.00} m in 1 s (no gravity)");
                AimAfterlifeView(ToG(fate.BodyPosition) + new Vector3(0, 1.6f, 0), CameraController.PlayerEyeHeight * 4.0f, CameraController.PlayerEyeHeight * 0.8f);
                GD.Print($"[AfterlifeProof] Spirit picture: corpse rig at {_fateCorpseRig?.GlobalPosition} (visible {_fateCorpseRig?.Visible}), spirit glow at {_fateSpiritGlow?.GlobalPosition} (visible {_fateSpiritGlow?.Visible}), spirit body {_cameraController.HeroPosition}.");
                Next(29, AfterlifeProofSettleFrames);
                break;
            case 29:
                SaveAfterlifeShot("4_spirit_above_its_body.png");
                _cameraController.IsCameraLocked = false;
                // Leash: push away from the companion, longer than the leash allows.
                _afterlifeProofMark = ToS(_cameraController.HeroPosition);
                _fateProofSpiritDirection = HorizontalAwayFromCompanion(_afterlifeProofTarget, _afterlifeProofMark);
                Next(30, 1);
                break;
            case 30:
                if (elapsed < (ulong)((_fateSettings.SpiritLeashMeters / _fateSettings.SpiritSpeedMs + 3.0f) * 1000)) return;
                _fateProofSpiritDirection = SVector3.Zero;
                float leash = SVector3.Distance(ToS(_cameraController.HeroPosition), fate.SpiritAnchor);
                CountAfterlifeProof(leash <= _fateSettings.SpiritLeashMeters + 0.05f && leash > _fateSettings.SpiritLeashMeters - 1.0f,
                    $"leash: after {elapsed / 1000.0:F1} s of flight away, the spirit is {leash:F2} m from its body (leash {_fateSettings.SpiritLeashMeters} m)");
                Next(31, 1);
                break;

            // ---- 10. Fly to the companion, enter it with [G], walk it, leave with [G].
            case 31:
            {
                if (!_companionStatus[_afterlifeProofTarget].TryRead(out var host)) return;
                SVector3 to = host.Position + new SVector3(0, 0.5f, 0) - ToS(_cameraController.HeroPosition);
                if (to.Length() > _fateSettings.TouchReachMeters * 0.6f && elapsed < 60000)
                {
                    _fateProofSpiritDirection = SVector3.Normalize(to);
                    return;
                }
                _fateProofSpiritDirection = SVector3.Zero;
                _afterlifeProofTargetName = host.Name;
                PressKeyForSelfTest(Key.G);
                Next(32, AfterlifeProofSettleFrames);
                break;
            }
            case 32:
            {
                if (fate.State != HeroFateState.Possessing && elapsed < 5000) return;
                bool builderHeld = _afterlifeProofTarget >= _builderCrew!.BuilderCount || !_builderCrew.IsBuilderEnabled(_afterlifeProofTarget);
                CountAfterlifeProof(fate.State == HeroFateState.Possessing && fate.HostIndex == _afterlifeProofTarget && builderHeld,
                    $"[G] enters {_afterlifeProofTargetName}: {fate.State}, host {fate.HostIndex} (target {_afterlifeProofTarget}), the crew job of the host is held {builderHeld}");
                _companionStatus[_afterlifeProofTarget].TryRead(out var start);
                _afterlifeProofMark = start.Position;
                _fateProofHostWalk = HorizontalAwayFromCompanion(-1, start.Position);
                Next(33, 1);
                break;
            }
            case 33:
            {
                if (elapsed < 2500) return;
                _companionStatus[_afterlifeProofTarget].TryRead(out var walked);
                float moved = SVector3.Distance(new SVector3(walked.Position.X, 0, walked.Position.Z), new SVector3(_afterlifeProofMark.X, 0, _afterlifeProofMark.Z));
                CountAfterlifeProof(moved > 1.5f && walked.Name == _afterlifeProofTargetName,
                    $"walking in the host: {walked.Name} moved {moved:F2} m in {elapsed / 1000.0:F1} s under the player's walk input; name kept '{walked.Name}', activity {walked.Activity}, opinion {walked.Opinion:F0} (own memories)");
                AimAfterlifeView(ToG(walked.Position) + new Vector3(0, 1.0f, 0), CameraController.PlayerEyeHeight * 2.5f, CameraController.PlayerEyeHeight * 0.8f);
                Next(34, AfterlifeProofSettleFrames);
                break;
            }
            case 34:
            {
                // Aim again on the live host position, then shoot a few frames later (the shot is the last drawn frame).
                _companionStatus[_afterlifeProofTarget].TryRead(out var now34);
                AimAfterlifeView(ToG(now34.Position) + new Vector3(0, 1.0f, 0), CameraController.PlayerEyeHeight * 2.5f, CameraController.PlayerEyeHeight * 0.8f);
                Next(98, 4); // 98: the shot (below the done mark)
                break;
            }
            case 98:
                GD.Print($"[AfterlifeProof] Host picture: camera {_cameraController.Camera?.GlobalPosition} locked {_cameraController.IsCameraLocked}, Hero body {_cameraController.HeroPosition}, label {_companionLabels?[_afterlifeProofTarget].Position} visible {_companionLabels?[_afterlifeProofTarget].Visible}.");
                SaveAfterlifeShot("5_walking_in_a_companion.png");
                _fateProofHostWalk = SVector3.Zero;
                _cameraController.IsCameraLocked = false;
                PressKeyForSelfTest(Key.G);
                Next(35, AfterlifeProofSettleFrames);
                break;
            case 35:
            {
                if (fate.State != HeroFateState.Spirit && elapsed < 5000) return;
                bool gateBack = _afterlifeProofTarget >= _builderCrew!.BuilderCount || _builderCrew.IsBuilderEnabled(_afterlifeProofTarget) == _companionRoster!.IsBuilderWorking(_afterlifeProofTarget);
                CountAfterlifeProof(fate.State == HeroFateState.Spirit && gateBack, $"[G] leaves the host: {fate.State}, the host's crew job follows its own needs again {gateBack}");
                HandleChatCommand("/fate rest");
                Next(36, AfterlifeProofSettleFrames);
                break;
            }

            // ---- 11. Let go: a second true death in the window. A backup is offered; the chronicle names the killers.
            case 36:
            {
                if (fate.State != HeroFateState.TrueDeath && elapsed < 5000) return;
                BackupOfferReason offer = _autoSaveRing!.GetOfferReason(AutoSaveNow, out _);
                CountAfterlifeProof(fate.State == HeroFateState.TrueDeath && fate.Cause == HeroTrueDeathCause.LetGo && fate.TrueDeaths == 2 && offer == BackupOfferReason.QuickDeaths,
                    $"/fate rest from the spirit: {fate.State} ({fate.Cause}), true deaths {fate.TrueDeaths}; backup offer {offer}: {DescribeBackupOffer()}");
                HandleChatCommand("/fate backup");
                System.Span<HistoricalEvent> events = new HistoricalEvent[64];
                int wounds = _historicalLedger.CopyEventsByType(HistoricalEventType.HeroMortallyWounded, events);
                int deaths = _historicalLedger.CopyEventsByType(HistoricalEventType.HeroTrulyDied, events[wounds..]);
                int stolen = _historicalLedger.CopyEventsByType(HistoricalEventType.ArtifactStolen, events[(wounds + deaths)..]);
                // Mortal wounds: the first, the second (amulet on) and the spirit one. The wound without the amulet is a true death at once.
                CountAfterlifeProof(wounds == 3 && deaths == 2 && stolen == (fate.AmuletHolder == AmuletHolder.Person ? 1 : 0), $"chronicle: {wounds} mortal wounds, {deaths} true deaths, {stolen} amulet thefts recorded");
                for (int i = 0; i < wounds + deaths + stolen; i++) GD.Print($"[AfterlifeProof] Chronicle {events[i].EventType}: tick {events[i].WorldTick}, killer id {events[i].SecondaryEntityId}.");
                FinishAfterlifeProof();
                break;
            }
        }
    }

    /// <summary>One real torso strike every few frames until the body is dead (a mortal wound). True when dead.</summary>
    private bool StrikeUntilMortal(in FateView fate)
    {
        if (HeroHealthView().IsDead && fate.State != HeroFateState.Alive && fate.State != HeroFateState.Recovering) return true;
        if (_afterlifeProofStrikes >= AfterlifeProofMaxStrikes)
        {
            FailAfterlifeProof($"the Hero is not dead after {_afterlifeProofStrikes} torso strikes");
            return false;
        }
        _afterlifeProofStrikes++; // a strike or a wait: both count against the budget
        if (!HeroHealthView().IsDead)
        {
            // Only a seed that really hits the torso: when the torso is destroyed, no seed does (the search gives 0, which
            // can hit the neck and cut the head off). Then the proof waits for the bleeding to end the life.
            long seed = FindSeedOfAStrikeOn(PawnBodyPartIndex.Torso);
            if (Chimera.Core.Macro.Anatomy.AnatomicalCombatResolver.SelectStrikeZone((ulong)seed, HeroHealthView()) == PawnBodyPartIndex.Torso)
            {
                // HeroHealthView() can be one tick old: the worker checks the body part again on the true health.
                System.Threading.Interlocked.Exchange(ref _commandedStrikeRequiredPart, (int)PawnBodyPartIndex.Torso);
                HandleBeastStrikeCommand(new[] { "/beast", "strike", "1", seed.ToString(), "pinned" });
            }
        }
        _afterlifeProofNextFrame = Engine.GetFramesDrawn() + AfterlifeProofStrikeFrames;
        return false;
    }

    /// <summary>[P] in the dying or encounter state: the worker stops, so the fate clock holds. Then [P] again.</summary>
    private void CheckPauseHoldsFate(in FateView fate, int next)
    {
        PressKeyForSelfTest(Key.P);
        _afterlifeProofTicksMark = -1;
        Next(next, 1);
    }

    /// <summary>The clock mark is taken once the pause is on (the key event and the last worker tick land first).</summary>
    private void FinishPauseCheck(in FateView fate, int next)
    {
        ulong waited = Time.GetTicksMsec() - _afterlifeProofWaitStartMs;
        if (_afterlifeProofTicksMark < 0)
        {
            if (!_isPaused && waited < SelfTestPauseWindowMs) return;
            if (waited < SelfTestPauseSettleMs) return;
            _afterlifeProofTicksMark = fate.TicksInState;
            _afterlifeProofValue = (float)fate.State;
            _afterlifeProofWaitStartMs = Time.GetTicksMsec();
            return;
        }
        if (waited < SelfTestPauseWindowMs) return;
        CountAfterlifeProof(_isPaused && fate.TicksInState == _afterlifeProofTicksMark && (float)fate.State == _afterlifeProofValue,
            $"[P] in {fate.State}: paused {_isPaused}, the fate clock {_afterlifeProofTicksMark} -> {fate.TicksInState} ticks in {waited} ms");
        PressKeyForSelfTest(Key.P);
        Next(next, AfterlifeProofSettleFrames);
    }

    /// <summary>The thief rule (Core FateAmulet.ChooseThief) with the companion data on the main thread, against the result.</summary>
    private void ReportAmuletThiefRule(in FateView fate)
    {
        float sight = _voiceParameterBank.GetSliderValue(SliderId.VoiceColonistTalkDistance);
        var line = new System.Text.StringBuilder();
        bool anyMotive = false;
        for (int i = 0; i < _companionRoster!.Count; i++)
        {
            if (!_companionStatus[i].TryRead(out var s)) continue;
            float d = SVector3.Distance(s.Position, fate.AmuletPosition);
            bool greedy = (s.Traits & Chimera.Core.Micro.Thoughts.PawnTraitFlags.Greedy) != 0;
            if (d <= sight && (greedy || s.Opinion < 0)) anyMotive = true;
            line.Append($"{s.Name} {d:F0} m{(greedy ? " greedy" : "")} opinion {s.Opinion:F0}; ");
        }
        if (fate.AmuletHolder == AmuletHolder.Person)
        {
            CountAfterlifeProof(true, $"theft: {_companionRoster.GetName(fate.AmuletPerson)} took the amulet and wears it. Witnesses: {line}");
        }
        else if (!anyMotive)
        {
            GD.Print($"[AfterlifeProof] INFO theft: nobody within {sight:F0} m is greedy or dislikes the Hero, so the amulet stays on the ground (rule kept, not counted). Witnesses: {line}");
        }
        else
        {
            CountAfterlifeProof(fate.AmuletHolder == AmuletHolder.Ground, $"theft: a witness had a motive but the amulet is {fate.AmuletHolder} (line of sight may block). Witnesses: {line}");
        }
    }

    private int NearestCompanionTo(SVector3 at)
    {
        int best = 0;
        float bestD = float.PositiveInfinity;
        for (int i = 0; i < _companionRoster!.Count; i++)
        {
            if (!_companionStatus[i].TryRead(out var s)) continue;
            float d = SVector3.Distance(at, s.Position);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    /// <summary>A pledged companion when there is one (the spirit's first choice), else companion 0.</summary>
    private int PreferPledgedCompanion()
    {
        for (int i = 0; i < _companionRoster!.Count; i++)
        {
            if (_companionStatus[i].TryRead(out var s) && s.Oath == Chimera.Core.Micro.Society.CompanionOathState.Pledged) return i;
        }
        return 0;
    }

    private void TeleportNearCompanion(int index)
    {
        _companionStatus[index].TryRead(out var s);
        Vector3 feet = FlatDryFeetNear(s.Position, (int)AfterlifeProofCompanionGap, AfterlifeProofFlatSearch);
        TeleportHero(feet);
        GD.Print($"[AfterlifeProof] Set-up teleport near {s.Name} at {s.Position}: Hero to {feet}.");
    }

    /// <summary>
    /// Set-up: the nearest dry column at least <paramref name="minDistance"/> cells from <paramref name="centre"/> whose
    /// 5 x 5 neighbourhood has one surface height (flat), so a lying body shows. Falls back to the dry column at the start.
    /// </summary>
    private Vector3 FlatDryFeetNear(SVector3 centre, int minDistance, int searchRadius)
    {
        int cx = (int)System.MathF.Floor(centre.X), cz = (int)System.MathF.Floor(centre.Z);
        for (int r = minDistance; r <= searchRadius; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    if (System.Math.Max(System.Math.Abs(dx), System.Math.Abs(dz)) != r) continue;
                    int x = cx + dx, z = cz + dz;
                    int e = _stratigraphy.GetSurfaceElevation(x, z);
                    bool flat = true;
                    for (int ax = -2; ax <= 2 && flat; ax++)
                        for (int az = -2; az <= 2 && flat; az++)
                            flat = _stratigraphy.GetSurfaceElevation(x + ax, z + az) == e;
                    if (!flat) continue;
                    Vector3 feet = DrySurfaceFeet(x, z);
                    if (Mathf.FloorToInt(feet.X) != x || Mathf.FloorToInt(feet.Z) != z) continue; // water column: moved
                    if (!_voxelWorld.GetVoxel(x, Mathf.FloorToInt(feet.Y), z).IsAir || !_voxelWorld.GetVoxel(x, Mathf.FloorToInt(feet.Y) + 1, z).IsAir) continue;
                    return feet;
                }
            }
        }
        return DrySurfaceFeet(cx + minDistance, cz);
    }

    private SVector3 HorizontalAwayFromCompanion(int index, SVector3 from)
    {
        SVector3 dir = new(1, 0, 0);
        if (index >= 0 && _companionStatus[index].TryRead(out var s))
        {
            var d = new SVector3(from.X - s.Position.X, 0, from.Z - s.Position.Z);
            if (d.LengthSquared() > 0.01f) dir = SVector3.Normalize(d);
        }
        return dir;
    }

    /// <summary>A fixed camera at the given distance and height, from the first compass side with air and a clear line of sight.</summary>
    private void AimAfterlifeView(Vector3 target, float distance, float height)
    {
        const int compassDirections = 16;
        Vector3 best = target + new Vector3(distance, height, 0);
        bool clear = false;
        for (int lift = 0; lift < 3 && !clear; lift++)
        {
            for (int d = 0; d < compassDirections; d++)
            {
                float a = d * Mathf.Tau / compassDirections;
                Vector3 eye = target + new Vector3(Mathf.Sin(a) * distance, height * (1 + lift), Mathf.Cos(a) * distance);
                if (!_voxelWorld.GetVoxel(Mathf.FloorToInt(eye.X), Mathf.FloorToInt(eye.Y), Mathf.FloorToInt(eye.Z)).IsAir) continue;
                if (!Chimera.Core.Micro.Society.PledgedCompanionRoster.HasLineOfSight(_voxelWorld, ToS(eye), ToS(target))) continue;
                best = eye;
                clear = true;
                break;
            }
        }
        _cameraController!.SetExplicitCameraView(best, target);
        GD.Print($"[AfterlifeProof] View: eye {best}, target {target}, clear line of sight {clear}.");
    }

    private void Next(int step, int frames)
    {
        _afterlifeProofStep = step;
        _afterlifeProofWaitStartMs = Time.GetTicksMsec();
        _afterlifeProofNextFrame = Engine.GetFramesDrawn() + frames;
        if (step is 15 or 20 or 24) _afterlifeProofStrikes = 0;
    }

    private static ulong TicksToMs(int ticks) => (ulong)ticks * 1000UL / (ulong)HeroFateSettings.TicksPerSecond;
    private static SVector3 ToS(Vector3 v) => new(v.X, v.Y, v.Z);
    private static Vector3 ToG(SVector3 v) => new(v.X, v.Y, v.Z);

    private void CountAfterlifeProof(bool pass, string detail)
    {
        if (pass) _afterlifeProofPass++;
        else _afterlifeProofFail++;
        GD.Print($"[AfterlifeProof] {(pass ? "PASS" : "FAIL")}: {detail}");
    }

    private void FailAfterlifeProof(string reason)
    {
        CountAfterlifeProof(false, reason);
        FinishAfterlifeProof();
    }

    private void FinishAfterlifeProof()
    {
        _afterlifeProofStep = 99;
        _fateProofSpiritDirection = SVector3.Zero;
        _fateProofHostWalk = SVector3.Zero;
        if (_isPaused) TogglePause();
        SafeQuitAutomatedCapture($"[AfterlifeProof] SUMMARY {(_afterlifeProofFail == 0 && _afterlifeProofPass > 0 ? "PASS" : "FAIL")}: {_afterlifeProofPass} passed, {_afterlifeProofFail} failed. Quitting.");
    }

    private void SaveAfterlifeShot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[AfterlifeProof] No viewport image for {fileName}.");
            return;
        }
        string dir = ResolveProofOutputDirectory("62_afterlife");
        System.IO.Directory.CreateDirectory(dir);
        string file = System.IO.Path.Combine(dir, fileName);
        GD.Print($"[AfterlifeProof] Screenshot {file}: {img.SavePng(file)}");
    }
}
