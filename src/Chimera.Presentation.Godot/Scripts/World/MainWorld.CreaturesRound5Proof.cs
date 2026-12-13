using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture of creatures round 5: <c>--capture-creatures-round5-proof</c> on the TEST SEED. One <c>[Round5Proof]
/// PASS|FAIL step</c> line per step; every wait has a time limit; 3 pictures in <c>TESTS/proofs/70_creatures_round_5</c>.
/// A. The wait rule (<see cref="BodyChunkResidency"/>): the Cyan Lizard gets wings (<c>/fly on</c>, debug) and flies away
///    until the collision chunks of the idle Hero and of the White Lizard (its AI stands still) are really unloaded; both
///    hold there; the Cyan flies back; the Hero and the White Lizard stand where they stood, alive, on solid ground.
/// B. The genome: the White Lizard earns the points, buys wings (<c>/adapt wings</c>) and lays an offspring (<c>/offspring</c>).
///    The offspring climbs straight up and the player leaves it in the air: the AI offspring has the wing trait in its
///    genome and brakes the fall with the wings (the AI use of wings).
/// C. Wings as extra legs: the Red Apex is too heavy to climb a wall; with wings (<c>/fly on</c>) its wing hands carry it up.
/// </summary>
public partial class MainWorld
{
    private const float Round5ExtraChunks = 3f;               // the flight goes this many chunks past the Hero's unload radius
    private const ulong Round5UnloadTimeoutMs = 90000;        // real time for the chunks of the Hero and the lizard to unload
    private const ulong Round5ReloadTimeoutMs = 180000;       // real time for them to load again
    private const ulong Round5HoldTicks = 300;                // game ticks the bodies must hold with their chunks unloaded
    private const ulong Round5SettleTicks = 120;              // game ticks after the reload before the position check
    private const float Round5HoldToleranceMeters = 0.01f;    // the bodies do not move while they wait
    private const float Round5ReturnStopMeters = 16f;         // the return flight aims to land this far before the Hero
    private const float Round5ReleaseHeightMeters = 12f;      // the Cyan is released at least this high over the floor (A2)
    private const float Round5GlideReserve = 0.7f;            // the share of the still-air glide distance that a leg counts on
    private const ulong Round5LegTimeoutMs = 600000;          // real time for one flight leg (walk, take-off, cruise, landing; a loaded machine runs the game slower)
    private const ulong Round5LandTimeoutMs = 300000;         // real time for the glide down to a landing
    private const ulong Round5AiLandTimeoutMs = 120000;
    private const ulong Round5PushTicks = 180;                // game ticks the Red pushes into the wall without wings
    private const ulong Round5ClimbTimeoutMs = 90000;
    private const float Round5ArriveMeters = 0.3f;            // the body centre this close to the wall foot cell centre
    private const int Round5WallCandidates = 8;               // buffer capacity: wall feet the walk tries, nearest first
    private const ulong Round5WallTryTicks = 600;             // game ticks to reach one wall foot

    private bool _autoCaptureCreaturesRound5Proof;
    private int _r5Step = -1;
    private int _r5StableFrames;
    private int _r5LastLoadedChunks = -1;
    private int _r5NextDrawnFrame;
    private ulong _r5WaitStartMs;
    private int _r5Passed, _r5Failed;
    private ulong _r5Tick;
    private SVector3 _r5Hero0, _r5White0;      // before the flight
    private SVector3 _r5HeroHold, _r5WhiteHold; // when both chunks were unloaded
    private float _r5HeroMoved, _r5WhiteMoved;
    private bool _r5StayedUnloaded;
    private VoxelChunk? _r5HeroChunkAtStart; // diagnostic (worker)
    private SVector3 _r5TakeOff;
    private float _r5ReleaseFloorY, _r5ReleaseFeetY;
    private ulong _r5ReleaseTick;
    private float _r5Points;
    private uint _r5GenerationBefore;
    private SVector3 _r5WallStart;
    private SVector3 _r5WallDir;
    private bool _r5WallPicture;
    private readonly List<(int X, int Y, int Z, int Dx, int Dz)> _r5Walls = new();
    private int _r5WallIndex;
    private bool _r5HeldWithoutWings;

    // One flight leg: walk to open sky, take off, climb, fly the heading to the leg distance, glide and land.
    private int _r5Leg;
    private float _r5LegDistance;
    private ulong _r5LegStartMs;
    private string _r5LegResult = "";
    private float _r5LegGroundY;      // the ground height that the glide estimate of the leg uses
    private SVector3? _r5LegDestination; // the return leg glides to the Hero and circles there until it lands

    /// <summary>Worker to main thread (proof only): the AI lizard bodies and agents after the creature step.</summary>
    private readonly record struct LizardBodiesView(ulong Tick, KinematicBodyState White, CreatureAgent WhiteAgent, KinematicBodyState Cyan, CreatureAgent CyanAgent, string Streaming);
    private readonly PublishedValue<LizardBodiesView> _lizardBodiesView = new();

