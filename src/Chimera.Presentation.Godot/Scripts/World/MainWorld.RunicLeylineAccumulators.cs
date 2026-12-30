using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using CoreLeylineFrame = Chimera.Core.Physics.RunicLeylineAccumulatorSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="RunicLeylineAccumulatorEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> runestone earth-vein reservoirs, surge discharge bells, and mana-well
/// halo rings (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-unit <see cref="Label3D"/> saturation/discharge telemetry, exposes an F3 debug line,
/// and handles <c>/leyline [status|place|discharge|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum RunicLeylineCommandKind : byte
    {
        Place = 0,
        TriggerDischarge = 1,
        TriggerAllDischarges = 2,
        SetGlobalScale = 3,
        Reset = 4
    }

    private readonly record struct RunicLeylineCommandRequest(
        RunicLeylineCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 VeinDirection,
        float FloatValue,
        RunicLeylineReservoirRig RigMode);

    private readonly object _leylineLock = new();
    private RunicLeylineAccumulatorEngine? _leylineEngine;
    private DoubleBufferedSnapshot<RunicLeylineAccumulatorSnapshotBuffer>? _leylineSnapshotBuffer;
    private RunicLeylineAccumulatorSnapshotBuffer? _leylineBackBufferA;
    private RunicLeylineAccumulatorSnapshotBuffer? _leylineBackBufferB;
    private bool _leylineUseBufferA = true;
    private readonly ConcurrentQueue<RunicLeylineCommandRequest> _pendingLeylineRequests = new();
    private bool _leylineInitialized;

    private Node3D? _leylineRoot;
    private ArrayMesh? _leylinePlinthMesh;
    private ArrayMesh? _leylineCrystalSpireMesh;
    private ArrayMesh? _leylineSurgeBellMesh;
    private ArrayMesh? _leylineOverflowHaloMesh;

    private StandardMaterial3D? _leylineMatDormant;
    private StandardMaterial3D? _leylineMatSeeping;
    private StandardMaterial3D? _leylineMatSaturated;
    private StandardMaterial3D? _leylineMatDischarging;
    private StandardMaterial3D? _leylineMatOverflowVent;
    private StandardMaterial3D? _leylineMatRunestone;
    private StandardMaterial3D? _leylineMatBellBronze;

    private readonly Node3D?[] _leylineNodeRoots = new Node3D?[RunicLeylineAccumulatorEngine.MaxNodes];
    private readonly MeshInstance3D?[] _leylinePlinthMeshes = new MeshInstance3D?[RunicLeylineAccumulatorEngine.MaxNodes];
    private readonly MeshInstance3D?[] _leylineSpireMeshes = new MeshInstance3D?[RunicLeylineAccumulatorEngine.MaxNodes];
    private readonly MeshInstance3D?[] _leylineBellMeshes = new MeshInstance3D?[RunicLeylineAccumulatorEngine.MaxNodes];
    private readonly MeshInstance3D?[] _leylineHaloMeshes = new MeshInstance3D?[RunicLeylineAccumulatorEngine.MaxNodes];
    private readonly Label3D?[] _leylineNodeLabels = new Label3D?[RunicLeylineAccumulatorEngine.MaxNodes];
    private readonly RunicLeylineAccumulatorStatus[] _lastRenderedLeylineStatus =
        new RunicLeylineAccumulatorStatus[RunicLeylineAccumulatorEngine.MaxNodes];
    private ulong _lastLeylineLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<RunicLeylineAccumulatorSnapshotBuffer>? RunicLeylineSnapshotBuffer =>
        _leylineSnapshotBuffer;

    public RunicLeylineAccumulatorSnapshotBuffer? LatestRunicLeylineSnapshot =>
        _leylineSnapshotBuffer?.Current;

    public void InitRunicLeylineAccumulators()
    {
        SVector3 anchorA = ResolveProceduralLeylineAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z - 9.0f);
        SVector3 anchorB = ResolveProceduralLeylineAnchor(_shelterCenterPos.X + 17.0f, _shelterCenterPos.Z - 9.0f);

        lock (_leylineLock)
        {
            _leylineEngine ??= new RunicLeylineAccumulatorEngine();
            _leylineEngine.Reset();
            _leylineEngine.AttachFluxBus(_causalFluxBus);
            _leylineEngine.AttachUnifiedField(_unifiedPotentialField);

            _leylineEngine.RegisterAccumulator(
                anchorA,
                SVector3.UnitX,
                maxCapacityAether: 120.0f,
                surgeTriggerRatio: 0.85f,
                rigMode: RunicLeylineReservoirRig.EarthVeinPylon);

            _leylineEngine.RegisterAccumulator(
                anchorB,
                SVector3.UnitZ,
                maxCapacityAether: 95.0f,
                surgeTriggerRatio: 0.78f,
                rigMode: RunicLeylineReservoirRig.SurgeDischargeBell);

            _leylineEngine.Step(0UL, _voxelWorld, _causalFluxBus, _unifiedPotentialField);

            _leylineBackBufferA ??= new RunicLeylineAccumulatorSnapshotBuffer();
            _leylineBackBufferB ??= new RunicLeylineAccumulatorSnapshotBuffer();
            _leylineSnapshotBuffer ??= new DoubleBufferedSnapshot<RunicLeylineAccumulatorSnapshotBuffer>(_leylineBackBufferA);
            _leylineEngine.CaptureSnapshot(_leylineBackBufferB);
            _leylineSnapshotBuffer.Publish(_leylineBackBufferB);
            _leylineUseBufferA = true;
            _leylineInitialized = true;
        }
    }

    public void StepRunicLeylineAccumulators(ulong microTick)
    {
        if (!_leylineInitialized)
        {
            InitRunicLeylineAccumulators();
        }

        lock (_leylineLock)
        {
            if (_leylineEngine == null || _leylineSnapshotBuffer == null)
            {
                return;
            }

            while (_pendingLeylineRequests.TryDequeue(out var req))
            {
                ApplyLeylineCommand(req);
            }

            _leylineEngine.Step(microTick, _voxelWorld, _causalFluxBus, _unifiedPotentialField);
            var targetBuf = _leylineUseBufferA ? _leylineBackBufferA! : _leylineBackBufferB!;
            _leylineUseBufferA = !_leylineUseBufferA;
            _leylineEngine.CaptureSnapshot(targetBuf);
            _leylineSnapshotBuffer.Publish(targetBuf);
        }
    }

    public void RenderRunicLeylineAccumulators()
    {
        var snap = _leylineSnapshotBuffer?.Current;
        if (snap == null)
        {
            return;
        }

        EnsureLeylineVisualRoot();
        if (_leylineRoot == null || _leylinePlinthMesh == null || _leylineCrystalSpireMesh == null ||
            _leylineSurgeBellMesh == null || _leylineOverflowHaloMesh == null)
        {
            return;
        }

        bool refreshLabels = _lastLeylineLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastLeylineLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastLeylineLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < RunicLeylineAccumulatorEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_leylineNodeRoots[i] != null)
                {
                    _leylineNodeRoots[i]!.Visible = false;
                }
                continue;
            }

            ref readonly var node = ref snap.Nodes[i];
            EnsureLeylineNodeVisual(i);
            var root = _leylineNodeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            float yaw = MathF.Atan2(node.VeinDirection.X, node.VeinDirection.Z);
            root.Rotation = new GVector3(0.0f, yaw, 0.0f);

            var spire = _leylineSpireMeshes[i]!;
            float satScale = 0.72f + (0.48f * node.CrystalSaturation01);
            spire.Scale = new GVector3(satScale, 0.80f + (0.45f * node.CrystalSaturation01), satScale);
            if (_lastRenderedLeylineStatus[i] != node.Status)
            {
                spire.MaterialOverride = SelectLeylineMaterial(node.Status);
                _lastRenderedLeylineStatus[i] = node.Status;
            }

            var bell = _leylineBellMeshes[i]!;
            float bellSwing = node.BellResonance01 > 0.01f
                ? 0.16f * node.BellResonance01 * MathF.Sin((snap.Frame.MicroTickIndex * 0.28f) + node.NodeId)
                : 0.0f;
            bell.Rotation = new GVector3(bellSwing, 0.0f, 0.0f);

            var halo = _leylineHaloMeshes[i]!;
            halo.Visible = node.IsDischarging || node.IsOverflowVenting;
            if (halo.Visible)
            {
                halo.Rotation = new GVector3(0.0f, snap.Frame.MicroTickIndex * 0.12f, 0.0f);
                halo.MaterialOverride = node.IsOverflowVenting ? _leylineMatOverflowVent : _leylineMatDischarging;
            }

            if (refreshLabels && _leylineNodeLabels[i] != null)
            {
                _leylineNodeLabels[i]!.Text =
                    $"LEYLINE ACCUMULATOR #{node.NodeId} [{node.Status}]\n" +
                    $"Aether={node.StoredAether:F1}/{node.MaxCapacityAether:F0} ({node.CrystalSaturation01 * 100.0f:F0}%)\n" +
                    $"Seep={node.EarthVeinSeepageRate:F1} | Surge={node.SurgeDischargeRate:F1} | Vent={node.ManaOverflowVentRate:F1} | T={node.CrystalCoreTempC:F1}°C";
            }
        }
    }

    public string GetRunicLeylineAccumulatorsDebugLine()
    {
        var snap = LatestRunicLeylineSnapshot;
        if (snap == null)
        {
            return "Runic Leyline Accumulators: Offline";
        }
        CoreLeylineFrame f = snap.Frame;
        return $"Runic Leyline Accumulators: {f.ActiveNodeCount} (Seep:{f.SeepingCount} Sat:{f.SaturatedCount} Surge:{f.DischargingCount} Vent:{f.OverflowVentingCount}) | " +
               $"StoredAether: {f.TotalStoredAether:F1} | Seepage: {f.TotalSeepageRate:F1}/s | Surge: {f.TotalSurgeDischargeRate:F1}/s | " +
               $"T: {SimulationConstants.KelvinToCelsius(f.MeanCrystalCoreTempK):F1}°C [/leyline]";
    }

    public bool HandleRunicLeylineAccumulatorsCommand(string[] parts)
    {
        if (parts.Length == 0)
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ef]{GetRunicLeylineAccumulatorsDebugLine()}[/color]");
                return true;

            case "place":
                SVector3 pos = _cameraController != null
                    ? ResolveProceduralLeylineAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z + 2.5f)
                    : ResolveProceduralLeylineAnchor(_shelterCenterPos.X + 14.0f, _shelterCenterPos.Z - 9.0f);
                RunicLeylineReservoirRig rigMode = parts.Length >= 3 && parts[2].Equals("bell", StringComparison.OrdinalIgnoreCase)
                    ? RunicLeylineReservoirRig.SurgeDischargeBell
                    : RunicLeylineReservoirRig.EarthVeinPylon;
                _pendingLeylineRequests.Enqueue(new RunicLeylineCommandRequest(
                    RunicLeylineCommandKind.Place,
                    0u,
                    pos,
                    SVector3.UnitX,
                    RunicLeylineAccumulatorEngine.DefaultMaxCapacityAether,
                    rigMode));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued runic leyline accumulator placement ({rigMode}).[/color]");
                return true;

            case "discharge":
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id) && id > 0u)
                {
                    _pendingLeylineRequests.Enqueue(new RunicLeylineCommandRequest(
                        RunicLeylineCommandKind.TriggerDischarge,
                        id,
                        SVector3.Zero,
                        SVector3.UnitX,
                        0.0f,
                        RunicLeylineReservoirRig.SurgeDischargeBell));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued surge bell discharge for accumulator #{id}.[/color]");
                }
                else
                {
                    _pendingLeylineRequests.Enqueue(new RunicLeylineCommandRequest(
                        RunicLeylineCommandKind.TriggerAllDischarges,
                        0u,
                        SVector3.Zero,
                        SVector3.UnitX,
                        0.0f,
                        RunicLeylineReservoirRig.SurgeDischargeBell));
                    _commandChat?.AddLogMessage("[color=#88ff88]Queued surge bell discharge across all active leyline accumulators.[/color]");
                }
                return true;

            case "scale":
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float scale))
                {
                    _pendingLeylineRequests.Enqueue(new RunicLeylineCommandRequest(
                        RunicLeylineCommandKind.SetGlobalScale,
                        0u,
                        SVector3.Zero,
                        SVector3.UnitX,
                        scale,
                        RunicLeylineReservoirRig.EarthVeinPylon));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued earth-vein seepage scale update ({scale:F2}).[/color]");
                    return true;
                }
                break;

            case "reset":
                _pendingLeylineRequests.Enqueue(new RunicLeylineCommandRequest(
                    RunicLeylineCommandKind.Reset,
                    0u,
                    SVector3.Zero,
                    SVector3.UnitX,
                    0.0f,
                    RunicLeylineReservoirRig.EarthVeinPylon));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued runic leyline accumulators reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /leyline [status|place [pylon|bell]|discharge [id]|scale <factor>|reset][/color]");
        return true;
    }

    private void ApplyLeylineCommand(RunicLeylineCommandRequest req)
    {
        if (_leylineEngine == null) return;
        switch (req.Kind)
        {
            case RunicLeylineCommandKind.Place:
                _leylineEngine.RegisterAccumulator(req.Position, req.VeinDirection, req.FloatValue, 0.85f, req.RigMode);
                break;
            case RunicLeylineCommandKind.TriggerDischarge:
                _leylineEngine.TryTriggerDischarge(req.NodeId);
                break;
            case RunicLeylineCommandKind.TriggerAllDischarges:
                _leylineEngine.TriggerAllDischarges();
                break;
            case RunicLeylineCommandKind.SetGlobalScale:
                _leylineEngine.SetGlobalSeepageScale(req.FloatValue);
                break;
            case RunicLeylineCommandKind.Reset:
                _leylineEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralLeylineAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureLeylineVisualRoot()
    {
        if (_leylineRoot == null)
        {
            _leylineRoot = new Node3D { Name = "RunicLeylineAccumulatorsRoot" };
            AddChild(_leylineRoot);
        }

        _leylinePlinthMesh ??= BuildCwLeylinePlinthMesh(0.56f, 0.44f, 0.58f, 8);
        _leylineCrystalSpireMesh ??= BuildCwLeylineCrystalSpireMesh(0.28f, 1.35f, 6);
        _leylineSurgeBellMesh ??= BuildCwLeylineSurgeBellMesh(0.20f, 0.42f, 0.52f, 12);
        _leylineOverflowHaloMesh ??= BuildCwLeylineHaloMesh(0.52f, 0.68f, 0.08f, 14);

        _leylineMatDormant ??= MakeLeylineMaterial(new GColor(0.32f, 0.36f, 0.42f), 0.08f);
        _leylineMatSeeping ??= MakeLeylineMaterial(new GColor(0.22f, 0.78f, 0.68f), 0.52f);
        _leylineMatSaturated ??= MakeLeylineMaterial(new GColor(0.28f, 0.62f, 0.98f), 0.95f);
        _leylineMatDischarging ??= MakeLeylineMaterial(new GColor(0.76f, 0.45f, 0.98f), 1.35f);
        _leylineMatOverflowVent ??= MakeLeylineMaterial(new GColor(0.98f, 0.48f, 0.24f), 1.55f);
        _leylineMatRunestone ??= MakeLeylineMaterial(new GColor(0.38f, 0.41f, 0.46f), 0.03f);
        _leylineMatBellBronze ??= MakeLeylineMaterial(new GColor(0.74f, 0.60f, 0.32f), 0.08f);
    }

    private void EnsureLeylineNodeVisual(int idx)
    {
        if (_leylineNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"RunicLeylineAccumulator_{idx}" };
        _leylineRoot!.AddChild(nodeRoot);

        var plinth = new MeshInstance3D
        {
            Name = "EarthVeinPlinth",
            Mesh = _leylinePlinthMesh,
            MaterialOverride = _leylineMatRunestone
        };
        nodeRoot.AddChild(plinth);

        var spire = new MeshInstance3D
        {
            Name = "RuneCrystalReservoir",
            Mesh = _leylineCrystalSpireMesh,
            MaterialOverride = _leylineMatDormant,
            Position = new GVector3(0.0f, 0.58f, 0.0f)
        };
        nodeRoot.AddChild(spire);

        var bell = new MeshInstance3D
        {
            Name = "SurgeDischargeBell",
            Mesh = _leylineSurgeBellMesh,
            MaterialOverride = _leylineMatBellBronze,
            Position = new GVector3(0.0f, 2.25f, 0.0f)
        };
        nodeRoot.AddChild(bell);

        var halo = new MeshInstance3D
        {
            Name = "ManaWellOverflowHalo",
            Mesh = _leylineOverflowHaloMesh,
            MaterialOverride = _leylineMatDischarging,
            Position = new GVector3(0.0f, 1.45f, 0.0f),
            Visible = false
        };
        nodeRoot.AddChild(halo);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 2.85f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 4,
            Modulate = new GColor(0.84f, 0.94f, 1.0f)
        };
        nodeRoot.AddChild(label);

        _leylineNodeRoots[idx] = nodeRoot;
        _leylinePlinthMeshes[idx] = plinth;
        _leylineSpireMeshes[idx] = spire;
        _leylineBellMeshes[idx] = bell;
        _leylineHaloMeshes[idx] = halo;
        _leylineNodeLabels[idx] = label;
        _lastRenderedLeylineStatus[idx] = (RunicLeylineAccumulatorStatus)255;
    }

    private StandardMaterial3D? SelectLeylineMaterial(RunicLeylineAccumulatorStatus status) => status switch
    {
        RunicLeylineAccumulatorStatus.EarthVeinSeeping => _leylineMatSeeping,
        RunicLeylineAccumulatorStatus.CrystalSaturated => _leylineMatSaturated,
        RunicLeylineAccumulatorStatus.SurgeDischarging => _leylineMatDischarging,
        RunicLeylineAccumulatorStatus.ManaOverflowVenting => _leylineMatOverflowVent,
        _ => _leylineMatDormant
    };

    private static StandardMaterial3D MakeLeylineMaterial(GColor albedo, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Metallic = 0.42f,
        Roughness = 0.34f,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = emissionEnergy > 0.0f,
        Emission = albedo,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static void AddLeylineCwTriangle(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 outwardNormal)
    {
        GVector3 n = outwardNormal.LengthSquared() > 1e-6f ? outwardNormal.Normalized() : GVector3.Up;
        st.SetNormal(n);
        if ((v1 - v0).Cross(v2 - v0).Dot(n) < 0.0f)
        {
            st.AddVertex(v0);
            st.AddVertex(v1);
            st.AddVertex(v2);
        }
        else
        {
            st.AddVertex(v0);
            st.AddVertex(v2);
            st.AddVertex(v1);
        }
    }

    private static void AddLeylineCwQuad(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 v3,
        GVector3 outwardNormal)
    {
        AddLeylineCwTriangle(st, v0, v1, v2, outwardNormal);
        AddLeylineCwTriangle(st, v0, v2, v3, outwardNormal);
    }

    private static ArrayMesh BuildCwLeylinePlinthMesh(float baseRadius, float topRadius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var bottomCenter = GVector3.Zero;
        var topCenter = new GVector3(0.0f, height, 0.0f);

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var b0 = new GVector3(c0 * baseRadius, 0.0f, s0 * baseRadius);
            var b1 = new GVector3(c1 * baseRadius, 0.0f, s1 * baseRadius);
            var t0 = new GVector3(c0 * topRadius, height, s0 * topRadius);
            var t1 = new GVector3(c1 * topRadius, height, s1 * topRadius);

            GVector3 sideN = new GVector3(c0 + c1, 0.25f, s0 + s1).Normalized();
            AddLeylineCwQuad(st, b0, t0, t1, b1, sideN);
            AddLeylineCwTriangle(st, topCenter, t0, t1, GVector3.Up);
            AddLeylineCwTriangle(st, bottomCenter, b1, b0, GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwLeylineCrystalSpireMesh(float radius, float height, int facets)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float bodyTop = height * 0.72f;
        var bottomCenter = GVector3.Zero;
        var apex = new GVector3(0.0f, height, 0.0f);

        for (int i = 0; i < facets; i++)
        {
            float a0 = (i / (float)facets) * MathF.Tau;
            float a1 = ((i + 1) / (float)facets) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var b0 = new GVector3(c0 * radius, 0.0f, s0 * radius);
            var b1 = new GVector3(c1 * radius, 0.0f, s1 * radius);
            var m0 = new GVector3(c0 * radius * 0.88f, bodyTop, s0 * radius * 0.88f);
            var m1 = new GVector3(c1 * radius * 0.88f, bodyTop, s1 * radius * 0.88f);

            GVector3 sideN = new GVector3(c0 + c1, 0.0f, s0 + s1).Normalized();
            GVector3 tipN = new GVector3(c0 + c1, 0.65f, s0 + s1).Normalized();

            AddLeylineCwQuad(st, b0, m0, m1, b1, sideN);
            AddLeylineCwTriangle(st, m0, apex, m1, tipN);
            AddLeylineCwTriangle(st, bottomCenter, b1, b0, GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwLeylineSurgeBellMesh(float crownRadius, float lipRadius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float thickness = 0.045f;
        var crownTopCenter = new GVector3(0.0f, height, 0.0f);
        var crownInnerCenter = new GVector3(0.0f, height - thickness, 0.0f);

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var ot0 = new GVector3(c0 * crownRadius, height, s0 * crownRadius);
            var ot1 = new GVector3(c1 * crownRadius, height, s1 * crownRadius);
            var ob0 = new GVector3(c0 * lipRadius, 0.0f, s0 * lipRadius);
            var ob1 = new GVector3(c1 * lipRadius, 0.0f, s1 * lipRadius);

            float inCrown = MathF.Max(0.05f, crownRadius - thickness);
            float inLip = MathF.Max(0.08f, lipRadius - thickness);
            var it0 = new GVector3(c0 * inCrown, height - thickness, s0 * inCrown);
            var it1 = new GVector3(c1 * inCrown, height - thickness, s1 * inCrown);
            var ib0 = new GVector3(c0 * inLip, 0.0f, s0 * inLip);
            var ib1 = new GVector3(c1 * inLip, 0.0f, s1 * inLip);

            GVector3 outN = new GVector3(c0 + c1, 0.35f, s0 + s1).Normalized();
            GVector3 inN = -outN;

            AddLeylineCwQuad(st, ob0, ot0, ot1, ob1, outN);
            AddLeylineCwQuad(st, ib1, it1, it0, ib0, inN);
            AddLeylineCwTriangle(st, crownTopCenter, ot0, ot1, GVector3.Up);
            AddLeylineCwTriangle(st, crownInnerCenter, it1, it0, GVector3.Down);
            AddLeylineCwQuad(st, ib0, ob0, ob1, ib1, GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwLeylineHaloMesh(float innerRadius, float outerRadius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float hh = height * 0.5f;

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var ib0 = new GVector3(c0 * innerRadius, -hh, s0 * innerRadius);
            var ib1 = new GVector3(c1 * innerRadius, -hh, s1 * innerRadius);
            var it0 = new GVector3(c0 * innerRadius, hh, s0 * innerRadius);
            var it1 = new GVector3(c1 * innerRadius, hh, s1 * innerRadius);

            var ob0 = new GVector3(c0 * outerRadius, -hh, s0 * outerRadius);
            var ob1 = new GVector3(c1 * outerRadius, -hh, s1 * outerRadius);
            var ot0 = new GVector3(c0 * outerRadius, hh, s0 * outerRadius);
            var ot1 = new GVector3(c1 * outerRadius, hh, s1 * outerRadius);

            GVector3 outN = new GVector3(c0 + c1, 0.0f, s0 + s1).Normalized();
            GVector3 inN = -outN;

            AddLeylineCwQuad(st, ob0, ot0, ot1, ob1, outN);
            AddLeylineCwQuad(st, ib1, it1, it0, ib0, inN);
            AddLeylineCwQuad(st, it0, ot0, ot1, it1, GVector3.Up);
            AddLeylineCwQuad(st, ib0, ib1, ob1, ob0, GVector3.Down);
        }

        return st.Commit();
    }
}
