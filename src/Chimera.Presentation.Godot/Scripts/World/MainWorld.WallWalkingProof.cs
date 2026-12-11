using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Physics;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for wall and ceiling walking: <c>--capture-wall-walking-proof</c>. Possesses the White Lizard on the
/// TEST SEED and searches the real voxels around it for a wall that rises from a floor to a roof (an inside corner of
/// wall and ceiling with a roof run away from the wall). No coordinates are fixed: the search box is the food search box
/// of the creature, and the nearest corner by walking path wins. The scripted player walks there with wall walking off
/// (<c>/cling off</c>), turns it on (<c>/cling on</c>), pushes into the wall (the lizard takes hold and climbs), goes on
/// under the roof, hangs there, lets go with Space and lands. One <c>[WallWalkProof] PASS|FAIL step</c> line per step
/// (9 steps) with the measured surface normal, heights and ticks; every wait has a time limit. 2 pictures (wall view,
/// ceiling view) in <c>TESTS/proofs/64_wall_walking</c>.
/// </summary>
public partial class MainWorld
{
    private const int WallWalkMinRoomCells = 2;            // the roof is at least this many cells above the floor (a climb to see)
    private const int WallWalkMaxRoomCells = 8;            // and at most this many (a short fall back)
    private const int WallWalkRoofRunCells = 2;            // roof cells away from the wall that the body can hang under
    private const int WallWalkMaxCandidates = 64;          // buffer capacity: corners given to the path search
    private const int WallWalkPathNodes = 65536;           // buffer capacity: cells the approach search visits
    private const int WallWalkMaxReplans = 4;              // approach searches again after a stuck node
    private const ulong WallWalkNodeTimeoutMs = 12000;     // real time to reach the next approach node
    private const ulong WallWalkGripTimeoutMs = 20000;     // real time for one hold change (floor to wall, wall to roof)
    private const ulong WallWalkFallTimeoutMs = 10000;     // real time to let go and land
    private const int WallWalkCeilingHoldTicks = 180;      // simulation ticks the body must hang under the roof
    private const float WallWalkCeilingRunMeters = 0.8f;   // the walk along the roof before the body hangs still
    private const float WallWalkArriveMeters = 0.15f;      // the body centre this close to the corner cell centre
    private const float WallWalkBudgetMs = 2.0f;           // the possession step budget (sub-simulation)
    private const float WallWalkHeightTolerance = 0.01f;   // m: a box face on a voxel face

    private bool _autoCaptureWallWalkingProof;
    private int _wallWalkStep = -1;
    private int _wallWalkStableFrames;
    private int _wallWalkLastLoadedChunks = -1;
    private ulong _wallWalkWaitStartMs;
    private int _wallWalkPassed;
    private int _wallWalkFailed;
    private int _wallWalkReplans;
    private int _wallWalkNode;
    private readonly List<SVector3> _wallWalkPath = new();
    private (int X, int Y, int Z, int Dx, int Dz, int RoofY) _wallWalkCorner;
    private ulong _wallWalkPhaseTick;
    private ulong _wallWalkCeilingStartTick;
    private bool _wallWalkCeilingLost; // a published state under the roof run showed no ceiling hold
    private SVector3 _wallWalkCeilingStart;
    private float _wallWalkReleaseFeetY;
    private ulong _wallWalkReleaseTick;
    private bool _wallWalkWallPicture;
    private bool _wallWalkCeilingPicture;
    private bool _wallWalkCeilingPictureSaved;
    private int _wallWalkNextDrawnFrame;
    private SmallBodyPathSearch? _wallWalkSearch; // main thread only (the proof)

    private void WallWalkReport(string step, bool pass, string detail)
    {
        if (pass) _wallWalkPassed++; else _wallWalkFailed++;
        GD.Print($"[WallWalkProof] {(pass ? "PASS" : "FAIL")} {step}: {detail}");
    }

    private static string Vec(SVector3 v) => $"({v.X:F2}, {v.Y:F2}, {v.Z:F2})";

    private void ProcessMainWorldWallWalkingProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _wallWalkStep >= done) return;
        ulong now = Time.GetTicksMsec();

        if (_wallWalkStep < 0)
        {
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _wallWalkWaitStartMs = now;
            _wallWalkStep = 0;
            return;
        }
        if (_wallWalkStep == 0)
        {
            bool timedOut = now - _wallWalkWaitStartMs > PossessionProofStreamTimeoutMs;
            if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _wallWalkLastLoadedChunks))
            {
                _wallWalkLastLoadedChunks = _loadedChunkCount;
                _wallWalkStableFrames = 0;
                return;
            }
            if (!timedOut && ++_wallWalkStableFrames < PossessionProofStableFrames) return;
            if (timedOut) GD.Print($"[WallWalkProof] Chunk streaming did not settle in {PossessionProofStreamTimeoutMs / 1000} s. The proof goes on.");
            HandleChatCommand("/possess white");
            _wallWalkWaitStartMs = now;
            _wallWalkStep = 1;
            return;
        }

        PossessionView v = _possessionView;
        if (_wallWalkStep == 6 && v.Active && v.Grip.Normal.Y >= 0f) _wallWalkCeilingLost = true;
        if (Engine.GetFramesDrawn() < _wallWalkNextDrawnFrame) return;
        SVector3 wallDir = new(_wallWalkCorner.Dx, 0f, _wallWalkCorner.Dz);

        switch (_wallWalkStep)
        {
            case 1: // possess
                if (!v.Active && now - _wallWalkWaitStartMs < PossessionProofReplyTimeoutMs) return;
                WallWalkReport("possess", v.Active && v.CanCling,
                    v.Active ? $"{v.State.Species}, feet {Vec(v.Body.Position)}, body height {v.Profile.BodyHeight:F3} m, box {2f * v.Body.HalfExtents.X:F2} m wide; {ClingStatusText(in v)}" : "no possession view in time");
                if (!v.Active) { FinishWallWalkingProof(); return; }
                HandleChatCommand("/cling off"); // the approach walk uses the floor route (it does not climb)
                _wallWalkStep = 2;
                return;
            case 2: // find a wall with a roof near the lizard, and the walk to it
            {
                bool found = PlanWallWalkApproach(in v, out string detail);
                WallWalkReport("find_wall_and_roof", found, detail);
                if (!found) { FinishWallWalkingProof(); return; }
                _wallWalkWaitStartMs = now;
                _wallWalkStep = 3;
                return;
            }
            case 3: // walk to the foot of the wall
            {
                SVector3 spot = new(_wallWalkCorner.X + 0.5f, _wallWalkCorner.Y, _wallWalkCorner.Z + 0.5f);
                float toSpot = Flat(v.Body.Position - spot);
                bool there = v.Body.IsGrounded && toSpot <= WallWalkArriveMeters && MathF.Abs(v.Body.Position.Y - spot.Y) < 0.5f;
                if (!there)
                {
                    SteerWallWalkApproach(in v, now);
                    if (_wallWalkReplans <= WallWalkMaxReplans) return;
                }
                _possessionScriptedTarget = null;
                WallWalkReport("reach_wall_foot", there, $"feet {Vec(v.Body.Position)}, {toSpot:F2} m from the corner cell centre {Vec(spot)}, approach searches {_wallWalkReplans + 1}.");
                if (!there) { FinishWallWalkingProof(); return; }
                HandleChatCommand("/cling on");
                _possessionScriptedSprint = false;
                _possessionScriptedTarget = v.Body.Position + (wallDir * 1000f); // push into the wall (the W key toward it)
                AimPossessionCameraAt(v.Body.Position, v.Body.Position + wallDir);
                _wallWalkPhaseTick = v.Tick;
                _wallWalkWaitStartMs = now;
                _wallWalkStep = 4;
                return;
            }
            case 4: // floor to wall
            {
                bool onWall = v.Grip.Normal == -wallDir;
                if (!onWall && now - _wallWalkWaitStartMs < WallWalkGripTimeoutMs) return;
                WallWalkReport("floor_to_wall", onWall,
                    $"face normal {Vec(v.Grip.Normal)} (expected {Vec(-wallDir)}), feet {Vec(v.Body.Position)}, {v.Tick - _wallWalkPhaseTick} ticks after /cling on; box side on the wall face: {FaceGap(in v, wallDir):F4} m gap.");
                if (!onWall) { FinishWallWalkingProof(); return; }
                _wallWalkPhaseTick = v.Tick;
                _wallWalkWaitStartMs = now;
                _wallWalkStep = 5;
                return;
            }
            case 5: // wall to ceiling (picture 1 halfway up the wall)
            {
                float climbed = v.Body.Position.Y - _wallWalkCorner.Y;
                if (!_wallWalkWallPicture && v.Grip.Normal == -wallDir && climbed >= v.Profile.BodyHeight)
                {
                    _wallWalkWallPicture = true;
                    LogWallWalkView(in v, "1_wall_view.png");
                    SaveWallWalkScreenshot("1_wall_view.png");
                    return;
                }
                bool onRoof = v.Grip.Normal == -SVector3.UnitY;
                if (!onRoof && now - _wallWalkWaitStartMs < WallWalkGripTimeoutMs) return;
                float top = v.Body.Position.Y + (2f * v.Body.HalfExtents.Y);
                WallWalkReport("wall_to_ceiling", onRoof && MathF.Abs(top - _wallWalkCorner.RoofY) < WallWalkHeightTolerance,
                    $"face normal {Vec(v.Grip.Normal)}, box top {top:F3} m at the roof face y {_wallWalkCorner.RoofY} (gap {_wallWalkCorner.RoofY - top:F4} m), climbed {climbed:F2} m up the wall in {v.Tick - _wallWalkPhaseTick} ticks, wall picture {_wallWalkWallPicture}.");
                if (!onRoof) { FinishWallWalkingProof(); return; }
                _wallWalkCeilingStart = v.Body.Position;
                _wallWalkCeilingStartTick = v.Tick;
                _wallWalkWaitStartMs = now;
                _wallWalkStep = 6;
                return;
            }
            case 6: // along the roof, then hang still (picture 2)
            {
                float along = Flat(v.Body.Position - _wallWalkCeilingStart);
                if (along >= WallWalkCeilingRunMeters || v.Grip.Normal.Y >= 0f) _possessionScriptedTarget = null; // hang still
                if (!_wallWalkCeilingPicture && _possessionScriptedTarget == null && v.Grip.Normal.Y < 0f)
                {
                    _wallWalkCeilingPicture = true;
                    // Look up along the roof run (the wall behind): the follow camera comes below the body.
                    _cameraController.SetHeroOrientation(MathF.Atan2(wallDir.X, wallDir.Z), -PossessionProofCameraPitchRad);
                    _wallWalkNextDrawnFrame = Engine.GetFramesDrawn() + PossessionProofSettleFrames;
                    return;
                }
                if (_wallWalkCeilingPicture && !_wallWalkCeilingPictureSaved)
                {
                    _wallWalkCeilingPictureSaved = true;
                    LogWallWalkView(in v, "2_ceiling_view.png");
                    SaveWallWalkScreenshot("2_ceiling_view.png");
                    return;
                }
                bool falling = _wallWalkCeilingLost;
                ulong hung = v.Tick - _wallWalkCeilingStartTick;
                if (!falling && hung < WallWalkCeilingHoldTicks && now - _wallWalkWaitStartMs < WallWalkGripTimeoutMs) return;
                float top = v.Body.Position.Y + (2f * v.Body.HalfExtents.Y);
                WallWalkReport("ceiling_hold", !falling && hung >= WallWalkCeilingHoldTicks && MathF.Abs(top - _wallWalkCorner.RoofY) < WallWalkHeightTolerance,
                    $"{hung} ticks under the roof with every published state holding it (needed {WallWalkCeilingHoldTicks}), walked {along:F2} m along it, then still; face normal {Vec(v.Grip.Normal)}, box top {top:F3} m (roof face y {_wallWalkCorner.RoofY}), feet {Vec(v.Body.Position)}.");
                if (falling) { FinishWallWalkingProof(); return; }
                _wallWalkReleaseFeetY = v.Body.Position.Y;
                _wallWalkReleaseTick = v.Tick;
                _possessionScriptedRelease = true; // Space
                _wallWalkWaitStartMs = now;
                _wallWalkStep = 7;
                return;
            }
            case 7: // Space lets go
            {
                bool free = !v.Grip.IsHolding;
                if (!free && now - _wallWalkWaitStartMs < WallWalkFallTimeoutMs) return;
                _possessionScriptedRelease = false;
                WallWalkReport("release", free, $"hold {(free ? "none" : "STILL " + Vec(v.Grip.Normal))} {v.Tick - _wallWalkReleaseTick} ticks after Space; feet {Vec(v.Body.Position)}, velocity {Vec(v.Body.Velocity)}.");
                if (!free) { FinishWallWalkingProof(); return; }
                _wallWalkWaitStartMs = now;
                _wallWalkStep = 8;
                return;
            }
            case 8: // fall under gravity and land
            {
                bool landed = v.Body.IsGrounded && !v.Grip.IsHolding;
                if (!landed && now - _wallWalkWaitStartMs < WallWalkFallTimeoutMs) return;
                float drop = _wallWalkReleaseFeetY - v.Body.Position.Y;
                float seconds = (v.Tick - _wallWalkReleaseTick) / 60f;
                float g = seconds > 0f ? 2f * drop / (seconds * seconds) : 0f; // mean acceleration of the fall
                float floorY = FloorTopBelow(v.Body.Position);
                WallWalkReport("land", landed && g >= 9.81f && MathF.Abs(v.Body.Position.Y - floorY) < 0.05f,
                    $"landed {landed} at feet {Vec(v.Body.Position)} on the floor top y {floorY:F2}; fell {drop:F2} m in {v.Tick - _wallWalkReleaseTick} ticks = mean acceleration {g:F1} m/s² (game gravity {v.Profile.Gravity:F1}, at least 9.81).");
                WallWalkReport("cost_under_budget", v.StepCount > 0 && v.StepMaxMs < WallWalkBudgetMs,
                    $"possession step (cling included), every worker tick from /cling on to the landing ({v.StepCount} ticks): mean {v.StepMeanMs * 1000f:F1} µs, max {v.StepMaxMs * 1000f:F1} µs (budget {WallWalkBudgetMs:F1} ms).");
                HandleChatCommand("/possess off");
                FinishWallWalkingProof();
                return;
            }
        }
    }

    /// <summary>The gap between the box side and the wall face (0 when the box is on the face).</summary>
    private static float FaceGap(in PossessionView v, SVector3 wallDir)
    {
        float side = wallDir.X != 0f ? v.Body.Position.X + (wallDir.X * v.Body.HalfExtents.X) : v.Body.Position.Z + (wallDir.Z * v.Body.HalfExtents.Z);
        float face = MathF.Round(side);
        return MathF.Abs(face - side);
    }

    /// <summary>The top of the first solid voxel at or below the feet (main thread voxel read).</summary>
    private float FloorTopBelow(SVector3 feet)
    {
        int x = (int)MathF.Floor(feet.X), z = (int)MathF.Floor(feet.Z);
        for (int y = (int)MathF.Floor(feet.Y + 0.01f); y > feet.Y - 64f; y--)
        {
            if (_voxelWorld.GetVoxel(x, y - 1, z).IsSolid) return y;
        }
        return float.NaN;
    }

    private bool IsOpenCell(int x, int y, int z)
    {
        var c = _voxelWorld.GetVoxel(x, y, z);
        return !c.IsSolid && !c.IsFluid;
    }

    private bool IsSolidCell(int x, int y, int z) => _voxelWorld.GetVoxel(x, y, z).IsSolid;

    /// <summary>
    /// A floor cell at the foot of a wall that rises to a roof: the cell column is open from the floor to the roof, the wall
    /// column beside it is solid from the floor to the roof, and the roof goes on away from the wall with room under it.
    /// </summary>
    private bool IsWallRoofCorner(int x, int y0, int z, int dx, int dz, int bodyCells, out int roofY)
    {
        roofY = 0;
        if (!IsSolidCell(x, y0 - 1, z)) return false;
        int y = y0;
        while (y - y0 <= WallWalkMaxRoomCells && IsOpenCell(x, y, z)) y++;
        if (!IsSolidCell(x, y, z) || y - y0 < Math.Max(WallWalkMinRoomCells, bodyCells + 1) || y - y0 > WallWalkMaxRoomCells) return false;
        roofY = y;
        for (int k = y0; k <= roofY; k++)
        {
            if (!IsSolidCell(x + dx, k, z + dz)) return false;
        }
        for (int i = 1; i <= WallWalkRoofRunCells; i++)
        {
            int rx = x - (i * dx), rz = z - (i * dz);
            if (!IsSolidCell(rx, roofY, rz)) return false;
            for (int k = roofY - bodyCells; k < roofY; k++)
            {
                if (!IsOpenCell(rx, k, rz)) return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Main thread voxel reads: the corners inside the food search box of the creature, then the nearest by walking path
    /// (the possession's own small-body path search, with the body box, step and jump of this creature).
    /// </summary>
    private bool PlanWallWalkApproach(in PossessionView v, out string detail)
    {
        var s = _possession.Settings; // immutable after construction
        int radius = (int)MathF.Ceiling(s.FoodSearchRadiusMeters), height = (int)MathF.Ceiling(s.FoodSearchHeightMeters);
        int bodyCells = Math.Max(1, (int)MathF.Ceiling(v.Profile.BodyHeight - 0.05f));
        SVector3 feet = v.Body.Position;
        int fx = (int)MathF.Floor(feet.X), fy = (int)MathF.Floor(feet.Y + 0.05f), fz = (int)MathF.Floor(feet.Z);
        var corners = new List<(float D, int X, int Y, int Z, int Dx, int Dz, int RoofY)>();
        ReadOnlySpan<(int Dx, int Dz)> sides = stackalloc (int, int)[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        for (int x = fx - radius; x <= fx + radius; x++)
        for (int z = fz - radius; z <= fz + radius; z++)
        for (int y = fy - height; y <= fy + height; y++)
        {
            if (!IsOpenCell(x, y, z) || !IsSolidCell(x, y - 1, z)) continue;
            foreach (var (dx, dz) in sides)
            {
                if (!IsWallRoofCorner(x, y, z, dx, dz, bodyCells, out int roofY)) continue;
                corners.Add((SVector3.Distance(feet, new SVector3(x + 0.5f, y, z + 0.5f)), x, y, z, dx, dz, roofY));
            }
        }
        corners.Sort((a, b) => a.D.CompareTo(b.D));
        int n = Math.Min(corners.Count, WallWalkMaxCandidates);
        if (n == 0)
        {
            detail = $"no wall with a roof {WallWalkMinRoomCells}..{WallWalkMaxRoomCells} cells above its foot in the box ±{radius} m, ±{height} m around the lizard at {Vec(feet)}.";
            return false;
        }
        var targets = new SVector3[n];
        for (int i = 0; i < n; i++) targets[i] = new SVector3(corners[i].X + 0.5f, corners[i].Y, corners[i].Z + 0.5f);
        int hit = SearchWallWalkPath(in v, targets);
        if (hit < 0)
        {
            detail = $"{corners.Count} corners found (nearest {corners[0].D:F1} m at ({corners[0].X}, {corners[0].Y}, {corners[0].Z})), but none of the nearest {n} is reachable on foot from {Vec(feet)}.";
            return false;
        }
        var c = corners[hit];
        _wallWalkCorner = (c.X, c.Y, c.Z, c.Dx, c.Dz, c.RoofY);
        detail = $"{corners.Count} corners in the box ±{radius} m, ±{height} m around the lizard at {Vec(feet)}; the nearest by path: floor cell ({c.X}, {c.Y}, {c.Z}), wall toward ({c.Dx}, 0, {c.Dz}), roof face y {c.RoofY} ({c.RoofY - c.Y} m above the floor), {c.D:F1} m straight, walk {_wallWalkPath.Count} cells.";
        return true;
    }

    /// <summary>The walking path from the body to the nearest target (by path), in <see cref="_wallWalkPath"/>. Returns the target index or -1.</summary>
    private int SearchWallWalkPath(in PossessionView v, ReadOnlySpan<SVector3> targets)
    {
        var s = _possession.Settings;
        _wallWalkSearch ??= new SmallBodyPathSearch((int)MathF.Ceiling(s.FoodSearchRadiusMeters), (int)MathF.Ceiling(s.FoodSearchHeightMeters), WallWalkPathNodes);
        CreatureLocomotionProfile p = v.Profile;
        // The apex of the collider's discrete jump, as the food search uses it.
        float jumpApex = p.Gravity > 0f ? MathF.Max(0f, (p.JumpVelocity * p.JumpVelocity / (2f * p.Gravity)) - (0.5f * p.JumpVelocity * AabbVoxelCollider.Dt)) : 0f;
        int hit = _wallWalkSearch.Search(_voxelWorld, v.Body.Position, v.Body.HalfExtents, p.StepHeight, jumpApex, targets, 0.1f, _stratigraphy);
        _wallWalkPath.Clear();
        if (hit >= 0)
        {
            foreach (SVector3 node in _wallWalkSearch.Path) _wallWalkPath.Add(node);
        }
        _wallWalkNode = Math.Min(1, _wallWalkPath.Count - 1);
        if (hit >= 0) GD.Print($"[WallWalkProof] Approach path from {Vec(v.Body.Position)}: {string.Join(" ", _wallWalkPath.ConvertAll(n => $"({n.X - 0.5f:F0},{n.Y:F0},{n.Z - 0.5f:F0})"))}");
        return hit;
    }

    /// <summary>
    /// The scripted player walks the path node by node (it jumps at a wall, as the food route player does). A node that is
    /// not reached in time starts a new search from where the body stands.
    /// </summary>
    private void SteerWallWalkApproach(in PossessionView v, ulong now)
    {
        if (_wallWalkPath.Count == 0) { _wallWalkReplans = WallWalkMaxReplans + 1; return; }
        SVector3 node = _wallWalkPath[_wallWalkNode];
        // At the node: in its column and at its floor (not on a roof above it; the feet may sink up to a cell into smooth ground).
        bool atNode = (int)MathF.Floor(v.Body.Position.X) == (int)MathF.Floor(node.X) && (int)MathF.Floor(v.Body.Position.Z) == (int)MathF.Floor(node.Z) &&
                      v.Body.Position.Y >= node.Y - 1f && v.Body.Position.Y <= node.Y + 0.5f;
        if (atNode && v.Body.IsGrounded && _wallWalkNode < _wallWalkPath.Count - 1)
        {
            _wallWalkNode++;
            _wallWalkWaitStartMs = now;
            node = _wallWalkPath[_wallWalkNode];
        }
        if (now - _wallWalkWaitStartMs > WallWalkNodeTimeoutMs)
        {
            _wallWalkReplans++;
            GD.Print($"[WallWalkProof] Approach node {_wallWalkNode} {Vec(node)} not reached in {WallWalkNodeTimeoutMs / 1000} s from {Vec(v.Body.Position)}: search {_wallWalkReplans + 1}.");
            SVector3 spot = new(_wallWalkCorner.X + 0.5f, _wallWalkCorner.Y, _wallWalkCorner.Z + 0.5f);
            Span<SVector3> target = stackalloc SVector3[] { spot };
            SearchWallWalkPath(in v, target);
            _wallWalkWaitStartMs = now;
            if (_wallWalkPath.Count == 0) { _wallWalkReplans = WallWalkMaxReplans + 1; return; }
            node = _wallWalkPath[_wallWalkNode];
        }
        _possessionScriptedTarget = node;
        AimPossessionCameraAt(v.Body.Position, node);
    }

    private void LogWallWalkView(in PossessionView v, string fileName)
    {
        bool visible = PossessionCreatureVisible(in v, out string detail);
        GD.Print($"[WallWalkProof] Picture {fileName}: face normal {Vec(v.Grip.Normal)}, feet {Vec(v.Body.Position)}, creature visible {visible}: {detail}");
    }

    private void SaveWallWalkScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[WallWalkProof] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("64_wall_walking");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        GD.Print($"[WallWalkProof] Screenshot {targetFile}: {img.SavePng(targetFile)}");
        _wallWalkNextDrawnFrame = Engine.GetFramesDrawn() + PossessionProofSettleFrames;
    }

    private void FinishWallWalkingProof()
    {
        _wallWalkStep = 99;
        _possessionScriptedTarget = null;
        _possessionScriptedRelease = false;
        SafeQuitAutomatedCapture($"[WallWalkProof] SUMMARY {(_wallWalkFailed == 0 ? "PASS" : "FAIL")}: {_wallWalkPassed} passed, {_wallWalkFailed} failed.");
    }
}