    /// <summary>Simulation worker, after the lizards step: publishes their bodies for this proof.</summary>
    private void PublishLizardBodiesForRound5Proof(ulong microTick)
    {
        if (!_autoCaptureCreaturesRound5Proof || _creatureAgents.Length <= CyanLizardSlot) return;
        string streaming = "";
        if (_r5Step <= 1 && _r5HeroChunkAtStart == null) _voxelWorld.TryGetChunk(GroundChunk(_heroKinematicBody.Position), out _r5HeroChunkAtStart);
        if (_r5Step == 4 && _streamer != null && microTick % 60 == 0)
        {
            ChunkCoord h = GroundChunk(_heroKinematicBody.Position), w = GroundChunk(_whiteLizardBody.Position);
            _voxelWorld.TryGetChunk(h, out VoxelChunk? hc);
            var sb = new System.Text.StringBuilder();
            int untracked = 0;
            foreach (var pair in _voxelWorld.Chunks)
            {
                if (_streamer.IsChunkLoaded(pair.Key)) continue;
                if (untracked++ < 12) sb.Append($" {pair.Key}:{pair.Value.NonAirCount}{(pair.Value.IsAwaitingTerrain ? "a" : "")}");
            }
            streaming = $"streamer centre {_streamer.CurrentCenter}, streamer loaded {_streamer.LoadedCount}, world chunks {_voxelWorld.ChunkCount}, pending unloads {_streamer.PendingUnloadCount}; Hero chunk {h}: streamer has {_streamer.IsChunkLoaded(h)}, same object as at start {ReferenceEquals(hc, _r5HeroChunkAtStart)}, non-air {hc?.NonAirCount}; White chunk {w}: streamer has {_streamer.IsChunkLoaded(w)}; {untracked} untracked chunks (coord:non-air):{sb}";
        }
        else if ((_r5Step == 3 || _r5Step == 6) && _streamer != null && microTick % 60 == 0 && BodyChunkResidency.MustWait(_voxelWorld, in _cyanLizardBody))
        {
            // Why the flying body waits: its collision chunks that are not resident.
            SVector3 p = _cyanLizardBody.Position, e = _cyanLizardBody.HalfExtents;
            var sb = new System.Text.StringBuilder();
            for (int cx = (int)MathF.Floor(p.X - e.X - 1f) >> 4; cx <= ((int)MathF.Floor(p.X + e.X + 1f) >> 4); cx++)
                for (int cy = (int)MathF.Floor(p.Y - 1f) >> 4; cy <= ((int)MathF.Floor(p.Y + (2f * e.Y) + 1f) >> 4); cy++)
                    for (int cz = (int)MathF.Floor(p.Z - e.Z - 1f) >> 4; cz <= ((int)MathF.Floor(p.Z + e.Z + 1f) >> 4); cz++)
                    {
                        var c = new ChunkCoord(cx, cy, cz);
                        if (BodyChunkResidency.IsResident(_voxelWorld, c)) continue;
                        bool exists = _voxelWorld.TryGetChunk(c, out VoxelChunk? ch);
                        sb.Append($" {c}: in world {exists}, awaits terrain {ch?.IsAwaitingTerrain}, streamer has {_streamer.IsChunkLoaded(c)}, awaiting load {_streamer.IsAwaitingLoad(c)}, retiring {_streamer.IsRetiring(c)};");
                    }
            streaming = $"the flying body waits at {Vec(p)}; streamer centre {_streamer.CurrentCenter}, pending loads {_streamer.PendingLoadCount}:{sb}";
        }
        else if (_lizardBodiesView.TryRead(out LizardBodiesView last)) streaming = last.Streaming;
        _lizardBodiesView.Publish(new LizardBodiesView(microTick, _whiteLizardBody, _creatureAgents[WhiteLizardSlot], _cyanLizardBody, _creatureAgents[CyanLizardSlot], streaming));
    }

    private void Round5Report(string step, bool pass, string detail)
    {
        if (pass) _r5Passed++; else _r5Failed++;
        GD.Print($"[Round5Proof] {(pass ? "PASS" : "FAIL")} {step}: {detail}");
    }

