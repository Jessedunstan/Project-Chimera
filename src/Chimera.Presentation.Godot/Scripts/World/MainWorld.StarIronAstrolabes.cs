using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreAstrolabeFrame = Chimera.Core.Physics.StarIronAstrolabeSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="StarIronAstrolabeEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// carved slate plinths, gilded brass vernier rings, tilting inner gimbals, star-iron needles,
/// and deep-delve triangulation sightline chords using Law X bump-mapped <see cref="ShaderMaterial"/>s
/// (<c>cull_back</c>, <c>depth_draw_opaque</c>, <c>CastShadow = On</c>), displays per-astrolabe
/// <see cref="Label3D"/> status, exposes an F3 debug line, and handles
/// <c>/astrolabe [status|spawn|bearing|calibrate|ping|band|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum StarIronAstrolabeCommandKind : byte
    {
        Spawn = 0,
        SetBearing = 1,
        Calibrate = 2,
        Ping = 3,
        SetBand = 4,
        Reset = 5
    }

    private readonly record struct StarIronAstrolabeCommandRequest(
        StarIronAstrolabeCommandKind Kind,
        uint AstrolabeId,
        SVector3 Position,
        float FloatA,
        float FloatB,
        AstrolabeSurveyBand Band);

    private readonly object _starIronAstrolabeLock = new();
    private StarIronAstrolabeEngine? _starIronAstrolabeEngine;
    private readonly StarIronAstrolabeSnapshot _starIronAstrolabeFallbackSnapshot = new();
    private readonly ConcurrentQueue<StarIronAstrolabeCommandRequest> _pendingAstrolabeRequests = new();
    private bool _starIronAstrolabesInitialized;
    private uint _inspectedAstrolabeId = 1u;

    private Node3D? _starIronAstrolabeRoot;
    private ArrayMesh? _astrolabePlinthMesh;
    private ArrayMesh? _astrolabeVernierRingMesh;
    private ArrayMesh? _astrolabeInnerGimbalMesh;
    private ArrayMesh? _astrolabeNeedleMesh;
    private ArrayMesh? _astrolabeChordMesh;

    private readonly ShaderMaterial?[] _astrolabePlinthMaterials =
        new ShaderMaterial?[StarIronAstrolabeEngine.MaxAstrolabes];
    private readonly ShaderMaterial?[] _astrolabeVernierMaterials =
        new ShaderMaterial?[StarIronAstrolabeEngine.MaxAstrolabes];
    private readonly ShaderMaterial?[] _astrolabeNeedleMaterials =
        new ShaderMaterial?[StarIronAstrolabeEngine.MaxAstrolabes];
    private readonly ShaderMaterial?[] _astrolabeChordMaterials =
        new ShaderMaterial?[StarIronAstrolabeEngine.MaxSurveyChords];

    private readonly Node3D?[] _astrolabeNodeRoots = new Node3D?[StarIronAstrolabeEngine.MaxAstrolabes];
    private readonly MeshInstance3D?[] _astrolabePlinthMeshes = new MeshInstance3D?[StarIronAstrolabeEngine.MaxAstrolabes];
    private readonly MeshInstance3D?[] _astrolabeVernierMeshes = new MeshInstance3D?[StarIronAstrolabeEngine.MaxAstrolabes];
    private readonly MeshInstance3D?[] _astrolabeInnerGimbalMeshes = new MeshInstance3D?[StarIronAstrolabeEngine.MaxAstrolabes];
    private readonly MeshInstance3D?[] _astrolabeNeedleMeshes = new MeshInstance3D?[StarIronAstrolabeEngine.MaxAstrolabes];
    private readonly Label3D?[] _astrolabeLabels = new Label3D?[StarIronAstrolabeEngine.MaxAstrolabes];
    private readonly MeshInstance3D?[] _astrolabeChordMeshes = new MeshInstance3D?[StarIronAstrolabeEngine.MaxSurveyChords];

    private ulong _lastAstrolabeLabelRefreshTick = ulong.MaxValue;
    private uint _lastAstrolabeInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<StarIronAstrolabeSnapshot>? StarIronAstrolabeSnapshotBuffer =>
        _starIronAstrolabeEngine?.SnapshotBuffer;

    public StarIronAstrolabeSnapshot LatestStarIronAstrolabeSnapshot =>
        _starIronAstrolabeEngine?.SnapshotBuffer.Current ?? _starIronAstrolabeFallbackSnapshot;

    public void InitStarIronAstrolabes()
    {
        SVector3 anchorA = ResolveProceduralAstrolabeAnchor(_shelterCenterPos.X - 6.5f, _shelterCenterPos.Z + 8.5f);
        SVector3 anchorB = ResolveProceduralAstrolabeAnchor(_shelterCenterPos.X + 4.5f, _shelterCenterPos.Z - 7.5f);

        lock (_starIronAstrolabeLock)
        {
            _starIronAstrolabeEngine ??= new StarIronAstrolabeEngine();
            _starIronAstrolabeEngine.Reset();
            _starIronAstrolabeEngine.AttachFluxBus(_causalFluxBus);
            _starIronAstrolabeEngine.AttachUnifiedField(_unifiedPotentialField);

            uint idA = _starIronAstrolabeEngine.RegisterAstrolabe(
                anchorA,
                vernierTargetBearingRad: 0.42f,
                surveyRadiusMeters: StarIronAstrolabeEngine.DefaultSurveyRadiusMeters,
                surveyBand: AstrolabeSurveyBand.MagnetiteLodestone,
                initialCalibration01: 0.92f);

            _starIronAstrolabeEngine.RegisterAstrolabe(
                anchorB,
                vernierTargetBearingRad: -0.68f,
                surveyRadiusMeters: StarIronAstrolabeEngine.DefaultSurveyRadiusMeters + 4.0f,
                surveyBand: AstrolabeSurveyBand.SkyStoneAether,
                initialCalibration01: 0.88f);

            if (idA != 0u) _inspectedAstrolabeId = idA;

            _starIronAstrolabeEngine.UpdateSimulation(
                0UL,
                StarIronAstrolabeEngine.FixedDeltaTime,
                _voxelWorld,
                _unifiedPotentialField,
                _causalFluxBus);
            _starIronAstrolabesInitialized = true;
        }
    }

    public void StepStarIronAstrolabesInWorker(ulong microTick)
    {
        if (!_starIronAstrolabesInitialized)
        {
            InitStarIronAstrolabes();
        }

        lock (_starIronAstrolabeLock)
        {
            if (_starIronAstrolabeEngine == null) return;

            while (_pendingAstrolabeRequests.TryDequeue(out var req))
            {
                ApplyAstrolabeCommandLocked(req);
            }

            _starIronAstrolabeEngine.UpdateSimulation(
                microTick,
                StarIronAstrolabeEngine.FixedDeltaTime,
                _voxelWorld,
                _unifiedPotentialField,
                _causalFluxBus);
        }
    }

    public void RenderStarIronAstrolabes()
    {
        StarIronAstrolabeSnapshot snap = LatestStarIronAstrolabeSnapshot;
        if (!snap.Initialized) return;

        EnsureAstrolabeVisualRoot();
        if (_starIronAstrolabeRoot == null ||
            _astrolabePlinthMesh == null ||
            _astrolabeVernierRingMesh == null ||
            _astrolabeInnerGimbalMesh == null ||
            _astrolabeNeedleMesh == null ||
            _astrolabeChordMesh == null)
        {
            return;
        }

        _starIronAstrolabeRoot.Visible = !_isPaused && snap.AstrolabeCount > 0;
        if (!_starIronAstrolabeRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * StarIronAstrolabeEngine.FixedDeltaTime;
        bool refreshLabels = _lastAstrolabeLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastAstrolabeLabelRefreshTick >= 15UL ||
                             _lastAstrolabeInspectedRenderId != _inspectedAstrolabeId;
        if (refreshLabels)
        {
            _lastAstrolabeLabelRefreshTick = tick;
            _lastAstrolabeInspectedRenderId = _inspectedAstrolabeId;
        }

        for (int i = 0; i < StarIronAstrolabeEngine.MaxAstrolabes; i++)
        {
            bool active = i < snap.AstrolabeCount && snap.Astrolabes[i].IsActive != 0;
            if (!active)
            {
                if (_astrolabeNodeRoots[i] != null) _astrolabeNodeRoots[i]!.Visible = false;
                continue;
            }

            ref readonly StarIronAstrolabeNode node = ref snap.Astrolabes[i];
            EnsureAstrolabeNodeVisual(i);

            Node3D nodeRoot = _astrolabeNodeRoots[i]!;
            MeshInstance3D vernierRing = _astrolabeVernierMeshes[i]!;
            MeshInstance3D innerGimbal = _astrolabeInnerGimbalMeshes[i]!;
            MeshInstance3D needle = _astrolabeNeedleMeshes[i]!;
            ShaderMaterial plinthMat = _astrolabePlinthMaterials[i]!;
            ShaderMaterial vernierMat = _astrolabeVernierMaterials[i]!;
            ShaderMaterial needleMat = _astrolabeNeedleMaterials[i]!;
            Label3D label = _astrolabeLabels[i]!;

            nodeRoot.Visible = true;
            nodeRoot.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            // Outer brass vernier ring slews horizontally toward VernierTargetBearingRad + precession
            vernierRing.Position = new GVector3(0.0f, 1.32f, 0.0f);
            vernierRing.Rotation = new GVector3(0.0f, node.GimbalOuterYawRad, 0.0f);

            // Inner gimbal pitches along the deep-delve ore-vein elevation chord inside the outer vernier
            innerGimbal.Position = new GVector3(0.0f, 1.32f, 0.0f);
            innerGimbal.Rotation = new GVector3(node.GimbalInnerPitchRad, node.GimbalOuterYawRad, 0.0f);

            // Gimballed star-iron needle aligns along NeedleBearingRad and pitches with the inner gimbal
            needle.Position = new GVector3(0.0f, 1.32f, 0.0f);
            needle.Rotation = new GVector3(node.GimbalInnerPitchRad * 0.85f, node.NeedleBearingRad, 0.0f);

            GColor needleTint = SelectAstrolabeStateTint(node.OperationalState);
            plinthMat.SetShaderParameter(ApparatusUniforms.Get("u_pulse_energy"), node.SurveyPulseEnergy01);
            plinthMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (node.AstrolabeId * 0.45f));

            vernierMat.SetShaderParameter(ApparatusUniforms.Get("u_vernier_tint"), new GColor(0.92f, 0.74f, 0.32f));
            vernierMat.SetShaderParameter(ApparatusUniforms.Get("u_calibration"), node.CalibrationIntegrity01);
            vernierMat.SetShaderParameter(ApparatusUniforms.Get("u_drift_warning"), node.HasLeyDriftWarning != 0 ? node.LeyDriftWarning01 : 0.0f);
            vernierMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (node.AstrolabeId * 0.55f));

            needleMat.SetShaderParameter(ApparatusUniforms.Get("u_needle_tint"), needleTint);
            needleMat.SetShaderParameter(ApparatusUniforms.Get("u_vein_richness"), node.TriangulatedVeinRichness01);
            needleMat.SetShaderParameter(ApparatusUniforms.Get("u_pulse_energy"), node.SurveyPulseEnergy01);
            needleMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (node.AstrolabeId * 0.70f));

            if (refreshLabels)
            {
                string inspectTag = node.AstrolabeId == _inspectedAstrolabeId ? " [INSPECTED]" : string.Empty;
                string warnTag = node.HasLeyDriftWarning != 0 ? " | LEY-DRIFT WARN!" : string.Empty;
                float bearingDeg = node.NeedleBearingRad * (180.0f / MathF.PI);
                float vernierDeg = node.GimbalOuterYawRad * (180.0f / MathF.PI);
                label.Position = new GVector3(0.0f, 2.35f, 0.0f);
                label.Modulate = needleTint;
                label.Text =
                    $"STAR-IRON ASTROLABE #{node.AstrolabeId} [{node.OperationalState}{warnTag}]{inspectTag}\n" +
                    $"Band={node.SurveyBand} | Needle={bearingDeg:F1}deg | Vernier={vernierDeg:F1}deg | Torque={node.NeedleTorqueNm:F2}Nm\n" +
                    $"VeinLock={(node.IsVeinLocked ? "LOCKED" : "SEEKING")} ({node.TriangulatedVeinRichness01:P0} @ {node.TriangulatedVeinDistanceMeters:F1}m) | " +
                    $"LodestoneDamp={node.LodestoneDampingCoeff:F2} | Cal={node.CalibrationIntegrity01:P0}";
            }
        }

        for (int c = 0; c < StarIronAstrolabeEngine.MaxSurveyChords; c++)
        {
            bool activeChord = c < snap.ChordCount && snap.Chords[c].IsActive != 0;
            if (!activeChord)
            {
                if (_astrolabeChordMeshes[c] != null) _astrolabeChordMeshes[c]!.Visible = false;
                continue;
            }

            ref readonly AstrolabeTriangulationChord chord = ref snap.Chords[c];
            EnsureAstrolabeChordVisual(c);

            MeshInstance3D chordMesh = _astrolabeChordMeshes[c]!;
            ShaderMaterial chordMat = _astrolabeChordMaterials[c]!;
            chordMesh.Visible = true;

            GVector3 origin = new GVector3(chord.Origin.X, chord.Origin.Y, chord.Origin.Z);
            GVector3 target = new GVector3(chord.TerminalPoint.X, chord.TerminalPoint.Y, chord.TerminalPoint.Z);
            GVector3 span = target - origin;
            float dist = span.Length();
            if (dist < 0.05f)
            {
                chordMesh.Visible = false;
                continue;
            }

            GVector3 dir = span / dist;
            GVector3 refUp = MathF.Abs(dir.Y) < 0.92f ? GVector3.Up : GVector3.Forward;
            GVector3 right = refUp.Cross(dir).Normalized();
            GVector3 up = dir.Cross(right).Normalized();

            float thickness = chord.TargetsOreVein
                ? 0.028f + (0.036f * chord.TriangulationConfidence01)
                : 0.022f + (0.028f * chord.TriangulationConfidence01);
            var basis = new Basis(right * thickness, up * thickness, dir * dist);
            chordMesh.Transform = new Transform3D(basis, origin);

            GColor chordTint = chord.IsDriftWarning != 0
                ? new GColor(0.98f, 0.42f, 0.24f)
                : chord.TargetsOreVein
                    ? new GColor(0.98f, 0.80f, 0.34f)
                    : new GColor(0.46f, 0.86f, 1.00f);
            chordMat.SetShaderParameter(ApparatusUniforms.Get("u_chord_tint"), chordTint);
            chordMat.SetShaderParameter(ApparatusUniforms.Get("u_confidence"), 0.35f + (1.10f * chord.TriangulationConfidence01));
            chordMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + chord.PhaseOffsetRad);
        }
    }

    public string BuildStarIronAstrolabesDebugLine()
    {
        StarIronAstrolabeSnapshot snap = LatestStarIronAstrolabeSnapshot;
        if (!snap.Initialized) return "Star-Iron Astrolabes: Offline";
        CoreAstrolabeFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Star-Iron Astrolabes: {f.ActiveAstrolabeCount} (Chords:{f.ActiveChordCount} Cal:{f.CalibratedCount} VeinLock:{f.VeinLockedCount} DriftWarn:{f.LeyDriftWarningCount} Damped:{f.LodestoneDampedCount}) | " +
            $"Torque={f.MeanNeedleTorqueNm:F2}Nm | VeinRich={f.MeanVeinRichness01:P0} | Drift={f.MeanLeyDriftWarning01:P0} | Cal={f.MeanCalibration01:P0} [/astrolabe]");
    }

    public bool TryHandleStarIronAstrolabeCommand(string[] parts)
    {
        if (parts.Length == 0 || !parts[0].Equals("/astrolabe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#9ed4ff]{BuildStarIronAstrolabesDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralAstrolabeAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z + 2.5f)
                    : ResolveProceduralAstrolabeAnchor(_shelterCenterPos.X + 6.0f, _shelterCenterPos.Z + 6.0f);
                float bearingDeg = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedDeg)
                    ? parsedDeg
                    : 0.0f;
                float radius = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedRadius)
                    ? parsedRadius
                    : StarIronAstrolabeEngine.DefaultSurveyRadiusMeters;
                _pendingAstrolabeRequests.Enqueue(new StarIronAstrolabeCommandRequest(
                    StarIronAstrolabeCommandKind.Spawn,
                    0u,
                    p,
                    bearingDeg * (MathF.PI / 180.0f),
                    radius,
                    AstrolabeSurveyBand.MagnetiteLodestone));
                _commandChat?.AddLogMessage($"[color=#f2c96d]Queued star-iron astrolabe deployment (vernier={bearingDeg:F1}deg, survey={radius:F1}m).[/color]");
                return true;
            }

            case "bearing":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAstrolabeId;
                float bearingDeg = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedDeg)
                    ? parsedDeg
                    : 0.0f;
                _pendingAstrolabeRequests.Enqueue(new StarIronAstrolabeCommandRequest(
                    StarIronAstrolabeCommandKind.SetBearing,
                    aid,
                    SVector3.Zero,
                    bearingDeg * (MathF.PI / 180.0f),
                    0.0f,
                    AstrolabeSurveyBand.MagnetiteLodestone));
                _commandChat?.AddLogMessage($"[color=#9ed4ff]Queued vernier target bearing ({bearingDeg:F1}deg) on astrolabe #{aid}.[/color]");
                return true;
            }

            case "calibrate":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAstrolabeId;
                _pendingAstrolabeRequests.Enqueue(new StarIronAstrolabeCommandRequest(
                    StarIronAstrolabeCommandKind.Calibrate,
                    aid,
                    SVector3.Zero,
                    0.45f,
                    0.0f,
                    AstrolabeSurveyBand.MagnetiteLodestone));
                _commandChat?.AddLogMessage($"[color=#f2c96d]Queued gimbal calibration on star-iron astrolabe #{aid}.[/color]");
                return true;
            }

            case "ping":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAstrolabeId;
                float strength = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedStr)
                    ? parsedStr
                    : 0.85f;
                _pendingAstrolabeRequests.Enqueue(new StarIronAstrolabeCommandRequest(
                    StarIronAstrolabeCommandKind.Ping,
                    aid,
                    SVector3.Zero,
                    strength,
                    0.0f,
                    AstrolabeSurveyBand.MagnetiteLodestone));
                _commandChat?.AddLogMessage($"[color=#9ed4ff]Queued deep-delve survey ping ({strength:P0}) on astrolabe #{aid}.[/color]");
                return true;
            }

            case "band":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAstrolabeId;
                string bandArg = parts.Length >= 4 ? parts[3].ToLowerInvariant() : "magnetite";
                AstrolabeSurveyBand band = bandArg switch
                {
                    "iron" or "hematite" => AstrolabeSurveyBand.IronHematite,
                    "gold" or "silver" or "precious" => AstrolabeSurveyBand.PreciousGoldSilver,
                    "skystone" or "aether" => AstrolabeSurveyBand.SkyStoneAether,
                    _ => AstrolabeSurveyBand.MagnetiteLodestone
                };
                _pendingAstrolabeRequests.Enqueue(new StarIronAstrolabeCommandRequest(
                    StarIronAstrolabeCommandKind.SetBand,
                    aid,
                    SVector3.Zero,
                    0.0f,
                    0.0f,
                    band));
                _commandChat?.AddLogMessage($"[color=#f2c96d]Queued survey band ({band}) on astrolabe #{aid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAstrolabeId;
                _inspectedAstrolabeId = targetId;
                StarIronAstrolabeSnapshot snap = LatestStarIronAstrolabeSnapshot;
                if (TryFindAstrolabeInSnapshot(snap, targetId, out StarIronAstrolabeNode node))
                {
                    float needleDeg = node.NeedleBearingRad * (180.0f / MathF.PI);
                    float vernierDeg = node.GimbalOuterYawRad * (180.0f / MathF.PI);
                    float driftDeg = node.LeyDriftDeviationRad * (180.0f / MathF.PI);
                    _commandChat?.AddLogMessage(
                        $"[color=#9ed4ff]Astrolabe #{node.AstrolabeId} [{node.OperationalState}] Band={node.SurveyBand} | " +
                        $"Needle={needleDeg:F1}deg | Vernier={vernierDeg:F1}deg | Torque={node.NeedleTorqueNm:F2}Nm | " +
                        $"LodestoneDamp={node.LodestoneDampingCoeff:F2} (Anomaly={node.LodestoneAnomalyStrength01:P0}) | " +
                        $"VeinRich={node.TriangulatedVeinRichness01:P0} @ {node.TriangulatedVeinDistanceMeters:F1}m | " +
                        $"LeyDrift={driftDeg:F1}deg ({node.LeyDriftWarning01:P0}) | Cal={node.CalibrationIntegrity01:P0}[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Star-iron astrolabe #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingAstrolabeRequests.Enqueue(new StarIronAstrolabeCommandRequest(
                    StarIronAstrolabeCommandKind.Reset,
                    0u,
                    SVector3.Zero,
                    0.0f,
                    0.0f,
                    AstrolabeSurveyBand.MagnetiteLodestone));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued star-iron astrolabes reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /astrolabe [status|spawn [deg] [radius_m]|bearing [id] [deg]|calibrate [id]|ping [id] [strength]|band [id] [iron|magnetite|gold|skystone]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindAstrolabeInSnapshot(
        StarIronAstrolabeSnapshot snap,
        uint astrolabeId,
        out StarIronAstrolabeNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.AstrolabeCount, snap.Astrolabes.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Astrolabes[i].IsActive != 0 && snap.Astrolabes[i].AstrolabeId == astrolabeId)
                {
                    found = snap.Astrolabes[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyAstrolabeCommandLocked(StarIronAstrolabeCommandRequest req)
    {
        if (_starIronAstrolabeEngine == null) return;
        switch (req.Kind)
        {
            case StarIronAstrolabeCommandKind.Spawn:
            {
                uint id = _starIronAstrolabeEngine.RegisterAstrolabe(
                    req.Position,
                    vernierTargetBearingRad: req.FloatA,
                    surveyRadiusMeters: req.FloatB,
                    surveyBand: req.Band,
                    initialCalibration01: 0.90f);
                if (id != 0u) _inspectedAstrolabeId = id;
                break;
            }
            case StarIronAstrolabeCommandKind.SetBearing:
                _starIronAstrolabeEngine.SetVernierTargetBearing(req.AstrolabeId, req.FloatA);
                break;
            case StarIronAstrolabeCommandKind.Calibrate:
                _starIronAstrolabeEngine.CalibrateGimbal(req.AstrolabeId, req.FloatA);
                break;
            case StarIronAstrolabeCommandKind.Ping:
                _starIronAstrolabeEngine.PulseSurveyPing(req.AstrolabeId, req.FloatA);
                break;
            case StarIronAstrolabeCommandKind.SetBand:
                _starIronAstrolabeEngine.SetSurveyBand(req.AstrolabeId, req.Band);
                break;
            case StarIronAstrolabeCommandKind.Reset:
                _starIronAstrolabeEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralAstrolabeAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureAstrolabeVisualRoot()
    {
        if (_starIronAstrolabeRoot == null)
        {
            _starIronAstrolabeRoot = new Node3D { Name = "StarIronAstrolabesRoot" };
            AddChild(_starIronAstrolabeRoot);
        }

        _astrolabePlinthMesh ??= BuildAstrolabePlinthArrayMesh();
        _astrolabeVernierRingMesh ??= BuildAstrolabeRingArrayMesh(majorRadius: 0.44f, tubeHalfW: 0.048f, tubeHalfH: 0.032f, segments: 16);
        _astrolabeInnerGimbalMesh ??= BuildAstrolabeRingArrayMesh(majorRadius: 0.34f, tubeHalfW: 0.032f, tubeHalfH: 0.024f, segments: 16);
        _astrolabeNeedleMesh ??= BuildAstrolabeNeedleArrayMesh();
        _astrolabeChordMesh ??= BuildAstrolabeChordArrayMesh(segments: 8);
    }

    private void EnsureAstrolabeNodeVisual(int idx)
    {
        if (_astrolabeNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"StarIronAstrolabe_{idx}" };
        _starIronAstrolabeRoot!.AddChild(nodeRoot);

        ShaderMaterial plinthMat = CreateAstrolabePlinthMaterial();
        ShaderMaterial vernierMat = CreateAstrolabeVernierMaterial();
        ShaderMaterial needleMat = CreateAstrolabeNeedleMaterial();
        _astrolabePlinthMaterials[idx] = plinthMat;
        _astrolabeVernierMaterials[idx] = vernierMat;
        _astrolabeNeedleMaterials[idx] = needleMat;

        var plinth = new MeshInstance3D
        {
            Name = "CarvedSlatePlinth",
            Mesh = _astrolabePlinthMesh,
            MaterialOverride = plinthMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        nodeRoot.AddChild(plinth);

        var vernier = new MeshInstance3D
        {
            Name = "RunicVernierRing",
            Mesh = _astrolabeVernierRingMesh,
            MaterialOverride = vernierMat,
            Position = new GVector3(0.0f, 1.32f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        nodeRoot.AddChild(vernier);

        var innerGimbal = new MeshInstance3D
        {
            Name = "InnerSurveyGimbal",
            Mesh = _astrolabeInnerGimbalMesh,
            MaterialOverride = vernierMat,
            Position = new GVector3(0.0f, 1.32f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        nodeRoot.AddChild(innerGimbal);

        var needle = new MeshInstance3D
        {
            Name = "StarIronNeedle",
            Mesh = _astrolabeNeedleMesh,
            MaterialOverride = needleMat,
            Position = new GVector3(0.0f, 1.32f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        nodeRoot.AddChild(needle);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 2.35f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 20,
            OutlineSize = 4,
            Modulate = new GColor(0.68f, 0.88f, 1.00f)
        };
        nodeRoot.AddChild(label);

        _astrolabeNodeRoots[idx] = nodeRoot;
        _astrolabePlinthMeshes[idx] = plinth;
        _astrolabeVernierMeshes[idx] = vernier;
        _astrolabeInnerGimbalMeshes[idx] = innerGimbal;
        _astrolabeNeedleMeshes[idx] = needle;
        _astrolabeLabels[idx] = label;
    }

    private void EnsureAstrolabeChordVisual(int chordIdx)
    {
        if (_astrolabeChordMeshes[chordIdx] != null) return;

        ShaderMaterial chordMat = CreateAstrolabeChordMaterial();
        _astrolabeChordMaterials[chordIdx] = chordMat;

        var chordMesh = new MeshInstance3D
        {
            Name = $"AstrolabeSurveyChord_{chordIdx}",
            Mesh = _astrolabeChordMesh,
            MaterialOverride = chordMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _starIronAstrolabeRoot!.AddChild(chordMesh);

        _astrolabeChordMeshes[chordIdx] = chordMesh;
    }

    private static GColor SelectAstrolabeStateTint(StarIronAstrolabeState state) => state switch
    {
        StarIronAstrolabeState.LeyDriftWarning => new GColor(0.98f, 0.40f, 0.24f),
        StarIronAstrolabeState.VeinLocked => new GColor(0.98f, 0.82f, 0.36f),
        StarIronAstrolabeState.SurveyPulsing => new GColor(0.42f, 0.94f, 1.00f),
        StarIronAstrolabeState.LodestoneDamped => new GColor(0.84f, 0.56f, 0.98f),
        StarIronAstrolabeState.VernierTracking => new GColor(0.58f, 0.86f, 1.00f),
        StarIronAstrolabeState.CalibratingGimbal => new GColor(0.76f, 0.72f, 0.52f),
        _ => new GColor(0.45f, 0.48f, 0.58f)
    };
}
