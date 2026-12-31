using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Godot;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation, SubViewport anomaly capture, and Runic Wayfinder squad renderer for
/// <see cref="GlitchPatrolBotEngine"/> across both <c>TEST SEED 3249654f4f44954</c>
/// Overworld and <c>--radial-hollow-earth</c>.
/// Enforces Law IV (CW-wound procedural ArrayMesh, <c>cull_back</c>), Law VIII (<c>/glitchpatrol</c>),
/// Law XII (pending capture PNG + JSON contract), and Law XIV (Fantasy naming).
/// </summary>
public partial class MainWorld
{
    private const string CanonicalTestSeedString = "3249654f4f44954";
    private const double GlitchPatrolFixedStepSec = 1.0 / 60.0;
    private const int GlitchPatrolMaxCapturesPerSession = 24;
    private const ulong GlitchPatrolCaptureCooldownTicks = 120UL;
    private const float GlitchPatrolAuditRadiusSq = 48.0f * 48.0f;

    private GlitchPatrolBotEngine? _glitchPatrolEngine;
    private bool _glitchPatrolEnabled;
    private bool _glitchPatrolAutoChecked;
    private bool _glitchPatrolActiveInHollowEarth;
    private double _glitchPatrolDeltaAccum;
    private ulong _glitchPatrolTickCounter;
    private int _glitchPatrolAuditCursor;
    private int _glitchPatrolLastAnalyzedAnomalies;
    private ulong _glitchPatrolLastCaptureTick;
    private int _glitchPatrolSessionCaptures;

    // Reusable offscreen SubViewport capture pipeline (zero player camera hijack)
    private SubViewport? _glitchPatrolSubViewport;
    private Camera3D? _glitchPatrolCaptureCamera;
    private bool _glitchPatrolCapturePending;
    private int _glitchPatrolCaptureWaitFrames;
    private GlitchAnomalyEvent _glitchPatrolPendingAnomaly;
    private string _glitchPatrolPendingReason = string.Empty;

    // In-world Fantasy Runic Wayfinder squad visuals (CW ArrayMesh, cull_back)
    private Node3D? _glitchPatrolRoot;
    private ArrayMesh? _wayfinderTorsoMesh;
    private ArrayMesh? _wayfinderLegMesh;
    private ArrayMesh? _wayfinderLanternMesh;
    private StandardMaterial3D? _wayfinderBodyMat;
    private StandardMaterial3D? _wayfinderLanternNormalMat;
    private StandardMaterial3D? _wayfinderLanternAlertMat;
    private readonly Node3D?[] _wayfinderNodes = new Node3D?[GlitchPatrolBotEngine.MaxBots];
    private readonly MeshInstance3D?[] _wayfinderLeftLegs = new MeshInstance3D?[GlitchPatrolBotEngine.MaxBots];
    private readonly MeshInstance3D?[] _wayfinderRightLegs = new MeshInstance3D?[GlitchPatrolBotEngine.MaxBots];
    private readonly MeshInstance3D?[] _wayfinderLanterns = new MeshInstance3D?[GlitchPatrolBotEngine.MaxBots];
    private readonly Label3D?[] _wayfinderLabels = new Label3D?[GlitchPatrolBotEngine.MaxBots];
    private readonly Dictionary<ulong, int> _auditedMeshTriCache = new(256);
    private readonly List<MeshInstance3D> _overworldAuditScratch = new(256);

    /// <summary>
    /// Initializes the adaptive Glitch Patrol squad for either Overworld (<c>TestSeed</c>)
    /// or spherical <c>HollowEarth</c>.
    /// </summary>
    public void InitializeGlitchPatrol(bool isRadialHollowEarth, string seed)
    {
        bool autoFlag = HasGlitchPatrolLaunchFlag();
        string effectiveSeed = !string.IsNullOrWhiteSpace(seed)
            ? seed
            : (!string.IsNullOrWhiteSpace(_config.SeedString) ? _config.SeedString : CanonicalTestSeedString);
        ulong numericSeed = _config.Seed != 0UL ? _config.Seed : WorldConfig.HashSeed(effectiveSeed);

        // Auto-activate on --radial-hollow-earth OR TestSeed when patrol flag / command is active
        bool shouldActivate = isRadialHollowEarth || autoFlag || _glitchPatrolEnabled;
        _glitchPatrolAutoChecked = true;
        if (!shouldActivate)
        {
            return;
        }

        _glitchPatrolEngine ??= new GlitchPatrolBotEngine();
        _glitchPatrolEnabled = true;
        _glitchPatrolActiveInHollowEarth = isRadialHollowEarth;
        _glitchPatrolDeltaAccum = 0.0;
        _glitchPatrolTickCounter = 0UL;
        _glitchPatrolLastAnalyzedAnomalies = 0;
        _auditedMeshTriCache.Clear();

        if (isRadialHollowEarth && _radialHollowLoop != null)
        {
            _glitchPatrolEngine.InitializeSquad(
                GlitchPatrolDimension.HollowEarth, numericSeed, _radialHollowLoop.PlayerBody.Position,
                _radialHollowLoop.World, stratigraphy: null, in _radialHollowConfig, squadCount: GlitchPatrolBotEngine.DefaultSquadSize);
        }
        else
        {
            GVector3 hp = _cameraController?.HeroPosition ?? GVector3.Zero;
            SVector3 anchor = hp.LengthSquared() > 1e-4f
                ? new SVector3(hp.X, hp.Y, hp.Z)
                : new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z);
            _glitchPatrolEngine.InitializeSquad(
                GlitchPatrolDimension.TestSeed, numericSeed, anchor,
                _voxelWorld, _stratigraphy, default, squadCount: GlitchPatrolBotEngine.DefaultSquadSize);
        }

