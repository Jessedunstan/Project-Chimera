using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreAtcFrame = Chimera.Core.Physics.AstralTideChronometerSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="AstralTideChronometerEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> astral tide chronometer plinths, swinging harmonic pendulum anchors, and
/// cavern ebb-surge indicator vanes (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero
/// BoxMesh/SphereMesh/CylinderMesh), displays per-unit <see cref="Label3D"/> tide telemetry,
/// exposes an F3 debug line, and handles <c>/tideclock [status|place|tune|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum AtcCommandKind : byte
    {
        Place = 0,
        TunePendulum = 1,
        WindEscapement = 2,
        Reset = 3
    }

    private readonly record struct AtcCommandRequest(
        AtcCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float PendulumLengthMeters,
        float SpringTension01);

    private readonly object _atcLock = new();
    private AstralTideChronometerEngine? _atcEngine;
    private DoubleBufferedSnapshot<AstralTideChronometerSnapshotBuffer>? _atcSnapshotBuffer;
    private AstralTideChronometerSnapshotBuffer? _atcBackBufferA;
    private AstralTideChronometerSnapshotBuffer? _atcBackBufferB;
    private bool _atcUseBufferA = true;
    private readonly ConcurrentQueue<AtcCommandRequest> _pendingAtcRequests = new();
    private bool _atcInitialized;

    private Node3D? _atcRoot;
    private ArrayMesh? _atcPlinthMesh;
    private ArrayMesh? _atcPendulumBobMesh;
    private ArrayMesh? _atcSurgeVaneMesh;

    private StandardMaterial3D? _atcMatEbb;
    private StandardMaterial3D? _atcMatSlack;
    private StandardMaterial3D? _atcMatFloodSurge;
    private StandardMaterial3D? _atcMatResonant;
    private StandardMaterial3D? _atcMatDrift;
    private StandardMaterial3D? _atcMatDormant;
    private StandardMaterial3D? _atcMatPlinth;
    private StandardMaterial3D? _atcMatSurgeVane;

    private readonly Node3D?[] _atcNodeRoots = new Node3D?[AstralTideChronometerEngine.MaxNodes];
    private readonly MeshInstance3D?[] _atcPlinthMeshes = new MeshInstance3D?[AstralTideChronometerEngine.MaxNodes];
    private readonly MeshInstance3D?[] _atcPendulumMeshes = new MeshInstance3D?[AstralTideChronometerEngine.MaxNodes];
    private readonly MeshInstance3D?[] _atcVaneMeshes = new MeshInstance3D?[AstralTideChronometerEngine.MaxNodes];
    private readonly Label3D?[] _atcNodeLabels = new Label3D?[AstralTideChronometerEngine.MaxNodes];
    private readonly AstralTideChronometerStatus[] _lastRenderedAtcStatus =
        new AstralTideChronometerStatus[AstralTideChronometerEngine.MaxNodes];
    private ulong _lastAtcLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<AstralTideChronometerSnapshotBuffer>? AstralTideChronometerSnapshotBuffer =>
        _atcSnapshotBuffer;

    public AstralTideChronometerSnapshotBuffer? LatestAstralTideChronometerSnapshot =>
        _atcSnapshotBuffer?.Current;

    public void InitAstralTideChronometers()
    {
        SVector3 anchorA = ResolveProceduralAtcAnchor(_shelterCenterPos.X - 10.0f, _shelterCenterPos.Z - 12.0f);
        SVector3 anchorB = ResolveProceduralAtcAnchor(_shelterCenterPos.X - 6.0f, _shelterCenterPos.Z - 12.0f);

        lock (_atcLock)
        {
            _atcEngine ??= new AstralTideChronometerEngine();
            _atcEngine.Reset();
            _atcEngine.AttachFluxBus(_causalFluxBus);
            _atcEngine.AttachUnifiedField(_unifiedPotentialField);

            _atcEngine.RegisterChronometer(
                anchorA,
                pendulumLengthMeters: 1.25f,
                springTension01: 0.85f,
                sluiceThresholdMeters: 2.00f);
            _atcEngine.RegisterChronometer(
                anchorB,
                pendulumLengthMeters: 1.65f,
                springTension01: 0.78f,
                sluiceThresholdMeters: 2.25f);
            _atcEngine.Step(
                0UL,
                _voxelWorld,
                _causalFluxBus,
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ,
                _unifiedPotentialField);

            _atcBackBufferA ??= new AstralTideChronometerSnapshotBuffer();
            _atcBackBufferB ??= new AstralTideChronometerSnapshotBuffer();
            _atcSnapshotBuffer ??= new DoubleBufferedSnapshot<AstralTideChronometerSnapshotBuffer>(_atcBackBufferA);
            _atcEngine.CaptureSnapshot(_atcBackBufferB);
            _atcSnapshotBuffer.Publish(_atcBackBufferB);
            _atcUseBufferA = true;
            _atcInitialized = true;
        }
    }

    public void StepAstralTideChronometers(ulong microTick)
    {
        if (!_atcInitialized)
        {
            InitAstralTideChronometers();
        }

        lock (_atcLock)
        {
            if (_atcEngine == null || _atcSnapshotBuffer == null) return;

            while (_pendingAtcRequests.TryDequeue(out var req))
            {
                ApplyAtcCommand(req);
            }

            _atcEngine.Step(
                microTick,
                _voxelWorld,
                _causalFluxBus,
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ,
                _unifiedPotentialField);
            var targetBuf = _atcUseBufferA ? _atcBackBufferA! : _atcBackBufferB!;
            _atcUseBufferA = !_atcUseBufferA;
            _atcEngine.CaptureSnapshot(targetBuf);
            _atcSnapshotBuffer.Publish(targetBuf);
        }
    }

    public void RenderAstralTideChronometers()
    {
        var snap = _atcSnapshotBuffer?.Current;
        if (snap == null) return;

        EnsureAtcVisualRoot();
        if (_atcRoot == null || _atcPlinthMesh == null || _atcPendulumBobMesh == null || _atcSurgeVaneMesh == null)
        {
            return;
        }

        bool refreshLabels = _lastAtcLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastAtcLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastAtcLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < AstralTideChronometerEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_atcNodeRoots[i] != null) _atcNodeRoots[i]!.Visible = false;
                continue;
            }

            ref readonly var node = ref snap.Nodes[i];
            EnsureAtcNodeVisual(i);
            var root = _atcNodeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            var pendulum = _atcPendulumMeshes[i]!;
            if (_lastRenderedAtcStatus[i] != node.Status)
            {
                pendulum.MaterialOverride = SelectAtcMaterial(node.Status);
                _lastRenderedAtcStatus[i] = node.Status;
            }

            pendulum.Rotation = new GVector3(0.0f, 0.0f, node.PendulumAngleRad);

            var vane = _atcVaneMeshes[i]!;
            vane.Rotation = new GVector3(0.0f, node.AstralPhaseRad, 0.0f);

            if (refreshLabels && _atcNodeLabels[i] != null)
            {
                _atcNodeLabels[i]!.Text =
                    $"TIDE CLOCK #{node.NodeId} [{node.Status}]\n" +
                    $"Band={node.PhaseBand} | Sluice={node.SluiceState} ({node.SluiceAperture01:P0})\n" +
                    $"Head={node.MeasuredFluidHeadMeters:F2}m (Pred={node.PredictedTideHeadMeters:F2}m) | " +
                    $"Res={node.HarmonicResonance01:P0} | Drift={node.EscapementDriftSec:F2}s";
            }
        }
    }

    public string GetAstralTideChronometersDebugLine()
    {
        var snap = LatestAstralTideChronometerSnapshot;
        if (snap == null) return "Astral Tide Chronometers: Offline";
        CoreAtcFrame f = snap.Frame;
        return $"Astral Tide Chronometers: {f.ActiveNodeCount} (Surge:{f.FloodSurgeCount} Res:{f.HarmonicResonanceCount} Drift:{f.EscapementDriftCount}) | " +
               $"PredHead={f.MeanPredictedTideHeadMeters:F2}m | MeasHead={f.MeanMeasuredFluidHeadMeters:F2}m | " +
               $"Res={f.MeanHarmonicResonance01:P0} | Drift={f.MeanEscapementDriftSec:F2}s [/tideclock]";
    }

    public bool HandleAstralTideChronometersCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ef]{GetAstralTideChronometersDebugLine()}[/color]");
                return true;
            case "place":
                SVector3 p = _cameraController != null
                    ? ResolveProceduralAtcAnchor(_cameraController.HeroPosition.X - 2.5f, _cameraController.HeroPosition.Z - 2.5f)
                    : ResolveProceduralAtcAnchor(_shelterCenterPos.X - 12.0f, _shelterCenterPos.Z - 12.0f);
                float len = parts.Length >= 3 && float.TryParse(parts[2], out float parsedLen)
                    ? parsedLen
                    : AstralTideChronometerEngine.DefaultPendulumLengthMeters;
                _pendingAtcRequests.Enqueue(new AtcCommandRequest(
                    AtcCommandKind.Place, 0u, p, len, 0.85f));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued astral tide chronometer placement (L={len:F2}m).[/color]");
                return true;
            case "tune":
                uint tid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : 1u;
                if (parts.Length >= 4 && parts[3].Equals("wind", StringComparison.OrdinalIgnoreCase))
                {
                    _pendingAtcRequests.Enqueue(new AtcCommandRequest(
                        AtcCommandKind.WindEscapement, tid, SVector3.Zero, 1.25f, 0.35f));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued escapement rewind for tide clock #{tid}.[/color]");
                }
                else
                {
                    float targetLen = parts.Length >= 4 && float.TryParse(parts[3], out float parsedTargetLen)
                        ? parsedTargetLen
                        : 1.40f;
                    _pendingAtcRequests.Enqueue(new AtcCommandRequest(
                        AtcCommandKind.TunePendulum, tid, SVector3.Zero, targetLen, 0.90f));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued harmonic pendulum tune (L={targetLen:F2}m) for tide clock #{tid}.[/color]");
                }
                return true;
            case "reset":
                _pendingAtcRequests.Enqueue(new AtcCommandRequest(
                    AtcCommandKind.Reset, 0u, SVector3.Zero, 1.25f, 0.85f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued astral tide chronometers reset.[/color]");
                return true;
        }
        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /tideclock [status|place [length_m]|tune [id] [length_m|wind]|reset][/color]");
        return true;
    }

    private void ApplyAtcCommand(AtcCommandRequest req)
    {
        if (_atcEngine == null) return;
        switch (req.Kind)
        {
            case AtcCommandKind.Place:
                _atcEngine.RegisterChronometer(req.Position, req.PendulumLengthMeters, req.SpringTension01);
                break;
            case AtcCommandKind.TunePendulum:
                _atcEngine.TryTunePendulum(req.NodeId, req.PendulumLengthMeters, req.SpringTension01);
                break;
            case AtcCommandKind.WindEscapement:
                _atcEngine.TryWindEscapement(req.NodeId, req.SpringTension01);
                break;
            case AtcCommandKind.Reset:
                _atcEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralAtcAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureAtcVisualRoot()
    {
        if (_atcRoot == null)
        {
            _atcRoot = new Node3D { Name = "AstralTideChronometersRoot" };
            AddChild(_atcRoot);
        }

        _atcPlinthMesh ??= BuildAtcCwPrismArrayMesh(0.32f, 0.92f, 8);
        _atcPendulumBobMesh ??= BuildAtcCwBoxArrayMesh(0.14f, 0.28f, 0.14f);
        _atcSurgeVaneMesh ??= BuildAtcCwBoxArrayMesh(0.42f, 0.06f, 0.09f);

        _atcMatEbb ??= MakeAtcMaterial(new GColor(0.26f, 0.72f, 0.92f), 0.55f);
        _atcMatSlack ??= MakeAtcMaterial(new GColor(0.48f, 0.68f, 0.82f), 0.35f);
        _atcMatFloodSurge ??= MakeAtcMaterial(new GColor(0.96f, 0.36f, 0.18f), 1.10f);
        _atcMatResonant ??= MakeAtcMaterial(new GColor(0.46f, 0.94f, 0.76f), 0.90f);
        _atcMatDrift ??= MakeAtcMaterial(new GColor(0.94f, 0.76f, 0.22f), 0.75f);
        _atcMatDormant ??= MakeAtcMaterial(new GColor(0.34f, 0.38f, 0.44f), 0.0f);
        _atcMatPlinth ??= MakeAtcMaterial(new GColor(0.26f, 0.30f, 0.38f), 0.12f);
        _atcMatSurgeVane ??= MakeAtcMaterial(new GColor(0.86f, 0.74f, 0.32f), 0.50f);
    }

    private void EnsureAtcNodeVisual(int idx)
    {
        if (_atcNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"AtcNode_{idx}" };
        _atcRoot!.AddChild(nodeRoot);

        var plinth = new MeshInstance3D
        {
            Name = "ChronometerPlinth",
            Mesh = _atcPlinthMesh,
            MaterialOverride = _atcMatPlinth
        };
        nodeRoot.AddChild(plinth);

        var pendulum = new MeshInstance3D
        {
            Name = "HarmonicPendulum",
            Mesh = _atcPendulumBobMesh,
            MaterialOverride = _atcMatDormant,
            Position = new GVector3(0.0f, 0.58f, 0.24f)
        };
        nodeRoot.AddChild(pendulum);

        var vane = new MeshInstance3D
        {
            Name = "EbbSurgeVane",
            Mesh = _atcSurgeVaneMesh,
            MaterialOverride = _atcMatSurgeVane,
            Position = new GVector3(0.0f, 1.02f, 0.0f)
        };
        nodeRoot.AddChild(vane);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 1.75f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 4,
            Modulate = new GColor(0.80f, 0.94f, 1.0f)
        };
        nodeRoot.AddChild(label);

        _atcNodeRoots[idx] = nodeRoot;
        _atcPlinthMeshes[idx] = plinth;
        _atcPendulumMeshes[idx] = pendulum;
        _atcVaneMeshes[idx] = vane;
        _atcNodeLabels[idx] = label;
        _lastRenderedAtcStatus[idx] = (AstralTideChronometerStatus)255;
    }

    private StandardMaterial3D? SelectAtcMaterial(AstralTideChronometerStatus status) => status switch
    {
        AstralTideChronometerStatus.EbbPhase => _atcMatEbb,
        AstralTideChronometerStatus.SlackTide => _atcMatSlack,
        AstralTideChronometerStatus.FloodSurge => _atcMatFloodSurge,
        AstralTideChronometerStatus.HarmonicResonance => _atcMatResonant,
        AstralTideChronometerStatus.EscapementDrift => _atcMatDrift,
        _ => _atcMatDormant
    };

    private static StandardMaterial3D MakeAtcMaterial(GColor albedo, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Metallic = 0.72f,
        Roughness = 0.28f,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = emissionEnergy > 0.0f,
        Emission = albedo,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static ArrayMesh BuildAtcCwPrismArrayMesh(float radius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float x0 = MathF.Cos(a0) * radius;
            float z0 = MathF.Sin(a0) * radius;
            float x1 = MathF.Cos(a1) * radius;
            float z1 = MathF.Sin(a1) * radius;

            var b0 = new GVector3(x0, 0.0f, z0);
            var b1 = new GVector3(x1, 0.0f, z1);
            var t0 = new GVector3(x0, height, z0);
            var t1 = new GVector3(x1, height, z1);

            // Side quad (strict Godot CW winding: (v1 - v0).Cross(v2 - v0).Dot(outwardNormal) < 0)
            st.SetNormal(new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0)));
            st.AddVertex(b0);
            st.SetNormal(new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1)));
            st.AddVertex(t1);
            st.SetNormal(new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0)));
            st.AddVertex(t0);

            st.SetNormal(new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0)));
            st.AddVertex(b0);
            st.SetNormal(new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1)));
            st.AddVertex(b1);
            st.SetNormal(new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1)));
            st.AddVertex(t1);

            // Top cap (CW viewed from +Y)
            st.SetNormal(GVector3.Up);
            st.AddVertex(new GVector3(0.0f, height, 0.0f));
            st.SetNormal(GVector3.Up);
            st.AddVertex(t0);
            st.SetNormal(GVector3.Up);
            st.AddVertex(t1);

            // Bottom cap (CW viewed from -Y)
            st.SetNormal(GVector3.Down);
            st.AddVertex(new GVector3(0.0f, 0.0f, 0.0f));
            st.SetNormal(GVector3.Down);
            st.AddVertex(b1);
            st.SetNormal(GVector3.Down);
            st.AddVertex(b0);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildAtcCwBoxArrayMesh(float hx, float hy, float hz)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var p000 = new GVector3(-hx, -hy, -hz);
        var p100 = new GVector3(hx, -hy, -hz);
        var p110 = new GVector3(hx, hy, -hz);
        var p010 = new GVector3(-hx, hy, -hz);

        var p001 = new GVector3(-hx, -hy, hz);
        var p101 = new GVector3(hx, -hy, hz);
        var p111 = new GVector3(hx, hy, hz);
        var p011 = new GVector3(-hx, hy, hz);

        // +Z, -Z, +X, -X, +Y, -Y faces with guaranteed Godot CW winding
        AddAtcCwQuad(st, p001, p011, p111, p101, new GVector3(0.0f, 0.0f, 1.0f));
        AddAtcCwQuad(st, p100, p110, p010, p000, new GVector3(0.0f, 0.0f, -1.0f));
        AddAtcCwQuad(st, p101, p111, p110, p100, new GVector3(1.0f, 0.0f, 0.0f));
        AddAtcCwQuad(st, p000, p010, p011, p001, new GVector3(-1.0f, 0.0f, 0.0f));
        AddAtcCwQuad(st, p011, p010, p110, p111, new GVector3(0.0f, 1.0f, 0.0f));
        AddAtcCwQuad(st, p000, p001, p101, p100, new GVector3(0.0f, -1.0f, 0.0f));

        return st.Commit();
    }

    private static void AddAtcCwQuad(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 v3,
        GVector3 outwardNormal)
    {
        bool isCw = (v1 - v0).Cross(v2 - v0).Dot(outwardNormal) < 0.0f;
        if (isCw)
        {
            EmitAtcCwTriangle(st, v0, v1, v2, outwardNormal);
            EmitAtcCwTriangle(st, v0, v2, v3, outwardNormal);
        }
        else
        {
            EmitAtcCwTriangle(st, v0, v2, v1, outwardNormal);
            EmitAtcCwTriangle(st, v0, v3, v2, outwardNormal);
        }
    }

    private static void EmitAtcCwTriangle(
        SurfaceTool st,
        GVector3 a,
        GVector3 b,
        GVector3 c,
        GVector3 normal)
    {
        st.SetNormal(normal);
        st.AddVertex(a);
        st.SetNormal(normal);
        st.AddVertex(b);
        st.SetNormal(normal);
        st.AddVertex(c);
    }
}