    private void ProcessCreaturesRound5ProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _r5Step >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_r5Step < 0)
        {
            _commandChat.Visible = false; // the HUD strip stays: it is part of the pictures
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _r5WaitStartMs = now;
            _r5Step = 0;
            return;
        }
        _lizardBodiesView.TryRead(out LizardBodiesView liz);
        if (_r5Step == 0)
        {
            bool timedOut = now - _r5WaitStartMs > PossessionProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _r5LastLoadedChunks || liz.Tick == 0))
            {
                _r5LastLoadedChunks = _loadedChunkCount;
                _r5StableFrames = 0;
                return;
            }
            if (!timedOut && ++_r5StableFrames < PossessionProofStableFrames) return;
            if (timedOut) GD.Print($"[Round5Proof] Chunk streaming did not settle in {PossessionProofStreamTimeoutMs / 1000} s. The proof goes on.");
            HandleChatCommand("/hazard end"); // no den trip: the White Lizard's AI stands still
            _r5Hero0 = HeroBodyPosition();
            _r5White0 = liz.White.Position;
            bool ready = liz.WhiteAgent.IsAlive && liz.White.IsGrounded && !BodyChunkResidency.MustWait(_voxelWorld, liz.White) && !HeroMustWait();
            Round5Report("start", ready, $"Hero feet {Vec(_r5Hero0)} (chunk {GroundChunk(_r5Hero0)}), White Lizard feet {Vec(_r5White0)} (chunk {GroundChunk(_r5White0)}) grounded {liz.White.IsGrounded}, both resident; render distance {_config.RenderDistanceChunks} chunks, unload distance {_config.UnloadDistanceChunks} chunks, {_streamingSettings.ChunkUnloadsPerTick} unloads per tick; flight energy {_possession.Settings.FlightEnergyJoulesPerKg:F0} J/kg.");
            if (!ready) { FinishRound5Proof(); return; }
            HandleChatCommand("/possess cyan");
            _r5WaitStartMs = now;
            _r5Step = 1;
            return;
        }

        PossessionView v = _possessionView;
        if (Engine.GetFramesDrawn() < _r5NextDrawnFrame) return;
        switch (_r5Step)
        {
            case 1: // A: the Cyan Lizard with wings (debug, no points)
                if (!v.Active && now - _r5WaitStartMs < PossessionProofReplyTimeoutMs) return;
                if (!v.Active || v.State.Species != CreatureSpeciesId.CyanLizard) { Round5Report("possess_cyan", false, "no Cyan Lizard possession in time"); FinishRound5Proof(); return; }
                HandleChatCommand("/fly on");
                _r5WaitStartMs = now;
                _r5Step = 2;
                return;
            case 2:
                if (!v.State.HasWings && now - _r5WaitStartMs < PossessionProofReplyTimeoutMs) return;
                Round5Report("cyan_wings", v.State.HasWings && v.Wings.CanTakeOff, $"{v.State.Species} {CreatureMass(v):F2} kg, energy {(1f - v.Hunger) * 100f:F0}%: {WingNumbersText(v.Wings)}.");
                if (!v.State.HasWings || !v.Wings.CanTakeOff) { FinishRound5Proof(); return; }
                PlanFlightProofHeading(in v);
                StartRound5Leg((_config.UnloadDistanceChunks + Round5ExtraChunks) * VoxelChunk.SizeX, now);
                _r5Step = 3;
                return;
            case 30: // A2: the offspring walks to open sky, then climbs straight up with Space (no move key: no airspeed)
            {
                bool there = v.Body.IsGrounded && Flat(v.Body.Position - _flightProofSpot) <= FlightProofSpotMeters;
                AimPossessionCameraAt(v.Body.Position, _flightProofSpot);
                if (!there && now - _r5WaitStartMs < FlightProofWalkTimeoutMs) return;
                _possessionScriptedTarget = null;
                _r5ReleaseFloorY = FloorTopBelow(v.Body.Position + new SVector3(0f, 0.5f, 0f));
                _possessionScriptedRelease = true;
                _r5WaitStartMs = now;
                _r5Step = 31;
                return;
            }
            case 31: // at the release height the player leaves the offspring in the air: its AI takes it
            {
                bool high = v.Body.Position.Y >= _r5ReleaseFloorY + Round5ReleaseHeightMeters;
                if (!high && now - _r5WaitStartMs < FlightProofClimbTimeoutMs) return;
                _possessionScriptedRelease = false;
                _r5ReleaseFeetY = v.Body.Position.Y;
                _r5ReleaseFloorY = FloorTopBelow(v.Body.Position);
                _r5ReleaseTick = v.Tick;
                _r5TakeOff = v.Body.Position;
                Round5Report("climb_and_release", high, $"climbed to {_r5ReleaseFeetY - _r5ReleaseFloorY:F1} m over the floor at {Vec(v.Body.Position)}, airspeed {v.Flight.Airspeed:F1} m/s, energy {(1f - v.Hunger) * 100f:F0}%; /possess off in the air.");
                HandleChatCommand("/possess off");
                _r5WaitStartMs = now;
                _r5Step = 32;
                return;
            }
            case 3: // fly out past the Hero's unload radius and land
            {
                if (!StepRound5Leg(in v, now)) return;
                bool ok = _r5LegResult.Length == 0;
                float fromHero = Flat(v.Body.Position - _r5Hero0);
                Round5Report("fly_away", ok, ok ? $"landed at {Vec(v.Body.Position)}, {Flat(v.Body.Position - _r5TakeOff):F0} m from the take-off, {fromHero:F0} m from the Hero (unload radius {_config.UnloadDistanceChunks * VoxelChunk.SizeX} m); streaming centre chunk ({_streamingCenterChunkX}, {_streamingCenterChunkZ}), energy {(1f - v.Hunger) * 100f:F0}%." : _r5LegResult);
                if (!ok) { FinishRound5Proof(); return; }
                SaveRound5Screenshot("1_far_from_the_hero.png");
                _r5WaitStartMs = now;
                _r5Step = 4;
                return;
            }
            case 4: // the collision chunks of the Hero and of the White Lizard really unload
            {
                bool heroWaits = HeroMustWait();
                bool whiteWaits = BodyChunkResidency.MustWait(_voxelWorld, liz.White);
                if (!(heroWaits && whiteWaits) && now - _r5WaitStartMs < Round5UnloadTimeoutMs) return;
                SVector3 hero = HeroBodyPosition();
                Round5Report("chunks_unloaded", heroWaits && whiteWaits,
                    $"after {(now - _r5WaitStartMs) / 1000.0:F1} s: Hero ground chunk {GroundChunk(hero)} resident (loaded with terrain) {BodyChunkResidency.IsResident(_voxelWorld, GroundChunk(hero))}, a Hero collision chunk missing {heroWaits}, Hero waits {_heroWaitsForPossessionGround}; White Lizard ground chunk {GroundChunk(liz.White.Position)} resident {BodyChunkResidency.IsResident(_voxelWorld, GroundChunk(liz.White.Position))}, a White collision chunk missing {whiteWaits}; {_loadedChunkCount} chunks loaded; {liz.Streaming}.");
                if (!(heroWaits && whiteWaits)) { FinishRound5Proof(); return; }
                _r5HeroHold = hero;
                _r5WhiteHold = liz.White.Position;
                _r5HeroMoved = _r5WhiteMoved = 0f;
                _r5StayedUnloaded = true;
                _r5Tick = v.Tick;
                _r5WaitStartMs = now;
                _r5Step = 5;
                return;
            }
            case 5: // both hold while their chunks are gone (before the rule an unloaded chunk read as air: the body fell)
            {
                _r5HeroMoved = MathF.Max(_r5HeroMoved, (HeroBodyPosition() - _r5HeroHold).Length());
                _r5WhiteMoved = MathF.Max(_r5WhiteMoved, (liz.White.Position - _r5WhiteHold).Length());
                _r5StayedUnloaded &= HeroMustWait() && BodyChunkResidency.MustWait(_voxelWorld, liz.White);
                if (v.Tick - _r5Tick < Round5HoldTicks && now - _r5WaitStartMs < Round5UnloadTimeoutMs) return;
                bool pass = v.Tick - _r5Tick >= Round5HoldTicks && _r5StayedUnloaded && _r5HeroMoved <= Round5HoldToleranceMeters && _r5WhiteMoved <= Round5HoldToleranceMeters;
                Round5Report("bodies_hold_while_unloaded", pass,
                    $"{v.Tick - _r5Tick} game ticks with the chunks unloaded (needed {Round5HoldTicks}, unloaded all the time {_r5StayedUnloaded}): the Hero moved at most {_r5HeroMoved:F4} m, the White Lizard at most {_r5WhiteMoved:F4} m (tolerance {Round5HoldToleranceMeters} m); White velocity {Vec(liz.White.Velocity)}.");
                if (!pass) { FinishRound5Proof(); return; }
                _flightProofHeading = Normalized(_r5Hero0 - v.Body.Position);
                _flightProofCruiseY = MathF.Max(_flightProofCruiseY, v.Body.Position.Y + FlightProofClearanceMeters);
                StartRound5Leg(MathF.Max(0f, Flat(_r5Hero0 - v.Body.Position) - Round5ReturnStopMeters), now);
                _r5LegGroundY = _r5Hero0.Y;
                _r5LegDestination = _r5Hero0;
                _r5Step = 6;
                return;
            }
            case 6: // fly back and land near the Hero; then the player leaves the Cyan (the streaming follows the Hero again)
            {
                if (!StepRound5Leg(in v, now)) return;
                bool ok = _r5LegResult.Length == 0;
                Round5Report("fly_back", ok, ok ? $"landed at {Vec(v.Body.Position)}, {Flat(v.Body.Position - _r5Hero0):F0} m from the Hero, energy {(1f - v.Hunger) * 100f:F0}%." : $"{_r5LegResult} Last wait: {liz.Streaming}");
                if (!ok) { FinishRound5Proof(); return; }
                HandleChatCommand("/possess off");
                _r5WaitStartMs = now;
                _r5Tick = 0;
                _r5Step = 7;
                return;
            }
            case 32: // A2: the AI offspring brakes the fall with the wings of its genome
            {
                bool landed = _aiLizardLanding.TryRead(out AiLizardLanding landing) && landing.AgentIndex == WhiteLizardSlot && landing.Tick > _r5ReleaseTick;
                if (!landed && now - _r5WaitStartMs < Round5AiLandTimeoutMs) return;
                CreatureAgent ai = liz.WhiteAgent;
                float safe = CreatureWingAi.SafeSinkRate(CreatureWingAi.WingsOf(in ai, _possession.Settings, out CreatureLocomotionProfile profile));
                float drop = _r5ReleaseFeetY - _r5ReleaseFloorY;
                float freeFall = MathF.Sqrt(2f * profile.Gravity * MathF.Max(0f, drop));
                bool genome = (ai.Traits & CreatureGenomeTraits.Wings) != 0;
                bool pass = landed && genome && landing.WingBrakeTicks > 0 && landing.FallSpeed <= safe + (2f * profile.Gravity * AabbVoxelCollider.Dt) && landing.FallSpeed < 0.5f * freeFall;
                Round5Report("ai_wings_brake_the_fall", pass,
                    $"released {drop:F1} m over the floor; the AI offspring landed {landed} {Flat(liz.White.Position - _r5TakeOff):F1} m from the release point with fall speed {landing.FallSpeed:F2} m/s after {landing.WingBrakeTicks} wing brake ticks (slow-glide sink {safe:F2} m/s; free fall from that height {freeFall:F1} m/s); wings in its genome {genome}, energy {(1f - ai.Hunger) * 100f:F0}%; body {Vec(liz.White.Position)}, grounded {liz.White.IsGrounded}, waits for chunks {BodyChunkResidency.MustWait(_voxelWorld, liz.White)}.");
                _r5WaitStartMs = now;
                _r5Step = 14;
                return;
            }
            case 7: // the chunks load again; then the Hero and the White Lizard stand where they stood
            {
                bool resident = !HeroMustWait() && !BodyChunkResidency.MustWait(_voxelWorld, liz.White);
                if (resident && _r5Tick == 0) _r5Tick = liz.Tick;
                bool settled = _r5Tick != 0 && liz.Tick - _r5Tick >= Round5SettleTicks;
                if (!settled && now - _r5WaitStartMs < Round5ReloadTimeoutMs) return;
                SVector3 hero = HeroBodyPosition();
                bool heroGrounded;
                lock (_heroInputLock) heroGrounded = _heroKinematicBody.IsGrounded;
                float heroFloor = FloorTopBelow(hero + new SVector3(0f, 0.5f, 0f));
                bool heroAlive = ReadFateView().State == Chimera.Core.Micro.Fantasy.HeroFateState.Alive;
                float heroOff = (hero - _r5Hero0).Length();
                Round5Report("hero_back", settled && heroAlive && heroGrounded && heroOff <= PossessionProofHeroDriftMeters && MathF.Abs(hero.Y - heroFloor) < 1f,
                    $"chunks resident again {resident}; Hero feet {Vec(hero)} vs before the flight {Vec(_r5Hero0)}: {heroOff:F3} m (tolerance {PossessionProofHeroDriftMeters} m), alive {heroAlive}, grounded {heroGrounded}, floor top y {heroFloor:F2}, waits {_heroWaitsForPossessionGround}.");
                SVector3 w = liz.White.Position;
                float whiteFloor = FloorTopBelow(w + new SVector3(0f, 0.5f, 0f));
                float whiteOff = (w - _r5White0).Length();
                Round5Report("lizard_back", settled && liz.WhiteAgent.IsAlive && liz.White.IsGrounded && whiteOff <= PossessionProofHeroDriftMeters && MathF.Abs(w.Y - whiteFloor) < 1f,
                    $"White Lizard feet {Vec(w)} vs before the flight {Vec(_r5White0)}: {whiteOff:F3} m, alive {liz.WhiteAgent.IsAlive}, grounded {liz.White.IsGrounded}, floor top y {whiteFloor:F2} (solid {!float.IsNaN(whiteFloor)}).");
                SaveRound5Screenshot("3_back_at_the_hero.png");
                HandleChatCommand("/possess white");
                _r5WaitStartMs = now;
                _r5Step = 11;
                return;
            }
            case 11: // B: the White Lizard hunts for the wing points
            {
                if (!v.Active && now - _r5WaitStartMs < PossessionProofReplyTimeoutMs) return;
                if (!v.Active || v.State.Species != CreatureSpeciesId.WhiteLizard) { Round5Report("possess_white", false, "no White Lizard possession in time"); FinishRound5Proof(); return; }
                var ps = _possession.Settings;
                float survivalSeconds = ps.PointsPerSurvivedMinute > 0f ? 60f * ps.WingAdaptCostPoints / ps.PointsPerSurvivedMinute : 0f;
                bool waiting = v.State.SurvivedSeconds < 2f * survivalSeconds && now - _r5WaitStartMs < (ulong)(4000f * survivalSeconds) + PossessionProofEatTimeoutMs;
                if (v.State.AdaptationPoints < ps.WingAdaptCostPoints && waiting)
                {
                    SteerPossessionProofAlongFoodRoute(in v);
                    return;
                }
                _possessionScriptedTarget = null;
                _r5Points = v.State.AdaptationPoints;
                Round5Report("white_points", v.State.AdaptationPoints >= ps.WingAdaptCostPoints && (liz.WhiteAgent.Traits & CreatureGenomeTraits.Wings) == 0,
                    $"{v.State.AdaptationPoints:F2} points from {v.State.MealsEaten} meals and {v.State.SurvivedSeconds:F0} s (wings cost {ps.WingAdaptCostPoints:F1}); genome traits before {liz.WhiteAgent.Traits}.");
                HandleChatCommand("/adapt wings");
                _r5WaitStartMs = now;
                _r5Step = 12;
                return;
            }
            case 12:
                if (!v.State.HasWings && now - _r5WaitStartMs < PossessionProofReplyTimeoutMs) return;
                Round5Report("buy_wings", v.State.HasWings && MathF.Abs(_r5Points - v.State.AdaptationPoints - _possession.Settings.WingAdaptCostPoints) < 0.05f,
                    $"wings {v.State.HasWings}, points {_r5Points:F2} -> {v.State.AdaptationPoints:F2}.");
                if (!v.State.HasWings) { FinishRound5Proof(); return; }
                _r5GenerationBefore = v.State.Generation;
                HandleChatCommand("/offspring");
                _r5WaitStartMs = now;
                _r5Step = 13;
                return;
            case 13:
                if (v.State.Generation == _r5GenerationBefore && now - _r5WaitStartMs < PossessionProofReplyTimeoutMs) return;
                Round5Report("lay_offspring", v.State.Generation == _r5GenerationBefore + 1 && v.State.HasWings && (liz.WhiteAgent.Traits & CreatureGenomeTraits.Wings) != 0,
                    $"generation {_r5GenerationBefore} -> {v.State.Generation}, hatchling size {v.BodySize:F3}, wings {v.State.HasWings} (can take off {v.Wings.CanTakeOff}: {WingNumbersText(v.Wings)}), genome traits of the slot {liz.WhiteAgent.Traits}, energy {(1f - v.Hunger) * 100f:F0}%.");
                FindFlightProofOpenSky(in v, out _flightProofSpot);
                _possessionScriptedTarget = _flightProofSpot;
                _r5WaitStartMs = now;
                _r5Step = 30;
                return;
            case 14: // the player left: the AI offspring has wings by its genome
            {
                if (v.Active && now - _r5WaitStartMs < PossessionProofReplyTimeoutMs) return;
                bool genome = (liz.WhiteAgent.Traits & CreatureGenomeTraits.Wings) != 0;
                Round5Report("ai_offspring_has_wings_by_genome", !v.Active && genome && liz.WhiteAgent.IsAlive && !_possession.IsActive,
                    $"possession off {!v.Active}; White Lizard {liz.WhiteAgent.EntityId} under its AI: alive {liz.WhiteAgent.IsAlive}, size {liz.WhiteAgent.BodySizeSlider:F3}, genome traits {liz.WhiteAgent.Traits}. {WingGenomeText()}");
                HandleChatCommand("/possess red");
                _r5WaitStartMs = now;
                _r5Step = 15;
                return;
            }
            case 15: // C: the Red Apex and a wall near it
            {
                if (!v.Active && now - _r5WaitStartMs < PossessionProofReplyTimeoutMs) return;
                if (!v.Active || v.State.Species != CreatureSpeciesId.RedLizardApex) { Round5Report("possess_red", false, "no Red Apex possession in time"); FinishRound5Proof(); return; }
                if (v.Body.IsGrounded && AdjacentRound5Wall(in v, out int adx, out int adz))
                {
                    // The body stands at a wall high enough to climb: push into it from here.
                    Round5Report("find_wall", true, $"a wall at least {(int)MathF.Ceiling(v.Profile.BodyHeight - 0.05f) + 2} cells high touches the {v.State.Species} at {Vec(v.Body.Position)}, toward ({adx}, 0, {adz}).");
                    Round5Report("reach_wall", true, $"at the wall already: feet {Vec(v.Body.Position)}.");
                    StartRound5Push(in v, adx, adz, now);
                    return;
                }
                bool found = PlanRound5Wall(in v, out string detail);
                Round5Report("find_wall", found, detail);
                if (!found) { FinishRound5Proof(); return; }
                _r5WallIndex = 0;
                _r5Tick = v.Tick;
                _r5WaitStartMs = now;
                _r5Step = 16;
                return;
            }
            case 16: // walk to the foot of a wall: the nearest first; a foot not reached in time gives the next one
            {
                if (v.Body.IsGrounded && v.Tick != _r5Tick && AdjacentRound5Wall(in v, out int adx, out int adz))
                {
                    _possessionScriptedTarget = null;
                    Round5Report("reach_wall", true, $"a wall high enough to climb touches the body on the way: feet {Vec(v.Body.Position)}, wall toward ({adx}, 0, {adz}).");
                    StartRound5Push(in v, adx, adz, now);
                    return;
                }
                var c = _r5Walls[_r5WallIndex];
                SVector3 spot = new(c.X + 0.5f, c.Y, c.Z + 0.5f);
                float toSpot = Flat(v.Body.Position - spot);
                bool there = v.Body.IsGrounded && toSpot <= Round5ArriveMeters && MathF.Abs(v.Body.Position.Y - spot.Y) < 1f;
                _possessionScriptedTarget = spot;
                AimPossessionCameraAt(v.Body.Position, spot);
                if (!there && v.Tick - _r5Tick < Round5WallTryTicks && now - _r5WaitStartMs < Round5ClimbTimeoutMs) return;
                if (!there && _r5WallIndex + 1 < _r5Walls.Count)
                {
                    GD.Print($"[Round5Proof] Wall foot {_r5WallIndex} {Vec(spot)} not reached ({toSpot:F2} m, feet {Vec(v.Body.Position)}); the next one.");
                    _r5WallIndex++;
                    _r5Tick = v.Tick;
                    _r5WaitStartMs = now;
                    return;
                }
                _possessionScriptedTarget = null;
                Round5Report("reach_wall", there, $"wall foot {_r5WallIndex + 1} of {_r5Walls.Count}: feet {Vec(v.Body.Position)}, {toSpot:F2} m from the foot cell {Vec(spot)}, wall toward ({c.Dx}, 0, {c.Dz}).");
                if (!there) { FinishRound5Proof(); return; }
                StartRound5Push(in v, c.Dx, c.Dz, now);
                return;
            }
            case 17: // without wings the toe pads do not carry the Red Apex
            {
                _r5HeldWithoutWings |= v.Grip.IsHolding;
                // The scripted player jumps at a wall: wait for the push time and for the body back on the floor.
                if ((v.Tick - _r5Tick < Round5PushTicks || !v.Body.IsGrounded) && now - _r5WaitStartMs < Round5ClimbTimeoutMs) return;
                bool pass = !v.CanCling && !_r5HeldWithoutWings && v.Body.IsGrounded && v.Body.Position.Y < _r5WallStart.Y + 0.5f;
                float pads = SurfaceCling.GripForce(v.Body.HalfExtents, _possession.Settings.ClingAdhesionPascals);
                Round5Report("too_heavy_without_wings", pass, $"{v.Tick - _r5Tick} ticks into the wall: held the wall at any tick {_r5HeldWithoutWings}, toe pads {pads:F0} N against the weight {CreatureMass(v) * v.Profile.Gravity:F0} N, feet {Vec(v.Body.Position)} (start y {_r5WallStart.Y:F2}).");
                HandleChatCommand("/fly on");
                _r5WaitStartMs = now;
                _r5Step = 18;
                return;
            }
            case 18: // with wings the wing hands carry it: it holds the wall and climbs
            {
                float climbed = v.Body.Position.Y - _r5WallStart.Y;
                bool onWall = v.State.HasWings && v.Grip.Normal == -_r5WallDir;
                if (onWall && !_r5WallPicture && climbed >= 0.5f * v.Profile.BodyHeight)
                {
                    _r5WallPicture = true;
                    SaveRound5Screenshot("2_red_apex_climbs_with_wings.png");
                    return;
                }
                if (!(onWall && climbed >= v.Profile.BodyHeight) && now - _r5WaitStartMs < Round5ClimbTimeoutMs) return;
                _possessionScriptedTarget = null;
                Round5Report("wings_as_legs_climb", onWall && climbed >= v.Profile.BodyHeight && v.CanCling,
                    $"wings {v.State.HasWings}, can cling {v.CanCling}, face normal {Vec(v.Grip.Normal)} (wall toward {Vec(_r5WallDir)}), climbed {climbed:F2} m (body height {v.Profile.BodyHeight:F2} m); {WingLegsHudText(in v)}; HUD: {_landmarkCompassLabel?.Text}");
                _possessionScriptedRelease = true; // Space lets go
                _r5WaitStartMs = now;
                _r5Step = 19;
                return;
            }
            case 19:
                if ((v.Grip.IsHolding || !v.Body.IsGrounded) && now - _r5WaitStartMs < WallWalkFallTimeoutMs) return;
                _possessionScriptedRelease = false;
                HandleChatCommand("/possess off");
                _r5Step = 20;
                return;
            case 20:
                FinishRound5Proof();
                return;
        }
    }

    /// <summary>True when a collision chunk of the idle Hero is not resident (the rule of every body).</summary>
    private bool HeroMustWait()
    {
        lock (_heroInputLock) return BodyChunkResidency.MustWait(_voxelWorld, in _heroKinematicBody);
    }

    private static ChunkCoord GroundChunk(SVector3 feet) =>
        VoxelWorld.WorldToChunk((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Y - 0.5f), (int)MathF.Floor(feet.Z), out _, out _, out _);

    private static SVector3 Normalized(SVector3 d)
    {
        var flat = new SVector3(d.X, 0f, d.Z);
        return flat.LengthSquared() > 1e-6f ? SVector3.Normalize(flat) : SVector3.UnitZ;
    }

    private float CreatureMass(in PossessionView v) => _creatureAgents[v.State.AgentIndex].MassKg;

    private void StartRound5Leg(float distance, ulong now)
    {
        _r5Leg = 0;
        _r5LegDistance = distance;
        _r5LegStartMs = now;
        _r5LegResult = "";
        _r5LegGroundY = float.NaN; // the take-off height
        _r5LegDestination = null;
    }

    /// <summary>One flight leg along <c>_flightProofHeading</c> (the pilot of the flight proof). True when it ended; a failure is in <c>_r5LegResult</c>.</summary>
    private bool StepRound5Leg(in PossessionView v, ulong now)
    {
        if (now - _r5LegStartMs > Round5LegTimeoutMs && _r5Leg < 4)
        {
            _r5LegResult = $"leg phase {_r5Leg} not done in {Round5LegTimeoutMs / 1000} s: feet {Vec(v.Body.Position)}, mode {v.Flight.Mode}.";
            return EndRound5Leg();
        }
        switch (_r5Leg)
        {
            case 0: // the nearest cell open to the sky
                if (!FindFlightProofOpenSky(in v, out SVector3 spot)) { _r5LegResult = $"no cell open to the sky near {Vec(v.Body.Position)}."; return EndRound5Leg(); }
                _flightProofSpot = spot;
                _possessionScriptedTarget = spot;
                _r5WaitStartMs = now;
                _r5Leg = 1;
                return false;
            case 1:
            {
                bool there = v.Body.IsGrounded && Flat(v.Body.Position - _flightProofSpot) <= FlightProofSpotMeters;
                AimPossessionCameraAt(v.Body.Position, _flightProofSpot);
                if (!there && now - _r5WaitStartMs < FlightProofWalkTimeoutMs) return false;
                if (!there) { _r5LegResult = $"did not reach the open cell {Vec(_flightProofSpot)}: feet {Vec(v.Body.Position)}."; return EndRound5Leg(); }
                _r5TakeOff = v.Body.Position;
                if (float.IsNaN(_r5LegGroundY)) _r5LegGroundY = v.Body.Position.Y;
                _possessionScriptedTarget = null;
                _possessionScriptedRelease = true; // Space: take off and climb
                _r5Leg = 2;
                return false;
            }
            case 2: // climb to the cruise height
                AimPossessionCameraAt(v.Body.Position, v.Body.Position + _flightProofHeading);
                if (v.Body.Position.Y < _flightProofCruiseY) return false;
                _r5Leg = 3;
                return false;
            case 3: // cruise: flap below the cruise height or the obstacles ahead, glide above
            {
                float distance = Flat(v.Body.Position - _r5TakeOff);
                _possessionScriptedTarget = v.Body.Position + (_flightProofHeading * 1000f);
                float aheadTop = FlightProofObstacleTopAhead(in v, MathF.Max(VoxelChunk.SizeX, v.Flight.Airspeed * FlightProofLookAheadSeconds));
                _possessionScriptedRelease = v.Body.Position.Y < MathF.Max(_flightProofCruiseY, aheadTop + FlightProofClearanceMeters) || v.Flight.Airspeed < v.Wings.StallSpeed;
                AimPossessionCameraAt(v.Body.Position, v.Body.Position + _flightProofHeading);
                if (now - _flightProofTraceMs >= PossessionProofTraceMs)
                {
                    _flightProofTraceMs = now;
                    GD.Print($"[Round5Proof] Flight: feet {Vec(v.Body.Position)}, {distance:F0} of {_r5LegDistance:F0} m, airspeed {v.Flight.Airspeed:F1} m/s, mode {v.Flight.Mode}, energy {(1f - v.Hunger) * 100f:F0}%, chunks {_loadedChunkCount}.");
                }
                if (v.Body.IsGrounded && v.Flight.Mode == FlightMode.None && distance > 1f) { _r5LegResult = $"came down at {Vec(v.Body.Position)} after {distance:F0} m (energy {(1f - v.Hunger) * 100f:F0}%)."; return EndRound5Leg(); }
                bool clear = v.Body.Position.Y > FlightProofObstacleTopAhead(in v, v.Flight.Airspeed * 3f) + v.Profile.BodyHeight;
                // Stop the flaps when the glide from this height reaches the leg end (a share of the still-air glide distance).
                float glideHeight = v.Body.Position.Y - _r5LegGroundY;
                float glide = Round5GlideReserve * MathF.Max(0f, glideHeight) * v.Wings.LiftToDrag;
                bool flying = v.Flight.Mode != FlightMode.None && v.Flight.Airspeed >= v.Wings.StallSpeed; // a glide from a stall drops steeply
                if (distance + glide < _r5LegDistance || !clear || !flying) return false;
                _possessionScriptedRelease = false; // glide down
                _r5WaitStartMs = now;
                _r5Leg = 4;
                return false;
            }
            case 4: // glide and land on solid ground
            {
                bool landed = v.Body.IsGrounded && v.Flight.Mode == FlightMode.None;
                if (now - _flightProofTraceMs >= PossessionProofTraceMs)
                {
                    _flightProofTraceMs = now;
                    GD.Print($"[Round5Proof] Landing: feet {Vec(v.Body.Position)}, velocity {Vec(v.Body.Velocity)}, mode {v.Flight.Mode}, airspeed {v.Flight.Airspeed:F1} m/s, view tick {v.Tick}, waits for chunks {BodyChunkResidency.MustWait(_voxelWorld, v.Body)}, hits wall {v.Body.HitWallX || v.Body.HitWallZ}; {LizardStreamingNote()}");
                }
                // A leg with a destination glides toward it (and circles over it); else on along the heading.
                SVector3 p = v.Body.Position;
                _possessionScriptedTarget = landed ? null : _r5LegDestination is SVector3 dest ? new SVector3(dest.X, p.Y, dest.Z) : p + (_flightProofHeading * 1000f);
                AimPossessionCameraAt(v.Body.Position, v.Body.Position + _flightProofHeading);
                if (!landed && now - _r5WaitStartMs < Round5LandTimeoutMs) return false;
                if (!landed || v.Body.InFluid) _r5LegResult = $"no landing on dry ground in time: feet {Vec(v.Body.Position)}, grounded {v.Body.IsGrounded}, water {v.Body.InFluid}, mode {v.Flight.Mode}; {LizardStreamingNote()}";
                return EndRound5Leg();
            }
        }
        return EndRound5Leg();
    }

    private string LizardStreamingNote() => _lizardBodiesView.TryRead(out LizardBodiesView l) ? l.Streaming : "";

    private bool EndRound5Leg()
    {
        _possessionScriptedTarget = null;
        _possessionScriptedRelease = false;
        _r5Leg = 9;
        return true;
    }

    /// <summary>
    /// A floor cell near the possessed body from which the body box can walk into a wall that rises at least one body
    /// height plus a cell over the floor (more than the step-up). The nearest by walking path wins. Main thread voxel reads.
    /// </summary>
    private bool PlanRound5Wall(in PossessionView v, out string detail)
    {
        var s = _possession.Settings;
        int radius = (int)MathF.Ceiling(s.FoodSearchRadiusMeters), height = (int)MathF.Ceiling(s.FoodSearchHeightMeters);
        int bodyCells = Math.Max(1, (int)MathF.Ceiling(v.Profile.BodyHeight - 0.05f));
        int gap = Math.Max(0, (int)MathF.Ceiling(v.Body.HalfExtents.X - 0.5f)); // open cells between the foot cell and the wall
        SVector3 feet = v.Body.Position;
        int fx = (int)MathF.Floor(feet.X), fy = (int)MathF.Floor(feet.Y + 0.05f), fz = (int)MathF.Floor(feet.Z);
        var walls = new List<(float D, int X, int Y, int Z, int Dx, int Dz)>();
        ReadOnlySpan<(int Dx, int Dz)> sides = stackalloc (int, int)[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        for (int x = fx - radius; x <= fx + radius; x++)
        for (int z = fz - radius; z <= fz + radius; z++)
        for (int y = fy - height; y <= fy + height; y++)
        {
            if (IsSolidCell(x, y, z) || !IsSolidCell(x, y - 1, z)) continue;
            foreach (var (dx, dz) in sides)
            {
                bool ok = true;
                for (int i = 0; i <= gap && ok; i++)
                    for (int k = 0; k < bodyCells + 2 && ok; k++) // room to climb one body height up the wall face
                        ok = !IsSolidCell(x + (i * dx), y + k, z + (i * dz));
                int wx = x + ((gap + 1) * dx), wz = z + ((gap + 1) * dz);
                for (int k = 0; k <= bodyCells + 1 && ok; k++) ok = IsSolidCell(wx, y + k, wz);
                if (ok) walls.Add((SVector3.Distance(feet, new SVector3(x + 0.5f, y, z + 0.5f)), x, y, z, dx, dz));
            }
        }
        walls.Sort((a, b) => a.D.CompareTo(b.D));
        _r5Walls.Clear();
        foreach (var w in walls)
        {
            if (Math.Abs(w.Y - fy) <= 1 && _r5Walls.Count < Round5WallCandidates) _r5Walls.Add((w.X, w.Y, w.Z, w.Dx, w.Dz));
        }
        if (_r5Walls.Count == 0)
        {
            detail = $"{walls.Count} wall feet {bodyCells + 2} cells high in the box ±{radius} m, ±{height} m around the {v.State.Species} at {Vec(feet)}, none within one cell of the feet level.";
            return false;
        }
        var c = _r5Walls[0];
        detail = $"{walls.Count} wall feet for a {2f * v.Body.HalfExtents.X:F2} m wide, {v.Profile.BodyHeight:F2} m high body, {_r5Walls.Count} near the feet level to try; the nearest: floor cell ({c.X}, {c.Y}, {c.Z}), wall toward ({c.Dx}, 0, {c.Dz}) {gap + 1} cells away.";
        return true;
    }

    /// <summary>Push into the wall toward (dx, 0, dz): first without wings (step 17), then with wings (step 18).</summary>
    private void StartRound5Push(in PossessionView v, int dx, int dz, ulong now)
    {
        _r5WallDir = new SVector3(dx, 0f, dz);
        _r5WallStart = v.Body.Position;
        _possessionScriptedTarget = v.Body.Position + (_r5WallDir * 1000f);
        AimPossessionCameraAt(v.Body.Position, v.Body.Position + _r5WallDir);
        _r5Tick = v.Tick;
        _r5WaitStartMs = now;
        _r5Step = 17;
    }

    /// <summary>
    /// A cardinal side of the body box that is within half a metre of a solid column at least one body height plus two
    /// cells high from the feet (more than a step up, room to climb a body height). Main thread voxel reads.
    /// </summary>
    private bool AdjacentRound5Wall(in PossessionView v, out int dx, out int dz)
    {
        int bodyCells = Math.Max(1, (int)MathF.Ceiling(v.Profile.BodyHeight - 0.05f));
        SVector3 p = v.Body.Position, e = v.Body.HalfExtents;
        int fy = (int)MathF.Floor(p.Y + 0.05f);
        ReadOnlySpan<(int Dx, int Dz)> sides = stackalloc (int, int)[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        foreach (var (sx, sz) in sides)
        {
            int x = (int)MathF.Floor(p.X + (sx * (e.X + 0.5f))), z = (int)MathF.Floor(p.Z + (sz * (e.Z + 0.5f)));
            bool ok = true;
            for (int k = 0; k <= bodyCells + 1 && ok; k++) ok = IsSolidCell(x, fy + k, z);
            if (ok) { dx = sx; dz = sz; return true; }
        }
        dx = dz = 0;
        return false;
    }

    private void SaveRound5Screenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[Round5Proof] No viewport image for {fileName}.");
            return;
        }
        PossessionView v = _possessionView;
        string detail = "no possession";
        bool visible = v.Active && PossessionCreatureVisible(in v, out detail);
        GD.Print($"[Round5Proof] Picture {fileName}: creature visible {visible}: {detail}");
        string targetDir = ResolveProofOutputDirectory("70_creatures_round_5");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        GD.Print($"[Round5Proof] Screenshot {targetFile}: {img.SavePng(targetFile)}");
        _r5NextDrawnFrame = Engine.GetFramesDrawn() + PossessionProofSettleFrames;
    }

    private void FinishRound5Proof()
    {
        _r5Step = 99;
        _possessionScriptedTarget = null;
        _possessionScriptedRelease = false;
        SafeQuitAutomatedCapture($"[Round5Proof] SUMMARY {(_r5Failed == 0 ? "PASS" : "FAIL")}: {_r5Passed} passed, {_r5Failed} failed.");
    }
}
