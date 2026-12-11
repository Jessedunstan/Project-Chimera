using Godot;
using Chimera.Core.Macro.Materials;
using System;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Macro.History;
using Chimera.Core.Physics.Traversal;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// In-game self-test: <c>--self-test</c>. After the chunk stream-in settles (bounded wait), it runs a table of runtime
/// checks on the live objects (not on source text). It logs one line for each check
/// (<c>[SelfTest] PASS name</c> or <c>[SelfTest] FAIL name: reason</c>), a summary line, and quits with exit code 0 when
/// all checks pass, or 1. Each check is the runtime form of a source-scan wiring test of ContractsAndArchitectureTests.
/// </summary>
public partial class MainWorld
{
    private const ulong SelfTestStreamTimeoutMs = 240000; // bounded wait for the chunk stream-in to settle
    private const ulong SelfTestTotalTimeoutMs = 480000;  // the whole self-test stops after this real time
    private const int SelfTestStableFrames = 120;         // frames with a constant chunk count before the checks start
    private const ulong SelfTestTickWindowMs = 2000;      // window for the worker tick count
    private const uint SelfTestMinTicksInWindow = 30;     // half of 60 Hz over the window: the machine can be loaded
    private const ulong SelfTestReplyWaitMs = 750;        // wait for the reply lines of one chat command
    private const ulong SelfTestPauseSettleMs = 300;      // a tick that runs when the pause starts can still finish
    private const ulong SelfTestPauseWindowMs = 1000;     // window in which a paused worker must not tick
    private const int SelfTestMinChunkNodes = 9;          // at least the 3 x 3 columns around the Hero have meshes
    private const float SelfTestColonistMaxDistanceM = 300.0f; // the colonist stays near the colony

    private static readonly string[] SelfTestCommands = { "/wounds", "/faith", "/stockpile" };

    private bool _autoSelfTest;
    private int _selfTestStep = -1;
    private int _selfTestStableFrames;
    private int _selfTestLastLoadedChunks = -1;
    private ulong _selfTestStartMs;
    private ulong _selfTestStepStartMs;
    private uint _selfTestTickMark;
    private int _selfTestLogMark;
    private int _selfTestCommandIndex;
    private int _selfTestPassed;
    private int _selfTestFailed;

    // The door approach results of the start-up shelter build (main room and brewery wing).
    private VoxelShelterBuilder.DoorApproach _mainDoorApproach;
    private VoxelShelterBuilder.DoorApproach _breweryDoorApproach;

    /// <summary>Keeps the door approach results of the shelter build and prints one start-up line per door.</summary>
    private void KeepDoorApproaches(VoxelShelterBuilder.DoorApproach main, VoxelShelterBuilder.DoorApproach brewery)
    {
        _mainDoorApproach = main;
        _breweryDoorApproach = brewery;
        GD.Print($"[MainWorld] Shelter main door: {DescribeDoorApproach(main)}");
        GD.Print($"[MainWorld] Shelter brewery door: {DescribeDoorApproach(brewery)}");
    }

    private static string DescribeDoorApproach(VoxelShelterBuilder.DoorApproach d) =>
        d.Open ? $"open, {d.DugCells.Count} cells dug ({d.Reason})" : $"CLOSED: {d.Reason}";

    /// <summary>The shelter waterworks cells, from the one layout function of the builder.</summary>
    private VoxelShelterBuilder.ShelterWaterworksLayout ShelterWaterworks =>
        VoxelShelterBuilder.ComputeWaterworksLayout((int)_shelterCenterPos.X, (int)_shelterCenterPos.Y, (int)_shelterCenterPos.Z);

    private void SelfTestReport(string name, bool pass, string detail)
    {
        if (pass)
        {
            _selfTestPassed++;
            GD.Print($"[SelfTest] PASS {name}: {detail}");
        }
        else
        {
            _selfTestFailed++;
            GD.Print($"[SelfTest] FAIL {name}: {detail}");
        }
    }

