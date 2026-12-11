using System;
using Godot;
using Chimera.Core.Ecology.Possession;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for creature possession: <c>--capture-possession-proof</c>. Possesses the White Lizard on the TEST
/// SEED; the scripted player sprints along the food route that the worker searches for this body (the same route the
/// HUD shows) and the proof measures the distance and the speed against the species limit; checks that the player
/// sees the creature (clear line from the camera, projected height, HUD strip); eats with the real rule and logs the
/// energy before and after; spends the earned points on <c>/adapt size</c> and logs the measured change; continues as
/// an offspring and logs its growth; releases, and checks that the Hero session did not move. One
/// <c>[PossessionProof] PASS|FAIL step</c> line per step (9 steps); every wait has a time limit. 4 pictures in
/// <c>TESTS/proofs/59_creature_possession</c>. Also the self-test checks <c>possession_roundtrip*</c>.
/// </summary>
public partial class MainWorld
{
    private const int PossessionProofStableFrames = 240;        // frames with a constant chunk count before the proof starts
    private const int PossessionProofSettleFrames = 30;         // drawn frames before a picture
    private const ulong PossessionProofStreamTimeoutMs = 180000; // real time for the chunk streaming to settle
    private const ulong PossessionProofReplyTimeoutMs = 15000;   // real time for one command to take effect
    private const ulong PossessionProofMoveTimeoutMs = 45000;    // real time for the measured run
    private const ulong PossessionProofVisibleTimeoutMs = 30000; // real time to find a clear view of the creature for a picture
    private const ulong PossessionProofEatTimeoutMs = 150000;    // real time to reach and eat the prey
    private const ulong PossessionProofPointsTimeoutMs = 150000; // real time to earn one /adapt step
    private const ulong PossessionProofGrowTimeoutMs = 20000;    // real time for measurable offspring growth
    private const float PossessionProofRunMeters = 4.0f;         // the measured run length
    private const float PossessionProofSpeedTolerance = 1.02f;   // measured speed may exceed the limit by this factor (tick rounding)
    private const float PossessionProofHeroDriftMeters = 0.25f;  // the idle Hero may settle this much (gravity)
    private const float PossessionProofCameraPitchRad = -0.35f;  // the follow camera looks a little down for the pictures

    private bool _autoCaptureCreaturePossessionProof;
    private int _possessionProofStep = -1;
    private int _possessionProofStableFrames;
    private int _possessionProofLastLoadedChunks = -1;
    private int _possessionProofNextDrawnFrame;
    private ulong _possessionProofWaitStartMs;
    private int _possessionProofPassed;
    private int _possessionProofFailed;
    private SVector3 _possessionProofHeroStart;
    private SVector3 _possessionProofRunStart;
    private ulong _possessionProofRunStartTick;
    private int _possessionProofMealsBefore;
    private float _possessionProofEnergyBefore;
    private float _possessionProofHeightBefore;
    private float _possessionProofSprintBefore;
    private float _possessionProofGeneBefore;
    private float _possessionProofSizeAtHatch;
    private ulong _possessionProofLastTick;
    private SVector3 _possessionProofLastPos;
    private float _possessionProofRunMeters;
    private SVector3 _possessionProofLastBody;
    private ulong _possessionProofTraceMs;
    private const ulong PossessionProofTraceMs = 3000; // a hunt trace line this often

    private void PossessionProofReport(string step, bool pass, string detail)
    {
        if (pass) _possessionProofPassed++; else _possessionProofFailed++;
        GD.Print($"[PossessionProof] {(pass ? "PASS" : "FAIL")} {step}: {detail}");
    }

    private SVector3 HeroBodyPosition()
    {
        lock (_heroInputLock) return _heroKinematicBody.Position;
    }

    private static float Flat(SVector3 v) => MathF.Sqrt((v.X * v.X) + (v.Z * v.Z));

    /// <summary>Turns the mouse look of the follow camera toward a point, a little down.</summary>
    private void AimPossessionCameraAt(SVector3 from, SVector3 at)
    {
        SVector3 d = at - from;
        if (Flat(d) < 0.01f) return;
        _cameraController?.SetHeroOrientation(MathF.Atan2(-d.X, -d.Z), PossessionProofCameraPitchRad);
    }

    private void ProcessMainWorldPossessionProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _possessionProofStep >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_possessionProofStep < 0)
        {
            _commandChat.Visible = false; // the HUD stays on: the creature HUD strip is part of the pictures
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _possessionProofWaitStartMs = now;
            _possessionProofStep = 0;
            return;
        }

        if (_possessionProofStep == 0)
        {
            bool timedOut = now - _possessionProofWaitStartMs > PossessionProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _possessionProofLastLoadedChunks))
            {
                _possessionProofLastLoadedChunks = _loadedChunkCount;
                _possessionProofStableFrames = 0;
                return;
            }
            if (!timedOut && ++_possessionProofStableFrames < PossessionProofStableFrames) return;
            if (timedOut) GD.Print($"[PossessionProof] Chunk streaming did not settle in {PossessionProofStreamTimeoutMs / 1000} s. The proof goes on.");
            _possessionProofHeroStart = HeroBodyPosition();
            HandleChatCommand("/possess white");
            _possessionProofWaitStartMs = now;
            _possessionProofStep = 1;
            return;
        }

        PossessionView v = _possessionView;
        if (v.Active)
        {
            _possessionProofLastBody = v.Body.Position;
            if (_possessionProofStep >= 2 && _possessionProofStep <= 4) SteerPossessionProofAlongFoodRoute(in v);
        }
        if (Engine.GetFramesDrawn() < _possessionProofNextDrawnFrame) return;

        switch (_possessionProofStep)
        {
            case 1: // possess
                if (!v.Active && now - _possessionProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                PossessionProofReport("possess", v.Active && v.State.Species == Chimera.Core.Ecology.CreatureSpeciesId.WhiteLizard,
                    v.Active ? $"{PossessionStatusText(in v)} Feet ({v.Body.Position.X:F1}, {v.Body.Position.Y:F1}, {v.Body.Position.Z:F1}), Hero at ({_possessionProofHeroStart.X:F1}, {_possessionProofHeroStart.Y:F1}, {_possessionProofHeroStart.Z:F1}), nearest prey slot {v.PreyIndex} at {v.PreyDistance:F1} m, food route {(v.Food.PreyIndex >= 0 ? $"to slot {v.Food.PreyIndex} {v.FoodSpecies}, {v.Food.PathCells} cells" : "none")}." : "no possession view in time");
                if (!v.Active) { FinishPossessionProof(); return; }
                _possessionProofRunStart = v.Body.Position;
                _possessionProofRunStartTick = v.Tick;
                _possessionProofMealsBefore = v.State.MealsEaten;
                _possessionProofEnergyBefore = 1f - v.Hunger;
                _possessionProofLastTick = v.Tick;
                _possessionProofLastPos = v.Body.Position;
                _possessionProofRunMeters = 0f;
                _possessionScriptedSprint = true;
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 2;
                return;
            case 2: // measured run along the food route
            {
                float run = _possessionProofRunMeters;
                if (run < PossessionProofRunMeters && v.State.MealsEaten == _possessionProofMealsBefore && now - _possessionProofWaitStartMs < PossessionProofMoveTimeoutMs) return;
                float seconds = (v.Tick - _possessionProofRunStartTick) / 60f;
                float speed = seconds > 0f ? run / seconds : 0f;
                PossessionProofReport("move_under_species_limit", run >= PossessionProofRunMeters && speed <= v.Profile.SprintSpeed * PossessionProofSpeedTolerance,
                    $"ran {run:F2} m (sum of per-tick ground moves; straight line {Flat(v.Body.Position - _possessionProofRunStart):F2} m) in {seconds:F2} s of simulation = {speed:F2} m/s (species sprint limit {v.Profile.SprintSpeed:F2} m/s, Hero walk {KinematicInputWalk():F2} m/s).");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 3;
                return;
            }
            case 3: // the player sees the creature: picture 1 when the view is clear (the lizard keeps running)
            {
                bool visible = PossessionCreatureVisible(in v, out string detail);
                if (!visible && now - _possessionProofWaitStartMs < PossessionProofVisibleTimeoutMs) return;
                PossessionProofReport("creature_visible", visible, detail);
                SavePossessionProofScreenshot("1_third_person_white_lizard.png");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 4;
                return;
            }
            case 4: // eat with the real rule (bite reach, prey of the food web)
            {
                bool ate = v.State.MealsEaten > _possessionProofMealsBefore;
                if (now - _possessionProofTraceMs >= PossessionProofTraceMs)
                {
                    _possessionProofTraceMs = now;
                    GD.Print($"[PossessionProof] Hunt: lizard ({v.Body.Position.X:F1}, {v.Body.Position.Y:F1}, {v.Body.Position.Z:F1}) grounded {v.Body.IsGrounded} water {v.Body.InFluid}, energy {(1f - v.Hunger) * 100f:F0}%, food route {(v.Food.PreyIndex >= 0 ? $"slot {v.Food.PreyIndex} {v.FoodSpecies} {v.Food.PathCells} cells, next ({v.Food.NextWaypoint.X:F1}, {v.Food.NextWaypoint.Y:F1}, {v.Food.NextWaypoint.Z:F1})" : "none")}, nearest prey slot {v.PreyIndex} at ({v.PreyPosition.X:F1}, {v.PreyPosition.Y:F1}, {v.PreyPosition.Z:F1}) {v.PreyDistance:F1} m.");
                }
                if (!ate && now - _possessionProofWaitStartMs < PossessionProofEatTimeoutMs) return;
                _possessionScriptedTarget = null;
                PossessionProofReport("eat", ate, ate
                    ? $"meals {v.State.MealsEaten}, energy {_possessionProofEnergyBefore * 100f:F0}% -> {(1f - v.Hunger) * 100f:F0}%, adaptation points {v.State.AdaptationPoints:F2}, after {(now - _possessionProofWaitStartMs) / 1000f:F0} s of hunting."
                    : $"no meal in {PossessionProofEatTimeoutMs / 1000} s: energy {_possessionProofEnergyBefore * 100f:F0}% -> {(1f - v.Hunger) * 100f:F0}%, nearest prey slot {v.PreyIndex} at {v.PreyDistance:F1} m, food route {(v.Food.PreyIndex >= 0 ? $"{v.Food.PathCells} cells" : "none")}.");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 5;
                return;
            }
            case 5: // points from the meal and the time survived, picture 2 with the HUD strip
            {
                if (v.State.AdaptationPoints < _possession.Settings.AdaptCostPoints && now - _possessionProofWaitStartMs < PossessionProofPointsTimeoutMs) return;
                if (!PossessionProofVisiblePicture(in v, now, "2_lizard_hud_after_meal.png")) return;
                PossessionProofReport("points_earned", v.State.AdaptationPoints >= _possession.Settings.AdaptCostPoints,
                    $"{v.State.AdaptationPoints:F2} points from {v.State.MealsEaten} meals and {v.State.SurvivedSeconds:F0} s survived (one /adapt step costs {_possession.Settings.AdaptCostPoints:F1}).");
                _possessionProofHeightBefore = 2f * v.Body.HalfExtents.Y;
                _possessionProofSprintBefore = v.Profile.SprintSpeed;
                _possessionProofGeneBefore = v.State.BodySizeGene;
                HandleChatCommand("/adapt size");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 6;
                return;
            }
            case 6: // adapt: the gene changes, then the live collision box follows (it waits for room)
            {
                float height = 2f * v.Body.HalfExtents.Y;
                if ((v.State.BodySizeGene == _possessionProofGeneBefore || height <= _possessionProofHeightBefore) && now - _possessionProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                bool changed = v.State.BodySizeGene > _possessionProofGeneBefore && height > _possessionProofHeightBefore && v.Profile.SprintSpeed > _possessionProofSprintBefore;
                PossessionProofReport("adapt_size_measured", changed,
                    $"gene {_possessionProofGeneBefore:+0.000;-0.000} -> {v.State.BodySizeGene:+0.000;-0.000} (legal {v.State.GeneMin:+0.00;-0.00} .. {v.State.GeneMax:+0.00;-0.00}); live collision box height {_possessionProofHeightBefore:F3} -> {height:F3} m; sprint limit {_possessionProofSprintBefore:F3} -> {v.Profile.SprintSpeed:F3} m/s; body size {v.BodySize:F3}; feet ({v.Body.Position.X:F3}, {v.Body.Position.Y:F3}, {v.Body.Position.Z:F3}) {v.Body.Flags}.");
                _possessionProofGeneBefore = v.State.BodySizeGene; // the parent gene (adapted or not) that the child inherits
                HandleChatCommand("/offspring");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 7;
                return;
            }
            case 7: // offspring
                if (v.State.Generation < 2 && now - _possessionProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                _possessionProofSizeAtHatch = v.BodySize;
                PossessionProofReport("offspring_inherits", v.State.Generation == 2 && v.State.BodySizeGene >= v.State.GeneMin && v.State.BodySizeGene <= v.State.GeneMax && v.BodySize < v.AdultBodySize,
                    $"generation {v.State.Generation}, parent gene {_possessionProofGeneBefore:+0.000;-0.000} -> child gene {v.State.BodySizeGene:+0.000;-0.000}, adult {v.AdultBodySize:F3}, hatchling size {v.BodySize:F3}, growth {v.State.GrowthStage01 * 100f:F1}%.");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 8;
                return;
            case 8: // growth over game time, picture 3 of the hatchling
                if (v.BodySize <= _possessionProofSizeAtHatch + 0.0005f && now - _possessionProofWaitStartMs < PossessionProofGrowTimeoutMs) return;
                if (_possessionProofSizeAtHatch >= 0f)
                {
                    PossessionProofReport("hatchling_grows", v.BodySize > _possessionProofSizeAtHatch && v.State.GrowthStage01 > 0f,
                        $"size {_possessionProofSizeAtHatch:F4} -> {v.BodySize:F4}, growth {v.State.GrowthStage01 * 100f:F2}% after {(now - _possessionProofWaitStartMs) / 1000f:F1} s, energy {(1f - v.Hunger) * 100f:F0}%.");
                    _possessionProofSizeAtHatch = -1f; // reported once; now the picture
                    _possessionProofWaitStartMs = now;
                }
                if (!PossessionProofVisiblePicture(in v, now, "3_offspring_hatchling.png")) return;
                HandleChatCommand("/possess off");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 9;
                return;
            case 9: // release: the Hero session did not move
            {
                if (v.Active && now - _possessionProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                SVector3 hero = HeroBodyPosition();
                Vector3 saved = _cameraController.HeroPosition; // the session save reads this
                float drift = Flat(hero - _possessionProofHeroStart);
                float saveGap = new Vector3(hero.X, hero.Y, hero.Z).DistanceTo(saved);
                PossessionProofReport("release_hero_session", !v.Active && !_cameraController.IsPossessionFollowActive && drift < PossessionProofHeroDriftMeters && saveGap < PossessionProofHeroDriftMeters,
                    $"possession {(v.Active ? "STILL ON" : "off")}, Hero drift {drift:F3} m, session save position ({saved.X:F1}, {saved.Y:F1}, {saved.Z:F1}) is {saveGap:F3} m from the Hero body.");
                SVector3 lizard = _possessionProofLastBody; // the last published body of the released creature
                SVector3 eye = hero + new SVector3(0f, CameraController.PlayerEyeHeight, 0f);
                _cameraController.SetExplicitCameraView(new Vector3(eye.X, eye.Y, eye.Z), new Vector3(lizard.X, lizard.Y, lizard.Z));
                _possessionProofNextDrawnFrame = Engine.GetFramesDrawn() + PossessionProofSettleFrames;
                _possessionProofStep = 10;
                return;
            }
            case 10:
                SavePossessionProofScreenshot("4_back_to_hero_first_person.png");
                _cameraController.IsCameraLocked = false;
                FinishPossessionProof();
                return;
        }
    }

    /// <summary>
    /// The scripted player: sprints along the food route that the worker searched for this body (three cells ahead), or
    /// straight at the nearest prey when there is no route. The camera looks along the way. Sums the ground distance of
    /// each simulation tick for the measured run.
    /// </summary>
    private void SteerPossessionProofAlongFoodRoute(in PossessionView v)
    {
        if (v.Tick != _possessionProofLastTick)
        {
            _possessionProofRunMeters += Flat(v.Body.Position - _possessionProofLastPos);
            _possessionProofLastPos = v.Body.Position;
            _possessionProofLastTick = v.Tick;
        }
        _possessionScriptedTarget = v.Food.PreyIndex >= 0 ? v.Food.NextWaypoint : v.PreyIndex >= 0 ? v.PreyPosition : null;
        if (_possessionScriptedTarget is SVector3 t) AimPossessionCameraAt(v.Body.Position, t);
    }

    /// <summary>
    /// The player sees the own creature: the line from the camera to the body centre crosses no solid voxel, the body
    /// fills at least the slider share of the view height, it is in front of the camera and inside the view, it is not
    /// in water, and the HUD strip shows the creature. Main thread voxel reads (the main thread is the voxel reader).
    /// </summary>
    private bool PossessionCreatureVisible(in PossessionView v, out string detail)
    {
        Camera3D cam = _cameraController.Camera;
        Rect2 view = GetViewport().GetVisibleRect();
        SVector3 centre = PossessedBodyCentre(in v);
        Vector3 camPos = cam.GlobalPosition;
        var camS = new SVector3(camPos.X, camPos.Y, camPos.Z);
        bool line = PossessionCameraBoom.LineIsClear(_voxelWorld, camS, centre);
        var gc = new Vector3(centre.X, centre.Y, centre.Z);
        bool inFront = !cam.IsPositionBehind(gc);
        bool inside = inFront; // the whole body (all 8 box corners) inside the view
        float minY = float.MaxValue, maxY = float.MinValue;
        SVector3 h = v.Body.HalfExtents;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                v.Body.Position.X + ((i & 1) == 0 ? -h.X : h.X),
                v.Body.Position.Y + ((i & 2) == 0 ? 0f : 2f * h.Y),
                v.Body.Position.Z + ((i & 4) == 0 ? -h.Z : h.Z));
            inside &= !cam.IsPositionBehind(corner) && view.HasPoint(cam.UnprojectPosition(corner));
            float y = cam.UnprojectPosition(corner).Y;
            minY = MathF.Min(minY, y);
            maxY = MathF.Max(maxY, y);
        }
        float fraction = inFront ? (maxY - minY) / view.Size.Y : 0f;
        float minFraction = _possession.Settings.MinScreenHeightFraction;
        bool hud = _landmarkCompassLabel != null && _landmarkCompassLabel.IsVisibleInTree() && _landmarkCompassLabel.Text.Contains(v.State.Species.ToString(), StringComparison.Ordinal);
        bool dry = !v.Body.InFluid;
        detail = $"camera ({camPos.X:F1}, {camPos.Y:F1}, {camPos.Z:F1}) {camS.X - centre.X:+0.00;-0.00}/{camS.Y - centre.Y:+0.00;-0.00}/{camS.Z - centre.Z:+0.00;-0.00} m from the body centre ({SVector3.Distance(camS, centre):F2} m): line to the centre clear {line}, in front {inFront}, whole body inside the view {inside}, projected height {fraction * 100f:F1}% of the view (minimum {minFraction * 100f:F1}%), in water {!dry}, HUD strip visible {hud}.";
        return line && inside && fraction >= minFraction && hud && dry;
    }

    /// <summary>
    /// Takes a picture when the creature is clearly visible (the scripted player keeps walking along the food route until
    /// then), or after the time limit. True when the picture is taken.
    /// </summary>
    private bool PossessionProofVisiblePicture(in PossessionView v, ulong now, string fileName)
    {
        bool visible = PossessionCreatureVisible(in v, out string detail);
        if (!visible)
        {
            if (now - _possessionProofWaitStartMs < PossessionProofVisibleTimeoutMs)
            {
                SteerPossessionProofAlongFoodRoute(in v); // walk on to a clear view
                return false;
            }
        }
        _possessionScriptedTarget = null;
        GD.Print($"[PossessionProof] Picture {fileName}: creature visible {visible}: {detail}");
        SavePossessionProofScreenshot(fileName);
        return true;
    }

    private float KinematicInputWalk() => _cameraController?.HeroMoveSpeed ?? 0f;

    private void FinishPossessionProof()
    {
        _possessionProofStep = 99;
        _possessionScriptedTarget = null;
        SafeQuitAutomatedCapture($"[PossessionProof] SUMMARY {(_possessionProofFailed == 0 ? "PASS" : "FAIL")}: {_possessionProofPassed} passed, {_possessionProofFailed} failed.");
    }

    private void SavePossessionProofScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[PossessionProof] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("59_creature_possession");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        GD.Print($"[PossessionProof] Screenshot {targetFile}: {img.SavePng(targetFile)}");
        _possessionProofNextDrawnFrame = Engine.GetFramesDrawn() + PossessionProofSettleFrames;
    }

    // --- Self-test: possession_roundtrip (possess, move, release; the Hero session does not move) ---

    private SVector3 _selfTestPossessionHero;
    private SVector3 _selfTestPossessionCreature;
    private bool _selfTestPossessionFollowsFood; // the self-test player walks the food route (each frame, UpdatePossessionFrame)

    private (bool Pass, string Detail) CheckPossessionBegins(uint ticks)
    {
        PossessionView v = _possessionView;
        _selfTestPossessionHero = HeroBodyPosition();
        _selfTestPossessionCreature = v.Body.Position;
        if (v.Active)
        {
            _possessionScriptedTarget = v.Food.PreyIndex >= 0 ? v.Food.NextWaypoint : v.PreyIndex >= 0 ? v.PreyPosition : v.Body.Position + new SVector3(10f, 0f, 0f);
            _possessionScriptedSprint = false;
            _selfTestPossessionFollowsFood = v.Food.PreyIndex >= 0;
        }
        return (v.Active && IsPossessableSlot(v.State.AgentIndex) && _cameraController.IsPossessionFollowActive,
            v.Active ? $"after {ticks} ticks: {PossessionStatusText(in v)} Follow camera {_cameraController.IsPossessionFollowActive}." : $"no possession after {ticks} ticks");
    }

    /// <summary>The possession took the asked species, with the limits of its own species record.</summary>
    private (bool Pass, string Detail) CheckPossessionSpecies(Chimera.Core.Ecology.CreatureSpeciesId species, uint ticks)
    {
        PossessionView v = _possessionView;
        _selfTestPossessionHero = HeroBodyPosition();
        var record = Chimera.Core.Ecology.CreatureSpeciesCatalog.GetRecord(species);
        float expectedHeight = record.AdultStatureMeters * v.BodySize;
        bool ownLimits = MathF.Abs(v.Profile.BodyHeight - expectedHeight) < 1e-3f;
        return (v.Active && v.State.Species == species && IsPossessableSlot(v.State.AgentIndex) && ownLimits && _cameraController.IsPossessionFollowActive,
            v.Active ? $"after {ticks} ticks: slot {v.State.AgentIndex}, {PossessionStatusText(in v)} Body height {v.Profile.BodyHeight:F3} m = stature {record.AdultStatureMeters:F2} m x size {v.BodySize:F3}; food route {(v.Food.PreyIndex >= 0 ? $"to {v.FoodSpecies}, {v.Food.PathCells} cells" : "none")}." : $"no possession after {ticks} ticks");
    }

    private (bool Pass, string Detail) CheckPossessionMoves(uint ticks)
    {
        PossessionView v = _possessionView;
        _possessionScriptedTarget = null;
        _selfTestPossessionFollowsFood = false;
        float moved = Flat(v.Body.Position - _selfTestPossessionCreature);
        float heroDrift = Flat(HeroBodyPosition() - _selfTestPossessionHero);
        return (v.Active && moved >= 0.5f && heroDrift < PossessionProofHeroDriftMeters,
            $"creature moved {moved:F2} m in {ticks} ticks (trot limit {v.Profile.TrotSpeed:F2} m/s), idle Hero drift {heroDrift:F3} m; " +
            $"body {v.Body.Position.X:F1}/{v.Body.Position.Y:F1}/{v.Body.Position.Z:F1} grounded {v.Body.IsGrounded} wall {v.Body.HitWallX}/{v.Body.HitWallZ} water {v.Body.InFluid}, " +
            $"food route {(v.Food.PreyIndex >= 0 ? $"{v.Food.PathCells} cells, next {v.Food.NextWaypoint.X:F1}/{v.Food.NextWaypoint.Y:F1}/{v.Food.NextWaypoint.Z:F1}" : "none")}");
    }

    private (bool Pass, string Detail) CheckPossessionReleased(uint ticks)
    {
        PossessionView v = _possessionView;
        SVector3 hero = HeroBodyPosition();
        Vector3 saved = _cameraController.HeroPosition; // the session save reads this
        float drift = Flat(hero - _selfTestPossessionHero);
        float saveGap = new Vector3(hero.X, hero.Y, hero.Z).DistanceTo(saved);
        return (!v.Active && !_cameraController.IsPossessionFollowActive && drift < PossessionProofHeroDriftMeters && saveGap < PossessionProofHeroDriftMeters,
            $"possession {(v.Active ? "STILL ON" : "off")} after {ticks} ticks, follow camera {_cameraController.IsPossessionFollowActive}, Hero drift {drift:F3} m, session save position {saveGap:F3} m from the Hero body");
    }
}
