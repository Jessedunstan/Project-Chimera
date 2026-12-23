using System;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// P1-I visual parity proof: three fixed views of the active seed, each derived from the terrain
/// (highest summit and largest lake near the shelter), for comparison with
/// docs/references/alpine_lake_steppe_target.jpg. Run with <c>--capture-visual-parity-proof</c>.
/// </summary>
public partial class MainWorld
{
    private const int VisualParityViewCount = 3;
    private const int VisualParityScanStepMeters = 16;       // sample spacing of the terrain scan (one chunk)
    private const int VisualParityScanRadiusMeters = 480;    // inside the +-500 m procedural spawn range (Law IV)
    private const int VisualParityStableFrames = 240;        // frames with a constant chunk count before a shot
    private const int VisualParitySettleFrames = 150;        // frames for mesh upload and cloud accumulation
    private const ulong VisualParityMaxStreamWaitMs = 120_000; // under heavy load other systems set _needsRemesh again and again

    private bool _autoCaptureVisualParityProof;
    private string _visualParityProofFolder = "46_visual_parity_p1i"; // pass 2 (--capture-visual-parity-pass2-proof) writes to 49_visual_parity_pass2
    private CanvasLayer? _hudCanvas;
    private int _visualParityView = -1;
    private int _visualParityStableFrames;
    private int _visualParitySettleFrames;
    private int _visualParityLastLoadedChunks = -1;
    private ulong _visualParityStartMs;
    private ulong _visualParityViewStartMs;
    private bool _visualParityWaitBounded;
    private Vector3 _visualParitySummit;
    private Vector3 _visualParityLake;
    private bool _visualParityHasLake;
    private Vector3 _visualParityMeadow;

    private void ProcessMainWorldVisualParityProofCapture()
    {
        if (_cameraController == null || _visualParityView >= VisualParityViewCount) return;
        if (_visualParityStartMs == 0) _visualParityStartMs = Time.GetTicksMsec();
        if (Time.GetTicksMsec() - _visualParityStartMs > 20UL * 60_000UL)
        {
            GD.PrintErr($"[MainWorld] Visual parity proof capture timed out at view {_visualParityView}.");
            _visualParityView = VisualParityViewCount;
            SafeQuitAutomatedCapture("[MainWorld] Automated visual parity proof capture stopped (timeout). Quitting.");
            return;
        }

        if (_visualParityView < 0)
        {
            ScanVisualParityLandmarks();
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_cameraController.Mode != Chimera.Presentation.Godot.Camera.CameraMode.HeroFirstPerson) _cameraController.Mode = Chimera.Presentation.Godot.Camera.CameraMode.HeroFirstPerson;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            _visualParityView = 0;
            AimVisualParityView(_visualParityView);
            return;
        }

        // A camera move starts chunk streaming. Wait until the streaming queue, GPU mesh uploads, deferred dirty chunks,
        // and loaded chunk count settle (background colony builders may pulse _needsRemesh continuously).
        // The wait is bounded: after VisualParityMaxStreamWaitMs the capture continues and says why.
        if (_visualParityViewStartMs == 0) _visualParityViewStartMs = Time.GetTicksMsec();
        int pendingUploads = _voxelPresentation?.PendingMeshUploadCount ?? 0;
        bool streaming = _pendingChunkLoadCount > 0 || pendingUploads > 0 || _loadedChunkCount != _visualParityLastLoadedChunks;
        if (streaming && !_visualParityWaitBounded && Time.GetTicksMsec() - _visualParityViewStartMs > VisualParityMaxStreamWaitMs)
        {
            _visualParityWaitBounded = true;
            GD.Print($"[MainWorld] Visual parity view {_visualParityView + 1}: terrain not stable after {VisualParityMaxStreamWaitMs / 1000UL} s (pending loads {_pendingChunkLoadCount}, remesh {_needsRemesh}, {_loadedChunkCount} chunks); capture continues.");
        }
        if (streaming && !_visualParityWaitBounded)
        {
            _visualParityLastLoadedChunks = _loadedChunkCount;
            _visualParityStableFrames = 0;
            _visualParitySettleFrames = 0;
            return;
        }
        if (++_visualParityStableFrames < VisualParityStableFrames) return;
        if (++_visualParitySettleFrames < VisualParitySettleFrames) return;

