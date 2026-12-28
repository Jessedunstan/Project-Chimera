using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CoreMaglevSnapshotFrame = Chimera.Core.Physics.SuperconductingLevitationSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="SuperconductingFluxLevitationEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel cryo-stator cradles via <see cref="VoxelToolMeshBuilder"/> alongside CW-wound
/// procedural <see cref="ArrayMesh"/> YBCO flux-pinning rings and levitating rotor pucks
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-pad <see cref="Label3D"/> Meissner/gap/load/quench telemetry, exposes the F3
/// debug overlay helper, and handles <c>/maglev [status|place|load|quench|reset|inspect]</c>.
/// </summary>
public partial class MainWorld
{
    private enum MaglevCommandKind : byte
    {
        Place = 0,
        SetLoadMassKg = 1,
        TriggerQuench = 2,
        ResetRecover = 3
    }

    private readonly record struct MaglevCommandRequest(
        MaglevCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        bool HasExplicitPosition,
        bool ApplyToAll);

    private readonly object _maglevLock = new();
    private SuperconductingFluxLevitationEngine? _maglevEngine;
    private DoubleBufferedSnapshot<SuperconductingLevitationSnapshotBuffer>? _maglevSnapshotBuffer;
    private readonly ConcurrentQueue<MaglevCommandRequest> _pendingMaglevRequests = new();
    private bool _maglevInitialized;

    private Node3D? _maglevRoot;
    private ArrayMesh? _maglevCryoStatorMesh;
    private ArrayMesh? _maglevYbcoRingMesh;
    private ArrayMesh? _maglevRotorPuckMesh;

    private StandardMaterial3D? _maglevMatMeissnerLocked;
    private StandardMaterial3D? _maglevMatPinnedBearing;
    private StandardMaterial3D? _maglevMatCriticalDrift;
    private StandardMaterial3D? _maglevMatQuenched;
    private StandardMaterial3D? _maglevMatOffline;
    private StandardMaterial3D? _maglevMatRotorPuck;
    private StandardMaterial3D? _maglevMatRotorQuenched;

