using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof capture for the voxel surface look: <c>--capture-visual-audit-proof</c> on the TEST SEED. Visits targets that
/// it finds in the world (no fixed coordinates): the nearest surface tree (close and at 30 m), a sky island (from below
/// and from the side), the highest summit, the shelter, the castle keep (when the plan exists), the showcase barn, the largest
/// lake shore and a cavern. Then it holds the 30 m tree view for a frame time window (use <c>--log-frame-sections</c> before the
/// capture arg). Every wait has a time limit. Pictures go to TESTS/proofs/61_visual_audit.
/// </summary>
public partial class MainWorld
{
    private const ulong VisualAuditViewTimeoutMs = 90_000;   // real time for the streaming of one view to settle
    private const ulong VisualAuditTotalTimeoutMs = 20UL * 60_000UL;
    private const int VisualAuditStableFrames = 120;         // frames with a constant chunk count before a shot
    private const int VisualAuditSettleFrames = 60;          // drawn frames for mesh upload before a shot
    private const ulong VisualAuditFrameHoldMs = 22_000;     // each hold phase: at least one whole 10 s frame section window
    private const int VisualAuditIslandScanRadius = 112;     // cells around the Hero searched for a sky island
    private const int VisualAuditIslandMinY = 96;            // sky islands float above this height (SkyArchipelagoGenerator)
    private const int VisualAuditIslandMaxY = 224;

    private bool _autoCaptureVisualAuditProof;
    private int _visualAuditStep = -1;
    private ulong _visualAuditStartMs, _visualAuditWaitStartMs;
    private int _visualAuditStableFrames, _visualAuditLastLoadedChunks = -1, _visualAuditNextFrame;
    private readonly List<(string Name, Vector3 Hero, Vector3 Eye, Vector3 Target)> _visualAuditViews = new();
    private int _visualAuditView;
    private bool _visualAuditTreeFound;
    private (int X, int Y, int Z) _visualAuditTree;

