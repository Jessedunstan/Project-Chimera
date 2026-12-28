using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CorePeltierSnapshotFrame = Chimera.Core.Physics.ThermoelectricPeltierSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="ThermoelectricPeltierCoolerEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel cold-plate/drip-pan bases via <see cref="VoxelToolMeshBuilder"/> alongside CW-wound
/// procedural <see cref="ArrayMesh"/> Bi2Te3 Peltier junctions and finned heatsink arrays
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-unit <see cref="Label3D"/> Seebeck/condensate/exhaust telemetry, exposes F3 debug
/// overlay helper, and handles <c>/peltier [status|place|inspect|current|purge]</c>.
/// </summary>
public partial class MainWorld
{
    private enum PeltierCommandKind : byte
    {
        Place = 0,
        SetCurrentAmps = 1,
        Purge = 2
    }

    private readonly record struct PeltierCommandRequest(
        PeltierCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        bool HasExplicitPosition,
        bool HasExplicitValue);

    private readonly object _peltierLock = new();
    private ThermoelectricPeltierCoolerEngine? _peltierEngine;
    private DoubleBufferedSnapshot<ThermoelectricPeltierSnapshotBuffer>? _peltierSnapshotBuffer;
    private readonly ConcurrentQueue<PeltierCommandRequest> _pendingPeltierRequests = new();
    private bool _peltierInitialized;

    private Node3D? _peltierRoot;
    private ArrayMesh? _peltierChassisMesh;
    private ArrayMesh? _peltierJunctionMesh;
    private ArrayMesh? _peltierHeatsinkMesh;
    private StandardMaterial3D? _peltierMatNominal;
    private StandardMaterial3D? _peltierMatCondensing;
    private StandardMaterial3D? _peltierMatFrosting;
    private StandardMaterial3D? _peltierMatJouleSaturated;
    private StandardMaterial3D? _peltierMatThermalRunaway;
    private StandardMaterial3D? _peltierMatOffline;
    private StandardMaterial3D? _peltierMatJunctionActive;
    private StandardMaterial3D? _peltierMatJunctionFault;
    private StandardMaterial3D? _peltierMatHeatsinkCool;
    private StandardMaterial3D? _peltierMatHeatsinkWarm;
    private StandardMaterial3D? _peltierMatHeatsinkHot;