        GD.Print($"[MainWorld] Visual parity view {_visualParityView + 1} ready after {(Time.GetTicksMsec() - _visualParityStartMs) / 1000UL} s: {_loadedChunkCount} chunks loaded.");
        SaveVisualParityProofScreenshot(_visualParityView switch
        {
            0 => "view_1_lake_and_summit.png",
            1 => "view_2_summit_slopes.png",
            _ => "view_3_steppe_foreground.png"
        });

        _visualParityView++;
        if (_visualParityView >= VisualParityViewCount)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated visual parity proof capture complete. Quitting.");
            return;
        }

        _visualParityStableFrames = 0;
        _visualParitySettleFrames = 0;
        _visualParityLastLoadedChunks = -1;
        _visualParityViewStartMs = 0;
        _visualParityWaitBounded = false;
        AimVisualParityView(_visualParityView);
    }

    /// <summary>Finds the highest summit and the largest body of water inside the loaded radius around the shelter.</summary>
    private void ScanVisualParityLandmarks()
    {
        int radius = VisualParityScanRadiusMeters;
        int cx = (int)MathF.Round(_shelterCenterPos.X);
        int cz = (int)MathF.Round(_shelterCenterPos.Z);
        float sea = _config.WaterSeaLevelY;

        float bestHeight = float.MinValue;
        int bestWater = 0;
        float bestMeadowSlope = float.MaxValue;
        _visualParityMeadow = _shelterCenterPos;
        int meadowRadius = _config.RenderDistanceChunks * Chimera.Core.Voxels.VoxelChunk.SizeX;
        for (int dz = -radius; dz <= radius; dz += VisualParityScanStepMeters)
        {
            for (int dx = -radius; dx <= radius; dx += VisualParityScanStepMeters)
            {
                float h = _stratigraphy.GetContinuousSurfaceElevation(cx + dx, cz + dz);
                if (h > bestHeight)
                {
                    bestHeight = h;
                    _visualParitySummit = new Vector3(cx + dx, h, cz + dz);
                }

                // Meadow: the flattest dry ground inside the loaded radius (not submerged under a tarn/spillway lake).
                if (h > sea + Chimera.Presentation.Godot.Camera.CameraController.PlayerEyeHeight && Math.Abs(dx) <= meadowRadius && Math.Abs(dz) <= meadowRadius
                    && Chimera.Core.Voxels.SpawnPointResolver.IsDryStandableColumn(_stratigraphy, cx + dx, cz + dz, out _))
                {
                    float slope = _stratigraphy.GetSurfaceSlope(cx + dx, cz + dz);
                    if (slope < bestMeadowSlope)
                    {
                        bestMeadowSlope = slope;
                        _visualParityMeadow = new Vector3(cx + dx, h, cz + dz);
                    }
                }

                if (h >= sea) continue;

                // Lake size score: count of water samples in the 5 x 5 neighbourhood.
                int water = 0;
                for (int nz = -2; nz <= 2; nz++)
                {
                    for (int nx = -2; nx <= 2; nx++)
                    {
                        float nh = _stratigraphy.GetContinuousSurfaceElevation(cx + dx + (nx * VisualParityScanStepMeters), cz + dz + (nz * VisualParityScanStepMeters));
                        if (nh < sea) water++;
                    }
                }
                if (water > bestWater)
                {
                    bestWater = water;
                    _visualParityLake = new Vector3(cx + dx, sea, cz + dz);
                    _visualParityHasLake = true;
                }
            }
        }

        GD.Print($"[MainWorld] Visual parity landmarks: summit {_visualParitySummit}, lake {(_visualParityHasLake ? _visualParityLake.ToString() : "none")} meadow {_visualParityMeadow} (scan radius {radius} m).");
    }

    /// <summary>
    /// Proof runs only: <c>--visual-parity-spawn=x,y,z</c> replaces the saved session spawn. All game runs on this machine
    /// share one session file, so without it the shelter (the anchor of the three views) moves between runs.
    /// The argument counts only with a visual parity proof flag (the startup reads it before the proof flags are
    /// parsed), and only when the point passes the stand rule of a saved session (<see cref="IsStandableSpawn"/>).
    /// </summary>
    private bool TryGetVisualParitySpawnOverride(out Vector3 spawn)
    {
        spawn = default;
        string[] args = OS.GetCmdlineUserArgs();
        bool proofRun = Array.Exists(args, a => a == "--capture-visual-parity-proof" || a == "--capture-visual-parity-pass2-proof" || a == "--capture-visual-parity-pass3-proof");
        foreach (string arg in args)
        {
            if (!arg.StartsWith("--visual-parity-spawn=", StringComparison.Ordinal)) continue;
            if (!proofRun)
            {
                GD.PrintErr($"[MainWorld] Ignored '{arg}': it works only with --capture-visual-parity-proof, --capture-visual-parity-pass2-proof, or --capture-visual-parity-pass3-proof.");
                return false;
            }
            string[] parts = arg["--visual-parity-spawn=".Length..].Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (parts.Length == 3 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, inv, out float x)
                && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, inv, out float y)
                && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, inv, out float z))
            {
                if (!IsStandableSpawn(x, y, z))
                {
                    GD.PrintErr($"[MainWorld] Ignored '{arg}': the point is not within 24 m of the ground surface. Give a point on the surface.");
                    return false;
                }
                spawn = new Vector3(x, y, z);
                GD.Print($"[MainWorld] Visual parity spawn override: {spawn} (saved session ignored).");
                return true;
            }
            GD.PrintErr($"[MainWorld] Ignored '{arg}': write --visual-parity-spawn=x,y,z with three numbers.");
        }
        return false;
    }

    private float VisualParityGroundY(float x, float z) => MathF.Max(_stratigraphy.GetContinuousSurfaceElevation(x, z), _config.WaterSeaLevelY);

    private void AimVisualParityView(int view)
    {
        Vector3 summit = _visualParitySummit;
        Vector3 anchor = _visualParityHasLake ? _visualParityLake : _shelterCenterPos;
        var toSummit = new Vector3(summit.X - anchor.X, 0f, summit.Z - anchor.Z);
        float span = MathF.Max(toSummit.Length(), 1f);
        Vector3 dir = toSummit / span;
        float eyeHeight = Chimera.Presentation.Godot.Camera.CameraController.PlayerEyeHeight;

        Vector3 heroPos;
        Vector3 eye;
        Vector3 target;
        switch (view)
        {
            case 0:
            {
                // From a high, dry shore opposite the summit (at least 3 m above sea level so the Hero never slips in).
                Vector3 p = anchor;
                float sea = _config.WaterSeaLevelY;
                bool foundShore = false;
                for (int i = 0; i < (int)MathF.Max(span, 512f); i += VisualParityScanStepMeters / 2)
                {
                    p -= dir * (VisualParityScanStepMeters / 2f);
                    if (Chimera.Core.Voxels.SpawnPointResolver.IsDryStandableColumn(_stratigraphy, (int)MathF.Floor(p.X), (int)MathF.Floor(p.Z), out int sy)
                        && sy >= (int)sea + 3)
                    {
                        foundShore = true;
                        break;
                    }
                }
                if (!foundShore)
                {
                    // Search outward for a dry standable column well above sea level near the lake anchor.
                    for (int r = 16; r <= 512 && !foundShore; r += 16)
                    {
                        for (int a = 0; a < 16 && !foundShore; a++)
                        {
                            float ang = a * (MathF.Tau / 16f);
                            int cx = (int)MathF.Round(anchor.X + MathF.Cos(ang) * r);
                            int cz = (int)MathF.Round(anchor.Z + MathF.Sin(ang) * r);
                            if (Chimera.Core.Voxels.SpawnPointResolver.IsDryStandableColumn(_stratigraphy, cx, cz, out int sy)
                                && sy >= (int)sea + 3)
                            {
                                p = new Vector3(cx + 0.5f, sy + 1.0f, cz + 0.5f);
                                foundShore = true;
                            }
                        }
                    }
                }
                if (!foundShore)
                {
                    var dry = Chimera.Core.Voxels.SpawnPointResolver.FindNearestDryStandable(_stratigraphy, (int)MathF.Round(anchor.X), (int)MathF.Round(anchor.Z), 512);
                    p = new Vector3(dry.X, dry.Y, dry.Z);
                }
                float groundY = VisualParityGroundY(p.X, p.Z);
                heroPos = new Vector3(p.X, groundY + 1.05f, p.Z);
                eye = new Vector3(p.X, groundY + (eyeHeight * 5.0f), p.Z);
                target = new Vector3(anchor.X + (toSummit.X * 0.55f), Mathf.Lerp(sea, summit.Y, 0.42f), anchor.Z + (toSummit.Z * 0.55f));
                break;
            }
            case 1:
            {
                // Half-way up the approach: the craggy summit slopes and cloud deck fill the frame.
                var pRaw = new Vector3(anchor.X + (toSummit.X * 0.42f), 0f, anchor.Z + (toSummit.Z * 0.42f));
                var dry = Chimera.Core.Voxels.SpawnPointResolver.FindNearestDryStandable(_stratigraphy, (int)MathF.Round(pRaw.X), (int)MathF.Round(pRaw.Z), 256);
                float groundY = VisualParityGroundY(dry.X, dry.Z);
                heroPos = new Vector3(dry.X, groundY + 1.05f, dry.Z);
                eye = new Vector3(dry.X, groundY + (eyeHeight * 14f), dry.Z);
                target = new Vector3(summit.X, Mathf.Lerp(eye.Y, summit.Y, 0.50f), summit.Z);
                break;
            }
            default:
            {
                // Eye level on the flattest dry meadow: foreground steppe grass in front, mountains behind.
                Vector3 p = _visualParityMeadow;
                if (!Chimera.Core.Voxels.SpawnPointResolver.IsDryStandableColumn(_stratigraphy, (int)MathF.Floor(p.X), (int)MathF.Floor(p.Z), out _))
                {
                    var dry = Chimera.Core.Voxels.SpawnPointResolver.FindNearestDryStandable(_stratigraphy, (int)MathF.Round(_shelterCenterPos.X), (int)MathF.Round(_shelterCenterPos.Z), 256);
                    p = new Vector3(dry.X, dry.Y, dry.Z);
                }
                float groundY = VisualParityGroundY(p.X, p.Z);
                heroPos = new Vector3(p.X, groundY + 1.05f, p.Z);
                eye = new Vector3(p.X, groundY + eyeHeight + 0.35f, p.Z);
                target = new Vector3(summit.X, Mathf.Lerp(eye.Y, summit.Y, 0.12f), summit.Z);
                break;
            }
        }

        // Hero view (the fog and the streaming centre of the player), then lock the camera at the eye point.
        TeleportHero(heroPos);
        _cameraController.SetExplicitCameraView(eye, target);
        GD.Print($"[MainWorld] Visual parity view {view + 1}: eye {eye} -> target {target} | cloud coverage {_cloudRenderer?.Coverage:F2} | sun energy {_sunLight?.LightEnergy:F2}.");
    }

    private void SaveVisualParityProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory(_visualParityProofFolder);
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            if (img.SavePng(targetFile) == Error.Ok)
            {
                GD.Print($"[MainWorld] Saved visual parity proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Visual parity proof capture error: {ex.Message}");
        }
    }
}