    private readonly Node3D?[] _maglevPadRoots = new Node3D?[SuperconductingFluxLevitationEngine.MaxNodes];
    private readonly MeshInstance3D?[] _maglevStatorMeshes = new MeshInstance3D?[SuperconductingFluxLevitationEngine.MaxNodes];
    private readonly MeshInstance3D?[] _maglevYbcoRingMeshes = new MeshInstance3D?[SuperconductingFluxLevitationEngine.MaxNodes];
    private readonly MeshInstance3D?[] _maglevRotorPuckMeshes = new MeshInstance3D?[SuperconductingFluxLevitationEngine.MaxNodes];
    private readonly Label3D?[] _maglevPadLabels = new Label3D?[SuperconductingFluxLevitationEngine.MaxNodes];
    private readonly float[] _maglevRotorAngles = new float[SuperconductingFluxLevitationEngine.MaxNodes];
    private readonly SuperconductingLevitationStatus[] _lastRenderedMaglevStatus =
        new SuperconductingLevitationStatus[SuperconductingFluxLevitationEngine.MaxNodes];
    private ulong _lastMaglevLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for superconducting flux levitation.</summary>
    public DoubleBufferedSnapshot<SuperconductingLevitationSnapshotBuffer>? SuperconductingFluxLevitationSnapshotBuffer =>
        _maglevSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of superconducting flux-pinning levitation pads.</summary>
    public SuperconductingLevitationSnapshotBuffer? LatestSuperconductingFluxLevitationSnapshot =>
        _maglevSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes baseline superconducting flux-pinning
    /// levitation pads on procedural terrain and publishes the initial double-buffered snapshot.
    /// </summary>
    public void InitSuperconductingFluxLevitation()
    {
        SVector3 anchorA = ResolveProceduralMaglevAnchor(_shelterCenterPos.X - 14.0f, _shelterCenterPos.Z - 8.0f);
        SVector3 anchorB = ResolveProceduralMaglevAnchor(_shelterCenterPos.X - 10.0f, _shelterCenterPos.Z - 8.0f);

        lock (_maglevLock)
        {
            _maglevEngine ??= new SuperconductingFluxLevitationEngine();
            _maglevEngine.Reset();
            _maglevEngine.AttachFluxBus(_causalFluxBus);
            _maglevEngine.AttachUnifiedField(_unifiedPotentialField);

            _maglevEngine.RegisterPad(
                anchorA,
                loadMassKg: 12.0f,
                targetGapMeters: 0.48f,
                appliedFieldTesla: 3.6f,
                initialStatorTempK: 72.0f,
                rotorSpinRadPerSec: 1.8f);

            _maglevEngine.RegisterPad(
                anchorB,
                loadMassKg: 95.0f,
                targetGapMeters: 0.45f,
                appliedFieldTesla: 5.2f,
                initialStatorTempK: 75.0f,
                rotorSpinRadPerSec: 4.5f);

            _maglevEngine.Step(
                0UL,
                _voxelWorld,
                cryoPipeEngine: _cryoBrinePipeEngine,
                fluxBus: _causalFluxBus,
                unifiedField: _unifiedPotentialField);

            _maglevSnapshotBuffer = _maglevEngine.SnapshotBuffer;
            _maglevInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureMaglevVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureMaglevVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="SuperconductingFluxLevitationEngine"/> against
    /// <see cref="VoxelWorld"/>, <see cref="UnifiedPotentialField"/>, optional
    /// <see cref="CryogenicBrinePipeEngine"/>, and <see cref="CausalFluxBus"/>, and publishes
    /// an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepSuperconductingFluxLevitation(ulong microTick)
    {
        lock (_maglevLock)
        {
            if (!_maglevInitialized || _maglevEngine == null || _maglevSnapshotBuffer == null)
            {
                InitSuperconductingFluxLevitation();
            }

            SuperconductingFluxLevitationEngine engine = _maglevEngine!;
            engine.AttachFluxBus(_causalFluxBus);
            engine.AttachUnifiedField(_unifiedPotentialField);
            DrainMaglevCommandsLocked(engine);
            engine.Step(
                microTick,
                _voxelWorld,
                cryoPipeEngine: _cryoBrinePipeEngine,
                fluxBus: _causalFluxBus,
                unifiedField: _unifiedPotentialField);
            _maglevSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel
    /// cryo-stator cradles, CW-wound YBCO flux-pinning rings, levitating rotor pucks, and
    /// <see cref="Label3D"/> Meissner/gap/quench telemetry.
    /// </summary>
    public void RenderSuperconductingFluxLevitation()
    {
        SuperconductingLevitationSnapshotBuffer? snap = _maglevSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureMaglevVisuals();
        if (_maglevRoot == null)
        {
            return;
        }

        bool anyActive = snap.NodeCount > 0 && !_isPaused;
        _maglevRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 12UL;
        bool refreshLabels = _lastMaglevLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastMaglevLabelRefreshTick = labelBucket;
        }

        const float StatorCradleDeckY = 0.62f;
        int count = Math.Min(snap.NodeCount, SuperconductingFluxLevitationEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            ref readonly SuperconductingLevitationNode node = ref snap.Nodes[i];
            Node3D? padRoot = _maglevPadRoots[i];
            MeshInstance3D? statorMesh = _maglevStatorMeshes[i];
            MeshInstance3D? ybcoRingMesh = _maglevYbcoRingMeshes[i];
            MeshInstance3D? rotorPuckMesh = _maglevRotorPuckMeshes[i];
            Label3D? label = _maglevPadLabels[i];

            if (padRoot == null || statorMesh == null || ybcoRingMesh == null || rotorPuckMesh == null || label == null)
            {
                continue;
            }

            if (node.IsActive == 0)
            {
                padRoot.Visible = false;
                continue;
            }

            padRoot.Visible = true;
            padRoot.Position = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            StandardMaterial3D stateMat = ResolveMaterialForMaglevStatus(node.Status);
            ybcoRingMesh.MaterialOverride = stateMat;
            rotorPuckMesh.MaterialOverride = node.Status == SuperconductingLevitationStatus.Quenched
                ? _maglevMatRotorQuenched
                : _maglevMatRotorPuck;

            float gapY = MathF.Max(0.0f, node.LevitationGapMeters);
            _maglevRotorAngles[i] = (_maglevRotorAngles[i] + (node.RotorSpinRadPerSec * SuperconductingFluxLevitationEngine.FixedDeltaTime)) % MathF.Tau;
            float loadScale = Math.Clamp(0.88f + MathF.Sqrt(node.LoadMassKg) * 0.025f, 0.88f, 1.45f);

            rotorPuckMesh.Position = new GVector3(0.0f, StatorCradleDeckY + 0.14f + gapY, 0.0f);
            rotorPuckMesh.Rotation = new GVector3(0.0f, _maglevRotorAngles[i], 0.0f);
            rotorPuckMesh.Scale = new GVector3(loadScale, 1.0f, loadScale);

            bool statusChanged = _lastRenderedMaglevStatus[i] != node.Status;
            _lastRenderedMaglevStatus[i] = node.Status;
            if (refreshLabels || statusChanged)
            {
                UpdateMaglevTelemetryLabel(label, in node);
            }
        }

        for (int i = count; i < SuperconductingFluxLevitationEngine.MaxNodes; i++)
        {
            if (_maglevPadRoots[i] != null)
            {
                _maglevPadRoots[i]!.Visible = false;
            }
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetSuperconductingFluxLevitationDebugLine()
    {
        SuperconductingLevitationSnapshotBuffer? snap = LatestSuperconductingFluxLevitationSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Maglev Flux-Pinning: Offline";
        }

        CoreMaglevSnapshotFrame s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Maglev Flux-Pinning: Pads={0} (Meissner={1}, Pinned={2}, Drift={3}, Quench={4}) | MeanT={5:F1}K | Hc={6:F2}T | Gap={7:F2}m | Load={8:F0}kg | Lift={9:F0}N | Drag={10:F1}N | Qspike={11:F0}kJ [/maglev]",
            s.ActiveNodeCount,
            s.MeissnerLockedCount,
            s.PinnedBearingCount,
            s.CriticalDriftCount,
            s.QuenchedCount,
            s.MeanStatorTempK,
            s.MeanCriticalFieldHcT,
            s.MeanLevitationGapM,
            s.TotalLoadMassKg,
            s.TotalLevitationForceN,
            s.TotalMagneticDragN,
            s.TotalQuenchHeatSpikeKj);
    }

    /// <summary>
    /// Handles <c>/maglev [status|place|load|quench|reset|inspect]</c> Command Chat directives
    /// for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleSuperconductingFluxLevitationCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/maglev" && verb != "maglev")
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
                float loadMass = SuperconductingFluxLevitationEngine.DefaultLoadMassKg;

                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                    if (parts.Length >= 6 &&
                        float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float m) &&
                        float.IsFinite(m))
                    {
                        loadMass = m;
                    }
                }
                else if (parts.Length >= 3 &&
                         float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float m) &&
                         float.IsFinite(m))
                {
                    loadMass = m;
                }