    private readonly Node3D?[] _peltierUnitRoots = new Node3D?[ThermoelectricPeltierCoolerEngine.MaxNodes];
    private readonly MeshInstance3D?[] _peltierChassisMeshes = new MeshInstance3D?[ThermoelectricPeltierCoolerEngine.MaxNodes];
    private readonly MeshInstance3D?[] _peltierJunctionMeshes = new MeshInstance3D?[ThermoelectricPeltierCoolerEngine.MaxNodes];
    private readonly MeshInstance3D?[] _peltierHeatsinkMeshes = new MeshInstance3D?[ThermoelectricPeltierCoolerEngine.MaxNodes];
    private readonly Label3D?[] _peltierUnitLabels = new Label3D?[ThermoelectricPeltierCoolerEngine.MaxNodes];
    private readonly ThermoelectricPeltierStatus[] _lastRenderedPeltierStatus =
        new ThermoelectricPeltierStatus[ThermoelectricPeltierCoolerEngine.MaxNodes];
    private ulong _lastPeltierLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for thermoelectric Peltier coolers.</summary>
    public DoubleBufferedSnapshot<ThermoelectricPeltierSnapshotBuffer>? ThermoelectricPeltierSnapshotBuffer =>
        _peltierSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the thermoelectric Peltier cooler array.</summary>
    public ThermoelectricPeltierSnapshotBuffer? LatestThermoelectricPeltierSnapshot =>
        _peltierSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes baseline thermoelectric Peltier cooler
    /// units on procedural terrain near the shelter and publishes the initial snapshot.
    /// </summary>
    public void InitThermoelectricPeltierCoolers()
    {
        SVector3 anchor = ResolveProceduralPeltierAnchor(_shelterCenterPos.X + 8.0f, _shelterCenterPos.Z - 10.0f);

        lock (_peltierLock)
        {
            _peltierEngine ??= new ThermoelectricPeltierCoolerEngine();
            _peltierEngine.Reset();
            _peltierEngine.AttachFluxBus(_causalFluxBus);
            _peltierEngine.AttachDfThermodynamics(_workOrderDfThermo);

            _peltierEngine.RegisterPeltierUnit(anchor, ThermoelectricPeltierCoolerEngine.DefaultTargetCurrentAmps);
            _peltierEngine.Step(0UL, _voxelWorld, _workOrderDfThermo, _causalFluxBus);

            _peltierSnapshotBuffer = _peltierEngine.SnapshotBuffer;
            _peltierInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsurePeltierVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsurePeltierVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="ThermoelectricPeltierCoolerEngine"/> against
    /// <see cref="VoxelWorld"/>, optional <c>DfThermodynamicsEngine</c>, and <c>CausalFluxBus</c>,
    /// and publishes an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepThermoelectricPeltierCoolers(ulong microTick)
    {
        lock (_peltierLock)
        {
            if (!_peltierInitialized || _peltierEngine == null || _peltierSnapshotBuffer == null)
            {
                InitThermoelectricPeltierCoolers();
            }

            ThermoelectricPeltierCoolerEngine engine = _peltierEngine!;
            DrainPeltierCommandsLocked(engine);
            engine.Step(microTick, _voxelWorld, _workOrderDfThermo, _causalFluxBus);
            _peltierSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel
    /// cold-plate/drip-pan bases, CW-wound Bi2Te3 Peltier ceramic junctions, finned heatsinks,
    /// and per-unit <see cref="Label3D"/> Seebeck/condensate/exhaust telemetry.
    /// </summary>
    public void RenderThermoelectricPeltierCoolers()
    {
        ThermoelectricPeltierSnapshotBuffer? snap = _peltierSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsurePeltierVisuals();
        if (_peltierRoot == null)
        {
            return;
        }

        bool anyActive = snap.NodeCount > 0 && !_isPaused;
        _peltierRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastPeltierLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastPeltierLabelRefreshTick = labelBucket;
        }

        int count = Math.Min(snap.NodeCount, ThermoelectricPeltierCoolerEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            ref readonly ThermoelectricPeltierNode node = ref snap.Nodes[i];
            Node3D? unitRoot = _peltierUnitRoots[i];
            MeshInstance3D? chassis = _peltierChassisMeshes[i];
            MeshInstance3D? junction = _peltierJunctionMeshes[i];
            MeshInstance3D? heatsink = _peltierHeatsinkMeshes[i];
            Label3D? label = _peltierUnitLabels[i];

            if (unitRoot == null || chassis == null || junction == null || heatsink == null || label == null)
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

            chassis.MaterialOverride = ResolvePeltierChassisMaterial(node.Status);
            junction.MaterialOverride = (node.IsThermalRunaway || node.Status == ThermoelectricPeltierStatus.JouleSaturated)
                ? _peltierMatJunctionFault
                : (node.DriveCurrentAmps > 0.1f ? _peltierMatJunctionActive : _peltierMatOffline);

            float hotTempC = node.HotSideTempC;
            heatsink.MaterialOverride = hotTempC >= 85.0f
                ? _peltierMatHeatsinkHot
                : (hotTempC >= 42.0f ? _peltierMatHeatsinkWarm : _peltierMatHeatsinkCool);

            bool statusChanged = _lastRenderedPeltierStatus[i] != node.Status;
            _lastRenderedPeltierStatus[i] = node.Status;

            if (refreshLabels || statusChanged)
            {
                UpdatePeltierTelemetryLabel(label, in node);
            }
        }

        for (int i = count; i < ThermoelectricPeltierCoolerEngine.MaxNodes; i++)
        {
            if (_peltierUnitRoots[i] != null)
            {
                _peltierUnitRoots[i]!.Visible = false;
            }
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetThermoelectricPeltierCoolersDebugLine()
    {
        ThermoelectricPeltierSnapshotBuffer? snap = LatestThermoelectricPeltierSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Peltier Coolers: Offline";
        }

        CorePeltierSnapshotFrame s = snap.Summary;
        float coldC = SimulationConstants.KelvinToCelsius(s.MeanColdSideTempK);
        float minColdC = SimulationConstants.KelvinToCelsius(s.MinColdSideTempK);
        float hotC = SimulationConstants.KelvinToCelsius(s.MeanHotSideTempK);

        return string.Format(
            CultureInfo.InvariantCulture,
            "Peltier Coolers: Units={0} (Cond={1}, Frost={2}, Fault={3}) | Tc={4:F1}°C (Min={5:F1}°C) | Th={6:F1}°C | Qc={7:F2} kW | Exhaust={8:F2} kW | Pin={9:F2} kW | COP={10:F2} | Dew={11:F2} L ({12:F2} L/h) [/peltier]",
            s.ActiveNodeCount,
            s.CondensingNodeCount,
            s.FrostingNodeCount,
            s.FaultedNodeCount,
            coldC,
            minColdC,
            hotC,
            s.TotalColdSideCoolingKw,
            s.TotalHotSideExhaustKw,
            s.TotalElectricalPowerKw,
            s.MeanCop,
            s.TotalCondensateLiters,
            s.TotalCondensateRateLitersPerHour);
    }

    /// <summary>
    /// Handles <c>/peltier [status|place|inspect|current|purge]</c> Command Chat directives
    /// for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleThermoelectricPeltierCoolersCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/peltier" && verb != "peltier")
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
                float amps = ThermoelectricPeltierCoolerEngine.DefaultTargetCurrentAmps;
                bool hasAmps = false;

                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                    if (parts.Length >= 6 &&
                        float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedAmps) &&
                        float.IsFinite(parsedAmps))
                    {
                        amps = Math.Clamp(parsedAmps, ThermoelectricPeltierCoolerEngine.MinCurrentAmps, ThermoelectricPeltierCoolerEngine.MaxCurrentAmps);
                        hasAmps = true;
                    }
                }
                else if (parts.Length >= 3 &&
                         float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float singleAmps) &&
                         float.IsFinite(singleAmps))
                {
                    amps = Math.Clamp(singleAmps, ThermoelectricPeltierCoolerEngine.MinCurrentAmps, ThermoelectricPeltierCoolerEngine.MaxCurrentAmps);
                    hasAmps = true;
                }

                _pendingPeltierRequests.Enqueue(new PeltierCommandRequest(
                    PeltierCommandKind.Place,
                    NodeId: 0u,
                    Position: targetPos,
                    FloatValue: amps,
                    HasExplicitPosition: hasCoords,
                    HasExplicitValue: hasAmps));

                _commandChat?.AddLogMessage("[color=#4fc3f7]❄ Thermoelectric Peltier Cooler:[/color] Solid-state cooler module placement queued.");
                TriggerAlertBanner("❄ Peltier Cooler Queued", 2.0f, new GColor(0.32f, 0.82f, 0.98f));
                return true;
            }

