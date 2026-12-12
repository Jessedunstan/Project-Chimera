using System;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for creature flight: <c>--capture-creature-flight-proof</c> on the TEST SEED. First the Red Apex gets
/// wings (<c>/fly on</c>, the debug grant: it has no points) and holds Space: it is too heavy, it only jumps. Then the
/// White Lizard hunts until it has the points, buys wings (<c>/adapt wings</c>), takes off, climbs to a cruise height
/// over the highest terrain of its heading, flies a set distance (one chunk past the Hero's unload radius, so the ground
/// there loads only when the streaming follows the creature), glides, and lands on solid ground. The heading is the one
/// of 16 with the lowest terrain (seed surface elevation) that ends on land above the sea level. One
/// <c>[FlightProof] PASS|FAIL step</c> line per step; every wait has a time limit. 3 pictures in <c>TESTS/proofs/68_creature_flight</c>.
/// </summary>
public partial class MainWorld
{
    private const int FlightProofHeadings = 16;                // headings tried for the flight path
    private const float FlightProofSampleMeters = 4f;          // terrain sample step along a heading
    private const float FlightProofLandingRunMeters = 160f;    // terrain after the set distance that must be land (the glide range)
    private const float FlightProofClearanceMeters = 8f;       // flight height above the highest solid voxel ahead (terrain, tree tops)
    private const float FlightProofLookAheadSeconds = 2f;      // the pilot looks this far ahead along its path
    private const float FlightProofColumnScanMeters = 48f;     // a column is scanned down from this far above the body
    private const ulong FlightProofHeavyTicks = 180;           // simulation ticks the heavy body holds Space
    private const ulong FlightProofGlideSkipTicks = 30;        // glide ticks before the sink measurement (the climb speed turns to the sink)
    private const ulong FlightProofGlideMeasureTicks = 120;    // glide ticks measured
    private const float FlightProofRateTolerance = 0.1f;       // measured climb rate within 10% of the model
    private const float FlightProofSinkTolerance = 0.15f;      // measured glide sink within 15% of the model
    private const ulong FlightProofTakeOffTimeoutMs = 15000;
    private const ulong FlightProofClimbTimeoutMs = 40000;
    private const ulong FlightProofFlyTimeoutMs = 600000;
    private const ulong FlightProofFlyLimitTicks = 60 * 60;    // one minute of game time for the set distance
    private const ulong FlightProofLandTimeoutMs = 90000;
    private const float FlightProofBudgetMs = 2.0f;            // mean possession step budget (sub-simulation)
    private const float FlightProofFloorToleranceMeters = 1f;
    private const float FlightProofGlideSpeedShare = 0.25f;    // the glide starts above stall + this share of (top - stall) airspeed
    private const int FlightProofViewTurns = 8;                // camera directions tried round the landed creature
    private const float FlightProofSpotMeters = 0.3f;          // the body centre this close to the take-off cell centre
    private const ulong FlightProofWalkTimeoutMs = 30000;      // real time to walk to the take-off cell
    private const float FlightProofStepUpMeters = 2f;          // a take-off cell floor at most this far above or below the feet  // one voxel: the feet stand inside the top voxel of smooth ground

    private bool _autoCaptureCreatureFlightProof;
    private int _flightProofStep = -1;
    private int _flightProofStableFrames;
    private int _flightProofLastLoadedChunks = -1;
    private int _flightProofNextDrawnFrame;
    private ulong _flightProofWaitStartMs;
    private int _flightProofPassed;
    private int _flightProofFailed;
    private ulong _flightProofTick;           // the simulation tick at the start of a phase
    private SVector3 _flightProofStart;       // the body feet at the start of a phase
    private SVector3 _flightProofTakeOff;     // the feet at the take-off
    private SVector3 _flightProofHero;        // the Hero at the take-off
    private SVector3 _flightProofHeading;     // unit vector in X/Z
    private float _flightProofCruiseY;
    private float _flightProofTerrainMin, _flightProofTerrainMax;
    private float _flightProofMaxRise;
    private bool _flightProofEverFlew;
    private float _flightProofPoints;
    private float _flightProofEnergyAtTakeOff;
    private double _flightProofJoulesAtTakeOff;
    private float _flightProofMaxAirspeed;
    private float _flightProofMinClearance = float.MaxValue;
    private float _flightProofGlideAirspeed;
    private bool _flightProofMidPicture;
    private bool _flightProofCeiling;
    private SVector3 _flightProofSpot;        // the take-off cell (open to the sky)
    private ulong _flightProofTraceMs;
    private int _flightProofViewTurns;