    private void ProcessVisualAuditProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _visualAuditStep >= done) return;
        ulong now = Time.GetTicksMsec();
        if (_visualAuditStartMs == 0) _visualAuditStartMs = now;
        if (now - _visualAuditStartMs > VisualAuditTotalTimeoutMs)
        {
            _visualAuditStep = done;
            SafeQuitAutomatedCapture($"[VisualAudit] Timed out after {VisualAuditTotalTimeoutMs / 60_000UL} min at view {_visualAuditView}. Quitting.");
            return;
        }

        if (_visualAuditStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            _visualAuditStep = 0;
            return;
        }

        if (_visualAuditStep == 1 || _visualAuditStep == 3)
        {
            var v = _visualAuditViews[_visualAuditView];
            _cameraController.SetExplicitCameraView(v.Eye, v.Target);
        }
        if (!VisualAuditStreamSettled(now)) return;
        if (Engine.GetFramesDrawn() < _visualAuditNextFrame) return;

        switch (_visualAuditStep)
        {
            case 0: // find the tree (the tree fall proof finder: streamed area first, then the seed scatter columns)
            {
                SVector3 hero;
                lock (_heroInputLock) hero = _heroKinematicBody.Position;
                if (FindProofTree(hero, (int.MinValue, 0, 0), out _visualAuditTree, out _, out _))
                {
                    _visualAuditTreeFound = true;
                    GD.Print($"[VisualAudit] Tree: trunk base ({_visualAuditTree.X}, {_visualAuditTree.Y}, {_visualAuditTree.Z}) {_voxelWorld.GetVoxel(_visualAuditTree.X, _visualAuditTree.Y, _visualAuditTree.Z).Material}, {TrunkHeight(_visualAuditTree)} cells tall.");
                    BuildVisualAuditViews();
                    _visualAuditStep = 1;
                    StartVisualAuditView();
                    break;
                }
                _treeProofCandidates ??= PredictWoodyTreeColumns(hero);
                if (_treeProofCandidateIndex >= _treeProofCandidates.Count)
                {
                    GD.Print("[VisualAudit] No tree near the Hero or at the predicted tree columns: the tree views are skipped.");
                    BuildVisualAuditViews();
                    _visualAuditStep = 1;
                    StartVisualAuditView();
                    break;
                }
                var (cx, cz) = _treeProofCandidates[_treeProofCandidateIndex++];
                TeleportHero(new Vector3(cx + 3.5f, _stratigraphy.GetSurfaceElevation(cx + 3, cz) + 1.6f, cz + 0.5f));
                ResetVisualAuditWait();
                break;
            }
            case 1: // a view: the shot when the streaming has settled
            {
                var v = _visualAuditViews[_visualAuditView];
                bool looksOffPass = _visualAuditLooksOffShot && v.Name == "built_sample_wall";
                SaveVisualAuditScreenshot($"{_visualAuditView + 1:D2}_{v.Name}{(looksOffPass ? "_looks_off" : "")}.png");
                if (v.Name == "built_sample_wall" && !_visualAuditLooksOffShot)
                {
                    // The same view with the block looks off (the plain kind: the older grout grid look), for comparison.
                    _visualAuditLooksOffShot = true;
                    _voxelPresentation?.SetBlockLooksEnabled(false);
                    _visualAuditNextFrame = Engine.GetFramesDrawn() + 3;
                    break;
                }
                if (looksOffPass)
                {
                    _voxelPresentation?.SetBlockLooksEnabled(true);
                }
                _visualAuditView++;
                if (_visualAuditView < _visualAuditViews.Count)
                {
                    StartVisualAuditView();
                    break;
                }
                // Frame time hold on the close tree view (block faces fill much of the screen), else the first view.
                _visualAuditView = Math.Max(0, _visualAuditViews.FindIndex(x => x.Name == "tree_close"));
                if (_visualAuditViews.Count == 0)
                {
                    _visualAuditStep = done;
                    SafeQuitAutomatedCapture("[VisualAudit] SUMMARY: no views. Quitting.");
                    break;
                }
                StartVisualAuditView();
                _visualAuditStep = 2;
                break;
            }
            case 2:
                // Frame hold in three phases on one view: block looks on, off, on (compare the 10 s windows of each phase).
                _visualAuditHoldPhase = 0;
                StartVisualAuditHoldPhase(now);
                _visualAuditStep = 3;
                break;
            case 3:
                if (now - _visualAuditWaitStartMs < VisualAuditFrameHoldMs) break;
                GD.Print($"[VisualAudit] Frame hold phase {_visualAuditHoldPhase + 1} end.");
                if (++_visualAuditHoldPhase < 3)
                {
                    StartVisualAuditHoldPhase(now);
                    break;
                }
                _voxelPresentation?.SetBlockLooksEnabled(true);
                _visualAuditStep = done;
                SafeQuitAutomatedCapture($"[VisualAudit] SUMMARY: {_visualAuditViews.Count} views captured. Quitting.");
                break;
        }
    }

    private int _visualAuditHoldPhase;
    private bool _visualAuditLooksOffShot;

    private void StartVisualAuditHoldPhase(ulong now)
    {
        bool looks = _visualAuditHoldPhase != 1;
        _voxelPresentation?.SetBlockLooksEnabled(looks);
        _visualAuditWaitStartMs = now;
        GD.Print($"[VisualAudit] Frame hold phase {_visualAuditHoldPhase + 1} of 3 start on view {_visualAuditViews[_visualAuditView].Name}: block looks {(looks ? "on" : "off")} ({VisualAuditFrameHoldMs / 1000} s).");
    }

    /// <summary>True when the chunk streaming is idle and the loaded chunk count was stable for some frames, or when the wait timed out.</summary>
    private bool VisualAuditStreamSettled(ulong now)
    {
        if (_visualAuditStep >= 2) return true;
        if (_visualAuditWaitStartMs == 0) _visualAuditWaitStartMs = now;
        bool timedOut = now - _visualAuditWaitStartMs > VisualAuditViewTimeoutMs;
        if (!timedOut && (_pendingChunkLoadCount > 0 || _needsRemesh || _loadedChunkCount != _visualAuditLastLoadedChunks))
        {
            _visualAuditLastLoadedChunks = _loadedChunkCount;
            _visualAuditStableFrames = 0;
            return false;
        }
        if (!timedOut && ++_visualAuditStableFrames < VisualAuditStableFrames) return false;
        if (timedOut && _visualAuditStableFrames >= 0)
        {
            GD.Print($"[VisualAudit] Streaming did not settle in {VisualAuditViewTimeoutMs / 1000} s (pending {_pendingChunkLoadCount}, {_loadedChunkCount} chunks). The capture goes on.");
            _visualAuditStableFrames = int.MinValue; // log once for this wait
        }
        return true;
    }

    private void ResetVisualAuditWait()
    {
        _visualAuditWaitStartMs = 0;
        _visualAuditStableFrames = 0;
        _visualAuditLastLoadedChunks = -1;
    }

    private void StartVisualAuditView()
    {
        var v = _visualAuditViews[_visualAuditView];
        TeleportHero(v.Hero);
        _cameraController!.SetExplicitCameraView(v.Eye, v.Target);
        ResetVisualAuditWait();
        _visualAuditNextFrame = Engine.GetFramesDrawn() + VisualAuditSettleFrames;
        GD.Print($"[VisualAudit] View {_visualAuditView + 1} of {_visualAuditViews.Count}: {v.Name}, eye {v.Eye}, target {v.Target}.");
    }

    /// <summary>The views, each from a target that the world gives: the tree, terrain landmarks, the shelter, the castle plan, the barn, a cavern.</summary>
    private void BuildVisualAuditViews()
    {
        _visualAuditViews.Clear();
        float eye = CameraController.PlayerEyeHeight;
        Vector3 Ground(float x, float z) => new(x, _stratigraphy.GetSurfaceElevation((int)MathF.Floor(x), (int)MathF.Floor(z)) + 1.05f, z);

        if (_visualAuditTreeFound)
        {
            var t = new Vector3(_visualAuditTree.X + 0.5f, _visualAuditTree.Y, _visualAuditTree.Z + 0.5f);
            int h = TrunkHeight(_visualAuditTree);
            var close = Ground(t.X + 5f, t.Z + 3f);
            _visualAuditViews.Add(("tree_close", close, close + new Vector3(0f, eye + 1.5f, 0f), t + new Vector3(0f, h * 0.6f, 0f)));
            var far = Ground(t.X + 26f, t.Z + 15f);
            _visualAuditViews.Add(("tree_30m", far, far + new Vector3(0f, eye + 4f, 0f), t + new Vector3(0f, h * 0.5f, 0f)));

            if (FindVisualAuditSkyIsland(t, out Vector3 island))
            {
                var below = Ground(island.X + 18f, island.Z + 10f);
                _visualAuditViews.Add(("sky_island_from_ground", below, below + new Vector3(0f, eye, 0f), island));
                var sideEye = island + new Vector3(16f, 4f, 12f);
                _visualAuditViews.Add(("sky_island_side", Ground(sideEye.X, sideEye.Z), sideEye, island + new Vector3(0f, -2f, 0f)));
            }
            else
            {
                GD.Print($"[VisualAudit] No sky island voxel within {VisualAuditIslandScanRadius} cells of the tree: the island views are skipped.");
            }
        }

        ScanVisualParityLandmarks();
        var summit = _visualParitySummit;
        var summitEye = summit + new Vector3(16f, 3f, 11f);
        _visualAuditViews.Add(("summit_snow", Ground(summitEye.X, summitEye.Z), summitEye, summit + new Vector3(0f, -4f, 0f)));

        var shelter = _shelterCenterPos;
        var shelterEye = shelter + new Vector3(15f, 11f, 12f);
        _visualAuditViews.Add(("shelter", Ground(shelterEye.X, shelterEye.Z), shelterEye, shelter + new Vector3(0f, 1f, 0f)));

        // Set-up only: a short wall of built sample blocks on the ground near the shelter (air cells only), so that the
        // block looks of snow, ice, Malachor V, stone, timber and bronze show in one view.
        var wall = Ground(shelter.X - 14f, shelter.Z + 10f);
        PlaceVisualAuditSampleWall((int)MathF.Floor(wall.X), (int)MathF.Floor(wall.Z));
        var wallEye = new Vector3(wall.X + 4.5f, wall.Y + eye + 1.2f, wall.Z + 5f);
        _visualAuditViews.Add(("built_sample_wall", Ground(wall.X + 4.5f, wall.Z + 5f), wallEye, wall + new Vector3(4.5f, 1.4f, 0.5f)));

        Vector3? barn = ResolveTestScenarioSpawn("barn");
        if (barn.HasValue)
        {
            var b = barn.Value;
            var barnEye = b + new Vector3(7f, 4f, 9f);
            _visualAuditViews.Add(("built_barn", b, barnEye, b + new Vector3(-2f, 0.5f, -5f)));
        }

        var plan = _castlePlan;
        if (plan != null)
        {
            var keep = new Vector3(plan.KeepCenterX + 0.5f, plan.KeepGroundY + 4f, plan.KeepCenterZ + 0.5f);
            float d = (plan.KeepHalf * 2f) + 14f;
            var keepEye = Ground(keep.X + d, keep.Z + (d * 0.6f));
            _visualAuditViews.Add(("castle_keep", keepEye, keepEye + new Vector3(0f, eye + 6f, 0f), keep));
        }
        else
        {
            GD.Print("[VisualAudit] No castle plan yet: the castle view is skipped.");
        }

        if (_visualParityHasLake)
        {
            var lake = _visualParityLake;
            var shoreEye = new Vector3(lake.X + 20f, lake.Y + 6f, lake.Z + 20f);
            _visualAuditViews.Add(("shoreline", Ground(shoreEye.X, shoreEye.Z), shoreEye, lake));
        }

        Vector3? cavern = ResolveTestScenarioSpawn("cavern1");
        if (cavern.HasValue)
        {
            var c = cavern.Value;
            _visualAuditViews.Add(("cavern_wall", c, c + new Vector3(0f, eye, 0f), c + new Vector3(6f, eye - 1f, 2f)));
        }
    }

    private static readonly MaterialId[] VisualAuditSampleMaterials =
    {
        MaterialId.SolidSnow, MaterialId.SolidIce, MaterialId.ShatteredSpireStone, MaterialId.RockLimestone, MaterialId.RockMarble,
        MaterialId.RockGranite, MaterialId.WoodOak, MaterialId.WoodPine, MaterialId.MetalBronze
    };

    /// <summary>Set-up: one column of 3 built blocks for each sample material, on the ground from (x0, z0) along +x (air cells only).</summary>
    private void PlaceVisualAuditSampleWall(int x0, int z0)
    {
        int placed = 0;
        for (int i = 0; i < VisualAuditSampleMaterials.Length; i++)
        {
            int x = x0 + i;
            int ground = _stratigraphy.GetSurfaceElevation(x, z0);
            for (int dy = 1; dy <= 3; dy++)
            {
                var cell = _voxelWorld.GetVoxel(x, ground + dy, z0);
                if (!cell.IsAir) continue;
                EnqueueExactVoxelWrite(x, ground + dy, z0, cell, Chimera.Core.Voxels.Voxel.CreateArchitectural(VisualAuditSampleMaterials[i]));
                placed++;
            }
        }
        GD.Print($"[VisualAudit] Set-up: {placed} built sample blocks ({string.Join(", ", VisualAuditSampleMaterials)}) from ({x0}, {z0}) along +x.");
    }

    /// <summary>The nearest solid Malachor V voxel at sky island height around <paramref name="from"/> (a coarse column scan).</summary>
    private bool FindVisualAuditSkyIsland(Vector3 from, out Vector3 island)
    {
        island = default;
        float best = float.MaxValue;
        int fx = (int)MathF.Floor(from.X), fz = (int)MathF.Floor(from.Z);
        for (int x = fx - VisualAuditIslandScanRadius; x <= fx + VisualAuditIslandScanRadius; x += 4)
            for (int z = fz - VisualAuditIslandScanRadius; z <= fz + VisualAuditIslandScanRadius; z += 4)
                for (int y = VisualAuditIslandMinY; y <= VisualAuditIslandMaxY; y += 2)
                {
                    var v = _voxelWorld.GetVoxel(x, y, z);
                    if (!v.IsSolid || v.Material != MaterialId.ShatteredSpireStone) continue;
                    float d = ((x - from.X) * (x - from.X)) + ((z - from.Z) * (z - from.Z));
                    if (d < best)
                    {
                        best = d;
                        island = new Vector3(x + 0.5f, y, z + 0.5f);
                    }
                    break;
                }
        return best < float.MaxValue;
    }

    private void SaveVisualAuditScreenshot(string fileName)
    {
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[VisualAudit] No viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("61_visual_audit");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[VisualAudit] Screenshot {targetFile}: {result}");
    }
}
