using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CoreCryoSnapshotFrame = Chimera.Core.Physics.FrostLineBrineConduitSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="FrostLineBrineConduitEngine"/>.
/// Publishes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel chiller/junction nodes via <see cref="VoxelToolMeshBuilder"/> and CW-wound
/// octagonal frost-coated pipe segment <see cref="ArrayMesh"/> geometry (strict
/// <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// renders per-node <see cref="Label3D"/> thermofluid telemetry, and handles
/// <c>/frostline [status|place|inspect|purge|target &lt;tempC&gt;]</c>.
/// </summary>
public partial class MainWorld
{
    private enum CryoPipeCommandKind : byte
    {
        Place = 0,
        Purge = 1,
        SetTargetTempK = 2
    }

    private readonly record struct CryoPipeCommandRequest(
        CryoPipeCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        bool HasExplicitPosition,
        bool IsChiller);

    private readonly object _frostLineBrineConduitLock = new();
    private FrostLineBrineConduitEngine? _frostLineBrineConduitEngine;
    private DoubleBufferedSnapshot<FrostLineBrineConduitSnapshotBuffer>? _frostLineBrineConduitSnapshotBuffer;
    private readonly ConcurrentQueue<CryoPipeCommandRequest> _pendingCryoPipeRequests = new();
    private bool _frostLineBrineConduitsInitialized;

    private Node3D? _cryoPipesRoot;
    private ArrayMesh? _cryoChillerMesh;
    private ArrayMesh? _cryoJunctionMesh;
    private ArrayMesh? _cryoSegmentPipeMesh;
    private ArrayMesh? _cryoSegmentFrostMesh;
    private StandardMaterial3D? _cryoMatNominal;
    private StandardMaterial3D? _cryoMatFrosting;
    private StandardMaterial3D? _cryoMatSlushWarning;
    private StandardMaterial3D? _cryoMatBurst;
    private StandardMaterial3D? _cryoMatFrostSheath;