        EnsureGlitchPatrolVisuals();
        EnsureGlitchPatrolCaptureViewport();
        GD.Print($"[GlitchPatrol] Runic Wayfinder squad initialized ({_glitchPatrolEngine.Dimension}, seed={effectiveSeed}, bots={_glitchPatrolEngine.ActiveBotCount}).");
    }

    /// <summary>
    /// Advances the 60 Hz Glitch Patrol simulation, runs throttled mesh-winding / terrain-tear /
    /// fluid-disc overlap audits around active bots, triggers SubViewport captures on anomalies,
    /// and renders the CW-wound Fantasy Wayfinder squad.
    /// </summary>
    public void StepAndRenderGlitchPatrol(ulong tick, double delta)
    {
        if (!_glitchPatrolAutoChecked)
        {
            bool autoHollow = IsRadialHollowEarthActive;
            if (autoHollow || HasGlitchPatrolLaunchFlag())
            {
                InitializeGlitchPatrol(autoHollow, _config.SeedString ?? CanonicalTestSeedString);
            }
            else
            {
                _glitchPatrolAutoChecked = true;
            }
        }

        if (!_glitchPatrolEnabled) return;

        bool hollowActive = IsRadialHollowEarthActive;
        if (_glitchPatrolEngine == null || !_glitchPatrolEngine.IsInitialized || _glitchPatrolActiveInHollowEarth != hollowActive)
        {
            if (hollowActive && !_radialHollowInitialized) return;
            InitializeGlitchPatrol(hollowActive, _config.SeedString ?? CanonicalTestSeedString);
        }

        if (_glitchPatrolEngine == null || !_glitchPatrolEngine.IsInitialized) return;

        VoxelWorld? activeWorld = hollowActive ? _radialHollowLoop?.World : _voxelWorld;
        if (activeWorld == null) return;

        // 1. Fixed 60 Hz Core simulation step (0-byte steady-state GC)
        double clampedDelta = Math.Clamp(delta, 0.0, 0.05);
        _glitchPatrolDeltaAccum += clampedDelta;
        int steps = 0;
        while (_glitchPatrolDeltaAccum >= GlitchPatrolFixedStepSec && steps < 2)
        {
            _glitchPatrolDeltaAccum -= GlitchPatrolFixedStepSec;
            _glitchPatrolTickCounter++;
            ulong simTick = tick != 0UL ? tick + (ulong)steps : _glitchPatrolTickCounter;

            if (hollowActive && _radialHollowLoop != null)
            {
                _glitchPatrolEngine.StepMicroTick(simTick, activeWorld, null, in _radialHollowConfig, in _radialPlanetoidField, _radialHollowLoop.HasFloatingPlanetoids);
            }
            else
            {
                _glitchPatrolEngine.StepMicroTick(simTick, activeWorld, _stratigraphy);
            }
            steps++;
        }

        GlitchPatrolSnapshotFrame snap = _glitchPatrolEngine.LatestSnapshot;
        if (!snap.Initialized) return;

        // 2. Throttled presentation audits (winding backface, terrain tears, fluid disc overlaps)
        RunThrottledPresentationAudits(snap, hollowActive);

        // 3. Process pending or newly emitted anomaly screenshots via SubViewport
        TickGlitchPatrolCapturePipeline(snap);

        // 4. Render Runic Wayfinder squad
        RenderGlitchPatrolSquad(snap);
    }

    /// <summary>
    /// Handles <c>/glitchpatrol</c> Command Chat commands (Law VIII).
    /// </summary>
    public void HandleGlitchPatrolCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return;
        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;
        TryHandleGlitchPatrolCommand(parts[0].ToLowerInvariant(), parts);
    }

    /// <summary>
    /// Command-router compatible handler for <c>/glitchpatrol [status|on|off|audit|capture|clear]</c>.
    /// </summary>
    public bool TryHandleGlitchPatrolCommand(string verb, string[] parts)
    {
        if (verb is not ("/glitchpatrol" or "glitchpatrol" or "/patrol" or "patrol"))
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "on":
            case "start":
            case "enable":
                _glitchPatrolEnabled = true;
                InitializeGlitchPatrol(IsRadialHollowEarthActive, _config.SeedString ?? CanonicalTestSeedString);
                _commandChat?.AddLogMessage("[color=#66bb6a]🛡 Runic Wayfinder Glitch Patrol activated.[/color]");
                return true;

            case "off":
            case "stop":
            case "disable":
                _glitchPatrolEnabled = false;
                if (_glitchPatrolRoot != null && IsInstanceValid(_glitchPatrolRoot))
                {
                    _glitchPatrolRoot.Visible = false;
                }
                _commandChat?.AddLogMessage("[color=#b0bec5]🛡 Runic Wayfinder Glitch Patrol paused.[/color]");
                return true;

            case "audit":
                if (!_glitchPatrolEnabled)
                {
                    _glitchPatrolEnabled = true;
                    InitializeGlitchPatrol(IsRadialHollowEarthActive, _config.SeedString ?? CanonicalTestSeedString);
                }
                int windingFailures = RunLiveMeshWindingAudit();
                if (_glitchPatrolEngine != null && _glitchPatrolEngine.IsInitialized)
                {
                    GlitchPatrolSnapshotFrame snap = _glitchPatrolEngine.LatestSnapshot;
                    RunThrottledPresentationAudits(snap, IsRadialHollowEarthActive, forceFullSweep: true);
                }
                _commandChat?.AddLogMessage($"[color=#4fc3f7]🔍 Wayfinder Audit complete:[/color] windingFailures={windingFailures}, totalAnomalies={_glitchPatrolEngine?.TotalAnomaliesDetected ?? 0}.");
                return true;

            case "capture":
                if (!_glitchPatrolEnabled || _glitchPatrolEngine == null || !_glitchPatrolEngine.IsInitialized)
                {
                    _glitchPatrolEnabled = true;
                    InitializeGlitchPatrol(IsRadialHollowEarthActive, _config.SeedString ?? CanonicalTestSeedString);
                }
                if (_glitchPatrolEngine != null && _glitchPatrolEngine.IsInitialized)
                {
                    GlitchPatrolSnapshotFrame snap = _glitchPatrolEngine.LatestSnapshot;
                    GlitchPatrolBotSnapshotItem b0 = snap.Bots[0];
                    var evt = new GlitchAnomalyEvent
                    {
                        TickIndex = snap.TickIndex,
                        BotIndex = 0,
                        Dimension = snap.Dimension,
                        Kind = b0.LastAnomalyKind != GlitchAnomalyKind.None ? b0.LastAnomalyKind : GlitchAnomalyKind.TerrainTearOrGap,
                        Position = b0.Position,
                        LookDirection = b0.Forward,
                        Severity01 = 0.5f,
                        DetailCode = 0
                    };
                    QueueGlitchPatrolCapture(in evt, "ManualCommandCapture: Wayfinder-1 diagnostic snapshot");
                    _commandChat?.AddLogMessage("[color=#ffd54f]📸 Queued Wayfinder-1 SubViewport capture to TESTS/proofs/glitch_patrol/pending/[/color]");
                }
                return true;

            case "clear":
                _glitchPatrolEngine?.ClearAnomalies();
                _glitchPatrolLastAnalyzedAnomalies = 0;
                _glitchPatrolSessionCaptures = 0;
                _commandChat?.AddLogMessage("[color=#90caf9]↺ Glitch Patrol anomaly ring cleared.[/color]");
                return true;

            default:
                if (_glitchPatrolEngine != null && _glitchPatrolEngine.IsInitialized)
                {
                    GlitchPatrolSnapshotFrame s = _glitchPatrolEngine.LatestSnapshot;
                    _commandChat?.AddLogMessage(
                        $"[color=#4dd0e1]🛡 Wayfinder Glitch Patrol:[/color] active={_glitchPatrolEnabled}, dim={s.Dimension}, " +
                        $"bots={s.ActiveBotCount}, maxGen={s.MaxGeneration}, avgFit={s.AverageFitness:F2}, " +
                        $"anomalies={s.TotalAnomaliesDetected}, captures={_glitchPatrolSessionCaptures}.");
                }
                else
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🛡 Wayfinder Glitch Patrol is idle. Use '/glitchpatrol on' to deploy.[/color]");
                }
                return true;
        }
    }

    private int _glitchPatrolAuditFrameCounter;

    private void RunThrottledPresentationAudits(GlitchPatrolSnapshotFrame snap, bool hollowActive, bool forceFullSweep = false)
    {
        if (_glitchPatrolEngine == null || snap.ActiveBotCount == 0) return;
        if (!forceFullSweep && (++_glitchPatrolAuditFrameCounter % 30) != 0) return;

        if (hollowActive)
        {
            int checks = 0;
            int maxChecks = forceFullSweep ? 24 : 2;
            foreach (var kvp in _radialChunkRids)
            {
                if (checks >= maxChecks) break;
                MeshInstance3D mi = kvp.Value.Instance;
                Rid meshRid = kvp.Value.MeshRid;
                if (!IsInstanceValid(mi) || !mi.Visible || !meshRid.IsValid) continue;

                ulong cacheKey = ((ulong)(uint)kvp.Key.X << 42) ^ ((ulong)(uint)kvp.Key.Y << 21) ^ (uint)kvp.Key.Z;
                if (!forceFullSweep && _auditedMeshTriCache.ContainsKey(cacheKey)) continue;

                GVector3 mp = mi.GlobalPosition;
                if (!FindNearestBotWithinRadius(snap, new SVector3(mp.X + 8.0f, mp.Y + 8.0f, mp.Z + 8.0f), GlitchPatrolAuditRadiusSq, out int nearBot)) continue;

                if (RenderingServer.MeshGetSurfaceCount(meshRid) <= 0) continue;
                checks++;
                global::Godot.Collections.Array arrays = RenderingServer.MeshSurfaceGetArrays(meshRid, 0);
                if (AuditSurfaceArraysForBot(mi, arrays, cacheKey, snap, nearBot, forceFullSweep))
                {
                    CheckHollowChunkSeamGaps(kvp.Key, nearBot, snap.Bots[nearBot].Position);
                }
            }
            CheckHollowFluidDiscOverlaps(snap);
            return;
        }

        if (_voxelPresentation == null || !IsInstanceValid(_voxelPresentation)) return;
        _overworldAuditScratch.Clear();
        for (int c = 0; c < _voxelPresentation.GetChildCount(); c++)
        {
            if (_voxelPresentation.GetChild(c) is MeshInstance3D mi && IsInstanceValid(mi) && mi.Visible && mi.Mesh is ArrayMesh)
            {
                _overworldAuditScratch.Add(mi);
            }
        }

        int total = _overworldAuditScratch.Count;
        if (total > 0)
        {
            int limit = forceFullSweep ? Math.Min(total, 24) : Math.Min(total, 2);
            for (int step = 0; step < limit; step++)
            {
                MeshInstance3D mi = _overworldAuditScratch[(_glitchPatrolAuditCursor + step) % total];
                GVector3 mp = mi.GlobalPosition;
                if (!FindNearestBotWithinRadius(snap, new SVector3(mp.X + 8.0f, mp.Y + 8.0f, mp.Z + 8.0f), GlitchPatrolAuditRadiusSq, out int nearBot)) continue;
                if (mi.Mesh is not ArrayMesh am) continue;

                ulong baseKey = mi.GetInstanceId();
                for (int s = 0; s < am.GetSurfaceCount(); s++)
                {
                    if (am.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) continue;
                    if (IsDoubleSidedMaterial(mi.MaterialOverride ?? mi.GetActiveMaterial(s))) continue;
                    AuditSurfaceArraysForBot(mi, am.SurfaceGetArrays(s), baseKey ^ ((ulong)s << 56), snap, nearBot, forceFullSweep);
                }
            }
            _glitchPatrolAuditCursor = (_glitchPatrolAuditCursor + limit) % total;
        }
        CheckOverworldFluidDiscOverlaps(snap);
    }

    private bool AuditSurfaceArraysForBot(
        MeshInstance3D mi,
        global::Godot.Collections.Array arrays,
        ulong cacheKey,
        GlitchPatrolSnapshotFrame snap,
        int nearBot,
        bool forceFullSweep)
    {
        if (arrays.Count <= (int)Mesh.ArrayType.Normal) return false;
        var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        if (verts == null || verts.Length == 0) return false;
        if (!forceFullSweep && _auditedMeshTriCache.TryGetValue(cacheKey, out int prevLen) && prevLen == verts.Length) return false;

        _auditedMeshTriCache[cacheKey] = verts.Length;
        if (HasInvertedWindingSurface(arrays, out int inverted, out int validTris, out GVector3 badPos))
        {
            GVector3 worldBad = mi.GlobalTransform * badPos;
            SVector3 anomPos = new(worldBad.X, worldBad.Y, worldBad.Z);
            SVector3 lookDir = NormalizeSafe(anomPos - snap.Bots[nearBot].Position, snap.Bots[nearBot].Forward);
            _glitchPatrolEngine!.ReportExternalAnomaly(
                nearBot,
                GlitchAnomalyKind.WindingBackfaceHole,
                anomPos,
                lookDir,
                Math.Clamp((float)inverted / Math.Max(1, validTris), 0.35f, 1.0f),
                inverted);
        }
        return true;
    }

    private void CheckHollowChunkSeamGaps(ChunkCoord coord, int botIndex, in SVector3 botPos)
    {
        if (_glitchPatrolEngine == null || _radialHollowLoop == null) return;
        VoxelWorld world = _radialHollowLoop.World;
        for (int axis = 0; axis < 2; axis++)
        {
            ChunkCoord neighbor = axis == 0 ? coord.Step(1, 0, 0) : coord.Step(0, 0, 1);
            if (_radialChunkRids.ContainsKey(neighbor)) continue;
            SVector3 nCenter = new(neighbor.X * 16.0f + 8.0f, neighbor.Y * 16.0f + 8.0f, neighbor.Z * 16.0f + 8.0f);
            if (SVector3.DistanceSquared(nCenter, botPos) > (24.0f * 24.0f)) continue;
            if (!world.TryGetChunk(coord, out VoxelChunk? curChunk) || world.TryGetChunk(neighbor, out _)) continue;

            for (int y = 2; y < 14; y += 3)
            {
                int lx = axis == 0 ? 15 : 8, lz = axis == 1 ? 15 : 8;
                if (curChunk.GetVoxel(lx, y, lz).IsSolid && curChunk.GetVoxel(lx, Math.Min(15, y + 1), lz).IsAir)
                {
                    SVector3 seamPos = new(coord.X * 16.0f + (axis == 0 ? 16.0f : 8.0f), coord.Y * 16.0f + 8.0f, coord.Z * 16.0f + (axis == 1 ? 16.0f : 8.0f));
                    _glitchPatrolEngine.ReportExternalAnomaly(botIndex, GlitchAnomalyKind.TerrainTearOrGap, seamPos, NormalizeSafe(seamPos - botPos, SVector3.UnitZ), 0.82f, axis + 10);
                    return;
                }
            }
        }
    }

    private void CheckHollowFluidDiscOverlaps(GlitchPatrolSnapshotFrame snap)
    {
        if (_glitchPatrolEngine == null || _radialHollowLoop == null || _radialWaterShellMesh == null || !IsInstanceValid(_radialWaterShellMesh) || !_radialWaterShellMesh.Visible) return;
        float seaRadius = _radialHollowConfig.InnerRadius;
        if (seaRadius < 10.0f) return;

        VoxelWorld world = _radialHollowLoop.World;
        for (int i = 0; i < snap.ActiveBotCount; i++)
        {
            SVector3 pos = snap.Bots[i].Position, radial = pos - _radialHollowConfig.SphereCenter;
            float r = radial.Length();
            if (MathF.Abs(r - seaRadius) > 3.5f || r < 1.0f) continue;

            SVector3 shellSample = _radialHollowConfig.SphereCenter + (radial / r) * seaRadius;
            CoreVoxel v = world.GetVoxel((int)MathF.Floor(shellSample.X), (int)MathF.Floor(shellSample.Y), (int)MathF.Floor(shellSample.Z));
            if (v.IsSolid && v.FluidVolume > 0)
            {
                _glitchPatrolEngine.ReportExternalAnomaly(i, GlitchAnomalyKind.FluidDiscOverlap, shellSample, NormalizeSafe(shellSample - pos, snap.Bots[i].Forward), 0.85f, v.FluidVolume);
            }
        }
    }

    private void CheckOverworldFluidDiscOverlaps(GlitchPatrolSnapshotFrame snap)
    {
        if (_glitchPatrolEngine == null || _voxelWorld == null) return;
        int seaY = _config.WaterSeaLevelY;
        for (int i = 0; i < snap.ActiveBotCount; i++)
        {
            SVector3 pos = snap.Bots[i].Position;
            if (MathF.Abs(pos.Y - seaY) > 4.0f) continue;
            int bx = (int)MathF.Floor(pos.X), bz = (int)MathF.Floor(pos.Z);
            CoreVoxel atSea = _voxelWorld.GetVoxel(bx, seaY, bz);
            if (atSea.IsSolid && atSea.FluidVolume > 0)
            {
                _glitchPatrolEngine.ReportExternalAnomaly(i, GlitchAnomalyKind.FluidDiscOverlap, new SVector3(bx + 0.5f, seaY + 0.5f, bz + 0.5f), snap.Bots[i].Forward, 0.80f, atSea.FluidVolume);
            }
        }
    }

    private void TickGlitchPatrolCapturePipeline(GlitchPatrolSnapshotFrame snap)
    {
        // Complete pending SubViewport capture after 1 rendered frame
        if (_glitchPatrolCapturePending)
        {
            if (_glitchPatrolCaptureWaitFrames > 0)
            {
                _glitchPatrolCaptureWaitFrames--;
                return;
            }

            _glitchPatrolCapturePending = false;
            FinalizeGlitchPatrolCapture(snap);
            return;
        }

        if (_glitchPatrolSessionCaptures >= GlitchPatrolMaxCapturesPerSession) return;
        if (snap.TotalAnomaliesDetected <= _glitchPatrolLastAnalyzedAnomalies) return;
        if (snap.TickIndex >= _glitchPatrolLastCaptureTick &&
            (snap.TickIndex - _glitchPatrolLastCaptureTick) < GlitchPatrolCaptureCooldownTicks &&
            _glitchPatrolSessionCaptures > 0)
        {
            _glitchPatrolLastAnalyzedAnomalies = snap.TotalAnomaliesDetected;
            return;
        }

        if (snap.AnomalyCount > 0)
        {
            GlitchAnomalyEvent latest = snap.Anomalies[snap.AnomalyCount - 1];
            _glitchPatrolLastAnalyzedAnomalies = snap.TotalAnomaliesDetected;
            string reason = FormatAnomalyReason(in latest);
            QueueGlitchPatrolCapture(in latest, reason);
        }
    }

    private void QueueGlitchPatrolCapture(in GlitchAnomalyEvent anomaly, string triggerReason)
    {
        if (_glitchPatrolCapturePending) return;
        if (_glitchPatrolEngine == null || !_glitchPatrolEngine.TryAcquireCaptureSlot(_glitchPatrolEngine.LatestSnapshot?.TickIndex ?? 0UL)) return; // 5 per 30 min cap

        EnsureGlitchPatrolCaptureViewport();
        _glitchPatrolPendingAnomaly = anomaly;
        _glitchPatrolPendingReason = triggerReason;

        if (_glitchPatrolSubViewport != null && IsInstanceValid(_glitchPatrolSubViewport) &&
            _glitchPatrolCaptureCamera != null && IsInstanceValid(_glitchPatrolCaptureCamera))
        {
            World3D? mainWorld3D = GetViewport()?.World3D;
            if (mainWorld3D != null)
            {
                _glitchPatrolSubViewport.World3D = mainWorld3D;
            }

            SVector3 upS = SVector3.UnitY;
            SVector3 fwdS = anomaly.LookDirection;
            if (_glitchPatrolEngine != null && _glitchPatrolEngine.IsInitialized &&
                (uint)anomaly.BotIndex < (uint)_glitchPatrolEngine.LatestSnapshot.ActiveBotCount)
            {
                upS = _glitchPatrolEngine.LatestSnapshot.Bots[anomaly.BotIndex].Up;
                if (fwdS.LengthSquared() < 1e-4f)
                {
                    fwdS = _glitchPatrolEngine.LatestSnapshot.Bots[anomaly.BotIndex].Forward;
                }
            }

            GVector3 upG = new(upS.X, upS.Y, upS.Z);
            if (upG.LengthSquared() < 1e-4f) upG = GVector3.Up;
            upG = upG.Normalized();

            GVector3 eyeG = new GVector3(anomaly.Position.X, anomaly.Position.Y, anomaly.Position.Z) + upG * 1.45f;
            GVector3 lookG = new(fwdS.X, fwdS.Y, fwdS.Z);
            if (lookG.LengthSquared() < 1e-4f) lookG = GVector3.Forward;
            lookG = lookG.Normalized();
            if (MathF.Abs(lookG.Dot(upG)) > 0.96f)
            {
                lookG = upG.Cross(GVector3.Right);
                if (lookG.LengthSquared() < 1e-4f) lookG = upG.Cross(GVector3.Forward);
                lookG = lookG.Normalized();
            }

            GVector3 camPos = eyeG - lookG * 1.35f;
            GVector3 targetPos = eyeG + lookG * 3.0f - upG * 0.35f;
            _glitchPatrolCaptureCamera.GlobalPosition = camPos;
            _glitchPatrolCaptureCamera.LookAt(targetPos, upG);
            _glitchPatrolSubViewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            _glitchPatrolCaptureWaitFrames = 1;
            _glitchPatrolCapturePending = true;
        }
        else
        {
            FinalizeGlitchPatrolCapture(_glitchPatrolEngine?.LatestSnapshot);
        }
    }

    private void FinalizeGlitchPatrolCapture(GlitchPatrolSnapshotFrame? snap)
    {
        try
        {
            Image? img = _glitchPatrolSubViewport?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty())
            {
                img = GetViewport()?.GetTexture()?.GetImage();
            }

            if (img == null || img.IsEmpty())
            {
                GD.PrintErr("[GlitchPatrol] SubViewport and main viewport returned empty image; skipping anomaly capture.");
                return;
            }

            string pendingDir = ResolveProofOutputDirectory("glitch_patrol/pending");
            Directory.CreateDirectory(pendingDir);

            string botId = $"wayfinder_{_glitchPatrolPendingAnomaly.BotIndex + 1}";
            ulong tick = _glitchPatrolPendingAnomaly.TickIndex;
            string baseName = $"{botId}_{tick:D6}";
            string pngPath = Path.Combine(pendingDir, $"{baseName}.png");
            string jsonPath = Path.Combine(pendingDir, $"{baseName}.json");

            Error err = img.SavePng(pngPath);
            if (err != Error.Ok)
            {
                GD.PrintErr($"[GlitchPatrol] Failed saving {pngPath}: {err}");
                return;
            }

            string dimName = _glitchPatrolPendingAnomaly.Dimension == GlitchPatrolDimension.HollowEarth
                ? "HollowEarth"
                : "TestSeed";
            string seedStr = !string.IsNullOrWhiteSpace(_config.SeedString) ? _config.SeedString : CanonicalTestSeedString;
            SVector3 p = _glitchPatrolPendingAnomaly.Position;
            string posStr = string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", p.X, p.Y, p.Z);

            string sidecarJson = BuildPatrolSidecarJson(botId, dimName, seedStr, posStr, _glitchPatrolPendingReason);
            File.WriteAllText(jsonPath, sidecarJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            _glitchPatrolLastCaptureTick = snap?.TickIndex ?? tick;
            _glitchPatrolSessionCaptures++;
            GD.Print($"[GlitchPatrol] Captured {baseName}.png ({_glitchPatrolPendingReason})");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[GlitchPatrol] Capture error: {ex.Message}");
        }
    }

    private void RenderGlitchPatrolSquad(GlitchPatrolSnapshotFrame snap)
    {
        EnsureGlitchPatrolVisuals();
        if (_glitchPatrolRoot == null || !IsInstanceValid(_glitchPatrolRoot)) return;
        _glitchPatrolRoot.Visible = true;

        for (int i = 0; i < GlitchPatrolBotEngine.MaxBots; i++)
        {
            Node3D? root = _wayfinderNodes[i];
            if (root == null || !IsInstanceValid(root)) continue;

            if (i >= snap.ActiveBotCount || snap.Bots[i].Active == 0)
            {
                root.Visible = false;
                continue;
            }

            GlitchPatrolBotSnapshotItem bot = snap.Bots[i];
            root.Visible = true;
            root.GlobalPosition = new GVector3(bot.Position.X, bot.Position.Y, bot.Position.Z);

            GVector3 up = new(bot.Up.X, bot.Up.Y, bot.Up.Z);
            if (up.LengthSquared() < 1e-4f) up = GVector3.Up;
            up = up.Normalized();

            GVector3 fwd = new(bot.Forward.X, bot.Forward.Y, bot.Forward.Z);
            fwd -= up * fwd.Dot(up);
            if (fwd.LengthSquared() < 1e-4f)
            {
                fwd = up.Cross(GVector3.Right);
                if (fwd.LengthSquared() < 1e-4f) fwd = up.Cross(GVector3.Forward);
            }
            fwd = fwd.Normalized();

            GVector3 right = up.Cross(fwd).Normalized();
            fwd = right.Cross(up).Normalized();

            var basis = new Basis(right, up, -fwd);
            if (basis.Determinant() <= 0.0f)
            {
                basis = Basis.Identity;
            }
            root.GlobalBasis = basis;

            float swing = MathF.Sin(bot.WalkCyclePhase) * 0.42f;
            if (_wayfinderLeftLegs[i] is { } lLeg && IsInstanceValid(lLeg))
            {
                lLeg.Rotation = new GVector3(swing, 0.0f, 0.0f);
            }
            if (_wayfinderRightLegs[i] is { } rLeg && IsInstanceValid(rLeg))
            {
                rLeg.Rotation = new GVector3(-swing, 0.0f, 0.0f);
            }
            if (_wayfinderLanterns[i] is { } lantern && IsInstanceValid(lantern))
            {
                bool hasAlert = bot.LastAnomalyKind != GlitchAnomalyKind.None;
                lantern.MaterialOverride = hasAlert ? _wayfinderLanternAlertMat : _wayfinderLanternNormalMat;
            }
            if (_wayfinderLabels[i] is { } lbl && IsInstanceValid(lbl))
            {
                lbl.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Wayfinder-{0} | Gen {1} | Fit {2:F1} | {3}",
                    i + 1,
                    bot.Generation,
                    bot.FitnessScore,
                    bot.LastAnomalyKind == GlitchAnomalyKind.None ? "Patrol" : bot.LastAnomalyKind.ToString());
            }
        }
    }

    private void EnsureGlitchPatrolVisuals()
    {
        if (_glitchPatrolRoot != null && IsInstanceValid(_glitchPatrolRoot)) return;
        if (!IsInsideTree()) return;

        _glitchPatrolRoot = new Node3D { Name = "RunicWayfinderPatrolSquad" };
        AddChild(_glitchPatrolRoot);

        _wayfinderBodyMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.42f, Metallic = 0.35f, CullMode = BaseMaterial3D.CullModeEnum.Back, DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly };
        _wayfinderLanternNormalMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, EmissionEnabled = true, Emission = new GColor(0.24f, 0.88f, 0.92f), EmissionEnergyMultiplier = 1.6f, CullMode = BaseMaterial3D.CullModeEnum.Back, DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly };
        _wayfinderLanternAlertMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, EmissionEnabled = true, Emission = new GColor(1.0f, 0.38f, 0.16f), EmissionEnergyMultiplier = 2.1f, CullMode = BaseMaterial3D.CullModeEnum.Back, DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly };

        _wayfinderTorsoMesh = BuildProceduralWayfinderTorsoCwMesh();
        _wayfinderLegMesh = BuildProceduralWayfinderLegCwMesh();
        _wayfinderLanternMesh = BuildProceduralWayfinderLanternCwMesh();

        for (int i = 0; i < GlitchPatrolBotEngine.MaxBots; i++)
        {
            var botNode = new Node3D { Name = $"RunicWayfinder_{i + 1}", Visible = false };
            _glitchPatrolRoot.AddChild(botNode);

            botNode.AddChild(new MeshInstance3D { Name = "Torso", Mesh = _wayfinderTorsoMesh, MaterialOverride = _wayfinderBodyMat, Position = new GVector3(0.0f, 0.82f, 0.0f) });
            var leftLeg = new MeshInstance3D { Name = "LeftLeg", Mesh = _wayfinderLegMesh, MaterialOverride = _wayfinderBodyMat, Position = new GVector3(-0.14f, 0.56f, 0.0f) };
            var rightLeg = new MeshInstance3D { Name = "RightLeg", Mesh = _wayfinderLegMesh, MaterialOverride = _wayfinderBodyMat, Position = new GVector3(0.14f, 0.56f, 0.0f) };
            var lantern = new MeshInstance3D { Name = "AetherLantern", Mesh = _wayfinderLanternMesh, MaterialOverride = _wayfinderLanternNormalMat, Position = new GVector3(0.0f, 1.48f, 0.0f) };
            var label = new Label3D { Name = "WayfinderLabel", Position = new GVector3(0.0f, 1.98f, 0.0f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 26, PixelSize = 0.0065f, OutlineSize = 6, Modulate = new GColor(0.55f, 0.94f, 1.0f) };

            botNode.AddChild(leftLeg);
            botNode.AddChild(rightLeg);
            botNode.AddChild(lantern);
            botNode.AddChild(label);

            _wayfinderNodes[i] = botNode;
            _wayfinderLeftLegs[i] = leftLeg;
            _wayfinderRightLegs[i] = rightLeg;
            _wayfinderLanterns[i] = lantern;
            _wayfinderLabels[i] = label;
        }
    }

    private void EnsureGlitchPatrolCaptureViewport()
    {
        if (_glitchPatrolSubViewport != null && IsInstanceValid(_glitchPatrolSubViewport)) return;
        if (!IsInsideTree()) return;

        _glitchPatrolSubViewport = new SubViewport
        {
            Name = "GlitchPatrolCaptureViewport",
            Size = new Vector2I(640, 360),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            OwnWorld3D = false
        };
        AddChild(_glitchPatrolSubViewport);

        _glitchPatrolCaptureCamera = new Camera3D
        {
            Name = "GlitchPatrolCaptureCamera",
            Fov = 80.0f,
            Near = 0.05f,
            Far = 2500.0f,
            Current = true
        };
        _glitchPatrolSubViewport.AddChild(_glitchPatrolCaptureCamera);
    }

    private static bool HasGlitchPatrolLaunchFlag()
    {
        foreach (string arg in OS.GetCmdlineArgs()) { if (IsPatrolLaunchArg(arg)) return true; }
        foreach (string arg in OS.GetCmdlineUserArgs()) { if (IsPatrolLaunchArg(arg)) return true; }
        return false;
    }

    private static bool IsPatrolLaunchArg(string arg) =>
        arg.Equals("--capture-glitch-patrol", StringComparison.OrdinalIgnoreCase) ||
        arg.Equals("--glitch-patrol", StringComparison.OrdinalIgnoreCase) ||
        arg.Equals("--patrol-bots", StringComparison.OrdinalIgnoreCase);

    private static bool FindNearestBotWithinRadius(GlitchPatrolSnapshotFrame snap, in SVector3 point, float maxRadiusSq, out int bestBotIndex)
    {
        bestBotIndex = -1;
        float bestSq = maxRadiusSq;
        for (int i = 0; i < snap.ActiveBotCount; i++)
        {
            if (snap.Bots[i].Active == 0) continue;
            float dSq = SVector3.DistanceSquared(snap.Bots[i].Position, point);
            if (dSq < bestSq) { bestSq = dSq; bestBotIndex = i; }
        }
        return bestBotIndex >= 0;
    }

    private static bool IsDoubleSidedMaterial(Material? mat) =>
        (mat is StandardMaterial3D std && std.CullMode == BaseMaterial3D.CullModeEnum.Disabled) ||
        (mat is BaseMaterial3D bm && bm.CullMode == BaseMaterial3D.CullModeEnum.Front) ||
        (mat is ShaderMaterial sm && sm.Shader != null && sm.Shader.Code.Contains("cull_disabled", StringComparison.Ordinal));

    private static bool HasInvertedWindingSurface(global::Godot.Collections.Array arrays, out int invertedCount, out int validTriCount, out GVector3 firstInvertedCentroid)
    {
        invertedCount = 0;
        validTriCount = 0;
        firstInvertedCentroid = GVector3.Zero;
        var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var norms = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        if (verts == null || norms == null || verts.Length == 0 || norms.Length != verts.Length) return false;

        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        int triCount = (indices != null && indices.Length >= 3) ? indices.Length / 3 : verts.Length / 3;
        for (int t = 0; t < triCount; t++)
        {
            int i0 = (indices != null && indices.Length >= 3) ? indices[t * 3] : t * 3;
            int i1 = (indices != null && indices.Length >= 3) ? indices[t * 3 + 1] : t * 3 + 1;
            int i2 = (indices != null && indices.Length >= 3) ? indices[t * 3 + 2] : t * 3 + 2;
            if ((uint)i0 >= (uint)verts.Length || (uint)i1 >= (uint)verts.Length || (uint)i2 >= (uint)verts.Length) continue;

            GVector3 v0 = verts[i0], v1 = verts[i1], v2 = verts[i2];
            GVector3 cross = (v1 - v0).Cross(v2 - v0);
            if (cross.LengthSquared() < 1e-12f) continue;
            GVector3 nAvg = norms[i0] + norms[i1] + norms[i2];
            if (nAvg.LengthSquared() < 1e-12f) continue;

            validTriCount++;
            if (cross.Dot(nAvg) > 0.0f)
            {
                if (invertedCount == 0) firstInvertedCentroid = (v0 + v1 + v2) * (1.0f / 3.0f);
                invertedCount++;
            }
        }
        return validTriCount > 0 && invertedCount > validTriCount / 10;
    }

    private static string FormatAnomalyReason(in GlitchAnomalyEvent evt) => evt.Kind switch
    {
        GlitchAnomalyKind.WindingBackfaceHole => $"WindingBackfaceHole: {evt.DetailCode} inverted CW tris detected in view",
        GlitchAnomalyKind.TerrainTearOrGap => $"TerrainTearOrGap: chunk seam or surface void code={evt.DetailCode}",
        GlitchAnomalyKind.FluidDiscOverlap => $"FluidDiscOverlap: fluid disc/volume overlap (vol={evt.DetailCode})",
        GlitchAnomalyKind.StuckOrClipping => evt.DetailCode < 0
            ? "StuckOrClipping: bot clipped inside solid terrain or shell boundary"
            : $"StuckOrClipping: sustained locomotion stall ({evt.DetailCode} ticks)",
        _ => "PatrolCapture"
    };

    private static string BuildPatrolSidecarJson(string botId, string dimension, string seed, string pos, string triggerReason)
    {
        static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        return "{\n" +
            $"  \"botId\": \"{Esc(botId)}\",\n" +
            $"  \"dimension\": \"{Esc(dimension)}\",\n" +
            $"  \"seed\": \"{Esc(seed)}\",\n" +
            $"  \"pos\": \"{Esc(pos)}\",\n" +
            $"  \"triggerReason\": \"{Esc(triggerReason)}\",\n" +
            "  \"localVerdict\": \"UNAUDITED\"\n" +
            "}\n";
    }

    private static SVector3 NormalizeSafe(SVector3 v, SVector3 fallback)
    {
        float lenSq = v.LengthSquared();
        return (float.IsFinite(lenSq) && lenSq > 1e-6f) ? v / MathF.Sqrt(lenSq) : fallback;
    }

    private static ArrayMesh BuildProceduralWayfinderTorsoCwMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        GColor brass = new(0.84f, 0.66f, 0.28f), darkBronze = new(0.45f, 0.34f, 0.18f), lapis = new(0.18f, 0.56f, 0.88f);
        EmitWayfinderBoxCw(st, new GVector3(-0.22f, -0.26f, -0.15f), new GVector3(0.22f, 0.28f, 0.15f), brass, darkBronze);
        EmitWayfinderBoxCw(st, new GVector3(-0.16f, 0.28f, -0.14f), new GVector3(0.16f, 0.54f, 0.14f), lapis, brass);
        return st.Commit();
    }

    private static ArrayMesh BuildProceduralWayfinderLegCwMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitWayfinderBoxCw(st, new GVector3(-0.07f, -0.56f, -0.07f), new GVector3(0.07f, 0.0f, 0.07f), new GColor(0.55f, 0.42f, 0.22f), new GColor(0.28f, 0.30f, 0.34f));
        return st.Commit();
    }

    private static ArrayMesh BuildProceduralWayfinderLanternCwMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        GVector3 top = new(0.0f, 0.24f, 0.0f), bot = new(0.0f, -0.18f, 0.0f);
        GVector3 p0 = new(0.14f, 0.0f, 0.0f), p1 = new(0.0f, 0.0f, 0.14f), p2 = new(-0.14f, 0.0f, 0.0f), p3 = new(0.0f, 0.0f, -0.14f);
        GColor hi = new(0.85f, 0.98f, 1.0f), lo = new(0.25f, 0.72f, 0.92f);
        EmitWayfinderTriCw(st, top, p0, p1, new GVector3(1.0f, 0.7f, 1.0f).Normalized(), hi);
        EmitWayfinderTriCw(st, top, p1, p2, new GVector3(-1.0f, 0.7f, 1.0f).Normalized(), hi);
        EmitWayfinderTriCw(st, top, p2, p3, new GVector3(-1.0f, 0.7f, -1.0f).Normalized(), hi);
        EmitWayfinderTriCw(st, top, p3, p0, new GVector3(1.0f, 0.7f, -1.0f).Normalized(), hi);
        EmitWayfinderTriCw(st, bot, p1, p0, new GVector3(1.0f, -0.7f, 1.0f).Normalized(), lo);
        EmitWayfinderTriCw(st, bot, p2, p1, new GVector3(-1.0f, -0.7f, 1.0f).Normalized(), lo);
        EmitWayfinderTriCw(st, bot, p3, p2, new GVector3(-1.0f, -0.7f, -1.0f).Normalized(), lo);
        EmitWayfinderTriCw(st, bot, p0, p3, new GVector3(1.0f, -0.7f, -1.0f).Normalized(), lo);
        return st.Commit();
    }

    private static void EmitWayfinderBoxCw(SurfaceTool st, GVector3 min, GVector3 max, GColor topCol, GColor botCol)
    {
        GVector3 c000 = new(min.X, min.Y, min.Z), c100 = new(max.X, min.Y, min.Z);
        GVector3 c010 = new(min.X, max.Y, min.Z), c110 = new(max.X, max.Y, min.Z);
        GVector3 c001 = new(min.X, min.Y, max.Z), c101 = new(max.X, min.Y, max.Z);
        GVector3 c011 = new(min.X, max.Y, max.Z), c111 = new(max.X, max.Y, max.Z);
        EmitWayfinderQuadCw(st, c010, c110, c111, c011, GVector3.Up, topCol);
        EmitWayfinderQuadCw(st, c001, c101, c100, c000, GVector3.Down, botCol);
        EmitWayfinderQuadCw(st, c001, c011, c111, c101, GVector3.Back, topCol);
        EmitWayfinderQuadCw(st, c100, c110, c010, c000, GVector3.Forward, botCol);
        EmitWayfinderQuadCw(st, c101, c111, c110, c100, GVector3.Right, topCol);
        EmitWayfinderQuadCw(st, c000, c010, c011, c001, GVector3.Left, botCol);
    }

    private static void EmitWayfinderQuadCw(SurfaceTool st, GVector3 a, GVector3 b, GVector3 c, GVector3 d, GVector3 n, GColor col)
    {
        EmitWayfinderTriCw(st, a, b, c, n, col);
        EmitWayfinderTriCw(st, a, c, d, n, col);
    }

    private static void EmitWayfinderTriCw(SurfaceTool st, GVector3 a, GVector3 b, GVector3 c, GVector3 outwardNormal, GColor col)
    {
        if ((b - a).Cross(c - a).Dot(outwardNormal) > 0.0f) (b, c) = (c, b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(c);
    }
}
