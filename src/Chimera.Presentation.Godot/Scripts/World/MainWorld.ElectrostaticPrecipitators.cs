using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CoreEspSnapshotFrame = Chimera.Core.Physics.ElectrostaticPrecipitatorSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="ElectrostaticDustPrecipitatorEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel precipitator housings via <see cref="VoxelToolMeshBuilder"/> alongside CW-wound
/// procedural <see cref="ArrayMesh"/> parallel collector plates and corona-wire assemblies
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-unit <see cref="Label3D"/> HV/Deutsch-Anderson/hopper telemetry, exposes F3 debug
/// line helper, and handles <c>/precipitator [status|place|inspect|voltage|rap|empty|reset|dust]</c>.
/// </summary>
public partial class MainWorld
{
    private enum EspCommandKind : byte
    {
        Place = 0,
        SetVoltageKv = 1,
        TriggerRap = 2,
        EmptyHopper = 3,
        ResetFault = 4,
        SetDustLoad = 5
    }

    private readonly record struct EspCommandRequest(
        EspCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatA,
        float FloatB,
        float FloatC,
        bool HasExplicitPosition);

    private readonly object _espLock = new();
    private ElectrostaticDustPrecipitatorEngine? _espEngine;
    private DoubleBufferedSnapshot<ElectrostaticPrecipitatorSnapshotBuffer>? _espSnapshotBuffer;
    private readonly ConcurrentQueue<EspCommandRequest> _pendingEspRequests = new();
    private bool _espInitialized;

    private Node3D? _espRoot;
    private ArrayMesh? _espHousingMesh;
    private ArrayMesh? _espCollectorPlateMesh;
    private ArrayMesh? _espCoronaWireMesh;
    private StandardMaterial3D? _espMatNominal;
    private StandardMaterial3D? _espMatRapping;
    private StandardMaterial3D? _espMatSaturated;
    private StandardMaterial3D? _espMatArcFault;
    private StandardMaterial3D? _espMatHopperFull;
    private StandardMaterial3D? _espMatPlateClean;
    private StandardMaterial3D? _espMatPlateDusty;
    private StandardMaterial3D? _espMatCoronaActive;
    private StandardMaterial3D? _espMatCoronaIdle;

