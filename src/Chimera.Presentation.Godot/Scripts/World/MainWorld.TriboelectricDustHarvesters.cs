using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CoreTriboSnapshotFrame = Chimera.Core.Physics.TriboelectricHarvesterSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="TriboelectricDustHarvesterEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel insulator pedestals via <see cref="VoxelToolMeshBuilder"/> alongside CW-wound
/// procedural <see cref="ArrayMesh"/> triboelectric charge towers and corona discharge tori
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-unit <see cref="Label3D"/> Paschen/voltage/current/dust-cake telemetry, exposes
/// an F3 debug overlay helper, and handles <c>/tribo [status|place|wind|discharge|clean|inspect]</c>.
/// </summary>
public partial class MainWorld
{
    private enum TriboCommandKind : byte
    {
        Place = 0,
        SetWind = 1,
        Discharge = 2,
        Clean = 3
    }

    private readonly record struct TriboCommandRequest(
        TriboCommandKind Kind,
        uint NodeId,
        SVector3 VectorValue,
        bool HasExplicitVector);

    private readonly object _triboLock = new();
    private TriboelectricDustHarvesterEngine? _triboEngine;
    private DoubleBufferedSnapshot<TriboelectricHarvesterSnapshotBuffer>? _triboSnapshotBuffer;
    private readonly ConcurrentQueue<TriboCommandRequest> _pendingTriboRequests = new();
    private bool _triboInitialized;

    private Node3D? _triboRoot;
    private ArrayMesh? _triboPedestalMesh;
    private ArrayMesh? _triboChargeTowerMesh;
    private ArrayMesh? _triboCoronaTorusMesh;

    private StandardMaterial3D? _triboMatPedestalDry;
    private StandardMaterial3D? _triboMatPedestalGrounded;
    private StandardMaterial3D? _triboMatTowerIdle;
    private StandardMaterial3D? _triboMatTowerCharging;
    private StandardMaterial3D? _triboMatTowerArcing;
    private StandardMaterial3D? _triboMatTowerGrounded;
    private StandardMaterial3D? _triboMatTowerClogged;
    private StandardMaterial3D? _triboMatTorusIdle;
    private StandardMaterial3D? _triboMatTorusCharging;
    private StandardMaterial3D? _triboMatTorusArcing;
    private StandardMaterial3D? _triboMatTorusGrounded;

