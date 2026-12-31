using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreAqueductFrame = Chimera.Core.Physics.MithrilAqueductSiphonSnapshotFrame;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="MithrilAqueductSiphonEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders procedural CW-wound
/// <see cref="ArrayMesh"/> dwarven mithril aqueduct arches, inverted U-bend siphon conduits,
/// runic crest bleed spires, broad-crested weir spillways, and animated water/cavitation jets
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, multi-octave procedural bump-mapping shaders,
/// <see cref="GeometryInstance3D.ShadowCastingSetting.On"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-siphon <see cref="Label3D"/> hydraulic telemetry, exposes an F3 debug line,
/// and handles <c>/aqueduct [status|place|inspect|prime|bleed|flush|lift|breach|repair|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum AqueductCommandKind : byte
    {
        Place = 0,
        PrimeNode = 1,
        PrimeAll = 2,
        SetBleedNode = 3,
        SetBleedAll = 4,
        FlushNode = 5,
        FlushAll = 6,
        SetLift = 7,
        TriggerBreach = 8,
        RepairNode = 9,
        RepairAll = 10,
        Reset = 11
    }

    private readonly record struct AqueductCommandRequest(
        AqueductCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 FlowDirection,
        float FloatValueA,
        bool BoolFlag,
        MithrilAqueductConduitProfile Profile);

    private readonly object _aqueductLock = new();
    private MithrilAqueductSiphonEngine? _aqueductEngine;
    private DoubleBufferedSnapshot<MithrilAqueductSiphonSnapshot>? _aqueductSnapshotBuffer;
    private readonly ConcurrentQueue<AqueductCommandRequest> _pendingAqueductRequests = new();
    private bool _aqueductInitialized;

    private Node3D? _aqueductRoot;
    private ArrayMesh? _aqueductBleedSpireMesh;
    private ArrayMesh? _aqueductWeirSpillwayMesh;
    private ArrayMesh? _aqueductCrestJetMesh;

    private ShaderMaterial? _aqueductMatStoneArch;
    private ShaderMaterial? _aqueductMatWeirBasin;
    private ShaderMaterial? _aqueductMatBleedSpire;
    private readonly ShaderMaterial?[] _aqueductConduitMaterials = new ShaderMaterial?[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly ShaderMaterial?[] _aqueductWaterMaterials = new ShaderMaterial?[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly ShaderMaterial?[] _aqueductJetMaterials = new ShaderMaterial?[MithrilAqueductSiphonEngine.MaxNodes];

    private readonly Node3D?[] _aqueductNodeRoots = new Node3D?[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly MeshInstance3D?[] _aqueductArchMeshes = new MeshInstance3D?[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly MeshInstance3D?[] _aqueductConduitMeshes = new MeshInstance3D?[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly MeshInstance3D?[] _aqueductBleedSpireMeshes = new MeshInstance3D?[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly MeshInstance3D?[] _aqueductWeirMeshes = new MeshInstance3D?[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly MeshInstance3D?[] _aqueductWaterMeshes = new MeshInstance3D?[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly MeshInstance3D?[] _aqueductJetMeshes = new MeshInstance3D?[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly Label3D?[] _aqueductLabels = new Label3D?[MithrilAqueductSiphonEngine.MaxNodes];

    private readonly float[] _aqueductCachedSpan = new float[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly float[] _aqueductCachedLift = new float[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly float[] _aqueductCachedRadius = new float[MithrilAqueductSiphonEngine.MaxNodes];
    private readonly float[] _aqueductCachedWeir = new float[MithrilAqueductSiphonEngine.MaxNodes];
    private ulong _lastAqueductLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for mithril aqueduct siphons.</summary>
    public DoubleBufferedSnapshot<MithrilAqueductSiphonSnapshot>? MithrilAqueductSiphonSnapshotBuffer =>
        _aqueductSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the mithril aqueduct siphon network.</summary>
    public MithrilAqueductSiphonSnapshot? LatestMithrilAqueductSiphonSnapshot =>
        _aqueductSnapshotBuffer?.Current;

    /// <summary>
    /// Initializes the dwarven mithril aqueduct siphon simulation on procedural terrain near the shelter
    /// and publishes the baseline <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void InitializeMithrilAqueductSiphons()
    {
        SVector3 anchorA = ResolveProceduralAqueductAnchor(_shelterCenterPos.X - 14.0f, _shelterCenterPos.Z + 6.0f);
        SVector3 anchorB = ResolveProceduralAqueductAnchor(_shelterCenterPos.X - 14.0f, _shelterCenterPos.Z + 12.0f);

        lock (_aqueductLock)
        {
            _aqueductEngine ??= new MithrilAqueductSiphonEngine();
            _aqueductEngine.Reset();
            _aqueductEngine.AttachFluxBus(_causalFluxBus);
            _aqueductEngine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _aqueductEngine.RegisterSiphon(
                anchorA,
                SVector3.UnitX,
                spanLengthMeters: 7.5f,
                crestLiftMeters: 2.6f,
                conduitRadiusMeters: 0.24f,
                weirOffsetMeters: -0.70f,
                profile: MithrilAqueductConduitProfile.RunicVaultedArch,
                bleedValveOpen: true,
                initialAirLockFraction01: 0.45f);

            _aqueductEngine.RegisterSiphon(
                anchorB,
                SVector3.UnitX,
                spanLengthMeters: 9.0f,
                crestLiftMeters: 3.4f,
                conduitRadiusMeters: 0.28f,
                weirOffsetMeters: -0.95f,
                profile: MithrilAqueductConduitProfile.DeepCrestSiphon,
                bleedValveOpen: true,
                initialAirLockFraction01: 0.65f);

            _aqueductEngine.Step(
                0UL,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _aqueductSnapshotBuffer = _aqueductEngine.SnapshotBuffer;
            _aqueductInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureAqueductVisualRoot();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureAqueductVisualRoot).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook: drains queued Command Chat requests, steps
    /// <see cref="MithrilAqueductSiphonEngine"/> against <see cref="VoxelWorld"/>,
    /// <see cref="DfPressurizedHydrologyEngine"/>, and <see cref="Chimera.Core.Simulation.CausalFluxBus"/>,
    /// and publishes the lock-free <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepMithrilAqueductSiphonsOnWorker(ulong microTick)
    {
        lock (_aqueductLock)
        {
            if (!_aqueductInitialized || _aqueductEngine == null)
            {
                InitializeMithrilAqueductSiphons();
            }

            MithrilAqueductSiphonEngine engine = _aqueductEngine!;
            engine.AttachFluxBus(_causalFluxBus);
            engine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            while (_pendingAqueductRequests.TryDequeue(out AqueductCommandRequest req))
            {
                ApplyAqueductCommandLocked(engine, req);
            }

            engine.Step(
                microTick,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _aqueductSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook: consumes <see cref="DoubleBufferedSnapshot{T}"/> to update
    /// mithril aqueduct arches, inverted U-bend siphon conduits, runic bleed spires, weir spillways,
    /// animated water/cavitation jets, and per-siphon <see cref="Label3D"/> telemetry.
    /// </summary>
    public void RenderMithrilAqueductSiphons()
    {
        MithrilAqueductSiphonSnapshot? snap = _aqueductSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureAqueductVisualRoot();
        if (_aqueductRoot == null || _aqueductBleedSpireMesh == null ||
            _aqueductWeirSpillwayMesh == null || _aqueductCrestJetMesh == null)
        {
            return;
        }

        bool anyVisible = snap.NodeCount > 0 && !_isPaused;
        _aqueductRoot.Visible = anyVisible;
        if (!anyVisible)
        {
            return;
        }

        float simTimeSec = snap.Frame.MicroTickIndex * MithrilAqueductSiphonEngine.FixedDeltaTime;
        ulong labelBucket = snap.Frame.MicroTickIndex / 15UL;
        bool refreshLabels = _lastAqueductLabelRefreshTick == ulong.MaxValue ||
                             _lastAqueductLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastAqueductLabelRefreshTick = labelBucket;
        }

        for (int i = 0; i < MithrilAqueductSiphonEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_aqueductNodeRoots[i] != null)
                {
                    _aqueductNodeRoots[i]!.Visible = false;
                }
                continue;
            }

            ref readonly MithrilAqueductSiphonNode node = ref snap.Nodes[i];
            EnsureAqueductSlotVisual(i, in node);

            Node3D nodeRoot = _aqueductNodeRoots[i]!;
            nodeRoot.Visible = true;
            nodeRoot.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            float yaw = MathF.Atan2(node.FlowDirection.X, node.FlowDirection.Z);
            nodeRoot.Rotation = new GVector3(0.0f, yaw, 0.0f);

            // Rebuild geometry only when structural dimensions differ from cached slot geometry (0B steady-state GC)
            if (MathF.Abs(_aqueductCachedSpan[i] - node.SpanLengthMeters) > 0.01f ||
                MathF.Abs(_aqueductCachedLift[i] - node.CrestLiftMeters) > 0.01f ||
                MathF.Abs(_aqueductCachedRadius[i] - node.ConduitRadiusMeters) > 0.01f ||
                MathF.Abs(_aqueductCachedWeir[i] - node.WeirCrestElevationOffsetMeters) > 0.01f)
            {
                RebuildAqueductSlotMeshes(i, in node);
            }

            // Position runic bleed spire & weir spillway along local +Z flow axis
            MeshInstance3D bleedSpire = _aqueductBleedSpireMeshes[i]!;
            float valveLift = node.RunicBleedValveOpen != 0 ? 0.14f : 0.0f;
            bleedSpire.Position = new GVector3(
                0.0f,
                node.CrestLiftMeters + node.ConduitRadiusMeters + valveLift,
                node.SpanLengthMeters * 0.5f);
            bleedSpire.Rotation = new GVector3(
                0.0f,
                node.RunicBleedValveOpen != 0 ? simTimeSec * 0.9f : 0.0f,
                0.0f);

            MeshInstance3D weir = _aqueductWeirMeshes[i]!;
            weir.Position = new GVector3(0.0f, node.WeirCrestElevationOffsetMeters, node.SpanLengthMeters);

            // Update conduit procedural bump shader uniforms
            ShaderMaterial? conduitMat = _aqueductConduitMaterials[i];
            if (conduitMat != null)
            {
                conduitMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                conduitMat.SetShaderParameter(ApparatusUniforms.Get("u_primed_01"), node.PrimingProgress01);
                conduitMat.SetShaderParameter(ApparatusUniforms.Get("u_cavitation_01"), node.CavitationVaporFraction01);
                conduitMat.SetShaderParameter(ApparatusUniforms.Get("u_silt_01"), node.DepositedSiltFraction01);
                conduitMat.SetShaderParameter(ApparatusUniforms.Get("u_integrity_01"), node.ConduitIntegrity01);
            }

            // Animated water stream & weir overflow sheet
            MeshInstance3D waterMesh = _aqueductWaterMeshes[i]!;
            bool hasFlow = node.MassFlowKgPerSec > 0.08f || node.WeirDischargeHeadMeters > 0.008f;
            waterMesh.Visible = hasFlow;
            if (hasFlow)
            {
                float weirThickness = Math.Clamp(0.45f + (node.WeirDischargeHeadMeters * 1.35f), 0.45f, 1.85f);
                waterMesh.Scale = new GVector3(1.0f, weirThickness, 1.0f);
                ShaderMaterial? waterMat = _aqueductWaterMaterials[i];
                if (waterMat != null)
                {
                    waterMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                    waterMat.SetShaderParameter(ApparatusUniforms.Get("u_flow_speed"), Math.Clamp(node.FlowVelocityMps, 0.2f, 8.0f));
                    waterMat.SetShaderParameter(ApparatusUniforms.Get("u_silt_01"), node.DepositedSiltFraction01);
                    waterMat.SetShaderParameter(ApparatusUniforms.Get("u_cavitation_01"), node.CavitationVaporFraction01);
                }
            }

            // Crest cavitation vapor bleed / breach flood jet
            MeshInstance3D jetMesh = _aqueductJetMeshes[i]!;
            bool showJet = node.IsBreached || node.CavitationBleedRateKgPerSec > 0.04f || node.IsCavitating;
            jetMesh.Visible = showJet;
            if (showJet)
            {
                jetMesh.Position = new GVector3(
                    0.0f,
                    node.CrestLiftMeters + node.ConduitRadiusMeters + 0.18f,
                    node.SpanLengthMeters * 0.5f);

                float jetDrive = node.IsBreached
                    ? Math.Clamp(1.1f + (node.BreachFloodRateKgPerSec * 0.006f), 1.1f, 2.4f)
                    : Math.Clamp(0.55f + (node.CavitationVaporFraction01 * 0.95f), 0.45f, 1.65f);
                float pulse = 1.0f + (0.14f * MathF.Sin((simTimeSec * 9.5f) + node.NodeId));
                jetMesh.Scale = new GVector3(jetDrive * 0.72f, jetDrive * pulse, jetDrive * 0.72f);
                jetMesh.Rotation = new GVector3(0.0f, simTimeSec * 2.4f, 0.0f);

                ShaderMaterial? jetMat = _aqueductJetMaterials[i];
                if (jetMat != null)
                {
                    jetMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                    jetMat.SetShaderParameter(ApparatusUniforms.Get("u_flow_speed"), node.IsBreached ? 5.5f : 2.6f);
                    jetMat.SetShaderParameter(ApparatusUniforms.Get("u_silt_01"), node.IsBreached ? 0.35f : 0.05f);
                    jetMat.SetShaderParameter(ApparatusUniforms.Get("u_cavitation_01"), node.IsBreached ? 0.95f : node.CavitationVaporFraction01);
                }
            }

            if (refreshLabels && _aqueductLabels[i] != null)
            {
                Label3D label = _aqueductLabels[i]!;
                label.Position = new GVector3(0.0f, node.CrestLiftMeters + 1.55f, node.SpanLengthMeters * 0.5f);
                label.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "MITHRIL AQUEDUCT #{0} [{1}]\n" +
                    "Flow={2:F1} kg/s | Vel={3:F2} m/s | WeirHead={4:F2} m\n" +
                    "CrestP={5:F1} kPa | AirLock={6:P0} | Cav={7:P0} | Bleed={8}\n" +
                    "Silt={9:P0} ({10:F1}kg) | Integrity={11:P0} | Total={12:F0}kg",
                    node.NodeId,
                    node.Status,
                    node.MassFlowKgPerSec,
                    node.FlowVelocityMps,
                    node.WeirDischargeHeadMeters,
                    node.CrestAbsolutePressureKpa,
                    node.AirLockFraction01,
                    node.CavitationVaporFraction01,
                    node.RunicBleedValveOpen != 0 ? "OPEN" : "SHUT",
                    node.DepositedSiltFraction01,
                    node.EntrainedSiltKg,
                    node.ConduitIntegrity01,
                    node.TotalTransferredWaterKg);
            }
        }
    }

    /// <summary>
    /// Queues spawning a mithril aqueduct inverted U-bend siphon at the given world position.
    /// </summary>
    public void SpawnMithrilAqueductSiphon(
        SVector3 position,
        SVector3 flowDirection,
        MithrilAqueductConduitProfile profile = MithrilAqueductConduitProfile.RunicVaultedArch,
        float crestLiftMeters = MithrilAqueductSiphonEngine.DefaultCrestLiftMeters)
    {
        _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
            AqueductCommandKind.Place,
            0u,
            position,
            flowDirection,
            crestLiftMeters,
            true,
            profile));
    }

    /// <summary>
    /// Returns a detailed inspection report for a specific aqueduct siphon node (or summary when 0).
    /// </summary>
    public string InspectMithrilAqueductSiphon(uint nodeId = 0u)
    {
        MithrilAqueductSiphonSnapshot? snap = LatestMithrilAqueductSiphonSnapshot;
        if (snap == null || !snap.Initialized || snap.NodeCount == 0)
        {
            return "Mithril Aqueduct Siphons: Offline (no active conduits).";
        }

        if (nodeId == 0u)
        {
            return GetMithrilAqueductSiphonsDebugLine();
        }

        int count = Math.Min(snap.NodeCount, MithrilAqueductSiphonEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            ref readonly MithrilAqueductSiphonNode n = ref snap.Nodes[i];
            if (n.NodeId == nodeId && n.IsActive != 0)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "Aqueduct #{0} [{1}, {2}] Pos=({3:F1},{4:F1},{5:F1}) Span={6:F1}m Lift={7:F1}m | " +
                    "IntakeH={8:F2}m WeirH={9:F2}m | Flow={10:F1}kg/s ({11:F2}m/s) | " +
                    "CrestP={12:F1}kPa AirLock={13:P0} Cav={14:P0} Bleed={15} | Silt={16:P0} Integrity={17:P0} BreachVented={18:F0}kg",
                    n.NodeId,
                    n.Status,
                    n.Profile,
                    n.Position.X,
                    n.Position.Y,
                    n.Position.Z,
                    n.SpanLengthMeters,
                    n.CrestLiftMeters,
                    n.IntakeHeadMeters,
                    n.WeirDischargeHeadMeters,
                    n.MassFlowKgPerSec,
                    n.FlowVelocityMps,
                    n.CrestAbsolutePressureKpa,
                    n.AirLockFraction01,
                    n.CavitationVaporFraction01,
                    n.RunicBleedValveOpen != 0 ? "OPEN" : "SHUT",
                    n.DepositedSiltFraction01,
                    n.ConduitIntegrity01,
                    n.TotalBreachVentedKg);
            }
        }

        return $"Mithril Aqueduct #{nodeId} not found.";
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetMithrilAqueductSiphonsDebugLine()
    {
        MithrilAqueductSiphonSnapshot? snap = LatestMithrilAqueductSiphonSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Mithril Aqueduct Siphons: Offline";
        }

        CoreAqueductFrame f = snap.Frame;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Mithril Aqueducts: {0} (Flow:{1} Prime:{2} AirLock:{3} Cav:{4} Silt:{5} Breach:{6}) | " +
            "Flow: {7:F1} kg/s | CrestP: {8:F1} kPa | AirLock: {9:P0} | Cav: {10:P0} | " +
            "WeirH: {11:F2} m | Silt: {12:P0} | Total: {13:F0} kg [/aqueduct]",
            f.ActiveNodeCount,
            f.SiphoningCount,
            f.PrimingCount,
            f.AirLockedCount,
            f.CavitatingCount,
            f.SiltChokedCount,
            f.BreachFloodingCount,
            f.TotalMassFlowKgPerSec,
            f.MeanCrestPressureKpa,
            f.MeanAirLockFraction01,
            f.MeanCavitationVapor01,
            f.MeanWeirHeadMeters,
            f.MeanSiltChoke01,
            f.TotalTransferredWaterKg);
    }

    /// <summary>
    /// Handles <c>/aqueduct [status|place|inspect|prime|bleed|flush|lift|breach|repair|reset]</c>
    /// Command Chat directives for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleMithrilAqueductSiphonsCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/aqueduct" && verb != "aqueduct")
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ff]{GetMithrilAqueductSiphonsDebugLine()}[/color]");
                return true;

            case "inspect":
            {
                uint inspectId = 0u;
                if (parts.Length >= 3)
                {
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out inspectId);
                }
                _commandChat?.AddLogMessage($"[color=#9be2ff]{InspectMithrilAqueductSiphon(inspectId)}[/color]");
                return true;
            }

            case "place":
            {
                SVector3 pos = _cameraController != null
                    ? ResolveProceduralAqueductAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z + 2.5f)
                    : ResolveProceduralAqueductAnchor(_shelterCenterPos.X - 10.0f, _shelterCenterPos.Z + 8.0f);

                MithrilAqueductConduitProfile profile = parts.Length >= 3 &&
                    parts[2].Equals("deep", StringComparison.OrdinalIgnoreCase)
                    ? MithrilAqueductConduitProfile.DeepCrestSiphon
                    : MithrilAqueductConduitProfile.RunicVaultedArch;

                float lift = parts.Length >= 4 &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedLift) &&
                    float.IsFinite(parsedLift)
                    ? parsedLift
                    : MithrilAqueductSiphonEngine.DefaultCrestLiftMeters;

                SpawnMithrilAqueductSiphon(pos, SVector3.UnitX, profile, lift);
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued Mithril Aqueduct Siphon placement ({profile}, lift={lift:F1}m).[/color]");
                TriggerAlertBanner("Mithril Aqueduct Queued", 2.0f, new GColor(0.42f, 0.85f, 1.0f));
                return true;
            }

            case "prime":
            {
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint primeId) && primeId > 0u)
                {
                    _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                        AqueductCommandKind.PrimeNode, primeId, SVector3.Zero, SVector3.UnitX, 0.0f, true, MithrilAqueductConduitProfile.RunicVaultedArch));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued inverted U-bend air-lock priming for aqueduct #{primeId}.[/color]");
                }
                else
                {
                    _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                        AqueductCommandKind.PrimeAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, true, MithrilAqueductConduitProfile.RunicVaultedArch));
                    _commandChat?.AddLogMessage("[color=#88ff88]Queued inverted U-bend air-lock priming across all aqueducts.[/color]");
                }
                return true;
            }

            case "bleed":
            {
                bool open = parts.Length < 3 || !parts[2].Equals("close", StringComparison.OrdinalIgnoreCase);
                if (parts.Length >= 4 && uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint bleedId) && bleedId > 0u)
                {
                    _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                        AqueductCommandKind.SetBleedNode, bleedId, SVector3.Zero, SVector3.UnitX, 0.0f, open, MithrilAqueductConduitProfile.RunicVaultedArch));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued runic crest bleed valve {(open ? "OPEN" : "SHUT")} for aqueduct #{bleedId}.[/color]");
                }
                else
                {
                    _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                        AqueductCommandKind.SetBleedAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, open, MithrilAqueductConduitProfile.RunicVaultedArch));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued runic crest bleed valves {(open ? "OPEN" : "SHUT")} across all aqueducts.[/color]");
                }
                return true;
            }

            case "flush":
            {
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint flushId) && flushId > 0u)
                {
                    _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                        AqueductCommandKind.FlushNode, flushId, SVector3.Zero, SVector3.UnitX, 0.0f, false, MithrilAqueductConduitProfile.RunicVaultedArch));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued high-velocity silt scour flush for aqueduct #{flushId}.[/color]");
                }
                else
                {
                    _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                        AqueductCommandKind.FlushAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, false, MithrilAqueductConduitProfile.RunicVaultedArch));
                    _commandChat?.AddLogMessage("[color=#88ff88]Queued silt scour flush across all aqueducts.[/color]");
                }
                return true;
            }

            case "lift":
            {
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint liftId) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float liftMeters))
                {
                    _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                        AqueductCommandKind.SetLift, liftId, SVector3.Zero, SVector3.UnitX, liftMeters, false, MithrilAqueductConduitProfile.RunicVaultedArch));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued crest lift {liftMeters:F2}m for aqueduct #{liftId}.[/color]");
                    return true;
                }
                break;
            }

            case "breach":
            {
                uint breachId = parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint bId) && bId > 0u ? bId : 1u;
                _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                    AqueductCommandKind.TriggerBreach, breachId, SVector3.Zero, SVector3.UnitX, 0.0f, false, MithrilAqueductConduitProfile.RunicVaultedArch));
                _commandChat?.AddLogMessage($"[color=#ffaa44]Queued breach flood test on aqueduct #{breachId}.[/color]");
                return true;
            }

            case "repair":
            {
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint repId) && repId > 0u)
                {
                    _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                        AqueductCommandKind.RepairNode, repId, SVector3.Zero, SVector3.UnitX, 0.0f, false, MithrilAqueductConduitProfile.RunicVaultedArch));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued mithril weld repair for aqueduct #{repId}.[/color]");
                }
                else
                {
                    _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                        AqueductCommandKind.RepairAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, false, MithrilAqueductConduitProfile.RunicVaultedArch));
                    _commandChat?.AddLogMessage("[color=#88ff88]Queued mithril weld repair across all aqueducts.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingAqueductRequests.Enqueue(new AqueductCommandRequest(
                    AqueductCommandKind.Reset, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, false, MithrilAqueductConduitProfile.RunicVaultedArch));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued Mithril Aqueduct Siphons reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /aqueduct [status|inspect [id]|place [arch|deep] [liftM]|prime [id]|bleed [open|close] [id]|flush [id]|lift <id> <m>|breach [id]|repair [id]|reset][/color]");
        return true;
    }

    private static void ApplyAqueductCommandLocked(MithrilAqueductSiphonEngine engine, AqueductCommandRequest req)
    {
        switch (req.Kind)
        {
            case AqueductCommandKind.Place:
                engine.RegisterSiphon(
                    req.Position,
                    req.FlowDirection,
                    MithrilAqueductSiphonEngine.DefaultSpanLengthMeters,
                    req.FloatValueA,
                    MithrilAqueductSiphonEngine.DefaultConduitRadiusMeters,
                    MithrilAqueductSiphonEngine.DefaultWeirOffsetMeters,
                    req.Profile,
                    req.BoolFlag);
                break;
            case AqueductCommandKind.PrimeNode:
                engine.TryPrimeSiphon(req.NodeId);
                break;
            case AqueductCommandKind.PrimeAll:
                engine.PrimeAllSiphons();
                break;
            case AqueductCommandKind.SetBleedNode:
                engine.TrySetBleedValve(req.NodeId, req.BoolFlag);
                break;
            case AqueductCommandKind.SetBleedAll:
                engine.SetAllBleedValves(req.BoolFlag);
                break;
            case AqueductCommandKind.FlushNode:
                engine.TryFlushSilt(req.NodeId);
                break;
            case AqueductCommandKind.FlushAll:
                engine.FlushAllSilt();
                break;
            case AqueductCommandKind.SetLift:
                engine.TrySetCrestLift(req.NodeId, req.FloatValueA);
                break;
            case AqueductCommandKind.TriggerBreach:
                engine.TryTriggerBreach(req.NodeId);
                break;
            case AqueductCommandKind.RepairNode:
                engine.TryRepairSiphon(req.NodeId);
                break;
            case AqueductCommandKind.RepairAll:
                engine.RepairAllSiphons();
                break;
            case AqueductCommandKind.Reset:
                engine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralAqueductAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureAqueductVisualRoot()
    {
        if (!IsInsideTree())
        {
            return;
        }

        if (_aqueductRoot == null || !IsInstanceValid(_aqueductRoot))
        {
            _aqueductRoot = new Node3D { Name = "MithrilAqueductSiphonsRoot" };
            AddChild(_aqueductRoot);
        }

        _aqueductBleedSpireMesh ??= BuildCwAqueductBleedSpireMesh(0.14f, 0.08f, 0.52f, 8);
        _aqueductWeirSpillwayMesh ??= BuildCwAqueductWeirSpillwayMesh(1.35f, 0.72f, 1.40f);
        _aqueductCrestJetMesh ??= BuildCwAqueductCavitationJetMesh(0.18f, 0.42f, 1.15f, 10);

        _aqueductMatStoneArch ??= CreateAqueductStoneArchShaderMaterial();
        _aqueductMatWeirBasin ??= CreateAqueductStoneArchShaderMaterial();
        _aqueductMatBleedSpire ??= CreateAqueductMithrilConduitShaderMaterial();
    }

    private void EnsureAqueductSlotVisual(int idx, in MithrilAqueductSiphonNode node)
    {
        if (_aqueductNodeRoots[idx] != null && IsInstanceValid(_aqueductNodeRoots[idx]))
        {
            return;
        }

        var slotRoot = new Node3D { Name = $"MithrilAqueductSiphon_{idx}" };
        _aqueductRoot!.AddChild(slotRoot);

        _aqueductConduitMaterials[idx] ??= CreateAqueductMithrilConduitShaderMaterial();
        _aqueductWaterMaterials[idx] ??= CreateAqueductWaterJetShaderMaterial();
        _aqueductJetMaterials[idx] ??= CreateAqueductWaterJetShaderMaterial();

        var arch = new MeshInstance3D
        {
            Name = "MithrilAqueductArch",
            MaterialOverride = _aqueductMatStoneArch,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(arch);

        var conduit = new MeshInstance3D
        {
            Name = "InvertedUBendConduit",
            MaterialOverride = _aqueductConduitMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(conduit);

        var bleedSpire = new MeshInstance3D
        {
            Name = "RunicCrestBleedSpire",
            Mesh = _aqueductBleedSpireMesh,
            MaterialOverride = _aqueductMatBleedSpire,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(bleedSpire);

        var weir = new MeshInstance3D
        {
            Name = "WeirSpillway",
            Mesh = _aqueductWeirSpillwayMesh,
            MaterialOverride = _aqueductMatWeirBasin,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(weir);

        var water = new MeshInstance3D
        {
            Name = "AqueductWaterStream",
            MaterialOverride = _aqueductWaterMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        slotRoot.AddChild(water);

        var jet = new MeshInstance3D
        {
            Name = "CavitationAndBreachJet",
            Mesh = _aqueductCrestJetMesh,
            MaterialOverride = _aqueductJetMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        slotRoot.AddChild(jet);

        var label = new Label3D
        {
            Name = $"AqueductTelemetry_{idx}",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 22,
            OutlineSize = 4,
            Modulate = new GColor(0.76f, 0.94f, 1.0f)
        };
        slotRoot.AddChild(label);

        _aqueductNodeRoots[idx] = slotRoot;
        _aqueductArchMeshes[idx] = arch;
        _aqueductConduitMeshes[idx] = conduit;
        _aqueductBleedSpireMeshes[idx] = bleedSpire;
        _aqueductWeirMeshes[idx] = weir;
        _aqueductWaterMeshes[idx] = water;
        _aqueductJetMeshes[idx] = jet;
        _aqueductLabels[idx] = label;

        RebuildAqueductSlotMeshes(idx, in node);
    }

    private void RebuildAqueductSlotMeshes(int idx, in MithrilAqueductSiphonNode node)
    {
        _aqueductCachedSpan[idx] = node.SpanLengthMeters;
        _aqueductCachedLift[idx] = node.CrestLiftMeters;
        _aqueductCachedRadius[idx] = node.ConduitRadiusMeters;
        _aqueductCachedWeir[idx] = node.WeirCrestElevationOffsetMeters;

        if (_aqueductArchMeshes[idx] != null)
        {
            _aqueductArchMeshes[idx]!.Mesh = BuildCwAqueductArchMesh(
                node.SpanLengthMeters,
                node.CrestLiftMeters,
                node.WeirCrestElevationOffsetMeters);
        }

        if (_aqueductConduitMeshes[idx] != null)
        {
            _aqueductConduitMeshes[idx]!.Mesh = BuildCwInvertedUBendConduitMesh(
                node.SpanLengthMeters,
                node.CrestLiftMeters,
                node.ConduitRadiusMeters,
                node.WeirCrestElevationOffsetMeters);
        }

        if (_aqueductWaterMeshes[idx] != null)
        {
            _aqueductWaterMeshes[idx]!.Mesh = BuildCwWeirOverflowRibbonMesh(
                node.SpanLengthMeters,
                node.ConduitRadiusMeters,
                node.WeirCrestElevationOffsetMeters);
        }
    }

    // ------------------------------------------------------------------------
    // Procedural Bump-Mapping Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // ------------------------------------------------------------------------

    private static ShaderMaterial CreateAqueductStoneArchShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float ashlar_bump_h(vec2 uv) {
                        float course = smoothstep(0.04, 0.14, abs(fract(uv.y * 6.0) - 0.5));
                        float joint_x = smoothstep(0.03, 0.11, abs(fract(uv.x * 4.0 + floor(uv.y * 6.0) * 0.5) - 0.5));
                        float chisel = 0.22 * sin(uv.x * 62.83) * cos(uv.y * 54.0);
                        float grain = 0.12 * sin(uv.x * 145.0 + uv.y * 92.0);
                        return (course * joint_x * 0.68) + chisel + grain;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = ashlar_bump_h(v_uv);
                        float hx = ashlar_bump_h(v_uv + vec2(0.008, 0.0));
                        float hy = ashlar_bump_h(v_uv + vec2(0.0, 0.008));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));
                        vec3 shadow_col = COLOR.rgb * vec3(0.56, 0.58, 0.72);
                        vec3 light_col = COLOR.rgb * vec3(1.12, 1.06, 0.94);
                        ALBEDO = mix(shadow_col, light_col, smoothstep(0.12, 0.88, h0));
                        ROUGHNESS = mix(0.88, 0.62, smoothstep(0.2, 0.9, h0));
                        METALLIC = 0.08;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateAqueductMithrilConduitShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_primed_01 = 0.5;
                    uniform float u_cavitation_01 = 0.0;
                    uniform float u_silt_01 = 0.0;
                    uniform float u_integrity_01 = 1.0;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float mithril_hammer_h(vec2 uv) {
                        float band = 0.5 + 0.5 * cos(uv.x * 50.265);
                        float dimple = 0.35 * sin(uv.x * 94.0 + sin(uv.y * 28.0)) * cos(uv.y * 78.0);
                        float micro = 0.14 * sin(uv.x * 190.0) * sin(uv.y * 175.0);
                        return (band * 0.45) + dimple + micro;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = mithril_hammer_h(v_uv);
                        float hx = mithril_hammer_h(v_uv + vec2(0.006, 0.0));
                        float hy = mithril_hammer_h(v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.1)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.1));

                        vec3 base_mithril = mix(COLOR.rgb * vec3(0.55, 0.62, 0.78), COLOR.rgb * vec3(1.18, 1.16, 1.08), smoothstep(0.15, 0.85, h0));
                        vec3 silt_tint = vec3(0.46, 0.36, 0.22);
                        vec3 col = mix(base_mithril, silt_tint, clamp(u_silt_01 * 0.65, 0.0, 0.65));
                        vec3 breach_tint = vec3(0.95, 0.28, 0.14);
                        col = mix(breach_tint, col, smoothstep(0.25, 0.65, u_integrity_01));

                        float rune_pulse = 0.5 + 0.5 * sin((v_uv.x * 24.0) - (u_sim_time * 3.5));
                        vec3 rune_glow = mix(vec3(0.18, 0.72, 0.98), vec3(0.96, 0.42, 0.92), u_cavitation_01);
                        float glow_strength = (u_primed_01 * 0.38 + u_cavitation_01 * 0.75) * smoothstep(0.65, 0.98, rune_pulse);
                        if (u_integrity_01 < 0.35) {
                            glow_strength += 0.65;
                            rune_glow = breach_tint;
                        }

                        ALBEDO = col;
                        METALLIC = mix(0.84, 0.32, u_silt_01 * 0.7);
                        ROUGHNESS = mix(0.24, 0.74, clamp(u_silt_01 * 0.7 + (1.0 - u_integrity_01) * 0.4, 0.0, 1.0));
                        EMISSION = rune_glow * glow_strength;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateAqueductWaterJetShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_flow_speed = 1.5;
                    uniform float u_silt_01 = 0.0;
                    uniform float u_cavitation_01 = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float ripple_h(vec2 uv, float t, float speed) {
                        float flow = t * speed * 1.4;
                        float w1 = 0.45 * sin((uv.x * 28.0) - flow + sin(uv.y * 12.0));
                        float w2 = 0.30 * cos((uv.x * 52.0) - (flow * 1.65) - (uv.y * 22.0));
                        float froth = 0.18 * sin(uv.x * 110.0 - flow * 2.2) * cos(uv.y * 90.0);
                        return w1 + w2 + froth;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = ripple_h(v_uv, u_sim_time, u_flow_speed);
                        float hx = ripple_h(v_uv + vec2(0.008, 0.0), u_sim_time, u_flow_speed);
                        float hy = ripple_h(v_uv + vec2(0.0, 0.008), u_sim_time, u_flow_speed);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 deep_water = vec3(0.10, 0.42, 0.68);
                        vec3 crest_foam = vec3(0.78, 0.94, 1.00);
                        vec3 silt_mud = vec3(0.45, 0.37, 0.24);
                        vec3 base_col = mix(deep_water, silt_mud, clamp(u_silt_01 * 0.72, 0.0, 0.72));
                        float foam_mask = smoothstep(0.25, 0.85, (h0 * 0.5 + 0.5) + (u_cavitation_01 * 0.45));
                        ALBEDO = mix(base_col, crest_foam, foam_mask);
                        ROUGHNESS = mix(0.12, 0.42, foam_mask);
                        METALLIC = 0.06;
                        EMISSION = crest_foam * (0.22 + (u_cavitation_01 * 0.65) + (foam_mask * 0.25));
                    }
                    """
            }
        };
    }

    // ------------------------------------------------------------------------
    // Strict Godot CW-Wound Procedural ArrayMesh Builders (Zero Primitives)
    // ------------------------------------------------------------------------

    private static void AddAqueductCwTriangle(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 outwardNormal,
        GColor color,
        GVector2 uv0,
        GVector2 uv1,
        GVector2 uv2)
    {
        GVector3 n = outwardNormal.LengthSquared() > 1e-6f ? outwardNormal.Normalized() : GVector3.Up;
        if ((v1 - v0).Cross(v2 - v0).Dot(n) < 0.0f)
        {
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv0); st.AddVertex(v0);
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv1); st.AddVertex(v1);
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv2); st.AddVertex(v2);
        }
        else
        {
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv0); st.AddVertex(v0);
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv2); st.AddVertex(v2);
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv1); st.AddVertex(v1);
        }
    }

    private static void AddAqueductCwQuad(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 v3,
        GVector3 outwardNormal,
        GColor color,
        GVector2 uv0,
        GVector2 uv1,
        GVector2 uv2,
        GVector2 uv3)
    {
        AddAqueductCwTriangle(st, v0, v1, v2, outwardNormal, color, uv0, uv1, uv2);
        AddAqueductCwTriangle(st, v0, v2, v3, outwardNormal, color, uv0, uv2, uv3);
    }

    private static void AddAqueductCwBox(
        SurfaceTool st,
        GVector3 center,
        GVector3 halfExtents,
        GColor color,
        float uvScale = 1.0f)
    {
        float hx = halfExtents.X;
        float hy = halfExtents.Y;
        float hz = halfExtents.Z;

        var p000 = center + new GVector3(-hx, -hy, -hz);
        var p100 = center + new GVector3(hx, -hy, -hz);
        var p110 = center + new GVector3(hx, hy, -hz);
        var p010 = center + new GVector3(-hx, hy, -hz);
        var p001 = center + new GVector3(-hx, -hy, hz);
        var p101 = center + new GVector3(hx, -hy, hz);
        var p111 = center + new GVector3(hx, hy, hz);
        var p011 = center + new GVector3(-hx, hy, hz);

        GVector2 u0 = new(0.0f, 0.0f);
        GVector2 u1 = new(uvScale, 0.0f);
        GVector2 u2 = new(uvScale, uvScale);
        GVector2 u3 = new(0.0f, uvScale);

        AddAqueductCwQuad(st, p010, p110, p111, p011, GVector3.Up, color, u0, u1, u2, u3);
        AddAqueductCwQuad(st, p000, p001, p101, p100, GVector3.Down, color, u0, u1, u2, u3);
        AddAqueductCwQuad(st, p001, p011, p111, p101, GVector3.Back, color, u0, u1, u2, u3);
        AddAqueductCwQuad(st, p100, p110, p010, p000, GVector3.Forward, color, u0, u1, u2, u3);
        AddAqueductCwQuad(st, p000, p010, p011, p001, GVector3.Left, color, u0, u1, u2, u3);
        AddAqueductCwQuad(st, p101, p111, p110, p100, GVector3.Right, color, u0, u1, u2, u3);
    }

    private static ArrayMesh BuildCwAqueductArchMesh(float spanLength, float crestLift, float weirOffset)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var stonePierColor = new GColor(0.38f, 0.40f, 0.45f);
        var stoneArchColor = new GColor(0.46f, 0.48f, 0.54f);
        var keystoneColor = new GColor(0.60f, 0.66f, 0.74f);

        // Intake and outfall stone masonry piers
        float intakePierH = MathF.Max(0.8f, crestLift * 0.55f);
        AddAqueductCwBox(st, new GVector3(0.0f, (intakePierH * 0.5f) - 0.3f, 0.0f), new GVector3(0.55f, intakePierH * 0.5f, 0.55f), stonePierColor);

        float outfallPierH = MathF.Max(0.8f, (crestLift - weirOffset) * 0.52f);
        AddAqueductCwBox(st, new GVector3(0.0f, weirOffset + (outfallPierH * 0.5f) - 0.35f, spanLength), new GVector3(0.58f, outfallPierH * 0.5f, 0.55f), stonePierColor);

        // Vaulted aqueduct arch segments supporting the inverted U-bend conduit
        const int segments = 10;
        float halfWidth = 0.44f;
        float archThickness = 0.28f;

        for (int s = 0; s < segments; s++)
        {
            float t0 = s / (float)segments;
            float t1 = (s + 1) / (float)segments;
            float z0 = t0 * spanLength;
            float z1 = t1 * spanLength;

            float y0 = EvaluateArchHeight(t0, crestLift, weirOffset) - 0.24f;
            float y1 = EvaluateArchHeight(t1, crestLift, weirOffset) - 0.24f;

            GColor segColor = (s == 4 || s == 5) ? keystoneColor : stoneArchColor;

            var bl0 = new GVector3(-halfWidth, y0 - archThickness, z0);
            var br0 = new GVector3(halfWidth, y0 - archThickness, z0);
            var tl0 = new GVector3(-halfWidth, y0, z0);
            var tr0 = new GVector3(halfWidth, y0, z0);

            var bl1 = new GVector3(-halfWidth, y1 - archThickness, z1);
            var br1 = new GVector3(halfWidth, y1 - archThickness, z1);
            var tl1 = new GVector3(-halfWidth, y1, z1);
            var tr1 = new GVector3(halfWidth, y1, z1);

            GVector2 u00 = new(t0, 0.0f);
            GVector2 u10 = new(t1, 0.0f);
            GVector2 u11 = new(t1, 1.0f);
            GVector2 u01 = new(t0, 1.0f);

            AddAqueductCwQuad(st, tl0, tr0, tr1, tl1, GVector3.Up, segColor, u00, u01, u11, u10);
            AddAqueductCwQuad(st, bl1, br1, br0, bl0, GVector3.Down, segColor, u10, u11, u01, u00);
            AddAqueductCwQuad(st, bl0, tl0, tl1, bl1, GVector3.Left, segColor, u00, u01, u11, u10);
            AddAqueductCwQuad(st, br1, tr1, tr0, br0, GVector3.Right, segColor, u10, u11, u01, u00);

            if (s == 0)
            {
                AddAqueductCwQuad(st, br0, tr0, tl0, bl0, GVector3.Forward, segColor, u00, u01, u11, u10);
            }
            if (s == segments - 1)
            {
                AddAqueductCwQuad(st, bl1, tl1, tr1, br1, GVector3.Back, segColor, u00, u01, u11, u10);
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwInvertedUBendConduitMesh(
        float spanLength,
        float crestLift,
        float conduitRadius,
        float weirOffset)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int pathSteps = 12;
        const int radialSides = 8;
        var mithrilColor = new GColor(0.72f, 0.80f, 0.88f);
        float pipeR = MathF.Max(0.14f, conduitRadius);

        for (int p = 0; p < pathSteps; p++)
        {
            float t0 = p / (float)pathSteps;
            float t1 = (p + 1) / (float)pathSteps;

            GVector3 c0 = EvaluateConduitCenterline(t0, spanLength, crestLift, weirOffset);
            GVector3 c1 = EvaluateConduitCenterline(t1, spanLength, crestLift, weirOffset);
            GVector3 tangent = (c1 - c0).Normalized();
            GVector3 right = GVector3.Right;
            GVector3 upN = right.Cross(tangent).Normalized();

            for (int r = 0; r < radialSides; r++)
            {
                float a0 = (r / (float)radialSides) * MathF.Tau;
                float a1 = ((r + 1) / (float)radialSides) * MathF.Tau;

                GVector3 offset0 = (right * MathF.Cos(a0) + upN * MathF.Sin(a0)) * pipeR;
                GVector3 offset1 = (right * MathF.Cos(a1) + upN * MathF.Sin(a1)) * pipeR;

                var v00 = c0 + offset0;
                var v01 = c0 + offset1;
                var v10 = c1 + offset0;
                var v11 = c1 + offset1;

                GVector3 sideN = (offset0 + offset1).Normalized();
                float vr0 = r / (float)radialSides;
                float vr1 = (r + 1) / (float)radialSides;

                AddAqueductCwQuad(
                    st,
                    v00, v10, v11, v01,
                    sideN,
                    mithrilColor,
                    new GVector2(t0, vr0),
                    new GVector2(t1, vr0),
                    new GVector2(t1, vr1),
                    new GVector2(t0, vr1));

                if (p == 0)
                {
                    AddAqueductCwTriangle(
                        st,
                        c0, v01, v00,
                        -tangent,
                        mithrilColor,
                        new GVector2(0.0f, 0.5f),
                        new GVector2(0.0f, vr1),
                        new GVector2(0.0f, vr0));
                }

                if (p == pathSteps - 1)
                {
                    AddAqueductCwTriangle(
                        st,
                        c1, v10, v11,
                        tangent,
                        mithrilColor,
                        new GVector2(1.0f, 0.5f),
                        new GVector2(1.0f, vr0),
                        new GVector2(1.0f, vr1));
                }
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwAqueductBleedSpireMesh(float baseRadius, float topRadius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var spireCol = new GColor(0.76f, 0.86f, 0.96f);
        var bottomCenter = GVector3.Zero;
        var topCenter = new GVector3(0.0f, height, 0.0f);

        for (int i = 0; i < segments; i++)
        {
            float u0 = i / (float)segments;
            float u1 = (i + 1) / (float)segments;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;

            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var b0 = new GVector3(c0 * baseRadius, 0.0f, s0 * baseRadius);
            var b1 = new GVector3(c1 * baseRadius, 0.0f, s1 * baseRadius);
            var t0 = new GVector3(c0 * topRadius, height, s0 * topRadius);
            var t1 = new GVector3(c1 * topRadius, height, s1 * topRadius);

            GVector3 sideN = new GVector3(c0 + c1, 0.25f, s0 + s1).Normalized();
            AddAqueductCwQuad(st, b0, t0, t1, b1, sideN, spireCol, new GVector2(u0, 0.0f), new GVector2(u0, 1.0f), new GVector2(u1, 1.0f), new GVector2(u1, 0.0f));
            AddAqueductCwTriangle(st, topCenter, t0, t1, GVector3.Up, spireCol, new GVector2(0.5f, 0.5f), new GVector2(u0, 1.0f), new GVector2(u1, 1.0f));
            AddAqueductCwTriangle(st, bottomCenter, b1, b0, GVector3.Down, spireCol, new GVector2(0.5f, 0.5f), new GVector2(u1, 0.0f), new GVector2(u0, 0.0f));
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwAqueductWeirSpillwayMesh(float width, float height, float length)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var basinCol = new GColor(0.36f, 0.39f, 0.44f);
        var crestLipCol = new GColor(0.58f, 0.65f, 0.72f);

        float hw = width * 0.5f;
        float wallT = 0.14f;

        // Receiving stilling floor slab
        AddAqueductCwBox(st, new GVector3(0.0f, -0.10f, length * 0.35f), new GVector3(hw, 0.10f, length * 0.55f), basinCol);
        // Left & right wingwalls
        AddAqueductCwBox(st, new GVector3(-hw + (wallT * 0.5f), height * 0.35f, length * 0.35f), new GVector3(wallT * 0.5f, height * 0.35f, length * 0.55f), basinCol);
        AddAqueductCwBox(st, new GVector3(hw - (wallT * 0.5f), height * 0.35f, length * 0.35f), new GVector3(wallT * 0.5f, height * 0.35f, length * 0.55f), basinCol);
        // Broad-crested mithril-capped weir sill
        AddAqueductCwBox(st, new GVector3(0.0f, height * 0.28f, length * 0.72f), new GVector3(hw - wallT, height * 0.28f, 0.18f), crestLipCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwWeirOverflowRibbonMesh(float spanLength, float conduitRadius, float weirOffset)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var waterCol = new GColor(0.32f, 0.74f, 0.94f);
        float halfW = MathF.Max(0.22f, conduitRadius * 1.45f);
        float zStart = spanLength - 0.15f;
        float zCrest = spanLength + 0.98f;
        float zSplash = spanLength + 1.45f;

        float yTop = weirOffset + 0.44f;
        float yMid = weirOffset + 0.32f;
        float yBot = weirOffset - 0.12f;

        // Top sheet over weir lip
        AddAqueductCwQuad(
            st,
            new GVector3(-halfW, yTop, zStart),
            new GVector3(halfW, yTop, zStart),
            new GVector3(halfW, yMid, zCrest),
            new GVector3(-halfW, yMid, zCrest),
            GVector3.Up,
            waterCol,
            new GVector2(0.0f, 0.0f),
            new GVector2(0.0f, 1.0f),
            new GVector2(0.6f, 1.0f),
            new GVector2(0.6f, 0.0f));

        // Plunging waterfall nappe
        AddAqueductCwQuad(
            st,
            new GVector3(-halfW, yMid, zCrest),
            new GVector3(halfW, yMid, zCrest),
            new GVector3(halfW, yBot, zSplash),
            new GVector3(-halfW, yBot, zSplash),
            new GVector3(0.0f, 0.45f, 0.89f),
            waterCol,
            new GVector2(0.6f, 0.0f),
            new GVector2(0.6f, 1.0f),
            new GVector2(1.0f, 1.0f),
            new GVector2(1.0f, 0.0f));

        return st.Commit();
    }

    private static ArrayMesh BuildCwAqueductCavitationJetMesh(float innerRadius, float outerRadius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var jetCol = new GColor(0.75f, 0.94f, 1.0f);
        var baseCenter = GVector3.Zero;
        var tipCenter = new GVector3(0.0f, height, 0.0f);

        for (int i = 0; i < segments; i++)
        {
            float u0 = i / (float)segments;
            float u1 = (i + 1) / (float)segments;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var b0 = new GVector3(c0 * innerRadius, 0.0f, s0 * innerRadius);
            var b1 = new GVector3(c1 * innerRadius, 0.0f, s1 * innerRadius);
            var t0 = new GVector3(c0 * outerRadius, height, s0 * outerRadius);
            var t1 = new GVector3(c1 * outerRadius, height, s1 * outerRadius);

            GVector3 outN = new GVector3(c0 + c1, 0.15f, s0 + s1).Normalized();
            AddAqueductCwQuad(st, b0, t0, t1, b1, outN, jetCol, new GVector2(u0, 0.0f), new GVector2(u0, 1.0f), new GVector2(u1, 1.0f), new GVector2(u1, 0.0f));
            AddAqueductCwTriangle(st, tipCenter, t0, t1, GVector3.Up, jetCol, new GVector2(0.5f, 0.5f), new GVector2(u0, 1.0f), new GVector2(u1, 1.0f));
            AddAqueductCwTriangle(st, baseCenter, b1, b0, GVector3.Down, jetCol, new GVector2(0.5f, 0.5f), new GVector2(u1, 0.0f), new GVector2(u0, 0.0f));
        }

        return st.Commit();
    }

    private static float EvaluateArchHeight(float t, float crestLift, float weirOffset)
    {
        float clampedT = Math.Clamp(t, 0.0f, 1.0f);
        float parabola = 4.0f * clampedT * (1.0f - clampedT);
        float baseline = weirOffset * clampedT;
        return baseline + (crestLift * parabola);
    }

    private static GVector3 EvaluateConduitCenterline(float t, float spanLength, float crestLift, float weirOffset)
    {
        float clampedT = Math.Clamp(t, 0.0f, 1.0f);
        float z = clampedT * spanLength;
        float baseElevation = 0.25f * (1.0f - clampedT) + (weirOffset + 0.35f) * clampedT;
        float archRise = MathF.Sin(clampedT * MathF.PI) * crestLift;
        return new GVector3(0.0f, baseElevation + archRise, z);
    }
}
