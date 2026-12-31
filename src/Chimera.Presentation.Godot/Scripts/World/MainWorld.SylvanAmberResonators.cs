using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreSylvanFrame = Chimera.Core.Physics.SylvanAmberResonatorSnapshotFrame;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="SylvanAmberResonatorEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> heartwood chime pillars, glowing amber resonator crystals,
/// and harmonic root-vein ward arcs with procedural bump-mapped <see cref="ShaderMaterial"/>s
/// (<c>cull_back</c>, <c>depth_draw_opaque</c>, <c>CastShadow = On</c>), displays per-pillar
/// <see cref="Label3D"/> ward telemetry, exposes an F3 debug line, and handles
/// <c>/amberres [status|spawn|tune|strike|infuse|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum SylvanAmberCommandKind : byte
    {
        Spawn = 0,
        Tune = 1,
        Strike = 2,
        Infuse = 3,
        Reset = 4
    }

    private readonly record struct SylvanAmberCommandRequest(
        SylvanAmberCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatA,
        float FloatB);

    private readonly object _sylvanAmberLock = new();
    private SylvanAmberResonatorEngine? _sylvanAmberEngine;
    private readonly SylvanAmberResonatorSnapshot _sylvanAmberFallbackSnapshot = new();
    private readonly ConcurrentQueue<SylvanAmberCommandRequest> _pendingSylvanAmberRequests = new();
    private bool _sylvanAmberInitialized;
    private uint _inspectedSylvanResonatorId = 1u;

    private Node3D? _sylvanAmberRoot;
    private ArrayMesh? _sylvanHeartwoodPillarMesh;
    private ArrayMesh? _sylvanAmberCrystalMesh;
    private ArrayMesh? _sylvanRootVeinArcMesh;

    private ShaderMaterial? _sylvanHeartwoodMaterial;
    private readonly ShaderMaterial?[] _sylvanCrystalMaterials = new ShaderMaterial?[SylvanAmberResonatorEngine.MaxResonators];
    private readonly ShaderMaterial?[] _sylvanWardArcMaterials = new ShaderMaterial?[SylvanAmberResonatorEngine.MaxWardArcs];

    private readonly Node3D?[] _sylvanNodeRoots = new Node3D?[SylvanAmberResonatorEngine.MaxResonators];
    private readonly MeshInstance3D?[] _sylvanPillarMeshes = new MeshInstance3D?[SylvanAmberResonatorEngine.MaxResonators];
    private readonly MeshInstance3D?[] _sylvanCrystalMeshes = new MeshInstance3D?[SylvanAmberResonatorEngine.MaxResonators];
    private readonly Label3D?[] _sylvanNodeLabels = new Label3D?[SylvanAmberResonatorEngine.MaxResonators];
    private readonly MeshInstance3D?[] _sylvanWardArcMeshes = new MeshInstance3D?[SylvanAmberResonatorEngine.MaxWardArcs];

    private ulong _lastSylvanLabelRefreshTick = ulong.MaxValue;
    private uint _lastSylvanInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<SylvanAmberResonatorSnapshot>? SylvanAmberResonatorSnapshotBuffer =>
        _sylvanAmberEngine?.SnapshotBuffer;

    public SylvanAmberResonatorSnapshot LatestSylvanAmberResonatorSnapshot =>
        _sylvanAmberEngine?.SnapshotBuffer.Current ?? _sylvanAmberFallbackSnapshot;

    public void InitializeSylvanAmberResonators()
    {
        SVector3 anchorA = ResolveProceduralSylvanAnchor(_shelterCenterPos.X - 7.5f, _shelterCenterPos.Z + 11.5f);
        SVector3 anchorB = ResolveProceduralSylvanAnchor(_shelterCenterPos.X - 2.0f, _shelterCenterPos.Z + 13.5f);
        SVector3 anchorC = ResolveProceduralSylvanAnchor(_shelterCenterPos.X - 5.0f, _shelterCenterPos.Z + 17.5f);

        lock (_sylvanAmberLock)
        {
            _sylvanAmberEngine ??= new SylvanAmberResonatorEngine();
            _sylvanAmberEngine.Reset();
            _sylvanAmberEngine.AttachFluxBus(_causalFluxBus);
            _sylvanAmberEngine.AttachUnifiedField(_unifiedPotentialField);

            uint idA = _sylvanAmberEngine.RegisterResonator(
                anchorA,
                initialSapReserve01: 0.94f,
                tuningForkFrequencyHz: 144.0f,
                wardRadiusMeters: 15.0f,
                harmonicBand: HeartwoodForkHarmonic.AmberAlto);

            _sylvanAmberEngine.RegisterResonator(
                anchorB,
                initialSapReserve01: 0.89f,
                tuningForkFrequencyHz: 216.0f,
                wardRadiusMeters: 15.0f,
                harmonicBand: HeartwoodForkHarmonic.AmberAlto);

            _sylvanAmberEngine.RegisterResonator(
                anchorC,
                initialSapReserve01: 0.91f,
                tuningForkFrequencyHz: 288.0f,
                wardRadiusMeters: 16.0f,
                harmonicBand: HeartwoodForkHarmonic.CanopyTenor);

            if (idA != 0u) _inspectedSylvanResonatorId = idA;

            _sylvanAmberEngine.Step(0UL, _voxelWorld, _causalFluxBus, _unifiedPotentialField);
            _sylvanAmberInitialized = true;
        }
    }

    public void StepSylvanAmberResonatorsOnWorker(ulong microTick)
    {
        if (!_sylvanAmberInitialized)
        {
            InitializeSylvanAmberResonators();
        }

        lock (_sylvanAmberLock)
        {
            if (_sylvanAmberEngine == null) return;

            while (_pendingSylvanAmberRequests.TryDequeue(out var req))
            {
                ApplySylvanAmberCommandLocked(req);
            }

            _sylvanAmberEngine.Step(microTick, _voxelWorld, _causalFluxBus, _unifiedPotentialField);
        }
    }

    public void RenderSylvanAmberResonators()
    {
        SylvanAmberResonatorSnapshot snap = LatestSylvanAmberResonatorSnapshot;
        if (!snap.Initialized) return;

        EnsureSylvanAmberVisualRoot();
        if (_sylvanAmberRoot == null ||
            _sylvanHeartwoodPillarMesh == null ||
            _sylvanAmberCrystalMesh == null ||
            _sylvanRootVeinArcMesh == null)
        {
            return;
        }

        _sylvanAmberRoot.Visible = !_isPaused && snap.NodeCount > 0;
        if (!_sylvanAmberRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * SylvanAmberResonatorEngine.FixedDeltaTime;
        bool refreshLabels = _lastSylvanLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastSylvanLabelRefreshTick >= 15UL ||
                             _lastSylvanInspectedRenderId != _inspectedSylvanResonatorId;
        if (refreshLabels)
        {
            _lastSylvanLabelRefreshTick = tick;
            _lastSylvanInspectedRenderId = _inspectedSylvanResonatorId;
        }

        for (int i = 0; i < SylvanAmberResonatorEngine.MaxResonators; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_sylvanNodeRoots[i] != null) _sylvanNodeRoots[i]!.Visible = false;
                continue;
            }

            ref readonly SylvanAmberResonatorNode node = ref snap.Nodes[i];
            EnsureSylvanAmberNodeVisual(i);

            Node3D nodeRoot = _sylvanNodeRoots[i]!;
            MeshInstance3D crystal = _sylvanCrystalMeshes[i]!;
            ShaderMaterial crystalMat = _sylvanCrystalMaterials[i]!;
            Label3D label = _sylvanNodeLabels[i]!;

            nodeRoot.Visible = true;
            nodeRoot.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            float bobOffset = 0.055f * node.HarmonicAmplitude01 *
                              MathF.Sin(snap.Frame.GlobalHeartwoodPhaseRad * 2.0f + (node.NodeId * 0.85f));
            float crystalYaw = (snap.Frame.GlobalHeartwoodPhaseRad * 0.75f) +
                               (node.HarmonicAmplitude01 * 0.45f * MathF.Sin(simTimeSec * 1.4f + node.NodeId));
            crystal.Position = new GVector3(0.0f, 1.38f + bobOffset, 0.0f);
            crystal.Rotation = new GVector3(0.08f * node.RootVeinCoupling01, crystalYaw, 0.0f);

            float crystalScale = 0.85f + (0.30f * node.HarmonicAmplitude01);
            crystal.Scale = new GVector3(crystalScale, crystalScale, crystalScale);

            GColor statusTint = SelectSylvanCrystalTint(node.Status);
            float glowEnergy = node.Status == SylvanResonatorStatus.SapDepleted
                ? 0.08f
                : 0.45f + (1.45f * node.HarmonicAmplitude01);
            crystalMat.SetShaderParameter(ApparatusUniforms.Get("u_amber_tint"), statusTint);
            crystalMat.SetShaderParameter(ApparatusUniforms.Get("u_glow_energy"), glowEnergy);
            crystalMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            if (refreshLabels)
            {
                string inspectTag = node.NodeId == _inspectedSylvanResonatorId ? " [INSPECTED]" : string.Empty;
                label.Text =
                    $"AMBER RESONATOR #{node.NodeId} [{node.Status}]{inspectTag}\n" +
                    $"Band={node.HarmonicBand} | Sap={node.AmberSapReserve01:P0} | Harmonic={node.HarmonicAmplitude01:P0}\n" +
                    $"RootWard={node.RootVeinCoupling01:P0} ({node.CoupledNeighborCount}) | FloraBoost={node.FloraVitalityBoost01:P0}\n" +
                    $"SporesPacified={node.TotalSporesPacifiedKg:F3}kg | TremorDamped={node.TotalTremorDampedImpulse:F1}";
            }
        }

        for (int a = 0; a < SylvanAmberResonatorEngine.MaxWardArcs; a++)
        {
            bool activeArc = a < snap.WardArcCount && snap.WardArcs[a].IsActive != 0;
            if (!activeArc)
            {
                if (_sylvanWardArcMeshes[a] != null) _sylvanWardArcMeshes[a]!.Visible = false;
                continue;
            }

            ref readonly SylvanAmberRootVeinArc arc = ref snap.WardArcs[a];
            EnsureSylvanWardArcVisual(a);

            MeshInstance3D arcMesh = _sylvanWardArcMeshes[a]!;
            ShaderMaterial arcMat = _sylvanWardArcMaterials[a]!;
            arcMesh.Visible = true;

            GVector3 origin = new GVector3(arc.Origin.X, arc.Origin.Y, arc.Origin.Z);
            GVector3 target = new GVector3(arc.TerminalPoint.X, arc.TerminalPoint.Y, arc.TerminalPoint.Z);
            GVector3 span = target - origin;
            float dist = span.Length();
            if (dist < 0.05f)
            {
                arcMesh.Visible = false;
                continue;
            }

            GVector3 dir = span / dist;
            GVector3 refUp = MathF.Abs(dir.Y) < 0.92f ? GVector3.Up : GVector3.Forward;
            GVector3 right = refUp.Cross(dir).Normalized();
            GVector3 up = dir.Cross(right).Normalized();

            float thickness = 0.075f + (0.095f * arc.CouplingStrength01);
            float archHeight = Math.Clamp(dist * 0.14f, 0.35f, 1.85f);
            var basis = new Basis(right * thickness, up * archHeight, dir * dist);
            arcMesh.Transform = new Transform3D(basis, origin);

            GColor arcTint = arc.HasStoneAttenuation
                ? new GColor(0.88f, 0.62f, 0.24f)
                : new GColor(0.56f, 0.94f, 0.42f);
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_vein_tint"), arcTint);
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_pulse_strength"), 0.35f + (1.15f * arc.CouplingStrength01));
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + arc.PhaseOffsetRad);
        }
    }

    public string GetSylvanAmberResonatorsDebugLine()
    {
        SylvanAmberResonatorSnapshot snap = LatestSylvanAmberResonatorSnapshot;
        if (!snap.Initialized) return "Sylvan Amber Resonators: Offline";
        CoreSylvanFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Sylvan Amber Resonators: {f.ActiveResonatorCount} (Arcs:{f.ActiveWardArcCount} Ward:{f.WardCoupledCount} Tremor:{f.TremorDampingCount} Spore:{f.SporePacifyingCount}) | " +
            $"Sap={f.MeanAmberSapReserve01:P0} | Harm={f.MeanHarmonicAmplitude01:P0} | Flora={f.MeanFloraVitalityBoost01:P0} | " +
            $"Pacified={f.TotalSporesPacifiedKg:F3}kg | Damped={f.TotalTremorDampedImpulse:F1} [/amberres]");
    }

    public bool HandleSylvanAmberResonatorCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#f5cf6e]{GetSylvanAmberResonatorsDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralSylvanAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z + 2.5f)
                    : ResolveProceduralSylvanAnchor(_shelterCenterPos.X - 5.0f, _shelterCenterPos.Z + 12.0f);
                float pitch = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedPitch)
                    ? parsedPitch
                    : SylvanAmberResonatorEngine.DefaultTuningForkFrequencyHz;
                float radius = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedRadius)
                    ? parsedRadius
                    : SylvanAmberResonatorEngine.DefaultWardRadiusMeters;
                _pendingSylvanAmberRequests.Enqueue(new SylvanAmberCommandRequest(
                    SylvanAmberCommandKind.Spawn, 0u, p, pitch, radius));
                _commandChat?.AddLogMessage($"[color=#9ef57e]Queued heartwood amber resonator spawn (pitch={pitch:F0}, ward={radius:F1}m).[/color]");
                return true;
            }

            case "tune":
            {
                uint tid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedSylvanResonatorId;
                float targetPitch = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedPitch)
                    ? parsedPitch
                    : 216.0f;
                _pendingSylvanAmberRequests.Enqueue(new SylvanAmberCommandRequest(
                    SylvanAmberCommandKind.Tune, tid, SVector3.Zero, targetPitch, 0.0f));
                _commandChat?.AddLogMessage($"[color=#9ef57e]Queued heartwood fork tuning (pitch={targetPitch:F0}) for resonator #{tid}.[/color]");
                return true;
            }

            case "strike":
            {
                uint sid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedSylvanResonatorId;
                _pendingSylvanAmberRequests.Enqueue(new SylvanAmberCommandRequest(
                    SylvanAmberCommandKind.Strike, sid, SVector3.Zero, 0.45f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#9ef57e]Queued heartwood tuning fork chime strike on resonator #{sid}.[/color]");
                return true;
            }

            case "infuse":
            {
                uint iid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedSylvanResonatorId;
                float delta = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSap)
                    ? parsedSap
                    : 0.45f;
                _pendingSylvanAmberRequests.Enqueue(new SylvanAmberCommandRequest(
                    SylvanAmberCommandKind.Infuse, iid, SVector3.Zero, delta, 0.0f));
                _commandChat?.AddLogMessage($"[color=#f5cf6e]Queued amber-sap infusion (+{delta:P0}) for resonator #{iid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedSylvanResonatorId;
                _inspectedSylvanResonatorId = targetId;
                SylvanAmberResonatorSnapshot snap = LatestSylvanAmberResonatorSnapshot;
                if (TryFindResonatorInSnapshot(snap, targetId, out SylvanAmberResonatorNode node))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#f5cf6e]Resonator #{node.NodeId} [{node.Status}] Band={node.HarmonicBand} | " +
                        $"Sap={node.AmberSapReserve01:P0} (Decay={node.AmberSapDecayRatePerSec * 60.0f:F3}/min) | " +
                        $"Harmonic={node.HarmonicAmplitude01:P0} | Coupling={node.RootVeinCoupling01:P0} ({node.CoupledNeighborCount} arcs) | " +
                        $"FloraBoost={node.FloraVitalityBoost01:P0} | SporesPacified={node.TotalSporesPacifiedKg:F3}kg | " +
                        $"TremorDamped={node.TotalTremorDampedImpulse:F2}[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Sylvan amber resonator #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingSylvanAmberRequests.Enqueue(new SylvanAmberCommandRequest(
                    SylvanAmberCommandKind.Reset, 0u, SVector3.Zero, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued sylvan amber resonators reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /amberres [status|spawn [pitch] [ward_m]|tune [id] [pitch]|strike [id]|infuse [id] [amount]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindResonatorInSnapshot(
        SylvanAmberResonatorSnapshot snap,
        uint nodeId,
        out SylvanAmberResonatorNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.NodeCount, snap.Nodes.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Nodes[i].IsActive != 0 && snap.Nodes[i].NodeId == nodeId)
                {
                    found = snap.Nodes[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplySylvanAmberCommandLocked(SylvanAmberCommandRequest req)
    {
        if (_sylvanAmberEngine == null) return;
        switch (req.Kind)
        {
            case SylvanAmberCommandKind.Spawn:
            {
                uint id = _sylvanAmberEngine.RegisterResonator(
                    req.Position,
                    initialSapReserve01: 0.95f,
                    tuningForkFrequencyHz: req.FloatA,
                    wardRadiusMeters: req.FloatB,
                    harmonicBand: SylvanAmberResonatorEngine.ClassifyHarmonicBand(req.FloatA));
                if (id != 0u) _inspectedSylvanResonatorId = id;
                break;
            }
            case SylvanAmberCommandKind.Tune:
                _sylvanAmberEngine.TryTuneFork(req.NodeId, req.FloatA);
                break;
            case SylvanAmberCommandKind.Strike:
                _sylvanAmberEngine.TryStrikeTuningFork(req.NodeId, req.FloatA);
                break;
            case SylvanAmberCommandKind.Infuse:
                _sylvanAmberEngine.TryInfuseAmberSap(req.NodeId, req.FloatA);
                break;
            case SylvanAmberCommandKind.Reset:
                _sylvanAmberEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralSylvanAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureSylvanAmberVisualRoot()
    {
        if (_sylvanAmberRoot == null)
        {
            _sylvanAmberRoot = new Node3D { Name = "SylvanAmberResonatorsRoot" };
            AddChild(_sylvanAmberRoot);
        }

        _sylvanHeartwoodPillarMesh ??= BuildSylvanHeartwoodPillarArrayMesh(0.28f, 1.05f, 8);
        _sylvanAmberCrystalMesh ??= BuildSylvanAmberCrystalArrayMesh(0.20f, 0.36f, 6);
        _sylvanRootVeinArcMesh ??= BuildSylvanRootVeinArcArrayMesh(segments: 10);
        _sylvanHeartwoodMaterial ??= CreateSylvanHeartwoodBarkMaterial();
    }

    private void EnsureSylvanAmberNodeVisual(int idx)
    {
        if (_sylvanNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"SylvanAmberNode_{idx}" };
        _sylvanAmberRoot!.AddChild(nodeRoot);

        var pillar = new MeshInstance3D
        {
            Name = "HeartwoodChimePillar",
            Mesh = _sylvanHeartwoodPillarMesh,
            MaterialOverride = _sylvanHeartwoodMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        nodeRoot.AddChild(pillar);

        ShaderMaterial crystalMat = CreateSylvanAmberCrystalMaterial();
        _sylvanCrystalMaterials[idx] = crystalMat;

        var crystal = new MeshInstance3D
        {
            Name = "AmberResonatorCrystal",
            Mesh = _sylvanAmberCrystalMesh,
            MaterialOverride = crystalMat,
            Position = new GVector3(0.0f, 1.38f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        nodeRoot.AddChild(crystal);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 2.25f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 22,
            OutlineSize = 4,
            Modulate = new GColor(0.98f, 0.86f, 0.50f)
        };
        nodeRoot.AddChild(label);

        _sylvanNodeRoots[idx] = nodeRoot;
        _sylvanPillarMeshes[idx] = pillar;
        _sylvanCrystalMeshes[idx] = crystal;
        _sylvanNodeLabels[idx] = label;
    }

    private void EnsureSylvanWardArcVisual(int arcIdx)
    {
        if (_sylvanWardArcMeshes[arcIdx] != null) return;

        ShaderMaterial arcMat = CreateSylvanRootVeinArcMaterial();
        _sylvanWardArcMaterials[arcIdx] = arcMat;

        var arcMesh = new MeshInstance3D
        {
            Name = $"SylvanRootVeinWardArc_{arcIdx}",
            Mesh = _sylvanRootVeinArcMesh,
            MaterialOverride = arcMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _sylvanAmberRoot!.AddChild(arcMesh);

        _sylvanWardArcMeshes[arcIdx] = arcMesh;
    }

    private static GColor SelectSylvanCrystalTint(SylvanResonatorStatus status) => status switch
    {
        SylvanResonatorStatus.WardCoupled => new GColor(0.86f, 0.96f, 0.42f),
        SylvanResonatorStatus.TremorDamping => new GColor(1.00f, 0.62f, 0.24f),
        SylvanResonatorStatus.SporePacifying => new GColor(0.58f, 0.96f, 0.68f),
        SylvanResonatorStatus.SapResonating => new GColor(1.00f, 0.80f, 0.28f),
        SylvanResonatorStatus.SapDepleted => new GColor(0.42f, 0.34f, 0.26f),
        _ => new GColor(0.88f, 0.68f, 0.30f)
    };

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateSylvanHeartwoodBarkMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float heartwood_bark_h(vec3 p, vec2 uv) {
                        float furrow = 0.5 + 0.5 * cos(atan(p.z, p.x) * 8.0 + sin(p.y * 5.5) * 0.9);
                        float grain = 0.5 + 0.5 * sin(uv.x * 48.0 + cos(p.y * 28.0) * 1.6);
                        float fine_pore = 0.22 * sin(p.y * 120.0) * cos((p.x + p.z) * 110.0);
                        float rune_band = exp(-abs(p.y - 0.62) * 26.0) * (0.5 + 0.5 * sin(uv.x * 32.0));
                        return furrow * 0.45 + grain * 0.35 + fine_pore + rune_band * 0.28;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = heartwood_bark_h(v_local_pos, v_uv);
                        float hx = heartwood_bark_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = heartwood_bark_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        vec3 shadow_bark = vec3(0.16, 0.11, 0.14);
                        vec3 warm_heartwood = vec3(0.48, 0.31, 0.18);
                        float rune_glow = exp(-abs(v_local_pos.y - 0.62) * 26.0) * smoothstep(0.45, 0.95, h0);
                        ALBEDO = mix(shadow_bark, warm_heartwood, smoothstep(0.18, 0.92, h0));
                        ROUGHNESS = mix(0.86, 0.56, smoothstep(0.25, 0.90, h0));
                        SPECULAR = 0.24;
                        EMISSION = vec3(0.64, 0.44, 0.12) * rune_glow * 0.45;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateSylvanAmberCrystalMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_amber_tint : source_color = vec4(1.0, 0.78, 0.28, 1.0);
                    uniform float u_glow_energy = 1.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float amber_inclusion_h(vec3 p, vec2 uv) {
                        float striation = 0.5 + 0.5 * sin(p.y * 42.0 + (p.x - p.z) * 18.0);
                        float bubble = 0.35 * sin(p.x * 85.0) * cos(p.y * 78.0) * sin(p.z * 92.0);
                        float facet_rib = 0.25 * cos(uv.x * 37.699);
                        return striation * 0.48 + bubble + facet_rib;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = amber_inclusion_h(v_local_pos, v_uv);
                        float hx = amber_inclusion_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = amber_inclusion_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 deep_resin = u_amber_tint.rgb * vec3(0.36, 0.22, 0.14);
                        vec3 bright_amber = u_amber_tint.rgb * vec3(1.18, 1.06, 0.82);
                        float pulse = 0.86 + 0.14 * sin(u_sim_time * 3.2 + v_local_pos.y * 6.0);
                        ALBEDO = mix(deep_resin, bright_amber, smoothstep(0.16, 0.88, h0));
                        ROUGHNESS = mix(0.28, 0.10, smoothstep(0.2, 0.9, h0));
                        SPECULAR = 0.65;
                        EMISSION = mix(deep_resin, bright_amber, 0.72) * u_glow_energy * pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateSylvanRootVeinArcMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_vein_tint : source_color = vec4(0.56, 0.94, 0.42, 1.0);
                    uniform float u_pulse_strength = 0.85;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float root_vein_h(vec3 p, vec2 uv) {
                        float twist = 0.5 + 0.5 * cos(uv.x * 25.1327 + uv.y * 18.0);
                        float fiber = 0.30 * sin(uv.y * 95.0) * cos(uv.x * 64.0);
                        float knot = 0.22 * sin((p.x + p.z) * 52.0);
                        return twist * 0.52 + fiber + knot;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = root_vein_h(v_local_pos, v_uv);
                        float hx = root_vein_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = root_vein_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 moss_bark = vec3(0.14, 0.22, 0.16);
                        vec3 sap_vein = u_vein_tint.rgb * vec3(1.10, 1.08, 0.86);
                        float flow = 0.55 + 0.45 * sin(v_uv.y * 18.8495 - u_sim_time * 3.8);
                        ALBEDO = mix(moss_bark, sap_vein, smoothstep(0.28, 0.88, h0));
                        ROUGHNESS = mix(0.72, 0.34, smoothstep(0.3, 0.9, h0));
                        SPECULAR = 0.36;
                        EMISSION = sap_vein * u_pulse_strength * flow * smoothstep(0.32, 0.90, h0);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound Geometry Builders (Law IV Strict Godot CW Winding)
    // =========================================================================

    private static ArrayMesh BuildSylvanHeartwoodPillarArrayMesh(float radius, float shaftHeight, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var botCenter = new GVector3(0.0f, 0.0f, 0.0f);
        var capCenter = new GVector3(0.0f, shaftHeight, 0.0f);

        // Main tapered heartwood shaft
        for (int i = 0; i < segments; i++)
        {
            float u0 = i / (float)segments;
            float u1 = (i + 1) / (float)segments;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var b0 = new GVector3(MathF.Cos(a0) * radius * 1.15f, 0.0f, MathF.Sin(a0) * radius * 1.15f);
            var b1 = new GVector3(MathF.Cos(a1) * radius * 1.15f, 0.0f, MathF.Sin(a1) * radius * 1.15f);
            var t0 = new GVector3(MathF.Cos(a0) * radius * 0.78f, shaftHeight, MathF.Sin(a0) * radius * 0.78f);
            var t1 = new GVector3(MathF.Cos(a1) * radius * 0.78f, shaftHeight, MathF.Sin(a1) * radius * 0.78f);
            var sideNormal = new GVector3(MathF.Cos(mid), 0.16f, MathF.Sin(mid)).Normalized();

            AddSylvanCwQuad(
                st,
                b0, new GVector2(u0, 0.0f),
                t0, new GVector2(u0, 1.0f),
                t1, new GVector2(u1, 1.0f),
                b1, new GVector2(u1, 0.0f),
                sideNormal);

            AddSylvanCwTriangle(
                st,
                capCenter, new GVector2(0.5f, 0.5f),
                t0, new GVector2(u0, 1.0f),
                t1, new GVector2(u1, 1.0f),
                GVector3.Up);

            AddSylvanCwTriangle(
                st,
                botCenter, new GVector2(0.5f, 0.5f),
                b1, new GVector2(u1, 0.0f),
                b0, new GVector2(u0, 0.0f),
                GVector3.Down);
        }

        // Twin carved heartwood tuning fork tines flanking the suspended amber crystal
        float tineBaseY = shaftHeight * 0.92f;
        float tineTopY = shaftHeight + 0.62f;
        AddSylvanCwBoxTine(st, new GVector3(-radius * 0.96f, tineBaseY, -0.055f), new GVector3(-radius * 0.64f, tineTopY, 0.055f));
        AddSylvanCwBoxTine(st, new GVector3(radius * 0.64f, tineBaseY, -0.055f), new GVector3(radius * 0.96f, tineTopY, 0.055f));

        return st.Commit();
    }

    private static ArrayMesh BuildSylvanAmberCrystalArrayMesh(float radius, float halfHeight, int facets)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var apex = new GVector3(0.0f, halfHeight, 0.0f);
        var nadir = new GVector3(0.0f, -halfHeight * 0.80f, 0.0f);

        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var p0 = new GVector3(MathF.Cos(a0) * radius, 0.0f, MathF.Sin(a0) * radius);
            var p1 = new GVector3(MathF.Cos(a1) * radius, 0.0f, MathF.Sin(a1) * radius);

            var upperNormal = new GVector3(MathF.Cos(mid), 0.45f, MathF.Sin(mid)).Normalized();
            var lowerNormal = new GVector3(MathF.Cos(mid), -0.52f, MathF.Sin(mid)).Normalized();

            AddSylvanCwTriangle(
                st,
                apex, new GVector2(0.5f * (u0 + u1), 1.0f),
                p0, new GVector2(u0, 0.5f),
                p1, new GVector2(u1, 0.5f),
                upperNormal);

            AddSylvanCwTriangle(
                st,
                nadir, new GVector2(0.5f * (u0 + u1), 0.0f),
                p1, new GVector2(u1, 0.5f),
                p0, new GVector2(u0, 0.5f),
                lowerNormal);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildSylvanRootVeinArcArrayMesh(int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 4;
        for (int s = 0; s < segments; s++)
        {
            float t0 = s / (float)segments;
            float t1 = (s + 1) / (float)segments;

            float y0 = MathF.Sin(t0 * MathF.PI);
            float y1 = MathF.Sin(t1 * MathF.PI);
            float r0 = 0.65f + (0.35f * MathF.Sin(t0 * MathF.PI));
            float r1 = 0.65f + (0.35f * MathF.Sin(t1 * MathF.PI));

            for (int i = 0; i < sides; i++)
            {
                float u0 = i / (float)sides;
                float u1 = (i + 1) / (float)sides;
                float a0 = u0 * MathF.Tau + (MathF.PI * 0.25f);
                float a1 = u1 * MathF.Tau + (MathF.PI * 0.25f);
                float mid = (a0 + a1) * 0.5f;

                var v0 = new GVector3(MathF.Cos(a0) * r0, y0 + (MathF.Sin(a0) * r0), t0);
                var v1 = new GVector3(MathF.Cos(a1) * r0, y0 + (MathF.Sin(a1) * r0), t0);
                var v2 = new GVector3(MathF.Cos(a1) * r1, y1 + (MathF.Sin(a1) * r1), t1);
                var v3 = new GVector3(MathF.Cos(a0) * r1, y1 + (MathF.Sin(a0) * r1), t1);
                var outward = new GVector3(MathF.Cos(mid), MathF.Sin(mid), 0.0f).Normalized();

                AddSylvanCwQuad(
                    st,
                    v0, new GVector2(u0, t0),
                    v1, new GVector2(u1, t0),
                    v2, new GVector2(u1, t1),
                    v3, new GVector2(u0, t1),
                    outward);
            }
        }

        return st.Commit();
    }

    private static void AddSylvanCwBoxTine(SurfaceTool st, GVector3 min, GVector3 max)
    {
        var p000 = new GVector3(min.X, min.Y, min.Z);
        var p100 = new GVector3(max.X, min.Y, min.Z);
        var p110 = new GVector3(max.X, max.Y, min.Z);
        var p010 = new GVector3(min.X, max.Y, min.Z);
        var p001 = new GVector3(min.X, min.Y, max.Z);
        var p101 = new GVector3(max.X, min.Y, max.Z);
        var p111 = new GVector3(max.X, max.Y, max.Z);
        var p011 = new GVector3(min.X, max.Y, max.Z);

        var uv00 = new GVector2(0.0f, 0.0f);
        var uv10 = new GVector2(1.0f, 0.0f);
        var uv11 = new GVector2(1.0f, 1.0f);
        var uv01 = new GVector2(0.0f, 1.0f);

        AddSylvanCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddSylvanCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddSylvanCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddSylvanCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddSylvanCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddSylvanCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddSylvanCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddSylvanCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddSylvanCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddSylvanCwTriangle(
        SurfaceTool st,
        GVector3 a, GVector2 uva,
        GVector3 b, GVector2 uvb,
        GVector3 c, GVector2 uvc,
        GVector3 outwardNormal)
    {
        // Strict Godot CW front-face winding: (b - a).Cross(c - a).Dot(outwardNormal) < 0
        bool isCw = (b - a).Cross(c - a).Dot(outwardNormal) < 0.0f;
        st.SetNormal(outwardNormal);
        st.SetUV(uva);
        st.AddVertex(a);

        st.SetNormal(outwardNormal);
        st.SetUV(isCw ? uvb : uvc);
        st.AddVertex(isCw ? b : c);

        st.SetNormal(outwardNormal);
        st.SetUV(isCw ? uvc : uvb);
        st.AddVertex(isCw ? c : b);
    }
}
