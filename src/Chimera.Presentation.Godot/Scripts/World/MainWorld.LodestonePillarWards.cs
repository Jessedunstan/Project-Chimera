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
using CoreDamperSnapshotFrame = Chimera.Core.Physics.LodestonePillarWardSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="LodestonePillarWardEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel cavern pillar anchor bases via <see cref="VoxelToolMeshBuilder"/> alongside CW-wound
/// procedural <see cref="ArrayMesh"/> Terfenol-D magnetostrictive cores and copper RL shunt coils
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-damper <see cref="Label3D"/> Villari/RL/attenuation/thermal telemetry, exposes the F3
/// debug overlay helper, and handles <c>/pillarward [status|place|shunt|pulse|reset|inspect]</c>.
/// </summary>
public partial class MainWorld
{
    private enum PiezoDamperCommandKind : byte
    {
        Place = 0,
        SetShuntResistance = 1,
        SetShuntClosed = 2,
        ApplySeismicPulse = 3,
        ResetNode = 4
    }

    private readonly record struct PiezoDamperCommandRequest(
        PiezoDamperCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        bool BoolValue,
        bool HasExplicitPosition,
        bool ApplyToAll);

    private readonly object _piezoDamperLock = new();
    private LodestonePillarWardEngine? _piezoDamperEngine;
    private DoubleBufferedSnapshot<LodestonePillarWardSnapshotBuffer>? _piezoDamperSnapshotBuffer;
    private readonly ConcurrentQueue<PiezoDamperCommandRequest> _pendingPiezoDamperRequests = new();
    private bool _piezoDamperInitialized;

    private Node3D? _piezoDamperRoot;
    private ArrayMesh? _piezoDamperAnchorBaseMesh;
    private ArrayMesh? _piezoDamperCoreMesh;
    private ArrayMesh? _piezoDamperCopperCoilMesh;

    private StandardMaterial3D? _piezoDamperMatStandby;
    private StandardMaterial3D? _piezoDamperMatDamping;
    private StandardMaterial3D? _piezoDamperMatEddyShunting;
    private StandardMaterial3D? _piezoDamperMatSaturated;
    private StandardMaterial3D? _piezoDamperMatOverheated;
    private StandardMaterial3D? _piezoDamperMatCoilNominal;
    private StandardMaterial3D? _piezoDamperMatCoilActive;
    private StandardMaterial3D? _piezoDamperMatCoilHot;

