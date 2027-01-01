using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;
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

    // =========================================================================
    // REQ-VIS-04 & REQ-VIS-05: Reflection Orbs, Amethyst Geodes, Heat-Wave & Pooled Self-Light
    // =========================================================================
    private const int MaxLocalReflectionOrbs = 10, MaxHeatWavePlumes = 10, MaxParityOmniLights = 14, MaxAmethystGeodes = 12;
    private const float VisualParityProbeMoveHysteresisSq = 2304.0f; // 48.0m displacement squared
    private const float VisualParityProbeFastMoveSpeedSq = 16.0f;     // |vel| > 4.0 m/s blocks probe bakes
    private const float VisualParityProbeBakeCooldownSeconds = 4.0f;  // >= 4.0s cooldown between bakes
    private const uint VisualParityProbeSkyTerrainCullMask = 1u;      // Layer 1 only (sky/terrain/far-LOD), excluding Layer 2+ grass/leaf/entity layers
    private const uint VisualParityDetailLayerMask = 1u << 1;       // Layer 2: local FX excluded from ReflectionProbes
    private static readonly StringName ParitySimTimeName = new("u_sim_time"), ParitySliceYName = new("u_slice_y"), ParityCrystalBaseName = new("u_crystal_base_color");
    private struct ParityAnchor { public Vector3 Pos; public Color Tint; public float Scale, Energy, DistSq; }

    private Node3D? _visualParityRoot;
    private Shader? _amethystCrystalShader, _heatWaveShader;
    private ShaderMaterial? _amethystCrystalMat, _heatWaveMat;
    private StandardMaterial3D? _geodeStoneMat;
    private ArrayMesh? _heatWavePlumeMesh, _amethystGeodeMesh;
    private ReflectionProbe? _heroReflectionOrb;
    private Vector3 _lastHeroProbeRefreshPos = new(float.NaN, 0f, 0f);
    private float _lastHeroProbeBakeTimeSec = float.NegativeInfinity;
    private readonly Vector3[] _localOrbLastBakePos = new Vector3[MaxLocalReflectionOrbs];
    private readonly float[] _localOrbLastBakeTimeSec = new float[MaxLocalReflectionOrbs];
    private float _visualParitySimTime;
    private int _visualParityAuditTick, _reflectCount, _heatCount, _glowCount, _crystalCount, _existingLightCount;

    private readonly ReflectionProbe[] _localReflectionOrbs = new ReflectionProbe[MaxLocalReflectionOrbs];
    private readonly MeshInstance3D[] _heatWavePlumes = new MeshInstance3D[MaxHeatWavePlumes];
    private readonly OmniLight3D[] _parityOmniLights = new OmniLight3D[MaxParityOmniLights];
    private readonly MeshInstance3D[] _amethystGeodes = new MeshInstance3D[MaxAmethystGeodes];
    private readonly ParityAnchor[] _reflectTargets = new ParityAnchor[32], _heatTargets = new ParityAnchor[24], _glowTargets = new ParityAnchor[48], _crystalTargets = new ParityAnchor[24];
    private readonly Vector3[] _existingLightPositions = new Vector3[64];
    private readonly Stack<Node> _auditStack = new(512);
    private readonly HashSet<ulong> _upgradedCrystalIds = new();

    [Flags]
    private enum ParityNodeFlags : byte
    {
        None = 0,
        SkipSubtree = 1 << 0,
        Reflective = 1 << 1,
        Crystal = 1 << 2,
        Hot = 1 << 3,
        Glow = 1 << 4,
        OmniLight = 1 << 5
    }

    private struct CachedParityNode
    {
        public ParityNodeFlags Flags;
        public Color GlowTint;
        public float GlowEnergy;
    }

    private readonly Dictionary<ulong, CachedParityNode> _parityNodeCache = new(1024);

    /// <summary>Updates reflection orbs, heat-wave convection refraction, amethyst geodes, and glowing self-lights.</summary>
    public void UpdateVisualParity(double delta)
    {
        if (IsRadialHollowEarthActive || !IsInsideTree()) return;
        EnsureVisualParityPool();
        _visualParitySimTime += Math.Clamp((float)delta, 0.0f, 0.05f);
        _heatWaveMat?.SetShaderParameter(ParitySimTimeName, _visualParitySimTime);
        _amethystCrystalMat?.SetShaderParameter(ParitySimTimeName, _visualParitySimTime);
        _amethystCrystalMat?.SetShaderParameter(ParitySliceYName, _currentSliceY);
        if (_visualParityAuditTick++ % 180 == 0) AuditAndAttachVisualParity();

        Vector3 heroPos = _cameraController != null ? _cameraController.HeroPosition : new Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
        Vector3 heroVel = _cameraController != null ? _cameraController.HeroVelocity : new Vector3(_heroKinematicBody.Velocity.X, _heroKinematicBody.Velocity.Y, _heroKinematicBody.Velocity.Z);
        bool isMovingFast = heroVel.LengthSquared() > VisualParityProbeFastMoveSpeedSq;
        if (_heroReflectionOrb != null)
        {
            Vector3 orbPos = heroPos + new Vector3(0f, 1.45f, 0f);
            _heroReflectionOrb.GlobalPosition = orbPos;
            float rSum = 0f, gSum = 0f, bSum = 0f, wSum = 0.001f;
            for (int i = 0; i < MaxLocalReflectionOrbs; i++)
            {
                var local = _localReflectionOrbs[i];
                if (local == null || !local.Visible) continue;
                float w = 1.0f / (4.0f + orbPos.DistanceSquaredTo(local.GlobalPosition));
                rSum += local.AmbientColor.R * w; gSum += local.AmbientColor.G * w; bSum += local.AmbientColor.B * w; wSum += w;
            }
            _heroReflectionOrb.AmbientColor = new Color(rSum / wSum, gSum / wSum, bSum / wSum);
            _heroReflectionOrb.Intensity = Math.Clamp(0.95f + Math.Min(_reflectCount, 6) * 0.06f, 0.95f, 1.35f);
            TryScheduleVisualParityProbeBake(_heroReflectionOrb, ref _lastHeroProbeRefreshPos, ref _lastHeroProbeBakeTimeSec, orbPos, _visualParitySimTime, isMovingFast);
        }
        for (int i = 0; i < MaxParityOmniLights; i++)
            if (_parityOmniLights[i] is { Visible: true } l) l.LightEnergy = Math.Clamp(0.95f + 0.25f * MathF.Sin(_visualParitySimTime * 2.8f + i * 1.13f), 0.55f, 2.2f);
    }

    /// <summary>Retroactively scans scene nodes &amp; nearby voxels to attach amethyst shaders/geodes, reflection orbs, heat-wave refraction, and pooled OmniLight3D.</summary>
    public void AuditAndAttachVisualParity()
    {
        if (IsRadialHollowEarthActive || !IsInsideTree()) return;
        EnsureVisualParityPool();
        Vector3 heroPos = _cameraController != null ? _cameraController.HeroPosition : new Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
        _reflectCount = 0; _heatCount = 0; _glowCount = 0; _crystalCount = 0; _existingLightCount = 0;
        if (_parityNodeCache.Count > 8192) _parityNodeCache.Clear();
        _auditStack.Clear(); _auditStack.Push(this);
        while (_auditStack.Count > 0)
        {
            Node node = _auditStack.Pop();
            if (node == _visualParityRoot || node == _voxelPresentation || node == _overworldGrassRoot || node == _microVoxelForestPresenter || node == _horizonSkirtRenderer || node == _cloudRenderer || node is CanvasLayer || node is MultiMeshInstance3D) continue;

            ulong nodeId = node.GetInstanceId();
            if (!_parityNodeCache.TryGetValue(nodeId, out CachedParityNode cached))
            {
                cached = BuildCachedParityNode(node);
                _parityNodeCache[nodeId] = cached;
            }
            if ((cached.Flags & ParityNodeFlags.SkipSubtree) != 0) continue;

            if ((cached.Flags & ParityNodeFlags.OmniLight) != 0 && node is OmniLight3D el && el.Visible && _existingLightCount < _existingLightPositions.Length)
            {
                _existingLightPositions[_existingLightCount++] = el.GlobalPosition;
            }
            else if ((cached.Flags & (ParityNodeFlags.Reflective | ParityNodeFlags.Crystal | ParityNodeFlags.Hot | ParityNodeFlags.Glow)) != 0 && node is Node3D n3d && n3d.IsVisibleInTree())
            {
                Vector3 pos = n3d.GlobalPosition;
                if (pos.DistanceSquaredTo(heroPos) <= 120.0f * 120.0f)
                {
                    if ((cached.Flags & ParityNodeFlags.Reflective) != 0) AddAnchor(_reflectTargets, ref _reflectCount, pos + Vector3.Up * 0.6f, cached.GlowTint, 1f, 1f, heroPos);
                    if ((cached.Flags & ParityNodeFlags.Crystal) != 0) AddAnchor(_crystalTargets, ref _crystalCount, pos, cached.GlowTint, 1f, 1.1f, heroPos);
                    if ((cached.Flags & ParityNodeFlags.Hot) != 0) AddAnchor(_heatTargets, ref _heatCount, pos + Vector3.Up * 0.4f, new Color(1f, 0.56f, 0.18f), 1.35f, 1.15f, heroPos);
                    if ((cached.Flags & ParityNodeFlags.Glow) != 0) AddAnchor(_glowTargets, ref _glowCount, pos + Vector3.Up * 0.7f, cached.GlowTint, 1f, cached.GlowEnergy, heroPos);
                }
            }

            int cc = node.GetChildCount();
            for (int i = 0; i < cc; i++) _auditStack.Push(node.GetChild(i));
        }
        if (_voxelWorld != null)
        {
            int hx = (int)MathF.Floor(heroPos.X), hy = (int)MathF.Floor(heroPos.Y), hz = (int)MathF.Floor(heroPos.Z);
            for (int dx = -6; dx <= 6; dx += 2) for (int dz = -6; dz <= 6; dz += 2) for (int dy = -3; dy <= 4; dy++)
            {
                var v = _voxelWorld.GetVoxel(hx + dx, hy + dy, hz + dz);
                if (!v.IsSolid && !v.IsFluid) continue;
                Vector3 vp = new(hx + dx + 0.5f, hy + dy + 0.5f, hz + dz + 0.5f);
                if (v.Material == MaterialId.LiquidMagma)
                { AddAnchor(_heatTargets, ref _heatCount, vp, new Color(1f, 0.46f, 0.12f), 1.5f, 1.3f, heroPos); AddAnchor(_glowTargets, ref _glowCount, vp + Vector3.Up * 0.6f, new Color(1f, 0.40f, 0.08f), 1f, 1.8f, heroPos); }
                else if (v.Material is MaterialId.GemAmethyst or MaterialId.GemCrystal)
                {
                    Color ct = v.Material == MaterialId.GemAmethyst ? new Color(0.68f, 0.28f, 0.96f) : new Color(0.55f, 0.88f, 1f);
                    AddAnchor(_reflectTargets, ref _reflectCount, vp, ct, 1f, 1f, heroPos); AddAnchor(_crystalTargets, ref _crystalCount, vp, ct, 0.85f, 1f, heroPos); AddAnchor(_glowTargets, ref _glowCount, vp + Vector3.Up * 0.4f, ct, 1f, 1.15f, heroPos);
                }
            }
        }
        if (_sunLight != null && _sunLight.Visible && _currentSurfaceSkyVisibility01 > 0.25f && _sunLight.GlobalTransform.Basis.Z is { Y: > 0.04f } sunDir)
            AddAnchor(_heatTargets, ref _heatCount, heroPos + sunDir * 42.0f, new Color(1f, 0.72f, 0.28f), 3.6f, 1.35f, heroPos);

        Vector3 heroVel = _cameraController != null ? _cameraController.HeroVelocity : new Vector3(_heroKinematicBody.Velocity.X, _heroKinematicBody.Velocity.Y, _heroKinematicBody.Velocity.Z);
        bool isMovingFast = heroVel.LengthSquared() > VisualParityProbeFastMoveSpeedSq;
        bool bakedLocalProbeThisAudit = false;
        SortClosest(_reflectTargets, _reflectCount);
        for (int i = 0; i < MaxLocalReflectionOrbs; i++)
        {
            var orb = _localReflectionOrbs[i]; orb.Visible = i < _reflectCount;
            if (orb.Visible)
            {
                if (orb.GlobalPosition.DistanceSquaredTo(_reflectTargets[i].Pos) > 2.25f)
                {
                    orb.GlobalPosition = _reflectTargets[i].Pos;
                    orb.AmbientColor = _reflectTargets[i].Tint;
                }
                if (!bakedLocalProbeThisAudit &&
                    TryScheduleVisualParityProbeBake(orb, ref _localOrbLastBakePos[i], ref _localOrbLastBakeTimeSec[i], _reflectTargets[i].Pos, _visualParitySimTime, isMovingFast))
                {
                    bakedLocalProbeThisAudit = true;
                }
            }
        }
        SortClosest(_heatTargets, _heatCount);
        for (int i = 0; i < MaxHeatWavePlumes; i++)
        {
            var p = _heatWavePlumes[i]; p.Visible = i < _heatCount;
            if (p.Visible) { p.GlobalPosition = _heatTargets[i].Pos; float s = _heatTargets[i].Scale; p.Scale = new Vector3(s, s * 1.35f, s); }
        }
        SortClosest(_crystalTargets, _crystalCount);
        for (int i = 0; i < MaxAmethystGeodes; i++)
        {
            var g = _amethystGeodes[i]; g.Visible = i < _crystalCount;
            if (g.Visible) { g.GlobalPosition = _crystalTargets[i].Pos - new Vector3(0f, 0.22f, 0f); float s = _crystalTargets[i].Scale; g.Scale = new Vector3(s, s, s); }
        }
        SortClosest(_glowTargets, _glowCount);
        int lightIdx = 0;
        for (int i = 0; i < _glowCount && lightIdx < MaxParityOmniLights; i++)
        {
            Vector3 pos = _glowTargets[i].Pos; bool covered = false;
            for (int e = 0; e < _existingLightCount; e++) if (_existingLightPositions[e].DistanceSquaredTo(pos) < 6.25f) { covered = true; break; }
            if (covered) continue;
            var l = _parityOmniLights[lightIdx++]; l.GlobalPosition = pos; l.LightColor = _glowTargets[i].Tint; l.LightEnergy = _glowTargets[i].Energy; l.Visible = true;
        }
        for (int i = lightIdx; i < MaxParityOmniLights; i++) _parityOmniLights[i].Visible = false;
    }

    private CachedParityNode BuildCachedParityNode(Node node)
    {
        if (node is OmniLight3D)
        {
            return new CachedParityNode { Flags = ParityNodeFlags.OmniLight };
        }
        if (node is not Node3D n3d)
        {
            return default;
        }

        string name = node.Name.ToString();
        if (HasTok(name, "RadialHollow"))
        {
            return new CachedParityNode { Flags = ParityNodeFlags.SkipSubtree };
        }

        bool isCrystal = HasTok(name, "Amethyst") || HasTok(name, "Crystal") || HasTok(name, "Quartz") || HasTok(name, "Geode") || HasTok(name, "Prism");
        bool isReflective = isCrystal || HasTok(name, "Mirror") || HasTok(name, "Obsidian") || HasTok(name, "Silver") || HasTok(name, "Mithril") || HasTok(name, "Portal") || HasTok(name, "Astrolabe");
        bool isHot = HasTok(name, "Magma") || HasTok(name, "Lava") || HasTok(name, "Spire") || HasTok(name, "Geyser") || HasTok(name, "Forge") || HasTok(name, "Kiln") || HasTok(name, "Campfire") || HasTok(name, "Crucible") || HasTok(name, "Wyrmfire") || HasTok(name, "Bellows") || HasTok(name, "DragonEgg");
        bool isGlowNamed = isCrystal || isHot || HasTok(name, "Lantern") || HasTok(name, "Rune") || HasTok(name, "Beacon") || HasTok(name, "Glow") || HasTok(name, "Spore") || HasTok(name, "Ember") || HasTok(name, "Flame") || HasTok(name, "Sun") || HasTok(name, "Aether") || HasTok(name, "Mana") || HasTok(name, "Orb");

        Color glowTint = isHot ? new Color(1f, 0.45f, 0.12f) : new Color(0.72f, 0.36f, 0.98f);
        float glowEnergy = 0f;
        if (n3d is MeshInstance3D mi)
        {
            Material? mat = mi.MaterialOverride ?? (mi.Mesh != null && mi.Mesh.GetSurfaceCount() > 0 ? mi.Mesh.SurfaceGetMaterial(0) : null);
            if (mat is StandardMaterial3D std)
            {
                if (std.EmissionEnabled && std.EmissionEnergyMultiplier > 0.05f) { glowTint = std.Emission; glowEnergy = std.EmissionEnergyMultiplier; }
                if (std.Roughness < 0.32f || std.Metallic > 0.45f) isReflective = true;
                if (isCrystal && (HasTok(name, "Amethyst") || HasTok(name, "Crystal") || HasTok(name, "Quartz") || HasTok(name, "Geode")) && _amethystCrystalShader != null && _upgradedCrystalIds.Add(mi.GetInstanceId()))
                {
                    var cm = (ShaderMaterial)_amethystCrystalMat!.Duplicate();
                    if (std.AlbedoColor.R + std.AlbedoColor.G + std.AlbedoColor.B > 0.15f) cm.SetShaderParameter(ParityCrystalBaseName, std.AlbedoColor);
                    mi.MaterialOverride = cm;
                }
            }
            else if (mat is ShaderMaterial && isGlowNamed) glowEnergy = 1.2f;
        }

        ParityNodeFlags flags = ParityNodeFlags.None;
        if (isReflective) flags |= ParityNodeFlags.Reflective;
        if (isCrystal) flags |= ParityNodeFlags.Crystal;
        if (isHot) flags |= ParityNodeFlags.Hot;
        if (glowEnergy > 0.05f || isGlowNamed) flags |= ParityNodeFlags.Glow;

        return new CachedParityNode
        {
            Flags = flags,
            GlowTint = glowTint,
            GlowEnergy = Math.Clamp(glowEnergy > 0f ? glowEnergy : 1f, 0.6f, 2.8f)
        };
    }

    private void EnsureVisualParityPool()
    {
        if (_visualParityRoot != null && IsInstanceValid(_visualParityRoot)) return;
        _visualParityRoot = new Node3D { Name = "VisualParityRoot" }; AddChild(_visualParityRoot);
        _amethystCrystalShader = ResourceLoader.Load<Shader>("res://Shaders/amethyst_crystal.gdshader");
        _heatWaveShader = ResourceLoader.Load<Shader>("res://Shaders/heat_wave_distortion.gdshader");
        _amethystCrystalMat = new ShaderMaterial { Shader = _amethystCrystalShader };
        _heatWaveMat = new ShaderMaterial { Shader = _heatWaveShader };
        _geodeStoneMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.88f, CullMode = BaseMaterial3D.CullModeEnum.Back };
        _heatWavePlumeMesh = BuildCwHeatPlumeMesh();
        _amethystGeodeMesh = BuildCwAmethystGeodeMesh(_geodeStoneMat, _amethystCrystalMat);

        _heroReflectionOrb = new ReflectionProbe { Name = "HeroCarriedReflectionOrb", Size = new Vector3(28f, 20f, 28f), BlendDistance = 6f, BoxProjection = true, AmbientMode = ReflectionProbe.AmbientModeEnum.Environment, EnableShadows = false, CullMask = VisualParityProbeSkyTerrainCullMask, UpdateMode = ReflectionProbe.UpdateModeEnum.Once };
        _visualParityRoot.AddChild(_heroReflectionOrb);
        for (int i = 0; i < MaxLocalReflectionOrbs; i++)
        {
            _localOrbLastBakePos[i] = new Vector3(float.NaN, 0f, 0f);
            _localOrbLastBakeTimeSec[i] = float.NegativeInfinity;
            _localReflectionOrbs[i] = new ReflectionProbe { Name = $"LocalReflectionOrb_{i}", Size = new Vector3(16f, 12f, 16f), BlendDistance = 4f, BoxProjection = true, AmbientMode = ReflectionProbe.AmbientModeEnum.Environment, EnableShadows = false, CullMask = VisualParityProbeSkyTerrainCullMask, UpdateMode = ReflectionProbe.UpdateModeEnum.Once, Visible = false };
            _visualParityRoot.AddChild(_localReflectionOrbs[i]);
        }
        for (int i = 0; i < MaxHeatWavePlumes; i++)
        { _heatWavePlumes[i] = new MeshInstance3D { Name = $"HeatWavePlume_{i}", Mesh = _heatWavePlumeMesh, MaterialOverride = _heatWaveMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = VisualParityDetailLayerMask, Visible = false }; _visualParityRoot.AddChild(_heatWavePlumes[i]); }
        for (int i = 0; i < MaxParityOmniLights; i++)
        { _parityOmniLights[i] = new OmniLight3D { Name = $"ParitySelfLight_{i}", OmniRange = 10.5f, OmniAttenuation = 1.4f, ShadowEnabled = false, Visible = false }; _visualParityRoot.AddChild(_parityOmniLights[i]); }
        for (int i = 0; i < MaxAmethystGeodes; i++)
        { _amethystGeodes[i] = new MeshInstance3D { Name = $"AmethystGeodeVein_{i}", Mesh = _amethystGeodeMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.On, Layers = VisualParityDetailLayerMask, Visible = false }; _visualParityRoot.AddChild(_amethystGeodes[i]); }
    }

    private static bool TryScheduleVisualParityProbeBake(
        ReflectionProbe probe,
        ref Vector3 lastBakePos,
        ref float lastBakeTimeSec,
        Vector3 currentPos,
        float simTimeSec,
        bool isMovingFast)
    {
        if (isMovingFast) return false;
        if (simTimeSec - lastBakeTimeSec < VisualParityProbeBakeCooldownSeconds) return false;
        if (!float.IsNaN(lastBakePos.X) && currentPos.DistanceSquaredTo(lastBakePos) < VisualParityProbeMoveHysteresisSq) return false;

        lastBakePos = currentPos;
        lastBakeTimeSec = simTimeSec;
        probe.UpdateMode = ReflectionProbe.UpdateModeEnum.Once;
        return true;
    }

    private static ArrayMesh BuildCwHeatPlumeMesh()
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        const int sides = 10; const float h = 2.6f, r0 = 0.85f, r1 = 1.35f;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * MathF.Tau / sides, a1 = (i + 1) * MathF.Tau / sides;
            Vector3 p00 = new(MathF.Cos(a0) * r0, 0f, MathF.Sin(a0) * r0), p10 = new(MathF.Cos(a1) * r0, 0f, MathF.Sin(a1) * r0);
            Vector3 p01 = new(MathF.Cos(a0) * r1, h, MathF.Sin(a0) * r1), p11 = new(MathF.Cos(a1) * r1, h, MathF.Sin(a1) * r1);
            EmitCwQuad(st, p00, p10, p11, p01, new Vector2(i / (float)sides, 0f), new Vector2((i + 1) / (float)sides, 1f), new Vector3(MathF.Cos((a0 + a1) * 0.5f), 0.1f, MathF.Sin((a0 + a1) * 0.5f)).Normalized(), Colors.White);
        }
        return st.Commit();
    }

    private static ArrayMesh BuildCwAmethystGeodeMesh(StandardMaterial3D stoneMat, ShaderMaterial crystalMat)
    {
        var mesh = new ArrayMesh(); var stStone = new SurfaceTool(); stStone.Begin(Mesh.PrimitiveType.Triangles);
        Color stoneDark = new(0.14f, 0.13f, 0.18f), stoneRim = new(0.26f, 0.22f, 0.32f);
        for (int i = 0; i < 8; i++)
        {
            float a0 = i * MathF.Tau / 8f, a1 = (i + 1) * MathF.Tau / 8f, r0 = 0.92f + 0.14f * MathF.Sin(i * 2.1f), r1 = 0.92f + 0.14f * MathF.Sin((i + 1) * 2.1f);
            Vector3 b0 = new(MathF.Cos(a0) * r0, -0.20f, MathF.Sin(a0) * r0), b1 = new(MathF.Cos(a1) * r1, -0.20f, MathF.Sin(a1) * r1);
            Vector3 t0 = new(MathF.Cos(a0) * r0 * 0.72f, 0.18f, MathF.Sin(a0) * r0 * 0.72f), t1 = new(MathF.Cos(a1) * r1 * 0.72f, 0.18f, MathF.Sin(a1) * r1 * 0.72f);
            EmitCwQuad(stStone, b0, b1, t1, t0, Vector2.Zero, Vector2.One, new Vector3(MathF.Cos((a0 + a1) * 0.5f), 0.35f, MathF.Sin((a0 + a1) * 0.5f)).Normalized(), stoneDark);
            EmitCwTri(stStone, t0, t1, new Vector3(0f, 0.08f, 0f), Vector3.Up, stoneRim);
        }
        stStone.Commit(mesh); mesh.SurfaceSetMaterial(0, stoneMat);
        var stCrys = new SurfaceTool(); stCrys.Begin(Mesh.PrimitiveType.Triangles);
        Color cMid = new Color(0.45f, 0.18f, 0.72f).Lerp(new Color(0.84f, 0.52f, 1.0f), 0.5f);
        for (int s = 0; s < 6; s++)
        {
            float ang = s * MathF.Tau / 6f; Vector3 root = new(MathF.Cos(ang) * 0.44f, 0.05f, MathF.Sin(ang) * 0.44f), tip = root + new Vector3(MathF.Cos(ang) * 0.22f, 0.46f + 0.14f * (s % 2), MathF.Sin(ang) * 0.22f);
            for (int k = 0; k < 4; k++)
            {
                float ka0 = k * MathF.Tau / 4f, ka1 = (k + 1) * MathF.Tau / 4f;
                EmitCwTri(stCrys, root + new Vector3(MathF.Cos(ka0) * 0.11f, 0f, MathF.Sin(ka0) * 0.11f), root + new Vector3(MathF.Cos(ka1) * 0.11f, 0f, MathF.Sin(ka1) * 0.11f), tip, new Vector3(MathF.Cos((ka0 + ka1) * 0.5f), 0.25f, MathF.Sin((ka0 + ka1) * 0.5f)).Normalized(), cMid);
            }
        }
        stCrys.Commit(mesh); mesh.SurfaceSetMaterial(1, crystalMat);
        return mesh;
    }

    private static void EmitCwQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv0, Vector2 uv1, Vector3 outN, Color col)
    { EmitCwTri(st, a, b, c, outN, col, uv0, new Vector2(uv1.X, uv0.Y), uv1); EmitCwTri(st, a, c, d, outN, col, uv0, uv1, new Vector2(uv0.X, uv1.Y)); }

    private static void EmitCwTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 outN, Color col, Vector2? uva = null, Vector2? uvb = null, Vector2? uvc = null)
    {
        if ((b - a).Cross(c - a).Dot(outN) > 0.0f) { (b, c) = (c, b); (uvb, uvc) = (uvc, uvb); }
        st.SetNormal(outN); st.SetColor(col); st.SetUV(uva ?? Vector2.Zero); st.AddVertex(a); st.SetUV(uvb ?? new Vector2(1f, 0f)); st.AddVertex(b); st.SetUV(uvc ?? Vector2.One); st.AddVertex(c);
    }

    private static bool HasTok(string src, string tok) => src.Contains(tok, StringComparison.OrdinalIgnoreCase);

    private static void AddAnchor(ParityAnchor[] arr, ref int count, Vector3 pos, Color tint, float scale, float energy, Vector3 heroPos)
    {
        float dSq = pos.DistanceSquaredTo(heroPos);
        if (count < arr.Length) { arr[count++] = new ParityAnchor { Pos = pos, Tint = tint, Scale = scale, Energy = energy, DistSq = dSq }; return; }
        int worst = 0; for (int i = 1; i < arr.Length; i++) if (arr[i].DistSq > arr[worst].DistSq) worst = i;
        if (dSq < arr[worst].DistSq) arr[worst] = new ParityAnchor { Pos = pos, Tint = tint, Scale = scale, Energy = energy, DistSq = dSq };
    }

    private static void SortClosest(ParityAnchor[] arr, int count)
    { for (int i = 1; i < count; i++) { var k = arr[i]; int j = i - 1; while (j >= 0 && arr[j].DistSq > k.DistSq) { arr[j + 1] = arr[j]; j--; } arr[j + 1] = k; } }
}