    private readonly Node3D?[] _triboUnitRoots = new Node3D?[TriboelectricDustHarvesterEngine.MaxNodes];
    private readonly MeshInstance3D?[] _triboPedestalMeshes = new MeshInstance3D?[TriboelectricDustHarvesterEngine.MaxNodes];
    private readonly MeshInstance3D?[] _triboTowerMeshes = new MeshInstance3D?[TriboelectricDustHarvesterEngine.MaxNodes];
    private readonly MeshInstance3D?[] _triboTorusMeshes = new MeshInstance3D?[TriboelectricDustHarvesterEngine.MaxNodes];
    private readonly Label3D?[] _triboUnitLabels = new Label3D?[TriboelectricDustHarvesterEngine.MaxNodes];
    private readonly TriboelectricHarvesterStatus[] _lastRenderedTriboStatus =
        new TriboelectricHarvesterStatus[TriboelectricDustHarvesterEngine.MaxNodes];
    private ulong _lastTriboLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for triboelectric dust harvesters.</summary>
    public DoubleBufferedSnapshot<TriboelectricHarvesterSnapshotBuffer>? TriboelectricDustHarvesterSnapshotBuffer =>
        _triboSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the triboelectric dust harvester array.</summary>
    public TriboelectricHarvesterSnapshotBuffer? LatestTriboelectricDustHarvesterSnapshot =>
        _triboSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes baseline triboelectric dust harvesters
    /// on procedural terrain near the shelter, attaches <c>UnifiedPotentialField</c> and <c>CausalFluxBus</c>,
    /// and publishes the initial snapshot.
    /// </summary>
    public void InitTriboelectricDustHarvesters()
    {
        SVector3 anchor = ResolveProceduralTriboAnchor(_shelterCenterPos.X + 11.0f, _shelterCenterPos.Z + 9.5f);

        lock (_triboLock)
        {
            _triboEngine ??= new TriboelectricDustHarvesterEngine();
            _triboEngine.Reset();
            _triboEngine.AttachUnifiedField(_unifiedPotentialField);
            _triboEngine.AttachFluxBus(_causalFluxBus);

            _triboEngine.RegisterHarvester(
                anchor,
                TriboelectricDustHarvesterEngine.DefaultGapDistanceM,
                TriboelectricDustHarvesterEngine.DefaultCapacitanceUf,
                TriboelectricDustHarvesterEngine.DefaultTriboSeriesAffinity,
                autoShakeCleanEnabled: true);

            _triboEngine.Step(
                0UL,
                _voxelWorld,
                _orographicWeatherEngine,
                _unifiedPotentialField,
                _causalFluxBus);

            _triboSnapshotBuffer = _triboEngine.SnapshotBuffer;
            _triboInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureTriboVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureTriboVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="TriboelectricDustHarvesterEngine"/> against
    /// <see cref="VoxelWorld"/>, optional <c>AtmosphericWeatherEngine</c>, <c>UnifiedPotentialField</c>,
    /// and <c>CausalFluxBus</c>, and publishes an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepTriboelectricDustHarvesters(ulong microTick)
    {
        lock (_triboLock)
        {
            if (!_triboInitialized || _triboEngine == null || _triboSnapshotBuffer == null)
            {
                InitTriboelectricDustHarvesters();
            }

            TriboelectricDustHarvesterEngine engine = _triboEngine!;
            engine.AttachUnifiedField(_unifiedPotentialField);
            engine.AttachFluxBus(_causalFluxBus);
            DrainTriboCommandsLocked(engine);
            engine.Step(
                microTick,
                _voxelWorld,
                _orographicWeatherEngine,
                _unifiedPotentialField,
                _causalFluxBus);
            _triboSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel
    /// insulator pedestals, CW-wound triboelectric charge towers, corona discharge tori,
    /// and per-unit <see cref="Label3D"/> HV/Paschen/dust telemetry.
    /// </summary>
    public void RenderTriboelectricDustHarvesters()
    {
        TriboelectricHarvesterSnapshotBuffer? snap = _triboSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureTriboVisuals();
        if (_triboRoot == null)
        {
            return;
        }

        bool anyActive = snap.NodeCount > 0 && !_isPaused;
        _triboRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastTriboLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastTriboLabelRefreshTick = labelBucket;
        }

        float timeSec = snap.Summary.MicroTickIndex * TriboelectricDustHarvesterEngine.FixedDeltaTime;
        int count = Math.Min(snap.NodeCount, TriboelectricDustHarvesterEngine.MaxNodes);

        for (int i = 0; i < count; i++)
        {
            ref readonly TriboelectricHarvesterNode node = ref snap.Nodes[i];
            Node3D? unitRoot = _triboUnitRoots[i];
            MeshInstance3D? pedestal = _triboPedestalMeshes[i];
            MeshInstance3D? tower = _triboTowerMeshes[i];
            MeshInstance3D? torus = _triboTorusMeshes[i];
            Label3D? label = _triboUnitLabels[i];

            if (unitRoot == null || pedestal == null || tower == null || torus == null || label == null)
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

            pedestal.MaterialOverride = node.IsGrounded ? _triboMatPedestalGrounded : _triboMatPedestalDry;
            tower.MaterialOverride = ResolveTriboTowerMaterial(node.Status);
            torus.MaterialOverride = ResolveCoronaTorusMaterial(node.Status);

            // Rotate wind-vaned charge tower proportional to particulate wind speed, with mechanical shake-clean jitter
            float shakeJitter = node.ShakeCleanTicksRemaining > 0
                ? 0.08f * MathF.Sin(snap.Summary.MicroTickIndex * 1.9f)
                : 0.0f;
            float vaneSpin = (timeSec * Math.Clamp(node.WindSpeedMps * 0.22f, 0.0f, 4.5f)) + (i * 0.65f);
            tower.Rotation = new GVector3(shakeJitter, vaneSpin, -shakeJitter * 0.7f);

            // Corona discharge torus swells and pulses during charging & Paschen arc breakdown
            float charge01 = node.CapacitorCharge01;
            float arcPulseScale = node.IsArcing
                ? 1.18f + (0.12f * MathF.Sin(snap.Summary.MicroTickIndex * 1.6f))
                : 1.0f + (0.10f * charge01);
            torus.Scale = new GVector3(arcPulseScale, arcPulseScale, arcPulseScale);
            torus.Rotation = new GVector3(0.0f, -vaneSpin * 0.5f, 0.0f);

            bool statusChanged = _lastRenderedTriboStatus[i] != node.Status;
            _lastRenderedTriboStatus[i] = node.Status;

            if (refreshLabels || statusChanged || node.IsArcing)
            {
                UpdateTriboTelemetryLabel(label, in node);
            }
        }

        for (int i = count; i < TriboelectricDustHarvesterEngine.MaxNodes; i++)
        {
            if (_triboUnitRoots[i] != null)
            {
                _triboUnitRoots[i]!.Visible = false;
            }
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetTriboelectricDustHarvestersDebugLine()
    {
        TriboelectricHarvesterSnapshotBuffer? snap = LatestTriboelectricDustHarvesterSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Tribo Harvesters: Offline";
        }

        CoreTriboSnapshotFrame s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Tribo Harvesters: Units={0} (Chg={1}, Arc={2}, Gnd={3}, Clog={4}) | Wind={5:F1} m/s | I={6:F1} uA | PeakV={7:F2}/{8:F2} kV | Cake={9:P0} | Arcs={10} | E={11:F1} J [/tribo]",
            s.ActiveNodeCount,
            s.ChargingNodeCount,
            s.ArcingNodeCount,
            s.GroundedNodeCount,
            s.CloggedNodeCount,
            s.MeanWindSpeedMps,
            s.MeanTriboCurrentMicroAmps,
            s.PeakCapacitorVoltageV * 0.001f,
            s.MeanPaschenBreakdownV * 0.001f,
            s.MeanDustCake01,
            s.TotalArcDischarges,
            s.TotalDischargedEnergyJoules);
    }

    /// <summary>
    /// Handles <c>/tribo [status|place|wind|discharge|clean|inspect]</c> Command Chat directives
    /// for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleTriboelectricDustHarvestersCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/tribo" && verb != "tribo")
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

                _pendingTriboRequests.Enqueue(new TriboCommandRequest(
                    TriboCommandKind.Place,
                    NodeId: 0u,
                    VectorValue: targetPos,
                    HasExplicitVector: hasCoords));

                _commandChat?.AddLogMessage("[color=#81d4fa]⚡ Triboelectric Dust Harvester:[/color] Ceramic insulator pedestal & corona tower placement queued.");
                TriggerAlertBanner("⚡ Triboelectric Harvester Queued", 2.0f, new GColor(0.42f, 0.86f, 1.0f));
                return true;
            }

            case "wind":
            {
                SVector3 windVel = new(14.0f, 0.0f, 3.5f);
                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float vx) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float vy) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float vz) &&
                    float.IsFinite(vx) && float.IsFinite(vy) && float.IsFinite(vz))
                {
                    windVel = new SVector3(vx, vy, vz);
                }
                else if (parts.Length >= 3 &&
                         float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float speed) &&
                         float.IsFinite(speed))
                {
                    windVel = new SVector3(Math.Clamp(speed, 0.0f, 80.0f), 0.0f, 0.0f);
                }

                _pendingTriboRequests.Enqueue(new TriboCommandRequest(
                    TriboCommandKind.SetWind,
                    NodeId: 0u,
                    VectorValue: windVel,
                    HasExplicitVector: true));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4fc3f7]🌬 Triboelectric Wind Gust:[/color] Queued wind vector ({0:F1}, {1:F1}, {2:F1}) m/s (|v|={3:F1} m/s).",
                    windVel.X, windVel.Y, windVel.Z, windVel.Length()));
                TriggerAlertBanner($"🌬 Tribo Gust ({windVel.Length():F1} m/s)", 1.8f, new GColor(0.35f, 0.85f, 1.0f));
                return true;
            }

            case "discharge":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingTriboRequests.Enqueue(new TriboCommandRequest(
                    TriboCommandKind.Discharge,
                    NodeId: nodeId,
                    VectorValue: default,
                    HasExplicitVector: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#b388ff]⚡ Tribo Harvester #{nodeId}:[/color] Manual Paschen HV corona arc discharge queued."
                    : "[color=#b388ff]⚡ Tribo Harvesters:[/color] Array-wide HV corona arc discharge queued.");
                TriggerAlertBanner("⚡ HV Arc Discharge Queued", 1.8f, new GColor(0.68f, 0.56f, 1.0f));
                return true;
            }

            case "clean":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingTriboRequests.Enqueue(new TriboCommandRequest(
                    TriboCommandKind.Clean,
                    NodeId: nodeId,
                    VectorValue: default,
                    HasExplicitVector: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#ffd54f]🧹 Tribo Harvester #{nodeId}:[/color] Mechanical vane shake-clean queued."
                    : "[color=#ffd54f]🧹 Tribo Harvesters:[/color] Full-array mechanical dust-cake shake-clean queued.");
                return true;
            }

            case "inspect":
            {
                TriboelectricHarvesterSnapshotBuffer? snap = LatestTriboelectricDustHarvesterSnapshot;
                if (snap == null || !snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚡ Tribo Harvesters:[/color] No active units to inspect.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                TriboelectricHarvesterNode inspected = default;
                bool found;
                if (hasId)
                {
                    found = TryFindSnapshotTriboNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestSnapshotTriboNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]⚡ Tribo Harvester #{requestedId}:[/color] Unit not found.");
                    return true;
                }

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#81d4fa]🔍 Tribo Harvester #{0} [{1}][/color] @ ({2:F1},{3:F1},{4:F1})\n" +
                    "  Tribo-Series: Wind={5:F2} m/s | Dust={6:F1} mg/m³ | m_dot={7:F5} kg/s | Affinity={8:F2} | I_tribo={9:F2} uA\n" +
                    "  HV Capacitor: V={10:F2} kV / Vb={11:F2} kV ({12:P0}) | d={13:F1} mm | C={14:F2} uF | E_stored={15:F2} J\n" +
                    "  Paschen/Env: P={16:F0} Pa | T={17:F1}°C | RH/Moist={18:P0} | I_leak={19:F2} uA | Arcs={20} | E_out={21:F2} J\n" +
                    "  Collector Cake: Load={22:F3}/{23:F3} kg ({24:P0}) | ShakeCleans={25}",
                    inspected.NodeId, inspected.Status,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.WindSpeedMps, inspected.AmbientDustMgM3, inspected.DustMassFluxKgPerSec,
                    inspected.TriboSeriesAffinity, inspected.TriboCurrentMicroAmps,
                    inspected.CapacitorBankVoltageV * 0.001f, inspected.PaschenBreakdownVoltageV * 0.001f,
                    inspected.CapacitorCharge01, inspected.GapDistanceM * 1000.0f,
                    inspected.CapacitanceMicroFarads, inspected.StoredEnergyJoules,
                    inspected.LocalPressurePa, SimulationConstants.KelvinToCelsius(inspected.AmbientTempK),
                    inspected.AmbientMoisture01, inspected.LeakageCurrentMicroAmps,
                    inspected.ArcDischargeCount, inspected.TotalDischargedEnergyJoules,
                    inspected.DustCakeLoadKg, inspected.DustCakeCapacityKg, inspected.DustCake01,
                    inspected.ShakeCleanCount));
                return true;
            }

            case "status":
            default:
            {
                TriboelectricHarvesterSnapshotBuffer? snap = LatestTriboelectricDustHarvesterSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚡ Tribo Harvesters:[/color] Not yet initialized.");
                    return true;
                }

                CoreTriboSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#81d4fa]⚡ Triboelectric Dust Harvesters ({0} active: Chg={1}, Arc={2}, Gnd={3}, Clog={4}):[/color] " +
                    "Wind={5:F1} m/s | I={6:F1} uA | PeakV={7:F2}/{8:F2} kV | Cake={9:P0} | Arcs={10} | E_out={11:F1} J",
                    s.ActiveNodeCount, s.ChargingNodeCount, s.ArcingNodeCount, s.GroundedNodeCount, s.CloggedNodeCount,
                    s.MeanWindSpeedMps, s.MeanTriboCurrentMicroAmps,
                    s.PeakCapacitorVoltageV * 0.001f, s.MeanPaschenBreakdownV * 0.001f,
                    s.MeanDustCake01, s.TotalArcDischarges, s.TotalDischargedEnergyJoules));

                int limit = Math.Min(snap.NodeCount, 6);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly TriboelectricHarvesterNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • Tribo #{0} [{1}] @ ({2:F1},{3:F1},{4:F1}): V={5:F2}/{6:F2} kV | I={7:F1} uA | Cake={8:P0} | Arcs={9}",
                        n.NodeId, n.Status, n.Position.X, n.Position.Y, n.Position.Z,
                        n.CapacitorBankVoltageV * 0.001f, n.PaschenBreakdownVoltageV * 0.001f,
                        n.TriboCurrentMicroAmps, n.DustCake01, n.ArcDischargeCount));
                }
                return true;
            }
        }
    }

    private SVector3 ResolveProceduralTriboAnchor(float targetX, float targetZ)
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

    private void DrainTriboCommandsLocked(TriboelectricDustHarvesterEngine engine)
    {
        while (_pendingTriboRequests.TryDequeue(out TriboCommandRequest req))
        {
            switch (req.Kind)
            {
                case TriboCommandKind.Place:
                {
                    SVector3 placePos;
                    if (req.HasExplicitVector)
                    {
                        placePos = req.VectorValue;
                    }
                    else
                    {
                        SVector3 heroPos;
                        lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                        placePos = ResolveProceduralTriboAnchor(heroPos.X + 3.0f, heroPos.Z + 2.5f);
                    }

                    engine.RegisterHarvester(placePos);
                    break;
                }

                case TriboCommandKind.SetWind:
                {
                    engine.SetGlobalWindVelocity(req.VectorValue);
                    engine.InjectWindGust(req.VectorValue * 0.45f, dustBoostMgM3: 48.0f);
                    break;
                }

                case TriboCommandKind.Discharge:
                    if (req.NodeId > 0u)
                    {
                        engine.TriggerArcDischarge(req.NodeId);
                    }
                    else
                    {
                        engine.TriggerArcDischargeAll();
                    }
                    break;

                case TriboCommandKind.Clean:
                    if (req.NodeId > 0u)
                    {
                        engine.ShakeCleanNode(req.NodeId);
                    }
                    else
                    {
                        engine.ShakeCleanAll();
                    }
                    break;
            }
        }
    }

    private StandardMaterial3D ResolveTriboTowerMaterial(TriboelectricHarvesterStatus status) =>
        status switch
        {
            TriboelectricHarvesterStatus.ArcDischarge => _triboMatTowerArcing!,
            TriboelectricHarvesterStatus.Charging => _triboMatTowerCharging!,
            TriboelectricHarvesterStatus.Grounded => _triboMatTowerGrounded!,
            TriboelectricHarvesterStatus.DustClogged => _triboMatTowerClogged!,
            _ => _triboMatTowerIdle!
        };

    private StandardMaterial3D ResolveCoronaTorusMaterial(TriboelectricHarvesterStatus status) =>
        status switch
        {
            TriboelectricHarvesterStatus.ArcDischarge => _triboMatTorusArcing!,
            TriboelectricHarvesterStatus.Charging => _triboMatTorusCharging!,
            TriboelectricHarvesterStatus.Grounded => _triboMatTorusGrounded!,
            _ => _triboMatTorusIdle!
        };

    private static void UpdateTriboTelemetryLabel(Label3D label, in TriboelectricHarvesterNode node)
    {
        if (node.IsGrounded)
        {
            label.Modulate = new GColor(0.45f, 0.72f, 0.96f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "TRIBO #{0} [GROUNDED - WET]\nMoist={1:P0} | V=0.00kV | Vb={2:F1}kV",
                node.NodeId, node.AmbientMoisture01, node.PaschenBreakdownVoltageV * 0.001f);
            return;
        }

        if (node.IsDustClogged)
        {
            label.Modulate = new GColor(0.98f, 0.62f, 0.24f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "TRIBO #{0} [DUST CLOGGED {1:P0}]\nI={2:F1}uA | V={3:F1}/{4:F1}kV | /tribo clean {0}",
                node.NodeId, node.DustCake01, node.TriboCurrentMicroAmps,
                node.CapacitorBankVoltageV * 0.001f, node.PaschenBreakdownVoltageV * 0.001f);
            return;
        }

        label.Modulate = node.Status switch
        {
            TriboelectricHarvesterStatus.ArcDischarge => new GColor(0.76f, 0.62f, 1.0f),
            TriboelectricHarvesterStatus.Charging => new GColor(0.42f, 0.94f, 1.0f),
            _ => new GColor(0.76f, 0.84f, 0.90f)
        };

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "TRIBO #{0} [{1}] {2:F1}m/s\nV={3:F2}/{4:F2} kV ({5:P0}) | I={6:F1} uA\nCake={7:P0} | Arcs={8} | E={9:F1} J",
            node.NodeId,
            node.Status,
            node.WindSpeedMps,
            node.CapacitorBankVoltageV * 0.001f,
            node.PaschenBreakdownVoltageV * 0.001f,
            node.CapacitorCharge01,
            node.TriboCurrentMicroAmps,
            node.DustCake01,
            node.ArcDischargeCount,
            node.TotalDischargedEnergyJoules);
    }

    private static bool TryFindSnapshotTriboNode(
        TriboelectricHarvesterSnapshotBuffer snap,
        uint nodeId,
        out TriboelectricHarvesterNode node)
    {
        int count = Math.Min(snap.NodeCount, TriboelectricDustHarvesterEngine.MaxNodes);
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

    private static bool TryFindNearestSnapshotTriboNode(
        TriboelectricHarvesterSnapshotBuffer snap,
        SVector3 pos,
        out TriboelectricHarvesterNode node)
    {
        int count = Math.Min(snap.NodeCount, TriboelectricDustHarvesterEngine.MaxNodes);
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

    private void EnsureTriboVisuals()
    {
        if (_triboRoot != null && IsInstanceValid(_triboRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _triboRoot = new Node3D { Name = "TriboelectricDustHarvestersRoot", Visible = false };
        AddChild(_triboRoot);

        _triboPedestalMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildTriboPedestalMicroVoxels());
        _triboChargeTowerMesh ??= BuildTriboChargeTowerArrayMesh();
        _triboCoronaTorusMesh ??= BuildCoronaDischargeTorusArrayMesh();

        _triboMatPedestalDry ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.25f,
            Roughness = 0.42f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatPedestalGrounded ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.20f, 0.48f, 0.85f),
            EmissionEnergyMultiplier = 0.28f,
            Metallic = 0.15f,
            Roughness = 0.22f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatTowerIdle ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.32f,
            Roughness = 0.38f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatTowerCharging ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.22f, 0.84f, 1.0f),
            EmissionEnergyMultiplier = 0.42f,
            Metallic = 0.36f,
            Roughness = 0.26f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatTowerArcing ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.68f, 0.54f, 1.0f),
            EmissionEnergyMultiplier = 1.65f,
            Metallic = 0.45f,
            Roughness = 0.18f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatTowerGrounded ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.20f,
            Roughness = 0.55f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatTowerClogged ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.82f, 0.52f, 0.18f),
            EmissionEnergyMultiplier = 0.30f,
            Metallic = 0.12f,
            Roughness = 0.84f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatTorusIdle ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.78f,
            Roughness = 0.24f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatTorusCharging ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.28f, 0.88f, 1.0f),
            EmissionEnergyMultiplier = 0.85f,
            Metallic = 0.82f,
            Roughness = 0.16f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatTorusArcing ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.82f, 0.72f, 1.0f),
            EmissionEnergyMultiplier = 2.60f,
            Metallic = 0.88f,
            Roughness = 0.12f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _triboMatTorusGrounded ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.20f, 0.45f, 0.72f),
            EmissionEnergyMultiplier = 0.20f,
            Metallic = 0.65f,
            Roughness = 0.36f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < TriboelectricDustHarvesterEngine.MaxNodes; i++)
        {
            var unitRoot = new Node3D { Name = $"TriboHarvesterUnit_{i}", Visible = false };
            var pedestal = new MeshInstance3D
            {
                Name = $"TriboInsulatorPedestal_{i}",
                Mesh = _triboPedestalMesh,
                MaterialOverride = _triboMatPedestalDry
            };
            var tower = new MeshInstance3D
            {
                Name = $"TriboChargeTower_{i}",
                Mesh = _triboChargeTowerMesh,
                MaterialOverride = _triboMatTowerIdle,
                Position = new GVector3(0.0f, 0.62f, 0.0f)
            };
            var torus = new MeshInstance3D
            {
                Name = $"TriboCoronaTorus_{i}",
                Mesh = _triboCoronaTorusMesh,
                MaterialOverride = _triboMatTorusIdle,
                Position = new GVector3(0.0f, 1.72f, 0.0f)
            };
            var label = new Label3D
            {
                Name = $"TriboTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 2.38f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            unitRoot.AddChild(pedestal);
            unitRoot.AddChild(tower);
            unitRoot.AddChild(torus);
            unitRoot.AddChild(label);
            _triboRoot.AddChild(unitRoot);

            _triboUnitRoots[i] = unitRoot;
            _triboPedestalMeshes[i] = pedestal;
            _triboTowerMeshes[i] = tower;
            _triboTorusMeshes[i] = torus;
            _triboUnitLabels[i] = label;
        }
    }

    private static ToolMicroVoxel[] BuildTriboPedestalMicroVoxels() => new[]
    {
        // Basalt & obsidian grounding anchor plinth
        new ToolMicroVoxel(new SVector3(0.0f, 0.08f, 0.0f), new SVector3(1.06f, 0.16f, 1.06f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockObsidian),
        new ToolMicroVoxel(new SVector3(0.0f, 0.20f, 0.0f), new SVector3(0.80f, 0.10f, 0.80f), 0xFF3E4A56u, MaterialId.RockBasalt),
        // Ribbed high-voltage ceramic/quartzite standoff insulator sheds
        new ToolMicroVoxel(new SVector3(0.0f, 0.31f, 0.0f), new SVector3(0.56f, 0.10f, 0.56f), 0xFFEAF2FAu, MaterialId.RockQuartzite),
        new ToolMicroVoxel(new SVector3(0.0f, 0.41f, 0.0f), new SVector3(0.36f, 0.10f, 0.36f), 0xFFD4E2EEu, MaterialId.RockQuartzite),
        new ToolMicroVoxel(new SVector3(0.0f, 0.51f, 0.0f), new SVector3(0.54f, 0.10f, 0.54f), 0xFFEAF2FAu, MaterialId.RockQuartzite),
        new ToolMicroVoxel(new SVector3(0.0f, 0.59f, 0.0f), new SVector3(0.32f, 0.08f, 0.32f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        // Twin copper earthing & spark-gap ground stanchions
        new ToolMicroVoxel(new SVector3(-0.42f, 0.34f, 0.0f), new SVector3(0.10f, 0.36f, 0.12f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.42f, 0.34f, 0.0f), new SVector3(0.10f, 0.36f, 0.12f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper)
    };

    /// <summary>
    /// Builds the tapered octagonal PTFE/amber dielectric triboelectric charge tower,
    /// 4 wind-catching collector vanes, and brass HV dome collector as a strict Godot 4
    /// CW-wound <see cref="ArrayMesh"/> compatible with <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// </summary>
    private static ArrayMesh BuildTriboChargeTowerArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor ptfeBody = new(0.86f, 0.74f, 0.38f);
        GColor ptfeTop = new(0.94f, 0.84f, 0.52f);
        GColor ptfeBase = new(0.52f, 0.42f, 0.22f);

        GColor vaneTip = new(0.46f, 0.86f, 0.96f);
        GColor vaneSide = new(0.26f, 0.58f, 0.72f);
        GColor vaneBase = new(0.16f, 0.36f, 0.46f);

        GColor domeTop = new(0.96f, 0.78f, 0.36f);
        GColor domeSide = new(0.80f, 0.58f, 0.24f);
        GColor domeBot = new(0.48f, 0.34f, 0.14f);

        // Central dielectric tribo-column & HV brass electrode cap
        AddTriboCwOctagonalFrustum(st, 0.00f, 0.92f, 0.14f, 0.09f, ptfeBody, ptfeTop, ptfeBase, capTop: true, capBottom: true);
        AddTriboCwOctagonalFrustum(st, 0.92f, 1.14f, 0.15f, 0.08f, domeSide, domeTop, domeBot, capTop: true, capBottom: true);

        // 4 canted triboelectric particulate collector vanes spiraling around the dielectric mast
        const int VaneCount = 4;
        for (int v = 0; v < VaneCount; v++)
        {
            float angle = (v / (float)VaneCount) * MathF.Tau;
            GVector3 radial = new(MathF.Cos(angle), 0.0f, MathF.Sin(angle));
            GVector3 tangent = new(-radial.Z, 0.0f, radial.X);

            GVector3 innerBot = (radial * 0.11f) + new GVector3(0.0f, 0.14f, 0.0f);
            GVector3 outerBot = (radial * 0.42f) + (tangent * 0.09f) + new GVector3(0.0f, 0.20f, 0.0f);
            GVector3 innerTop = (radial * 0.09f) + new GVector3(0.0f, 0.84f, 0.0f);
            GVector3 outerTop = (radial * 0.38f) + (tangent * 0.09f) + new GVector3(0.0f, 0.88f, 0.0f);

            GVector3 thickness = tangent * 0.022f;

            // Front face (+tangent), Back face (-tangent), Outer edge (+radial), Top & Bottom caps
            AddTriboCwQuad(st, innerTop + thickness, outerTop + thickness, outerBot + thickness, innerBot + thickness, tangent, vaneSide);
            AddTriboCwQuad(st, outerTop - thickness, innerTop - thickness, innerBot - thickness, outerBot - thickness, -tangent, vaneSide);
            AddTriboCwQuad(st, outerTop + thickness, outerTop - thickness, outerBot - thickness, outerBot + thickness, radial, vaneTip);
            AddTriboCwQuad(st, innerTop - thickness, innerTop + thickness, outerTop + thickness, outerTop - thickness, GVector3.Up, vaneTip);
            AddTriboCwQuad(st, innerBot + thickness, innerBot - thickness, outerBot - thickness, outerBot + thickness, GVector3.Down, vaneBase);
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds a closed 3D corona guard &amp; spark-gap discharge torus as a strict Godot 4
    /// CW-wound <see cref="ArrayMesh"/> compatible with <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// </summary>
    private static ArrayMesh BuildCoronaDischargeTorusArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int MajorSegs = 16;
        const int MinorSegs = 8;
        const float MajorRadius = 0.32f;
        const float MinorRadius = 0.048f;

        GColor outerCol = new(0.84f, 0.90f, 0.98f);
        GColor innerCol = new(0.48f, 0.66f, 0.88f);

        for (int i = 0; i < MajorSegs; i++)
        {
            float u0 = (i / (float)MajorSegs) * MathF.Tau;
            float u1 = ((i + 1) / (float)MajorSegs) * MathF.Tau;

            GVector3 dir0 = new(MathF.Cos(u0), 0.0f, MathF.Sin(u0));
            GVector3 dir1 = new(MathF.Cos(u1), 0.0f, MathF.Sin(u1));

            for (int j = 0; j < MinorSegs; j++)
            {
                float v0 = (j / (float)MinorSegs) * MathF.Tau;
                float v1 = ((j + 1) / (float)MinorSegs) * MathF.Tau;

                GVector3 n00 = (dir0 * MathF.Cos(v0)) + (GVector3.Up * MathF.Sin(v0));
                GVector3 n10 = (dir1 * MathF.Cos(v0)) + (GVector3.Up * MathF.Sin(v0));
                GVector3 n11 = (dir1 * MathF.Cos(v1)) + (GVector3.Up * MathF.Sin(v1));
                GVector3 n01 = (dir0 * MathF.Cos(v1)) + (GVector3.Up * MathF.Sin(v1));

                GVector3 p00 = (dir0 * MajorRadius) + (n00 * MinorRadius);
                GVector3 p10 = (dir1 * MajorRadius) + (n10 * MinorRadius);
                GVector3 p11 = (dir1 * MajorRadius) + (n11 * MinorRadius);
                GVector3 p01 = (dir0 * MajorRadius) + (n01 * MinorRadius);

                GVector3 outwardNormal = (n00 + n10 + n11 + n01).Normalized();
                float shade = 0.5f + (0.5f * MathF.Sin((v0 + v1) * 0.5f));
                GColor col = innerCol.Lerp(outerCol, shade);

                AddTriboCwQuad(st, p00, p10, p11, p01, outwardNormal, col);
            }
        }

        return st.Commit();
    }

    private static void AddTriboCwOctagonalFrustum(
        SurfaceTool st,
        float yBottom,
        float yTop,
        float rBottom,
        float rTop,
        GColor sideColor,
        GColor topColor,
        GColor bottomColor,
        bool capTop,
        bool capBottom)
    {
        const int Sides = 8;
        GVector3 topCenter = new(0.0f, yTop, 0.0f);
        GVector3 bottomCenter = new(0.0f, yBottom, 0.0f);

        for (int s = 0; s < Sides; s++)
        {
            float a0 = (s / (float)Sides) * MathF.Tau;
            float a1 = ((s + 1) / (float)Sides) * MathF.Tau;
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);

            GVector3 b0 = new(c0 * rBottom, yBottom, s0 * rBottom);
            GVector3 b1 = new(c1 * rBottom, yBottom, s1 * rBottom);
            GVector3 t0 = new(c0 * rTop, yTop, s0 * rTop);
            GVector3 t1 = new(c1 * rTop, yTop, s1 * rTop);

            float midA = (a0 + a1) * 0.5f;
            GVector3 outwardNormal = new GVector3(MathF.Cos(midA), 0.25f, MathF.Sin(midA)).Normalized();
            AddTriboCwQuad(st, t0, t1, b1, b0, outwardNormal, sideColor);

            if (capTop)
            {
                AddTriboCwTriangle(st, topCenter, t0, t1, GVector3.Up, topColor);
            }

            if (capBottom)
            {
                AddTriboCwTriangle(st, bottomCenter, b1, b0, GVector3.Down, bottomColor);
            }
        }
    }

    private static void AddTriboCwQuad(
        SurfaceTool st,
        GVector3 a,
        GVector3 b,
        GVector3 c,
        GVector3 d,
        GVector3 outwardNormal,
        GColor color)
    {
        // Strict Godot 4 CW front-face check: cross(b - a, c - a) points opposite outwardNormal
        GVector3 cross = (b - a).Cross(c - a);
        st.SetNormal(outwardNormal);
        st.SetColor(color);
        if (cross.Dot(outwardNormal) <= 0.0f)
        {
            st.AddVertex(a);
            st.AddVertex(b);
            st.AddVertex(c);

            st.SetNormal(outwardNormal);
            st.SetColor(color);
            st.AddVertex(a);
            st.AddVertex(c);
            st.AddVertex(d);
        }
        else
        {
            st.AddVertex(a);
            st.AddVertex(c);
            st.AddVertex(b);

            st.SetNormal(outwardNormal);
            st.SetColor(color);
            st.AddVertex(a);
            st.AddVertex(d);
            st.AddVertex(c);
        }
    }

    private static void AddTriboCwTriangle(
        SurfaceTool st,
        GVector3 a,
        GVector3 b,
        GVector3 c,
        GVector3 outwardNormal,
        GColor color)
    {
        GVector3 cross = (b - a).Cross(c - a);
        st.SetNormal(outwardNormal);
        st.SetColor(color);
        if (cross.Dot(outwardNormal) <= 0.0f)
        {
            st.AddVertex(a);
            st.AddVertex(b);
            st.AddVertex(c);
        }
        else
        {
            st.AddVertex(a);
            st.AddVertex(c);
            st.AddVertex(b);
        }
    }
}
