using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreSfhpFrame = Chimera.Core.Physics.GlacialAetherConduitSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="GlacialAetherConduitEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> superfluid heatpipes, fountain evaporator heads, and condenser fins (strict
/// <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh), displays
/// per-unit <see cref="Label3D"/> Landau-Tisza / London-Gorter / quench telemetry, exposes an F3
/// debug line, and handles <c>/conduit [status|place|heatload|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum SfhpCommandKind : byte
    {
        Place = 0,
        SetHeatLoad = 1,
        SetAllHeatLoad = 2,
        ResetQuench = 3,
        Reset = 4
    }

    private readonly record struct SfhpCommandRequest(
        SfhpCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 Axis,
        float FloatValue);

    private readonly object _sfhpLock = new();
    private GlacialAetherConduitEngine? _sfhpEngine;
    private DoubleBufferedSnapshot<GlacialAetherConduitSnapshotBuffer>? _sfhpSnapshotBuffer;
    private GlacialAetherConduitSnapshotBuffer? _sfhpBackBufferA;
    private GlacialAetherConduitSnapshotBuffer? _sfhpBackBufferB;
    private bool _sfhpUseBufferA = true;
    private readonly ConcurrentQueue<SfhpCommandRequest> _pendingSfhpRequests = new();
    private bool _sfhpInitialized;

    private Node3D? _sfhpRoot;
    private ArrayMesh? _sfhpEvaporatorMesh;
    private ArrayMesh? _sfhpPipeTubeMesh;
    private ArrayMesh? _sfhpCondenserFinMesh;

    private StandardMaterial3D? _sfhpMatPumping;
    private StandardMaterial3D? _sfhpMatFountainLocked;
    private StandardMaterial3D? _sfhpMatQuench;
    private StandardMaterial3D? _sfhpMatWarmup;
    private StandardMaterial3D? _sfhpMatOffline;
    private StandardMaterial3D? _sfhpMatEvaporatorCopper;

    private readonly Node3D?[] _sfhpNodeRoots = new Node3D?[GlacialAetherConduitEngine.MaxNodes];
    private readonly MeshInstance3D?[] _sfhpEvapMeshes = new MeshInstance3D?[GlacialAetherConduitEngine.MaxNodes];
    private readonly MeshInstance3D?[] _sfhpPipeMeshes = new MeshInstance3D?[GlacialAetherConduitEngine.MaxNodes];
    private readonly MeshInstance3D?[] _sfhpFinMeshes = new MeshInstance3D?[GlacialAetherConduitEngine.MaxNodes];
    private readonly Label3D?[] _sfhpNodeLabels = new Label3D?[GlacialAetherConduitEngine.MaxNodes];
    private readonly GlacialAetherConduitStatus[] _lastRenderedSfhpStatus =
        new GlacialAetherConduitStatus[GlacialAetherConduitEngine.MaxNodes];
    private ulong _lastSfhpLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<GlacialAetherConduitSnapshotBuffer>? GlacialAetherConduitSnapshotBuffer =>
        _sfhpSnapshotBuffer;

    public GlacialAetherConduitSnapshotBuffer? LatestGlacialAetherConduitSnapshot =>
        _sfhpSnapshotBuffer?.Current;

    public void InitGlacialAetherConduits()
    {
        SVector3 anchorA = ResolveProceduralSfhpAnchor(_shelterCenterPos.X + 8.0f, _shelterCenterPos.Z - 10.0f);
        SVector3 anchorB = ResolveProceduralSfhpAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z - 10.0f);

        lock (_sfhpLock)
        {
            _sfhpEngine ??= new GlacialAetherConduitEngine();
            _sfhpEngine.Reset();
            _sfhpEngine.AttachFluxBus(_causalFluxBus);
            _sfhpEngine.AttachUnifiedField(_unifiedPotentialField);

            _sfhpEngine.RegisterHeatpipe(
                anchorA,
                SVector3.UnitY,
                appliedHeatLoadWatts: 185.0f,
                pipeLengthMeters: 2.2f,
                channelDiameterM: 0.014f);
            _sfhpEngine.RegisterHeatpipe(
                anchorB,
                SVector3.UnitY,
                appliedHeatLoadWatts: 240.0f,
                pipeLengthMeters: 2.6f,
                channelDiameterM: 0.012f);

            _sfhpEngine.Step(0UL, _voxelWorld, _causalFluxBus, _unifiedPotentialField);

            _sfhpBackBufferA ??= new GlacialAetherConduitSnapshotBuffer();
            _sfhpBackBufferB ??= new GlacialAetherConduitSnapshotBuffer();
            _sfhpSnapshotBuffer ??= new DoubleBufferedSnapshot<GlacialAetherConduitSnapshotBuffer>(_sfhpBackBufferA);
            _sfhpEngine.CaptureSnapshot(_sfhpBackBufferB);
            _sfhpSnapshotBuffer.Publish(_sfhpBackBufferB);
            _sfhpUseBufferA = true;
            _sfhpInitialized = true;
        }
    }

    public void StepGlacialAetherConduits(ulong microTick)
    {
        if (!_sfhpInitialized)
        {
            InitGlacialAetherConduits();
        }

        lock (_sfhpLock)
        {
            if (_sfhpEngine == null || _sfhpSnapshotBuffer == null) return;

            while (_pendingSfhpRequests.TryDequeue(out var req))
            {
                ApplySfhpCommand(req);
            }

            _sfhpEngine.Step(microTick, _voxelWorld, _causalFluxBus, _unifiedPotentialField);
            var targetBuf = _sfhpUseBufferA ? _sfhpBackBufferA! : _sfhpBackBufferB!;
            _sfhpUseBufferA = !_sfhpUseBufferA;
            _sfhpEngine.CaptureSnapshot(targetBuf);
            _sfhpSnapshotBuffer.Publish(targetBuf);
        }
    }

    public void RenderGlacialAetherConduits()
    {
        var snap = _sfhpSnapshotBuffer?.Current;
        if (snap == null) return;

        EnsureSfhpVisualRoot();
        if (_sfhpRoot == null || _sfhpEvaporatorMesh == null || _sfhpPipeTubeMesh == null || _sfhpCondenserFinMesh == null)
        {
            return;
        }

        bool refreshLabels = _lastSfhpLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastSfhpLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastSfhpLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < GlacialAetherConduitEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_sfhpNodeRoots[i] != null) _sfhpNodeRoots[i]!.Visible = false;
                continue;
            }

            ref readonly var node = ref snap.Nodes[i];
            EnsureSfhpNodeVisual(i);
            var root = _sfhpNodeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            var pipe = _sfhpPipeMeshes[i]!;
            pipe.Scale = new GVector3(1.0f, MathF.Max(0.5f, node.PipeLengthMeters / 2.2f), 1.0f);

            var fin = _sfhpFinMeshes[i]!;
            fin.Position = new GVector3(0.0f, node.PipeLengthMeters, 0.0f);

            if (_lastRenderedSfhpStatus[i] != node.Status)
            {
                StandardMaterial3D? mat = SelectSfhpMaterial(node.Status);
                pipe.MaterialOverride = mat;
                fin.MaterialOverride = mat;
                _lastRenderedSfhpStatus[i] = node.Status;
            }

            if (refreshLabels && _sfhpNodeLabels[i] != null)
            {
                _sfhpNodeLabels[i]!.Text =
                    $"Aether Conduit #{node.NodeId} [{node.Status}]\n" +
                    $"Cold={node.EvaporatorTempK:F2}K | Aether={node.SuperfluidFraction01 * 100f:F0}%\n" +
                    $"WellP={node.FountainPressurePa:F0}Pa | Chill={node.HeatExtractionWatts:F1}";
            }
        }
    }

    public string GetGlacialAetherConduitsDebugLine()
    {
        var snap = LatestGlacialAetherConduitSnapshot;
        if (snap == null) return "Glacial Aether Conduits: Offline";
        CoreSfhpFrame f = snap.Frame;
        return $"Glacial Aether Conduits: {f.ActiveNodeCount} (Flow:{f.SuperfluidPumpingCount} WellLock:{f.FountainLockedCount} Quench:{f.QuenchBoilOffCount} Warm:{f.WarmupCount}) | " +
               $"Chill={f.TotalHeatExtractionW:F1} | Cold={f.MeanEvaporatorTempK:F2}K | Aether={f.MeanSuperfluidFraction01 * 100f:F0}% | WellP={f.MeanFountainPressurePa:F0}Pa [/conduit]";
    }

    public bool HandleGlacialAetherConduitsCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ef]{GetGlacialAetherConduitsDebugLine()}[/color]");
                return true;
            case "place":
                SVector3 p = _cameraController != null
                    ? ResolveProceduralSfhpAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z - 2.5f)
                    : ResolveProceduralSfhpAnchor(_shelterCenterPos.X + 14.0f, _shelterCenterPos.Z - 10.0f);
                _pendingSfhpRequests.Enqueue(new SfhpCommandRequest(
                    SfhpCommandKind.Place, 0u, p, SVector3.UnitY, 200.0f));
                _commandChat?.AddLogMessage("[color=#88ff88]Queued glacial aether conduit placement.[/color]");
                return true;
            case "heatload":
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float watts))
                {
                    uint id = parts.Length >= 4 && uint.TryParse(parts[3], out uint pid) ? pid : 0u;
                    _pendingSfhpRequests.Enqueue(new SfhpCommandRequest(
                        id == 0u ? SfhpCommandKind.SetAllHeatLoad : SfhpCommandKind.SetHeatLoad,
                        id, SVector3.Zero, SVector3.UnitY, watts));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued aether conduit heatload update ({watts:F1}).[/color]");
                    return true;
                }
                break;
            case "reset":
                if (parts.Length >= 3 && uint.TryParse(parts[2], out uint qid))
                {
                    _pendingSfhpRequests.Enqueue(new SfhpCommandRequest(
                        SfhpCommandKind.ResetQuench, qid, SVector3.Zero, SVector3.UnitY, 0.0f));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued quench reset for aether conduit #{qid}.[/color]");
                    return true;
                }
                _pendingSfhpRequests.Enqueue(new SfhpCommandRequest(
                    SfhpCommandKind.Reset, 0u, SVector3.Zero, SVector3.UnitY, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued glacial aether conduits reset.[/color]");
                return true;
        }
        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /conduit [status|place|heatload <load> [id]|reset [id]][/color]");
        return true;
    }

    private void ApplySfhpCommand(SfhpCommandRequest req)
    {
        if (_sfhpEngine == null) return;
        switch (req.Kind)
        {
            case SfhpCommandKind.Place:
                _sfhpEngine.RegisterHeatpipe(req.Position, req.Axis, req.FloatValue);
                break;
            case SfhpCommandKind.SetHeatLoad:
                _sfhpEngine.TrySetHeatLoad(req.NodeId, req.FloatValue);
                break;
            case SfhpCommandKind.SetAllHeatLoad:
                _sfhpEngine.SetGlobalHeatLoadWatts(req.FloatValue);
                break;
            case SfhpCommandKind.ResetQuench:
                _sfhpEngine.TryResetQuench(req.NodeId);
                break;
            case SfhpCommandKind.Reset:
                _sfhpEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralSfhpAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureSfhpVisualRoot()
    {
        if (_sfhpRoot == null)
        {
            _sfhpRoot = new Node3D { Name = "GlacialAetherConduitsRoot" };
            AddChild(_sfhpRoot);
        }

        _sfhpEvaporatorMesh ??= BuildSfhpCwPrismArrayMesh(0.26f, 0.42f, 10);
        _sfhpPipeTubeMesh ??= BuildSfhpCwPrismArrayMesh(0.11f, 2.20f, 10);
        _sfhpCondenserFinMesh ??= BuildSfhpCwPrismArrayMesh(0.32f, 0.24f, 8);

        _sfhpMatPumping ??= MakeSfhpMaterial(new GColor(0.20f, 0.85f, 0.98f), 0.8f);
        _sfhpMatFountainLocked ??= MakeSfhpMaterial(new GColor(0.36f, 0.58f, 1.00f), 1.1f);
        _sfhpMatQuench ??= MakeSfhpMaterial(new GColor(0.96f, 0.34f, 0.22f), 1.3f);
        _sfhpMatWarmup ??= MakeSfhpMaterial(new GColor(0.92f, 0.78f, 0.26f), 0.5f);
        _sfhpMatOffline ??= MakeSfhpMaterial(new GColor(0.34f, 0.38f, 0.44f), 0.0f);
        _sfhpMatEvaporatorCopper ??= MakeSfhpMaterial(new GColor(0.80f, 0.48f, 0.24f), 0.1f);
    }

    private void EnsureSfhpNodeVisual(int idx)
    {
        if (_sfhpNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"SfhpUnit_{idx}" };
        _sfhpRoot!.AddChild(nodeRoot);

        var evap = new MeshInstance3D
        {
            Name = "FountainEvaporator",
            Mesh = _sfhpEvaporatorMesh,
            MaterialOverride = _sfhpMatEvaporatorCopper
        };
        nodeRoot.AddChild(evap);

        var pipe = new MeshInstance3D
        {
            Name = "SuperfluidPipeColumn",
            Mesh = _sfhpPipeTubeMesh,
            MaterialOverride = _sfhpMatPumping
        };
        nodeRoot.AddChild(pipe);

        var fin = new MeshInstance3D
        {
            Name = "CondenserHead",
            Mesh = _sfhpCondenserFinMesh,
            MaterialOverride = _sfhpMatPumping,
            Position = new GVector3(0.0f, 2.20f, 0.0f)
        };
        nodeRoot.AddChild(fin);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 2.95f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 4,
            Modulate = new GColor(0.76f, 0.96f, 1.0f)
        };
        nodeRoot.AddChild(label);

        _sfhpNodeRoots[idx] = nodeRoot;
        _sfhpEvapMeshes[idx] = evap;
        _sfhpPipeMeshes[idx] = pipe;
        _sfhpFinMeshes[idx] = fin;
        _sfhpNodeLabels[idx] = label;
        _lastRenderedSfhpStatus[idx] = (GlacialAetherConduitStatus)255;
    }

    private StandardMaterial3D? SelectSfhpMaterial(GlacialAetherConduitStatus status) => status switch
    {
        GlacialAetherConduitStatus.FrictionlessFlow => _sfhpMatPumping,
        GlacialAetherConduitStatus.FountainLocked => _sfhpMatFountainLocked,
        GlacialAetherConduitStatus.QuenchBoilOff => _sfhpMatQuench,
        GlacialAetherConduitStatus.Warmup => _sfhpMatWarmup,
        _ => _sfhpMatOffline
    };

    private static StandardMaterial3D MakeSfhpMaterial(GColor albedo, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Metallic = 0.78f,
        Roughness = 0.24f,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = emissionEnergy > 0.0f,
        Emission = albedo,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static ArrayMesh BuildSfhpCwPrismArrayMesh(float radius, float height, int segments)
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

            var n0 = new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0));
            var n1 = new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1));

            // Side quad (CW winding for Godot front-face)
            st.SetNormal(n0);
            st.AddVertex(b0);
            st.SetNormal(n1);
            st.AddVertex(t1);
            st.SetNormal(n0);
            st.AddVertex(t0);

            st.SetNormal(n0);
            st.AddVertex(b0);
            st.SetNormal(n1);
            st.AddVertex(b1);
            st.SetNormal(n1);
            st.AddVertex(t1);

            // Top cap (CW when viewed from +Y)
            st.SetNormal(GVector3.Up);
            st.AddVertex(new GVector3(0.0f, height, 0.0f));
            st.SetNormal(GVector3.Up);
            st.AddVertex(t0);
            st.SetNormal(GVector3.Up);
            st.AddVertex(t1);

            // Bottom cap (CW when viewed from -Y)
            st.SetNormal(GVector3.Down);
            st.AddVertex(new GVector3(0.0f, 0.0f, 0.0f));
            st.SetNormal(GVector3.Down);
            st.AddVertex(b1);
            st.SetNormal(GVector3.Down);
            st.AddVertex(b0);
        }

        return st.Commit();
    }
}