    private readonly Node3D?[] _espUnitRoots = new Node3D?[ElectrostaticDustPrecipitatorEngine.MaxNodes];
    private readonly MeshInstance3D?[] _espHousingMeshes = new MeshInstance3D?[ElectrostaticDustPrecipitatorEngine.MaxNodes];
    private readonly MeshInstance3D?[] _espPlateMeshes = new MeshInstance3D?[ElectrostaticDustPrecipitatorEngine.MaxNodes];
    private readonly MeshInstance3D?[] _espCoronaMeshes = new MeshInstance3D?[ElectrostaticDustPrecipitatorEngine.MaxNodes];
    private readonly Label3D?[] _espUnitLabels = new Label3D?[ElectrostaticDustPrecipitatorEngine.MaxNodes];
    private readonly ElectrostaticPrecipitatorStatus[] _lastRenderedEspStatus =
        new ElectrostaticPrecipitatorStatus[ElectrostaticDustPrecipitatorEngine.MaxNodes];
    private ulong _lastEspLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for electrostatic dust precipitators.</summary>
    public DoubleBufferedSnapshot<ElectrostaticPrecipitatorSnapshotBuffer>? ElectrostaticPrecipitatorSnapshotBuffer =>
        _espSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the electrostatic dust precipitator network.</summary>
    public ElectrostaticPrecipitatorSnapshotBuffer? LatestElectrostaticPrecipitatorSnapshot =>
        _espSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes baseline electrostatic dust precipitators
    /// on procedural terrain near the shelter and publishes the initial snapshot.
    /// </summary>
    public void InitElectrostaticPrecipitators()
    {
        SVector3 anchor = ResolveProceduralEspAnchor(_shelterCenterPos.X - 8.0f, _shelterCenterPos.Z - 12.0f);

        lock (_espLock)
        {
            _espEngine ??= new ElectrostaticDustPrecipitatorEngine();
            _espEngine.Reset();
            _espEngine.RegisterPrecipitator(anchor, ElectrostaticDustPrecipitatorEngine.DefaultTargetVoltageKv);
            _espEngine.Step(0UL, _voxelWorld);

            _espSnapshotBuffer = _espEngine.SnapshotBuffer;
            _espInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureElectrostaticPrecipitatorVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureElectrostaticPrecipitatorVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="ElectrostaticDustPrecipitatorEngine"/> against <see cref="VoxelWorld"/>,
    /// and publishes an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepElectrostaticPrecipitators(ulong microTick)
    {
        lock (_espLock)
        {
            if (!_espInitialized || _espEngine == null || _espSnapshotBuffer == null)
            {
                InitElectrostaticPrecipitators();
            }

            ElectrostaticDustPrecipitatorEngine engine = _espEngine!;
            DrainEspCommandsLocked(engine);
            engine.Step(microTick, _voxelWorld);
            _espSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel
    /// precipitator housings, CW-wound collector plate banks, corona-wire discharge glow/rapping vibration,
    /// and per-unit <see cref="Label3D"/> telemetry.
    /// </summary>
    public void RenderElectrostaticPrecipitators()
    {
        ElectrostaticPrecipitatorSnapshotBuffer? snap = _espSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureElectrostaticPrecipitatorVisuals();
        if (_espRoot == null)
        {
            return;
        }

        bool anyActive = snap.NodeCount > 0 && !_isPaused;
        _espRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong tick = snap.Summary.MicroTickIndex;
        ulong labelBucket = tick / 15UL;
        bool refreshLabels = _lastEspLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastEspLabelRefreshTick = labelBucket;
        }

        int count = Math.Min(snap.NodeCount, ElectrostaticDustPrecipitatorEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            ref readonly ElectrostaticPrecipitatorNode node = ref snap.Nodes[i];
            Node3D? unitRoot = _espUnitRoots[i];
            MeshInstance3D? housing = _espHousingMeshes[i];
            MeshInstance3D? plates = _espPlateMeshes[i];
            MeshInstance3D? corona = _espCoronaMeshes[i];
            Label3D? label = _espUnitLabels[i];

            if (unitRoot == null || housing == null || plates == null || corona == null || label == null)
            {
                continue;
            }

            if (node.IsActive == 0)
            {
                unitRoot.Visible = false;
                continue;
            }

            unitRoot.Visible = true;
            unitRoot.Position = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            housing.MaterialOverride = ResolveEspHousingMaterial(node.Status);
            plates.MaterialOverride = node.PlateSaturation01 >= 0.45f ? _espMatPlateDusty : _espMatPlateClean;

            if (node.IsRapping)
            {
                // Mechanical pneumatic/electromagnetic rapping pulse jitter on collector plate assembly
                float rapJitterX = MathF.Sin((tick + (ulong)i) * 2.2f) * 0.025f;
                plates.Position = new GVector3(rapJitterX, 0.78f, 0.0f);
                corona.MaterialOverride = _espMatCoronaIdle;
            }
            else
            {
                plates.Position = new GVector3(0.0f, 0.78f, 0.0f);
                corona.MaterialOverride = node.IsArcOverFault
                    ? _espMatArcFault
                    : (node.CoronaCurrentMa > 0.1f ? _espMatCoronaActive : _espMatCoronaIdle);
            }

            bool statusChanged = _lastRenderedEspStatus[i] != node.Status;
            _lastRenderedEspStatus[i] = node.Status;

            if (refreshLabels || statusChanged)
            {
                UpdateEspTelemetryLabel(label, in node);
            }
        }

        for (int i = count; i < ElectrostaticDustPrecipitatorEngine.MaxNodes; i++)
        {
            if (_espUnitRoots[i] != null)
            {
                _espUnitRoots[i]!.Visible = false;
            }
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetElectrostaticPrecipitatorsDebugLine()
    {
        ElectrostaticPrecipitatorSnapshotBuffer? snap = LatestElectrostaticPrecipitatorSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Electrostatic Precipitators: Offline";
        }

        CoreEspSnapshotFrame s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "ESP Precipitators: Units={0} (Rap={1}, Fault={2}, Full={3}) | HV={4:F1}kV ({5:F1}mA) | Eff={6:F1}% | In={7:F1}->Out={8:F1} mg/m³ | Cap={9:F1} mg/s | Hopper={10:F2}kg | O3={11:F2}ppm | {12:F2}kW [/precipitator]",
            s.ActiveNodeCount,
            s.RappingNodeCount,
            s.FaultedNodeCount,
            s.HopperFullCount,
            s.MeanCoronaVoltageKv,
            s.TotalCoronaCurrentMa,
            s.MeanCollectionEfficiency01 * 100.0f,
            s.MeanInletParticulateMgM3,
            s.MeanOutletParticulateMgM3,
            s.TotalCaptureRateMgPerSec,
            s.TotalHopperDustMassKg,
            s.PeakOzonePpm,
            s.TotalPowerDrawKw);
    }

    /// <summary>
    /// Handles <c>/precipitator [status|place|inspect|voltage|rap|empty|reset|dust]</c> Command Chat directives
    /// for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleElectrostaticPrecipitatorsCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/precipitator" && verb != "precipitator")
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
                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                }

                _pendingEspRequests.Enqueue(new EspCommandRequest(
                    EspCommandKind.Place,
                    NodeId: 0u,
                    Position: targetPos,
                    FloatA: 0.0f,
                    FloatB: 0.0f,
                    FloatC: 0.0f,
                    HasExplicitPosition: hasCoords));

                _commandChat?.AddLogMessage("[color=#81d4fa]⚡ Electrostatic Precipitator:[/color] HV dust scrubber placement queued.");
                TriggerAlertBanner("⚡ Precipitator Queued", 2.0f, new GColor(0.45f, 0.85f, 1.0f));
                return true;
            }

            case "voltage":
            case "kv":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float kv) ||
                    !float.IsFinite(kv))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /precipitator voltage <kV> [nodeId]");
                    return true;
                }

                uint nodeId = 0u;
                if (parts.Length >= 4 && uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                float clampedKv = Math.Clamp(
                    kv,
                    ElectrostaticDustPrecipitatorEngine.MinTargetVoltageKv,
                    ElectrostaticDustPrecipitatorEngine.MaxTargetVoltageKv);

                _pendingEspRequests.Enqueue(new EspCommandRequest(
                    EspCommandKind.SetVoltageKv,
                    NodeId: nodeId,
                    Position: default,
                    FloatA: clampedKv,
                    FloatB: 0.0f,
                    FloatC: 0.0f,
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#81d4fa]⚡ ESP #{nodeId}:[/color] Corona voltage target set to {clampedKv:F1} kV."
                    : $"[color=#81d4fa]⚡ ESP Array:[/color] Global corona voltage target set to {clampedKv:F1} kV.");
                return true;
            }

            case "rap":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingEspRequests.Enqueue(new EspCommandRequest(
                    EspCommandKind.TriggerRap,
                    NodeId: nodeId,
                    Position: default,
                    FloatA: 0.0f,
                    FloatB: 0.0f,
                    FloatC: 0.0f,
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#b3e5fc]🔨 ESP #{nodeId}:[/color] Collector plate rapping discharge cycle queued."
                    : "[color=#b3e5fc]🔨 ESP Array:[/color] Collector plate rapping discharge cycle queued on all units.");
                return true;
            }

            case "empty":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingEspRequests.Enqueue(new EspCommandRequest(
                    EspCommandKind.EmptyHopper,
                    NodeId: nodeId,
                    Position: default,
                    FloatA: 0.0f,
                    FloatB: 0.0f,
                    FloatC: 0.0f,
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#a5d6a7]🪣 ESP #{nodeId}:[/color] Mineral dust hopper emptying queued."
                    : "[color=#a5d6a7]🪣 ESP Array:[/color] Emptying all mineral dust hoppers.");
                return true;
            }

            case "reset":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingEspRequests.Enqueue(new EspCommandRequest(
                    EspCommandKind.ResetFault,
                    NodeId: nodeId,
                    Position: default,
                    FloatA: 0.0f,
                    FloatB: 0.0f,
                    FloatC: 0.0f,
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#a5d6a7]↺ ESP #{nodeId}:[/color] Arc-over fault breaker reset queued."
                    : "[color=#a5d6a7]↺ ESP Array:[/color] Resetting all arc-over fault breakers.");
                return true;
            }

            case "dust":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float dustMg) ||
                    !float.IsFinite(dustMg))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /precipitator dust <dustMgM3> [ashMgM3] [sporeMgM3]");
                    return true;
                }

                float ashMg = 0.0f;
                if (parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedAsh))
                {
                    ashMg = parsedAsh;
                }

                float sporeMg = 0.0f;
                if (parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSpore))
                {
                    sporeMg = parsedSpore;
                }

                _pendingEspRequests.Enqueue(new EspCommandRequest(
                    EspCommandKind.SetDustLoad,
                    NodeId: 0u,
                    Position: default,
                    FloatA: Math.Clamp(dustMg, 0.0f, 50000.0f),
                    FloatB: Math.Clamp(ashMg, 0.0f, 50000.0f),
                    FloatC: Math.Clamp(sporeMg, 0.0f, 50000.0f),
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#ffe082]🌫 ESP Ambient Plume:[/color] Dust={0:F1}, Ash={1:F1}, Spore={2:F1} mg/m³ queued.",
                    dustMg, ashMg, sporeMg));
                return true;
            }

            case "inspect":
            {
                ElectrostaticPrecipitatorSnapshotBuffer? snap = LatestElectrostaticPrecipitatorSnapshot;
                if (snap == null || !snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚡ Electrostatic Precipitators:[/color] No active units.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                ElectrostaticPrecipitatorNode inspected = default;
                bool found = false;
                if (hasId)
                {
                    found = TryFindSnapshotEspNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestSnapshotEspNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]⚡ ESP #{requestedId}:[/color] Unit not found.");
                    return true;
                }

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#81d4fa]🔍 ESP #{0} [{1}][/color] @ ({2:F1},{3:F1},{4:F1})\n" +
                    "  HV Corona: {5:F2}/{6:F2} kV (Onset={7:F1}, SparkOver={8:F1}) | I={9:F2} mA | Power={10:F2} kW\n" +
                    "  Deutsch-Anderson: Eff={11:F1}% (w={12:F3} m/s, A_eff={13:F1}/{14:F1} m², Q={15:F1} m³/s)\n" +
                    "  Particulate: In={16:F1} (D={17:F1}, A={18:F1}, S={19:F1}) -> Out={20:F1} mg/m³ | Cap={21:F2} mg/s\n" +
                    "  Plates: {22:F3}/{23:F2} kg ({24:F1}%) | Hopper: {25:F3}/{26:F1} kg | Raps={27} | ArcOvers={28} | O3={29:F2} ppm",
                    inspected.NodeId, inspected.Status,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.CoronaVoltageKv, inspected.TargetVoltageKv, inspected.CoronaOnsetKv, inspected.SparkOverVoltageKv,
                    inspected.CoronaCurrentMa, inspected.PowerDrawKw,
                    inspected.CollectionEfficiency01 * 100.0f, inspected.MigrationVelocityMps,
                    inspected.EffectivePlateAreaM2, inspected.PlateAreaM2, inspected.AirflowM3PerSec,
                    inspected.InletParticulateMgM3, inspected.AmbientDustMgM3, inspected.AmbientAshMgM3, inspected.AmbientSporeMgM3,
                    inspected.OutletParticulateMgM3, inspected.CaptureRateMgPerSec,
                    inspected.PlateDustLoadKg, inspected.PlateCapacityKg, inspected.PlateSaturation01 * 100.0f,
                    inspected.HopperDustMassKg, inspected.HopperCapacityKg,
                    inspected.RapCycleCount, inspected.ArcOverCount, inspected.LocalOzonePpm));
                return true;
            }

            case "status":
            default:
            {
                ElectrostaticPrecipitatorSnapshotBuffer? snap = LatestElectrostaticPrecipitatorSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚡ Electrostatic Precipitators:[/color] Not yet initialized.");
                    return true;
                }

                CoreEspSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#81d4fa]⚡ Electrostatic Precipitators ({0} active, Rap={1}, Fault={2}, Full={3}):[/color] " +
                    "MeanHV={4:F1} kV | I_tot={5:F1} mA | Eff={6:F1}% | Cap={7:F1} mg/s | Hopper={8:F2} kg | O3={9:F2} ppm | {10:F2} kW",
                    s.ActiveNodeCount, s.RappingNodeCount, s.FaultedNodeCount, s.HopperFullCount,
                    s.MeanCoronaVoltageKv, s.TotalCoronaCurrentMa, s.MeanCollectionEfficiency01 * 100.0f,
                    s.TotalCaptureRateMgPerSec, s.TotalHopperDustMassKg, s.PeakOzonePpm, s.TotalPowerDrawKw));

                int limit = Math.Min(snap.NodeCount, 6);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly ElectrostaticPrecipitatorNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • ESP #{0} [{1}] @ ({2:F1},{3:F1},{4:F1}): {5:F1}kV/{6:F1}mA | Eff={7:F1}% | Cap={8:F1}mg/s | Plate={9:F0}% | Hopper={10:F2}kg",
                        n.NodeId, n.Status, n.Position.X, n.Position.Y, n.Position.Z,
                        n.CoronaVoltageKv, n.CoronaCurrentMa, n.CollectionEfficiency01 * 100.0f,
                        n.CaptureRateMgPerSec, n.PlateSaturation01 * 100.0f, n.HopperDustMassKg));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralEspAnchor(float targetX, float targetZ)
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

    private void DrainEspCommandsLocked(ElectrostaticDustPrecipitatorEngine engine)
    {
        while (_pendingEspRequests.TryDequeue(out EspCommandRequest req))
        {
            switch (req.Kind)
            {
                case EspCommandKind.Place:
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
                        placePos = ResolveProceduralEspAnchor(heroPos.X + 3.0f, heroPos.Z - 2.0f);
                    }

                    uint newId = engine.RegisterPrecipitator(placePos, engine.GlobalTargetVoltageKv);
                    if (newId > 0u && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(placePos.X);
                        int by = (int)MathF.Floor(placePos.Y);
                        int bz = (int)MathF.Floor(placePos.Z);
                        _voxelWorld.SetVoxel(bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.MetalSteel));
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;
                }

                case EspCommandKind.SetVoltageKv:
                    if (req.NodeId > 0u)
                    {
                        engine.SetUnitTargetVoltageKv(req.NodeId, req.FloatA);
                    }
                    else
                    {
                        engine.SetTargetVoltageKv(req.FloatA);
                    }
                    break;

                case EspCommandKind.TriggerRap:
                    if (req.NodeId > 0u)
                    {
                        engine.TriggerRapping(req.NodeId);
                    }
                    else
                    {
                        engine.TriggerRappingAll();
                    }
                    break;

                case EspCommandKind.EmptyHopper:
                    if (req.NodeId > 0u)
                    {
                        engine.EmptyHopper(req.NodeId);
                    }
                    else
                    {
                        engine.EmptyAllHoppers();
                    }
                    break;

                case EspCommandKind.ResetFault:
                    if (req.NodeId > 0u)
                    {
                        engine.ResetArcOverFault(req.NodeId);
                    }
                    else
                    {
                        engine.ResetAllFaults();
                    }
                    break;

                case EspCommandKind.SetDustLoad:
                    engine.SetAmbientParticulateLoad(req.FloatA, req.FloatB, req.FloatC);
                    break;
            }
        }
    }

    private StandardMaterial3D ResolveEspHousingMaterial(ElectrostaticPrecipitatorStatus status) =>
        status switch
        {
            ElectrostaticPrecipitatorStatus.ArcOverFault => _espMatArcFault!,
            ElectrostaticPrecipitatorStatus.Rapping => _espMatRapping!,
            ElectrostaticPrecipitatorStatus.PlateSaturated => _espMatSaturated!,
            ElectrostaticPrecipitatorStatus.HopperFull => _espMatHopperFull!,
            _ => _espMatNominal!
        };

    private static void UpdateEspTelemetryLabel(Label3D label, in ElectrostaticPrecipitatorNode node)
    {
        if (node.IsArcOverFault)
        {
            label.Modulate = new GColor(1.0f, 0.28f, 0.24f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "ESP #{0} [ARC-OVER FAULT]\nSpark>{1:F1}kV | Moisture {2:F0}% | /precipitator reset {0}",
                node.NodeId, node.SparkOverVoltageKv, node.EnvMoisture01 * 100.0f);
            return;
        }

        label.Modulate = node.Status switch
        {
            ElectrostaticPrecipitatorStatus.Rapping => new GColor(0.95f, 0.88f, 0.35f),
            ElectrostaticPrecipitatorStatus.HopperFull => new GColor(1.0f, 0.62f, 0.22f),
            ElectrostaticPrecipitatorStatus.PlateSaturated => new GColor(1.0f, 0.78f, 0.35f),
            _ => new GColor(0.50f, 0.90f, 1.0f)
        };

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "ESP #{0} [{1}] {2:F1}kV / {3:F1}mA\nEff {4:F1}% | {5:F1} mg/s | Plate {6:F0}% | Hop {7:F2}kg | O3 {8:F2}ppm",
            node.NodeId,
            node.Status,
            node.CoronaVoltageKv,
            node.CoronaCurrentMa,
            node.CollectionEfficiency01 * 100.0f,
            node.CaptureRateMgPerSec,
            node.PlateSaturation01 * 100.0f,
            node.HopperDustMassKg,
            node.LocalOzonePpm);
    }

    private static bool TryFindSnapshotEspNode(
        ElectrostaticPrecipitatorSnapshotBuffer snap,
        uint nodeId,
        out ElectrostaticPrecipitatorNode node)
    {
        int count = Math.Min(snap.NodeCount, ElectrostaticDustPrecipitatorEngine.MaxNodes);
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

    private static bool TryFindNearestSnapshotEspNode(
        ElectrostaticPrecipitatorSnapshotBuffer snap,
        SVector3 pos,
        out ElectrostaticPrecipitatorNode node)
    {
        int count = Math.Min(snap.NodeCount, ElectrostaticDustPrecipitatorEngine.MaxNodes);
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

    private void EnsureElectrostaticPrecipitatorVisuals()
    {
        if (_espRoot != null && IsInstanceValid(_espRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _espRoot = new Node3D { Name = "ElectrostaticPrecipitatorsRoot", Visible = false };
        AddChild(_espRoot);

        _espHousingMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildEspHousingMicroVoxels());
        _espCollectorPlateMesh ??= BuildCollectorPlateArrayMesh();
        _espCoronaWireMesh ??= BuildCoronaWireArrayMesh();

        _espMatNominal ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.24f, 0.68f, 0.96f),
            EmissionEnergyMultiplier = 0.24f,
            Metallic = 0.55f,
            Roughness = 0.36f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _espMatRapping ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.95f, 0.85f, 0.25f),
            EmissionEnergyMultiplier = 0.55f,
            Metallic = 0.50f,
            Roughness = 0.38f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _espMatSaturated ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.85f, 0.58f, 0.22f),
            EmissionEnergyMultiplier = 0.42f,
            Metallic = 0.35f,
            Roughness = 0.55f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _espMatArcFault ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.20f, 0.16f),
            EmissionEnergyMultiplier = 1.15f,
            Metallic = 0.45f,
            Roughness = 0.40f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _espMatHopperFull ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.96f, 0.52f, 0.15f),
            EmissionEnergyMultiplier = 0.68f,
            Metallic = 0.40f,
            Roughness = 0.48f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _espMatPlateClean ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.78f,
            Roughness = 0.28f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _espMatPlateDusty ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            AlbedoColor = new GColor(0.76f, 0.72f, 0.66f),
            Metallic = 0.22f,
            Roughness = 0.78f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _espMatCoronaActive ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.45f, 0.85f, 1.0f),
            EmissionEnergyMultiplier = 1.40f,
            Metallic = 0.60f,
            Roughness = 0.22f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _espMatCoronaIdle ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.70f,
            Roughness = 0.35f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < ElectrostaticDustPrecipitatorEngine.MaxNodes; i++)
        {
            var unitRoot = new Node3D { Name = $"EspUnit_{i}", Visible = false };
            var housing = new MeshInstance3D
            {
                Name = $"EspHousing_{i}",
                Mesh = _espHousingMesh,
                MaterialOverride = _espMatNominal
            };
            var plates = new MeshInstance3D
            {
                Name = $"EspCollectorPlates_{i}",
                Mesh = _espCollectorPlateMesh,
                MaterialOverride = _espMatPlateClean,
                Position = new GVector3(0.0f, 0.78f, 0.0f)
            };
            var corona = new MeshInstance3D
            {
                Name = $"EspCoronaWires_{i}",
                Mesh = _espCoronaWireMesh,
                MaterialOverride = _espMatCoronaActive,
                Position = new GVector3(0.0f, 0.78f, 0.0f)
            };
            var label = new Label3D
            {
                Name = $"EspTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 2.25f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            unitRoot.AddChild(housing);
            unitRoot.AddChild(plates);
            unitRoot.AddChild(corona);
            unitRoot.AddChild(label);
            _espRoot.AddChild(unitRoot);

            _espUnitRoots[i] = unitRoot;
            _espHousingMeshes[i] = housing;
            _espPlateMeshes[i] = plates;
            _espCoronaMeshes[i] = corona;
            _espUnitLabels[i] = label;
        }
    }

    private static ToolMicroVoxel[] BuildEspHousingMicroVoxels() => new[]
    {
        // Grounded foundation & pyramidal dust hopper base
        new ToolMicroVoxel(new SVector3(0.0f, 0.12f, 0.0f), new SVector3(1.18f, 0.24f, 1.18f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockObsidian),
        new ToolMicroVoxel(new SVector3(0.0f, 0.34f, 0.0f), new SVector3(0.86f, 0.22f, 0.86f), VoxelToolModelGenerator.SteelBody, MaterialId.MetalSteel),
        // Structural side stanchions framing the open collector plate chamber
        new ToolMicroVoxel(new SVector3(-0.46f, 0.78f, -0.40f), new SVector3(0.14f, 0.68f, 0.16f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.46f, 0.78f, -0.40f), new SVector3(0.14f, 0.68f, 0.16f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(-0.46f, 0.78f, 0.40f), new SVector3(0.14f, 0.68f, 0.16f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.46f, 0.78f, 0.40f), new SVector3(0.14f, 0.68f, 0.16f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        // Top header manifold & porcelain HV insulator bushing turret
        new ToolMicroVoxel(new SVector3(0.0f, 1.20f, 0.0f), new SVector3(1.06f, 0.18f, 0.96f), VoxelToolModelGenerator.SteelBevel, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 1.44f, 0.0f), new SVector3(0.32f, 0.30f, 0.32f), 0xFFE6EEF5u, MaterialId.RockQuartzite),
        new ToolMicroVoxel(new SVector3(0.0f, 1.68f, 0.0f), new SVector3(0.18f, 0.20f, 0.18f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper),
        // Induced-draft exhaust duct & rapping hammer housing
        new ToolMicroVoxel(new SVector3(0.36f, 1.42f, -0.26f), new SVector3(0.28f, 0.34f, 0.28f), VoxelToolModelGenerator.SteelHighlight, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(-0.42f, 1.32f, 0.0f), new SVector3(0.20f, 0.18f, 0.26f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalBronze)
    };

    /// <summary>
    /// Builds 5 parallel vertical collector plates as a single CW-wound <see cref="ArrayMesh"/>
    /// compatible with <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// </summary>
    private static ArrayMesh BuildCollectorPlateArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int PlateCount = 5;
        const float HalfWidth = 0.018f;
        const float HalfHeight = 0.32f;
        const float HalfDepth = 0.34f;
        const float Spacing = 0.17f;
        float startX = -0.5f * (PlateCount - 1) * Spacing;

        GColor topColor = new(0.76f, 0.84f, 0.92f);
        GColor sideColor = new(0.46f, 0.54f, 0.64f);
        GColor bottomColor = new(0.24f, 0.28f, 0.35f);

        for (int p = 0; p < PlateCount; p++)
        {
            float cx = startX + (p * Spacing);
            AddCwBox(
                st,
                new GVector3(cx, 0.0f, 0.0f),
                new GVector3(HalfWidth, HalfHeight, HalfDepth),
                topColor,
                sideColor,
                bottomColor);
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds suspended corona-discharge wire electrodes between the collector plates
    /// as a CW-wound <see cref="ArrayMesh"/> compatible with <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// </summary>
    private static ArrayMesh BuildCoronaWireArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int GapCount = 4;
        const float Spacing = 0.17f;
        float startX = -0.5f * (GapCount - 1) * Spacing;

        GColor wireTop = new(0.68f, 0.94f, 1.0f);
        GColor wireSide = new(0.38f, 0.78f, 0.98f);
        GColor weightColor = new(0.82f, 0.58f, 0.28f);

        for (int g = 0; g < GapCount; g++)
        {
            float gx = startX + (g * Spacing);
            // Two vertical corona wires per inter-plate channel + lower tension weights
            AddCwBox(st, new GVector3(gx, 0.02f, -0.14f), new GVector3(0.012f, 0.28f, 0.012f), wireTop, wireSide, wireSide);
            AddCwBox(st, new GVector3(gx, 0.02f, 0.14f), new GVector3(0.012f, 0.28f, 0.012f), wireTop, wireSide, wireSide);
            AddCwBox(st, new GVector3(gx, -0.26f, -0.14f), new GVector3(0.026f, 0.035f, 0.026f), weightColor, weightColor, weightColor);
            AddCwBox(st, new GVector3(gx, -0.26f, 0.14f), new GVector3(0.026f, 0.035f, 0.026f), weightColor, weightColor, weightColor);
        }

        return st.Commit();
    }

    /// <summary>
    /// Emits an axis-aligned box into <paramref name="st"/> using strict Godot 4 Clockwise (CW)
    /// front-facing triangle winding for outward normals.
    /// </summary>
    private static void AddCwBox(
        SurfaceTool st,
        GVector3 center,
        GVector3 halfExtents,
        GColor topColor,
        GColor sideColor,
        GColor bottomColor)
    {
        float x0 = center.X - halfExtents.X;
        float x1 = center.X + halfExtents.X;
        float y0 = center.Y - halfExtents.Y;
        float y1 = center.Y + halfExtents.Y;
        float z0 = center.Z - halfExtents.Z;
        float z1 = center.Z + halfExtents.Z;

        // +Y Top (CW looking from +Y)
        AddCwQuad(st,
            new GVector3(x0, y1, z0), new GVector3(x1, y1, z0),
            new GVector3(x1, y1, z1), new GVector3(x0, y1, z1),
            GVector3.Up, topColor);

        // -Y Bottom (CW looking from -Y)
        AddCwQuad(st,
            new GVector3(x0, y0, z1), new GVector3(x1, y0, z1),
            new GVector3(x1, y0, z0), new GVector3(x0, y0, z0),
            GVector3.Down, bottomColor);

        // +Z Front (CW looking from +Z)
        AddCwQuad(st,
            new GVector3(x0, y1, z1), new GVector3(x1, y1, z1),
            new GVector3(x1, y0, z1), new GVector3(x0, y0, z1),
            GVector3.Back, sideColor);

        // -Z Back (CW looking from -Z)
        AddCwQuad(st,
            new GVector3(x1, y1, z0), new GVector3(x0, y1, z0),
            new GVector3(x0, y0, z0), new GVector3(x1, y0, z0),
            GVector3.Forward, sideColor);

        // +X Right (CW looking from +X)
        AddCwQuad(st,
            new GVector3(x1, y1, z1), new GVector3(x1, y1, z0),
            new GVector3(x1, y0, z0), new GVector3(x1, y0, z1),
            GVector3.Right, sideColor);

        // -X Left (CW looking from -X)
        AddCwQuad(st,
            new GVector3(x0, y1, z0), new GVector3(x0, y1, z1),
            new GVector3(x0, y0, z1), new GVector3(x0, y0, z0),
            GVector3.Left, sideColor);
    }

    private static void AddCwQuad(
        SurfaceTool st,
        GVector3 a,
        GVector3 b,
        GVector3 c,
        GVector3 d,
        GVector3 normal,
        GColor color)
    {
        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);

        st.SetNormal(normal);
        st.SetColor(color);
        st.AddVertex(a);
        st.AddVertex(c);
        st.AddVertex(d);
    }
}