                _pendingMaglevRequests.Enqueue(new MaglevCommandRequest(
                    MaglevCommandKind.Place,
                    NodeId: 0u,
                    Position: targetPos,
                    FloatValue: loadMass,
                    HasExplicitPosition: hasCoords,
                    ApplyToAll: false));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#64ffda]🧲 Maglev Flux-Pinning Pad:[/color] Placement queued (Load={0:F1} kg).",
                    loadMass));
                TriggerAlertBanner("🧲 Maglev Pad Queued", 2.0f, new GColor(0.32f, 0.96f, 0.88f));
                return true;
            }

            case "load":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float massKg) ||
                    !float.IsFinite(massKg))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /maglev load <massKg> [nodeId|all]");
                    return true;
                }

                float clampedMass = Math.Clamp(
                    massKg,
                    SuperconductingFluxLevitationEngine.MinLoadMassKg,
                    SuperconductingFluxLevitationEngine.MaxLoadMassKg);

                uint nodeId = 0u;
                bool applyAll = false;
                if (parts.Length >= 4)
                {
                    if (parts[3].Equals("all", StringComparison.OrdinalIgnoreCase))
                    {
                        applyAll = true;
                    }
                    else if (uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                    {
                        nodeId = parsedId;
                    }
                }

                _pendingMaglevRequests.Enqueue(new MaglevCommandRequest(
                    MaglevCommandKind.SetLoadMassKg,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: clampedMass,
                    HasExplicitPosition: false,
                    ApplyToAll: applyAll));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#64ffda]🧲 Maglev Load:[/color] Queued load mass {0:F1} kg ({1}).",
                    clampedMass,
                    applyAll ? "all pads" : (nodeId > 0u ? $"pad #{nodeId}" : "nearest pad")));
                return true;
            }

            case "quench":
            {
                uint nodeId = 0u;
                bool applyAll = true;
                if (parts.Length >= 3 && !parts[2].Equals("all", StringComparison.OrdinalIgnoreCase))
                {
                    if (uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                    {
                        nodeId = parsedId;
                        applyAll = false;
                    }
                }

                _pendingMaglevRequests.Enqueue(new MaglevCommandRequest(
                    MaglevCommandKind.TriggerQuench,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: 220.0f,
                    HasExplicitPosition: false,
                    ApplyToAll: applyAll));

                _commandChat?.AddLogMessage(applyAll
                    ? "[color=#ff5252]🔥 Maglev Meissner Quench:[/color] Thermal runaway spike queued across all pads."
                    : $"[color=#ff5252]🔥 Maglev Meissner Quench #{nodeId}:[/color] Thermal runaway spike queued.");
                TriggerAlertBanner("🔥 Superconductor Quench!", 2.4f, new GColor(1.0f, 0.28f, 0.22f));
                return true;
            }

            case "reset":
            {
                uint nodeId = 0u;
                bool applyAll = true;
                if (parts.Length >= 3 && !parts[2].Equals("all", StringComparison.OrdinalIgnoreCase))
                {
                    if (uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                    {
                        nodeId = parsedId;
                        applyAll = false;
                    }
                }

                _pendingMaglevRequests.Enqueue(new MaglevCommandRequest(
                    MaglevCommandKind.ResetRecover,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: 0.0f,
                    HasExplicitPosition: false,
                    ApplyToAll: applyAll));

                _commandChat?.AddLogMessage(applyAll
                    ? "[color=#80cbc4]❄ Maglev Cryo-Recharge:[/color] Sub-critical recovery queued for all pads."
                    : $"[color=#80cbc4]❄ Maglev Cryo-Recharge #{nodeId}:[/color] Sub-critical recovery queued.");
                return true;
            }

            case "inspect":
            {
                SuperconductingLevitationSnapshotBuffer? snap = LatestSuperconductingFluxLevitationSnapshot;
                if (snap == null || !snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🧲 Maglev Flux-Pinning:[/color] No active pads to inspect.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                SuperconductingLevitationNode inspected = default;
                bool found = false;
                if (hasId)
                {
                    found = TryFindSnapshotMaglevNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestSnapshotMaglevNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]🧲 Maglev #{requestedId}:[/color] Pad not found.");
                    return true;
                }

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#64ffda]🔍 Maglev #{0} [{1}][/color] @ ({2:F1},{3:F1},{4:F1})\n" +
                    "  Meissner Curve: T={5:F2}K ({6:F1}°C) / Tc={7:F2}K | Hc(T)={8:F2}T (Hc0={9:F1}T) vs B={10:F2}T\n" +
                    "  Flux-Pinning Gap: {11:F3}m (Target {12:F3}m, v={13:+0.00;-0.00;0.00} m/s, k={14:F0} N/m)\n" +
                    "  Bearing Load: {15:F1} kg | Lift={16:F1} N | MagDrag={17:F2} N | Spin={18:F2} rad/s\n" +
                    "  Thermal: Cooling={19:F2} kW | Ambient={20:F1}K | QuenchSpike={21:F1} kJ",
                    inspected.NodeId,
                    inspected.Status,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.StatorTempK, inspected.StatorTempC, inspected.CriticalTempTcK,
                    inspected.CriticalFieldHcT, inspected.CriticalFieldHc0Tesla, inspected.AppliedFieldTesla,
                    inspected.LevitationGapMeters, inspected.TargetGapMeters, inspected.VerticalVelocityMps, inspected.PinningStiffnessNPerM,
                    inspected.LoadMassKg, inspected.LevitationForceN, inspected.MagneticDragN, inspected.RotorSpinRadPerSec,
                    inspected.CoolingPowerKw, inspected.AmbientTempK, inspected.QuenchHeatSpikeKj));
                return true;
            }

            case "status":
            default:
            {
                SuperconductingLevitationSnapshotBuffer? snap = LatestSuperconductingFluxLevitationSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🧲 Maglev Flux-Pinning:[/color] Not yet initialized.");
                    return true;
                }

                CoreMaglevSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#64ffda]🧲 Maglev Flux-Pinning ({0} pads: {1} Meissner, {2} Pinned, {3} Drift, {4} Quench):[/color] " +
                    "MeanT={5:F1}K | Hc={6:F2}T | MeanGap={7:F2}m | Load={8:F0}kg | Lift={9:F0}N | Drag={10:F1}N | CryoLinks={11}",
                    s.ActiveNodeCount,
                    s.MeissnerLockedCount,
                    s.PinnedBearingCount,
                    s.CriticalDriftCount,
                    s.QuenchedCount,
                    s.MeanStatorTempK,
                    s.MeanCriticalFieldHcT,
                    s.MeanLevitationGapM,
                    s.TotalLoadMassKg,
                    s.TotalLevitationForceN,
                    s.TotalMagneticDragN,
                    s.CryoPipeNodesCoupled));

                int limit = Math.Min(snap.NodeCount, 8);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly SuperconductingLevitationNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • #{0} [{1}] @ ({2:F1},{3:F1},{4:F1}): T={5:F1}K/{6:F0}K | Hc={7:F2}T | Gap={8:F3}m | Load={9:F0}kg | Drag={10:F1}N | Q={11:F0}kJ",
                        n.NodeId,
                        n.Status,
                        n.Position.X, n.Position.Y, n.Position.Z,
                        n.StatorTempK, n.CriticalTempTcK,
                        n.CriticalFieldHcT,
                        n.LevitationGapMeters,
                        n.LoadMassKg,
                        n.MagneticDragN,
                        n.QuenchHeatSpikeKj));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralMaglevAnchor(float targetX, float targetZ)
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

    private void DrainMaglevCommandsLocked(SuperconductingFluxLevitationEngine engine)
    {
        while (_pendingMaglevRequests.TryDequeue(out MaglevCommandRequest req))
        {
            switch (req.Kind)
            {
                case MaglevCommandKind.Place:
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
                        placePos = ResolveProceduralMaglevAnchor(heroPos.X + 2.5f, heroPos.Z - 2.0f);
                    }

                    uint newId = engine.RegisterPad(
                        placePos,
                        loadMassKg: req.FloatValue,
                        targetGapMeters: SuperconductingFluxLevitationEngine.DefaultTargetGapMeters,
                        appliedFieldTesla: SuperconductingFluxLevitationEngine.DefaultAppliedFieldTesla,
                        initialStatorTempK: SuperconductingFluxLevitationEngine.DefaultStatorTempK,
                        rotorSpinRadPerSec: 3.2f);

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

                case MaglevCommandKind.SetLoadMassKg:
                {
                    if (req.ApplyToAll)
                    {
                        ReadOnlySpan<SuperconductingLevitationNode> nodes = engine.Nodes;
                        for (int i = 0; i < nodes.Length; i++)
                        {
                            engine.SetLoadMass(nodes[i].NodeId, req.FloatValue);
                        }
                    }
                    else
                    {
                        uint targetId = req.NodeId > 0u ? req.NodeId : ResolveNearestEngineMaglevId(engine);
                        if (targetId > 0u)
                        {
                            engine.SetLoadMass(targetId, req.FloatValue);
                        }
                    }
                    break;
                }

                case MaglevCommandKind.TriggerQuench:
                {
                    if (req.ApplyToAll)
                    {
                        engine.TriggerQuenchAll(req.FloatValue);
                    }
                    else if (req.NodeId > 0u)
                    {
                        engine.TriggerQuench(req.NodeId, req.FloatValue);
                    }
                    break;
                }

                case MaglevCommandKind.ResetRecover:
                {
                    if (req.ApplyToAll)
                    {
                        engine.RecoverAllQuenched();
                    }
                    else if (req.NodeId > 0u)
                    {
                        engine.RecoverNode(req.NodeId);
                    }
                    break;
                }
            }
        }
    }

    private uint ResolveNearestEngineMaglevId(SuperconductingFluxLevitationEngine engine)
    {
        SVector3 heroPos;
        lock (_heroInputLock) heroPos = _heroKinematicBody.Position;

        ReadOnlySpan<SuperconductingLevitationNode> nodes = engine.Nodes;
        float bestDistSq = float.MaxValue;
        uint bestId = 0u;

        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            float dSq = SVector3.DistanceSquared(nodes[i].Position, heroPos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestId = nodes[i].NodeId;
            }
        }

        return bestId;
    }

    private StandardMaterial3D ResolveMaterialForMaglevStatus(SuperconductingLevitationStatus status) =>
        status switch
        {
            SuperconductingLevitationStatus.Quenched => _maglevMatQuenched!,
            SuperconductingLevitationStatus.CriticalDrift => _maglevMatCriticalDrift!,
            SuperconductingLevitationStatus.PinnedBearing => _maglevMatPinnedBearing!,
            SuperconductingLevitationStatus.MeissnerLocked => _maglevMatMeissnerLocked!,
            _ => _maglevMatOffline!
        };

    private static void UpdateMaglevTelemetryLabel(Label3D label, in SuperconductingLevitationNode node)
    {
        if (node.Status == SuperconductingLevitationStatus.Quenched)
        {
            label.Modulate = new GColor(1.0f, 0.28f, 0.24f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "MAGLEV #{0} [QUENCHED]\n{1:F1}K >= Tc {2:F0}K | SPIKE {3:F0}kJ | /maglev reset {0}",
                node.NodeId, node.StatorTempK, node.CriticalTempTcK, node.QuenchHeatSpikeKj);
            return;
        }

        label.Modulate = node.Status switch
        {
            SuperconductingLevitationStatus.CriticalDrift => new GColor(1.0f, 0.78f, 0.25f),
            SuperconductingLevitationStatus.PinnedBearing => new GColor(0.32f, 0.96f, 0.78f),
            SuperconductingLevitationStatus.MeissnerLocked => new GColor(0.38f, 0.88f, 1.0f),
            _ => new GColor(0.68f, 0.74f, 0.78f)
        };

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "MAGLEV #{0} [{1}]\nT={2:F1}K | Hc={3:F2}T | Gap={4:F2}m | Load={5:F0}kg | Drag={6:F1}N",
            node.NodeId, node.Status, node.StatorTempK, node.CriticalFieldHcT,
            node.LevitationGapMeters, node.LoadMassKg, node.MagneticDragN);
    }

    private static bool TryFindSnapshotMaglevNode(
        SuperconductingLevitationSnapshotBuffer snap,
        uint nodeId,
        out SuperconductingLevitationNode node)
    {
        int count = Math.Min(snap.NodeCount, SuperconductingFluxLevitationEngine.MaxNodes);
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

    private static bool TryFindNearestSnapshotMaglevNode(
        SuperconductingLevitationSnapshotBuffer snap,
        SVector3 pos,
        out SuperconductingLevitationNode node)
    {
        int count = Math.Min(snap.NodeCount, SuperconductingFluxLevitationEngine.MaxNodes);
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

    private void EnsureMaglevVisuals()
    {
        if (_maglevRoot != null && IsInstanceValid(_maglevRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _maglevRoot = new Node3D { Name = "SuperconductingFluxLevitationRoot", Visible = false };
        AddChild(_maglevRoot);

        _maglevCryoStatorMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildMaglevCryoStatorMicroVoxels());
        _maglevYbcoRingMesh ??= BuildYbcoFluxRingArrayMesh(
            majorRadius: 0.42f,
            minorRadius: 0.09f,
            majorSegments: 20,
            minorSegments: 10);
        _maglevRotorPuckMesh ??= BuildLevitatingRotorPuckArrayMesh(
            radius: 0.36f,
            halfHeight: 0.09f,
            sides: 12);

        _maglevMatMeissnerLocked ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.18f, 0.78f, 1.0f),
            EmissionEnergyMultiplier = 0.55f,
            Metallic = 0.52f,
            Roughness = 0.24f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _maglevMatPinnedBearing ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.18f, 0.94f, 0.72f),
            EmissionEnergyMultiplier = 0.62f,
            Metallic = 0.58f,
            Roughness = 0.22f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _maglevMatCriticalDrift ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.98f, 0.66f, 0.14f),
            EmissionEnergyMultiplier = 0.75f,
            Metallic = 0.46f,
            Roughness = 0.32f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _maglevMatQuenched ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.22f, 0.16f),
            EmissionEnergyMultiplier = 1.15f,
            Metallic = 0.38f,
            Roughness = 0.42f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _maglevMatOffline ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.45f,
            Roughness = 0.48f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _maglevMatRotorPuck ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.24f, 0.85f, 0.95f),
            EmissionEnergyMultiplier = 0.28f,
            Metallic = 0.76f,
            Roughness = 0.22f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _maglevMatRotorQuenched ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.95f, 0.32f, 0.18f),
            EmissionEnergyMultiplier = 0.55f,
            Metallic = 0.62f,
            Roughness = 0.38f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < SuperconductingFluxLevitationEngine.MaxNodes; i++)
        {
            var padRoot = new Node3D { Name = $"MaglevPad_{i}", Visible = false };
            var statorMesh = new MeshInstance3D
            {
                Name = $"MaglevCryoStator_{i}",
                Mesh = _maglevCryoStatorMesh
            };
            var ybcoRing = new MeshInstance3D
            {
                Name = $"MaglevYbcoRing_{i}",
                Mesh = _maglevYbcoRingMesh,
                MaterialOverride = _maglevMatMeissnerLocked,
                Position = new GVector3(0.0f, 0.56f, 0.0f)
            };
            var rotorPuck = new MeshInstance3D
            {
                Name = $"MaglevRotorPuck_{i}",
                Mesh = _maglevRotorPuckMesh,
                MaterialOverride = _maglevMatRotorPuck,
                Position = new GVector3(0.0f, 1.15f, 0.0f)
            };
            var label = new Label3D
            {
                Name = $"MaglevTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 2.05f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            padRoot.AddChild(statorMesh);
            padRoot.AddChild(ybcoRing);
            padRoot.AddChild(rotorPuck);
            padRoot.AddChild(label);
            _maglevRoot.AddChild(padRoot);

            _maglevPadRoots[i] = padRoot;
            _maglevStatorMeshes[i] = statorMesh;
            _maglevYbcoRingMeshes[i] = ybcoRing;
            _maglevRotorPuckMeshes[i] = rotorPuck;
            _maglevPadLabels[i] = label;
        }
    }

    /// <summary>
    /// Builds a horizontal YBCO superconducting flux-pinning torus ring <see cref="ArrayMesh"/>
    /// lying in the X-Z plane with alternating yttrium-barium-copper oxide ceramic &amp; copper stabilizer
    /// bands and strict Godot 4 Clockwise (CW) front-facing winding for <c>CullModeEnum.Back</c>.
    /// </summary>
    private static ArrayMesh BuildYbcoFluxRingArrayMesh(
        float majorRadius,
        float minorRadius,
        int majorSegments,
        int minorSegments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor ybcoHighlight = new(0.42f, 0.92f, 1.0f);
        GColor ybcoBase = new(0.16f, 0.56f, 0.78f);
        GColor copperStrap = new(0.84f, 0.52f, 0.22f);
        GColor shadowRim = new(0.09f, 0.22f, 0.34f);

        for (int i = 0; i < majorSegments; i++)
        {
            float u0 = (i / (float)majorSegments) * MathF.Tau;
            float u1 = ((i + 1) / (float)majorSegments) * MathF.Tau;
            bool isStrap = (i % 4) == 0;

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

                GVector3 n00 = new(cv0 * cu0, sv0, cv0 * su0);
                GVector3 n10 = new(cv0 * cu1, sv0, cv0 * su1);
                GVector3 n11 = new(cv1 * cu1, sv1, cv1 * su1);
                GVector3 n01 = new(cv1 * cu0, sv1, cv1 * su0);

                GVector3 p00 = new GVector3(majorRadius * cu0, 0.0f, majorRadius * su0) + (n00 * minorRadius);
                GVector3 p10 = new GVector3(majorRadius * cu1, 0.0f, majorRadius * su1) + (n10 * minorRadius);
                GVector3 p11 = new GVector3(majorRadius * cu1, 0.0f, majorRadius * su1) + (n11 * minorRadius);
                GVector3 p01 = new GVector3(majorRadius * cu0, 0.0f, majorRadius * su0) + (n01 * minorRadius);

                GVector3 avgN = (n00 + n10 + n11 + n01).Normalized();
                GColor baseCol = isStrap ? copperStrap : ybcoBase;
                GColor col = avgN.Y > 0.35f
                    ? (isStrap ? copperStrap * 1.15f : ybcoHighlight)
                    : (avgN.Y < -0.35f ? shadowRim : baseCol);

                // Strict Godot 4 CW front-facing winding in X-Z ring: (p00, p10, p11) and (p00, p11, p01)
                st.SetNormal(n00);
                st.SetColor(col);
                st.AddVertex(p00);

                st.SetNormal(n10);
                st.SetColor(col);
                st.AddVertex(p10);

                st.SetNormal(n11);
                st.SetColor(col);
                st.AddVertex(p11);

                st.SetNormal(n00);
                st.SetColor(col);
                st.AddVertex(p00);

                st.SetNormal(n11);
                st.SetColor(col);
                st.AddVertex(p11);

                st.SetNormal(n01);
                st.SetColor(col);
                st.AddVertex(p01);
            }
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds a levitating NdFeB/steel rotor puck <see cref="ArrayMesh"/> centered at the origin
    /// with strict Godot 4 Clockwise (CW) front-facing winding for <c>CullModeEnum.Back</c>.
    /// </summary>
    private static ArrayMesh BuildLevitatingRotorPuckArrayMesh(float radius, float halfHeight, int sides)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor topCapColor = new(0.66f, 0.84f, 0.94f);
        GColor sideSteelColor = new(0.38f, 0.48f, 0.58f);
        GColor sideAccentColor = new(0.24f, 0.72f, 0.86f);
        GColor bottomCapColor = new(0.18f, 0.24f, 0.30f);

        GVector3 topCenter = new(0.0f, halfHeight, 0.0f);
        GVector3 bottomCenter = new(0.0f, -halfHeight, 0.0f);

        for (int s = 0; s < sides; s++)
        {
            float a0 = (s / (float)sides) * MathF.Tau;
            float a1 = ((s + 1) / (float)sides) * MathF.Tau;
            float aMid = 0.5f * (a0 + a1);

            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            GVector3 pTop0 = new(c0 * radius, halfHeight, s0 * radius);
            GVector3 pTop1 = new(c1 * radius, halfHeight, s1 * radius);
            GVector3 pBot1 = new(c1 * radius, -halfHeight, s1 * radius);
            GVector3 pBot0 = new(c0 * radius, -halfHeight, s0 * radius);

            GVector3 sideNormal = new(MathF.Cos(aMid), 0.0f, MathF.Sin(aMid));
            GColor sideColor = (s % 3) == 0 ? sideAccentColor : sideSteelColor;

            // Side wall CW front-facing: (pTop0, pBot1, pTop1) and (pTop0, pBot0, pBot1)
            st.SetNormal(sideNormal);
            st.SetColor(sideColor);
            st.AddVertex(pTop0);
            st.AddVertex(pBot1);
            st.AddVertex(pTop1);

            st.SetNormal(sideNormal);
            st.SetColor(sideColor);
            st.AddVertex(pTop0);
            st.AddVertex(pBot0);
            st.AddVertex(pBot1);

            // Top cap (+Y normal, CW from +Y): (topCenter, pTop0, pTop1)
            st.SetNormal(GVector3.Up);
            st.SetColor((s % 4) == 0 ? sideAccentColor : topCapColor);
            st.AddVertex(topCenter);
            st.AddVertex(pTop0);
            st.AddVertex(pTop1);

            // Bottom cap (-Y normal, CW from -Y): (bottomCenter, pBot1, pBot0)
            st.SetNormal(GVector3.Down);
            st.SetColor(bottomCapColor);
            st.AddVertex(bottomCenter);
            st.AddVertex(pBot1);
            st.AddVertex(pBot0);
        }

        return st.Commit();
    }

    private static ToolMicroVoxel[] BuildMaglevCryoStatorMicroVoxels() => new[]
    {
        new ToolMicroVoxel(new SVector3(0.0f, 0.10f, 0.0f), new SVector3(1.16f, 0.20f, 1.16f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockObsidian),
        new ToolMicroVoxel(new SVector3(0.0f, 0.28f, 0.0f), new SVector3(0.92f, 0.16f, 0.92f), VoxelToolModelGenerator.SteelBody, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(-0.38f, 0.46f, -0.38f), new SVector3(0.18f, 0.24f, 0.18f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.38f, 0.46f, -0.38f), new SVector3(0.18f, 0.24f, 0.18f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(-0.38f, 0.46f, 0.38f), new SVector3(0.18f, 0.24f, 0.18f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.38f, 0.46f, 0.38f), new SVector3(0.18f, 0.24f, 0.18f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.0f, 0.42f, 0.0f), new SVector3(0.56f, 0.16f, 0.56f), 0xFF3FB8E8u, MaterialId.SolidIce)
    };
}