    private readonly Node3D?[] _piezoDamperNodeRoots = new Node3D?[LodestonePillarWardEngine.MaxNodes];
    private readonly MeshInstance3D?[] _piezoDamperAnchorMeshes = new MeshInstance3D?[LodestonePillarWardEngine.MaxNodes];
    private readonly MeshInstance3D?[] _piezoDamperCoreMeshes = new MeshInstance3D?[LodestonePillarWardEngine.MaxNodes];
    private readonly MeshInstance3D?[] _piezoDamperCoilMeshes = new MeshInstance3D?[LodestonePillarWardEngine.MaxNodes];
    private readonly Label3D?[] _piezoDamperLabels = new Label3D?[LodestonePillarWardEngine.MaxNodes];
    private readonly LodestonePillarWardStatus[] _lastRenderedPiezoDamperStatus =
        new LodestonePillarWardStatus[LodestonePillarWardEngine.MaxNodes];
    private ulong _lastPiezoDamperLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for piezomagnetic strain dampers.</summary>
    public DoubleBufferedSnapshot<LodestonePillarWardSnapshotBuffer>? LodestonePillarWardSnapshotBuffer =>
        _piezoDamperSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of piezomagnetic strain dampers.</summary>
    public LodestonePillarWardSnapshotBuffer? LatestLodestonePillarWardSnapshot =>
        _piezoDamperSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes baseline Terfenol-D piezomagnetic
    /// strain dampers on procedural cavern/shelter pillars and publishes the initial snapshot.
    /// </summary>
    public void InitLodestonePillarWards()
    {
        SVector3 anchorA = ResolveProceduralPiezoDamperAnchor(_shelterCenterPos.X + 9.0f, _shelterCenterPos.Z - 7.0f);
        SVector3 anchorB = ResolveProceduralPiezoDamperAnchor(_shelterCenterPos.X + 13.0f, _shelterCenterPos.Z - 7.0f);

        lock (_piezoDamperLock)
        {
            _piezoDamperEngine ??= new LodestonePillarWardEngine();
            _piezoDamperEngine.Reset();
            _piezoDamperEngine.AttachUnifiedField(_unifiedPotentialField);
            _piezoDamperEngine.AttachFluxBus(_causalFluxBus);

            _piezoDamperEngine.RegisterDamper(
                anchorA,
                shuntResistanceOhms: LodestonePillarWardEngine.DefaultShuntResistanceOhms,
                coilInductanceHenries: LodestonePillarWardEngine.DefaultCoilInductanceHenries,
                biasFieldAmpPerMeter: LodestonePillarWardEngine.DefaultBiasFieldAmpPerMeter,
                isShuntClosed: true);

            _piezoDamperEngine.RegisterDamper(
                anchorB,
                shuntResistanceOhms: 4.8f,
                coilInductanceHenries: 0.065f,
                biasFieldAmpPerMeter: 36000.0f,
                isShuntClosed: true);

            _piezoDamperEngine.Step(
                0UL,
                _voxelWorld,
                enableStructuralScan: true,
                unifiedField: _unifiedPotentialField,
                fluxBus: _causalFluxBus);

            _piezoDamperSnapshotBuffer = _piezoDamperEngine.SnapshotBuffer;
            _piezoDamperInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsurePiezoDamperVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsurePiezoDamperVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="LodestonePillarWardEngine"/> against
    /// <see cref="VoxelWorld"/>, <see cref="StonewrightIntegrityCheck"/>,
    /// <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>, and publishes an
    /// atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepLodestonePillarWards(ulong microTick)
    {
        lock (_piezoDamperLock)
        {
            if (!_piezoDamperInitialized || _piezoDamperEngine == null || _piezoDamperSnapshotBuffer == null)
            {
                InitLodestonePillarWards();
            }

            LodestonePillarWardEngine engine = _piezoDamperEngine!;
            engine.AttachUnifiedField(_unifiedPotentialField);
            engine.AttachFluxBus(_causalFluxBus);
            DrainPiezoDamperCommandsLocked(engine);
            engine.Step(
                microTick,
                _voxelWorld,
                enableStructuralScan: true,
                unifiedField: _unifiedPotentialField,
                fluxBus: _causalFluxBus);
            _piezoDamperSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel
    /// pillar anchor bases, CW-wound Terfenol-D magnetostrictive cores &amp; copper RL shunt coils,
    /// and <see cref="Label3D"/> Villari/shunt/attenuation/thermal telemetry.
    /// </summary>
    public void RenderLodestonePillarWards()
    {
        LodestonePillarWardSnapshotBuffer? snap = _piezoDamperSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsurePiezoDamperVisuals();
        if (_piezoDamperRoot == null)
        {
            return;
        }

        bool anyActive = snap.NodeCount > 0 && !_isPaused;
        _piezoDamperRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 12UL;
        bool refreshLabels = _lastPiezoDamperLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastPiezoDamperLabelRefreshTick = labelBucket;
        }

        const float CoreAnchorY = 0.72f;
        int count = Math.Min(snap.NodeCount, LodestonePillarWardEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            ref readonly LodestonePillarWardNode node = ref snap.Nodes[i];
            Node3D? nodeRoot = _piezoDamperNodeRoots[i];
            MeshInstance3D? anchorMesh = _piezoDamperAnchorMeshes[i];
            MeshInstance3D? coreMesh = _piezoDamperCoreMeshes[i];
            MeshInstance3D? coilMesh = _piezoDamperCoilMeshes[i];
            Label3D? label = _piezoDamperLabels[i];

            if (nodeRoot == null || anchorMesh == null || coreMesh == null || coilMesh == null || label == null)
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

            coreMesh.MaterialOverride = ResolveMaterialForPiezoDamperStatus(node.Status);
            coilMesh.MaterialOverride = node.Status switch
            {
                LodestonePillarWardStatus.Overheated => _piezoDamperMatCoilHot,
                LodestonePillarWardStatus.EddyShunting or LodestonePillarWardStatus.Saturated => _piezoDamperMatCoilActive,
                _ => _piezoDamperMatCoilNominal
            };

            // Magnetostrictive Terfenol-D axial strain compression / elongation feedback
            float dispVisual = Math.Clamp(node.PillarDisplacementM * 4.5f, -0.18f, 0.18f);
            float scaleY = Math.Clamp(1.0f + dispVisual, 0.78f, 1.22f);
            float radialPoisson = MathF.Sqrt(1.0f / scaleY);
            coreMesh.Position = new GVector3(0.0f, CoreAnchorY + (dispVisual * 0.16f), 0.0f);
            coreMesh.Scale = new GVector3(radialPoisson, scaleY, radialPoisson);

            bool statusChanged = _lastRenderedPiezoDamperStatus[i] != node.Status;
            _lastRenderedPiezoDamperStatus[i] = node.Status;
            if (refreshLabels || statusChanged)
            {
                UpdatePiezoDamperTelemetryLabel(label, in node);
            }
        }

        for (int i = count; i < LodestonePillarWardEngine.MaxNodes; i++)
        {
            if (_piezoDamperNodeRoots[i] != null)
            {
                _piezoDamperNodeRoots[i]!.Visible = false;
            }
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetLodestonePillarWardsDebugLine()
    {
        LodestonePillarWardSnapshotBuffer? snap = LatestLodestonePillarWardSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Lodestone Pillar-Wards: Offline";
        }

        CoreDamperSnapshotFrame s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Lodestone Pillar-Wards: Wards={0} (Stdby={1}, Damp={2}, Shunt={3}, Sat={4}, Hot={5}) | Pull={6:F2} (Pk={7:F2}) | Stress={8:F1}MPa | WardDrain={9:F1} | EddyHeat={10:F1} | Calm={11:F0}% | MaxT={12:F1}K [/pillarward]",
            s.ActiveNodeCount,
            s.StandbyCount,
            s.DampingCount,
            s.EddyShuntingCount,
            s.SaturatedCount,
            s.OverheatedCount,
            s.MeanFluxDensityTesla,
            s.PeakFluxDensityTesla,
            s.PeakAxialStressPa * 1.0e-6f,
            s.TotalShuntPowerW,
            s.TotalEddyHysteresisPowerW,
            s.MeanAttenuation01 * 100.0f,
            s.MaxCoreTempK);
    }

    /// <summary>
    /// Handles <c>/pillarward [status|place|shunt|pulse|reset|inspect]</c> Command Chat directives
    /// for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleLodestonePillarWardsCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/pillarward" && verb != "pillarward")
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
                float shuntOhms = LodestonePillarWardEngine.DefaultShuntResistanceOhms;

                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                    if (parts.Length >= 6 &&
                        float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) &&
                        float.IsFinite(r))
                    {
                        shuntOhms = r;
                    }
                }
                else if (parts.Length >= 3 &&
                         float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) &&
                         float.IsFinite(r))
                {
                    shuntOhms = r;
                }