    private void ProcessMainWorldSelfTest()
    {
        const int done = 99;
        if (_selfTestStep >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_selfTestStep < 0)
        {
            _selfTestStartMs = now;
            _selfTestStepStartMs = now;
            _selfTestRuinsPlaced = _historicalRuins?.Count ?? 0; // the count right after start-up placement (the log prints it)
            _selfTestStep = 0;
            return;
        }

        if (now - _selfTestStartMs > SelfTestTotalTimeoutMs)
        {
            SelfTestReport("self_test_time", false, $"step {_selfTestStep} did not end in {SelfTestTotalTimeoutMs / 1000} s");
            FinishSelfTest();
            return;
        }

        switch (_selfTestStep)
        {
            case 0:
            {
                bool timedOut = now - _selfTestStepStartMs > SelfTestStreamTimeoutMs;
                if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _selfTestLastLoadedChunks))
                {
                    _selfTestLastLoadedChunks = _loadedChunkCount;
                    _selfTestStableFrames = 0;
                    return;
                }
                if (!timedOut && ++_selfTestStableFrames < SelfTestStableFrames) return;
                GD.Print($"[SelfTest] Stream-in {(timedOut ? "did NOT settle" : "settled")} after {(now - _selfTestStepStartMs) / 1000.0:F1} s: {_loadedChunkCount} chunks loaded, {_pendingChunkLoadCount} pending.");

                CheckHeroGroundAndHeadroom();
                CheckChunkMeshesAroundHero();
                CheckShelterWaterworksVoxels();
                CheckColonistJobState();

                _selfTestTickMark = _currentSimMicroTick;
                _selfTestStepStartMs = now;
                _selfTestStep = 1;
                return;
            }
            case 1:
            {
                if (now - _selfTestStepStartMs < SelfTestTickWindowMs) return;
                uint ticks = _currentSimMicroTick - _selfTestTickMark;
                SelfTestReport("sim_worker_ticks", ticks >= SelfTestMinTicksInWindow,
                    $"{ticks} worker ticks in {(now - _selfTestStepStartMs) / 1000.0:F1} s (need {SelfTestMinTicksInWindow}; paused {_isPaused})");
                _selfTestCommandIndex = 0;
                _selfTestStep = 2;
                return;
            }
            case 2:
                // Command Chat round trip through the real dispatcher (ExecuteDirectly -> OnCommandExecuted -> HandleChatCommand).
                _selfTestLogMark = _commandChat.LogMessageCount;
                _commandChat.ExecuteDirectly(SelfTestCommands[_selfTestCommandIndex]);
                _selfTestStepStartMs = now;
                _selfTestStep = 3;
                return;
            case 3:
            {
                if (now - _selfTestStepStartMs < SelfTestReplyWaitMs) return;
                string cmd = SelfTestCommands[_selfTestCommandIndex];
                int lines = _commandChat.LogMessageCount - _selfTestLogMark;
                // One line is the echo of the command itself; a working command adds at least one reply line.
                SelfTestReport($"chat_command {cmd}", lines >= 2, $"{lines} log lines (echo + {lines - 1} reply)");
                _selfTestCommandIndex++;
                _selfTestStep = _selfTestCommandIndex < SelfTestCommands.Length ? 2 : 4;
                return;
            }
            case 4:
                _isPaused = true;
                _selfTestStepStartMs = now;
                _selfTestStep = 5;
                return;
            case 5:
                if (now - _selfTestStepStartMs < SelfTestPauseSettleMs) return;
                _selfTestTickMark = _currentSimMicroTick;
                _selfTestStepStartMs = now;
                _selfTestStep = 6;
                return;
            case 6:
            {
                if (now - _selfTestStepStartMs < SelfTestPauseWindowMs) return;
                uint pausedTicks = _currentSimMicroTick - _selfTestTickMark;
                SelfTestReport("pause_stops_ticks", pausedTicks == 0, $"{pausedTicks} worker ticks in {SelfTestPauseWindowMs} ms while paused");
                _isPaused = false;
                _selfTestTickMark = _currentSimMicroTick;
                _selfTestStepStartMs = now;
                _selfTestStep = 7;
                return;
            }
            case 7:
            {
                if (now - _selfTestStepStartMs < SelfTestTickWindowMs) return;
                uint resumedTicks = _currentSimMicroTick - _selfTestTickMark;
                SelfTestReport("resume_restarts_ticks", resumedTicks >= SelfTestMinTicksInWindow,
                    $"{resumedTicks} worker ticks in {SelfTestTickWindowMs} ms after resume (need {SelfTestMinTicksInWindow})");
                RunLaneStateChecks();
                _selfTestCommandIndex = 0;
                _selfTestStep = 8;
                return;
            }
            case 8:
                // Lane command checks: one command, then a reply wait, then the check of the reply against live state.
                _selfTestLogMark = _commandChat.LogMessageCount;
                string? laneCommand = LaneCommandChecks[_selfTestCommandIndex].Command;
                if (laneCommand != null) _commandChat.ExecuteDirectly(laneCommand); // null: only wait, then check
                _selfTestStepStartMs = now;
                _selfTestTickMark = _currentSimMicroTick;
                _selfTestStep = 9;
                return;
            case 9:
            {
                var lane = LaneCommandChecks[_selfTestCommandIndex];
                uint ticks = _currentSimMicroTick - _selfTestTickMark;
                bool waited = ticks >= lane.WaitTicks || now - _selfTestStepStartMs > SelfTestLaneWaitLimitMs;
                if (now - _selfTestStepStartMs < SelfTestReplyWaitMs || !waited) return;
                int lines = _commandChat.LogMessageCount - _selfTestLogMark;
                string reply = _commandChat.RecentLogText(lines);
                RunGuarded(lane.Name, () => lane.Check(this, reply, ticks));
                _selfTestCommandIndex++;
                if (_selfTestCommandIndex < LaneCommandChecks.Length) _selfTestStep = 8;
                else _selfTestStep = 10;
                return;
            }
            default:
                // 10 and up: the fate check (MainWorld.SelfTest.Fate.cs), then the end.
                if (StepSelfTestFate(now)) FinishSelfTest();
                return;
        }
    }

    private const ulong SelfTestLaneWaitLimitMs = 20000;  // wall-clock limit of one lane command wait on a loaded machine
    private const float SelfTestGroveBoundM = 250.0f;     // elves must stay within this distance of the heart talan

    private delegate (bool Pass, string Detail) LaneCheck(MainWorld w, string reply, uint ticks);

    /// <summary>Lane checks that need a command: name, command, simulation ticks to wait, check. Hazard is last: it changes the weather.</summary>
    private static readonly (string Name, string? Command, uint WaitTicks, LaneCheck Check)[] LaneCommandChecks =
    {
        ("companions_listed", "/companions", 0, (w, reply, _) =>
        {
            if (w._companionRoster == null) return (false, "no companion roster");
            int named = 0;
            for (int i = 0; i < w._companionRoster.Count; i++) if (reply.Contains(w._companionRoster.GetName(i), StringComparison.Ordinal)) named++;
            return (w._companionRoster.Count == 7 && named == 7, $"roster {w._companionRoster.Count}, {named} of them named in the /companions reply");
        }),
        ("evolution_reported", "/evolution", 0, (w, reply, _) =>
        {
            int pops = w._evolutionPopulations.Length;
            return (w._evolvedLineages != null && pops > 0 && reply.Length > 0,
                $"lineages {(w._evolvedLineages == null ? "missing" : "present")}, {pops} populations, reply {reply.Length} chars");
        }),
        ("faith_prayer_refused_at_distance", "/pray", 0, (w, reply, _) =>
        {
            float d = w.HeroDistanceToAltar();
            bool far = d > w._faithSettings.AltarReachMeters;
            bool refused = reply.Contains("Go to the altar", StringComparison.Ordinal);
            return (far && refused, $"hero {d:F1} m from the altar (reach {w._faithSettings.AltarReachMeters:F1} m), refusal {(refused ? "shown" : "NOT shown")}");
        }),
        ("grapple_no_argument_prints_usage", "/grapple", 30, (w, reply, ticks) =>
        {
            // A bare /grapple prints the usage and does not throw the hook (before: it threw the hook).
            GrapplePhase after;
            lock (w._heroInputLock)
            {
                after = w._heroGrapple.Phase;
                if (after != GrapplePhase.Stowed) GrappleHookEngine.Release(ref w._heroGrapple);
            }
            bool usage = reply.Contains("Use /grapple throw", StringComparison.Ordinal);
            return (w._selfTestGrappleBefore == GrapplePhase.Stowed && after == GrapplePhase.Stowed && usage,
                $"hook {w._selfTestGrappleBefore} before, {after} {ticks} simulation ticks after /grapple; usage {(usage ? "shown" : "NOT shown")}");
        }),
        ("grapple_throw_and_release", "/grapple throw", 30, (w, reply, ticks) =>
        {
            // /grapple throw throws the hook along the camera aim through the real path; the check then lets go of the rope.
            GrapplePhase after;
            lock (w._heroInputLock)
            {
                after = w._heroGrapple.Phase;
                GrappleHookEngine.Release(ref w._heroGrapple);
            }
            return (w._selfTestGrappleBefore == GrapplePhase.Stowed && after != GrapplePhase.Stowed,
                $"hook {w._selfTestGrappleBefore} before, {after} {ticks} simulation ticks after /grapple throw, then released");
        }),
        ("castle_off", "/castle", 0, (w, reply, _) =>
            (w._castleEngine == null && w._castleStatus.Contains("off", StringComparison.Ordinal), $"engine {(w._castleEngine == null ? "none" : "RUNNING")}; status: {w._castleStatus}")),
        ("crab_spawned_feet_on_ground", "/crab", 120, (w, reply, ticks) =>
        {
            GiantCrabPose pose = w._crabLatestPose;
            int planted = 0, onTop = 0;
            for (int i = 0; i < pose.LegCount; i++)
            {
                if ((pose.PlantedMask & (1 << i)) == 0) continue;
                planted++;
                System.Numerics.Vector3 f = pose.Feet[i];
                var below = w._voxelWorld.GetVoxel((int)MathF.Floor(f.X), (int)MathF.Floor(f.Y - 0.25f), (int)MathF.Floor(f.Z));
                var at = w._voxelWorld.GetVoxel((int)MathF.Floor(f.X), (int)MathF.Floor(f.Y + 0.25f), (int)MathF.Floor(f.Z));
                if (below.IsSolid && !at.IsSolid) onTop++;
            }
            w._selfTestCrabCenter = pose.BodyCenter;
            return (w._crabSpawnCount > w._selfTestCrabSpawnsBefore && pose.LegCount > 0 && planted > 0 && onTop == planted,
                $"spawns {w._selfTestCrabSpawnsBefore} -> {w._crabSpawnCount}, {pose.LegCount} legs, {planted} planted, {onTop} of them on a solid voxel top, after {ticks} simulation ticks");
        }),
        ("crab_moves", null, 600, (w, reply, ticks) =>
        {
            float moved = System.Numerics.Vector3.Distance(w._crabLatestPose.BodyCenter, w._selfTestCrabCenter);
            return (moved >= 1.0f, $"body moved {moved:F2} m in {ticks} simulation ticks (need 1 m)");
        }),
        ("crab_remove", "/crab remove", 30, (w, reply, ticks) =>
        {
            // The worker drops its walker at its next step: a reference read after the ticks (self-test only).
            bool gone = w._crabDeckReplica == null && w._crabPresenter == null && w._crabNomad == null;
            return (gone && reply.Contains("is gone", StringComparison.Ordinal),
                $"replica {(w._crabDeckReplica == null ? "none" : "PRESENT")}, presenter {(w._crabPresenter == null ? "none" : "PRESENT")}, walker {(w._crabNomad == null ? "none" : "PRESENT")} {ticks} simulation ticks after /crab remove");
        }),
        ("possession_roundtrip_possess", "/possess", 30, (w, reply, ticks) => w.CheckPossessionBegins(ticks)),
        ("possession_roundtrip_move", null, 120, (w, reply, ticks) => w.CheckPossessionMoves(ticks)),
        ("possession_roundtrip", "/possess off", 30, (w, reply, ticks) => w.CheckPossessionReleased(ticks)),
        ("possession_red_lizard", "/possess red", 30, (w, reply, ticks) => w.CheckPossessionSpecies(Chimera.Core.Ecology.CreatureSpeciesId.RedLizardApex, ticks)),
        ("possession_red_lizard_off", "/possess off", 30, (w, reply, ticks) => w.CheckPossessionReleased(ticks)),
        ("possession_cyan_lizard", "/possess cyan", 30, (w, reply, ticks) => w.CheckPossessionSpecies(Chimera.Core.Ecology.CreatureSpeciesId.CyanLizard, ticks)),
        ("possession_cyan_lizard_off", "/possess off", 30, (w, reply, ticks) => w.CheckPossessionReleased(ticks)),
        ("sailing_island_spawn", "/island", 30, (w, reply, ticks) =>
        {
            SkyIslandPose p = w._skyIslandLatestPose;
            return (w._skyIslandReplica != null && p.Tick != 0 && p.EquilibriumAltitudeM > 0f,
                $"pose tick {p.Tick} after {ticks} simulation ticks, centre of mass {p.CenterOfMass}, float height {p.EquilibriumAltitudeM:F1} m, mass {p.MassKg:F0} kg");
        }),
        ("sailing_island_board", "/island board", 240, (w, reply, ticks) =>
        {
            bool grounded;
            lock (w._heroInputLock) grounded = w._heroKinematicBody.IsGrounded;
            w._selfTestIslandLocalStart = w.HeroIslandLocal();
            w._selfTestIslandComStart = w._skyIslandLatestPose.CenterOfMass;
            return (w._heroIslandRide.OnDeck && grounded, $"Hero on deck {w._heroIslandRide.OnDeck}, grounded {grounded}, deck-local {w._selfTestIslandLocalStart}, {ticks} simulation ticks after /island board");
        }),
        ("sailing_island_ride", "/island sail 1", 900, (w, reply, ticks) =>
        {
            SkyIslandPose p = w._skyIslandLatestPose;
            float sailed = Horizontal(p.CenterOfMass - w._selfTestIslandComStart);
            float drift = System.Numerics.Vector3.Distance(w.HeroIslandLocal(), w._selfTestIslandLocalStart);
            float bound = w.SkyIslandSettingsNow.RideDriftBoundM;
            return (w._heroIslandRide.OnDeck && sailed >= 1f && drift < bound,
                $"island sailed {sailed:F1} m in {ticks} simulation ticks (speed {p.HorizontalSpeed:F2} m/s, sail {p.Sail01:F2}); Hero on deck {w._heroIslandRide.OnDeck}, drift {drift:F3} m (bound {bound:F2} m)");
        }),
        ("hazard_next_moves_phase", "/hazard next", 60, (w, reply, ticks) =>
            (w._hazardCycle.CurrentPhase != w._selfTestHazardPhaseBefore,
             $"phase {w._selfTestHazardPhaseBefore} -> {w._hazardCycle.CurrentPhase} after {ticks} simulation ticks (not restored: the cycle moves on by itself)")),
    };

    private RainHazardPhase _selfTestHazardPhaseBefore;
    private GrapplePhase _selfTestGrappleBefore;
    private int _selfTestCrabSpawnsBefore;
    private int _selfTestRuinsPlaced;
    private System.Numerics.Vector3 _selfTestCrabCenter;
    private System.Numerics.Vector3 _selfTestIslandLocalStart, _selfTestIslandComStart;

    /// <summary>Runs one check; an exception is a FAIL with its message, so one lane cannot stop the others.</summary>
    private void RunGuarded(string name, Func<(bool Pass, string Detail)> check)
    {
        try
        {
            var (pass, detail) = check();
            SelfTestReport(name, pass, detail);
        }
        catch (Exception ex)
        {
            SelfTestReport(name, false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>Lane checks that read live state only, with no command.</summary>
    private void RunLaneStateChecks()
    {
        _selfTestHazardPhaseBefore = _hazardCycle.CurrentPhase;
        _selfTestGrappleBefore = _heroGrapple.Phase;
        _selfTestCrabSpawnsBefore = _crabSpawnCount;

        RunGuarded("market_prices_respond", CheckMarketPricesRespond);

        RunGuarded("companions_roster", () =>
        {
            int n = _companionRoster?.Count ?? 0;
            return (n == 7, $"{n} companions in the roster (need 7; positions are not published, so no ground check)");
        });

        RunGuarded("history_ruins", () =>
        {
            int ruins = _historicalRuins?.Count ?? 0;
            int span = _chronicleGenerator.SpanYears;
            if (ruins == 0) return (false, $"chronicle {span} years, no ruin in the registry");
            // Registry state always; the plan voxels only when a ruin chunk is loaded (no teleport in the self-test).
            Vector3 hero = _cameraController.HeroPosition;
            int best = -1;
            float bestDist = float.MaxValue, nearestAny = float.MaxValue;
            for (int i = 0; i < ruins; i++)
            {
                var r = _historicalRuins![i];
                float d = new Vector2((r.MinX + r.MaxX) / 2 - hero.X, (r.MinZ + r.MaxZ) / 2 - hero.Z).Length();
                nearestAny = MathF.Min(nearestAny, d);
                var v0 = r.Voxels[0];
                if (!_voxelWorld.TryGetChunk(VoxelWorld.WorldToChunk(v0.X, v0.Y, v0.Z, out _, out _, out _), out _)) continue;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            bool registryOk = span == ChronicleHistorySettings.Default.SpanYears && ruins == _selfTestRuinsPlaced;
            string registry = $"chronicle {span} years (settings {ChronicleHistorySettings.Default.SpanYears}), {ruins} ruins in the registry (placed at start-up {_selfTestRuinsPlaced})";
            if (best < 0) return (registryOk, $"{registry}; voxels not checked: no ruin chunk is loaded (nearest {nearestAny:F0} m)");
            var plan = _historicalRuins![best];
            int voxels = CountRuinVoxelsInWorld(plan);
            return (registryOk && voxels > 0, $"{registry}; ruin {best} at {bestDist:F0} m has a loaded chunk: {voxels} of {plan.Voxels.Length} plan voxels in the world");
        });

        RunGuarded(_elfRenderCount > 0 ? "elves_in_grove" : "elves_settlement_planned", () =>
        {
            int count = _elfRenderCount;
            if (count == 0)
            {
                float groveDistance = _elvenHeartTalanPos.DistanceTo(_shelterCenterPos);
                return (_elvenSettlement != null, $"settlement {(_elvenSettlement == null ? "missing" : "planned")}, heart talan {groveDistance:F0} m from the shelter; " +
                    $"no elf is projected out of range, so elf positions are NOT checked; HUD: {_elvenHudStatus}");
            }
            var elves = _elfRenderBuffers[_elfRenderFrontIndex];
            int inSolid = 0, outside = 0;
            for (int i = 0; i < count; i++)
            {
                var p = elves[i].Position;
                if (_voxelWorld.GetVoxel((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y + 0.5f), (int)MathF.Floor(p.Z)).IsSolid) inSolid++;
                if (new Vector3(p.X, p.Y, p.Z).DistanceTo(_elvenHeartTalanPos) > SelfTestGroveBoundM) outside++;
            }
            return (count > 0 && inSolid == 0 && outside == 0, $"{count} elves, {inSolid} inside a solid voxel, {outside} beyond {SelfTestGroveBoundM} m of the heart talan");
        });

        RunGuarded("combat_hero_healthy", () =>
        {
            var h = HeroHealthView();
            return (!h.IsDead && h.BloodLoss < 0.01f, $"dead {h.IsDead}, blood loss {h.BloodLoss:F3}, health {h.GetOverallHealthFraction():P0} (state only: wound and heal not driven)");
        });

        RunGuarded("faith_altar_voxels", () =>
        {
            bool solid = _faithAltarPlaced && _voxelWorld.GetVoxel(_faithAltarX, _faithAltarMaxY, _faithAltarZ).IsSolid;
            return (solid, $"altar placed {_faithAltarPlaced}, top voxel ({_faithAltarX}, {_faithAltarMaxY}, {_faithAltarZ}) solid {solid}");
        });

        RunGuarded("shelter_door_walkable", () =>
        {
            // The same query as the Core door path test (Behaviour tests), on the live world: the first standable cell south of the main
            // doorway (within the approach bound) must reach the shelter floor centre on foot.
            string report = $"report: main {DescribeDoorApproach(_mainDoorApproach)}; brewery {DescribeDoorApproach(_breweryDoorApproach)}";
            if (!_mainDoorApproach.Open)
            {
                // The site search (VoxelShelterBuilder.ChooseShelterOrigin) makes an open main door the rule: closed for any reason is a defect.
                return (false, $"main door closed, path not checked; {report}");
            }
            int ox = (int)_shelterCenterPos.X, oy = (int)_shelterCenterPos.Y, oz = (int)_shelterCenterPos.Z;
            int doorX = ox + 2, doorZ = oz + VoxelShelterBuilder.ShelterLength - 1;
            for (int z = doorZ + 1; z <= doorZ + VoxelShelterBuilder.DoorApproachMaxCells + 1; z++)
            {
                for (int y = oy - 1; y <= oy + VoxelShelterBuilder.DoorApproachMaxCells; y++)
                {
                    if (!Chimera.Core.Navigation.VoxelPathfinder.IsValidStandPosition(_voxelWorld, doorX, y, z)) continue;
                    var from = Chimera.Core.Navigation.ZeroAllocPathfinderSteering.ResolveFootBlock(_voxelWorld, new System.Numerics.Vector3(doorX, y + 1, z));
                    var to = Chimera.Core.Navigation.ZeroAllocPathfinderSteering.ResolveFootBlock(_voxelWorld, new System.Numerics.Vector3(ox + 2, oy + 1, oz + 2));
                    bool ok = new Chimera.Core.Navigation.VoxelPathfinder().FindPath(_voxelWorld, from, to).Success;
                    // The brewery wing floor centre, through the inside doorway from the main room.
                    var wing = Chimera.Core.Navigation.ZeroAllocPathfinderSteering.ResolveFootBlock(_voxelWorld, new System.Numerics.Vector3(ox - 2, oy + 1, oz + 2));
                    bool wingOk = new Chimera.Core.Navigation.VoxelPathfinder().FindPath(_voxelWorld, from, wing).Success;
                    return (ok && wingOk, $"first standable cell outside the main door ({doorX}, {y}, {z}); path to the floor centre {to}: {ok}; path to the brewery wing floor centre {wing}: {wingOk}; {report}");
                }
            }
            return (false, $"no standable cell within {VoxelShelterBuilder.DoorApproachMaxCells + 1} cells south of the main door ({doorX}, {doorZ}); {report}");
        });

        RunGuarded("hero_backpack_view", () =>
        {
            bool ok = _heroBackpackView != null;
            return (ok, $"published backpack view {(ok ? "present" : "missing")} (state only: no insert and take round trip yet)");
        });

        RunGuarded("tree_gouge_mass", RunTreeGougeSelfCheck);
    }

    private void FinishSelfTest()
    {
        _selfTestStep = 99;
        int exitCode = _selfTestFailed == 0 && _selfTestPassed > 0 ? 0 : 1;
        SafeQuitAutomatedCapture(
            $"[SelfTest] SUMMARY {(exitCode == 0 ? "PASS" : "FAIL")}: {_selfTestPassed} passed, {_selfTestFailed} failed, {(Time.GetTicksMsec() - _selfTestStartMs) / 1000.0:F1} s. Exit code {exitCode}.");
        // The shared quit asks for exit code 0; a later Quit call sets the exit code of the same quit.
        if (exitCode != 0) GetTree().Quit(exitCode);
    }

    /// <summary>The Hero stands on a solid voxel and has 2 free voxels of head room (Law IV spawn rule).</summary>
    private void CheckHeroGroundAndHeadroom()
    {
        Vector3 feet = _cameraController.HeroPosition;
        int x = Mathf.FloorToInt(feet.X);
        int z = Mathf.FloorToInt(feet.Z);
        int groundY = Mathf.FloorToInt(feet.Y - 0.25f);
        Chimera.Core.Voxels.Voxel ground = _voxelWorld.GetVoxel(x, groundY, z);
        Chimera.Core.Voxels.Voxel body = _voxelWorld.GetVoxel(x, groundY + 1, z);
        Chimera.Core.Voxels.Voxel head = _voxelWorld.GetVoxel(x, groundY + 2, z);
        bool pass = ground.IsSolid && !body.IsSolid && !head.IsSolid;
        SelfTestReport("hero_ground_headroom", pass,
            $"feet {feet}, ground cell y {groundY} = {ground.Material} (solid {ground.IsSolid}), above = {body.Material}, {head.Material}");
    }

    /// <summary>The streamer loaded chunks and the presentation has chunk mesh nodes around the Hero.</summary>
    private void CheckChunkMeshesAroundHero()
    {
        int nodes = _voxelPresentation.ActiveChunkNodeCount;
        bool pass = _loadedChunkCount > 0 && nodes >= SelfTestMinChunkNodes;
        SelfTestReport("chunk_meshes_around_hero", pass, $"{_loadedChunkCount} chunks loaded, {nodes} chunk mesh nodes (need {SelfTestMinChunkNodes})");
    }

    /// <summary>The shelter waterworks exist as real voxels at the cells that the builder layout gives.</summary>
    private void CheckShelterWaterworksVoxels()
    {
        VoxelShelterBuilder.ShelterWaterworksLayout w = ShelterWaterworks;
        int y = w.SurfaceY;
        (string Part, int X, int Y, int Z, MaterialId Expected)[] cells =
        {
            ("sluice gate blade", w.SluiceGateX, y + 1, w.SluiceGateZ, MaterialId.MetalBronze),
            ("sluice siphon hood", w.SluiceGateX, y + 2, w.SluiceGateZ, MaterialId.RockGranite),
            ("dam north pier", w.DamX, y + 1, w.DamZ - 1, MaterialId.RockGranite),
            ("dam south pier", w.DamX, y + 1, w.DamZ + 1, MaterialId.RockGranite),
            ("waterwheel hub", w.WaterwheelX, y + 2, w.WaterwheelZ, MaterialId.MetalBronze),
            ("farm silt bed", w.FarmX - 1, y, w.FarmZ - 1, MaterialId.SoilSilt),
        };
        int good = 0;
        string firstBad = "";
        foreach (var c in cells)
        {
            MaterialId actual = _voxelWorld.GetVoxel(c.X, c.Y, c.Z).Material;
            if (actual == c.Expected) good++;
            else if (firstBad.Length == 0) firstBad = $"; {c.Part} at ({c.X}, {c.Y}, {c.Z}) is {actual}, expected {c.Expected}";
        }
        SelfTestReport("shelter_waterworks_voxels", good == cells.Length, $"{good} of {cells.Length} key cells correct{firstBad}");
    }

    /// <summary>The colonist exists near the colony and its job driver has a job state.</summary>
    private void CheckColonistJobState()
    {
        if (_colonistJobDriver == null || _creatureAgents == null || _creatureAgents.Length <= TalkingColonistSlot)
        {
            SelfTestReport("colonist_job_state", false, "no colonist job driver or no colonist agent");
            return;
        }
        System.Numerics.Vector3 p = _creatureAgents[TalkingColonistSlot].Position;
        float distance = new Vector3(p.X, p.Y, p.Z).DistanceTo(_shelterCenterPos);
        bool pass = float.IsFinite(distance) && distance <= SelfTestColonistMaxDistanceM;
        SelfTestReport("colonist_job_state", pass, $"job {_colonistJobDriver.CurrentJob}, at {p}, {distance:F1} m from the shelter");
    }
}