    private readonly Node3D?[] _cryoNodeRoots = new Node3D?[FrostLineBrineConduitEngine.MaxNodes];
    private readonly MeshInstance3D?[] _cryoNodeMeshes = new MeshInstance3D?[FrostLineBrineConduitEngine.MaxNodes];
    private readonly MeshInstance3D?[] _cryoSegmentPipeMeshes = new MeshInstance3D?[FrostLineBrineConduitEngine.MaxNodes];
    private readonly MeshInstance3D?[] _cryoSegmentFrostMeshes = new MeshInstance3D?[FrostLineBrineConduitEngine.MaxNodes];
    private readonly Label3D?[] _cryoNodeLabels = new Label3D?[FrostLineBrineConduitEngine.MaxNodes];
    private readonly FrostLineBrineConduitStatus[] _lastRenderedCryoStatus = new FrostLineBrineConduitStatus[FrostLineBrineConduitEngine.MaxNodes];
    private ulong _lastCryoLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for cryogenic brine pipes.</summary>
    public DoubleBufferedSnapshot<FrostLineBrineConduitSnapshotBuffer>? FrostLineBrineConduitSnapshotBuffer =>
        _frostLineBrineConduitSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the cryogenic brine pipe network.</summary>
    public FrostLineBrineConduitSnapshotBuffer? LatestFrostLineBrineConduitSnapshot =>
        _frostLineBrineConduitSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes a 4-node cryogenic brine cooling loop
    /// on procedural terrain and publishes the baseline snapshot.
    /// </summary>
    public void InitFrostLineBrineConduits()
    {
        SVector3 center = ResolveProceduralCryoPipeAnchor(_shelterCenterPos.X - 10.0f, _shelterCenterPos.Z + 10.0f);

        lock (_frostLineBrineConduitLock)
        {
            _frostLineBrineConduitEngine ??= new FrostLineBrineConduitEngine();
            _frostLineBrineConduitEngine.Reset();
            _frostLineBrineConduitEngine.AttachFluxBus(_causalFluxBus);

            SVector3 p0 = center;
            SVector3 p1 = ResolveProceduralCryoPipeAnchor(center.X + 4.0f, center.Z);
            SVector3 p2 = ResolveProceduralCryoPipeAnchor(center.X + 4.0f, center.Z + 4.0f);
            SVector3 p3 = ResolveProceduralCryoPipeAnchor(center.X, center.Z + 4.0f);

            uint n0 = _frostLineBrineConduitEngine.RegisterPipeNode(p0, nextNodeId: 0u, isChillerNode: true, initialTempK: 259.15f);
            uint n1 = _frostLineBrineConduitEngine.RegisterPipeNode(p1, nextNodeId: 0u, isChillerNode: false, initialTempK: 262.15f);
            uint n2 = _frostLineBrineConduitEngine.RegisterPipeNode(p2, nextNodeId: 0u, isChillerNode: false, initialTempK: 264.15f);
            uint n3 = _frostLineBrineConduitEngine.RegisterPipeNode(p3, nextNodeId: 0u, isChillerNode: false, initialTempK: 263.15f);

            _frostLineBrineConduitEngine.LinkPipeNodes(n0, n1);
            _frostLineBrineConduitEngine.LinkPipeNodes(n1, n2);
            _frostLineBrineConduitEngine.LinkPipeNodes(n2, n3);
            _frostLineBrineConduitEngine.LinkPipeNodes(n3, n0);

            _frostLineBrineConduitEngine.Step(0UL, _voxelWorld, fluxBus: _causalFluxBus);
            _frostLineBrineConduitSnapshotBuffer = _frostLineBrineConduitEngine.SnapshotBuffer;
            _frostLineBrineConduitsInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureFrostLineBrineConduitVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureFrostLineBrineConduitVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="FrostLineBrineConduitEngine"/> against <see cref="VoxelWorld"/>,
    /// and publishes an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepFrostLineBrineConduits(ulong microTick)
    {
        lock (_frostLineBrineConduitLock)
        {
            if (!_frostLineBrineConduitsInitialized || _frostLineBrineConduitEngine == null || _frostLineBrineConduitSnapshotBuffer == null)
            {
                InitFrostLineBrineConduits();
            }

            FrostLineBrineConduitEngine engine = _frostLineBrineConduitEngine!;
            DrainCryoPipeCommandsLocked(engine);
            engine.Step(microTick, _voxelWorld, fluxBus: _causalFluxBus);
            _frostLineBrineConduitSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel
    /// node assemblies, CW-wound frost-coated pipe segments, frost sheaths, and <see cref="Label3D"/> telemetry.
    /// </summary>
    public void RenderFrostLineBrineConduits()
    {
        FrostLineBrineConduitSnapshotBuffer? snap = _frostLineBrineConduitSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureFrostLineBrineConduitVisuals();
        if (_cryoPipesRoot == null)
        {
            return;
        }

        bool anyActive = snap.NodeCount > 0 && !_isPaused;
        _cryoPipesRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastCryoLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastCryoLabelRefreshTick = labelBucket;
        }

        int count = Math.Min(snap.NodeCount, FrostLineBrineConduitEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            ref readonly FrostLineBrineConduitNode node = ref snap.Nodes[i];
            Node3D? nodeRoot = _cryoNodeRoots[i];
            MeshInstance3D? nodeMesh = _cryoNodeMeshes[i];
            MeshInstance3D? segPipe = _cryoSegmentPipeMeshes[i];
            MeshInstance3D? segFrost = _cryoSegmentFrostMeshes[i];
            Label3D? label = _cryoNodeLabels[i];

            if (nodeRoot == null || nodeMesh == null || segPipe == null || segFrost == null || label == null)
            {
                continue;
            }

            if (node.IsActive == 0)
            {
                nodeRoot.Visible = false;
                segPipe.Visible = false;
                segFrost.Visible = false;
                continue;
            }

            nodeRoot.Visible = true;
            nodeRoot.Position = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);
            nodeMesh.Mesh = node.IsChillerNode != 0 ? _cryoChillerMesh : _cryoJunctionMesh;

            StandardMaterial3D stateMat = ResolveMaterialForStatus(node.Status);
            nodeMesh.MaterialOverride = stateMat;

            // Update CW-wound frost-coated pipe segment connecting this node to NextNodeId
            if (node.NextNodeId != 0u && TryFindSnapshotNode(snap, node.NextNodeId, out FrostLineBrineConduitNode nextNode))
            {
                GVector3 pipeOffset = new(0.0f, 0.42f, 0.0f);
                GVector3 start = new GVector3(node.Position.X, node.Position.Y, node.Position.Z) + pipeOffset;
                GVector3 end = new GVector3(nextNode.Position.X, nextNode.Position.Y, nextNode.Position.Z) + pipeOffset;
                GVector3 diff = end - start;
                float length = diff.Length();

                if (length > 0.08f)
                {
                    GVector3 dir = diff / length;
                    GVector3 zAxis = -dir;
                    GVector3 up = MathF.Abs(dir.Y) > 0.95f ? GVector3.Forward : GVector3.Up;
                    GVector3 xAxis = up.Cross(zAxis).Normalized();
                    GVector3 yAxis = zAxis.Cross(xAxis).Normalized();

                    float radiusScale = node.PipeRadiusM / FrostLineBrineConduitEngine.DefaultPipeRadiusM;
                    segPipe.Visible = true;
                    segPipe.Position = start;
                    segPipe.Basis = new Basis(xAxis * radiusScale, yAxis * radiusScale, zAxis * length);
                    segPipe.MaterialOverride = stateMat;

                    bool showFrost = node.FrostThicknessMm >= 0.4f && !node.IsBurst;
                    segFrost.Visible = showFrost;
                    if (showFrost)
                    {
                        float frostRadial = radiusScale * (0.82f + Math.Clamp(node.FrostThicknessMm / 22.0f, 0.0f, 0.75f));
                        segFrost.Position = start;
                        segFrost.Basis = new Basis(xAxis * frostRadial, yAxis * frostRadial, zAxis * length);
                    }
                }
                else
                {
                    segPipe.Visible = false;
                    segFrost.Visible = false;
                }
            }
            else
            {
                segPipe.Visible = false;
                segFrost.Visible = false;
            }

            bool statusChanged = _lastRenderedCryoStatus[i] != node.Status;
            _lastRenderedCryoStatus[i] = node.Status;

            if (refreshLabels || statusChanged)
            {
                UpdateNodeTelemetryLabel(label, in node);
            }
        }

        for (int i = count; i < FrostLineBrineConduitEngine.MaxNodes; i++)
        {
            if (_cryoNodeRoots[i] != null) _cryoNodeRoots[i]!.Visible = false;
            if (_cryoSegmentPipeMeshes[i] != null) _cryoSegmentPipeMeshes[i]!.Visible = false;
            if (_cryoSegmentFrostMeshes[i] != null) _cryoSegmentFrostMeshes[i]!.Visible = false;
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetFrostLineBrineConduitsDebugLine()
    {
        FrostLineBrineConduitSnapshotBuffer? snap = LatestFrostLineBrineConduitSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Frost-Line Brine Conduits: Offline";
        }

        CoreCryoSnapshotFrame s = snap.Summary;
        float meanC = SimulationConstants.KelvinToCelsius(s.MeanBrineTempK);
        float minC = SimulationConstants.KelvinToCelsius(s.MinBrineTempK);
        float targetC = SimulationConstants.KelvinToCelsius(snap.ChillerTargetTempK);

        return string.Format(
            CultureInfo.InvariantCulture,
            "Frost-Line Conduits: Nodes={0} (Chillers={1}, Burst={2}) | Mean={3:F1}°C (Min={4:F1}°C, Target={5:F1}°C) | MaxP={6:F0} kPa | Flow={7:F2} kg/s | Chill={8:+0.0;-0.0;0.0} | Frost={9:F1}mm | FrozenVoxels={10} [/frostline]",
            s.ActiveNodeCount,
            s.ChillerNodeCount,
            s.BurstNodeCount,
            meanC,
            minC,
            targetC,
            s.MaxPressureKpa,
            s.TotalMassFlowKgPerSec,
            s.TotalEnthalpyFluxKw,
            s.MeanFrostThicknessMm,
            s.VoxelsFrozenCount);
    }

    /// <summary>
    /// Handles <c>/frostline [place|inspect|status|purge|target &lt;tempC&gt;]</c> Command Chat directives
    /// for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleFrostLineBrineConduitsCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/frostline" && verb != "frostline")
        {
            return false;
        }

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "place":
            {
                SVector3 targetPos = default;
                bool hasCoords = false;
                bool isChiller = false;

                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                    isChiller = parts.Length >= 6 && parts[5].Equals("chiller", StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    for (int i = 2; i < parts.Length; i++)
                    {
                        if (parts[i].Equals("chiller", StringComparison.OrdinalIgnoreCase))
                        {
                            isChiller = true;
                            break;
                        }
                    }
                }

                _pendingCryoPipeRequests.Enqueue(new CryoPipeCommandRequest(
                    CryoPipeCommandKind.Place,
                    NodeId: 0u,
                    Position: targetPos,
                    FloatValue: 0.0f,
                    HasExplicitPosition: hasCoords,
                    IsChiller: isChiller));

                _commandChat?.AddLogMessage(isChiller
                    ? "[color=#4dd0e1]❄ Frost-Line Conduit:[/color] Chiller rune node placement queued into loop."
                    : "[color=#4dd0e1]❄ Frost-Line Conduit:[/color] Conduit node placement queued into loop.");
                TriggerAlertBanner("❄ Frost-Line Conduit Queued", 2.0f, new GColor(0.32f, 0.88f, 0.98f));
                return true;
            }

            case "purge":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingCryoPipeRequests.Enqueue(new CryoPipeCommandRequest(
                    CryoPipeCommandKind.Purge,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: 0.0f,
                    HasExplicitPosition: false,
                    IsChiller: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#80deea]↺ Frost-Line Conduit #{nodeId}:[/color] Ice purge & pressure repair queued."
                    : "[color=#80deea]↺ Frost-Line Conduits:[/color] Full loop ice purge & rupture repair queued.");
                return true;
            }

            case "target":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float targetC) ||
                    !float.IsFinite(targetC))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /frostline target <tempCelsius>");
                    return true;
                }