    private void FlightProofReport(string step, bool pass, string detail)
    {
        if (pass) _flightProofPassed++; else _flightProofFailed++;
        GD.Print($"[FlightProof] {(pass ? "PASS" : "FAIL")} {step}: {detail}");
    }

    private void ProcessMainWorldCreatureFlightProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _flightProofStep >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_flightProofStep < 0)
        {
            _commandChat.Visible = false; // the HUD strip stays: the flight state is part of the pictures
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _flightProofWaitStartMs = now;
            _flightProofStep = 0;
            return;
        }
        if (_flightProofStep == 0)
        {
            bool timedOut = now - _flightProofWaitStartMs > PossessionProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _flightProofLastLoadedChunks))
            {
                _flightProofLastLoadedChunks = _loadedChunkCount;
                _flightProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_flightProofStableFrames < PossessionProofStableFrames) return;
            if (timedOut) GD.Print($"[FlightProof] Chunk streaming did not settle in {PossessionProofStreamTimeoutMs / 1000} s. The proof goes on.");
            HandleChatCommand("/possess red");
            _flightProofWaitStartMs = now;
            _flightProofStep = 1;
            return;
        }

        PossessionView v = _possessionView;
        TrackFlightProof(in v);
        if (Engine.GetFramesDrawn() < _flightProofNextDrawnFrame) return;

        switch (_flightProofStep)
        {
            case 1: // the heavy species: possess the Red Apex, give it wings without points (debug)
                if (!v.Active && now - _flightProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                if (!v.Active) { FlightProofReport("possess_red", false, "no possession view in time"); FinishCreatureFlightProof(); return; }
                HandleChatCommand("/fly on");
                _flightProofWaitStartMs = now;
                _flightProofStep = 2;
                return;
            case 2:
                if (!v.State.HasWings && now - _flightProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                _flightProofStart = v.Body.Position;
                _flightProofTick = v.Tick;
                _flightProofMaxRise = 0f;
                _flightProofEverFlew = false;
                _possessionScriptedRelease = true; // hold Space
                _flightProofStep = 3;
                return;
            case 3: // too heavy: Space only jumps
            {
                if (v.Tick - _flightProofTick < FlightProofHeavyTicks && now - _flightProofWaitStartMs < FlightProofTakeOffTimeoutMs) return;
                _possessionScriptedRelease = false;
                float jumpTop = v.Profile.Gravity > 0f ? v.Profile.JumpVelocity * v.Profile.JumpVelocity / (2f * v.Profile.Gravity) : 0f;
                bool pass = v.State.HasWings && !v.Wings.CanTakeOff && !_flightProofEverFlew && _flightProofMaxRise <= jumpTop + FlightProofFloorToleranceMeters;
                FlightProofReport("too_heavy_cannot_take_off", pass,
                    $"{v.State.Species} {_creatureAgents[v.State.AgentIndex].MassKg:F0} kg with wings: {WingNumbersText(v.Wings)}. Space held {v.Tick - _flightProofTick} ticks: most air under the body footprint {_flightProofMaxRise:F2} m (one jump reaches {jumpTop:F2} m; + {FlightProofFloorToleranceMeters:F0} m: the feet stand up to one voxel inside the smooth ground), flight mode ever {(_flightProofEverFlew ? "FLAPPING" : "none")}, feet {Vec(v.Body.Position)} grounded {v.Body.IsGrounded}.");
                SaveFlightProofScreenshot("1_red_apex_too_heavy.png");
                HandleChatCommand("/possess off");
                _flightProofWaitStartMs = now;
                _flightProofStep = 4;
                return;
            }
            case 4:
                if (v.Active && now - _flightProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                HandleChatCommand("/possess white");
                _flightProofWaitStartMs = now;
                _flightProofStep = 5;
                return;
            case 5: // the White Lizard hunts for the wing points
                if (!v.Active && now - _flightProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                if (!v.Active || v.State.Species != CreatureSpeciesId.WhiteLizard) { FlightProofReport("possess_white", false, "no White Lizard possession in time"); FinishCreatureFlightProof(); return; }
                // A meal or the survival points: the time limit is twice the simulation time that survival alone needs.
                var ps = _possession.Settings;
                float survivalSeconds = ps.PointsPerSurvivedMinute > 0f ? 60f * ps.WingAdaptCostPoints / ps.PointsPerSurvivedMinute : 0f;
                bool waiting = v.State.SurvivedSeconds < 2f * survivalSeconds && now - _flightProofWaitStartMs < (ulong)(4000f * survivalSeconds) + PossessionProofEatTimeoutMs;
                if (v.State.AdaptationPoints < ps.WingAdaptCostPoints && waiting)
                {
                    SteerPossessionProofAlongFoodRoute(in v);
                    return;
                }
                _possessionScriptedTarget = null;
                FlightProofReport("points_earned", v.State.AdaptationPoints >= _possession.Settings.WingAdaptCostPoints,
                    $"{v.State.AdaptationPoints:F2} points from {v.State.MealsEaten} meals and {v.State.SurvivedSeconds:F0} s survived (wings cost {_possession.Settings.WingAdaptCostPoints:F1}); energy {(1f - v.Hunger) * 100f:F0}%.");
                _flightProofPoints = v.State.AdaptationPoints;
                HandleChatCommand("/adapt wings");
                _flightProofWaitStartMs = now;
                _flightProofStep = 6;
                return;
            case 6: // wings bought with points; plan the heading over the real terrain
            {
                if (!v.State.HasWings && now - _flightProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                float spent = _flightProofPoints - v.State.AdaptationPoints;
                FlightProofReport("adapt_wings", v.State.HasWings && MathF.Abs(spent - _possession.Settings.WingAdaptCostPoints) < 0.05f && v.Wings.CanTakeOff,
                    $"wings {v.State.HasWings}, points {_flightProofPoints:F2} -> {v.State.AdaptationPoints:F2} (spent {spent:F2}); {_creatureAgents[v.State.AgentIndex].MassKg:F2} kg, {WingNumbersText(v.Wings)}.");
                if (!v.State.HasWings || !v.Wings.CanTakeOff) { FinishCreatureFlightProof(); return; }
                PlanFlightProofHeading(in v);
                if (!FindFlightProofOpenSky(in v, out SVector3 spot)) { FlightProofReport("reach_open_sky", false, $"no cell open to the sky up to the cruise height y {_flightProofCruiseY:F1} within {_possession.Settings.FoodSearchRadiusMeters:F0} m of {Vec(v.Body.Position)}."); FinishCreatureFlightProof(); return; }
                _flightProofSpot = spot;
                _possessionScriptedTarget = spot;
                _flightProofWaitStartMs = now;
                _flightProofStep = 13;
                return;
            }
            case 13: // walk to the nearest cell open to the sky (a take-off under a roof hits it)
            {
                float off = Flat(v.Body.Position - _flightProofSpot);
                bool there = v.Body.IsGrounded && off <= FlightProofSpotMeters;
                AimPossessionCameraAt(v.Body.Position, _flightProofSpot);
                if (!there && now - _flightProofWaitStartMs < FlightProofWalkTimeoutMs) return;
                _possessionScriptedTarget = null;
                FlightProofReport("reach_open_sky", there, $"feet {Vec(v.Body.Position)}, {off:F2} m from the open cell {Vec(_flightProofSpot)} (no solid voxel above it up to the cruise height y {_flightProofCruiseY:F1}).");
                if (!there) { FinishCreatureFlightProof(); return; }
                _flightProofTakeOff = v.Body.Position;
                _flightProofHero = HeroBodyPosition();
                _flightProofEnergyAtTakeOff = 1f - v.Hunger;
                _flightProofJoulesAtTakeOff = v.FlapJoules;
                _flightProofTick = v.Tick;
                AimPossessionCameraAt(v.Body.Position, v.Body.Position + _flightProofHeading);
                _possessionScriptedRelease = true; // Space: flap
                _flightProofWaitStartMs = now;
                _flightProofStep = 7;
                return;
            }
            case 7: // take off
            {
                bool up = v.Flight.Mode == FlightMode.Flapping && v.Body.Position.Y >= _flightProofTakeOff.Y + v.Profile.BodyHeight;
                if (!up && now - _flightProofWaitStartMs < FlightProofTakeOffTimeoutMs) return;
                FlightProofReport("take_off", up, $"{v.Tick - _flightProofTick} ticks after Space: feet {Vec(_flightProofTakeOff)} -> {Vec(v.Body.Position)}, mode {v.Flight.Mode}, ceiling hit {_flightProofCeiling}.");
                if (!up) { FinishCreatureFlightProof(); return; }
                _flightProofStart = v.Body.Position;
                _flightProofTick = v.Tick;
                _flightProofWaitStartMs = now;
                _flightProofStep = 8;
                return;
            }
            case 8: // climb to the cruise height at the model climb rate
            {
                bool high = v.Body.Position.Y >= _flightProofCruiseY;
                if (!high && !_flightProofCeiling && now - _flightProofWaitStartMs < FlightProofClimbTimeoutMs) return;
                float seconds = (v.Tick - _flightProofTick) / 60f;
                float rate = seconds > 0f ? (v.Body.Position.Y - _flightProofStart.Y) / seconds : 0f;
                bool pass = high && !_flightProofCeiling && MathF.Abs(rate - v.Wings.ClimbRate) <= FlightProofRateTolerance * v.Wings.ClimbRate;
                FlightProofReport("climb", pass, $"climbed {v.Body.Position.Y - _flightProofStart.Y:F1} m to y {v.Body.Position.Y:F1} (cruise {_flightProofCruiseY:F1} = highest terrain {_flightProofTerrainMax:F0} + {FlightProofClearanceMeters:F0} m) in {seconds:F1} s = {rate:F2} m/s (model climb rate {v.Wings.ClimbRate:F2} m/s), ceiling hit {_flightProofCeiling}, energy {(1f - v.Hunger) * 100f:F0}%.");
                if (!high) { FinishCreatureFlightProof(); return; }
                _flightProofTick = v.Tick;
                _flightProofMaxAirspeed = 0f;
                _flightProofWaitStartMs = now;
                _flightProofStep = 9;
                return;
            }
            case 9: // fly the set distance: steer along the heading, flap below the cruise height, glide above it
            {
                float distance = Flat(v.Body.Position - _flightProofTakeOff);
                float target = FlightProofDistance();
                _possessionScriptedTarget = v.Body.Position + (_flightProofHeading * 1000f);
                // The pilot looks ahead: it flaps while it is lower than the highest solid voxel (terrain, trees) of the
                // next seconds of its path plus the clearance, and glides above that. Below the stall speed it keeps
                // flapping (a glide there stalls; on a slow frame rate a stall lasts many ticks).
                float aheadTop = FlightProofObstacleTopAhead(in v, MathF.Max(VoxelChunk.SizeX, v.Flight.Airspeed * FlightProofLookAheadSeconds));
                _possessionScriptedRelease = v.Body.Position.Y < MathF.Max(_flightProofCruiseY, aheadTop + FlightProofClearanceMeters)
                    || v.Flight.Airspeed < v.Wings.StallSpeed;
                if (now - _flightProofTraceMs >= PossessionProofTraceMs)
                {
                    _flightProofTraceMs = now;
                    GD.Print($"[FlightProof] Flight: feet {Vec(v.Body.Position)}, {distance:F0} m, airspeed {v.Flight.Airspeed:F1} m/s, mode {v.Flight.Mode}, obstacle top ahead {aheadTop:F0}, energy {(1f - v.Hunger) * 100f:F0}%, walls {v.Body.HitWallX}/{v.Body.HitWallZ}.");
                }
                AimPossessionCameraAt(v.Body.Position, v.Body.Position + _flightProofHeading);
                if (!_flightProofMidPicture && distance >= 0.5f * target)
                {
                    _flightProofMidPicture = true;
                    SaveFlightProofScreenshot("2_white_lizard_flying.png");
                    return;
                }
                bool fast = v.Flight.Airspeed > v.Wings.StallSpeed + (FlightProofGlideSpeedShare * (v.Wings.TopAirspeed - v.Wings.StallSpeed));
                // The glide starts over clear ground: the measured glide (its sink included) stays above every solid voxel ahead.
                float glideSeconds = (FlightProofGlideSkipTicks + FlightProofGlideMeasureTicks) / 60f;
                float glideTop = FlightProofObstacleTopAhead(in v, v.Flight.Airspeed * glideSeconds);
                bool clear = v.Body.Position.Y - (v.Wings.SinkRate(v.Flight.Airspeed) * glideSeconds) > glideTop + v.Profile.BodyHeight;
                bool there = distance >= target && fast && clear && v.Flight.Mode != FlightMode.None;
                // The limit is game time (a loaded machine runs the game slower than real time), with a real-time safety net.
                bool inTime = v.Tick - _flightProofTick < FlightProofFlyLimitTicks && now - _flightProofWaitStartMs < FlightProofFlyTimeoutMs;
                if (!there && !(v.Body.IsGrounded && distance > 1f) && inTime) return;
                float seconds = (v.Tick - _flightProofTick) / 60f;
                bool pass = there && _flightProofMaxAirspeed <= v.Wings.TopAirspeed * 1.001f;
                FlightProofReport("fly_distance", pass,
                    $"flew {distance:F1} m from the take-off (set distance {target:F0} m = Hero unload radius {_config.UnloadDistanceChunks} chunks + 1) in {seconds:F1} s along heading {Vec(_flightProofHeading)}; airspeed now {v.Flight.Airspeed:F1}, highest {_flightProofMaxAirspeed:F1} m/s (top {v.Wings.TopAirspeed:F1}, stall {v.Wings.StallSpeed:F1}); terrain under the path {_flightProofTerrainMin:F0}..{_flightProofTerrainMax:F0} m, lowest height over loaded ground {(_flightProofMinClearance == float.MaxValue ? "n/a" : $"{_flightProofMinClearance:F1} m")}; feet {Vec(v.Body.Position)}, mode {v.Flight.Mode}, energy {(1f - v.Hunger) * 100f:F0}%.");
                if (!pass) { FinishCreatureFlightProof(); return; }
                _possessionScriptedRelease = false; // glide
                _flightProofTick = v.Tick;
                _flightProofStep = 10;
                return;
            }
            case 10: // glide: the airspeed stays, the body sinks at the model sink rate
            {
                _possessionScriptedTarget = v.Body.Position + (_flightProofHeading * 1000f);
                AimPossessionCameraAt(v.Body.Position, v.Body.Position + _flightProofHeading);
                if (v.Tick - _flightProofTick < FlightProofGlideSkipTicks) return;
                if (_flightProofGlideAirspeed == 0f)
                {
                    _flightProofGlideAirspeed = v.Flight.Airspeed;
                    _flightProofStart = v.Body.Position;
                    _flightProofTick = v.Tick;
                    return;
                }
                if (v.Tick - _flightProofTick < FlightProofGlideMeasureTicks && !v.Body.IsGrounded) return;
                float seconds = (v.Tick - _flightProofTick) / 60f;
                float sink = seconds > 0f ? (_flightProofStart.Y - v.Body.Position.Y) / seconds : 0f;
                float mean = 0.5f * (_flightProofGlideAirspeed + v.Flight.Airspeed);
                float model = v.Wings.SinkRate(mean);
                bool pass = v.Flight.Mode == FlightMode.Gliding && MathF.Abs(sink - model) <= FlightProofSinkTolerance * model && v.Flight.Airspeed >= 0.95f * _flightProofGlideAirspeed;
                FlightProofReport("glide", pass, $"{seconds:F1} s of glide: sank {sink:F2} m/s (model sink at {mean:F1} m/s: {model:F2} m/s, glide ratio {v.Wings.LiftToDrag:F0}), airspeed {_flightProofGlideAirspeed:F1} -> {v.Flight.Airspeed:F1} m/s, mode {v.Flight.Mode}, no flap (Space up).");
                _flightProofWaitStartMs = now;
                _flightProofStep = 11;
                return;
            }
            case 11: // land on solid ground; the streaming followed the creature
            {
                _possessionScriptedTarget = v.Body.IsGrounded ? null : v.Body.Position + (_flightProofHeading * 1000f);
                bool landed = v.Body.IsGrounded && v.Flight.Mode == FlightMode.None;
                if (!landed && now - _flightProofWaitStartMs < FlightProofLandTimeoutMs) return;
                _possessionScriptedTarget = null;
                SVector3 feet = v.Body.Position;
                float floor = FloorTopBelow(feet + new SVector3(0f, 0.5f, 0f));
                ChunkCoord ground = VoxelWorld.WorldToChunk((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Y - 0.5f), (int)MathF.Floor(feet.Z), out _, out _, out _);
                bool loaded = _voxelWorld.TryGetChunk(ground, out _);
                bool solid = _voxelWorld.GetVoxel((int)MathF.Floor(feet.X), (int)MathF.Floor(floor) - 1, (int)MathF.Floor(feet.Z)).IsSolid;
                int cx = _streamingCenterChunkX, cz = _streamingCenterChunkZ;
                bool follows = cx == ground.X && cz == ground.Z;
                float fromHero = Flat(feet - _flightProofHero);
                float heroUnload = _config.UnloadDistanceChunks * VoxelChunk.SizeX;
                bool pass = landed && !v.Body.InFluid && loaded && solid && MathF.Abs(feet.Y - floor) < 1f && follows;
                FlightProofReport("land_on_solid_ground", pass,
                    $"landed {landed} at feet {Vec(feet)}, floor top y {floor:F2} (solid {solid}), water {v.Body.InFluid}; {Flat(feet - _flightProofTakeOff):F1} m from the take-off, {fromHero:F1} m from the Hero (its unload radius {heroUnload:F0} m); ground chunk {ground} loaded {loaded}, streaming centre chunk ({cx}, {cz}) follows the creature {follows}.");
                SVector3 hero = HeroBodyPosition();
                float drift = Flat(hero - _flightProofHero) + MathF.Abs(hero.Y - _flightProofHero.Y);
                ChunkCoord heroGround = VoxelWorld.WorldToChunk((int)MathF.Floor(hero.X), (int)MathF.Floor(hero.Y - 0.5f), (int)MathF.Floor(hero.Z), out _, out _, out _);
                bool heroGroundLoaded = _voxelWorld.TryGetChunk(heroGround, out _);
                FlightProofReport("hero_stays", drift < PossessionProofHeroDriftMeters, $"the idle Hero moved {drift:F3} m while the creature flew {fromHero:F0} m away; the Hero's ground chunk {heroGround} loaded now {heroGroundLoaded}, Hero waits for its ground {_heroWaitsForPossessionGround}.");
                float energy = 1f - v.Hunger;
                double joules = v.FlapJoules - _flightProofJoulesAtTakeOff;
                float flapShare = (float)(joules / (_creatureAgents[v.State.AgentIndex].MassKg * _possession.Settings.FlightEnergyJoulesPerKg));
                float drop = _flightProofEnergyAtTakeOff - energy;
                FlightProofReport("energy_spent", joules > 0.0 && drop >= flapShare - 1e-3f,
                    $"energy {_flightProofEnergyAtTakeOff * 100f:F1}% -> {energy * 100f:F1}% (-{drop * 100f:F1} points); flap work {joules / 1000.0:F1} kJ = {flapShare * 100f:F1} points of a full stomach for {_creatureAgents[v.State.AgentIndex].MassKg:F2} kg at {_possession.Settings.FlightEnergyJoulesPerKg / 1000f:F0} kJ/kg, the rest is the metabolism.");
                FlightProofReport("cost_under_budget", v.StepCount > 0 && v.StepMeanMs < FlightProofBudgetMs,
                    $"possession step (flight included), {v.StepCount} worker ticks since /possess: mean {v.StepMeanMs * 1000f:F1} µs, max {v.StepMaxMs * 1000f:F1} µs (mean budget {FlightProofBudgetMs:F1} ms).");
                _flightProofViewTurns = 0;
                _flightProofWaitStartMs = now;
                _flightProofStep = 14;
                return;
            }
            case 14: // picture 3: turn the camera round the landed creature until the view of it is clear (a slope can block it)
            {
                bool visible = PossessionCreatureVisible(in v, out string detail);
                if (!visible && _flightProofViewTurns < FlightProofViewTurns && now - _flightProofWaitStartMs < PossessionProofVisibleTimeoutMs)
                {
                    _flightProofViewTurns++;
                    float yaw = _flightProofViewTurns * MathF.Tau / FlightProofViewTurns;
                    AimPossessionCameraAt(v.Body.Position, v.Body.Position + new SVector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)));
                    _flightProofNextDrawnFrame = Engine.GetFramesDrawn() + PossessionProofSettleFrames;
                    return;
                }
                FlightProofReport("landing_picture", visible, $"{_flightProofViewTurns} camera turns: {detail}");
                SaveFlightProofScreenshot("3_landed_far_from_the_hero.png");
                _flightProofStep = 12;
                return;
            }
            case 12:
                HandleChatCommand("/possess off");
                FinishCreatureFlightProof();
                return;
        }
    }

    /// <summary>Each frame: the highest rise of the heavy body, the airspeed, the lowest clearance and a ceiling hit.</summary>
    private void TrackFlightProof(in PossessionView v)
    {
        if (!v.Active) return;
        if (_flightProofStep == 3)
        {
            // The air under the feet (the start can be sunk into soft ground): the highest floor under the body footprint
            // (centre and 4 corners), because a wide body can stand on a ledge with its centre over a drop.
            SVector3 feet = v.Body.Position;
            float floor = float.NaN;
            for (int i = 0; i < 5; i++)
            {
                float sx = i == 0 ? 0f : ((i & 1) == 0 ? -1f : 1f), sz = i == 0 ? 0f : (i < 3 ? -1f : 1f);
                float f = FloorTopBelow(feet + new SVector3(sx * v.Body.HalfExtents.X, 0f, sz * v.Body.HalfExtents.Z));
                if (!float.IsNaN(f) && (float.IsNaN(floor) || f > floor)) floor = f;
            }
            if (!float.IsNaN(floor)) _flightProofMaxRise = MathF.Max(_flightProofMaxRise, feet.Y - floor);
            _flightProofEverFlew |= v.Flight.Mode != FlightMode.None;
        }
        if (_flightProofStep is 7 or 8 && v.Body.HitCeiling) _flightProofCeiling = true;
        if (_flightProofStep == 9)
        {
            _flightProofMaxAirspeed = MathF.Max(_flightProofMaxAirspeed, v.Flight.Airspeed);
            float floor = FloorTopBelow(v.Body.Position);
            if (!float.IsNaN(floor)) _flightProofMinClearance = MathF.Min(_flightProofMinClearance, v.Body.Position.Y - floor);
        }
    }

    /// <summary>The highest solid voxel top in the columns of the next <paramref name="ahead"/> metres of the path (main thread voxel reads).</summary>
    private float FlightProofObstacleTopAhead(in PossessionView v, float ahead)
    {
        float top = float.MinValue;
        int yFrom = (int)MathF.Floor(v.Body.Position.Y + FlightProofColumnScanMeters);
        for (float s = 0f; s <= ahead; s += 1f)
        {
            SVector3 p = v.Body.Position + (_flightProofHeading * s);
            int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
            for (int y = yFrom; y > yFrom - (2f * FlightProofColumnScanMeters); y--)
            {
                if (!_voxelWorld.GetVoxel(x, y, z).IsSolid) continue;
                top = MathF.Max(top, y + 1f);
                break;
            }
        }
        return top;
    }

    /// <summary>The set distance: one chunk past the radius where the Hero's chunks unload.</summary>
    private float FlightProofDistance() => (_config.UnloadDistanceChunks + 1) * VoxelChunk.SizeX;

    /// <summary>
    /// The heading with the lowest highest terrain (seed surface elevation) over the set distance whose landing run is land
    /// above the sea level, and the cruise height over that terrain.
    /// </summary>
    private void PlanFlightProofHeading(in PossessionView v)
    {
        SVector3 from = v.Body.Position;
        float distance = FlightProofDistance();
        float best = float.MaxValue;
        for (int i = 0; i < FlightProofHeadings; i++)
        {
            float a = Mathf.Tau * i / FlightProofHeadings;
            var d = new SVector3(MathF.Sin(a), 0f, MathF.Cos(a));
            float max = float.MinValue, min = float.MaxValue;
            bool dryLanding = true;
            for (float s = FlightProofSampleMeters; s <= distance + FlightProofLandingRunMeters; s += FlightProofSampleMeters)
            {
                SVector3 p = from + (d * s);
                float y = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z));
                if (s <= distance) { max = MathF.Max(max, y); min = MathF.Min(min, y); }
                else if (y <= _config.WaterSeaLevelY) dryLanding = false;
            }
            float score = dryLanding ? max : max + 10000f;
            GD.Print($"[FlightProof] Heading {i} {Vec(d)}: terrain {min:F0}..{max:F0}, landing run dry {dryLanding}.");
            if (score >= best) continue;
            best = score;
            _flightProofHeading = d;
            _flightProofTerrainMin = min;
            _flightProofTerrainMax = max;
        }
        _flightProofCruiseY = MathF.Max(_flightProofTerrainMax, from.Y) + FlightProofClearanceMeters;
        GD.Print($"[FlightProof] Flight plan from {Vec(from)}: heading {Vec(_flightProofHeading)}, terrain {_flightProofTerrainMin:F0}..{_flightProofTerrainMax:F0}, cruise y {_flightProofCruiseY:F1}, set distance {distance:F0} m.");
    }

    /// <summary>
    /// The nearest cell (ring by ring, out to the food search radius) whose floor is near the feet and whose column has no
    /// solid voxel up to the cruise height. Main thread voxel reads.
    /// </summary>
    private bool FindFlightProofOpenSky(in PossessionView v, out SVector3 spot)
    {
        SVector3 feet = v.Body.Position;
        int fx = (int)MathF.Floor(feet.X), fz = (int)MathF.Floor(feet.Z);
        int radius = (int)MathF.Ceiling(_possession.Settings.FoodSearchRadiusMeters);
        for (int r = 0; r <= radius; r++)
        {
            for (int dx = -r; dx <= r; dx++)
            for (int dz = -r; dz <= r; dz++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                int x = fx + dx, z = fz + dz;
                float floor = FloorTopBelow(new SVector3(x + 0.5f, feet.Y + FlightProofStepUpMeters, z + 0.5f));
                if (float.IsNaN(floor) || MathF.Abs(floor - feet.Y) > FlightProofStepUpMeters) continue;
                if (_voxelWorld.GetVoxel(x, (int)floor, z).IsFluid) continue;
                if (_voxelWorld.IsUnderSolidRoof(x, (int)floor - 1, z, (int)MathF.Ceiling(_flightProofCruiseY - floor) + 2)) continue;
                spot = new SVector3(x + 0.5f, floor, z + 0.5f);
                return true;
            }
        }
        spot = feet;
        return false;
    }

    /// <summary>Saves a picture of the view and logs whether the creature is clearly visible in it.</summary>
    private void SaveFlightProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[FlightProof] No viewport image for {fileName}.");
            return;
        }
        PossessionView v = _possessionView;
        string detail = "no possession";
        bool visible = v.Active && PossessionCreatureVisible(in v, out detail);
        GD.Print($"[FlightProof] Picture {fileName}: creature visible {visible}: {detail}");
        string targetDir = ResolveProofOutputDirectory("68_creature_flight");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        GD.Print($"[FlightProof] Screenshot {targetFile}: {img.SavePng(targetFile)}");
        _flightProofNextDrawnFrame = Engine.GetFramesDrawn() + PossessionProofSettleFrames;
    }

    private void FinishCreatureFlightProof()
    {
        _flightProofStep = 99;
        _possessionScriptedTarget = null;
        _possessionScriptedRelease = false;
        SafeQuitAutomatedCapture($"[FlightProof] SUMMARY {(_flightProofFailed == 0 ? "PASS" : "FAIL")}: {_flightProofPassed} passed, {_flightProofFailed} failed.");
    }
}
