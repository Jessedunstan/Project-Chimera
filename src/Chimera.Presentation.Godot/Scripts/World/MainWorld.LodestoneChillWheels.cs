using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Presentation.Godot.Voxel;
using CoreMcSnapshotFrame = Chimera.Core.Physics.LodestoneChillWheelSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="LodestoneChillWheelEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel cryo-housing pedestals via <see cref="VoxelToolMeshBuilder"/> alongside CW-wound
/// procedural <see cref="ArrayMesh"/> rotating Gd-alloy regenerator wheels and superconducting
/// Helmholtz coil yokes (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-unit <see cref="Label3D"/> Weiss-Curie / AMR telemetry, exposes an F3 debug line,
/// and handles <c>/chillwheel [status|place|field|cycle|reset|inspect]</c>.
/// </summary>
public partial class MainWorld
{
    private enum MagnetocaloricCommandKind : byte
    {
        Place = 0,
        SetFieldT = 1,
        SetGlobalFieldScale = 2,
        SetCycleMode = 3,
        SetCycleFreqHz = 4,
        Reset = 5
    }

    private readonly record struct MagnetocaloricCommandRequest(
        MagnetocaloricCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 AxisDirection,
        float FloatValue,
        LodestoneChillWheelCycleMode CycleMode,
        bool HasExplicitPosition);

    private readonly object _magnetocaloricLock = new();
    private LodestoneChillWheelEngine? _magnetocaloricEngine;
    private DoubleBufferedSnapshot<LodestoneChillWheelSnapshotBuffer>? _magnetocaloricSnapshotBuffer;
    private readonly ConcurrentQueue<MagnetocaloricCommandRequest> _pendingMagnetocaloricRequests = new();
    private bool _magnetocaloricInitialized;

    private Node3D? _magnetocaloricRoot;
    private ArrayMesh? _magnetocaloricHousingMesh;
    private ArrayMesh? _magnetocaloricWheelMesh;
    private ArrayMesh? _magnetocaloricHelmholtzYokeMesh;

    private StandardMaterial3D? _mcMatNominal;
    private StandardMaterial3D? _mcMatMagnetizing;
    private StandardMaterial3D? _mcMatDemagnetizing;
    private StandardMaterial3D? _mcMatSub40K;
    private StandardMaterial3D? _mcMatQuenched;
    private StandardMaterial3D? _mcMatOffline;
    private StandardMaterial3D? _mcMatHelmholtzCoil;
    private StandardMaterial3D? _mcMatGdWheel;