                float targetK = Math.Clamp(
                    SimulationConstants.CelsiusToKelvin(targetC),
                    FrostLineBrineConduitEngine.MinChillerTargetTempK,
                    FrostLineBrineConduitEngine.MaxChillerTargetTempK);

                _pendingCryoPipeRequests.Enqueue(new CryoPipeCommandRequest(
                    CryoPipeCommandKind.SetTargetTempK,
                    NodeId: 0u,
                    Position: default,
                    FloatValue: targetK,
                    HasExplicitPosition: false,
                    IsChiller: false));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]❄ Frost-Line Chiller:[/color] Target frost temp set to {0:F1}°C ({1:F1} K).",
                    SimulationConstants.KelvinToCelsius(targetK),
                    targetK));
                return true;
            }

            case "inspect":
            {
                FrostLineBrineConduitSnapshotBuffer? snap = LatestFrostLineBrineConduitSnapshot;
                if (snap == null || !snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]❄ Frost-Line Conduits:[/color] No active nodes to inspect.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                FrostLineBrineConduitNode inspected = default;
                bool found = false;
                if (hasId)
                {
                    found = TryFindSnapshotNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestSnapshotNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]❄ Frost-Line Conduit #{requestedId}:[/color] Node not found.");
                    return true;
                }

                float freezeC = SimulationConstants.KelvinToCelsius(inspected.EutecticFreezeTempK);
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]🔍 Frost-Line #{0} [{1}, {2}][/color] @ ({3:F1},{4:F1},{5:F1}) -> Next #{6}\n" +
                    "  Temp: {7:F2}°C ({8:F2} K) | Brine Freeze: {9:F2}°C ({10:F2} K) @ {11:P1} salt\n" +
                    "  Pressure: {12:F1} kPa (Drop={13:F2} kPa) | Flow: {14:F2} kg/s (Swirl={15:F0})\n" +
                    "  Chill Flux: {16:+0.00;-0.00;0.00} | Vented: {17:F1} | Frost Rime: {18:F2} mm",
                    inspected.NodeId,
                    inspected.IsChillerNode != 0 ? "CHILLER" : "PIPE",
                    inspected.Status,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.NextNodeId,
                    inspected.BrineTempC, inspected.BrineTempK,
                    freezeC, inspected.EutecticFreezeTempK, inspected.SalinityMassFraction,
                    inspected.PressureKpa, inspected.PressureDropKpa,
                    inspected.MassFlowKgPerSec, inspected.ReynoldsNumber,
                    inspected.EnthalpyFluxKw, inspected.VentedEnthalpyKj, inspected.FrostThicknessMm));
                return true;
            }

            case "status":
            default:
            {
                FrostLineBrineConduitSnapshotBuffer? snap = LatestFrostLineBrineConduitSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]❄ Frost-Line Conduits:[/color] Not yet initialized.");
                    return true;
                }

                CoreCryoSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]❄ Frost-Line Brine Conduits ({0} nodes, {1} chillers, {2} burst, Target={3:F1}°C):[/color] " +
                    "Mean={4:F1}°C | Min={5:F1}°C | MaxP={6:F0} kPa | Flow={7:F2} kg/s | Chill={8:+0.0;-0.0;0.0} | Vented={9:F0} | Frost={10:F1}mm | VoxelsFrozen={11}",
                    s.ActiveNodeCount,
                    s.ChillerNodeCount,
                    s.BurstNodeCount,
                    SimulationConstants.KelvinToCelsius(snap.ChillerTargetTempK),
                    SimulationConstants.KelvinToCelsius(s.MeanBrineTempK),
                    SimulationConstants.KelvinToCelsius(s.MinBrineTempK),
                    s.MaxPressureKpa,
                    s.TotalMassFlowKgPerSec,
                    s.TotalEnthalpyFluxKw,
                    s.TotalVentedEnthalpyKj,
                    s.MeanFrostThicknessMm,
                    s.VoxelsFrozenCount));

                int limit = Math.Min(snap.NodeCount, 8);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly FrostLineBrineConduitNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • #{0} [{1}|{2}] -> #{3} @ ({4:F1},{5:F1},{6:F1}): {7:F1}°C | {8:F0} kPa | {9:F2} kg/s | Chill={10:+0.0;-0.0;0.0} | Frost={11:F1}mm",
                        n.NodeId,
                        n.IsChillerNode != 0 ? "CHILLER" : "PIPE",
                        n.Status,
                        n.NextNodeId,
                        n.Position.X, n.Position.Y, n.Position.Z,
                        n.BrineTempC,
                        n.PressureKpa,
                        n.MassFlowKgPerSec,
                        n.EnthalpyFluxKw,
                        n.FrostThicknessMm));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralCryoPipeAnchor(float targetX, float targetZ)
    {
        int wx = (int)MathF.Floor(targetX);
        int wz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(wx, wz) : _shelterCenterPos.Y;

        if (_voxelWorld != null)
        {
            int scanStartY = (int)MathF.Floor(surfaceY) + 4;
            int scanEndY = Math.Max(4, scanStartY - 24);
            for (int y = scanStartY; y >= scanEndY; y--)
            {
                if (_voxelWorld.GetVoxel(wx, y, wz).IsSolid &&
                    _voxelWorld.GetVoxel(wx, y + 1, wz).IsAir &&
                    _voxelWorld.GetVoxel(wx, y + 2, wz).IsAir)
                {
                    return new SVector3(wx + 0.5f, y + 1.0f, wz + 0.5f);
                }
            }
        }

        return new SVector3(wx + 0.5f, surfaceY + 1.0f, wz + 0.5f);
    }

    private void DrainCryoPipeCommandsLocked(FrostLineBrineConduitEngine engine)
    {
        while (_pendingCryoPipeRequests.TryDequeue(out CryoPipeCommandRequest req))
        {
            switch (req.Kind)
            {
                case CryoPipeCommandKind.Place:
                {
                    SVector3 placePos;
                    if (req.HasExplicitPosition)
                    {
                        placePos = req.Position;
                    }
                    else
                    {
                        SVector3 heroPos;
                        lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                        placePos = ResolveProceduralCryoPipeAnchor(heroPos.X + 2.5f, heroPos.Z + 1.5f);
                    }

                    ReadOnlySpan<FrostLineBrineConduitNode> existing = engine.Nodes;
                    uint prevId = existing.Length > 0 ? existing[existing.Length - 1].NodeId : 0u;
                    uint loopTargetId = existing.Length > 0 ? existing[0].NodeId : 0u;

                    uint newId = engine.RegisterPipeNode(
                        placePos,
                        nextNodeId: loopTargetId,
                        isChillerNode: req.IsChiller,
                        initialTempK: engine.ChillerTargetTempK + 3.0f);

                    if (newId > 0u)
                    {
                        if (prevId > 0u)
                        {
                            engine.LinkPipeNodes(prevId, newId);
                        }

                        if (_voxelWorld != null)
                        {
                            int bx = (int)MathF.Floor(placePos.X);
                            int by = (int)MathF.Floor(placePos.Y);
                            int bz = (int)MathF.Floor(placePos.Z);
                            _voxelWorld.SetVoxel(bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.MetalSteel));
                            RequestRemesh(RemeshWriter.Construction);
                        }
                    }
                    break;
                }

                case CryoPipeCommandKind.Purge:
                    if (req.NodeId > 0u)
                    {
                        engine.PurgeAndRepairNode(req.NodeId);
                    }
                    else
                    {
                        engine.PurgeAllBurstNodes();
                    }
                    break;

                case CryoPipeCommandKind.SetTargetTempK:
                    engine.SetChillerTargetTempK(req.FloatValue);
                    break;
            }
        }
    }

    private StandardMaterial3D ResolveMaterialForStatus(FrostLineBrineConduitStatus status) =>
        status switch
        {
            FrostLineBrineConduitStatus.BurstFrozen or FrostLineBrineConduitStatus.BurstOverpressure => _cryoMatBurst!,
            FrostLineBrineConduitStatus.SlushWarning => _cryoMatSlushWarning!,
            FrostLineBrineConduitStatus.Frosting => _cryoMatFrosting!,
            _ => _cryoMatNominal!
        };

    private static void UpdateNodeTelemetryLabel(Label3D label, in FrostLineBrineConduitNode node)
    {
        string role = node.IsChillerNode != 0 ? "CHILLER" : "CONDUIT";
        if (node.IsBurst)
        {
            label.Modulate = new GColor(1.0f, 0.30f, 0.25f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "FROST-LINE #{0} [{1} | {2}]\n{3:F1}°C | {4:F0} kPa | VENTED {5:F0} | /frostline purge {0}",
                node.NodeId, role, node.Status, node.BrineTempC, node.PressureKpa, node.VentedEnthalpyKj);
            return;
        }

        label.Modulate = node.Status switch
        {
            FrostLineBrineConduitStatus.SlushWarning => new GColor(1.0f, 0.80f, 0.28f),
            FrostLineBrineConduitStatus.Frosting => new GColor(0.65f, 0.94f, 1.0f),
            _ => new GColor(0.38f, 0.92f, 0.96f)
        };

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "FROST-LINE #{0} [{1} | {2}]\n{3:F1}°C | {4:F0} kPa | {5:F2} kg/s | Chill {6:+0.0;-0.0;0.0} | Frost {7:F1}mm",
            node.NodeId, role, node.Status, node.BrineTempC, node.PressureKpa,
            node.MassFlowKgPerSec, node.EnthalpyFluxKw, node.FrostThicknessMm);
    }

    private static bool TryFindSnapshotNode(FrostLineBrineConduitSnapshotBuffer snap, uint nodeId, out FrostLineBrineConduitNode node)
    {
        int count = Math.Min(snap.NodeCount, FrostLineBrineConduitEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            if (snap.Nodes[i].NodeId == nodeId && snap.Nodes[i].IsActive != 0)
            {
                node = snap.Nodes[i];
                return true;
            }
        }

        node = default;
        return false;
    }

    private static bool TryFindNearestSnapshotNode(FrostLineBrineConduitSnapshotBuffer snap, SVector3 pos, out FrostLineBrineConduitNode node)
    {
        int count = Math.Min(snap.NodeCount, FrostLineBrineConduitEngine.MaxNodes);
        float bestDistSq = float.MaxValue;
        bool found = false;
        node = default;

        for (int i = 0; i < count; i++)
        {
            if (snap.Nodes[i].IsActive == 0)
            {
                continue;
            }

            float dSq = SVector3.DistanceSquared(snap.Nodes[i].Position, pos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                node = snap.Nodes[i];
                found = true;
            }
        }

        return found;
    }

    private void EnsureFrostLineBrineConduitVisuals()
    {
        if (_cryoPipesRoot != null && IsInstanceValid(_cryoPipesRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _cryoPipesRoot = new Node3D { Name = "FrostLineBrineConduitsRoot", Visible = false };
        AddChild(_cryoPipesRoot);

        _cryoChillerMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildCryoChillerMicroVoxels());
        _cryoJunctionMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildCryoJunctionMicroVoxels());
        _cryoSegmentPipeMesh ??= BuildOctagonalPipeArrayMesh(
            radius: 0.14f,
            baseColor: new GColor(0.24f, 0.44f, 0.56f),
            highlightColor: new GColor(0.58f, 0.84f, 0.96f),
            shadowColor: new GColor(0.12f, 0.22f, 0.30f));
        _cryoSegmentFrostMesh ??= BuildOctagonalPipeArrayMesh(
            radius: 0.19f,
            baseColor: new GColor(0.76f, 0.93f, 1.0f),
            highlightColor: new GColor(0.95f, 0.99f, 1.0f),
            shadowColor: new GColor(0.52f, 0.78f, 0.92f));

        _cryoMatNominal ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.15f, 0.65f, 0.82f),
            EmissionEnergyMultiplier = 0.22f,
            Metallic = 0.55f,
            Roughness = 0.36f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _cryoMatFrosting ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.45f, 0.88f, 1.0f),
            EmissionEnergyMultiplier = 0.45f,
            Metallic = 0.32f,
            Roughness = 0.24f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _cryoMatSlushWarning ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.95f, 0.68f, 0.15f),
            EmissionEnergyMultiplier = 0.65f,
            Metallic = 0.45f,
            Roughness = 0.35f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _cryoMatBurst ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.98f, 0.20f, 0.16f),
            EmissionEnergyMultiplier = 0.95f,
            Metallic = 0.40f,
            Roughness = 0.45f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _cryoMatFrostSheath ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.72f, 0.94f, 1.0f),
            EmissionEnergyMultiplier = 0.30f,
            Metallic = 0.05f,
            Roughness = 0.18f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < FrostLineBrineConduitEngine.MaxNodes; i++)
        {
            var nodeRoot = new Node3D { Name = $"CryoPipeNode_{i}", Visible = false };
            var nodeMesh = new MeshInstance3D
            {
                Name = $"CryoAssembly_{i}",
                Mesh = _cryoJunctionMesh,
                MaterialOverride = _cryoMatNominal
            };
            var label = new Label3D
            {
                Name = $"CryoTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 1.85f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            nodeRoot.AddChild(nodeMesh);
            nodeRoot.AddChild(label);
            _cryoPipesRoot.AddChild(nodeRoot);

            var segPipe = new MeshInstance3D
            {
                Name = $"CryoSegmentPipe_{i}",
                Mesh = _cryoSegmentPipeMesh,
                MaterialOverride = _cryoMatNominal,
                Visible = false
            };
            var segFrost = new MeshInstance3D
            {
                Name = $"CryoSegmentFrost_{i}",
                Mesh = _cryoSegmentFrostMesh,
                MaterialOverride = _cryoMatFrostSheath,
                Visible = false
            };

            _cryoPipesRoot.AddChild(segPipe);
            _cryoPipesRoot.AddChild(segFrost);

            _cryoNodeRoots[i] = nodeRoot;
            _cryoNodeMeshes[i] = nodeMesh;
            _cryoSegmentPipeMeshes[i] = segPipe;
            _cryoSegmentFrostMeshes[i] = segFrost;
            _cryoNodeLabels[i] = label;
        }
    }

    /// <summary>
    /// Builds a unit-length (z = 0 to z = -1) octagonal frost-coated pipe <see cref="ArrayMesh"/>
    /// with strict Godot 4 Clockwise (CW) front-facing winding and baked pixel-theory vertex shading.
    /// </summary>
    private static ArrayMesh BuildOctagonalPipeArrayMesh(
        float radius,
        GColor baseColor,
        GColor highlightColor,
        GColor shadowColor)
    {
        const int Sides = 8;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const float zNear = 0.0f;
        const float zFar = -1.0f;

        for (int s = 0; s < Sides; s++)
        {
            float a0 = (s / (float)Sides) * MathF.Tau;
            float a1 = ((s + 1) / (float)Sides) * MathF.Tau;
            float aMid = 0.5f * (a0 + a1);

            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            GVector3 normal = new(MathF.Cos(aMid), MathF.Sin(aMid), 0.0f);
            GColor faceColor = normal.Y > 0.35f
                ? highlightColor
                : (normal.Y < -0.35f ? shadowColor : baseColor);

            GVector3 p0 = new(c0 * radius, s0 * radius, zNear);
            GVector3 p1 = new(c0 * radius, s0 * radius, zFar);
            GVector3 p2 = new(c1 * radius, s1 * radius, zFar);
            GVector3 p3 = new(c1 * radius, s1 * radius, zNear);

            // Strict Godot 4 CW front-facing winding: (p0, p2, p1) and (p0, p3, p2)
            st.SetNormal(normal);
            st.SetColor(faceColor);
            st.AddVertex(p0);
            st.AddVertex(p2);
            st.AddVertex(p1);

            st.SetNormal(normal);
            st.SetColor(faceColor);
            st.AddVertex(p0);
            st.AddVertex(p3);
            st.AddVertex(p2);

            // Near end cap (+Z normal, CW from +Z)
            GVector3 centerNear = new(0.0f, 0.0f, zNear);
            st.SetNormal(GVector3.Back);
            st.SetColor(baseColor);
            st.AddVertex(centerNear);
            st.AddVertex(p3);
            st.AddVertex(p0);

            // Far end cap (-Z normal, CW from -Z)
            GVector3 centerFar = new(0.0f, 0.0f, zFar);
            st.SetNormal(GVector3.Forward);
            st.SetColor(shadowColor);
            st.AddVertex(centerFar);
            st.AddVertex(p1);
            st.AddVertex(p2);
        }

        return st.Commit();
    }

    private static ToolMicroVoxel[] BuildCryoChillerMicroVoxels() => new[]
    {
        new ToolMicroVoxel(new SVector3(0.0f, 0.12f, 0.0f), new SVector3(0.96f, 0.24f, 0.96f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockObsidian),
        new ToolMicroVoxel(new SVector3(0.0f, 0.34f, 0.0f), new SVector3(0.76f, 0.20f, 0.76f), VoxelToolModelGenerator.SteelBody, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(-0.28f, 0.68f, 0.0f), new SVector3(0.18f, 0.50f, 0.58f), 0xFF4FB3D9u, MaterialId.SolidIce),
        new ToolMicroVoxel(new SVector3(0.28f, 0.68f, 0.0f), new SVector3(0.18f, 0.50f, 0.58f), 0xFF4FB3D9u, MaterialId.SolidIce),
        new ToolMicroVoxel(new SVector3(0.0f, 0.62f, 0.0f), new SVector3(0.36f, 0.38f, 0.44f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.0f, 0.98f, 0.0f), new SVector3(0.54f, 0.26f, 0.54f), 0xFF9BE7FFu, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 1.24f, 0.0f), new SVector3(0.26f, 0.24f, 0.26f), VoxelToolModelGenerator.SteelHighlight, MaterialId.MetalSteel)
    };

    private static ToolMicroVoxel[] BuildCryoJunctionMicroVoxels() => new[]
    {
        new ToolMicroVoxel(new SVector3(0.0f, 0.12f, 0.0f), new SVector3(0.56f, 0.24f, 0.56f), VoxelToolModelGenerator.SteelShadow, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 0.42f, 0.0f), new SVector3(0.34f, 0.36f, 0.34f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 0.68f, 0.0f), new SVector3(0.42f, 0.20f, 0.42f), 0xFF7AD7F0u, MaterialId.SolidIce),
        new ToolMicroVoxel(new SVector3(0.0f, 0.88f, 0.0f), new SVector3(0.20f, 0.18f, 0.20f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper)
    };
}
