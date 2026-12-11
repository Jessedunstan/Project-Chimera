using Godot;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the host body of the spirit path: <c>--capture-afterlife-host-proof</c> on the TEST SEED. The Hero
/// dies (/fate wound) and chooses the spirit (/fate spirit). Then: (c) a free spirit's click and hotbar key do nothing;
/// the spirit enters a companion with [G]; (b) the host's hands dig a real voxel with a pick (the striker engine on the
/// worker); (a) a real beast strike hurts the host's body and not the dead Hero body; (e) [G] leaves the host, and the
/// companion keeps its wound and acts on its own; (d) the spirit enters a host again, strikes kill or knock out the host,
/// and the spirit is free again. PASS or FAIL with numbers for each step, 4 pictures, a time limit on every wait.
/// The worker checks the struck body part again on the true health (the main thread reads a copy one tick old).
/// </summary>
public partial class MainWorld
{
    private const int HostProofSettleFrames = 20;        // drawn frames before a shot or a check
    private const int HostProofClickFrames = 6;          // drawn frames between two clicks or strikes
    private const int HostProofMaxClicks = 60;           // click budget to dig one voxel
    private const int HostProofMaxStrikes = 160;         // strike budget to bring the host down
    private const ulong HostProofStepLimitMs = 60000;    // wall-clock limit of a short wait
    private const ulong HostProofSlowLimitMs = 180000;   // wall-clock limit of a wait that still makes progress
    private const float HostProofWoundTolerance = 0.05f; // part health a wound may heal in the few seconds of a check

    private bool _autoCaptureAfterlifeHostProof;
    private int _hostProofStep = -1, _hostProofStable, _hostProofLastChunks = -1, _hostProofNextFrame, _hostProofCount;
    private ulong _hostProofStartMs;
    private int _hostProofPass, _hostProofFail, _hostProofTarget = -1, _hostProofSlotBefore;
    private PawnHealthSet _hostProofHeroBody, _hostProofHostBefore, _hostProofHostAfter;
    private PawnBodyPartIndex _hostProofPart = PawnBodyPartIndex.LeftArm;
    private (int X, int Y, int Z) _hostProofCell;
    private MaterialId _hostProofMaterial;

    private void ProcessAfterlifeHostProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _hostProofStep >= done) return;
        ulong now = Time.GetTicksMsec();
        var fate = ReadFateView();
        ulong elapsed = now - _hostProofStartMs;

        if (_hostProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            HostNext(0, 0);
            return;
        }
        if (_hostProofStep == 0)
        {
            bool timedOut = elapsed > HostProofSlowLimitMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _hostProofLastChunks || !_builderCrewReady || !_companionStatus[0].TryRead(out _)))
            {
                _hostProofLastChunks = _loadedChunkCount;
                _hostProofStable = 0;
                return;
            }
            if (!timedOut && ++_hostProofStable < AfterlifeProofStableFrames) return;
            if (!_builderCrewReady || !_companionStatus[0].TryRead(out _) || _activeBeastCount == 0)
            {
                FailHostProof($"set-up: crew ready {_builderCrewReady}, beasts {_activeBeastCount}");
                return;
            }
            _hostProofTarget = PreferPledgedCompanion();
            GD.Print($"[HostProof] Start: {_loadedChunkCount} chunks, knock-out consciousness {_hostSettings.KnockoutConsciousness} (slider 1017), touch reach {_fateSettings.TouchReachMeters} m, host target {_companionRoster!.GetName(_hostProofTarget)}.");
            TeleportNearCompanion(_hostProofTarget);
            HostNext(1, HostProofSettleFrames * 3);
            return;
        }
        if (Engine.GetFramesDrawn() < _hostProofNextFrame) return;

        switch (_hostProofStep)
        {
            // ---- Set-up: a mortal wound, then the spirit path. The Hero body lies dead.
            case 1:
                if (!_teleportPrewarm.IsDone && elapsed < HostProofStepLimitMs) return;
                HandleChatCommand("/fate wound");
                HostNext(2, 1);
                break;
            case 2:
                if (fate.State != HeroFateState.Encounter && elapsed < (fate.State == HeroFateState.Dying ? HostProofSlowLimitMs : TicksToMs(_fateSettings.DyingTicks) + AfterlifeProofExtraWaitMs)) return;
                HandleChatCommand("/fate spirit");
                HostNext(3, HostProofSettleFrames);
                break;
            case 3:
                if (fate.State != HeroFateState.Spirit && elapsed < 5000) return;
                _hostProofHeroBody = HeroHealthView();
                CountHostProof(fate.State == HeroFateState.Spirit && _hostProofHeroBody.IsDead,
                    $"set-up: the Hero died (/fate wound) and chose the spirit: {fate.State}, Hero body dead {_hostProofHeroBody.IsDead}, health {_hostProofHeroBody.GetOverallHealthFraction():P0}");
                if (fate.State != HeroFateState.Spirit) { FailHostProof("no spirit"); return; }
                HostNext(4, 1);
                break;

            // ---- (c) A free spirit has no hands: the hotbar key and the click on a voxel do nothing.
            case 4:
                if (!AimAtDigCell()) { FailHostProof("no solid ground cell with air above next to the spirit"); return; }
                _hostProofSlotBefore = _activeHotbarSlot;
                SendHostProofKey(_activeHotbarSlot == 2 ? Key.Key3 : Key.Key2);
                ClickForHostProof();
                HostNext(5, HostProofSettleFrames);
                break;
            case 5:
            {
                var v = _voxelWorld.GetVoxel(_hostProofCell.X, _hostProofCell.Y, _hostProofCell.Z);
                CountHostProof(v.Material == _hostProofMaterial && !v.IsAir && _activeHotbarSlot == _hostProofSlotBefore && !_isHeroMining && !HeroCanUseTools(in fate),
                    $"(c) free spirit: a click on {_hostProofMaterial} at {_hostProofCell} leaves {v.Material} (unchanged {v.Material == _hostProofMaterial}), the hotbar key leaves slot {_hostProofSlotBefore} -> {_activeHotbarSlot}, mining {_isHeroMining}, tools allowed {HeroCanUseTools(in fate)}");
                _cameraController.IsCameraLocked = false;
                HostNext(6, 1);
                break;
            }

            // ---- Enter the companion with [G].
            case 6:
                if (!FlySpiritToCompanion(_hostProofTarget, elapsed)) return;
                PressKeyForSelfTest(Key.G);
                HostNext(7, HostProofSettleFrames);
                break;
            case 7:
                if (fate.State != HeroFateState.Possessing && elapsed < 5000) return;
                CountHostProof(fate.State == HeroFateState.Possessing && fate.HostIndex == _hostProofTarget && HeroCanUseTools(in fate),
                    $"[G] enters {_companionRoster!.GetName(_hostProofTarget)}: {fate.State}, host {fate.HostIndex}, tools allowed {HeroCanUseTools(in fate)}");
                if (fate.State != HeroFateState.Possessing) { FailHostProof("no host"); return; }
                HostNext(8, HostProofSettleFrames);
                break;

            // ---- (b) The host's hands: the hotbar keys work, and a pick digs a real voxel through the striker engine.
            case 8:
                SendHostProofKey(Key.Key2);
                _hostProofSlotBefore = _activeHotbarSlot;
                SendHostProofKey(Key.Key1); // the pick
                if (!AimAtDigCell()) { FailHostProof("no solid ground cell with air above next to the host"); return; }
                _hostProofCount = 0;
                HostNext(9, 1);
                break;
            case 9:
            {
                var v = _voxelWorld.GetVoxel(_hostProofCell.X, _hostProofCell.Y, _hostProofCell.Z);
                bool dug = v.Material != _hostProofMaterial; // air, or water that flows into the hole
                if (!dug && _hostProofCount < HostProofMaxClicks && elapsed < HostProofSlowLimitMs)
                {
                    AimAtCell(_hostProofCell);
                    ClickForHostProof();
                    _hostProofCount++;
                    _hostProofNextFrame = Engine.GetFramesDrawn() + HostProofClickFrames;
                    return;
                }
                float hostWork = GetHeroWorkSpeedMultiplier();
                HeroHealthView().CalculateCapacities(out float heroCons, out _, out float heroManip, out _, out _, out _, out _, out _);
                float heroWork = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(heroManip, heroCons);
                var (tool, striker, _, _, _, _) = GetActiveStriker(hostWork);
                CountHostProof(dug && _hostProofSlotBefore == 2 && _activeHotbarSlot == 1 && hostWork > heroWork,
                    $"(b) host digs: keys 2 then 1 select slot {_hostProofSlotBefore} then {_activeHotbarSlot} ({tool}); {_hostProofMaterial} at {_hostProofCell} -> {v.Material} after {_hostProofCount} clicks; work speed from the host body {hostWork:F2}x (striker {striker.VelocityMs:F1} m/s), the dead Hero body would give {heroWork:F2}x; last strike: {_lastMiningFeedback}");
                _cameraController.IsCameraLocked = false;
                AimAfterlifeView(new Vector3(_hostProofCell.X + 0.5f, _hostProofCell.Y + 0.5f, _hostProofCell.Z + 0.5f), CameraController.PlayerEyeHeight * 3.0f, CameraController.PlayerEyeHeight * 2.0f);
                HostNext(10, HostProofSettleFrames);
                break;
            }
            case 10:
                SaveHostShot("1_host_dug_a_voxel_with_a_pick.png");
                _cameraController.IsCameraLocked = false;
                _hostProofCount = 0;
                HostNext(11, 1);
                break;

            // ---- (a) A real beast strike reaches the player: the host's body takes it, the dead Hero body does not.
            case 11:
            {
                if (!_companionHealthView[_hostProofTarget].TryRead(out _hostProofHostBefore)) return;
                long seed = FindSeedOn(in _hostProofHostBefore, _hostProofPart);
                // The copy can be one tick old: the worker checks the body part again on the host's true health.
                System.Threading.Interlocked.Exchange(ref _commandedStrikeRequiredPart, (int)_hostProofPart);
                HandleBeastStrikeCommand(new[] { "/beast", "strike", "1", seed.ToString() });
                _hostProofCount++;
                HostNext(12, HostProofSettleFrames);
                break;
            }
            case 12:
            {
                _companionHealthView[_hostProofTarget].TryRead(out _hostProofHostAfter);
                bool hurt = _hostProofHostAfter.GetPartEfficiency(_hostProofPart) < _hostProofHostBefore.GetPartEfficiency(_hostProofPart);
                if (!hurt && _hostProofCount < 8 && elapsed < HostProofStepLimitMs) { HostNext(11, 1); return; } // the worker refused a stale seed: a new one
                PawnHealthSet hero = HeroHealthView();
                CountHostProof(hurt && SameHealth(in hero, in _hostProofHeroBody) && fate.State == HeroFateState.Possessing,
                    $"(a) beast strike #{_hostProofCount} in the host: {_companionRoster!.GetName(_hostProofTarget)} {_hostProofPart} {_hostProofHostBefore.GetPartEfficiency(_hostProofPart):P0} -> {_hostProofHostAfter.GetPartEfficiency(_hostProofPart):P0}, health {_hostProofHostBefore.GetOverallHealthFraction():P0} -> {_hostProofHostAfter.GetOverallHealthFraction():P0}, pain {_hostProofHostAfter.Pain:P0}; the dead Hero body unchanged {SameHealth(in hero, in _hostProofHeroBody)}; still in the host {fate.State == HeroFateState.Possessing}; {_lastMiningFeedback}");
                _commandChat.Visible = true;
                _commandChat.ClearLog();
                HandleChatCommand("/fate host");
                GD.Print($"[HostProof] /fate host: {BuildHostStatusText(null)}");
                _companionStatus[_hostProofTarget].TryRead(out var s);
                AimAfterlifeView(ToG(s.Position) + new Vector3(0, 1.0f, 0), CameraController.PlayerEyeHeight * 2.5f, CameraController.PlayerEyeHeight * 0.8f);
                HostNext(13, HostProofSettleFrames);
                break;
            }
            case 13:
                SaveHostShot("2_host_struck_status.png");
                _commandChat.Visible = false;
                _cameraController.IsCameraLocked = false;
                _companionHealthView[_hostProofTarget].TryRead(out _hostProofHostAfter);
                PressKeyForSelfTest(Key.G); // leave
                HostNext(14, HostProofSettleFrames);
                break;

            // ---- (e) Leave the host: the companion keeps its wound and its crew job follows its own needs again.
            case 14:
            {
                if (fate.State != HeroFateState.Spirit && elapsed < 5000) return;
                if (elapsed < 3000) return; // the companion acts on its own for a moment
                _companionHealthView[_hostProofTarget].TryRead(out var kept);
                _companionStatus[_hostProofTarget].TryRead(out var s);
                float atLeave = _hostProofHostAfter.GetPartEfficiency(_hostProofPart), now14 = kept.GetPartEfficiency(_hostProofPart);
                bool gateBack = _hostProofTarget >= _builderCrew!.BuilderCount || _builderCrew.IsBuilderEnabled(_hostProofTarget) == _companionRoster!.IsBuilderWorking(_hostProofTarget);
                CountHostProof(fate.State == HeroFateState.Spirit && now14 < 1.0f && System.MathF.Abs(now14 - atLeave) <= HostProofWoundTolerance && gateBack,
                    $"(e) [G] leaves {s.Name}: {fate.State}; {_hostProofPart} {atLeave:P0} at the leave -> {now14:P0} {elapsed / 1000.0:F1} s later (kept), blood {1.0f - kept.BloodLoss:P0}, can hold a spirit {HeroHostRules.CanHoldSpirit(in kept, in _hostSettings)}; acts on its own: activity {s.Activity}, crew job follows its needs {gateBack}");
                _commandChat.Visible = true;
                _commandChat.ClearLog();
                HandleChatCommand($"/fate host {s.Name}");
                GD.Print($"[HostProof] /fate host {s.Name}: {BuildHostStatusText(s.Name)}");
                AimAfterlifeView(ToG(s.Position) + new Vector3(0, 1.0f, 0), CameraController.PlayerEyeHeight * 2.5f, CameraController.PlayerEyeHeight * 0.8f);
                HostNext(15, HostProofSettleFrames);
                break;
            }
            case 15:
                SaveHostShot("3_companion_keeps_its_wound.png");
                _commandChat.Visible = false;
                _cameraController.IsCameraLocked = false;
                // A host for (d): the same companion if it can hold a spirit, else the nearest one that can.
                if (!_companionHealthView[_hostProofTarget].TryRead(out var h15) || !HeroHostRules.CanHoldSpirit(in h15, in _hostSettings))
                {
                    _hostProofTarget = NearestHoldingCompanion();
                }
                HostNext(16, 1);
                break;

            // ---- (d) Enter a host, strike it until it dies or is knocked out: the spirit is thrown out and is free.
            case 16:
                if (_hostProofTarget < 0) { FailHostProof("no companion can hold the spirit"); return; }
                if (!FlySpiritToCompanion(_hostProofTarget, elapsed)) return;
                PressKeyForSelfTest(Key.G);
                HostNext(17, HostProofSettleFrames);
                break;
            case 17:
                if (fate.State != HeroFateState.Possessing && elapsed < 5000) return;
                CountHostProof(fate.State == HeroFateState.Possessing && fate.HostIndex == _hostProofTarget,
                    $"[G] enters {_companionRoster!.GetName(_hostProofTarget)} for the knock-out test: {fate.State}, host {fate.HostIndex}");
                if (fate.State != HeroFateState.Possessing) { FailHostProof("no host for the knock-out test"); return; }
                _hostProofCount = 0;
                HostNext(18, 1);
                break;
            case 18:
            {
                if (fate.State == HeroFateState.Possessing && _hostProofCount < HostProofMaxStrikes && elapsed < HostProofSlowLimitMs)
                {
                    if (_companionHealthView[_hostProofTarget].TryRead(out var h) && !h.IsDead)
                    {
                        long seed = FindSeedOn(in h, PawnBodyPartIndex.Torso);
                        if (AnatomicalCombatResolver.SelectStrikeZone((ulong)seed, in h) == PawnBodyPartIndex.Torso)
                        {
                            System.Threading.Interlocked.Exchange(ref _commandedStrikeRequiredPart, (int)PawnBodyPartIndex.Torso);
                            HandleBeastStrikeCommand(new[] { "/beast", "strike", "1", seed.ToString(), "pinned" });
                        }
                    }
                    _hostProofCount++; // a strike or a wait for the bleeding: both count against the budget
                    _hostProofNextFrame = Engine.GetFramesDrawn() + HostProofClickFrames;
                    return;
                }
                _companionHealthView[_hostProofTarget].TryRead(out var down);
                PawnHealthSet hero = HeroHealthView();
                PawnHealthSet c = down;
                c.CalculateCapacities(out float consciousness, out _, out _, out _, out _, out _, out _, out _);
                CountHostProof(fate.State == HeroFateState.Spirit && fate.HostIndex < 0 && !HeroHostRules.CanHoldSpirit(in down, in _hostSettings) && SameHealth(in hero, in _hostProofHeroBody) && !HeroCanUseTools(in fate),
                    $"(d) after {_hostProofCount} strike turns the host {_companionRoster!.GetName(_hostProofTarget)} is {(down.IsDead ? "dead" : "knocked out")} (consciousness {consciousness:P0}, slider {_hostSettings.KnockoutConsciousness:P0}, blood {1.0f - down.BloodLoss:P0}): the spirit is {fate.State} (host {fate.HostIndex}), tools allowed {HeroCanUseTools(in fate)}, the dead Hero body unchanged {SameHealth(in hero, in _hostProofHeroBody)}, crew job of the host on {_hostProofTarget < _builderCrew!.BuilderCount && _builderCrew.IsBuilderEnabled(_hostProofTarget)}");
                _companionStatus[_hostProofTarget].TryRead(out var s);
                AimAfterlifeView(ToG(s.Position) + new Vector3(0, 0.8f, 0), CameraController.PlayerEyeHeight * 3.0f, CameraController.PlayerEyeHeight * 1.2f);
                HostNext(19, HostProofSettleFrames);
                break;
            }
            case 19:
                SaveHostShot("4_spirit_thrown_out_of_its_host.png");
                FinishHostProof();
                break;
        }
    }

    /// <summary>Picks a solid, dry ground cell next to the player's feet with air above, and aims the camera at its top.</summary>
    private bool AimAtDigCell()
    {
        SVector3 feet;
        lock (_heroInputLock) feet = _heroKinematicBody.Position;
        int fx = Mathf.FloorToInt(feet.X), fz = Mathf.FloorToInt(feet.Z);
        int gy = _stratigraphy.GetSurfaceElevation(fx, fz);
        for (int y = gy + 1; y >= gy - 2; y--) // the surface cell next to the feet (a spirit floats above it)
        {
            foreach (var (dx, dz) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1) })
            {
                var v = _voxelWorld.GetVoxel(fx + dx, y, fz + dz);
                if (!v.IsSolid || MaterialRegistry.IsWood(v.Material) || v.Material is MaterialId.FloraPlumpHelmet or MaterialId.FloraCaveWheat) continue;
                if (!_voxelWorld.GetVoxel(fx + dx, y + 1, fz + dz).IsAir || !_voxelWorld.GetVoxel(fx + dx, y + 2, fz + dz).IsAir) continue;
                _hostProofCell = (fx + dx, y, fz + dz);
                _hostProofMaterial = v.Material;
                AimAtCell(_hostProofCell);
                GD.Print($"[HostProof] Dig cell {_hostProofCell}: {v.Material}, feet {feet}.");
                return true;
            }
        }
        return false;
    }

    private void AimAtCell((int X, int Y, int Z) cell)
    {
        SVector3 feet;
        lock (_heroInputLock) feet = _heroKinematicBody.Position;
        _cameraController!.SetExplicitCameraView(new Vector3(feet.X, feet.Y + CameraController.PlayerEyeHeight, feet.Z), new Vector3(cell.X + 0.5f, cell.Y + 0.95f, cell.Z + 0.5f));
    }

    /// <summary>One left click (press and release) through the game's input handler (the fate gate, then the mining path).</summary>
    private void ClickForHostProof()
    {
        Vector2 centre = GetViewport().GetVisibleRect().Size * 0.5f;
        _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = centre });
        _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = centre });
    }

    private void SendHostProofKey(Key key)
    {
        _UnhandledInput(new InputEventKey { Keycode = key, Pressed = true });
        _UnhandledInput(new InputEventKey { Keycode = key, Pressed = false });
    }

    /// <summary>The spirit flies to a companion until it is in the touch reach. True when it is there (or the time is up).</summary>
    private bool FlySpiritToCompanion(int index, ulong elapsed)
    {
        if (!_companionStatus[index].TryRead(out var host)) return elapsed >= HostProofStepLimitMs;
        SVector3 to = host.Position + new SVector3(0, 0.5f, 0) - ToS(_cameraController!.HeroPosition);
        if (to.Length() > _fateSettings.TouchReachMeters * 0.6f && elapsed < HostProofStepLimitMs)
        {
            _fateProofSpiritDirection = SVector3.Normalize(to);
            return false;
        }
        _fateProofSpiritDirection = SVector3.Zero;
        return true;
    }

    private int NearestHoldingCompanion()
    {
        int best = -1;
        float bestD = float.PositiveInfinity;
        SVector3 at = ToS(_cameraController!.HeroPosition);
        for (int i = 0; i < _companionRoster!.Count; i++)
        {
            if (!_companionStatus[i].TryRead(out var s) || !_companionHealthView[i].TryRead(out var h) || !HeroHostRules.CanHoldSpirit(in h, in _hostSettings)) continue;
            float d = SVector3.Distance(at, s.Position);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    private static long FindSeedOn(in PawnHealthSet health, PawnBodyPartIndex part)
    {
        for (long seed = 0; seed < MaxCommandedStrikes * MaxCommandedStrikes; seed++)
        {
            if (AnatomicalCombatResolver.SelectStrikeZone((ulong)seed, in health) == part) return seed;
        }
        return 0;
    }

    private static bool SameHealth(in PawnHealthSet a, in PawnHealthSet b)
    {
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            if (a.GetPartEfficiency((PawnBodyPartIndex)i) != b.GetPartEfficiency((PawnBodyPartIndex)i)) return false;
        }
        return a.BloodLoss == b.BloodLoss && a.Pain == b.Pain && a.IsDead == b.IsDead;
    }

    private void HostNext(int step, int frames)
    {
        _hostProofStep = step;
        _hostProofStartMs = Time.GetTicksMsec();
        _hostProofNextFrame = Engine.GetFramesDrawn() + frames;
    }

    private void CountHostProof(bool pass, string detail)
    {
        if (pass) _hostProofPass++;
        else _hostProofFail++;
        GD.Print($"[HostProof] {(pass ? "PASS" : "FAIL")}: {detail}");
    }

    private void FailHostProof(string reason)
    {
        CountHostProof(false, reason);
        FinishHostProof();
    }

    private void FinishHostProof()
    {
        _hostProofStep = 99;
        _fateProofSpiritDirection = SVector3.Zero;
        if (_isPaused) TogglePause();
        SafeQuitAutomatedCapture($"[HostProof] SUMMARY {(_hostProofFail == 0 && _hostProofPass > 0 ? "PASS" : "FAIL")}: {_hostProofPass} passed, {_hostProofFail} failed. Quitting.");
    }

    private void SaveHostShot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[HostProof] No viewport image for {fileName}.");
            return;
        }
        string dir = ResolveProofOutputDirectory("65_afterlife_host");
        System.IO.Directory.CreateDirectory(dir);
        string file = System.IO.Path.Combine(dir, fileName);
        GD.Print($"[HostProof] Screenshot {file}: {img.SavePng(file)}");
    }
}
