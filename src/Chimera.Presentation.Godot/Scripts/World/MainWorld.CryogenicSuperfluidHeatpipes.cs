using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreSfhpFrame = Chimera.Core.Physics.CryogenicSuperfluidHeatpipeSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="CryogenicSuperfluidHeatpipeEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> superfluid heatpipes, fountain evaporator heads, and condenser fins (strict
/// <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh), displays
/// per-unit <see cref="Label3D"/> Landau-Tisza / London-Gorter / quench telemetry, exposes an F3
/// debug line, and handles <c>/superfluid [status|place|heatload|reset]</c>.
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
    private CryogenicSuperfluidHeatpipeEngine? _sfhpEngine;
    private DoubleBufferedSnapshot<CryogenicSuperfluidHeatpipeSnapshotBuffer>? _sfhpSnapshotBuffer;
    private CryogenicSuperfluidHeatpipeSnapshotBuffer? _sfhpBackBufferA;
    private CryogenicSuperfluidHeatpipeSnapshotBuffer? _sfhpBackBufferB;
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

    private readonly Node3D?[] _sfhpNodeRoots = new Node3D?[CryogenicSuperfluidHeatpipeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _sfhpEvapMeshes = new MeshInstance3D?[CryogenicSuperfluidHeatpipeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _sfhpPipeMeshes = new MeshInstance3D?[CryogenicSuperfluidHeatpipeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _sfhpFinMeshes = new MeshInstance3D?[CryogenicSuperfluidHeatpipeEngine.MaxNodes];
    private readonly Label3D?[] _sfhpNodeLabels = new Label3D?[CryogenicSuperfluidHeatpipeEngine.MaxNodes];
    private readonly CryogenicHeatpipeStatus[] _lastRenderedSfhpStatus =
        new CryogenicHeatpipeStatus[CryogenicSuperfluidHeatpipeEngine.MaxNodes];
    private ulong _lastSfhpLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<CryogenicSuperfluidHeatpipeSnapshotBuffer>? CryogenicSuperfluidHeatpipeSnapshotBuffer =>
        _sfhpSnapshotBuffer;

    public CryogenicSuperfluidHeatpipeSnapshotBuffer? LatestCryogenicSuperfluidHeatpipeSnapshot =>
        _sfhpSnapshotBuffer?.Current;

    public void InitCryogenicSuperfluidHeatpipes()
    {
        SVector3 anchorA = ResolveProceduralSfhpAnchor(_shelterCenterPos.X + 8.0f, _shelterCenterPos.Z - 10.0f);
        SVector3 anchorB = ResolveProceduralSfhpAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z - 10.0f);

        lock (_sfhpLock)
        {
            _sfhpEngine ??= new CryogenicSuperfluidHeatpipeEngine();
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

            _sfhpBackBufferA ??= new CryogenicSuperfluidHeatpipeSnapshotBuffer();
            _sfhpBackBufferB ??= new CryogenicSuperfluidHeatpipeSnapshotBuffer();
            _sfhpSnapshotBuffer ??= new DoubleBufferedSnapshot<CryogenicSuperfluidHeatpipeSnapshotBuffer>(_sfhpBackBufferA);
            _sfhpEngine.CaptureSnapshot(_sfhpBackBufferB);
            _sfhpSnapshotBuffer.Publish(_sfhpBackBufferB);
            _sfhpUseBufferA = true;
            _sfhpInitialized = true;
        }
    }

    public void StepCryogenicSuperfluidHeatpipes(ulong microTick)
    {
        if (!_sfhpInitialized)
        {
            InitCryogenicSuperfluidHeatpipes();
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

    public void RenderCryogenicSuperfluidHeatpipes()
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

        for (int i = 0; i < CryogenicSuperfluidHeatpipeEngine.MaxNodes; i++)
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
                    $"He-II Pipe #{node.NodeId} [{node.Status}]\n" +
                    $"Tevap={node.EvaporatorTempK:F2}K | rho_s/rho={node.SuperfluidFraction01 * 100f:F0}%\n" +
                    $"Pf={node.FountainPressurePa:F0}Pa | Q={node.HeatExtractionWatts:F1}W";
            }
        }
    }

    public string GetCryogenicSuperfluidHeatpipesDebugLine()
    {
        var snap = LatestCryogenicSuperfluidHeatpipeSnapshot;
        if (snap == null) return "Cryogenic Superfluid Heatpipes: Offline";
        CoreSfhpFrame f = snap.Frame;
        return $"Cryo He-II Heatpipes: {f.ActiveNodeCount} (Pump:{f.SuperfluidPumpingCount} FntLock:{f.FountainLockedCount} Quench:{f.QuenchBoilOffCount} Warm:{f.WarmupCount}) | " +
               $"Q={f.TotalHeatExtractionW:F1}W | Tevap={f.MeanEvaporatorTempK:F2}K | rho_s={f.MeanSuperfluidFraction01 * 100f:F0}% | Pf={f.MeanFountainPressurePa:F0}Pa [/superfluid]";
    }

    public bool HandleCryogenicSuperfluidHeatpipesCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ef]{GetCryogenicSuperfluidHeatpipesDebugLine()}[/color]");
                return true;
            case "place":
                SVector3 p = _cameraController != null
                    ? ResolveProceduralSfhpAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z - 2.5f)
                    : ResolveProceduralSfhpAnchor(_shelterCenterPos.X + 14.0f, _shelterCenterPos.Z - 10.0f);
                _pendingSfhpRequests.Enqueue(new SfhpCommandRequest(
                    SfhpCommandKind.Place, 0u, p, SVector3.UnitY, 200.0f));
                _commandChat?.AddLogMessage("[color=#88ff88]Queued cryogenic superfluid heatpipe placement.[/color]");
                return true;
            case "heatload":
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float watts))
                {
                    uint id = parts.Length >= 4 && uint.TryParse(parts[3], out uint pid) ? pid : 0u;
                    _pendingSfhpRequests.Enqueue(new SfhpCommandRequest(
                        id == 0u ? SfhpCommandKind.SetAllHeatLoad : SfhpCommandKind.SetHeatLoad,
                        id, SVector3.Zero, SVector3.UnitY, watts));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued superfluid heatload update ({watts:F1} W).[/color]");
                    return true;
                }
                break;
            case "reset":
                if (parts.Length >= 3 && uint.TryParse(parts[2], out uint qid))
                {
                    _pendingSfhpRequests.Enqueue(new SfhpCommandRequest(
                        SfhpCommandKind.ResetQuench, qid, SVector3.Zero, SVector3.UnitY, 0.0f));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued quench reset for heatpipe #{qid}.[/color]");
                    return true;
                }
                _pendingSfhpRequests.Enqueue(new SfhpCommandRequest(
                    SfhpCommandKind.Reset, 0u, SVector3.Zero, SVector3.UnitY, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued cryogenic superfluid heatpipes reset.[/color]");
                return true;
        }
        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /superfluid [status|place|heatload <watts> [id]|reset [id]][/color]");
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
            _sfhpRoot = new Node3D { Name = "CryogenicSuperfluidHeatpipesRoot" };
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
        _lastRenderedSfhpStatus[idx] = (CryogenicHeatpipeStatus)255;
    }

    private StandardMaterial3D? SelectSfhpMaterial(CryogenicHeatpipeStatus status) => status switch
    {
        CryogenicHeatpipeStatus.SuperfluidPumping => _sfhpMatPumping,
        CryogenicHeatpipeStatus.FountainLocked => _sfhpMatFountainLocked,
        CryogenicHeatpipeStatus.QuenchBoilOff => _sfhpMatQuench,
        CryogenicHeatpipeStatus.Warmup => _sfhpMatWarmup,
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
            st.SetNormal(n0);
            st.AddVertex(t0);
            st.SetNormal(n1);
            st.AddVertex(t1);

            st.SetNormal(n0);
            st.AddVertex(b0);
            st.SetNormal(n1);
            st.AddVertex(t1);
            st.SetNormal(n1);
            st.AddVertex(b1);

            // Top cap (CW when viewed from +Y)
            st.SetNormal(GVector3.Up);
            st.AddVertex(new GVector3(0.0f, height, 0.0f));
            st.SetNormal(GVector3.Up);
            st.AddVertex(t1);
            st.SetNormal(GVector3.Up);
            st.AddVertex(t0);

            // Bottom cap (CW when viewed from -Y)
            st.SetNormal(GVector3.Down);
            st.AddVertex(new GVector3(0.0f, 0.0f, 0.0f));
            st.SetNormal(GVector3.Down);
            st.AddVertex(b0);
            st.SetNormal(GVector3.Down);
            st.AddVertex(b1);
        }

        return st.Commit();
    }
}
