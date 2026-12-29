using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreTbcFrame = Chimera.Core.Physics.EmberBrineRuneCellSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="EmberBrineRuneCellEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> brine cell stacks and anode/cathode plates (strict
/// <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh), displays
/// per-unit <see cref="Label3D"/> Seebeck/Soret/Butler-Volmer telemetry, exposes an F3 debug line,
/// and handles <c>/embercell [status|place|load|clean|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum TbcCommandKind : byte
    {
        Place = 0,
        SetLoad = 1,
        SetGlobalScale = 2,
        Clean = 3,
        Reset = 4
    }

    private readonly record struct TbcCommandRequest(
        TbcCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        EmberBrineRuneCouple Couple);

    private readonly object _tbcLock = new();
    private EmberBrineRuneCellEngine? _tbcEngine;
    private DoubleBufferedSnapshot<EmberBrineRuneCellSnapshotBuffer>? _tbcSnapshotBuffer;
    private EmberBrineRuneCellSnapshotBuffer? _tbcBackBufferA;
    private EmberBrineRuneCellSnapshotBuffer? _tbcBackBufferB;
    private bool _tbcUseBufferA = true;
    private readonly ConcurrentQueue<TbcCommandRequest> _pendingTbcRequests = new();
    private bool _tbcInitialized;

    private Node3D? _tbcRoot;
    private ArrayMesh? _tbcCellStackMesh;
    private ArrayMesh? _tbcElectrodeCapMesh;

    private StandardMaterial3D? _tbcMatHarvesting;
    private StandardMaterial3D? _tbcMatSoret;
    private StandardMaterial3D? _tbcMatFouled;
    private StandardMaterial3D? _tbcMatDryout;
    private StandardMaterial3D? _tbcMatOffline;
    private StandardMaterial3D? _tbcMatCopperCap;

    private readonly Node3D?[] _tbcNodeRoots = new Node3D?[EmberBrineRuneCellEngine.MaxNodes];
    private readonly MeshInstance3D?[] _tbcStackMeshes = new MeshInstance3D?[EmberBrineRuneCellEngine.MaxNodes];
    private readonly MeshInstance3D?[] _tbcCapMeshes = new MeshInstance3D?[EmberBrineRuneCellEngine.MaxNodes];
    private readonly Label3D?[] _tbcNodeLabels = new Label3D?[EmberBrineRuneCellEngine.MaxNodes];
    private readonly EmberBrineRuneCellStatus[] _lastRenderedTbcStatus =
        new EmberBrineRuneCellStatus[EmberBrineRuneCellEngine.MaxNodes];
    private ulong _lastTbcLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<EmberBrineRuneCellSnapshotBuffer>? EmberBrineRuneCellSnapshotBuffer =>
        _tbcSnapshotBuffer;

    public EmberBrineRuneCellSnapshotBuffer? LatestEmberBrineRuneCellSnapshot =>
        _tbcSnapshotBuffer?.Current;

    public void InitEmberBrineRuneCells()
    {
        SVector3 anchorA = ResolveProceduralTbcAnchor(_shelterCenterPos.X - 8.0f, _shelterCenterPos.Z - 10.0f);
        SVector3 anchorB = ResolveProceduralTbcAnchor(_shelterCenterPos.X - 12.0f, _shelterCenterPos.Z - 10.0f);

        lock (_tbcLock)
        {
            _tbcEngine ??= new EmberBrineRuneCellEngine();
            _tbcEngine.Reset();
            _tbcEngine.AttachFluxBus(_causalFluxBus);
            _tbcEngine.AttachUnifiedField(_unifiedPotentialField);

            _tbcEngine.RegisterCell(anchorA, EmberBrineRuneCouple.CrimsonSaltBrine, loadResistanceOhms: 1.6f);
            _tbcEngine.RegisterCell(anchorB, EmberBrineRuneCouple.GreenVitriolBrine, loadResistanceOhms: 2.2f);
            _tbcEngine.Step(0UL, _voxelWorld, _causalFluxBus, _unifiedPotentialField);

            _tbcBackBufferA ??= new EmberBrineRuneCellSnapshotBuffer();
            _tbcBackBufferB ??= new EmberBrineRuneCellSnapshotBuffer();
            _tbcSnapshotBuffer ??= new DoubleBufferedSnapshot<EmberBrineRuneCellSnapshotBuffer>(_tbcBackBufferA);
            _tbcEngine.CaptureSnapshot(_tbcBackBufferB);
            _tbcSnapshotBuffer.Publish(_tbcBackBufferB);
            _tbcUseBufferA = true;
            _tbcInitialized = true;
        }
    }

    public void StepEmberBrineRuneCells(ulong microTick)
    {
        if (!_tbcInitialized)
        {
            InitEmberBrineRuneCells();
        }

        lock (_tbcLock)
        {
            if (_tbcEngine == null || _tbcSnapshotBuffer == null) return;

            while (_pendingTbcRequests.TryDequeue(out var req))
            {
                ApplyTbcCommand(req);
            }

            _tbcEngine.Step(microTick, _voxelWorld, _causalFluxBus, _unifiedPotentialField);
            var targetBuf = _tbcUseBufferA ? _tbcBackBufferA! : _tbcBackBufferB!;
            _tbcUseBufferA = !_tbcUseBufferA;
            _tbcEngine.CaptureSnapshot(targetBuf);
            _tbcSnapshotBuffer.Publish(targetBuf);
        }
    }

    public void RenderEmberBrineRuneCells()
    {
        var snap = _tbcSnapshotBuffer?.Current;
        if (snap == null) return;

        EnsureTbcVisualRoot();
        if (_tbcRoot == null || _tbcCellStackMesh == null || _tbcElectrodeCapMesh == null) return;

        bool refreshLabels = _lastTbcLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastTbcLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastTbcLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < EmberBrineRuneCellEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_tbcNodeRoots[i] != null) _tbcNodeRoots[i]!.Visible = false;
                continue;
            }

            ref readonly var node = ref snap.Nodes[i];
            EnsureTbcNodeVisual(i);
            var root = _tbcNodeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            var stack = _tbcStackMeshes[i]!;
            if (_lastRenderedTbcStatus[i] != node.Status)
            {
                stack.MaterialOverride = SelectTbcMaterial(node.Status);
                _lastRenderedTbcStatus[i] = node.Status;
            }

            if (refreshLabels && _tbcNodeLabels[i] != null)
            {
                _tbcNodeLabels[i]!.Text =
                    $"EMBER CELL #{node.NodeId} [{node.Status}]\n" +
                    $"Charge={node.OpenCircuitVoltageV * 1000f:F1} | AetherDraw={node.OutputPowerWatts * 1000f:F1}\n" +
                    $"Gap={node.DeltaTempK:F1} K | Foul={node.ElectrodeFouling01 * 100f:F0}%";
            }
        }
    }

    public string GetEmberBrineRuneCellsDebugLine()
    {
        var snap = LatestEmberBrineRuneCellSnapshot;
        if (snap == null) return "Ember-Brine Rune Cells: Offline";
        CoreTbcFrame f = snap.Frame;
        return $"Ember-Brine Rune Cells: {f.ActiveNodeCount} (Draw:{f.HarvestingCount} Drift:{f.SoretPolarizedCount} Foul:{f.FouledCount} Dry:{f.DryoutCount}) | " +
               $"AetherDraw={f.TotalOutputPowerW * 1000f:F1} | Charge={f.MeanOpenCircuitVoltageV * 1000f:F1} | Gap={f.MeanDeltaTempK:F1} K | Foul={f.MeanFouling01 * 100f:F0}% [/embercell]";
    }

    public bool HandleEmberBrineRuneCellsCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ef]{GetEmberBrineRuneCellsDebugLine()}[/color]");
                return true;
            case "place":
                SVector3 p = _cameraController != null
                    ? ResolveProceduralTbcAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z - 2.5f)
                    : ResolveProceduralTbcAnchor(_shelterCenterPos.X - 14.0f, _shelterCenterPos.Z - 10.0f);
                _pendingTbcRequests.Enqueue(new TbcCommandRequest(
                    TbcCommandKind.Place, 0u, p, 1.8f, EmberBrineRuneCouple.CrimsonSaltBrine));
                _commandChat?.AddLogMessage("[color=#88ff88]Queued ember-brine rune cell placement.[/color]");
                return true;
            case "load":
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float ohms))
                {
                    uint id = parts.Length >= 4 && uint.TryParse(parts[3], out uint pid) ? pid : 0u;
                    _pendingTbcRequests.Enqueue(new TbcCommandRequest(
                        id == 0u ? TbcCommandKind.SetGlobalScale : TbcCommandKind.SetLoad,
                        id, SVector3.Zero, ohms, EmberBrineRuneCouple.CrimsonSaltBrine));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued ember-brine draw resistance update ({ohms:F2}).[/color]");
                    return true;
                }
                break;
            case "clean":
                uint cid = parts.Length >= 3 && uint.TryParse(parts[2], out uint cpid) ? cpid : 1u;
                _pendingTbcRequests.Enqueue(new TbcCommandRequest(
                    TbcCommandKind.Clean, cid, SVector3.Zero, 0.0f, EmberBrineRuneCouple.CrimsonSaltBrine));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued rune-plate cleaning for cell #{cid}.[/color]");
                return true;
            case "reset":
                _pendingTbcRequests.Enqueue(new TbcCommandRequest(
                    TbcCommandKind.Reset, 0u, SVector3.Zero, 0.0f, EmberBrineRuneCouple.CrimsonSaltBrine));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued ember-brine rune cells reset.[/color]");
                return true;
        }
        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /embercell [status|place|load <draw> [id]|clean [id]|reset][/color]");
        return true;
    }

    private void ApplyTbcCommand(TbcCommandRequest req)
    {
        if (_tbcEngine == null) return;
        switch (req.Kind)
        {
            case TbcCommandKind.Place:
                _tbcEngine.RegisterCell(req.Position, req.Couple, req.FloatValue);
                break;
            case TbcCommandKind.SetLoad:
                _tbcEngine.TrySetLoadResistance(req.NodeId, req.FloatValue);
                break;
            case TbcCommandKind.SetGlobalScale:
                _tbcEngine.SetGlobalLoadScale(req.FloatValue);
                break;
            case TbcCommandKind.Clean:
                _tbcEngine.TryCleanElectrodes(req.NodeId);
                break;
            case TbcCommandKind.Reset:
                _tbcEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralTbcAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureTbcVisualRoot()
    {
        if (_tbcRoot == null)
        {
            _tbcRoot = new Node3D { Name = "EmberBrineRuneCellsRoot" };
            AddChild(_tbcRoot);
        }

        _tbcCellStackMesh ??= BuildCwPrismArrayMesh(0.28f, 0.72f, 8);
        _tbcElectrodeCapMesh ??= BuildCwPrismArrayMesh(0.32f, 0.14f, 8);

        _tbcMatHarvesting ??= MakeMrMaterial(new GColor(0.18f, 0.88f, 0.62f), 0.7f);
        _tbcMatSoret ??= MakeMrMaterial(new GColor(0.95f, 0.72f, 0.18f), 0.7f);
        _tbcMatFouled ??= MakeMrMaterial(new GColor(0.64f, 0.42f, 0.24f), 0.2f);
        _tbcMatDryout ??= MakeMrMaterial(new GColor(0.85f, 0.24f, 0.22f), 0.6f);
        _tbcMatOffline ??= MakeMrMaterial(new GColor(0.32f, 0.36f, 0.42f), 0.0f);
        _tbcMatCopperCap ??= MakeMrMaterial(new GColor(0.84f, 0.48f, 0.22f), 0.1f);
    }

    private void EnsureTbcNodeVisual(int idx)
    {
        if (_tbcNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"TbcCell_{idx}" };
        _tbcRoot!.AddChild(nodeRoot);

        var stack = new MeshInstance3D
        {
            Name = "BrineStack",
            Mesh = _tbcCellStackMesh,
            MaterialOverride = _tbcMatHarvesting
        };
        nodeRoot.AddChild(stack);

        var cap = new MeshInstance3D
        {
            Name = "ElectrodeCap",
            Mesh = _tbcElectrodeCapMesh,
            MaterialOverride = _tbcMatCopperCap,
            Position = new GVector3(0.0f, 0.72f, 0.0f)
        };
        nodeRoot.AddChild(cap);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 1.55f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 4,
            Modulate = new GColor(0.75f, 1.0f, 0.90f)
        };
        nodeRoot.AddChild(label);

        _tbcNodeRoots[idx] = nodeRoot;
        _tbcStackMeshes[idx] = stack;
        _tbcCapMeshes[idx] = cap;
        _tbcNodeLabels[idx] = label;
        _lastRenderedTbcStatus[idx] = (EmberBrineRuneCellStatus)255;
    }

    private StandardMaterial3D? SelectTbcMaterial(EmberBrineRuneCellStatus status) => status switch
    {
        EmberBrineRuneCellStatus.Harvesting => _tbcMatHarvesting,
        EmberBrineRuneCellStatus.BrineDrifted => _tbcMatSoret,
        EmberBrineRuneCellStatus.RuneCrusted => _tbcMatFouled,
        EmberBrineRuneCellStatus.Dryout => _tbcMatDryout,
        _ => _tbcMatOffline
    };
}
