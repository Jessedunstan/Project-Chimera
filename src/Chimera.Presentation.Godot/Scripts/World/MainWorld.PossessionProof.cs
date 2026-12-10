using System;
using Godot;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for creature possession: <c>--capture-possession-proof</c>. Possesses the nearest White Lizard on the
/// TEST SEED, runs it toward the nearest prey and measures the distance and the speed against the species limit, eats,
/// spends the earned points on <c>/adapt size</c> and logs the measured change of the collision box and the gait speeds,
/// continues as an offspring and logs its growth, releases, and checks that the Hero session did not move. One
/// <c>[PossessionProof] PASS|FAIL step</c> line per step; every wait has a time limit. 4 pictures in
/// <c>TESTS/proofs/59_creature_possession</c>. Also the self-test checks <c>possession_roundtrip*</c>.
/// </summary>
public partial class MainWorld
{
    private const int PossessionProofStableFrames = 240;        // frames with a constant chunk count before the proof starts
    private const int PossessionProofSettleFrames = 30;         // drawn frames before a picture
    private const ulong PossessionProofStreamTimeoutMs = 180000; // real time for the chunk streaming to settle
    private const ulong PossessionProofReplyTimeoutMs = 15000;   // real time for one command to take effect
    private const ulong PossessionProofMoveTimeoutMs = 45000;    // real time for the measured run
    private const ulong PossessionProofEatTimeoutMs = 90000;     // real time to reach and eat the prey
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
    private float _possessionProofHeightBefore;
    private float _possessionProofSprintBefore;
    private float _possessionProofGeneBefore;
    private float _possessionProofSizeAtHatch;
    private const ulong PossessionProofRepathMs = 2000;          // the scripted player plans a new path to the moving prey this often
    private const float PossessionProofWaypointReachM = 0.5f;    // a waypoint counts as reached at this flat distance
    private const int PossessionProofSearchRadius = 32;          // cells: the scripted player's search box around the lizard (horizontal)
    private const int PossessionProofSearchHeight = 24;          // cells: the same box, vertical
    private const int PossessionProofMaxDrop = 3;                // cells the scripted player drops down in one move
    private const ulong PossessionProofPointsTimeoutMs = 150000; // real time to earn one /adapt step by survival (no meal)
    private readonly System.Collections.Generic.Dictionary<(int X, int Y, int Z), (int X, int Y, int Z)> _possessionProofCameFrom = new();
    private readonly System.Collections.Generic.Queue<(int X, int Y, int Z)> _possessionProofOpen = new();
    private System.Numerics.Vector3[] _possessionProofPath = Array.Empty<System.Numerics.Vector3>();
    private int _possessionProofPathIndex;
    private ulong _possessionProofPathMs;
    private bool _possessionProofHudShot;
    private ulong _possessionProofLastTick;
    private SVector3 _possessionProofLastPos;
    private float _possessionProofRunMeters;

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
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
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
            HandleChatCommand("/possess");
            _possessionProofWaitStartMs = now;
            _possessionProofStep = 1;
            return;
        }

        PossessionView v = _possessionView;
        if ((_possessionProofStep == 2 || _possessionProofStep == 3) && v.Active) SteerPossessionProofTowardPrey(in v, now);
        if (Engine.GetFramesDrawn() < _possessionProofNextDrawnFrame) return;

        switch (_possessionProofStep)
        {
            case 1: // possess
                if (!v.Active && now - _possessionProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                PossessionProofReport("possess", v.Active && v.State.Species == Chimera.Core.Ecology.CreatureSpeciesId.WhiteLizard,
                    v.Active ? $"{PossessionStatusText(in v)} Feet ({v.Body.Position.X:F1}, {v.Body.Position.Y:F1}, {v.Body.Position.Z:F1}), Hero at ({_possessionProofHeroStart.X:F1}, {_possessionProofHeroStart.Y:F1}, {_possessionProofHeroStart.Z:F1}), nearest prey slot {v.PreyIndex} at {v.PreyDistance:F1} m." : "no possession view in time");
                if (!v.Active) { FinishPossessionProof(); return; }
                _possessionProofRunStart = v.Body.Position;
                _possessionProofRunStartTick = v.Tick;
                _possessionProofMealsBefore = v.State.MealsEaten;
                // The scripted player sprints along a voxel path toward the prey; the first metres are the measured run.
                _possessionProofLastTick = v.Tick;
                _possessionProofLastPos = v.Body.Position;
                _possessionProofRunMeters = 0f;
                _possessionProofPathMs = 0;
                _possessionScriptedTarget = v.PreyIndex >= 0 ? v.PreyPosition : v.Body.Position;
                _possessionScriptedSprint = true;
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 2;
                return;
            case 2: // measured run (the first picture is taken while the lizard runs: a still White Lizard is camouflaged)
            {
                AimPossessionCameraAt(v.Body.Position, _possessionScriptedTarget ?? v.PreyPosition);
                float run = _possessionProofRunMeters;
                if (run < PossessionProofRunMeters && v.State.MealsEaten == _possessionProofMealsBefore && now - _possessionProofWaitStartMs < PossessionProofMoveTimeoutMs) return;
                float seconds = (v.Tick - _possessionProofRunStartTick) / 60f;
                float speed = seconds > 0f ? run / seconds : 0f;
                PossessionProofReport("move_under_species_limit", run >= PossessionProofRunMeters && speed <= v.Profile.SprintSpeed * PossessionProofSpeedTolerance,
                    $"ran {run:F2} m (sum of per-tick ground moves; straight line {Flat(v.Body.Position - _possessionProofRunStart):F2} m) in {seconds:F2} s of simulation = {speed:F2} m/s (species sprint limit {v.Profile.SprintSpeed:F2} m/s, Hero walk {KinematicInputWalk():F2} m/s).");
                _possessionProofNextDrawnFrame = Engine.GetFramesDrawn() + 1;
                SavePossessionProofScreenshot("1_third_person_white_lizard.png");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 3;
                return;
            }
            case 3: // eat
            {
                AimPossessionCameraAt(v.Body.Position, _possessionScriptedTarget ?? v.PreyPosition);
                bool ate = v.State.MealsEaten > _possessionProofMealsBefore;
                if (!ate && v.PreyIndex >= 0 && now - _possessionProofWaitStartMs < PossessionProofEatTimeoutMs) return;
                _possessionScriptedTarget = null;
                PossessionProofReport("eat", ate, ate ? $"meals {v.State.MealsEaten}, hunger {v.Hunger * 100f:F0}%, adaptation points {v.State.AdaptationPoints:F2}." : $"no meal (nearest prey slot {v.PreyIndex}, {v.PreyDistance:F1} m).");
                if (_hudCanvas != null) _hudCanvas.Visible = true; // the creature HUD strip for the next picture
                _possessionProofNextDrawnFrame = Engine.GetFramesDrawn() + PossessionProofSettleFrames;
                _possessionProofStep = 4;
                return;
            }
            case 4:
                if (!_possessionProofHudShot)
                {
                    SavePossessionProofScreenshot("2_lizard_hud_after_meal.png");
                    _possessionProofHudShot = true; // the picture is taken once; then the proof waits for survival points
                    _possessionProofWaitStartMs = now;
                }
                if (v.State.AdaptationPoints < _possession.Settings.AdaptCostPoints && now - _possessionProofWaitStartMs < PossessionProofPointsTimeoutMs) return;
                if (_hudCanvas != null) _hudCanvas.Visible = false;
                PossessionProofReport("points_earned", v.State.AdaptationPoints >= _possession.Settings.AdaptCostPoints,
                    $"{v.State.AdaptationPoints:F2} points from {v.State.MealsEaten} meals and {v.State.SurvivedSeconds:F0} s survived (one /adapt step costs {_possession.Settings.AdaptCostPoints:F1}).");
                _possessionProofHeightBefore = 2f * v.Body.HalfExtents.Y;
                _possessionProofSprintBefore = v.Profile.SprintSpeed;
                _possessionProofGeneBefore = v.State.BodySizeGene;
                HandleChatCommand("/adapt size");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 5;
                return;
            case 5: // adapt: the gene changes, then the live collision box follows (it waits for room)
            {
                float height = 2f * v.Body.HalfExtents.Y;
                if ((v.State.BodySizeGene == _possessionProofGeneBefore || height <= _possessionProofHeightBefore) && now - _possessionProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                bool changed = v.State.BodySizeGene > _possessionProofGeneBefore && height > _possessionProofHeightBefore && v.Profile.SprintSpeed > _possessionProofSprintBefore;
                PossessionProofReport("adapt_size_measured", changed,
                    $"gene {_possessionProofGeneBefore:+0.000;-0.000} -> {v.State.BodySizeGene:+0.000;-0.000} (legal {v.State.GeneMin:+0.00;-0.00} .. {v.State.GeneMax:+0.00;-0.00}); live collision box height {_possessionProofHeightBefore:F3} -> {height:F3} m; sprint limit {_possessionProofSprintBefore:F3} -> {v.Profile.SprintSpeed:F3} m/s; body size {v.BodySize:F3}.");
                _possessionProofGeneBefore = v.State.BodySizeGene; // the parent gene (adapted or not) that the child inherits
                HandleChatCommand("/offspring");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 6;
                return;
            }
            case 6: // offspring
                if (v.State.Generation < 2 && now - _possessionProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                _possessionProofSizeAtHatch = v.BodySize;
                PossessionProofReport("offspring_inherits", v.State.Generation == 2 && v.State.BodySizeGene >= v.State.GeneMin && v.State.BodySizeGene <= v.State.GeneMax && v.BodySize < v.AdultBodySize,
                    $"generation {v.State.Generation}, parent gene {_possessionProofGeneBefore:+0.000;-0.000} -> child gene {v.State.BodySizeGene:+0.000;-0.000}, adult {v.AdultBodySize:F3}, hatchling size {v.BodySize:F3}, growth {v.State.GrowthStage01 * 100f:F1}%.");
                AimPossessionCameraAt(v.Body.Position, HeroBodyPosition()); // behind the hatchling, toward the idle Hero
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 7;
                return;
            case 7: // growth over game time
                if (v.BodySize <= _possessionProofSizeAtHatch + 0.0005f && now - _possessionProofWaitStartMs < PossessionProofGrowTimeoutMs) return;
                PossessionProofReport("hatchling_grows", v.BodySize > _possessionProofSizeAtHatch && v.State.GrowthStage01 > 0f,
                    $"size {_possessionProofSizeAtHatch:F4} -> {v.BodySize:F4}, growth {v.State.GrowthStage01 * 100f:F2}% after {(now - _possessionProofWaitStartMs) / 1000f:F1} s, hunger {v.Hunger * 100f:F0}%.");
                SavePossessionProofScreenshot("3_offspring_hatchling.png");
                HandleChatCommand("/possess off");
                _possessionProofWaitStartMs = now;
                _possessionProofStep = 8;
                return;
            case 8: // release: the Hero session did not move
            {
                if (v.Active && now - _possessionProofWaitStartMs < PossessionProofReplyTimeoutMs) return;
                SVector3 hero = HeroBodyPosition();
                Vector3 saved = _cameraController.HeroPosition; // the session save reads this
                float drift = Flat(hero - _possessionProofHeroStart);
                float saveGap = new Vector3(hero.X, hero.Y, hero.Z).DistanceTo(saved);
                PossessionProofReport("release_hero_session", !v.Active && !_cameraController.IsPossessionFollowActive && drift < PossessionProofHeroDriftMeters && saveGap < PossessionProofHeroDriftMeters,
                    $"possession {(v.Active ? "STILL ON" : "off")}, Hero drift {drift:F3} m, session save position ({saved.X:F1}, {saved.Y:F1}, {saved.Z:F1}) is {saveGap:F3} m from the Hero body.");
                SVector3 lizard = _whiteLizardBody.Position; // read only for the camera aim of the last picture
                SVector3 eye = hero + new SVector3(0f, CameraController.PlayerEyeHeight, 0f);
                _cameraController.SetExplicitCameraView(new Vector3(eye.X, eye.Y, eye.Z), new Vector3(lizard.X, lizard.Y, lizard.Z));
                _possessionProofNextDrawnFrame = Engine.GetFramesDrawn() + PossessionProofSettleFrames;
                _possessionProofStep = 9;
                return;
            }
            case 9:
                SavePossessionProofScreenshot("4_back_to_hero_first_person.png");
                _cameraController.IsCameraLocked = false;
                FinishPossessionProof();
                return;
        }
    }

    /// <summary>
    /// The scripted player of the proof: plans a voxel path to the prey (again every <see cref="PossessionProofRepathMs"/>,
    /// the prey moves), steers to the next waypoint, and sums the ground distance of each simulation tick.
    /// </summary>
    private void SteerPossessionProofTowardPrey(in PossessionView v, ulong now)
    {
        if (v.Tick != _possessionProofLastTick)
        {
            _possessionProofRunMeters += Flat(v.Body.Position - _possessionProofLastPos);
            _possessionProofLastPos = v.Body.Position;
            _possessionProofLastTick = v.Tick;
        }
        if (v.PreyIndex < 0) return;
        if (now - _possessionProofPathMs > PossessionProofRepathMs)
        {
            _possessionProofPathMs = now;
            bool reached = PlanSmallBodyPath(v.Body.Position, v.PreyPosition);
            _possessionProofPathIndex = 0;
            GD.Print($"[PossessionProof] Path to prey slot {v.PreyIndex}: {(reached ? "reaches the prey" : "prey not reachable, goes to the closest reachable cell")}, {_possessionProofPath.Length} cells; lizard ({v.Body.Position.X:F1}, {v.Body.Position.Y:F1}, {v.Body.Position.Z:F1}), prey ({v.PreyPosition.X:F1}, {v.PreyPosition.Y:F1}, {v.PreyPosition.Z:F1}) {v.PreyDistance:F1} m, run {_possessionProofRunMeters:F1} m.");
        }
        while (_possessionProofPathIndex < _possessionProofPath.Length &&
               Flat(WaypointFeet(_possessionProofPath[_possessionProofPathIndex]) - v.Body.Position) < PossessionProofWaypointReachM)
        {
            _possessionProofPathIndex++;
        }
        _possessionScriptedTarget = _possessionProofPathIndex < _possessionProofPath.Length ? WaypointFeet(_possessionProofPath[_possessionProofPathIndex]) : v.PreyPosition;
    }

    /// <summary>
    /// A breadth-first search over cells a small body can stand in (one free cell above solid ground or water; the Hero
    /// pathfinder needs two). A move steps up at most one cell or drops at most <see cref="PossessionProofMaxDrop"/>.
    /// The path goes to the prey cell or, if the prey is out of reach, to the reachable cell nearest to it.
    /// </summary>
    private bool PlanSmallBodyPath(SVector3 feet, SVector3 prey)
    {
        (int X, int Y, int Z) start = ((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Y + 0.05f), (int)MathF.Floor(feet.Z));
        (int X, int Y, int Z) goal = ((int)MathF.Floor(prey.X), (int)MathF.Floor(prey.Y + 0.05f), (int)MathF.Floor(prey.Z));
        _possessionProofCameFrom.Clear();
        _possessionProofOpen.Clear();
        _possessionProofCameFrom[start] = start;
        _possessionProofOpen.Enqueue(start);
        var best = start;
        float bestDist = CellDistance(start, goal);
        ReadOnlySpan<(int X, int Z)> dirs = stackalloc (int, int)[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        while (_possessionProofOpen.Count > 0)
        {
            var c = _possessionProofOpen.Dequeue();
            float d = CellDistance(c, goal);
            if (d < bestDist) { bestDist = d; best = c; }
            if (d <= 1.01f) break;
            foreach (var (dx, dz) in dirs)
            {
                int nx = c.X + dx, nz = c.Z + dz;
                if (Math.Abs(nx - start.X) > PossessionProofSearchRadius || Math.Abs(nz - start.Z) > PossessionProofSearchRadius) continue;
                for (int dy = 1; dy >= -PossessionProofMaxDrop; dy--)
                {
                    int ny = c.Y + dy;
                    if (Math.Abs(ny - start.Y) > PossessionProofSearchHeight) continue;
                    if (dy == 1 && _voxelWorld.GetVoxel(c.X, c.Y + 1, c.Z).IsSolid) continue; // no room to climb
                    if (dy < 0 && _voxelWorld.GetVoxel(nx, ny + 1, nz).IsSolid) break;        // the drop shaft is blocked
                    var floor = _voxelWorld.GetVoxel(nx, ny - 1, nz);
                    if (_voxelWorld.GetVoxel(nx, ny, nz).IsSolid || !(floor.IsSolid || floor.IsFluid)) continue; // ground, or water to swim on
                    var n = (nx, ny, nz);
                    if (_possessionProofCameFrom.TryAdd(n, c)) _possessionProofOpen.Enqueue(n);
                    break;
                }
            }
        }
        int count = 0;
        for (var c = best; ; c = _possessionProofCameFrom[c]) { count++; if (c == start) break; }
        _possessionProofPath = new System.Numerics.Vector3[count];
        int i = count;
        for (var c = best; ; c = _possessionProofCameFrom[c]) { _possessionProofPath[--i] = new System.Numerics.Vector3(c.X, c.Y - 1, c.Z); if (c == start) break; }
        return bestDist <= 1.01f;
    }

    private static float CellDistance((int X, int Y, int Z) a, (int X, int Y, int Z) b) =>
        MathF.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z)));

    /// <summary>The feet point on top of a path foot block.</summary>
    private static SVector3 WaypointFeet(System.Numerics.Vector3 footBlock) => new(footBlock.X + 0.5f, footBlock.Y + 1f, footBlock.Z + 0.5f);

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

    private (bool Pass, string Detail) CheckPossessionBegins(uint ticks)
    {
        PossessionView v = _possessionView;
        _selfTestPossessionHero = HeroBodyPosition();
        _selfTestPossessionCreature = v.Body.Position;
        if (v.Active)
        {
            _possessionScriptedTarget = v.PreyIndex >= 0 ? v.PreyPosition : v.Body.Position + new SVector3(10f, 0f, 0f);
            _possessionScriptedSprint = false;
        }
        return (v.Active && v.State.AgentIndex == PossessableWhiteLizardSlot && _cameraController.IsPossessionFollowActive,
            v.Active ? $"after {ticks} ticks: {PossessionStatusText(in v)} Follow camera {_cameraController.IsPossessionFollowActive}." : $"no possession after {ticks} ticks");
    }

    private (bool Pass, string Detail) CheckPossessionMoves(uint ticks)
    {
        PossessionView v = _possessionView;
        _possessionScriptedTarget = null;
        float moved = Flat(v.Body.Position - _selfTestPossessionCreature);
        float heroDrift = Flat(HeroBodyPosition() - _selfTestPossessionHero);
        return (v.Active && moved >= 0.5f && heroDrift < PossessionProofHeroDriftMeters,
            $"creature moved {moved:F2} m in {ticks} ticks (trot limit {v.Profile.TrotSpeed:F2} m/s), idle Hero drift {heroDrift:F3} m");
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