                _pendingPiezoDamperRequests.Enqueue(new PiezoDamperCommandRequest(
                    PiezoDamperCommandKind.Place,
                    NodeId: 0u,
                    Position: targetPos,
                    FloatValue: shuntOhms,
                    BoolValue: true,
                    HasExplicitPosition: hasCoords,
                    ApplyToAll: false));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#ffca28]🔩 Lodestone Pillar-Ward:[/color] Placement queued (WardResistance={0:F2}).",
                    shuntOhms));
                TriggerAlertBanner("🔩 Lodestone Pillar-Ward Queued", 2.0f, new GColor(0.98f, 0.78f, 0.22f));
                return true;
            }

            case "shunt":
            {
                if (parts.Length < 3)
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /pillarward shunt <resistanceOhms|open|close> [nodeId|all]");
                    return true;
                }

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

                string arg = parts[2].ToLowerInvariant();
                if (arg == "open" || arg == "close")
                {
                    bool closed = arg == "close";
                    _pendingPiezoDamperRequests.Enqueue(new PiezoDamperCommandRequest(
                        PiezoDamperCommandKind.SetShuntClosed,
                        NodeId: nodeId,
                        Position: default,
                        FloatValue: 0.0f,
                        BoolValue: closed,
                        HasExplicitPosition: false,
                        ApplyToAll: applyAll));

                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "[color=#ffca28]⚡ Pillar-Ward Shunt:[/color] Ward circuit {0} queued ({1}).",
                        closed ? "CLOSED" : "OPEN",
                        applyAll ? "all wards" : (nodeId > 0u ? $"ward #{nodeId}" : "nearest ward")));
                    return true;
                }

                if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float resistanceOhms) ||
                    !float.IsFinite(resistanceOhms))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /pillarward shunt <resistanceOhms|open|close> [nodeId|all]");
                    return true;
                }

                float clampedR = Math.Clamp(
                    resistanceOhms,
                    LodestonePillarWardEngine.MinShuntResistanceOhms,
                    LodestonePillarWardEngine.MaxShuntResistanceOhms);

                _pendingPiezoDamperRequests.Enqueue(new PiezoDamperCommandRequest(
                    PiezoDamperCommandKind.SetShuntResistance,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: clampedR,
                    BoolValue: true,
                    HasExplicitPosition: false,
                    ApplyToAll: applyAll));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#ffca28]⚡ Pillar-Ward Shunt:[/color] Queued ward-resistance={0:F2} ({1}).",
                    clampedR,
                    applyAll ? "all wards" : (nodeId > 0u ? $"ward #{nodeId}" : "nearest ward")));
                return true;
            }

            case "pulse":
            {
                float stressMPa = 24.0f;
                uint nodeId = 0u;
                bool applyAll = true;

                if (parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedMPa) &&
                    float.IsFinite(parsedMPa))
                {
                    stressMPa = Math.Clamp(parsedMPa, -120.0f, 120.0f);
                    if (parts.Length >= 4 && !parts[3].Equals("all", StringComparison.OrdinalIgnoreCase))
                    {
                        if (uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                        {
                            nodeId = parsedId;
                            applyAll = false;
                        }
                    }
                }

                _pendingPiezoDamperRequests.Enqueue(new PiezoDamperCommandRequest(
                    PiezoDamperCommandKind.ApplySeismicPulse,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: stressMPa * 1.0e6f,
                    BoolValue: true,
                    HasExplicitPosition: false,
                    ApplyToAll: applyAll));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#ff7043]🌋 Pillar-Ward Earth-Pulse:[/color] Queued {0:F1} MPa tremor impulse ({1}).",
                    stressMPa,
                    applyAll ? "all wards" : $"ward #{nodeId}"));
                TriggerAlertBanner("🌋 Earth-Pulse Strain!", 2.2f, new GColor(1.0f, 0.52f, 0.20f));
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

                _pendingPiezoDamperRequests.Enqueue(new PiezoDamperCommandRequest(
                    PiezoDamperCommandKind.ResetNode,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: 0.0f,
                    BoolValue: true,
                    HasExplicitPosition: false,
                    ApplyToAll: applyAll));

                _commandChat?.AddLogMessage(applyAll
                    ? "[color=#80cbc4]❄ Pillar-Ward Reset:[/color] Standby recovery queued for all wards."
                    : $"[color=#80cbc4]❄ Pillar-Ward Reset #{nodeId}:[/color] Standby recovery queued.");
                return true;
            }

            case "inspect":
            {
                LodestonePillarWardSnapshotBuffer? snap = LatestLodestonePillarWardSnapshot;
                if (snap == null || !snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🔩 Lodestone Pillar-Wards:[/color] No active wards to inspect.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                LodestonePillarWardNode inspected = default;
                bool found = false;
                if (hasId)
                {
                    found = TryFindSnapshotPiezoDamperNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestSnapshotPiezoDamperNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]🔩 Pillar-Ward #{requestedId}:[/color] Ward not found.");
                    return true;
                }

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#ffca28]🔍 Pillar-Ward #{0} [{1}][/color] @ ({2:F1},{3:F1},{4:F1})\n" +
                    "  Lodestone Resonance: Pull={5:F3} (Rate={6:+0.00;-0.00;0.00}, Sat={7:F0}%) | Bind={8:E2} | Bias={9:F0}\n" +
                    "  Ward Shunt ({10}): Res={11:F2} | Coil={12:F3} | Surge={13:+0.00;-0.00;0.00} | Flow={14:+0.00;-0.00;0.00} | Drain={15:F2}\n" +
                    "  Pillar Calm: {16:F1}% | Stress={17:F2} MPa | Shift={18:+0.000;-0.000;0.000} m | Vel={19:+0.000;-0.000;0.000} m/s\n" +
                    "  Heat & Stone: Core={20:F1}K ({21:F1}°C) | Ambient={22:F1}K | EddyHeat={23:F2} | SpanRatio={24:F2} (Grounded={25})",
                    inspected.NodeId,
                    inspected.Status,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.MagneticFluxDensityTesla, inspected.FluxRateTeslaPerSec, inspected.SaturationRatio01 * 100.0f,
                    inspected.VillariCoeffTeslaPerPa, inspected.AppliedFieldAmpPerMeter,
                    inspected.IsShuntClosed != 0 ? "CLOSED" : "OPEN",
                    inspected.ShuntResistanceOhms, inspected.CoilInductanceHenries,
                    inspected.InducedEmfVolts, inspected.ShuntCurrentAmps, inspected.ShuntDissipatedPowerW,
                    inspected.VibrationAttenuation01 * 100.0f, inspected.AxialStressPa * 1.0e-6f,
                    inspected.PillarDisplacementM, inspected.PillarVelocityMps,
                    inspected.CoreTempK, inspected.CoreTempC, inspected.AmbientTempK,
                    inspected.EddyHysteresisPowerW, inspected.StructuralSpanRatio,
                    inspected.IsPillarGrounded != 0));
                return true;
            }

            case "status":
            default:
            {
                LodestonePillarWardSnapshotBuffer? snap = LatestLodestonePillarWardSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🔩 Lodestone Pillar-Wards:[/color] Not yet initialized.");
                    return true;
                }

                CoreDamperSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#ffca28]🔩 Lodestone Pillar-Wards ({0} wards: {1} Stdby, {2} Damp, {3} Shunt, {4} Sat, {5} Hot):[/color] " +
                    "MeanPull={6:F2} | PeakStress={7:F1}MPa | WardDrain={8:F1} | EddyHeat={9:F1} | Calm={10:F0}% | MaxT={11:F1}K",
                    s.ActiveNodeCount,
                    s.StandbyCount,
                    s.DampingCount,
                    s.EddyShuntingCount,
                    s.SaturatedCount,
                    s.OverheatedCount,
                    s.MeanFluxDensityTesla,
                    s.PeakAxialStressPa * 1.0e-6f,
                    s.TotalShuntPowerW,
                    s.TotalEddyHysteresisPowerW,
                    s.MeanAttenuation01 * 100.0f,
                    s.MaxCoreTempK));

                int limit = Math.Min(snap.NodeCount, 8);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly LodestonePillarWardNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • #{0} [{1}] @ ({2:F1},{3:F1},{4:F1}): Pull={5:F2} | Stress={6:F1}MPa | Flow={7:F2} | Heat={8:F1} | Calm={9:F0}% | T={10:F1}K",
                        n.NodeId,
                        n.Status,
                        n.Position.X, n.Position.Y, n.Position.Z,
                        n.MagneticFluxDensityTesla,
                        n.AxialStressPa * 1.0e-6f,
                        n.ShuntCurrentAmps,
                        n.ShuntDissipatedPowerW + n.EddyHysteresisPowerW,
                        n.VibrationAttenuation01 * 100.0f,
                        n.CoreTempK));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralPiezoDamperAnchor(float targetX, float targetZ)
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

    private void DrainPiezoDamperCommandsLocked(LodestonePillarWardEngine engine)
    {
        while (_pendingPiezoDamperRequests.TryDequeue(out PiezoDamperCommandRequest req))
        {
            switch (req.Kind)
            {
                case PiezoDamperCommandKind.Place:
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
                        placePos = ResolveProceduralPiezoDamperAnchor(heroPos.X + 2.5f, heroPos.Z + 2.0f);
                    }

                    uint newId = engine.RegisterDamper(
                        placePos,
                        shuntResistanceOhms: req.FloatValue,
                        coilInductanceHenries: LodestonePillarWardEngine.DefaultCoilInductanceHenries,
                        biasFieldAmpPerMeter: LodestonePillarWardEngine.DefaultBiasFieldAmpPerMeter,
                        isShuntClosed: true);

                    if (newId > 0u && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(placePos.X);
                        int by = (int)MathF.Floor(placePos.Y);
                        int bz = (int)MathF.Floor(placePos.Z);
                        UnifiedPotentialField.CommitConservativeVoxelSet(
                            _voxelWorld,
                            bx,
                            by - 1,
                            bz,
                            CoreVoxel.CreateArchitectural(MaterialId.MetalSteel),
                            _unifiedPotentialField);
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;
                }

                case PiezoDamperCommandKind.SetShuntResistance:
                {
                    if (req.ApplyToAll)
                    {
                        ReadOnlySpan<LodestonePillarWardNode> nodes = engine.Nodes;
                        for (int i = 0; i < nodes.Length; i++)
                        {
                            engine.SetShuntResistance(nodes[i].NodeId, req.FloatValue);
                        }
                    }
                    else
                    {
                        uint targetId = req.NodeId > 0u ? req.NodeId : ResolveNearestEnginePiezoDamperId(engine);
                        if (targetId > 0u)
                        {
                            engine.SetShuntResistance(targetId, req.FloatValue);
                        }
                    }
                    break;
                }

                case PiezoDamperCommandKind.SetShuntClosed:
                {
                    if (req.ApplyToAll)
                    {
                        ReadOnlySpan<LodestonePillarWardNode> nodes = engine.Nodes;
                        for (int i = 0; i < nodes.Length; i++)
                        {
                            engine.SetShuntClosed(nodes[i].NodeId, req.BoolValue);
                        }
                    }
                    else
                    {
                        uint targetId = req.NodeId > 0u ? req.NodeId : ResolveNearestEnginePiezoDamperId(engine);
                        if (targetId > 0u)
                        {
                            engine.SetShuntClosed(targetId, req.BoolValue);
                        }
                    }
                    break;
                }

                case PiezoDamperCommandKind.ApplySeismicPulse:
                {
                    if (req.ApplyToAll)
                    {
                        engine.ApplySeismicPulseAll(req.FloatValue);
                    }
                    else if (req.NodeId > 0u)
                    {
                        engine.ApplySeismicPulse(req.NodeId, req.FloatValue);
                    }
                    break;
                }

                case PiezoDamperCommandKind.ResetNode:
                {
                    if (req.ApplyToAll)
                    {
                        engine.ResetAllNodes();
                    }
                    else if (req.NodeId > 0u)
                    {
                        engine.ResetNode(req.NodeId);
                    }
                    break;
                }
            }
        }
    }

    private uint ResolveNearestEnginePiezoDamperId(LodestonePillarWardEngine engine)
    {
        SVector3 heroPos;
        lock (_heroInputLock) heroPos = _heroKinematicBody.Position;

        ReadOnlySpan<LodestonePillarWardNode> nodes = engine.Nodes;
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

    private StandardMaterial3D ResolveMaterialForPiezoDamperStatus(LodestonePillarWardStatus status) =>
        status switch
        {
            LodestonePillarWardStatus.Overheated => _piezoDamperMatOverheated!,
            LodestonePillarWardStatus.Saturated => _piezoDamperMatSaturated!,
            LodestonePillarWardStatus.EddyShunting => _piezoDamperMatEddyShunting!,
            LodestonePillarWardStatus.Damping => _piezoDamperMatDamping!,
            _ => _piezoDamperMatStandby!
        };

    private static void UpdatePiezoDamperTelemetryLabel(Label3D label, in LodestonePillarWardNode node)
    {
        if (node.Status == LodestonePillarWardStatus.Overheated)
        {
            label.Modulate = new GColor(1.0f, 0.28f, 0.20f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "PILLAR-WARD #{0} [OVERHEATED]\n{1:F1}K | Heat={2:F1} | /pillarward reset {0}",
                node.NodeId, node.CoreTempK, node.EddyHysteresisPowerW);
            return;
        }

        label.Modulate = node.Status switch
        {
            LodestonePillarWardStatus.Saturated => new GColor(1.0f, 0.62f, 0.22f),
            LodestonePillarWardStatus.EddyShunting => new GColor(0.98f, 0.86f, 0.28f),
            LodestonePillarWardStatus.Damping => new GColor(0.36f, 0.94f, 0.72f),
            _ => new GColor(0.72f, 0.82f, 0.92f)
        };

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "PILLAR-WARD #{0} [{1}]\nPull={2:F2} | Stress={3:F1}MPa | Flow={4:F2} | Heat={5:F1} | Calm={6:F0}% | {7:F0}K",
            node.NodeId,
            node.Status,
            node.MagneticFluxDensityTesla,
            node.AxialStressPa * 1.0e-6f,
            node.ShuntCurrentAmps,
            node.ShuntDissipatedPowerW + node.EddyHysteresisPowerW,
            node.VibrationAttenuation01 * 100.0f,
            node.CoreTempK);
    }

    private static bool TryFindSnapshotPiezoDamperNode(
        LodestonePillarWardSnapshotBuffer snap,
        uint nodeId,
        out LodestonePillarWardNode node)
    {
        int count = Math.Min(snap.NodeCount, LodestonePillarWardEngine.MaxNodes);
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

    private static bool TryFindNearestSnapshotPiezoDamperNode(
        LodestonePillarWardSnapshotBuffer snap,
        SVector3 pos,
        out LodestonePillarWardNode node)
    {
        int count = Math.Min(snap.NodeCount, LodestonePillarWardEngine.MaxNodes);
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

    private void EnsurePiezoDamperVisuals()
    {
        if (_piezoDamperRoot != null && IsInstanceValid(_piezoDamperRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _piezoDamperRoot = new Node3D { Name = "LodestonePillarWardsRoot", Visible = false };
        AddChild(_piezoDamperRoot);

        _piezoDamperAnchorBaseMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildPiezomagneticPillarAnchorMicroVoxels());
        _piezoDamperCoreMesh ??= BuildTerfenolCoreArrayMesh(radius: 0.16f, halfHeight: 0.44f, sides: 12);
        _piezoDamperCopperCoilMesh ??= BuildCopperShuntCoilArrayMesh(
            majorRadius: 0.25f,
            minorRadius: 0.045f,
            turnCount: 4,
            pitchHeight: 0.56f,
            majorSegments: 18,
            minorSegments: 8);

        _piezoDamperMatStandby ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.72f,
            Roughness = 0.28f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _piezoDamperMatDamping ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.22f, 0.88f, 0.64f),
            EmissionEnergyMultiplier = 0.42f,
            Metallic = 0.68f,
            Roughness = 0.24f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _piezoDamperMatEddyShunting ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.96f, 0.76f, 0.18f),
            EmissionEnergyMultiplier = 0.72f,
            Metallic = 0.65f,
            Roughness = 0.22f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _piezoDamperMatSaturated ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.48f, 0.14f),
            EmissionEnergyMultiplier = 0.90f,
            Metallic = 0.58f,
            Roughness = 0.30f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _piezoDamperMatOverheated ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.20f, 0.12f),
            EmissionEnergyMultiplier = 1.25f,
            Metallic = 0.42f,
            Roughness = 0.44f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _piezoDamperMatCoilNominal ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.84f,
            Roughness = 0.26f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _piezoDamperMatCoilActive ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.96f, 0.64f, 0.18f),
            EmissionEnergyMultiplier = 0.68f,
            Metallic = 0.80f,
            Roughness = 0.24f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _piezoDamperMatCoilHot ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.24f, 0.10f),
            EmissionEnergyMultiplier = 1.10f,
            Metallic = 0.62f,
            Roughness = 0.38f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < LodestonePillarWardEngine.MaxNodes; i++)
        {
            var nodeRoot = new Node3D { Name = $"PiezoDamperNode_{i}", Visible = false };
            var anchorMesh = new MeshInstance3D
            {
                Name = $"PiezoDamperAnchorBase_{i}",
                Mesh = _piezoDamperAnchorBaseMesh
            };
            var coreMesh = new MeshInstance3D
            {
                Name = $"TerfenolCore_{i}",
                Mesh = _piezoDamperCoreMesh,
                MaterialOverride = _piezoDamperMatStandby,
                Position = new GVector3(0.0f, 0.72f, 0.0f)
            };
            var coilMesh = new MeshInstance3D
            {
                Name = $"CopperShuntCoil_{i}",
                Mesh = _piezoDamperCopperCoilMesh,
                MaterialOverride = _piezoDamperMatCoilNominal,
                Position = new GVector3(0.0f, 0.72f, 0.0f)
            };
            var label = new Label3D
            {
                Name = $"PiezoDamperTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 1.85f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            nodeRoot.AddChild(anchorMesh);
            nodeRoot.AddChild(coreMesh);
            nodeRoot.AddChild(coilMesh);
            nodeRoot.AddChild(label);
            _piezoDamperRoot.AddChild(nodeRoot);

            _piezoDamperNodeRoots[i] = nodeRoot;
            _piezoDamperAnchorMeshes[i] = anchorMesh;
            _piezoDamperCoreMeshes[i] = coreMesh;
            _piezoDamperCoilMeshes[i] = coilMesh;
            _piezoDamperLabels[i] = label;
        }
    }

    /// <summary>
    /// Builds a faceted Terfenol-D magnetostrictive alloy rod <see cref="ArrayMesh"/> centered at the origin
    /// with strict Godot 4 Clockwise (CW) front-facing winding for <c>CullModeEnum.Back</c>.
    /// </summary>
    private static ArrayMesh BuildTerfenolCoreArrayMesh(float radius, float halfHeight, int sides)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor alloyHighlight = new(0.62f, 0.72f, 0.80f);
        GColor alloyBody = new(0.36f, 0.44f, 0.52f);
        GColor alloyFlute = new(0.24f, 0.30f, 0.38f);
        GColor alloyCap = new(0.52f, 0.60f, 0.68f);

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
            GColor sideColor = (s % 3) == 0 ? alloyHighlight : ((s % 2) == 0 ? alloyBody : alloyFlute);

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
            st.SetColor(alloyCap);
            st.AddVertex(topCenter);
            st.AddVertex(pTop0);
            st.AddVertex(pTop1);

            // Bottom cap (-Y normal, CW from -Y): (bottomCenter, pBot1, pBot0)
            st.SetNormal(GVector3.Down);
            st.SetColor(alloyFlute);
            st.AddVertex(bottomCenter);
            st.AddVertex(pBot1);
            st.AddVertex(pBot0);
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds stacked copper RL shunt solenoid rings as a single <see cref="ArrayMesh"/>
    /// with strict Godot 4 Clockwise (CW) front-facing winding for <c>CullModeEnum.Back</c>.
    /// </summary>
    private static ArrayMesh BuildCopperShuntCoilArrayMesh(
        float majorRadius,
        float minorRadius,
        int turnCount,
        float pitchHeight,
        int majorSegments,
        int minorSegments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor copperHighlight = new(0.95f, 0.64f, 0.34f);
        GColor copperBody = new(0.78f, 0.44f, 0.20f);
        GColor copperShadow = new(0.46f, 0.24f, 0.10f);
        GColor insulatorBand = new(0.22f, 0.24f, 0.28f);

        float startY = -0.5f * pitchHeight;
        float stepY = turnCount > 1 ? pitchHeight / (turnCount - 1) : 0.0f;

        for (int t = 0; t < turnCount; t++)
        {
            float yOffset = startY + (t * stepY);

            for (int i = 0; i < majorSegments; i++)
            {
                float u0 = (i / (float)majorSegments) * MathF.Tau;
                float u1 = ((i + 1) / (float)majorSegments) * MathF.Tau;
                bool isClamp = (i % 6) == 0;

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

                    GVector3 p00 = new GVector3(majorRadius * cu0, yOffset, majorRadius * su0) + (n00 * minorRadius);
                    GVector3 p10 = new GVector3(majorRadius * cu1, yOffset, majorRadius * su1) + (n10 * minorRadius);
                    GVector3 p11 = new GVector3(majorRadius * cu1, yOffset, majorRadius * su1) + (n11 * minorRadius);
                    GVector3 p01 = new GVector3(majorRadius * cu0, yOffset, majorRadius * su0) + (n01 * minorRadius);

                    GVector3 avgN = (n00 + n10 + n11 + n01).Normalized();
                    GColor col = isClamp
                        ? insulatorBand
                        : (avgN.Y > 0.35f ? copperHighlight : (avgN.Y < -0.35f ? copperShadow : copperBody));

                    // Strict Godot 4 CW front-facing winding in X-Z torus ring: (p00, p10, p11) and (p00, p11, p01)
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
        }

        return st.Commit();
    }

    private static ToolMicroVoxel[] BuildPiezomagneticPillarAnchorMicroVoxels() => new[]
    {
        // Basalt seismic anchor plinth
        new ToolMicroVoxel(new SVector3(0.0f, 0.10f, 0.0f), new SVector3(1.12f, 0.20f, 1.12f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockBasalt),
        // Forged steel reaction saddle plate
        new ToolMicroVoxel(new SVector3(0.0f, 0.25f, 0.0f), new SVector3(0.84f, 0.10f, 0.84f), VoxelToolModelGenerator.SteelBody, MaterialId.MetalSteel),
        // Four corner tie-rod stanchions bracing the Terfenol-D core against the pillar cap
        new ToolMicroVoxel(new SVector3(-0.32f, 0.70f, -0.32f), new SVector3(0.10f, 0.82f, 0.10f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.32f, 0.70f, -0.32f), new SVector3(0.10f, 0.82f, 0.10f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(-0.32f, 0.70f, 0.32f), new SVector3(0.10f, 0.82f, 0.10f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.32f, 0.70f, 0.32f), new SVector3(0.10f, 0.82f, 0.10f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        // Upper thrust platen coupling core strain to cavern pillar crown
        new ToolMicroVoxel(new SVector3(0.0f, 1.16f, 0.0f), new SVector3(0.76f, 0.10f, 0.76f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalBronze)
    };
}
