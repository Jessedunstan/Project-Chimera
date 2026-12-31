using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CorePrismFrame = Chimera.Core.Physics.ObsidianPrismGateSnapshotFrame;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="ObsidianPrismGateEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> faceted obsidian prism archways, glowing dwarven runic
/// seal locks, shimmering cavern light-barrier planes, and inter-gate refraction beams using
/// procedural bump-mapped <see cref="ShaderMaterial"/>s (<c>cull_back</c>,
/// <c>depth_draw_opaque</c>, <c>CastShadow = On</c>), displays per-gate <see cref="Label3D"/>
/// telemetry, exposes an F3 debug line, and handles
/// <c>/prismgate [status|spawn|seal|unseal|attune|pulse|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum ObsidianPrismCommandKind : byte
    {
        Spawn = 0,
        Seal = 1,
        Unseal = 2,
        Attune = 3,
        Pulse = 4,
        Reset = 5
    }

    private readonly record struct ObsidianPrismCommandRequest(
        ObsidianPrismCommandKind Kind,
        uint GateId,
        SVector3 Position,
        float FloatA,
        float FloatB);

    private readonly object _obsidianPrismLock = new();
    private ObsidianPrismGateEngine? _obsidianPrismEngine;
    private readonly ObsidianPrismGateSnapshot _obsidianPrismFallbackSnapshot = new();
    private readonly ConcurrentQueue<ObsidianPrismCommandRequest> _pendingObsidianPrismRequests = new();
    private bool _obsidianPrismInitialized;
    private uint _inspectedObsidianGateId = 1u;

    private Node3D? _obsidianPrismRoot;
    private ArrayMesh? _obsidianArchwayMesh;
    private ArrayMesh? _obsidianRuneSealMesh;
    private ArrayMesh? _obsidianLightBarrierMesh;
    private ArrayMesh? _obsidianRefractionBeamMesh;

    private ShaderMaterial? _obsidianArchwayMaterial;
    private readonly ShaderMaterial?[] _obsidianRuneSealMaterials = new ShaderMaterial?[ObsidianPrismGateEngine.MaxGates];
    private readonly ShaderMaterial?[] _obsidianBarrierMaterials = new ShaderMaterial?[ObsidianPrismGateEngine.MaxGates];
    private readonly ShaderMaterial?[] _obsidianBeamMaterials = new ShaderMaterial?[ObsidianPrismGateEngine.MaxRefractionBeams];

    private readonly Node3D?[] _obsidianGateRoots = new Node3D?[ObsidianPrismGateEngine.MaxGates];
    private readonly MeshInstance3D?[] _obsidianArchwayMeshes = new MeshInstance3D?[ObsidianPrismGateEngine.MaxGates];
    private readonly MeshInstance3D?[] _obsidianRuneSealMeshes = new MeshInstance3D?[ObsidianPrismGateEngine.MaxGates];
    private readonly MeshInstance3D?[] _obsidianBarrierMeshes = new MeshInstance3D?[ObsidianPrismGateEngine.MaxGates];
    private readonly Label3D?[] _obsidianGateLabels = new Label3D?[ObsidianPrismGateEngine.MaxGates];
    private readonly MeshInstance3D?[] _obsidianBeamMeshes = new MeshInstance3D?[ObsidianPrismGateEngine.MaxRefractionBeams];

    private ulong _lastObsidianLabelRefreshTick = ulong.MaxValue;
    private uint _lastObsidianInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<ObsidianPrismGateSnapshot>? ObsidianPrismGateSnapshotBuffer =>
        _obsidianPrismEngine?.SnapshotBuffer;

    public ObsidianPrismGateSnapshot LatestObsidianPrismGateSnapshot =>
        _obsidianPrismEngine?.SnapshotBuffer.Current ?? _obsidianPrismFallbackSnapshot;

    public void InitializeObsidianPrismGates()
    {
        SVector3 anchorA = ResolveProceduralObsidianAnchor(_shelterCenterPos.X + 8.5f, _shelterCenterPos.Z + 10.5f);
        SVector3 anchorB = ResolveProceduralObsidianAnchor(_shelterCenterPos.X + 14.5f, _shelterCenterPos.Z + 13.0f);

        lock (_obsidianPrismLock)
        {
            _obsidianPrismEngine ??= new ObsidianPrismGateEngine();
            _obsidianPrismEngine.Reset();
            _obsidianPrismEngine.AttachFluxBus(_causalFluxBus);
            _obsidianPrismEngine.AttachUnifiedField(_unifiedPotentialField);

            uint idA = _obsidianPrismEngine.RegisterGate(
                anchorA,
                facingYawRad: 0.25f,
                apertureWidthMeters: 2.6f,
                apertureHeightMeters: 3.2f,
                runeSealThreshold01: 0.56f,
                initialCharge01: 0.90f,
                wardRadiusMeters: 15.0f,
                runeBand: PrismRuneHarmonic.AetherRefract);

            _obsidianPrismEngine.RegisterGate(
                anchorB,
                facingYawRad: -0.35f,
                apertureWidthMeters: 2.6f,
                apertureHeightMeters: 3.2f,
                runeSealThreshold01: 0.56f,
                initialCharge01: 0.86f,
                wardRadiusMeters: 15.0f,
                runeBand: PrismRuneHarmonic.CrystallineWard);

            if (idA != 0u) _inspectedObsidianGateId = idA;

            _obsidianPrismEngine.Step(0UL, _voxelWorld, _unifiedPotentialField, _causalFluxBus);
            _obsidianPrismInitialized = true;
        }
    }

    public void StepObsidianPrismGatesOnWorker(ulong microTick)
    {
        if (!_obsidianPrismInitialized)
        {
            InitializeObsidianPrismGates();
        }

        lock (_obsidianPrismLock)
        {
            if (_obsidianPrismEngine == null) return;

            while (_pendingObsidianPrismRequests.TryDequeue(out var req))
            {
                ApplyObsidianPrismCommandLocked(req);
            }

            _obsidianPrismEngine.Step(microTick, _voxelWorld, _unifiedPotentialField, _causalFluxBus);
        }
    }

    public void RenderObsidianPrismGates()
    {
        ObsidianPrismGateSnapshot snap = LatestObsidianPrismGateSnapshot;
        if (!snap.Initialized) return;

        EnsureObsidianPrismVisualRoot();
        if (_obsidianPrismRoot == null ||
            _obsidianArchwayMesh == null ||
            _obsidianRuneSealMesh == null ||
            _obsidianLightBarrierMesh == null ||
            _obsidianRefractionBeamMesh == null)
        {
            return;
        }

        _obsidianPrismRoot.Visible = !_isPaused && snap.GateCount > 0;
        if (!_obsidianPrismRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * ObsidianPrismGateEngine.FixedDeltaTime;
        bool refreshLabels = _lastObsidianLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastObsidianLabelRefreshTick >= 15UL ||
                             _lastObsidianInspectedRenderId != _inspectedObsidianGateId;
        if (refreshLabels)
        {
            _lastObsidianLabelRefreshTick = tick;
            _lastObsidianInspectedRenderId = _inspectedObsidianGateId;
        }

        for (int i = 0; i < ObsidianPrismGateEngine.MaxGates; i++)
        {
            bool active = i < snap.GateCount && snap.Gates[i].IsActive != 0;
            if (!active)
            {
                if (_obsidianGateRoots[i] != null) _obsidianGateRoots[i]!.Visible = false;
                continue;
            }

            ref readonly ObsidianPrismGateNode gate = ref snap.Gates[i];
            EnsureObsidianPrismGateVisual(i);

            Node3D gateRoot = _obsidianGateRoots[i]!;
            MeshInstance3D archway = _obsidianArchwayMeshes[i]!;
            MeshInstance3D runeSeal = _obsidianRuneSealMeshes[i]!;
            MeshInstance3D barrier = _obsidianBarrierMeshes[i]!;
            ShaderMaterial sealMat = _obsidianRuneSealMaterials[i]!;
            ShaderMaterial barrierMat = _obsidianBarrierMaterials[i]!;
            Label3D label = _obsidianGateLabels[i]!;

            gateRoot.Visible = true;
            gateRoot.GlobalPosition = new GVector3(gate.Position.X, gate.Position.Y, gate.Position.Z);
            gateRoot.Rotation = new GVector3(0.0f, gate.FacingYawRad, 0.0f);

            float widthScale = gate.ApertureWidthMeters / ObsidianPrismGateEngine.DefaultApertureWidthMeters;
            float heightScale = gate.ApertureHeightMeters / ObsidianPrismGateEngine.DefaultApertureHeightMeters;
            archway.Scale = new GVector3(widthScale, heightScale, 1.0f);

            // Glowing runic seal lock rotates smoothly when attuned/locked
            float sealSpin = gate.IsRuneSealLocked != 0
                ? (snap.Frame.GlobalPrismPhaseRad * 1.4f) + (gate.GateId * 0.55f)
                : MathF.Sin(simTimeSec * 0.8f + gate.GateId) * 0.18f;
            float sealHover = 0.03f * gate.PrismRefractionGain01 * MathF.Sin(simTimeSec * 2.4f + gate.GateId);
            runeSeal.Position = new GVector3(0.0f, gate.ApertureHeightMeters * 0.84f + sealHover, 0.0f);
            runeSeal.Rotation = new GVector3(0.0f, 0.0f, sealSpin);
            float sealScale = 0.82f + (0.28f * gate.RuneSealCharge01);
            runeSeal.Scale = new GVector3(sealScale, sealScale, sealScale);

            GColor sealTint = SelectObsidianSealTint(gate.SealState);
            float sealGlow = gate.SealState == ObsidianGateSealState.UnsealedDormant
                ? 0.14f
                : 0.48f + (1.55f * gate.RuneSealCharge01);
            sealMat.SetShaderParameter(ApparatusUniforms.Get("u_seal_tint"), sealTint);
            sealMat.SetShaderParameter(ApparatusUniforms.Get("u_glow_energy"), sealGlow);
            sealMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            // Shimmering cavern light-barrier plane inside archway aperture
            bool showBarrier = gate.IsBarrierEngaged != 0 && gate.LightBarrierIntegrity01 > 0.04f;
            barrier.Visible = showBarrier;
            if (showBarrier)
            {
                float insetW = MathF.Max(0.8f, gate.ApertureWidthMeters - 0.54f);
                float insetH = MathF.Max(1.0f, gate.ApertureHeightMeters - 0.42f);
                barrier.Position = new GVector3(0.0f, 0.14f, 0.0f);
                barrier.Scale = new GVector3(insetW, insetH, 1.0f);

                GColor barrierTint = gate.IsDeterringIntrusion
                    ? new GColor(0.92f, 0.46f, 0.98f)
                    : new GColor(0.44f, 0.82f, 1.00f);
                barrierMat.SetShaderParameter(ApparatusUniforms.Get("u_barrier_tint"), barrierTint);
                barrierMat.SetShaderParameter(ApparatusUniforms.Get("u_barrier_integrity"), gate.LightBarrierIntegrity01);
                barrierMat.SetShaderParameter(ApparatusUniforms.Get("u_mist_atten"), gate.ShadowMistAttenuation01);
                barrierMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (gate.GateId * 0.65f));
            }

            if (refreshLabels)
            {
                string inspectTag = gate.GateId == _inspectedObsidianGateId ? " [INSPECTED]" : string.Empty;
                string lockTag = gate.IsRuneSealLocked != 0 ? "LOCKED" : "UNSEALED";
                label.Position = new GVector3(0.0f, gate.ApertureHeightMeters + 0.95f, 0.0f);
                label.Text =
                    $"OBSIDIAN PRISM GATE #{gate.GateId} [{gate.SealState} | {lockTag}]{inspectTag}\n" +
                    $"Band={gate.RuneBand} | Index={gate.FacetedRefractionIndex:F2} | Refract={gate.PrismRefractionGain01:P0}\n" +
                    $"RuneSeal={gate.RuneSealCharge01:P0}/{gate.RuneSealThreshold01:P0} | MistAtten={gate.ShadowMistAttenuation01:P0}\n" +
                    $"WardBarrier={gate.LightBarrierIntegrity01:P0} | Deterred={gate.TotalDeterrenceImpulseNs:F1}Ns | MistCleared={gate.TotalMistClearedKg:F3}kg";
            }
        }

        for (int b = 0; b < ObsidianPrismGateEngine.MaxRefractionBeams; b++)
        {
            bool activeBeam = b < snap.BeamCount && snap.Beams[b].IsActive != 0;
            if (!activeBeam)
            {
                if (_obsidianBeamMeshes[b] != null) _obsidianBeamMeshes[b]!.Visible = false;
                continue;
            }

            ref readonly ObsidianPrismRefractionBeam beam = ref snap.Beams[b];
            EnsureObsidianBeamVisual(b);

            MeshInstance3D beamMesh = _obsidianBeamMeshes[b]!;
            ShaderMaterial beamMat = _obsidianBeamMaterials[b]!;
            beamMesh.Visible = true;

            GVector3 origin = new GVector3(beam.Origin.X, beam.Origin.Y, beam.Origin.Z);
            GVector3 target = new GVector3(beam.TerminalPoint.X, beam.TerminalPoint.Y, beam.TerminalPoint.Z);
            GVector3 span = target - origin;
            float dist = span.Length();
            if (dist < 0.05f)
            {
                beamMesh.Visible = false;
                continue;
            }

            GVector3 dir = span / dist;
            GVector3 refUp = MathF.Abs(dir.Y) < 0.92f ? GVector3.Up : GVector3.Forward;
            GVector3 right = refUp.Cross(dir).Normalized();
            GVector3 up = dir.Cross(right).Normalized();

            float thickness = 0.045f + (0.065f * beam.RefractionClarity01);
            var basis = new Basis(right * thickness, up * thickness, dir * dist);
            beamMesh.Transform = new Transform3D(basis, origin);

            GColor beamTint = beam.HasTerrainOcclusion
                ? new GColor(0.68f, 0.40f, 0.92f)
                : new GColor(0.52f, 0.88f, 1.00f);
            beamMat.SetShaderParameter(ApparatusUniforms.Get("u_beam_tint"), beamTint);
            beamMat.SetShaderParameter(ApparatusUniforms.Get("u_clarity"), 0.35f + (1.20f * beam.RefractionClarity01));
            beamMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + beam.PhaseOffsetRad);
        }
    }

    public string GetObsidianPrismGatesDebugLine()
    {
        ObsidianPrismGateSnapshot snap = LatestObsidianPrismGateSnapshot;
        if (!snap.Initialized) return "Obsidian Prism Gates: Offline";
        CorePrismFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Obsidian Prism Gates: {f.ActiveGateCount} (Beams:{f.ActiveRefractionBeamCount} Locked:{f.LockedGateCount} Barrier:{f.BarrierActiveCount} Deter:{f.IntrusionDeterringCount}) | " +
            $"Refract={f.MeanPrismRefractionGain01:P0} | Seal={f.MeanRuneSealCharge01:P0} | MistAtten={f.MeanShadowMistAttenuation01:P0} | " +
            $"Barrier={f.MeanLightBarrierIntegrity01:P0} | Deterred={f.TotalDeterrenceImpulseNs:F1}Ns [/prismgate]");
    }

    public bool HandleObsidianPrismGateCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#9ed4ff]{GetObsidianPrismGatesDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralObsidianAnchor(_cameraController.HeroPosition.X + 3.0f, _cameraController.HeroPosition.Z + 3.0f)
                    : ResolveProceduralObsidianAnchor(_shelterCenterPos.X + 9.0f, _shelterCenterPos.Z + 11.0f);
                float threshold = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedThreshold)
                    ? parsedThreshold
                    : ObsidianPrismGateEngine.DefaultRuneSealThreshold01;
                float radius = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedRadius)
                    ? parsedRadius
                    : ObsidianPrismGateEngine.DefaultWardRadiusMeters;
                _pendingObsidianPrismRequests.Enqueue(new ObsidianPrismCommandRequest(
                    ObsidianPrismCommandKind.Spawn, 0u, p, threshold, radius));
                _commandChat?.AddLogMessage($"[color=#b288ff]Queued obsidian prism gate spawn (sealThreshold={threshold:P0}, ward={radius:F1}m).[/color]");
                return true;
            }

            case "seal":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedObsidianGateId;
                _pendingObsidianPrismRequests.Enqueue(new ObsidianPrismCommandRequest(
                    ObsidianPrismCommandKind.Seal, gid, SVector3.Zero, 1.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#9ed4ff]Queued rune-seal lock engagement on prism gate #{gid}.[/color]");
                return true;
            }

            case "unseal":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedObsidianGateId;
                _pendingObsidianPrismRequests.Enqueue(new ObsidianPrismCommandRequest(
                    ObsidianPrismCommandKind.Unseal, gid, SVector3.Zero, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffaa44]Queued rune-seal release on prism gate #{gid}.[/color]");
                return true;
            }

            case "attune":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedObsidianGateId;
                float targetIndex = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedIdx)
                    ? parsedIdx
                    : ObsidianPrismGateEngine.DefaultRefractionIndex;
                _pendingObsidianPrismRequests.Enqueue(new ObsidianPrismCommandRequest(
                    ObsidianPrismCommandKind.Attune, gid, SVector3.Zero, targetIndex, 0.0f));
                _commandChat?.AddLogMessage($"[color=#b288ff]Queued prism facet attunement (index={targetIndex:F2}) on gate #{gid}.[/color]");
                return true;
            }

            case "pulse":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedObsidianGateId;
                float boost = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedBoost)
                    ? parsedBoost
                    : 0.35f;
                _pendingObsidianPrismRequests.Enqueue(new ObsidianPrismCommandRequest(
                    ObsidianPrismCommandKind.Pulse, gid, SVector3.Zero, boost, 0.0f));
                _commandChat?.AddLogMessage($"[color=#9ed4ff]Queued light-barrier ward pulse (+{boost:P0}) on prism gate #{gid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedObsidianGateId;
                _inspectedObsidianGateId = targetId;
                ObsidianPrismGateSnapshot snap = LatestObsidianPrismGateSnapshot;
                if (TryFindObsidianGateInSnapshot(snap, targetId, out ObsidianPrismGateNode gate))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#9ed4ff]Prism Gate #{gate.GateId} [{gate.SealState}] Band={gate.RuneBand} | " +
                        $"FacetIndex={gate.FacetedRefractionIndex:F2} | RefractGain={gate.PrismRefractionGain01:P0} | " +
                        $"RuneSeal={gate.RuneSealCharge01:P0}/{gate.RuneSealThreshold01:P0} | MistAtten={gate.ShadowMistAttenuation01:P0} | " +
                        $"Barrier={gate.LightBarrierIntegrity01:P0} | Deterred={gate.TotalDeterrenceImpulseNs:F2}Ns | MistCleared={gate.TotalMistClearedKg:F3}kg[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Obsidian prism gate #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingObsidianPrismRequests.Enqueue(new ObsidianPrismCommandRequest(
                    ObsidianPrismCommandKind.Reset, 0u, SVector3.Zero, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued obsidian prism gates reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /prismgate [status|spawn [threshold] [ward_m]|seal [id]|unseal [id]|attune [id] [index]|pulse [id] [boost]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindObsidianGateInSnapshot(
        ObsidianPrismGateSnapshot snap,
        uint gateId,
        out ObsidianPrismGateNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.GateCount, snap.Gates.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Gates[i].IsActive != 0 && snap.Gates[i].GateId == gateId)
                {
                    found = snap.Gates[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyObsidianPrismCommandLocked(ObsidianPrismCommandRequest req)
    {
        if (_obsidianPrismEngine == null) return;
        switch (req.Kind)
        {
            case ObsidianPrismCommandKind.Spawn:
            {
                uint id = _obsidianPrismEngine.RegisterGate(
                    req.Position,
                    facingYawRad: 0.0f,
                    apertureWidthMeters: ObsidianPrismGateEngine.DefaultApertureWidthMeters,
                    apertureHeightMeters: ObsidianPrismGateEngine.DefaultApertureHeightMeters,
                    runeSealThreshold01: req.FloatA,
                    initialCharge01: 0.90f,
                    wardRadiusMeters: req.FloatB,
                    runeBand: PrismRuneHarmonic.AetherRefract);
                if (id != 0u) _inspectedObsidianGateId = id;
                break;
            }
            case ObsidianPrismCommandKind.Seal:
                _obsidianPrismEngine.TrySetRuneSealLock(req.GateId, true);
                break;
            case ObsidianPrismCommandKind.Unseal:
                _obsidianPrismEngine.TrySetRuneSealLock(req.GateId, false);
                break;
            case ObsidianPrismCommandKind.Attune:
                _obsidianPrismEngine.TryAttunePrismFacet(req.GateId, req.FloatA);
                break;
            case ObsidianPrismCommandKind.Pulse:
                _obsidianPrismEngine.TryPulseBarrier(req.GateId, req.FloatA);
                break;
            case ObsidianPrismCommandKind.Reset:
                _obsidianPrismEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralObsidianAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureObsidianPrismVisualRoot()
    {
        if (_obsidianPrismRoot == null)
        {
            _obsidianPrismRoot = new Node3D { Name = "ObsidianPrismGatesRoot" };
            AddChild(_obsidianPrismRoot);
        }

        _obsidianArchwayMesh ??= BuildObsidianPrismArchwayArrayMesh(
            ObsidianPrismGateEngine.DefaultApertureWidthMeters,
            ObsidianPrismGateEngine.DefaultApertureHeightMeters);
        _obsidianRuneSealMesh ??= BuildObsidianRuneSealLockArrayMesh(0.32f, 0.08f, 8);
        _obsidianLightBarrierMesh ??= BuildObsidianLightBarrierPlaneArrayMesh(0.045f);
        _obsidianRefractionBeamMesh ??= BuildObsidianRefractionBeamArrayMesh(segments: 8);
        _obsidianArchwayMaterial ??= CreateObsidianArchwayMaterial();
    }

    private void EnsureObsidianPrismGateVisual(int idx)
    {
        if (_obsidianGateRoots[idx] != null) return;

        var gateRoot = new Node3D { Name = $"ObsidianPrismGate_{idx}" };
        _obsidianPrismRoot!.AddChild(gateRoot);

        var archway = new MeshInstance3D
        {
            Name = "ObsidianPrismArchway",
            Mesh = _obsidianArchwayMesh,
            MaterialOverride = _obsidianArchwayMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        gateRoot.AddChild(archway);

        ShaderMaterial sealMat = CreateObsidianRuneSealMaterial();
        _obsidianRuneSealMaterials[idx] = sealMat;

        var runeSeal = new MeshInstance3D
        {
            Name = "RunicSealLock",
            Mesh = _obsidianRuneSealMesh,
            MaterialOverride = sealMat,
            Position = new GVector3(0.0f, 2.65f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        gateRoot.AddChild(runeSeal);

        ShaderMaterial barrierMat = CreateObsidianLightBarrierMaterial();
        _obsidianBarrierMaterials[idx] = barrierMat;

        var barrier = new MeshInstance3D
        {
            Name = "CavernLightBarrierPlane",
            Mesh = _obsidianLightBarrierMesh,
            MaterialOverride = barrierMat,
            Position = new GVector3(0.0f, 0.14f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        gateRoot.AddChild(barrier);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 4.15f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 22,
            OutlineSize = 4,
            Modulate = new GColor(0.68f, 0.88f, 1.00f)
        };
        gateRoot.AddChild(label);

        _obsidianGateRoots[idx] = gateRoot;
        _obsidianArchwayMeshes[idx] = archway;
        _obsidianRuneSealMeshes[idx] = runeSeal;
        _obsidianBarrierMeshes[idx] = barrier;
        _obsidianGateLabels[idx] = label;
    }

    private void EnsureObsidianBeamVisual(int beamIdx)
    {
        if (_obsidianBeamMeshes[beamIdx] != null) return;

        ShaderMaterial beamMat = CreateObsidianRefractionBeamMaterial();
        _obsidianBeamMaterials[beamIdx] = beamMat;

        var beamMesh = new MeshInstance3D
        {
            Name = $"ObsidianRefractionBeam_{beamIdx}",
            Mesh = _obsidianRefractionBeamMesh,
            MaterialOverride = beamMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _obsidianPrismRoot!.AddChild(beamMesh);

        _obsidianBeamMeshes[beamIdx] = beamMesh;
    }

    private static GColor SelectObsidianSealTint(ObsidianGateSealState state) => state switch
    {
        ObsidianGateSealState.IntrusionDeterring => new GColor(0.96f, 0.42f, 0.98f),
        ObsidianGateSealState.WardBarrierActive => new GColor(0.42f, 0.86f, 1.00f),
        ObsidianGateSealState.RuneLocked => new GColor(0.66f, 0.62f, 1.00f),
        ObsidianGateSealState.PrismRefracting => new GColor(0.56f, 0.94f, 0.86f),
        ObsidianGateSealState.MistSaturated => new GColor(0.48f, 0.36f, 0.62f),
        ObsidianGateSealState.UnsealedDormant => new GColor(0.32f, 0.28f, 0.40f),
        _ => new GColor(0.68f, 0.78f, 0.98f)
    };

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateObsidianArchwayMaterial()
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

                    float obsidian_conchoidal_h(vec3 p, vec2 uv) {
                        float conchoidal = 0.5 + 0.5 * sin(p.y * 14.0 + cos(p.x * 11.0 + p.z * 9.0) * 1.4);
                        float facet_ridge = 0.35 * cos(uv.x * 25.1327 + p.y * 6.5);
                        float micro_grain = 0.18 * sin(p.x * 92.0) * cos(p.y * 84.0) * sin(p.z * 88.0);
                        float carved_rune = exp(-abs(fract(p.y * 1.35) - 0.5) * 22.0) * (0.5 + 0.5 * sin(uv.x * 38.0));
                        return conchoidal * 0.44 + facet_ridge + micro_grain + carved_rune * 0.30;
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
                        float h0 = obsidian_conchoidal_h(v_local_pos, v_uv);
                        float hx = obsidian_conchoidal_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = obsidian_conchoidal_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.4));

                        vec3 shadow_obsidian = vec3(0.05, 0.04, 0.09);
                        vec3 glassy_edge = vec3(0.24, 0.25, 0.40);
                        float rune_inlay = exp(-abs(fract(v_local_pos.y * 1.35) - 0.5) * 22.0) * smoothstep(0.55, 0.95, h0);
                        ALBEDO = mix(shadow_obsidian, glassy_edge, smoothstep(0.18, 0.92, h0));
                        ROUGHNESS = mix(0.42, 0.14, smoothstep(0.25, 0.90, h0));
                        SPECULAR = 0.72;
                        EMISSION = vec3(0.28, 0.52, 0.86) * rune_inlay * 0.42;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateObsidianRuneSealMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_seal_tint : source_color = vec4(0.42, 0.86, 1.0, 1.0);
                    uniform float u_glow_energy = 1.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float rune_seal_h(vec3 p, vec2 uv) {
                        float radial = 0.5 + 0.5 * cos(atan(p.y, p.x) * 8.0);
                        float concentric = 0.5 + 0.5 * sin(length(p.xy) * 42.0);
                        float glyph_cut = 0.28 * sin(uv.x * 50.265) * cos(uv.y * 37.699);
                        return radial * 0.45 + concentric * 0.35 + glyph_cut;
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
                        float h0 = rune_seal_h(v_local_pos, v_uv);
                        float hx = rune_seal_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = rune_seal_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 deep_seal = u_seal_tint.rgb * vec3(0.22, 0.18, 0.34);
                        vec3 bright_rune = u_seal_tint.rgb * vec3(1.16, 1.08, 1.02);
                        float pulse = 0.82 + 0.18 * sin(u_sim_time * 3.6 + length(v_local_pos.xy) * 12.0);
                        ALBEDO = mix(deep_seal, bright_rune, smoothstep(0.18, 0.88, h0));
                        ROUGHNESS = mix(0.32, 0.12, smoothstep(0.2, 0.9, h0));
                        SPECULAR = 0.78;
                        EMISSION = mix(deep_seal, bright_rune, 0.78) * u_glow_energy * pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateObsidianLightBarrierMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_barrier_tint : source_color = vec4(0.44, 0.82, 1.0, 1.0);
                    uniform float u_barrier_integrity = 0.85;
                    uniform float u_mist_atten = 1.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float light_barrier_h(vec3 p, vec2 uv, float t) {
                        float lattice_a = 0.5 + 0.5 * sin((uv.x * 28.0 + uv.y * 22.0) + t * 1.4);
                        float lattice_b = 0.5 + 0.5 * cos((uv.x * 22.0 - uv.y * 30.0) - t * 1.1);
                        float ripple = 0.28 * sin(uv.y * 62.0 - t * 3.2) * cos(uv.x * 46.0);
                        return lattice_a * 0.38 + lattice_b * 0.38 + ripple;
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
                        float h0 = light_barrier_h(v_local_pos, v_uv, u_sim_time);
                        float hx = light_barrier_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0), u_sim_time);
                        float hy = light_barrier_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005), u_sim_time);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 shadow_veil = u_barrier_tint.rgb * vec3(0.18, 0.22, 0.42);
                        vec3 prism_crest = u_barrier_tint.rgb * vec3(1.18, 1.12, 1.04);
                        float shimmer = 0.72 + 0.28 * sin(v_uv.y * 24.0 - u_sim_time * 4.2 + v_uv.x * 12.0);
                        ALBEDO = mix(shadow_veil, prism_crest, smoothstep(0.16, 0.88, h0));
                        ROUGHNESS = mix(0.26, 0.08, smoothstep(0.2, 0.9, h0));
                        SPECULAR = 0.82;
                        EMISSION = mix(shadow_veil, prism_crest, 0.80) * (0.45 + 1.35 * u_barrier_integrity) * u_mist_atten * shimmer;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateObsidianRefractionBeamMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_beam_tint : source_color = vec4(0.52, 0.88, 1.0, 1.0);
                    uniform float u_clarity = 0.90;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float prism_beam_h(vec3 p, vec2 uv) {
                        float helix = 0.5 + 0.5 * cos(uv.x * 25.1327 + uv.y * 20.0);
                        float facet = 0.28 * sin(uv.y * 84.0) * cos(uv.x * 48.0);
                        return helix * 0.55 + facet;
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
                        float h0 = prism_beam_h(v_local_pos, v_uv);
                        float hx = prism_beam_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = prism_beam_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        vec3 umbra = vec3(0.12, 0.14, 0.28);
                        vec3 prism_ray = u_beam_tint.rgb * vec3(1.12, 1.08, 1.02);
                        float wave = 0.58 + 0.42 * sin(v_uv.y * 22.0 - u_sim_time * 4.5);
                        ALBEDO = mix(umbra, prism_ray, smoothstep(0.24, 0.88, h0));
                        ROUGHNESS = mix(0.38, 0.14, smoothstep(0.25, 0.9, h0));
                        SPECULAR = 0.68;
                        EMISSION = prism_ray * u_clarity * wave * smoothstep(0.28, 0.90, h0);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound Geometry Builders (Law IV Strict Godot CW Winding)
    // =========================================================================

    private static ArrayMesh BuildObsidianPrismArchwayArrayMesh(float apertureWidth, float apertureHeight)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float halfInner = apertureWidth * 0.5f;
        float pillarHalfW = 0.24f;
        float pillarHalfD = 0.26f;
        float lintelBottom = apertureHeight - 0.26f;
        float lintelTop = apertureHeight + 0.34f;

        // Twin faceted obsidian plinth bases + pillars
        AddObsidianCwBox(
            st,
            new GVector3(-halfInner - pillarHalfW * 1.2f, 0.0f, -pillarHalfD * 1.2f),
            new GVector3(-halfInner + pillarHalfW * 0.15f, 0.32f, pillarHalfD * 1.2f));
        AddObsidianCwBox(
            st,
            new GVector3(halfInner - pillarHalfW * 0.15f, 0.0f, -pillarHalfD * 1.2f),
            new GVector3(halfInner + pillarHalfW * 1.2f, 0.32f, pillarHalfD * 1.2f));

        AddObsidianCwBox(
            st,
            new GVector3(-halfInner - pillarHalfW, 0.32f, -pillarHalfD),
            new GVector3(-halfInner, lintelBottom, pillarHalfD));
        AddObsidianCwBox(
            st,
            new GVector3(halfInner, 0.32f, -pillarHalfD),
            new GVector3(halfInner + pillarHalfW, lintelBottom, pillarHalfD));

        // Faceted obsidian lintel crown bridging the archway
        AddObsidianCwBox(
            st,
            new GVector3(-halfInner - pillarHalfW * 1.18f, lintelBottom, -pillarHalfD * 1.10f),
            new GVector3(halfInner + pillarHalfW * 1.18f, lintelTop, pillarHalfD * 1.10f));

        // Beveled apex obsidian prism spire crowning the lintel
        float apexBaseY = lintelTop;
        float apexPeakY = lintelTop + 0.72f;
        var apex = new GVector3(0.0f, apexPeakY, 0.0f);
        const int facets = 6;
        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var p0 = new GVector3(MathF.Cos(a0) * 0.42f, apexBaseY, MathF.Sin(a0) * 0.24f);
            var p1 = new GVector3(MathF.Cos(a1) * 0.42f, apexBaseY, MathF.Sin(a1) * 0.24f);
            var sideN = new GVector3(MathF.Cos(mid), 0.45f, MathF.Sin(mid)).Normalized();

            AddObsidianCwTriangle(
                st,
                apex, new GVector2(0.5f * (u0 + u1), 1.0f),
                p0, new GVector2(u0, 0.0f),
                p1, new GVector2(u1, 0.0f),
                sideN);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildObsidianRuneSealLockArrayMesh(float radius, float halfDepth, int facets)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var frontCenter = new GVector3(0.0f, 0.0f, halfDepth);
        var backCenter = new GVector3(0.0f, 0.0f, -halfDepth);

        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var f0 = new GVector3(MathF.Cos(a0) * radius, MathF.Sin(a0) * radius, halfDepth);
            var f1 = new GVector3(MathF.Cos(a1) * radius, MathF.Sin(a1) * radius, halfDepth);
            var b0 = new GVector3(MathF.Cos(a0) * radius, MathF.Sin(a0) * radius, -halfDepth);
            var b1 = new GVector3(MathF.Cos(a1) * radius, MathF.Sin(a1) * radius, -halfDepth);
            var rimNormal = new GVector3(MathF.Cos(mid), MathF.Sin(mid), 0.0f).Normalized();

            AddObsidianCwTriangle(
                st,
                frontCenter, new GVector2(0.5f, 0.5f),
                f0, new GVector2(u0, 1.0f),
                f1, new GVector2(u1, 1.0f),
                GVector3.Back);

            AddObsidianCwTriangle(
                st,
                backCenter, new GVector2(0.5f, 0.5f),
                b1, new GVector2(u1, 0.0f),
                b0, new GVector2(u0, 0.0f),
                GVector3.Forward);

            AddObsidianCwQuad(
                st,
                b0, new GVector2(u0, 0.0f),
                b1, new GVector2(u1, 0.0f),
                f1, new GVector2(u1, 1.0f),
                f0, new GVector2(u0, 1.0f),
                rimNormal);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildObsidianLightBarrierPlaneArrayMesh(float thickness)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hz = thickness * 0.5f;
        AddObsidianCwBox(
            st,
            new GVector3(-0.5f, 0.0f, -hz),
            new GVector3(0.5f, 1.0f, hz));

        return st.Commit();
    }

    private static ArrayMesh BuildObsidianRefractionBeamArrayMesh(int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 4;
        for (int s = 0; s < segments; s++)
        {
            float t0 = s / (float)segments;
            float t1 = (s + 1) / (float)segments;

            float r0 = 0.72f + (0.28f * MathF.Sin(t0 * MathF.PI));
            float r1 = 0.72f + (0.28f * MathF.Sin(t1 * MathF.PI));

            for (int i = 0; i < sides; i++)
            {
                float u0 = i / (float)sides;
                float u1 = (i + 1) / (float)sides;
                float a0 = u0 * MathF.Tau + (MathF.PI * 0.25f);
                float a1 = u1 * MathF.Tau + (MathF.PI * 0.25f);
                float mid = (a0 + a1) * 0.5f;

                var v0 = new GVector3(MathF.Cos(a0) * r0, MathF.Sin(a0) * r0, t0);
                var v1 = new GVector3(MathF.Cos(a1) * r0, MathF.Sin(a1) * r0, t0);
                var v2 = new GVector3(MathF.Cos(a1) * r1, MathF.Sin(a1) * r1, t1);
                var v3 = new GVector3(MathF.Cos(a0) * r1, MathF.Sin(a0) * r1, t1);
                var outward = new GVector3(MathF.Cos(mid), MathF.Sin(mid), 0.0f).Normalized();

                AddObsidianCwQuad(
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

    private static void AddObsidianCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddObsidianCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddObsidianCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddObsidianCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddObsidianCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddObsidianCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddObsidianCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddObsidianCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddObsidianCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddObsidianCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddObsidianCwTriangle(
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