    private readonly Node3D?[] _mcNodeRoots = new Node3D?[LodestoneChillWheelEngine.MaxNodes];
    private readonly MeshInstance3D?[] _mcHousingMeshes = new MeshInstance3D?[LodestoneChillWheelEngine.MaxNodes];
    private readonly Node3D?[] _mcAssemblyPivots = new Node3D?[LodestoneChillWheelEngine.MaxNodes];
    private readonly MeshInstance3D?[] _mcYokeMeshes = new MeshInstance3D?[LodestoneChillWheelEngine.MaxNodes];
    private readonly MeshInstance3D?[] _mcWheelMeshes = new MeshInstance3D?[LodestoneChillWheelEngine.MaxNodes];
    private readonly Label3D?[] _mcNodeLabels = new Label3D?[LodestoneChillWheelEngine.MaxNodes];
    private readonly LodestoneChillWheelStatus[] _lastRenderedMcStatus = new LodestoneChillWheelStatus[LodestoneChillWheelEngine.MaxNodes];
    private readonly bool[] _lastRenderedMcSub40K = new bool[LodestoneChillWheelEngine.MaxNodes];
    private ulong _lastMcLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for magnetocaloric cryo regenerators.</summary>
    public DoubleBufferedSnapshot<LodestoneChillWheelSnapshotBuffer>? MagnetocaloricSnapshotBuffer =>
        _magnetocaloricSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of magnetocaloric cryo regenerators.</summary>
    public LodestoneChillWheelSnapshotBuffer? LatestMagnetocaloricSnapshot =>
        _magnetocaloricSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes a paired DraftCycle/BellowsCycle
    /// magnetocaloric Gd-alloy cryogenic regenerator station on procedural terrain and publishes
    /// the baseline double-buffered snapshot.
    /// </summary>
    public void InitLodestoneChillWheels()
    {
        SVector3 anchorA = ResolveProceduralMagnetocaloricAnchor(_shelterCenterPos.X - 12.0f, _shelterCenterPos.Z + 14.0f);
        SVector3 anchorB = ResolveProceduralMagnetocaloricAnchor(_shelterCenterPos.X - 6.0f, _shelterCenterPos.Z + 14.0f);

        lock (_magnetocaloricLock)
        {
            _magnetocaloricEngine ??= new LodestoneChillWheelEngine();
            _magnetocaloricEngine.Reset();
            _magnetocaloricEngine.AttachFluxBus(_causalFluxBus);
            _magnetocaloricEngine.AttachUnifiedField(_unifiedPotentialField);
            _magnetocaloricEngine.AttachBrinePipeEngine(_frostLineBrineConduitEngine);

            _magnetocaloricEngine.RegisterRegenerator(
                anchorA,
                new SVector3(0.0f, 0.0f, 1.0f),
                targetMagneticFieldT: 9.5f,
                curieTempK: LodestoneChillWheelEngine.DefaultCurieTempK,
                cycleFrequencyHz: 1.8f,
                cycleMode: LodestoneChillWheelCycleMode.DraftCycle);

            _magnetocaloricEngine.RegisterRegenerator(
                anchorB,
                new SVector3(1.0f, 0.0f, 0.0f),
                targetMagneticFieldT: 11.0f,
                curieTempK: 288.0f,
                cycleFrequencyHz: 2.2f,
                cycleMode: LodestoneChillWheelCycleMode.BellowsCycle);

            _magnetocaloricEngine.Step(
                0UL,
                _voxelWorld,
                fluxBus: _causalFluxBus,
                unifiedField: _unifiedPotentialField,
                brineEngine: _frostLineBrineConduitEngine);

            _magnetocaloricSnapshotBuffer = _magnetocaloricEngine.SnapshotBuffer;
            _magnetocaloricInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureMagnetocaloricVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureMagnetocaloricVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="LodestoneChillWheelEngine"/> against
    /// <see cref="UnifiedPotentialField"/>, <see cref="VoxelWorld"/>, <see cref="FrostLineBrineConduitEngine"/>,
    /// and <see cref="CausalFluxBus"/>, and publishes an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepLodestoneChillWheels(ulong microTick)
    {
        lock (_magnetocaloricLock)
        {
            if (!_magnetocaloricInitialized || _magnetocaloricEngine == null || _magnetocaloricSnapshotBuffer == null)
            {
                InitLodestoneChillWheels();
            }

            LodestoneChillWheelEngine engine = _magnetocaloricEngine!;
            DrainMagnetocaloricCommandsLocked(engine);
            engine.Step(
                microTick,
                _voxelWorld,
                fluxBus: _causalFluxBus,
                unifiedField: _unifiedPotentialField,
                brineEngine: _frostLineBrineConduitEngine);
            _magnetocaloricSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel
    /// cryo-housings, CW-wound superconducting Helmholtz coil yokes, rotating Gd-alloy regenerator wheels,
    /// and <see cref="Label3D"/> Weiss-Curie / AMR telemetry.
    /// </summary>
    public void RenderLodestoneChillWheels()
    {
        LodestoneChillWheelSnapshotBuffer? snap = _magnetocaloricSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureMagnetocaloricVisuals();
        if (_magnetocaloricRoot == null)
        {
            return;
        }

        bool anyActive = snap.NodeCount > 0 && !_isPaused;
        _magnetocaloricRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastMcLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastMcLabelRefreshTick = labelBucket;
        }

        int count = Math.Min(snap.NodeCount, LodestoneChillWheelEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            ref readonly LodestoneChillWheelNode node = ref snap.Nodes[i];
            Node3D? nodeRoot = _mcNodeRoots[i];
            MeshInstance3D? housingMesh = _mcHousingMeshes[i];
            Node3D? assemblyPivot = _mcAssemblyPivots[i];
            MeshInstance3D? yokeMesh = _mcYokeMeshes[i];
            MeshInstance3D? wheelMesh = _mcWheelMeshes[i];
            Label3D? label = _mcNodeLabels[i];

            if (nodeRoot == null || housingMesh == null || assemblyPivot == null ||
                yokeMesh == null || wheelMesh == null || label == null)
            {
                continue;
            }

            if (node.IsActive == 0)
            {
                nodeRoot.Visible = false;
                continue;
            }

            nodeRoot.Visible = true;
            nodeRoot.Position = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            // Align the Helmholtz coil + rotating wheel assembly axis along node.AxisDirection
            GVector3 axisDir = new(node.AxisDirection.X, node.AxisDirection.Y, node.AxisDirection.Z);
            if (axisDir.LengthSquared() < 1e-6f)
            {
                axisDir = GVector3.Back;
            }
            else
            {
                axisDir = axisDir.Normalized();
            }

            GVector3 zAxis = -axisDir;
            GVector3 upHint = MathF.Abs(axisDir.Y) > 0.94f ? GVector3.Forward : GVector3.Up;
            GVector3 xAxis = upHint.Cross(zAxis).Normalized();
            GVector3 yAxis = zAxis.Cross(xAxis).Normalized();

            assemblyPivot.Position = new GVector3(0.0f, 0.88f, 0.0f);
            assemblyPivot.Basis = new Basis(xAxis, yAxis, zAxis);

            // Spin the Gd-alloy regenerator wheel smoothly inside the Helmholtz coil gap
            wheelMesh.Rotation = new GVector3(0.0f, 0.0f, node.WheelAngleRad);

            StandardMaterial3D stateMat = ResolveMagnetocaloricMaterial(in node);
            housingMesh.MaterialOverride = stateMat;
            wheelMesh.MaterialOverride = node.Status == LodestoneChillWheelStatus.Quenched
                ? _mcMatQuenched
                : (node.IsSub40K ? _mcMatSub40K : _mcMatGdWheel);
            yokeMesh.MaterialOverride = node.Status == LodestoneChillWheelStatus.Quenched
                ? _mcMatQuenched
                : _mcMatHelmholtzCoil;

            bool statusChanged = _lastRenderedMcStatus[i] != node.Status || _lastRenderedMcSub40K[i] != node.IsSub40K;
            _lastRenderedMcStatus[i] = node.Status;
            _lastRenderedMcSub40K[i] = node.IsSub40K;

            if (refreshLabels || statusChanged)
            {
                UpdateMagnetocaloricTelemetryLabel(label, in node);
            }
        }

        for (int i = count; i < LodestoneChillWheelEngine.MaxNodes; i++)
        {
            if (_mcNodeRoots[i] != null)
            {
                _mcNodeRoots[i]!.Visible = false;
            }
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetLodestoneChillWheelsDebugLine()
    {
        LodestoneChillWheelSnapshotBuffer? snap = LatestMagnetocaloricSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Lodestone Chill-Wheels: Offline";
        }

        CoreMcSnapshotFrame s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Lodestone Chill-Wheels: Wheels={0} (Bind={1}, Chill={2}, Trade={3}, Quench={4}, DeepFrost={5}) | ColdMean={6:F1}K (Min={7:F1}K) | Coil={8:F1}K | Pull={9:F2} | Shift={10:F2} | Chill={11:F2} | Loss={12:F2} | BrineLink={13} [/chillwheel]",
            s.ActiveNodeCount,
            s.MagnetizingCount,
            s.DemagnetizingCount,
            s.RegeneratingCount,
            s.QuenchedCount,
            s.Sub40KNodeCount,
            s.MeanColdEndTempK,
            s.MinColdEndTempK,
            s.MeanCoilTempK,
            s.MeanAppliedFieldT,
            s.PeakEntropyDeltaJPerKgK,
            s.TotalCoolingPowerKw,
            s.TotalLossesKw,
            s.BrineCoupledCount);
    }

    /// <summary>
    /// Handles <c>/chillwheel [status|place|field|cycle|reset|inspect]</c> Command Chat directives
    /// for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleLodestoneChillWheelsCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/chillwheel" && verb != "chillwheel")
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
                LodestoneChillWheelCycleMode mode = LodestoneChillWheelCycleMode.DraftCycle;

                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                    if (parts.Length >= 6 && parts[5].Equals("bellows", StringComparison.OrdinalIgnoreCase))
                    {
                        mode = LodestoneChillWheelCycleMode.BellowsCycle;
                    }
                }
                else
                {
                    for (int i = 2; i < parts.Length; i++)
                    {
                        if (parts[i].Equals("bellows", StringComparison.OrdinalIgnoreCase))
                        {
                            mode = LodestoneChillWheelCycleMode.BellowsCycle;
                            break;
                        }
                    }
                }

                float yaw = _cameraController?.HeroYaw ?? 0.0f;
                SVector3 axisDir = new(-MathF.Sin(yaw), 0.0f, -MathF.Cos(yaw));
                if (axisDir.LengthSquared() < 1e-4f) axisDir = SVector3.UnitZ;
                axisDir = SVector3.Normalize(axisDir);

                _pendingMagnetocaloricRequests.Enqueue(new MagnetocaloricCommandRequest(
                    MagnetocaloricCommandKind.Place,
                    NodeId: 0u,
                    Position: targetPos,
                    AxisDirection: axisDir,
                    FloatValue: LodestoneChillWheelEngine.DefaultMagneticFieldT,
                    CycleMode: mode,
                    HasExplicitPosition: hasCoords));

                _commandChat?.AddLogMessage($"[color=#64e8ff]🧲 Lodestone Chill-Wheel:[/color] Queued {mode} mythril-alloy chill-wheel placement.");
                TriggerAlertBanner("🧲 Lodestone Chill-Wheel Queued", 2.0f, new GColor(0.35f, 0.90f, 1.0f));
                return true;
            }

            case "field":
            {
                if (parts.Length < 3)
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /chillwheel field <pull 0..16> [nodeId] | /chillwheel field scale <0..2>");
                    return true;
                }

                if (parts[2].Equals("scale", StringComparison.OrdinalIgnoreCase))
                {
                    if (parts.Length < 4 ||
                        !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float scale) ||
                        !float.IsFinite(scale))
                    {
                        _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /chillwheel field scale <0..2>");
                        return true;
                    }

                    float clampedScale = Math.Clamp(scale, 0.0f, 2.0f);
                    _pendingMagnetocaloricRequests.Enqueue(new MagnetocaloricCommandRequest(
                        MagnetocaloricCommandKind.SetGlobalFieldScale,
                        NodeId: 0u,
                        Position: default,
                        AxisDirection: default,
                        FloatValue: clampedScale,
                        CycleMode: LodestoneChillWheelCycleMode.DraftCycle,
                        HasExplicitPosition: false));

                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "[color=#64e8ff]🧲 Chill-Wheel Pull:[/color] Global lodestone pull scale set to {0:F2}x.",
                        clampedScale));
                    return true;
                }

                if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float fieldT) ||
                    !float.IsFinite(fieldT))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /chillwheel field <pull 0..16> [nodeId]");
                    return true;
                }

                uint nodeId = 0u;
                if (parts.Length >= 4)
                {
                    uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out nodeId);
                }

                float clampedField = Math.Clamp(
                    fieldT,
                    LodestoneChillWheelEngine.MinMagneticFieldT,
                    LodestoneChillWheelEngine.MaxMagneticFieldT);

                _pendingMagnetocaloricRequests.Enqueue(new MagnetocaloricCommandRequest(
                    MagnetocaloricCommandKind.SetFieldT,
                    NodeId: nodeId,
                    Position: default,
                    AxisDirection: default,
                    FloatValue: clampedField,
                    CycleMode: LodestoneChillWheelCycleMode.DraftCycle,
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    nodeId > 0u
                        ? "[color=#64e8ff]🧲 Chill-Wheel #{0}:[/color] Target lodestone pull set to {1:F2}."
                        : "[color=#64e8ff]🧲 Chill-Wheel Array:[/color] Target lodestone pull set to {1:F2}.",
                    nodeId,
                    clampedField));
                return true;
            }

            case "cycle":
            {
                if (parts.Length < 3)
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /chillwheel cycle <draft|bellows|freqHz> [nodeId]");
                    return true;
                }

                uint nodeId = 0u;
                if (parts.Length >= 4)
                {
                    uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out nodeId);
                }

                string arg = parts[2].ToLowerInvariant();
                if (arg == "draft" || arg == "bellows")
                {
                    LodestoneChillWheelCycleMode mode = arg == "bellows"
                        ? LodestoneChillWheelCycleMode.BellowsCycle
                        : LodestoneChillWheelCycleMode.DraftCycle;

                    _pendingMagnetocaloricRequests.Enqueue(new MagnetocaloricCommandRequest(
                        MagnetocaloricCommandKind.SetCycleMode,
                        NodeId: nodeId,
                        Position: default,
                        AxisDirection: default,
                        FloatValue: 0.0f,
                        CycleMode: mode,
                        HasExplicitPosition: false));

                    _commandChat?.AddLogMessage(nodeId > 0u
                        ? $"[color=#64e8ff]🔄 Chill-Wheel #{nodeId}:[/color] Wheel heat-trade cadence switched to {mode}."
                        : $"[color=#64e8ff]🔄 Chill-Wheel Array:[/color] Wheel heat-trade cadence switched to {mode}.");
                    return true;
                }

                if (float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float freqHz) &&
                    float.IsFinite(freqHz))
                {
                    float clampedFreq = Math.Clamp(
                        freqHz,
                        LodestoneChillWheelEngine.MinCycleFrequencyHz,
                        LodestoneChillWheelEngine.MaxCycleFrequencyHz);

                    _pendingMagnetocaloricRequests.Enqueue(new MagnetocaloricCommandRequest(
                        MagnetocaloricCommandKind.SetCycleFreqHz,
                        NodeId: nodeId,
                        Position: default,
                        AxisDirection: default,
                        FloatValue: clampedFreq,
                        CycleMode: LodestoneChillWheelCycleMode.DraftCycle,
                        HasExplicitPosition: false));

                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "[color=#64e8ff]🔄 Chill-Wheel Turn:[/color] Wheel cadence set to {0:F2} Hz.",
                        clampedFreq));
                    return true;
                }

                _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /chillwheel cycle <draft|bellows|freqHz> [nodeId]");
                return true;
            }

            case "reset":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3)
                {
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out nodeId);
                }

                _pendingMagnetocaloricRequests.Enqueue(new MagnetocaloricCommandRequest(
                    MagnetocaloricCommandKind.Reset,
                    NodeId: nodeId,
                    Position: default,
                    AxisDirection: default,
                    FloatValue: 0.0f,
                    CycleMode: LodestoneChillWheelCycleMode.DraftCycle,
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#80deea]↺ Chill-Wheel #{nodeId}:[/color] Quench recovery & frost-coil reset queued."
                    : "[color=#80deea]↺ Chill-Wheel Array:[/color] Full quench recovery & wheel thermal reset queued.");
                return true;
            }

            case "inspect":
            {
                LodestoneChillWheelSnapshotBuffer? snap = LatestMagnetocaloricSnapshot;
                if (snap == null || !snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🧲 Lodestone Chill-Wheels:[/color] No active wheels to inspect.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                LodestoneChillWheelNode inspected = default;
                bool found;
                if (hasId)
                {
                    found = TryFindMagnetocaloricSnapshotNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestMagnetocaloricSnapshotNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]🧲 Chill-Wheel #{requestedId}:[/color] Wheel not found.");
                    return true;
                }

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#64e8ff]🔍 Chill-Wheel #{0} [{1} | {2}:{3}][/color] @ ({4:F1},{5:F1},{6:F1})\n" +
                    "  Cascade: Hearth={7:F1}K ({8:F1}°C) -> Mid={9:F1}K -> Cold={10:F1}K ({11:F1}°C) {12}\n" +
                    "  Lodestone Turn (Crit={13:F1}K): Pull={14:F2}/{15:F2} | Shift={16:+0.00;-0.00;0.00} | ChillStep={17:F2}K\n" +
                    "  Coil={18:F1}K (Quench={19:F1}K) | Chill={20:F2} | Vent={21:F2} | Lag={22:F2} | Eddy={23:F2} | Ratio={24:F2}\n" +
                    "  Cadence={25:F2}Hz | Wheel={26:F1} rad/s | BrineLink=#{27}",
                    inspected.NodeId,
                    inspected.Status,
                    inspected.CycleMode,
                    inspected.CyclePhase,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.HotSinkTempK, inspected.HotSinkTempC,
                    inspected.MidCascadeTempK,
                    inspected.ColdEndTempK, inspected.ColdEndTempC,
                    inspected.IsSub40K ? "[DEEP-FROST]" : string.Empty,
                    inspected.CurieTempK,
                    inspected.AppliedMagneticFieldT, inspected.TargetMagneticFieldT,
                    inspected.EntropyDeltaJPerKgK, inspected.AdiabaticTempDeltaK,
                    inspected.CoilTempK, LodestoneChillWheelEngine.CoilQuenchTempK,
                    inspected.CoolingPowerKw, inspected.HotRejectionPowerKw,
                    inspected.HysteresisLossKw, inspected.EddyLossKw,
                    inspected.CascadeCarnotCop,
                    inspected.CycleFrequencyHz,
                    inspected.WheelAngularVelRadPerSec,
                    inspected.CoupledBrineNodeId));
                return true;
            }

            case "status":
            default:
            {
                LodestoneChillWheelSnapshotBuffer? snap = LatestMagnetocaloricSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🧲 Lodestone Chill-Wheels:[/color] Not yet initialized.");
                    return true;
                }

                CoreMcSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#64e8ff]🧲 Lodestone Chill-Wheels ({0} wheels | DeepFrost={1} | Quenched={2} | Scale={3:F2}x):[/color] " +
                    "ColdMean={4:F1}K (Min={5:F1}K) | Coil={6:F1}K | Pull={7:F2} | PeakShift={8:F2} | Chill={9:F2} | Losses={10:F2} | BrineLinks={11}",
                    s.ActiveNodeCount,
                    s.Sub40KNodeCount,
                    s.QuenchedCount,
                    snap.GlobalFieldScale,
                    s.MeanColdEndTempK,
                    s.MinColdEndTempK,
                    s.MeanCoilTempK,
                    s.MeanAppliedFieldT,
                    s.PeakEntropyDeltaJPerKgK,
                    s.TotalCoolingPowerKw,
                    s.TotalLossesKw,
                    s.BrineCoupledCount));

                int limit = Math.Min(snap.NodeCount, 8);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly LodestoneChillWheelNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • #{0} [{1}|{2}:{3}] @ ({4:F1},{5:F1},{6:F1}): Cold={7:F1}K ({8:F1}°C) | Coil={9:F1}K | Pull={10:F1} | Shift={11:+0.0;-0.0;0.0} | Chill={12:F2}",
                        n.NodeId,
                        n.Status,
                        n.CycleMode,
                        n.CyclePhase,
                        n.Position.X, n.Position.Y, n.Position.Z,
                        n.ColdEndTempK,
                        n.ColdEndTempC,
                        n.CoilTempK,
                        n.AppliedMagneticFieldT,
                        n.EntropyDeltaJPerKgK,
                        n.CoolingPowerKw));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralMagnetocaloricAnchor(float targetX, float targetZ)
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

    private void DrainMagnetocaloricCommandsLocked(LodestoneChillWheelEngine engine)
    {
        while (_pendingMagnetocaloricRequests.TryDequeue(out MagnetocaloricCommandRequest req))
        {
            switch (req.Kind)
            {
                case MagnetocaloricCommandKind.Place:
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
                        placePos = ResolveProceduralMagnetocaloricAnchor(heroPos.X + 2.5f, heroPos.Z + 2.5f);
                    }

                    uint newId = engine.RegisterRegenerator(
                        placePos,
                        req.AxisDirection,
                        targetMagneticFieldT: req.FloatValue,
                        cycleMode: req.CycleMode);

                    if (newId > 0u && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(placePos.X);
                        int by = (int)MathF.Floor(placePos.Y);
                        int bz = (int)MathF.Floor(placePos.Z);
                        UnifiedPotentialField.CommitConservativeVoxelSet(_voxelWorld, bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.MetalSteel), _unifiedPotentialField);
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;
                }

                case MagnetocaloricCommandKind.SetFieldT:
                    if (req.NodeId > 0u)
                    {
                        engine.SetNodeMagneticFieldT(req.NodeId, req.FloatValue);
                    }
                    else
                    {
                        ReadOnlySpan<LodestoneChillWheelNode> nodes = engine.Nodes;
                        for (int i = 0; i < nodes.Length; i++)
                        {
                            engine.SetNodeMagneticFieldT(nodes[i].NodeId, req.FloatValue);
                        }
                    }
                    break;

                case MagnetocaloricCommandKind.SetGlobalFieldScale:
                    engine.SetGlobalFieldScale(req.FloatValue);
                    break;

                case MagnetocaloricCommandKind.SetCycleMode:
                    if (req.NodeId > 0u)
                    {
                        engine.SetCycleMode(req.NodeId, req.CycleMode);
                    }
                    else
                    {
                        engine.SetAllCycleModes(req.CycleMode);
                    }
                    break;

                case MagnetocaloricCommandKind.SetCycleFreqHz:
                    if (req.NodeId > 0u)
                    {
                        engine.SetCycleFrequencyHz(req.NodeId, req.FloatValue);
                    }
                    else
                    {
                        ReadOnlySpan<LodestoneChillWheelNode> nodes = engine.Nodes;
                        for (int i = 0; i < nodes.Length; i++)
                        {
                            engine.SetCycleFrequencyHz(nodes[i].NodeId, req.FloatValue);
                        }
                    }
                    break;

                case MagnetocaloricCommandKind.Reset:
                    if (req.NodeId > 0u)
                    {
                        engine.RecoverQuenchedNode(req.NodeId);
                    }
                    else
                    {
                        engine.ResetAllNodesThermalState();
                    }
                    break;
            }
        }
    }

    private StandardMaterial3D ResolveMagnetocaloricMaterial(in LodestoneChillWheelNode node) =>
        node.Status switch
        {
            LodestoneChillWheelStatus.Quenched => _mcMatQuenched!,
            LodestoneChillWheelStatus.Offline => _mcMatOffline!,
            LodestoneChillWheelStatus.Magnetizing => _mcMatMagnetizing!,
            LodestoneChillWheelStatus.Demagnetizing => _mcMatDemagnetizing!,
            _ => node.IsSub40K ? _mcMatSub40K! : _mcMatNominal!
        };

    private static void UpdateMagnetocaloricTelemetryLabel(Label3D label, in LodestoneChillWheelNode node)
    {
        if (node.Status == LodestoneChillWheelStatus.Quenched)
        {
            label.Modulate = new GColor(1.0f, 0.25f, 0.20f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "CHILL-WHEEL #{0} [COIL QUENCHED]\nCoil={1:F1}K | Cold={2:F1}K | /chillwheel reset {0}",
                node.NodeId, node.CoilTempK, node.ColdEndTempK);
            return;
        }

        label.Modulate = node.IsSub40K
            ? new GColor(0.42f, 0.96f, 1.0f)
            : (node.Status == LodestoneChillWheelStatus.Magnetizing
                ? new GColor(0.95f, 0.72f, 0.28f)
                : new GColor(0.55f, 0.88f, 0.98f));

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "CHILL-WHEEL #{0} [{1}|{2}:{3}]\nCold={4:F1}K ({5:F1}°C){6} | Pull={7:F1} | Shift={8:+0.0;-0.0;0.0} | Chill={9:F1}",
            node.NodeId,
            node.Status,
            node.CycleMode,
            node.CyclePhase,
            node.ColdEndTempK,
            node.ColdEndTempC,
            node.IsSub40K ? " SUB40K" : string.Empty,
            node.AppliedMagneticFieldT,
            node.EntropyDeltaJPerKgK,
            node.CoolingPowerKw);
    }

    private static bool TryFindMagnetocaloricSnapshotNode(
        LodestoneChillWheelSnapshotBuffer snap,
        uint nodeId,
        out LodestoneChillWheelNode node)
    {
        int count = Math.Min(snap.NodeCount, LodestoneChillWheelEngine.MaxNodes);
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

    private static bool TryFindNearestMagnetocaloricSnapshotNode(
        LodestoneChillWheelSnapshotBuffer snap,
        SVector3 pos,
        out LodestoneChillWheelNode node)
    {
        int count = Math.Min(snap.NodeCount, LodestoneChillWheelEngine.MaxNodes);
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

    private void EnsureMagnetocaloricVisuals()
    {
        if (_magnetocaloricRoot != null && IsInstanceValid(_magnetocaloricRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _magnetocaloricRoot = new Node3D { Name = "LodestoneChillWheelsRoot", Visible = false };
        AddChild(_magnetocaloricRoot);

        _magnetocaloricHousingMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildCryoHousingMicroVoxels());
        _magnetocaloricWheelMesh ??= BuildGdRegeneratorWheelArrayMesh(
            outerRadius: 0.42f,
            innerRadius: 0.14f,
            halfThickness: 0.085f,
            segments: 20,
            spokeCount: 8);
        _magnetocaloricHelmholtzYokeMesh ??= BuildHelmholtzCoilYokeArrayMesh(
            coilMajorRadius: 0.34f,
            coilMinorRadius: 0.075f,
            coilOffsetZ: 0.18f,
            majorSegments: 20,
            minorSegments: 10);

        _mcMatNominal ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.14f, 0.70f, 0.88f),
            EmissionEnergyMultiplier = 0.25f,
            Metallic = 0.56f,
            Roughness = 0.34f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mcMatMagnetizing ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.92f, 0.58f, 0.16f),
            EmissionEnergyMultiplier = 0.48f,
            Metallic = 0.62f,
            Roughness = 0.28f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mcMatDemagnetizing ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.26f, 0.86f, 1.0f),
            EmissionEnergyMultiplier = 0.58f,
            Metallic = 0.48f,
            Roughness = 0.22f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mcMatSub40K ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.45f, 0.96f, 1.0f),
            EmissionEnergyMultiplier = 0.72f,
            Metallic = 0.36f,
            Roughness = 0.16f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mcMatQuenched ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.20f, 0.14f),
            EmissionEnergyMultiplier = 1.05f,
            Metallic = 0.42f,
            Roughness = 0.42f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mcMatOffline ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.48f,
            Roughness = 0.48f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mcMatHelmholtzCoil ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.84f, 0.48f, 0.18f),
            EmissionEnergyMultiplier = 0.26f,
            Metallic = 0.74f,
            Roughness = 0.26f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mcMatGdWheel ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.28f, 0.82f, 0.96f),
            EmissionEnergyMultiplier = 0.35f,
            Metallic = 0.68f,
            Roughness = 0.24f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < LodestoneChillWheelEngine.MaxNodes; i++)
        {
            var nodeRoot = new Node3D { Name = $"MagnetocaloricNode_{i}", Visible = false };
            var housing = new MeshInstance3D
            {
                Name = $"CryoHousing_{i}",
                Mesh = _magnetocaloricHousingMesh,
                MaterialOverride = _mcMatNominal
            };

            var assemblyPivot = new Node3D { Name = $"HelmholtzAssembly_{i}" };
            var yoke = new MeshInstance3D
            {
                Name = $"HelmholtzYoke_{i}",
                Mesh = _magnetocaloricHelmholtzYokeMesh,
                MaterialOverride = _mcMatHelmholtzCoil
            };
            var wheel = new MeshInstance3D
            {
                Name = $"GdRegeneratorWheel_{i}",
                Mesh = _magnetocaloricWheelMesh,
                MaterialOverride = _mcMatGdWheel
            };

            var label = new Label3D
            {
                Name = $"MagnetocaloricTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 2.05f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            assemblyPivot.AddChild(yoke);
            assemblyPivot.AddChild(wheel);

            nodeRoot.AddChild(housing);
            nodeRoot.AddChild(assemblyPivot);
            nodeRoot.AddChild(label);
            _magnetocaloricRoot.AddChild(nodeRoot);

            _mcNodeRoots[i] = nodeRoot;
            _mcHousingMeshes[i] = housing;
            _mcAssemblyPivots[i] = assemblyPivot;
            _mcYokeMeshes[i] = yoke;
            _mcWheelMeshes[i] = wheel;
            _mcNodeLabels[i] = label;
        }
    }

    /// <summary>
    /// Builds a rotating Gd-alloy Active Magnetic Regenerator (AMR) wheel <see cref="ArrayMesh"/>
    /// in the XY plane around the Z rotation axis with porous cascade ring + radial Gd/GdTb/GdDy/ErCo2 vanes
    /// and strict Godot 4 Clockwise (CW) front-facing winding for <c>CullModeEnum.Back</c>.
    /// </summary>
    private static ArrayMesh BuildGdRegeneratorWheelArrayMesh(
        float outerRadius,
        float innerRadius,
        float halfThickness,
        int segments,
        int spokeCount)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor gdHighlight = new(0.68f, 0.94f, 1.0f);
        GColor gdBase = new(0.32f, 0.66f, 0.84f);
        GColor gdShadow = new(0.16f, 0.34f, 0.48f);
        GColor innerRimColor = new(0.46f, 0.78f, 0.90f);

        float zFront = halfThickness;
        float zBack = -halfThickness;

        for (int s = 0; s < segments; s++)
        {
            float a0 = (s / (float)segments) * MathF.Tau;
            float a1 = ((s + 1) / (float)segments) * MathF.Tau;
            float aMid = 0.5f * (a0 + a1);

            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            GVector3 outerN = new(MathF.Cos(aMid), MathF.Sin(aMid), 0.0f);
            GColor outerCol = outerN.Y > 0.35f ? gdHighlight : (outerN.Y < -0.35f ? gdShadow : gdBase);

            GVector3 o0F = new(c0 * outerRadius, s0 * outerRadius, zFront);
            GVector3 o0B = new(c0 * outerRadius, s0 * outerRadius, zBack);
            GVector3 o1B = new(c1 * outerRadius, s1 * outerRadius, zBack);
            GVector3 o1F = new(c1 * outerRadius, s1 * outerRadius, zFront);

            // Outer cylindrical wall (CW from +outerN)
            AddQuadCw(st, o0F, o0B, o1B, o1F, outerN, outerCol);

            GVector3 i0F = new(c0 * innerRadius, s0 * innerRadius, zFront);
            GVector3 i0B = new(c0 * innerRadius, s0 * innerRadius, zBack);
            GVector3 i1B = new(c1 * innerRadius, s1 * innerRadius, zBack);
            GVector3 i1F = new(c1 * innerRadius, s1 * innerRadius, zFront);

            // Inner bore wall (CW from -outerN)
            AddQuadCw(st, i1F, i1B, i0B, i0F, -outerN, gdShadow);

            // Front (+Z) annular ring face (CCW from +Z: i0F, o0F, o1F, i1F)
            AddQuadCw(st, i0F, o0F, o1F, i1F, GVector3.Back, innerRimColor);

            // Back (-Z) annular ring face (CCW from -Z: o0B, i0B, i1B, o1B)
            AddQuadCw(st, o0B, i0B, i1B, o1B, GVector3.Forward, gdShadow);
        }

        // Radial Gd-alloy cascade spokes + central cryo shaft hub
        float spokeLen = innerRadius * 1.10f;
        for (int k = 0; k < spokeCount; k++)
        {
            float angle = (k / (float)spokeCount) * MathF.Tau;
            GVector3 dir = new(MathF.Cos(angle), MathF.Sin(angle), 0.0f);
            GVector3 perp = new(-dir.Y, dir.X, 0.0f);
            GVector3 center = dir * (spokeLen * 0.55f);
            GColor spokeColor = (k % 2 == 0) ? gdHighlight : gdBase;
            AddOrientedBoxCw(
                st,
                center,
                dir * (spokeLen * 0.50f),
                perp * 0.022f,
                GVector3.Back * (halfThickness * 0.78f),
                spokeColor,
                gdShadow);
        }

        // Central stainless cryo-drive hub
        AddOrientedBoxCw(
            st,
            GVector3.Zero,
            GVector3.Right * 0.065f,
            GVector3.Up * 0.065f,
            GVector3.Back * (halfThickness * 1.35f),
            new GColor(0.75f, 0.84f, 0.92f),
            gdShadow);

        return st.Commit();
    }

    /// <summary>
    /// Builds a superconducting Helmholtz coil pair &amp; C-frame flux yoke <see cref="ArrayMesh"/>
    /// flanking the rotating Gd-alloy regenerator wheel along +/- Z with strict Godot 4 CW winding
    /// for <c>CullModeEnum.Back</c>.
    /// </summary>
    private static ArrayMesh BuildHelmholtzCoilYokeArrayMesh(
        float coilMajorRadius,
        float coilMinorRadius,
        float coilOffsetZ,
        int majorSegments,
        int minorSegments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor copperHighlight = new(0.96f, 0.72f, 0.38f);
        GColor copperBase = new(0.78f, 0.46f, 0.18f);
        GColor coilShadow = new(0.38f, 0.22f, 0.10f);
        GColor yokeSteel = new(0.26f, 0.32f, 0.40f);
        GColor yokeShadow = new(0.14f, 0.18f, 0.24f);

        // Twin Helmholtz superconducting coils at z = -coilOffsetZ and z = +coilOffsetZ
        for (int side = -1; side <= 1; side += 2)
        {
            float zCenter = side * coilOffsetZ;
            for (int i = 0; i < majorSegments; i++)
            {
                float u0 = (i / (float)majorSegments) * MathF.Tau;
                float u1 = ((i + 1) / (float)majorSegments) * MathF.Tau;
                bool isSpacerBand = (i % 2) == 1;

                float cu0 = MathF.Cos(u0);
                float su0 = MathF.Sin(u0);
                float cu1 = MathF.Cos(u1);
                float su1 = MathF.Sin(u1);

                for (int j = 0; j < minorSegments; j++)
                {
                    float v0 = (j / (float)minorSegments) * MathF.Tau;
                    float v1 = ((j + 1) / (float)minorSegments) * MathF.Tau;

                    float cv0 = MathF.Cos(v0);
                    float sv0 = MathF.Sin(v0);
                    float cv1 = MathF.Cos(v1);
                    float sv1 = MathF.Sin(v1);

                    GVector3 n00 = new(cv0 * cu0, cv0 * su0, sv0);
                    GVector3 n01 = new(cv1 * cu0, cv1 * su0, sv1);
                    GVector3 n10 = new(cv0 * cu1, cv0 * su1, sv0);
                    GVector3 n11 = new(cv1 * cu1, cv1 * su1, sv1);

                    GVector3 p00 = new GVector3(coilMajorRadius * cu0, coilMajorRadius * su0, zCenter) + (n00 * coilMinorRadius);
                    GVector3 p01 = new GVector3(coilMajorRadius * cu0, coilMajorRadius * su0, zCenter) + (n01 * coilMinorRadius);
                    GVector3 p10 = new GVector3(coilMajorRadius * cu1, coilMajorRadius * su1, zCenter) + (n10 * coilMinorRadius);
                    GVector3 p11 = new GVector3(coilMajorRadius * cu1, coilMajorRadius * su1, zCenter) + (n11 * coilMinorRadius);

                    GVector3 avgN = (n00 + n01 + n10 + n11).Normalized();
                    GColor baseCol = isSpacerBand ? yokeSteel : copperBase;
                    GColor col = avgN.Y > 0.35f
                        ? (isSpacerBand ? yokeSteel * 1.25f : copperHighlight)
                        : (avgN.Y < -0.35f ? (isSpacerBand ? yokeShadow : coilShadow) : baseCol);

                    // Strict Godot 4 CW front-facing winding: Cross(p01 - p00, p11 - p00) points inward (-n)
                    st.SetNormal(n00);
                    st.SetColor(col);
                    st.AddVertex(p00);

                    st.SetNormal(n01);
                    st.SetColor(col);
                    st.AddVertex(p01);

                    st.SetNormal(n11);
                    st.SetColor(col);
                    st.AddVertex(p11);

                    st.SetNormal(n00);
                    st.SetColor(col);
                    st.AddVertex(p00);

                    st.SetNormal(n11);
                    st.SetColor(col);
                    st.AddVertex(p11);

                    st.SetNormal(n10);
                    st.SetColor(col);
                    st.AddVertex(p10);
                }
            }
        }

        // Top and bottom flux-return yoke tie-bars bridging the two Helmholtz coils
        float yokeSpanZ = coilOffsetZ + coilMinorRadius;
        float yokeY = coilMajorRadius + coilMinorRadius + 0.045f;
        AddOrientedBoxCw(
            st,
            new GVector3(0.0f, yokeY, 0.0f),
            GVector3.Right * 0.12f,
            GVector3.Up * 0.045f,
            GVector3.Back * yokeSpanZ,
            yokeSteel * 1.15f,
            yokeShadow);
        AddOrientedBoxCw(
            st,
            new GVector3(0.0f, -yokeY, 0.0f),
            GVector3.Right * 0.12f,
            GVector3.Up * 0.045f,
            GVector3.Back * yokeSpanZ,
            yokeSteel,
            yokeShadow);

        return st.Commit();
    }

    private static void AddQuadCw(
        SurfaceTool st,
        GVector3 p0, GVector3 p1, GVector3 p2, GVector3 p3,
        GVector3 normal,
        GColor color)
    {
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(p0);
        st.AddVertex(p2);
        st.AddVertex(p1);

        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(p0);
        st.AddVertex(p3);
        st.AddVertex(p2);
    }

    private static void AddOrientedBoxCw(
        SurfaceTool st,
        GVector3 center,
        GVector3 halfX,
        GVector3 halfY,
        GVector3 halfZ,
        GColor lightColor,
        GColor shadowColor)
    {
        GVector3 nx = halfX.Normalized();
        GVector3 ny = halfY.Normalized();
        GVector3 nz = halfZ.Normalized();

        GVector3 nnn = center - halfX - halfY - halfZ;
        GVector3 pnn = center + halfX - halfY - halfZ;
        GVector3 ppn = center + halfX + halfY - halfZ;
        GVector3 npn = center - halfX + halfY - halfZ;
        GVector3 nnp = center - halfX - halfY + halfZ;
        GVector3 pnp = center + halfX - halfY + halfZ;
        GVector3 ppp = center + halfX + halfY + halfZ;
        GVector3 npp = center - halfX + halfY + halfZ;

        AddQuadCw(st, npp, ppp, ppn, npn, ny, lightColor);       // +Y top
        AddQuadCw(st, nnn, pnn, pnp, nnp, -ny, shadowColor);     // -Y bottom
        AddQuadCw(st, nnp, pnp, ppp, npp, nz, lightColor);       // +Z front
        AddQuadCw(st, pnn, nnn, npn, ppn, -nz, shadowColor);     // -Z back
        AddQuadCw(st, pnp, pnn, ppn, ppp, nx, lightColor);       // +X right
        AddQuadCw(st, nnn, nnp, npp, npn, -nx, shadowColor);     // -X left
    }

    private static ToolMicroVoxel[] BuildCryoHousingMicroVoxels() => new[]
    {
        // Cryostat vacuum base plinth (obsidian & forged steel)
        new ToolMicroVoxel(new SVector3(0.0f, 0.12f, 0.0f), new SVector3(1.16f, 0.24f, 1.16f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockObsidian),
        new ToolMicroVoxel(new SVector3(0.0f, 0.34f, 0.0f), new SVector3(0.92f, 0.20f, 0.92f), VoxelToolModelGenerator.SteelBody, MaterialId.MetalSteel),
        // Dual insulated vacuum cryostat support stanchions
        new ToolMicroVoxel(new SVector3(-0.34f, 0.68f, 0.0f), new SVector3(0.18f, 0.48f, 0.56f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.34f, 0.68f, 0.0f), new SVector3(0.18f, 0.48f, 0.56f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        // Sub-40K frosted cold-finger heat exchanger block at front lower cradle
        new ToolMicroVoxel(new SVector3(0.0f, 0.48f, 0.34f), new SVector3(0.44f, 0.18f, 0.22f), 0xFF7BE8FFu, MaterialId.SolidIce),
        // Hot-side copper rejection manifold fins on rear & top cap
        new ToolMicroVoxel(new SVector3(0.0f, 0.48f, -0.34f), new SVector3(0.46f, 0.22f, 0.20f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.0f, 1.38f, 0.0f), new SVector3(0.56f, 0.16f, 0.52f), VoxelToolModelGenerator.SteelHighlight, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 1.54f, 0.0f), new SVector3(0.26f, 0.16f, 0.26f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper)
    };
}