            case "current":
            case "amps":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float amps) ||
                    !float.IsFinite(amps))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /peltier current <amps> [nodeId]");
                    return true;
                }

                uint nodeId = 0u;
                if (parts.Length >= 4 && uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                float clampedAmps = Math.Clamp(
                    amps,
                    ThermoelectricPeltierCoolerEngine.MinCurrentAmps,
                    ThermoelectricPeltierCoolerEngine.MaxCurrentAmps);

                _pendingPeltierRequests.Enqueue(new PeltierCommandRequest(
                    PeltierCommandKind.SetCurrentAmps,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: clampedAmps,
                    HasExplicitPosition: false,
                    HasExplicitValue: true));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#4fc3f7]⚡ Peltier #{nodeId}:[/color] Drive current target set to {clampedAmps:F1} A."
                    : $"[color=#4fc3f7]⚡ Peltier Array:[/color] Global drive current target set to {clampedAmps:F1} A.");
                return true;
            }

            case "purge":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingPeltierRequests.Enqueue(new PeltierCommandRequest(
                    PeltierCommandKind.Purge,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: 0.0f,
                    HasExplicitPosition: false,
                    HasExplicitValue: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#81d4fa]↺ Peltier #{nodeId}:[/color] Defrost, condensate drain & thermal breaker reset queued."
                    : "[color=#81d4fa]↺ Peltier Array:[/color] Full defrost, condensate purge & thermal reset queued.");
                return true;
            }

            case "inspect":
            {
                ThermoelectricPeltierSnapshotBuffer? snap = LatestThermoelectricPeltierSnapshot;
                if (snap == null || !snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]❄ Peltier Coolers:[/color] No active units to inspect.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                ThermoelectricPeltierNode inspected = default;
                bool found = false;
                if (hasId)
                {
                    found = TryFindSnapshotPeltierNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestSnapshotPeltierNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]❄ Peltier #{requestedId}:[/color] Unit not found.");
                    return true;
                }

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4fc3f7]🔍 Peltier #{0} [{1}][/color] @ ({2:F1},{3:F1},{4:F1})\n" +
                    "  Current: {5:F2}/{6:F2} A | alpha={7:F2} V/K | R={8:F2} Ohm | K={9:F1} W/K\n" +
                    "  Cold: {10:F2}°C | Hot: {11:F2}°C (dT={12:F2} K) | Env: {13:F2}°C ({14:P0} RH, Dew={15:F2}°C)\n" +
                    "  Seebeck Qc={16:+0.000;-0.000;0.000} kW (Peltier={17:F3}, 0.5*Joule={18:F3}, Back={19:F3}) | Pin={20:F3} kW | Exhaust={21:F3} kW | COP={22:F2}\n" +
                    "  Condensate: {23:F3} L ({24:F2} L/h) | Cold Fin Frost: {25:F2} mm | Runaways={26}",
                    inspected.NodeId, inspected.Status,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.DriveCurrentAmps, inspected.TargetCurrentAmps,
                    inspected.SeebeckCoeffVPerK, inspected.InternalResistanceOhm, inspected.ThermalConductanceWPerK,
                    inspected.ColdSideTempC, inspected.HotSideTempC, inspected.DeltaTempK,
                    SimulationConstants.KelvinToCelsius(inspected.AmbientTempK), inspected.AmbientHumidity01, inspected.DewPointTempC,
                    inspected.ColdSideCoolingKw, inspected.PeltierPumpingKw, inspected.JouleHeatKw * 0.5f, inspected.FourierBackConductionKw,
                    inspected.ElectricalPowerKw, inspected.HotSideExhaustKw, inspected.Cop,
                    inspected.CondensateLiters, inspected.CondensateRateLitersPerHour,
                    inspected.FrostThicknessMm, inspected.ThermalRunawayCount));
                return true;
            }

            case "status":
            default:
            {
                ThermoelectricPeltierSnapshotBuffer? snap = LatestThermoelectricPeltierSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]❄ Peltier Coolers:[/color] Not yet initialized.");
                    return true;
                }

                CorePeltierSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4fc3f7]❄ Thermoelectric Peltier Coolers ({0} active, Cond={1}, Frost={2}, Fault={3}, Target={4:F1} A):[/color] " +
                    "MeanTc={5:F1}°C (Min={6:F1}°C) | MeanTh={7:F1}°C | Qc={8:F2} kW | Exhaust={9:F2} kW | Pin={10:F2} kW | COP={11:F2} | Dew={12:F2} L",
                    s.ActiveNodeCount, s.CondensingNodeCount, s.FrostingNodeCount, s.FaultedNodeCount,
                    snap.GlobalTargetCurrentAmps,
                    SimulationConstants.KelvinToCelsius(s.MeanColdSideTempK),
                    SimulationConstants.KelvinToCelsius(s.MinColdSideTempK),
                    SimulationConstants.KelvinToCelsius(s.MeanHotSideTempK),
                    s.TotalColdSideCoolingKw,
                    s.TotalHotSideExhaustKw,
                    s.TotalElectricalPowerKw,
                    s.MeanCop,
                    s.TotalCondensateLiters));

                int limit = Math.Min(snap.NodeCount, 6);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly ThermoelectricPeltierNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • Peltier #{0} [{1}] @ ({2:F1},{3:F1},{4:F1}): {5:F1}A | Tc={6:F1}°C / Th={7:F1}°C | Qc={8:+0.00;-0.00;0.00}kW | Exh={9:F2}kW | Dew={10:F2}L",
                        n.NodeId, n.Status, n.Position.X, n.Position.Y, n.Position.Z,
                        n.DriveCurrentAmps, n.ColdSideTempC, n.HotSideTempC,
                        n.ColdSideCoolingKw, n.HotSideExhaustKw, n.CondensateLiters));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralPeltierAnchor(float targetX, float targetZ)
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

    private void DrainPeltierCommandsLocked(ThermoelectricPeltierCoolerEngine engine)
    {
        while (_pendingPeltierRequests.TryDequeue(out PeltierCommandRequest req))
        {
            switch (req.Kind)
            {
                case PeltierCommandKind.Place:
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
                        placePos = ResolveProceduralPeltierAnchor(heroPos.X + 2.5f, heroPos.Z - 2.0f);
                    }

                    float amps = req.HasExplicitValue ? req.FloatValue : engine.GlobalTargetCurrentAmps;
                    uint newId = engine.RegisterPeltierUnit(placePos, amps);
                    if (newId > 0u && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(placePos.X);
                        int by = (int)MathF.Floor(placePos.Y);
                        int bz = (int)MathF.Floor(placePos.Z);
                        _voxelWorld.SetVoxel(bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.MetalCopper));
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;
                }

                case PeltierCommandKind.SetCurrentAmps:
                    if (req.NodeId > 0u)
                    {
                        engine.SetUnitTargetCurrentAmps(req.NodeId, req.FloatValue);
                    }
                    else
                    {
                        engine.SetTargetCurrentAmps(req.FloatValue);
                    }
                    break;

                case PeltierCommandKind.Purge:
                    if (req.NodeId > 0u)
                    {
                        engine.PurgeAndDefrostNode(req.NodeId);
                    }
                    else
                    {
                        engine.PurgeAndDefrostAll();
                    }
                    break;
            }
        }
    }

    private StandardMaterial3D ResolvePeltierChassisMaterial(ThermoelectricPeltierStatus status) =>
        status switch
        {
            ThermoelectricPeltierStatus.ThermalRunaway => _peltierMatThermalRunaway!,
            ThermoelectricPeltierStatus.JouleSaturated => _peltierMatJouleSaturated!,
            ThermoelectricPeltierStatus.Frosting => _peltierMatFrosting!,
            ThermoelectricPeltierStatus.Condensing => _peltierMatCondensing!,
            ThermoelectricPeltierStatus.Offline => _peltierMatOffline!,
            _ => _peltierMatNominal!
        };

    private static void UpdatePeltierTelemetryLabel(Label3D label, in ThermoelectricPeltierNode node)
    {
        if (node.IsThermalRunaway)
        {
            label.Modulate = new GColor(1.0f, 0.25f, 0.20f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "PELTIER #{0} [THERMAL RUNAWAY]\nTh={1:F1}°C | Tc={2:F1}°C | /peltier purge {0}",
                node.NodeId, node.HotSideTempC, node.ColdSideTempC);
            return;
        }

        label.Modulate = node.Status switch
        {
            ThermoelectricPeltierStatus.JouleSaturated => new GColor(1.0f, 0.56f, 0.22f),
            ThermoelectricPeltierStatus.Frosting => new GColor(0.68f, 0.94f, 1.0f),
            ThermoelectricPeltierStatus.Condensing => new GColor(0.32f, 0.88f, 1.0f),
            ThermoelectricPeltierStatus.Offline => new GColor(0.68f, 0.74f, 0.78f),
            _ => new GColor(0.42f, 0.90f, 0.96f)
        };

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "PELTIER #{0} [{1}] {2:F1}A\nTc {3:F1}°C | Th {4:F1}°C (dT {5:F1}K)\nQc {6:+0.00;-0.00;0.00}kW | Exh {7:F2}kW | COP {8:F2} | Dew {9:F2}L",
            node.NodeId,
            node.Status,
            node.DriveCurrentAmps,
            node.ColdSideTempC,
            node.HotSideTempC,
            node.DeltaTempK,
            node.ColdSideCoolingKw,
            node.HotSideExhaustKw,
            node.Cop,
            node.CondensateLiters);
    }

    private static bool TryFindSnapshotPeltierNode(
        ThermoelectricPeltierSnapshotBuffer snap,
        uint nodeId,
        out ThermoelectricPeltierNode node)
    {
        int count = Math.Min(snap.NodeCount, ThermoelectricPeltierCoolerEngine.MaxNodes);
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

    private static bool TryFindNearestSnapshotPeltierNode(
        ThermoelectricPeltierSnapshotBuffer snap,
        SVector3 pos,
        out ThermoelectricPeltierNode node)
    {
        int count = Math.Min(snap.NodeCount, ThermoelectricPeltierCoolerEngine.MaxNodes);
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

    private void EnsurePeltierVisuals()
    {
        if (_peltierRoot != null && IsInstanceValid(_peltierRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _peltierRoot = new Node3D { Name = "ThermoelectricPeltierCoolersRoot", Visible = false };
        AddChild(_peltierRoot);

        _peltierChassisMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildPeltierChassisMicroVoxels());
        _peltierJunctionMesh ??= BuildPeltierJunctionArrayMesh();
        _peltierHeatsinkMesh ??= BuildFinnedHeatsinkArrayMesh();

        _peltierMatNominal ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.20f, 0.72f, 0.96f),
            EmissionEnergyMultiplier = 0.22f,
            Metallic = 0.58f,
            Roughness = 0.34f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatCondensing ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.18f, 0.78f, 1.0f),
            EmissionEnergyMultiplier = 0.36f,
            Metallic = 0.45f,
            Roughness = 0.20f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatFrosting ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.62f, 0.92f, 1.0f),
            EmissionEnergyMultiplier = 0.52f,
            Metallic = 0.28f,
            Roughness = 0.22f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatJouleSaturated ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.95f, 0.56f, 0.14f),
            EmissionEnergyMultiplier = 0.65f,
            Metallic = 0.45f,
            Roughness = 0.38f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatThermalRunaway ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.18f, 0.14f),
            EmissionEnergyMultiplier = 1.15f,
            Metallic = 0.40f,
            Roughness = 0.42f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatOffline ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.55f,
            Roughness = 0.48f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatJunctionActive ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.30f, 0.85f, 1.0f),
            EmissionEnergyMultiplier = 0.72f,
            Metallic = 0.30f,
            Roughness = 0.28f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatJunctionFault ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.28f, 0.14f),
            EmissionEnergyMultiplier = 1.05f,
            Metallic = 0.35f,
            Roughness = 0.35f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatHeatsinkCool ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.78f,
            Roughness = 0.28f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatHeatsinkWarm ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.95f, 0.42f, 0.14f),
            EmissionEnergyMultiplier = 0.32f,
            Metallic = 0.72f,
            Roughness = 0.32f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _peltierMatHeatsinkHot ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.26f, 0.10f),
            EmissionEnergyMultiplier = 0.95f,
            Metallic = 0.65f,
            Roughness = 0.36f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < ThermoelectricPeltierCoolerEngine.MaxNodes; i++)
        {
            var unitRoot = new Node3D { Name = $"PeltierUnit_{i}", Visible = false };
            var chassis = new MeshInstance3D
            {
                Name = $"PeltierChassis_{i}",
                Mesh = _peltierChassisMesh,
                MaterialOverride = _peltierMatNominal
            };
            var junction = new MeshInstance3D
            {
                Name = $"PeltierJunction_{i}",
                Mesh = _peltierJunctionMesh,
                MaterialOverride = _peltierMatJunctionActive,
                Position = new GVector3(0.0f, 0.56f, 0.0f)
            };
            var heatsink = new MeshInstance3D
            {
                Name = $"PeltierHeatsink_{i}",
                Mesh = _peltierHeatsinkMesh,
                MaterialOverride = _peltierMatHeatsinkCool,
                Position = new GVector3(0.0f, 0.76f, 0.0f)
            };
            var label = new Label3D
            {
                Name = $"PeltierTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 1.95f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            unitRoot.AddChild(chassis);
            unitRoot.AddChild(junction);
            unitRoot.AddChild(heatsink);
            unitRoot.AddChild(label);
            _peltierRoot.AddChild(unitRoot);

            _peltierUnitRoots[i] = unitRoot;
            _peltierChassisMeshes[i] = chassis;
            _peltierJunctionMeshes[i] = junction;
            _peltierHeatsinkMeshes[i] = heatsink;
            _peltierUnitLabels[i] = label;
        }
    }

    private static ToolMicroVoxel[] BuildPeltierChassisMicroVoxels() => new[]
    {
        // Grounded obsidian & steel condensate drip basin
        new ToolMicroVoxel(new SVector3(0.0f, 0.10f, 0.0f), new SVector3(1.04f, 0.20f, 1.04f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockObsidian),
        new ToolMicroVoxel(new SVector3(0.0f, 0.26f, 0.0f), new SVector3(0.84f, 0.14f, 0.84f), 0xFF3A7BA6u, MaterialId.MetalSteel),
        // Cold-side copper vapor block & thermal collector fins underneath Peltier wafer
        new ToolMicroVoxel(new SVector3(0.0f, 0.40f, 0.0f), new SVector3(0.68f, 0.18f, 0.68f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        // Ceramic electrical terminal stanchions
        new ToolMicroVoxel(new SVector3(-0.36f, 0.56f, 0.0f), new SVector3(0.12f, 0.24f, 0.20f), 0xFFE6EEF5u, MaterialId.RockQuartzite),
        new ToolMicroVoxel(new SVector3(0.36f, 0.56f, 0.0f), new SVector3(0.12f, 0.24f, 0.20f), 0xFFE6EEF5u, MaterialId.RockQuartzite),
        // Heavy copper power busbars
        new ToolMicroVoxel(new SVector3(-0.44f, 0.46f, 0.0f), new SVector3(0.10f, 0.34f, 0.10f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.44f, 0.46f, 0.0f), new SVector3(0.10f, 0.34f, 0.10f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper)
    };

    /// <summary>
    /// Builds the bismuth-telluride (Bi2Te3) thermoelectric ceramic sandwich wafer and thermoelement pellet array
    /// as a strict Godot 4 CW-wound <see cref="ArrayMesh"/> compatible with <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// </summary>
    private static ArrayMesh BuildPeltierJunctionArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor ceramicTop = new(0.88f, 0.93f, 0.98f);
        GColor ceramicSide = new(0.66f, 0.74f, 0.84f);
        GColor ceramicBottom = new(0.42f, 0.48f, 0.56f);

        GColor pelletTop = new(0.38f, 0.78f, 0.96f);
        GColor pelletSide = new(0.24f, 0.56f, 0.78f);
        GColor pelletBottom = new(0.16f, 0.36f, 0.52f);

        // Lower & upper alumina ceramic substrates
        AddPeltierCwBox(st, new GVector3(0.0f, -0.055f, 0.0f), new GVector3(0.30f, 0.020f, 0.30f), ceramicTop, ceramicSide, ceramicBottom);
        AddPeltierCwBox(st, new GVector3(0.0f, 0.055f, 0.0f), new GVector3(0.30f, 0.020f, 0.30f), ceramicTop, ceramicSide, ceramicBottom);

        // 4x4 grid of N/P Bi2Te3 semiconductor thermoelements sandwiched between ceramics
        const int Grid = 4;
        const float Pitch = 0.135f;
        float start = -0.5f * (Grid - 1) * Pitch;
        for (int gz = 0; gz < Grid; gz++)
        {
            for (int gx = 0; gx < Grid; gx++)
            {
                float px = start + (gx * Pitch);
                float pz = start + (gz * Pitch);
                AddPeltierCwBox(st, new GVector3(px, 0.0f, pz), new GVector3(0.036f, 0.035f, 0.036f), pelletTop, pelletSide, pelletBottom);
            }
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds the hot-side copper spreader plate and 7 vertical extruded cooling fins as a strict
    /// Godot 4 CW-wound <see cref="ArrayMesh"/> compatible with <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// </summary>
    private static ArrayMesh BuildFinnedHeatsinkArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor spreaderTop = new(0.86f, 0.56f, 0.32f);
        GColor spreaderSide = new(0.68f, 0.40f, 0.22f);
        GColor spreaderBottom = new(0.42f, 0.24f, 0.14f);

        GColor finTop = new(0.84f, 0.90f, 0.96f);
        GColor finSide = new(0.56f, 0.64f, 0.74f);
        GColor finBottom = new(0.32f, 0.38f, 0.46f);

        // Heat-spreader base plate
        AddPeltierCwBox(st, new GVector3(0.0f, -0.06f, 0.0f), new GVector3(0.40f, 0.045f, 0.40f), spreaderTop, spreaderSide, spreaderBottom);

        // 7 parallel extruded hot-side rejection fins
        const int FinCount = 7;
        const float FinPitch = 0.115f;
        float startX = -0.5f * (FinCount - 1) * FinPitch;
        for (int f = 0; f < FinCount; f++)
        {
            float fx = startX + (f * FinPitch);
            AddPeltierCwBox(
                st,
                new GVector3(fx, 0.16f, 0.0f),
                new GVector3(0.018f, 0.18f, 0.38f),
                finTop,
                finSide,
                finBottom);
        }

        return st.Commit();
    }

    private static void AddPeltierCwBox(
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
        AddPeltierCwQuad(st,
            new GVector3(x0, y1, z0), new GVector3(x1, y1, z0),
            new GVector3(x1, y1, z1), new GVector3(x0, y1, z1),
            GVector3.Up, topColor);

        // -Y Bottom (CW looking from -Y)
        AddPeltierCwQuad(st,
            new GVector3(x0, y0, z1), new GVector3(x1, y0, z1),
            new GVector3(x1, y0, z0), new GVector3(x0, y0, z0),
            GVector3.Down, bottomColor);

        // +Z Front (CW looking from +Z)
        AddPeltierCwQuad(st,
            new GVector3(x0, y1, z1), new GVector3(x1, y1, z1),
            new GVector3(x1, y0, z1), new GVector3(x0, y0, z1),
            GVector3.Back, sideColor);

        // -Z Back (CW looking from -Z)
        AddPeltierCwQuad(st,
            new GVector3(x1, y1, z0), new GVector3(x0, y1, z0),
            new GVector3(x0, y0, z0), new GVector3(x1, y0, z0),
            GVector3.Forward, sideColor);

        // +X Right (CW looking from +X)
        AddPeltierCwQuad(st,
            new GVector3(x1, y1, z1), new GVector3(x1, y1, z0),
            new GVector3(x1, y0, z0), new GVector3(x1, y0, z1),
            GVector3.Right, sideColor);

        // -X Left (CW looking from -X)
        AddPeltierCwQuad(st,
            new GVector3(x0, y1, z0), new GVector3(x0, y1, z1),
            new GVector3(x0, y0, z1), new GVector3(x0, y0, z0),
            GVector3.Left, sideColor);
    }

    private static void AddPeltierCwQuad(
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
