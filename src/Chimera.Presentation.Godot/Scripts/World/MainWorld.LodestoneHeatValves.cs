using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreLhvFrame = Chimera.Core.Physics.LodestoneHeatValveSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="LodestoneHeatValveEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> lodestone polarity gates and crystal-interface rune cores (strict
/// <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh), displays
/// per-unit <see cref="Label3D"/> heat-flux telemetry, exposes an F3 debug line, and handles
/// <c>/heatvalve [status|place|polarity|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum LhvCommandKind : byte
    {
        Place = 0,
        TogglePolarity = 1,
        SetPolarity = 2,
        Reset = 3
    }

    private readonly record struct LhvCommandRequest(
        LhvCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 ForwardAxis,
        LodestoneValvePolarity Polarity);

    private readonly object _lhvLock = new();
    private LodestoneHeatValveEngine? _lhvEngine;
    private DoubleBufferedSnapshot<LodestoneHeatValveSnapshotBuffer>? _lhvSnapshotBuffer;
    private LodestoneHeatValveSnapshotBuffer? _lhvBackBufferA;
    private LodestoneHeatValveSnapshotBuffer? _lhvBackBufferB;
    private bool _lhvUseBufferA = true;
    private readonly ConcurrentQueue<LhvCommandRequest> _pendingLhvRequests = new();
    private bool _lhvInitialized;

    private Node3D? _lhvRoot;
    private ArrayMesh? _lhvGateFrameMesh;
    private ArrayMesh? _lhvRuneCoreMesh;
    private ArrayMesh? _lhvPolarityFinMesh;

    private StandardMaterial3D? _lhvMatForward;
    private StandardMaterial3D? _lhvMatLocked;
    private StandardMaterial3D? _lhvMatShifting;
    private StandardMaterial3D? _lhvMatOverheated;
    private StandardMaterial3D? _lhvMatDormant;
    private StandardMaterial3D? _lhvMatLodestone;
    private StandardMaterial3D? _lhvMatPolarityFin;

    private readonly Node3D?[] _lhvNodeRoots = new Node3D?[LodestoneHeatValveEngine.MaxNodes];
    private readonly MeshInstance3D?[] _lhvGateMeshes = new MeshInstance3D?[LodestoneHeatValveEngine.MaxNodes];
    private readonly MeshInstance3D?[] _lhvCoreMeshes = new MeshInstance3D?[LodestoneHeatValveEngine.MaxNodes];
    private readonly MeshInstance3D?[] _lhvFinMeshes = new MeshInstance3D?[LodestoneHeatValveEngine.MaxNodes];
    private readonly Label3D?[] _lhvNodeLabels = new Label3D?[LodestoneHeatValveEngine.MaxNodes];
    private readonly LodestoneHeatValveStatus[] _lastRenderedLhvStatus =
        new LodestoneHeatValveStatus[LodestoneHeatValveEngine.MaxNodes];
    private readonly LodestoneValvePolarity[] _lastRenderedLhvPolarity =
        new LodestoneValvePolarity[LodestoneHeatValveEngine.MaxNodes];
    private ulong _lastLhvLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<LodestoneHeatValveSnapshotBuffer>? LodestoneHeatValveSnapshotBuffer =>
        _lhvSnapshotBuffer;

    public LodestoneHeatValveSnapshotBuffer? LatestLodestoneHeatValveSnapshot =>
        _lhvSnapshotBuffer?.Current;

    public void InitLodestoneHeatValves()
    {
        SVector3 anchorA = ResolveProceduralLhvAnchor(_shelterCenterPos.X + 8.0f, _shelterCenterPos.Z - 10.0f);
        SVector3 anchorB = ResolveProceduralLhvAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z - 10.0f);

        lock (_lhvLock)
        {
            _lhvEngine ??= new LodestoneHeatValveEngine();
            _lhvEngine.Reset();
            _lhvEngine.AttachFluxBus(_causalFluxBus);
            _lhvEngine.AttachUnifiedField(_unifiedPotentialField);

            _lhvEngine.RegisterValve(
                anchorA,
                SVector3.UnitX,
                LodestoneValvePolarity.NorthForward,
                lodestoneFieldStrength: 1.35f,
                baseConductance: 9.2f);
            _lhvEngine.RegisterValve(
                anchorB,
                SVector3.UnitX,
                LodestoneValvePolarity.SouthReverse,
                lodestoneFieldStrength: 1.50f,
                baseConductance: 8.8f);
            _lhvEngine.Step(0UL, _voxelWorld, _causalFluxBus, _unifiedPotentialField);

            _lhvBackBufferA ??= new LodestoneHeatValveSnapshotBuffer();
            _lhvBackBufferB ??= new LodestoneHeatValveSnapshotBuffer();
            _lhvSnapshotBuffer ??= new DoubleBufferedSnapshot<LodestoneHeatValveSnapshotBuffer>(_lhvBackBufferA);
            _lhvEngine.CaptureSnapshot(_lhvBackBufferB);
            _lhvSnapshotBuffer.Publish(_lhvBackBufferB);
            _lhvUseBufferA = true;
            _lhvInitialized = true;
        }
    }

    public void StepLodestoneHeatValves(ulong microTick)
    {
        if (!_lhvInitialized)
        {
            InitLodestoneHeatValves();
        }

        lock (_lhvLock)
        {
            if (_lhvEngine == null || _lhvSnapshotBuffer == null) return;

            while (_pendingLhvRequests.TryDequeue(out var req))
            {
                ApplyLhvCommand(req);
            }

            _lhvEngine.Step(microTick, _voxelWorld, _causalFluxBus, _unifiedPotentialField);
            var targetBuf = _lhvUseBufferA ? _lhvBackBufferA! : _lhvBackBufferB!;
            _lhvUseBufferA = !_lhvUseBufferA;
            _lhvEngine.CaptureSnapshot(targetBuf);
            _lhvSnapshotBuffer.Publish(targetBuf);
        }
    }

    public void RenderLodestoneHeatValves()
    {
        var snap = _lhvSnapshotBuffer?.Current;
        if (snap == null) return;

        EnsureLhvVisualRoot();
        if (_lhvRoot == null || _lhvGateFrameMesh == null || _lhvRuneCoreMesh == null || _lhvPolarityFinMesh == null)
        {
            return;
        }

        bool refreshLabels = _lastLhvLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastLhvLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastLhvLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < LodestoneHeatValveEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_lhvNodeRoots[i] != null) _lhvNodeRoots[i]!.Visible = false;
                continue;
            }

            ref readonly var node = ref snap.Nodes[i];
            EnsureLhvNodeVisual(i);
            var root = _lhvNodeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            var core = _lhvCoreMeshes[i]!;
            if (_lastRenderedLhvStatus[i] != node.Status)
            {
                core.MaterialOverride = SelectLhvMaterial(node.Status);
                _lastRenderedLhvStatus[i] = node.Status;
            }

            var fin = _lhvFinMeshes[i]!;
            if (_lastRenderedLhvPolarity[i] != node.Polarity)
            {
                float yaw = MathF.Atan2(-node.ForwardAxis.Z, node.ForwardAxis.X);
                if (node.Polarity == LodestoneValvePolarity.SouthReverse)
                {
                    yaw += MathF.PI;
                }
                fin.Rotation = new GVector3(0.0f, yaw, 0.0f);
                _lastRenderedLhvPolarity[i] = node.Polarity;
            }

            if (refreshLabels && _lhvNodeLabels[i] != null)
            {
                _lhvNodeLabels[i]!.Text =
                    $"HEAT VALVE #{node.NodeId} [{node.Status}]\n" +
                    $"Gate={node.Polarity} | HeatFlux={node.HeatFlux:F1}\n" +
                    $"Cond={node.EffectiveConductance:F2} | Delta={node.DeltaTempC:F1}C | Ratio={node.RectificationRatio:F1}:1";
            }
        }
    }

    public string GetLodestoneHeatValvesDebugLine()
    {
        var snap = LatestLodestoneHeatValveSnapshot;
        if (snap == null) return "Lodestone Heat Valves: Offline";
        CoreLhvFrame f = snap.Frame;
        return $"Lodestone Heat Valves: {f.ActiveNodeCount} (Fwd:{f.ForwardFlowCount} Lock:{f.ReverseLockedCount} Shift:{f.PolarityShiftingCount} Hot:{f.OverheatedCount}) | " +
               $"HeatFlux={f.TotalHeatFlux:F1} | Cond={f.MeanConductance:F2} | Ratio={f.MeanRectificationRatio:F1}:1 | Delta={f.MeanDeltaTempC:F1}C [/heatvalve]";
    }

    public bool HandleLodestoneHeatValvesCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ef]{GetLodestoneHeatValvesDebugLine()}[/color]");
                return true;
            case "place":
                SVector3 p = _cameraController != null
                    ? ResolveProceduralLhvAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z - 2.5f)
                    : ResolveProceduralLhvAnchor(_shelterCenterPos.X + 14.0f, _shelterCenterPos.Z - 10.0f);
                LodestoneValvePolarity placePol = parts.Length >= 3 &&
                    parts[2].Equals("south", StringComparison.OrdinalIgnoreCase)
                    ? LodestoneValvePolarity.SouthReverse
                    : LodestoneValvePolarity.NorthForward;
                _pendingLhvRequests.Enqueue(new LhvCommandRequest(
                    LhvCommandKind.Place, 0u, p, SVector3.UnitX, placePol));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued lodestone heat valve placement ({placePol}).[/color]");
                return true;
            case "polarity":
                uint pid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : 1u;
                if (parts.Length >= 4)
                {
                    LodestoneValvePolarity explicitPol = parts[3].Equals("south", StringComparison.OrdinalIgnoreCase) ||
                                                         parts[3].Equals("reverse", StringComparison.OrdinalIgnoreCase)
                        ? LodestoneValvePolarity.SouthReverse
                        : LodestoneValvePolarity.NorthForward;
                    _pendingLhvRequests.Enqueue(new LhvCommandRequest(
                        LhvCommandKind.SetPolarity, pid, SVector3.Zero, SVector3.UnitX, explicitPol));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued polarity gate set to {explicitPol} for valve #{pid}.[/color]");
                }
                else
                {
                    _pendingLhvRequests.Enqueue(new LhvCommandRequest(
                        LhvCommandKind.TogglePolarity, pid, SVector3.Zero, SVector3.UnitX, LodestoneValvePolarity.NorthForward));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued polarity gate flip for valve #{pid}.[/color]");
                }
                return true;
            case "reset":
                _pendingLhvRequests.Enqueue(new LhvCommandRequest(
                    LhvCommandKind.Reset, 0u, SVector3.Zero, SVector3.UnitX, LodestoneValvePolarity.NorthForward));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued lodestone heat valves reset.[/color]");
                return true;
        }
        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /heatvalve [status|place [north|south]|polarity [id] [north|south]|reset][/color]");
        return true;
    }

    private void ApplyLhvCommand(LhvCommandRequest req)
    {
        if (_lhvEngine == null) return;
        switch (req.Kind)
        {
            case LhvCommandKind.Place:
                _lhvEngine.RegisterValve(req.Position, req.ForwardAxis, req.Polarity);
                break;
            case LhvCommandKind.TogglePolarity:
                _lhvEngine.TryTogglePolarity(req.NodeId);
                break;
            case LhvCommandKind.SetPolarity:
                _lhvEngine.TrySetPolarity(req.NodeId, req.Polarity);
                break;
            case LhvCommandKind.Reset:
                _lhvEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralLhvAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureLhvVisualRoot()
    {
        if (_lhvRoot == null)
        {
            _lhvRoot = new Node3D { Name = "LodestoneHeatValvesRoot" };
            AddChild(_lhvRoot);
        }

        _lhvGateFrameMesh ??= BuildLhvCwGateBoxArrayMesh(0.42f, 0.36f, 0.32f);
        _lhvRuneCoreMesh ??= BuildLhvCwPrismArrayMesh(0.24f, 0.68f, 8);
        _lhvPolarityFinMesh ??= BuildLhvCwGateBoxArrayMesh(0.36f, 0.08f, 0.10f);

        _lhvMatForward ??= MakeLhvMaterial(new GColor(0.22f, 0.92f, 0.48f), 0.75f);
        _lhvMatLocked ??= MakeLhvMaterial(new GColor(0.54f, 0.24f, 0.88f), 0.65f);
        _lhvMatShifting ??= MakeLhvMaterial(new GColor(0.95f, 0.76f, 0.20f), 0.80f);
        _lhvMatOverheated ??= MakeLhvMaterial(new GColor(0.98f, 0.28f, 0.14f), 1.15f);
        _lhvMatDormant ??= MakeLhvMaterial(new GColor(0.34f, 0.38f, 0.44f), 0.0f);
        _lhvMatLodestone ??= MakeLhvMaterial(new GColor(0.26f, 0.30f, 0.36f), 0.10f);
        _lhvMatPolarityFin ??= MakeLhvMaterial(new GColor(0.90f, 0.64f, 0.22f), 0.45f);
    }

    private void EnsureLhvNodeVisual(int idx)
    {
        if (_lhvNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"LhvNode_{idx}" };
        _lhvRoot!.AddChild(nodeRoot);

        var gate = new MeshInstance3D
        {
            Name = "LodestoneGate",
            Mesh = _lhvGateFrameMesh,
            MaterialOverride = _lhvMatLodestone,
            Position = new GVector3(0.0f, 0.36f, 0.0f)
        };
        nodeRoot.AddChild(gate);

        var core = new MeshInstance3D
        {
            Name = "RuneCore",
            Mesh = _lhvRuneCoreMesh,
            MaterialOverride = _lhvMatDormant
        };
        nodeRoot.AddChild(core);

        var fin = new MeshInstance3D
        {
            Name = "PolarityFin",
            Mesh = _lhvPolarityFinMesh,
            MaterialOverride = _lhvMatPolarityFin,
            Position = new GVector3(0.0f, 0.76f, 0.0f)
        };
        nodeRoot.AddChild(fin);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 1.55f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 4,
            Modulate = new GColor(0.85f, 0.96f, 0.78f)
        };
        nodeRoot.AddChild(label);

        _lhvNodeRoots[idx] = nodeRoot;
        _lhvGateMeshes[idx] = gate;
        _lhvCoreMeshes[idx] = core;
        _lhvFinMeshes[idx] = fin;
        _lhvNodeLabels[idx] = label;
        _lastRenderedLhvStatus[idx] = (LodestoneHeatValveStatus)255;
        _lastRenderedLhvPolarity[idx] = (LodestoneValvePolarity)255;
    }

    private StandardMaterial3D? SelectLhvMaterial(LodestoneHeatValveStatus status) => status switch
    {
        LodestoneHeatValveStatus.ForwardFlow => _lhvMatForward,
        LodestoneHeatValveStatus.ReverseLocked => _lhvMatLocked,
        LodestoneHeatValveStatus.PolarityShifting => _lhvMatShifting,
        LodestoneHeatValveStatus.Overheated => _lhvMatOverheated,
        _ => _lhvMatDormant
    };

    private static StandardMaterial3D MakeLhvMaterial(GColor albedo, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Metallic = 0.74f,
        Roughness = 0.30f,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = emissionEnergy > 0.0f,
        Emission = albedo,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static ArrayMesh BuildLhvCwPrismArrayMesh(float radius, float height, int segments)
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

    private static ArrayMesh BuildLhvCwGateBoxArrayMesh(float hx, float hy, float hz)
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
        AddLhvCwQuad(st, p001, p011, p111, p101, new GVector3(0.0f, 0.0f, 1.0f));
        AddLhvCwQuad(st, p100, p110, p010, p000, new GVector3(0.0f, 0.0f, -1.0f));
        AddLhvCwQuad(st, p101, p111, p110, p100, new GVector3(1.0f, 0.0f, 0.0f));
        AddLhvCwQuad(st, p000, p010, p011, p001, new GVector3(-1.0f, 0.0f, 0.0f));
        AddLhvCwQuad(st, p011, p010, p110, p111, new GVector3(0.0f, 1.0f, 0.0f));
        AddLhvCwQuad(st, p000, p001, p101, p100, new GVector3(0.0f, -1.0f, 0.0f));

        return st.Commit();
    }

    private static void AddLhvCwQuad(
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
            EmitCwTriangle(st, v0, v1, v2, outwardNormal);
            EmitCwTriangle(st, v0, v2, v3, outwardNormal);
        }
        else
        {
            EmitCwTriangle(st, v0, v2, v1, outwardNormal);
            EmitCwTriangle(st, v0, v3, v2, outwardNormal);
        }
    }

    private static void EmitCwTriangle(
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
