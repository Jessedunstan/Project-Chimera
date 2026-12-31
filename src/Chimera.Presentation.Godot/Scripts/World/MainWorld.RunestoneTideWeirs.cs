using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using CoreTideWeirFrame = Chimera.Core.Physics.RunestoneTideWeirSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="RunestoneTideWeirEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders procedural CW-wound
/// <see cref="ArrayMesh"/> notched basalt tide weirs, carved runestone hydro-glyph steles,
/// counterweighted bronze flood-gate leaves, overshot sluice-hammer waterwheels, foaming Torricelli
/// spillway cascades, and upstream silt-bed banks (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>,
/// multi-octave procedural bump-mapping shaders, <see cref="GeometryInstance3D.ShadowCastingSetting.On"/>,
/// zero BoxMesh/SphereMesh/CylinderMesh), displays per-weir <see cref="Label3D"/> telemetry,
/// exposes an F3 debug line, and handles
/// <c>/tideweir [status|inspect|place|gate|hammer|scour|inflow|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum TideWeirCommandKind : byte
    {
        Place = 0,
        SetGateNode = 1,
        SetGateAll = 2,
        TriggerHammerNode = 3,
        TriggerHammerAll = 4,
        SetAutoHammerNode = 5,
        SetAutoHammerAll = 6,
        ClearSiltNode = 7,
        ClearSiltAll = 8,
        AddInflowNode = 9,
        AddInflowAll = 10,
        Reset = 11
    }

    private readonly record struct TideWeirCommandRequest(
        TideWeirCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 FlowDirection,
        float FloatValue,
        bool BoolFlag,
        RunestoneWeirKind WeirKind);

    private readonly object _tideWeirLock = new();
    private RunestoneTideWeirEngine? _tideWeirEngine;
    private DoubleBufferedSnapshot<RunestoneTideWeirSnapshot>? _tideWeirSnapshotBuffer;
    private readonly ConcurrentQueue<TideWeirCommandRequest> _pendingTideWeirRequests = new();
    private bool _tideWeirsInitialized;

    private Node3D? _tideWeirsRoot;
    private ShaderMaterial? _tideWeirMatBasalt;
    private readonly ShaderMaterial?[] _tideWeirBasaltMaterials = new ShaderMaterial?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly ShaderMaterial?[] _tideWeirGlyphMaterials = new ShaderMaterial?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly ShaderMaterial?[] _tideWeirBronzeMaterials = new ShaderMaterial?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly ShaderMaterial?[] _tideWeirWaterMaterials = new ShaderMaterial?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly ShaderMaterial?[] _tideWeirSiltMaterials = new ShaderMaterial?[RunestoneTideWeirEngine.MaxWeirs];

    private readonly Node3D?[] _tideWeirNodeRoots = new Node3D?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly MeshInstance3D?[] _tideWeirBasaltMeshes = new MeshInstance3D?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly MeshInstance3D?[] _tideWeirGlyphMeshes = new MeshInstance3D?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly MeshInstance3D?[] _tideWeirGateLeafMeshes = new MeshInstance3D?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly MeshInstance3D?[] _tideWeirCounterweightMeshes = new MeshInstance3D?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly MeshInstance3D?[] _tideWeirHammerWheelMeshes = new MeshInstance3D?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly MeshInstance3D?[] _tideWeirUpstreamPoolMeshes = new MeshInstance3D?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly MeshInstance3D?[] _tideWeirSpillwayMeshes = new MeshInstance3D?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly MeshInstance3D?[] _tideWeirSiltBedMeshes = new MeshInstance3D?[RunestoneTideWeirEngine.MaxWeirs];
    private readonly Label3D?[] _tideWeirLabels = new Label3D?[RunestoneTideWeirEngine.MaxWeirs];

    private readonly float[] _tideWeirCachedWidth = new float[RunestoneTideWeirEngine.MaxWeirs];
    private readonly float[] _tideWeirCachedNotch = new float[RunestoneTideWeirEngine.MaxWeirs];
    private readonly float[] _tideWeirCachedElev = new float[RunestoneTideWeirEngine.MaxWeirs];
    private readonly RunestoneWeirKind[] _tideWeirCachedKind = new RunestoneWeirKind[RunestoneTideWeirEngine.MaxWeirs];
    private ulong _lastTideWeirLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for runestone tide weirs.</summary>
    public DoubleBufferedSnapshot<RunestoneTideWeirSnapshot>? RunestoneTideWeirSnapshotBuffer =>
        _tideWeirSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the runestone tide weir network.</summary>
    public RunestoneTideWeirSnapshot? LatestRunestoneTideWeirSnapshot =>
        _tideWeirSnapshotBuffer?.Current;

    /// <summary>
    /// Initializes the Runestone Tide Weir, Abyssal Flood-Gate, and Sluice-Hammer Spillway network
    /// on procedural terrain near the shelter and publishes the baseline <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void InitRunestoneTideWeirs()
    {
        SVector3 anchorA = ResolveProceduralTideWeirAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z + 14.0f);
        SVector3 anchorB = ResolveProceduralTideWeirAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z + 22.0f);

        SeedTideWeirSiteVoxels(anchorA, SVector3.UnitZ);
        SeedTideWeirSiteVoxels(anchorB, SVector3.UnitX);

        lock (_tideWeirLock)
        {
            _tideWeirEngine ??= new RunestoneTideWeirEngine();
            _tideWeirEngine.Reset();
            _tideWeirEngine.AttachFluxBus(_causalFluxBus);
            _tideWeirEngine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _tideWeirEngine.RegisterWeir(
                anchorA,
                SVector3.UnitZ,
                kind: RunestoneWeirKind.AbyssalFloodGate,
                crestWidthMeters: 4.40f,
                notchWidthMeters: 1.75f,
                crestElevationMeters: 1.75f,
                initialGateAperture01: 0.32f,
                cisternCapacityM3: 72.0f,
                initialUpstreamHeadMeters: 2.15f,
                autoSluiceHammer: true);

            _tideWeirEngine.RegisterWeir(
                anchorB,
                SVector3.UnitX,
                kind: RunestoneWeirKind.SluiceHammerSpillway,
                crestWidthMeters: 4.80f,
                notchWidthMeters: 1.90f,
                crestElevationMeters: 1.90f,
                initialGateAperture01: 0.20f,
                cisternCapacityM3: 88.0f,
                initialUpstreamHeadMeters: 2.35f,
                autoSluiceHammer: true);

            _tideWeirEngine.UpdateSimulation(
                0UL,
                RunestoneTideWeirEngine.FixedDeltaTime,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _tideWeirSnapshotBuffer = _tideWeirEngine.SnapshotBuffer;
            _tideWeirsInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureTideWeirVisualRoot();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureTideWeirVisualRoot).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook: drains queued Command Chat requests, steps
    /// <see cref="RunestoneTideWeirEngine"/> against <see cref="VoxelWorld"/>,
    /// <see cref="DfPressurizedHydrologyEngine"/>, and <see cref="Chimera.Core.Simulation.CausalFluxBus"/>,
    /// and publishes the lock-free <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepRunestoneTideWeirsInWorker(ulong microTick)
    {
        lock (_tideWeirLock)
        {
            if (!_tideWeirsInitialized || _tideWeirEngine == null)
            {
                InitRunestoneTideWeirs();
            }

            RunestoneTideWeirEngine engine = _tideWeirEngine!;
            engine.AttachFluxBus(_causalFluxBus);
            engine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            while (_pendingTideWeirRequests.TryDequeue(out TideWeirCommandRequest req))
            {
                ApplyTideWeirCommandLocked(engine, req);
            }

            engine.UpdateSimulation(
                microTick,
                RunestoneTideWeirEngine.FixedDeltaTime,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _tideWeirSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook: consumes <see cref="DoubleBufferedSnapshot{T}"/> to animate
    /// notched basalt tide weirs, counterweighted bronze flood-gate leaves, sluice-hammer waterwheels,
    /// foaming Torricelli spillway cascades, upstream cistern pools, silt beds, and <see cref="Label3D"/> telemetry.
    /// </summary>
    public void RenderRunestoneTideWeirs()
    {
        RunestoneTideWeirSnapshot? snap = _tideWeirSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureTideWeirVisualRoot();
        if (_tideWeirsRoot == null)
        {
            return;
        }

        bool anyVisible = snap.WeirCount > 0 && !_isPaused;
        _tideWeirsRoot.Visible = anyVisible;
        if (!anyVisible)
        {
            return;
        }

        float simTimeSec = snap.Frame.MicroTickIndex * RunestoneTideWeirEngine.FixedDeltaTime;
        ulong labelBucket = snap.Frame.MicroTickIndex / 15UL;
        bool refreshLabels = _lastTideWeirLabelRefreshTick == ulong.MaxValue ||
                             _lastTideWeirLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastTideWeirLabelRefreshTick = labelBucket;
        }

        for (int i = 0; i < RunestoneTideWeirEngine.MaxWeirs; i++)
        {
            bool active = i < snap.WeirCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_tideWeirNodeRoots[i] != null)
                {
                    _tideWeirNodeRoots[i]!.Visible = false;
                }
                continue;
            }

            ref readonly RunestoneTideWeirNode node = ref snap.Nodes[i];
            EnsureTideWeirSlotVisual(i, in node);

            Node3D nodeRoot = _tideWeirNodeRoots[i]!;
            nodeRoot.Visible = true;
            nodeRoot.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            float yaw = MathF.Atan2(node.FlowDirection.X, node.FlowDirection.Z);
            nodeRoot.Rotation = new GVector3(0.0f, yaw, 0.0f);

            if (MathF.Abs(_tideWeirCachedWidth[i] - node.CrestWidthMeters) > 0.05f ||
                MathF.Abs(_tideWeirCachedNotch[i] - node.NotchWidthMeters) > 0.05f ||
                MathF.Abs(_tideWeirCachedElev[i] - node.CrestElevationMeters) > 0.05f ||
                _tideWeirCachedKind[i] != node.Kind)
            {
                RebuildTideWeirSlotMeshes(i, in node);
            }

            // Counterweighted flood-gate leaf lifts vertically with FloodGateAperture01
            MeshInstance3D gateLeaf = _tideWeirGateLeafMeshes[i]!;
            float maxGateLift = MathF.Max(0.45f, node.CrestElevationMeters * 0.65f);
            gateLeaf.Position = new GVector3(0.0f, node.FloodGateAperture01 * maxGateLift, 0.0f);

            // Counterweight bronze lever beam pivots around overhead gantry axle
            MeshInstance3D counterweightArm = _tideWeirCounterweightMeshes[i]!;
            float axleY = node.CrestElevationMeters + (node.Kind == RunestoneWeirKind.AbyssalFloodGate ? 1.25f : 0.90f);
            counterweightArm.Position = new GVector3(0.0f, axleY, 0.0f);
            counterweightArm.Rotation = new GVector3(node.CounterweightAngleRad, 0.0f, 0.0f);

            // Sluice-hammer waterwheel spins faster during high discharge and kicks on hammer surge
            MeshInstance3D hammerWheel = _tideWeirHammerWheelMeshes[i]!;
            float wheelY = MathF.Max(0.55f, node.CrestElevationMeters * 0.55f);
            hammerWheel.Position = new GVector3(0.0f, wheelY, 0.95f);
            float wheelSpin = (simTimeSec * (0.45f + node.SpillwayVelocityMps * 0.32f)) +
                              (node.SluiceHammerCharge01 * MathF.Tau);
            hammerWheel.Rotation = new GVector3(wheelSpin, 0.0f, 0.0f);

            // Upstream reservoir pool level tracks UpstreamHeadMeters
            MeshInstance3D upstreamPool = _tideWeirUpstreamPoolMeshes[i]!;
            upstreamPool.Visible = node.UpstreamHeadMeters > 0.04f;
            if (upstreamPool.Visible)
            {
                float poolY = Math.Clamp(node.UpstreamHeadMeters * 0.52f, 0.06f, node.CrestElevationMeters + 0.65f);
                upstreamPool.Position = new GVector3(0.0f, poolY, 0.0f);
            }

            // Foaming Torricelli spillway chute scales with discharge & sluice-hammer surge
            MeshInstance3D spillwayMesh = _tideWeirSpillwayMeshes[i]!;
            bool showSpillway = node.TorricelliDischargeM3PerSec > 0.03f;
            spillwayMesh.Visible = showSpillway;
            if (showSpillway)
            {
                float surgeScale = 1.0f + Math.Clamp(node.SluiceHammerImpulseKPa * 0.008f, 0.0f, 0.55f);
                float flowScale = Math.Clamp(0.65f + (node.TorricelliDischargeM3PerSec * 0.14f), 0.65f, 1.55f);
                spillwayMesh.Scale = new GVector3(flowScale, 1.0f, surgeScale);
            }

            // Silt-bed accretion mound behind the weir crest thickens with SiltCrestAccumulation01
            MeshInstance3D siltBed = _tideWeirSiltBedMeshes[i]!;
            siltBed.Visible = node.SiltCrestAccumulation01 > 0.03f;
            if (siltBed.Visible)
            {
                float siltScaleY = Math.Clamp(0.25f + (node.SiltCrestAccumulation01 * 2.1f), 0.25f, 2.35f);
                siltBed.Scale = new GVector3(1.0f, siltScaleY, 1.0f);
            }

            // Update procedural bump shaders
            float discharge01 = Math.Clamp(node.TorricelliDischargeM3PerSec / 6.0f, 0.0f, 1.0f);
            float surge01 = Math.Clamp(node.SluiceHammerImpulseKPa / RunestoneTideWeirEngine.SluiceHammerPeakImpulseKPa, 0.0f, 1.0f);
            float strain01 = Math.Clamp(node.StructuralLoadRatio01, 0.0f, 1.0f);

            ShaderMaterial? basaltMat = _tideWeirBasaltMaterials[i];
            if (basaltMat != null)
            {
                basaltMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                basaltMat.SetShaderParameter(ApparatusUniforms.Get("u_strain_01"), strain01);
                basaltMat.SetShaderParameter(ApparatusUniforms.Get("u_silt_01"), node.SiltCrestAccumulation01);
            }

            ShaderMaterial? glyphMat = _tideWeirGlyphMaterials[i];
            if (glyphMat != null)
            {
                glyphMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                glyphMat.SetShaderParameter(ApparatusUniforms.Get("u_rune_glow_01"), Math.Clamp(0.25f + (discharge01 * 0.55f) + (node.SluiceHammerCharge01 * 0.35f), 0.20f, 1.0f));
                glyphMat.SetShaderParameter(ApparatusUniforms.Get("u_surge_01"), surge01);
            }

            ShaderMaterial? bronzeMat = _tideWeirBronzeMaterials[i];
            if (bronzeMat != null)
            {
                bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_surge_01"), surge01);
            }

            ShaderMaterial? waterMat = _tideWeirWaterMaterials[i];
            if (waterMat != null)
            {
                waterMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                waterMat.SetShaderParameter(ApparatusUniforms.Get("u_discharge_01"), discharge01);
                waterMat.SetShaderParameter(ApparatusUniforms.Get("u_surge_01"), surge01);
            }

            ShaderMaterial? siltMat = _tideWeirSiltMaterials[i];
            if (siltMat != null)
            {
                siltMat.SetShaderParameter(ApparatusUniforms.Get("u_silt_01"), node.SiltCrestAccumulation01);
            }

            if (refreshLabels && _tideWeirLabels[i] != null)
            {
                Label3D label = _tideWeirLabels[i]!;
                label.Position = new GVector3(0.0f, node.CrestElevationMeters + 2.15f, 0.0f);
                label.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "RUNESTONE TIDE WEIR #{0} [{1}]\n" +
                    "Head={2:F2} m (Crest={3:F2} m) | Discharge={4:F2} m3/s | Vel={5:F1} m/s\n" +
                    "Flood-Gate={6:P0} | Hammer={7:P0} (Strikes:{8}) | Surge={9:F1} kPa\n" +
                    "Silt={10:P0} (Scour={11:F2} kg/s) | Load={12:F1}/{13:F0} kPa | Cistern={14:P0}",
                    node.NodeId,
                    node.Status,
                    node.UpstreamHeadMeters,
                    node.CrestElevationMeters,
                    node.TorricelliDischargeM3PerSec,
                    node.SpillwayVelocityMps,
                    node.FloodGateAperture01,
                    node.SluiceHammerCharge01,
                    node.SluiceHammerStrikeCount,
                    node.SluiceHammerImpulseKPa,
                    node.SiltCrestAccumulation01,
                    node.SiltScourRateKgPerSec,
                    node.HydrostaticLoadKPa,
                    node.BasaltShearCapacityKPa,
                    node.CisternFill01);
            }
        }
    }

    /// <summary>
    /// Queues spawning a runestone tide weir at the given world position.
    /// </summary>
    public void SpawnRunestoneTideWeir(
        SVector3 position,
        SVector3 flowDirection,
        RunestoneWeirKind kind = RunestoneWeirKind.NotchedBasaltCrest,
        float crestWidthMeters = RunestoneTideWeirEngine.DefaultCrestWidthMeters)
    {
        SeedTideWeirSiteVoxels(position, flowDirection);
        _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
            TideWeirCommandKind.Place,
            0u,
            position,
            flowDirection,
            crestWidthMeters,
            true,
            kind));
    }

    /// <summary>
    /// Returns a detailed inspection report for a specific runestone tide weir (or summary when 0).
    /// </summary>
    public string InspectRunestoneTideWeir(uint nodeId = 0u)
    {
        RunestoneTideWeirSnapshot? snap = LatestRunestoneTideWeirSnapshot;
        if (snap == null || !snap.Initialized || snap.WeirCount == 0)
        {
            return "Runestone Tide Weirs: Offline (no active weirs).";
        }

        if (nodeId == 0u)
        {
            return BuildRunestoneTideWeirsDebugLine();
        }

        int count = Math.Min(snap.WeirCount, RunestoneTideWeirEngine.MaxWeirs);
        for (int i = 0; i < count; i++)
        {
            ref readonly RunestoneTideWeirNode n = ref snap.Nodes[i];
            if (n.NodeId == nodeId && n.IsActive != 0)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "RunestoneTideWeir #{0} [{1}, {2}] Pos=({3:F1},{4:F1},{5:F1}) Width={6:F2}m (Notch={7:F2}m) | " +
                    "Head={8:F2}m Overtop={9:F2}m Q={10:F2}m3/s Vel={11:F2}m/s | Gate={12:P0} | " +
                    "HammerCharge={13:P0} Surge={14:F1}kPa Strikes={15} | Silt={16:P0} Scour={17:F2}kg/s TotalScoured={18:F1}kg | " +
                    "Load={19:F1}/{20:F0}kPa Cistern={21:F1}/{22:F0}m3",
                    n.NodeId,
                    n.Status,
                    n.Kind,
                    n.Position.X,
                    n.Position.Y,
                    n.Position.Z,
                    n.CrestWidthMeters,
                    n.NotchWidthMeters,
                    n.UpstreamHeadMeters,
                    n.OvertoppingHeadMeters,
                    n.TorricelliDischargeM3PerSec,
                    n.SpillwayVelocityMps,
                    n.FloodGateAperture01,
                    n.SluiceHammerCharge01,
                    n.SluiceHammerImpulseKPa,
                    n.SluiceHammerStrikeCount,
                    n.SiltCrestAccumulation01,
                    n.SiltScourRateKgPerSec,
                    n.TotalSiltScouredKg,
                    n.HydrostaticLoadKPa,
                    n.BasaltShearCapacityKPa,
                    n.CisternReserveM3,
                    n.CisternCapacityM3);
            }
        }

        return $"Runestone Tide Weir #{nodeId} not found.";
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string BuildRunestoneTideWeirsDebugLine()
    {
        RunestoneTideWeirSnapshot? snap = LatestRunestoneTideWeirSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Runestone Tide Weirs: Offline";
        }

        CoreTideWeirFrame f = snap.Frame;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Runestone Tide Weirs: {0} (Pond:{1} Crest:{2} Gate:{3} Surge:{4} Silt:{5} Strain:{6}) | " +
            "Q={7:F2} m3/s | Head={8:F2} m | Gate={9:P0} | Silt={10:P0} (Scour={11:F2} kg/s) | " +
            "Strikes={12} | MaxLoad={13:F1} kPa [/tideweir]",
            f.ActiveWeirCount,
            f.PondingCount,
            f.CrestingCount,
            f.GateDischargingCount,
            f.SurgingCount,
            f.SiltChokedCount,
            f.StrainedCount,
            f.TotalDischargeM3PerSec,
            f.MeanUpstreamHeadMeters,
            f.MeanGateAperture01,
            f.MeanSiltCrest01,
            f.TotalSiltScourKgPerSec,
            f.TotalSluiceHammerStrikes,
            f.MaxHydrostaticLoadKPa);
    }

    /// <summary>
    /// Handles <c>/tideweir [status|inspect|place|gate|hammer|scour|inflow|reset]</c>
    /// Command Chat directives for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool TryHandleRunestoneTideWeirCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/tideweir" && verb != "tideweir")
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#7ee8fa]{BuildRunestoneTideWeirsDebugLine()}[/color]");
                return true;

            case "inspect":
            {
                uint inspectId = 0u;
                if (parts.Length >= 3)
                {
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out inspectId);
                }
                _commandChat?.AddLogMessage($"[color=#b2f2ff]{InspectRunestoneTideWeir(inspectId)}[/color]");
                return true;
            }

            case "place":
            {
                SVector3 pos = _cameraController != null
                    ? ResolveProceduralTideWeirAnchor(_cameraController.HeroPosition.X + 4.0f, _cameraController.HeroPosition.Z + 4.0f)
                    : ResolveProceduralTideWeirAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z + 14.0f);

                RunestoneWeirKind kind = RunestoneWeirKind.NotchedBasaltCrest;
                if (parts.Length >= 3)
                {
                    if (parts[2].Equals("gate", StringComparison.OrdinalIgnoreCase))
                    {
                        kind = RunestoneWeirKind.AbyssalFloodGate;
                    }
                    else if (parts[2].Equals("hammer", StringComparison.OrdinalIgnoreCase))
                    {
                        kind = RunestoneWeirKind.SluiceHammerSpillway;
                    }
                }

                float width = parts.Length >= 4 &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedWidth) &&
                    float.IsFinite(parsedWidth)
                    ? parsedWidth
                    : RunestoneTideWeirEngine.DefaultCrestWidthMeters;

                SpawnRunestoneTideWeir(pos, SVector3.UnitZ, kind, width);
                _commandChat?.AddLogMessage($"[color=#99ffcc]Queued Runestone Tide Weir placement ({kind}, width={width:F2}m).[/color]");
                TriggerAlertBanner("Runestone Tide Weir Queued", 2.0f, new GColor(0.36f, 0.86f, 0.98f));
                return true;
            }

            case "gate":
            {
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint gateId) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float gateVal))
                {
                    float frac = gateVal > 1.0f ? gateVal * 0.01f : gateVal;
                    _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                        TideWeirCommandKind.SetGateNode, gateId, SVector3.Zero, SVector3.UnitZ, frac, false, RunestoneWeirKind.AbyssalFloodGate));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued flood-gate aperture {Math.Clamp(frac, 0.0f, 1.0f):P0} for weir #{gateId}.[/color]");
                    return true;
                }
                if (parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float allGateVal))
                {
                    float frac = allGateVal > 1.0f ? allGateVal * 0.01f : allGateVal;
                    _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                        TideWeirCommandKind.SetGateAll, 0u, SVector3.Zero, SVector3.UnitZ, frac, false, RunestoneWeirKind.AbyssalFloodGate));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued flood-gate aperture {Math.Clamp(frac, 0.0f, 1.0f):P0} across all weirs.[/color]");
                    return true;
                }
                break;
            }

            case "hammer":
            {
                if (parts.Length >= 3 && parts[2].Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    bool enable = parts.Length < 4 || !parts[3].Equals("off", StringComparison.OrdinalIgnoreCase);
                    _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                        TideWeirCommandKind.SetAutoHammerAll, 0u, SVector3.Zero, SVector3.UnitZ, 0.0f, enable, RunestoneWeirKind.SluiceHammerSpillway));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued auto sluice-hammer {(enable ? "ENABLED" : "DISABLED")} across all weirs.[/color]");
                    return true;
                }

                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint hmId) && hmId > 0u)
                {
                    _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                        TideWeirCommandKind.TriggerHammerNode, hmId, SVector3.Zero, SVector3.UnitZ, 0.0f, false, RunestoneWeirKind.SluiceHammerSpillway));
                    _commandChat?.AddLogMessage($"[color=#ffd27a]Queued sluice-hammer water-ram strike on weir #{hmId}.[/color]");
                }
                else
                {
                    _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                        TideWeirCommandKind.TriggerHammerAll, 0u, SVector3.Zero, SVector3.UnitZ, 0.0f, false, RunestoneWeirKind.SluiceHammerSpillway));
                    _commandChat?.AddLogMessage("[color=#ffd27a]Queued sluice-hammer water-ram strikes across all weirs.[/color]");
                }
                TriggerAlertBanner("Sluice-Hammer Surge!", 2.0f, new GColor(0.45f, 0.92f, 1.0f));
                return true;
            }

            case "scour":
            case "clear":
            {
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint scId) && scId > 0u)
                {
                    _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                        TideWeirCommandKind.ClearSiltNode, scId, SVector3.Zero, SVector3.UnitZ, 0.0f, false, RunestoneWeirKind.NotchedBasaltCrest));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued silt-bed crest scouring on weir #{scId}.[/color]");
                }
                else
                {
                    _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                        TideWeirCommandKind.ClearSiltAll, 0u, SVector3.Zero, SVector3.UnitZ, 0.0f, false, RunestoneWeirKind.NotchedBasaltCrest));
                    _commandChat?.AddLogMessage("[color=#99ffcc]Queued silt-bed crest scouring across all weirs.[/color]");
                }
                return true;
            }

            case "inflow":
            {
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint inId) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float volM3))
                {
                    _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                        TideWeirCommandKind.AddInflowNode, inId, SVector3.Zero, SVector3.UnitZ, volM3, false, RunestoneWeirKind.NotchedBasaltCrest));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued +{volM3:F1} m3 cistern inflow on weir #{inId}.[/color]");
                    return true;
                }
                if (parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float allVolM3))
                {
                    _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                        TideWeirCommandKind.AddInflowAll, 0u, SVector3.Zero, SVector3.UnitZ, allVolM3, false, RunestoneWeirKind.NotchedBasaltCrest));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued +{allVolM3:F1} m3 cistern inflow across all weirs.[/color]");
                    return true;
                }
                break;
            }

            case "reset":
                _pendingTideWeirRequests.Enqueue(new TideWeirCommandRequest(
                    TideWeirCommandKind.Reset, 0u, SVector3.Zero, SVector3.UnitZ, 0.0f, false, RunestoneWeirKind.NotchedBasaltCrest));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued Runestone Tide Weirs reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /tideweir [status|inspect [id]|place [notched|gate|hammer] [widthM]|gate [id] <pct>|hammer [id|auto on|auto off]|scour [id]|inflow [id] <m3>|reset][/color]");
        return true;
    }

    private static void ApplyTideWeirCommandLocked(RunestoneTideWeirEngine engine, TideWeirCommandRequest req)
    {
        switch (req.Kind)
        {
            case TideWeirCommandKind.Place:
                engine.RegisterWeir(
                    req.Position,
                    req.FlowDirection,
                    req.WeirKind,
                    req.FloatValue);
                break;
            case TideWeirCommandKind.SetGateNode:
                engine.SetFloodGateAperture(req.NodeId, req.FloatValue);
                break;
            case TideWeirCommandKind.SetGateAll:
                engine.SetAllFloodGateApertures(req.FloatValue);
                break;
            case TideWeirCommandKind.TriggerHammerNode:
                engine.TriggerSluiceHammer(req.NodeId);
                break;
            case TideWeirCommandKind.TriggerHammerAll:
                engine.TriggerAllSluiceHammers();
                break;
            case TideWeirCommandKind.SetAutoHammerNode:
                engine.SetAutoSluiceHammer(req.NodeId, req.BoolFlag);
                break;
            case TideWeirCommandKind.SetAutoHammerAll:
                engine.SetAllAutoSluiceHammers(req.BoolFlag);
                break;
            case TideWeirCommandKind.ClearSiltNode:
                engine.ClearSiltCrest(req.NodeId);
                break;
            case TideWeirCommandKind.ClearSiltAll:
                engine.ClearAllSiltCrests();
                break;
            case TideWeirCommandKind.AddInflowNode:
                engine.AddUpstreamInflow(req.NodeId, req.FloatValue);
                break;
            case TideWeirCommandKind.AddInflowAll:
                for (int i = 0; i < engine.WeirCount; i++)
                {
                    if (engine.Nodes[i].IsActive != 0)
                    {
                        engine.AddUpstreamInflow(engine.Nodes[i].NodeId, req.FloatValue);
                    }
                }
                break;
            case TideWeirCommandKind.Reset:
                engine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralTideWeirAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void SeedTideWeirSiteVoxels(SVector3 anchor, SVector3 flowDirection)
    {
        if (_voxelWorld == null)
        {
            return;
        }

        int ix = (int)MathF.Floor(anchor.X);
        int iy = (int)MathF.Floor(anchor.Y);
        int iz = (int)MathF.Floor(anchor.Z);

        // Seed basalt sill foundation + upstream water pool & silt bed
        CoreVoxel sillVox = _voxelWorld.GetVoxel(ix, iy - 1, iz);
        if (sillVox.IsAir)
        {
            _voxelWorld.SetVoxel(ix, iy - 1, iz, CoreVoxel.CreateArchitectural(MaterialId.RockBasalt, 286));
        }

        SVector3 upDir = flowDirection.LengthSquared() > 1e-6f
            ? -SVector3.Normalize(new SVector3(flowDirection.X, 0.0f, flowDirection.Z))
            : -SVector3.UnitZ;
        int ux = (int)MathF.Floor(anchor.X + upDir.X * 2.0f);
        int uz = (int)MathF.Floor(anchor.Z + upDir.Z * 2.0f);

        CoreVoxel bedVox = _voxelWorld.GetVoxel(ux, iy - 1, uz);
        if (bedVox.IsAir)
        {
            _voxelWorld.SetVoxel(ux, iy - 1, uz, CoreVoxel.CreateSolid(MaterialId.SoilSilt, 286).WithMudSilt(MudSiltDepth.MoistSilt));
        }

        CoreVoxel poolVox = _voxelWorld.GetVoxel(ux, iy, uz);
        if (poolVox.IsAir)
        {
            _voxelWorld.SetVoxel(ux, iy, uz, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 285, 0, fluidDepth: 6));
        }
    }

    private void EnsureTideWeirVisualRoot()
    {
        if (!IsInsideTree())
        {
            return;
        }

        if (_tideWeirsRoot == null || !IsInstanceValid(_tideWeirsRoot))
        {
            _tideWeirsRoot = new Node3D { Name = "RunestoneTideWeirsRoot" };
            AddChild(_tideWeirsRoot);
        }

        _tideWeirMatBasalt ??= CreateTideWeirBasaltWeirShaderMaterial();
    }

    private void EnsureTideWeirSlotVisual(int idx, in RunestoneTideWeirNode node)
    {
        if (_tideWeirNodeRoots[idx] != null && IsInstanceValid(_tideWeirNodeRoots[idx]))
        {
            return;
        }

        var slotRoot = new Node3D { Name = $"RunestoneTideWeir_{idx}" };
        _tideWeirsRoot!.AddChild(slotRoot);

        _tideWeirBasaltMaterials[idx] ??= CreateTideWeirBasaltWeirShaderMaterial();
        _tideWeirGlyphMaterials[idx] ??= CreateTideWeirRunestoneGlyphShaderMaterial();
        _tideWeirBronzeMaterials[idx] ??= CreateTideWeirCounterweightBronzeShaderMaterial();
        _tideWeirWaterMaterials[idx] ??= CreateTideWeirSpillwayWaterShaderMaterial();
        _tideWeirSiltMaterials[idx] ??= CreateTideWeirSiltBedShaderMaterial();

        var basaltMesh = new MeshInstance3D
        {
            Name = "NotchedBasaltWeirStructure",
            MaterialOverride = _tideWeirBasaltMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(basaltMesh);

        var glyphMesh = new MeshInstance3D
        {
            Name = "RunestoneHydroGlyphs",
            MaterialOverride = _tideWeirGlyphMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(glyphMesh);

        var gateLeafMesh = new MeshInstance3D
        {
            Name = "AbyssalFloodGateLeaf",
            MaterialOverride = _tideWeirBronzeMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(gateLeafMesh);

        var counterweightMesh = new MeshInstance3D
        {
            Name = "CounterweightBronzeLever",
            MaterialOverride = _tideWeirBronzeMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(counterweightMesh);

        var hammerWheelMesh = new MeshInstance3D
        {
            Name = "SluiceHammerWaterwheel",
            MaterialOverride = _tideWeirBronzeMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(hammerWheelMesh);

        var upstreamPoolMesh = new MeshInstance3D
        {
            Name = "UpstreamCisternPoolSurface",
            MaterialOverride = _tideWeirWaterMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(upstreamPoolMesh);

        var spillwayMesh = new MeshInstance3D
        {
            Name = "TorricelliSpillwayCascade",
            MaterialOverride = _tideWeirWaterMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        slotRoot.AddChild(spillwayMesh);

        var siltBedMesh = new MeshInstance3D
        {
            Name = "SiltBedAccretionBank",
            MaterialOverride = _tideWeirSiltMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(siltBedMesh);

        var label = new Label3D
        {
            Name = $"RunestoneTideWeirTelemetry_{idx}",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 22,
            OutlineSize = 4,
            Modulate = new GColor(0.76f, 0.94f, 1.0f)
        };
        slotRoot.AddChild(label);

        _tideWeirNodeRoots[idx] = slotRoot;
        _tideWeirBasaltMeshes[idx] = basaltMesh;
        _tideWeirGlyphMeshes[idx] = glyphMesh;
        _tideWeirGateLeafMeshes[idx] = gateLeafMesh;
        _tideWeirCounterweightMeshes[idx] = counterweightMesh;
        _tideWeirHammerWheelMeshes[idx] = hammerWheelMesh;
        _tideWeirUpstreamPoolMeshes[idx] = upstreamPoolMesh;
        _tideWeirSpillwayMeshes[idx] = spillwayMesh;
        _tideWeirSiltBedMeshes[idx] = siltBedMesh;
        _tideWeirLabels[idx] = label;

        RebuildTideWeirSlotMeshes(idx, in node);
    }

    private void RebuildTideWeirSlotMeshes(int idx, in RunestoneTideWeirNode node)
    {
        _tideWeirCachedWidth[idx] = node.CrestWidthMeters;
        _tideWeirCachedNotch[idx] = node.NotchWidthMeters;
        _tideWeirCachedElev[idx] = node.CrestElevationMeters;
        _tideWeirCachedKind[idx] = node.Kind;

        if (_tideWeirBasaltMeshes[idx] != null)
        {
            _tideWeirBasaltMeshes[idx]!.Mesh = BuildCwNotchedBasaltWeirMesh(
                node.CrestWidthMeters,
                node.NotchWidthMeters,
                node.CrestElevationMeters,
                node.Kind);
        }

        if (_tideWeirGlyphMeshes[idx] != null)
        {
            _tideWeirGlyphMeshes[idx]!.Mesh = BuildCwRunestonePillarGlyphsMesh(
                node.CrestWidthMeters,
                node.CrestElevationMeters);
        }

        if (_tideWeirGateLeafMeshes[idx] != null)
        {
            _tideWeirGateLeafMeshes[idx]!.Mesh = BuildCwFloodGateLeafMesh(
                node.NotchWidthMeters,
                node.CrestElevationMeters);
        }

        if (_tideWeirCounterweightMeshes[idx] != null)
        {
            _tideWeirCounterweightMeshes[idx]!.Mesh = BuildCwCounterweightArmMesh(node.CrestWidthMeters);
        }

        if (_tideWeirHammerWheelMeshes[idx] != null)
        {
            _tideWeirHammerWheelMeshes[idx]!.Mesh = BuildCwSluiceHammerWheelMesh(node.NotchWidthMeters);
        }

        if (_tideWeirUpstreamPoolMeshes[idx] != null)
        {
            _tideWeirUpstreamPoolMeshes[idx]!.Mesh = BuildCwUpstreamPoolMesh(node.CrestWidthMeters);
        }

        if (_tideWeirSpillwayMeshes[idx] != null)
        {
            _tideWeirSpillwayMeshes[idx]!.Mesh = BuildCwSpillwayWaterfallMesh(
                node.NotchWidthMeters,
                node.CrestElevationMeters);
        }

        if (_tideWeirSiltBedMeshes[idx] != null)
        {
            _tideWeirSiltBedMeshes[idx]!.Mesh = BuildCwSiltBedMesh(node.CrestWidthMeters);
        }
    }
}
